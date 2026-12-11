// Velora - Music.cs: "My songs" - the songs the owner keeps on this PC (a folder such as D:\Music\Pop) that Velora's music player can play,
// on the laptop's window and on a paired phone over the encrypted door.
//   * The folders are listed in a plain text file (music-folders.txt, one path per line, "#" starts a comment). Nothing outside them is ever read.
//   * Only audio files (mp3, m4a, aac, wav, ogg, opus, flac) are listed. A song is reached by an opaque id (a hash of its path), never by a path,
//     so a request can never name any other file ("..", drive letters and the like simply do not match anything).
//   * A folder that is, contains, or lies inside a PROTECTED folder is refused: music never reads inside a protected folder.
//   * Links (reparse points) are skipped, so a link cannot lead out of the music folder.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace SecureFolder
{
    internal sealed class MusicTrack
    {
        public string Id, Path, Artist, Title, Ext, Type;
        public long Size;
    }

    internal sealed class MusicLibrary
    {
        private static readonly Dictionary<string, string> Types = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { ".mp3", "audio/mpeg" }, { ".m4a", "audio/mp4" }, { ".aac", "audio/aac" }, { ".wav", "audio/wav" },
            { ".ogg", "audio/ogg" }, { ".oga", "audio/ogg" }, { ".opus", "audio/ogg" }, { ".flac", "audio/flac" }
        };
        private const int MaxTracks = 5000, MaxDepth = 2;

        private readonly string file;
        private readonly object sync = new object();
        private List<MusicTrack> tracks = new List<MusicTrack>();
        private Dictionary<string, MusicTrack> byId = new Dictionary<string, MusicTrack>();
        private List<string> notes = new List<string>();
        private DateTime scanned = DateTime.MinValue;
        private string scannedStamp = "";

        /// <summary>The protected folders (their paths) - music never reads inside one. Set by the agent.</summary>
        public Func<IEnumerable<string>> ProtectedPaths;

        public MusicLibrary(string foldersFile) { file = foldersFile; }

        public string FoldersFile { get { return file; } }

        /// <summary>The music folders written in the file (full paths, as written).</summary>
        public List<string> Folders()
        {
            List<string> list = new List<string>();
            try
            {
                if (!File.Exists(file)) return list;
                foreach (string raw in File.ReadAllLines(file, Encoding.UTF8))
                {
                    string line = raw.Trim().Trim('"');
                    if (line.Length == 0 || line[0] == '#') continue;
                    try { string full = System.IO.Path.GetFullPath(line); if (!list.Contains(full, StringComparer.OrdinalIgnoreCase)) list.Add(full); } catch (System.Exception dx) { Diag.Note("Music", dx); }
                }
            }
            catch (System.Exception dx) { Diag.Note("Music", dx); }
            return list;
        }

        private static string Slash(string p) { return p.TrimEnd('\\', '/') + "\\"; }

        // 5.0.3 (review problem 6): a problem goes to the music panel - also on the phone - so it names the folder only ("Pop"),
        // never its path, and an error text from Windows has every path taken out.
        internal static string Label(string root)
        {
            string n = System.IO.Path.GetFileName(root.TrimEnd('\\', '/'));
            return n.Length > 0 ? n : root.TrimEnd('\\', '/');                      // a whole drive: "D:"
        }
        internal static string NoPaths(string s)
        {
            return s == null ? "" : System.Text.RegularExpressions.Regex.Replace(s, @"([A-Za-z]:|\\\\)[\\/][^'""\r\n]*", "(a path)");
        }

        /// <summary>True when the two folders are the same, or one is inside the other.</summary>
        internal static bool Overlaps(string a, string b)
        {
            string x = Slash(a), y = Slash(b);
            return x.StartsWith(y, StringComparison.OrdinalIgnoreCase) || y.StartsWith(x, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The music folder is a protected folder, or lies inside one (it can then not be used at all).</summary>
        private bool IsProtectedRoot(string folder) { return Touches(folder, true); }
        /// <summary>A sub-folder that is, contains, or lies inside a protected folder (it is skipped, the rest of the music folder is used).</summary>
        private bool IsProtected(string folder) { return Touches(folder, false); }

        private List<string> lastProtected;                       // 5.0.1: the last list that could be read
        /// <summary>Why the last folder was refused (shown to the owner in the music panel).</summary>
        private string touchWhy;
        /// <summary>5.0.3: the last scan refused a folder only because it could not TELL (e.g. Velora still starting): look again soon.</summary>
        private bool unsure;

        private bool Touches(string folder, bool onlyInside)
        {
            touchWhy = null;
            List<string> list;
            Func<IEnumerable<string>> pp = ProtectedPaths;
            if (pp == null) return false;
            try { list = new List<string>(pp()); lastProtected = list; }
            catch (Exception ex)
            {
                // 5.0.1: cannot read the list now - use the last one read; never read anything if there never was one
                if (lastProtected == null) { touchWhy = "could not check the protected folders (" + NoPaths(ex.Message) + ")"; unsure = true; return true; }
                list = lastProtected;
            }
            foreach (string p in list)
            {
                if (string.IsNullOrEmpty(p)) continue;
                try
                {
                    if (onlyInside ? Slash(folder).StartsWith(Slash(p), StringComparison.OrdinalIgnoreCase) : Overlaps(folder, p)) { touchWhy = "a protected folder (or inside one)"; return true;   /* never the protected folder's own path: the list also goes to the phone */ }
                }
                catch (Exception ex) { touchWhy = "could not compare with a protected folder (" + NoPaths(ex.Message) + ")"; unsure = true; return true; }   // cannot tell = do not read
            }
            return false;
        }

        // ---- 6.4: the owner chooses the folders in Settings (PC only; the page can only ASK for the native window, see Agent.Music.cs) ----
        public const int MaxFolders = 20;
        private const int MaxAnalysisBytes = 24000;
        private static readonly System.Text.RegularExpressions.Regex AnalysisShape = new System.Text.RegularExpressions.Regex(
            "^\\{(\"[a-z]{1,12}\":(-?[0-9]{1,9}(\\.[0-9]{1,6})?|\"[A-Za-z# ]{0,24}\"|\\[(-?[0-9]{1,6}(\\.[0-9]{1,3})?(,|(?=\\])))*\\]),?)*\\}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        /// <summary>Adds a music folder to the list. Returns null when it was added, else the reason (shown to the owner).</summary>
        public string AddFolder(string path)
        {
            string full;
            try { full = System.IO.Path.GetFullPath((path ?? "").Trim().Trim('"')); }
            catch { return "That is not a folder."; }
            if (full.StartsWith("\\\\")) return "A network folder cannot be used. Choose a folder on this PC.";
            if (!Directory.Exists(full)) return "That folder is not there.";
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (win.Length > 0 && Overlaps(full, win)) return "A Windows folder cannot be used. Choose your music folder.";
            if (IsProtectedRoot(full)) return "That is a protected folder (or inside one): music never reads inside it.";
            lock (sync)
            {
                List<string> now = Folders();
                if (now.Count >= MaxFolders) return "That is enough folders (" + MaxFolders + "). Take one off first.";
                foreach (string f in now) if (Overlaps(full, f)) return "Its songs are already used (" + Label(f) + ").";
                try
                {
                    string text = File.Exists(file) ? File.ReadAllText(file, Encoding.UTF8) : "# Velora \"My songs\": one music folder per line. Only audio files in these folders can be played.\r\n";
                    if (text.Length > 0 && !text.EndsWith("\n")) text += "\r\n";
                    WriteAtomic(file, text + full + "\r\n");
                    scanned = DateTime.MinValue;
                }
                catch (System.Exception ex) { Diag.Note("Music", ex); return "The list could not be saved (" + NoPaths(ex.Message) + ")."; }
            }
            return null;
        }

        /// <summary>Takes the folder at this position (as FoldersJson lists them) off the list. The songs themselves are never touched.</summary>
        public string RemoveFolder(int index)
        {
            lock (sync)
            {
                try
                {
                    if (!File.Exists(file)) return "That folder is not on the list.";
                    List<string> lines = new List<string>(File.ReadAllLines(file, Encoding.UTF8));
                    int seen = -1, at = -1;
                    List<string> unique = new List<string>();
                    for (int i = 0; i < lines.Count; i++)
                    {
                        string line = lines[i].Trim().Trim('"');
                        if (line.Length == 0 || line[0] == '#') continue;
                        string full; try { full = System.IO.Path.GetFullPath(line); } catch { continue; }
                        if (unique.Contains(full, StringComparer.OrdinalIgnoreCase)) continue;
                        unique.Add(full); seen++;
                        if (seen == index) { at = i; break; }
                    }
                    if (at < 0) return "That folder is not on the list.";
                    string gone = System.IO.Path.GetFullPath(lines[at].Trim().Trim('"'));
                    lines.RemoveAll(l => { try { string t = l.Trim().Trim('"'); return t.Length > 0 && t[0] != '#' && string.Equals(System.IO.Path.GetFullPath(t), gone, StringComparison.OrdinalIgnoreCase); } catch { return false; } });
                    WriteAtomic(file, string.Join("\r\n", lines) + "\r\n");
                    scanned = DateTime.MinValue;
                }
                catch (System.Exception ex) { Diag.Note("Music", ex); return "The list could not be saved (" + NoPaths(ex.Message) + ")."; }
            }
            return null;
        }

        private static void WriteAtomic(string path, string text)
        {
            string dir = System.IO.Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(true));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        /// <summary>For the laptop's Settings only (never sent to a phone): {"folders":[{"path","name","note"}],"songs":N,"max":N}.</summary>
        public string FoldersJson()
        {
            List<string> problems; List<MusicTrack> list = Tracks(out problems);
            StringBuilder sb = new StringBuilder("{\"folders\":[");
            List<string> fs = Folders();
            for (int i = 0; i < fs.Count; i++)
            {
                string note = "";
                foreach (string p in problems) if (p.StartsWith(Label(fs[i]) + " - ")) { note = p.Substring(Label(fs[i]).Length + 3); break; }
                int count = 0; foreach (MusicTrack t in list) if (t.Path.StartsWith(Slash(fs[i]), StringComparison.OrdinalIgnoreCase)) count++;
                sb.Append(i > 0 ? "," : "").Append("{\"path\":").Append(Http.Json(fs[i])).Append(",\"name\":").Append(Http.Json(Label(fs[i]))).Append(",\"songs\":").Append(count).Append(",\"note\":").Append(Http.Json(note)).Append('}');
            }
            return sb.Append("],\"songs\":").Append(list.Count).Append(",\"max\":").Append(MaxFolders).Append('}').ToString();
        }

        // ---- 6.4: what the song analyser found (tempo, beats, loud part...). Worked out by the laptop's window, kept here so a song is listened to once. ----
        private string AnalysisFile { get { return file + ".analysis.json"; } }
        private Dictionary<string, string> ReadAnalysis()
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            try
            {
                if (!File.Exists(AnalysisFile)) return d;
                foreach (string line in File.ReadAllLines(AnalysisFile, Encoding.UTF8))
                {
                    int tab = line.IndexOf('\t');
                    if (tab == 16 && line.Length - tab - 1 <= MaxAnalysisBytes && AnalysisShape.IsMatch(line.Substring(tab + 1))) d[line.Substring(0, 16)] = line.Substring(tab + 1);
                }
            }
            catch (System.Exception ex) { Diag.Note("Music", ex); }
            return d;
        }

        /// <summary>{"<id>":{...}} for the songs that are still there AND have not changed (same size). Songs never analysed are simply missing.</summary>
        public string AnalysisJson()
        {
            List<string> problems; Tracks(out problems);
            Dictionary<string, string> d = ReadAnalysis();
            StringBuilder sb = new StringBuilder("{"); bool first = true;
            lock (sync)
            {
                foreach (KeyValuePair<string, string> kv in d)
                {
                    MusicTrack t; if (!byId.TryGetValue(kv.Key, out t)) continue;
                    if (!kv.Value.Contains("\"sz\":" + t.Size + ",") && !kv.Value.EndsWith("\"sz\":" + t.Size + "}")) continue;
                    sb.Append(first ? "" : ",").Append('"').Append(kv.Key).Append("\":").Append(kv.Value); first = false;
                }
            }
            return sb.Append('}').ToString();
        }

        /// <summary>Keeps one song's analysis. Only a known song, only plain numbers / short words / a list of numbers, never more than 24 KB.</summary>
        public string SaveAnalysis(string id, string json)
        {
            MusicTrack t = Find(id);
            if (t == null) return "That song is not on the list.";
            json = (json ?? "").Trim();
            if (json.Length < 2 || json.Length > MaxAnalysisBytes - 40 || !AnalysisShape.IsMatch(json)) return "That result does not look right.";
            json = System.Text.RegularExpressions.Regex.Replace(json, "\"sz\":[^,}]*,?", "").Replace(",}", "}");
            json = json.Length == 2 ? "{\"sz\":" + t.Size + "}" : json.Substring(0, json.Length - 1) + ",\"sz\":" + t.Size + "}";
            lock (sync)
            {
                try
                {
                    Dictionary<string, string> d = ReadAnalysis();
                    d[id] = json;
                    foreach (string k in new List<string>(d.Keys)) if (!byId.ContainsKey(k)) d.Remove(k);        // songs that are gone take their result with them
                    StringBuilder sb = new StringBuilder();
                    foreach (KeyValuePair<string, string> kv in d) sb.Append(kv.Key).Append('\t').Append(kv.Value).Append("\r\n");
                    WriteAtomic(AnalysisFile, sb.ToString());
                }
                catch (System.Exception ex) { Diag.Note("Music", ex); return "The result could not be saved."; }
            }
            return null;
        }

        /// <summary>The songs now (re-read when the folders file changed or after 20 s). Folder problems are in <paramref name="problems"/>.</summary>
        public List<MusicTrack> Tracks(out List<string> problems)
        {
            lock (sync)
            {
                string stamp = "";
                try { stamp = File.Exists(file) ? File.GetLastWriteTimeUtc(file).Ticks.ToString() : "none"; } catch (System.Exception dx) { Diag.Note("Music", dx); }
                if (DateTime.UtcNow - scanned > TimeSpan.FromSeconds(20) || stamp != scannedStamp) Scan(stamp);
                problems = new List<string>(notes);
                return new List<MusicTrack>(tracks);
            }
        }

        /// <summary>A song by id, or null.</summary>
        public MusicTrack Find(string id)
        {
            if (id == null || id.Length != 16) return null;
            foreach (char c in id) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return null;
            List<string> p; Tracks(out p);
            lock (sync) { MusicTrack t; return byId.TryGetValue(id, out t) ? t : null; }
        }

        private void Scan(string stamp)
        {
            List<MusicTrack> list = new List<MusicTrack>();
            List<string> problems = new List<string>();
            unsure = false;
            foreach (string root in Folders())
            {
                if (IsProtectedRoot(root)) { problems.Add(Label(root) + " - not used: " + (touchWhy ?? "a protected folder (or inside one)")); continue; }
                if (!Directory.Exists(root)) { problems.Add(Label(root) + " - not found"); continue; }
                try { Walk(root, root, 0, list); } catch (Exception ex) { problems.Add(Label(root) + " - could not be read" + (ex is UnauthorizedAccessException ? " (no permission)" : " (" + NoPaths(ex.Message) + ")")); }
                if (list.Count >= MaxTracks) break;
            }
            list.Sort((a, b) =>
            {
                int c = string.Compare(a.Artist, b.Artist, StringComparison.CurrentCultureIgnoreCase);
                return c != 0 ? c : string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase);
            });
            Dictionary<string, MusicTrack> ids = new Dictionary<string, MusicTrack>();
            foreach (MusicTrack t in list) ids[t.Id] = t;
            tracks = list; byId = ids; notes = problems; scannedStamp = stamp;
            // 5.0.3: a "could not tell" answer is kept for 2 s only (not 20), so the songs come back as soon as it can tell
            scanned = unsure ? DateTime.UtcNow - TimeSpan.FromSeconds(18) : DateTime.UtcNow;
        }

        private void Walk(string root, string dir, int depth, List<MusicTrack> into)
        {
            foreach (string f in Directory.GetFiles(dir))
            {
                if (into.Count >= MaxTracks) return;
                string ext = System.IO.Path.GetExtension(f);
                string type;
                if (!Types.TryGetValue(ext, out type)) continue;
                FileInfo fi = new FileInfo(f);
                if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;              // a link could lead anywhere
                if (!Slash(fi.FullName).StartsWith(Slash(root), StringComparison.OrdinalIgnoreCase)) continue;
                string name = System.IO.Path.GetFileNameWithoutExtension(f), artist = "", title = name;
                int dash = name.IndexOf(" - ", StringComparison.Ordinal);
                if (dash > 0 && dash < name.Length - 3) { artist = name.Substring(0, dash).Trim(); title = name.Substring(dash + 3).Trim(); }
                into.Add(new MusicTrack { Id = IdOf(fi.FullName), Path = fi.FullName, Artist = artist, Title = title, Ext = ext.TrimStart('.').ToLowerInvariant(), Type = type, Size = fi.Length });
            }
            if (depth >= MaxDepth) return;
            foreach (string d in Directory.GetDirectories(dir))
            {
                try { if ((new DirectoryInfo(d).Attributes & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                if (IsProtected(d)) continue;
                try { Walk(root, d, depth + 1, into); } catch (System.Exception dx) { Diag.Note("Music", dx); }
            }
        }

        internal static string IdOf(string fullPath)
        {
            using (SHA256 h = SHA256.Create())
            {
                byte[] b = h.ComputeHash(Encoding.UTF8.GetBytes(fullPath.ToLowerInvariant()));
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < 8; i++) sb.Append(b[i].ToString("x2"));
                return sb.ToString();
            }
        }

        /// <summary>The library as JSON for the player: {"folders":[...],"tracks":[{id,artist,title,ext,size}],"problems":[...]}.</summary>
        public string Json()
        {
            List<string> problems; List<MusicTrack> list = Tracks(out problems);
            StringBuilder sb = new StringBuilder("{\"folders\":[");
            List<string> fs = Folders();
            for (int i = 0; i < fs.Count; i++) sb.Append(i > 0 ? "," : "").Append(Http.Json(System.IO.Path.GetFileName(fs[i].TrimEnd('\\')).Length > 0 ? System.IO.Path.GetFileName(fs[i].TrimEnd('\\')) : fs[i]));
            sb.Append("],\"tracks\":[");
            for (int i = 0; i < list.Count; i++)
            {
                MusicTrack t = list[i];
                sb.Append(i > 0 ? "," : "").Append("{\"id\":").Append(Http.Json(t.Id)).Append(",\"artist\":").Append(Http.Json(t.Artist))
                  .Append(",\"title\":").Append(Http.Json(t.Title)).Append(",\"ext\":").Append(Http.Json(t.Ext)).Append(",\"size\":").Append(t.Size).Append('}');
            }
            sb.Append("],\"problems\":[");
            for (int i = 0; i < problems.Count; i++) sb.Append(i > 0 ? "," : "").Append(Http.Json(problems[i]));
            return sb.Append("]}").ToString();
        }
    }
}
