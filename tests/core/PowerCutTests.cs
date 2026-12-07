// Velora - tests/core/PowerCutTests.cs (gap 50, after the 1 Dec 2026 loss and the owner's "what if the power changes?")
//   * Remover can only delete inside Velora's own working areas - never a user's file, wherever it is
//   * POWER CUT: a vault is locked / hardened / unlocked over and over in a separate process that is KILLED at a random
//     moment (like a battery running out or the plug pulled); a fresh Vault then opens it - every byte must be back, every time.
//     Gated by VELORA_POWERCUT=1 (it starts real processes, about 25 s each round): tools/test-core.ps1 -Filter PowerCut
// Scratch folders under %TEMP%\velora-tests only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using SecureFolder;

namespace VeloraTests
{
    /// <summary>The "laptop" in the power-cut test: locks, hardens and unlocks one scratch folder forever, until it is killed.</summary>
    public static class PowerCutChild
    {
        public static byte[] FromHex(string s) { byte[] b = new byte[s.Length / 2]; for (int i = 0; i < b.Length; i++) b[i] = Convert.ToByte(s.Substring(i * 2, 2), 16); return b; }
        public static string ToHex(byte[] b) { StringBuilder sb = new StringBuilder(); foreach (byte x in b) sb.Append(x.ToString("x2")); return sb.ToString(); }

        private static void Say(string s) { Console.WriteLine(s); Console.Out.Flush(); }

        public static void Run(string folder, string keyHex)
        {
            Runner.Guard(folder);                                         // only ever a scratch folder
            Vault v = new Vault(folder); v.IndexKey = FromHex(keyHex);
            v.KnownPlain = true;
            Console.WriteLine("READY"); Console.Out.Flush();
            while (true)
            {
                Say("PHASE lock"); v.Lock();
                Say("PHASE harden"); v.StartSecuring(true, null); v.WaitSecured();
                Say("PHASE unlock"); v.Unlock(null, null);
            }
        }
    }

    public static class PowerCutTests
    {
        public static bool Enabled { get { return Environment.GetEnvironmentVariable("VELORA_POWERCUT") == "1"; } }

        public static void Test_Remover_NeverDeletesAUsersFile()
        {
            string root = Runner.NewFolder("remover");
            string photo = Path.Combine(root, "Karina", "k1.jpg"); Directory.CreateDirectory(Path.GetDirectoryName(photo));
            File.WriteAllBytes(photo, new byte[] { 1, 2, 3, 4 });
            string dir = Path.Combine(root, "Winter"); Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, "w.jpg"), "x");
            Remover.DeleteWithRetry(photo, 1);
            Remover.DeleteWithRetry(dir, 1);
            Remover.DeleteWithRetry(root, 1);
            Runner.True(File.Exists(photo) && File.Exists(Path.Combine(dir, "w.jpg")), "a user's file and folder are still there");
            // Velora's own working area can still be cleaned
            string own = Path.Combine(root, ".sfpending", "abc"); Directory.CreateDirectory(own); File.WriteAllText(Path.Combine(own, "a.tmp"), "y");
            Remover.DeleteWithRetry(own, 1);
            Runner.True(!Directory.Exists(own), "Velora's own holding area is cleaned");
            Runner.True(Remover.IsVeloraOwn(root + "\\.velora\\index") && !Remover.IsVeloraOwn(root + "\\Karina\\k1.jpg"), "what is Velora's own and what is not");
        }

        public static void Test_PowerCut_AtRandomMoments_NeverLosesAFile()
        {
            if (!Enabled) { Console.WriteLine("        (skipped: set VELORA_POWERCUT=1)"); return; }
            string f = Runner.NewFolder("powercut");
            Random rnd = new Random(21);
            for (int a = 0; a < 5; a++)
                for (int b = 0; b < 4; b++)
                    for (int c = 0; c < 3; c++)
                    {
                        string dir = Path.Combine(f, "A" + a, "B" + b, "C" + c); Directory.CreateDirectory(dir);
                        for (int i = 0; i < 6; i++) { byte[] x = new byte[rnd.Next(300, 3000)]; rnd.NextBytes(x); File.WriteAllBytes(Path.Combine(dir, "p" + i + ".jpg"), x); }
                    }
            var before = Runner.Fingerprint(f);
            byte[] key = Crypto.RandomBytes(32);
            string script = Path.Combine(Runner.SourceDir, "..", "..", "tools", "powercut-child.ps1");
            // the power is cut at a chosen moment: right after the child says it starts locking / hardening / unlocking
            // (its second time round, so a whole cycle has already happened), plus a few milliseconds
            string[] phases = { "lock", "harden", "unlock", "lock", "harden", "unlock", "lock", "harden", "unlock" };
            int[] cutAfterMs = { 3, 3, 3, 40, 60, 40, 120, 150, 120 };
            for (int round = 0; round < cutAfterMs.Length; round++)
            {
                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.GetFullPath(script) + "\" -Folder \"" + f + "\" -KeyHex " + PowerCutChild.ToHex(key));
                psi.UseShellExecute = false; psi.RedirectStandardOutput = true; psi.CreateNoWindow = true;
                Process p = Process.Start(psi);
                bool ready = false; int seen = 0;
                DateTime until = DateTime.UtcNow.AddSeconds(180);
                while (DateTime.UtcNow < until && !p.HasExited)
                {
                    string line = p.StandardOutput.ReadLine();
                    if (line == null) break;
                    line = line.Trim();
                    if (line == "READY") ready = true;
                    else if (ready && line == "PHASE " + phases[round] && ++seen == 2) break;
                }
                Runner.True(ready && seen == 2, "round " + (round + 1) + ": the child reached its " + phases[round] + " step a second time");
                Thread.Sleep(cutAfterMs[round]);
                try { p.Kill(); } catch { }                                     // the power is cut
                p.WaitForExit(10000);
                // the next start: Velora opens the folder (unlock restores whatever is in the vault)
                Vault v = new Vault(f); v.IndexKey = key; v.KnownPlain = true;
                int inVault = v.Unlock(null, null).Count;                       // items the cut left inside the vault
                var after = Runner.Fingerprint(f);
                Runner.Equal(before.Count, after.Count, "round " + (round + 1) + " (cut " + cutAfterMs[round] + " ms into " + phases[round] + "): every file is back");
                foreach (KeyValuePair<string, string> kv in after) Runner.Equal(before[kv.Key], kv.Value, "round " + (round + 1) + ": same bytes " + kv.Key);
                Console.WriteLine("        cut " + cutAfterMs[round] + " ms into " + phases[round] + ": all " + after.Count + " files back, every byte equal (the cut left " + inVault + " items inside the vault to bring back)");
            }
            Vault done = new Vault(f); done.IndexKey = key; done.Dissolve();
        }
    }
}
