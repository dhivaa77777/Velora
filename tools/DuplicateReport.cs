// Velora - tools/DuplicateReport.cs: a REPORT of duplicate photos (not a feature of the app). READ ONLY: it reads the folder
// and never writes, moves or deletes anything in it (the report goes to another folder, and it refuses to be written inside
// the folder). Two kinds of sets:
//   1. IDENTICAL: the very same bytes (SHA-256), whatever the file is called or wherever it is
//   2. LOOK-ALIKES: the same picture saved differently (another size or quality) - found with Velora's own image
//      fingerprint (the 64-bit difference hash Velora keeps in .velora\index.tsv, grouped with LibraryStore.Duplicates,
//      at most 4 bits apart - exactly what the gallery used to call "look-alike sets")
// For every photo: its name now, the folder it is in, and (when your rename list knows it) the ORIGINAL name it had before
// the renaming rounds. Output: an HTML page to read and a CSV for Excel.
// Run it with tools\duplicate-report.ps1.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Xml;
using SecureFolder;

namespace VeloraTools
{
    public static class DuplicateReport
    {
        private static readonly string[] Exts = { ".jpg", ".jpeg", ".jfif", ".png", ".bmp", ".gif", ".webp", ".tif", ".tiff", ".heic", ".heif" };

        private sealed class Item
        {
            public string Rel, Name, Folder;
            public long Size, Mtime;
            public int W, H;
            public ulong Hash; public bool HasHash;
            public string Sha;
            public string OriginalName = "", OriginalZip = "", OriginalPath = "";
        }

        private sealed class MapRow { public string Person, OriginalZip, OriginalPath, FinalName, FinalPath; }

