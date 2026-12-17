// SecureFolder - Service.Kit.cs
// Part of class HelperService (split from Service.cs for readability: the code is unchanged). 
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    internal sealed partial class HelperService
    {
        // ---------------- backup / recovery kit ----------------
        private const string KitMagic = "SecureFolderKit.v1";

        private List<string> ExportKit(string[] a)
        {
            FolderConfig f = Find(a[0]);
            Check(f, PwKind.Open, a[1]);
            string kitPw = a[2];
            if (kitPw.Length < 10 || PasswordRules(kitPw) != null) throw new HelperError("The kit password must be at least 10 characters with letters and numbers.");
            Config one = new Config();
            one.Folders.Add(f);
            string body = KitMagic + "\n" + Encoding.UTF8.GetString(one.Serialize());
            byte[] salt = Crypto.RandomBytes(16);
            byte[] sealedBody = Crypto.Seal(Encoding.UTF8.GetBytes(body), Crypto.Slice(Crypto.Derive(kitPw, salt, 300000), 32, 32));
            byte[] kit = new byte[16 + sealedBody.Length];
            Buffer.BlockCopy(salt, 0, kit, 0, 16); Buffer.BlockCopy(sealedBody, 0, kit, 16, sealedBody.Length);
            Activity(f, "Backup kit exported", "A backup / recovery kit for \"" + f.Name + "\" was exported (Open password entered). Keep the kit file and its password safe.");
            return new List<string> { Convert.ToBase64String(kit) };
        }

        private List<string> ImportKit(string[] a, NamedPipeServerStream client)
        {
            byte[] kit;
            try { kit = Convert.FromBase64String(a[0]); } catch { throw new HelperError("That is not a Velora (or SecureFolder) backup kit."); }
            if (kit.Length < 16 + 64) throw new HelperError("That is not a Velora (or SecureFolder) backup kit.");
            byte[] salt = Crypto.Slice(kit, 0, 16), body = Crypto.Slice(kit, 16, kit.Length - 16);
            string text;
            try { text = Encoding.UTF8.GetString(Crypto.Open(body, Crypto.Slice(Crypto.Derive(a[1], salt, 300000), 32, 32))); }
            catch { throw new HelperError("Wrong kit password (or the kit file is damaged)."); }
            if (!text.StartsWith(KitMagic + "\n")) throw new HelperError("That is not a Velora (or SecureFolder) backup kit.");
            Config imported = Config.Deserialize(Encoding.UTF8.GetBytes(text.Substring(KitMagic.Length + 1)));
            if (cfg.Folders.Count > 0)
            {
                if (a.Length < 4) throw new HelperError("Enter the Open password of one of your protected folders to import a kit.");
                Check(Find(a[2]), PwKind.Open, a[3]);
            }
            List<string> added = new List<string>();
            foreach (FolderConfig f in imported.Folders)
            {
                if (!Directory.Exists(f.FolderPath)) throw new HelperError("The folder in this kit was not found on this PC: " + f.FolderPath);
                foreach (FolderConfig o in cfg.Folders)
                    if (ExplorerMonitor.IsInside(f.FolderPath, o.FolderPath) || ExplorerMonitor.IsInside(o.FolderPath, f.FolderPath))
                        throw new HelperError("\"" + f.Name + "\" (or a folder overlapping it) is already protected.");
                string sys = SystemPathProblem(f.FolderPath);
                if (sys != null) throw new HelperError(sys);
                string access = CallerControls(client, f.FolderPath);
                if (access != null) throw new HelperError(access);
                f.RootId = new Vault(f.FolderPath).CurrentId();      // this PC's identity of the folder
                f.Failures = 0; f.LockedUntilTicks = 0; f.HiddenByUs = false;
                f.PinMode = true;                                    // Velora: an old SecureFolder kit moves to one PIN at once (Copy-out = PIN)
                cfg.Folders.Add(f);
                cfg.Save();
                Attach(f);
                Activity(f, "Restored from backup kit", "Protection for \"" + f.Name + "\" was restored from a backup kit.\nFolder: " + f.FolderPath);
                added.Add(f.FolderPath);
            }
            return added;
        }
        private FolderConfig Find(string path)
        {
            foreach (FolderConfig f in cfg.Folders)
                if (f.FolderPath.Equals((path ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return f;
            throw new HelperError("That folder is not protected.");
        }

        private static PwKind Kind(string s)
        {
            int k;
            if (!int.TryParse(s, out k) || k < 0 || k > 2) throw new HelperError("Bad password kind.");
            return (PwKind)k;
        }

        /// <summary>Checks a password with the persisted slowdown. Throws HelperError when wrong.</summary>
        private void Check(FolderConfig f, PwKind k, string pw) { Check(f, k, pw, null); }

        /// <summary>
        /// The label the agent adds to an UNLOCK when the password was typed on a phone ("phone:NAME"): only that exact form is
        /// accepted (anything else = typed on the PC), cleaned and cut short, and it only ever goes into the sealed activity log.
        /// </summary>
        internal static string SourceLabel(string raw)
        {
            if (raw == null || !raw.StartsWith("phone:")) return null;
            StringBuilder sb = new StringBuilder();
            foreach (char c in raw.Substring(6)) { if (c >= ' ' && c != '\u007f') sb.Append(c); if (sb.Length >= 40) break; }
            string s = sb.ToString().Trim();
            return s.Length == 0 ? "a phone" : s;
        }

        private void Check(FolderConfig f, PwKind k, string pw, string source)
        {
            string wait = f.Gate();
            if (wait != null) throw new HelperError(wait);
            if (f.CheckPassword(k, pw))
            {
                bool save = false;
                if (f.Failures != 0) { f.Success(); save = true; }
                if (f.Strengthen(k, pw)) { save = true; Log(Kinds.Name(k) + " secret of " + f.FolderPath + " re-hashed at " + Crypto.DefaultIterations + " rounds"); }
                if (save) cfg.Save();
                return;
            }
            string locked = f.Fail();
            f.AlertCount++; f.AlertLastTicks = DateTime.UtcNow.Ticks;      // intruder alert counter (until you next open the folder)
            cfg.Save();
            Log("wrong " + Kinds.Name(k) + " password for " + f.FolderPath + " (" + f.Failures + " in a row)" + (source != null ? ", typed on a phone" : ""));
            Activity(f, (f.LockedOut ? "WRONG password - locked out 1 h" : "WRONG " + Kinds.Name(k) + " password (" + f.Failures + " of " + FolderConfig.MaxTries + ")") + (source != null ? " - typed on a phone" : ""),
                "A wrong " + Kinds.Name(k) + " password was entered for \"" + f.Name + "\" (attempt " + f.Failures + " of " + FolderConfig.MaxTries + ")."
                + (source != null ? "\nIt was typed on the paired phone \"" + source + "\", not on this PC." : "")
                + (f.LockedOut ? "\nThis was the " + FolderConfig.MaxTries + "rd wrong attempt: the folder is locked out until " + new DateTime(f.LockedUntilTicks, DateTimeKind.Utc).ToLocalTime().ToString("g")
                   + " (no password accepted until then)" + (cfg.PcLock ? ", and Windows was locked." : ".") : "\nAfter " + FolderConfig.MaxTries + " wrong attempts Windows is locked and the folder is locked out for 1 hour."));
            throw new HelperError(locked);
        }

        private string CheckAnswer(FolderConfig f, string answer)
        {
            if (!f.RecoveryEnabled) throw new HelperError("Password recovery is turned off for this folder.");
            string wait = f.Gate();
            if (wait != null) throw new HelperError(wait);
            string hint = f.CheckAnswer(answer ?? "");
            if (hint != null)
            {
                bool save = false;
                if (f.Failures != 0) { f.Success(); save = true; }
                if (f.StrengthenAnswer(answer)) save = true;
                if (save) cfg.Save();
                return hint;
            }
            string locked = f.Fail();
            f.AlertCount++; f.AlertLastTicks = DateTime.UtcNow.Ticks;
            cfg.Save();
            Log("wrong recovery answer for " + f.FolderPath);
            string what = f.RecoveryCode ? "recovery code" : "security answer";
            Activity(f, f.LockedOut ? "WRONG " + what + " - locked out 1 h" : "WRONG " + what + " (" + f.Failures + " of " + FolderConfig.MaxTries + ")",
                "A wrong " + what + " for \"" + f.Name + "\" was entered (attempt " + f.Failures + " of " + FolderConfig.MaxTries + ")."
                + (f.LockedOut ? "\nThe folder is locked out until " + new DateTime(f.LockedUntilTicks, DateTimeKind.Utc).ToLocalTime().ToString("g") + "." : ""));
            throw new HelperError((f.RecoveryCode ? "That recovery code is not correct. " : "That answer is not correct. ") + locked);
        }

        public static string PasswordRules(string pw)
        {
            if (pw == null || pw.Length < 8) return "Passwords must be at least 8 characters.";
            bool letter = false, digit = false;
            foreach (char c in pw) { if (char.IsLetter(c)) letter = true; else if (char.IsDigit(c)) digit = true; }
            if (!letter || !digit) return "Passwords must contain both letters and numbers.";
            return null;
        }

        /// <summary>Velora: the approval PIN is 6-12 digits (not all the same, not a straight run), or a full password.</summary>
        public static string PinRules(string pin)
        {
            if (pin == null) return "Enter a PIN.";
            bool digits = pin.Length > 0;
            foreach (char c in pin) if (c < '0' || c > '9') digits = false;
            if (!digits) return PasswordRules(pin) == null ? null : "The approval PIN must be 6 to 12 digits (or a password of 8+ characters with letters and numbers).";
            if (pin.Length < 6 || pin.Length > 12) return "The approval PIN must be 6 to 12 digits.";
            bool same = true, up = true, down = true;
            for (int i = 1; i < pin.Length; i++)
            {
                if (pin[i] != pin[0]) same = false;
                if (pin[i] != (char)(pin[i - 1] + 1)) up = false;
                if (pin[i] != (char)(pin[i - 1] - 1)) down = false;
            }
            if (same || up || down) return "That PIN is too easy to guess (all the same digit, or a straight run). Choose another.";
            return null;
        }

        public static void RecoveryRules(string question, string answer)
        {
            if ((question ?? "").Trim().Length < 5) throw new HelperError("Please enter a security question.");
            if (Crypto.NormalizeAnswer(answer).Length < 4) throw new HelperError("The answer must be at least 4 characters.");
        }

        private void SetPassword(FolderConfig f, PwKind k, string pw)
        {
            if (f.PinMode && k == PwKind.Paste) k = PwKind.Copy;          // Velora: one approval PIN
            string rule = f.PinMode && k == PwKind.Copy ? PinRules(pw) : PasswordRules(pw);
            if (rule != null) throw new HelperError(rule);
            PwKind? same = f.SameAsOther(k, pw);
            if (same.HasValue) throw new HelperError(f.PinMode ? "The approval PIN must be different from the Open password." : "This is already the " + Kinds.Name(same.Value) + " password. Each password must be different.");
            f.SetPassword(k, pw);
            cfg.Save();
            Log(Kinds.Name(k) + " password changed for " + f.FolderPath);
        }

        private List<string> Add(string[] a, NamedPipeServerStream client)
        {
            // Once something is protected, protecting more needs the Open password of an existing folder.
            if (cfg.Folders.Count > 0)
            {
                if (a.Length < 10) throw new HelperError("Enter the master password, or the Open password of one of your protected folders, to protect another one.");
                if (a[8] == "*") AppAuthorize(a[9]);                                    // 7.0.0: the master password, or any folder's Open password
                else Check(Find(a[8]), PwKind.Open, a[9]);
            }
            string path;
            try { path = Path.GetFullPath(a[0]).TrimEnd('\\'); } catch { throw new HelperError("That is not a valid folder path."); }
            if (!Directory.Exists(path)) throw new HelperError("That folder does not exist.");
            string sys = SystemPathProblem(path);
            if (sys != null) throw new HelperError(sys);
            foreach (FolderConfig o in cfg.Folders)
                if (ExplorerMonitor.IsInside(path, o.FolderPath) || ExplorerMonitor.IsInside(o.FolderPath, path))
                    throw new HelperError("This folder overlaps \"" + o.Name + "\", which is already protected.");
            string access = CallerControls(client, path);
            if (access != null) throw new HelperError(access);
            string rootId;
            try { rootId = new Vault(path).CurrentId(); }
            catch (Exception ex) { throw new HelperError("This folder cannot be protected: " + ex.Message); }
            bool pin = a[3].Length == 0;                                   // Velora: Open password + approval PIN
            string r1 = PasswordRules(a[1]); if (r1 != null) throw new HelperError(r1);
            NotMaster(a[1]); if (!pin) { NotMaster(a[2]); NotMaster(a[3]); }                // 7.0.0: a folder password is never the master password
            string r2 = pin ? PinRules(a[2]) : PasswordRules(a[2]); if (r2 != null) throw new HelperError(r2);
            if (!pin) { string r3 = PasswordRules(a[3]); if (r3 != null) throw new HelperError(r3); }
            if (a[1] == a[2] || (!pin && (a[1] == a[3] || a[2] == a[3]))) throw new HelperError(pin ? "The approval PIN must be different from the Open password." : "The three passwords must all be different.");
            bool code = a[7] == "2", recovery = a[7] == "1";
            if (recovery) RecoveryRules(a[4], a[5]);
            FolderConfig f = new FolderConfig();
            f.FolderPath = path;
            f.RootId = rootId;
            f.PinMode = pin;
            f.SetPassword(PwKind.Open, a[1]);
            f.SetPassword(PwKind.Copy, a[2]);
            if (!pin) f.SetPassword(PwKind.Paste, a[3]);
            string newCode = null;
            if (code) newCode = f.SetRecoveryCode();
            else f.SetRecovery(a[4], a[5], a[6], recovery);
            f.IndexKey = Crypto.RandomBytes(32);
            cfg.Folders.Add(f);
            cfg.Save();
            Attach(f);
            Log("now protecting " + path);
            Activity(f, "Protection added", "\"" + f.Name + "\" is now protected." + (code ? " A recovery code was made (shown once)." : "") + "\nFolder: " + f.FolderPath);
            return newCode != null ? new List<string> { newCode } : new List<string>();
        }

        /// <summary>
        /// Velora's one-time move, run when the helper starts (no file is touched, only settings):
        ///   * every folder gets ONE approval PIN - its old Copy-out password becomes the PIN, and the old Paste-in
        ///     password keeps working for paste-in until a new PIN is set (so nothing you knew stops working);
        ///   * secrets hashed at the old strength are re-hashed the next time each is entered (see Check / CheckAnswer).
        /// </summary>
        private void MoveToVelora()
        {
            bool changed = false;
            foreach (FolderConfig f in cfg.Folders)
            {
                if (f.PinMode) continue;
                f.PinMode = true; changed = true;
                Activity(f, "Moved to Velora", "\"" + f.Name + "\" now uses one approval PIN for copying out, pasting in and saving. The PIN is your old Copy-out password; your old Paste-in password also still works for pasting in until you set a new PIN. Your Open password and recovery are unchanged.");
            }
            if (changed) { try { cfg.Save(); } catch (Exception ex) { Log("could not save the move to Velora: " + ex.Message); } }
        }

        private List<string> LockOne(FolderConfig f)
        {
            if (!Directory.Exists(f.FolderPath)) return new List<string>();
            bool wasOpen = unlocked.Contains(f);
            // 6.0 (WP-01): odd things in the folder (links, hard links, extra streams) are counted first; only counts are logged, never names.
            try { SafetyReport sr = Safety.Scan(f.FolderPath, 20000); if (sr.Total > 0) Activity(f, "Safety check before locking", sr.Summary()); }
            catch (Exception ex) { Log("safety scan skipped: " + ex.Message); }
            LockResult r = vaults[f].Lock();
            if (r.Complete) unlocked.Remove(f);
            AfterLock(f, vaults[f], r);
            // Normal locking when you leave is not logged (only openings are).
            return r.Failed;
        }
    }
}
