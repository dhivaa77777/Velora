// Velora - Forms.Velora.cs: the native windows for the password and recovery.
// Replaces SecureFolder's RecoveryForm / ChangePasswordForm / ChangeRecoveryForm. They still check nothing themselves:
// every check goes to the SYSTEM helper.
//   * 4.2: ONE password per folder (no approval PIN, no Copy-out / Paste-in password - OneLock.cs);
//   * recovery by a recovery code made by the helper and shown once (security questions are retired; a folder that
//     still has one keeps it working until a code is made).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace SecureFolder
{
    /// <summary>"Forgot password": the recovery code (or the old security answer) -> set a new Open password or PIN.</summary>
    internal sealed class RecoveryForm : DialogBase
    {
        private readonly FolderInfo f;
        private readonly TextBox answer, newPw, confirm;
        private readonly ComboBox which;
        private readonly Label err, hint;
        private readonly Button primary;
        private string verifiedAnswer;

        public static void Run(IWin32Window owner, FolderInfo f, PwKind preselect)
        {
            using (RecoveryForm r = new RecoveryForm(f, preselect)) { if (owner == null) r.ShowDialog(); else r.ShowDialog(owner); }
        }

        public RecoveryForm(FolderInfo folder, PwKind preselect) : base("Velora - Forgot password")
        {
            f = folder;
            AddHeader(Glyph.Help, "Forgot password");
            if (f.RecoveryCode)
            {
                AddText("Folder: " + f.Name + ". Enter the recovery code you saved when you set up recovery (dashes and capitals do not matter).", true);
                answer = AddField("Recovery code", false);
                answer.Font = new Font("Consolas", 12f);
                Cue.Set(answer, "XXXXX-XXXXX-XXXXX-XXXXX-XXXXX-X");
            }
            else
            {
                AddText("Folder: " + f.Name + ". Answer your security question.", true);
                AddText(f.Question, false).Font = new Font("Segoe UI Semibold", 10.5f);
                answer = AddField("Your answer", true);
                AddShowToggle(answer).Text = "Show answer";
            }
            hint = AddText("", false);
            hint.Visible = false;

            Label wl = new Label();
            wl.Text = "What to set again"; wl.AutoSize = true; wl.Font = Theme.Small; wl.ForeColor = Theme.SubText;
            wl.Margin = new Padding(0, 6, 0, 2);
            Stack.Controls.Add(wl);
            which = new ComboBox();
            which.DropDownStyle = ComboBoxStyle.DropDownList; which.Width = ContentWidth;
            which.Items.AddRange(Choices(f));
            which.SelectedIndex = Math.Min(Index(f, preselect), which.Items.Count - 1);
            which.Margin = new Padding(0, 0, 0, 4);
            Stack.Controls.Add(which);
            if (!OneLock.CopyPasteGuards) wl.Visible = which.Visible = false;    // one password: nothing to choose

            newPw = AddField("New password", true);
            confirm = AddField("Confirm", true);
            AddShowToggle(newPw, confirm);
            which.Enabled = newPw.Enabled = confirm.Enabled = false;
            err = AddError();
            Button[] b = AddButtons(f.RecoveryCode ? "Check code" : "Check answer", "Cancel");
            primary = b[0];
            primary.Click += (s, e) => Submit();
            b[1].Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            AcceptButton = primary; CancelButton = b[1];
        }

        internal static object[] Choices(FolderInfo f)
        {
            if (!OneLock.CopyPasteGuards) return new object[] { "Password" };       // 4.2: the one password only
            return f.PinMode ? new object[] { "Open password", "Approval PIN" } : new object[] { "Open password", "Copy-out password", "Paste-in password" };
        }
        internal static int Index(FolderInfo f, PwKind k) { if (!OneLock.CopyPasteGuards) return 0; return f.PinMode ? (k == PwKind.Open ? 0 : 1) : (int)k; }
        internal static PwKind KindAt(FolderInfo f, int i) { if (!OneLock.CopyPasteGuards) return PwKind.Open; return f.PinMode ? (i == 0 ? PwKind.Open : PwKind.Copy) : (PwKind)i; }

        private void Submit()
        {
            err.Text = "";
            Cursor = Cursors.WaitCursor;
            PwKind k = KindAt(f, which.SelectedIndex);
            try
            {
                if (verifiedAnswer == null)
                {
                    string h;
                    try { h = Helper.Call("RECOVER", f.FolderPath, answer.Text)[0]; }
                    catch (Exception ex) { err.Text = ex.Message; answer.SelectAll(); return; }
                    verifiedAnswer = answer.Text;
                    answer.Enabled = false;
                    if (!f.RecoveryCode) { hint.Text = h.Length > 0 ? "Your hint:  " + h : "(No hint was saved.)"; hint.Visible = true; }
                    which.Enabled = newPw.Enabled = confirm.Enabled = true;
                    primary.Text = "Set it";
                    newPw.Focus();
                    return;
                }
                string v = ValidateNew(f, k, newPw.Text, confirm.Text);
                if (v != null) { err.Text = v; return; }
                string e2 = Helper.Try("RESETPW", f.FolderPath, verifiedAnswer, ((int)k).ToString(), newPw.Text);
                if (e2 != null) { err.Text = e2; return; }
            }
            finally { Cursor = Cursors.Default; }
            MessageBox.Show(this, Kinds.Cap(f.PwLabel(k)) + " changed. Use the new one now.", "Velora", MessageBoxButtons.OK, MessageBoxIcon.Information);
            DialogResult = DialogResult.OK;
            Close();
        }

        /// <summary>The same rules the helper enforces: a password for Open, a PIN (6-12 digits, or a password) for approvals.</summary>
        internal static string ValidateNew(FolderInfo f, PwKind k, string pw, string confirm)
        {
            string rule = f.PinMode && k != PwKind.Open ? HelperService.PinRules(pw) : HelperService.PasswordRules(pw);
            if (rule != null) return rule;
            if (pw != confirm) return "They do not match.";
            return null;
        }
    }

    internal sealed class ChangePasswordForm : DialogBase
    {
        public ChangePasswordForm(FolderInfo f, string openPw) : base("Velora - Change password")
        {
            AddHeader(Glyph.Lock, "Change password");
            AddText("Folder: " + f.Name + ". This is the folder's only password: it opens the folder.", true);
            ComboBox which = new ComboBox();
            which.DropDownStyle = ComboBoxStyle.DropDownList; which.Width = ContentWidth;
            which.Items.AddRange(RecoveryForm.Choices(f));
            which.SelectedIndex = 0; which.Margin = new Padding(0, 4, 0, 4);
            Stack.Controls.Add(which);
            if (!OneLock.CopyPasteGuards) which.Visible = false;                    // nothing to choose: one password
            TextBox p = AddField("New password", true);
            TextBox c = AddField("Confirm", true);
            AddShowToggle(p, c);
            Label err = AddError();
            Button[] b = AddButtons("Save", "Cancel");
            b[0].Click += (s, e) =>
            {
                PwKind k = RecoveryForm.KindAt(f, which.SelectedIndex);
                string v = RecoveryForm.ValidateNew(f, k, p.Text, c.Text);
                if (v != null) { err.Text = v; return; }
                Cursor = Cursors.WaitCursor;
                string r = Helper.Try("SETPW", f.FolderPath, openPw, ((int)k).ToString(), p.Text);
                Cursor = Cursors.Default;
                if (r != null) { err.Text = r; return; }
                if (k == PwKind.Open) openPw = p.Text;
                MessageBox.Show(this, Kinds.Cap(f.PwLabel(k)) + " changed.", "Velora", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            };
            b[1].Click += (s, e) => Close();
            AcceptButton = b[0]; CancelButton = b[1];
        }
    }

    /// <summary>Recovery: make a new recovery code (shown once), or turn "Forgot password" off.</summary>
    internal sealed class ChangeRecoveryForm : DialogBase
    {
        public ChangeRecoveryForm(FolderInfo f, string openPw) : base("Velora - Recovery")
        {
            AddHeader(Glyph.Help, "Recovery");
            AddText("Folder: " + f.Name, true);
            AddText(!f.RecoveryEnabled ? "\"Forgot password\" is off: a forgotten Open password can never be reset."
                : f.RecoveryCode ? "\"Forgot password\" works with your recovery code."
                : "\"Forgot password\" still uses a security question. A recovery code is far stronger: 128 random bits nobody can look up or guess.", false);
            AddText("Making a new code replaces the old code or question at once. The backup kit is a second way back.", true);
            Label err = AddError();
            Button[] b = AddButtons("Make a new recovery code", f.RecoveryEnabled ? "Turn recovery off" : "Close", "Cancel");
            b[0].Click += (s, e) =>
            {
                Cursor = Cursors.WaitCursor;
                string code = null;
                try { code = Helper.Call("NEWCODE", f.FolderPath, openPw)[0]; }
                catch (Exception ex) { err.Text = ex.Message; }
                Cursor = Cursors.Default;
                if (code == null) return;
                RecoveryCodeForm.Show(this, f.Name, code);
                Close();
            };
            b[1].Click += (s, e) =>
            {
                if (!f.RecoveryEnabled) { Close(); return; }
                if (MessageBox.Show(this, "Turn off \"Forgot password\" for \"" + f.Name + "\"?\n\nA forgotten Open password could then never be reset (only a backup kit could bring the folder back).",
                    "Velora", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                string r = Helper.Try("SETREC", f.FolderPath, openPw, "", "", "", "0");
                if (r != null) { err.Text = r; return; }
                Close();
            };
            b[2].Click += (s, e) => Close();
            CancelButton = b[2];
        }
    }

    /// <summary>
    /// Velora 4.5.2: a short message or yes / no question in Velora's own look (the guards' prompts - "allow this phone",
    /// "allow this browser window", the intruder report - used to be plain Windows message boxes from the SecureFolder days).
    /// A question defaults to No: Enter and Esc both answer No.
    /// </summary>
    internal sealed class NoteForm : DialogBase
    {
        public static bool Ask(IWin32Window owner, string caption, string glyph, string title, string text, string yes, string no, List<byte[]> thumbs = null)
        {
            using (NoteForm d = new NoteForm(caption, glyph, title, text, yes, no, thumbs)) return (owner == null ? d.ShowDialog() : d.ShowDialog(owner)) == DialogResult.Yes;
        }

        public static void Tell(IWin32Window owner, string caption, string glyph, string title, string text)
        {
            using (NoteForm d = new NoteForm(caption, glyph, title, text, "OK", null, null)) { if (owner == null) d.ShowDialog(); else d.ShowDialog(owner); }
        }

        internal NoteForm(string caption, string glyph, string title, string text, string yes, string no, List<byte[]> thumbs) : base(caption)
        {
            ContentWidth = 400;
            AddHeader(glyph, title);
            AddThumbRow(thumbs);              // 7.6.3: Beam's "Allow these files?" question, when the phone sent small previews
            foreach (string para in text.Split(new string[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries)) AddText(para.Trim(), false);
            Button[] b = no == null ? AddButtons(yes) : AddButtons(yes, no);
            b[0].Click += (s, e) => { DialogResult = no == null ? DialogResult.OK : DialogResult.Yes; Close(); };
            if (no != null) { b[1].Click += (s, e) => { DialogResult = DialogResult.No; Close(); }; AcceptButton = (IButtonControl)b[1]; CancelButton = (IButtonControl)b[1]; }
            else { AcceptButton = (IButtonControl)b[0]; CancelButton = (IButtonControl)b[0]; }
            ShowInTaskbar = true;
        }
    }

    /// <summary>Shows a new recovery code ONCE: copy it or save it as a text file; it cannot be shown again.</summary>
    internal sealed class RecoveryCodeForm : DialogBase
    {
        public static void Show(IWin32Window owner, string folderName, string code)
        {
            using (RecoveryCodeForm d = new RecoveryCodeForm(folderName, code)) { if (owner == null) d.ShowDialog(); else d.ShowDialog(owner); }
        }

        private bool saved;

        private RecoveryCodeForm(string folderName, string code) : base("Velora - Your recovery code")
        {
            ContentWidth = 420;
            AddHeader(Glyph.Shield, "Your recovery code");
            AddText("For \"" + folderName + "\". If you ever forget the Open password, this code lets you set a new one. It is shown only now: Velora keeps no readable copy.", true);
            TextBox t = AddField(null, false);
            t.Text = code; t.ReadOnly = true; t.Font = new Font("Consolas", 15f); t.TextAlign = HorizontalAlignment.Center;
            AddText("Keep it away from this PC: on paper, or in a password manager. Anyone with this code can reset the Open password.", true);
            CheckBox ok = new CheckBox();
            ok.Text = "I have saved the code somewhere safe"; ok.AutoSize = true; ok.ForeColor = Theme.Text; ok.Margin = new Padding(0, 6, 0, 2);
            Stack.Controls.Add(ok);
            Button[] b = AddButtons("Done", "Copy", "Save as file...");
            b[0].Enabled = false;
            ok.CheckedChanged += (s, e) => b[0].Enabled = ok.Checked;
            b[0].Click += (s, e) => { saved = true; Close(); };
            b[1].Click += (s, e) => { try { ProtectOptions.CopyCode(code); b[1].Text = "Copied"; } catch (System.Exception dx) { Diag.Note("Forms.Velora", dx); } };
            ProtectOptions.GuardWindow(this);                                   // 6.0: kept out of screenshots and screen sharing (Settings > More protection)
            b[2].Click += (s, e) =>
            {
                using (SaveFileDialog d = new SaveFileDialog())
                {
                    d.FileName = "Velora recovery code - " + folderName + ".txt"; d.Filter = "Text file|*.txt";
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    try { File.WriteAllText(d.FileName, "Velora recovery code for \"" + folderName + "\"\r\n\r\n" + code + "\r\n\r\nMade " + DateTime.Now.ToString("d MMMM yyyy") + ". Keep this file off this PC (USB stick, paper, password manager).\r\n"); b[2].Text = "Saved"; }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "Velora"); }
                }
            };
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!saved && MessageBox.Show(this, "Close without saving the code? It cannot be shown again (you can always make a new one).", "Velora",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) { e.Cancel = true; return; }
            base.OnFormClosing(e);
        }
    }
}
