// Velora - Ui.Controls.cs (split from Ui.cs in 6.1, WP-57: the code is unchanged)
// Velora's own drawn controls: the pill button, the rounded field box, the mark halo and the Veil line.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SecureFolder
{
    /// <summary>Velora's button: a pill. The main one carries the Veil gradient (blush - lilac - sky); the others are quiet, with a thin line.</summary>
    internal sealed class VeloraButton : Button
    {
        public bool Primary;
        private bool hot, down;

        public VeloraButton()
        {
            FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; FlatAppearance.MouseOverBackColor = Color.Transparent; FlatAppearance.MouseDownBackColor = Color.Transparent;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint, true);
            Cursor = Cursors.Hand; Font = Theme.Strong; Padding = new Padding(14, 0, 14, 0); UseVisualStyleBackColor = false;
        }

        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        public override Size GetPreferredSize(Size proposed)
        {
            Size t = TextRenderer.MeasureText(Text, Font);
            return new Size(Math.Max(112, t.Width + 44), Math.Max(40, t.Height + 16));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null && Parent.BackColor != Color.Transparent ? Parent.BackColor : Theme.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(1, 1, Width - 3, Height - 3);
            int alpha = Enabled ? 255 : 90;
            using (GraphicsPath path = Theme.Round(r, r.Height / 2))
            {
                Color text;
                if (Primary)
                {
                    using (LinearGradientBrush br = new LinearGradientBrush(r, Theme.Blush, Theme.Sky, 0f))
                    {
                        ColorBlend cb = new ColorBlend(3);
                        cb.Colors = new Color[] { Color.FromArgb(alpha, Theme.Blush), Color.FromArgb(alpha, Theme.Lilac), Color.FromArgb(alpha, Theme.Sky) };
                        cb.Positions = new float[] { 0f, .5f, 1f };
                        br.InterpolationColors = cb;
                        g.FillPath(br, path);
                    }
                    if (Enabled && hot && !down) using (SolidBrush w = new SolidBrush(Color.FromArgb(34, 255, 255, 255))) g.FillPath(w, path);
                    if (Enabled && down) using (SolidBrush k = new SolidBrush(Color.FromArgb(40, 0, 0, 0))) g.FillPath(k, path);
                    text = Color.FromArgb(alpha, 18, 14, 24);                 // dark ink on the light gradient, in both themes
                }
                else
                {
                    Color fill = Enabled && hot ? Theme.Surface2 : Theme.Surface;
                    using (SolidBrush br = new SolidBrush(fill)) g.FillPath(br, path);
                    using (Pen pen = new Pen(Enabled && hot ? Theme.Muted : Theme.Border, 1f)) g.DrawPath(pen, path);
                    text = Enabled ? Theme.Text : Theme.Muted;
                }
                if (Focused && ShowFocusCues)
                {
                    Rectangle fr = new Rectangle(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2);
                    using (GraphicsPath fp = Theme.Round(fr, fr.Height / 2)) using (Pen pen = new Pen(Theme.Accent, 2f)) g.DrawPath(pen, fp);
                }
                TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height), text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }
        }
    }

    /// <summary>A rounded field that holds a text box: soft surface, thin line, the lilac ring while you type in it.</summary>
    internal sealed class FieldBox : Panel
    {
        public readonly TextBox Box;

        public FieldBox(TextBox tb, int width)
        {
            Box = tb;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Transparent;
            tb.BorderStyle = BorderStyle.None; tb.BackColor = Theme.Surface; tb.ForeColor = Theme.Text;
            Height = Math.Max(42, tb.PreferredHeight + 18); Width = width;
            tb.Width = width - 28; tb.Left = 14; tb.Top = (Height - tb.PreferredHeight) / 2;
            tb.GotFocus += (s, e) => Invalidate(); tb.LostFocus += (s, e) => Invalidate();
            Controls.Add(tb);
            Click += (s, e) => tb.Focus();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(1, 1, Width - 3, Height - 3);
            bool focus = Box.Focused;
            using (GraphicsPath path = Theme.Round(r, 11))
            {
                using (SolidBrush br = new SolidBrush(Theme.Surface)) g.FillPath(br, path);
                using (Pen pen = new Pen(focus ? Theme.Accent : Theme.Border, focus ? 2f : 1f)) g.DrawPath(pen, path);
            }
        }
    }

    /// <summary>5.2.1: the Velora mark sitting on a soft round glow (window headers).</summary>
    internal sealed class MarkHalo : Panel
    {
        public MarkHalo(Control mark)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Transparent; Size = new Size(mark.Width + 16, mark.Height + 16);
            mark.Location = new Point(8, 8); Controls.Add(mark);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(0, 0, Width - 1, Height - 1);
                using (PathGradientBrush pg = new PathGradientBrush(gp))
                {
                    pg.CenterColor = Color.FromArgb(Theme.Dark ? 110 : 80, Theme.Lilac);
                    pg.SurroundColors = new Color[] { Color.FromArgb(0, Theme.Lilac) };
                    e.Graphics.FillEllipse(pg, 0, 0, Width - 1, Height - 1);
                }
            }
        }
    }

    /// <summary>A short Veil-coloured line (blush - lilac - sky), the brand's underline.</summary>
    internal sealed class VeilLine : Control
    {
        public VeilLine() { SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true); BackColor = Color.Transparent; Size = new Size(56, 4); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = Theme.Round(r, 2))
            using (LinearGradientBrush br = new LinearGradientBrush(r, Theme.Blush, Theme.Sky, 0f))
            {
                ColorBlend cb = new ColorBlend(3); cb.Colors = new Color[] { Theme.Blush, Theme.Lilac, Theme.Sky }; cb.Positions = new float[] { 0f, .5f, 1f };
                br.InterpolationColors = cb;
                e.Graphics.FillPath(br, p);
            }
        }
    }
}
