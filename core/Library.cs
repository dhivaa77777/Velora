// Velora - Library.cs: what Velora remembers about an open folder, kept INSIDE that folder in a hidden ".velora"
// folder - so it is locked, hidden and (in encryption mode) encrypted together with the photos, and goes with them.
//   .velora\index.tsv   per photo: place, size, date changed -> width, height, orientation, date taken, colour, fingerprint
//   .velora\favs.txt    favourite photo keys (the same on the laptop and on paired phones)
//   .velora\cache.pack  screen-sized copies (grid / hero / full-size HEIC) in ONE file (4.5.2; before: one file each), reused until the photo itself changes
// Velora only ever writes inside .velora (checked on every write). Your photos are never written, moved or deleted.
// Removing protection deletes .velora (it is only a cache + favourites).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace SecureFolder
{
    internal sealed partial class LibraryStore
    {
        public const string DirName = ".velora";
        private const int Format = 1;

        public sealed class Entry
        {
            public long Size, Mtime;             // Mtime = last write (UTC ticks); a change means the photo changed
            public int W, H, Rot;
            public long Taken;                   // ms since 1970 (EXIF date taken, else the file's date)
            public string Color = "";            // "#rrggbb" average colour, "" = not measured yet
            public ulong Hash; public bool HasHash;   // 64-bit difference hash (finds duplicates)
            public string Fp = "";              // 6.1 (WP-14): 16 hex of a fingerprint (size + the first and last 32 KB) - lets a renamed or moved photo keep its copies, details and marks
        }

        private readonly string root, dir, cacheDir;
        private readonly object sync = new object();
        private readonly Dictionary<string, Entry> index = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> favs = new HashSet<string>(StringComparer.Ordinal);
        private bool dirty;
        private readonly bool usable;

        public LibraryStore(string folderRoot)
        {
            root = Path.GetFullPath(folderRoot).TrimEnd('\\');
            dir = Path.Combine(root, DirName);
            cacheDir = Path.Combine(dir, "cache");
            try
            {
                if (Directory.Exists(dir) && (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) throw new IOException("not a real folder");
                Directory.CreateDirectory(dir);
                File.SetAttributes(dir, FileAttributes.Directory | FileAttributes.Hidden | FileAttributes.System);
                usable = true;
            }
            catch (Exception ex) { Program.Trace("library store unavailable: " + ex.Message); usable = false; }
            Load();
        }

        public bool Usable { get { return usable; } }

        /// <summary>True if a path is Velora's own folder (or inside it) for this protected folder.</summary>
        public static bool IsOurs(string folderRoot, string path)
        {
            string d = Path.Combine(Path.GetFullPath(folderRoot).TrimEnd('\\'), DirName);
            return path.Equals(d, StringComparison.OrdinalIgnoreCase) || path.StartsWith(d + "\\", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>A photo's stable key: 12 hex digits of a SHA-1 of its place in the folder (the same key the old favourites used).</summary>
        public static string KeyOf(string rel)
        {
            using (SHA1 sha = SHA1.Create())
                return Http.Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(rel.ToLowerInvariant()))).Substring(0, 12);
        }

        // ---------------- photo facts ----------------
        public Entry Get(string rel, long size, long mtime)
        {
            lock (sync)
            {
                Entry e;
                return index.TryGetValue(rel, out e) && e.Size == size && e.Mtime == mtime ? e : null;
            }
        }

        public void Put(string rel, Entry e)
        {
            lock (sync)
            {
                Entry old;
                if (string.IsNullOrEmpty(e.Fp) && index.TryGetValue(rel, out old) && old.Size == e.Size && old.Mtime == e.Mtime) e.Fp = old.Fp ?? "";   // the same unchanged photo keeps its fingerprint
                index[rel] = e; dirty = true; SigAdd(rel, e);
            }
        }

        /// <summary>Drops facts about photos that are no longer there (after a full scan).</summary>
        public void Keep(ICollection<string> rels)
        {
            lock (sync)
            {
                HashSet<string> keep = new HashSet<string>(rels, StringComparer.OrdinalIgnoreCase);
                foreach (string k in new List<string>(index.Keys)) if (!keep.Contains(k)) { index.Remove(k); dirty = true; }
                sig = null;
            }
        }

        // ---------------- favourites ----------------
        public List<string> Favs() { lock (sync) return new List<string>(favs); }

        public void SetFav(string key, bool on)
        {
            if (key == null || key.Length != 12) return;
            lock (sync) { if (on ? favs.Add(key) : favs.Remove(key)) SaveFavs(); }
        }

        // ---------------- copies ----------------
        // 4.5.2: ALL the small / medium / large copies live in ONE pack file (.velora\cache.pack), not one file each.
        // Why: a protected folder is locked and unlocked file by file (hardened lock: every item's owner and access rule are
        // rewritten, in both directions). The gallery used to leave up to four copies of every photo in .velora\cache, so a
        // folder of 7,000 photos had 20,000+ more items to rewrite on EVERY opening and closing - the 10-20 s wait after the
        // password. One pack = one item, however many photos there are. It is only a cache: if it is ever damaged, the part
        // that cannot be read is dropped and the copies are made again (nothing of the owner's is involved).
        //   record = "VCP1" | key (12 ascii) | px (int32) | photo mtime (int64) | length (int32) | the JPEG bytes
        private const string PackName = "cache.pack";
        private const int PackHead = 32;
        private sealed class Rec { public long Pos; public int Len; public long Mtime; }
        private readonly object packLock = new object();
        private readonly Dictionary<string, Rec> pack = new Dictionary<string, Rec>(StringComparer.Ordinal);   // "<key>-<px>"
        private FileStream packFile;
        private bool packTried, storeClosed;
        private long packDead;                                      // bytes of records that were replaced or pruned (cleared by compaction)
        // 5.0 (owner decision Q2): the pack has a size cap - 1.5 GB, or the size it already had when this version first opened
        // it if that is more (the upgrade itself never throws a copy away). Above the cap the OLDEST copies (first written)
        // are dropped; a dropped copy is simply made again when a page asks for it. Nothing of the owner's is involved: these
        // are only screen-sized copies, and the originals are never touched.
        internal long PackCapBase = 1536L * 1024 * 1024;            // tests set a small value before the first copy
        private long packCap;
        /// <summary>Bytes of live copies / of the whole pack file (tests and diagnostics).</summary>
        public long PackLive { get { lock (packLock) return packFile == null ? 0 : packFile.Length - packDead; } }
        public long PackFileBytes { get { lock (packLock) return packFile == null ? 0 : packFile.Length; } }
        public long PackCap { get { lock (packLock) return packCap; } }
        private System.Threading.Thread importer;

        private string PackPath { get { return Path.Combine(dir, PackName); } }

        /// <summary>Opens the pack on first use (reads only the record headers). False if it cannot be used: copies are then simply made each time.</summary>
        private bool EnsurePack()
        {
            if (packFile != null) return true;
            if (!usable || storeClosed || packTried) return false;
            packTried = true;
            try
            {
                if (!IsOurs(root, PackPath)) return false;
                packFile = new FileStream(PackPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
                ScanPack();
                packCap = Math.Max(PackCapBase, packFile.Length - packDead);     // never below what is already there
                if (Directory.Exists(cacheDir)) StartImport();
                return true;
            }
            catch (Exception ex) { Program.Trace("cache pack: " + ex.Message); if (packFile != null) { try { packFile.Dispose(); } catch (System.Exception dx) { Diag.Note("Library", dx); } packFile = null; } return false; }
        }

        private void ScanPack()
        {
            pack.Clear(); packDead = 0;
            long len = packFile.Length, pos = 0;
            byte[] h = new byte[PackHead];
            while (pos + PackHead <= len)
            {
                packFile.Position = pos;
                if (packFile.Read(h, 0, PackHead) != PackHead || h[0] != (byte)'V' || h[1] != (byte)'C' || h[2] != (byte)'P' || h[3] != (byte)'1') break;
                int dl = BitConverter.ToInt32(h, 28);
                if (dl < 0 || pos + PackHead + dl > len) break;
                string key = Encoding.ASCII.GetString(h, 4, 12) + "-" + BitConverter.ToInt32(h, 16);
                Rec old; if (pack.TryGetValue(key, out old)) packDead += PackHead + old.Len;
                pack[key] = new Rec { Pos = pos, Len = dl, Mtime = BitConverter.ToInt64(h, 20) };
                pos += PackHead + dl;
            }
            if (pos < len) { try { packFile.SetLength(pos); } catch (System.Exception dx) { Diag.Note("Library", dx); } }          // a half-written last record (power cut): dropped
        }

        /// <summary>6.0 (WP-55): a JPEG copy from the pack must still end with FF D9; a cut-off one is a damaged record.</summary>
        private static bool LooksWhole(byte[] b)
        {
            if (b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8) return true;        // not a JPEG: nothing to judge it by (copies are JPEG; only a cut-off JPEG is called damaged)
            for (int i = b.Length - 1; i >= Math.Max(1, b.Length - 8); i--) if (b[i] == 0xD9 && b[i - 1] == 0xFF) return true;
            return false;
        }

        public byte[] ReadCopy(string key, int px, long mtime)
        {
            lock (packLock)
            {
                if (!EnsurePack()) return null;
                try
                {
                    Rec r;
                    if (pack.TryGetValue(key + "-" + px, out r) && r.Mtime == mtime)
                    {
                        byte[] b = new byte[r.Len];
                        packFile.Position = r.Pos + PackHead;
                        int got = 0; while (got < b.Length) { int n = packFile.Read(b, got, b.Length - got); if (n <= 0) { b = null; break; } got += n; }
                        if (b != null && LooksWhole(b)) return b;
                        if (b != null) { pack.Remove(key + "-" + px); packDead += PackHead + r.Len; return null; }   // 6.0 (WP-55): a damaged copy is dropped and made again
                    }
                }
                catch { return null; }
            }
            // a copy an earlier version made and the importer has not moved into the pack yet
            try { string old = Path.Combine(cacheDir, key + "-" + px + "-" + mtime.ToString("x") + ".jpg"); return Directory.Exists(cacheDir) && File.Exists(old) ? File.ReadAllBytes(old) : null; } catch { return null; }
        }

        public void WriteCopy(string key, int px, long mtime, byte[] data)
        {
            if (data == null || key == null || key.Length != 12) return;
            lock (packLock)
            {
                if (!EnsurePack()) return;
                try { Append(key, px, mtime, data); }
                catch (Exception ex) { Program.Trace("cache write: " + ex.Message); }
            }
        }

        private void Append(string key, int px, long mtime, byte[] data)      // inside packLock
        {
            byte[] h = new byte[PackHead];
            h[0] = (byte)'V'; h[1] = (byte)'C'; h[2] = (byte)'P'; h[3] = (byte)'1';
            Encoding.ASCII.GetBytes(key, 0, 12, h, 4);
            BitConverter.GetBytes(px).CopyTo(h, 16); BitConverter.GetBytes(mtime).CopyTo(h, 20); BitConverter.GetBytes(data.Length).CopyTo(h, 28);
            long pos = packFile.Length;
            packFile.Position = pos;
            packFile.Write(h, 0, PackHead); packFile.Write(data, 0, data.Length); packFile.Flush();
            Rec old; string k = key + "-" + px;
            if (pack.TryGetValue(k, out old)) packDead += PackHead + old.Len;       // the older version of this copy is now dead weight
            pack[k] = new Rec { Pos = pos, Len = data.Length, Mtime = mtime };
            if (packFile.Length - packDead > packCap) TrimOldest();
        }

        /// <summary>5.0: over the cap - the oldest copies (first written) leave the index until the live copies are at 90 % of
        /// the cap. Cheap (no file work here): the space is given back by TidyPack in idle time.</summary>
        private void TrimOldest()                                              // inside packLock
        {
            long target = packCap / 10 * 9;
            List<KeyValuePair<string, Rec>> all = new List<KeyValuePair<string, Rec>>(pack);
            all.Sort((x, y) => x.Value.Pos.CompareTo(y.Value.Pos));
            foreach (KeyValuePair<string, Rec> kv in all)
            {
                if (packFile.Length - packDead <= target) break;
                packDead += PackHead + kv.Value.Len; pack.Remove(kv.Key);
            }
        }

        /// <summary>5.0 idle-time tidy (called by the gallery's warm-up, never while a page waits): gives back the space of
        /// dropped copies when a lot of the file is dead weight or the file is well over the cap.</summary>
        public void TidyPack()
        {
            lock (packLock)
            {
                if (packFile == null || storeClosed) return;
                try { if (packDead > 8L * 1024 * 1024 && (packDead > packFile.Length / 3 || packFile.Length > packCap + packCap / 4)) Compact(); }
                catch (Exception ex) { Program.Trace("cache tidy: " + ex.Message); }
            }
        }

        /// <summary>Removes copies of photos that are gone (keys not in the library any more); the pack is rewritten when a lot of it is dead weight.</summary>
        public void PruneCopies(ICollection<string> liveKeys)
        {
            HashSet<string> live = new HashSet<string>(liveKeys, StringComparer.Ordinal);
            lock (packLock)
            {
                if (!EnsurePack()) return;
                try
                {
                    foreach (string k in new List<string>(pack.Keys))
                        if (!live.Contains(k.Substring(0, 12))) { packDead += PackHead + pack[k].Len; pack.Remove(k); }
                    if (packDead > 8L * 1024 * 1024 && packDead > packFile.Length / 3) Compact();
                }
                catch (Exception ex) { Program.Trace("cache prune: " + ex.Message); }
            }
        }

        private void Compact()                                                  // inside packLock: live records only, into a new file, then swapped in
        {
            string tmp = PackPath + ".tmp";
            if (!IsOurs(root, tmp)) return;
            using (FileStream o = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                byte[] h = new byte[PackHead];
                List<KeyValuePair<string, Rec>> inOrder = new List<KeyValuePair<string, Rec>>(pack);
                inOrder.Sort((x, y) => x.Value.Pos.CompareTo(y.Value.Pos));          // 5.0: keep the oldest-first order (the cap trims by it)
                foreach (KeyValuePair<string, Rec> kv in inOrder)
                {
                    packFile.Position = kv.Value.Pos; packFile.Read(h, 0, PackHead);
                    byte[] d = new byte[kv.Value.Len]; int got = 0; while (got < d.Length) { int n = packFile.Read(d, got, d.Length - got); if (n <= 0) break; got += n; }
                    if (got != d.Length) continue;
                    o.Write(h, 0, PackHead); o.Write(d, 0, d.Length);
                }
            }
            packFile.Dispose(); packFile = null;
            if (File.Exists(PackPath)) File.Replace(tmp, PackPath, null, true); else File.Move(tmp, PackPath);      // 6.0 (WP-55): one swap, never a moment with no pack
            packFile = new FileStream(PackPath, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            ScanPack();
        }

        /// <summary>Copies made by earlier versions (one small file each, in .velora\cache) move into the pack once, in the background, then their folder goes.</summary>
        private void StartImport()
        {
            System.Threading.Thread t = new System.Threading.Thread(() =>
            {
                try
                {
                    foreach (string f in Directory.GetFiles(cacheDir, "*.jpg"))
                    {
                        if (storeClosed) return;
                        string n = Path.GetFileNameWithoutExtension(f);
                        string[] q = n.Split('-'); int px; long mt;
                        if (q.Length == 3 && q[0].Length == 12 && int.TryParse(q[1], out px) && long.TryParse(q[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out mt))
                        {
                            byte[] data = null; try { data = File.ReadAllBytes(f); } catch (System.Exception dx) { Diag.Note("Library", dx); }
                            if (data != null) lock (packLock) { if (storeClosed || packFile == null) return; Rec ex; if (!pack.TryGetValue(q[0] + "-" + px, out ex) || ex.Mtime != mt) Append(q[0], px, mt, data); }
                        }
                        Delete(f);
                    }
                    if (!storeClosed) { try { if (Directory.GetFileSystemEntries(cacheDir).Length == 0) Directory.Delete(cacheDir); } catch (System.Exception dx) { Diag.Note("Library", dx); } }
                }
                catch (Exception ex) { Program.Trace("cache import: " + ex.Message); }
            });
            t.IsBackground = true; t.Priority = System.Threading.ThreadPriority.BelowNormal; t.Name = "CacheImport";
            importer = t; t.Start();
        }

        /// <summary>Lets go of the pack (the folder is about to be locked: nothing of Velora's may stay open inside it).</summary>
        public void Close()
        {
            System.Threading.Thread t = importer;
            storeClosed = true;
            if (t != null && t.IsAlive && t != System.Threading.Thread.CurrentThread) t.Join(5000);
            lock (packLock) { if (packFile != null) { try { packFile.Dispose(); } catch (System.Exception dx) { Diag.Note("Library", dx); } packFile = null; } }
        }

        // ---------------- disk ----------------
        public void Flush()
        {
            if (!usable) return;
            string text;
            lock (sync)
            {
                if (!dirty) return;
                StringBuilder sb = new StringBuilder("velora-index\t" + Format + "\n");
                foreach (KeyValuePair<string, Entry> kv in index)
                {
                    Entry e = kv.Value;
                    sb.Append(kv.Key.Replace('\t', ' ').Replace('\n', ' ')).Append('\t').Append(e.Size).Append('\t').Append(e.Mtime).Append('\t')
                      .Append(e.W).Append('\t').Append(e.H).Append('\t').Append(e.Rot).Append('\t').Append(e.Taken).Append('\t').Append(e.Color).Append('\t')
                      .Append(e.HasHash ? e.Hash.ToString("x16") : "").Append('\t').Append(e.Fp ?? "").Append('\n');
                }
                text = sb.ToString();
                dirty = false;
            }
            try { WriteAtomic(Path.Combine(dir, "index.tsv"), Encoding.UTF8.GetBytes(text)); } catch (Exception ex) { Program.Trace("index write: " + ex.Message); }
        }

        private void Load()
        {
            if (!usable) return;
            try
            {
                string p = Path.Combine(dir, "index.tsv");
                if (File.Exists(p))
                {
                    string[] lines = File.ReadAllLines(p, Encoding.UTF8);
                    if (lines.Length > 0 && lines[0] == "velora-index\t" + Format)
                        for (int i = 1; i < lines.Length; i++)
                        {
                            string[] q = lines[i].Split('\t');
                            if (q.Length < 9) continue;
                            Entry e = new Entry();
                            if (!long.TryParse(q[1], out e.Size) || !long.TryParse(q[2], out e.Mtime) || !int.TryParse(q[3], out e.W) || !int.TryParse(q[4], out e.H)
                                || !int.TryParse(q[5], out e.Rot) || !long.TryParse(q[6], out e.Taken)) continue;
                            e.Color = q[7].Length == 7 && q[7][0] == '#' ? q[7] : "";
                            e.HasHash = q[8].Length == 16 && ulong.TryParse(q[8], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out e.Hash);
                            e.Fp = q.Length > 9 && q[9].Length == 16 && IsHex(q[9]) ? q[9] : "";             // 6.1: older index files have no 10th column
                            index[q[0]] = e;
                        }
                }
            }
            catch (Exception ex) { Program.Trace("index read: " + ex.Message); }
            try
            {
                string p = Path.Combine(dir, "favs.txt");
                if (File.Exists(p))
                    foreach (string l in File.ReadAllLines(p))
                        if (l.Length == 12 && IsHex(l)) favs.Add(l);
            }
            catch (System.Exception dx) { Diag.Note("Library", dx); }
        }

        private void SaveFavs()
        {
            if (!usable) return;
            try { WriteAtomic(Path.Combine(dir, "favs.txt"), Encoding.ASCII.GetBytes(string.Join("\n", new List<string>(favs).ToArray()) + "\n")); }
            catch (Exception ex) { Program.Trace("favs write: " + ex.Message); }
        }

        private void WriteAtomic(string path, byte[] data)
        {
            if (!IsOurs(root, path)) throw new InvalidOperationException("SAFETY: Velora only writes inside " + DirName);
            string tmp = path + ".tmp";
            File.WriteAllBytes(tmp, data);
            if (File.Exists(path)) File.Replace(tmp, path, null, true); else File.Move(tmp, path);
        }

        private void Delete(string path)
        {
            if (!IsOurs(root, path) || path.Equals(dir, StringComparison.OrdinalIgnoreCase)) return;
            try { File.Delete(path); } catch (System.Exception dx) { Diag.Note("Library", dx); }
        }

        private static bool IsHex(string s) { foreach (char c in s) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false; return true; }

        /// <summary>Removing protection: deletes .velora (cache + favourites only; never anything else).</summary>
        public static void Wipe(string folderRoot)
        {
            string d = Path.Combine(Path.GetFullPath(folderRoot).TrimEnd('\\'), DirName);
            try
            {
                if (!Directory.Exists(d) || (File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) return;
                File.SetAttributes(d, FileAttributes.Directory);
                Directory.Delete(d, true);
            }
            catch (Exception ex) { Program.Trace("library wipe: " + ex.Message); }
        }

        // ---------------- picture analysis (on the small copy) ----------------
        /// <summary>Average colour and a 64-bit difference hash of a JPEG copy.</summary>
        public static void Analyse(byte[] jpeg, out string color, out ulong hash)
        {
            color = ""; hash = 0;
            using (MemoryStream ms = new MemoryStream(jpeg, false))
            {
                System.Windows.Media.Imaging.BitmapDecoder d = System.Windows.Media.Imaging.BitmapDecoder.Create(ms,
                    System.Windows.Media.Imaging.BitmapCreateOptions.IgnoreColorProfile, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                System.Windows.Media.Imaging.BitmapSource src = d.Frames[0];
                // colour: shrink to 8x8 and average (smooth, ignores noise)
                System.Windows.Media.Imaging.BitmapSource c8 = Scaled(src, 8, 8, System.Windows.Media.PixelFormats.Bgr24);
                byte[] px = new byte[8 * 8 * 3]; c8.CopyPixels(px, 8 * 3, 0);
                long b = 0, g = 0, r = 0;
                for (int i = 0; i < px.Length; i += 3) { b += px[i]; g += px[i + 1]; r += px[i + 2]; }
                color = "#" + (r / 64).ToString("x2") + (g / 64).ToString("x2") + (b / 64).ToString("x2");
                // difference hash: 9x8 grey, each pixel brighter than its right neighbour = 1
                System.Windows.Media.Imaging.BitmapSource g9 = Scaled(src, 9, 8, System.Windows.Media.PixelFormats.Gray8);
                byte[] gp = new byte[9 * 8]; g9.CopyPixels(gp, 9, 0);
                int bit = 0;
                for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++, bit++) if (gp[y * 9 + x] > gp[y * 9 + x + 1]) hash |= 1UL << bit;
            }
        }

        private static System.Windows.Media.Imaging.BitmapSource Scaled(System.Windows.Media.Imaging.BitmapSource src, int w, int h, System.Windows.Media.PixelFormat fmt)
        {
            System.Windows.Media.Imaging.TransformedBitmap t = new System.Windows.Media.Imaging.TransformedBitmap();
            t.BeginInit(); t.Source = src; t.Transform = new System.Windows.Media.ScaleTransform((double)w / src.PixelWidth, (double)h / src.PixelHeight); t.EndInit();
            System.Windows.Media.RenderOptions.SetBitmapScalingMode(t, System.Windows.Media.BitmapScalingMode.Fant);
            System.Windows.Media.Imaging.FormatConvertedBitmap f = new System.Windows.Media.Imaging.FormatConvertedBitmap(t, fmt, null, 0);
            System.Windows.Media.Imaging.WriteableBitmap wb = new System.Windows.Media.Imaging.WriteableBitmap(f);
            if (wb.PixelWidth != w || wb.PixelHeight != h)                 // rounding: force the exact size
            {
                System.Windows.Media.Imaging.TransformedBitmap t2 = new System.Windows.Media.Imaging.TransformedBitmap(wb, new System.Windows.Media.ScaleTransform((double)w / wb.PixelWidth, (double)h / wb.PixelHeight));
                return new System.Windows.Media.Imaging.WriteableBitmap(new System.Windows.Media.Imaging.FormatConvertedBitmap(t2, fmt, null, 0));
            }
            return wb;
        }

        /// <summary>Groups of photos that look the same (fingerprints at most <paramref name="maxBits"/> bits apart).</summary>
        public static List<List<string>> Duplicates(List<KeyValuePair<string, ulong>> items, int maxBits)
        {
            List<List<string>> groups = new List<List<string>>();
            int n = items.Count;
            int[] parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            Func<int, int> find = null;
            find = x => { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; };
            if (maxBits == 0)
            {
                Dictionary<ulong, int> first = new Dictionary<ulong, int>();
                for (int i = 0; i < n; i++) { int j; if (first.TryGetValue(items[i].Value, out j)) parent[find(i)] = find(j); else first[items[i].Value] = i; }
            }
            else
            {
                // Velora (gap 30): not every pair any more (10,000 photos = 50 million comparisons, repeated during the
                // warm-up). The 64 fingerprint bits are cut into maxBits+1 slices: two fingerprints that differ in at most
                // maxBits bits are IDENTICAL in at least one slice, so only photos sharing a slice are compared. Same
                // groups as before, found in a few milliseconds.
                int bands = maxBits + 1;
                for (int band = 0; band < bands; band++)
                {
                    int from = band * 64 / bands, width = (band + 1) * 64 / bands - from;
                    ulong mask = width >= 64 ? ulong.MaxValue : ((1UL << width) - 1);
                    Dictionary<ulong, List<int>> bucket = new Dictionary<ulong, List<int>>();
                    for (int i = 0; i < n; i++)
                    {
                        ulong k = (items[i].Value >> from) & mask;
                        List<int> l;
                        if (!bucket.TryGetValue(k, out l)) { l = new List<int>(); bucket[k] = l; }
                        l.Add(i);
                    }
                    foreach (List<int> l in bucket.Values)
                        for (int x = 0; x < l.Count; x++)
                            for (int y = x + 1; y < l.Count; y++)
                            {
                                int i = l[x], j = l[y];
                                if (Bits(items[i].Value ^ items[j].Value) <= maxBits) { int a = find(i), b = find(j); if (a != b) parent[a] = b; }
                            }
                }
            }
            Dictionary<int, List<string>> by = new Dictionary<int, List<string>>();
            for (int i = 0; i < n; i++) { int r = find(i); List<string> l; if (!by.TryGetValue(r, out l)) { l = new List<string>(); by[r] = l; } l.Add(items[i].Key); }
            foreach (List<string> l in by.Values) if (l.Count > 1) groups.Add(l);
            return groups;
        }

        private static int Bits(ulong v)
        {
            v -= (v >> 1) & 0x5555555555555555UL;
            v = (v & 0x3333333333333333UL) + ((v >> 2) & 0x3333333333333333UL);
            v = (v + (v >> 4)) & 0x0F0F0F0F0F0F0F0FUL;
            return (int)((v * 0x0101010101010101UL) >> 56);
        }
    }
}
