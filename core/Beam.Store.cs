// Velora 6.3 - Beam.Store.cs: what Beam remembers on disk (so a restart or a power cut loses nothing), the history list, and keeping the PC awake while data moves.
//   <Inbox>\.beam-incoming\<batch>.state      one small text file per unfinished phone->laptop batch (rewritten after every stored chunk; replaced atomically)
//   <Inbox>\.beam-incoming\<batch>-<n>.part   the bytes received so far for file n
//   <Velora folder>\beam.txt                  on / Inbox / gentle level
//   <Velora folder>\beam-history.tsv          the last 300 finished or failed files (name, size, device, result): the history list
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    internal sealed partial class BeamEngine : IDisposable
    {
        private static string B64(string s) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(s ?? "")); }
        private static string UnB64(string s) { try { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); } catch { return ""; } }

        // ---------------- the state file ----------------
        /// <summary>Writes the batch's state file (phone -> laptop only, and only while it is unfinished).</summary>
        private void Save(BeamBatch b)
        {
            if (b.Dir != "up" || b.Inbox.Length == 0) return;
            StringBuilder sb = new StringBuilder();
            bool active;
            lock (sync)
            {
                active = IsActive(b.State);
                sb.Append("BEAM1\n").Append("v=2\n").Append("id=").Append(b.Id).Append('\n').Append("device=").Append(b.Device).Append('\n').Append("devname=").Append(B64(b.DeviceName)).Append('\n')
                  .Append("inbox=").Append(B64(b.Inbox)).Append('\n').Append("state=").Append(b.State).Append('\n').Append("created=").Append(b.Created.Ticks).Append('\n')
                  .Append("started=").Append(b.StartedTicks).Append('\n').Append("message=").Append(B64(b.Message)).Append('\n');
                foreach (BeamFile f in b.Files)
                    sb.Append("F\t").Append(f.Index).Append('\t').Append(f.State).Append('\t').Append(f.Size).Append('\t').Append(f.Have).Append('\t').Append(f.Mtime).Append('\t')
                      .Append(f.Held ? 1 : 0).Append('\t').Append(f.Dup ? 1 : 0).Append('\t').Append(B64(f.Name)).Append('\t').Append(f.Sha).Append('\t').Append(B64(f.Saved)).Append('\t')
                      .Append(string.Join(",", f.Chunks.ToArray())).Append('\t').Append(f.Expect).Append('\n');
                sb.Append("END\n");                                       // 6.8: a state file without this last line was cut short and is not trusted
            }
            if (!active) return;
            lock (b.SaveLock)
            {
                try
                {
                    Directory.CreateDirectory(PartDir(b.Inbox));
                    string path = StatePath(b), tmp = path + ".tmp";
                    File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
                    if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
                }
                catch (System.Exception dx) { Diag.Note("Beam", dx); }
            }
        }

        /// <summary>Reads the unfinished batches of the current Inbox (after a restart). They come back as "interrupted": the phone continues by itself.</summary>
        private void LoadStates()
        {
            string inb = Inbox;
            if (inb.Length == 0) return;
            string pd = PartDir(inb);
            try
            {
                if (!Directory.Exists(pd)) return;
                foreach (string file in Directory.GetFiles(pd, "*.state"))
                {
                    try
                    {
                        BeamBatch b = ParseState(File.ReadAllText(file, Encoding.UTF8));
                        if (b == null) { try { File.Move(file, file + ".bad"); } catch (System.Exception mx) { Diag.Note("Beam", mx); } continue; }       // 6.8: a damaged state file is set aside (not deleted) and never stops the start
                        lock (sync) { if (batches.ContainsKey(b.Id)) continue; }
                        // a week old: the owner has forgotten it - clean up
                        if (DateTime.UtcNow - b.Updated > TimeSpan.FromDays(7)) { foreach (BeamFile f in b.Files) { try { File.Delete(PartPath(b, f)); } catch (System.Exception dx) { Diag.Note("Beam", dx); } } File.Delete(file); continue; }
                        // trust only what the disk still holds
                        foreach (BeamFile f in b.Files)
                        {
                            if (f.State == "done" || f.State == "held" || f.State == "skipped" || f.State == "failed" || f.State == "cancelled") continue;
                            long len = 0; try { string pp = PartPath(b, f); len = File.Exists(pp) ? new FileInfo(pp).Length : 0; } catch (System.Exception dx) { Diag.Note("Beam", dx); }
                            int keep = 0;
                            while (keep < f.Chunks.Count && Math.Min((long)(keep + 1) * Chunk, f.Size) <= len) keep++;     // a chunk counts only if the whole of it is still on the disk
                            if (f.Chunks.Count > keep) f.Chunks.RemoveRange(keep, f.Chunks.Count - keep);
                            f.Have = keep == 0 ? 0 : Math.Min(f.Size, (long)keep * Chunk);
                            f.State = f.Size == 0 ? "pending" : (f.Have > 0 ? "sending" : "pending");
                            f.Busy = false;
                        }
                        if (b.State != "paused") { b.State = "interrupted"; b.Message = "Velora started again. The phone continues by itself when it reconnects."; }
                        lock (sync) batches[b.Id] = b;
                    }
                    catch (System.Exception dx) { Diag.Note("Beam", dx); }
                }
                // leftovers of an interrupted state-file write, and damaged state files, are removed after a week
                foreach (string junk in Directory.GetFiles(pd, "*.state.*"))
                    if (DateTime.UtcNow - File.GetLastWriteTimeUtc(junk) > TimeSpan.FromDays(7) || junk.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) { try { File.Delete(junk); } catch (System.Exception dx) { Diag.Note("Beam", dx); } }
                // an old .part file nobody remembers (a state file lost to a crash) is removed after a week
                foreach (string part in Directory.GetFiles(pd, "*.part"))
                {
                    string stem = Path.GetFileNameWithoutExtension(part); int dash = stem.IndexOf('-');
                    string bid = dash > 0 ? stem.Substring(0, dash) : stem;
                    bool known; lock (sync) known = batches.ContainsKey(bid);
                    if (!known && DateTime.UtcNow - File.GetLastWriteTimeUtc(part) > TimeSpan.FromDays(7)) { try { File.Delete(part); } catch (System.Exception dx) { Diag.Note("Beam", dx); } }
                }
            }
            catch (System.Exception dx) { Diag.Note("Beam", dx); }
        }

        private static BeamBatch ParseState(string text)
        {
            string[] lines = text.Split('\n');
            if (lines.Length == 0 || lines[0].Trim() != "BEAM1") return null;
            BeamBatch b = new BeamBatch { Dir = "up" };
            long ticks; bool v2 = false, sawEnd = false;
            foreach (string raw in lines)
            {
                string line = raw.TrimEnd('\r');
                if (line.StartsWith("F\t"))
                {
                    string[] p = line.Split('\t');
                    if (p.Length < 13) continue;
                    BeamFile f = new BeamFile();
                    int idx; long size, have, mtime;
                    if (!int.TryParse(p[1], out idx) || !long.TryParse(p[3], out size) || !long.TryParse(p[4], out have) || !long.TryParse(p[5], out mtime)) return null;
                    f.Index = idx; f.State = p[2]; f.Size = size; f.Have = have; f.Mtime = mtime; f.Held = p[6] == "1"; f.Dup = p[7] == "1";
                    f.Name = BeamNames.Clean(UnB64(p[8])); f.Sha = p[9]; f.Saved = UnB64(p[10]);
                    if (p[11].Length > 0) foreach (string h in p[11].Split(',')) if (IsHash(h)) f.Chunks.Add(h);
                    f.Expect = IsHash(p[12]) ? p[12] : "";
                    if (f.Index != b.Files.Count) return null;
                    b.Files.Add(f);
                    continue;
                }
                if (line == "END") { sawEnd = true; continue; }
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq), v = line.Substring(eq + 1);
                if (k == "v") { v2 = v == "2"; continue; }
                if (k == "id" && System.Text.RegularExpressions.Regex.IsMatch(v, "^[0-9a-f]{16}$")) b.Id = v;
                else if (k == "device") b.Device = v;
                else if (k == "devname") b.DeviceName = UnB64(v);
                else if (k == "inbox") b.Inbox = UnB64(v);
                else if (k == "state") b.State = v;
                else if (k == "message") b.Message = UnB64(v);
                else if (k == "created" && long.TryParse(v, out ticks)) { try { b.Created = new DateTime(ticks, DateTimeKind.Utc); b.Updated = b.Created; } catch (System.Exception dx) { Diag.Note("Beam", dx); } }
                else if (k == "started" && long.TryParse(v, out ticks)) b.StartedTicks = ticks;
            }
            if (v2 && !sawEnd) return null;
            if (b.Id == null || b.Inbox.Length == 0 || b.Files.Count == 0) return null;
            try { b.Updated = File.GetLastWriteTimeUtc(Path.Combine(PartDir(b.Inbox), b.Id + ".state")); } catch (System.Exception dx) { Diag.Note("Beam", dx); }
            return b;
        }

        // ---------------- history ----------------
        private readonly object historyLock = new object();

        private void History(BeamBatch b, BeamFile f, string result)
        {
            try
            {
                lock (historyLock)
                {
                    Directory.CreateDirectory(dir);
                    string name = f != null ? f.Name : "(" + b.Files.Count + (b.Files.Count == 1 ? " file)" : " files)");
                    long size = f != null ? f.Size : b.Total;
                    double speed = b.Meter.Total > 0 && b.StartedTicks > 0 ? b.Meter.Total / Math.Max(1.0, (DateTime.UtcNow.Ticks - b.StartedTicks) / (double)TimeSpan.TicksPerSecond) : 0;
                    string line = DateTime.UtcNow.Ticks + "\t" + b.Dir + "\t" + result + "\t" + size + "\t" + B64(b.DeviceName) + "\t" + B64(name) + "\t" + (long)speed;
                    List<string> all = new List<string>();
                    if (File.Exists(HistoryFile)) all.AddRange(File.ReadAllLines(HistoryFile, Encoding.UTF8));
                    all.Add(line);
                    if (all.Count > 300) all.RemoveRange(0, all.Count - 300);
                    string tmpH = HistoryFile + ".tmp";
                    File.WriteAllLines(tmpH, all.ToArray(), Encoding.UTF8);
                    if (File.Exists(HistoryFile)) File.Replace(tmpH, HistoryFile, null); else File.Move(tmpH, HistoryFile);      // 6.8: replaced in one step
                }
            }
            catch (System.Exception dx) { Diag.Note("Beam", dx); }
        }

        /// <summary>The history list as JSON, newest first.</summary>
        public string HistoryJson()
        {
            StringBuilder sb = new StringBuilder("{\"items\":[");
            try
            {
                List<string> all = new List<string>();
                lock (historyLock) if (File.Exists(HistoryFile)) all.AddRange(File.ReadAllLines(HistoryFile, Encoding.UTF8));
                int n = 0;
                for (int i = all.Count - 1; i >= 0 && n < 100; i--)
                {
                    string[] p = all[i].Split('\t');
                    if (p.Length < 7) continue;
                    long t, size, speed; long.TryParse(p[0], out t); long.TryParse(p[3], out size); long.TryParse(p[6], out speed);
                    long ms = t > 0 ? (t - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks) / TimeSpan.TicksPerMillisecond : 0;
                    if (n++ > 0) sb.Append(',');
                    sb.Append("{\"at\":").Append(ms).Append(",\"dir\":").Append(Http.Json(p[1])).Append(",\"result\":").Append(Http.Json(p[2])).Append(",\"size\":").Append(size)
                      .Append(",\"device\":").Append(Http.Json(UnB64(p[4]))).Append(",\"name\":").Append(Http.Json(UnB64(p[5]))).Append(",\"speed\":").Append(speed).Append('}');
                }
            }
            catch (System.Exception dx) { Diag.Note("Beam", dx); }
            return sb.Append("]}").ToString();
        }

        public void ClearHistory()
        {
            try { lock (historyLock) if (File.Exists(HistoryFile)) File.Delete(HistoryFile); } catch (System.Exception dx) { Diag.Note("Beam", dx); }
            Fire();
        }

        // ---------------- keeping the PC awake while data moves ----------------
        [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);
        private const uint EsContinuous = 0x80000000, EsSystemRequired = 0x00000001;
        private Thread keeper;
        private readonly ManualResetEvent wake = new ManualResetEvent(false);
        private volatile bool disposed;
        /// <summary>True while this engine asks Windows not to go to sleep (a transfer is moving).</summary>
        public volatile bool KeepingAwake;
        /// <summary>Tests turn this off so the test PC is never held awake.</summary>
        public bool AwakeEnabled = true;

        private void StartKeeper()
        {
            keeper = new Thread(KeeperLoop) { IsBackground = true, Name = "BeamKeeper" };
            keeper.Start();
        }

        private void UpdateAwake() { try { wake.Set(); } catch (ObjectDisposedException) { } }

        private void KeeperLoop()
        {
            bool held = false;
            while (!disposed)
            {
                wake.WaitOne(fastTick ? 400 : 10000); wake.Reset();
                if (disposed) break;
                bool run = Running;
                try
                {
                    if (run && AwakeEnabled) { SetThreadExecutionState(EsContinuous | EsSystemRequired); held = true; KeepingAwake = true; }
                    else if (held || KeepingAwake) { SetThreadExecutionState(EsContinuous); held = false; KeepingAwake = false; }
                }
                catch (System.Exception dx) { Diag.Note("Beam", dx); }
                Sweep();
                try { Watchdog(); } catch (System.Exception wx) { Diag.Note("Beam.Watchdog", wx); }        // 6.8: stalled / silent transfers are stopped, the next one may start
            }
            try { if (held) SetThreadExecutionState(EsContinuous); } catch (System.Exception dx) { Diag.Note("Beam", dx); }
        }

        /// <summary>Forgets finished transfers after half an hour and offers nobody took after two hours.</summary>
        private void Sweep()
        {
            List<string> gone = new List<string>();
            lock (sync)
            {
                foreach (BeamBatch b in batches.Values)
                {
                    if (!IsActive(b.State) && b.Finished != DateTime.MinValue && DateTime.UtcNow - b.Finished > TimeSpan.FromMinutes(30)) gone.Add(b.Id);
                    else if (b.State == "offered" && DateTime.UtcNow - b.Created > TimeSpan.FromHours(2)) { b.State = "cancelled"; b.Message = "Nobody took the offer."; b.Finished = DateTime.UtcNow; }
                    else if (b.State == "asking" && DateTime.UtcNow - b.Created > TimeSpan.FromMinutes(15)) { b.State = "refused"; b.Message = "The laptop did not answer in time."; b.Finished = DateTime.UtcNow; }
                }
                foreach (string id in gone) batches.Remove(id);
            }
        }

        public void Dispose()
        {
            disposed = true;
            try { wake.Set(); } catch (ObjectDisposedException) { }
        }
    }
}
