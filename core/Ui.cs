// Velora - Ui.cs
// Velora's native windows (password questions, settings...): the SAME look as the app - Night / Pearl surfaces, the lilac accent,
// the blush-lilac-sky Veil gradient on the main button, rounded fields, the Veil mark in the header (4.5.2: they used to look like SecureFolder's
// grey Windows dialogs). Light / dark follows Windows, as before; theme detection, dark title bar and helpers for building forms live here.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SecureFolder
{
    internal static class Theme
    {
        public static bool Dark;
        public static Color Back, Surface, Surface2, Text, SubText, Muted, Accent, AccentText, Error, Ok, Border, Glow;
        public static Font Body, Title, Small, Icon, Display, Strong;
        // the Veil: blush -> lilac -> sky (the main button, the thin line under a title)
        public static readonly Color Blush = Color.FromArgb(255, 179, 220), Lilac = Color.FromArgb(184, 156, 255), Sky = Color.FromArgb(124, 192, 255);

        static Theme()
        {
            try
            {
                object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
                Dark = v is int && (int)v == 0;
            }
            catch { }
            Apply(Dark);
        }

        /// <summary>Sets the palette for dark or light (Windows' choice at start; the tests draw both).</summary>
        internal static void Apply(bool dark)
        {
            Dark = dark;
            if (Dark)
            {
                // Night: the app's own dark surfaces (css tokens --bg, --surface-1..3, --text, --lilac)
                Back = Color.FromArgb(11, 9, 16); Surface = Color.FromArgb(28, 24, 39); Surface2 = Color.FromArgb(38, 32, 53);
                Text = Color.FromArgb(245, 242, 251); SubText = Color.FromArgb(185, 177, 204); Muted = Color.FromArgb(138, 130, 158);
                Error = Color.FromArgb(255, 138, 154); Ok = Color.FromArgb(126, 224, 168); Border = Color.FromArgb(52, 46, 68);
                Accent = Lilac; AccentText = Color.FromArgb(18, 14, 24); Glow = Color.FromArgb(42, 29, 67);
            }
            else
            {
                // Pearl: the app's light theme
                Back = Color.FromArgb(246, 242, 250); Surface = Color.White; Surface2 = Color.FromArgb(241, 236, 247);
                Text = Color.FromArgb(23, 18, 31); SubText = Color.FromArgb(74, 66, 89); Muted = Color.FromArgb(98, 90, 112);
                Error = Color.FromArgb(196, 43, 60); Ok = Color.FromArgb(16, 137, 62); Border = Color.FromArgb(222, 213, 236);
                Accent = Color.FromArgb(122, 84, 242); AccentText = Color.White; Glow = Color.FromArgb(239, 227, 255);
            }
            string ui = FontExists("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
            string display = FontExists("Bahnschrift Light") ? "Bahnschrift Light" : (FontExists("Segoe UI Light") ? "Segoe UI Light" : "Segoe UI");
            Body = new Font(ui, 10f);
            Small = new Font(ui, 9f);
            Strong = new Font(ui, 10f, FontStyle.Bold);
            Title = new Font(display, 17f);                       // light and refined, like the app's headings
            Display = new Font(display, 11f);
            string iconFont = FontExists("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
            Icon = new Font(iconFont, 26f);
        }

        /// <summary>A rounded rectangle path (fields, buttons, cards).</summary>
        public static GraphicsPath Round(Rectangle r, int radius)
        {
            int d = Math.Max(1, radius * 2);
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        private static bool FontExists(string name)
        {
            using (Font f = new Font(name, 10f)) return f.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
        }

        // ---------- DWM: dark title bar + rounded corners ----------
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public static void ApplyWindowChrome(Form f) { ApplyWindowChrome(f, true); }

        /// <param name="mica">false for Velora's web window: the Mica backdrop behind a WebView2 page can make it flash
        /// while the mouse moves or the page scrolls, and nothing of it would show there anyway.</param>
        public static void ApplyWindowChrome(Form f, bool mica)
        {
            try
            {
                int dark = Dark ? 1 : 0;
                DwmSetWindowAttribute(f.Handle, 20, ref dark, 4);     // DWMWA_USE_IMMERSIVE_DARK_MODE
                int round = 2;
                DwmSetWindowAttribute(f.Handle, 33, ref round, 4);    // DWMWA_WINDOW_CORNER_PREFERENCE = round
                int backdrop = mica ? 2 : 1;
                DwmSetWindowAttribute(f.Handle, 38, ref backdrop, 4); // DWMWA_SYSTEMBACKDROP_TYPE: 2 = Mica (title bar), 1 = none
            }
            catch { }
            TaskbarId.ForWindow(f);                                        // 5.1: the Velora logo on the taskbar (TaskbarId.cs)
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);

        /// <summary>In dark mode, gives a list / text box / drop-down Windows' dark scrollbars (instead of bright white ones).</summary>
        public static void DarkScrollbars(Control c)
        {
            if (!Dark) return;
            // Lists use the "items view" style: dark scrollbars without the column lines Explorer's style draws.
            string style = c is ListView ? "DarkMode_ItemsView" : "DarkMode_Explorer";
            EventHandler apply = (s, e) => { try { SetWindowTheme(c.Handle, style, null); } catch { } };
            if (c.IsHandleCreated) apply(c, EventArgs.Empty);
            c.HandleCreated += apply;
        }

        /// <summary>
        /// Draws a details list in SecureFolder's style. Windows' own list draws a bright white header and a pale grey
        /// "highlighter" bar for the selected row on a dark window; here the header matches the window and the selected
        /// row is a soft accent tint with a thin accent bar. Rows whose ForeColor is Theme.Error stay red.
        /// <paramref name="glyph"/> (optional) gives an icon character drawn before the first column's text;
        /// <paramref name="dimColumns"/> are shown in the softer secondary colour.
        /// </summary>
        public static void StyleList(ListView lv, Func<ListViewItem, string> glyph, params int[] dimColumns)
        {
            lv.OwnerDraw = true;
            try { typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(lv, true, null); } catch { }
            Color selBack = Blend(Surface, Accent, Dark ? 0.28 : 0.16);
            Font headFont = new Font("Segoe UI Semibold", 9f);
            Font glyphFont = new Font(Icon.FontFamily, 10.5f);
            System.Collections.Generic.List<int> dim = new System.Collections.Generic.List<int>(dimColumns ?? new int[0]);
            lv.DrawColumnHeader += (s, e) =>
            {
                using (SolidBrush hb = new SolidBrush(Back)) e.Graphics.FillRectangle(hb, e.Bounds);
                using (Pen p = new Pen(Border)) e.Graphics.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                Rectangle r = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 14, e.Bounds.Height);
                TextFormatFlags al = e.Header.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left;
                TextRenderer.DrawText(e.Graphics, e.Header.Text, headFont, r, SubText, al | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            };
            lv.DrawItem += (s, e) => { };
            lv.DrawSubItem += (s, e) =>
            {
                bool sel = e.Item.Selected;
                using (SolidBrush rb = new SolidBrush(sel ? selBack : Surface)) e.Graphics.FillRectangle(rb, e.Bounds);
                if (sel && e.ColumnIndex == 0) using (SolidBrush a = new SolidBrush(Accent)) e.Graphics.FillRectangle(a, e.Bounds.X, e.Bounds.Y + 3, 3, e.Bounds.Height - 6);
                bool red = e.Item.ForeColor == Error;
                Color fore = red ? Error : dim.Contains(e.ColumnIndex) ? SubText : Text;
                int x = e.Bounds.X + 8;
                if (e.ColumnIndex == 0 && glyph != null)
                {
                    string g = glyph(e.Item);
                    if (!string.IsNullOrEmpty(g))
                    {
                        TextRenderer.DrawText(e.Graphics, g, glyphFont, new Rectangle(x, e.Bounds.Y, 20, e.Bounds.Height), red ? Error : Accent,
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                        x += 22;
                    }
                }
                Rectangle r = new Rectangle(x, e.Bounds.Y, Math.Max(0, e.Bounds.Right - x - 6), e.Bounds.Height);
                TextFormatFlags al = lv.Columns[e.ColumnIndex].TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left;
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, lv.Font, r, fore,
                    al | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            DarkScrollbars(lv);
        }

        /// <summary>A drop-down list in SecureFolder's colours (no bright white box or blue selection block).</summary>
        public static void StyleCombo(ComboBox c)
        {
            c.FlatStyle = FlatStyle.Flat;
            c.BackColor = Surface; c.ForeColor = Text;
            c.DrawMode = DrawMode.OwnerDrawFixed;
            c.DrawItem += (s, e) =>
            {
                if (e.Index < 0) return;
                bool inBox = (e.State & DrawItemState.ComboBoxEdit) != 0;
                bool hot = !inBox && (e.State & DrawItemState.Selected) != 0;
                using (SolidBrush b = new SolidBrush(hot ? Blend(Surface, Accent, Dark ? 0.35 : 0.2) : Surface)) e.Graphics.FillRectangle(b, e.Bounds);
                TextRenderer.DrawText(e.Graphics, c.Items[e.Index].ToString(), c.Font, new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 4, e.Bounds.Height), Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            };
            DarkScrollbars(c);
        }

        /// <summary>A colour part-way from <paramref name="a"/> to <paramref name="b"/>.</summary>
        public static Color Blend(Color a, Color b, double t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        // ---------- foreground (a background app may not normally steal focus) ----------
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr h);

        /// <summary>Brings the dialog to the front with keyboard focus, even though SecureFolder runs in the background.</summary>
        public static void ForceForeground(Form f)
        {
            try
            {
                uint fgThread = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero);
                uint me = GetCurrentThreadId();
                bool attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
                try
                {
                    BringWindowToTop(f.Handle);
                    SetForegroundWindow(f.Handle);
                    f.Activate();
                }
                finally { if (attached) AttachThreadInput(me, fgThread, false); }
            }
            catch { }
        }

        // ---------- Velora brand (files made by tools/brand.py, installed to <AppRoot>\brand) ----------
        private static readonly System.Collections.Generic.Dictionary<string, System.Drawing.Icon> brandCache = new System.Collections.Generic.Dictionary<string, System.Drawing.Icon>();
        private static System.Drawing.Icon Brand(string file)
        {
            lock (brandCache)
            {
                System.Drawing.Icon ic;
                if (brandCache.TryGetValue(file, out ic)) return ic;
                try
                {
                    string p = System.IO.Path.Combine(System.IO.Path.Combine(Program.AppRoot, "brand"), file);
                    ic = System.IO.File.Exists(p) ? new System.Drawing.Icon(p) : null;
                }
                catch { ic = null; }
                brandCache[file] = ic;
                return ic;
            }
        }

        /// <summary>True when the Windows taskbar is light (then the tray uses the ink marks instead of white).</summary>
        private static bool TaskbarIsLight()
        {
            try { object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0); return v is int && (int)v == 1; }
            catch { return false; }
        }

        /// <summary>The Velora app icon (identical on every window, the taskbar and the phone app).</summary>
        public static System.Drawing.Icon WindowIcon()
        {
            return Brand("velora.ico") ?? AppIcon(false);
        }

        /// <summary>Tray / menu mark: the open Veil when something is open, the closed Veil when everything is locked.</summary>
        public static System.Drawing.Icon AppIcon(bool unlocked)
        {
            System.Drawing.Icon ic = Brand((unlocked ? "tray-open" : "tray-locked") + (TaskbarIsLight() ? "-ink" : "") + ".ico");
            if (ic != null) return ic;
            // fallback only if the brand files are missing: the old drawn padlock
            Bitmap b = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color body = unlocked ? Color.FromArgb(16, 137, 62) : Color.FromArgb(0, 95, 184);
                using (Pen shackle = new Pen(Color.FromArgb(90, 90, 90), 4f))
                {
                    if (unlocked) g.DrawArc(shackle, 13, 2, 14, 18, 180, 180);
                    else g.DrawArc(shackle, 8, 2, 16, 20, 180, 180);
                }
                using (SolidBrush br = new SolidBrush(body)) g.FillRectangle(br, 4, 13, 24, 17);
                using (SolidBrush w = new SolidBrush(Color.White)) g.FillEllipse(w, 13, 17, 6, 6);
                using (SolidBrush w = new SolidBrush(Color.White)) g.FillRectangle(w, 15, 21, 2, 5);
            }
            return System.Drawing.Icon.FromHandle(b.GetHicon());
        }
    }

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
            catch { }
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
            catch { }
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

    /// <summary>Grey placeholder text inside an empty text box.</summary>
    internal static class Cue
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
        public static void Set(TextBox tb, string text)
        {
            tb.HandleCreated += (s, e) => SendMessage(tb.Handle, 0x1501, (IntPtr)1, text);   // EM_SETCUEBANNER
        }
    }

    internal static class Glyph
    {
        public const string Copy = "";
        public const string Lock = "";
        public const string Unlock = "";
        public const string Shield = "";
        public const string Help = "";
        public const string Settings = "";
        public const string Paste = "";
    }
}
