// Velora - tests/core/VaultTests.cs: the vault must never lose or change a file.
// Every test fingerprints (SHA-256) every file before locking and checks every byte after unlocking.
// All folders are throwaway copies under the test root (see Runner.Guard).
using System;
using System.IO;
using System.Linq;
using SecureFolder;

namespace VeloraTests
{
    public static class VaultTests
    {
        static Vault NewVault(string folder) { Vault v = new Vault(folder); v.IndexKey = Crypto.RandomBytes(32); return v; }

        public static void Test_LockHidesEverything_UnlockRestoresEveryByte()
        {
            string f = Runner.NewFolder("plain"); Runner.MakeSample(f);
            var before = Runner.Fingerprint(f);
            Vault v = NewVault(f);
            LockResult r = v.Lock();
            Runner.True(r.Complete, "lock complete");
            Runner.True(!v.HasLooseItems(), "nothing visible in the folder while locked");
            Runner.Equal(0, Runner.Fingerprint(f).Count, "no readable file outside the vault");
            v.Unlock(null, null);
            Runner.SameFiles(before, Runner.Fingerprint(f), "after unlock");
            v.Dissolve();
        }

        public static void Test_HardenedLock_RestoresEveryByte()
        {
            string f = Runner.NewFolder("hardened"); Runner.MakeSample(f);
            var before = Runner.Fingerprint(f);
            Vault v = NewVault(f);
            Runner.True(v.Lock().Complete, "lock complete");
            v.StartSecuring(true, null); v.WaitSecured();
            v.Unlock(null, null);
            Runner.SameFiles(before, Runner.Fingerprint(f), "after hardened lock + unlock");
            v.Dissolve();
        }

        public static void Test_EncryptedLock_FilesAreUnreadable_ThenRestoreEveryByte()
        {
            string f = Runner.NewFolder("encrypted"); Runner.MakeSample(f);
            var before = Runner.Fingerprint(f);
            byte[] marker = System.Text.Encoding.UTF8.GetBytes("hello velora");
            Vault v = NewVault(f); byte[] dek = Crypto.RandomBytes(32);
            Runner.True(v.Lock().Complete, "lock complete");
            v.StartSecuring(false, dek); v.WaitSecured();
            // the closed vault refuses everyone, so open it the way Vault itself does, look, then close it again
            Type vt = typeof(Vault); var fl = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            vt.GetMethod("OpenVault", fl).Invoke(v, null);
            bool plainSeen, anyFile;
            try
            {
                var files = Directory.EnumerateFiles(v.VaultPath, "*", SearchOption.AllDirectories).Where(p => !Path.GetFileName(p).StartsWith(".")).ToList();
                anyFile = files.Count > 0;
                plainSeen = files.Any(p => Runner.Contains(File.ReadAllBytes(p), marker));
            }
            finally { vt.GetMethod("CloseVault", fl).Invoke(v, null); }
            Runner.True(anyFile, "the vault holds the files");
            Runner.True(!plainSeen, "file contents must not be readable inside the encrypted vault");
            v.Unlock(dek, null);
            Runner.SameFiles(before, Runner.Fingerprint(f), "after encrypted lock + unlock");
            v.Dissolve();
        }

        /// <summary>Velora 4.4 (gap 49): a folder that is not encrypted opens without looking at every file for encryption - and loses nothing.</summary>
        public static void Test_PlainFolder_OpensWithoutEncryptionScan_EveryByteBack()
        {
            string f = Runner.NewFolder("plain-open");
            Random rnd = new Random(5);
            for (int d = 0; d < 12; d++)
            {
                string dir = Path.Combine(f, "Person " + d); Directory.CreateDirectory(dir);
                for (int i = 0; i < 40; i++) { byte[] b = new byte[rnd.Next(500, 4000)]; rnd.NextBytes(b); File.WriteAllBytes(Path.Combine(dir, "p" + i + ".jpg"), b); }
            }
            var before = Runner.Fingerprint(f);
            Vault v = NewVault(f);
            Runner.True(v.Lock().Complete, "lock complete");
            v.StartSecuring(true, null); v.WaitSecured();              // hardened, not encrypted
            v.KnownPlain = true;
            v.Unlock(null, null);
            Runner.True(Vault.UnlockTimings.Contains("skipped"), "the encryption check was skipped (" + Vault.UnlockTimings + ")");
            Runner.SameFiles(before, Runner.Fingerprint(f), "every byte back after opening a hardened plain folder");
            // and the same folder opened the old way (every file checked) gives exactly the same result
            Runner.True(v.Lock().Complete, "lock again");
            v.StartSecuring(true, null); v.WaitSecured();
            v.KnownPlain = false;
            v.Unlock(null, null);
            Runner.True(!Vault.UnlockTimings.Contains("skipped"), "checked the old way when not known to be plain");
            Runner.SameFiles(before, Runner.Fingerprint(f), "every byte back the old way too");
            v.Dissolve();
        }

