// Velora - tests/core/SecurityTests.cs: step 7 security upgrades, all on settings objects in memory (no folder is touched).
//   * PBKDF2 600k for everything new; old 150k secrets re-hashed the next time they are entered (keys re-wrapped)
//   * one approval PIN (old Copy-out password = PIN; old Paste-in keeps working until a new PIN is set)
//   * recovery code (128 bits, shown once) replaces the security question
using System;
using System.Text;
using SecureFolder;

namespace VeloraTests
{
    public static class SecurityTests
    {
        /// <summary>A folder exactly as SecureFolder stored it: three passwords + a question, all at 150k, encrypted.</summary>
        private static FolderConfig Legacy(out byte[] dek)
        {
            FolderConfig f = new FolderConfig();
            f.FolderPath = @"C:\velora-test\Legacy";
            f.Iterations = Crypto.LegacyIterations;
            // what SecureFolder wrote: no per-secret count, so everything uses the folder's 150k
            foreach (PwKind k in new[] { PwKind.Open, PwKind.Copy, PwKind.Paste })
            {
                string pw = k == PwKind.Open ? "openpass123" : k == PwKind.Copy ? "copypass123" : "pastepass123";
                Secret s = k == PwKind.Open ? f.Open : k == PwKind.Copy ? f.Copy : f.Paste;
                s.Salt = Crypto.RandomBytes(16);
                s.Verifier = Crypto.Slice(Crypto.Derive(pw, s.Salt, Crypto.LegacyIterations), 0, 32);
            }
            f.Question = "First school?";
            f.AnsSalt = Crypto.RandomBytes(16);
            byte[] d = Crypto.Derive(Crypto.NormalizeAnswer("St Marys"), f.AnsSalt, Crypto.LegacyIterations);
            f.AnsVerifier = Crypto.Slice(d, 0, 32);
            f.HintSealed = Crypto.Seal(Encoding.UTF8.GetBytes("church"), Crypto.Slice(d, 32, 32));
            dek = Crypto.RandomBytes(32);
            f.KekSalt = Crypto.RandomBytes(16);
            f.DekByPw = Crypto.Seal(dek, Crypto.Slice(Crypto.Derive("openpass123", f.KekSalt, Crypto.LegacyIterations), 32, 32));
            f.DekByAns = Crypto.Seal(dek, Crypto.Slice(d, 32, 32));
            return f;
        }

        private static FolderConfig RoundTrip(FolderConfig f)
        {
            Config c = new Config(); c.Folders.Add(f);
            return Config.Deserialize(c.Serialize()).Folders[0];
        }

        public static void Test_Derive_CurrentStrength()
        {
            Runner.Equal(600000, Crypto.DefaultIterations, "PBKDF2 rounds for everything new");
            FolderConfig f = new FolderConfig(); f.SetPassword(PwKind.Open, "abcdefgh12");
            Runner.Equal(600000, f.Open.Iter, "a new password is hashed at 600k");
            Runner.True(!f.Weak(PwKind.Open), "and is not weak");
        }

        public static void Test_Legacy_StillOpens_AndIsStrengthened()
        {
            byte[] dek; FolderConfig f = Legacy(out dek);
            f = RoundTrip(f);                                                // old settings text (no velora= line) still loads
            Runner.True(f.Weak(PwKind.Open), "old secret marked weak");
            Runner.True(f.CheckPassword(PwKind.Open, "openpass123"), "old Open password still works");
            Runner.True(!f.Strengthen(PwKind.Open, "wrongpass123"), "a wrong password changes nothing");
            Runner.True(f.Strengthen(PwKind.Open, "openpass123"), "right password re-hashes");
            Runner.Equal(600000, f.Open.Iter, "Open now 600k");
            Runner.Equal(600000, f.KekIter, "encryption key re-wrapped at 600k");
            f = RoundTrip(f);
            Runner.True(f.CheckPassword(PwKind.Open, "openpass123"), "still opens after saving");
            Runner.True(!f.CheckPassword(PwKind.Open, "openpass124"), "and refuses a wrong one");
            Runner.True(Crypto.FixedTimeEquals(dek, f.DekFromPassword("openpass123")), "the SAME encryption key comes back (files stay readable)");
            Runner.True(!f.Strengthen(PwKind.Open, "openpass123"), "nothing more to do the second time");
        }

        public static void Test_Legacy_Answer_Strengthened_KeepsKeyRecovery()
        {
            byte[] dek; FolderConfig f = Legacy(out dek);
            Runner.Equal("church", f.CheckAnswer("  st marys "), "old answer + hint still work");
            Runner.True(f.StrengthenAnswer("St Marys"), "answer re-hashed");
            f = RoundTrip(f);
            Runner.Equal(600000, f.AnsIter, "answer at 600k");
            Runner.Equal("church", f.CheckAnswer("st marys"), "hint survives");
            Runner.True(Crypto.FixedTimeEquals(dek, f.DekFromAnswer("ST MARYS")), "the key can still be recovered with the answer");
        }

