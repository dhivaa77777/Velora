// SecureFolder - Vault.Lock.cs
// Part of class Vault (split from Vault.cs for readability: the code is unchanged). 
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace SecureFolder
{
    internal sealed partial class Vault
    {
        // ---------- lock / unlock ----------
        /// <summary>
        /// Velora 4.4 (gap 49): set by the service before an unlock - true = this folder cannot hold encrypted files (its
        /// encryption setting is off, and that can only be changed while the folder is open), so opening does not have to
        /// open and read every file just to look for encryption (9,000 photos = 9,000 file opens, each also scanned by the
        /// antivirus).
        /// </summary>
        public bool KnownPlain;

        public LockResult Lock()
        {
            lock (sync)
            {
                LockResult result = new LockResult();
                if (!Directory.Exists(root)) return result;
                using (Guard(true))
                {
                List<string> entries = new List<string>();
                foreach (string e in Directory.EnumerateFileSystemEntries(root))
                    if (!Skip(Path.GetFileName(e))) entries.Add(e);
                if (entries.Count == 0 && Directory.Exists(vault))
                {
                    if (!File.Exists(Path.Combine(vault, OwnersName))) { OpenVault(); try { EnsureOwnersFile(); } finally { CloseVault(); } }
                    else EnsureClosed();
                    return result;
                }

                OpenVault();
                try
                {
                    Dictionary<string, string> map = LoadIndex();
                    Dictionary<string, string> planned = new Dictionary<string, string>();
                    foreach (string e in entries)
                    {
                        string id = Guid.NewGuid().ToString("N");
                        planned[id] = e;
                        // Top-level FILES get their own hidden sub-folder, so encryption has room to work inside the closed vault.
                        map[id] = (File.Exists(e) ? Wrap : "") + Path.GetFileName(e);
                    }
                    SaveIndex(map);                       // journal first: a crash mid-way never loses names
                    EnsureOwnersFile();                   // the background job may only add to it (the closed vault refuses new files)
                    foreach (KeyValuePair<string, string> kv in planned)
                    {
                        string dest = Path.Combine(vault, kv.Key);
                        bool wrapped = map[kv.Key].StartsWith(Wrap);
                        try
                        {
                            if (wrapped) { Directory.CreateDirectory(dest); MoveItem(kv.Value, Path.Combine(dest, Path.GetFileName(kv.Value))); }
                            else MoveItem(kv.Value, dest);
                        }
                        catch
                        {
                            if (wrapped) { try { Directory.Delete(dest, false); } catch (System.Exception dx) { Diag.Note("Vault.Lock", dx); } }
                            map.Remove(kv.Key);
                            result.Failed.Add(Path.GetFileName(kv.Value));
                        }
                    }
                    SaveIndex(map);
                }
                finally { CloseVault(); }
                return result;
                }
            }
        }

        public List<string> Unlock() { return Unlock(null, null); }

        /// <summary>
        /// Restores everything; returns the paths of the items that reappeared. <paramref name="dek"/> decrypts files
        /// that were encrypted (null = none expected); <paramref name="ownerFallback"/> is used for files whose original
        /// owner account no longer exists (e.g. after a Windows reinstall).
        /// </summary>
        public List<string> Unlock(byte[] dek, System.Security.Principal.SecurityIdentifier ownerFallback)
        {
            StopSecuring();
            List<string> restored = new List<string>();
            lock (sync)
            {
                using (Guard())
                {
                if (!Directory.Exists(vault)) return restored;
                OpenVault();
                try
                {
                    System.Diagnostics.Stopwatch uc = System.Diagnostics.Stopwatch.StartNew();
                    bool plain = dek == null && KnownPlain;
                    Soften(ownerFallback);                 // undo the hardened lock first (owners + deny rules)
                    long tSoften = uc.ElapsedMilliseconds; uc.Restart();
                    if (!plain) Decrypt(dek);              // then decrypt (throws if encrypted files remain without a key); a vault that
                                                           // knows it holds plain files skips looking at every single one
                    long tDecrypt = uc.ElapsedMilliseconds;
                    UnlockTimings = "undo hardened lock " + tSoften + " ms (" + SoftenTimings + "), encryption check " + (plain ? "skipped (the folder is not encrypted)" : tDecrypt + " ms");
                    Dictionary<string, string> map = LoadIndex();
                    int stuck = 0;
                    foreach (string e in Directory.EnumerateFileSystemEntries(vault))
                    {
                        string id = Path.GetFileName(e);
                        if (id.StartsWith(".")) continue;   // our own files (.index, .index2, .owners, temp files)
                        string name;
                        if (!map.TryGetValue(id, out name)) name = "Recovered item " + id;
                        try
                        {
                            if (name.StartsWith(Wrap) && Directory.Exists(e))
                            {
                                // A file that was wrapped in its own sub-folder (may have been renamed "*.damaged").
                                string real = name.Substring(Wrap.Length);
                                string src = Path.Combine(e, real);
                                if (!File.Exists(src)) { string[] inside = Directory.GetFiles(e); if (inside.Length == 0) { Directory.Delete(e, false); map.Remove(id); continue; } src = inside[0]; real = Path.GetFileName(src); }
                                string dst = UniquePath(Path.Combine(root, real));
                                MoveItem(src, dst);
                                // anything else in the wrapper comes out too (Velora never deletes a user's file - gap 44)
                                foreach (string left in Directory.GetFiles(e)) { try { MoveItem(left, UniquePath(Path.Combine(root, Path.GetFileName(left)))); } catch (System.Exception dx) { Diag.Note("Vault.Lock", dx); } }
                                if (Directory.GetFileSystemEntries(e).Length == 0) Directory.Delete(e, false);
                                map.Remove(id); restored.Add(dst);
                            }
                            else
                            {
                                if (name.StartsWith(Wrap)) name = name.Substring(Wrap.Length);
                                string dst = UniquePath(Path.Combine(root, name));
                                MoveItem(e, dst); map.Remove(id); restored.Add(dst);
                            }
                        }
                        catch (Exception mv) { stuck++; Program.Trace("unlock: one item could not be moved out (" + mv.GetType().Name + "); it stays safe in the vault"); }   // 6.0 (WP-52): counted, never silent
                    }
                    UnlockLeft = stuck;
                    // The items are back at this point. Tidying the name list must never turn a finished opening into
                    // a failure (leftover entries are harmless: only items still in the vault are ever read).
                    try { SaveIndex(map); } catch (System.Exception dx) { Diag.Note("Vault.Lock", dx); }
                }
                finally { CloseVault(); }
                }
            }
            return restored;
        }

        private void EnsureClosed()
        {
            try { CloseVault(); } catch (System.Exception dx) { Diag.Note("Vault.Lock", dx); }
        }

        public void Dissolve() { Dissolve(null, null); }

        /// <summary>Restores everything and deletes the vault (used when protection is removed).</summary>
        public void Dissolve(byte[] dek, System.Security.Principal.SecurityIdentifier ownerFallback)
        {
            StopSecuring();
            lock (sync)
            {
                Unlock(dek, ownerFallback);
                if (!Directory.Exists(vault)) return;
                bool empty = false;
                using (Guard())
                {
                    OpenVault();
                    try
                    {
                        DirectoryInfo di = new DirectoryInfo(vault);
                        di.Attributes = FileAttributes.Directory;
                        foreach (FileInfo f in di.GetFiles()) { f.Attributes = FileAttributes.Normal; f.Delete(); }
                        empty = di.GetFileSystemInfos().Length == 0;
                        if (!empty) CloseVault();
                    }
                    catch { try { CloseVault(); } catch (System.Exception dx) { Diag.Note("Vault.Lock", dx); } }
                }
                // Delete the now-empty vault after releasing our own hold on it (the folder is checked again first).
                if (empty)
                {
                    try
                    {
                        if ((File.GetAttributes(vault) & FileAttributes.ReparsePoint) == 0) Directory.Delete(vault, false);
                    }
                    catch (System.Exception dx) { Diag.Note("Vault.Lock", dx); }
                }
            }
        }

        // =====================================================================================================
        // Hardened lock + encryption. After the instant lock (rename into the vault) a background job goes through
        // every file and folder inside: encrypts file contents (encryption mode) and then "hardens" each item:
        // owner becomes SYSTEM and everyone (including you) is denied access. Even someone who learns an item's
        // hidden name - or holds a hard link to it - cannot open it. Unlock reverses it exactly (original owners are
        // recorded), then decrypts. The job can be interrupted at any point (unlock, reboot) and resumes safely.
        // =====================================================================================================
        private const string OwnersName = ".owners";
        private const string Wrap = "\u0001";          // index marker: this entry is a single file wrapped in its own folder
        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("SFENC1\0\0");
        private System.Threading.Thread job;
        private volatile bool cancelJob;
        private volatile int jobDone, jobTotal;

        /// <summary>True while the background job is still securing items.</summary>
        public bool Busy { get { System.Threading.Thread t = job; return t != null && t.IsAlive; } }
        public string Progress { get { return Busy ? jobDone + "/" + jobTotal : ""; } }

        private static FileSystemAccessRule HardRule()
        {
            FileSystemRights r = FileSystemRights.ReadData | FileSystemRights.WriteData | FileSystemRights.AppendData
                | FileSystemRights.ReadExtendedAttributes | FileSystemRights.WriteExtendedAttributes | FileSystemRights.ExecuteFile
                | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.WriteAttributes | FileSystemRights.Delete
                | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;
            return new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), r,
                InheritanceFlags.None, PropagationFlags.None, AccessControlType.Deny);
        }

        /// <summary>Starts securing the vault's contents in the background (after a lock).</summary>
        public void StartSecuring(bool harden, byte[] dek)
        {
            if (!harden && dek == null) return;
            StopSecuring();
            cancelJob = false;
            System.Threading.Thread t = new System.Threading.Thread(() => { try { SecureAll(harden, dek); } catch (System.Exception dx) { Diag.Note("Vault.Lock", dx); } });
            t.IsBackground = true;
            t.Priority = System.Threading.ThreadPriority.BelowNormal;
            job = t;
            t.Start();
        }

        public void StopSecuring()
        {
            System.Threading.Thread t = job;
            if (t == null) return;
            cancelJob = true;
            t.Join();
            job = null;
        }

        /// <summary>Waits for the background job (used by tests and before uninstall).</summary>
        public void WaitSecured() { System.Threading.Thread t = job; if (t != null) t.Join(); }

        private List<string> Contents() { return Contents(null); }

        /// <param name="dirsOut">when given, receives every folder found (full paths), so callers need not ask the disk "is this a folder?" once per item</param>
        private List<string> Contents(HashSet<string> dirsOut)
        {
            // Every item inside the vault's top-level entries, parents before children; links are not followed.
            List<string> all = new List<string>();
            Queue<string> q = new Queue<string>();
            // The vault refuses listing to everyone (that is the point), so while it is closed the top-level items are
            // found through its own index; when it is open (during unlock) it can simply be listed.
            List<string> tops = new List<string>();
            try
            {
                foreach (string e in Directory.EnumerateFileSystemEntries(vault))
                    if (!Path.GetFileName(e).StartsWith(".")) tops.Add(e);
            }
            catch (UnauthorizedAccessException)
            {
                foreach (string id in LoadIndex().Keys)
                {
                    string e = Path.Combine(vault, id);
                    if (File.Exists(e) || Directory.Exists(e)) tops.Add(e);
                }
            }
            // Velora 4.5.2: the directory listing already carries each item's attributes, so nothing is asked a second time
            // (9,500 photos used to be 9,500 extra attribute calls on top of the listing, and the walk is done twice per open).
            foreach (string e in tops)
            {
                all.Add(e);
                try
                {
                    FileAttributes a = File.GetAttributes(e);
                    if ((a & FileAttributes.Directory) != 0 && dirsOut != null) dirsOut.Add(e);
                    if ((a & FileAttributes.Directory) != 0 && (a & FileAttributes.ReparsePoint) == 0) q.Enqueue(e);
                }
                catch (System.Exception dx) { Diag.Note("Vault.Lock", dx); }
            }
            while (q.Count > 0)
            {
                string p = q.Dequeue();
                try
                {
                    foreach (FileSystemInfo fi in new DirectoryInfo(p).EnumerateFileSystemInfos())
                    {
                        all.Add(fi.FullName);
                        if ((fi.Attributes & FileAttributes.Directory) != 0)
                        {
                            if (dirsOut != null) dirsOut.Add(fi.FullName);
                            if ((fi.Attributes & FileAttributes.ReparsePoint) == 0) q.Enqueue(fi.FullName);
                        }
                    }
                }
                catch (System.Exception dx) { Diag.Note("Vault.Lock", dx); }
            }
            return all;
        }

    }
}
