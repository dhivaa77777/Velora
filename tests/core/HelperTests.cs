// Velora - tests/core/HelperTests.cs: the REAL helper (HelperService, every request over its named pipe) on scratch folders.
// Run with tools\test-helper.ps1, which sets the helper's test switches BEFORE anything loads:
//   SECUREFOLDER_PIPE  = velora-test-<random>     its own pipe (the installed helper's pipe is never used)
//   SECUREFOLDER_HOME  = %TEMP%\velora-tests\...   its own settings (C:\ProgramData\SecureFolder is never read or written)
// In test mode the helper never restarts the installed agent. Folders are made under %TEMP%\velora-tests only.
// What runs: a folder set up exactly as SecureFolder left it (150k rounds, three passwords, a security question) is
// moved to Velora by the helper itself, then opened, strengthened, given a recovery code and a new PIN, and removed -
// with every byte of every file compared at each step.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using SecureFolder;

namespace VeloraTests
{
    public static class HelperTests
    {
        public static bool Enabled
        {
            get
            {
                string pipe = Environment.GetEnvironmentVariable("SECUREFOLDER_PIPE") ?? "", home = Environment.GetEnvironmentVariable("SECUREFOLDER_HOME") ?? "";
                return pipe.StartsWith("velora-test-") && home.IndexOf("velora-tests", StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        private static string a, b;                                  // the two scratch folders
        private static SortedDictionary<string, string> printA, printB;
        private static string codeA;
        private static Timer pinger;

        private static string[] Call(string cmd, params string[] args) { return Helper.Call(cmd, args); }
        private static string Flags(string path)
        {
            string[] f = Call("LIST");
            int n = int.Parse(f[1]);
            for (int i = 0; i < n; i++) if (f[4 + i * 13].Equals(path, StringComparison.OrdinalIgnoreCase)) return f[4 + i * 13 + 12];
            throw new Exception("not listed: " + path);
        }
        private static FolderConfig Saved(string path)
        {
            foreach (FolderConfig f in Config.Load().Folders) if (f.FolderPath.Equals(path, StringComparison.OrdinalIgnoreCase)) return f;
            throw new Exception("not in settings: " + path);
        }
        private static void Refused(Action x, string what) { try { x(); } catch (HelperError) { return; } throw new Exception(what + ": the helper allowed it"); }
        private static void SameBytes(string folder, SortedDictionary<string, string> before, string what)
        {
            SortedDictionary<string, string> now = Runner.Fingerprint(folder);
            now.Remove(".velora");
            Runner.SameFiles(before, now, what);
        }

        /// <summary>The activity lines with each entry's detail (column 4, base64) decoded, so a test can look for words in it.</summary>
        private static string LogText(string[] lines)
        {
            StringBuilder sb = new StringBuilder();
            foreach (string l in lines)
            {
                string[] q = l.Split((char)9);
                sb.Append(string.Join(" ", q, 0, Math.Min(3, q.Length)));
                if (q.Length > 3) { try { sb.Append(" ").Append(Encoding.UTF8.GetString(Convert.FromBase64String(q[3]))); } catch { } }
                sb.Append((char)10);
            }
            return sb.ToString();
        }

        public static void Test_Legacy_MovedToVelora_OnStart()
        {
            if (!Enabled) throw new Exception("run with tools\\test-helper.ps1");
            string home = Config.AppDir; Runner.Guard(home);
            a = Runner.NewFolder("legacy"); Runner.MakeSample(a); printA = Runner.Fingerprint(a);

            // settings exactly as SecureFolder wrote them (no per-secret rounds, 150k, three passwords, a question)
            Config c = new Config(); c.PcLock = false;
            FolderConfig f = new FolderConfig(); f.FolderPath = a; f.Iterations = Crypto.LegacyIterations;
            string[] pws = { "openpass123", "copypass123", "pastepass123" };
            Secret[] ss = { f.Open, f.Copy, f.Paste };
            for (int i = 0; i < 3; i++) { ss[i].Salt = Crypto.RandomBytes(16); ss[i].Verifier = Crypto.Slice(Crypto.Derive(pws[i], ss[i].Salt, Crypto.LegacyIterations), 0, 32); }
            f.Question = "First school?"; f.AnsSalt = Crypto.RandomBytes(16);
            byte[] d = Crypto.Derive(Crypto.NormalizeAnswer("St Marys"), f.AnsSalt, Crypto.LegacyIterations);
            f.AnsVerifier = Crypto.Slice(d, 0, 32); f.HintSealed = Crypto.Seal(Encoding.UTF8.GetBytes("church"), Crypto.Slice(d, 32, 32));
            c.Folders.Add(f);
            Directory.CreateDirectory(home);
            Crypto.WriteAllBytesAtomic(Config.ConfigPath, Crypto.Protect(c.Serialize()));

            Thread t = new Thread(() => new HelperService().Run()); t.IsBackground = true; t.Start();
            for (int i = 0; i < 100 && !Helper.Available; i++) Thread.Sleep(100);
            Runner.True(Helper.Available, "the helper answers on its test pipe");
            pinger = new Timer(_ => { try { Helper.Call("PING"); } catch { } }, null, 0, 2000);    // the "agent" is alive

            for (int i = 0; i < 100 && Directory.Exists(a) && File.Exists(Path.Combine(a, "top.txt")); i++) Thread.Sleep(100);
            Runner.True(Directory.Exists(Path.Combine(a, Vault.VaultName)), "locked at start (items in the vault)");
            string fl = Flags(a);
            Runner.True(fl.Contains("p"), "moved to one approval PIN (" + fl + ")");
            Runner.True(fl.Contains("w"), "old-strength password reported");
            Runner.True(Saved(a).PinMode, "the move is saved");
        }

        public static void Test_Legacy_OldPasswordsStillWork_ThenStrengthened()
        {
            Call("VERIFY", a, ((int)PwKind.Copy).ToString(), "copypass123");         // old Copy-out password = the PIN
            Call("VERIFY", a, ((int)PwKind.Paste).ToString(), "copypass123");        // the PIN lets things in
            Call("VERIFY", a, ((int)PwKind.Paste).ToString(), "pastepass123");       // and the old Paste-in password still does
            Call("UNLOCK", a, "openpass123");
            SameBytes(a, printA, "every byte back after opening with the OLD password");
            Runner.True(!Flags(a).Contains("w"), "no longer weak");
            FolderConfig f = Saved(a);
            Runner.Equal(600000, f.Open.Iter, "Open password re-hashed at 600k (saved)");
            Runner.Equal(600000, f.Copy.Iter, "PIN re-hashed at 600k (saved)");
            Call("LOCK", a);
            Runner.True(!File.Exists(Path.Combine(a, "top.txt")), "locked again");
        }

        public static void Test_RecoveryCode_ReplacesQuestion_AndResetsPin()
        {
            Runner.Equal("church", Call("RECOVER", a, " st marys ")[0], "the old question still works before a code exists");
            codeA = Call("NEWCODE", a, "openpass123")[0];
            Runner.True(Flags(a).Contains("c"), "recovery is now a code");
            Refused(() => Call("RECOVER", a, "St Marys"), "the retired question");
            Call("RECOVER", a, codeA.ToLowerInvariant().Replace("-", " "));                          // resets the wrong-attempt count too
            Call("RESETPW", a, codeA, ((int)PwKind.Copy).ToString(), "482916");                       // a new PIN with the code
            Call("VERIFY", a, ((int)PwKind.Paste).ToString(), "482916");
            Refused(() => Call("VERIFY", a, ((int)PwKind.Paste).ToString(), "pastepass123"), "the old Paste-in password after a new PIN");
            Call("VERIFY", a, ((int)PwKind.Copy).ToString(), "482916");                              // success: count back to 0
            Refused(() => Call("SETPW", a, "openpass123", ((int)PwKind.Copy).ToString(), "123456"), "a straight-run PIN");
            Refused(() => Call("SETPW", a, "openpass123", ((int)PwKind.Copy).ToString(), "openpass123"), "PIN = Open password");
            FolderConfig f = Saved(a);
            Runner.True(f.Paste.Salt == null, "the old Paste-in password is gone from the settings");
            Runner.Equal(0, f.Failures, "no wrong attempts left over");
        }

        public static void Test_Protect_WithPinAndCode()
        {
            b = Runner.NewFolder("velora"); Runner.MakeSample(b); printB = Runner.Fingerprint(b);
            Refused(() => Call("ADD", b, "openpass456", "111111", "", "", "", "", "2", a, "openpass123"), "an all-same PIN");
            string[] r = Call("ADD", b, "openpass456", "730519", "", "", "", "", "2", a, "openpass123");
            Runner.True(r.Length == 1 && Crypto.NormalizeCode(r[0]).Length == 26, "the recovery code comes back once");
            string fl = Flags(b);
            Runner.True(fl.Contains("p") && fl.Contains("c") && !fl.Contains("w"), "PIN + code + full strength (" + fl + ")");
            Call("VERIFY", b, ((int)PwKind.Paste).ToString(), "730519");
            Call("VERIFY", b, ((int)PwKind.Copy).ToString(), "730519");
            Call("RECOVER", b, r[0]);
            FolderConfig f = Saved(b);
            Runner.True(f.Open.Iter == 600000 && f.Copy.Iter == 600000 && f.AnsIter == 600000 && f.Paste.Salt == null, "all new secrets at 600k, no Paste-in password");
            Call("UNLOCK", b, "openpass456");
            SameBytes(b, printB, "every byte after a full lock/unlock");
            Call("LOCK", b);
        }

        /// <summary>Velora 4.2: protecting exactly as the new setup does - ONE password (+ the unused hidden secret) and a
        /// recovery code; open, forget the password, reset it with the code, open with the new one; every byte kept.</summary>
        public static void Test_OnePassword_ProtectRecoverOpen()
        {
            string c = Runner.NewFolder("onepw"); Runner.MakeSample(c);
            SortedDictionary<string, string> printC = Runner.Fingerprint(c);
            string[] r = Call("ADD", c, "onlypass789", OneLock.UnusedSecret(), "", "", "", "", "2", a, "openpass123");
            Runner.True(r.Length == 1 && Crypto.NormalizeCode(r[0]).Length == 26, "the recovery code comes back once");
            Call("UNLOCK", c, "onlypass789");
            SameBytes(c, printC, "opened with its one password");
            Call("LOCK", c);
            Call("RESETPW", c, r[0], ((int)PwKind.Open).ToString(), "newpass2468");    // forgot it: the recovery code sets a new one
            Refused(() => Call("UNLOCK", c, "onlypass789"), "the old password");
            Call("UNLOCK", c, "newpass2468");
            SameBytes(c, printC, "every byte after recovery");
            Call("REMOVE", c, "newpass2468");
            SameBytes(c, printC, "every byte after removing protection");
        }

        /// <summary>Owner's complaint (4 Dec 2026): "entering the password takes 10-15 s". The same steps as the real app, timed one by one, on a
        /// scratch folder of the owner's size (many real-size photos, hardened lock): the helper's UNLOCK, then the gallery's first listing.
        /// Only with VELORA_BENCH=1.</summary>
        public static void Test_Open_StepByStep_RealSize()
        {
            if (!BenchTests.Enabled) return;
            string c = Runner.NewFolder("openbench");
            int per = int.Parse(Environment.GetEnvironmentVariable("VELORA_BENCH_FILES") ?? "9515");
            byte[][] jpgs = new byte[4][];
            for (int k = 0; k < 4; k++)
                using (System.Drawing.Bitmap bm = new System.Drawing.Bitmap(2000 + k * 200, 1500 + k * 100))
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bm))
                using (MemoryStream ms = new MemoryStream())
                {
                    g.Clear(System.Drawing.Color.FromArgb(40 * k + 30, 90, 160)); g.FillEllipse(System.Drawing.Brushes.Gold, 300, 200, 900, 900 - k * 100);
                    System.Drawing.Imaging.EncoderParameters ep = new System.Drawing.Imaging.EncoderParameters(1);
                    ep.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 92L);
                    foreach (System.Drawing.Imaging.ImageCodecInfo ci in System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders()) if (ci.MimeType == "image/jpeg") bm.Save(ms, ci, ep);
                    byte[] raw = ms.ToArray(), padded = new byte[raw.Length + 110 * 1024]; Array.Copy(raw, padded, raw.Length);
                    new Random(k).NextBytes(new byte[1]); byte[] noise = new byte[110 * 1024]; new Random(100 + k).NextBytes(noise); Array.Copy(noise, 0, padded, raw.Length, noise.Length);
                    jpgs[k] = padded;
                }
            int folders = 55;
            for (int d = 0; d < folders; d++)
            {
                string dir = Path.Combine(c, "Person " + d); Directory.CreateDirectory(dir);
                for (int i = 0; i < per / folders; i++) File.WriteAllBytes(Path.Combine(dir, "p" + i + ".jpg"), jpgs[(d + i) % 4]);
            }
            Console.WriteLine("        bench folder: " + (per / folders * folders) + " photos, " + (jpgs[0].Length / 1024) + " KB each (about)");
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            Call("ADD", c, "benchpass789", OneLock.UnusedSecret(), "", "", "", "", "2", a, "openpass123");
            Console.WriteLine("        ADD (protect + first lock): " + sw.ElapsedMilliseconds + " ms");
            Thread.Sleep(12000);                                              // let the hardening finish, as it does while you are away
            for (int round = 1; round <= 3; round++)
            {
                sw.Restart(); Call("VERIFY", c, "0", "benchpass789"); long verify = sw.ElapsedMilliseconds;
                sw.Restart(); Call("UNLOCK", c, "benchpass789"); long unlock = sw.ElapsedMilliseconds;
                Console.WriteLine("        round " + round + ": password check " + verify + " ms; helper UNLOCK " + unlock + " ms  [" + Vault.UnlockTimings + "]");
                // the gallery's first listing, exactly as the app does it after opening (MuseDoor.Scan): until its list is ready the page says "Opening the gallery"
                sw.Restart();
                MuseDoor door = new MuseDoor(c, "bench", Path.GetTempPath());
                door.StartMounted(0);
                System.Reflection.FieldInfo lj = typeof(MuseDoor).GetField("libraryJson", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                while (sw.ElapsedMilliseconds < 120000 && lj.GetValue(door) == null) Thread.Sleep(20);
                Console.WriteLine("        round " + round + ": gallery list ready after " + sw.ElapsedMilliseconds + " ms" + (round == 1 ? " (first visit: no index yet)" : " (index from before)"));
                // the warm-up makes a small copy of every photo inside the folder's own .velora cache: those files are locked and unlocked with the folder too
                System.Reflection.FieldInfo wd = typeof(MuseDoor).GetField("warmDone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic), wt = typeof(MuseDoor).GetField("warmTotal", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                sw.Restart();
                while (sw.ElapsedMilliseconds < 400000 && !((int)wt.GetValue(door) > 0 && (int)wd.GetValue(door) >= (int)wt.GetValue(door)) && !((int)wt.GetValue(door) == 0 && sw.ElapsedMilliseconds > 4000)) Thread.Sleep(200);
                Console.WriteLine("        round " + round + ": warm-up (small copies, colour) finished after " + sw.ElapsedMilliseconds + " ms; items inside .velora now: " + (Directory.GetFileSystemEntries(Path.Combine(c, ".velora")).Length));
                door.Dispose();
                sw.Restart(); Call("LOCK", c); long lk = sw.ElapsedMilliseconds;
                Console.WriteLine("        LOCK " + lk + " ms");
                Thread.Sleep(round == 3 ? 0 : 12000);
            }
            Call("UNLOCK", c, "benchpass789"); Call("REMOVE", c, "benchpass789");
        }

        /// <summary>Velora 4.5.2: while a big folder is opening, the helper still answers everything else at once (LIST, PING).
        /// The watchdog used to hold the helper's main lock while it waited for the busy folder, so every other request - and the
        /// app's own refresh - queued behind the whole opening (10-20 s on a big folder).</summary>
        public static void Test_BigOpen_DoesNotBlockOtherRequests()
        {
            string c = Runner.NewFolder("bigopen");
            int dirs = 40, per = int.Parse(Environment.GetEnvironmentVariable("VELORA_BIGOPEN_FILES") ?? "8000") / dirs;
            for (int d = 0; d < dirs; d++)
            {
                string dir = Path.Combine(c, "Person " + d); Directory.CreateDirectory(dir);
                for (int i = 0; i < per; i++) File.WriteAllBytes(Path.Combine(dir, "p" + i + ".jpg"), new byte[] { 1, 2, 3, (byte)i });
            }
            Call("ADD", c, "bigpass789", OneLock.UnusedSecret(), "", "", "", "", "2", a, "openpass123");
            Thread.Sleep(8000);                                               // hardening finishes while "away"
            long opening = 0; bool done = false; Exception failed = null;
            Thread t = new Thread(() =>
            {
                System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
                try { Call("UNLOCK", c, "bigpass789"); } catch (Exception ex) { failed = ex; }
                opening = w.ElapsedMilliseconds; done = true;
            });
            t.Start();
            long worst = 0; int asked = 0;
            Thread.Sleep(300);
            while (!done)
            {
                System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
                Call("PING"); Call("LIST");
                if (!done) { worst = Math.Max(worst, w.ElapsedMilliseconds); asked++; }
                Thread.Sleep(100);
            }
            t.Join();
            if (failed != null) throw failed;
            Console.WriteLine("        opening took " + opening + " ms; " + asked + " LIST+PING answers meanwhile, slowest " + worst + " ms  [" + Vault.UnlockTimings + "]");
            Runner.True(asked == 0 || worst < 1200, "LIST/PING waited " + worst + " ms behind a folder that was opening");
            Call("REMOVE", c, "bigpass789");
        }

        /// <summary>Velora 4.4: a password typed on a paired phone goes through the SAME helper checks as one typed on the PC:
        /// it opens (every byte back), is logged as typed on the phone, wrong tries are counted and logged, 3 wrong = locked out
        /// (even the right password is refused until it ends), and the label can never be forged into something else.</summary>
        public static void Test_PhoneTyped_SameChecksAndLog()
        {
            string c = Runner.NewFolder("phonepw"); Runner.MakeSample(c);
            SortedDictionary<string, string> printC = Runner.Fingerprint(c);
            Call("ADD", c, "phonepass321", OneLock.UnusedSecret(), "", "", "", "", "2", a, "openpass123");
            Runner.Equal("a phone", HelperService.SourceLabel("phone:"), "an empty phone name gets a plain label");
            Runner.True(HelperService.SourceLabel("evil") == null && HelperService.SourceLabel("Phone:x") == null, "only the exact phone: prefix counts");

            Call("UNLOCK", c, "phonepass321", "phone:Test phone");
            SameBytes(c, printC, "every byte back after opening from the phone");
            Call("LOCK", c);
            string log = LogText(Call("GETLOG", c, "phonepass321"));
            Runner.True(log.Contains("Opened from a phone") && log.Contains("Test phone"), "the log says it was opened from the phone");

            Refused(() => Call("UNLOCK", c, "wrong-1", "phone:Test phone"), "a wrong password from the phone");
            Refused(() => Call("UNLOCK", c, "wrong-2", "phone:Test phone"), "a second wrong password from the phone");
            Runner.Equal(2, Saved(c).Failures, "two wrong tries counted");
            Refused(() => Call("UNLOCK", c, "wrong-3", "phone:Test phone"), "the third wrong password");
            Refused(() => Call("UNLOCK", c, "phonepass321", "phone:Test phone"), "the RIGHT password during the lockout");
            Refused(() => Call("UNLOCK", c, "phonepass321"), "the RIGHT password at the PC during the lockout");
            Runner.True(!File.Exists(Path.Combine(c, "top.txt")), "still locked");
            Thread.Sleep(5600);                                                  // the test lockout is 5 seconds
            Call("UNLOCK", c, "phonepass321");
            SameBytes(c, printC, "every byte back after the lockout");
            Runner.Equal(0, Saved(c).Failures, "success clears the count");
            string[] read = Call("GETLOG", c, "phonepass321");
            log = LogText(read);
            Runner.True(log.Contains("typed on a phone"), "the wrong tries are logged as typed on a phone");
            // 7.3.0: the Activity watcher - the ticket from a password-checked read gives only what is written afterwards
            Runner.True(read[read.Length - 1].StartsWith("WATCH\t", StringComparison.Ordinal), "the read hands out a watch ticket");
            string ticket = read[read.Length - 1].Substring(6);
            Runner.Equal(0, Call("LOGTAIL", ticket).Length, "nothing new yet");
            Call("LOGEVENT", c, "2 items added", "");
            string more = LogText(Call("LOGTAIL", ticket));
            Runner.True(more.Contains("2 items added") && !more.Contains("typed on a phone"), "only the new line");
            Refused(() => Call("LOGTAIL", "0123456789abcdef"), "a made-up ticket");
            Call("REMOVE", c, "phonepass321");
            SameBytes(c, printC, "every byte after removing protection");
        }

        public static void Test_NetPrivate_RefusesWhatIsNotAConnectedPublicNetwork()
        {
            // 4.5.3: the real helper answers the new command and refuses a network that does not exist (nothing on this PC is changed)
            string said = null;
            try { Helper.Call("NETPRIVATE", "999999", "No such network"); } catch (HelperError e) { said = e.Message; }
            Runner.True(said != null && said.IndexOf("not connected", StringComparison.OrdinalIgnoreCase) >= 0, "a network that is not there is refused: " + said);
            said = null;
            try { Helper.Call("NETPRIVATE", "abc", "x"); } catch (HelperError e) { said = e.Message; }
            Runner.True(said == "Bad request.", "a bad number is a bad request: " + said);
            said = null;
            try { Helper.Call("NETPRIVATE", "1"); } catch (HelperError e) { said = e.Message; }
            Runner.True(said == "Bad request.", "a missing name is a bad request: " + said);
        }

        /// <summary>7.0.0: the one-time offer to set a master password is recorded by the helper, so it is shown once and never nags.</summary>
        public static void Test_MasterPassword_TheOffer_IsRecordedOnce()
        {
            string[] s = Call("MASTERSTATE");
            Runner.True(s.Length >= 4 && s[0] == "0" && s[3] == "0", "nothing set and never offered: the first start offers it");
            Call("MASTEROFFERED");
            Runner.Equal("1", Call("MASTERSTATE")[3], "after \"Not now\" it is recorded as offered");
            Runner.True(Config.Load().MasterOffered && !Config.Load().HasMaster, "kept in the helper's settings, and still no master password");
            Call("MASTEROFFERED");                                                           // asking again changes nothing
            Runner.Equal("0", Call("MASTERSTATE")[0], "skipping set nothing");
        }

        /// <summary>7.0.0: Velora's master password is separate from every folder's password: either one confirms a change to Velora itself, neither opens the other's folder.</summary>
        public static void Test_MasterPassword_IsSeparate_EitherPasswordAuthorises_NeverOpensAFolder()
        {
            Runner.Equal("0", Call("MASTERSTATE")[0], "no master password yet");
            Runner.Equal("2", Call("MASTERSTATE")[1], "two folders are protected");
            Call("APPVERIFY", "openpass123"); Call("APPVERIFY", "openpass456");            // until a master password exists, ANY folder's Open password confirms
            Refused(() => Call("APPVERIFY", "wrongpass123"), "a wrong password");
            Refused(() => Call("MASTERSET", "short1", "openpass456"), "a master password under the rules");
            Refused(() => Call("MASTERSET", "openpass123", "openpass456"), "a master password equal to a folder's password");
            Refused(() => Call("MASTERSET", "MasterPass99", "nobodyspassword1"), "setting it without a folder password");
            Runner.Equal("0", Call("MASTERSTATE")[0], "nothing was set by those");
            Call("MASTERSET", "MasterPass99", "openpass456");                               // authorised by the SECOND folder's password, not the first
            Runner.Equal("1", Call("MASTERSTATE")[0], "the master password is set");
            Runner.True(Config.Load().HasMaster, "and kept in the helper's settings");
            string saved = Encoding.UTF8.GetString(Config.Load().Serialize());
            Runner.True(!saved.Contains("MasterPass99"), "the password itself is never kept, only a check of it");
            Call("APPVERIFY", "MasterPass99"); Call("APPVERIFY", "openpass123"); Call("APPVERIFY", "openpass456");
            Refused(() => Call("VERIFY", a, ((int)PwKind.Open).ToString(), "MasterPass99"), "the master password as a folder's Open password");
            Refused(() => Call("UNLOCK", b, "MasterPass99"), "opening a folder with the master password");
            Refused(() => Call("SETPW", a, "openpass123", ((int)PwKind.Open).ToString(), "MasterPass99"), "a folder password equal to the master password");
            Call("SETGLOBAL", "*", "MasterPass99", "5", "9:76", "1");                       // a Velora-wide setting: the master password is enough
            Call("SETGLOBAL", "*", "openpass123", "5", "9:76", "1");                        // ... and so is any folder's
            Refused(() => Call("SETGLOBAL", "*", "wrongpass123", "5", "9:76", "1"), "a Velora-wide setting with a wrong password");
            Call("APPVERIFY", "MasterPass99");
            Call("MASTERSET", "NewMaster7777", "openpass123");                              // a FORGOTTEN master password is replaced with any folder's password
            Refused(() => Call("APPVERIFY", "MasterPass99"), "the old master password after it was replaced");
            Call("APPVERIFY", "NewMaster7777");
        }

        public static void Test_MasterPassword_WrongTries_AreCountedAlone_NeverLockAFolder()
        {
            for (int i = 0; i < 3; i++) Refused(() => Call("APPVERIFY", "wrongpass" + i + "x"), "a wrong app-level password");
            Runner.Equal("1", Call("MASTERSTATE")[2], "Velora's own settings are locked out after 3 wrong ones");
            Refused(() => Call("APPVERIFY", "NewMaster7777"), "even the right master password while locked out");
            Refused(() => Call("APPVERIFY", "openpass123"), "even a right folder password at an app-level question while locked out");
            Call("VERIFY", a, ((int)PwKind.Open).ToString(), "openpass123");               // the folder itself is not locked out by app-level guesses
            Call("VERIFY", b, ((int)PwKind.Open).ToString(), "openpass456");
            Runner.Equal(0, Saved(a).Failures, "the folder's own wrong-try count did not move");
            Thread.Sleep(6000);                                                              // the test helper's lockout is 5 s
            Call("APPVERIFY", "NewMaster7777");
            Runner.Equal("0", Call("MASTERSTATE")[2], "usable again after the wait; a right password clears the count");
        }

        public static void Test_MasterPassword_CanBeRemoved_AndFolderPasswordsStillWork()
        {
            Refused(() => Call("MASTERCLEAR", "wrongpass123"), "removing it with a wrong password");
            Runner.Equal("1", Call("MASTERSTATE")[0], "still set");
            Call("MASTERCLEAR", "openpass456");                                              // any folder's password is enough
            Runner.Equal("0", Call("MASTERSTATE")[0], "removed");
            Runner.True(!Config.Load().HasMaster, "and gone from the settings");
            Refused(() => Call("APPVERIFY", "NewMaster7777"), "the removed master password");
            Call("APPVERIFY", "openpass123");                                                // folders keep working as before
            Call("VERIFY", a, ((int)PwKind.Open).ToString(), "openpass123");
        }

        public static void Test_Remove_KeepsEveryByte()
        {
            Call("REMOVE", a, "openpass123");
            Call("REMOVE", b, "openpass456");
            List<string> denied = new List<string>();
            foreach (string folder in new[] { a, b })
                foreach (string p in Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories))
                {
                    try { if (File.Exists(p)) File.ReadAllBytes(p); else Directory.GetFileSystemEntries(p); }
                    catch (Exception ex)
                    {
                        string acl = "";
                        try { acl = File.Exists(p) ? File.GetAccessControl(p).GetSecurityDescriptorSddlForm(System.Security.AccessControl.AccessControlSections.Access | System.Security.AccessControl.AccessControlSections.Owner) : Directory.GetAccessControl(p).GetSecurityDescriptorSddlForm(System.Security.AccessControl.AccessControlSections.Access | System.Security.AccessControl.AccessControlSections.Owner); } catch (Exception e2) { acl = "(acl: " + e2.Message + ")"; }
                        denied.Add(p.Substring(folder.Length) + " " + ex.GetType().Name + " " + acl);
                    }
                }
            Runner.True(denied.Count == 0, denied.Count + " item(s) still locked after Remove: " + string.Join(" | ", denied.ToArray()));
            SameBytes(a, printA, "first folder intact after removing protection");
            SameBytes(b, printB, "second folder intact after removing protection");
            Runner.True(!Directory.Exists(Path.Combine(a, Vault.VaultName)) && !Directory.Exists(Path.Combine(b, Vault.VaultName)), "no vault left");
            Runner.Equal(0, Config.Load().Folders.Count, "nothing protected any more");
            if (pinger != null) pinger.Dispose();
        }
    }
}
