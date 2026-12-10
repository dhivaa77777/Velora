// Velora 6.0 - Service.Check.cs (WP-02, WP-04): the helper's "CHECKVAULT <folder> <Open password>" request. After the Open password it
// returns lines about the folder's vault (Vault.CheckReport) and about its key model - nothing is changed and no file names are returned.
using System;
using System.Collections.Generic;

namespace SecureFolder
{
    internal sealed partial class HelperService
    {
        private List<string> CheckVaultCmd(string[] a)
        {
            FolderConfig f = Find(a[0]);
            Check(f, PwKind.Open, a[1]);                       // the Open password is required (also counts wrong tries, as everywhere)
            List<string> l = new List<string>();
            if (unlocked.Contains(f)) { l.Add("warn|This folder is open. Lock it first, then check the vault."); }
            else l.AddRange(vaults[f].CheckReport());
            // WP-02: the key model, read from the folder's own record
            l.Add(f.DekByPw != null ? "ok|Key model: a random master key, wrapped by the Open password. A new password re-wraps it - the files are never re-encrypted." : "ok|This folder does not encrypt its files (the master key is not used).");
            l.Add(f.RecoveryEnabled ? "ok|Recovery is on: a second wrap of the master key opens with the recovery code." : "warn|Recovery is off: if the Open password is forgotten, encrypted files cannot be recovered.");
            l.Add(f.Weak(PwKind.Open) ? "warn|The Open password still uses an older number of stretching rounds; it is raised by itself at the next correct password." : "ok|Password stretching: the current number of rounds (" + f.Iterations + " or more).");
            return l;
        }
    }
}
