// SecureFolder - Service.Requests.cs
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
        // ---------------- pipe requests ----------------
        private void Serve(NamedPipeServerStream s)
        {
            Timer killer = new Timer(_ => { try { s.Dispose(); } catch (System.Exception dx) { Diag.Note("Service.Requests", dx); } }, null, 20000, Timeout.Infinite);   // never hang on a bad client
            try
            {
                StreamReader r = new StreamReader(s, new UTF8Encoding(false));
                StreamWriter w = new StreamWriter(s, new UTF8Encoding(false));
                string line = ReadBoundedLine(r);      // 6.0 (WP-53): one request line, at most 64 KB (a longer one is refused, not buffered)
                string reply;
                try
                {
                    string cmd;
                    string[] a = Protocol.Decode(line, out cmd);
                    try { caller = s.GetImpersonationUserName(); } catch { caller = null; }
                    reply = Protocol.Encode("OK", Handle(cmd, a, s));
                }
                catch (HelperError e) { reply = Protocol.Encode("ERR", new string[] { e.Message }); }
                catch (InvalidOperationException e) { Log(e.Message); reply = Protocol.Encode("ERR", new string[] { e.Message.StartsWith("SAFETY STOP") ? "Stopped for safety: the protected folder was moved, replaced or linked elsewhere. Nothing was changed." : "Internal error: " + e.Message }); }
                catch (Exception e) { Log("request failed: " + e); reply = Protocol.Encode("ERR", new string[] { "Internal error: " + e.Message }); }
                w.WriteLine(reply);
                w.Flush();
                try { s.WaitForPipeDrain(); } catch (System.Exception dx) { Diag.Note("Service.Requests", dx); }
            }
            catch (System.Exception dx) { Diag.Note("Service.Requests", dx); }
            finally { killer.Dispose(); try { s.Dispose(); } catch (System.Exception dx) { Diag.Note("Service.Requests", dx); } }
        }

        private static readonly string[] None = new string[0];

        private static string ReadBoundedLine(StreamReader r)
        {
            StringBuilder sb = new StringBuilder();
            while (true)
            {
                int c = r.Read();
                if (c < 0 || c == '\n') break;
                if (sb.Length >= 65536) throw new HelperError("Bad request.");
                if (c != '\r') sb.Append((char)c);
            }
            return sb.ToString();
        }

        private static void Need(string[] a, int n)
        {
            if (a == null || a.Length < n) throw new HelperError("Bad request.");
        }

        private List<string> Handle(string cmd, string[] a, NamedPipeServerStream client)
        {
            // 6.0 (WP-53): only the Windows account that opened the folders can keep them open with a ping (another account's ping is ignored)
            if (cmd == "PING") { string o = pingOwner; if (o == null || caller == null || string.Equals(o, caller, StringComparison.OrdinalIgnoreCase)) lastPing = DateTime.UtcNow; return new List<string>(); }
            if (broken && cmd != "LIST")
                throw new HelperError("Velora's settings could not be read, so nothing can be opened or changed right now. Your folders stay locked. Reinstalling Velora (as administrator) or restoring the settings file fixes this.");
            switch (cmd)
            {
                case "VERIFY": case "SETPW": Need(a, cmd == "VERIFY" ? 3 : 4); break;
                case "UNLOCK": case "REMOVE": case "RECOVER": case "ALERTS": case "GETLOG": case "LOGEVENT": Need(a, 2); break;
                case "LOGTAIL": Need(a, 1); break;
                case "LOCK": Need(a, 1); break;
                case "RESETPW": Need(a, 4); break;
                case "NEWCODE": Need(a, 2); break;
                case "SETREC": Need(a, 6); break;
                case "SETIDLE": case "EXPORTKIT": Need(a, 3); break;
                case "SETGLOBAL": Need(a, 4); break;
                case "MASTERSTATE": case "MASTEROFFERED": break;                  // 7.0.0: Velora's own master password (Service.Master.cs)
                case "APPVERIFY": case "MASTERCLEAR": Need(a, 1); break;
                case "MASTERSET": Need(a, 2); break;
                case "SETOPTS": Need(a, 7); break;
                case "IMPORTKIT": Need(a, 2); break;
                case "ADD": Need(a, 8); break;
                case "NETPRIVATE": Need(a, 2); break;
                case "FWHOME": Need(a, 3); break;                                  // 6.8.11: the home door's firewall rule (HomeFirewall.cs)
                case "FWHOMEOFF": break;
                case "GETFMT": Need(a, 1); break;                                  // 6.1 Phase F: is the newer file format on for this folder?
                case "SETFMT": Need(a, 3); break;                                  // 6.1 Phase F: switch it on or off (Open password needed)
                case "CHECKVAULT": Need(a, 2); break;                               // 6.0 WP-04: verify only (Service.Check.cs)
            }
            // 4.5.3: mark one connected Public network Private (the phone door opens only on Private ones). Touches no folder, so no folder lock is taken.
            if (cmd == "NETPRIVATE") { OnlyVeloraAccount(); return NetPrivate(a); }
            // 6.8.11: the home Wi-Fi door's firewall rule (this program + the home port + the home range + Private only). Touches no folder. The helper checks every argument itself.
            if (cmd == "FWHOME") { string why = HomeFirewall.Make(a, HomeFirewall.RunNetsh); if (why != null) { Log("FWHOME refused: " + why); throw new HelperError(why); } return new List<string>(); }
            if (cmd == "FWHOMEOFF") { HomeFirewall.Remove(HomeFirewall.RunNetsh); return new List<string>(); }
            // Long operations (decrypting / undoing the hardened lock) run outside the main lock so the app stays responsive.
            if (cmd == "UNLOCK") return Unlock(a, client);
            if (cmd == "REMOVE") return Remove(a, client);
            lock (sync)
            {
                switch (cmd)
                {
                    case "LIST": OnlyVeloraAccount(); return List();
                    case "MASTERSTATE": case "MASTEROFFERED": case "APPVERIFY": case "MASTERSET": case "MASTERCLEAR": return MasterCommand(cmd, a);
                    case "VERIFY": { FolderConfig f = Find(a[0]); Check(f, Kind(a[1]), a[2]); return new List<string>(); }
                    case "LOCK": return LockOne(Find(a[0]));
                    case "LOCKALL":
                        {
                            List<string> failed = new List<string>();
                            foreach (FolderConfig f in cfg.Folders) failed.AddRange(LockOne(f));
                            return failed;
                        }
                    case "ADD": return Add(a, client);
                    case "RESTOREALL": return RestoreAll(client);
                    case "SETPW":
                        {
                            FolderConfig f = Find(a[0]);
                            Check(f, PwKind.Open, a[1]);
                            PwKind k = Kind(a[2]);
                            NotMaster(a[3]);                                          // 7.0.0: a folder password is never the master password
                            byte[] dek = k == PwKind.Open ? f.DekFromPassword(a[1]) : null;
                            SetPassword(f, k, a[3]);
                            if (dek != null) { f.WrapDekPw(dek, a[3]); cfg.Save(); }    // the encryption key follows the new Open password
                            if (f.PinMode && k == PwKind.Paste) k = PwKind.Copy;
                            Activity(f, f.PinMode && k == PwKind.Copy ? "Approval PIN changed" : Kinds.Name(k) + " password changed", "The " + Kinds.Label(k, f.PinMode) + " of \"" + f.Name + "\" was changed in Settings (the current Open password was entered first).\nFolder: " + f.FolderPath);
                            return new List<string>();
                        }
                    case "SETREC":
                        {
                            FolderConfig f = Find(a[0]);
                            Check(f, PwKind.Open, a[1]);
                            bool enabled = a[5] == "1";
                            if (enabled) RecoveryRules(a[2], a[3]);
                            foreach (PwKind k in new PwKind[] { PwKind.Open, PwKind.Copy, PwKind.Paste })
                                if (a[4].Length > 0 && f.CheckPassword(k, a[4])) throw new HelperError("The hint must not be a password.");
                            byte[] dek = f.DekFromPassword(a[1]);
                            f.SetRecovery(a[2], a[3], a[4], enabled);
                            if (dek != null) f.WrapDekAns(dek, enabled ? a[3] : null);
                            cfg.Save();
                            Activity(f, enabled ? "Security question changed" : "Recovery turned off", enabled ? "The security question, answer and hint of \"" + f.Name + "\" were changed in Settings." : "\"Forgot password\" was turned off for \"" + f.Name + "\". A forgotten password can no longer be reset.");
                            return new List<string>();
                        }
                    case "NEWCODE":
                        {
                            // Velora: a new recovery code replaces the security question (or the previous code). Shown once.
                            FolderConfig f = Find(a[0]);
                            Check(f, PwKind.Open, a[1]);
                            byte[] dek = f.DekFromPassword(a[1]);
                            string code = f.SetRecoveryCode();
                            if (dek != null) f.WrapDekAns(dek, code);
                            cfg.Save();
                            Activity(f, "Recovery code made", "A new recovery code was made for \"" + f.Name + "\". Any earlier recovery code or security question no longer works.");
                            return new List<string> { code };
                        }
                    case "RECOVER":
                        {
                            FolderConfig f = Find(a[0]);
                            return new List<string> { CheckAnswer(f, a[1]) };
                        }
                    case "RESETPW":
                        {
                            FolderConfig f = Find(a[0]);
                            CheckAnswer(f, a[1]);
                            PwKind k = Kind(a[2]);
                            NotMaster(a[3]);
                            if (f.PinMode && k == PwKind.Paste) k = PwKind.Copy;
                            byte[] dek = k == PwKind.Open ? f.DekFromAnswer(a[1]) : null;
                            if (k == PwKind.Open && f.DekByPw != null && dek == null)
                                throw new HelperError("This folder is encrypted and its key cannot be recovered with the answer. The Open password cannot be reset.");
                            SetPassword(f, k, a[3]);
                            if (dek != null) { f.WrapDekPw(dek, a[3]); cfg.Save(); }
                            Activity(f, f.PinMode && k == PwKind.Copy ? "Approval PIN reset" : Kinds.Name(k) + " password reset", "The " + Kinds.Label(k, f.PinMode) + " of \"" + f.Name + "\" was reset through \"Forgot password\" after " + (f.RecoveryCode ? "the recovery code was entered." : "the security question was answered correctly."));
                            return new List<string>();
                        }
                    case "SETIDLE":
                        {
                            FolderConfig f = Find(a[0]);
                            Check(f, PwKind.Open, a[1]);
                            cfg.IdleMinutes = Minutes(a[2], false);
                            cfg.Save();
                            return new List<string>();
                        }
                    case "SETGLOBAL":
                        {
                            if (a[0] == "*") AppAuthorize(a[1]);                         // 7.0.0: the master password, or any folder's Open password
                            else Check(Find(a[0]), PwKind.Open, a[1]);
                            cfg.IdleMinutes = Minutes(a[2], false);
                            string[] hk = a[3].Split(':');
                            int mods, vk;
                            if (hk.Length != 2 || !int.TryParse(hk[0], out mods) || !int.TryParse(hk[1], out vk) || mods <= 0 || mods > 15 || vk <= 0 || vk > 254)
                                throw new HelperError("That panic key is not valid.");
                            cfg.Hotkey = mods + ":" + vk;
                            if (a.Length > 4) cfg.PcLock = a[4] == "1";
                            cfg.Save();
                            Activity(null, "Settings changed", "Default auto-lock: " + (cfg.IdleMinutes == 0 ? "never" : cfg.IdleMinutes + " min") + "\nPanic key: " + cfg.Hotkey + "\nLock Windows on the 3rd wrong attempt: " + (cfg.PcLock ? "on" : "off"));
                            return new List<string>();
                        }
                    case "SETOPTS": return SetOptions(a);
                    case "ALERTS":
                        {
                            FolderConfig f = Find(a[0]);
                            Check(f, PwKind.Open, a[1]);
                            List<string> r = new List<string> { f.AlertCount.ToString(), f.AlertLastTicks.ToString() };
                            if (f.AlertCount != 0) { f.AlertCount = 0; f.AlertLastTicks = 0; cfg.Save(); }
                            return r;
                        }
                    case "GETLOG":
                        {
                            FolderConfig f = Find(a[0]);
                            Check(f, PwKind.Open, a[1]);
                            List<string> read = ReadActivity(f);
                            read.Add("WATCH\t" + StartLogWatch(f, read));          // 7.3.0: lets the Activity watcher ask for new lines only
                            return read;
                        }
                    case "LOGTAIL": return TailLog(a[0]);
                    case "LOGEVENT":
                        {
                            // Reported by the app in your session (paste/copy decisions, panic key, idle lock) - never another account's.
                            OnlyVeloraAccount();
                            FolderConfig f = null;
                            foreach (FolderConfig x in cfg.Folders) if (x.FolderPath.Equals(a[0], StringComparison.OrdinalIgnoreCase)) f = x;
                            string text = a[1].Length > 120 ? a[1].Substring(0, 120) : a[1];
                            string detail = a.Length > 2 ? a[2] : "";
                            if (detail.Length > 60000) detail = detail.Substring(0, 60000) + "\n... (shortened)";
                            Activity(f, text.Replace('\t', ' ').Replace('\n', ' '), detail);
                            return new List<string>();
                        }
                    case "GETFMT": return GetFormat(a);
                    case "SETFMT": return SetFormat(a);
                    case "CHECKVAULT": return CheckVaultCmd(a);
                    case "EXPORTKIT": return ExportKit(a);
                    case "IMPORTKIT": return ImportKit(a, client);
                    default: throw new HelperError("Unknown command.");
                }
            }
        }

        private List<string> NetPrivate(string[] a)
        {
            int index;
            if (!int.TryParse(a[0], out index) || index < 0) throw new HelperError("Bad request.");
            string name = a[1].Length > 200 ? a[1].Substring(0, 200) : a[1];
            string why;
            try { why = NetProfiles.MakePrivate(index, name, NetProfiles.ListReal, NetProfiles.CheckInterfaceReal, NetProfiles.SetPrivateReal); }
            catch (Exception ex) { Log("NETPRIVATE failed: " + ex.Message); throw new HelperError("Windows would not change the network: " + ex.Message); }
            if (why != null) throw new HelperError(why);
            lock (sync) Activity(null, "Network marked Private", "The network \"" + name.Replace('\n', ' ').Replace('\r', ' ') + "\" was marked Private in Windows at Velora's request (asked by " + (caller ?? "the app") + "), so the phone door can open on it.");
            return new List<string>();
        }

        private static int Minutes(string s, bool allowDefault)
        {
            int m;
            if (!int.TryParse(s, out m) || m < (allowDefault ? -1 : 0) || m > 240) throw new HelperError("Minutes must be between 0 and 240.");
            return m;
        }

        private static SecurityIdentifier CallerSid(NamedPipeServerStream client)
        {
            SecurityIdentifier sid = null;
            try { client.RunAsClient(() => { sid = WindowsIdentity.GetCurrent().User; }); } catch (System.Exception dx) { Diag.Note("Service.Requests", dx); }
            return sid;
        }

        private List<string> Unlock(string[] a, NamedPipeServerStream client)
        {
            FolderConfig f; Vault v; byte[] dek; string source;
            lock (sync)
            {
                f = Find(a[0]);
                source = SourceLabel(a.Length > 2 ? a[2] : null);       // typed on a paired phone? (only for the log)
                Check(f, PwKind.Open, a[1], source);
                v = vaults[f];
                dek = f.DekByPw != null ? f.DekFromPassword(a[1]) : null;
                if (dek != null) deks[f] = dek;                       // kept in memory so the next lock can encrypt
            }
            if (f.HideLocked && f.HiddenByUs) { try { v.SetHidden(false); } catch (System.Exception dx) { Diag.Note("Service.Requests", dx); } }
            v.Damaged.Clear();
            v.Stuck.Clear();
            v.KnownPlain = !f.Encrypted && dek == null;            // not encrypted: opening need not look at every file
            System.Diagnostics.Stopwatch opened = System.Diagnostics.Stopwatch.StartNew();
            List<string> restored = v.Unlock(dek, CallerSid(client));
            long unlockMs = opened.ElapsedMilliseconds;
            if (v.Damaged.Count > 0) Activity(f, "DAMAGED: " + v.Damaged.Count + " encrypted file(s) set aside", "While opening \"" + f.Name + "\", these encrypted files failed their integrity check (changed or damaged while locked). They were kept, still encrypted, renamed *.damaged, so everything else could open:\n  - " + string.Join("\n  - ", v.Damaged.ToArray()));
            if (v.Stuck.Count > 0) Activity(f, "STUCK: " + v.Stuck.Count + " encrypted file(s) could not be opened", "While opening \"" + f.Name + "\", these files stayed encrypted because of a disk or file error (not damage or tampering) - they are unchanged and worth trying again:\n  - " + string.Join("\n  - ", v.Stuck.ToArray()));
            // The reply starts with the intruder report (wrong attempts while it was locked), so the app does not need
            // a second request - and a second password check - after opening.
            List<string> reply = new List<string>();
            lock (sync)
            {
                reply.Add(f.AlertCount.ToString()); reply.Add(f.AlertLastTicks.ToString());
                f.AlertCount = 0; f.AlertLastTicks = 0;
                f.HiddenByUs = false;
                f.LastOpenedTicks = DateTime.UtcNow.Ticks;
                unlocked.Add(f);                                       // the items are back: it IS open, whatever happens next
                try { cfg.Save(); } catch (Exception ex) { Log("could not save settings after opening: " + ex.Message); }
                lastPing = DateTime.UtcNow;
                if (caller != null) pingOwner = caller;
            }
            Activity(f, source != null ? "Opened from a phone" : "Opened", "\"" + f.Name + "\" was opened (unlocked) with its Open password" + (source != null ? ", typed on the paired phone \"" + source + "\" (not on this PC)." : ".") + (dek != null ? " Its encrypted files were decrypted." : "") + "\nFolder: " + f.FolderPath + "\nItems restored: " + restored.Count + "\nTime to restore: " + (unlockMs / 1000.0).ToString("0.0") + " s (" + Vault.UnlockTimings + ")");
            if (vaults[f].UnlockLeft > 0) Activity(f, "Some items stayed inside", vaults[f].UnlockLeft + " item" + (vaults[f].UnlockLeft == 1 ? "" : "s") + " could not be moved out when \"" + f.Name + "\" opened (for example a file in use). They are safe inside the vault and come out the next time it opens. Nothing was deleted.");
            reply.AddRange(restored);
            return reply;
        }

        private List<string> Remove(string[] a, NamedPipeServerStream client)
        {
            FolderConfig f; Vault v; byte[] dek;
            lock (sync)
            {
                f = Find(a[0]);
                Check(f, PwKind.Open, a[1]);
                v = vaults[f];
                dek = f.DekByPw != null ? f.DekFromPassword(a[1]) : null;
            }
            if (f.HiddenByUs) { try { v.SetHidden(false); } catch (System.Exception dx) { Diag.Note("Service.Requests", dx); } }
            v.KnownPlain = !f.Encrypted && dek == null;
            v.Dissolve(dek, CallerSid(client));
            lock (sync)
            {
                vaults.Remove(f); unlocked.Remove(f); tampered.Remove(f); deks.Remove(f);
                cfg.Folders.Remove(f);
                cfg.Save();
            }
            Activity(f, "Protection removed", "Protection was removed from \"" + f.Name + "\" in Settings (Open password entered). All its files were put back as a normal folder.\nFolder: " + f.FolderPath);
            Log("protection removed: " + f.FolderPath);
            return new List<string>();
        }

        /// <summary>6.1 (Phase F): "1" when the folder will write the newer file format the next time it is locked, else "0".</summary>
        private List<string> GetFormat(string[] a)
        {
            FolderConfig f = Find(a[0]);
            List<string> r = new List<string>();
            Vault v; r.Add(vaults.TryGetValue(f, out v) && v.Format2On ? "1" : "0");
            return r;
        }

        /// <summary>6.1 (Phase F): opt-in switch for the newer file format. Needs the Open password, an encrypted folder and an OPEN folder.</summary>
        private List<string> SetFormat(string[] a)
        {
            FolderConfig f = Find(a[0]);
            Check(f, PwKind.Open, a[1]);
            if (!f.Encrypted) throw new HelperError("The newer file format is only for folders with \"Encrypt the files while locked\" switched on.");
            if (!unlocked.Contains(f)) throw new HelperError("Open the folder first (the file format can only be switched while it is unlocked).");
            bool on = a[2] == "1";
            vaults[f].SetFormat2(on);
            Activity(f, on ? "Newer file format switched on" : "Newer file format switched off",
                on ? "The encrypted files of this folder will be written in the newer format (checked piece by piece, and every file is read back and checked before it replaces the original) the next time the folder is locked. Files already locked stay readable." : "Files will be written in the older format the next time the folder is locked. Files already in the newer format stay readable.");
            return new List<string>();
        }

        private List<string> SetOptions(string[] a)
        {
            // a: path, openPw, hardened, encrypted, hide, idle, answer(for encryption recovery; may be empty)
            FolderConfig f = Find(a[0]);
            Check(f, PwKind.Open, a[1]);
            bool hardened = a[2] == "1", encrypted = a[3] == "1", hide = a[4] == "1";
            int idle = Minutes(a[5], true);
            bool isOpen = unlocked.Contains(f);
            if (encrypted != f.Encrypted)
            {
                if (!isOpen) throw new HelperError("Open the folder first (encryption can only be switched while it is unlocked).");
                if (encrypted)
                {
                    long bytes; int files;
                    vaults[f].Measure(out bytes, out files);
                    if (bytes > 2L * 1024 * 1024 * 1024 || files > 20000)
                        throw new HelperError("Encryption mode is for small folders (up to 2 GB and 20,000 files). This folder has " + files + " files, " + (bytes / (1024 * 1024)) + " MB.");
                    string answer = a.Length > 6 ? a[6] : "";
                    if (f.RecoveryEnabled)
                    {
                        if (answer.Length == 0) throw new HelperError("Enter your security answer, so an encrypted folder can still be recovered if you forget the Open password.");
                        if (f.CheckAnswer(answer) == null) throw new HelperError("That security answer is not correct.");
                    }
                    byte[] dek = Crypto.RandomBytes(32);
                    f.WrapDekPw(dek, a[1]);
                    f.WrapDekAns(dek, f.RecoveryEnabled ? answer : null);
                    deks[f] = dek;
                }
                else
                {
                    f.ClearDek();
                    deks.Remove(f);
                }
                f.Encrypted = encrypted;
            }
            f.Hardened = hardened;
            f.IdleMinutes = idle;
            if (hide != f.HideLocked)
            {
                f.HideLocked = hide;
                if (!isOpen && Directory.Exists(f.FolderPath))
                {
                    try { vaults[f].SetHidden(hide); f.HiddenByUs = hide; } catch (System.Exception dx) { Diag.Note("Service.Requests", dx); }
                }
            }
            cfg.Save();
            Activity(f, "Options changed", "Options of \"" + f.Name + "\" were changed in Settings:\n  Hardened lock: " + (hardened ? "on" : "off") + "\n  Encryption: " + (encrypted ? "on" : "off")
                + "\n  Hide while locked: " + (hide ? "on" : "off") + "\n  Auto-lock: " + (idle < 0 ? "same as default" : idle == 0 ? "never" : idle + " min"));
            return new List<string>();
        }

        private List<string> List()
        {
            List<string> r = new List<string> { cfg.IdleMinutes.ToString(), cfg.Folders.Count.ToString(), cfg.Hotkey, cfg.PcLock ? "1" : "0" };
            foreach (FolderConfig f in cfg.Folders)
            {
                long t;
                tampered.TryGetValue(f, out t);
                Vault v;
                vaults.TryGetValue(f, out v);
                r.Add(f.FolderPath);
                r.Add(f.RecoveryEnabled ? "1" : "0");
                r.Add(f.RecoveryEnabled ? f.Question : "");
                r.Add(unlocked.Contains(f) ? "1" : "0");
                r.Add(t.ToString());
                r.Add(Directory.Exists(f.FolderPath) ? "0" : "1");
                r.Add(f.Hardened ? "1" : "0");
                r.Add(f.Encrypted ? "1" : "0");
                r.Add(f.HideLocked ? "1" : "0");
                r.Add(f.IdleMinutes.ToString());
                r.Add(f.AlertCount + ":" + f.AlertLastTicks + ":" + f.Failures + ":" + f.LockedUntilTicks + ":" + f.LastOpenedTicks);
                r.Add(v != null && v.Busy ? v.Progress : "");
                r.Add((f.PinMode ? "p" : "") + (f.RecoveryCode ? "c" : "") + (f.Weak(PwKind.Open) ? "w" : ""));   // Velora flags
            }
            return r;
        }
    }
}
