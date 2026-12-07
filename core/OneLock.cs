// Velora - OneLock.cs (4.2, gap 44)
// The owner's rule after the 1 Dec 2026 loss: a protected folder has ONE password - it opens and locks the folder,
// nothing else. No approval PIN, no Copy-out password, no Paste-in password, no questions about copying, pasting,
// dragging or saving, and NOTHING is ever deleted by Velora. Recovery (recovery code / security question) stays.
//
// The old copy/paste machinery is kept in the source but not connected (CopyPasteGuards = false), so the change is
// small and the helper's settings file stays compatible with every older version.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace SecureFolder
{
    internal static class OneLock
    {
        /// <summary>False: the clipboard / drag-out / paste-in guards are never started.</summary>
        public static readonly bool CopyPasteGuards = false;

        /// <summary>
        /// Anything still sitting in a folder's paste holding area (".sfpending") from an older version goes back into
        /// the folder - never deleted.
        /// </summary>
        public static int ReleaseHeld(string root)
        {
            int n = 0;
            try
            {
                string dir = Path.Combine(root, PasteGuard.PendingName);
                if (!Directory.Exists(dir)) return 0;
                HoldingArea h = new HoldingArea(dir);
                foreach (KeyValuePair<string, string> kv in h.Snapshot())
                {
                    try { if (h.Release(kv.Key) != null) n++; } catch (Exception ex) { Program.Trace("release held: " + ex.Message); }
                }
            }
            catch (Exception ex) { Program.Trace("release held: " + ex.Message); }
            return n;
        }

        /// <summary>
        /// After protection is removed: anything still held goes back into the folder, then the now-empty hidden holding
        /// folder (".sfpending", which denies listing to everyone) is opened up and removed, so the folder is a completely
        /// normal folder again that can be renamed, moved or deleted. Never deletes anything that is not empty.
        /// </summary>
        public static void CleanupAfterRemove(string root)
        {
            ReleaseHeld(root);
            string dir = Path.Combine(root, PasteGuard.PendingName);
            try
            {
                if (!Directory.Exists(dir) || (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) return;
                System.Security.AccessControl.DirectorySecurity ds = Directory.GetAccessControl(dir);
                foreach (System.Security.AccessControl.FileSystemAccessRule r in ds.GetAccessRules(true, false, typeof(System.Security.Principal.SecurityIdentifier)))
                    if (r.AccessControlType == System.Security.AccessControl.AccessControlType.Deny) ds.RemoveAccessRuleSpecific(r);
                Directory.SetAccessControl(dir, ds);
                new DirectoryInfo(dir).Attributes = FileAttributes.Directory;
                foreach (string f in Directory.GetFiles(dir))                        // only the holding area's own bookkeeping
                {
                    string n = Path.GetFileName(f);
                    if (n.StartsWith(".map", StringComparison.OrdinalIgnoreCase)) { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); }
                }
                if (Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir, false);
            }
            catch (Exception ex) { Program.Trace("cleanup after remove: " + ex.Message); }
        }

        /// <summary>
        /// The helper still stores a second secret per folder (its settings format is unchanged). Velora 4.2 fills it
        /// with 12 random digits that are never shown and never asked for.
        /// </summary>
        public static string UnusedSecret()
        {
            byte[] b = new byte[12];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
            char[] c = new char[12];
            for (int i = 0; i < 12; i++) c[i] = (char)('0' + b[i] % 10);
            c[1] = c[0] == '9' ? '0' : (char)(c[0] + 1);      // never all the same digit
            c[2] = c[1];                                       // never a straight run
            return new string(c);
        }
    }
}
