// Velora - tests/core/BenchTests.cs: timings at the real folder's size (made-up files in %TEMP% only).
// Runs only with tools\test-core.ps1 -Filter Bench (skipped in the normal run: it takes a while).
using System;
using System.Diagnostics;
using System.IO;
using SecureFolder;

namespace VeloraTests
{
    public static class BenchTests
    {
        public static bool Enabled { get { return Environment.GetEnvironmentVariable("VELORA_BENCH") == "1"; } }

        public static void Test_Paste_2000_And_4000()
        {
            foreach (int n in new[] { 2000, 4000 })
            {
                string f = Runner.NewFolder("paste" + n);
                for (int m = 0; m < 15; m++) { Directory.CreateDirectory(Path.Combine(f, "Person " + m.ToString("00"))); }
                using (System.Drawing.Bitmap b = new System.Drawing.Bitmap(320, 240)) b.Save(Path.Combine(f, "Person 00", "first.jpg"), System.Drawing.Imaging.ImageFormat.Jpeg);
                StressTests.PasteBurst(f, n, true);
            }
        }

        public static void Test_PasswordCheck_Cost()
        {
            byte[] salt = Crypto.RandomBytes(16);
            Crypto.Derive("warmup123", salt, 1000);
            Stopwatch sw = Stopwatch.StartNew();
            for (int i = 0; i < 3; i++) Crypto.Derive("openpass123", salt, Crypto.DefaultIterations);
            Console.WriteLine("        one password check at 600k: " + sw.ElapsedMilliseconds / 3 + " ms");
        }

        /// <summary>The owner's real shape (1 Dec 2026): about 9,000 photos in 52 folders, hardened lock. How long does opening take, and where does it go?</summary>
        public static void Test_Unlock_9000Photos_Hardened()
        {
            string f = Runner.NewFolder("bench9k");
            Random rnd = new Random(11);
            for (int d = 0; d < 52; d++)
            {
                string dir = Path.Combine(f, "Person " + d);
                Directory.CreateDirectory(dir);
                for (int i = 0; i < 173; i++) { byte[] b = new byte[rnd.Next(1000, 3000)]; rnd.NextBytes(b); File.WriteAllBytes(Path.Combine(dir, "p" + i + ".jpg"), b); }
            }
            Vault v = new Vault(f);
            // round 1: the old way - every file is opened and checked for encryption when the folder is opened
            // round 2: as the service does now for a folder whose encryption is off - the check is skipped
            for (int round = 1; round <= 2; round++)
            {
                v.KnownPlain = round == 2;
                Stopwatch sw = Stopwatch.StartNew();
                v.Lock(); long lockMs = sw.ElapsedMilliseconds;
                sw.Restart(); v.StartSecuring(true, null); v.WaitSecured(); long hardenMs = sw.ElapsedMilliseconds;
                sw.Restart(); v.Unlock(); long unlockMs = sw.ElapsedMilliseconds;
                Runner.True(Runner.Fingerprint(f).Count == 52 * 173, "every file is back");
                Console.WriteLine("        " + (round == 1 ? "old way     " : "plain folder ") + (52 * 173) + " files hardened: lock " + lockMs + " ms, hardening " + hardenMs + " ms, UNLOCK " + unlockMs + " ms");
                Console.WriteLine("          " + Vault.UnlockTimings);
            }
            v.Dissolve();
        }

        public static void Test_LockUnlock_1600Photos_45Folders()
        {
            string f = Runner.NewFolder("bench");
            Random rnd = new Random(7);
            for (int d = 0; d < 45; d++)
            {
                string dir = Path.Combine(f, "Person " + d, d % 3 == 0 ? "2026" : "");
                Directory.CreateDirectory(dir);
                for (int i = 0; i < 36; i++) { byte[] b = new byte[rnd.Next(2000, 9000)]; rnd.NextBytes(b); File.WriteAllBytes(Path.Combine(dir, "p" + i + ".jpg"), b); }
            }
            var before = Runner.Fingerprint(f);
            Vault v = new Vault(f);
            Stopwatch sw = Stopwatch.StartNew();
            v.Lock(); long lockMs = sw.ElapsedMilliseconds;
            sw.Restart(); v.StartSecuring(true, null); v.WaitSecured(); long hardenMs = sw.ElapsedMilliseconds;
            sw.Restart(); v.Unlock(); long unlockMs = sw.ElapsedMilliseconds;
            Runner.SameFiles(before, Runner.Fingerprint(f), "every byte back");
            Console.WriteLine("        " + before.Count + " files: lock " + lockMs + " ms, hardening (background) " + hardenMs + " ms, unlock incl. undoing it " + unlockMs + " ms");
            v.Dissolve();
        }
    }
}