        /// <summary>The folders at one depth are restored in parallel now: 20 rounds over nested folders must never leave one file denied (gap 28 stays fixed).</summary>
        public static void Test_HardenedUnlock_NestedFolders_20Rounds_NeverLeavesAnythingDenied()
        {
            string f = Runner.NewFolder("nested20");
            Random rnd = new Random(3);
            for (int a = 0; a < 5; a++)
                for (int b = 0; b < 4; b++)
                    for (int c = 0; c < 3; c++)
                    {
                        string dir = Path.Combine(f, "A" + a, "B" + b, "C" + c); Directory.CreateDirectory(dir);
                        for (int i = 0; i < 6; i++) { byte[] x = new byte[rnd.Next(300, 2000)]; rnd.NextBytes(x); File.WriteAllBytes(Path.Combine(dir, "p" + i + ".jpg"), x); }
                    }
            var before = Runner.Fingerprint(f);
            Vault v = NewVault(f);
            for (int round = 1; round <= 20; round++)
            {
                Runner.True(v.Lock().Complete, "lock " + round);
                v.StartSecuring(true, null); v.WaitSecured();
                v.KnownPlain = true;
                v.Unlock(null, null);
                SameFilesWithRound(before, Runner.Fingerprint(f), round);   // reading every file proves none is still denied
            }
            v.Dissolve();
        }
        private static void SameFilesWithRound(System.Collections.Generic.SortedDictionary<string, string> before, System.Collections.Generic.SortedDictionary<string, string> after, int round)
        {
            Runner.Equal(before.Count, after.Count, "round " + round + ": every file is readable again");
            foreach (var kv in after) Runner.Equal(before[kv.Key], kv.Value, "round " + round + ": same bytes " + kv.Key);
        }

        /// <summary>An encrypted folder still decrypts completely (now in parallel) and is still refused without its key.</summary>
        public static void Test_EncryptedFolder_DecryptsInParallel_AndRefusesWithoutKey()
        {
            string f = Runner.NewFolder("enc-parallel");
            Random rnd = new Random(9);
            for (int d = 0; d < 8; d++)
            {
                string dir = Path.Combine(f, "Person " + d); Directory.CreateDirectory(dir);
                for (int i = 0; i < 40; i++) { byte[] b = new byte[rnd.Next(500, 6000)]; rnd.NextBytes(b); File.WriteAllBytes(Path.Combine(dir, "p" + i + ".jpg"), b); }
            }
            var before = Runner.Fingerprint(f);
            Vault v = NewVault(f); byte[] dek = Crypto.RandomBytes(32);
            Runner.True(v.Lock().Complete, "lock complete");
            v.StartSecuring(true, dek); v.WaitSecured();                // hardened AND encrypted
            v.KnownPlain = false;
            Runner.Throws(() => v.Unlock(null, null), "no key: refused (the files are encrypted)");
            Runner.Throws(() => v.Unlock(Crypto.RandomBytes(32), null), "a wrong key: refused");
            v.Unlock(dek, null);
            Runner.True(!Vault.UnlockTimings.Contains("skipped"), "an encrypted folder is never treated as plain");
            Runner.SameFiles(before, Runner.Fingerprint(f), "all 320 files decrypted, every byte back");
            v.Dissolve();
        }

