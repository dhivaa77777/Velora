// Velora 7.0.0 - PeopleInfo.cs: PEOPLE INFO, the owner's own little spreadsheet about the people (muses) of a folder.
// Settings > People info (PC only) shows one row for every person the gallery shows from the open folder, and columns the owner makes:
// Birthday, Born place, Debut date, Group ... Each column has a type (text, long text, date, number, choice, tags, yes / no, rating,
// link, colour). What is typed, or pasted from Excel, shows on that person's page. Nothing here is specific to any kind of person.
//
// Where it lives: in the folder itself, .velora\people.txt (see Library.People.cs) - so it is protected, locked and carried with the folder,
// never next to Velora's settings and never sent anywhere. UTF-8, one line each, tab separated, tabs / new lines / backslashes escaped:
//     V <TAB> 1
//     C <TAB> id <TAB> type <TAB> name <TAB> option|option|...        a column (in the order shown)
//     R <TAB> person <TAB> column id <TAB> value                       one cell (an empty cell has no line); column "_on" = "0" means the row is switched off
// A line that does not parse is skipped, never fatal. A person the gallery no longer shows (a folder or subfolder left out in Settings >
// Gallery folders) keeps its lines in the file but is not listed or sent anywhere; ticking it again brings everything back.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SecureFolder
{
    internal sealed class PeopleColumn
    {
        public string Id = "", Name = "", Type = "text";
        public List<string> Options = new List<string>();
    }

    internal sealed class PeopleInfo
    {
        public const int MaxColumns = 40, MaxOptions = 200, MaxTagsPerCell = 20, MaxPeople = 5000;
        public const string BirthdayId = "birthday", OnId = "_on";
        public static readonly string[] Types = { "text", "longtext", "date", "number", "choice", "tags", "yesno", "rating", "link", "colour" };

        public readonly List<PeopleColumn> Columns = new List<PeopleColumn>();
        public readonly Dictionary<string, Dictionary<string, string>> Rows = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

        /// <summary>A new folder starts with three plain columns; the owner renames, adds or removes them (the Birthday one can be renamed, not removed).</summary>
        public static PeopleInfo Defaults()
        {
            PeopleInfo p = new PeopleInfo();
            p.Columns.Add(new PeopleColumn { Id = BirthdayId, Name = "Birthday", Type = "date" });
            p.Columns.Add(new PeopleColumn { Id = "c1", Name = "Born place", Type = "text" });
            p.Columns.Add(new PeopleColumn { Id = "c2", Name = "Notes", Type = "longtext" });
            return p;
        }

        public static bool KnownType(string t) { return Array.IndexOf(Types, t ?? "") >= 0; }

        // ---------------------------------------------------------------- the file
        private static string Esc(string s)
        {
            if (s == null) return "";
            StringBuilder b = new StringBuilder(s.Length + 4);
            foreach (char c in s)
            {
                if (c == '\\') b.Append("\\\\"); else if (c == '\t') b.Append("\\t"); else if (c == '\n') b.Append("\\n"); else if (c == '\r') { }
                else b.Append(c);
            }
            return b.ToString();
        }
        private static string Unesc(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            StringBuilder b = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length) { char n = s[++i]; b.Append(n == 't' ? '\t' : n == 'n' ? '\n' : n); }
                else b.Append(c);
            }
            return b.ToString();
        }
        /// <summary>Escapes one field the same way the file does (the page sends its pasted cells in this form).</summary>
        public static string Escape(string s) { return Esc(s); }
        public static string Unescape(string s) { return Unesc(s ?? ""); }

        public static PeopleInfo Parse(string text)
        {
            PeopleInfo p = new PeopleInfo();
            bool anyColumn = false;
            foreach (string line in (text ?? "").Split('\n'))
            {
                if (line.Length < 3) continue;
                string[] q = line.TrimEnd('\r').Split('\t');
                if (q[0] == "C" && q.Length >= 4 && p.Columns.Count < MaxColumns)
                {
                    PeopleColumn c = new PeopleColumn { Id = Unesc(q[1]), Type = Unesc(q[2]), Name = Unesc(q[3]) };
                    if (!ValidId(c.Id) || !KnownType(c.Type) || p.Col(c.Id) != null) continue;
                    if (c.Id == BirthdayId) c.Type = "date";
                    c.Name = CleanName(c.Name, c.Id);
                    if (q.Length >= 5 && q[4].Length > 0) foreach (string o in Unesc(q[4]).Split('|')) { string t = o.Trim(); if (t.Length > 0 && t.Length <= 60 && !HasOption(c.Options, t) && c.Options.Count < MaxOptions) c.Options.Add(t); }
                    p.Columns.Add(c); anyColumn = true;
                }
            }
            if (!anyColumn) { PeopleInfo d = Defaults(); p.Columns.AddRange(d.Columns); }
            if (p.Col(BirthdayId) == null) p.Columns.Insert(0, new PeopleColumn { Id = BirthdayId, Name = "Birthday", Type = "date" });
            foreach (string line in (text ?? "").Split('\n'))
            {
                string[] q = line.TrimEnd('\r').Split('\t');
                if (q.Length != 4 || q[0] != "R") continue;
                string who = Unesc(q[1]), col = Unesc(q[2]), val = Unesc(q[3]);
                if (who.Length == 0 || who.Length > 200) continue;
                if (col == OnId) { if (val == "0") p.Row(who)[OnId] = "0"; continue; }
                PeopleColumn c = p.Col(col);
                if (c == null || val.Length == 0) continue;
                string clean = p.Clean(c, val, true);       // an option a cell uses is always in the column's list again
                if (clean != null && clean.Length > 0) p.Row(who)[col] = clean;
            }
            return p;
        }

        public string Serialize()
        {
            StringBuilder sb = new StringBuilder("V\t1\n");
            foreach (PeopleColumn c in Columns) sb.Append("C\t").Append(Esc(c.Id)).Append('\t').Append(c.Type).Append('\t').Append(Esc(c.Name)).Append('\t').Append(Esc(string.Join("|", c.Options.ToArray()))).Append('\n');
            List<string> who = new List<string>(Rows.Keys); who.Sort(StringComparer.Ordinal);
            foreach (string w in who)
            {
                Dictionary<string, string> row = Rows[w];
                foreach (PeopleColumn c in Columns) { string v; if (row.TryGetValue(c.Id, out v) && v.Length > 0) sb.Append("R\t").Append(Esc(w)).Append('\t').Append(Esc(c.Id)).Append('\t').Append(Esc(v)).Append('\n'); }
                string on; if (row.TryGetValue(OnId, out on) && on == "0") sb.Append("R\t").Append(Esc(w)).Append("\t_on\t0\n");
            }
            return sb.ToString();
        }

        // ---------------------------------------------------------------- columns
        private static bool ValidId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 16) return false;
            foreach (char c in id) if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))) return false;
            return true;
        }
        private static string CleanName(string n, string fallback)
        {
            StringBuilder b = new StringBuilder();
            foreach (char c in (n ?? "").Trim()) b.Append(c < ' ' ? ' ' : c);
            string s = b.ToString().Trim();
            if (s.Length > 40) s = s.Substring(0, 40).Trim();
            return s.Length == 0 ? (fallback == BirthdayId ? "Birthday" : "Column") : s;
        }
        private static bool HasOption(List<string> list, string v) { foreach (string o in list) if (string.Equals(o, v, StringComparison.OrdinalIgnoreCase)) return true; return false; }
        private static string OptionOf(List<string> list, string v) { foreach (string o in list) if (string.Equals(o, v, StringComparison.OrdinalIgnoreCase)) return o; return null; }

        public PeopleColumn Col(string id) { foreach (PeopleColumn c in Columns) if (c.Id == id) return c; return null; }
        private Dictionary<string, string> Row(string who)
        {
            Dictionary<string, string> r;
            if (!Rows.TryGetValue(who, out r)) { r = new Dictionary<string, string>(StringComparer.Ordinal); Rows[who] = r; }
            return r;
        }

        private string NewId()
        {
            int n = 0;
            foreach (PeopleColumn c in Columns) if (c.Id != null && c.Id.Length > 1 && c.Id[0] == 'c') { int k; if (int.TryParse(c.Id.Substring(1), out k) && k > n) n = k; }
            return "c" + (n + 1);
        }

        /// <summary>Replaces the columns. defs: [id (empty = new), type, name, options "a|b"]. A column left out of the list is removed with its cells; the Birthday column stays (it can
        /// be renamed). A changed type keeps the cells that still fit. Returns false when the list is not usable.</summary>
        public bool SetColumns(List<string[]> defs)
        {
            if (defs == null || defs.Count > MaxColumns) return false;
            List<PeopleColumn> next = new List<PeopleColumn>();
            Dictionary<string, string> idMap = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string[] d in defs)
            {
                if (d == null || d.Length < 3) return false;
                string id = d[0] ?? "", type = d[1] ?? "", name = d[2] ?? "", opts = d.Length > 3 ? d[3] ?? "" : "";
                if (!KnownType(type)) return false;
                PeopleColumn old = id.Length > 0 ? Col(id) : null;
                if (id.Length > 0 && old == null) id = "";                       // an unknown id is a new column
                PeopleColumn c = new PeopleColumn { Type = id == BirthdayId ? "date" : type };
                c.Name = CleanName(name, id);
                if (c.Type == "choice" || c.Type == "tags") foreach (string o in opts.Split('|')) { string t = o.Trim(); if (t.Length > 0 && t.Length <= 60 && !HasOption(c.Options, t) && c.Options.Count < MaxOptions) c.Options.Add(t); }
                c.Id = id.Length > 0 ? id : null;
                next.Add(c);
            }
            // every id once; the Birthday column always there
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            List<PeopleColumn> keep = new List<PeopleColumn>();
            foreach (PeopleColumn c in next) { if (c.Id != null) { if (!seen.Add(c.Id)) continue; } keep.Add(c); }
            if (!seen.Contains(BirthdayId)) { PeopleColumn b = Col(BirthdayId) ?? new PeopleColumn { Id = BirthdayId, Name = "Birthday", Type = "date" }; keep.Insert(0, new PeopleColumn { Id = BirthdayId, Name = b.Name, Type = "date" }); seen.Add(BirthdayId); }
            if (keep.Count > MaxColumns) return false;
            List<PeopleColumn> oldCols = new List<PeopleColumn>(Columns);
            Columns.Clear(); Columns.AddRange(keep);
            foreach (PeopleColumn c in Columns) if (c.Id == null) { c.Id = NewId(); }
            // cells of removed columns go; cells whose type changed are checked again
            HashSet<string> alive = new HashSet<string>(StringComparer.Ordinal);
            foreach (PeopleColumn c in Columns) alive.Add(c.Id);
            foreach (KeyValuePair<string, Dictionary<string, string>> kv in new List<KeyValuePair<string, Dictionary<string, string>>>(Rows))
            {
                foreach (string cid in new List<string>(kv.Value.Keys))
                {
                    if (cid == OnId) continue;
                    if (!alive.Contains(cid)) { kv.Value.Remove(cid); continue; }
                    PeopleColumn nc = Col(cid), oc = null; foreach (PeopleColumn o in oldCols) if (o.Id == cid) oc = o;
                    if (oc != null && oc.Type != nc.Type) { string v = Clean(nc, kv.Value[cid], true); if (v == null || v.Length == 0) kv.Value.Remove(cid); else kv.Value[cid] = v; }
                }
                if (kv.Value.Count == 0) Rows.Remove(kv.Key);
            }
            return true;
        }

        // ---------------------------------------------------------------- cells
        /// <summary>Sets one cell. Returns false when the value does not fit the column's type (nothing changes). "" clears. who = a person's name; col = a column id or "_on".</summary>
        public bool SetCell(string who, string col, string raw)
        {
            if (string.IsNullOrEmpty(who) || who.Length > 200) return false;
            if (col == OnId)
            {
                if (raw != "0" && raw != "1" && raw != "") return false;
                if (raw == "0") Row(who)[OnId] = "0"; else { Dictionary<string, string> r; if (Rows.TryGetValue(who, out r)) { r.Remove(OnId); if (r.Count == 0) Rows.Remove(who); } }
                return true;
            }
            PeopleColumn c = Col(col);
            if (c == null) return false;
            if (Rows.Count >= MaxPeople && !Rows.ContainsKey(who)) return false;
            string v = Clean(c, raw ?? "", true);
            if (v == null) return false;
            if (v.Length == 0) { Dictionary<string, string> r; if (Rows.TryGetValue(who, out r)) { r.Remove(col); if (r.Count == 0) Rows.Remove(who); } return true; }
            Row(who)[col] = v;
            return true;
        }

        /// <summary>Checks and tidies a value for a column. Null = does not fit. "" = empty. grow = a new choice / tag may be added to the column's list.</summary>
        public string Clean(PeopleColumn c, string raw, bool grow)
        {
            if (raw == null) return "";
            string v = raw.Trim();
            if (v.Length == 0) return "";
            double d; int n;
            switch (c.Type)
            {
                case "text":
                {
                    StringBuilder b = new StringBuilder();
                    foreach (char ch in v) b.Append(ch < ' ' ? ' ' : ch);
                    string t = b.ToString().Trim();
                    return t.Length > 200 ? null : t;
                }
                case "longtext":
                {
                    string t = v.Replace("\r\n", "\n").Replace('\r', '\n');
                    return t.Length > 2000 ? null : t;
                }
                case "date": return IsoDate(v) ? v : null;
                case "number":
                    if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) || double.IsNaN(d) || double.IsInfinity(d) || Math.Abs(d) > 1e15) return null;
                    return d.ToString("0.##########", CultureInfo.InvariantCulture);
                case "yesno": return v == "1" || v == "0" ? v : null;
                case "rating": return int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n >= 1 && n <= 5 ? n.ToString(CultureInfo.InvariantCulture) : null;
                case "colour": return v.Length == 7 && v[0] == '#' && IsHex(v.Substring(1)) ? v.ToLowerInvariant() : null;
                case "link":
                    if (v.Length > 300 || v.IndexOf(' ') >= 0 || !(v.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || v.StartsWith("https://", StringComparison.OrdinalIgnoreCase))) return null;
                    foreach (char ch in v) if (ch < ' ') return null;
                    return v;
                case "choice":
                {
                    if (v.Length > 60 || v.IndexOf('\n') >= 0) return null;
                    string have = OptionOf(c.Options, v);
                    if (have != null) return have;
                    if (!grow || c.Options.Count >= MaxOptions) return null;
                    c.Options.Add(v); return v;
                }
                case "tags":
                {
                    List<string> got = new List<string>();
                    foreach (string part in v.Split('|'))
                    {
                        string t = part.Trim();
                        if (t.Length == 0) continue;
                        if (t.Length > 40 || t.IndexOf('\n') >= 0) return null;
                        string have = OptionOf(c.Options, t);
                        if (have == null) { if (!grow || c.Options.Count >= MaxOptions) return null; c.Options.Add(t); have = t; }
                        if (!HasOption(got, have)) got.Add(have);
                        if (got.Count > MaxTagsPerCell) return null;
                    }
                    return string.Join("|", got.ToArray());
                }
            }
            return null;
        }

        private static bool IsHex(string s) { foreach (char c in s) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false; return s.Length > 0; }

        /// <summary>yyyy, yyyy-MM, yyyy-MM-dd or MM-dd (a birthday without its year), really existing (a debut may be only a year or a month).</summary>
        public static bool IsoDate(string v)
        {
            if (v == null) return false;
            int y, m, dd;
            string[] p = v.Split('-');
            if (p.Length == 2 && p[0].Length == 2)                    // MM-dd: no year (29 Feb is allowed)
                return p[1].Length == 2 && int.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out m) && int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out dd) && m >= 1 && m <= 12 && dd >= 1 && dd <= DateTime.DaysInMonth(2024, m);
            if (p.Length < 1 || p.Length > 3 || p[0].Length != 4 || !int.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out y) || y < 1000 || y > 2200) return false;
            if (p.Length == 1) return true;
            if (p[1].Length != 2 || !int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out m) || m < 1 || m > 12) return false;
            if (p.Length == 2) return true;
            if (p[2].Length != 2 || !int.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out dd) || dd < 1 || dd > DateTime.DaysInMonth(y, m)) return false;
            return true;
        }

        // ---------------------------------------------------------------- what the page gets
        /// <summary>The table as JSON for the people the gallery shows now. Rows of anybody else stay in the file but are never listed or sent.</summary>
        public string ToJson(ICollection<string> people, bool canEdit, string folder)
        {
            StringBuilder sb = new StringBuilder("{\"folder\":").Append(Http.Json(folder ?? "")).Append(",\"canEdit\":").Append(canEdit ? "true" : "false").Append(",\"columns\":[");
            bool first = true;
            foreach (PeopleColumn c in Columns)
            {
                if (!first) sb.Append(','); first = false;
                sb.Append("{\"id\":").Append(Http.Json(c.Id)).Append(",\"name\":").Append(Http.Json(c.Name)).Append(",\"type\":").Append(Http.Json(c.Type)).Append(",\"options\":[");
                for (int i = 0; i < c.Options.Count; i++) { if (i > 0) sb.Append(','); sb.Append(Http.Json(c.Options[i])); }
                sb.Append("]}");
            }
            sb.Append("],\"people\":[");
            List<string> names = new List<string>(people); names.Sort(StringComparer.CurrentCultureIgnoreCase);
            for (int i = 0; i < names.Count; i++) { if (i > 0) sb.Append(','); sb.Append(Http.Json(names[i])); }
            sb.Append("],\"rows\":{");
            first = true;
            foreach (string who in names)
            {
                Dictionary<string, string> row;
                if (!Rows.TryGetValue(who, out row) || row.Count == 0) continue;
                if (!first) sb.Append(','); first = false;
                sb.Append(Http.Json(who)).Append(":{");
                bool f2 = true;
                foreach (KeyValuePair<string, string> kv in row) { if (!f2) sb.Append(','); f2 = false; sb.Append(Http.Json(kv.Key)).Append(':').Append(Http.Json(kv.Value)); }
                sb.Append('}');
            }
            return sb.Append("}}").ToString();
        }
    }
}
