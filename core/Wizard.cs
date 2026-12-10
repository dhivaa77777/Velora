// SecureFolder - Wizard.cs
// "Protect a folder" - a compact 4-step window (two columns: the steps on the left, the current step on the right),
// so it fits small laptop screens at any scaling. Used for the first folder and for "Protect another folder".
//   1. Folder     2. Open password     3. Gallery (5.1.1: show its pictures in the gallery? GalleryChoice.cs)     4. Recovery code
//   (Velora: made by the helper, shown once)
// Each step is checked before you can go on; the SYSTEM helper re-checks everything when the folder is added.
// 5.2.1 (owner, 9 Dec: "update the current dialog boxes"): the window is drawn in Velora's own look - a step rail with
// numbered circles (done = Veil tick), rounded fields, a password field with an eye button and a strength bar, the
// gallery question as two big option cards, the recovery code as a tick card, and a read-back card before
// "Protect folder". Only the look changed: the same checks, the same helper call, the same gallery choice.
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
        private const int Steps = 4;
        private readonly Panel[] pages = new Panel[Steps];
        private readonly string[] stepNames = { "Folder", "Password", "Gallery", "Recovery" };
        private readonly string[] stepHints = { "Which folder to lock", "One password opens it", "Show its pictures?", "If you forget it" };
        private readonly string[] pageTitles = { "Choose the folder", "Set its password", "Show it in the gallery?", "If you forget the password" };
        private readonly StepRail rail;
        private readonly Label stepOf, pageTitle;
        private readonly Button back, next, cancel;
        private readonly Label err;
        private int current, reached;

        private TextBox folder;
        private PasswordBox pwBox, confirmBox;
        private StrengthBar strength;
        private Label match;
        private ChoiceCard recovery;
        private InfoCard summary;   // 5.1.2: what will happen, read back on the last step
        private ChoiceCard galleryYes, galleryNo;

        private const int W = 780, H = 610, SideW = 220, HeaderH = 92, ButtonsH = 76;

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

            // ---- header: the mark on its glow, the title, a line under it ----
            Control mark = HeaderMark();
            mark.Location = new Point(20, 16);
            Controls.Add(mark);
            Label title = new Label();
            title.Text = "Protect a folder"; title.Font = Theme.Title; title.AutoSize = true; title.ForeColor = Theme.Text; title.BackColor = Color.Transparent;
            title.Location = new Point(86, 18);
            Controls.Add(title);
            Label sub = new Label();
            sub.Text = "A few short steps. Nothing is moved off this PC."; sub.Font = Theme.Small; sub.ForeColor = Theme.SubText; sub.AutoSize = true; sub.BackColor = Color.Transparent;
            sub.Location = new Point(88, 54);
            Controls.Add(sub);
            VeilLine line = new VeilLine(); line.Location = new Point(88, 76);
            Controls.Add(line);

            // ---- left column: the steps ----
            rail = new StepRail(stepNames, stepHints);
            rail.SetBounds(0, HeaderH, SideW, H - HeaderH - ButtonsH);
            rail.StepClicked += i => { if (i <= reached) GoTo(i); };
            Controls.Add(rail);

            // ---- right column: "Step n of 4", the step's title, one page per step ----
            int px = SideW + 30, pw = W - px - 26;
            stepOf = new Label();
            stepOf.AutoSize = true; stepOf.Font = Theme.Small; stepOf.ForeColor = Theme.Accent; stepOf.BackColor = Color.Transparent;
            stepOf.Location = new Point(px, HeaderH + 14);
            Controls.Add(stepOf);
            pageTitle = new Label();
            pageTitle.AutoSize = true; pageTitle.Font = new Font(Theme.Title.FontFamily, 15f); pageTitle.ForeColor = Theme.Text; pageTitle.BackColor = Color.Transparent;
            pageTitle.Location = new Point(px - 2, HeaderH + 34);
            Controls.Add(pageTitle);
            ContentWidth = pw - 22;
            for (int i = 0; i < Steps; i++)
            {
                FlowLayoutPanel p = new FlowLayoutPanel();
                p.FlowDirection = FlowDirection.TopDown; p.WrapContents = false;
                p.AutoScroll = true;
                p.HorizontalScroll.Enabled = false; p.HorizontalScroll.Visible = false;
                p.SetBounds(px, HeaderH + 72, pw, H - HeaderH - 72 - ButtonsH - 30);
                p.Padding = new Padding(0, 0, 0, 6);
                p.BackColor = Theme.Back;
                Theme.DarkScrollbars(p);
                pages[i] = p;
                Controls.Add(p);
            }
            BuildFolderPage((FlowLayoutPanel)pages[0]);
            BuildPasswordPage((FlowLayoutPanel)pages[1]);
            BuildGalleryPage((FlowLayoutPanel)pages[2]);
            BuildRecoveryPage((FlowLayoutPanel)pages[3]);

            err = new Label();
            err.AutoSize = false; err.SetBounds(px, H - ButtonsH - 28, pw, 24);
            err.ForeColor = Theme.Error; err.Font = Theme.Small; err.BackColor = Color.Transparent;
            Controls.Add(err);

            // ---- buttons: Cancel on the left, Back + Next on the right, under a thin line ----
            Panel rule = new Panel(); rule.BackColor = Theme.Border; rule.SetBounds(0, H - ButtonsH, W, 1);
            Controls.Add(rule);
            cancel = MakeButton("Cancel", false); cancel.SetBounds(22, H - 58, 116, 42);
            back = MakeButton("Back", false); back.SetBounds(W - 22 - 160 - 12 - 116, H - 58, 116, 42);
            next = MakeButton("Next", true); next.SetBounds(W - 22 - 160, H - 58, 160, 42);
            back.Click += (o, e) => GoTo(current - 1);
            next.Click += (o, e) => Next();
            cancel.Click += (o, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(back); Controls.Add(next); Controls.Add(cancel);
            AcceptButton = next; CancelButton = cancel;

            GoTo(0);
        }

        /// <summary>Flat Night / Pearl with the soft glow only behind the header, so the pages and the rail sit on one even colour.</summary>
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Back);
            try
            {
                using (System.Drawing.Drawing2D.GraphicsPath gp = new System.Drawing.Drawing2D.GraphicsPath())
                {
                    gp.AddEllipse(new Rectangle(-W / 4, -HeaderH * 2, W * 3 / 2, HeaderH * 3));
                    using (System.Drawing.Drawing2D.PathGradientBrush pg = new System.Drawing.Drawing2D.PathGradientBrush(gp))
                    {
                        pg.CenterPoint = new PointF(W * 0.3f, 0f);
                        pg.CenterColor = Theme.Glow;
                        pg.SurroundColors = new Color[] { Theme.Back };
                        g.SetClip(new Rectangle(0, 0, W, HeaderH));
                        g.FillRectangle(pg, new Rectangle(0, 0, W, HeaderH));
                        g.ResetClip();
                    }
                }
            }
            catch (System.Exception dx) { Diag.Note("Wizard", dx); }
        }

        /// <summary>The Velora mark (brand\png\icon-96.png) on its glow; the shield glyph if the brand file is missing.</summary>
        private static Control HeaderMark()
        {
            try
            {
                string png = Path.Combine(Path.Combine(Path.Combine(Program.AppRoot, "brand"), "png"), "icon-96.png");
                if (File.Exists(png))
                {
                    PictureBox pb = new PictureBox();
                    using (Image im = Image.FromFile(png)) pb.Image = new Bitmap(im);          // a copy: the file is never kept open
                    pb.SizeMode = PictureBoxSizeMode.Zoom; pb.Size = new Size(46, 46); pb.BackColor = Color.Transparent;
                    return new MarkHalo(pb);
                }
            }
            catch (System.Exception dx) { Diag.Note("Wizard", dx); }
            Label ic = new Label();
            ic.Text = Glyph.Shield; ic.Font = Theme.Icon; ic.ForeColor = Theme.Accent; ic.AutoSize = true; ic.BackColor = Color.Transparent;
            return ic;
        }

        private static Button MakeButton(string text, bool primary)
        {
            VeloraButton b = new VeloraButton();
            b.Text = text; b.Primary = primary;
            return b;
        }

        // ---------------- pages ----------------
        private void BuildFolderPage(FlowLayoutPanel p)
        {
            Stack = p;
            AddText("Everything inside it will be locked. While it is open you use it like any normal folder.", true);
            Label l = new Label();
            l.Text = "Folder"; l.AutoSize = true; l.Font = Theme.Small; l.ForeColor = Theme.SubText; l.Margin = new Padding(2, 10, 0, 3);
            Stack.Controls.Add(l);
            FlowLayoutPanel row = new FlowLayoutPanel();
            row.FlowDirection = FlowDirection.LeftToRight; row.WrapContents = false; row.AutoSize = true; row.Margin = new Padding(0); row.BackColor = Theme.Back;
            folder = new TextBox();
            folder.Font = new Font(Theme.Body.FontFamily, 11f);
            Cue.Set(folder, @"For example  E:\Photos\Family");
            FieldBox fb = new FieldBox(folder, ContentWidth - 132);
            fb.Margin = new Padding(0, 0, 10, 0);
            VeloraButton browse = new VeloraButton();
            browse.Text = "Browse..."; browse.Size = new Size(122, 44); browse.Margin = new Padding(0);
            browse.Click += (s, e) =>
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    d.Description = "Choose the folder to protect";
                    d.ShowNewFolderButton = true;
                    if (d.ShowDialog(this) == DialogResult.OK) folder.Text = d.SelectedPath;
                }
            };
            row.Controls.Add(fb); row.Controls.Add(browse);
            Stack.Controls.Add(row);
            Label note = AddText("Not possible: a whole drive, Windows / Program Files / ProgramData, OneDrive folders, network folders, or a folder inside (or containing) one that is already protected.", true);
            note.Margin = new Padding(0, 14, 0, 6); note.ForeColor = Theme.Muted;
        }

        private void BuildPasswordPage(FlowLayoutPanel p)
        {
            Stack = p;
            AddText("It is the only password: it opens the folder and nothing else is ever asked.", true);
            pwBox = AddPasswordField("Password", ContentWidth);
            strength = new StrengthBar(ContentWidth); strength.Margin = new Padding(0, 4, 0, 4);
            Stack.Controls.Add(strength);
            confirmBox = AddPasswordField("Type it again", ContentWidth);
            match = new Label(); match.AutoSize = true; match.Font = Theme.Small; match.Margin = new Padding(2, 2, 0, 4); match.Text = "";
            Stack.Controls.Add(match);
            EventHandler update = (s, e) =>
            {
                string a = pwBox.Box.Text, c = confirmBox.Box.Text;
                strength.Score = a.Length == 0 ? -1 : Strength(a);
                if (c.Length == 0) { match.Text = ""; return; }
                bool same = a == c;
                match.Text = same ? "\u2713  Both match" : "They do not match yet";
                match.ForeColor = same ? Theme.Ok : Theme.SubText;
            };
            pwBox.Box.TextChanged += update; confirmBox.Box.TextChanged += update;
            Label rule = AddText("8+ characters with letters and numbers. Longer is stronger - a short sentence works well.", true);
            rule.ForeColor = Theme.Muted; rule.Margin = new Padding(0, 8, 0, 6);
            if (ProtectOptions.On("pwsuggest"))                                  // 6.0 (WP-07): a random multi-word password, shown once, typed into both boxes
                AddLink("Suggest a strong password").LinkClicked += (s, e) =>
                {
                    string sug = ProtectOptions.Suggest();
                    pwBox.Box.Text = sug; confirmBox.Box.Text = sug;
                    MessageBox.Show(this, "Suggested password:" + Environment.NewLine + Environment.NewLine + sug + Environment.NewLine + Environment.NewLine + "It is already in both boxes. Write it down somewhere safe (not on this PC): Velora cannot show it again.", "Velora - Suggested password");
                };
        }

        private void BuildGalleryPage(FlowLayoutPanel p)
        {
            Stack = p;
            AddText("Velora's gallery can show the pictures in this folder (on this PC and your paired phone).", true);
            galleryYes = new ChoiceCard("Yes, show its pictures", "Its photos and images appear in the gallery.", UiGlyph.Pictures, true, ContentWidth);
            galleryNo = new ChoiceCard("No, only protect it", "Its pictures never appear in the gallery.", UiGlyph.Lock, true, ContentWidth);
            galleryYes.Margin = new Padding(0, 8, 0, 8); galleryNo.Margin = new Padding(0, 0, 0, 8);
            Stack.Controls.Add(galleryYes); Stack.Controls.Add(galleryNo);
            galleryYes.Checked = true;
            Label a = AddText("Either way the folder is locked, guarded and logged exactly the same. Only pictures ever appear in the gallery - other files never do.", true);
            a.ForeColor = Theme.Muted;
            Label b = AddText("Change it later, and leave out single subfolders, in Velora > Settings > Gallery folders (on this PC).", true);
            b.ForeColor = Theme.Muted;
        }

        private void BuildRecoveryPage(FlowLayoutPanel p)
        {
            Stack = p;
            recovery = new ChoiceCard("Make a recovery code (recommended)",
                "A random code shown once, right after the folder is protected. With it, \"Forgot password\" lets you set a new password.", UiGlyph.Key, false, ContentWidth);
            recovery.Margin = new Padding(0, 4, 0, 8);
            Stack.Controls.Add(recovery);
            recovery.Checked = true;
            Label a = AddText("Keep it away from this PC (on paper or in a password manager). It is 128 bits - nobody can look it up or guess it. Without a code, a forgotten password can never be reset (only a backup kit helps then).", true);
            a.ForeColor = Theme.Muted;
            summary = new InfoCard(ContentWidth, "What happens when you press Protect folder");
            summary.Margin = new Padding(0, 10, 0, 4);
            Stack.Controls.Add(summary);
            recovery.CheckedChanged += delegate { summary.SetRows(Summary()); };
        }

        /// <summary>5.1.2: the last step reads the choices back, so "Protect folder" is pressed knowing all of them.</summary>
        private List<string[]> Summary()
        {
            string name = "";
            try { name = Path.GetFileName(Path.GetFullPath(folder.Text.Trim().Trim('"')).TrimEnd('\\')); } catch (Exception) { }
            List<string[]> rows = new List<string[]>();
            rows.Add(new[] { UiGlyph.Folder, "Folder", name.Length > 0 ? "\"" + name + "\" - locked at once" : "the chosen folder" });
            rows.Add(new[] { UiGlyph.Pictures, "Gallery", galleryNo.Checked ? "kept out - its pictures never appear" : "its pictures are shown" });
            rows.Add(new[] { UiGlyph.Key, "Recovery code", recovery.Checked ? "made and shown once" : "none" });
            return rows;
        }

        // ---------------- navigation ----------------
        private void GoTo(int i)
        {
            if (i < 0 || i > Steps - 1) return;
            current = i;
            if (i > reached) reached = i;
            for (int k = 0; k < Steps; k++) pages[k].Visible = k == i;
            rail.Set(current, reached);
            stepOf.Text = "STEP " + (i + 1) + " OF " + Steps;
            pageTitle.Text = pageTitles[i];
            back.Enabled = i > 0;
            if (i == Steps - 1) summary.SetRows(Summary());
            next.Text = i == Steps - 1 ? "Protect folder" : "Next";
            err.Text = "";
            if (i == 0) folder.Focus(); else if (i == 1) pwBox.Box.Focus(); else if (i == 2) (galleryYes.Checked ? galleryYes : galleryNo).Focus(); else recovery.Focus();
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
                string v = ValidateNewPassword(pwBox.Box.Text, confirmBox.Box.Text);
                if (v != null) return "Password: " + v;
                return null;
            }
            return null;
        }

        private void Next()
        {
            string problem = CheckStep(current);
            if (problem != null) { err.Text = problem; return; }
            if (current < Steps - 1) { GoTo(current + 1); return; }
            // Last step: make sure earlier steps are still valid (they may have been edited after going back).
            for (int k = 0; k < 2; k++) { string p = CheckStep(k); if (p != null) { GoTo(k); err.Text = p; return; } }
            Cursor = Cursors.WaitCursor;
            next.Enabled = false;
            string f = Path.GetFullPath(folder.Text.Trim().Trim('"')).TrimEnd('\\');
            // Velora 4.2: ONE password. The helper's format still has a second secret: it gets random digits nobody is
            // ever asked for. "2" = make a recovery code; the helper returns the code to show once.
            List<string> args = new List<string> { f, pwBox.Box.Text, OneLock.UnusedSecret(), "", "", "", "", recovery.Checked ? "2" : "0" };
            if (authPath != null) { args.Add(authPath); args.Add(authPw); }
            string res = null, code = null;
            try { string[] r = Helper.Call("ADD", args.ToArray()); if (r.Length > 0) code = r[0]; }
            catch (HelperError ex) { res = ex.Message; }
            catch (HelperUnavailable ex) { res = ex.Message; }
            next.Enabled = true;
            Cursor = Cursors.Default;
            if (res != null) { err.Text = res; return; }
            // 5.1.1: the gallery choice (a failure here never undoes the protection: it only means the pictures are shown)
            if (galleryNo.Checked)
                try { GalleryChoice.SetShows(Http.FolderId(f), false); }
                catch (Exception ex) { Program.Trace("protect: gallery choice not saved (" + ex.Message + ")"); }
            if (code != null) RecoveryCodeForm.Show(this, Path.GetFileName(f), code);
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
