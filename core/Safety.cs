// Velora 6.0 - Safety.cs: the small, read-only safety tools of Phase 1 (WP-01, WP-03, WP-05, WP-06, WP-51).
//   Scan        edge cases found in a folder BEFORE it is locked: links (junctions / symbolic links), hard-linked files,
//               alternate data streams, reserved Windows names, over-long paths. It only LOOKS: nothing is moved, changed
//               or deleted, and nothing it finds stops a lock; the owner is told in the Activity log (counts, no file names).
//   SafeFiles   a folder walk that never goes through a link, used wherever a whole folder is read.
//   WriteSealed / Candidates  a small critical file (certificate, paired phones) is written crash-safe (new file, then
//               replace), with a checksum beside it and a second copy; a damaged file is read from the copy. The MAIN file
//               keeps its old format byte for byte, so Velora 5.2.3 can still read it after a rollback.
//   Leftovers   things an interrupted operation may have left (listed, NEVER deleted).
//   Manifest    the installed program files against the list update.ps1 wrote (files.sha256), shown on About.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace SecureFolder
{
    internal sealed class SafetyFinding
    {
        public string Kind;       // link | hardlink | stream | reserved | long
        public string Path;       // relative to the scanned folder
        public SafetyFinding(string kind, string path) { Kind = kind; Path = path; }
    }

    internal sealed class SafetyReport
    {
        public int Links, HardLinks, Streams, Reserved, Long, Items;
        public bool Truncated;
        public readonly List<SafetyFinding> Found = new List<SafetyFinding>();
        public int Total { get { return Links + HardLinks + Streams + Reserved + Long; } }
        /// <summary>One line with counts only (no file names): safe for the Activity log and the Doctor report.</summary>
        public string Summary()
        {
            if (Total == 0) return "no links, hard links, extra streams or reserved names among " + Items + " items";
            List<string> p = new List<string>();
            if (Links > 0) p.Add(Links + " link" + (Links == 1 ? "" : "s") + " (kept as links, never followed)");
            if (HardLinks > 0) p.Add(HardLinks + " hard-linked file" + (HardLinks == 1 ? "" : "s"));
            if (Streams > 0) p.Add(Streams + " file" + (Streams == 1 ? "" : "s") + " with extra streams");
            if (Reserved > 0) p.Add(Reserved + " reserved or odd name" + (Reserved == 1 ? "" : "s"));
            if (Long > 0) p.Add(Long + " very long path" + (Long == 1 ? "" : "s"));
            return string.Join(", ", p.ToArray()) + " among " + Items + " items" + (Truncated ? " (scan stopped early)" : "");
        }
    }

    internal static class Safety
    {
        // ---------------- native helpers ----------------
        [StructLayout(LayoutKind.Sequential)]
        private struct ByHandle
        {
            public uint Attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
            public uint VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, out ByHandle info);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct StreamData { public long Size; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 296)] public string Name; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindFirstStreamW(string file, int level, out StreamData data, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool FindNextStreamW(IntPtr h, out StreamData data);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FindClose(IntPtr h);

        private static readonly string[] Reserved = { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };

        /// <summary>A name Windows treats specially (CON, NUL, COM1 ...), or one that ends in a dot or a space.</summary>
        public static bool OddName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (name.EndsWith(".", StringComparison.Ordinal) || name.EndsWith(" ", StringComparison.Ordinal)) return true;
            string stem = name; int dot = stem.IndexOf('.'); if (dot > 0) stem = stem.Substring(0, dot);
            return Array.IndexOf(Reserved, stem.ToUpperInvariant()) >= 0;
        }

        /// <summary>Number of hard links of a file (1 = a normal file); 0 when it cannot be read.</summary>
        public static int HardLinkCount(string path)
        {
            try
            {
                using (Microsoft.Win32.SafeHandles.SafeFileHandle h = CreateFile(@"\\?\" + path, 0, 7, IntPtr.Zero, 3, 0x02000000 | 0x00200000, IntPtr.Zero))   // backup semantics + open the link itself
                {
                    if (h.IsInvalid) return 0;
                    ByHandle bi;
                    return GetFileInformationByHandle(h, out bi) ? (int)bi.Links : 0;
                }
            }
            catch { return 0; }
        }

        /// <summary>Extra data streams of a file beside its normal content (not counting "::$DATA").</summary>
        public static int ExtraStreams(string path)
        {
            int n = 0;
            try
            {
                StreamData d; IntPtr h = FindFirstStreamW(@"\\?\" + path, 0, out d, 0);
                if (h == new IntPtr(-1)) return 0;
                try { do { if (d.Name != null && d.Name != "::$DATA") n++; } while (FindNextStreamW(h, out d)); } finally { FindClose(h); }
            }
            catch (System.Exception dx) { Diag.Note("Safety", dx); }
            return n;
        }

        // ---------------- WP-01: scan before locking ----------------
        public static SafetyReport Scan(string root, int maxItems)
        {
            SafetyReport r = new SafetyReport();
            string baseDir = Path.GetFullPath(root).TrimEnd('\\');
            Queue<string> dirs = new Queue<string>(); dirs.Enqueue(baseDir);
            while (dirs.Count > 0)
            {
                string d = dirs.Dequeue();
                IEnumerable<string> entries;
                try { entries = Directory.EnumerateFileSystemEntries(d); } catch { continue; }
                foreach (string e in entries)
                {
                    string name = Path.GetFileName(e);
                    if (d == baseDir && (name.Equals(Vault.VaultName, StringComparison.OrdinalIgnoreCase) || name.Equals(".sfpending", StringComparison.OrdinalIgnoreCase) || name.Equals(".velora", StringComparison.OrdinalIgnoreCase))) continue;
                    if (++r.Items > maxItems) { r.Truncated = true; return r; }
                    FileAttributes a;
                    try { a = File.GetAttributes(e); } catch { continue; }
                    string rel = e.Substring(baseDir.Length).TrimStart('\\');
                    bool dir = (a & FileAttributes.Directory) != 0;
                    if ((a & FileAttributes.ReparsePoint) != 0) { r.Links++; Add(r, "link", rel); continue; }          // never followed
                    if (OddName(name)) { r.Reserved++; Add(r, "reserved", rel); }
                    if (e.Length > 240) { r.Long++; Add(r, "long", rel); }
                    if (dir) { dirs.Enqueue(e); continue; }
                    if (HardLinkCount(e) > 1) { r.HardLinks++; Add(r, "hardlink", rel); }
                    if (ExtraStreams(e) > 0) { r.Streams++; Add(r, "stream", rel); }
                }
            }
            return r;
        }
        private static void Add(SafetyReport r, string kind, string rel) { if (r.Found.Count < 200) r.Found.Add(new SafetyFinding(kind, rel)); }

        // ---------------- a walk that never goes through a link ----------------
        public static IEnumerable<string> SafeFiles(string dir)
        {
            Queue<string> dirs = new Queue<string>(); dirs.Enqueue(dir);
            while (dirs.Count > 0)
            {
                string d = dirs.Dequeue();
                IEnumerable<string> entries;
                try { entries = Directory.EnumerateFileSystemEntries(d); } catch { continue; }
                foreach (string e in entries)
                {
                    FileAttributes a;
                    try { a = File.GetAttributes(e); } catch { continue; }
                    if ((a & FileAttributes.ReparsePoint) != 0) continue;
                    if ((a & FileAttributes.Directory) != 0) dirs.Enqueue(e); else yield return e;
                }
            }
        }

        // ---------------- WP-03 / WP-05 / WP-51: crash-safe small files with a checksum and a copy ----------------
        private static string Hex(byte[] b) { StringBuilder sb = new StringBuilder(); foreach (byte x in b) sb.Append(x.ToString("x2")); return sb.ToString(); }
        public static string Sum(byte[] data) { using (SHA256 s = SHA256.Create()) return Hex(s.ComputeHash(data)); }

        /// <summary>Writes new, then replaces (a power cut leaves the old file or the new, never half). A write that fails throws.</summary>
        public static void WriteAtomic(string path, byte[] data)
        {
            string tmp = path + ".new";
            File.WriteAllBytes(tmp, data);
            if (File.Exists(path)) File.Replace(tmp, path, null, true); else File.Move(tmp, path);
        }

        /// <summary>The main file keeps its exact old format; beside it go "name.sum" (SHA-256 of the data) and "name.copy" (a second copy).</summary>
        public static void WriteSealed(string path, byte[] data)
        {
            string sum = Sum(data);
            WriteAtomic(path, data);
            try { WriteAtomic(path + ".copy", data); WriteAtomic(path + ".sum", Encoding.ASCII.GetBytes(sum)); }
            catch (Exception ex) { Program.Trace("sealed copy: " + ex.Message); }       // the main file is safe either way
        }

        /// <summary>The files to try, in order: the main file first, then its copy (when it differs). The caller uses the first one that PARSES.
        /// A checksum that no longer fits the main file is NOT a reason to prefer the copy: a Velora of an earlier version (after a rollback)
        /// writes the main file without touching the sidecars, and its newer state must win - only an unreadable main file falls back.</summary>
        public static List<byte[]> Candidates(string path)
        {
            List<byte[]> l = new List<byte[]>();
            byte[] m = null;
            try { if (File.Exists(path)) m = File.ReadAllBytes(path); } catch (System.Exception dx) { Diag.Note("Safety", dx); }
            if (m != null && m.Length > 0) l.Add(m);
            try
            {
                if (File.Exists(path + ".copy"))
                {
                    byte[] c = File.ReadAllBytes(path + ".copy");
                    if (c.Length > 0 && (m == null || Sum(c) != Sum(m))) l.Add(c);
                }
            }
            catch (System.Exception dx) { Diag.Note("Safety", dx); }
            return l;
        }

        /// <summary>Before a damaged file is replaced, it is kept aside (never overwritten without a copy).</summary>
        public static void KeepBroken(string path)
        {
            try { if (File.Exists(path)) File.Copy(path, path + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), false); } catch (System.Exception dx) { Diag.Note("Safety", dx); }
        }

        // ---------------- WP-03: leftovers of interrupted work are listed, never deleted ----------------
        public static List<string> Leftovers(string root)
        {
            List<string> l = new List<string>();
            try
            {
                foreach (string e in Directory.EnumerateFileSystemEntries(root))
                {
                    string n = Path.GetFileName(e);
                    if (n.EndsWith(".new", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".damaged", StringComparison.OrdinalIgnoreCase)
                        || n.IndexOf(".broken-", StringComparison.OrdinalIgnoreCase) > 0) l.Add(n);
                }
            }
            catch (System.Exception dx) { Diag.Note("Safety", dx); }
            return l;
        }

        // ---------------- WP-06: the installed program files against the list update.ps1 wrote ----------------
        /// <summary>"n files checked, m changed or missing" for the program folder; null when no list was written (an older install).</summary>
        public static string VerifyInstall(string programDir, out int changed)
        {
            changed = 0;
            string list = Path.Combine(programDir, "files.sha256");
            if (!File.Exists(list)) return null;
            int n = 0;
            foreach (string line in File.ReadAllLines(list))
            {
                if (line.Length < 67) continue;
                string hash = line.Substring(0, 64), rel = line.Substring(66);
                string f = Path.Combine(programDir, rel);
                n++;
                try
                {
                    if (!File.Exists(f)) { changed++; continue; }
                    using (FileStream fs = File.OpenRead(f)) using (SHA256 s = SHA256.Create())
                        if (!string.Equals(Hex(s.ComputeHash(fs)), hash, StringComparison.OrdinalIgnoreCase)) changed++;
                }
                catch { changed++; }
            }
            return n + " files checked, " + changed + " changed or missing";
        }
    }
}