        public static int Run(string folder, string outDir, string mappingXlsx)
        {
            folder = Path.GetFullPath(folder).TrimEnd('\\');
            outDir = Path.GetFullPath(outDir).TrimEnd('\\');
            if ((outDir + "\\").StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("SAFETY: the report must not be written inside the folder it reads.");
            if (!Directory.Exists(folder)) throw new InvalidOperationException("The folder does not exist: " + folder);
            Console.WriteLine("Reading (read only): " + Path.GetFileName(folder));

            // 1. every photo
            List<Item> items = new List<Item>();
            int unreadable = 0;
            Stack<string> todo = new Stack<string>(); todo.Push(folder);
            while (todo.Count > 0)
            {
                string d = todo.Pop();
                try
                {
                    foreach (string e in Directory.EnumerateFileSystemEntries(d))
                    {
                        string n = Path.GetFileName(e);
                        if (d == folder && (n == ".velora" || n == ".sfvault" || n == ".sfpending")) continue;
                        FileAttributes a = File.GetAttributes(e);
                        if ((a & FileAttributes.ReparsePoint) != 0) continue;
                        if ((a & FileAttributes.Directory) != 0) { todo.Push(e); continue; }
                        if (Array.IndexOf(Exts, Path.GetExtension(e).ToLowerInvariant()) < 0) continue;
                        FileInfo fi = new FileInfo(e);
                        Item it = new Item();
                        it.Rel = e.Substring(folder.Length + 1); it.Name = n;
                        it.Folder = Path.GetDirectoryName(it.Rel); if (it.Folder == null) it.Folder = "";
                        it.Size = fi.Length; it.Mtime = fi.LastWriteTimeUtc.Ticks;
                        items.Add(it);
                    }
                }
                catch (Exception) { unreadable++; }
            }
            if (items.Count == 0)
            {
                if (Directory.Exists(Path.Combine(folder, ".sfvault")))
                    throw new InvalidOperationException("The folder is LOCKED (its photos are inside Velora's vault). Open it in Velora with its password first, then run the report again.");
                throw new InvalidOperationException("No photos were found in the folder.");
            }
            Console.WriteLine("  " + items.Count + " photos found" + (unreadable > 0 ? " (" + unreadable + " places could not be read)" : ""));

            // 2. Velora's fingerprints (read from its index, never recomputed, nothing written)
            Dictionary<string, Item> byRel = new Dictionary<string, Item>(StringComparer.OrdinalIgnoreCase);
            foreach (Item it in items) byRel[it.Rel] = it;
            int fingerprinted = 0;
            string indexPath = Path.Combine(folder, ".velora", "index.tsv");
            try
            {
                if (File.Exists(indexPath))
                {
                    string[] lines = File.ReadAllLines(indexPath, Encoding.UTF8);
                    for (int i = 1; i < lines.Length; i++)
                    {
                        string[] q = lines[i].Split('\t');
                        if (q.Length < 9) continue;
                        Item it;
                        if (!byRel.TryGetValue(q[0], out it)) continue;
                        long size, mtime; int w, h; ulong hash;
                        if (!long.TryParse(q[1], out size) || !long.TryParse(q[2], out mtime) || size != it.Size || mtime != it.Mtime) continue;   // the photo changed since: not trusted
                        int.TryParse(q[3], out w); int.TryParse(q[4], out h); it.W = w; it.H = h;
                        if (q[8].Length == 16 && ulong.TryParse(q[8], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out hash)) { it.Hash = hash; it.HasHash = true; fingerprinted++; }
                    }
                }
            }
            catch (Exception ex) { Console.WriteLine("  (Velora's fingerprint index could not be read: " + ex.Message + ")"); }
            Console.WriteLine("  " + fingerprinted + " of " + items.Count + " have Velora's fingerprint");

            // 3. IDENTICAL: same size first (cheap), then the bytes (SHA-256)
            Dictionary<long, List<Item>> bySize = new Dictionary<long, List<Item>>();
            foreach (Item it in items) { List<Item> l; if (!bySize.TryGetValue(it.Size, out l)) { l = new List<Item>(); bySize[it.Size] = l; } l.Add(it); }
            List<Item> candidates = new List<Item>();
            foreach (List<Item> l in bySize.Values) if (l.Count > 1) candidates.AddRange(l);
            Console.WriteLine("  checking the bytes of " + candidates.Count + " photos that share a size ...");
            int done = 0, failed = 0;
            ParallelOptions po = new ParallelOptions(); po.MaxDegreeOfParallelism = 4;
            Parallel.ForEach(candidates, po, it =>
            {
                try
                {
                    using (FileStream fs = new FileStream(Path.Combine(folder, it.Rel), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan))
                    using (SHA256 sha = SHA256.Create())
                        it.Sha = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "");
                }
                catch (Exception) { System.Threading.Interlocked.Increment(ref failed); }
                int n = System.Threading.Interlocked.Increment(ref done);
                if (n % 1000 == 0) Console.WriteLine("    " + n + " / " + candidates.Count);
            });
            Dictionary<string, List<Item>> bySha = new Dictionary<string, List<Item>>();
            foreach (Item it in candidates) { if (it.Sha == null) continue; List<Item> l; if (!bySha.TryGetValue(it.Sha, out l)) { l = new List<Item>(); bySha[it.Sha] = l; } l.Add(it); }
            List<List<Item>> identical = bySha.Values.Where(l => l.Count > 1).Select(l => l.OrderBy(x => x.Rel, StringComparer.OrdinalIgnoreCase).ToList()).OrderByDescending(l => l.Count).ThenBy(l => l[0].Rel, StringComparer.OrdinalIgnoreCase).ToList();
            HashSet<string> inIdentical = new HashSet<string>(identical.SelectMany(l => l.Select(x => x.Rel)), StringComparer.OrdinalIgnoreCase);

            // 4. LOOK-ALIKES: Velora's own grouping (<= 4 bits apart), minus sets that are already wholly identical
            List<KeyValuePair<string, ulong>> prints = items.Where(x => x.HasHash).Select(x => new KeyValuePair<string, ulong>(x.Rel, x.Hash)).ToList();
            List<List<Item>> alike = new List<List<Item>>();
            foreach (List<string> g in LibraryStore.Duplicates(prints, 4))
            {
                List<Item> members = g.Select(r => byRel[r]).OrderBy(x => x.Rel, StringComparer.OrdinalIgnoreCase).ToList();
                if (members.Count < 2) continue;
                if (members.All(x => x.Sha != null) && members.Select(x => x.Sha).Distinct().Count() == 1) continue;       // all the same bytes: already in the first part
                alike.Add(members);
            }
            alike = alike.OrderByDescending(l => l.Count).ThenBy(l => l[0].Rel, StringComparer.OrdinalIgnoreCase).ToList();

            // 5. original names from the rename list
            int matched = 0;
            if (!string.IsNullOrEmpty(mappingXlsx) && File.Exists(mappingXlsx))
            {
                try
                {
                    Dictionary<string, List<MapRow>> map = ReadMapping(mappingXlsx);
                    foreach (Item it in items.Where(x => inIdentical.Contains(x.Rel) || alike.Any(l => l.Contains(x))))
                    {
                        List<MapRow> rows;
                        if (!map.TryGetValue(it.Name.ToLowerInvariant(), out rows)) continue;
                        MapRow best = rows.FirstOrDefault(r => it.Rel.EndsWith(Path.Combine(r.Person ?? "", r.FinalName ?? ""), StringComparison.OrdinalIgnoreCase)) ?? rows[0];
                        it.OriginalPath = best.OriginalPath ?? ""; it.OriginalZip = best.OriginalZip ?? "";
                        it.OriginalName = string.IsNullOrEmpty(best.OriginalPath) ? "" : Path.GetFileName(best.OriginalPath.Replace('/', '\\'));
                        matched++;
                    }
                }
                catch (Exception ex) { Console.WriteLine("  (the rename list could not be read: " + ex.Message + ")"); }
            }

            // 6. write the report (outside the folder)
            Directory.CreateDirectory(outDir);
            string stamp = DateTime.Now.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture);
            string baseName = Path.Combine(outDir, "Velora duplicate report - " + Path.GetFileName(folder) + " " + stamp);
            long extraBytes = identical.Sum(l => (l.Count - 1) * l[0].Size);
            int extraFiles = identical.Sum(l => l.Count - 1);
            WriteCsv(baseName + ".csv", identical, alike, inIdentical);
            WriteHtml(baseName + ".html", folder, items.Count, fingerprinted, identical, alike, extraFiles, extraBytes, matched, failed);
            Console.WriteLine();
            Console.WriteLine("Identical sets: " + identical.Count + " (" + identical.Sum(l => l.Count) + " files; " + extraFiles + " extra copies, " + (extraBytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " MB)");
            Console.WriteLine("Look-alike sets (same picture, different file): " + alike.Count + " (" + alike.Sum(l => l.Count) + " files)");
            Console.WriteLine("Original names found for " + matched + " of the photos in the report");
            Console.WriteLine("REPORT: " + baseName + ".html");
            Console.WriteLine("REPORT: " + baseName + ".csv");
            return 0;
        }

