// SecureFolder - MuseDoor.Library.cs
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
        // ---------------- folder scan ----------------
        private void Scan()
        {
            List<Photo> found = new List<Photo>();
            try
            {
                List<string> muses = new List<string>();
                foreach (string d in Directory.GetDirectories(root))
                {
                    string n = Path.GetFileName(d);
                    if (Skip(d, n) || HiddenSub(n)) continue;                  // 5.1.1: a subfolder unticked in Settings > Gallery folders
                    muses.Add(d);
                }
                muses.Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string d in muses) { if (closed) return; Collect(d, Path.GetFileName(d), found); }
                // loose photos in the folder itself
                foreach (string f in SafeFiles(root)) { if (closed) return; Add(f, "Unsorted", found); }
            }
            catch (Exception ex) { Program.Trace("muse scan failed: " + ex.Message); }
            lock (scanLock)
            {
                if (closed) return;
                photos = found;
                byPath.Clear(); byKey.Clear();
                for (int i = 0; i < found.Count; i++) { byPath[found[i].Path] = i; byKey[found[i].Key] = i; }
                Rebuild();
            }
            // 5.1.1: while a subfolder is left out of the gallery (Settings > Gallery folders) its photos are NOT gone - the
            // tidy-up waits, so their copies and details (hearts, colours) are still there when the subfolder is ticked again
            if (store != null && hiddenSubs.Count == 0)
            {
                store.Keep(found.ConvertAll(p => p.Rel));
                store.PruneCopies(found.ConvertAll(p => p.Key));
                store.Flush();
                FillFingerprints(found);
            }
            WarmNew();
        }

        /// <summary>6.1 (WP-14): photos from an older index have no fingerprint yet; they get one in the background, gently (below normal priority,
        /// a pause every 40 photos, and it waits while a page is waiting), so that renamed or moved photos can be recognised from then on.</summary>
        private void FillFingerprints(List<Photo> list)
        {
            if (store == null || !store.Usable) return;
            List<Photo> todo = list.FindAll(delegate (Photo p) { LibraryStore.Entry e = store.Get(p.Rel, p.Size, p.Mtime); return e != null && string.IsNullOrEmpty(e.Fp); });
            if (todo.Count == 0) return;
            Thread t = new Thread(delegate ()
            {
                try
                {
                    int n = 0;
                    foreach (Photo p in todo)
                    {
                        if (closed) return;
                        while (PageWaiting && !closed) Thread.Sleep(60);
                        string fp = LibraryStore.Fingerprint(p.Path);
                        if (fp != null) store.SetFp(p.Rel, p.Size, p.Mtime, fp);
                        if (++n % 40 == 0) Thread.Sleep(5);
                    }
                    if (!closed) store.Flush();
                }
                catch (System.Exception dx) { Diag.Note("MuseDoor.Fp", dx); }
            });
            t.IsBackground = true; t.Priority = ThreadPriority.BelowNormal; t.Start();
        }

        /// <summary>
        /// 5.1: how many photos the warm-up prepares at the same time: half the CPU threads, at most 6 (12 threads -> 6).
        /// Measured on the owner's laptop (300 made-up photos, 480 px copies): 1 at a time 32 photos/s, 6 at a time 171/s.
        /// Making copies in the window with the graphics chip was measured too and was SLOWER (27/s: unpacking a JPEG is the
        /// slow part and the graphics chip does not do it), so copies stay on the CPU. Page requests still come first: each
        /// worker waits while a page waits, and the encoders limit (cores - 1) leaves room for the pages.
        /// </summary>
        /// 5.1: also at most one per GB of free memory (Machine.Workers), checked each time a warm-up starts.
        internal static int WarmWorkers { get { long total, free; Machine.Memory(out total, out free); return Machine.Workers(Environment.ProcessorCount, free); } }

        /// <summary>
        /// Idle-time warm-up: makes each photo's small copy (kept in .velora, so the next visit is instant) and measures
        /// its colour and fingerprint (for colour views and the duplicate finder). Already-known photos are skipped.
        /// 5.1: several photos at once (WarmWorkers); the library is re-published at most every 2 s while it runs.
        /// </summary>
        private int Warm()
        {
            List<int> todo = new List<int>();
            lock (scanLock) for (int i = 0; i < photos.Count; i++) if (!photos[i].Gone && (!photos[i].HasHash || photos[i].Color.Length == 0)) todo.Add(i);
            if (todo.Count == 0) return 0;
            warmTotal = todo.Count; warmDone = 0;
            int next = -1;
            long lastRebuild = DateTime.UtcNow.Ticks;
            object rebuildGate = new object();
            ThreadStart work = () =>
            {
                for (;;)
                {
                    int at = Interlocked.Increment(ref next);
                    if (at >= todo.Count || closed) return;
                    int id = todo[at];
                    Photo p; lock (scanLock) { if (id >= photos.Count) continue; p = photos[id]; }
                    if (p.Gone) { Interlocked.Increment(ref warmDone); continue; }
                    for (int w = 0; w < 200 && PageWaiting && !closed; w++) Thread.Sleep(25);   // a page is waiting for a photo: it goes first
                    try
                    {
                        string type;
                        byte[] small = Copy(id, p, SmallPx, out type, true);
                        if (small != null)
                        {
                            string color; ulong hash;
                            LibraryStore.Analyse(small, out color, out hash);
                            p.Color = color; p.Hash = hash; p.HasHash = true;
                            if (store != null) store.Put(p.Rel, ToEntry(p));
                        }
                    }
                    catch (Exception ex) { Program.Trace("warm " + p.Key + ": " + ex.Message); }
                    Interlocked.Increment(ref warmDone);
                    // re-publish the library (colours, look-alikes) now and then - one worker at a time, at most every 2 s
                    long now = DateTime.UtcNow.Ticks;
                    if (now - Interlocked.Read(ref lastRebuild) >= TimeSpan.TicksPerSecond * 2 && Monitor.TryEnter(rebuildGate))
                    {
                        try { Interlocked.Exchange(ref lastRebuild, now); lock (scanLock) if (!closed) Rebuild(false); if (store != null) store.Flush(); }
                        finally { Monitor.Exit(rebuildGate); }
                    }
                }
            };
            int n = Math.Min(WarmWorkers, todo.Count);
            List<Thread> workers = new List<Thread>();
            for (int i = 1; i < n; i++)
            {
                Thread t = new Thread(work) { IsBackground = true, Name = "GalleryWarm" + i, Priority = ThreadPriority.Lowest };
                t.Start(); workers.Add(t);
            }
            work();                                                      // this thread is worker 0
            foreach (Thread t in workers) t.Join();
            if (closed) return todo.Count;
            lock (scanLock) if (!closed) Rebuild();
            if (store != null) store.Flush();
            return todo.Count;
        }

        private static LibraryStore.Entry ToEntry(Photo p) { return ToEntry(p, ""); }

        private static LibraryStore.Entry ToEntry(Photo p, string fp)
        {
            return new LibraryStore.Entry { Size = p.Size, Mtime = p.Mtime, W = p.W, H = p.H, Rot = p.Rotate, Taken = p.Taken, Color = p.Color, Hash = p.Hash, HasHash = p.HasHash, Fp = fp ?? "" };
        }

        /// <summary>A photo by its stable key (12 hex) or, for old pages, its number. Caller does not hold scanLock.</summary>
        private Photo Find(string reference, out int id)
        {
            id = -1;
            lock (scanLock)
            {
                if (reference != null && reference.Length == 12) { if (!byKey.TryGetValue(reference, out id)) id = -1; }
                else if (!int.TryParse(reference, out id)) id = -1;
                if (id < 0 || id >= photos.Count || photos[id].Gone) { id = -1; return null; }
                return photos[id];
            }
        }

        /// <summary>The same rule for Settings > Gallery folders (GalleryChoice.Subfolders).</summary>
        internal static bool SkipFolder(string path, string name) { return Skip(path, name); }

        // ---- 5.1.1: subfolders left out of the gallery (GalleryChoice) ----
        private volatile HashSet<string> hiddenSubs = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>The id the choices are kept under (the folder's id; the dev host gives its sample folders' ids).</summary>
        public string ChoiceId;
        private bool HiddenSub(string top) { HashSet<string> h = hiddenSubs; return h.Count > 0 && h.Contains(GalleryChoice.SubKey(top)); }
        private void LoadChoice() { hiddenSubs = GalleryChoice.Skipped(ChoiceId ?? Http.FolderId(root)); }

        /// <summary>A subfolder was ticked or unticked in Settings: the gallery reads the folder again (photos leave or come back).</summary>
        public void ReloadChoice()
        {
            if (closed || gate) return;
            LoadChoice();
            Thread t = new Thread(Scan) { IsBackground = true, Name = "GalleryRescan", Priority = ThreadPriority.BelowNormal };
            t.Start();
        }

        private static bool Skip(string path, string name)
        {
            if (name.Equals(Vault.VaultName, StringComparison.OrdinalIgnoreCase) || name.Equals(PasteGuard.PendingName, StringComparison.OrdinalIgnoreCase)) return true;
            if (name.StartsWith(".")) return true;
            try
            {
                FileAttributes a = File.GetAttributes(path);
                if ((a & FileAttributes.System) != 0 || (a & FileAttributes.ReparsePoint) != 0) return true;   // no links out of the folder
            }
            catch { return true; }
            return false;
        }

        private void Collect(string dir, string muse, List<Photo> into)
        {
            Stack<string> todo = new Stack<string>();
            todo.Push(dir);
            while (todo.Count > 0 && !closed)
            {
                string d = todo.Pop();
                foreach (string f in SafeFiles(d)) Add(f, muse, into);
                try { foreach (string s in Directory.GetDirectories(d)) if (!Skip(s, Path.GetFileName(s))) todo.Push(s); } catch (System.Exception dx) { Diag.Note("MuseDoor.Library", dx); }
            }
        }

        private static IEnumerable<string> SafeFiles(string d)
        {
            string[] files;
            try { files = Directory.GetFiles(d); } catch { yield break; }
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (string f in files)
            {
                string e = Path.GetExtension(f).ToLowerInvariant();
                if (Array.IndexOf(Exts, e) < 0) continue;
                try { if ((File.GetAttributes(f) & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) != 0) continue; } catch { continue; }
                yield return f;
            }
        }

        private void Add(string file, string muse, List<Photo> into)
        {
            Photo p = new Photo(); p.Path = file; p.Muse = muse; p.Rotate = 1;
            p.Rel = file.Length > root.Length + 1 ? file.Substring(root.Length + 1) : Path.GetFileName(file);
            p.Key = LibraryStore.KeyOf(p.Rel);
            try
            {
                FileInfo fi = new FileInfo(file);
                p.Size = fi.Length; p.Mtime = fi.LastWriteTimeUtc.Ticks;
                LibraryStore.Entry known = store != null ? store.Get(p.Rel, p.Size, p.Mtime) : null;
                if (known != null && known.W > 0)
                {
                    // seen before and unchanged: no need to open the file at all
                    p.W = known.W; p.H = known.H; p.Rotate = known.Rot; p.Taken = known.Taken; p.Color = known.Color; p.Hash = known.Hash; p.HasHash = known.HasHash;
                    into.Add(p); scanned++;
                    return;
                }
                // 6.1 (WP-14): a photo that was only renamed or moved keeps its details, copies, marks and heart (no need to open it)
                string oldRel = null;
                LibraryStore.Entry moved = store != null ? store.FindMoved(p.Rel, p.Path, p.Size, p.Mtime, out oldRel) : null;
                if (moved != null && moved.W > 0)
                {
                    p.W = moved.W; p.H = moved.H; p.Rotate = moved.Rot; p.Taken = moved.Taken; p.Color = moved.Color; p.Hash = moved.Hash; p.HasHash = moved.HasHash;
                    store.Put(p.Rel, ToEntry(p, moved.Fp));
                    store.Moved(oldRel, p.Rel, p.Mtime);
                    into.Add(p); scanned++;
                    return;
                }
                // Windows Imaging (WIC): reads only the header here, and understands JPEG, PNG, GIF, BMP, TIFF and WebP
                // (also when a ".jpg" is really a WebP), plus HEIC when Windows' HEIF extension is installed.
                using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    BitmapDecoder d = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                    BitmapFrame f = d.Frames[0];
                    p.W = f.PixelWidth; p.H = f.PixelHeight;
                    p.Rotate = Orientation(f);
                    if (p.Rotate >= 5) { int t = p.W; p.W = p.H; p.H = t; }
                    p.Taken = TakenOf(f, fi);
                }
                if (p.W <= 0 || p.H <= 0) return;
            }
            catch { return; }   // unreadable or not really an image
            if (store != null) store.Put(p.Rel, ToEntry(p, LibraryStore.Fingerprint(p.Path)));       // 6.1: new photos get their fingerprint while the file is warm
            into.Add(p);
            scanned++;
        }

        /// <summary>When the photo was taken (EXIF), else when the file was last changed; ms since 1970 (UTC).</summary>
        private static long TakenOf(BitmapFrame f, FileInfo fi)
        {
            DateTime t = fi.LastWriteTimeUtc;
            try
            {
                BitmapMetadata m = f.Metadata as BitmapMetadata;
                DateTime d;
                if (m != null && !string.IsNullOrEmpty(m.DateTaken) && DateTime.TryParse(m.DateTaken, System.Globalization.CultureInfo.CurrentCulture, System.Globalization.DateTimeStyles.AssumeLocal, out d)
                    && d.Year >= 1900 && d < DateTime.Now.AddDays(2)) t = d.ToUniversalTime();
            }
            catch (System.Exception dx) { Diag.Note("MuseDoor.Library", dx); }
            return (t.Ticks - 621355968000000000L) / TimeSpan.TicksPerMillisecond;
        }

        private static int Orientation(BitmapFrame f)
        {
            try
            {
                BitmapMetadata m = f.Metadata as BitmapMetadata;
                if (m == null) return 1;
                foreach (string q in new string[] { "/app1/ifd/{ushort=274}", "/ifd/{ushort=274}" })
                    if (m.ContainsQuery(q)) { object v = m.GetQuery(q); if (v != null) { int o = Convert.ToInt32(v); return o >= 1 && o <= 8 ? o : 1; } }
            }
            catch (System.Exception dx) { Diag.Note("MuseDoor.Library", dx); }
            return 1;
        }

        private string BuildLibrary(List<Photo> list)
        {
            // { folder, total, v, canSave, canAdd, warm:[done,total], muses:[{name, photos:[[key, w, h, taken, colour], ...]}], favs:[key...], dups:[[key...]] }
            // - no file names or paths leave Velora
            Dictionary<string, List<int>> by = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            List<string> order = new List<string>();
            List<KeyValuePair<string, ulong>> hashes = new List<KeyValuePair<string, ulong>>();
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Gone) continue;
                List<int> l;
                if (!by.TryGetValue(list[i].Muse, out l)) { l = new List<int>(); by[list[i].Muse] = l; order.Add(list[i].Muse); }
                l.Add(i);
                if (list[i].HasHash) hashes.Add(new KeyValuePair<string, ulong>(list[i].Key, list[i].Hash));
            }
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"folder\":").Append(Json(folderName)).Append(",\"total\":").Append(list.FindAll(x => !x.Gone).Count).Append(",\"v\":").Append(libVersion)
              .Append(",\"canSave\":").Append(askSave != null ? "true" : "false").Append(",\"canAdd\":true")
              .Append(",\"warm\":[").Append(warmDone).Append(',').Append(warmTotal).Append("],\"muses\":[");
            for (int m = 0; m < order.Count; m++)
            {
                if (m > 0) sb.Append(',');
                sb.Append("{\"name\":").Append(Json(order[m])).Append(",\"photos\":[");
                List<int> ids = by[order[m]];
                for (int j = 0; j < ids.Count; j++)
                {
                    Photo p = list[ids[j]];
                    if (j > 0) sb.Append(',');
                    sb.Append("[\"").Append(p.Key).Append("\",").Append(p.W).Append(',').Append(p.H).Append(',').Append(p.Taken).Append(",\"").Append(p.Color).Append("\"]");
                }
                sb.Append("]}");
            }
            sb.Append("],\"favs\":[");
            List<string> f = store != null ? store.Favs() : new List<string>();
            // 5.1.1: only hearts of photos the gallery shows (a heart on a photo in a subfolder left out stays saved, unseen)
            HashSet<string> shown = new HashSet<string>(StringComparer.Ordinal);
            foreach (Photo p in list) if (!p.Gone) shown.Add(p.Key);
            int nf = 0;
            for (int i = 0; i < f.Count; i++) { if (!shown.Contains(f[i])) continue; if (nf++ > 0) sb.Append(','); sb.Append('"').Append(f[i]).Append('"'); }
            sb.Append("],\"dups\":[");
            List<List<string>> groups = LibraryStore.Duplicates(hashes, 4);
            for (int g = 0; g < groups.Count; g++)
            {
                if (g > 0) sb.Append(',');
                sb.Append('[');
                for (int i = 0; i < groups[g].Count; i++) { if (i > 0) sb.Append(','); sb.Append('"').Append(groups[g][i]).Append('"'); }
                sb.Append(']');
            }
            sb.Append("],\"marks\":").Append(store != null ? store.MarksJson(shown) : "[]");     // 6.0: ratings, labels, tags... (see Library.Marks.cs)
            sb.Append(",\"booksongs\":").Append(store != null ? store.BookSongsJson() : "[]");   // 7.6.3: saved Memory Book soundtracks (see Library.BookSong.cs)
            sb.Append('}');
            return sb.ToString();
        }
    }
}
