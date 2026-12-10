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
            // 6.1 (Phase F): the newer file format - opt-in, per folder, only with encryption on
            bool fmtNow = false;
            try { string[] g = Helper.Call("GETFMT", f.FolderPath); fmtNow = g.Length > 0 && g[0] == "1"; } catch (System.Exception dx) { Diag.Note("Settings.Format", dx); }
            CheckBox fmt2 = Check("Use the newer file format for the encrypted files", fmtNow);
            AddText("Optional. Each file is cut into small pieces and every piece is checked on its own; each new file is read back and checked before it replaces the original. It applies the next time this folder is locked. Files already locked stay readable, and you can switch it off again. Older versions of Velora cannot read the newer format.", true);
            fmt2.Enabled = f.Encrypted;
            enc.CheckedChanged += (s, e) => fmt2.Enabled = enc.Checked && f.Encrypted;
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
                // 6.0 (WP-07): turning protection DOWN asks for the Open password once more (Settings > More protection)
                int nv = Choices.Value(idle);
                bool weaker = (f.Hardened && !hard.Checked) || (f.Encrypted && !enc.Checked) || (!f.HideLocked ? false : !hide.Checked)
                    || (nv == 0 && f.IdleMinutes != 0) || (nv > 0 && f.IdleMinutes > 0 && nv > f.IdleMinutes);
                if (weaker && ProtectOptions.On("reask") && PasswordForm.AskOpen(this, f, "\"" + f.Name + "\"", "You are turning protection down. Type the Open password once more to confirm.") == null) return;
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
                if (r == null && f.Encrypted && enc.Checked && fmt2.Checked != fmtNow)
                {
                    try { FolderInfo.CallPumped("SETFMT", f.FolderPath, openPw, fmt2.Checked ? "1" : "0"); }
                    catch (Exception ex) { r = ex.Message; }
                }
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

}