        /// <summary>FOR THE TEST ONLY: writes Velora's fingerprint index (.velora\index.tsv) for a scratch folder under %TEMP%, as the gallery would.</summary>
        public static void BuildIndexForTest(string folder)
        {
            folder = Path.GetFullPath(folder).TrimEnd('\\');
            if (!folder.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("SAFETY: test folders only.");
            Directory.CreateDirectory(Path.Combine(folder, ".velora"));
            StringBuilder sb = new StringBuilder("velora-index\t1\n");
            foreach (string f in Directory.EnumerateFiles(folder, "*.jpg", SearchOption.AllDirectories))
            {
                if (f.Contains("\\.velora\\")) continue;
                string color; ulong hash;
                LibraryStore.Analyse(File.ReadAllBytes(f), out color, out hash);
                FileInfo fi = new FileInfo(f);
                sb.Append(f.Substring(folder.Length + 1)).Append('\t').Append(fi.Length).Append('\t').Append(fi.LastWriteTimeUtc.Ticks).Append("\t100\t100\t0\t0\t").Append(color).Append('\t').Append(hash.ToString("x16")).Append('\n');
            }
            File.WriteAllText(Path.Combine(folder, ".velora", "index.tsv"), sb.ToString(), new UTF8Encoding(false));
        }

        // ---------------- the rename list (.xlsx, read only) ----------------
        private static readonly System.Xml.Linq.XNamespace Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

        private static Dictionary<string, List<MapRow>> ReadMapping(string xlsx)
        {
            Dictionary<string, List<MapRow>> map = new Dictionary<string, List<MapRow>>();
            using (ZipArchive z = ZipFile.OpenRead(xlsx))
            {
                List<string> strings = new List<string>();
                ZipArchiveEntry ss = z.GetEntry("xl/sharedStrings.xml");
                if (ss != null)
                    using (Stream st = ss.Open())
                        foreach (System.Xml.Linq.XElement si in System.Xml.Linq.XDocument.Load(st).Root.Elements(Ns + "si"))
                            strings.Add(string.Concat(si.Descendants(Ns + "t").Select(t => t.Value)));
                ZipArchiveEntry sheet = z.GetEntry("xl/worksheets/sheet1.xml");
                if (sheet == null) return map;
                Dictionary<string, int> col = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);   // header name -> column number
                bool header = true;
                using (Stream st = sheet.Open())
                    foreach (System.Xml.Linq.XElement rowEl in System.Xml.Linq.XDocument.Load(st).Descendants(Ns + "row"))
                    {
                        Dictionary<int, string> row = new Dictionary<int, string>();
                        foreach (System.Xml.Linq.XElement c in rowEl.Elements(Ns + "c"))
                        {
                            string cell = (string)c.Attribute("r") ?? "", type = (string)c.Attribute("t") ?? "";
                            int ci = 0; foreach (char ch in cell) { if (ch >= 'A' && ch <= 'Z') ci = ci * 26 + (ch - 'A' + 1); else break; }
                            string val;
                            if (type == "inlineStr") val = string.Concat(c.Descendants(Ns + "t").Select(t => t.Value));
                            else
                            {
                                System.Xml.Linq.XElement v = c.Element(Ns + "v");
                                val = v == null ? "" : v.Value;
                                if (type == "s") { int si; if (int.TryParse(val, out si) && si >= 0 && si < strings.Count) val = strings[si]; }
                            }
                            row[ci] = val;
                        }
                        Flush(row, header, col, map);
                        header = false;
                    }
            }
            return map;
        }