        public static void Test_EncryptedFolder_AFileLockedByAnotherProgram_IsReportedStuck_NeverSilentlyDropped()
        {
            string f = Runner.NewFolder("enc-stuck");
            File.WriteAllBytes(Path.Combine(f, "a.jpg"), Crypto.RandomBytes(2000));
            File.WriteAllBytes(Path.Combine(f, "b.jpg"), Crypto.RandomBytes(2000));
            var before = Runner.Fingerprint(f);
            Vault v = NewVault(f); byte[] dek = Crypto.RandomBytes(32);
            Runner.True(v.Lock().Complete, "lock complete");
            v.StartSecuring(false, dek); v.WaitSecured();
            // the closed vault refuses everyone, so open it the way Vault itself does (same pattern as the encrypted-lock test above), hold one
            // encrypted file open (as if another program had it), then close the vault again - the held handle stays valid either way
            Type vt = typeof(Vault); var fl = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            FileStream hold;
            vt.GetMethod("OpenVault", fl).Invoke(v, null);
            try
            {
                string locked = Directory.EnumerateFiles(v.VaultPath, "*", SearchOption.AllDirectories).First(p => !Path.GetFileName(p).StartsWith("."));
                hold = new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None);
            }
            finally { vt.GetMethod("CloseVault", fl).Invoke(v, null); }
            using (hold) v.Unlock(dek, null);
            Runner.True(v.Stuck.Count == 1, "the file that could not be read (locked by another program) is reported, not silently skipped");
            Runner.True(v.Damaged.Count == 0, "a locked file is never mistaken for a damaged/tampered one");
            // while still held it could not even be moved out of the vault (the move-out step needs it free too, same as any real locked file would);
            // it stays safe inside the vault rather than lost - the other, unlocked file came out fine
            Runner.Equal(1, Runner.Fingerprint(f).Count, "the one file nothing was holding came out fine; the stuck one stayed safely inside the vault, not lost, not left half-done in the open folder");
            v.Dissolve(dek, null);          // the key again - the stuck file is still encrypted inside the vault and needs it, same as the first time
            Runner.SameFiles(before, Runner.Fingerprint(f), "once nothing holds it open any more, the next unlock/dissolve gets every byte back, the stuck file included");
        }

        public static void Test_LockUnlock_TenTimes_NoDrift()
        {
            string f = Runner.NewFolder("repeat"); Runner.MakeSample(f);
            var before = Runner.Fingerprint(f);
            Vault v = NewVault(f); byte[] dek = Crypto.RandomBytes(32);
            for (int i = 0; i < 10; i++)
            {
                Runner.True(v.Lock().Complete, "lock " + i);
                v.StartSecuring(i % 2 == 0, i % 3 == 0 ? dek : null); v.WaitSecured();
                v.Unlock(i % 3 == 0 ? dek : null, null);
            }
            Runner.SameFiles(before, Runner.Fingerprint(f), "after 10 mixed lock/unlock cycles");
            v.Dissolve();
        }

        public static void Test_RemoveProtection_KeepsEveryByte()
        {
            string f = Runner.NewFolder("dissolve"); Runner.MakeSample(f);
            var before = Runner.Fingerprint(f);
            Vault v = NewVault(f); byte[] dek = Crypto.RandomBytes(32);
            Runner.True(v.Lock().Complete, "lock complete");
            v.StartSecuring(true, dek); v.WaitSecured();
            v.Dissolve(dek, null);
            Runner.SameFiles(before, Runner.Fingerprint(f), "after removing protection from a locked, encrypted folder");
            Runner.True(!Directory.Exists(Path.Combine(f, Vault.VaultName)), "the vault folder is gone");
        }

        public static void Test_WrongKey_NeverDestroysData()
        {
            // what happens if an encrypted vault is opened with the wrong key: files must not be lost
            string f = Runner.NewFolder("wrongkey"); Runner.MakeSample(f);
            var before = Runner.Fingerprint(f);
            Vault v = NewVault(f); byte[] dek = Crypto.RandomBytes(32);
            Runner.True(v.Lock().Complete, "lock complete");
            v.StartSecuring(false, dek); v.WaitSecured();
            Runner.Throws(() => v.Unlock(Crypto.RandomBytes(32), null), "a wrong key must be refused");
            Runner.Equal(0, Runner.Fingerprint(f).Count, "after a refused key nothing is out of the vault");
            v.Lock();
            v.Unlock(dek, null);
            Runner.SameFiles(before, Runner.Fingerprint(f), "after a wrong-key attempt, then the right key");
            v.Dissolve();
        }
    }
}
