// Velora - Settings.Log.cs (split from Settings.cs in 6.1, WP-57: the code is unchanged)
// The Activity log window.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace SecureFolder
{
    /// <summary>
    /// Activity log: a short timeline (newest first) with a filter, a search box and the log's integrity status.
    /// Click a line to see the full explanation below - what happened, why, the files involved, and which Windows
    /// account did it. "Save as text" exports what is shown.
    /// </summary>
    internal sealed class LogForm : DialogBase
    {
        private sealed class Entry { public DateTime When; public string WhenText, Folder, Short, Detail, Kind; }

        private readonly List<Entry> entries = new List<Entry>();
        private readonly ListView lv;
        private readonly TextBox box, search;
        private readonly ComboBox kind;
        private readonly List<Entry> shownEntries = new List<Entry>();

        private static string Classify(string s)
        {
            string u = s.ToUpperInvariant();
            if (u.StartsWith("WRONG") || u.Contains("WINDOWS LOCKED") || u.Contains("TAMPER") || u.Contains("SAFETY") || u.Contains("DAMAGED") || u.Contains("APP STOPPED")) return "Security";
            if (u.Contains("PASTED IN") || u.StartsWith("PASTE REJECTED") || u.EndsWith(" ITEM ADDED") || u.EndsWith(" ITEMS ADDED")) return "Pasted in";
            if (u.EndsWith(" ITEM COPIED") || u.EndsWith(" ITEMS COPIED") || u.EndsWith(" ITEM CUT") || u.EndsWith(" ITEMS CUT")) return "Copied / moved out";
            if (u.Contains("COPIED OUT") || u.Contains("CUT OUT") || u.Contains(" MOVED TO ") || u.Contains(" COPIED TO ") || u.Contains("COPY-OUT REJECTED") || u.Contains("MOVE-OUT REJECTED") || u.Contains("CUT REJECTED")) return "Copied / moved out";
            if (u.StartsWith("OPENED") || u.StartsWith("AUTO-LOCKED") || u.StartsWith("PANIC") || u.StartsWith("LOCKED ALL")) return "Openings & locks";
            return "Settings";
        }

        public LogForm(string[] fromHelper) : base("Velora - Activity log")
        {
            ContentWidth = 660;
            AddHeader(Glyph.Settings, "Activity log");

            // integrity + range
            string status = fromHelper.Length > 0 ? fromHelper[0] : "";
            string[] st = status.Split('|');
            Label integ = AddText("", false);
            if (st[0] == "OK")
            {
                integ.Text = "Log integrity: VERIFIED - no entry has been changed or removed.";
                integ.ForeColor = Color.FromArgb(16, 137, 62);
            }
            else if (st[0] == "BROKEN")
            {
                integ.Text = "Log integrity: BROKEN - " + (st.Length > 1 ? st[1] : "entries were changed or removed") + ". Someone may have tried to hide what happened.";
                integ.ForeColor = Theme.Error;
            }
            for (int i = fromHelper.Length - 1; i >= 1; i--)
            {
                string[] q = fromHelper[i].Split('\t');
                if (q.Length < 3) continue;
                Entry e = new Entry();
                DateTime t;
                if (DateTime.TryParse(q[0], out t)) { e.When = t; e.WhenText = t.ToString("dd MMM yyyy, h:mm:ss tt"); } else e.WhenText = q[0];
                e.Folder = q[1] == "-" ? "(all)" : q[1];
                e.Short = q[2];
                e.Detail = "";
                if (q.Length > 3 && q[3].Length > 0) { try { e.Detail = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(q[3])); } catch (System.Exception dx) { Diag.Note("Settings", dx); } }
                if (e.Detail.Length == 0) e.Detail = q[2];
                e.Kind = Classify(q[2]);
                entries.Add(e);
            }
            string since = entries.Count > 0 ? entries[entries.Count - 1].When.ToString("dd MMM yyyy") : "-";
            AddText(entries.Count + " entries since " + since + ". Entries are kept for one year and cannot be deleted.", true);

            // filter + search
            FlowLayoutPanel row = new FlowLayoutPanel(); row.AutoSize = true; row.Margin = new Padding(0, 4, 0, 4);
            Label kl = new Label(); kl.Text = "Show"; kl.AutoSize = true; kl.ForeColor = Theme.SubText; kl.Margin = new Padding(0, 6, 6, 0);
            kind = new ComboBox(); kind.DropDownStyle = ComboBoxStyle.DropDownList; kind.Width = 170; kind.BackColor = Theme.Surface; kind.ForeColor = Theme.Text;
            kind.Items.AddRange(new object[] { "Everything", "Openings & locks", "Pasted in", "Copied / moved out", "Security", "Settings" });
            kind.SelectedIndex = 0;
            Label sl = new Label(); sl.Text = "Search"; sl.AutoSize = true; sl.ForeColor = Theme.SubText; sl.Margin = new Padding(14, 6, 6, 0);
            search = new TextBox(); search.Width = 230; search.BackColor = Theme.Surface; search.ForeColor = Theme.Text; search.BorderStyle = BorderStyle.FixedSingle;
            Cue.Set(search, "file name, folder, word...");
            row.Controls.Add(kl); row.Controls.Add(kind); row.Controls.Add(sl); row.Controls.Add(search);
            Stack.Controls.Add(row);

            // Drawn by us too: no bright selection block in the box itself.
            kind.FlatStyle = FlatStyle.Flat;
            kind.DrawMode = DrawMode.OwnerDrawFixed;
            kind.DrawItem += (s, e) =>
            {
                if (e.Index < 0) return;
                bool inBox = (e.State & DrawItemState.ComboBoxEdit) != 0;
                bool hot = !inBox && (e.State & DrawItemState.Selected) != 0;
                Color back = hot ? Theme.Blend(Theme.Surface, Theme.Accent, Theme.Dark ? 0.35 : 0.2) : Theme.Surface;
                using (SolidBrush kb = new SolidBrush(back)) e.Graphics.FillRectangle(kb, e.Bounds);
                TextRenderer.DrawText(e.Graphics, (string)kind.Items[e.Index], kind.Font, new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 4, e.Bounds.Height), Theme.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            };
            Theme.DarkScrollbars(kind);

            lv = new ListView();
            lv.View = View.Details; lv.FullRowSelect = true; lv.MultiSelect = false; lv.HideSelection = false;
            lv.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            lv.Width = ContentWidth; lv.Height = 230;
            lv.BackColor = Theme.Surface; lv.ForeColor = Theme.Text; lv.Font = Theme.Small;
            lv.BorderStyle = BorderStyle.FixedSingle;
            lv.Columns.Add("When", 205); lv.Columns.Add("Folder", 110); lv.Columns.Add("What happened", 315);
            Theme.StyleList(lv, null, 1);      // dark header, soft accent selection (no white "highlighter" bar)
            lv.ClientSizeChanged += (s, e) => FitColumns();
            Theme.DarkScrollbars(lv);
            Stack.Controls.Add(lv);

            Label dl = new Label(); dl.Text = "Details"; dl.AutoSize = true; dl.Font = new Font("Segoe UI Semibold", 9.5f); dl.ForeColor = Theme.Text; dl.Margin = new Padding(0, 8, 0, 2);
            Stack.Controls.Add(dl);
            box = new TextBox();
            box.Multiline = true; box.ReadOnly = true; box.ScrollBars = ScrollBars.Vertical; box.WordWrap = true;
            box.Width = ContentWidth; box.Height = 200;
            box.BackColor = Theme.Surface; box.ForeColor = Theme.Text; box.BorderStyle = BorderStyle.FixedSingle;
            box.Font = new Font("Consolas", 9.5f);
            Theme.DarkScrollbars(box);
            Stack.Controls.Add(box);

            lv.SelectedIndexChanged += (s, e) =>
            {
                if (lv.SelectedItems.Count == 0 || !(lv.SelectedItems[0].Tag is int)) return;
                Entry x = shownEntries[(int)lv.SelectedItems[0].Tag];
                box.Text = (x.WhenText + "  -  " + x.Folder + "\n" + x.Short + "\n\n" + x.Detail).Replace("\r\n", "\n").Replace("\n", "\r\n");
                box.SelectionStart = 0; box.ScrollToCaret();
            };
            kind.SelectedIndexChanged += (s, e) => Fill();
            search.TextChanged += (s, e) => Fill();
            Fill();

            Button[] b = AddButtons("Close", "Save as text...");
            b[0].Click += (s, e) => Close();
            b[1].Click += (s, e) => SaveText();
            CancelButton = b[0];
        }

        private void Fill()
        {
            lv.BeginUpdate();
            lv.Items.Clear(); shownEntries.Clear();
            string k = (string)kind.SelectedItem, q = search.Text.Trim();
            foreach (Entry e in entries)
            {
                if (k != "Everything" && e.Kind != k) continue;
                if (q.Length > 0 && e.Short.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && e.Detail.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0
                    && e.Folder.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                ListViewItem it = new ListViewItem(new string[] { e.WhenText, e.Folder, e.Short });
                if (e.Kind == "Security" || e.Short.IndexOf("rejected", StringComparison.OrdinalIgnoreCase) >= 0) it.ForeColor = Theme.Error;
                it.Tag = shownEntries.Count;
                shownEntries.Add(e);
                lv.Items.Add(it);
            }
            if (lv.Items.Count == 0) lv.Items.Add(new ListViewItem(new string[] { "", "", entries.Count == 0 ? "(nothing recorded yet)" : "(nothing matches)" }));
            lv.EndUpdate();
            FitColumns();
            box.Text = shownEntries.Count > 0 ? "Click a line above to see what happened, why, and the files involved." : "";
            if (lv.Items.Count > 0 && lv.Items[0].Tag is int) lv.Items[0].Selected = true;
        }

        /// <summary>The last column fills the row, so there is no blank (white) header strip at the right.</summary>
        private void FitColumns()
        {
            if (lv == null || lv.Columns.Count < 3) return;
            int w = lv.ClientSize.Width - lv.Columns[0].Width - lv.Columns[1].Width;
            if (w > 80 && lv.Columns[2].Width != w) lv.Columns[2].Width = w;
        }

        private void SaveText()
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Filter = "Text file (*.txt)|*.txt"; d.FileName = "Velora activity " + DateTime.Now.ToString("yyyy-MM-dd") + ".txt";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                sb.Append("Velora activity log - saved ").Append(DateTime.Now.ToString("g")).Append("\r\n");
                sb.Append("Showing: ").Append((string)kind.SelectedItem).Append(search.Text.Trim().Length > 0 ? ", matching \"" + search.Text.Trim() + "\"" : "").Append("\r\n\r\n");
                foreach (Entry e in shownEntries)
                    sb.Append("==== ").Append(e.WhenText).Append("  |  ").Append(e.Folder).Append("  |  ").Append(e.Short).Append("\r\n")
                      .Append(e.Detail.Replace("\r\n", "\n").Replace("\n", "\r\n")).Append("\r\n\r\n");
                File.WriteAllText(d.FileName, sb.ToString());
                MessageBox.Show(this, shownEntries.Count + " entries saved.", "Velora", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }
}
