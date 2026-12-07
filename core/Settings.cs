// SecureFolder - Settings.cs
// Extra settings windows: per-folder options, activity log, backup kit, panic key + default auto-lock.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace SecureFolder
{
    internal static class Choices
    {
        public static readonly int[] Minutes = { -1, 0, 1, 2, 5, 10, 15, 30, 60, 120 };

        public static string Label(int m, bool allowDefault)
        {
            if (m < 0) return "Same as default";
            if (m == 0) return "Never";
            return m + " minute" + (m == 1 ? "" : "s");
        }

        public static ComboBox Combo(int value, bool allowDefault, int width)
        {
            ComboBox c = new ComboBox();
            c.DropDownStyle = ComboBoxStyle.DropDownList; c.Width = width;
            c.BackColor = Theme.Surface; c.ForeColor = Theme.Text;
            int sel = 0;
            foreach (int m in Minutes)
            {
                if (m < 0 && !allowDefault) continue;
                c.Items.Add(new Item(m, Label(m, allowDefault)));
                if (m == value) sel = c.Items.Count - 1;
            }
            c.SelectedIndex = sel;
            return c;
        }

        public static int Value(ComboBox c) { return ((Item)c.SelectedItem).Minutes; }

        private sealed class Item
        {
            public readonly int Minutes; private readonly string text;
            public Item(int m, string t) { Minutes = m; text = t; }
            public override string ToString() { return text; }
        }
    }

    /// <summary>Per-folder options: hardened lock, encryption mode, hide while locked, auto-lock time.</summary>
    internal sealed class FolderOptionsForm : DialogBase
    {
        public FolderOptionsForm(FolderInfo f, string openPw) : base("Velora - Folder options")
        {
            AddHeader(Glyph.Shield, "Options for \"" + f.Name + "\"");
            CheckBox hard = Check("Hardened lock (recommended)", f.Hardened);
            AddText("While locked, every file inside is also owned by the system and closed to everyone - even someone who finds a hidden file name cannot open it. Locking stays instant; securing runs in the background. Without encryption, a Windows administrator or someone with this PC's disk could still read the files.", true);
            CheckBox enc = Check("Encrypt the files while locked", f.Encrypted);
            AddText("For small folders (up to 2 GB / 20,000 files). Contents are encrypted with AES-256 using a key protected by your Open password - unreadable even to an administrator or on another PC. Opening takes a little longer. Can be switched only while the folder is open.", true);
            TextBox ans = AddField("Your security answer (needed to turn encryption on, so it can still be recovered)", true);
            ans.Enabled = false;
            enc.CheckedChanged += (s, e) => ans.Enabled = enc.Checked && !f.Encrypted && f.RecoveryEnabled;
            if (!f.RecoveryEnabled) AddText("Recovery is off for this folder: if you forget the Open password, encrypted files can never be recovered.", true).ForeColor = Theme.Error;
            CheckBox hide = Check("Hide the folder itself while it is locked", f.HideLocked);
            AddText("It disappears from its parent folder. Open it from the lock icon in the taskbar tray.", true);

            Label il = new Label(); il.Text = "Auto-lock this folder after this much inactivity"; il.AutoSize = true; il.Font = Theme.Small; il.ForeColor = Theme.SubText; il.Margin = new Padding(0, 8, 0, 2);
            Stack.Controls.Add(il);
            ComboBox idle = Choices.Combo(f.IdleMinutes, true, 200);
            Stack.Controls.Add(idle);

            Label err = AddError();
            Button[] b = AddButtons("Save", "Cancel");
            b[0].Click += (s, e) =>
            {
                Cursor = Cursors.WaitCursor;
                string r;
                try
                {
                    r = null;
                    FolderInfo.CallPumped("SETOPTS", f.FolderPath, openPw, hard.Checked ? "1" : "0", enc.Checked ? "1" : "0", hide.Checked ? "1" : "0",
                        Choices.Value(idle).ToString(), ans.Text);
                }
                catch (Exception ex) { r = ex.Message; }
                Cursor = Cursors.Default;
                if (r != null) { err.Text = r; return; }
                MessageBox.Show(this, "Options saved.", "Velora", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            };
            b[1].Click += (s, e) => Close();
            AcceptButton = b[0]; CancelButton = b[1];
        }

        private CheckBox Check(string text, bool value)
        {
            CheckBox c = new CheckBox();
            c.Text = text; c.Checked = value; c.AutoSize = true; c.MaximumSize = new Size(ContentWidth, 0);
            c.ForeColor = Theme.Text; c.Margin = new Padding(0, 8, 0, 0);
            Stack.Controls.Add(c);
            return c;
        }
    }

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
            if (u.Contains("PASTED IN") || u.StartsWith("PASTE REJECTED")) return "Pasted in";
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
                if (q.Length > 3 && q[3].Length > 0) { try { e.Detail = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(q[3])); } catch { } }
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
    /// <summary>Backup kit: export the selected folder's settings, or import a kit (e.g. after reinstalling Windows).</summary>
    internal sealed class KitForm : DialogBase
    {
        public KitForm(IFolderHost host, FolderInfo selected, string openPw) : base("Velora - Backup kit")
        {
            AddHeader(Glyph.Shield, "Backup / recovery kit");
            AddText("A kit holds this folder's protection settings (password checks, recovery, keys - never your files or passwords themselves), locked with a kit password. Keep it somewhere safe, e.g. a USB stick. After reinstalling Windows, importing it restores the protection and the original file names.", true);
            if (selected != null)
            {
                AddText("Export the kit for \"" + selected.Name + "\":", false);
                TextBox k1 = AddField("Kit password (10+ characters, letters and numbers)", true);
                AddStrengthMeter(k1);
                TextBox k2 = AddField("Confirm kit password", true);
                AddShowToggle(k1, k2).Text = "Show";
                Label err = AddError();
                AddLink("Export kit to a file...").LinkClicked += (s, e) =>
                {
                    err.Text = "";
                    if (k1.Text != k2.Text) { err.Text = "The kit passwords do not match."; return; }
                    string[] r;
                    try { Cursor = Cursors.WaitCursor; r = FolderInfo.CallPumped("EXPORTKIT", selected.FolderPath, openPw, k1.Text); }
                    catch (Exception ex) { err.Text = ex.Message; return; }
                    finally { Cursor = Cursors.Default; }
                    using (SaveFileDialog d = new SaveFileDialog())
                    {
                        d.Filter = "Velora backup kit (*.sfkit)|*.sfkit"; d.FileName = selected.Name + ".sfkit";
                        if (d.ShowDialog(this) != DialogResult.OK) return;
                        File.WriteAllText(d.FileName, r[0]);
                        MessageBox.Show(this, "Kit saved. Keep it and its password safe - anyone with both could restore this folder's protection settings.", "Velora", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                };
            }
            AddText("Import a kit (restores protection for a folder from a kit file):", false);
            TextBox ip = AddField("Kit password", true);
            Label ierr = AddError();
            AddLink("Import kit from a file...").LinkClicked += (s, e) =>
            {
                ierr.Text = "";
                using (OpenFileDialog d = new OpenFileDialog())
                {
                    d.Filter = "Velora backup kit (*.sfkit)|*.sfkit";
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    List<string> args = new List<string> { File.ReadAllText(d.FileName).Trim(), ip.Text };
                    if (selected != null) { args.Add(selected.FolderPath); args.Add(openPw); }
                    try
                    {
                        Cursor = Cursors.WaitCursor;
                        string[] added = FolderInfo.CallPumped("IMPORTKIT", args.ToArray());
                        host.Refresh();
                        MessageBox.Show(this, "Protection restored for:\n" + string.Join("\n", added), "Velora", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex) { ierr.Text = ex.Message; }
                    finally { Cursor = Cursors.Default; }
                }
            };
            Button[] b = AddButtons("Close");
            b[0].Click += (s, e) => Close();
            CancelButton = b[0];
        }
    }

    /// <summary>Panic key + default auto-lock time (apply to all folders).</summary>
    internal sealed class GlobalForm : DialogBase
    {
        public GlobalForm(IFolderHost host, FolderInfo auth, string openPw) : base("Velora - Panic key & auto-lock")
        {
            AddHeader(Glyph.Lock, "Panic key & auto-lock");
            AddText("Panic key: locks every protected folder at once, from anywhere. Current: " + PanicKey.Describe(host.Hotkey), true);
            int mods, vk;
            if (!PanicKey.Parse(host.Hotkey, out mods, out vk)) { mods = 9; vk = (int)Keys.L; }
            FlowLayoutPanel row = new FlowLayoutPanel(); row.AutoSize = true; row.Margin = new Padding(0, 4, 0, 4);
            CheckBox win = Mod("Win", (mods & 8) != 0), ctrl = Mod("Ctrl", (mods & 2) != 0), alt = Mod("Alt", (mods & 1) != 0), shift = Mod("Shift", (mods & 4) != 0);
            ComboBox key = new ComboBox(); key.DropDownStyle = ComboBoxStyle.DropDownList; key.Width = 90; key.BackColor = Theme.Surface; key.ForeColor = Theme.Text;
            List<Keys> keys = new List<Keys>();
            for (Keys k = Keys.A; k <= Keys.Z; k++) keys.Add(k);
            for (Keys k = Keys.F1; k <= Keys.F12; k++) keys.Add(k);
            keys.Add(Keys.Pause);
            foreach (Keys k in keys) { key.Items.Add(k); if ((int)k == vk) key.SelectedItem = k; }
            if (key.SelectedIndex < 0) key.SelectedItem = Keys.L;
            row.Controls.Add(win); row.Controls.Add(ctrl); row.Controls.Add(alt); row.Controls.Add(shift); row.Controls.Add(key);
            Stack.Controls.Add(row);
            Label status = AddText("", true);
            Func<string> spec = () => ((win.Checked ? 8 : 0) | (ctrl.Checked ? 2 : 0) | (alt.Checked ? 1 : 0) | (shift.Checked ? 4 : 0)) + ":" + (int)(Keys)key.SelectedItem;
            Action check = () =>
            {
                string sp = spec();
                int m, v; PanicKey.Parse(sp, out m, out v);
                int count = ((m & 8) != 0 ? 1 : 0) + ((m & 2) != 0 ? 1 : 0) + ((m & 1) != 0 ? 1 : 0) + ((m & 4) != 0 ? 1 : 0);
                if (count < 2) { status.Text = "Use at least two of Win / Ctrl / Alt / Shift."; status.ForeColor = Theme.Error; return; }
                bool free = host.HotkeyFree(sp);
                status.Text = PanicKey.Describe(sp) + (free ? " is free on this PC." : " is already used by another program - choose another.");
                status.ForeColor = free ? Color.FromArgb(16, 137, 62) : Theme.Error;
            };
            foreach (CheckBox cb in new CheckBox[] { win, ctrl, alt, shift }) cb.CheckedChanged += (s, e) => check();
            key.SelectedIndexChanged += (s, e) => check();
            check();

            CheckBox pcl = new CheckBox();
            pcl.Text = "Lock Windows (like Win+L) on the 3rd wrong password attempt";
            pcl.Checked = FolderInfo.PcLock; pcl.AutoSize = true; pcl.MaximumSize = new Size(ContentWidth, 0); pcl.ForeColor = Theme.Text; pcl.Margin = new Padding(0, 10, 0, 0);
            Stack.Controls.Add(pcl);
            AddText("Each folder allows 3 wrong attempts (any of its passwords or the security answer). On the 3rd, that folder is locked for 1 hour - no password works until then, even after signing in to Windows again - and then gets 3 fresh attempts. This switch only controls whether Windows itself is locked too.", true);

            Label il = new Label(); il.Text = "Default auto-lock (folders set to \"Same as default\")"; il.AutoSize = true; il.Font = Theme.Small; il.ForeColor = Theme.SubText; il.Margin = new Padding(0, 10, 0, 2);
            Stack.Controls.Add(il);
            ComboBox idle = Choices.Combo(host.IdleMinutes, false, 200);
            Stack.Controls.Add(idle);
            Label err = AddError();
            Button[] b = AddButtons("Save", "Cancel");
            b[0].Click += (s, e) =>
            {
                check();
                if (status.ForeColor == Theme.Error) { err.Text = "Choose a panic key that is free."; return; }
                string r = Helper.Try("SETGLOBAL", auth.FolderPath, openPw, Choices.Value(idle).ToString(), spec(), pcl.Checked ? "1" : "0");
                if (r != null) { err.Text = r; return; }
                host.Refresh();
                MessageBox.Show(this, "Saved. Panic key: " + PanicKey.Describe(spec()), "Velora", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            };
            b[1].Click += (s, e) => Close();
            AcceptButton = b[0]; CancelButton = b[1];
        }

        private static CheckBox Mod(string text, bool on)
        {
            CheckBox c = new CheckBox(); c.Text = text; c.Checked = on; c.AutoSize = true; c.ForeColor = Theme.Text; c.Margin = new Padding(0, 4, 10, 0);
            return c;
        }
    }
}
