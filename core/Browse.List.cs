// SecureFolder - Browse.List.cs
// Part of class BrowseForm (split from Browse.cs for readability: the code is unchanged). 
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace SecureFolder
{
    internal sealed partial class BrowseForm
    {
        // ---------------- building blocks ----------------
        private Button Small(string text, int x, int y, int w)
        {
            Button b = Btn(text, false, x, y, w); b.Height = 30; b.Font = Theme.Small; return b;
        }

        private Button Btn(string text, bool primary, int x, int y, int w)
        {
            Button b = new Button(); b.Text = text; b.FlatStyle = FlatStyle.Flat; b.Font = Theme.Body; b.Cursor = Cursors.Hand; b.SetBounds(x, y, w, 36);
            if (primary) { b.BackColor = Theme.Accent; b.ForeColor = Theme.AccentText; b.FlatAppearance.BorderSize = 0; }
            else { b.BackColor = Theme.Surface; b.ForeColor = Theme.Text; b.FlatAppearance.BorderColor = Theme.Border; }
            b.Anchor = y > 100 ? AnchorStyles.Bottom | AnchorStyles.Right : AnchorStyles.Top | AnchorStyles.Left;
            Controls.Add(b);
            return b;
        }

        private Label showLabel;

        private void LayoutSearchRow()
        {
            int right = ClientSize.Width - 18, y = 102;
            show.Width = Math.Max(150, TextRenderer.MeasureText("Files & folders", show.Font, Size.Empty, TextFormatFlags.NoPrefix).Width + 52);   // text + arrow, never cut
            show.Location = new Point(right - show.Width, y);
            showLabel.Location = new Point(show.Left - showLabel.Width - 6, y + 4);
            Size cb = subfolders.PreferredSize;
            subfolders.Location = new Point(showLabel.Left - cb.Width - 20, y + 3);
            search.Width = Math.Max(160, subfolders.Left - 14 - search.Left);
            search.Height = show.Height;
        }

        /// <summary>
        /// Name and In folder grow to fit what is shown. If everything fits, the last column takes the spare room (no
        /// blank header strip); if not, the list scrolls left/right. You can also drag any column edge.
        /// </summary>
        private void FitColumns()
        {
            if (list.Columns.Count == 0) return;
            foreach (ColumnHeader h in list.Columns)
            {
                string k = (string)h.Tag;
                if (k == "name" && h.Width < nameWidth) h.Width = Math.Min(nameWidth, 900);
                if (k == "folder" && h.Width < folderWidth) h.Width = Math.Min(folderWidth, 600);
            }
            int used = 0;
            for (int i = 0; i < list.Columns.Count - 1; i++) used += list.Columns[i].Width;
            ColumnHeader last = list.Columns[list.Columns.Count - 1];
            Col def = Array.Find(AllCols, c => c.Key == (string)last.Tag);
            int natural = (string)last.Tag == "name" ? Math.Max(def.Width, nameWidth) : (string)last.Tag == "folder" ? Math.Max(def.Width, folderWidth) : def.Width;
            int want = Math.Max(natural, list.ClientSize.Width - used);
            if (last.Width != want) last.Width = want;
        }

        /// <summary>Widens Name / In folder to fit new rows (measured once per row).</summary>
        private void Measure(List<Entry> batch)
        {
            foreach (Entry e in batch)
            {
                int n = TextRenderer.MeasureText(Path.GetFileName(e.Path), list.Font).Width + 46;    // + icon and padding
                if (n > nameWidth) nameWidth = n;
                int f = TextRenderer.MeasureText(Relative(Path.GetDirectoryName(e.Path)), list.Font).Width + 24;
                if (f > folderWidth) folderWidth = f;
            }
        }

        // ---------------- where am I ----------------
        private string Relative(string path)
        {
            string p = path.TrimEnd('\\');
            if (p.Equals(root, StringComparison.OrdinalIgnoreCase)) return rootName;
            return rootName + "\\" + p.Substring(root.Length + 1);
        }

        private bool IsOurs(string path)
        {
            string p = Path.GetFullPath(path).TrimEnd('\\');
            return p.Equals(root, StringComparison.OrdinalIgnoreCase) || p.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>SecureFolder's own hidden areas at the top of the folder are never shown.</summary>
        private bool Hidden(string path)
        {
            string parent = Path.GetDirectoryName(path);
            if (parent == null || !parent.TrimEnd('\\').Equals(root, StringComparison.OrdinalIgnoreCase)) return false;
            string n = Path.GetFileName(path);
            return n.Equals(Vault.VaultName, StringComparison.OrdinalIgnoreCase) || n.Equals(PasteGuard.PendingName, StringComparison.OrdinalIgnoreCase)
                || n.Equals(LibraryStore.DirName, StringComparison.OrdinalIgnoreCase);
        }

        private void Navigate(string folder)
        {
            if (!IsOurs(folder) || !Directory.Exists(folder)) return;
            current = folder.TrimEnd('\\');
            pathLabel.Text = Relative(current);
            up.Enabled = !current.Equals(root, StringComparison.OrdinalIgnoreCase);
            if (search.Text.Length > 0) { quiet = true; search.Text = ""; quiet = false; typing.Stop(); }
            Run();
        }

        private void GoUp()
        {
            if (current.Equals(root, StringComparison.OrdinalIgnoreCase)) return;
            string from = current;
            selectAfter = from;                                  // re-selected once the parent's list has loaded
            Navigate(Path.GetDirectoryName(current));
        }

        // ---------------- list / search ----------------
        private string lastQuery;
        private string Query() { return search.Text.Trim() + "|" + subfolders.Checked + "|" + show.SelectedIndex + "|" + current; }

        /// <summary>Lists the current folder (empty search) or searches (on a worker thread; results appear as they are found).</summary>
        private void Run()
        {
            string q = search.Text.Trim();
            lastQuery = Query();
            int id = ++searchId;
            int kind = show.SelectedIndex;        // 0 both, 1 files, 2 folders
            bool deep = q.Length > 0 && subfolders.Checked;
            Func<string, bool> match = q.Length > 0 ? Matcher(q) : (Func<string, bool>)(n => true);
            string start = current;
            list.BeginUpdate(); list.Items.Clear(); list.EndUpdate();
            shownEntries.Clear();
            nameWidth = folderWidth = 0;
            BuildColumns();                                 // back to normal widths for the new list
            list.ListViewItemSorter = null; sortKey = null;
            searching = true;
            status.Text = q.Length > 0 ? "Searching..." : "";
            UpdateButtons();

            Thread t = new Thread(() =>
            {
                List<Entry> batch = new List<Entry>();
                int found = 0, folders = 0;
                Stopwatch flush = Stopwatch.StartNew();
                Queue<string> dirs = new Queue<string>();
                dirs.Enqueue(start);
                bool capped = false;
                while (dirs.Count > 0 && id == searchId && !capped)
                {
                    string d = dirs.Dequeue();
                    folders++;
                    IEnumerable<string> items;
                    try { items = Directory.EnumerateFileSystemEntries(d); } catch { continue; }   // no access: skip, keep going
                    try
                    {
                        foreach (string p in items)
                        {
                            if (id != searchId) break;
                            if (Hidden(p)) continue;
                            FileAttributes a;
                            try { a = File.GetAttributes(p); } catch { continue; }
                            bool isDir = (a & FileAttributes.Directory) != 0;
                            if (isDir && deep && (a & FileAttributes.ReparsePoint) == 0) dirs.Enqueue(p);   // links are not followed
                            if ((kind == 1 && isDir) || (kind == 2 && !isDir)) continue;
                            if (!match(Path.GetFileName(p))) continue;
                            Entry e = new Entry(); e.Path = p; e.IsDir = isDir;
                            try
                            {
                                if (isDir) { e.Modified = Directory.GetLastWriteTime(p); e.Created = Directory.GetCreationTime(p); }
                                else { FileInfo fi = new FileInfo(p); e.Size = fi.Length; e.Modified = fi.LastWriteTime; e.Created = fi.CreationTime; }
                            }
                            catch (System.Exception dx) { Diag.Note("Browse.List", dx); }
                            batch.Add(e);
                            if (++found >= MaxResults) { capped = true; break; }
                            if (batch.Count >= 300 || flush.ElapsedMilliseconds > 250) { Deliver(id, batch, false, found, folders, false, q); batch = new List<Entry>(); flush.Restart(); }
                        }
                    }
                    catch (System.Exception dx) { Diag.Note("Browse.List", dx); }
                }
                Deliver(id, batch, true, found, folders, capped, q);
            });
            t.IsBackground = true;
            t.Priority = ThreadPriority.BelowNormal;
            t.Start();
        }

        private void Deliver(int id, List<Entry> batch, bool done, int found, int folders, bool capped, string q)
        {
            try
            {
                BeginInvoke((Action)(() =>
                {
                    if (id != searchId || IsDisposed) return;
                    bool listing = q.Length == 0;
                    list.BeginUpdate();
                    foreach (Entry e in batch) { shownEntries.Add(e); list.Items.Add(Item(e)); }
                    list.EndUpdate();
                    Measure(batch);
                    FitColumns();
                    if (done) searching = false;
                    if (listing && done) SortBy("name");           // folders first, then by name - like Explorer
                    if (done && selectAfter != null)
                    {
                        foreach (ListViewItem it in list.Items)
                            if (it.Tag is Entry && ((Entry)it.Tag).Path.Equals(selectAfter, StringComparison.OrdinalIgnoreCase)) { it.Selected = true; it.Focused = true; it.EnsureVisible(); list.Focus(); break; }
                        selectAfter = null;
                    }
                    if (done)
                    {
                        searching = false;
                        status.Text = listing
                            ? (list.Items.Count == 0 ? "This folder is empty." : list.Items.Count + (list.Items.Count == 1 ? " item" : " items"))
                            : (found == 0 ? "Nothing found for \"" + q + "\"" : found + (found == 1 ? " match" : " matches") + (capped ? " (showing the first " + MaxResults + " - type more to narrow it down)" : "")
                                + " in " + folders + (folders == 1 ? " folder" : " folders") + ".   Enter or double-click opens;  \"Show in File Explorer\" goes to it.");
                    }
                    else status.Text = "Searching...  " + found + " found so far";
                    UpdateButtons();
                }));
            }
            catch (System.Exception dx) { Diag.Note("Browse.List", dx); }   // window closed meanwhile
        }

        /// <summary>One row, with a cell for each column that is switched on (in column order).</summary>
        private ListViewItem Item(Entry e)
        {
            List<string> cells = new List<string>();
            foreach (ColumnHeader h in list.Columns)
            {
                switch ((string)h.Tag)
                {
                    case "name": cells.Add(Path.GetFileName(e.Path)); break;
                    case "folder": cells.Add(Relative(Path.GetDirectoryName(e.Path))); break;
                    case "size": cells.Add(e.IsDir ? "" : SizeText(e.Size)); break;
                    case "modified": cells.Add(When(e.Modified)); break;
                    case "created": cells.Add(When(e.Created)); break;
                    case "type": cells.Add(TypeText(e)); break;
                }
            }
            ListViewItem it = new ListViewItem(cells.ToArray());
            it.Tag = e;
            return it;
        }

        private static string When(DateTime t) { return t == DateTime.MinValue ? "" : t.ToString("dd MMM yyyy, h:mm tt"); }

        private static string TypeText(Entry e)
        {
            if (e.IsDir) return "Folder";
            string x = Path.GetExtension(e.Path).TrimStart('.');
            return x.Length == 0 ? "File" : x.ToUpperInvariant() + " file";
        }

        private static string SizeText(long b)
        {
            if (b < 1024) return b + " B";
            if (b < 1024 * 1024) return (b / 1024.0).ToString("0.#") + " KB";
            if (b < 1024L * 1024 * 1024) return (b / (1024.0 * 1024)).ToString("0.#") + " MB";
            return (b / (1024.0 * 1024 * 1024)).ToString("0.##") + " GB";
        }

        /// <summary>Words must all appear in the name; * and ? are wildcards; ext:pdf (or ext:jpg,png) limits the type.</summary>
        private static Func<string, bool> Matcher(string query)
        {
            List<string> words = new List<string>();
            List<Regex> patterns = new List<Regex>();
            HashSet<string> exts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in query.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string w = raw.Trim('"');
                if (w.Length == 0) continue;
                if (w.StartsWith("ext:", StringComparison.OrdinalIgnoreCase) || w.StartsWith("type:", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (string x in w.Substring(w.IndexOf(':') + 1).Split(',')) if (x.Trim('.', ' ').Length > 0) exts.Add("." + x.Trim('.', ' '));
                    continue;
                }
                if (w.IndexOfAny(new char[] { '*', '?' }) >= 0)
                    patterns.Add(new Regex("^" + Regex.Escape(w).Replace(@"\*", ".*").Replace(@"\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
                else words.Add(w);
            }
            return name =>
            {
                if (exts.Count > 0 && !exts.Contains(Path.GetExtension(name))) return false;
                foreach (string w in words) if (name.IndexOf(w, StringComparison.OrdinalIgnoreCase) < 0) return false;
                foreach (Regex r in patterns) if (!r.IsMatch(name)) return false;
                return true;
            };
        }

        // ---------------- sorting ----------------
        private string sortKey;
        private bool sortDesc;

        private sealed class Sorter : System.Collections.IComparer
        {
            private readonly string key; private readonly bool desc;
            public Sorter(string k, bool d) { key = k; desc = d; }
            public int Compare(object x, object y)
            {
                Entry a = ((ListViewItem)x).Tag as Entry, b = ((ListViewItem)y).Tag as Entry;
                if (a == null || b == null) return 0;
                if (a.IsDir != b.IsDir) return a.IsDir ? -1 : 1;           // folders always first
                int r;
                switch (key)
                {
                    case "folder": r = string.Compare(Path.GetDirectoryName(a.Path), Path.GetDirectoryName(b.Path), StringComparison.OrdinalIgnoreCase); break;
                    case "size": r = a.Size.CompareTo(b.Size); break;
                    case "modified": r = a.Modified.CompareTo(b.Modified); break;
                    case "created": r = a.Created.CompareTo(b.Created); break;
                    case "type": r = string.Compare(Path.GetExtension(a.Path), Path.GetExtension(b.Path), StringComparison.OrdinalIgnoreCase); break;
                    default: r = 0; break;
                }
                if (r == 0) r = string.Compare(Path.GetFileName(a.Path), Path.GetFileName(b.Path), StringComparison.OrdinalIgnoreCase);
                return desc ? -r : r;
            }
        }

        /// <summary>Click a column heading: sort by it; click again: reverse.</summary>
        private void SortBy(string key)
        {
            if (searching) return;
            sortDesc = key == sortKey ? !sortDesc : false;
            sortKey = key;
            list.ListViewItemSorter = new Sorter(key, sortDesc);
            list.Sort();
        }

        private void Resort()
        {
            if (sortKey == null) return;
            list.ListViewItemSorter = new Sorter(sortKey, sortDesc);
            list.Sort();
        }
    }
}
