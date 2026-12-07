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
                            if (wrapped) { try { Directory.Delete(dest, false); } catch { } }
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
                                foreach (string left in Directory.GetFiles(e)) { try { MoveItem(left, UniquePath(Path.Combine(root, Path.GetFileName(left)))); } catch { } }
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
                        catch { }
                    }
                    // The items are back at this point. Tidying the name list must never turn a finished opening into
                    // a failure (leftover entries are harmless: only items still in the vault are ever read).
                    try { SaveIndex(map); } catch { }
                }
                finally { CloseVault(); }
                }
            }
            return restored;
        }

        private void EnsureClosed()
        {
            try { CloseVault(); } catch { }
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
                    catch { try { CloseVault(); } catch { } }
                }
                // Delete the now-empty vault after releasing our own hold on it (the folder is checked again first).
                if (empty)
                {
                    try
                    {
                        if ((File.GetAttributes(vault) & FileAttributes.ReparsePoint) == 0) Directory.Delete(vault, false);
                    }
                    catch { }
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
            System.Threading.Thread t = new System.Threading.Thread(() => { try { SecureAll(harden, dek); } catch { } });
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
                catch { }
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
                catch { }
            }
            return all;
        }

        private void SecureAll(bool harden, byte[] dek)
        {
            List<string> items;
            lock (sync) { if (!Directory.Exists(vault)) return; items = Contents(); }
            jobTotal = items.Count; jobDone = 0;
            // 1. encrypt file contents (before hardening - hardened files cannot be read even by us without undoing it)
            if (dek != null)
                foreach (string p in items)
                {
                    if (cancelJob) return;
                    lock (sync)
                    {
                        try
                        {
                            FileAttributes a = File.GetAttributes(p);
                            if ((a & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0 && !IsEncrypted(p)) EncryptFile(p, dek);
                        }
                        catch { }
                    }
                }
            // 2. harden every item - contents BEFORE their folders, so an interrupted job can always list what is left
            if (harden)
            {
                StreamWriter owners = null;
                List<string> order = new List<string>(items);
                order.Reverse();
                try
                {
                    foreach (string p in order)
                    {
                        if (cancelJob) return;
                        lock (sync)
                        {
                            if (owners == null)
                            {
                                owners = new StreamWriter(new FileStream(Path.Combine(vault, OwnersName), FileMode.Open, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
                                owners.BaseStream.Seek(0, SeekOrigin.End);
                                owners.AutoFlush = true;
                            }
                            try { HardenOne(p, owners); } catch { }
                        }
                        jobDone++;
                    }
                }
                finally { if (owners != null) owners.Dispose(); }
            }
        }

        private void HardenOne(string path, StreamWriter owners)
        {
            bool isDir = Directory.Exists(path);
            FileSystemSecurity sec = isDir ? (FileSystemSecurity)Directory.GetAccessControl(path) : File.GetAccessControl(path);
            SecurityIdentifier owner = (SecurityIdentifier)sec.GetOwner(typeof(SecurityIdentifier));
            bool has = false;
            foreach (FileSystemAccessRule r in sec.GetAccessRules(true, false, typeof(SecurityIdentifier)))
                if (r.AccessControlType == AccessControlType.Deny && r.IdentityReference.Value == HardRule().IdentityReference.Value
                    && r.FileSystemRights == HardRule().FileSystemRights) { has = true; break; }
            if (has) return;                                         // already hardened (resumed job)
            // Record first (so it can always be undone), then change.
            string rel = path.Substring(vault.Length + 1);
            string line = Convert.ToBase64String(IndexKey != null ? Crypto.Seal(Encoding.UTF8.GetBytes(rel + "\t" + owner.Value), IndexKey)
                                                                   : Encoding.UTF8.GetBytes(rel + "\t" + owner.Value));
            owners.WriteLine(line);
            sec.AddAccessRule(HardRule());
            if (RunningAsSystem) sec.SetOwner(SystemSid);
            if (isDir) Directory.SetAccessControl(path, (DirectorySecurity)sec); else File.SetAccessControl(path, (FileSecurity)sec);
        }

        private void EnsureOwnersFile()
        {
            string p = Path.Combine(vault, OwnersName);
            if (!File.Exists(p)) { using (new FileStream(p, FileMode.OpenOrCreate, FileAccess.Write)) { } }
            try { File.SetAttributes(p, FileAttributes.Hidden | FileAttributes.System); } catch { }
        }

        private List<KeyValuePair<string, string>> ReadOwners()
        {
            List<KeyValuePair<string, string>> r = new List<KeyValuePair<string, string>>();
            string p = Path.Combine(vault, OwnersName);
            if (!File.Exists(p)) return r;
            // Velora 4.5.2: one line per hardened item (9,500 photos = 9,500 sealed lines). The keys are derived ONCE and the lines are
            // opened on all cores - opening each line the slow way took 0.9 s of every 2 s the helper needed to open such a folder.
            string[] lines = File.ReadAllLines(p);
            byte[] encKey = null, macKey = null;
            if (IndexKey != null) Crypto.SubKeys(IndexKey, out encKey, out macKey);
            KeyValuePair<string, string>[] parsed = new KeyValuePair<string, string>[lines.Length];
            bool[] good = new bool[lines.Length];
            Action<int> one = n =>
            {
                string line = lines[n];
                if (line.Length == 0) return;
                try
                {
                    byte[] b = Convert.FromBase64String(line);
                    string s;
                    try { s = Encoding.UTF8.GetString(encKey != null ? Crypto.OpenWith(b, encKey, macKey) : b); }
                    catch { s = Encoding.UTF8.GetString(b); }
                    int i = s.IndexOf('\t');
                    if (i > 0) { parsed[n] = new KeyValuePair<string, string>(s.Substring(0, i), s.Substring(i + 1)); good[n] = true; }
                }
                catch { }
            };
            if (lines.Length < 200) for (int n = 0; n < lines.Length; n++) one(n);
            else System.Threading.Tasks.Parallel.For(0, lines.Length, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = SoftenDegree() }, one);
            for (int n = 0; n < lines.Length; n++) if (good[n]) r.Add(parsed[n]);
            return r;
        }

        /// <summary>Undoes the hardened lock: removes our deny rule and gives each item its original owner back.</summary>
        /// <summary>Where the time of the last unlock went (filled for the benchmark: tests/core/BenchTests.cs).</summary>
        internal static string SoftenTimings = "", UnlockTimings = "";

        private void Soften(SecurityIdentifier fallback)
        {
            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            long tList = 0, tDirs = 0, tFiles = 0, tVerify = 0, tRetry = 0;
            List<KeyValuePair<string, string>> list = ReadOwners();
            long tOwners = clock.ElapsedMilliseconds;
            // Even without a record (e.g. owners file lost) our exact rule is removed from everything.
            HashSet<string> recorded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> kv in list) recorded.Add(kv.Key);
            List<KeyValuePair<string, string>> work = new List<KeyValuePair<string, string>>(list);
            HashSet<string> dirPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string p in Contents(dirPaths))
                {
                    string rel = p.Substring(vault.Length + 1);
                    if (!recorded.Contains(rel)) work.Add(new KeyValuePair<string, string>(rel, null));
                }
            long tWalk = clock.ElapsedMilliseconds - tOwners;
            // Each account is looked up once (not once per file), and items are restored in parallel: every item is
            // independent, and opening a large folder no longer waits for them one by one.
            System.Collections.Concurrent.ConcurrentDictionary<string, SecurityIdentifier> owners = new System.Collections.Concurrent.ConcurrentDictionary<string, SecurityIdentifier>();
            System.Collections.Concurrent.ConcurrentBag<KeyValuePair<string, string>> retry = new System.Collections.Concurrent.ConcurrentBag<KeyValuePair<string, string>>();
            FileSystemAccessRule rule = HardRule();
            System.Threading.Tasks.ParallelOptions po = new System.Threading.Tasks.ParallelOptions();
            po.MaxDegreeOfParallelism = SoftenDegree();
            // kind: 1 = folder, 0 = file, -1 = not known yet (asked once). Only the ACCESS rules are read (not owner and group
            // too: reading less is quicker, and the owner is only written, never read here).
            Action<KeyValuePair<string, string>, bool, int> softenOne = (kv, collect, kind) =>
            {
                string path = Path.Combine(vault, kv.Key);
                try
                {
                    bool isDir = kind < 0 ? Directory.Exists(path) : kind == 1;
                    if (kind < 0 && !isDir && !File.Exists(path)) return;
                    FileSystemSecurity sec = isDir ? (FileSystemSecurity)Directory.GetAccessControl(path, AccessControlSections.Access) : File.GetAccessControl(path, AccessControlSections.Access);
                    bool changed = sec.RemoveAccessRule(rule);
                    if (kv.Value != null && RunningAsSystem)
                    {
                        SecurityIdentifier owner = owners.GetOrAdd(kv.Value, v =>
                        {
                            SecurityIdentifier sid = new SecurityIdentifier(v);
                            bool exists = true;
                            try { sid.Translate(typeof(NTAccount)); } catch { exists = false; }
                            return exists || fallback == null ? sid : fallback;
                        });
                        sec.SetOwner(owner);
                        changed = true;
                    }
                    if (changed) { if (isDir) Directory.SetAccessControl(path, (DirectorySecurity)sec); else File.SetAccessControl(path, (FileSecurity)sec); }
                }
                catch { if (collect) retry.Add(kv); }
            };
            // Velora (gap 28): FOLDERS first, one at a time from the top down, THEN files in parallel. Writing a folder's
            // access rules makes Windows rewrite every item below it; done at the same moment as a file inside was being
            // softened, that rewrite could put the file's old deny rule straight back (seen: 1 run in 7 left one photo
            // denied to everyone after "Remove protection"). A file's rules never touch anything else, so files stay parallel.
            List<KeyValuePair<string, string>> dirs = new List<KeyValuePair<string, string>>(), files = new List<KeyValuePair<string, string>>();
            foreach (KeyValuePair<string, string> kv in work) (dirPaths.Contains(Path.Combine(vault, kv.Key)) ? dirs : files).Add(kv);   // kinds came with the walk: no disk question per item
            dirs.Sort((x, y) => x.Key.Split('\\').Length.CompareTo(y.Key.Split('\\').Length));
            tList = clock.ElapsedMilliseconds; clock.Restart();
            // folders: one depth at a time from the top (a folder's rewrite reaches everything below it), but the folders of
            // the same depth have nothing in common, so they go in parallel
            foreach (IGrouping<int, KeyValuePair<string, string>> level in dirs.GroupBy(x => x.Key.Split('\\').Length).OrderBy(g => g.Key))
                System.Threading.Tasks.Parallel.ForEach(level, po, kv => softenOne(kv, true, 1));
            tDirs = clock.ElapsedMilliseconds; clock.Restart();
            // a folder softened just now may list children nobody recorded (an interrupted job): add them
            HashSet<string> known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> kv in work) known.Add(kv.Key);
            foreach (string p in Contents())
            {
                string rel = p.Substring(vault.Length + 1);
                if (known.Add(rel) && File.Exists(p)) files.Add(new KeyValuePair<string, string>(rel, null));
            }
            System.Threading.Tasks.Parallel.ForEach(files, po, kv => softenOne(kv, true, 0));
            tFiles = clock.ElapsedMilliseconds; clock.Restart();
            // and prove it: anything that still carries our rule is softened again (folders before files, one at a time)
            // (reading the rules is safe in parallel - only the few that still need a change are done one at a time)
            System.Collections.Concurrent.ConcurrentBag<KeyValuePair<string, string>> still = new System.Collections.Concurrent.ConcurrentBag<KeyValuePair<string, string>>();
            System.Threading.Tasks.Parallel.ForEach(dirs, po, kv => { if (HasHardRule(Path.Combine(vault, kv.Key), rule, true)) still.Add(kv); });
            System.Threading.Tasks.Parallel.ForEach(files, po, kv => { if (HasHardRule(Path.Combine(vault, kv.Key), rule, false)) still.Add(kv); });
            foreach (KeyValuePair<string, string> kv in still.OrderBy(x => x.Key.Split('\\').Length)) softenOne(kv, true, -1);
            tVerify = clock.ElapsedMilliseconds; clock.Restart();
            // Velora: an item that could not be changed just now (antivirus / indexer holding it for a moment) used to be
            // skipped silently - it then came back still denied to everyone. Now it is tried again for a few seconds.
            List<KeyValuePair<string, string>> again = new List<KeyValuePair<string, string>>(retry);
            for (int attempt = 0; attempt < 20 && again.Count > 0; attempt++)
            {
                System.Threading.Thread.Sleep(150);
                retry = new System.Collections.Concurrent.ConcurrentBag<KeyValuePair<string, string>>();
                foreach (KeyValuePair<string, string> kv in again) softenOne(kv, true, -1);
                again = new List<KeyValuePair<string, string>>(retry);
            }
            if (again.Count > 0) Program.Trace("soften: " + again.Count + " item(s) could not be restored to normal access yet");
            tRetry = clock.ElapsedMilliseconds;
            SoftenTimings = "list " + tList + " ms [records " + tOwners + ", walk " + tWalk + "], folders " + tDirs + " ms (" + dirs.Count + "), files " + tFiles + " ms (" + files.Count + "), verify " + tVerify + " ms, retries " + tRetry + " ms";
            try { File.Delete(Path.Combine(vault, OwnersName)); } catch { }
        }

        /// <summary>How many items are restored at the same time (VELORA_SOFTEN_DEGREE only for measuring).</summary>
        private static int SoftenDegree()
        {
            int d;
            if (int.TryParse(Environment.GetEnvironmentVariable("VELORA_SOFTEN_DEGREE"), out d) && d > 0) return d;
            return Math.Max(2, Math.Min(8, Environment.ProcessorCount));
        }

        /// <summary>True while this item still carries Velora's own "deny everyone" rule (reading the rules changes nothing).</summary>
        private static bool HasHardRule(string path, FileSystemAccessRule rule, bool isDir)
        {
            try
            {
                FileSystemSecurity sec = isDir ? (FileSystemSecurity)Directory.GetAccessControl(path, AccessControlSections.Access) : File.GetAccessControl(path, AccessControlSections.Access);
                foreach (FileSystemAccessRule r in sec.GetAccessRules(true, false, typeof(SecurityIdentifier)))
                    if (r.AccessControlType == AccessControlType.Deny && r.IdentityReference.Value == rule.IdentityReference.Value && (r.FileSystemRights & rule.FileSystemRights) != 0) return true;
                return false;
            }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
            catch { return true; }
        }
    }
}
