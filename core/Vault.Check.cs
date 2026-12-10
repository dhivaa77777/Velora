// Velora 6.0 - Vault.Check.cs (WP-04): "Check vault" - VERIFY ONLY. It reads the vault of a LOCKED folder and says whether it is whole:
// the index can be read, every item the index lists is there, nothing unknown sits in the vault. It moves nothing, changes nothing and
// deletes nothing, and its answer carries no file names (counts only). The folder is opened for reading the way every lock and unlock does,
// and closed again at once. A folder that is open is not checked (lock it first).
using System;
using System.Collections.Generic;
using System.IO;

namespace SecureFolder
{
    internal sealed partial class Vault
    {
        /// <summary>Lines "ok|..." / "warn|..." / "bad|..." about the vault of a locked folder.</summary>
        public List<string> CheckReport()
        {
            List<string> l = new List<string>();
            lock (sync)
            {
                if (!Directory.Exists(root)) { l.Add("bad|The folder is missing from its place."); return l; }
                if (!Directory.Exists(vault)) { l.Add("warn|There is no vault inside this folder (it is open, or was never locked)."); return l; }
                l.Add("ok|Vault format 1: items are moved into a hidden, access-closed folder (the current format).");
                using (Guard(true))
                {
                    OpenVault();
                    try
                    {
                        Dictionary<string, string> map;
                        try { map = LoadIndex(); }
                        catch (Exception ex) { l.Add("bad|The index could not be read (" + ex.GetType().Name + ")."); return l; }
                        l.Add("ok|The index is readable: " + map.Count + " protected item" + (map.Count == 1 ? "" : "s") + ".");
                        int missing = 0, extra = 0;
                        foreach (string id in map.Keys)
                            if (!Directory.Exists(Path.Combine(vault, id)) && !File.Exists(Path.Combine(vault, id))) missing++;
                        HashSet<string> known = new HashSet<string>(map.Keys, StringComparer.OrdinalIgnoreCase);
                        foreach (string e in Directory.EnumerateFileSystemEntries(vault))
                        {
                            string n = Path.GetFileName(e);
                            if (n.StartsWith(".", StringComparison.Ordinal) || n.Equals(OwnersName, StringComparison.OrdinalIgnoreCase) || known.Contains(n)) continue;
                            extra++;
                        }
                        l.Add(missing == 0 ? "ok|Every item the index lists is in the vault." : "bad|" + missing + " item" + (missing == 1 ? "" : "s") + " listed in the index " + (missing == 1 ? "is" : "are") + " missing from the vault.");
                        if (extra > 0) l.Add("warn|" + extra + " item" + (extra == 1 ? "" : "s") + " in the vault " + (extra == 1 ? "is" : "are") + " not in the index (left as they are).");
                        List<string> left = Safety.Leftovers(vault);
                        if (left.Count > 0) l.Add("warn|" + left.Count + " leftover file" + (left.Count == 1 ? "" : "s") + " from an interrupted operation (listed here, never deleted).");
                    }
                    finally { CloseVault(); }
                }
            }
            return l;
        }
    }
}
