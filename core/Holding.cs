// SecureFolder - Holding.cs
//  * HoldingArea: "hold first, ask second". New or outgoing items are moved here (a hidden, non-browsable folder on
//    the SAME drive, so the move is an instant rename at any size) before the password window appears. Allow puts
//    them back; Reject deletes them. The list of held items is journalled to disk, so nothing is lost or let through
//    if SecureFolder is stopped while a window is open - it asks again when it starts.
//  * PathCanon: resolves junctions, symbolic links, SUBST drives and 8.3 short names to the real path, so a protected
//    folder cannot be reached "from the side" under another name.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace SecureFolder
{
    internal sealed class HoldingArea
    {
        private readonly string dir, mapPath;
        private readonly object sync = new object();
        private readonly Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Called with each path about to be created/removed by the holding area (so watchers ignore it).</summary>
        public Action<string> Touching;

        public HoldingArea(string directory)
        {
            dir = directory.TrimEnd('\\');
            mapPath = Path.Combine(dir, ".map");
            Load();
        }

        public string Dir { get { return dir; } }

        public bool Contains(string path)
        {
            return ExplorerMonitor.IsInside(path, dir);
        }

        public static bool SameVolume(string a, string b)
        {
            try { return string.Equals(Path.GetPathRoot(Path.GetFullPath(a)), Path.GetPathRoot(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        private void Ensure()
        {
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
                try
                {
                    // Not browsable by anyone (items are reachable only by their random names, which only we know).
                    DirectorySecurity ds = Directory.GetAccessControl(dir);
                    ds.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null),
                        FileSystemRights.ListDirectory, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Deny));
                    Directory.SetAccessControl(dir, ds);
                }
                catch (System.Exception dx) { Diag.Note("Holding", dx); }
            }
            try { new DirectoryInfo(dir).Attributes = FileAttributes.Directory | FileAttributes.Hidden | FileAttributes.System | FileAttributes.NotContentIndexed; } catch (System.Exception dx) { Diag.Note("Holding", dx); }
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(mapPath)) return;
                foreach (string line in File.ReadAllLines(mapPath, Encoding.UTF8))
                {
                    string[] parts = line.Split('\t');
                    if (parts.Length < 2 || parts[0].Length == 0) continue;
                    map[parts[0]] = parts[1];
                    tags[parts[0]] = parts.Length > 2 ? parts[2] : "";
                }
                // Drop entries whose item is gone.
                foreach (string id in new List<string>(map.Keys))
                    if (!File.Exists(Path.Combine(dir, id)) && !Directory.Exists(Path.Combine(dir, id))) map.Remove(id);
            }
            catch (System.Exception dx) { Diag.Note("Holding", dx); }
        }

        private void Save()
        {
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, string> kv in map)
            {
                string t;
                tags.TryGetValue(kv.Key, out t);
                sb.Append(kv.Key).Append('\t').Append(kv.Value).Append('\t').Append(t ?? "").Append('\n');
            }
            string tmp = mapPath + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
            if (File.Exists(mapPath)) File.Replace(tmp, mapPath, null, true); else File.Move(tmp, mapPath);
            try { File.SetAttributes(mapPath, FileAttributes.Hidden | FileAttributes.System); } catch (System.Exception dx) { Diag.Note("Holding", dx); }
        }

        /// <summary>Items currently held: id -> original path.</summary>
        public Dictionary<string, string> Snapshot()
        {
            lock (sync) return new Dictionary<string, string>(map, StringComparer.OrdinalIgnoreCase);
        }

        public string HeldPath(string id) { return Path.Combine(dir, id); }

        /// <summary>Extra note stored with a held item (e.g. where a dragged-out item came from).</summary>
        public string Tag(string id)
        {
            lock (sync)
            {
                string t;
                return tags.TryGetValue(id, out t) ? t : "";
            }
        }

        private readonly Dictionary<string, string> tags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public string Put(string path) { return Put(path, ""); }

        /// <summary>Moves <paramref name="path"/> into the holding area. Returns its id, or null if it cannot be moved yet (in use / other drive).</summary>
        public string Put(string path, string tag)
        {
            lock (sync)
            {
                if (!SameVolume(path, dir)) return null;
                if (!File.Exists(path) && !Directory.Exists(path)) return null;
                string id = Guid.NewGuid().ToString("N");
                try
                {
                    Ensure();
                    map[id] = path;
                    tags[id] = tag ?? "";
                    Save();                                   // journal first
                    if (Touching != null) { Touching(path); Touching(HeldPath(id)); }
                    if (Directory.Exists(path)) Directory.Move(path, HeldPath(id)); else File.Move(path, HeldPath(id));
                    return id;
                }
                catch
                {
                    map.Remove(id);
                    try { Save(); } catch (System.Exception dx) { Diag.Note("Holding", dx); }
                    return null;
                }
            }
        }

        /// <summary>Puts a held item back where it came from (or next to it, if that name is now taken). Returns the new path.</summary>
        public string Release(string id)
        {
            lock (sync)
            {
                string orig;
                if (!map.TryGetValue(id, out orig)) return null;
                return MoveOut(id, orig);
            }
        }

        /// <summary>Moves a held item to a specific place (e.g. back into the protected folder it was dragged out of).</summary>
        public string ReleaseTo(string id, string target)
        {
            lock (sync) return map.ContainsKey(id) ? MoveOut(id, target) : null;
        }

        private string MoveOut(string id, string target)
        {
            string src = HeldPath(id);
            string dst = UniquePath(target);
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            if (Touching != null) { Touching(src); Touching(dst); }
            if (SameVolume(src, dst))
            {
                if (Directory.Exists(src)) Directory.Move(src, dst); else File.Move(src, dst);
            }
            else Mover.MoveBack(src, dst);
            map.Remove(id);
            Save();
            return dst;
        }

        /// <summary>
        /// Velora 4.2 (gap 44): NEVER deletes. A held item is put back where it came from instead. (This used to delete
        /// permanently - "Reject" on a paste question destroyed the owner's whole folder on 1 Dec 2026.)
        /// </summary>
        public void Delete(string id)
        {
            try { Release(id); } catch (System.Exception dx) { Diag.Note("Holding", dx); }
        }

        public static string UniquePath(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return path;
            string d = Path.GetDirectoryName(path), name = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
            for (int i = 2; ; i++)
            {
                string p = Path.Combine(d, name + " (" + i + ")" + ext);
                if (!File.Exists(p) && !Directory.Exists(p)) return p;
            }
        }
    }

    internal static class PathCanon
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle h, StringBuilder buf, uint len, uint flags);

        private static readonly Dictionary<string, KeyValuePair<string, DateTime>> cache = new Dictionary<string, KeyValuePair<string, DateTime>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The real, final path of an existing file or folder (junctions, links, SUBST and short names resolved).</summary>
        public static string Real(string path)
        {
            if (string.IsNullOrEmpty(path) || path.StartsWith("::") || path.Length < 3) return path;
            lock (cache)
            {
                KeyValuePair<string, DateTime> c;
                if (cache.TryGetValue(path, out c) && c.Value > DateTime.UtcNow) return c.Key;
            }
            string result = path.TrimEnd('\\');
            try
            {
                using (SafeFileHandle h = CreateFile(path, 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero))   // any share, OPEN_EXISTING, BACKUP_SEMANTICS
                {
                    if (!h.IsInvalid)
                    {
                        StringBuilder sb = new StringBuilder(1024);
                        uint n = GetFinalPathNameByHandle(h, sb, (uint)sb.Capacity, 0);
                        if (n > 0 && n < sb.Capacity)
                        {
                            string s = sb.ToString();
                            if (s.StartsWith(@"\\?\UNC\")) s = @"\\" + s.Substring(8);
                            else if (s.StartsWith(@"\\?\")) s = s.Substring(4);
                            result = s.TrimEnd('\\');
                        }
                    }
                }
            }
            catch (System.Exception dx) { Diag.Note("Holding", dx); }
            lock (cache)
            {
                if (cache.Count > 2000) cache.Clear();
                cache[path] = new KeyValuePair<string, DateTime>(result, DateTime.UtcNow.AddSeconds(5));
            }
            return result;
        }

        /// <summary>True if <paramref name="path"/> is inside <paramref name="root"/> by name OR by its real location.</summary>
        public static bool IsInside(string path, string root)
        {
            if (ExplorerMonitor.IsInside(path, root)) return true;
            if (string.IsNullOrEmpty(path) || path.StartsWith("::")) return false;
            return ExplorerMonitor.IsInside(Real(path), Real(root));
        }
    }
}
