// SecureFolder - Browse.cs
// "Browse & search" (dashboard): a small file browser for ONE protected folder, opened after its Open password.
//   * shows the folders and files of the current folder; double-click / Enter opens a folder or a file
//   * search box: searches names in the current folder and (by default) every subfolder, as you type
//       - several words: every word must be in the name          report 2026
//       - wildcards:     * and ?                                  *.pdf   inv??.xlsx
//       - by type:       ext:pdf  (or ext:jpg,png)                ext:pdf tax
//       - "Show" picks files, folders or both
//   * Enter / double-click on a result opens it; "Show in File Explorer" opens its folder with it selected
// While this window is open the folder counts as in use (like an Explorer tab); closing it locks the folder as usual.
// It has no copy, cut, drag or delete: taking things out still goes through File Explorer and the Copy-out password.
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
    internal sealed partial class BrowseForm : DialogBase
    {
        private const int W = 900, H = 600;
        private const int MaxResults = 5000;

        private readonly string root, rootName;
        private string current;
        private readonly Label pathLabel, status;
        private readonly TextBox search;
        private readonly CheckBox subfolders;
        private readonly ComboBox show;
        private readonly ListView list;
        private readonly Button up, bOpen, bExplorer;
        private readonly System.Windows.Forms.Timer typing;
        private int searchId;                 // a newer search makes older ones stop
        private bool quiet;                   // changing the search box ourselves (no new search)
        private string selectAfter;           // item to select when the list has loaded (after "Up")
        private bool searching;

        private sealed class Entry { public string Path; public bool IsDir; public long Size; public DateTime Modified, Created; }

        // ---- columns: Name is always shown; the others can be switched on/off (remembered for next time) ----
        private sealed class Col { public string Key, Title; public int Width; public bool Right; public Col(string k, string t, int w, bool r) { Key = k; Title = t; Width = w; Right = r; } }
        private static readonly Col[] AllCols = {
            new Col("name", "Name", 300, false), new Col("folder", "In folder", 220, false), new Col("size", "Size", 90, true),
            new Col("modified", "Modified", 190, false), new Col("created", "Created on", 190, false), new Col("type", "Type", 120, false) };
        private readonly List<string> visible = new List<string> { "name", "folder", "size", "modified" };
        private readonly List<Entry> shownEntries = new List<Entry>();
        private int nameWidth, folderWidth;       // grow to fit the longest name / folder shown (then the list scrolls sideways)
        private static string ColumnsFile { get { return Path.Combine(Program.UserDir, "browse-columns.txt"); } }

        public BrowseForm(string rootPath, string name) : base("Velora - " + name)
        {
            root = rootPath.TrimEnd('\\');
            rootName = name;
            current = root;
            Controls.Clear();
            AutoSize = false;
            TopMost = false;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true; MinimizeBox = true;
            ClientSize = new Size(W, H);
            MinimumSize = new Size(640, 420);

            Label logo = new Label(); logo.Text = Glyph.Unlock; logo.Font = new Font(Theme.Icon.FontFamily, 18f); logo.ForeColor = Theme.Accent; logo.AutoSize = true; logo.Location = new Point(18, 16);
            Label title = new Label(); title.Text = "Browse && search  -  " + name; title.Font = new Font("Segoe UI Semibold", 14f); title.AutoSize = true; title.Location = new Point(54, 14);
            title.UseMnemonic = true;
            Controls.Add(logo); Controls.Add(title);

            // location row
            up = Small("↑  Up", 18, 60, 74); up.Click += (s, e) => GoUp();
            pathLabel = new Label(); pathLabel.AutoSize = false; pathLabel.SetBounds(100, 60, W - 260, 30); pathLabel.TextAlign = ContentAlignment.MiddleLeft;
            pathLabel.ForeColor = Theme.SubText; pathLabel.AutoEllipsis = true; pathLabel.UseMnemonic = false; pathLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(pathLabel);
            // Columns: which details to show (Modified, Created on, both...). Also on right-click in the list.
            columnsMenu = new ContextMenuStrip();
            columnsMenu.Opening += (s, e) => FillColumnsMenu();
            Button cols = Small("Columns  ▾", W - 150, 60, 132);
            cols.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            cols.Click += (s, e) => columnsMenu.Show(cols, new Point(0, cols.Height));

            // search row
            search = new TextBox(); search.SetBounds(18, 102, W - 380, 30); search.Font = Theme.Body;
            search.BackColor = Theme.Surface; search.ForeColor = Theme.Text; search.BorderStyle = BorderStyle.FixedSingle;
            
            Cue.Set(search, "Search names...   (e.g.  report 2026,  *.pdf,  ext:jpg)");
            Controls.Add(search);
            subfolders = new CheckBox(); subfolders.Text = "Include subfolders"; subfolders.Checked = true; subfolders.AutoSize = true;
            subfolders.Location = new Point(W - 350, 105); subfolders.ForeColor = Theme.Text;
            Controls.Add(subfolders);
            Label sl = new Label(); sl.Text = "Show"; sl.AutoSize = true; sl.ForeColor = Theme.SubText; sl.Location = new Point(W - 190, 106);
            Controls.Add(sl);
            show = new ComboBox(); show.DropDownStyle = ComboBoxStyle.DropDownList; show.SetBounds(W - 142, 102, 124, 30);
            show.Items.AddRange(new object[] { "Files & folders", "Files only", "Folders only" }); show.SelectedIndex = 0;
            Theme.StyleCombo(show);
            Controls.Add(show);

            // list
            list = new ListView();
            list.View = View.Details; list.FullRowSelect = true; list.MultiSelect = false; list.HideSelection = false;
            list.HeaderStyle = ColumnHeaderStyle.Clickable;
            list.SetBounds(18, 144, W - 36, H - 214);
            list.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            list.BackColor = Theme.Surface; list.ForeColor = Theme.Text; list.Font = Theme.Small; list.BorderStyle = BorderStyle.FixedSingle;
            LoadColumns();
            BuildColumns();
            Theme.StyleList(list, it => it.Tag is Entry ? (((Entry)it.Tag).IsDir ? "" : "") : null, 1, 2, 3, 4, 5);
            list.ColumnClick += (s, e) => SortBy((string)list.Columns[e.Column].Tag);
            list.Scrollable = true;                        // up/down AND left/right scrollbars when the columns do not fit
            list.DoubleClick += (s, e) => OpenSelected();
            list.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { OpenSelected(); e.Handled = true; }
                else if (e.KeyCode == Keys.Back) { GoUp(); e.Handled = true; }
            };
            list.SelectedIndexChanged += (s, e) => UpdateButtons();
            list.ClientSizeChanged += (s, e) => FitColumns();
            list.ContextMenuStrip = columnsMenu;
            Controls.Add(list);

            // bottom
            status = new Label(); status.AutoSize = false; status.SetBounds(18, H - 56, W - 470, 40); status.ForeColor = Theme.SubText; status.Font = Theme.Small;
            status.TextAlign = ContentAlignment.MiddleLeft; status.UseMnemonic = false; status.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(status);
            bOpen = Btn("Open", true, W - 440, H - 54, 110); bOpen.Click += (s, e) => OpenSelected();
            bExplorer = Btn("Show in File Explorer", false, W - 320, H - 54, 190); bExplorer.Click += (s, e) => ShowInExplorer();
            Button close = Btn("Close", false, W - 120, H - 54, 102); close.Click += (s, e) => Close();
            CancelButton = close;

            // The search row is laid out from the controls' real sizes, so it fits at any display scaling (125%, 150%...).
            Resize += (s, e) => LayoutSearchRow();
            Shown += (s, e) => LayoutSearchRow();
            sl.Tag = "show-label"; showLabel = sl;

            typing = new System.Windows.Forms.Timer(); typing.Interval = 350;
            typing.Tick += (s, e) => { typing.Stop(); Run(); };
            search.TextChanged += (s, e) => { if (quiet) return; typing.Stop(); typing.Start(); };
            search.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = e.SuppressKeyPress = true;
                    typing.Stop();
                    if (!searching && list.Items.Count > 0 && list.Items[0].Tag is Entry && search.Text.Trim().Length > 0 && lastQuery == Query()) FocusFirst();
                    else { Run(); FocusFirst(); }
                }
                else if (e.KeyCode == Keys.Down) { e.Handled = true; FocusFirst(); }
                else if (e.KeyCode == Keys.Escape && search.Text.Length > 0) { e.Handled = e.SuppressKeyPress = true; search.Text = ""; }
            };
            subfolders.CheckedChanged += (s, e) => { if (search.Text.Trim().Length > 0) Run(); };
            show.SelectedIndexChanged += (s, e) => Run();
            KeyDown += (s, e) => { if (e.Control && e.KeyCode == Keys.F) { search.Focus(); search.SelectAll(); e.Handled = true; } };
            FormClosed += (s, e) => { searchId++; typing.Dispose(); };

            // Start roomy (up to 1180 x 720, never more than 85% of the screen); every edge and corner can be dragged.
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Max(W, Math.Min(1180, wa.Width * 85 / 100)), Math.Max(H, Math.Min(720, wa.Height * 85 / 100)));
            SizeGripStyle = SizeGripStyle.Show;

            Navigate(root);
        }

        private readonly ContextMenuStrip columnsMenu;

        private void FillColumnsMenu()
        {
            columnsMenu.Items.Clear();
            columnsMenu.Items.Add(new ToolStripMenuItem("Name (always shown)") { Checked = true, Enabled = false });
            foreach (Col c in AllCols)
            {
                if (c.Key == "name") continue;
                string key = c.Key;
                ToolStripMenuItem mi = new ToolStripMenuItem(c.Title) { Checked = visible.Contains(key), CheckOnClick = false };
                mi.Click += (s, e) => { if (visible.Contains(key)) visible.Remove(key); else visible.Add(key); ApplyColumns(); };
                columnsMenu.Items.Add(mi);
            }
            columnsMenu.Items.Add(new ToolStripSeparator());
            columnsMenu.Items.Add("Dates: Modified only", null, (s, e) => { visible.Remove("created"); if (!visible.Contains("modified")) visible.Add("modified"); ApplyColumns(); });
            columnsMenu.Items.Add("Dates: Created on only", null, (s, e) => { visible.Remove("modified"); if (!visible.Contains("created")) visible.Add("created"); ApplyColumns(); });
            columnsMenu.Items.Add("Dates: Modified and Created on", null, (s, e) => { if (!visible.Contains("modified")) visible.Add("modified"); if (!visible.Contains("created")) visible.Add("created"); ApplyColumns(); });
            columnsMenu.Items.Add(new ToolStripSeparator());
            columnsMenu.Items.Add("Reset columns", null, (s, e) => { visible.Clear(); visible.AddRange(new string[] { "name", "folder", "size", "modified" }); ApplyColumns(); });
        }

        private void LoadColumns()
        {
            try
            {
                if (!File.Exists(ColumnsFile)) return;
                List<string> keys = new List<string>();
                foreach (string k in File.ReadAllText(ColumnsFile).Split(','))
                    if (Array.Exists(AllCols, c => c.Key == k.Trim()) && !keys.Contains(k.Trim())) keys.Add(k.Trim());
                if (!keys.Contains("name")) keys.Insert(0, "name");
                visible.Clear(); visible.AddRange(keys);
            }
            catch (System.Exception dx) { Diag.Note("Browse", dx); }
        }

        /// <summary>Columns always appear in the same order (Name, In folder, Size, Modified, Created on, Type).</summary>
        private void BuildColumns()
        {
            list.BeginUpdate();
            list.Columns.Clear();
            foreach (Col c in AllCols)
            {
                if (!visible.Contains(c.Key)) continue;
                int w = c.Key == "name" ? Math.Max(c.Width, nameWidth) : c.Key == "folder" ? Math.Max(c.Width, folderWidth) : c.Width;
                ColumnHeader h = list.Columns.Add(c.Title, w, c.Right ? HorizontalAlignment.Right : HorizontalAlignment.Left);
                h.Tag = c.Key;
            }
            list.EndUpdate();
        }

        private void ApplyColumns()
        {
            try { Directory.CreateDirectory(Path.GetDirectoryName(ColumnsFile)); File.WriteAllText(ColumnsFile, string.Join(",", visible.ToArray())); } catch (System.Exception dx) { Diag.Note("Browse", dx); }
            list.BeginUpdate();
            list.Items.Clear();
            BuildColumns();
            foreach (Entry e in shownEntries) list.Items.Add(Item(e));
            list.EndUpdate();
            Resort();
            FitColumns();
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); search.Focus(); }

    }
}
