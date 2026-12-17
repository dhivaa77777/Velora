// Velora - Settings.Global.cs (split from Settings.cs in 6.1, WP-57: the code is unchanged)
// The backup-kit window and the global (all folders) settings window.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace SecureFolder
{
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
        public GlobalForm(IFolderHost host, string authPath, string openPw) : base("Velora - Panic key & auto-lock")      // authPath = "*": openPw is the master password or any folder's Open password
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
                string r = Helper.Try("SETGLOBAL", authPath, openPw, Choices.Value(idle).ToString(), spec(), pcl.Checked ? "1" : "0");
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
