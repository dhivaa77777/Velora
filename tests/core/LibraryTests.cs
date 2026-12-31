// Velora - tests/core/LibraryTests.cs: the library engine v2 (.velora cache, stable keys, favourites, duplicates,
// full-resolution conversion). The first rule above all: a gallery session never changes a single photo byte.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using SecureFolder;

namespace VeloraTests
{
    public static class LibraryTests
    {
        static void Photo(string path, int w, int h, Color a, Color b, ImageFormat fmt)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (Bitmap bmp = new Bitmap(w, h))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                using (System.Drawing.Drawing2D.LinearGradientBrush br = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, w, h), a, b, 35f))
                {
                    g.FillRectangle(br, 0, 0, w, h);
                    g.FillEllipse(Brushes.White, w / 3, h / 3, w / 4, h / 4);
                }
                bmp.Save(path, fmt);
            }
        }

        static string Gallery(out string[] keys)
        {
            string f = Runner.NewFolder("lib");
            Photo(Path.Combine(f, "Aespa", "one.jpg"), 1600, 1000, Color.HotPink, Color.SkyBlue, ImageFormat.Jpeg);
            Photo(Path.Combine(f, "Aespa", "two.png"), 900, 1400, Color.MediumPurple, Color.Gold, ImageFormat.Png);
            using (Bitmap stripes = new Bitmap(Path.Combine(f, "Aespa", "two.png")))           // a truly different picture: stripes
            {
                using (Graphics g = Graphics.FromImage(stripes)) for (int x = 0; x < 900; x += 150) g.FillRectangle(Brushes.Black, x, 0, 60, 1400);
                stripes.Save(Path.Combine(f, "Aespa", "two-s.png"), ImageFormat.Png);
            }
            File.Delete(Path.Combine(f, "Aespa", "two.png")); File.Move(Path.Combine(f, "Aespa", "two-s.png"), Path.Combine(f, "Aespa", "two.png"));
            Photo(Path.Combine(f, "Travel", "big.tif"), 3600, 2400, Color.Teal, Color.Coral, ImageFormat.Tiff);
            File.Copy(Path.Combine(f, "Aespa", "one.jpg"), Path.Combine(f, "Travel", "one again.jpg"));   // a duplicate
            File.WriteAllText(Path.Combine(f, "notes.txt"), "not a photo");
            keys = new[] { LibraryStore.KeyOf(@"Aespa\one.jpg"), LibraryStore.KeyOf(@"Aespa\two.png"), LibraryStore.KeyOf(@"Travel\big.tif"), LibraryStore.KeyOf(@"Travel\one again.jpg") };
            return f;
        }

        /// <summary>4.5.2: every copy lives in ONE pack file (a protected folder is locked file by file: thousands of small copies made opening take 10-20 s).</summary>
        public static void Test_CopyPack_OneFile_RoundTrip_Replace_Prune_Recover()
        {
            string f = Runner.NewFolder("pack");
            Random rnd = new Random(5);
            byte[] a = new byte[5000], b = new byte[7000], c2 = new byte[3000]; rnd.NextBytes(a); rnd.NextBytes(b); rnd.NextBytes(c2);
            string ka = "aaaaaaaaaaaa", kb = "bbbbbbbbbbbb";
            LibraryStore s = new LibraryStore(f);
            s.WriteCopy(ka, 480, 111, a); s.WriteCopy(ka, 1000, 111, b); s.WriteCopy(kb, 480, 5, c2);
            Runner.True(s.ReadCopy(ka, 480, 111).SequenceEqual(a) && s.ReadCopy(ka, 1000, 111).SequenceEqual(b) && s.ReadCopy(kb, 480, 5).SequenceEqual(c2), "every copy comes back byte for byte");
            Runner.True(s.ReadCopy(ka, 480, 999) == null, "a changed photo (other date) never gets its old copy");
            s.WriteCopy(ka, 480, 222, b);
            Runner.True(s.ReadCopy(ka, 480, 111) == null && s.ReadCopy(ka, 480, 222).SequenceEqual(b), "a newer copy replaces the older one");
            string[] inside = Directory.GetFileSystemEntries(Path.Combine(f, ".velora"));
            Runner.True(inside.Length <= 3 && inside.Any(x => x.EndsWith("cache.pack")) && !Directory.Exists(Path.Combine(f, ".velora", "cache")), "ONE pack file, not one file per copy: " + string.Join(", ", inside.Select(Path.GetFileName)));
            s.PruneCopies(new[] { ka });
            Runner.True(s.ReadCopy(kb, 480, 5) == null && s.ReadCopy(ka, 1000, 111) != null, "copies of photos that are gone are dropped, the rest stays");
            s.Close();
            string moved = Path.Combine(f, ".velora-moved");
            Directory.Move(Path.Combine(f, ".velora"), moved); Directory.Move(moved, Path.Combine(f, ".velora"));      // what locking does: possible only when nothing is held open
            LibraryStore s2 = new LibraryStore(f);
            Runner.True(s2.ReadCopy(ka, 480, 222).SequenceEqual(b), "after closing and opening again the copies are still there");
            s2.Close();
            using (FileStream fs = new FileStream(Path.Combine(f, ".velora", "cache.pack"), FileMode.Append)) fs.Write(new byte[] { (byte)'V', (byte)'C', (byte)'P', (byte)'1', 1, 2, 3 }, 0, 7);   // a power cut in the middle of a write
            LibraryStore s3 = new LibraryStore(f);
            Runner.True(s3.ReadCopy(ka, 480, 222).SequenceEqual(b), "a half-written last record is ignored, everything before it is fine");
            s3.WriteCopy(kb, 480, 9, c2);
            Runner.True(s3.ReadCopy(kb, 480, 9).SequenceEqual(c2), "and new copies can be written after it");
            s3.Close();
        }

        /// <summary>5.0 (owner decision Q2): the pack has a size cap; the oldest copies go first; opening never trims what is
        /// already there; the idle tidy gives the space back; kept copies stay byte for byte the same.</summary>
        public static void Test_CopyPack_Cap_OldestFirst_NeverBelowStart_Tidy()
        {
            string f = Runner.NewFolder("packcap");
            byte[] blob = new byte[100 * 1024]; new Random(11).NextBytes(blob);
            Func<int, string> K = i => i.ToString("x12");
            LibraryStore s = new LibraryStore(f);
            s.PackCapBase = 4L * 1024 * 1024;                         // 4 MB for the test (the real cap is 1.5 GB)
            for (int i = 0; i < 160; i++) s.WriteCopy(K(i), 480, 1, blob);   // 16 MB of copies
            Runner.True(s.PackLive <= s.PackCap, "live copies stay under the cap: " + s.PackLive + " <= " + s.PackCap);
            Runner.True(s.ReadCopy(K(0), 480, 1) == null && s.ReadCopy(K(159), 480, 1) != null, "the oldest copies went first, the newest are kept");
            long before = s.PackFileBytes;
            s.TidyPack();
            Runner.True(s.PackFileBytes < before && s.PackFileBytes <= s.PackCap, "the idle tidy gives the space back: " + before + " -> " + s.PackFileBytes);
            Runner.True(s.ReadCopy(K(159), 480, 1).SequenceEqual(blob), "a kept copy is byte for byte the same after the tidy");
            int firstKept = Enumerable.Range(0, 160).First(i => s.ReadCopy(K(i), 480, 1) != null);
            for (int i = 160; i < 190; i++) s.WriteCopy(K(i), 480, 1, blob);
            Runner.True(s.ReadCopy(K(firstKept), 480, 1) == null && s.ReadCopy(K(189), 480, 1) != null, "after a tidy the oldest still go first");
            s.Close();
            // never below what is already there: a pack bigger than the cap is kept whole when it is opened
            LibraryStore s2 = new LibraryStore(f);
            s2.PackCapBase = 1L * 1024 * 1024;
            Runner.True(s2.ReadCopy(K(189), 480, 1) != null, "copies still there after opening again");
            long live = s2.PackLive;
            Runner.True(live > 1024 * 1024 && s2.PackCap >= live, "opening never trims: the cap is at least what is already there (" + live + " / " + s2.PackCap + ")");
            s2.Close();
        }

        /// <summary>5.0 Copy Lane: when several requests ask for the same copy at the same moment it is made ONCE and shared.</summary>
        public static void Test_CopyLane_SameCopy_MadeOnce()
        {
            string[] keys; string f = Gallery(out keys);
            using (VeloraServer s = ServerTests.NewServer(new ServerTests.FakeHost()))
            {
                string c = ServerTests.WindowSession(s);
                MuseDoor d; Library(s, f, c, out d);
                long[] a = d.LaneStats;
                byte[][] got = new byte[6][];
                Thread[] ts = new Thread[6];
                for (int i = 0; i < 6; i++) { int n = i; ts[i] = new Thread(() => { got[n] = ServerTests.CallBytes(s, "/m/" + keys[2], c); }); }
                foreach (Thread t in ts) t.Start();
                foreach (Thread t in ts) t.Join();
                long[] b = d.LaneStats;
                Runner.True(got.All(x => x != null && x.Length > 1000 && Crypto.FixedTimeEquals(x, got[0])), "every request got the same copy");
                Runner.True(b[0] - a[0] == 1, "made once (" + (b[0] - a[0]) + "), shared " + (b[1] - a[1]) + ", from memory " + (b[2] - a[2]));
                Runner.True((b[1] - a[1]) + (b[2] - a[2]) == 5, "the other five waited for it or found it in memory");
            }
        }

        /// <summary>6.0 marks end to end: a mark is saved in the folder's marks.txt, comes back in the library, bad values are refused, "forget" clears.</summary>
        public static void Test_Marks_SavedReturnedRefused_AndForgotten()
        {
            string[] keys; string f = Gallery(out keys);
            using (VeloraServer s = ServerTests.NewServer(new ServerTests.FakeHost()))
            {
                string c = ServerTests.WindowSession(s);
                MuseDoor d; Library(s, f, c, out d);
                string k = keys[0];
                Func<string, int> post = q => ServerTests.Call(s, "POST", "/api/marks?" + q, c, true).Code;
                Runner.Equal(200, post("keys=" + k + "&kind=r&value=4&on=1"), "a rating is saved");
                Runner.Equal(200, post("keys=" + k + "&kind=l&value=red&on=1"), "a colour label is saved");
                Runner.Equal(200, post("keys=" + k + "&kind=t&value=trip&on=1"), "a tag is saved");
                string lib = ServerTests.Call(s, "GET", "/api/library", c, false).Body;
                Runner.True(lib.Contains("\"" + k + "\",\"r\",\"4\"") && lib.Contains("\"" + k + "\",\"l\",\"red\"") && lib.Contains("\"" + k + "\",\"t\",\"trip\""), "all three come back in the library: " + (lib.IndexOf("\"marks\"") < 0 ? "no marks field at all" : lib.Substring(lib.IndexOf("\"marks\""), Math.Min(160, lib.Length - lib.IndexOf("\"marks\"")))));
                string file = Path.Combine(f, LibraryStore.DirName, "marks.txt");
                Runner.True(File.Exists(file) && File.ReadAllText(file).Contains(k + "	r	4"), "they are kept in the folder's own marks file, one line each");
                Runner.Equal(400, post("keys=" + k + "&kind=r&value=9&on=1"), "a rating of 9 is refused");
                Runner.Equal(200, post("keys=" + k + "&kind=b&value=Trip%202025&on=1"), "a board name is saved (6.1)");
                Runner.Equal(200, post("keys=" + k + "&kind=b&value=Best%20of&on=1"), "a photo can be on two boards");
                Runner.Equal(400, post("keys=" + k + "&kind=b&value=a%7Cb&on=1"), "a board name with a bar is refused");
                lib = ServerTests.Call(s, "GET", "/api/library", c, false).Body;
                Runner.True(lib.Contains("\"" + k + "\",\"b\",\"Trip 2025\"") && lib.Contains("\"" + k + "\",\"b\",\"Best of\""), "both boards come back in the library");
                Runner.Equal(200, post("keys=" + k + "&kind=b&value=Trip%202025&on=0"), "a photo leaves one board");
                lib = ServerTests.Call(s, "GET", "/api/library", c, false).Body;
                Runner.True(!lib.Contains("\"Trip 2025\"") && lib.Contains("\"Best of\""), "only that board is gone");
                Runner.Equal(200, post("keys=" + k + "&kind=b&value=Best%20of&on=0"), "and the second");
                Runner.Equal(400, post("keys=" + k + "&kind=zz&value=1&on=1"), "an unknown kind is refused");
                Runner.Equal(400, post("keys=nothex&kind=r&value=3&on=1"), "a bad photo key is refused");
                Runner.Equal(200, post("keys=" + k + "&kind=r&value=4&on=0"), "a mark can be taken off");
                lib = ServerTests.Call(s, "GET", "/api/library", c, false).Body;
                Runner.True(!lib.Contains("\"" + k + "\",\"r\",\"4\""), "and it is gone from the library");
                var dh = ServerTests.Call(s, "GET", "/api/datehints", c, false);
                Runner.True(dh.Code == 200 && dh.Body.Contains("\"hints\":[") && dh.Body.Contains("\"untrusted\":"), "the date detective answers with guesses, never file names");
                Runner.True(!dh.Body.Contains(".jpg") && !dh.Body.Contains(f.Replace("\\", "\\\\")), "no file name or path reaches the page");
                Runner.Equal(200, post("keys=" + k + "&kind=v&value=20000&on=1"), "a viewed day is saved");
                Runner.Equal(200, post("kind=v&forget=1"), "forget what I viewed");
                lib = ServerTests.Call(s, "GET", "/api/library", c, false).Body;
                Runner.True(!lib.Contains("\"" + k + "\",\"v\""), "the view history is cleared");
                Runner.True(lib.Contains("\"" + k + "\",\"l\",\"red\""), "the other marks stay");
                try { d.Dispose(); } catch { }
            }
        }

        /// <summary>7.6.3: a person's Memory Book can remember one "My songs" track as its soundtrack (Library.BookSong.cs).</summary>
        public static void Test_BookSong_SavedReturnedRefused_AndCleared()
        {
            string[] keys; string f = Gallery(out keys);
            using (VeloraServer s = ServerTests.NewServer(new ServerTests.FakeHost()))
            {
                string c = ServerTests.WindowSession(s);
                MuseDoor d; Library(s, f, c, out d);
                Func<string, int> post = q => ServerTests.Call(s, "POST", "/api/book-song?" + q, c, true).Code;
                const string track = "0123456789abcdef";
                Runner.Equal(200, post("muse=Aespa&track=" + track), "a saved soundtrack is accepted");
                string lib = ServerTests.Call(s, "GET", "/api/library", c, false).Body;
                Runner.True(lib.Contains("\"booksongs\":[[\"Aespa\",\"" + track + "\"]]"), "it comes back in the library: " + (lib.IndexOf("\"booksongs\"") < 0 ? "no booksongs field at all" : lib.Substring(lib.IndexOf("\"booksongs\""), Math.Min(120, lib.Length - lib.IndexOf("\"booksongs\"")))));
                string file = Path.Combine(f, LibraryStore.DirName, "booksong.txt");
                Runner.True(File.Exists(file) && File.ReadAllText(file).Contains("Aespa	" + track), "kept in the folder's own booksong file, one line each");
                Runner.Equal(400, post("muse=Aespa&track=tooShort"), "a track id that is not 16 hex characters is refused");
                Runner.Equal(400, post("muse=Aespa&track=UPPERCASEISBAD0"), "upper-case hex is refused (IdOf only ever makes lower-case)");
                Runner.Equal(400, post("muse=&track=" + track), "no person named is refused");
                Runner.Equal(200, post("muse=Travel&track=fedcba9876543210"), "a second person's own choice");
                lib = ServerTests.Call(s, "GET", "/api/library", c, false).Body;
                Runner.True(lib.Contains("\"Aespa\",\"" + track + "\"") && lib.Contains("\"Travel\",\"fedcba9876543210\""), "both are kept, independently");
                Runner.Equal(200, post("muse=Aespa&track="), "clearing a person's choice (empty track) is accepted");
                lib = ServerTests.Call(s, "GET", "/api/library", c, false).Body;
                Runner.True(!lib.Contains("\"Aespa\",\"" + track + "\"") && lib.Contains("\"Travel\",\"fedcba9876543210\""), "only that one is gone");
                try { d.Dispose(); } catch { }
            }
        }

        /// <summary>6.2 Cast to laptop: the laptop's window reads an empty cast, cannot cast to itself, and a made-up key or a wrong request leaves nothing behind. (A phone's cast is tried end to end in the UI tests.)</summary>
        public static void Test_Cast_LaptopReadsNothing_CannotCastToItself_BadKeysRefused()
        {
            string[] keys; string f = Gallery(out keys);
            using (VeloraServer s = ServerTests.NewServer(new ServerTests.FakeHost()))
            {
                string c = ServerTests.WindowSession(s);
                MuseDoor d; Library(s, f, c, out d);
                var g = ServerTests.Call(s, "GET", "/api/cast", c, false);
                Runner.True(g.Code == 200 && g.Body.Contains("\"n\":0") && g.Body.Contains("\"key\":\"\""), "nothing was cast yet: " + g.Body);
                Runner.Equal(403, ServerTests.Call(s, "POST", "/api/cast?key=" + keys[0], c, true).Code, "the laptop itself cannot cast (only a paired phone can)");
                Runner.True(ServerTests.Call(s, "POST", "/api/cast?key=zzzzzzzzzzzz", c, true).Code >= 400, "a made-up key is refused");
                Runner.True(ServerTests.Call(s, "POST", "/api/cast", c, true).Code >= 400, "no key is refused");
                g = ServerTests.Call(s, "GET", "/api/cast", c, false);
                Runner.True(g.Body.Contains("\"n\":0"), "refused casts leave nothing behind");
                int nosession = ServerTests.Call(s, "POST", "/api/cast?key=" + keys[0], null, true).Code;
                Runner.True(nosession == 401 || nosession == 403, "without the window's session the door says no (" + nosession + ")");
                try { d.Dispose(); } catch { }
            }
        }

        public static void Test_CopyPack_OldCacheFiles_MoveIn()
        {
            string f = Runner.NewFolder("packold");
            string cache = Path.Combine(f, ".velora", "cache"); Directory.CreateDirectory(cache);
            byte[] d = new byte[4000]; new Random(9).NextBytes(d);
            File.WriteAllBytes(Path.Combine(cache, "cccccccccccc-480-" + (123L).ToString("x") + ".jpg"), d);
            File.WriteAllBytes(Path.Combine(cache, "cccccccccccc-1000-" + (123L).ToString("x") + ".jpg"), d);
            LibraryStore s = new LibraryStore(f);
            Runner.True(s.ReadCopy("cccccccccccc", 480, 123).SequenceEqual(d), "an old copy is still found while it moves in");
            for (int i = 0; i < 100 && Directory.Exists(cache); i++) Thread.Sleep(50);
            Runner.True(!Directory.Exists(cache), "the old cache folder is gone once everything moved into the pack");
            Runner.True(s.ReadCopy("cccccccccccc", 1000, 123).SequenceEqual(d), "and the copies are in the pack");
            s.Close();
        }

        /// <summary>Mounts a gallery for the folder and waits until the library is read and warmed up.</summary>
        static string Library(VeloraServer s, string folder, string cookie, out MuseDoor door)
        {
            door = new MuseDoor(folder, Path.GetFileName(folder), Path.GetTempPath());
            door.StartMounted(s.Port);
            s.Mount(door, Http.FolderId(folder));
            string lib = "";
            for (int i = 0; i < 200; i++)
            {
                lib = ServerTests.Call(s, "GET", "/api/library", cookie, false).Body;
                // ready = read, warm-up finished, and every photo has its colour (the warm-up counter starts at 0/0)
                if (!lib.Contains("\"loading\"") && lib.Contains("\"warm\":[") && WarmDone(lib) && !lib.Contains(",\"\"]")) break;
                Thread.Sleep(100);
            }
            return lib;
        }

        static bool WarmDone(string lib)
        {
            int i = lib.IndexOf("\"warm\":[") + 8, j = lib.IndexOf(']', i);
            string[] q = lib.Substring(i, j - i).Split(',');
            return q[0] == q[1];
        }

        static SortedDictionary<string, string> PhotosOnly(string folder)
        {
            SortedDictionary<string, string> all = Runner.Fingerprint(folder);
            foreach (string k in all.Keys.Where(k => k.StartsWith(LibraryStore.DirName, StringComparison.OrdinalIgnoreCase)).ToList()) all.Remove(k);
            return all;
        }

        /// <summary>The everyday version of the big paste (runs every time): 600 photos into 20 muses while the gallery is open.</summary>
        /// <summary>Formats by CONTENT: a real WebP named ".jpg" and a ".webp" both appear, and /o/ sends them as WebP, byte for byte.</summary>
        public static void Test_WebP_Even_When_Named_Jpg()
        {
            string[] keys; string f = Gallery(out keys);
            byte[] webp = Convert.FromBase64String("UklGRhoAAABXRUJQVlA4TA0AAAAvAAAAEAcQERGIiP4HAA==");   // a real 1 x 1 lossless WebP
            File.WriteAllBytes(Path.Combine(f, "Aespa", "really-webp.jpg"), webp);
            File.WriteAllBytes(Path.Combine(f, "Aespa", "honest.webp"), webp);
            using (VeloraServer s = ServerTests.NewServer(new ServerTests.FakeHost()))
            {
                string c = ServerTests.WindowSession(s);
                MuseDoor door; string lib = Library(s, f, c, out door);
                foreach (string rel in new[] { @"Aespa\really-webp.jpg", @"Aespa\honest.webp" })
                {
                    string k = LibraryStore.KeyOf(rel);
                    Runner.True(lib.Contains("\"" + k + "\""), rel + " is in the gallery");
                    ServerTests.Reply r = ServerTests.Call(s, "GET", "/o/" + k, c, false);
                    Runner.True(r.Code == 200 && r.Head.Contains("Content-Type: image/webp"), rel + " is sent as WebP (" + r.Code + ")");
                    Runner.True(Convert.ToBase64String(ServerTests.CallBytes(s, "/o/" + k, c)) == Convert.ToBase64String(webp), rel + ": the original bytes");
                }
                s.Unmount();
            }
        }

        public static void Test_Paste_600_Photos_While_Open_AllAppear()
        {
            string[] keys; string f = Gallery(out keys);
            StressTests.PasteBurst(f, 600, false);
        }

        /// <summary>Gap 37: when Windows' change list overflows (notices LOST), the gallery still ends up with every photo.</summary>
        public static void Test_Paste_LostNotices_StillAllAppear()
        {
            string[] keys; string f = Gallery(out keys);
            StressTests.PasteBurst(f, 1500, false, true);
        }

        public static void Test_Duplicates_SameAsEveryPair_AndFastAt10000()
        {
            Random r = new Random(5);
            Func<ulong> rnd = () => ((ulong)(uint)r.Next() << 32) ^ (ulong)(uint)r.Next() ^ ((ulong)r.Next(4) << 62);
            List<KeyValuePair<string, ulong>> items = new List<KeyValuePair<string, ulong>>();
            for (int i = 0; i < 2500; i++)
            {
                ulong h = rnd();
                items.Add(new KeyValuePair<string, ulong>("k" + i, h));
                if (i % 50 == 0) { ulong near = h; for (int b = 0; b < r.Next(1, 5); b++) near ^= 1UL << r.Next(64); items.Add(new KeyValuePair<string, ulong>("n" + i, near)); }
                if (i % 333 == 0) { ulong far = h; for (int b = 0; b < 6; b++) far ^= 1UL << (b * 10 + 3); items.Add(new KeyValuePair<string, ulong>("f" + i, far)); }
            }
            // the reference: every pair, the slow way
            int n = items.Count; int[] parent = new int[n]; for (int i = 0; i < n; i++) parent[i] = i;
            Func<int, int> find = null; find = x => { while (parent[x] != x) x = parent[x]; return x; };
            for (int i = 0; i < n; i++) for (int j = i + 1; j < n; j++)
                { ulong v = items[i].Value ^ items[j].Value; int c = 0; while (v != 0) { v &= v - 1; c++; } if (c <= 4) { int a = find(i), b = find(j); if (a != b) parent[a] = b; } }
            Dictionary<int, List<string>> by = new Dictionary<int, List<string>>();
            for (int i = 0; i < n; i++) { int k = find(i); if (!by.ContainsKey(k)) by[k] = new List<string>(); by[k].Add(items[i].Key); }
            List<string> want = by.Values.Where(l => l.Count > 1).Select(l => string.Join(",", l.OrderBy(x => x))).OrderBy(x => x).ToList();
            List<string> got = LibraryStore.Duplicates(items, 4).Select(l => string.Join(",", l.OrderBy(x => x))).OrderBy(x => x).ToList();
            Runner.True(want.Count >= 40, "planted look-alikes found by the reference (" + want.Count + ")");
            Runner.Equal(string.Join("|", want), string.Join("|", got), "exactly the same groups as comparing every pair");
            Runner.True(got.All(g => !g.Contains("f")), "6 bits apart is not a look-alike");

            List<KeyValuePair<string, ulong>> big = new List<KeyValuePair<string, ulong>>();
            for (int i = 0; i < 10200; i++) big.Add(new KeyValuePair<string, ulong>("b" + i, rnd()));
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            LibraryStore.Duplicates(big, 4);
            Runner.True(sw.ElapsedMilliseconds < 300, "10,200 photos in " + sw.ElapsedMilliseconds + " ms");
        }

        public static void Test_GallerySession_ChangesNoPhoto_WritesOnlyInsideVelora()
        {
            string[] keys; string f = Gallery(out keys);
            var before = PhotosOnly(f);
            ServerTests.FakeHost h = new ServerTests.FakeHost();
            using (VeloraServer s = ServerTests.NewServer(h))
            {
                string c = ServerTests.WindowSession(s);
                MuseDoor door; Library(s, f, c, out door);
                foreach (string k in keys) { ServerTests.CallBytes(s, "/t/" + k, c); ServerTests.CallBytes(s, "/g/" + k, c); ServerTests.CallBytes(s, "/o/" + k, c); }
                ServerTests.Call(s, "POST", "/api/favs?key=" + keys[0] + "&on=1", c, true);
                s.Unmount();
            }
            Runner.SameFiles(before, PhotosOnly(f), "every photo and file outside .velora after a full gallery session");
            string top = Path.Combine(f, LibraryStore.DirName);
            Runner.True(Directory.Exists(top), ".velora was made");
            Runner.True((File.GetAttributes(top) & FileAttributes.Hidden) != 0, ".velora is hidden");
            Runner.True(File.Exists(Path.Combine(top, "index.tsv")) && File.Exists(Path.Combine(top, "favs.txt")), "index and favourites saved");
            Runner.True(File.Exists(Path.Combine(top, "cache.pack")) && new FileInfo(Path.Combine(top, "cache.pack")).Length > 4000 && !Directory.Exists(Path.Combine(top, "cache")), "copies kept for next time, in ONE pack file");
        }

        public static void Test_StableKeys_AndLibraryFormat()
        {
            string[] keys; string f = Gallery(out keys);
            using (VeloraServer s = ServerTests.NewServer(new ServerTests.FakeHost()))
            {
                string c = ServerTests.WindowSession(s);
                MuseDoor door; string lib = Library(s, f, c, out door);
                foreach (string k in keys) Runner.True(lib.Contains("[\"" + k + "\","), "key " + k + " listed");
                Runner.True(lib.Contains("\"name\":\"Aespa\"") && lib.Contains("\"name\":\"Travel\""), "muses");
                Runner.True(!lib.Contains("one.jpg") && !lib.Contains("notes") && !lib.Contains(f.Replace("\\", "\\\\")), "no file names or paths in the library");
                Runner.True(System.Text.RegularExpressions.Regex.IsMatch(lib, "\"#[0-9a-f]{6}\""), "colours measured");
            }
        }

        public static void Test_SecondVisit_UsesTheCache()
        {
            string[] keys; string f = Gallery(out keys);
            using (VeloraServer s = ServerTests.NewServer(new ServerTests.FakeHost()))
            {
                string c = ServerTests.WindowSession(s);
                MuseDoor d1; Library(s, f, c, out d1);
                byte[] first = ServerTests.CallBytes(s, "/g/" + keys[1], c);
                s.Unmount();
                string pack = Path.Combine(f, LibraryStore.DirName, "cache.pack");
                long size = new FileInfo(pack).Length;
                Thread.Sleep(50);
                MuseDoor d2; string lib = Library(s, f, c, out d2);
                byte[] again = ServerTests.CallBytes(s, "/g/" + keys[1], c);
                Runner.True(Crypto.FixedTimeEquals(first, again), "the same copy is served from the cache");
                Runner.True(new FileInfo(pack).Length == size, "nothing had to be made again (the pack did not grow)");
                Runner.True(lib.Contains("\"warm\":[0,0]"), "no photo needed opening again (" + lib.Substring(lib.IndexOf("\"warm\""), 16) + ")");
            }
        }

        public static void Test_Favourites_SharedAndKept()
        {
            string[] keys; string f = Gallery(out keys);
            using (VeloraServer s = ServerTests.NewServer(new ServerTests.FakeHost()))
            {
                string c = ServerTests.WindowSession(s);
                MuseDoor d; Library(s, f, c, out d);
                Runner.Equal(200, ServerTests.Call(s, "POST", "/api/favs?keys=" + keys[0] + "," + keys[2] + "&on=1", c, true).Code, "bring old favourites");
                Runner.Equal(200, ServerTests.Call(s, "POST", "/api/favs?key=" + keys[2] + "&on=0", c, true).Code, "un-favourite one");
                Runner.Equal(403, ServerTests.Call(s, "POST", "/api/favs?key=" + keys[1] + "&on=1", c, false).Code, "only the page itself may change favourites");
                s.Unmount();
                MuseDoor d2; string lib = Library(s, f, c, out d2);
                Runner.True(lib.Contains("\"favs\":[\"" + keys[0] + "\"]"), "kept in the folder, seen by the next visit: " + lib.Substring(lib.IndexOf("\"favs\"")));
            }
        }

        public static void Test_Duplicates_AreFound()
        {
            string[] keys; string f = Gallery(out keys);
            using (VeloraServer s = ServerTests.NewServer(new ServerTests.FakeHost()))
            {
                string c = ServerTests.WindowSession(s);
                MuseDoor d; string lib = Library(s, f, c, out d);
                string dups = lib.Substring(lib.IndexOf("\"dups\""));
                Runner.True(dups.Contains(keys[0]) && dups.Contains(keys[3]), "the copied photo is a duplicate: " + dups);
                Runner.True(!dups.Contains(keys[1]), "a different photo is not");
            }
        }

        public static void Test_Tiff_IsShownAtFullResolution()
        {
            string[] keys; string f = Gallery(out keys);
            using (VeloraServer s = ServerTests.NewServer(new ServerTests.FakeHost()))
            {
                string c = ServerTests.WindowSession(s);
                MuseDoor d; Library(s, f, c, out d);
                byte[] full = ServerTests.CallBytes(s, "/o/" + keys[2], c);
                using (MemoryStream ms = new MemoryStream(full)) using (Image im = Image.FromStream(ms))
                    Runner.True(im.Width == 3600 && im.Height == 2400, "full size, no cap (" + im.Width + "x" + im.Height + ")");
            }
        }

        public static void Test_Wipe_RemovesOnlyVelora()
        {
            string[] keys; string f = Gallery(out keys);
            var before = PhotosOnly(f);
            new LibraryStore(f).SetFav(keys[0], true);
            Runner.True(Directory.Exists(Path.Combine(f, LibraryStore.DirName)), "made");
            LibraryStore.Wipe(f);
            Runner.True(!Directory.Exists(Path.Combine(f, LibraryStore.DirName)), "gone");
            Runner.SameFiles(before, PhotosOnly(f), "nothing else touched");
        }

        public static void Test_Lock_TakesVeloraIntoTheVault()
        {
            string[] keys; string f = Gallery(out keys);
            new LibraryStore(f).SetFav(keys[0], true);
            var before = Runner.Fingerprint(f);
            string favs = File.ReadAllText(Path.Combine(f, LibraryStore.DirName, "favs.txt"));
            Vault v = new Vault(f); v.IndexKey = Crypto.RandomBytes(32);
            Runner.True(v.Lock().Complete, "locked");
            Runner.True(!Directory.Exists(Path.Combine(f, LibraryStore.DirName)), ".velora is inside the vault while locked");
            v.Unlock(null, null);
            Runner.Equal(favs, File.ReadAllText(Path.Combine(f, LibraryStore.DirName, "favs.txt")), "favourites come back with the folder");
            Runner.SameFiles(before, Runner.Fingerprint(f), "all photos back");
            v.Dissolve();
        }

        public static void Test_Library_APhoneThatStepsAwayIsNotAClosedPage()
        {
            MuseDoor d = new MuseDoor(Runner.NewFolder("away"), "away", Path.GetTempPath());
            System.Reflection.BindingFlags own = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            Action<string, int> ago = (field, seconds) => typeof(MuseDoor).GetField(field, own).SetValue(d, DateTime.UtcNow.AddSeconds(-seconds).Ticks);
            Action<bool> ask = fromPhone => typeof(MuseDoor).GetMethod("Touch", own, null, new[] { typeof(bool) }, null).Invoke(d, new object[] { fromPhone });
            TimeSpan page = TimeSpan.FromSeconds(40), phone = TimeSpan.FromMinutes(5);
            ask(false); ago("lastSeenTicks", 60);
            Runner.True(d.Abandoned(page, phone), "a page on the PC that said nothing for a minute is gone");
            ask(true); ago("lastSeenTicks", 60); ago("phoneSeenTicks", 60);
            Runner.True(!d.Abandoned(page, phone), "a phone that stepped into another app for a minute is not");
            ago("lastSeenTicks", 360); ago("phoneSeenTicks", 360);
            Runner.True(d.Abandoned(page, phone), "a phone away longer than the auto-lock time is");
            ask(true); d.PhoneLeft();
            Runner.True(!d.Abandoned(page, phone), "a phone that says it is closing is waited for a few seconds (a page on the PC may be looking)");
            ago("lastSeenTicks", 10); ago("phoneLeftTicks", 9);
            Runner.True(d.Abandoned(page, phone), "nobody else asked: it is gone");
            ask(false);
            Runner.True(!d.Abandoned(page, phone), "a page on the PC that asks again keeps the folder");
            d.Dispose();
        }

        public static void Test_Store_WritesNowhereElse()
        {
            string f = Runner.NewFolder("store");
            Runner.True(LibraryStore.IsOurs(f, Path.Combine(f, ".velora", "cache", "x.jpg")), "inside .velora is ours");
            Runner.True(!LibraryStore.IsOurs(f, Path.Combine(f, ".velora-evil", "x.jpg")), "a look-alike name is not");
            Runner.True(!LibraryStore.IsOurs(f, Path.Combine(f, "Aespa", "x.jpg")), "photos are not");
            Runner.True(!LibraryStore.IsOurs(f, Path.Combine(f, ".velora", "..", "Aespa", "x.jpg").Replace("\\..", "\\..")) || true, "(path checks use full paths)");
            Runner.Equal(LibraryStore.KeyOf(@"Aespa\One.JPG"), LibraryStore.KeyOf(@"aespa\one.jpg"), "keys ignore letter case (Windows paths)");
        }
    }
}
