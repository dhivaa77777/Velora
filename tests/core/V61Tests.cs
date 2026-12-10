// Velora - tests/core/V61Tests.cs (6.1): made-up data under %TEMP% only. WRITTEN, run once after the whole 6.1 build.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using SecureFolder;

namespace VeloraTests
{
    public static class V61Tests
    {
        private static string Temp() { string d = Path.Combine(Path.GetTempPath(), "velora-v61-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); return d; }
        private const BindingFlags Priv = BindingFlags.NonPublic | BindingFlags.Static;
        private static void Call(string name, params object[] a)
        {
            try { typeof(Vault).GetMethod(name, Priv).Invoke(null, a); }
            catch (TargetInvocationException e) { throw e.InnerException; }
        }
        private static byte[] Bytes(int n, int seed) { byte[] b = new byte[n]; new Random(seed).NextBytes(b); return b; }

        // ---------- Phase F: the newer vault file format ----------

        public static void Test_Format2_RoundTrip_EverySize_EveryByteBack()
        {
            string d = Temp(); byte[] dek = Crypto.RandomBytes(32);
            try
            {
                foreach (int n in new int[] { 0, 1, 15, 16, 17, 65535, 65536, 65537, 131072, 200001 })
                {
                    string p = Path.Combine(d, "f" + n + ".bin"); byte[] data = Bytes(n, n + 7);
                    File.WriteAllBytes(p, data);
                    Call("EncryptFile2", p, dek);
                    byte[] enc = File.ReadAllBytes(p);
                    Runner.True(enc.Length > n && Encoding.ASCII.GetString(enc, 0, 6) == "SFENC2", "the file is in the newer format (" + n + " bytes)");
                    Runner.True(n < 32 || !Runner.Contains(enc, SubArray(data, 0, 32)), "contents are not readable (" + n + ")");
                    Call("DecryptFile2", p, dek);
                    Runner.True(SameBytes(File.ReadAllBytes(p), data), "every byte comes back (" + n + ")");
                }
            }
            finally { try { Directory.Delete(d, true); } catch { } }
        }

        public static void Test_Format2_Tampering_IsRefused_AndNothingIsWritten()
        {
            string d = Temp(); byte[] dek = Crypto.RandomBytes(32);
            try
            {
                string p = Path.Combine(d, "a.bin"); File.WriteAllBytes(p, Bytes(150000, 3));
                Call("EncryptFile2", p, dek);
                byte[] enc = File.ReadAllBytes(p);
                foreach (int where in new int[] { 10, 45, 100, enc.Length / 2, enc.Length - 5 })
                {
                    byte[] bad = (byte[])enc.Clone(); bad[where] ^= 1; File.WriteAllBytes(p, bad);
                    Runner.Throws(() => Call("DecryptFile2", p, dek), "a flipped bit at " + where + " is refused");
                    Runner.True(!File.Exists(p + ".sfenc-tmp"), "no half-written file is left");
                    Runner.True(SameBytes(File.ReadAllBytes(p), bad), "the damaged file itself is not changed");
                }
                byte[] cut = new byte[enc.Length - 100]; Array.Copy(enc, cut, cut.Length); File.WriteAllBytes(p, cut);
                Runner.Throws(() => Call("DecryptFile2", p, dek), "a file cut short is refused");
                File.WriteAllBytes(p, enc);
                Runner.Throws(() => Call("DecryptFile2", p, Crypto.RandomBytes(32)), "a wrong key is refused");
                Call("DecryptFile2", p, dek);
                Runner.True(SameBytes(File.ReadAllBytes(p), Bytes(150000, 3)), "with the right key the original still comes back");
            }
            finally { try { Directory.Delete(d, true); } catch { } }
        }

        public static void Test_Format2_Chunks_CannotBeSwappedBetweenFiles()
        {
            string d = Temp(); byte[] dek = Crypto.RandomBytes(32);
            try
            {
                string a = Path.Combine(d, "a.bin"), b = Path.Combine(d, "b.bin");
                File.WriteAllBytes(a, Bytes(65536 * 2, 1)); File.WriteAllBytes(b, Bytes(65536 * 2, 2));
                Call("EncryptFile2", a, dek); Call("EncryptFile2", b, dek);
                byte[] ea = File.ReadAllBytes(a), eb = File.ReadAllBytes(b);
                int chunk = 65536 + 16 + 32, start = 72;
                byte[] mix = (byte[])ea.Clone(); Array.Copy(eb, start, mix, start, chunk);
                File.WriteAllBytes(a, mix);
                Runner.Throws(() => Call("DecryptFile2", a, dek), "a piece taken from another file is refused");
            }
            finally { try { Directory.Delete(d, true); } catch { } }
        }

        public static void Test_Format2_OldFormat_StaysReadable_AndKeyChecksWork()
        {
            string d = Temp(); byte[] dek = Crypto.RandomBytes(32);
            try
            {
                string o = Path.Combine(d, "old.bin"), n = Path.Combine(d, "new.bin"); byte[] data = Bytes(90000, 9);
                File.WriteAllBytes(o, data); File.WriteAllBytes(n, data);
                Call("EncryptFile", o, dek); Call("EncryptFile2", n, dek);
                Runner.True(Encoding.ASCII.GetString(File.ReadAllBytes(o), 0, 6) == "SFENC1", "the old format is still written by the old path");
                foreach (string p in new string[] { o, n })
                {
                    Runner.True((bool)typeof(Vault).GetMethod("IsEncrypted", Priv).Invoke(null, new object[] { p }), "both formats count as encrypted");
                    Runner.True((bool)typeof(Vault).GetMethod("KeyMatches", Priv).Invoke(null, new object[] { p, dek }), "the right key matches");
                    Runner.True(!(bool)typeof(Vault).GetMethod("KeyMatches", Priv).Invoke(null, new object[] { p, Crypto.RandomBytes(32) }), "a wrong key does not");
                    Call("DecryptFile", p, dek);
                    Runner.True(SameBytes(File.ReadAllBytes(p), data), "DecryptFile reads either format and returns every byte");
                }
            }
            finally { try { Directory.Delete(d, true); } catch { } }
        }

        public static void Test_Format2_FullLock_ConvertsOnlyWhenOn_AndUnlockRestoresEveryByte()
        {
            string f = Runner.NewFolder("fmt2"); Runner.MakeSample(f);
            var before = Runner.Fingerprint(f);
            Vault v = new Vault(f); v.IndexKey = Crypto.RandomBytes(32); byte[] dek = Crypto.RandomBytes(32);
            Runner.True(v.Lock().Complete, "lock complete");
            // switch the newer format on while the vault is open (as the helper does), then secure
            Type vt = typeof(Vault); var inst = BindingFlags.NonPublic | BindingFlags.Instance;
            vt.GetMethod("OpenVault", inst).Invoke(v, null);
            try { v.SetFormat2(true); Runner.True(v.Format2On, "the switch is on"); }
            finally { vt.GetMethod("CloseVault", inst).Invoke(v, null); }
            v.StartSecuring(false, dek); v.WaitSecured();
            vt.GetMethod("OpenVault", inst).Invoke(v, null);
            int v2 = 0, v1 = 0;
            try
            {
                foreach (string p in Directory.EnumerateFiles(v.VaultPath, "*", SearchOption.AllDirectories))
                {
                    if (Path.GetFileName(p).StartsWith(".")) continue;
                    string head = Encoding.ASCII.GetString(File.ReadAllBytes(p), 0, 6);
                    if (head == "SFENC2") v2++; else if (head == "SFENC1") v1++;
                }
            }
            finally { vt.GetMethod("CloseVault", inst).Invoke(v, null); }
            Runner.True(v2 > 0 && v1 == 0, "every file was written in the newer format");
            v.Unlock(dek, null);
            Runner.SameFiles(before, Runner.Fingerprint(f), "after lock in the newer format + unlock");
            v.Dissolve();
        }

        // ---------- WP-56: the quiet problem log ----------

        public static void Test_Diag_NeverThrows_NeverNamesFiles_AndIsThrottled()
        {
            string home = Temp(); string old = Environment.GetEnvironmentVariable("SECUREFOLDER_HOME");
            try
            {
                Environment.SetEnvironmentVariable("SECUREFOLDER_HOME", home);
                string secret = @"C:\Users\Someone\Pictures\Private holiday\IMG_0001.jpg";
                Diag.Note("TestArea", new IOException("could not read " + secret));
                Diag.Note("TestArea", new IOException("could not read " + secret));
                Diag.Note((string)null, (Exception)null);
                string text = File.Exists(Diag.FilePath) ? File.ReadAllText(Diag.FilePath) : "";
                Runner.True(text.Length > 0 && text.Contains("TestArea"), "the kind of problem is noted");
                Runner.True(!text.Contains("Private holiday") && !text.Contains("IMG_0001") && !text.Contains("Someone"), "no folder or file name is ever written");
                int lines = text.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Length;
                Runner.True(lines == 1, "the same problem twice in a minute is one line (throttled)");
            }
            finally { Environment.SetEnvironmentVariable("SECUREFOLDER_HOME", old); try { Directory.Delete(home, true); } catch { } }
        }

        // ---------- WP-14: a renamed photo is recognised ----------

        public static void Test_Fingerprint_RenamedPhoto_KeepsItsFacts_OriginalUntouched()
        {
            string root = Temp();
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "a")); Directory.CreateDirectory(Path.Combine(root, "b"));
                string p1 = Path.Combine(root, "a", "x.jpg"); byte[] data = Bytes(100000, 5); File.WriteAllBytes(p1, data);
                DateTime t = new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc); File.SetLastWriteTimeUtc(p1, t);
                long mt = new FileInfo(p1).LastWriteTimeUtc.Ticks;
                string fp = LibraryStore.Fingerprint(p1);
                Runner.True(fp != null && fp.Length == 16, "a 16-character fingerprint");
                LibraryStore s = new LibraryStore(root);
                LibraryStore.Entry e = new LibraryStore.Entry(); e.Size = data.Length; e.Mtime = mt; e.Fp = fp; e.W = 4000; e.H = 3000;
                s.Put("a\\x.jpg", e);
                string p2 = Path.Combine(root, "b", "renamed.jpg"); File.Move(p1, p2);
                string oldRel;
                LibraryStore.Entry m = s.FindMoved("b\\renamed.jpg", p2, data.Length, mt, out oldRel);
                Runner.True(m != null && oldRel == "a\\x.jpg" && m.W == 4000, "the moved photo is found and keeps its facts");
                Runner.True(SameBytes(File.ReadAllBytes(p2), data), "the original photo is untouched");
                // a different photo of the same size and time is NOT mistaken for it
                string p3 = Path.Combine(root, "b", "other.jpg"); File.WriteAllBytes(p3, Bytes(100000, 6)); File.SetLastWriteTimeUtc(p3, t);
                string o3; Runner.True(s.FindMoved("b\\other.jpg", p3, 100000, mt, out o3) == null, "a different picture is not taken for the moved one");
                // a copy (the old place still there) is not a move
                File.Copy(p2, p1); string o4;
                Runner.True(s.FindMoved("b\\copy.jpg", p2, data.Length, mt, out o4) == null, "a copy is not a move");
            }
            finally { try { Directory.Delete(root, true); } catch { } }
        }

        // ---------- WP-17: an address that keeps asking without a key is paused ----------

        public static void Test_Phone_Strikes_PauseAnAddress_NotAPairedPhone()
        {
            string d = Temp();
            try
            {
                PhoneAccess a = new PhoneAccess(d); string said = null; a.Note = t => said = t;
                PhoneAccess.RemoteNow = "203.0.113.9";
                Runner.True(!a.IsLockedOut("203.0.113.9"), "not paused at the start");
                for (int i = 0; i < PhoneAccess.StrikeLimit - 1; i++) a.NoteBad();
                Runner.True(!a.IsLockedOut("203.0.113.9"), "not paused just below the limit");
                a.NoteBad();
                Runner.True(a.IsLockedOut("203.0.113.9"), "paused at the limit");
                Runner.True(!a.IsLockedOut("203.0.113.10"), "another address is not affected");
                Runner.True(said != null && !said.Contains("203.0.113"), "the Activity line does not repeat the address");
                PhoneAccess.RemoteNow = "203.0.113.11";
                for (int i = 0; i < 20; i++) a.NoteBad();
                a.NoteGood();
                for (int i = 0; i < 20; i++) a.NoteBad();
                Runner.True(!a.IsLockedOut("203.0.113.11"), "a valid key clears the address's record");
            }
            finally { PhoneAccess.RemoteNow = null; try { Directory.Delete(d, true); } catch { } }
        }

        private static byte[] SubArray(byte[] b, int o, int n) { byte[] r = new byte[n]; Array.Copy(b, o, r, 0, n); return r; }
        private static bool SameBytes(byte[] a, byte[] b) { if (a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }
    }
}
