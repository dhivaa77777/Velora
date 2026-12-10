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
            catch (System.Exception dx) { Diag.Note("Ui", dx); }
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
            catch (System.Exception dx) { Diag.Note("Ui", dx); }
            TaskbarId.ForWindow(f);                                        // 5.1: the Velora logo on the taskbar (TaskbarId.cs)
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);

        /// <summary>In dark mode, gives a list / text box / drop-down Windows' dark scrollbars (instead of bright white ones).</summary>
        public static void DarkScrollbars(Control c)
        {
            if (!Dark) return;
            // Lists use the "items view" style: dark scrollbars without the column lines Explorer's style draws.
            string style = c is ListView ? "DarkMode_ItemsView" : "DarkMode_Explorer";
            EventHandler apply = (s, e) => { try { SetWindowTheme(c.Handle, style, null); } catch (System.Exception dx) { Diag.Note("Ui", dx); } };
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
            try { typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(lv, true, null); } catch (System.Exception dx) { Diag.Note("Ui", dx); }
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
            catch (System.Exception dx) { Diag.Note("Ui", dx); }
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
