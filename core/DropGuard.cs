// SecureFolder - DropGuard.cs
// Watches the places files usually get dragged / sent to, so that items leaving a protected folder can be caught:
//   * every folder an Explorer tab is showing, plus one level of its sub-folders (dropping onto a folder icon)
//   * Desktop, Documents, Downloads, Pictures, Videos, Music (one level deep)
//   * the root of every USB / removable drive ("Send to > USB drive")
// It only reports arrivals; the agent decides (after the copy settles) whether they really came from a protected folder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace SecureFolder
{
    internal sealed class DropGuard : IDisposable
    {
        private readonly Dictionary<string, FileSystemWatcher> watchers = new Dictionary<string, FileSystemWatcher>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> fixedPlaces = new List<string>();
        private List<string> removable = new List<string>();
        private DateTime drivesChecked = DateTime.MinValue;

        /// <summary>Raised on a worker thread with the full path of something that just appeared in a watched place.</summary>
        public event Action<string> Arrived;

        public DropGuard()
        {
            Environment.SpecialFolder[] sfs = {
                Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory,
                Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures,
                Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.MyMusic };
            foreach (Environment.SpecialFolder sf in sfs)
            {
                string p = Environment.GetFolderPath(sf);
                if (!string.IsNullOrEmpty(p)) fixedPlaces.Add(p.TrimEnd('\\'));
            }
            string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            if (Directory.Exists(downloads)) fixedPlaces.Add(downloads);
        }

        /// <summary>Called with the folders all Explorer tabs are currently showing.</summary>
        public void Update(IEnumerable<string> tabFolders)
        {
            if (DateTime.UtcNow - drivesChecked > TimeSpan.FromSeconds(5))
            {
                drivesChecked = DateTime.UtcNow;
                List<string> r = new List<string>();
                try
                {
                    foreach (DriveInfo d in DriveInfo.GetDrives())
                        if (d.DriveType == DriveType.Removable && d.IsReady) r.Add(d.RootDirectory.FullName.TrimEnd('\\'));
                }
                catch (System.Exception dx) { Diag.Note("DropGuard", dx); }
                removable = r;
            }
            HashSet<string> want = new HashSet<string>(fixedPlaces, StringComparer.OrdinalIgnoreCase);
            foreach (string d in removable) want.Add(d);
            foreach (string t in tabFolders) if (!string.IsNullOrEmpty(t) && !t.StartsWith("::") && Directory.Exists(t)) want.Add(t.TrimEnd('\\'));

            List<string> drop = new List<string>();
            foreach (string k in watchers.Keys) if (!want.Contains(k)) drop.Add(k);
            foreach (string k in drop) { watchers[k].Dispose(); watchers.Remove(k); }
            foreach (string w in want)
            {
                if (watchers.ContainsKey(w)) continue;
                try
                {
                    string watchRoot = w;
                    bool driveRoot = w.Length <= 3;                     // "E:" - one level only, drives are busy
                    FileSystemWatcher fsw = new FileSystemWatcher(w.Length == 2 ? w + "\\" : w);
                    fsw.IncludeSubdirectories = !driveRoot;
                    fsw.InternalBufferSize = 32 * 1024;
                    fsw.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName;
                    fsw.Created += (s, e) => Raise(watchRoot, e.FullPath);
                    fsw.Renamed += (s, e) => Raise(watchRoot, e.FullPath);
                    fsw.EnableRaisingEvents = true;
                    watchers[w] = fsw;
                }
                catch (System.Exception dx) { Diag.Note("DropGuard", dx); }
            }
        }

        private void Raise(string watchRoot, string path)
        {
            // Only the watched folder itself and its direct sub-folders (cheap check, before any other work).
            if (path.Length <= watchRoot.Length + 1) return;
            string rel = path.Substring(watchRoot.TrimEnd('\\').Length + 1);
            int depth = 0;
            foreach (char c in rel) if (c == '\\' && ++depth > 1) return;
            Action<string> h = Arrived;
            if (h != null) ThreadPool.QueueUserWorkItem(_ => { try { h(path); } catch (System.Exception dx) { Diag.Note("DropGuard", dx); } });
        }

        public void Dispose()
        {
            foreach (FileSystemWatcher f in watchers.Values) f.Dispose();
            watchers.Clear();
        }
    }
}
