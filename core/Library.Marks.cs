// Velora 6.0 - Library.Marks.cs: the marks you put on photos (star rating, colour label, pick / reject, tags, tucked away,
// corrected date, focus point, labelled pins, day last viewed). They live in the folder's .velora\marks.txt - one line
//   photoKey <TAB> kind <TAB> value
// written the same crash-safe way as favs.txt, only inside .velora, never next to an original, and removed with .velora when
// protection is removed. Nothing here ever touches a photo. A line that does not parse is skipped, never fatal.
//   kinds:  r rating 1-5 | l label | f flag pick/reject | h tucked away | d date (ticks of a day, UTC seconds) | c focus "x,y" 0..1
//           b board name (many per photo, 6.1) | t tag (many per photo) | n pin "x|y|text" (many per photo) | v day last viewed (days since 1970)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SecureFolder
{
    internal sealed partial class LibraryStore
    {
        private Dictionary<string, string> marks;                  // "key|kind|multi-value" -> value
        private const int MaxMarks = 250000;
        private static readonly string[] MarkLabels = { "red", "yellow", "green", "blue", "purple" };

        private void EnsureMarks()                                 // inside sync
        {
            if (marks != null) return;
            marks = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!usable) return;
            try
            {
                string p = Path.Combine(dir, "marks.txt");
                if (!File.Exists(p)) return;
                foreach (string l in File.ReadAllLines(p, Encoding.UTF8))
                {
                    string[] q = l.Split('\t');
                    if (q.Length != 3) continue;
                    string why; if (!MarkOk(q[0], q[1], q[2], out why)) continue;
                    marks[MarkId(q[0], q[1], q[2])] = q[2];
                    if (marks.Count >= MaxMarks) break;
                }
            }
            catch (Exception ex) { Program.Trace("marks read: " + ex.Message); }
        }

        private static string MarkId(string key, string kind, string value) { return key + "|" + kind + "|" + (kind == "t" || kind == "n" || kind == "b" ? value : ""); }

        private static bool MarkOk(string key, string kind, string value, out string why)
        {
            why = "";
            if (key == null || key.Length != 12 || !IsHex(key)) { why = "photo"; return false; }
            if (kind == null || kind.Length != 1 || "rlfhdctnvb".IndexOf(kind[0]) < 0) { why = "kind"; return false; }
            if (value == null || value.Length > 80 || value.IndexOf('\t') >= 0 || value.IndexOf('\n') >= 0 || value.IndexOf('\r') >= 0) { why = "value"; return false; }
            long n; double a, b;
            switch (kind[0])
            {
                case 'r': if (!long.TryParse(value, out n) || n < 1 || n > 5) { why = "rating"; return false; } break;
                case 'l': if (Array.IndexOf(MarkLabels, value) < 0) { why = "label"; return false; } break;
                case 'f': if (value != "pick" && value != "reject") { why = "flag"; return false; } break;
                case 'h': if (value != "1") { why = "tucked"; return false; } break;
                case 'd': if (!long.TryParse(value, out n) || n < 0 || n > 4102444800L) { why = "date"; return false; } break;
                case 'v': if (!long.TryParse(value, out n) || n < 0 || n > 100000) { why = "day"; return false; } break;
                case 'c':
                {
                    string[] xy = value.Split(',');
                    if (xy.Length != 2 || !double.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out a) || !double.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out b) || a < 0 || a > 1 || b < 0 || b > 1) { why = "focus"; return false; }
                    break;
                }
                case 't': if (value.Trim().Length == 0 || value.Length > 32) { why = "tag"; return false; } break;
                case 'b': if (value.Trim().Length == 0 || value.Length > 32 || value.IndexOf('|') >= 0) { why = "board"; return false; } break;   // 6.1: a board name (many per photo)
                case 'n':
                {
                    string[] x = value.Split('|');
                    if (x.Length < 2 || !double.TryParse(x[0], NumberStyles.Float, CultureInfo.InvariantCulture, out a) || !double.TryParse(x[1], NumberStyles.Float, CultureInfo.InvariantCulture, out b) || a < 0 || a > 1 || b < 0 || b > 1) { why = "pin"; return false; }
                    break;
                }
            }
            return true;
        }

        /// <summary>Sets or clears one mark on each photo. forget (kind v only) clears every "last viewed" day. Returns false when something was refused.</summary>
        public bool SetMarks(List<string> keys, string kind, string value, bool on, bool forget, out string why)
        {
            why = "";
            lock (sync)
            {
                EnsureMarks();
                if (forget)
                {
                    if (kind != "v") { why = "kind"; return false; }
                    foreach (string id in new List<string>(marks.Keys)) if (id.IndexOf("|v|", StringComparison.Ordinal) == 12) marks.Remove(id);
                    SaveMarks(); return true;
                }
                if (kind == null || kind.Length != 1 || "rlfhdctnvb".IndexOf(kind[0]) < 0) { why = "kind"; return false; }
                foreach (string k in keys)
                {
                    if (on) { if (!MarkOk(k, kind, value, out why)) return false; }
                    else if (k == null || k.Length != 12 || !IsHex(k)) { why = "photo"; return false; }
                }
                bool multi = kind == "t" || kind == "n" || kind == "b";
                foreach (string k in keys)
                {
                    string id = MarkId(k, kind, value);
                    if (on)
                    {
                        if (marks.Count >= MaxMarks && !marks.ContainsKey(id)) { why = "full"; return false; }
                        if (multi)
                        {
                            int have = 0; string pre = k + "|" + kind + "|";
                            foreach (string e in marks.Keys) if (e.StartsWith(pre, StringComparison.Ordinal)) have++;
                            if (!marks.ContainsKey(id) && have >= (kind == "t" ? 20 : 10)) { why = "many"; return false; }
                        }
                        else marks.Remove(MarkId(k, kind, ""));
                        marks[id] = value;
                    }
                    else marks.Remove(id);
                }
                SaveMarks();
                return true;
            }
        }

        /// <summary>The marks as JSON for /api/library: [["key","kind","value"],...] (only keys in <paramref name="shown"/>).</summary>
        public string MarksJson(HashSet<string> shown)
        {
            lock (sync)
            {
                EnsureMarks();
                StringBuilder sb = new StringBuilder("[");
                int n = 0;
                foreach (KeyValuePair<string, string> kv in marks)
                {
                    string key = kv.Key.Substring(0, 12);
                    if (shown != null && !shown.Contains(key)) continue;
                    if (n++ > 0) sb.Append(',');
                    sb.Append("[\"").Append(key).Append("\",\"").Append(kv.Key[13]).Append("\",").Append(Http.Json(kv.Value)).Append(']');
                }
                return sb.Append(']').ToString();
            }
        }

        /// <summary>6.1 (WP-14): a photo moved: every mark it had under the old key is written under the new key (inside sync).</summary>
        private void MoveMarks(string oldKey, string newKey)
        {
            EnsureMarks();
            string pre = oldKey + "|";
            List<string> mine = new List<string>();
            foreach (string id in marks.Keys) if (id.StartsWith(pre, StringComparison.Ordinal)) mine.Add(id);
            if (mine.Count == 0) return;
            foreach (string id in mine)
            {
                string val = marks[id], nid = newKey + id.Substring(12);
                marks.Remove(id);
                if (!marks.ContainsKey(nid)) marks[nid] = val;
            }
            SaveMarks();
        }

        private void SaveMarks()                                  // inside sync
        {
            if (!usable) return;
            try
            {
                StringBuilder sb = new StringBuilder();
                foreach (KeyValuePair<string, string> kv in marks) sb.Append(kv.Key.Substring(0, 12)).Append('\t').Append(kv.Key[13]).Append('\t').Append(kv.Value).Append('\n');
                WriteAtomic(Path.Combine(dir, "marks.txt"), new UTF8Encoding(false).GetBytes(sb.ToString()));
            }
            catch (Exception ex) { Program.Trace("marks write: " + ex.Message); }
        }
    }
}
