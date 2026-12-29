// SecureFolder - Config.cs
// Owned ONLY by the SYSTEM helper. Lives in C:\ProgramData\SecureFolder (readable/writable only by SYSTEM and
// Administrators) and is DPAPI-encrypted with the machine key. Your normal account never reads it - every
// password check goes through the helper, which also keeps the wrong-password slowdown across restarts.
//
// Each protected folder has three passwords:
//   Open  - to enter the folder (Explorer tab or any Save As / Open box)
//   Copy  - to copy/cut/drag anything out of it
//   Paste - to paste/drop/save anything new into it
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SecureFolder
{
    public enum PwKind { Open, Copy, Paste }

    internal static class Kinds
    {
        public static string Name(PwKind k)
        {
            return k == PwKind.Open ? "Open" : (k == PwKind.Copy ? "Copy-out" : "Paste-in");
        }

        public static string Cap(string s) { return string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1); }

        /// <summary>What Velora calls it on screen: one approval PIN covers copy-out, paste-in and saving.</summary>
        public static string Label(PwKind k, bool pinMode)
        {
            if (pinMode && k != PwKind.Open) return "approval PIN";
            return Name(k) + " password";
        }
    }

    internal sealed class Secret
    {
        public byte[] Salt, Verifier;
        public int Iter;                     // Velora: this secret's own PBKDF2 count (0 = the folder's legacy count)
    }

    internal sealed class FolderConfig
    {
        public string FolderPath;
        public int Iterations = Crypto.DefaultIterations;
        public Secret Open = new Secret(), Copy = new Secret(), Paste = new Secret();
        public string Question;
        public byte[] AnsSalt, AnsVerifier, HintSealed;
        public bool RecoveryEnabled = true;
        public bool RecoveryCode;            // Velora: recovery is a one-time recovery code (not a security question)
        public int AnsIter, KekIter;         // Velora: own PBKDF2 counts of the answer/code and of the key wrap (0 = legacy)
        public bool PinMode;                 // Velora: ONE approval PIN (the Copy secret) for copy-out, paste-in and saving
        public int Failures;                 // wrong passwords/answers in a row (persisted)
        public long LockedUntilTicks;        // UTC ticks until which guesses are refused (persisted)
        public string RootId;                // identity of the protected folder (volume + NTFS id): detects a swapped folder

        // ---- options ----
        public bool Hardened = true;         // lock every file inside (owner SYSTEM + deny everyone) while locked
        public bool Encrypted;               // encrypt file contents while locked (small folders)
        public bool HideLocked;              // hide the folder itself while locked
        public bool HiddenByUs;              // we set Hidden+System on the folder (so we only undo what we did)
        public int IdleMinutes = -1;         // auto-lock for this folder: -1 = use the default, 0 = never

        // ---- intruder alert ----
        public int AlertCount;               // wrong attempts since you last opened it
        public long AlertLastTicks;
        public long LastOpenedTicks;         // when it was last opened (shown on the dashboard)

        // ---- keys ----
        public byte[] IndexKey;              // seals the vault's name index (so names survive a Windows reinstall with a backup kit)
        public byte[] KekSalt, DekByPw, DekByAns;   // encryption key, wrapped by the Open password and by the security answer

        private int It(int own) { return own > 0 ? own : Iterations; }

        /// <summary>True when this secret was hashed with fewer rounds than Velora uses now.</summary>
        public bool Weak(PwKind k) { return Get(k).Salt != null && It(Get(k).Iter) < Crypto.DefaultIterations; }

        /// <summary>Encryption key unlocked with the Open password (null if not encrypted / wrong).</summary>
        public byte[] DekFromPassword(string openPw)
        {
            if (DekByPw == null || KekSalt == null) return null;
            try { return Crypto.Open(DekByPw, Crypto.Slice(Crypto.Derive(openPw, KekSalt, It(KekIter)), 32, 32)); } catch { return null; }
        }

        public byte[] DekFromAnswer(string answer)
        {
            if (DekByAns == null || AnsSalt == null) return null;
            try { return Crypto.Open(DekByAns, Crypto.Slice(Crypto.Derive(Norm(answer), AnsSalt, It(AnsIter)), 32, 32)); } catch { return null; }
        }

        /// <summary>Stores the encryption key wrapped by the Open password.</summary>
        public void WrapDekPw(byte[] dek, string openPw)
        {
            KekSalt = Crypto.RandomBytes(Crypto.SaltSize);
            KekIter = Crypto.DefaultIterations;
            DekByPw = Crypto.Seal(dek, Crypto.Slice(Crypto.Derive(openPw, KekSalt, KekIter), 32, 32));
        }

        /// <summary>Stores the encryption key wrapped by the security answer (so "Forgot password" can still recover it).</summary>
        public void WrapDekAns(byte[] dek, string answerOrNull)
        {
            DekByAns = (dek != null && answerOrNull != null && RecoveryEnabled && AnsSalt != null)
                ? Crypto.Seal(dek, Crypto.Slice(Crypto.Derive(Norm(answerOrNull), AnsSalt, It(AnsIter)), 32, 32))
                : null;
        }

        public void ClearDek() { KekSalt = null; DekByPw = null; DekByAns = null; }

        public string Name { get { return Path.GetFileName(FolderPath); } }

        private Secret Get(PwKind k) { return k == PwKind.Open ? Open : (k == PwKind.Copy ? Copy : Paste); }

        public void SetPassword(PwKind k, string password)
        {
            Secret s = Get(k);
            s.Salt = Crypto.RandomBytes(Crypto.SaltSize);
            s.Iter = Crypto.DefaultIterations;
            s.Verifier = Crypto.Slice(Crypto.Derive(password, s.Salt, s.Iter), 0, 32);
            if (PinMode && k == PwKind.Copy) Paste = new Secret();   // a new PIN retires the old Paste-in password for good
        }

        /// <summary>
        /// Velora: re-hashes a secret that was just entered correctly at today's strength (fresh salt), and re-wraps the
        /// encryption key with it when it is the Open password. Nothing for the user to do. True if anything changed.
        /// </summary>
        public bool Strengthen(PwKind k, string password)
        {
            if (string.IsNullOrEmpty(password)) return false;
            bool changed = false;
            Secret s = Get(k);
            if (PinMode && k == PwKind.Paste) s = Copy;                // paste-in is approved with the PIN
            if (s.Salt != null && It(s.Iter) < Crypto.DefaultIterations && CheckSecret(s, password))
            {
                s.Salt = Crypto.RandomBytes(Crypto.SaltSize); s.Iter = Crypto.DefaultIterations;
                s.Verifier = Crypto.Slice(Crypto.Derive(password, s.Salt, s.Iter), 0, 32);
                changed = true;
            }
            if (k == PwKind.Open && DekByPw != null && KekSalt != null && It(KekIter) < Crypto.DefaultIterations)
            {
                byte[] dek = DekFromPassword(password);
                if (dek != null) { WrapDekPw(dek, password); changed = true; }
            }
            return changed;
        }

        /// <summary>Velora: the same for the recovery answer / code (its check, its hint and the key it can recover).</summary>
        public bool StrengthenAnswer(string answer)
        {
            if (AnsSalt == null || It(AnsIter) >= Crypto.DefaultIterations) return false;
            string hint = CheckAnswer(answer);
            if (hint == null) return false;
            bool hadDek = DekByAns != null;
            byte[] dek = hadDek ? DekFromAnswer(answer) : null;
            if (hadDek && dek == null) return false;                   // never drop a recovery path we could not re-wrap
            AnsSalt = Crypto.RandomBytes(Crypto.SaltSize); AnsIter = Crypto.DefaultIterations;
            byte[] d = Crypto.Derive(Norm(answer), AnsSalt, AnsIter);
            AnsVerifier = Crypto.Slice(d, 0, 32);
            HintSealed = Crypto.Seal(Encoding.UTF8.GetBytes(hint), Crypto.Slice(d, 32, 32));
            if (hadDek) DekByAns = Crypto.Seal(dek, Crypto.Slice(d, 32, 32));
            return true;
        }

        private string Norm(string answer) { return RecoveryCode ? Crypto.NormalizeCode(answer) : Crypto.NormalizeAnswer(answer); }

        public bool CheckPassword(PwKind k, string password)
        {
            Secret s = Get(k);
            if (string.IsNullOrEmpty(password)) return false;
            if (PinMode && k == PwKind.Paste)
            {
                // one approval PIN: paste-in takes the PIN; the old Paste-in password keeps working until a new PIN is set
                if (CheckSecret(Copy, password)) return true;
                return CheckSecret(Paste, password);
            }
            return CheckSecret(s, password);
        }

        private bool CheckSecret(Secret s, string password)
        {
            if (s.Salt == null || s.Verifier == null || string.IsNullOrEmpty(password)) return false;
            return Crypto.FixedTimeEquals(Crypto.Slice(Crypto.Derive(password, s.Salt, It(s.Iter)), 0, 32), s.Verifier);
        }

        /// <summary>Returns the kind of another of this folder's passwords that equals <paramref name="password"/>, or null.</summary>
        public PwKind? SameAsOther(PwKind k, string password)
        {
            foreach (PwKind o in new PwKind[] { PwKind.Open, PwKind.Copy, PwKind.Paste })
            {
                if (o == k || (PinMode && k != PwKind.Open && o != PwKind.Open)) continue;   // the PIN is not "another" secret of itself
                if (CheckSecret(Get(o), password)) return o;
            }
            return null;
        }

        public void SetRecovery(string question, string answer, string hint, bool enabled)
        {
            RecoveryEnabled = enabled;
            RecoveryCode = false;
            Question = (question ?? "").Trim();
            AnsSalt = Crypto.RandomBytes(Crypto.SaltSize);
            AnsIter = Crypto.DefaultIterations;
            byte[] d = Crypto.Derive(Crypto.NormalizeAnswer(answer ?? ""), AnsSalt, AnsIter);
            AnsVerifier = Crypto.Slice(d, 0, 32);
            HintSealed = Crypto.Seal(Encoding.UTF8.GetBytes(hint ?? ""), Crypto.Slice(d, 32, 32));
        }

        /// <summary>Velora: recovery by a new one-time recovery code (replaces any security question). Returns the code.</summary>
        public string SetRecoveryCode()
        {
            string code = Crypto.NewRecoveryCode();
            RecoveryEnabled = true; RecoveryCode = true; Question = "";
            AnsSalt = Crypto.RandomBytes(Crypto.SaltSize);
            AnsIter = Crypto.DefaultIterations;
            byte[] d = Crypto.Derive(Crypto.NormalizeCode(code), AnsSalt, AnsIter);
            AnsVerifier = Crypto.Slice(d, 0, 32);
            HintSealed = Crypto.Seal(new byte[0], Crypto.Slice(d, 32, 32));
            return code;
        }

        /// <summary>Returns the hint if the answer is right, otherwise null.</summary>
        public string CheckAnswer(string answer)
        {
            if (AnsSalt == null || AnsVerifier == null) return null;
            byte[] d = Crypto.Derive(Norm(answer), AnsSalt, It(AnsIter));
            if (!Crypto.FixedTimeEquals(Crypto.Slice(d, 0, 32), AnsVerifier)) return null;
            try { return Encoding.UTF8.GetString(Crypto.Open(HintSealed, Crypto.Slice(d, 32, 32))); }
            catch { return ""; }
        }

        // ---------- brute-force slowdown (persisted, so restarting does not reset it) ----------
        /// <summary>Null if a guess is allowed now, otherwise a message saying how long to wait.</summary>
        public const int MaxTries = 3;

        /// <summary>How long a folder stays locked out after 3 wrong attempts (1 hour; tests may shorten it).</summary>
        public static TimeSpan Lockout
        {
            get
            {
                string s = Environment.GetEnvironmentVariable("SECUREFOLDER_LOCKOUT_SECONDS");   // used only for testing
                int sec;
                if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SECUREFOLDER_PIPE")) && int.TryParse(s, out sec) && sec > 0) return TimeSpan.FromSeconds(sec);
                return TimeSpan.FromHours(1);
            }
        }

        public bool LockedOut { get { return new DateTime(LockedUntilTicks, DateTimeKind.Utc) > DateTime.UtcNow; } }

        /// <summary>
        /// Null if a guess is allowed now. During the lockout EVERY attempt is refused - even the right password.
        /// When the lockout has ended, the folder gets a fresh 3 attempts.
        /// </summary>
        public string Gate()
        {
            DateTime until = new DateTime(LockedUntilTicks, DateTimeKind.Utc);
            if (until > DateTime.UtcNow)
                return "Locked out after " + MaxTries + " wrong attempts. Try again after " + until.ToLocalTime().ToString("t")
                    + " (in " + FormatWait(until - DateTime.UtcNow) + ").";
            if (LockedUntilTicks != 0) { LockedUntilTicks = 0; Failures = 0; }     // lockout over: fresh attempts
            return null;
        }

        /// <summary>Counts a wrong attempt; returns the message to show.</summary>
        public string Fail()
        {
            Failures++;
            if (Failures >= MaxTries)
            {
                DateTime until = DateTime.UtcNow + Lockout;
                LockedUntilTicks = until.Ticks;
                return MaxTries + " wrong attempts. This folder is now locked for " + FormatWait(Lockout) + " (until "
                    + until.ToLocalTime().ToString("t") + "), and Windows is being locked.";
            }
            int left = MaxTries - Failures;
            return "Wrong. " + left + " attempt" + (left == 1 ? "" : "s") + " left before Windows locks and this folder is locked for " + FormatWait(Lockout) + ".";
        }

        public void Success() { Failures = 0; LockedUntilTicks = 0; }

        private static string FormatWait(TimeSpan t)
        {
            if (t.TotalSeconds < 90) return Math.Ceiling(t.TotalSeconds) + " s";
            if (t.TotalMinutes < 59.5) return Math.Ceiling(t.TotalMinutes) + " min";
            return Math.Round(t.TotalHours, 1) + " hour" + (Math.Round(t.TotalHours, 1) == 1 ? "" : "s");
        }
    }

    internal sealed class Config
    {
        public readonly List<FolderConfig> Folders = new List<FolderConfig>();
        public int IdleMinutes = 5;          // auto-lock everything after this much inactivity (0 = off)
        public string Hotkey = "9:76";       // panic key "modifiers:virtual-key" - default Win(8)+Alt(1) + L(0x4C)
        public byte[] LogKey;                // seals the activity log entries (tamper evidence)
        public bool PcLock = true;           // lock Windows (like Win+L) on every 3rd wrong attempt in a row

        // ---- 7.0.0: Velora's own MASTER password (for changes to Velora itself; it never opens a folder) ----
        public Secret Master = new Secret();  // only a salted, stretched check of it - the password itself is never stored; empty = none set
        public int AppFailures;               // wrong tries in a row at an app-level question (master OR any folder's Open password) - separate from every folder's own count
        public long AppLockedUntilTicks;      // UTC ticks until which app-level guesses are refused
        public bool HasMaster { get { return Master.Salt != null && Master.Verifier != null; } }
        public bool MasterOffered;            // the one-time offer "set a master password?" was shown (answered or skipped): it is never shown again by itself

        public void SetMaster(string password)
        {
            Master = new Secret();
            Master.Salt = Crypto.RandomBytes(Crypto.SaltSize);
            Master.Iter = Crypto.DefaultIterations;
            Master.Verifier = Crypto.Slice(Crypto.Derive(password, Master.Salt, Master.Iter), 0, 32);
        }
        public void ClearMaster() { Master = new Secret(); }
        public bool CheckMaster(string password)
        {
            if (!HasMaster || string.IsNullOrEmpty(password)) return false;
            return Crypto.FixedTimeEquals(Crypto.Slice(Crypto.Derive(password, Master.Salt, Master.Iter > 0 ? Master.Iter : Crypto.DefaultIterations), 0, 32), Master.Verifier);
        }

        /// <summary>Null if an app-level guess is allowed now, otherwise how long to wait (3 wrong in a row = locked for the folder lockout time; every attempt is refused until then).</summary>
        public string AppGate()
        {
            DateTime until = new DateTime(AppLockedUntilTicks, DateTimeKind.Utc);
            if (until > DateTime.UtcNow) return "Locked out after " + FolderConfig.MaxTries + " wrong passwords. Try again after " + until.ToLocalTime().ToString("t") + ".";
            if (AppLockedUntilTicks != 0) { AppLockedUntilTicks = 0; AppFailures = 0; }
            return null;
        }
        public string AppFail()
        {
            AppFailures++;
            if (AppFailures >= FolderConfig.MaxTries)
            {
                AppLockedUntilTicks = (DateTime.UtcNow + FolderConfig.Lockout).Ticks;
                return "Wrong. " + FolderConfig.MaxTries + " wrong passwords in a row: Velora's own settings are locked for " + (FolderConfig.Lockout.TotalMinutes >= 59.5 ? "1 hour" : Math.Ceiling(FolderConfig.Lockout.TotalSeconds) + " s") + ". Your folders' own passwords are not affected.";
            }
            int left = FolderConfig.MaxTries - AppFailures;
            return "Wrong. " + left + " attempt" + (left == 1 ? "" : "s") + " left before Velora's own settings are locked.";
        }
        public void AppSuccess() { AppFailures = 0; AppLockedUntilTicks = 0; }

        /// <summary>The real, never-redirected app folder - what AppDir always is unless a test both sets SECUREFOLDER_HOME AND this
        /// marker already exists here. Computed the same way regardless of any environment variable, so nothing can point this
        /// check itself somewhere else.</summary>
        private static string RealAppDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SecureFolder"); } }

        /// <summary>SECUREFOLDER_PIPE and SECUREFOLDER_HOME exist only for the test harness, but an environment variable alone
        /// can be set by any local account on its own processes - not a real barrier in an installed copy of Velora. This is the
        /// second thing that must also be true: a marker file at the REAL app folder (never itself moved by SECUREFOLDER_HOME),
        /// which an ordinary account cannot create there (Windows' own default permissions on %ProgramData% - an administrator,
        /// or the test setup script run on a machine where the account already is one, can). Without this file present, both
        /// environment variables are ignored everywhere.</summary>
        public static bool TestOverridesAllowed
        {
            get { try { return File.Exists(Path.Combine(RealAppDir, "allow-test-mode.marker")); } catch { return false; } }
        }

        public static string AppDir
        {
            get
            {
                string over = Environment.GetEnvironmentVariable("SECUREFOLDER_HOME");   // used only for testing, and only with TestOverridesAllowed
                if (!string.IsNullOrEmpty(over) && TestOverridesAllowed) return over;
                return RealAppDir;
            }
        }
        public static string ConfigPath { get { return Path.Combine(AppDir, "config.dat"); } }

        public void Save()
        {
            Directory.CreateDirectory(AppDir);
            Crypto.WriteAllBytesAtomic(ConfigPath, Crypto.Protect(Serialize()));
        }

        /// <summary>Plain settings text (encrypted by Save; sealed with a kit password for backup kits).</summary>
        public byte[] Serialize()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("v=3\n");
            sb.Append("idle=").Append(IdleMinutes).Append('\n');
            sb.Append("hotkey=").Append(Hotkey).Append('\n');
            sb.Append("pclock=").Append(PcLock ? 1 : 0).Append('\n');
            if (MasterOffered) sb.Append("master.offered=1\n");
            if (HasMaster) { Put(sb, "master.salt", Master.Salt); Put(sb, "master.ver", Master.Verifier); sb.Append("master.iter=").Append(Master.Iter).Append('\n'); }
            if (AppFailures != 0 || AppLockedUntilTicks != 0) sb.Append("app.fail=").Append(AppFailures).Append('\n').Append("app.until=").Append(AppLockedUntilTicks).Append('\n');
            Put(sb, "logkey", LogKey);
            for (int i = 0; i < Folders.Count; i++)
            {
                FolderConfig f = Folders[i];
                string p = "f" + i + ".";
                Put(sb, p + "path", Encoding.UTF8.GetBytes(f.FolderPath));
                sb.Append(p).Append("iter=").Append(f.Iterations).Append('\n');
                Put(sb, p + "opensalt", f.Open.Salt); Put(sb, p + "openver", f.Open.Verifier);
                Put(sb, p + "copysalt", f.Copy.Salt); Put(sb, p + "copyver", f.Copy.Verifier);
                Put(sb, p + "pastesalt", f.Paste.Salt); Put(sb, p + "pastever", f.Paste.Verifier);
                Put(sb, p + "question", Encoding.UTF8.GetBytes(f.Question ?? ""));
                Put(sb, p + "anssalt", f.AnsSalt); Put(sb, p + "ansver", f.AnsVerifier);
                Put(sb, p + "hint", f.HintSealed);
                sb.Append(p).Append("recovery=").Append(f.RecoveryEnabled ? 1 : 0).Append('\n');
                sb.Append(p).Append("fail=").Append(f.Failures).Append('\n');
                sb.Append(p).Append("until=").Append(f.LockedUntilTicks).Append('\n');
                if (!string.IsNullOrEmpty(f.RootId)) sb.Append(p).Append("rootid=").Append(f.RootId).Append('\n');
                sb.Append(p).Append("opts=").Append(f.Hardened ? 1 : 0).Append(',').Append(f.Encrypted ? 1 : 0).Append(',')
                  .Append(f.HideLocked ? 1 : 0).Append(',').Append(f.HiddenByUs ? 1 : 0).Append(',').Append(f.IdleMinutes).Append('\n');
                sb.Append(p).Append("alert=").Append(f.AlertCount).Append(',').Append(f.AlertLastTicks).Append('\n');
                sb.Append(p).Append("lastopen=").Append(f.LastOpenedTicks).Append('\n');
                // Velora (older SecureFolder ignores this key)
                sb.Append(p).Append("velora=").Append(f.Open.Iter).Append(',').Append(f.Copy.Iter).Append(',').Append(f.Paste.Iter).Append(',')
                  .Append(f.AnsIter).Append(',').Append(f.KekIter).Append(',').Append(f.RecoveryCode ? 1 : 0).Append(',').Append(f.PinMode ? 1 : 0).Append('\n');
                Put(sb, p + "indexkey", f.IndexKey); Put(sb, p + "keksalt", f.KekSalt); Put(sb, p + "dekpw", f.DekByPw); Put(sb, p + "dekans", f.DekByAns);
            }
            return Encoding.UTF8.GetBytes(sb.ToString());
        }

        private static void Put(StringBuilder sb, string k, byte[] v)
        {
            if (v == null) return;
            sb.Append(k).Append('=').Append(Convert.ToBase64String(v)).Append('\n');
        }

        private static byte[] Opt(Dictionary<string, string> kv, string k)
        {
            string v;
            return kv.TryGetValue(k, out v) ? Convert.FromBase64String(v) : null;
        }

        public static Config Load()
        {
            if (!File.Exists(ConfigPath)) return new Config();
            return Deserialize(Crypto.Unprotect(File.ReadAllBytes(ConfigPath)));
        }

        public static Config Deserialize(byte[] plain)
        {
            Config c = new Config();
            string text = Encoding.UTF8.GetString(plain);
            Dictionary<string, string> kv = new Dictionary<string, string>();
            foreach (string line in text.Split('\n'))
            {
                int i = line.IndexOf('=');
                if (i > 0) kv[line.Substring(0, i)] = line.Substring(i + 1);
            }
            string idle;
            if (kv.TryGetValue("idle", out idle)) int.TryParse(idle, out c.IdleMinutes);
            string hk;
            if (kv.TryGetValue("hotkey", out hk) && hk.Contains(":")) c.Hotkey = hk;
            string pl;
            if (kv.TryGetValue("pclock", out pl)) c.PcLock = pl == "1";
            c.LogKey = Opt(kv, "logkey");
            c.Master.Salt = Opt(kv, "master.salt"); c.Master.Verifier = Opt(kv, "master.ver");
            string mv;
            if (kv.TryGetValue("master.iter", out mv)) int.TryParse(mv, out c.Master.Iter);
            c.MasterOffered = kv.TryGetValue("master.offered", out mv) && mv == "1";
            if (kv.TryGetValue("app.fail", out mv)) int.TryParse(mv, out c.AppFailures);
            if (kv.TryGetValue("app.until", out mv)) long.TryParse(mv, out c.AppLockedUntilTicks);
            for (int i = 0; kv.ContainsKey("f" + i + ".path"); i++)
            {
                string p = "f" + i + ".";
                FolderConfig f = new FolderConfig();
                f.FolderPath = Encoding.UTF8.GetString(B(kv, p + "path"));
                f.Iterations = int.Parse(kv[p + "iter"]);
                f.Open.Salt = B(kv, p + "opensalt"); f.Open.Verifier = B(kv, p + "openver");
                f.Copy.Salt = B(kv, p + "copysalt"); f.Copy.Verifier = B(kv, p + "copyver");
                f.Paste.Salt = Opt(kv, p + "pastesalt"); f.Paste.Verifier = Opt(kv, p + "pastever");   // gone once a PIN replaced it
                f.Question = Encoding.UTF8.GetString(Opt(kv, p + "question") ?? new byte[0]);
                f.AnsSalt = Opt(kv, p + "anssalt"); f.AnsVerifier = Opt(kv, p + "ansver");
                f.HintSealed = Opt(kv, p + "hint");
                string v;
                if (kv.TryGetValue(p + "recovery", out v)) f.RecoveryEnabled = v == "1";
                if (kv.TryGetValue(p + "fail", out v)) int.TryParse(v, out f.Failures);
                if (kv.TryGetValue(p + "until", out v)) long.TryParse(v, out f.LockedUntilTicks);
                if (kv.TryGetValue(p + "rootid", out v)) f.RootId = v;   // missing in older settings: recorded on first start
                if (kv.TryGetValue(p + "opts", out v))
                {
                    string[] o = v.Split(',');
                    if (o.Length >= 5) { f.Hardened = o[0] == "1"; f.Encrypted = o[1] == "1"; f.HideLocked = o[2] == "1"; f.HiddenByUs = o[3] == "1"; int.TryParse(o[4], out f.IdleMinutes); }
                }
                if (kv.TryGetValue(p + "alert", out v))
                {
                    string[] o = v.Split(',');
                    if (o.Length >= 2) { int.TryParse(o[0], out f.AlertCount); long.TryParse(o[1], out f.AlertLastTicks); }
                }
                if (kv.TryGetValue(p + "lastopen", out v)) long.TryParse(v, out f.LastOpenedTicks);
                if (kv.TryGetValue(p + "velora", out v))
                {
                    string[] o = v.Split(',');
                    if (o.Length >= 7)
                    {
                        int.TryParse(o[0], out f.Open.Iter); int.TryParse(o[1], out f.Copy.Iter); int.TryParse(o[2], out f.Paste.Iter);
                        int.TryParse(o[3], out f.AnsIter); int.TryParse(o[4], out f.KekIter); f.RecoveryCode = o[5] == "1"; f.PinMode = o[6] == "1";
                    }
                }
                f.IndexKey = Opt(kv, p + "indexkey"); f.KekSalt = Opt(kv, p + "keksalt"); f.DekByPw = Opt(kv, p + "dekpw"); f.DekByAns = Opt(kv, p + "dekans");
                c.Folders.Add(f);
            }
            return c;
        }

        private static byte[] B(Dictionary<string, string> kv, string k) { return Convert.FromBase64String(kv[k]); }
    }
}
