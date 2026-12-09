// Velora - core/Ui.Parts.cs (5.2.1, owner 9 Dec: "update the current dialog boxes" - the Protect a folder window and the
// window that opens a folder). Drawn parts in the app's own look, used by Wizard.cs and the password windows (Forms.cs):
//   PasswordBox  a rounded password field with an eye button inside (show / hide) - nothing is stored or sent anywhere
//   StepRail     the wizard's steps on the left: numbered circles joined by a line, done = Veil gradient with a tick
//   ChoiceCard   a big rounded option (radio or tick box) with a title, a line under it and an icon
//   StrengthBar  four segments + a word (Too weak ... Strong) for a new password
//   InfoCard     rows "label - value" in a soft card (the wizard's read-back before "Protect folder")
//   BusyBar      a thin Veil shimmer while a password is being checked
// All colours come from Theme (Night / Pearl, following Windows), all text is drawn with TextRenderer (crisp at any scaling).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SecureFolder
{
    internal static class UiGlyph
    {
        public const string Eye = "", EyeOff = "", Check = "", Folder = "", Key = "", Pictures = "",
            Hidden = "", Lock = "", Shield = "", Warning = "";
        private static Font small, mid, tiny;
        public static Font Tiny { get { return tiny ?? (tiny = new Font(Theme.Icon.FontFamily, 9f)); } }
        public static Font Small { get { return small ?? (small = new Font(Theme.Icon.FontFamily, 10.5f)); } }
        public static Font Mid { get { return mid ?? (mid = new Font(Theme.Icon.FontFamily, 15f)); } }
    }

    /// <summary>A Veil gradient brush (blush - lilac - sky) over a rectangle.</summary>
    internal static class Veil
    {
        public static LinearGradientBrush Brush(Rectangle r, int alpha)
        {
            LinearGradientBrush br = new LinearGradientBrush(new Rectangle(r.X, r.Y, Math.Max(1, r.Width), Math.Max(1, r.Height)), Theme.Blush, Theme.Sky, 0f);
            ColorBlend cb = new ColorBlend(3);
            cb.Colors = new Color[] { Color.FromArgb(alpha, Theme.Blush), Color.FromArgb(alpha, Theme.Lilac), Color.FromArgb(alpha, Theme.Sky) };
            cb.Positions = new float[] { 0f, .5f, 1f };
            br.InterpolationColors = cb;
            return br;
        }
    }

    /// <summary>A rounded password field with an eye button inside it. The eye only switches the dots on and off.</summary>
    internal sealed class PasswordBox : Panel
    {
        public readonly TextBox Box;
        private readonly Label eye;

        public PasswordBox(int width)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Transparent;
            Box = new TextBox();
            Box.Font = new Font(Theme.Body.FontFamily, 11f);
            Box.BorderStyle = BorderStyle.None; Box.BackColor = Theme.Surface; Box.ForeColor = Theme.Text;
            Box.UseSystemPasswordChar = true;
            Height = Math.Max(44, Box.PreferredHeight + 20); Width = width;
            Box.Left = 14; Box.Width = width - 14 - 44; Box.Top = (Height - Box.PreferredHeight) / 2;
            eye = new Label();
            eye.Text = UiGlyph.Eye; eye.Font = UiGlyph.Small; eye.ForeColor = Theme.SubText; eye.BackColor = Theme.Surface;
            eye.AutoSize = false; eye.TextAlign = ContentAlignment.MiddleCenter; eye.Cursor = Cursors.Hand;
            eye.SetBounds(width - 40, 4, 32, Height - 8);
            eye.Click += (s, e) => Toggle();
            eye.MouseEnter += (s, e) => eye.ForeColor = Theme.Accent;
            eye.MouseLeave += (s, e) => eye.ForeColor = Theme.SubText;
            new ToolTip().SetToolTip(eye, "Show or hide the password");
            Box.GotFocus += (s, e) => Invalidate(); Box.LostFocus += (s, e) => Invalidate();
            Controls.Add(Box); Controls.Add(eye);
            Click += (s, e) => Box.Focus();
        }

        /// <summary>Shows or hides the typed password (also used by a "Show password" tick box for several fields at once).</summary>
        public bool Shown
        {
            get { return !Box.UseSystemPasswordChar; }
            set { Box.UseSystemPasswordChar = !value; eye.Text = value ? UiGlyph.EyeOff : UiGlyph.Eye; }
        }

        private void Toggle() { Shown = !Shown; Box.Focus(); Box.SelectionStart = Box.TextLength; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(1, 1, Width - 3, Height - 3);
            bool focus = Box.Focused;
            using (GraphicsPath path = Theme.Round(r, 12))
            {
                using (SolidBrush br = new SolidBrush(Theme.Surface)) g.FillPath(br, path);
                using (Pen pen = new Pen(focus ? Theme.Accent : Theme.Border, focus ? 2f : 1f)) g.DrawPath(pen, path);
            }
            if (focus)
            {
                // a soft halo around the field while typing
                Rectangle h = new Rectangle(0, 0, Width - 1, Height - 1);
                using (GraphicsPath hp = Theme.Round(h, 13)) using (Pen p = new Pen(Color.FromArgb(60, Theme.Accent), 1f)) g.DrawPath(p, hp);
            }
        }
    }

    /// <summary>The steps of a wizard, drawn as numbered circles joined by a line. A step already reached can be clicked.</summary>
    internal sealed class StepRail : Control
    {
        private readonly string[] names, hints;
        private int current, reached;
        private int hover = -1;
        public event Action<int> StepClicked;
        private const int Top0 = 26, Gap = 74, Dot = 32;

        public StepRail(string[] names, string[] hints)
        {
            this.names = names; this.hints = hints;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint, true);
            Font = Theme.Body;
        }

        public void Set(int current, int reached) { this.current = current; this.reached = reached; Invalidate(); }

        private int At(Point p) { for (int i = 0; i < names.Length; i++) if (p.Y >= Top0 + i * Gap - 8 && p.Y < Top0 + i * Gap + Gap - 16) return i; return -1; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = At(e.Location); if (h > reached) h = -1;
            if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            int i = At(e.Location);
            if (i >= 0 && i <= reached && StepClicked != null) StepClicked(i);
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen edge = new Pen(Theme.Border)) g.DrawLine(edge, Width - 1, 0, Width - 1, Height);
            int cx = 24 + Dot / 2;
            for (int i = 0; i < names.Length - 1; i++)
            {
                int y1 = Top0 + i * Gap + Dot + 4, y2 = Top0 + (i + 1) * Gap - 4;
                if (i < current) using (LinearGradientBrush lb = new LinearGradientBrush(new Rectangle(cx - 1, y1, 3, Math.Max(1, y2 - y1)), Theme.Lilac, Theme.Sky, 90f)) g.FillRectangle(lb, cx - 1, y1, 3, y2 - y1);
                else using (SolidBrush b = new SolidBrush(Theme.Border)) g.FillRectangle(b, cx - 1, y1, 2, y2 - y1);
            }
            Font num = Theme.Strong, name = new Font(Theme.Body.FontFamily, 10.5f, FontStyle.Bold), nameOff = new Font(Theme.Body.FontFamily, 10.5f);
            for (int i = 0; i < names.Length; i++)
            {
                int y = Top0 + i * Gap;
                Rectangle dot = new Rectangle(24, y, Dot, Dot);
                bool done = i < current || (i <= reached && i != current && i < reached);
                if (i == current)
                {
                    using (SolidBrush halo = new SolidBrush(Color.FromArgb(Theme.Dark ? 70 : 50, Theme.Accent))) g.FillEllipse(halo, Rectangle.Inflate(dot, 5, 5));
                    using (SolidBrush b = new SolidBrush(Theme.Glow)) g.FillEllipse(b, dot);
                    using (Pen p = new Pen(Theme.Accent, 2f)) g.DrawEllipse(p, dot);
                    TextRenderer.DrawText(g, (i + 1).ToString(), num, dot, Theme.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                else if (done)
                {
                    using (LinearGradientBrush vb = Veil.Brush(dot, 255)) g.FillEllipse(vb, dot);
                    TextRenderer.DrawText(g, UiGlyph.Check, UiGlyph.Small, dot, Color.FromArgb(18, 14, 24), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(Theme.Surface)) g.FillEllipse(b, dot);
                    using (Pen p = new Pen(Theme.Border, 1.5f)) g.DrawEllipse(p, dot);
                    TextRenderer.DrawText(g, (i + 1).ToString(), num, dot, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                Color nc = i == current ? Theme.Text : (i <= reached ? (hover == i ? Theme.Accent : Theme.Text) : Theme.Muted);
                TextRenderer.DrawText(g, names[i], i == current ? name : nameOff, new Rectangle(70, y - 1, Width - 78, 22), nc, TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (hints != null && i < hints.Length)
                    TextRenderer.DrawText(g, hints[i], Theme.Small, new Rectangle(70, y + 20, Width - 78, 34), i == current ? Theme.SubText : Theme.Muted, TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
            name.Dispose(); nameOff.Dispose();
        }
    }

    /// <summary>A big rounded option: a radio button (one of a group) or a tick box, with a title, a line under it and an icon.</summary>
    internal sealed class ChoiceCard : Control
    {
        private readonly string title, sub, glyph;
        private readonly bool radio;
        private bool on, hot;
        private readonly int subH;
        public event EventHandler CheckedChanged;

        public ChoiceCard(string title, string sub, string glyph, bool radio, int width)
        {
            this.title = title; this.sub = sub; this.glyph = glyph; this.radio = radio;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.Selectable, true);
            TabStop = true; Cursor = Cursors.Hand; Width = width;
            subH = string.IsNullOrEmpty(sub) ? 0 : TextRenderer.MeasureText(sub, Theme.Small, new Size(TextW, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
            Height = 20 + 22 + (subH > 0 ? subH + 4 : 0) + 16;
            AccessibleRole = radio ? AccessibleRole.RadioButton : AccessibleRole.CheckButton; AccessibleName = title;
        }

        private int TextW { get { return Width - 52 - (glyph != null ? 44 : 0) - 16; } }

        public bool Checked
        {
            get { return on; }
            set
            {
                if (on == value) return;
                on = value; Invalidate();
                if (on && radio && Parent != null) foreach (Control c in Parent.Controls) { ChoiceCard o = c as ChoiceCard; if (o != null && o != this && o.radio) o.Checked = false; }
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        private void Pick() { if (radio) Checked = true; else Checked = !Checked; Focus(); }

        protected override void OnClick(EventArgs e) { Pick(); base.OnClick(e); }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || k == Keys.Space || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) { Pick(); e.Handled = true; }
            else if (radio && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down) && Parent != null)
            {
                List<ChoiceCard> group = new List<ChoiceCard>();
                foreach (Control c in Parent.Controls) { ChoiceCard o = c as ChoiceCard; if (o != null && o.radio) group.Add(o); }
                int i = group.IndexOf(this) + (e.KeyCode == Keys.Down ? 1 : -1);
                if (i >= 0 && i < group.Count) group[i].Pick();
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor == Color.Transparent ? Theme.Back : Parent.BackColor : Theme.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(1, 1, Width - 3, Height - 3);
            using (GraphicsPath path = Theme.Round(r, 14))
            {
                Color fill = on ? Theme.Blend(Theme.Surface, Theme.Accent, Theme.Dark ? .16 : .09) : (hot ? Theme.Surface2 : Theme.Surface);
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                using (Pen p = new Pen(on ? Theme.Accent : (Focused ? Theme.Muted : Theme.Border), on ? 2f : 1f)) g.DrawPath(p, path);
            }
            // the radio dot / tick box
            Rectangle ind = new Rectangle(18, 20, 20, 20);
            if (radio)
            {
                using (Pen p = new Pen(on ? Theme.Accent : Theme.Muted, 2f)) g.DrawEllipse(p, ind);
                if (on) using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, Rectangle.Inflate(ind, -5, -5));
            }
            else
            {
                using (GraphicsPath bp = Theme.Round(ind, 5))
                {
                    if (on) { using (LinearGradientBrush vb = Veil.Brush(ind, 255)) g.FillPath(vb, bp); TextRenderer.DrawText(g, UiGlyph.Check, UiGlyph.Tiny, ind, Color.FromArgb(18, 14, 24), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding); }
                    else using (Pen p = new Pen(Theme.Muted, 2f)) g.DrawPath(p, bp);
                }
            }
            int x = 52;
            if (glyph != null)
            {
                Rectangle ic = new Rectangle(x, 14, 34, 34);
                using (SolidBrush b = new SolidBrush(on ? Color.FromArgb(Theme.Dark ? 60 : 40, Theme.Accent) : Theme.Surface2)) g.FillEllipse(b, ic);
                TextRenderer.DrawText(g, glyph, UiGlyph.Small, ic, on ? Theme.Accent : Theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                x += 44;
            }
            TextRenderer.DrawText(g, title, Theme.Strong, new Rectangle(x, 18, TextW, 22), Theme.Text, TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (subH > 0) TextRenderer.DrawText(g, sub, Theme.Small, new Rectangle(x, 42, TextW, subH + 2), Theme.SubText, TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>How strong a new password is: four segments and a word.</summary>
    internal sealed class StrengthBar : Control
    {
        private int score = -1;
        public StrengthBar(int width)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint, true);
            Size = new Size(width, 22);
        }
        /// <summary>-1 = nothing typed; 0 (too weak) ... 4 (strong), as DialogBase.Strength.</summary>
        public int Score { get { return score; } set { score = value; Invalidate(); } }
        public static readonly string[] Words = { "Too weak", "Weak", "Fair", "Good", "Strong" };
        public static Color ColorOf(int s) { return s <= 1 ? Theme.Error : s == 2 ? (Theme.Dark ? Color.FromArgb(255, 210, 122) : Color.FromArgb(176, 112, 0)) : Theme.Ok; }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null && Parent.BackColor != Color.Transparent ? Parent.BackColor : Theme.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int wordW = 78, segW = (Width - wordW - 6 * 3) / 4;
            int lit = score < 0 ? 0 : Math.Max(1, score);
            for (int i = 0; i < 4; i++)
            {
                Rectangle s = new Rectangle(i * (segW + 6), 8, segW, 6);
                using (GraphicsPath p = Theme.Round(s, 3)) using (SolidBrush b = new SolidBrush(i < lit ? ColorOf(score) : Theme.Border)) g.FillPath(b, p);
            }
            string w = score < 0 ? "Strength" : Words[score];
            TextRenderer.DrawText(g, w, Theme.Small, new Rectangle(Width - wordW, 0, wordW, Height), score < 0 ? Theme.Muted : ColorOf(score), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    /// <summary>A soft card with rows "label  value" (and an icon per row).</summary>
    internal sealed class InfoCard : Control
    {
        private List<string[]> rows = new List<string[]>();   // [glyph, label, value]
        private string heading;
        public InfoCard(int width, string heading)
        {
            this.heading = heading;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint, true);
            Width = width; Height = 60;
        }
        public void SetRows(List<string[]> r) { rows = r ?? new List<string[]>(); Height = 46 + rows.Count * 30 + 8; Invalidate(); }
        public string Text2 { get { List<string> s = new List<string>(); foreach (string[] r in rows) s.Add(r[1] + ": " + r[2]); return string.Join(Environment.NewLine, s.ToArray()); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null && Parent.BackColor != Color.Transparent ? Parent.BackColor : Theme.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(1, 1, Width - 3, Height - 3);
            using (GraphicsPath p = Theme.Round(r, 14))
            {
                using (SolidBrush b = new SolidBrush(Theme.Surface)) g.FillPath(b, p);
                using (Pen pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
            }
            using (LinearGradientBrush vb = Veil.Brush(new Rectangle(18, 0, 56, 3), 255)) g.FillRectangle(vb, 18, 1, 56, 3);
            TextRenderer.DrawText(g, heading, Theme.Small, new Rectangle(18, 14, Width - 36, 20), Theme.SubText, TextFormatFlags.Left | TextFormatFlags.SingleLine);
            int y = 42;
            foreach (string[] row in rows)
            {
                TextRenderer.DrawText(g, row[0], UiGlyph.Small, new Rectangle(18, y, 24, 24), Theme.Accent, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, row[1], Theme.Small, new Rectangle(46, y, 110, 24), Theme.SubText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                TextRenderer.DrawText(g, row[2], Theme.Strong, new Rectangle(156, y, Width - 172, 24), Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                y += 30;
            }
        }
    }

    /// <summary>A thin Veil shimmer that moves while something is being checked.</summary>
    internal sealed class BusyBar : Control
    {
        private readonly Timer t = new Timer();
        private int phase;
        public BusyBar(int width)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            Size = new Size(width, 4);
            t.Interval = 30; t.Tick += (s, e) => { phase = (phase + 3) % 200; Invalidate(); };
        }
        public bool Running { get { return t.Enabled; } set { t.Enabled = value; Invalidate(); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null && Parent.BackColor != Color.Transparent ? Parent.BackColor : Theme.Back);
            if (!t.Enabled) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 2)) using (SolidBrush b = new SolidBrush(Theme.Border)) g.FillPath(b, p);
            int w = Width / 3, x = (int)((phase / 200.0) * (Width + w)) - w;
            Rectangle seg = new Rectangle(x, 0, w, Height - 1);
            using (GraphicsPath p = Theme.Round(seg, 2)) using (LinearGradientBrush vb = Veil.Brush(seg, 255)) g.FillPath(vb, p);
        }
        protected override void Dispose(bool disposing) { if (disposing) t.Dispose(); base.Dispose(disposing); }
    }
}
