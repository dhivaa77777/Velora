// SecureFolder - Wizard.cs
// "Protect a folder" - a compact 3-step window (two columns: step list on the left, the current step on the right),
// so it fits small laptop screens at any scaling. Used for the first folder and for "Protect another folder".
//   1. Folder     2. Open password + approval PIN (Velora)     3. Recovery code (Velora: made by the helper, shown once)
// Each step is checked before you can go on; the SYSTEM helper re-checks everything when the folder is added.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace SecureFolder
{
    internal sealed class AddFolderForm : DialogBase
    {
        private readonly List<FolderInfo> existing;
        private readonly Panel[] pages = new Panel[3];
        private readonly Label[] steps = new Label[3];
        private readonly string[] stepNames = { "Folder", "Password + PIN", "Recovery" };
        private readonly Button back, next, cancel;
        private readonly Label err;
        private int current, reached;

        private TextBox folder;
        private readonly TextBox[] pw = new TextBox[2], confirm = new TextBox[2];
        private readonly Label[] strength = new Label[2];
        private CheckBox recovery;

        private const int W = 690, H = 450, SideW = 176, HeaderH = 64, ButtonsH = 58;

        private readonly string authPath, authPw;    // an existing folder + its Open password (needed once something is protected)

        public AddFolderForm(List<FolderInfo> existing) : this(existing, null, null) { }

        public AddFolderForm(List<FolderInfo> existing, string authPath, string authPw) : base("Velora - Protect a folder")
        {
            this.existing = existing;
            this.authPath = authPath; this.authPw = authPw;
            TopMost = false;
            Controls.Clear();                     // own layout instead of the single column
            AutoSize = false;
            ClientSize = new Size(W, H);

            // ---- header ----
            Panel header = new Panel();
            header.SetBounds(0, 0, W, HeaderH);
            Label icon = new Label();
            icon.Text = Glyph.Shield; icon.Font = Theme.Icon; icon.ForeColor = Theme.Accent; icon.AutoSize = true;
            icon.Location = new Point(22, 12);
            Label title = new Label();
            title.Text = "Protect a folder"; title.Font = Theme.Title; title.AutoSize = true;
            title.Location = new Point(76, 18);
            header.Controls.Add(icon); header.Controls.Add(title);
            Controls.Add(header);

            // ---- left column: the steps ----
            Panel side = new Panel();
            side.SetBounds(0, HeaderH, SideW, H - HeaderH - ButtonsH);
            side.BackColor = Theme.Surface;
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                Label s = new Label();
                s.AutoSize = false; s.SetBounds(16, 18 + i * 40, SideW - 24, 30);
                s.TextAlign = ContentAlignment.MiddleLeft;
                s.Font = new Font("Segoe UI", 10.5f);
                s.Cursor = Cursors.Hand;
                s.Click += (o, e) => { if (idx <= reached) GoTo(idx); };
                steps[i] = s;
                side.Controls.Add(s);
            }
            Controls.Add(side);

            // ---- right column: one page per step ----
            ContentWidth = W - SideW - 44;
            for (int i = 0; i < 3; i++)
            {
                FlowLayoutPanel p = new FlowLayoutPanel();
                p.FlowDirection = FlowDirection.TopDown; p.WrapContents = false;
                p.AutoScroll = true;
                p.HorizontalScroll.Enabled = false; p.HorizontalScroll.Visible = false;
                p.SetBounds(SideW + 22, HeaderH + 8, W - SideW - 30, H - HeaderH - ButtonsH - 34);
                p.Padding = new Padding(0);
                pages[i] = p;
                Controls.Add(p);
            }
            BuildFolderPage((FlowLayoutPanel)pages[0]);
            BuildPasswordPage((FlowLayoutPanel)pages[1]);
            BuildRecoveryPage((FlowLayoutPanel)pages[2]);

            err = new Label();
            err.AutoSize = false; err.SetBounds(SideW + 22, H - ButtonsH - 26, W - SideW - 30, 22);
            err.ForeColor = Theme.Error; err.Font = Theme.Small;
            Controls.Add(err);

            // ---- buttons ----
            back = MakeButton("Back", false); back.SetBounds(W - 350, H - 46, 100, 34);
            next = MakeButton("Next", true); next.SetBounds(W - 240, H - 46, 120, 34);
            cancel = MakeButton("Cancel", false); cancel.SetBounds(W - 112, H - 46, 96, 34);
            back.Click += (o, e) => GoTo(current - 1);
            next.Click += (o, e) => Next();
            cancel.Click += (o, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(back); Controls.Add(next); Controls.Add(cancel);
            AcceptButton = next; CancelButton = cancel;

            GoTo(0);
        }

        private static Button MakeButton(string text, bool primary)
        {
            Button b = new Button();
            b.Text = text; b.FlatStyle = FlatStyle.Flat; b.Font = Theme.Body;
            if (primary) { b.BackColor = Theme.Accent; b.ForeColor = Theme.AccentText; b.FlatAppearance.BorderSize = 0; }
            else { b.BackColor = Theme.Surface; b.ForeColor = Theme.Text; b.FlatAppearance.BorderColor = Theme.Border; }
            return b;
        }

        // ---------------- pages ----------------
        private void BuildFolderPage(FlowLayoutPanel p)
        {
            Stack = p;
            AddText("Step 1 of 3 - Choose the folder to protect. Everything inside it will be locked.", true);
            folder = AddField("Folder", false);
            AddLink("Browse...").LinkClicked += (s, e) =>
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    d.Description = "Choose the folder to protect";
                    d.ShowNewFolderButton = true;
                    if (d.ShowDialog(this) == DialogResult.OK) folder.Text = d.SelectedPath;
                }
            };
            AddText("Not possible: a whole drive, Windows / Program Files / ProgramData, OneDrive folders, network folders, or a folder inside (or containing) one that is already protected.", true);
        }

        private void BuildPasswordPage(FlowLayoutPanel p)
        {
            Stack = p;
            AddText("Step 2 of 3 - The folder's password. It is the only password: it opens the folder and nothing else is ever asked.", true);
            string[] names = { "Password" };
            TableLayoutPanel t = new TableLayoutPanel();
            t.ColumnCount = 4; t.RowCount = 2; t.AutoSize = true; t.Margin = new Padding(0, 6, 0, 0);
            string[] heads = { "", "New", "Confirm", "" };
            for (int c = 0; c < 4; c++)
            {
                Label h = new Label(); h.Text = heads[c]; h.AutoSize = true; h.Font = Theme.Small; h.ForeColor = Theme.SubText;
                h.Margin = new Padding(0, 0, 6, 2);
                t.Controls.Add(h, c, 0);
            }
            for (int i = 0; i < 1; i++)
            {
                Label l = new Label();
                l.Text = names[i]; l.AutoSize = false; l.Size = new Size(84, 30); l.TextAlign = ContentAlignment.MiddleLeft;
                l.Font = new Font("Segoe UI Semibold", 9.5f); l.Margin = new Padding(0, 2, 4, 0);
                pw[i] = PwBox(); confirm[i] = PwBox();
                strength[i] = new Label();
                strength[i].AutoSize = false; strength[i].Size = new Size(80, 30); strength[i].TextAlign = ContentAlignment.MiddleLeft;
                strength[i].Font = Theme.Small; strength[i].ForeColor = Theme.SubText; strength[i].Text = "-";
                int idx = i;
                pw[i].TextChanged += (s, e) =>
                {
                    string txt = pw[idx].Text;
                    int sc = Strength(txt);
                    string[] n = { "Too weak", "Weak", "Fair", "Good", "Strong" };
                    strength[idx].Text = txt.Length == 0 ? "-" : n[sc];
                    strength[idx].ForeColor = sc <= 1 ? Theme.Error : (sc == 2 ? Color.FromArgb(202, 138, 4) : Color.FromArgb(16, 137, 62));
                };
                t.Controls.Add(l, 0, i + 1); t.Controls.Add(pw[i], 1, i + 1); t.Controls.Add(confirm[i], 2, i + 1); t.Controls.Add(strength[i], 3, i + 1);
            }
            Stack.Controls.Add(t);
            CheckBox show = new CheckBox();
            show.Text = "Show"; show.AutoSize = true; show.Font = Theme.Small; show.ForeColor = Theme.SubText;
            show.Margin = new Padding(0, 6, 0, 4);
            show.CheckedChanged += (s, e) => { pw[0].UseSystemPasswordChar = confirm[0].UseSystemPasswordChar = !show.Checked; };
            Stack.Controls.Add(show);
            AddText("8+ characters with letters and numbers. While the folder is open you copy, paste and save in it like any normal folder.", true);
        }

        private TextBox PwBox()
        {
            TextBox tb = new TextBox();
            tb.Width = 122; tb.Font = new Font("Segoe UI", 10.5f);
            tb.BackColor = Theme.Surface; tb.ForeColor = Theme.Text; tb.BorderStyle = BorderStyle.FixedSingle;
            tb.UseSystemPasswordChar = true;
            tb.Margin = new Padding(0, 4, 6, 2);
            return tb;
        }

        private void BuildRecoveryPage(FlowLayoutPanel p)
        {
            Stack = p;
            AddText("Step 3 of 3 - What happens if you forget the Open password?", true);
            recovery = new CheckBox();
            recovery.Text = "Make a recovery code (recommended)";
            recovery.AutoSize = true; recovery.Checked = true; recovery.ForeColor = Theme.Text;
            recovery.Margin = new Padding(0, 4, 0, 2);
            Stack.Controls.Add(recovery);
            AddText("Velora makes a random code (128 bits - nobody can look it up or guess it) and shows it once, right after the folder is protected. Write it down or keep it in a password manager, away from this PC. With it, \"Forgot password\" lets you set a new Open password.", true);
            AddText("Without a code, a forgotten Open password can never be reset (a backup kit is then the only way back).", true);
        }

        // ---------------- navigation ----------------
        private void GoTo(int i)
        {
            if (i < 0 || i > 2) return;
            current = i;
            if (i > reached) reached = i;
            for (int k = 0; k < 3; k++)
            {
                pages[k].Visible = k == i;
                string mark = k < reached || (k < i) ? "✔" : (k == i ? "●" : "○");
                if (k == i) mark = "●";
                steps[k].Text = mark + "   " + (k + 1) + ".  " + stepNames[k];
                steps[k].ForeColor = k == i ? Theme.Accent : (k <= reached ? Theme.Text : Theme.SubText);
                steps[k].Font = new Font(k == i ? "Segoe UI Semibold" : "Segoe UI", 10.5f);
            }
            back.Enabled = i > 0;
            next.Text = i == 2 ? "Protect folder" : "Next";
            err.Text = "";
            if (i == 0) folder.Focus(); else if (i == 1) pw[0].Focus(); else recovery.Focus();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            folder.Focus();
        }

        private string CheckStep(int i)
        {
            if (i == 0) return FolderRules.Check(folder.Text.Trim().Trim('"'), existing);
            if (i == 1)
            {
                string v = ValidateNewPassword(pw[0].Text, confirm[0].Text);
                if (v != null) return "Password: " + v;
                return null;
            }
            return null;
        }

        private void Next()
        {
            string problem = CheckStep(current);
            if (problem != null) { err.Text = problem; return; }
            if (current < 2) { GoTo(current + 1); return; }
            // Last step: make sure earlier steps are still valid (they may have been edited after going back).
            for (int k = 0; k < 2; k++) { string p = CheckStep(k); if (p != null) { GoTo(k); err.Text = p; return; } }
            Cursor = Cursors.WaitCursor;
            next.Enabled = false;
            string f = Path.GetFullPath(folder.Text.Trim().Trim('"')).TrimEnd('\\');
            // Velora 4.2: ONE password. The helper's format still has a second secret: it gets random digits nobody is
            // ever asked for. "2" = make a recovery code; the helper returns the code to show once.
            List<string> args = new List<string> { f, pw[0].Text, OneLock.UnusedSecret(), "", "", "", "", recovery.Checked ? "2" : "0" };
            if (authPath != null) { args.Add(authPath); args.Add(authPw); }
            string res = null, code = null;
            try { string[] r = Helper.Call("ADD", args.ToArray()); if (r.Length > 0) code = r[0]; }
            catch (HelperError ex) { res = ex.Message; }
            catch (HelperUnavailable ex) { res = ex.Message; }
            next.Enabled = true;
            Cursor = Cursors.Default;
            if (res != null) { err.Text = res; return; }
            if (code != null) RecoveryCodeForm.Show(this, Path.GetFileName(f), code);
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
