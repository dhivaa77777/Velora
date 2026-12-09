// Velora - GalleryChoice.cs (5.1.1): WHICH FOLDERS (and which of their subfolders) the gallery shows. Owner, 8 Dec 2026:
//   1. protecting a folder asks one more question after the password: "show this folder's pictures in the gallery?"
//      Yes = as before. No = the folder is protected exactly the same, but its pictures never come into the gallery.
//   2. Settings > Gallery folders: every folder with its own switch; an OPEN folder lists its subfolders, all ticked,
//      and a subfolder can be unticked (it is then left out of the gallery - nothing is moved or deleted). PC only: a
//      phone sees the topic but is told it is done on the Windows PC or laptop.
// Stored in %LOCALAPPDATA%\Velora\gallery.dat, ENCRYPTED with Windows' per-user protection (DPAPI, this Windows account
// only - the same protection as the paired phones' keys). Inside: the folder's id (a code made from its path, as the app
// already uses) and the left-out subfolders as codes (SHA-1 of the name, 12 hex) - never a folder or subfolder name.
// A missing or unreadable file = every folder and every subfolder shown (the behaviour before 5.1.1).
// Security: only what the gallery SHOWS changes. The folder's lock, guards, auto-lock and activity log never depend on it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace SecureFolder
{
    internal static class GalleryChoice
    {
        /// <summary>Tests point this at a throwaway file under %TEMP%.</summary>
        internal static string FileOverride = null;                // set only by tests and the dev host (core alone never sets it)
        private static readonly object sync = new object();
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Velora gallery folders v1");

        private static string FilePath
        {
            get { return FileOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Velora", "gallery.dat"); }
        }

        private sealed class Entry { public bool Show = true; public HashSet<string> Skip = new HashSet<string>(StringComparer.Ordinal); }

        /// <summary>The code of a subfolder (its name, any case): 12 hex - the name itself is never stored.</summary>
        public static string SubKey(string name) { return LibraryStore.KeyOf("gallery-sub/" + (name ?? "")); }

        /// <summary>Are this folder's pictures in the gallery? (default yes)</summary>
        public static bool Shows(string folderId) { lock (sync) { Entry e; return !Load().TryGetValue(folderId ?? "", out e) || e.Show; } }

        /// <summary>The codes of the subfolders left out of the gallery.</summary>
        public static HashSet<string> Skipped(string folderId)
        {
            lock (sync) { Entry e; return Load().TryGetValue(folderId ?? "", out e) ? new HashSet<string>(e.Skip, StringComparer.Ordinal) : new HashSet<string>(StringComparer.Ordinal); }
        }

        public static void SetShows(string folderId, bool show)
        {
            if (!IsId(folderId)) throw new ArgumentException("folder");
            lock (sync) { Dictionary<string, Entry> all = Load(); Get(all, folderId).Show = show; Save(all); }
        }

        /// <summary>Ticks (shown) or unticks (left out) one subfolder by its code.</summary>
        public static void SetSub(string folderId, string subKey, bool shown)
        {
            if (!IsId(folderId) || !IsKey(subKey)) throw new ArgumentException("folder or subfolder");
            lock (sync)
            {
                Dictionary<string, Entry> all = Load(); Entry e = Get(all, folderId);
                if (shown) e.Skip.Remove(subKey); else e.Skip.Add(subKey);
                Save(all);
            }
        }

        /// <summary>A removed folder leaves no trace here.</summary>
        public static void Forget(string folderId)
        {
            lock (sync) { Dictionary<string, Entry> all = Load(); if (all.Remove(folderId ?? "")) Save(all); }
        }

        internal static bool IsId(string s) { return !string.IsNullOrEmpty(s) && s.Length <= 64 && System.Text.RegularExpressions.Regex.IsMatch(s, "^[0-9a-f]+$"); }
        internal static bool IsKey(string s) { return s != null && System.Text.RegularExpressions.Regex.IsMatch(s, "^[0-9a-f]{12}$"); }

        /// <summary>The top-level subfolders of an OPEN folder as the gallery sees them (the same rules as its scan): [name, code].</summary>
        public static List<string[]> Subfolders(string root)
        {
            List<string[]> list = new List<string[]>();
            try
            {
                foreach (string d in Directory.GetDirectories(root))
                {
                    string n = Path.GetFileName(d);
                    if (MuseDoor.SkipFolder(d, n) || LibraryStore.IsOurs(root, d)) continue;
                    list.Add(new[] { n, SubKey(n), CountPictures(d).ToString() });
                }
            }
            catch (Exception ex) { Program.Trace("gallery folders: subfolders not readable (" + ex.Message + ")"); }
            list.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a[0], b[0]));
            return list;
        }

        /// <summary>5.1.2: how many pictures a subfolder holds (all levels; what the gallery would show). Stops at 99,999.</summary>
        internal static int CountPictures(string dir)
        {
            int n = 0;
            try
            {
                foreach (string f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                {
                    if (Array.IndexOf(MuseDoor.Exts, Path.GetExtension(f).ToLowerInvariant()) < 0) continue;
                    if (f.IndexOf("\\.", dir.Length, StringComparison.Ordinal) >= 0) continue;   // hidden (dot) folders and Velora's own .velora
                    if (++n >= 99999) break;
                }
            }
            catch (Exception ex) { Program.Trace("gallery folders: a subfolder could not be counted (" + ex.Message + ")"); }
            return n;
        }

        /// <summary>5.1.2: ticks or unticks every subfolder of a folder at once.</summary>
        public static void SetAllSubs(string folderId, IEnumerable<string> subKeys, bool shown)
        {
            if (!IsId(folderId)) throw new ArgumentException("folder");
            lock (sync)
            {
                Dictionary<string, Entry> all = Load(); Entry e = Get(all, folderId);
                foreach (string k in subKeys) { if (!IsKey(k)) continue; if (shown) e.Skip.Remove(k); else e.Skip.Add(k); }
                Save(all);
            }
        }

        /// <summary>The Settings topic's answer for one folder (the laptop's own window only - names never go to a phone).</summary>
        public static void AppendJson(StringBuilder sb, string id, string name, string state, string openRoot)
        {
            sb.Append("{\"id\":").Append(Http.Json(id)).Append(",\"name\":").Append(Http.Json(name)).Append(",\"state\":").Append(Http.Json(state))
              .Append(",\"show\":").Append(Shows(id) ? "true" : "false");
            if (openRoot != null)
            {
                HashSet<string> skip = Skipped(id);
                sb.Append(",\"subs\":[");
                int k = 0;
                foreach (string[] s in Subfolders(openRoot))
                    sb.Append(k++ > 0 ? "," : "").Append("{\"key\":").Append(Http.Json(s[1])).Append(",\"name\":").Append(Http.Json(s[0])).Append(",\"on\":").Append(skip.Contains(s[1]) ? "false" : "true").Append(",\"photos\":").Append(s[2]).Append('}');
                sb.Append(']');
            }
            sb.Append('}');
        }

        // ---------------- the file ----------------
        private static Entry Get(Dictionary<string, Entry> all, string id) { Entry e; if (!all.TryGetValue(id, out e)) all[id] = e = new Entry(); return e; }

        private static Dictionary<string, Entry> Load()
        {
            Dictionary<string, Entry> all = new Dictionary<string, Entry>(StringComparer.Ordinal);
            try
            {
                string f = FilePath;
                if (!File.Exists(f)) return all;
                string text = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(f), Entropy, DataProtectionScope.CurrentUser));
                foreach (string line in text.Split('\n'))
                {
                    string[] p = line.Trim().Split('\t');
                    if (p.Length < 2 || !IsId(p[0])) continue;
                    Entry e = new Entry { Show = p[1] != "0" };
                    if (p.Length > 2) foreach (string k in p[2].Split(',')) if (IsKey(k)) e.Skip.Add(k);
                    all[p[0]] = e;
                }
            }
            catch (Exception ex) { Program.Trace("gallery folders: the choices could not be read (" + ex.Message + ") - everything is shown"); }
            return all;
        }

        private static void Save(Dictionary<string, Entry> all)
        {
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, Entry> kv in all)
            {
                if (kv.Value.Show && kv.Value.Skip.Count == 0) continue;            // the default needs no line
                sb.Append(kv.Key).Append('\t').Append(kv.Value.Show ? "1" : "0").Append('\t').Append(string.Join(",", new List<string>(kv.Value.Skip).ToArray())).Append('\n');
            }
            string f = FilePath, tmp = f + ".new";
            Directory.CreateDirectory(Path.GetDirectoryName(f));
            File.WriteAllBytes(tmp, ProtectedData.Protect(Encoding.UTF8.GetBytes(sb.ToString()), Entropy, DataProtectionScope.CurrentUser));
            if (File.Exists(f)) File.Replace(tmp, f, null); else File.Move(tmp, f);   // whole, then swapped in: never half a file
        }
    }

    /// <summary>The agent (and the dev host) give the server their folders for Settings > Gallery folders.</summary>
    internal interface IGalleryFolders
    {
        /// <summary>Every protected folder: [id, name, state ("open" / "locked" / "missing"), its path only while it is open (else null)].</summary>
        List<string[]> GalleryFolders();
        /// <summary>A choice changed: the gallery follows at once (closes a folder switched off, re-reads one whose subfolders changed).</summary>
        void GalleryChoiceChanged(string folderId);
    }
}
