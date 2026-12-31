// Velora 6.3 - Beam.cs: BEAM, a separate Velora function for sending ANY file between a paired phone and this laptop over the hotspot
// (the local network - no internet needed, none used). It has nothing to do with the vault or the gallery.
//
//   PHONE -> LAPTOP  (the phone page runs the sending, this engine receives)
//     1 prepare   the phone lists names + sizes (a plain text list); the laptop checks: Beam is on, an Inbox folder is chosen, enough free space;
//                 the owner answers ONE native question for the whole batch ("Pixel wants to send 3 files, 1.2 GB")
//     2 start     the phone says which files to skip (ones the Inbox already has: "Skip" / "Keep both")
//     3 chunks    ~8 MB at a time, each with its own SHA-256 and the byte offset it belongs at; the laptop streams the body straight to
//                 "<Inbox>\.beam-incoming\<batch>-<n>.part" and answers how many bytes it now has (the resume point: "tus"-style)
//     4 check     when the last byte is in, the laptop reads the .part file back, compares EVERY chunk with the hash the phone sent,
//                 computes the whole file's SHA-256, and only then renames it into the Inbox (never over an existing file: "name (2).ext")
//   LAPTOP -> PHONE  the owner picks files in a native Windows window (so a page can never name a file); the phone sees the offer, accepts it,
//                 and the browser downloads each file (Range requests = the browser's own resume) into the phone's Downloads.
//
// SAFETY (each one has a test): paired phones only; off until the owner switches it on and chooses the Inbox; the Inbox is never a protected folder
// and never a system folder; names are cleaned (BeamNames); program files are held aside; nothing is ever overwritten; a chunk must start exactly where
// the last one ended (a repeated, overlapping or skipped chunk is refused); a chunk whose hash differs is thrown away; a cut connection, a full disk,
// a paused / cancelled / restarted laptop all leave the .part file and a small state file so the transfer can continue where it stopped.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    /// <summary>One file in a batch.</summary>
    internal sealed class BeamFile
    {
        public int Index;
        public string Name = "";                       // the cleaned name it will have
        public long Size, Mtime;                       // Mtime: the phone's last-modified time (ms since 1970)
        public long Have;                              // bytes safely stored (a multiple of the chunk size until the end)
        public volatile string State = "pending";      // pending | sending | verifying | done | held | skipped | failed | cancelled
        public string Error = "";
        public string Sha = "";                        // SHA-256 of the whole file (hex), known after the check
        public List<string> Chunks = new List<string>();   // SHA-256 (hex) of each chunk stored so far
        public bool Dup, Held;
        public bool IsNote;                             // 7.6.3: a short text note (Quick Note), not a file to file away - see Beam.Sort.cs
        public string Rel = "";                          // 7.6.3: the subfolder it was inside of, on the OTHER device, as that device sent it - never trusted as is; see Beam.Sort.cs's SafeSegments
        public byte[] Thumb;                            // 7.6.3: a small picture the phone sent with the listing, shown on the "Allow these files?" question only
        public string Saved = "";                      // the name it got in the Inbox (or the Held folder)
        public string Folder = "";                     // 7.3: the folder of its kind inside the Inbox ("" = the Inbox itself)
        public volatile bool Busy;                     // a chunk is being written or the file is being checked
        public long Inflight;                          // bytes of the chunk arriving right now (counted live, not yet stored)
        public long Checked;                           // bytes already read back by the check
        public string Expect = "";                     // phone -> laptop: the phone's checksum of all the chunk checksums (the last chunk brings it)
        public string Source = "";                     // laptop -> phone: the full path on the laptop
        public long SrcTicks;                          // laptop -> phone: its last-write time when offered
        public readonly List<long[]> Served = new List<long[]>();   // laptop -> phone: byte ranges [from, to) the phone has received
        public long ServedTotal;                       // laptop -> phone: bytes covered by Served
    }

    /// <summary>A set of files sent in one go (one question to the owner, one session id).</summary>
    internal sealed class BeamBatch
    {
        public string Id, Dir, Device = "", DeviceName = "", Inbox = "";
        public volatile string State = "asking";       // asking | ready | queued | running | paused | interrupted | done | cancelled | refused | failed  (queued = 6.8: waiting for the one lane)
        public string Message = "";
        public DateTime Created = DateTime.UtcNow, Updated = DateTime.UtcNow, Finished = DateTime.MinValue;
        public readonly List<BeamFile> Files = new List<BeamFile>();
        public VeloraPrompt Prompt;
        public long StartedTicks;                      // when the first byte moved
        public readonly BeamMeter Meter = new BeamMeter();
        public bool Counted;                           // written to the history already
        // ---- 6.8: the one-transfer-at-a-time queue (memory only; the lane is worked out from the states every time, never stored) ----
        public long Ticket;                            // place in line: taken at the owner's Yes (phone -> laptop) or at the phone's Accept; a new one after every Pause / Continue
        public long YesSeq;                            // order of the owner's answers (a counter)
        public DateTime YesAt = DateTime.MinValue;     // when the owner said yes
        public DateTime Granted = DateTime.MinValue;   // when this batch was given the lane
        public DateTime Seen = DateTime.UtcNow;        // when its phone last asked anything (a phone that went away does not get the lane)
        public bool Begun;                             // the phone has called Start at least once (the skip list is only taken before that)
        public readonly object SaveLock = new object();
        public long Total { get { long t = 0; foreach (BeamFile f in Files) if (f.State != "skipped" && f.State != "cancelled") t += f.Size; return t; } }
    }

    /// <summary>Counts bytes and tells how fast they are moving (over the last few seconds).</summary>
    internal sealed class BeamMeter
    {
        private readonly object sync = new object();
        private readonly Queue<long[]> samples = new Queue<long[]>();   // { ms, cumulative }
        private long total;
        /// <summary>6.8: the last time any byte was counted (the stall watchdog reads it).</summary>
        public DateTime LastAdd = DateTime.MinValue;
        public void Add(long n)
        {
            long now = Environment.TickCount;
            lock (sync) { total += n; LastAdd = DateTime.UtcNow; samples.Enqueue(new long[] { now, total }); while (samples.Count > 2 && now - samples.Peek()[0] > 6000) samples.Dequeue(); }
        }
        public long Total { get { lock (sync) return total; } }
        /// <summary>Bytes per second over the last ~3 seconds (0 when nothing moved for 3 s).</summary>
        public double Speed()
        {
            long now = Environment.TickCount;
            lock (sync)
            {
                long[] first = null, last = null;
                foreach (long[] s in samples) { if (now - s[0] > 3000) continue; if (first == null) first = s; last = s; }
                if (first == null || last == null || last[0] == first[0]) return 0;
                return (last[1] - first[1]) * 1000.0 / (last[0] - first[0]);
            }
        }
    }

    internal sealed class BeamResult
    {
        public int Code = 200; public string Error = ""; public string Json = "{\"ok\":true}"; public bool Close;
        public static BeamResult Fail(int code, string error) { return new BeamResult { Code = code, Error = error, Json = "{\"error\":" + Http.Json(error) + "}" }; }
        public static BeamResult Ok(string json) { return new BeamResult { Json = json }; }
    }

    internal sealed partial class BeamEngine
    {
        public const int ChunkSize = 8 * 1024 * 1024;
        public const int MaxChunk = 16 * 1024 * 1024;
        public const int MaxFiles = 2000;
        public const long MaxFileSize = 4L * 1024 * 1024 * 1024 * 1024;
        public const long SpaceMargin = 256L * 1024 * 1024;
        public const long NoteMaxSize = 8 * 1024;        // 7.6.3: a Quick Note is short text, not a file - this keeps "note" from being a way around the sort
        public const int MaxThumbs = 3;                  // 7.6.3: at most this many pictures shown on the "Allow these files?" question
        public const int MaxThumbBytes = 12 * 1024;      // 7.6.3: a small preview only - never the real photo
        public const int MaxRelDepth = 12;               // 7.6.3: Preserve Subfolders - a sent folder's own subfolders, at most this many levels deep
        public const int MaxRelPath = 220;                // 7.6.3: Preserve Subfolders - the full Inbox + subfolders path, left with room for the file's own name under Windows' 260-char limit

        private readonly object sync = new object();
        private readonly Dictionary<string, BeamBatch> batches = new Dictionary<string, BeamBatch>();
        private readonly string dir;                    // where beam.txt and the history live

        /// <summary>The protected folders (their paths): Beam never uses one as the Inbox and never sends a file out of one. Set by the agent.</summary>
        public Func<IEnumerable<string>> ProtectedPaths;
        /// <summary>Free bytes on the drive of a path, or -1 when it cannot be told. Replaceable by the tests.</summary>
        public Func<string, long> FreeSpace = DefaultFree;
        /// <summary>Called whenever something changes that other pages should notice (the server turns it into an event).</summary>
        public Action Changed;
        /// <summary>Writes one line (counts only, never a file name) into the sealed activity logs.</summary>
        public Action<string, string> Note;
        /// <summary>7.3.0: the files a phone has just delivered (full paths), for the Beam mover agent.</summary>
        public Action<List<string>> Received;

        public BeamEngine(string configDir) : this(configDir, ChunkSize) { }

        public BeamEngine(string configDir, int chunk) : this(configDir, chunk, TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(60)) { }

        /// <summary>The chunk size is given up front so that states remembered from before a restart are read with the same size (tests use small ones).
        /// 6.8: <paramref name="stallAfter"/> = a moving transfer with no byte for this long is stopped (the watchdog); <paramref name="grantAfter"/> = a batch given the lane whose phone does not start in this time loses its turn (the tests use short times).</summary>
        public BeamEngine(string configDir, int chunk, TimeSpan stallAfter, TimeSpan grantAfter)
        {
            dir = configDir; Chunk = chunk; StallAfter = stallAfter; GrantAfter = grantAfter;
            LoadConfig();
            if (Inbox.Length > 0) LoadStates();
            StartKeeper();
        }

        // ---------------- settings: beam.txt ----------------
        private bool enabled;
        private string inbox = "";
        private int gentle;                             // 0 off, 1 gentle (10 MB/s), 2 very gentle (4 MB/s)
        public bool Enabled { get { lock (sync) return enabled; } }
        public string Inbox { get { lock (sync) return inbox; } }
        public int Gentle { get { lock (sync) return gentle; } }
        private string ConfigFile { get { return Path.Combine(dir, "beam.txt"); } }
        private string HistoryFile { get { return Path.Combine(dir, "beam-history.tsv"); } }

        private void LoadConfig()
        {
            try
            {
                if (!File.Exists(ConfigFile)) return;
                foreach (string raw in File.ReadAllLines(ConfigFile, Encoding.UTF8))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = raw.Substring(0, eq).Trim().ToLowerInvariant(), v = raw.Substring(eq + 1).Trim();
                    if (k == "on") enabled = v == "1";
                    else if (k == "inbox") inbox = v;
                    else if (k == "gentle") { int g; if (int.TryParse(v, out g) && g >= 0 && g <= 2) gentle = g; }
                    else if (k == "queue") oneAtATime = v != "0";
                }
            }
            catch (System.Exception dx) { Diag.Note("Beam", dx); }
        }

        private void SaveConfig()
        {
            try
            {
                Directory.CreateDirectory(dir);
                string tmp = ConfigFile + ".tmp";
                File.WriteAllText(tmp, "on=" + (enabled ? "1" : "0") + "\r\ninbox=" + inbox + "\r\ngentle=" + gentle + "\r\nqueue=" + (oneAtATime ? "1" : "0") + "\r\n", Encoding.UTF8);
                if (File.Exists(ConfigFile)) File.Replace(tmp, ConfigFile, null);      // 6.8: replaced in one step - a power cut can never leave the settings missing
                else File.Move(tmp, ConfigFile);
            }
            catch (System.Exception dx) { Diag.Note("Beam", dx); }
        }

        /// <summary>The switch. Returns null or why it cannot be turned on (no usable Inbox yet).</summary>
        public string SetEnabled(bool on)
        {
            if (on)
            {
                string why = CheckInbox(Inbox);
                if (why != null) return why;
            }
            lock (sync) enabled = on;
            if (!on) PauseAllRunning("Beam was switched off on the laptop.");
            lock (sync) SaveConfig();
            Fire();
            return null;
        }

        public void SetGentle(int level)
        {
            if (level < 0 || level > 2) return;
            lock (sync) { gentle = level; SaveConfig(); }
            Fire();
        }

        /// <summary>Chooses the Inbox. Returns null, or why it was refused (a protected or system folder, not writable, unfinished transfers elsewhere).</summary>
        public string SetInbox(string path)
        {
            string why = CheckInbox(path);
            if (why != null) return why;
            string full = Path.GetFullPath(path).TrimEnd('\\');
            lock (sync)
            {
                foreach (BeamBatch b in batches.Values)
                    if (b.Dir == "up" && IsActive(b.State) && !string.Equals(b.Inbox, full, StringComparison.OrdinalIgnoreCase))
                        return "Some transfers are not finished. Finish or cancel them before choosing another Inbox.";
                inbox = full;
                SaveConfig();
            }
            LoadStates();
            Fire();
            return null;
        }

        /// <summary>Null when <paramref name="path"/> may be the Inbox, otherwise a plain sentence saying why not.</summary>
        public string CheckInbox(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "Choose an Inbox folder first.";
            string full;
            try { full = Path.GetFullPath(path).TrimEnd('\\'); } catch { return "That is not a folder path."; }
            if (full.Length < 4 || full.StartsWith("\\\\")) return "Choose a folder on this PC's own drive (not a drive's top and not a network share).";
            if (!Directory.Exists(full)) return "That folder does not exist.";
            // system and program places, and Velora's own folders
            foreach (Environment.SpecialFolder sf in new Environment.SpecialFolder[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.System, Environment.SpecialFolder.CommonApplicationData })
            {
                string p = Environment.GetFolderPath(sf);
                if (p.Length > 3 && (full.Equals(p.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) || full.StartsWith(p.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))) return "That is a system or program folder. Choose an ordinary folder.";
            }
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (profile.Length > 3 && full.Equals(profile.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return "Choose a folder inside your user folder, not the user folder itself.";
            try { if ((new DirectoryInfo(full).Attributes & FileAttributes.ReparsePoint) != 0) return "That folder is a link to somewhere else. Choose the real folder."; } catch (System.Exception dx) { Diag.Note("Beam", dx); }
            string prot = TouchesProtected(full);
            if (prot != null) return prot;
            // writable: really create and delete a small file
            try
            {
                string probe = Path.Combine(full, ".beam-test-" + Guid.NewGuid().ToString("N") + ".tmp");
                File.WriteAllBytes(probe, new byte[] { 1 });
                File.Delete(probe);
            }
            catch { return "Velora cannot write in that folder. Choose another one."; }
            return null;
        }

        /// <summary>Null when the path is clear of every protected folder; otherwise the reason (also when the list cannot be read: then nothing is allowed).</summary>
        public string TouchesProtected(string path)
        {
            Func<IEnumerable<string>> pp = ProtectedPaths;
            if (pp == null) return null;
            List<string> list;
            try { list = new List<string>(pp()); }
            catch { return "Velora is still starting and cannot tell yet which folders are protected. Try again in a moment."; }
            foreach (string p in list)
            {
                if (string.IsNullOrEmpty(p)) continue;
                try { if (PathCanon.IsInside(path, p) || PathCanon.IsInside(p, path)) return "That is, or lies next to, a protected folder. Beam never touches protected folders."; }
                catch { return "Velora could not compare it with a protected folder, so it refuses."; }
            }
            return null;
        }

        private static long DefaultFree(string path)
        {
            try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))).AvailableFreeSpace; } catch { return -1; }
        }

        public static bool IsActive(string state) { return state == "offered" || state == "asking" || state == "ready" || state == "queued" || state == "running" || state == "paused" || state == "interrupted"; }

        /// <summary>Every change ends here: first the lane is looked at again (6.8: the next waiting batch starts by itself), then the pages are told.</summary>
        private void Fire() { try { Pump(); } catch (System.Exception px) { Diag.Note("Beam.Pump", px); } Action a = Changed; if (a != null) { try { a(); } catch (System.Exception dx) { Diag.Note("Beam", dx); } } }

        // ---------------- where things live ----------------
        private static string PartDir(string inbox) { return Path.Combine(inbox, BeamNames.PartFolder); }
        private static string PartPath(BeamBatch b, BeamFile f) { return Path.Combine(PartDir(b.Inbox), b.Id + "-" + f.Index + ".part"); }
        private static string StatePath(BeamBatch b) { return Path.Combine(PartDir(b.Inbox), b.Id + ".state"); }

        // ---------------- finding batches ----------------
        private BeamBatch Find(string id, string device)
        {
            BeamBatch b;
            lock (sync)
            {
                if (id == null || !batches.TryGetValue(id, out b)) return null;
                if (device != null && b.Device != device && !(b.Dir == "down" && b.Device.Length == 0)) return null;   // another phone's batch does not exist for this phone
                if (device != null) b.Seen = DateTime.UtcNow;                                                       // 6.8: its phone is here
                return b;
            }
        }

        /// <summary>True while a transfer is really moving data: the phone gallery, music and Cast are paused for it.</summary>
        public bool Running { get { lock (sync) { if (!enabled) return false; foreach (BeamBatch b in batches.Values) if (b.State == "running") return true; return false; } } }

        /// <summary>6.8.11: a batch is running for a phone the filter accepts (per-way "busy": the Conductor asks it for the hotspot and the home way separately).</summary>
        public bool RunningWhere(Func<string, bool> deviceOk) { lock (sync) { if (!enabled) return false; foreach (BeamBatch b in batches.Values) if (b.State == "running" && deviceOk(b.Device ?? "")) return true; return false; } }

        /// <summary>6.8.11: the speed level that really applies to one phone: the owner's choice (0 off, 1 gentle 10 MB/s, 2 very gentle 4 MB/s), changed by the home Wi-Fi courtesy
        /// rule for a phone on the home way (the agent sets the filter; null = the owner's level for everyone, exactly as before).</summary>
        public Func<int, string, int> GentleFilter;
        public int EffectiveGentle(string device) { int g = Gentle; Func<int, string, int> f = GentleFilter; if (f == null) return g; try { int e = f(g, device ?? ""); return e < 0 || e > 2 ? g : e; } catch (Exception ex) { Diag.Note("Beam", ex); return g; } }

        /// <summary>The id of the batch that is running, or "".</summary>
        public string RunningId { get { lock (sync) { foreach (BeamBatch b in batches.Values) if (b.State == "running") return b.Id; return ""; } } }

        public bool AnyActive { get { lock (sync) { foreach (BeamBatch b in batches.Values) if (IsActive(b.State)) return true; return false; } } }

        // ---------------- phone -> laptop: prepare ----------------
        private readonly Dictionary<string, List<DateTime>> prepared = new Dictionary<string, List<DateTime>>();

        /// <summary>
        /// The phone's list: one file per line, "size TAB last-modified-ms TAB url-encoded name[TAB note][TAB thumbnail][TAB url-encoded subfolder]".
        /// The optional 4th field, exactly "note", marks a Quick Note (7.6.3): short text sent as a tiny file through this same pipeline, kept
        /// out of the kind-sorted folders (Beam.Sort.cs) and capped at NoteMaxSize regardless of the size the phone claims. The optional 6th
        /// field (7.6.3, Preserve Subfolders) is the folder the file was inside of on the phone when a whole folder was sent, e.g. "Trip/Day 1" -
        /// kept raw on BeamFile.Rel; Beam.Sort.cs decides, segment by segment, whether it can be trusted at all. Creates a batch waiting for the
        /// owner's answer.
        /// </summary>
        public BeamResult Prepare(string device, string deviceName, string listing, out BeamBatch made)
        {
            made = null;
            if (!Enabled) return Off();
            string why = CheckInbox(Inbox);
            if (why != null) return BeamResult.Fail(409, "The laptop's Inbox is not ready: " + why);
            lock (sync)
            {
                List<DateTime> times;
                if (!prepared.TryGetValue(device, out times)) prepared[device] = times = new List<DateTime>();
                times.RemoveAll(t => DateTime.UtcNow - t > TimeSpan.FromMinutes(1));
                if (times.Count >= 6) return BeamResult.Fail(429, "Too many transfers were started in a minute. Wait a little.");
                int open = 0;
                foreach (BeamBatch x in batches.Values) if (x.Device == device && x.Dir == "up" && IsActive(x.State)) open++;
                if (open >= 8) return BeamResult.Fail(429, "Finish or cancel the earlier transfers first.");
                times.Add(DateTime.UtcNow);
            }
            BeamBatch b = new BeamBatch { Id = Http.RandomHex(8), Dir = "up", Device = device, DeviceName = deviceName ?? "", Inbox = Path.GetFullPath(Inbox).TrimEnd('\\') };
            long total = 0; int thumbCount = 0;
            foreach (string raw in (listing ?? "").Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0) continue;
                string[] part = line.Split('\t');
                long size, mtime = 0;
                if (part.Length < 3 || !long.TryParse(part[0], out size) || size < 0 || size > MaxFileSize) return BeamResult.Fail(400, "One of the files has a size Velora cannot accept.");
                long.TryParse(part[1], out mtime);
                string name;
                try { name = Uri.UnescapeDataString(part[2]); } catch { name = ""; }
                bool isNote = part.Length >= 4 && part[3] == "note";
                if (isNote && size > NoteMaxSize) return BeamResult.Fail(400, "A quick note is too long.");
                if (b.Files.Count >= MaxFiles) return BeamResult.Fail(400, "At most " + MaxFiles + " files at a time.");
                BeamFile f = new BeamFile { Index = b.Files.Count, Size = size, Mtime = mtime, Name = BeamNames.Clean(name), IsNote = isNote };
                f.Held = !isNote && BeamNames.IsProgram(f.Name);       // a note is never a program file, whatever its name happens to be
                // 7.6.3 (Preserve Subfolders): an optional 6th field, the folder it was inside of on the phone when a whole folder was
                // sent ("Trip/Day 1") - kept raw here, exactly like the name; never trusted until Beam.Sort.cs's SafeSegments has checked it
                if (!isNote && part.Length >= 6 && part[5].Length > 0) { try { f.Rel = Uri.UnescapeDataString(part[5]); } catch { f.Rel = ""; } }
                f.Dup = ExistsAlready(b.Inbox, f);
                // 7.6.3 (Accept-Prompt Thumbnail Preview): an optional 5th field, a small picture the phone already made for this photo,
                // base64, shown on the "Allow these files?" question only - never a reason to refuse the batch if it is missing or bad,
                // and kept for at most the first few files so the question never grows heavy.
                if (!isNote && !f.Held && part.Length >= 5 && part[4].Length > 0 && thumbCount < MaxThumbs)
                {
                    try { byte[] raw2 = Convert.FromBase64String(part[4]); if (raw2.Length > 0 && raw2.Length <= MaxThumbBytes) { f.Thumb = raw2; thumbCount++; } }
                    catch { /* a bad thumbnail is simply left out */ }
                }
                total += size;
                b.Files.Add(f);
            }
            if (b.Files.Count == 0) return BeamResult.Fail(400, "No files were listed.");
            long free = FreeSpace(b.Inbox);
            if (free >= 0 && free < total + SpaceMargin)
                return BeamResult.Fail(507, "The laptop does not have enough free space: these files need " + Mb(total) + " and " + Mb(Math.Max(0, free - SpaceMargin)) + " can be used. Free some space on the laptop's drive.");
            made = b;
            lock (sync) { batches[b.Id] = b; }
            return BeamResult.Ok("{\"ok\":true}");
        }

        private static bool ExistsAlready(string inbox, BeamFile f)
        {
            try
            {
                List<string> folders = BeamSort.Names(f.Name);       // the Inbox, the Held folder and the folders of its kind
                folders.Add(""); folders.Add(BeamNames.HeldFolder);
                foreach (string d in folders)
                {
                    string p = Path.Combine(Path.Combine(inbox, d), f.Name);
                    if (File.Exists(p) && new FileInfo(p).Length == f.Size) return true;
                }
                return false;
            }
            catch { return false; }
        }

        public static string Mb(long bytes) { return (bytes / 1048576.0).ToString("#,##0", System.Globalization.CultureInfo.InvariantCulture) + " MB"; }

        private static BeamResult Off() { BeamResult r = BeamResult.Fail(403, "Beam is switched off on the laptop. Switch it on in Velora: Settings, Beam."); r.Json = "{\"error\":" + Http.Json(r.Error) + ",\"off\":true}"; return r; }

        /// <summary>The words of the question the owner answers on the laptop.</summary>
        public string QuestionText(BeamBatch b)
        {
            int n = 0, prog = 0; long total = 0;
            StringBuilder names = new StringBuilder();
            foreach (BeamFile f in b.Files) { n++; total += f.Size; if (f.Held) prog++; if (n <= 5) names.Append("\n  • ").Append(f.Name).Append("  (").Append(Mb(f.Size)).Append(')'); }
            StringBuilder t = new StringBuilder();
            t.Append("\"").Append(b.DeviceName.Length > 0 ? b.DeviceName : "A paired phone").Append("\" wants to send you ").Append(n == 1 ? "1 file" : n + " files").Append(" (").Append(Mb(total)).Append(") over the hotspot.");
            t.Append(names);
            if (n > 5) t.Append("\n  ... and ").Append(n - 5).Append(" more");
            t.Append("\n\nThey are saved in your Beam Inbox, each kind in its own folder:\n").Append(b.Inbox);
            if (prog > 0) t.Append("\n\n").Append(prog == 1 ? "1 program file is" : prog + " program files are").Append(" kept aside in \"").Append(BeamNames.HeldFolder).Append("\" until you OK ").Append(prog == 1 ? "it" : "them").Append(" in Velora.");
            return t.ToString();
        }

        /// <summary>Reads the owner's answer to a batch's question (once it has been given). Safe to call again and again. 6.8: every answer given so far is read at once, in the order it was given.</summary>
        private void ResolveApproval(BeamBatch b)
        {
            if (b.State != "asking" || b.Prompt == null) return;
            ResolveAll();
        }

        /// <summary>Gives a batch its question (the server calls the host with it). Without a host that can ask, the batch is refused.</summary>
        public void Asked(BeamBatch b, VeloraPrompt p, string error)
        {
            lock (sync)
            {
                if (error != null) { b.State = "refused"; b.Message = error; b.Finished = DateTime.UtcNow; }
                else b.Prompt = p;
            }
            if (error == null && p != null) { p.OnAnswered = ResolveAll; if (p.State != "waiting") ResolveAll(); }      // 6.8: the place in line is taken at the moment of the owner's Yes
            Fire();
        }

        /// <summary>7.6.3: the small previews (if any) for the batch this "Allow these files?" question belongs to, in file order.</summary>
        public List<byte[]> ThumbsFor(VeloraPrompt p)
        {
            List<byte[]> list = new List<byte[]>();
            if (p == null) return list;
            lock (sync)
            {
                foreach (BeamBatch x in batches.Values)
                {
                    if (!ReferenceEquals(x.Prompt, p)) continue;
                    foreach (BeamFile f in x.Files) if (f.Thumb != null) list.Add(f.Thumb);
                    break;
                }
            }
            return list;
        }

        // ---------------- phone -> laptop: start, status ----------------
        /// <summary>Phone: begin (or begin again) sending. <paramref name="skip"/> lists file numbers the phone chose to skip (only allowed before anything was sent).</summary>
        public BeamResult Start(string id, string device, string skip)
        {
            if (!Enabled) return Off();
            BeamBatch b = Find(id, device);
            if (b == null || b.Dir != "up") return BeamResult.Fail(404, "No such transfer.");
            ResolveApproval(b);
            lock (sync)
            {
                if (b.State == "asking") return BeamResult.Fail(409, "The laptop has not answered yet.");
                if (b.State == "refused") return BeamResult.Fail(403, b.Message.Length > 0 ? b.Message : "The laptop said no.");
                if (b.State == "cancelled" || b.State == "done" || b.State == "failed") return BeamResult.Fail(410, "This transfer is over.");
                string why = CheckInbox(b.Inbox);
                if (why != null) { return BeamResult.Fail(409, "The Inbox is not ready: " + why); }
                if (b.State == "ready" && !b.Begun)
                {
                    foreach (string sx in (skip ?? "").Split(','))
                    {
                        int i; if (!int.TryParse(sx, out i) || i < 0 || i >= b.Files.Count) continue;
                        b.Files[i].State = "skipped";
                    }
                }
                b.Begun = true;
                if (b.State != "running")
                {
                    // 6.8: with one lane the batch takes its place in line (the Pump below gives it the lane when it is free); without, it simply runs (the old way)
                    if (oneAtATime) Enter(b, b.State == "ready");
                    else { b.State = "running"; b.Message = ""; b.Updated = DateTime.UtcNow; if (b.StartedTicks == 0) b.StartedTicks = DateTime.UtcNow.Ticks; b.Granted = DateTime.UtcNow; }
                }
            }
            try { Directory.CreateDirectory(PartDir(b.Inbox)); HideDir(PartDir(b.Inbox)); } catch (System.Exception dx) { Diag.Note("Beam", dx); }
            // empty files have nothing to send: they are complete at once
            foreach (BeamFile f in b.Files) if (f.State == "pending" && f.Size == 0) CompleteEmpty(b, f);
            CheckFinished(b);
            Save(b);
            Pump();
            UpdateAwake();
            Fire();
            return BeamResult.Ok(StatusJsonOne(b, true));
        }

        private static void HideDir(string path)
        {
            try { File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.Hidden); } catch (System.Exception dx) { Diag.Note("Beam", dx); }
        }

        /// <summary>Phone: where is my batch (the resume point of every file)?</summary>
        public BeamResult Status(string id, string device)
        {
            if (!Enabled) return Off();
            BeamBatch b = Find(id, device);
            if (b == null) return BeamResult.Fail(404, "No such transfer.");
            ResolveApproval(b);
            return BeamResult.Ok(StatusJsonOne(b, true));
        }

        // ---------------- pause, resume, cancel ----------------
        /// <summary>Pause: any paired phone or the laptop may pause a running transfer (it frees the hotspot for the gallery). Nothing is lost.</summary>
        public BeamResult Pause(string id, string message)
        {
            BeamBatch b;
            lock (sync)
            {
                if (id == null || id.Length == 0) { PauseAllRunning(message); b = null; }
                else if (!batches.TryGetValue(id, out b)) return BeamResult.Fail(404, "No such transfer.");
                else if (b.State == "running" || b.State == "queued" || b.State == "interrupted") { b.State = "paused"; b.Message = message ?? "Paused."; b.Updated = DateTime.UtcNow; }
            }
            if (b != null) Save(b);
            UpdateAwake(); Fire();
            return BeamResult.Ok("{\"ok\":true}");
        }

        private void PauseAllRunning(string message)
        {
            List<BeamBatch> saved = new List<BeamBatch>();
            lock (sync)
                foreach (BeamBatch b in batches.Values)
                    if (b.State == "running" || b.State == "queued") { b.State = "paused"; b.Message = message ?? "Paused."; b.Updated = DateTime.UtcNow; saved.Add(b); }
            foreach (BeamBatch b in saved) Save(b);
        }

        /// <summary>Continue a paused or interrupted transfer. <paramref name="device"/> = null: the laptop.</summary>
        public BeamResult Resume(string id, string device)
        {
            if (!Enabled) return Off();
            BeamBatch b = Find(id, device);
            if (b == null) return BeamResult.Fail(404, "No such transfer.");
            lock (sync)
            {
                if (b.State == "running" || b.State == "queued") return BeamResult.Ok(StatusJsonOne(b, true));
                if (b.State != "paused" && b.State != "interrupted") return BeamResult.Fail(409, "This transfer cannot be continued.");
                if (b.Dir == "up")
                {
                    string why = CheckInbox(b.Inbox);
                    if (why != null) return BeamResult.Fail(409, "The Inbox is not ready: " + why);
                }
                if (oneAtATime) Enter(b, false);                // 6.8: a continued transfer goes to the BACK of the line (a new ticket)
                else { b.State = b.Dir == "up" ? "running" : "ready"; b.Message = ""; b.Updated = DateTime.UtcNow; b.Granted = DateTime.UtcNow; }
                if (b.StartedTicks == 0) b.StartedTicks = DateTime.UtcNow.Ticks;
            }
            if (b.Dir == "down") CheckFinishedDown(b);       // 6.5: every file may already be on the phone: then it is simply done
            Save(b); Pump(); UpdateAwake(); Fire();
            return BeamResult.Ok(StatusJsonOne(b, true));
        }

        /// <summary>Stop for good: the .part files and the state file are deleted. <paramref name="device"/> = null: the laptop (may cancel any); a phone may only cancel its own.</summary>
        public BeamResult Cancel(string id, string device)
        {
            BeamBatch b = Find(id, device);
            if (b == null) return BeamResult.Fail(404, "No such transfer.");
            if (b.Dir == "down" && device != null && b.Device != device) return BeamResult.Fail(403, "That is not your transfer.");
            lock (sync)
            {
                if (!IsActive(b.State)) return BeamResult.Ok("{\"ok\":true}");
                b.State = "cancelled"; b.Message = device == null ? "Cancelled on the laptop." : "Cancelled on the phone."; b.Finished = DateTime.UtcNow; b.Updated = DateTime.UtcNow;
                foreach (BeamFile f in b.Files) if (f.State == "pending" || f.State == "sending" || f.State == "verifying") f.State = "cancelled";
            }
            Cleanup(b);
            History(b, null, "cancelled");
            FinishNote(b);                     // 7.3.0: files that had already arrived still show in History and Activity
            UpdateAwake(); Fire();
            return BeamResult.Ok("{\"ok\":true}");
        }

        /// <summary>An unfinished batch the owner removes from the list, or a finished one: forgets it (and its leftovers).</summary>
        public BeamResult Forget(string id)
        {
            BeamBatch b;
            lock (sync) { if (!batches.TryGetValue(id ?? "", out b)) return BeamResult.Fail(404, "No such transfer."); }
            if (IsActive(b.State)) { Cancel(id, null); }
            lock (sync) batches.Remove(b.Id);
            Cleanup(b);
            Fire();
            return BeamResult.Ok("{\"ok\":true}");
        }

        private void Cleanup(BeamBatch b)
        {
            if (b.Dir != "up") return;
            // a chunk may still be arriving: wait a moment for it to notice the cancel, then remove what is left
            ThreadPool.QueueUserWorkItem(_ =>
            {
                for (int i = 0; i < 50; i++) { bool busy = false; lock (sync) foreach (BeamFile f in b.Files) if (f.Busy) busy = true; if (!busy) break; Thread.Sleep(100); }
                try { foreach (BeamFile f in b.Files) { string p = PartPath(b, f); if (File.Exists(p) && f.State != "done" && f.State != "held") File.Delete(p); } } catch (System.Exception dx) { Diag.Note("Beam", dx); }
                try { if (File.Exists(StatePath(b))) File.Delete(StatePath(b)); } catch (System.Exception dx) { Diag.Note("Beam", dx); }
            });
        }

        /// <summary>The connection broke (hotspot cut, phone gone): the transfer is "interrupted" - the phone continues by itself when it is back.</summary>
        internal void MarkInterrupted(BeamBatch b, string why)
        {
            lock (sync)
            {
                if (b.State != "running") return;                    // paused / cancelled / done stay as they are
                b.State = "interrupted"; b.Message = why; b.Updated = DateTime.UtcNow;
            }
            Save(b); UpdateAwake(); Fire();
        }

        // ---------------- the end of a batch ----------------
        private void CheckFinished(BeamBatch b)
        {
            bool all = true, any = false, failed = false;
            lock (sync)
            {
                if (b.State != "running" && b.State != "ready" && b.State != "queued" && b.State != "paused" && b.State != "interrupted") return;
                foreach (BeamFile f in b.Files)
                {
                    if (f.State == "done" || f.State == "held") any = true;
                    else if (f.State == "failed") failed = true;
                    else if (f.State != "skipped" && f.State != "cancelled") all = false;
                }
                if (!all) return;
                b.State = any || !failed ? "done" : "failed"; b.Finished = DateTime.UtcNow; b.Updated = DateTime.UtcNow;
                if (failed && any) b.Message = "Some files could not be saved.";
            }
            try { if (File.Exists(StatePath(b))) File.Delete(StatePath(b)); } catch (System.Exception dx) { Diag.Note("Beam", dx); }
            try { string pd = PartDir(b.Inbox); if (Directory.Exists(pd) && Directory.GetFileSystemEntries(pd).Length == 0) Directory.Delete(pd); } catch (System.Exception dx) { Diag.Note("Beam", dx); }
            FinishNote(b);
            UpdateAwake(); Fire();
        }

        private void FinishNote(BeamBatch b)
        {
            lock (sync) { if (b.Counted) return; b.Counted = true; }
            int n = 0; long bytes = 0;
            foreach (BeamFile f in b.Files) if (f.State == "done" || f.State == "held") { n++; bytes += f.Size; History(b, f, f.State); }
            Action<List<string>> received = Received;          // 7.3.0: the Beam mover agent
            if (received != null && n > 0 && b.Dir == "up")
            {
                List<string> saved = new List<string>();
                foreach (BeamFile f in b.Files) if (f.State == "done" && f.Saved.Length > 0) saved.Add(Path.Combine(Path.Combine(b.Inbox, f.Folder), f.Saved));
                try { if (saved.Count > 0) received(saved); }
                catch (System.Exception dx) { Diag.Note("Beam", dx); }
            }
            Action<string, string> note = Note;
            if (note != null && n > 0)
            {
                try { note("Beam: " + (b.Dir == "up" ? "received" : "sent") + " " + n + (n == 1 ? " file" : " files"), (b.Dir == "up" ? "Received " : "Sent ") + n + (n == 1 ? " file (" : " files (") + Mb(bytes) + ") " + (b.Dir == "up" ? "from" : "to") + " the paired phone \"" + b.DeviceName + "\" with Beam. File names are not recorded here."); }
                catch (System.Exception dx) { Diag.Note("Beam", dx); }
            }
        }

        // ---------------- a hash helper ----------------
        internal static string HexOf(byte[] b) { return Http.Hex(b); }
    }
}
