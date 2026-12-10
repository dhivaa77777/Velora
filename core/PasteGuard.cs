// SecureFolder - PasteGuard.cs
// Catches everything new that arrives anywhere inside a protected folder - paste, drag-drop, move, download,
// Save As, unzip, restore from Recycle Bin - and also a file being REPLACED by a copy from elsewhere.
//
// Order of events ("hold first, ask second"):
//   1. Arrivals are collected until the copy has finished (no file activity for a moment, so big copies are not broken).
//   2. Every new item is moved into the folder's hidden holding area (".sfpending") - it disappears from the folder.
//   3. Only then is the Paste-in password window shown. Allow -> items go back. Reject -> items are deleted.
//
// Things that are NOT treated as new: renaming inside the folder, moving items between the folder's own
// sub-folders (detected by the instant remove+add pair Windows reports for a move), and editors' "safe save"
// (write a temp file, rename it over the original). Temp-looking names are NOT a way around the check: a
// "temp" item that is still there and no longer being written after 15 seconds is treated as new.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace SecureFolder
{
    internal sealed class HeldItem
    {
        public string Original;     // where it arrived
        public string Id;           // id in the holding area (null if it could not be held)
        public bool Replaced;       // it overwrote an existing file
    }

    internal sealed class PasteGuard : IDisposable
    {
        public const string PendingName = ".sfpending";

        private readonly string root;
        private readonly Vault vault;
        private readonly HoldingArea hold;
        private readonly FileSystemWatcher fsw;
        private readonly object sync = new object();
        private readonly Timer timer;

        private readonly List<string> pending = new List<string>();
        private readonly Dictionary<string, DateTime> activity = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> holdAttempts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> replaced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> ignored = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> removedPaths = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, KeyValuePair<string, DateTime>> removedNames = new Dictionary<string, KeyValuePair<string, DateTime>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> tempSeen = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> recentlyAllowed = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private DateTime overflowAt = DateTime.MinValue;
        private bool restoredSent;

        private static readonly TimeSpan MoveWindow = TimeSpan.FromSeconds(1);      // remove+add pair of an internal move
        private static readonly TimeSpan SafeSaveWindow = TimeSpan.FromSeconds(3);  // editor: original replaced by temp file
        private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(1.5);         // copy finished
        private static readonly TimeSpan TempGrace = TimeSpan.FromSeconds(15);      // temp names get this long, then count

        /// <summary>Raised (on a worker thread) with items that are now held and need a Paste-in decision.</summary>
        public event Action<List<HeldItem>> Batch;


        public PasteGuard(Vault v)
        {
            vault = v;
            root = v.Root;
            hold = new HoldingArea(Path.Combine(root, PendingName));
            hold.Touching = Ignore;
            fsw = new FileSystemWatcher(root);
            fsw.IncludeSubdirectories = true;
            fsw.InternalBufferSize = 64 * 1024;
            fsw.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size;
            fsw.Created += (s, e) => Safe(() => Added(e.FullPath, false));
            fsw.Renamed += (s, e) => Safe(() => OnRenamed(e.OldFullPath, e.FullPath));
            fsw.Deleted += (s, e) => Safe(() => OnDeleted(e.FullPath));
            fsw.Changed += (s, e) => Safe(() => OnChanged(e.FullPath));
            fsw.Error += (s, e) => Safe(OnOverflow);
            timer = new Timer(_ => Safe(Tick), null, Timeout.Infinite, Timeout.Infinite);
        }

        public HoldingArea Hold { get { return hold; } }

        private static void Safe(Action a) { try { a(); } catch (System.Exception dx) { Diag.Note("PasteGuard", dx); } }

        public void Start()
        {
            fsw.EnableRaisingEvents = true;
            timer.Change(500, 500);
        }

        // ---------------- bookkeeping ----------------
        /// <summary>Paths SecureFolder itself is about to create/move/delete are ignored for a few seconds.</summary>
        public void Ignore(string path)
        {
            lock (sync)
            {
                ignored[path] = DateTime.UtcNow.AddSeconds(4);
                pending.RemoveAll(p => IsUnder(p, path));      // may already be waiting (event came first)
            }
        }

        /// <summary>
        /// One-shot: an ignore entry covers exactly the one add/remove event our own move causes, then it is used up,
        /// so pasting the same name again right afterwards is still caught.
        /// </summary>
        private bool IsIgnored(string path, bool consume)
        {
            DateTime exp;
            if (!ignored.TryGetValue(path, out exp)) return false;
            if (exp <= DateTime.UtcNow) { ignored.Remove(path); return false; }
            if (consume) ignored.Remove(path);
            return true;
        }

        private bool IsIgnored(string path) { return IsIgnored(path, false); }

        private bool IsOurs(string path)
        {
            return vault.IsVaultPath(path) || hold.Contains(path) || LibraryStore.IsOurs(root, path);   // .velora = Velora's own cache
        }

        private static bool IsUnder(string path, string parent)
        {
            return ExplorerMonitor.IsInside(path, parent);
        }

        internal static bool IsTempName(string name)
        {
            string n = name.ToLowerInvariant();
            return n.StartsWith("~") || n.StartsWith(".~lock") || n.EndsWith(".tmp") || n.EndsWith(".crdownload")
                || n.EndsWith(".part") || n.EndsWith(".partial") || n.EndsWith(".download")
                || n == "desktop.ini" || n == "thumbs.db";
        }

        /// <summary>Real lock/system files are tiny; anything bigger with such a name is treated like any other file.</summary>
        private static bool IsHarmlessSystemFile(string path)
        {
            try
            {
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists) return false;
                string n = fi.Name.ToLowerInvariant();
                if (n.StartsWith("~$") || n.StartsWith(".~lock")) return fi.Length < 4096;
                if (n == "desktop.ini" || n == "thumbs.db") return fi.Length < 64 * 1024;
                return false;
            }
            catch { return false; }
        }

        private static bool BeingWritten(string path)
        {
            if (!File.Exists(path)) return false;
            try { using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) return false; }
            catch (IOException) { return true; }               // someone has it open for writing
            catch { return false; }
        }

        private void Touch(string path)
        {
            foreach (string p in pending) if (IsUnder(path, p)) { activity[p] = DateTime.UtcNow; return; }
        }

        // ---------------- watcher events ----------------
        /// <param name="gone">True for a real removal (delete / moved away); false for a rename (the item is still here).</param>
        private void RecordRemoved(string path, bool gone)
        {
            if (IsIgnored(path, true)) return;
            DateTime now = DateTime.UtcNow;
            removedPaths[path] = now;
            if (gone) removedNames[Path.GetFileName(path)] = new KeyValuePair<string, DateTime>(path, now);
        }

        /// <summary>A moved item keeps its original creation date; a fresh copy gets "now".</summary>
        private static bool CreatedBefore(string path, DateTime limitUtc)
        {
            try { return (Directory.Exists(path) ? Directory.GetCreationTimeUtc(path) : File.GetCreationTimeUtc(path)) < limitUtc; }
            catch { return false; }
        }

        private void OnDeleted(string path)
        {
            if (IsOurs(path)) return;
            lock (sync)
            {
                RecordRemoved(path, true);
                tempSeen.Remove(path);
                pending.RemoveAll(p => IsUnder(p, path));   // it vanished before we could hold it
            }
        }

        private void OnRenamed(string oldPath, string newPath)
        {
            if (IsOurs(newPath)) return;
            bool oldInside = IsUnder(oldPath, root) && !IsOurs(oldPath);
            if (!oldInside) { Added(newPath, false); return; }
            lock (sync)
            {
                RecordRemoved(oldPath, false);
                tempSeen.Remove(oldPath);
                string oldName = Path.GetFileName(oldPath), newName = Path.GetFileName(newPath);
                // A pending item that gets renamed keeps being pending under its new name.
                for (int i = 0; i < pending.Count; i++)
                    if (IsUnder(pending[i], oldPath))
                    {
                        string np = newPath + pending[i].Substring(oldPath.Length);
                        activity[np] = DateTime.UtcNow;
                        pending[i] = np;
                        return;
                    }
                if (IsTempName(oldName) && !IsTempName(newName))
                {
                    // Temp file became a real file: an editor's "safe save" over an existing file is fine,
                    // anything else (finished download, renamed-in content) is new.
                    DateTime when;
                    if (removedPaths.TryGetValue(newPath, out when) && DateTime.UtcNow - when < SafeSaveWindow) return;
                }
                else
                {
                    if (IsTempName(newName)) tempSeen[newPath] = DateTime.UtcNow;
                    return;                                      // an ordinary rename of an existing item
                }
            }
            Added(newPath, false);
        }

        private void OnChanged(string path)
        {
            if (IsOurs(path)) return;
            DateTime now = DateTime.UtcNow;
            lock (sync)
            {
                foreach (string p in pending) if (IsUnder(path, p)) { activity[p] = now; return; }
                if (IsIgnored(path) || tempSeen.ContainsKey(path)) return;
                DateTime allowed;
                if (recentlyAllowed.TryGetValue(path, out allowed) && allowed > now) return;
            }
            // A file's content was replaced by a COPY (copies keep their old "modified" date; real edits get "now").
            try
            {
                if (!File.Exists(path) || IsTempName(Path.GetFileName(path))) return;
                DateTime lwt = File.GetLastWriteTimeUtc(path);
                if (lwt < now.AddMinutes(-2)) Added(path, true);
            }
            catch (System.Exception dx) { Diag.Note("PasteGuard", dx); }
        }

        private void OnOverflow()
        {
            // Windows dropped events (huge burst). Re-scan for anything created in the last few minutes.
            try { fsw.EnableRaisingEvents = false; fsw.EnableRaisingEvents = true; } catch (System.Exception dx) { Diag.Note("PasteGuard", dx); }
            DateTime since = (overflowAt > DateTime.UtcNow.AddMinutes(-5) ? overflowAt : DateTime.UtcNow).AddMinutes(-3);
            overflowAt = DateTime.UtcNow;
            ThreadPool.QueueUserWorkItem(_ => Safe(() =>
            {
                // Folder by folder: the vault and holding area deny listing on purpose (one recursive search would stop there).
                Queue<string> dirs = new Queue<string>();
                dirs.Enqueue(root);
                while (dirs.Count > 0)
                {
                    string d = dirs.Dequeue();
                    try
                    {
                        foreach (string p in Directory.EnumerateFileSystemEntries(d))
                        {
                            if (IsOurs(p)) continue;
                            bool isDir = Directory.Exists(p);
                            try { if ((isDir ? Directory.GetCreationTimeUtc(p) : File.GetCreationTimeUtc(p)) >= since) { Added(p, false); continue; } } catch (System.Exception dx) { Diag.Note("PasteGuard", dx); }
                            if (isDir && (File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0) dirs.Enqueue(p);
                        }
                    }
                    catch (System.Exception dx) { Diag.Note("PasteGuard", dx); }
                }
            }));
        }

        /// <summary>
        /// Called right before the folder locks: hold everything still waiting (even if it has not gone quiet, and
        /// temp-named items too), so nothing new can slip into the vault without a Paste-in decision.
        /// </summary>
        public void HoldNow()
        {
            List<string> temps;
            lock (sync)
            {
                foreach (string p in new List<string>(pending)) activity[p] = DateTime.MinValue;
                temps = new List<string>(tempSeen.Keys);
            }
            foreach (string t in temps)
            {
                if ((!File.Exists(t) && !Directory.Exists(t)) || IsHarmlessSystemFile(t)) { lock (sync) tempSeen.Remove(t); continue; }
                lock (sync) tempSeen.Remove(t);
                AddPromoted(t);
            }
            Tick();
        }

        private void Added(string path, bool isReplace)
        {
            if (IsOurs(path)) return;
            string name = Path.GetFileName(path);
            DateTime now = DateTime.UtcNow;
            lock (sync)
            {
                if (IsIgnored(path, true)) return;
                DateTime allowed;
                if (isReplace && recentlyAllowed.TryGetValue(path, out allowed) && allowed > now) return;

                if (!isReplace && IsTempName(name)) { if (!tempSeen.ContainsKey(path)) tempSeen[path] = now; return; }

                if (!isReplace)
                {
                    // Moving your own item between the folder's sub-folders: Windows reports remove+add together.
                    KeyValuePair<string, DateTime> rem;
                    if (removedNames.TryGetValue(name, out rem) && now - rem.Value < MoveWindow
                        && IsUnder(rem.Key, root) && !string.Equals(rem.Key, path, StringComparison.OrdinalIgnoreCase)
                        && CreatedBefore(path, now.AddSeconds(-10))) return;
                }

                foreach (string p in pending) if (IsUnder(path, p)) { activity[p] = now; return; }
                pending.RemoveAll(p => IsUnder(p, path));
                pending.Add(path);
                activity[path] = now;
                if (isReplace) replaced.Add(path);
            }
        }

        // ---------------- timer: temp names, holding, batching ----------------
        private int ticking;

        private void Tick()
        {
            if (Interlocked.Exchange(ref ticking, 1) == 1) return;     // never run two ticks at once
            try { TickCore(); }
            finally { Interlocked.Exchange(ref ticking, 0); }
        }

        private void TickCore()
        {
            DateTime now = DateTime.UtcNow;
            List<string> promote = new List<string>();
            lock (sync)
            {
                foreach (string k in new List<string>(ignored.Keys)) if (ignored[k] < now) ignored.Remove(k);
                foreach (string k in new List<string>(recentlyAllowed.Keys)) if (recentlyAllowed[k] < now) recentlyAllowed.Remove(k);
                foreach (string k in new List<string>(removedPaths.Keys)) if (now - removedPaths[k] > TimeSpan.FromSeconds(30)) removedPaths.Remove(k);
                foreach (string k in new List<string>(removedNames.Keys)) if (now - removedNames[k].Value > TimeSpan.FromSeconds(30)) removedNames.Remove(k);
                foreach (KeyValuePair<string, DateTime> t in new List<KeyValuePair<string, DateTime>>(tempSeen))
                    if (now - t.Value > TempGrace) promote.Add(t.Key);
            }
            // Temp-named items still sitting there and not being written: treat as new (unless they are real tiny lock files).
            foreach (string p in promote)
            {
                bool exists = File.Exists(p) || Directory.Exists(p);
                if (!exists || IsHarmlessSystemFile(p)) { lock (sync) tempSeen.Remove(p); continue; }
                if (BeingWritten(p)) { lock (sync) tempSeen[p] = now.AddSeconds(-10); continue; }   // still downloading - look again soon
                lock (sync) tempSeen.Remove(p);
                AddPromoted(p);
            }

            // Hold everything that has gone quiet, then hand the batch over.
            List<string> ready = new List<string>();
            lock (sync)
            {
                if (pending.Count == 0) { SendRestoredOnce(); return; }
                foreach (string p in pending) { DateTime a; if (!activity.TryGetValue(p, out a) || now - a >= Quiet) ready.Add(p); }
                if (ready.Count != pending.Count) return;          // wait until the whole paste has finished
            }
            List<HeldItem> batch = new List<HeldItem>();
            foreach (string p in ready)
            {
                if (!File.Exists(p) && !Directory.Exists(p)) { lock (sync) pending.Remove(p); continue; }
                Ignore(p);
                string id = hold.Put(p);
                lock (sync)
                {
                    if (id == null)
                    {
                        int n; holdAttempts.TryGetValue(p, out n); holdAttempts[p] = ++n;
                        if (n < 20) { pending.Add(p); activity[p] = now; continue; }   // still in use - try again shortly
                    }
                    holdAttempts.Remove(p);
                    HeldItem h = new HeldItem();
                    h.Original = p; h.Id = id; h.Replaced = replaced.Remove(p);
                    batch.Add(h);
                }
            }
            lock (sync) pending.RemoveAll(p => batch.Exists(b => b.Original.Equals(p, StringComparison.OrdinalIgnoreCase)));
            if (batch.Count > 0) { Action<List<HeldItem>> h = Batch; if (h != null) h(batch); }
        }

        private void AddPromoted(string p)
        {
            lock (sync)
            {
                foreach (string q in pending) if (IsUnder(p, q)) return;
                pending.Add(p);
                activity[p] = DateTime.MinValue;
            }
        }

        /// <summary>Items left in the holding area from before (e.g. SecureFolder was stopped mid-question) are asked about again.</summary>
        private void SendRestoredOnce()
        {
            if (restoredSent) return;
            restoredSent = true;
            Dictionary<string, string> left = hold.Snapshot();
            if (left.Count == 0) return;
            List<HeldItem> batch = new List<HeldItem>();
            foreach (KeyValuePair<string, string> kv in left) { HeldItem h = new HeldItem(); h.Id = kv.Key; h.Original = kv.Value; batch.Add(h); }
            ThreadPool.QueueUserWorkItem(_ => { Action<List<HeldItem>> b = Batch; if (b != null) b(batch); });
        }

        // ---------------- decisions ----------------
        /// <summary>Puts allowed items back in the folder.</summary>
        public void Allow(List<HeldItem> items)
        {
            foreach (HeldItem h in items)
            {
                string at = h.Original;
                if (h.Id != null)
                {
                    try { at = hold.Release(h.Id) ?? h.Original; } catch (System.Exception dx) { Diag.Note("PasteGuard", dx); }
                }
                lock (sync) recentlyAllowed[at] = DateTime.UtcNow.AddSeconds(30);
            }
        }

        /// <summary>Velora 4.2 (gap 44): a "rejected" item is NEVER deleted - it is put back where it was.</summary>
        public void Reject(List<HeldItem> items)
        {
            foreach (HeldItem h in items)
            {
                HeldItem x = h;
                if (x.Id != null) ThreadPool.QueueUserWorkItem(_ => Safe(() => hold.Release(x.Id)));
            }
        }

        /// <summary>If an item with this name left the folder within <paramref name="window"/>, returns where it was.</summary>
        public string RecentlyRemoved(string name, TimeSpan window)
        {
            lock (sync)
            {
                KeyValuePair<string, DateTime> r;
                if (removedNames.TryGetValue(name, out r) && DateTime.UtcNow - r.Value < window) return r.Key;
                return null;
            }
        }

        public void Dispose()
        {
            fsw.EnableRaisingEvents = false;
            fsw.Dispose();
            timer.Dispose();
        }
    }

    internal static class Remover
    {
        /// <summary>
        /// Velora 4.4 (gap 50): true only for places that are Velora's own working areas (the holding area, the outbox, the
        /// library cache, the vault). Nothing else - above all nothing of the owner's - may ever be deleted by Velora.
        /// </summary>
        public static bool IsVeloraOwn(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string p;
            try { p = Path.GetFullPath(path); } catch { return false; }
            string[] own = { "\\.sfpending\\", "\\.sfoutbox\\", "\\.velora\\", "\\.sfvault\\" };
            foreach (string o in own) if ((p + "\\").IndexOf(o, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            try { if (p.StartsWith(Path.Combine(Program.UserDir, "outbox") + "\\", StringComparison.OrdinalIgnoreCase)) return true; } catch (System.Exception dx) { Diag.Note("PasteGuard", dx); }
            return false;
        }

        /// <summary>Deletes a file or folder inside Velora's own working areas, retrying while it is still in use. Anywhere else it does NOTHING.</summary>
        public static void DeleteWithRetry(string path, int attempts)
        {
            if (!IsVeloraOwn(path)) { Program.Trace("SAFETY: refused to delete outside Velora's own folders: " + path); return; }
            for (int i = 0; i < attempts; i++)
            {
                try
                {
                    if (Directory.Exists(path)) { ClearAttributes(new DirectoryInfo(path)); Directory.Delete(path, true); }
                    else if (File.Exists(path)) { File.SetAttributes(path, FileAttributes.Normal); File.Delete(path); }
                    if (!Directory.Exists(path) && !File.Exists(path)) return;
                }
                catch (System.Exception dx) { Diag.Note("PasteGuard", dx); }
                Thread.Sleep(1000);
            }
        }

        private static void ClearAttributes(DirectoryInfo d)
        {
            try
            {
                foreach (FileSystemInfo f in d.EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
                    if ((f.Attributes & (FileAttributes.ReadOnly | FileAttributes.System | FileAttributes.Hidden)) != 0)
                        f.Attributes = (f is DirectoryInfo) ? FileAttributes.Directory : FileAttributes.Normal;
                d.Attributes = FileAttributes.Directory;
            }
            catch (System.Exception dx) { Diag.Note("PasteGuard", dx); }
        }
    }
}
