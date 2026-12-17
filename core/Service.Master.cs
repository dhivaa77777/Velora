// Velora 7.0.0 - Service.Master.cs: the MASTER PASSWORD (a password of Velora itself, separate from every folder's own password).
//   Each protected folder keeps its own Open password: it is the only key to that folder's files, and nothing here changes that. The master password
//   is a second, different kind: it confirms changes to VELORA ITSELF (unblocking a Wi-Fi network, protecting another folder, the panic key and default
//   auto-lock, changing or removing the master password) and it can NEVER open a folder.
//   An app-level change is accepted with EITHER the master password OR the Open password of ANY one protected folder, so forgetting one never locks you out
//   (a forgotten master password is replaced by typing any folder's password). Until a master password is set, a folder's Open password is what is asked.
//   Wrong tries at this kind of question are counted on their own (3 in a row = Velora's own settings are refused for an hour, as a folder is); they never
//   count against a folder. The master password is kept only as a salted, stretched check (like a folder's), in the helper's own settings.
//   The first time Velora starts after this was added (a fresh install, or an update of an older one) it OFFERS once to set a master password: set it now, or
//   "Not now" (MASTEROFFERED records that it was offered, so it never nags; Settings > Security & backup stays the place to set it later).
//   Commands:  MASTERSTATE | MASTEROFFERED | APPVERIFY <password> | MASTERSET <new password> <authorising password> | MASTERCLEAR <authorising password>
using System;
using System.Collections.Generic;

namespace SecureFolder
{
    internal sealed partial class HelperService
    {
        private bool AnyFolderOpens(string pw)
        {
            foreach (FolderConfig f in cfg.Folders) if (f.CheckPassword(PwKind.Open, pw)) return true;
            return false;
        }

        /// <summary>Accepts the master password or the Open password of any protected folder. Nothing protected and no master password = nothing to check. Inside sync.</summary>
        private void AppAuthorize(string pw)
        {
            if (!cfg.HasMaster && cfg.Folders.Count == 0) return;
            string wait = cfg.AppGate();
            if (wait != null) throw new HelperError(wait);
            if (!string.IsNullOrEmpty(pw) && (cfg.CheckMaster(pw) || AnyFolderOpens(pw)))
            {
                if (cfg.AppFailures != 0) { cfg.AppSuccess(); cfg.Save(); }
                return;
            }
            string msg = cfg.AppFail();
            cfg.Save();
            Log("wrong app-level password (" + cfg.AppFailures + " in a row)");
            Activity(null, cfg.AppLockedUntilTicks != 0 ? "WRONG password for Velora's own settings - locked out" : "WRONG password for Velora's own settings (" + cfg.AppFailures + " of " + FolderConfig.MaxTries + ")",
                "A wrong master / folder password was typed for a change to Velora itself (attempt " + cfg.AppFailures + " of " + FolderConfig.MaxTries + ")." + (cfg.AppLockedUntilTicks != 0 ? "\nVelora's own settings are refused until the lockout ends. Folders keep their own passwords and are not locked by this." : ""));
            throw new HelperError(msg);
        }

        /// <summary>With nothing protected and no master password there is no password to ask, so only the Windows account that runs Velora may set, clear or mark the offer (another account on this PC cannot pre-set one).</summary>
        private void OnlyVeloraAccount()
        {
            string owner = pingOwner;
            if (owner != null && caller != null && !string.Equals(owner, caller, StringComparison.OrdinalIgnoreCase)) throw new HelperError("Only the Windows account that runs Velora can do this.");
        }

        /// <summary>A folder password may never be the master password (the two kinds stay different).</summary>
        private void NotMaster(string pw)
        {
            if (cfg.HasMaster && cfg.CheckMaster(pw)) throw new HelperError("That is your Velora master password. Choose a different password for a folder.");
        }

        private List<string> MasterCommand(string cmd, string[] a)
        {
            switch (cmd)
            {
                case "MASTERSTATE": return new List<string> { cfg.HasMaster ? "1" : "0", cfg.Folders.Count.ToString(), cfg.AppLockedUntilTicks > DateTime.UtcNow.Ticks ? "1" : "0", cfg.MasterOffered ? "1" : "0" };
                case "MASTEROFFERED": OnlyVeloraAccount(); if (!cfg.MasterOffered) { cfg.MasterOffered = true; cfg.Save(); } return new List<string>();
                case "APPVERIFY": AppAuthorize(a[0]); return new List<string>();
                case "MASTERSET":
                {
                    AppAuthorize(a[1]);
                    if (!cfg.HasMaster && cfg.Folders.Count == 0) OnlyVeloraAccount();
                    string rules = PasswordRules(a[0]); if (rules != null) throw new HelperError(rules);
                    foreach (FolderConfig f in cfg.Folders)
                        if (f.CheckPassword(PwKind.Open, a[0]) || f.CheckPassword(PwKind.Copy, a[0])) throw new HelperError("The master password must be different from the password of each of your folders.");
                    bool changed = cfg.HasMaster;
                    cfg.SetMaster(a[0]);
                    cfg.MasterOffered = true;
                    cfg.Save();
                    Activity(null, changed ? "Master password changed" : "Master password set", "The Velora master password was " + (changed ? "changed" : "set") + ". It confirms changes to Velora itself and never opens a folder.");
                    return new List<string>();
                }
                case "MASTERCLEAR":
                {
                    AppAuthorize(a[0]);
                    if (!cfg.HasMaster && cfg.Folders.Count == 0) OnlyVeloraAccount();
                    if (!cfg.HasMaster) return new List<string>();
                    cfg.ClearMaster();
                    cfg.Save();
                    Activity(null, "Master password removed", "The Velora master password was removed. A folder's Open password confirms changes to Velora itself again.");
                    return new List<string>();
                }
            }
            throw new HelperError("Bad request.");
        }
    }
}
