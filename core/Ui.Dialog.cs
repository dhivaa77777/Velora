// Velora - Ui.Dialog.cs (split from Ui.cs in 6.1, WP-57: the code is unchanged)
// DialogBase: the base of every Velora native window (themed, centred, top-most, auto-sized vertical stack, header, fields, buttons).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SecureFolder
{
    /// <summary>Base for every Velora window: themed like the app, centred, top-most, auto-sized vertical stack.</summary>
    internal class DialogBase : Form
    {
        /// <summary>Where the Add* helpers put controls (multi-page windows point it at the page being built).</summary>
        protected FlowLayoutPanel Stack;
        protected int ContentWidth = 360;

        public DialogBase(string caption)
        {
            Text = caption;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            TopMost = true;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            BackColor = Theme.Back; ForeColor = Theme.Text; Font = Theme.Body;
            Icon = Theme.WindowIcon();
            KeyPreview = true;
            Stack = new FlowLayoutPanel();
            Stack.FlowDirection = FlowDirection.TopDown;
            Stack.WrapContents = false;
            Stack.AutoSize = true; Stack.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Stack.Padding = new Padding(30, 26, 30, 24);
            Stack.BackColor = Color.Transparent;                           // the soft glow painted on the window shows through
            DoubleBuffered = true;
            Controls.Add(Stack);
        }

        /// <summary>The window's background: Night / Pearl with a soft lilac glow at the top, like the app's pages.</summary>
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Back);
            try
            {
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddEllipse(new Rectangle(-Width / 3, -Height * 3 / 5, Width * 5 / 3, Height * 6 / 5));
                    using (PathGradientBrush pg = new PathGradientBrush(gp))
                    {
                        pg.CenterPoint = new PointF(Width / 2f, 0f);
                        pg.CenterColor = Theme.Glow;
                        pg.SurroundColors = new Color[] { Theme.Back };
                        g.FillRectangle(pg, new Rectangle(0, 0, Width, Height));
                    }
                }
            }
            catch (System.Exception dx) { Diag.Note("Ui", dx); }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyWindowChrome(this);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            FitToScreen();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Theme.ForceForeground(this);
        }

        /// <summary>
        /// Every SecureFolder window stays inside the visible screen area (above the taskbar). If its content is
        /// taller or wider than the screen - small laptop, 150% scaling - the window is capped and scrolls instead.
        /// </summary>
        protected void FitToScreen()
        {
            Rectangle wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            int maxW = wa.Width - 24, maxH = wa.Height - 24;
            if (Height > maxH || Width > maxW)
            {
                Size want = Size;
                AutoSize = false;
                AutoScroll = true;
                Size = new Size(Math.Min(want.Width + (want.Height > maxH ? SystemInformation.VerticalScrollBarWidth + 4 : 0), maxW),
                                Math.Min(want.Height, maxH));
            }
            Location = new Point(wa.Left + Math.Max(0, (wa.Width - Width) / 2), wa.Top + Math.Max(0, (wa.Height - Height) / 2));
        }

        protected Label AddHeader(string glyph, string title)
        {
            TableLayoutPanel row = new TableLayoutPanel();
            row.AutoSize = true; row.ColumnCount = 2; row.RowCount = 1; row.Margin = new Padding(0, 0, 0, 4); row.BackColor = Color.Transparent;
            Control mark = null;
            try
            {
                string png = System.IO.Path.Combine(System.IO.Path.Combine(System.IO.Path.Combine(Program.AppRoot, "brand"), "png"), "icon-96.png");
                if (System.IO.File.Exists(png))
                {
                    PictureBox pb = new PictureBox();
                    using (Image im = Image.FromFile(png)) pb.Image = new Bitmap(im);          // a copy: the file is never kept open
                    pb.SizeMode = PictureBoxSizeMode.Zoom; pb.Size = new Size(42, 42); pb.BackColor = Color.Transparent;
                    mark = new MarkHalo(pb);                                                       // 5.2.1: a soft glow behind the mark
                }
            }
            catch (System.Exception dx) { Diag.Note("Ui", dx); }
            if (mark == null)
            {
                Label ic = new Label();
                ic.Text = glyph; ic.Font = Theme.Icon; ic.ForeColor = Theme.Accent; ic.AutoSize = true;
                mark = ic;
            }
            mark.Margin = new Padding(0, 0, 14, 0); mark.Anchor = AnchorStyles.Left;
            Label t = new Label();
            t.Text = title; t.Font = Theme.Title; t.AutoSize = true; t.Anchor = AnchorStyles.Left; t.UseMnemonic = false; t.ForeColor = Theme.Text;
            t.MaximumSize = new Size(ContentWidth - 56, 0);
            row.Controls.Add(mark, 0, 0); row.Controls.Add(t, 1, 0);
            Stack.Controls.Add(row);
            VeilLine line = new VeilLine(); line.Margin = new Padding(0, 4, 0, 12);
            Stack.Controls.Add(line);
            return t;
        }

        protected Label AddText(string text, bool sub)
        {
            Label l = new Label();
            l.Text = text; l.AutoSize = true; l.MaximumSize = new Size(ContentWidth, 0); l.UseMnemonic = false;
            l.ForeColor = sub ? Theme.SubText : Theme.Text;
            l.Font = sub ? Theme.Small : Theme.Body;
            l.Margin = new Padding(0, 2, 0, 6);
            Stack.Controls.Add(l);
            return l;
        }

        /// <summary>7.6.3: a row of small square previews (Beam's "Allow these files?" question, when the phone sent a thumbnail with
        /// its listing). Each entry is the raw bytes of one small picture; a picture that fails to decode is simply left out -
        /// never a reason to stop the question being asked. Nothing here reads or writes a file.</summary>
        protected void AddThumbRow(List<byte[]> thumbs)
        {
            if (thumbs == null || thumbs.Count == 0) return;
            FlowLayoutPanel row = new FlowLayoutPanel();
            row.AutoSize = true; row.FlowDirection = FlowDirection.LeftToRight; row.WrapContents = false; row.BackColor = Color.Transparent;
            row.Margin = new Padding(0, 0, 0, 10);
            foreach (byte[] raw in thumbs)
            {
                try
                {
                    PictureBox pb = new PictureBox();
                    using (System.IO.MemoryStream ms = new System.IO.MemoryStream(raw)) using (Image im = Image.FromStream(ms)) pb.Image = new Bitmap(im);
                    pb.SizeMode = PictureBoxSizeMode.Zoom; pb.Size = new Size(64, 64); pb.BackColor = Theme.Surface2;
                    pb.Margin = new Padding(0, 0, 8, 0);
                    row.Controls.Add(pb);
                }
                catch (Exception dx) { Diag.Note("Ui", dx); }
            }
            if (row.Controls.Count > 0) Stack.Controls.Add(row);
        }

        protected TextBox AddField(string label, bool password)
        {
            if (label != null)
            {
                Label l = new Label();
                l.Text = label; l.AutoSize = true; l.Font = Theme.Small; l.ForeColor = Theme.SubText;
                l.Margin = new Padding(2, 8, 0, 3);
                Stack.Controls.Add(l);
            }
            TextBox tb = new TextBox();
            tb.Font = new Font(Theme.Body.FontFamily, 11f);
            tb.UseSystemPasswordChar = password;
            FieldBox fb = new FieldBox(tb, ContentWidth);
            fb.Margin = new Padding(0, 0, 0, 6);
            Stack.Controls.Add(fb);
            return tb;
        }

        /// <summary>5.2.1: a rounded password field with an eye button, and a "Caps Lock is on" line that shows only while it is.</summary>
        protected PasswordBox AddPasswordField(string label, int width)
        {
            if (label != null)
            {
                Label l = new Label();
                l.Text = label; l.AutoSize = true; l.Font = Theme.Small; l.ForeColor = Theme.SubText;
                l.Margin = new Padding(2, 8, 0, 3);
                Stack.Controls.Add(l);
            }
            PasswordBox pb = new PasswordBox(width > 0 ? width : ContentWidth);
            pb.Margin = new Padding(0, 0, 0, 2);
            Stack.Controls.Add(pb);
            Label caps = new Label();
            caps.Text = "Caps Lock is on"; caps.AutoSize = true; caps.Font = Theme.Small; caps.Visible = false;
            caps.ForeColor = Theme.Dark ? Color.FromArgb(255, 210, 122) : Color.FromArgb(176, 112, 0); caps.Margin = new Padding(4, 2, 0, 2);
            Stack.Controls.Add(caps);
            EventHandler check = (s, e) => caps.Visible = pb.Box.Focused && Control.IsKeyLocked(Keys.CapsLock);
            pb.Box.GotFocus += check; pb.Box.LostFocus += check; pb.Box.KeyUp += (s, e) => check(s, e);
            return pb;
        }

        protected CheckBox AddShowToggle(params TextBox[] boxes)
        {
            CheckBox cb = new CheckBox();
            cb.Text = "Show password"; cb.AutoSize = true; cb.Font = Theme.Small; cb.ForeColor = Theme.SubText;
            cb.Margin = new Padding(0, 0, 0, 4); cb.BackColor = Color.Transparent;
            cb.CheckedChanged += (s, e) => { foreach (TextBox b in boxes) b.UseSystemPasswordChar = !cb.Checked; };
            Stack.Controls.Add(cb);
            return cb;
        }

        protected Label AddError()
        {
            Label l = new Label();
            l.AutoSize = true; l.MaximumSize = new Size(ContentWidth, 0);
            l.ForeColor = Theme.Error; l.Font = Theme.Small; l.Margin = new Padding(0, 2, 0, 2);
            Stack.Controls.Add(l);
            return l;
        }

        protected LinkLabel AddLink(string text)
        {
            LinkLabel l = new LinkLabel();
            l.Text = text; l.AutoSize = true; l.Font = Theme.Small;
            l.LinkColor = Theme.Accent; l.ActiveLinkColor = Theme.Accent; l.VisitedLinkColor = Theme.Accent;
            l.LinkBehavior = LinkBehavior.HoverUnderline;
            l.Margin = new Padding(0, 2, 0, 6);
            Stack.Controls.Add(l);
            return l;
        }

        /// <summary>Right-aligned button row; the first button is the primary (accent) button.</summary>
        protected Button[] AddButtons(params string[] captions)
        {
            FlowLayoutPanel row = new FlowLayoutPanel();
            row.FlowDirection = FlowDirection.RightToLeft;
            row.Width = ContentWidth; row.AutoSize = true; row.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            row.MinimumSize = new Size(ContentWidth, 0); row.BackColor = Color.Transparent;
            row.Margin = new Padding(0, 16, 0, 0);
            Button[] result = new Button[captions.Length];
            for (int i = 0; i < captions.Length; i++)
            {
                VeloraButton b = new VeloraButton();
                b.Text = captions[i]; b.Primary = i == 0;
                b.AutoSize = true; b.MinimumSize = new Size(112, 40);
                b.Margin = new Padding(10, 0, 0, 0);
                result[i] = b;
                row.Controls.Add(b);
            }
            Stack.Controls.Add(row);
            return result;
        }

        /// <summary>Strength rules (8+ characters, letters and numbers). The helper enforces the same rules.</summary>
        protected static string ValidateNewPassword(string pw, string confirm)
        {
            string rule = HelperService.PasswordRules(pw);
            if (rule != null) return rule;
            if (pw != confirm) return "Passwords do not match.";
            return null;
        }

        /// <summary>Adds a live "Strength: Weak / Fair / Strong" label for a password box.</summary>
        protected void AddStrengthMeter(TextBox tb)
        {
            Label m = new Label();
            m.AutoSize = true; m.Font = Theme.Small; m.ForeColor = Theme.SubText; m.Margin = new Padding(0, 0, 0, 2);
            m.Text = "Strength: -";
            tb.TextChanged += (s, e) =>
            {
                int score = Strength(tb.Text);
                string[] names = { "Too weak", "Weak", "Fair", "Good", "Strong" };
                m.Text = "Strength: " + names[score];
                m.ForeColor = score <= 1 ? Theme.Error : (score == 2 ? Color.FromArgb(Theme.Dark ? 255 : 176, Theme.Dark ? 210 : 112, Theme.Dark ? 122 : 0) : Theme.Ok);
            };
            Stack.Controls.Add(m);
        }

        public static int Strength(string pw)
        {
            if (string.IsNullOrEmpty(pw) || HelperService.PasswordRules(pw) != null) return 0;
            int classes = 0; bool lo = false, up = false, di = false, sy = false;
            foreach (char c in pw) { if (char.IsLower(c)) lo = true; else if (char.IsUpper(c)) up = true; else if (char.IsDigit(c)) di = true; else sy = true; }
            classes = (lo ? 1 : 0) + (up ? 1 : 0) + (di ? 1 : 0) + (sy ? 1 : 0);
            int score = 1;
            if (pw.Length >= 10) score++;
            if (pw.Length >= 14) score++;
            if (classes >= 3) score++;
            return Math.Min(4, score);
        }
    }
}
