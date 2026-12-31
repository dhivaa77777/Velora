// Velora 6.3 - Beam.Send.cs: the laptop SENDING files to a phone, and the JSON every page reads.
//   The owner picks the files in a native Windows window (the agent calls Offer with the picked paths) - a web page can never name a file on this PC.
//   The phone sees the offer, accepts it, and its browser downloads each file with ordinary GET + Range requests (the browser's own resume), into the phone's Downloads.
//   Every byte that leaves is counted live, so both screens show "X MB of Y MB" and MB/s. A file that changed on the laptop after it was offered is refused.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    internal sealed partial class BeamEngine
    {
        // ---------------- offering ----------------
        /// <summary>The picked files become one offer. Files inside a protected folder, links, folders and missing files are left out (and said so).</summary>
        public BeamResult Offer(IList<string> paths, out BeamBatch made)
        {
            made = null;
            if (!Enabled) return Off();
            if (paths == null || paths.Count == 0) return BeamResult.Fail(400, "No files were chosen.");
            BeamBatch b = new BeamBatch { Id = Http.RandomHex(8), Dir = "down", State = "offered" };
            int left = 0; string firstWhy = "";
            foreach (string raw in paths)
            {
                if (b.Files.Count >= 500) break;
                try
                {
                    string full = Path.GetFullPath(raw);
                    FileInfo fi = new FileInfo(full);
                    if (!fi.Exists || (fi.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0) { left++; if (firstWhy.Length == 0) firstWhy = "only ordinary files can be sent"; continue; }
                    string prot = TouchesProtected(full);
                    if (prot != null) { left++; if (firstWhy.Length == 0) firstWhy = "a file inside a protected folder is never sent"; continue; }
                    BeamFile f = new BeamFile { Index = b.Files.Count, Name = BeamNames.Clean(fi.Name), Size = fi.Length, Source = full, SrcTicks = fi.LastWriteTimeUtc.Ticks };
                    b.Files.Add(f);
                }
                catch (System.Exception dx) { Diag.Note("Beam", dx); left++; }
            }
            if (b.Files.Count == 0) return BeamResult.Fail(400, "None of those files can be sent (" + (firstWhy.Length > 0 ? firstWhy : "they could not be read") + ").");
            if (left > 0) b.Message = left + (left == 1 ? " file was left out (" : " files were left out (") + firstWhy + ").";
            made = b;
            lock (sync) batches[b.Id] = b;
            Fire();
            return BeamResult.Ok("{\"ok\":true,\"id\":\"" + b.Id + "\",\"left\":" + left + "}");
        }

        /// <summary>The phone takes an offer (this is its yes). It is bound to that phone from now on.</summary>
        public BeamResult Accept(string id, string device, string deviceName)
        {
            if (!Enabled) return Off();
            BeamBatch b = Find(id, device);
            if (b == null || b.Dir != "down") return BeamResult.Fail(404, "That offer is gone.");
            lock (sync)
            {
                if (b.State == "offered")
                {
                    b.Device = device; b.DeviceName = deviceName ?? ""; b.State = "ready"; b.Message = ""; b.Updated = DateTime.UtcNow;
                    if (oneAtATime) { b.YesAt = DateTime.UtcNow; Enter(b, false); }      // 6.8: the phone's accept is its Yes: it takes its place in line (the Pump below gives it the lane when it is free)
                }
                else if (b.Device != device) return BeamResult.Fail(409, "Another phone already took this offer.");
            }
            Pump();
            Fire();
            return BeamResult.Ok(StatusJsonOne(b, true));
        }

        // ---------------- serving one file ----------------
        /// <summary>The Android app asks for each file twice: its screen first (which only hands the address over), then the app itself, which
        /// saves it. A small file goes out in full to the first, so the transfer is already "done" when the second comes: for this long
        /// after that the same phone may still fetch it. Nothing about the transfer changes.</summary>
        internal static readonly TimeSpan FetchAgainFor = TimeSpan.FromMinutes(2);

        /// <summary>Checks a download request. Null result = go ahead (b and f are set). The file must be unchanged since it was offered.</summary>
        public BeamResult CheckServe(string id, string device, int index, out BeamBatch b, out BeamFile f)
        {
            f = null; b = null;
            if (!Enabled) return Off();
            b = Find(id, device);
            if (b == null || b.Dir != "down" || b.Device != device) return BeamResult.Fail(404, "No such file.");
            if (index < 0 || index >= b.Files.Count) return BeamResult.Fail(404, "No such file.");
            f = b.Files[index];
            bool pump = false, again = false;
            lock (sync)
            {
                if (b.State == "paused") return BeamResult.Fail(409, "The transfer is paused.");
                again = b.State == "done" && f.State == "done" && DateTime.UtcNow - b.Finished < FetchAgainFor;
                if (b.State == "cancelled" || (b.State == "done" && !again) || b.State == "refused" || b.State == "failed") return BeamResult.Fail(410, "This transfer is over.");
                if (b.State == "offered") return BeamResult.Fail(409, "Accept the offer first.");
                if (f.State == "failed") return BeamResult.Fail(409, f.Error.Length > 0 ? f.Error : "This file cannot be sent.");
                if (oneAtATime && (b.State == "ready" || b.State == "interrupted")) { Enter(b, false); pump = true; }      // 6.8: a phone that comes back asks for its data again: it waits in line like anyone
            }
            if (pump) Pump();
            lock (sync) { if (oneAtATime && b.State == "queued") return NotYourTurn(b); }                                    // not its turn: the page waits and asks again (nothing is wrong)
            try
            {
                FileInfo fi = new FileInfo(f.Source);
                if (!fi.Exists || fi.Length != f.Size || fi.LastWriteTimeUtc.Ticks != f.SrcTicks)
                {
                    lock (sync) { f.State = "failed"; f.Error = "The file changed on the laptop after it was offered. Offer it again."; }
                    Fire();
                    return BeamResult.Fail(409, f.Error);
                }
                string prot = TouchesProtected(f.Source);
                if (prot != null) { lock (sync) { f.State = "failed"; f.Error = "That file is now inside a protected folder."; } return BeamResult.Fail(403, f.Error); }
            }
            catch (System.Exception ex) { return BeamResult.Fail(404, "The file cannot be read: " + ex.Message); }
            if (again) return null;                                                                                   // already counted: no turn to take, no state to change
            lock (sync)
            {
                if (oneAtATime) { if (b.State != "running") return NotYourTurn(b); }                      // 6.8: only the Pump gives the lane
                else if (b.State != "running") { b.State = "running"; b.Message = ""; b.Updated = DateTime.UtcNow; b.Granted = DateTime.UtcNow; if (b.StartedTicks == 0) b.StartedTicks = DateTime.UtcNow.Ticks; }
            }
            UpdateAwake(); Fire();
            return null;
        }

        /// <summary>Counts bytes sent (live) and applies the gentle-mode speed limit. Returns false when the transfer was paused or cancelled meanwhile.</summary>
        public bool Sent(BeamBatch b, BeamFile f, int n, long sentSoFar, System.Diagnostics.Stopwatch watch)
        {
            Interlocked.Add(ref f.Inflight, n);
            b.Meter.Add(n);
            long limit = MaxBytesPerSecond(EffectiveGentle(b.Device));
            if (limit > 0)
            {
                double ahead = sentSoFar / (double)limit - watch.Elapsed.TotalSeconds;
                if (ahead > 0.02) Thread.Sleep((int)Math.Min(1000, ahead * 1000));
            }
            return b.State == "running" || b.State == "done";          // "done" while bytes still go out: the app's second copy must not be cut short
        }

        /// <summary>A download response ended: <paramref name="sent"/> bytes of [from, ...) went out. Whole ranges add up; when the file is covered it is done.</summary>
        public void ServeEnd(BeamBatch b, BeamFile f, long from, long sent, long counted, bool completed)
        {
            Interlocked.Add(ref f.Inflight, -counted);
            if (sent > 0)
            {
                lock (sync)
                {
                    // merge [from, from+sent) into the set of ranges the phone has received
                    long a = from, e = from + sent;
                    List<long[]> next = new List<long[]>();
                    foreach (long[] r in f.Served) { if (r[1] < a || r[0] > e) next.Add(r); else { a = Math.Min(a, r[0]); e = Math.Max(e, r[1]); } }
                    next.Add(new long[] { a, e });
                    f.Served.Clear(); f.Served.AddRange(next);
                    long total = 0; foreach (long[] r in f.Served) total += r[1] - r[0];
                    f.ServedTotal = Math.Min(f.Size, total);
                    if (f.ServedTotal >= f.Size) f.State = "done"; else if (f.ServedTotal > 0) f.State = "sending";
                    b.Updated = DateTime.UtcNow;
                }
            }
            if (!completed) MarkInterruptedDown(b);
            CheckFinishedDown(b);          // 6.5: whatever way the last response ended, a batch whose every file is complete is done
        }

        private void MarkInterruptedDown(BeamBatch b)
        {
            bool allOut = true;
            lock (sync)
            {
                if (b.State != "running") return;
                // other downloads of the same batch may still be going (the phone can fetch parts of a file in parallel)
                foreach (BeamFile f in b.Files) if (Interlocked.Read(ref f.Inflight) > 0) return;
                // 6.5: when every file already went out in full, the phone's connection only closed a moment early: that is "done", not "interrupted"
                foreach (BeamFile f in b.Files) if (f.State != "done" && f.State != "failed" && f.State != "skipped" && f.State != "cancelled") allOut = false;
                if (!allOut) { b.State = "interrupted"; b.Message = "The connection to the phone was lost. The phone continues by itself when it is back."; b.Updated = DateTime.UtcNow; }
            }
            if (allOut) { CheckFinishedDown(b); return; }
            UpdateAwake(); Fire();
        }

        private void CheckFinishedDown(BeamBatch b)
        {
            bool all = true;
            lock (sync)
            {
                if (b.Dir != "down" || !IsActive(b.State)) return;
                foreach (BeamFile f in b.Files) if (f.State != "done" && f.State != "failed" && f.State != "skipped" && f.State != "cancelled") all = false;
                if (!all) return;
                b.State = "done"; b.Finished = DateTime.UtcNow; b.Updated = DateTime.UtcNow;
            }
            FinishNote(b);
            UpdateAwake(); Fire();
        }

        // ---------------- the status JSON ----------------
        private static string Num(double v) { return ((long)v).ToString(System.Globalization.CultureInfo.InvariantCulture); }

        private long BytesDone(BeamBatch b)
        {
            long t = 0;
            foreach (BeamFile f in b.Files)
            {
                if (f.State == "skipped" || f.State == "cancelled") continue;
                if (b.Dir == "up") t += f.State == "done" || f.State == "held" ? f.Size : f.Have + Interlocked.Read(ref f.Inflight);
                else t += Math.Min(f.Size, f.ServedTotal + Interlocked.Read(ref f.Inflight));
            }
            return t;
        }

        /// <summary>One batch: totals, speed, time left, and (with <paramref name="detail"/>) its files with the resume point of each.</summary>
        public string StatusJsonOne(BeamBatch b, bool detail)
        {
            StringBuilder sb = new StringBuilder();
            lock (sync)
            {
                long total = b.Total, done = BytesDone(b);
                double speed = b.State == "running" ? b.Meter.Speed() : 0;
                long ms = (b.Created.Ticks - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks) / TimeSpan.TicksPerMillisecond;
                int fdone = 0, ftotal = 0, cur = -1;
                foreach (BeamFile f in b.Files)
                {
                    if (f.State == "skipped" || f.State == "cancelled") continue;
                    ftotal++;
                    if (f.State == "done" || f.State == "held") fdone++;
                    else if (cur < 0 && (f.State == "sending" || f.State == "verifying" || f.Inflight > 0)) cur = f.Index;
                }
                if (cur < 0) foreach (BeamFile f in b.Files) if (f.State == "pending" || f.State == "sending") { cur = f.Index; break; }
                string afterWho; int qpos = QueueInfo(b, out afterWho);
                sb.Append("{\"id\":\"").Append(b.Id).Append("\",\"dir\":\"").Append(b.Dir).Append("\",\"state\":").Append(Http.Json(b.State)).Append(",\"msg\":").Append(Http.Json(b.Message))
                  .Append(",\"pos\":").Append(qpos).Append(",\"after\":").Append(Http.Json(afterWho)).Append(",\"yes\":").Append(b.YesSeq)
                  .Append(",\"device\":").Append(Http.Json(b.DeviceName)).Append(",\"created\":").Append(ms).Append(",\"finished\":").Append(b.Finished.Ticks > 0 && (b.State == "done" || b.State == "failed" || b.State == "cancelled") ? Num((b.Finished.Ticks - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks) / TimeSpan.TicksPerMillisecond) : "0").Append(",\"bytes\":").Append(done).Append(",\"total\":").Append(total)
                  .Append(",\"speed\":").Append(Num(speed)).Append(",\"eta\":").Append(speed > 1 && total > done ? Num((total - done) / speed) : "-1")
                  .Append(",\"filesDone\":").Append(fdone).Append(",\"filesTotal\":").Append(ftotal).Append(",\"cur\":").Append(cur).Append(",\"chunk\":").Append(Chunk).Append(",\"files\":[");
                bool first = true; int shown = 0;
                foreach (BeamFile f in b.Files)
                {
                    bool finished = f.State == "done" || f.State == "held" || f.State == "skipped" || f.State == "cancelled";
                    if (!detail) break;
                    if (b.Files.Count > 60 && finished && f.Index != cur) continue;       // a big batch lists only what is still going on
                    if (++shown > 150) break;
                    if (!first) sb.Append(','); first = false;
                    long have = b.Dir == "up" ? (f.State == "done" || f.State == "held" ? f.Size : f.Have) : f.ServedTotal;
                    sb.Append("{\"i\":").Append(f.Index).Append(",\"name\":").Append(Http.Json(f.Name)).Append(",\"size\":").Append(f.Size).Append(",\"have\":").Append(have)
                      .Append(",\"live\":").Append(Interlocked.Read(ref f.Inflight)).Append(",\"state\":").Append(Http.Json(f.State)).Append(",\"err\":").Append(Http.Json(f.Error))
                      .Append(",\"dup\":").Append(f.Dup ? "true" : "false").Append(",\"held\":").Append(f.Held ? "true" : "false").Append(",\"mtime\":").Append(f.Mtime)
                      .Append(",\"checked\":").Append(f.Checked).Append(",\"note\":").Append(f.IsNote ? "true" : "false");
                    if (f.State == "done" || f.State == "held") sb.Append(",\"saved\":").Append(Http.Json(f.Saved)).Append(",\"folder\":").Append(Http.Json(f.Folder)).Append(",\"sha\":").Append(Http.Json(f.Sha));
                    sb.Append('}');
                }
                sb.Append("]}");
            }
            return sb.ToString();
        }

        /// <summary>What a page needs: the settings, the Wi-Fi, and the batches (a phone sees only its own and the laptop's open offers; the laptop sees all).</summary>
        public string StatusJson(string device, bool laptop) { return StatusJson(device, laptop, null); }

        /// <summary><paramref name="address"/> = the laptop address a phone connected to (6.8: its Wi-Fi label is that adapter's own, not the first adapter's); null = the laptop's own window.</summary>
        public string StatusJson(string device, bool laptop, string address)
        {
            ResolveAll(); Pump();
            if (device != null) lock (sync) foreach (BeamBatch x in batches.Values) if (x.Device == device) x.Seen = DateTime.UtcNow;      // 6.8: that phone is here
            StringBuilder sb = new StringBuilder("{\"enabled\":");
            bool on = Enabled;
            string inb = Inbox;
            sb.Append(on ? "true" : "false").Append(",\"gentle\":").Append(Gentle).Append(",\"gentleNow\":").Append(device != null ? EffectiveGentle(device) : Gentle).Append(",\"chunk\":").Append(Chunk).Append(",\"running\":").Append(Running ? "true" : "false").Append(",\"one\":").Append(OneAtATime ? "true" : "false")
              .Append(",\"ready\":").Append(on && inb.Length > 0 && CheckInbox(inb) == null ? "true" : "false");
            if (laptop) sb.Append(",\"inbox\":").Append(Http.Json(inb)).Append(",\"awake\":").Append(KeepingAwake ? "true" : "false");
            sb.Append(",\"wifi\":").Append(address != null ? BeamWifi.JsonFor(address) : BeamWifi.Json());
            if (laptop) sb.Append(",\"wifis\":").Append(BeamWifi.JsonAll());
            string sp = LastSpeedJson();
            sb.Append(",\"speedtest\":").Append(sp);
            sb.Append(",\"batches\":[");
            bool first = true;
            foreach (BeamBatch b in SnapshotBatches())
            {
                bool mine = laptop || b.Device == device || (b.Dir == "down" && b.State == "offered");
                if (!mine) continue;
                if (!first) sb.Append(','); first = false;
                sb.Append(StatusJsonOne(b, true));
            }
            sb.Append(']');
            if (laptop)
            {
                sb.Append(",\"held\":[");
                List<string[]> held = HeldFiles();
                for (int i = 0; i < held.Count; i++) { if (i > 0) sb.Append(','); sb.Append("{\"name\":").Append(Http.Json(held[i][0])).Append(",\"size\":").Append(held[i][1]).Append('}'); }
                sb.Append(']');
            }
            return sb.Append('}').ToString();
        }

        private List<BeamBatch> SnapshotBatches()
        {
            lock (sync)
            {
                List<BeamBatch> list = new List<BeamBatch>(batches.Values);
                list.Sort((x, y) => y.Created.CompareTo(x.Created));
                return list;
            }
        }

        /// <summary>The short summary every page's status carries (no numbers that change all the time): is a transfer running, and which.</summary>
        public string SummaryJson()
        {
            bool on = Enabled;
            string id = on ? RunningId : "";
            string dir = "";
            if (id.Length > 0) { BeamBatch b = Find(id, null); if (b != null) dir = b.Dir; }
            return "{\"on\":" + (on ? "true" : "false") + ",\"running\":" + (id.Length > 0 ? "true" : "false") + ",\"id\":" + Http.Json(id) + ",\"dir\":" + Http.Json(dir) + "}";
        }

        // ---------------- the link speed test (Devices) ----------------
        private string lastSpeed = "null";
        public void SetSpeed(string deviceName, double downMBs, double upMBs)
        {
            long ms = (DateTime.UtcNow.Ticks - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks) / TimeSpan.TicksPerMillisecond;
            lastSpeed = "{\"device\":" + Http.Json(deviceName) + ",\"down\":" + (Math.Round(downMBs * 10) / 10).ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"up\":" + (Math.Round(upMBs * 10) / 10).ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"at\":" + ms + "}";
            Fire();
        }
        private string LastSpeedJson() { return lastSpeed; }
    }
}
