// Velora - tests/core/StressTests.cs: 10,000+ real JPEG photos (made up, in %TEMP% only) through the whole gallery
// and the vault. Runs only with VELORA_STRESS=1 (tools\test-core.ps1 -Filter Stress); takes several minutes.
// Measures: first opening, the background warm-up, how fast photos are served WHILE it warms up, the second opening
// (cache), memory, originals byte-for-byte, and lock / hardening / unlock of every file.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using SecureFolder;

namespace VeloraTests
{
    public static class StressTests
    {
        public static bool Enabled { get { return Environment.GetEnvironmentVariable("VELORA_STRESS") == "1"; } }
        private static string folder;
        private static readonly List<string> bigOnes = new List<string>();
        private static void Say(string s) { Console.WriteLine("        " + s); }

        private static int Count() { int n = 0; try { n = int.Parse(Environment.GetEnvironmentVariable("VELORA_STRESS_N") ?? "10200"); } catch { } return n; }

        public static void Test_Make_10000_Photos()
        {
            folder = Runner.NewFolder("stress");
            int n = Count(), people = 42;
            Stopwatch sw = Stopwatch.StartNew();
            ImageCodecInfo jpg = Array.Find(ImageCodecInfo.GetImageEncoders(), c => c.MimeType == "image/jpeg");
            EncoderParameters q = new EncoderParameters(1); q.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 88L);
            Random rnd = new Random(11);
            using (Bitmap bmp = new Bitmap(1600, 1200))
            using (Graphics g = Graphics.FromImage(bmp))
                for (int i = 0; i < n; i++)
                {
                    Color a = Color.FromArgb(rnd.Next(256), rnd.Next(256), rnd.Next(256)), b = Color.FromArgb(rnd.Next(256), rnd.Next(256), rnd.Next(256));
                    using (System.Drawing.Drawing2D.LinearGradientBrush br = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, 1600, 1200), a, b, rnd.Next(360)))
                        g.FillRectangle(br, 0, 0, 1600, 1200);
                    for (int k = 0; k < 6; k++) using (SolidBrush sb = new SolidBrush(Color.FromArgb(rnd.Next(256), rnd.Next(256), rnd.Next(256))))
                        g.FillEllipse(sb, rnd.Next(1400), rnd.Next(1000), 80 + rnd.Next(500), 80 + rnd.Next(400));
                    string dir = Path.Combine(folder, "Person " + (i % people).ToString("00"), i % 5 == 0 ? "2025 trip" : "");
                    Directory.CreateDirectory(dir);
                    bmp.Save(Path.Combine(dir, "IMG_" + i.ToString("00000") + ".jpg"), jpg, q);
                }
            // a few camera-size originals (6000 x 4000) to prove full quality comes through untouched
            using (Bitmap big = new Bitmap(6000, 4000))
            {
                using (Graphics g = Graphics.FromImage(big))
                using (System.Drawing.Drawing2D.LinearGradientBrush br = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, 6000, 4000), Color.Navy, Color.Orange, 30f))
                { g.FillRectangle(br, 0, 0, 6000, 4000); for (int x = 0; x < 6000; x += 7) g.DrawLine(Pens.White, x, 0, 6000 - x, 4000); }
                for (int i = 0; i < 5; i++) { string p = Path.Combine(folder, "Person 00", "BIG_" + i + ".jpg"); big.Save(p, jpg, q); bigOnes.Add(p); }
            }
            long bytes = 0; int files = 0;
            foreach (string f in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)) { files++; bytes += new FileInfo(f).Length; }
            Say(files + " photos, " + (bytes / (1024 * 1024)) + " MB, made in " + (int)sw.Elapsed.TotalSeconds + " s");
        }

        private static string Lib(VeloraServer s, string c) { return ServerTests.Call(s, "GET", "/api/library", c, false).Body; }
        private static int[] Warm(string lib)
        {
            int i = lib.IndexOf("\"warm\":["); if (i < 0) return new[] { 0, -1 };
            i += 8; int j = lib.IndexOf(']', i); string[] q = lib.Substring(i, j - i).Split(',');
            return new[] { int.Parse(q[0]), int.Parse(q[1]) };
        }
        private static int Total(string lib) { int i = lib.IndexOf("\"total\":"); if (i < 0) return -1; i += 8; int j = i; while (char.IsDigit(lib[j])) j++; return int.Parse(lib.Substring(i, j - i)); }
        private static string Sha(byte[] b) { using (SHA256 h = SHA256.Create()) return Convert.ToBase64String(h.ComputeHash(b)); }

        private static void Visit(string label, bool measureDuringWarm)
        {
            int expect = Count() + 5;
            using (VeloraServer s = ServerTests.NewServer(new ServerTests.FakeHost()))
            {
                string c = ServerTests.WindowSession(s);
                long mem0 = Process.GetCurrentProcess().WorkingSet64;
                Stopwatch sw = Stopwatch.StartNew();
                MuseDoor door = new MuseDoor(folder, "stress", Path.GetTempPath());
                door.StartMounted(s.Port);
                s.Mount(door, Http.FolderId(folder));
                string lib = "";
                while (sw.Elapsed.TotalMinutes < 10) { lib = Lib(s, c); if (Total(lib) == expect) break; Thread.Sleep(200); }
                Runner.Equal(expect, Total(lib), label + ": every photo listed");
                long listed = sw.ElapsedMilliseconds;
                Say(label + ": all " + expect + " photos listed after " + listed + " ms (library " + (lib.Length / 1024) + " KB)");

                // photos must keep coming WHILE the warm-up runs: time originals and grid copies now
                List<string> keys = new List<string>();
                int at = 0; while ((at = lib.IndexOf("[\"", at)) >= 0 && keys.Count < 4000) { keys.Add(lib.Substring(at + 2, 12)); at += 14; }
                long worst = 0, sum = 0; int asked = 0;
                if (measureDuringWarm)
                    for (int i = 0; i < 40; i++)
                    {
                        Stopwatch r = Stopwatch.StartNew();
                        byte[] got = ServerTests.CallBytes(s, (i % 2 == 0 ? "/o/" : "/g/") + keys[(i * 97) % keys.Count], c);
                        Runner.True(got != null && got.Length > 1000, "photo served during warm-up");
                        worst = Math.Max(worst, r.ElapsedMilliseconds); sum += r.ElapsedMilliseconds; asked++;
                        Thread.Sleep(150);
                    }
                if (asked > 0) Say(label + ": while warming up, a photo took " + (sum / asked) + " ms on average, slowest " + worst + " ms");

                int[] w = Warm(lib);
                while (sw.Elapsed.TotalMinutes < 30) { lib = Lib(s, c); w = Warm(lib); if (w[1] >= 0 && w[0] >= w[1]) break; Thread.Sleep(1000); }
                Runner.True(w[0] >= w[1], label + ": warm-up finished");
                Say(label + ": warm-up (small copy, colour, fingerprint) of " + w[1] + " photos finished after " + (int)sw.Elapsed.TotalSeconds + " s");
                Say(label + ": memory used by the gallery about " + ((Process.GetCurrentProcess().WorkingSet64 - mem0) / (1024 * 1024)) + " MB");

                // originals: byte-for-byte, including the 6000 x 4000 ones
                foreach (string p in bigOnes)
                {
                    string key = LibraryStore.KeyOf(p.Substring(folder.Length + 1));
                    byte[] got = ServerTests.CallBytes(s, "/o/" + key, c);
                    Runner.Equal(Sha(File.ReadAllBytes(p)), Sha(got), "original is the exact file: " + Path.GetFileName(p));
                }
                Say(label + ": 5 camera-size originals (6000 x 4000) came back byte-for-byte");
                s.Unmount();
            }
        }

        public static void Test_First_Opening() { Visit("first opening", true); }
        public static void Test_Second_Opening_UsesCache() { Visit("second opening", false); }

        public static void Test_Paste_2000_New_Photos_Into_20_Muses_While_Open() { PasteBurst(folder, 2000, true); }

        /// <summary>
        /// While the gallery is open, a paste lands: <paramref name="n"/> new photos spread over 20 muse folders (some new
        /// folders), all at once - like the paste guard releasing them after the PIN. Every one must appear.
        /// </summary>
        public static void PasteBurst(string into, int n, bool say) { PasteBurst(into, n, say, false); }

        public static void PasteBurst(string into, int n, bool say, bool forceLostNotices)
        {
            using (VeloraServer s = ServerTests.NewServer(new ServerTests.FakeHost()))
            {
                string c = ServerTests.WindowSession(s);
                MuseDoor door = new MuseDoor(into, "paste", Path.GetTempPath());
                door.StartMounted(s.Port);
                s.Mount(door, Http.FolderId(into));
                string lib = "";
                for (int i = 0; i < 600; i++) { lib = Lib(s, c); if (Total(lib) > 0 && !lib.Contains("\"loading\"")) break; Thread.Sleep(200); }
                int before = Total(lib);
                if (forceLostNotices)
                {
                    // the smallest change list Windows allows: a burst of this size certainly overflows it (notices are lost)
                    FileSystemWatcher w = (FileSystemWatcher)typeof(MuseDoor).GetField("watcher", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(door);
                    w.InternalBufferSize = 4096;
                }
                // the photos are written elsewhere first, then MOVED in all at once (exactly what a released paste does)
                string stage = Path.Combine(Path.GetDirectoryName(into), Path.GetFileName(into) + "-incoming");
                ImageCodecInfo jpg = Array.Find(ImageCodecInfo.GetImageEncoders(), x => x.MimeType == "image/jpeg");
                EncoderParameters q = new EncoderParameters(1); q.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 80L);
                Random rnd = new Random(3);
                List<string[]> moves = new List<string[]>();
                using (Bitmap bmp = new Bitmap(640, 480))
                using (Graphics g = Graphics.FromImage(bmp))
                    for (int i = 0; i < n; i++)
                    {
                        g.Clear(Color.FromArgb(rnd.Next(256), rnd.Next(256), rnd.Next(256)));
                        g.FillEllipse(Brushes.White, rnd.Next(500), rnd.Next(350), 60 + rnd.Next(120), 60 + rnd.Next(120));
                        string muse = i % 20 < 15 ? "Person " + (i % 20).ToString("00") : "New person " + (i % 20);   // 15 existing muses + 5 new ones
                        string src = Path.Combine(stage, muse, "PASTE_" + i.ToString("00000") + ".jpg");
                        Directory.CreateDirectory(Path.GetDirectoryName(src));
                        bmp.Save(src, jpg, q);
                        moves.Add(new[] { src, Path.Combine(into, muse, Path.GetFileName(src)) });
                    }
                Stopwatch sw = Stopwatch.StartNew();
                // lost notices for real: Velora's notice handler is held up while the paste lands (like a busy disk or an
                // antivirus scan), so Windows' small change list fills up and overflows
                object touchLock = forceLostNotices ? typeof(MuseDoor).GetField("touchLock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(door) : null;
                if (touchLock != null) Monitor.Enter(touchLock);
                try { foreach (string[] mv in moves) { Directory.CreateDirectory(Path.GetDirectoryName(mv[1])); File.Move(mv[0], mv[1]); } }
                finally { if (touchLock != null) { Thread.Sleep(1500); Monitor.Exit(touchLock); } }
                long moved = sw.ElapsedMilliseconds;
                int now = before;
                while (sw.Elapsed.TotalSeconds < 120) { now = Total(Lib(s, c)); if (now >= before + n) break; Thread.Sleep(500); }
                if (say) Say(n + " photos pasted into 20 muses (5 of them new) in " + moved + " ms; the gallery showed " + (now - before) + " of them after " + sw.ElapsedMilliseconds + " ms");
                Runner.Equal(before + n, now, "every pasted photo appears in the open gallery");
                Directory.Delete(stage, true);
                s.Unmount();
            }
        }

        public static void Test_Vault_LockHardenUnlock_AllFiles()
        {
            SortedDictionary<string, string> before = Runner.Fingerprint(folder);
            foreach (string k in new List<string>(before.Keys)) if (k.StartsWith(LibraryStore.DirName, StringComparison.OrdinalIgnoreCase)) before.Remove(k);
            Vault v = new Vault(folder);
            Stopwatch sw = Stopwatch.StartNew();
            v.Lock(); long l = sw.ElapsedMilliseconds;
            sw.Restart(); v.StartSecuring(true, null); v.WaitSecured(); long hd = sw.ElapsedMilliseconds;
            sw.Restart(); v.Unlock(); long u = sw.ElapsedMilliseconds;
            SortedDictionary<string, string> after = Runner.Fingerprint(folder);
            foreach (string k in new List<string>(after.Keys)) if (k.StartsWith(LibraryStore.DirName, StringComparison.OrdinalIgnoreCase)) after.Remove(k);
            Runner.SameFiles(before, after, "every byte of every photo after lock + hardening + unlock");
            Say(before.Count + " files: lock " + l + " ms, hardening " + hd + " ms (background), unlock " + u + " ms; every byte identical");
            v.Dissolve();
        }
    }
}
