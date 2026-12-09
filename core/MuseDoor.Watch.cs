// SecureFolder - MuseDoor.Watch.cs
// Part of class MuseDoor (split from MuseDoor.cs for readability: the code is unchanged). 
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SecureFolder
{
    internal sealed partial class MuseDoor
    {
        // ---------------- live folder watching ----------------
        /// <summary>Rebuilds the gallery list the page reads (caller holds scanLock).</summary>
        /// <param name="announce">false = refresh the list quietly (the background warm-up every 60 photos): open pages and
        /// phones do NOT download the whole list again for it (gap 38: at 10,000 photos that was ~0.5 MB per screen every
        /// few seconds for minutes). Photos added / removed, favourites, and the END of a warm-up are announced.</param>
        private void Rebuild(bool announce = true) { if (announce) libVersion++; libraryJson = BuildLibrary(photos); }

        private void Tick(object _)
        {
            if (closed) return;
            try { CheckArrivals(null); CheckWatched(); } catch (Exception ex) { Program.Trace("muse tick failed: " + ex.Message); }
            if (resyncAt != DateTime.MinValue && DateTime.UtcNow >= resyncAt) { resyncAt = DateTime.MinValue; try { Resync(); } catch (Exception ex) { Program.Trace("muse resync failed: " + ex.Message); } }
        }

        private DateTime resyncAt = DateTime.MinValue;
        private int warming;                                               // 1 while a warm-up thread runs

        /// <summary>After lost change notices: every photo on disk that the gallery does not know joins it, every one gone leaves.</summary>
        private void Resync()
        {
            List<Photo> onDisk = new List<Photo>();
            HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> muses = new List<string>();
            foreach (string d in Directory.GetDirectories(root)) if (!Skip(d, Path.GetFileName(d)) && !HiddenSub(Path.GetFileName(d))) muses.Add(d);
            // only the PATHS first (cheap); a photo is read only when the gallery does not know it yet
            foreach (string d in muses) foreach (string f in Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories)) if (MuseOf(f) != null && Array.IndexOf(Exts, Path.GetExtension(f).ToLowerInvariant()) >= 0) paths.Add(f);
            foreach (string f in SafeFiles(root)) paths.Add(f);
            List<string> unknown;
            lock (scanLock) unknown = new List<string>(System.Linq.Enumerable.Where(paths, p => !byPath.ContainsKey(p)));
            foreach (string p in unknown) { if (closed) return; try { if ((File.GetAttributes(p) & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) != 0) continue; } catch { continue; } Add(p, MuseOf(p), onDisk); }
            lock (scanLock)
            {
                if (closed) return;
                bool changed = false;
                foreach (Photo x in onDisk) { if (byPath.ContainsKey(x.Path)) continue; photos.Add(x); byPath[x.Path] = photos.Count - 1; byKey[x.Key] = photos.Count - 1; changed = true; }
                foreach (string k in new List<string>(byPath.Keys))
                    if (!paths.Contains(k)) { int gi = byPath[k]; photos[gi].Gone = true; byPath.Remove(k); int ki; if (byKey.TryGetValue(photos[gi].Key, out ki) && ki == gi) byKey.Remove(photos[gi].Key); changed = true; }
                if (changed) Rebuild();
            }
            Program.Trace("muse resync: " + onDisk.Count + " added");
            WarmNew();
        }

        /// <summary>New photos get their small copy, colour and fingerprint in the background (one warm-up at a time).</summary>
        private void WarmNew()
        {
            if (closed || Interlocked.CompareExchange(ref warming, 1, 0) != 0) return;
            // photos that arrive while it runs are picked up by the next round (at most 3: a photo that cannot be read stays unread)
            // it starts 2 s later: the first screen (list, spotlight, the first cards) is answered before any background work
            Thread t = new Thread(() => { try { Thread.Sleep(2000); for (int round = 0; round < 3 && !closed && Warm() > 0; round++) { } if (store != null && !closed && !PageWaiting) store.TidyPack(); } finally { Interlocked.Exchange(ref warming, 0); } }) { IsBackground = true, Name = "GalleryWarm", Priority = ThreadPriority.Lowest };
            t.Start();
        }

        private void StartWatcher()
        {
            try
            {
                FileSystemWatcher w = new FileSystemWatcher(root);
                w.IncludeSubdirectories = true;
                w.InternalBufferSize = 64 * 1024;
                w.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size;
                FileSystemEventHandler on = (s, e) => Touched(e.FullPath);
                w.Created += on; w.Changed += on; w.Deleted += on;
                w.Renamed += (s, e) => { Touched(e.OldFullPath); Touched(e.FullPath); };
                // Velora (gap 37): too many changes at once (a big paste, antivirus touching every file) overflow Windows'
                // change list and some are LOST - those photos used to stay invisible until the folder was opened again.
                // Now the whole folder is compared with the gallery a moment later and every difference is applied.
                w.Error += (s, e) => { Program.Trace("muse watcher overflow: " + e.GetException().Message); resyncAt = DateTime.UtcNow.AddSeconds(3); };
                w.EnableRaisingEvents = true;
                watcher = w;
            }
            catch (Exception ex) { Program.Trace("muse watcher failed: " + ex.Message); }
        }

        private void Touched(string path)
        {
            if (closed || path == null) return;
            lock (touchLock) touched[path] = DateTime.UtcNow;
        }

        /// <summary>Which muse a path inside the folder belongs to, or null (the vault, the paste guard's holding area, hidden folders).</summary>
        private string MuseOf(string path)
        {
            if (!PathCanon.IsInside(path, root) || path.Length <= root.Length + 1) return null;
            if (LibraryStore.IsOurs(root, path)) return null;              // Velora's own cache
            string[] parts = path.Substring(root.Length + 1).Split('\\');
            foreach (string part in parts) if (part.StartsWith(".") || part.Equals(Vault.VaultName, StringComparison.OrdinalIgnoreCase)) return null;
            if (parts.Length == 1) return "Unsorted";
            string top = parts[0];
            return Skip(Path.Combine(root, top), top) || HiddenSub(top) ? null : top;   // 5.1.1: unticked subfolders stay out
        }

        /// <summary>
        /// Twice a second: everything the watcher saw that has been quiet for 4 s. New photos join their muse (a
        /// pasted item is set aside by the paste guard first, so it only joins once the Paste-in password let it in),
        /// removed ones leave, renamed/moved ones do both.
        /// </summary>
        private void CheckWatched()
        {
            List<string> ready = new List<string>();
            DateTime now = DateTime.UtcNow;
            lock (touchLock)
            {
                // 4 s of quiet: the paste guard sets new items aside after 1.5 s, so an item waiting for the Paste-in password is never shown
                foreach (KeyValuePair<string, DateTime> kv in touched) if (now - kv.Value > TimeSpan.FromSeconds(4)) ready.Add(kv.Key);
                foreach (string k in ready) touched.Remove(k);
            }
            if (ready.Count == 0) return;
            lock (scanLock) if (libraryJson == null) { lock (touchLock) foreach (string k in ready) touched[k] = now; return; }   // still reading the folder

            List<string> retry = new List<string>();
            List<Photo> found = new List<Photo>();
            List<string> gone = new List<string>();
            foreach (string p in ready)
            {
                if (File.Exists(p))
                {
                    if (Array.IndexOf(Exts, Path.GetExtension(p).ToLowerInvariant()) < 0) continue;
                    string muse = MuseOf(p);
                    if (muse == null) continue;
                    bool known; lock (scanLock) known = byPath.ContainsKey(p);
                    if (known) continue;
                    try { if ((File.GetAttributes(p) & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) != 0) continue; } catch { continue; }
                    if (Held(p)) { retry.Add(p); continue; }                   // still being written
                    Add(p, muse, found);
                }
                else if (Directory.Exists(p))
                {
                    string muse = MuseOf(Path.Combine(p, "x"));
                    if (muse == null) continue;
                    List<Photo> inside = new List<Photo>();
                    Collect(p, muse, inside);
                    lock (scanLock) foreach (Photo x in inside) if (!byPath.ContainsKey(x.Path)) found.Add(x);
                }
                else gone.Add(p);
            }
            lock (scanLock)
            {
                if (closed) return;
                bool changed = false;
                foreach (Photo x in found)
                {
                    if (byPath.ContainsKey(x.Path)) continue;
                    photos.Add(x); byPath[x.Path] = photos.Count - 1; byKey[x.Key] = photos.Count - 1; changed = true;
                }
                foreach (string g in gone)
                {
                    string prefix = g.TrimEnd('\\') + "\\";
                    foreach (string k in new List<string>(byPath.Keys))
                        if (k.Equals(g, StringComparison.OrdinalIgnoreCase) || k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        { int gi = byPath[k]; photos[gi].Gone = true; byPath.Remove(k); int ki; if (byKey.TryGetValue(photos[gi].Key, out ki) && ki == gi) byKey.Remove(photos[gi].Key); changed = true; }
                }
                if (changed) Rebuild();
            }
            if (found.Count > 0) WarmNew();                                // pasted photos get their copies too, as on a first visit
            if (retry.Count > 0) lock (touchLock) foreach (string k in retry) if (!touched.ContainsKey(k)) touched[k] = now;
        }
    }
}
