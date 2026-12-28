// Velora - ArrivalLog.cs (7.1.1): WHAT WAS PUT INTO AN OPEN FOLDER, for Activity.
// Since 4.2 a folder that is open is a normal folder: nothing is asked when files are pasted, dragged, saved or downloaded into it, and so
// nothing was written down either. The owner expects Activity to say what arrived, so while a folder is open the agent listens for new
// items and writes ONE line per burst ("12 items added", the names inside the entry). It only reads names; it never moves, holds, asks or
// deletes anything, and the list goes into the folder's own sealed log (read after its Open password).
// Not new, so not listed: hidden bookkeeping (.velora), half-finished downloads, temporary files, a file that was moved or renamed inside
// the folder, and a document that was only saved again.
using System;
using System.Collections.Generic;
using System.IO;

namespace SecureFolder
{
    /// <summary>7.3.0: which items on the clipboard were copied or cut from an open folder. Only names are read.</summary>
    internal sealed class CopyNote
    {
        private const int SameSeconds = 5;           // Windows may announce one Copy more than once
        private string last = "";
        private DateTime at;

        public bool Fresh(List<string> files, bool cut, DateTime now)
        {
            string key = (cut ? "x|" : "c|") + string.Join("|", files.ToArray());
            bool same = key.Equals(last, StringComparison.OrdinalIgnoreCase) && (now - at).TotalSeconds < SameSeconds;
            last = key; at = now;
            return !same;
        }

        /// <summary>The copied items that are inside this folder (or are the folder itself). Velora's own hidden files never count.</summary>
        public static List<string> Inside(string root, List<string> files)
        {
            string r = root.TrimEnd('\\');
            return files.FindAll(p => p != null && (p.TrimEnd('\\').Equals(r, StringComparison.OrdinalIgnoreCase)
                || (p.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase) && !ArrivalLog.Ignored(r, p))));
        }
    }

    internal sealed class ArrivalLog : IDisposable
    {
        public const int QuietSeconds = 5, MaxWaitSeconds = 60, MaxPending = 2000;
        private const int RecentSeconds = 10;

        private readonly string root;
        private readonly object sync = new object();
        private readonly List<string> pending = new List<string>();
        private readonly Dictionary<string, DateTime> gonePath = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);   // names that just left (a save)
        private readonly Dictionary<string, DateTime> goneName = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);   // file names that just left (a move)
        private DateTime first, last;
        private FileSystemWatcher watcher;

        public ArrivalLog(string root) { this.root = root.TrimEnd('\\'); }

        /// <summary>Starts listening. False = Windows would not watch this folder (nothing else is affected).</summary>
        public bool Start()
        {
            try
            {
                FileSystemWatcher w = new FileSystemWatcher(root.Length == 2 ? root + "\\" : root);
                w.IncludeSubdirectories = true;
                w.InternalBufferSize = 64 * 1024;
                w.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName;
                w.Created += (s, e) => Created(e.FullPath, DateTime.UtcNow);
                w.Deleted += (s, e) => Deleted(e.FullPath, DateTime.UtcNow);
                w.Renamed += (s, e) => Renamed(e.OldFullPath, e.FullPath, DateTime.UtcNow);
                w.Error += (s, e) => Diag.Note("ArrivalLog", e.GetException());
                w.EnableRaisingEvents = true;
                watcher = w;
                return true;
            }
            catch (Exception ex) { Diag.Note("ArrivalLog", ex); return false; }
        }

        public void Dispose()
        {
            FileSystemWatcher w = watcher; watcher = null;
            if (w != null) try { w.EnableRaisingEvents = false; w.Dispose(); } catch (Exception ex) { Diag.Note("ArrivalLog", ex); }
        }

        /// <summary>Hidden bookkeeping, temporary and half-downloaded files are never an "item you added".</summary>
        internal static bool Ignored(string root, string path)
        {
            if (string.IsNullOrEmpty(path) || path.Length <= root.Length + 1) return true;
            string[] parts = path.Substring(root.Length + 1).Split('\\');
            foreach (string p in parts) if (p.Length == 0 || p[0] == '.' || p[0] == '$') return true;
            string name = parts[parts.Length - 1].ToLowerInvariant();
            if (name[0] == '~' || name == "desktop.ini" || name == "thumbs.db") return true;
            foreach (string end in new[] { ".tmp", ".crdownload", ".part", ".partial", ".download" }) if (name.EndsWith(end, StringComparison.Ordinal)) return true;
            return false;
        }

        private static bool Recent(Dictionary<string, DateTime> d, string key, DateTime now)
        {
            DateTime at;
            return d.TryGetValue(key, out at) && (now - at).TotalSeconds <= RecentSeconds;
        }

        private void Add(string path, DateTime now)
        {
            if (pending.Count >= MaxPending) { last = now; return; }
            if (pending.Exists(p => p.Equals(path, StringComparison.OrdinalIgnoreCase))) return;
            if (pending.Count == 0) first = now;
            pending.Add(path); last = now;
        }

        internal void Created(string path, DateTime now)
        {
            if (Ignored(root, path)) return;
            lock (sync)
            {
                if (Recent(gonePath, path, now) || Recent(goneName, Path.GetFileName(path), now)) return;       // saved again, or moved inside the folder
                Add(path, now);
            }
        }

        internal void Deleted(string path, DateTime now)
        {
            if (Ignored(root, path)) return;
            lock (sync)
            {
                if (gonePath.Count > MaxPending) { gonePath.Clear(); goneName.Clear(); }
                if (pending.RemoveAll(p => p.Equals(path, StringComparison.OrdinalIgnoreCase)) == 0) { gonePath[path] = now; goneName[Path.GetFileName(path)] = now; }
            }
        }

        internal void Renamed(string oldPath, string path, DateTime now)
        {
            lock (sync)
            {
                int i = pending.FindIndex(p => p.Equals(oldPath, StringComparison.OrdinalIgnoreCase));
                if (i >= 0) { if (Ignored(root, path)) pending.RemoveAt(i); else { pending[i] = path; last = now; } return; }       // "New folder" given its name
                if (!Ignored(root, oldPath)) { gonePath[oldPath] = now; return; }                                                  // renaming something that was already there
                if (!Ignored(root, path) && !Recent(gonePath, path, now)) Add(path, now);                                          // a download or a paste finishing under its real name
            }
        }

        /// <summary>The items to write down now: after a quiet moment (or a long burst), or at once when the folder is closing. Empty = nothing yet.</summary>
        public List<string> Take(DateTime now, bool closing)
        {
            lock (sync)
            {
                List<string> r = new List<string>();
                if (pending.Count == 0) return r;
                if (!closing && (now - last).TotalSeconds < QuietSeconds && (now - first).TotalSeconds < MaxWaitSeconds) return r;
                foreach (string p in pending)
                {
                    // a folder that arrived is listed once; what is inside it belongs to that one line
                    if (pending.Exists(q => p.Length > q.Length && p.StartsWith(q + "\\", StringComparison.OrdinalIgnoreCase))) continue;
                    r.Add(p);
                }
                pending.Clear();
                return r;
            }
        }
    }
}
