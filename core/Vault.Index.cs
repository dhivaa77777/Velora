// SecureFolder - Vault.Index.cs
// Part of class Vault (split from Vault.cs for readability: the code is unchanged). 
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace SecureFolder
{
    internal sealed partial class Vault
    {
        // ---------- index ----------
        /// <summary>Per-folder key (from the settings) that also seals the name index and the owners list.</summary>
        public byte[] IndexKey;

        private Dictionary<string, string> LoadIndex()
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string p = Path.Combine(vault, IndexName);
            string p2 = p + "2";
            if (!File.Exists(p) && !File.Exists(p2)) return map;
            try
            {
                string text = null;
                if (IndexKey != null && File.Exists(p2)) { try { text = Encoding.UTF8.GetString(Crypto.Open(File.ReadAllBytes(p2), IndexKey)); } catch { text = null; } }
                if (text == null) text = Encoding.UTF8.GetString(Crypto.Unprotect(File.ReadAllBytes(p)));
                foreach (string line in text.Split('\n'))
                {
                    int i = line.IndexOf('\t');
                    if (i > 0) map[line.Substring(0, i)] = line.Substring(i + 1);
                }
            }
            catch { /* unreadable index: items are restored as "Recovered ..." */ }
            return map;
        }

        private void SaveIndex(Dictionary<string, string> map)
        {
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, string> kv in map) sb.Append(kv.Key).Append('\t').Append(kv.Value).Append('\n');
            string p = Path.Combine(vault, IndexName);
            byte[] plain = Encoding.UTF8.GetBytes(sb.ToString());
            Crypto.WriteAllBytesAtomic(p, Crypto.Protect(plain));
            if (IndexKey != null) Crypto.WriteAllBytesAtomic(p + "2", Crypto.Seal(plain, IndexKey));
            try { File.SetAttributes(p, FileAttributes.Hidden | FileAttributes.System); } catch (System.Exception dx) { Diag.Note("Vault.Index", dx); }
        }

        private static bool IsDir(string p) { return Directory.Exists(p); }

        private void MoveItem(string src, string dst)
        {
            if (Touching != null) { Touching(src); Touching(dst); }
            if (IsDir(src)) Directory.Move(src, dst); else File.Move(src, dst);
        }

        private static bool Skip(string name)
        {
            return name.Equals(VaultName, StringComparison.OrdinalIgnoreCase)
                || name.Equals(".sfpending", StringComparison.OrdinalIgnoreCase)   // items waiting for a Paste-in decision
                || name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>True if anything other than the vault is visible in the folder.</summary>
        public bool HasLooseItems()
        {
            try
            {
                foreach (string e in Directory.EnumerateFileSystemEntries(root))
                    if (!Skip(Path.GetFileName(e))) return true;
            }
            catch (System.Exception dx) { Diag.Note("Vault.Index", dx); }
            return false;
        }
    }
}
