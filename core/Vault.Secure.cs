// SecureFolder - Vault.Secure.cs
// Part of class Vault (split from Vault.Lock.cs in 6.1, WP-57: the code is unchanged). The background job that encrypts and hardens what is in the vault
// (SecureAll, HardenOne), the owners file, and Soften - taking the hard lock off again.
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
        private void SecureAll(bool harden, byte[] dek)
        {
            List<string> items;
            lock (sync) { if (!Directory.Exists(vault)) return; items = Contents(); }
            jobTotal = items.Count; jobDone = 0;
            // 1. encrypt file contents (before hardening - hardened files cannot be read even by us without undoing it)
            bool newer = dek != null && Format2On;                     // 6.1 (Phase F): opt-in per folder
            if (dek != null)
                foreach (string p in items)
                {
                    if (cancelJob) return;
                    lock (sync)
                    {
                        try
                        {
                            FileAttributes a = File.GetAttributes(p);
                            if ((a & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0 && !IsEncrypted(p)) { if (newer) EncryptFile2(p, dek); else EncryptFile(p, dek); }
                        }
                        catch (System.Exception dx) { Diag.Note("Vault.Lock", dx); }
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
                            try { HardenOne(p, owners); } catch (System.Exception dx) { Diag.Note("Vault.Lock", dx); }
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
            try { File.SetAttributes(p, FileAttributes.Hidden | FileAttributes.System); } catch (System.Exception dx) { Diag.Note("Vault.Lock", dx); }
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
                catch (System.Exception dx) { Diag.Note("Vault.Lock", dx); }
            };
            if (lines.Length < 200) for (int n = 0; n < lines.Length; n++) one(n);
            else System.Threading.Tasks.Parallel.For(0, lines.Length, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = SoftenDegree() }, one);
            for (int n = 0; n < lines.Length; n++) if (good[n]) r.Add(parsed[n]);
            return r;
        }

        /// <summary>Undoes the hardened lock: removes our deny rule and gives each item its original owner back.</summary>
        /// <summary>Where the time of the last unlock went (filled for the benchmark: tests/core/BenchTests.cs).</summary>
        internal static string SoftenTimings = "", UnlockTimings = "";
        /// <summary>6.0 (WP-52): how many items the last opening could not move out of the vault (they stay safe inside; the Activity log says so).</summary>
        internal int UnlockLeft;

        /// <summary>True when a relative name from the owners file, combined with the vault's own path, still stays inside it. A damaged
        /// or tampered line (e.g. one starting "..\") must never let an ACL change land outside the vault - cheap insurance, since
        /// nothing in Velora writes such a line today, only HardenOne's own plain relative names.</summary>
        private bool InVault(string key)
        {
            try
            {
                string real = Path.GetFullPath(Path.Combine(vault, key));
                return real.Equals(vault, StringComparison.OrdinalIgnoreCase) || real.StartsWith(vault + "\\", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private void Soften(SecurityIdentifier fallback)
        {
            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            long tList = 0, tDirs = 0, tFiles = 0, tVerify = 0, tRetry = 0;
            List<KeyValuePair<string, string>> list = ReadOwners().FindAll(kv => InVault(kv.Key));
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
            try { File.Delete(Path.Combine(vault, OwnersName)); } catch (System.Exception dx) { Diag.Note("Vault.Lock", dx); }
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