        public static void Test_Pin_OldCopyIsPin_OldPasteStillWorks_UntilNewPin()
        {
            byte[] dek; FolderConfig f = Legacy(out dek);
            f.PinMode = true;                                                // what the helper's one-time move does
            f = RoundTrip(f);
            Runner.True(f.PinMode, "PIN mode is saved");
            Runner.True(f.CheckPassword(PwKind.Copy, "copypass123"), "old Copy-out password = the PIN for copying out");
            Runner.True(f.CheckPassword(PwKind.Paste, "copypass123"), "the PIN also lets things in");
            Runner.True(f.CheckPassword(PwKind.Paste, "pastepass123"), "the old Paste-in password still works for now");
            Runner.True(!f.CheckPassword(PwKind.Paste, "openpass123"), "the Open password is not an approval");
            f.SetPassword(PwKind.Copy, "482916");
            f = RoundTrip(f);
            Runner.True(f.CheckPassword(PwKind.Copy, "482916") && f.CheckPassword(PwKind.Paste, "482916"), "new PIN works for both");
            Runner.True(!f.CheckPassword(PwKind.Paste, "pastepass123"), "the old Paste-in password is retired with the new PIN");
            Runner.True(!f.CheckPassword(PwKind.Copy, "copypass123"), "and so is the old Copy-out password");
        }

        public static void Test_Pin_Rules()
        {
            foreach (string ok in new[] { "482916", "90210377", "copypass123" }) Runner.True(HelperService.PinRules(ok) == null, ok + " allowed");
            foreach (string bad in new[] { "", "12345", "123456", "654321", "000000", "1234567890123", "abc123" }) Runner.True(HelperService.PinRules(bad) != null, "'" + bad + "' refused");
        }

        public static void Test_Pin_SameAsOther()
        {
            FolderConfig f = new FolderConfig(); f.PinMode = true;
            f.SetPassword(PwKind.Open, "openpass123"); f.SetPassword(PwKind.Copy, "482916");
            Runner.True(f.SameAsOther(PwKind.Copy, "openpass123") == PwKind.Open, "PIN may not equal the Open password");
            Runner.True(f.SameAsOther(PwKind.Copy, "482916") == null, "re-setting the same PIN is not 'another' secret");
        }

        public static void Test_RecoveryCode_Format_And_Strength()
        {
            string a = Crypto.NewRecoveryCode(), b = Crypto.NewRecoveryCode();
            Runner.True(a != b, "random");
            Runner.True(System.Text.RegularExpressions.Regex.IsMatch(a, "^[0-9A-HJKMNP-TV-Z]{5}(-[0-9A-HJKMNP-TV-Z]{5}){4}-[0-9A-HJKMNP-TV-Z]$"), "26 symbols in groups: " + a);
            Runner.Equal(26, Crypto.NormalizeCode(a).Length, "26 x 5 bits = 128 random bits + 2");
            Runner.Equal(Crypto.NormalizeCode(a), Crypto.NormalizeCode(" " + a.ToLowerInvariant().Replace("-", " ") + " "), "case/spaces/dashes ignored");
            Runner.Equal("0110", Crypto.NormalizeCode("OIlo"), "O->0, I/L->1");
        }

        public static void Test_RecoveryCode_ReplacesQuestion()
        {
            byte[] dek; FolderConfig f = Legacy(out dek);
            string code = f.SetRecoveryCode();
            f.WrapDekAns(dek, code);
            f = RoundTrip(f);
            Runner.True(f.RecoveryCode && f.RecoveryEnabled && f.Question == "", "question retired");
            Runner.True(f.CheckAnswer("St Marys") == null, "the old answer no longer works");
            Runner.True(f.CheckAnswer(code.ToLowerInvariant()) != null, "the code works (any case)");
            Runner.True(f.CheckAnswer(code.Substring(0, 25) + (code[25] == '0' ? "1" : "0")) == null, "one wrong symbol is refused");
            Runner.True(Crypto.FixedTimeEquals(dek, f.DekFromAnswer(code)), "the code can recover the encryption key");
            Runner.Equal(600000, f.AnsIter, "code hashed at 600k");
        }

        public static void Test_FallbackWindow_HasNoExtensions()
        {
            string a = Agent.EdgeAppArgs("http://127.0.0.1:8765/enter?t=abc", @"C:\Users\x\AppData\Local\Velora\EdgeApp");
            Runner.True(a.Contains("--app=\"http://127.0.0.1:8765/enter?t=abc\""), "app mode (no tabs, no address bar)");
            Runner.True(a.Contains("--user-data-dir=\"C:\\Users\\x\\AppData\\Local\\Velora\\EdgeApp\""), "Velora's own profile, never yours");
            Runner.True(a.Contains("--disable-extensions") && a.Contains("--disable-sync"), "no extensions, no sync");
        }

        public static void Test_Labels()
        {
            Runner.Equal("approval PIN", Kinds.Label(PwKind.Paste, true), "paste in PIN mode");
            Runner.Equal("approval PIN", Kinds.Label(PwKind.Copy, true), "copy in PIN mode");
            Runner.Equal("Open password", Kinds.Label(PwKind.Open, true), "open stays a password");
            Runner.Equal("Paste-in password", Kinds.Label(PwKind.Paste, false), "old folders unchanged");
        }
    }
}