        private static void Flush(Dictionary<int, string> row, bool header, Dictionary<string, int> col, Dictionary<string, List<MapRow>> map)
        {
            if (header) { foreach (KeyValuePair<int, string> kv in row) col[kv.Value.Trim()] = kv.Key; return; }
            Func<string, string> get = name => { int c; string v; return col.TryGetValue(name, out c) && row.TryGetValue(c, out v) ? v : ""; };
            string fin = get("final_file_name");
            if (fin.Length == 0) return;
            MapRow m = new MapRow { Person = get("person"), OriginalZip = get("original_zip"), OriginalPath = get("original_path"), FinalName = fin, FinalPath = get("final_path") };
            List<MapRow> l; string key = fin.ToLowerInvariant();
            if (!map.TryGetValue(key, out l)) { l = new List<MapRow>(); map[key] = l; }
            l.Add(m);
        }

        // ---------------- output ----------------
        private static string Csv(string s) { return "\"" + (s ?? "").Replace("\"", "\"\"") + "\""; }
        private static string Mb(long b) { return (b / (1024.0 * 1024.0)).ToString("0.00", CultureInfo.InvariantCulture); }
        private static string Date(Item it) { try { return new DateTime(it.Mtime, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture); } catch { return ""; } }

        private static void WriteCsv(string path, List<List<Item>> identical, List<List<Item>> alike, HashSet<string> inIdentical)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("Kind,Set,File name now,Folder it is in,Original name (before renaming),Original zip,Size (MB),Width,Height,Last changed,Same file bytes as\r\n");
            int set = 0;
            foreach (List<Item> l in identical)
            {
                set++;
                for (int i = 0; i < l.Count; i++)
                    sb.Append(Csv("IDENTICAL")).Append(',').Append(set).Append(',').Append(Csv(l[i].Name)).Append(',').Append(Csv(l[i].Folder)).Append(',').Append(Csv(l[i].OriginalName)).Append(',').Append(Csv(l[i].OriginalZip)).Append(',')
                      .Append(Mb(l[i].Size)).Append(',').Append(l[i].W).Append(',').Append(l[i].H).Append(',').Append(Csv(Date(l[i]))).Append(',').Append(Csv(i == 0 ? "(first of the set)" : "same as " + l[0].Name)).Append("\r\n");
            }
            set = 0;
            foreach (List<Item> l in alike)
            {
                set++;
                for (int i = 0; i < l.Count; i++)
                {
                    string same = "";
                    for (int j = 0; j < i; j++) if (l[i].Sha != null && l[i].Sha == l[j].Sha) { same = "same bytes as " + l[j].Name; break; }
                    sb.Append(Csv("LOOK-ALIKE")).Append(',').Append(set).Append(',').Append(Csv(l[i].Name)).Append(',').Append(Csv(l[i].Folder)).Append(',').Append(Csv(l[i].OriginalName)).Append(',').Append(Csv(l[i].OriginalZip)).Append(',')
                      .Append(Mb(l[i].Size)).Append(',').Append(l[i].W).Append(',').Append(l[i].H).Append(',').Append(Csv(Date(l[i]))).Append(',').Append(Csv(same)).Append("\r\n");
                }
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        private static void WriteHtml(string path, string folder, int total, int fingerprinted, List<List<Item>> identical, List<List<Item>> alike, int extraFiles, long extraBytes, int matched, int failed)
        {
            Func<string, string> h = s => WebUtility.HtmlEncode(s ?? "");
            StringBuilder sb = new StringBuilder();
            sb.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>Velora duplicate report</title><style>");
            sb.Append(":root{color-scheme:light dark;--bg:#fff;--fg:#1d1a24;--mu:#6b6578;--ln:#ddd8e6;--ac:#6d4bd1;--soft:#f5f2fb}@media(prefers-color-scheme:dark){:root{--bg:#0f0d14;--fg:#f0edf6;--mu:#a49db3;--ln:#2c2738;--ac:#b9a2ff;--soft:#181521}}");
            sb.Append("body{margin:0;background:var(--bg);color:var(--fg);font:15px/1.5 system-ui,Segoe UI,Roboto,sans-serif;padding:24px 16px 64px}main{max-width:1100px;margin:0 auto}h1{font-weight:300;letter-spacing:.04em}h2{margin-top:40px;border-bottom:1px solid var(--ln);padding-bottom:6px}");
            sb.Append(".sum{display:flex;flex-wrap:wrap;gap:12px;margin:16px 0}.sum div{background:var(--soft);border:1px solid var(--ln);border-radius:12px;padding:10px 16px}.sum b{display:block;font-size:1.5em}");
            sb.Append(".set{border:1px solid var(--ln);border-radius:12px;margin:14px 0;overflow:hidden}.set h3{margin:0;padding:8px 14px;background:var(--soft);font-size:.95em;color:var(--mu)}table{border-collapse:collapse;width:100%}td,th{padding:6px 14px;text-align:left;vertical-align:top;border-top:1px solid var(--ln);font-size:.92em}th{color:var(--mu);font-weight:600}td.n{word-break:break-all}.mu{color:var(--mu)}</style></head><body><main>");
            sb.Append("<h1>Duplicate photo report</h1><p class=\"mu\">Folder: ").Append(h(Path.GetFileName(folder))).Append(" &middot; made ").Append(h(DateTime.Now.ToString("d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture))).Append(" &middot; read only: nothing in the folder was changed.</p>");
            sb.Append("<div class=\"sum\"><div><b>").Append(total.ToString("N0", CultureInfo.InvariantCulture)).Append("</b>photos checked</div><div><b>").Append(identical.Count).Append("</b>sets of identical photos</div><div><b>").Append(extraFiles).Append("</b>extra copies (").Append(Mb(extraBytes)).Append(" MB)</div><div><b>").Append(alike.Count).Append("</b>look-alike sets</div></div>");
            sb.Append("<h2>1. Identical photos (exactly the same file content)</h2><p class=\"mu\">Each set is the same photo stored more than once. Names and folders as they are now; the original name is the one before your renaming rounds (from your rename list).</p>");
            Sets(sb, identical, h);
            sb.Append("<h2>2. Look-alikes (the same picture, a different file)</h2><p class=\"mu\">Found with Velora&rsquo;s image fingerprint: the same picture saved at another size or quality. They are NOT the same bytes, so check before you remove either.</p>");
            Sets(sb, alike, h);
            sb.Append("<p class=\"mu\" style=\"margin-top:40px\">" + fingerprinted + " of " + total + " photos had Velora&rsquo;s fingerprint" + (failed > 0 ? "; " + failed + " files could not be read" : "") + ". Original names found for " + matched + " photos in this report.</p></main></body></html>");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        private static void Sets(StringBuilder sb, List<List<Item>> sets, Func<string, string> h)
        {
            if (sets.Count == 0) { sb.Append("<p>None found.</p>"); return; }
            int n = 0;
            foreach (List<Item> l in sets)
            {
                n++;
                sb.Append("<div class=\"set\"><h3>Set ").Append(n).Append(" &middot; ").Append(l.Count).Append(" photos</h3><table><tr><th>Name now</th><th>Folder</th><th>Original name</th><th>Size</th><th>Pixels</th></tr>");
                foreach (Item it in l)
                    sb.Append("<tr><td class=\"n\">").Append(h(it.Name)).Append("</td><td class=\"n\">").Append(h(it.Folder)).Append("</td><td class=\"n\">").Append(it.OriginalName.Length > 0 ? h(it.OriginalName) + (it.OriginalZip.Length > 0 ? " <span class=\"mu\">(in " + h(it.OriginalZip) + ")</span>" : "") : "<span class=\"mu\">not in the rename list</span>")
                      .Append("</td><td>").Append(Mb(it.Size)).Append(" MB</td><td>").Append(it.W > 0 ? it.W + " &times; " + it.H : "").Append("</td></tr>");
                sb.Append("</table></div>");
            }
        }
    }
}
