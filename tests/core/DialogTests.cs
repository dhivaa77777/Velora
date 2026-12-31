// Velora - tests/core/DialogTests.cs: Velora's native windows (the password question and the others) are built with the app's own look.
// They are drawn off-screen in the dark and the light palette; with VELORA_SNAP=<folder> the pictures are saved there so the look can be checked by eye.
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using SecureFolder;

namespace VeloraTests
{
    public static class DialogTests
    {
        private static Bitmap Draw(Form f)
        {
            f.ShowInTaskbar = false; f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-5000, -5000);
            f.Show(); Application.DoEvents();
            Bitmap b = new Bitmap(f.ClientSize.Width, f.ClientSize.Height);
            f.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
            return b;
        }

        /// <summary>The guards' prompts (allow this phone / window, intruder report) are Velora windows, and a question defaults to No.</summary>
        public static void Test_GuardPrompts_AreVeloraWindows_DefaultNo()
        {
            string snap = Environment.GetEnvironmentVariable("VELORA_SNAP");
            bool wasDark = Theme.Dark;
            try
            {
                foreach (bool dark in new[] { true, false })
                {
                    Theme.Apply(dark);
                    using (NoteForm q = new NoteForm("Velora - Allow this phone?", Glyph.Shield, "Allow this phone?", "A phone wants to see Muse on this laptop:\n\nPixel 8\n\nDoes the phone show this number?\n\n482 913", "Yes, it matches", "No", null))
                    using (Bitmap b = Draw(q))
                    {
                        Color corner = b.GetPixel(b.Width - 4, b.Height - 4), want = Theme.Back;
                        Runner.True(Math.Abs(corner.R - want.R) < 6 && Math.Abs(corner.G - want.G) < 6 && Math.Abs(corner.B - want.B) < 6, (dark ? "dark" : "light") + ": the question is Velora's " + (dark ? "Night" : "Pearl"));
                        Runner.True(q.AcceptButton != null && q.CancelButton != null && ((Button)q.AcceptButton).Text == "No" && ((Button)q.CancelButton).Text == "No", "Enter and Esc both answer No");
                        if (!string.IsNullOrEmpty(snap)) { Directory.CreateDirectory(snap); b.Save(Path.Combine(snap, "note-" + (dark ? "dark" : "light") + ".png"), System.Drawing.Imaging.ImageFormat.Png); }
                    }
                }
            }
            finally { Theme.Apply(wasDark); }
        }

        /// <summary>7.6.3: the "Allow these files?" question grows taller to fit small previews when the phone sent some, and a
        /// bad / empty one is simply left out rather than breaking the window.</summary>
        public static void Test_BeamAllow_ThumbnailRow_GrowsTheWindow_AndSkipsBadOnes()
        {
            byte[] good;
            using (Bitmap pic = new Bitmap(40, 40)) using (Graphics g = Graphics.FromImage(pic)) { g.Clear(Color.HotPink); using (MemoryStream ms = new MemoryStream()) { pic.Save(ms, System.Drawing.Imaging.ImageFormat.Png); good = ms.ToArray(); } }
            using (NoteForm plain = new NoteForm("Velora - Allow these files?", Glyph.Shield, "Allow these files?", "\"Pixel\" wants to send you 1 file (2 MB).", "Yes, receive them", "No", null))
            using (NoteForm withPics = new NoteForm("Velora - Allow these files?", Glyph.Shield, "Allow these files?", "\"Pixel\" wants to send you 1 file (2 MB).", "Yes, receive them", "No", new System.Collections.Generic.List<byte[]> { good, new byte[] { 1, 2, 3 }, null }))
            {
                using (Bitmap a = Draw(plain)) using (Bitmap b = Draw(withPics))
                    Runner.True(b.Height > a.Height, "the window with a preview is taller than the one without");
            }
        }

        public static void Test_PasswordWindow_UsesTheVeloraLook()
        {
            // the Veil mark comes from the brand folder next to the app (here: a copy of the repo's)
            string saved = Program.AppRoot;
            string tmp = Path.Combine(Path.GetTempPath(), "velora-tests", "brand-root"); Directory.CreateDirectory(Path.Combine(tmp, "brand"));
            string src = Path.Combine(Runner.SourceDir, "..", "..", "assets", "brand");
            foreach (string f in Directory.GetFiles(src, "*.ico")) File.Copy(f, Path.Combine(tmp, "brand", Path.GetFileName(f)), true);
            Directory.CreateDirectory(Path.Combine(tmp, "brand", "png")); File.Copy(Path.Combine(src, "png", "icon-96.png"), Path.Combine(tmp, "brand", "png", "icon-96.png"), true);
            Program.AppRoot = tmp;
            string snap = Environment.GetEnvironmentVariable("VELORA_SNAP");
            bool wasDark = Theme.Dark;
            try
            {
                foreach (bool dark in new[] { true, false })
                {
                    Theme.Apply(dark);
                    using (PasswordForm p = new PasswordForm("Velora", Glyph.Lock, "\"Personal\" is locked", "Enter the Open password to open this folder in Velora. You have 3 attempts.", null,
                        new string[] { "Open password" }, "Unlock", "Cancel", null, v => "That password is not right.", () => { }))
                    using (Bitmap b = Draw(p))
                    {
                        Runner.True(b.Width > 300 && b.Height > 200, "the window has a size: " + b.Width + "x" + b.Height);
                        Color corner = b.GetPixel(b.Width - 4, b.Height - 4), want = Theme.Back;
                        Runner.True(Math.Abs(corner.R - want.R) < 6 && Math.Abs(corner.G - want.G) < 6 && Math.Abs(corner.B - want.B) < 6, (dark ? "dark" : "light") + ": the window is Velora's " + (dark ? "Night" : "Pearl") + " (" + corner + ")");
                        // the main button carries the Veil (blush on the left, sky on the right) - search the lower part for a blush-pink pixel and a sky-blue one
                        bool blush = false, sky = false;
                        for (int y = b.Height / 2; y < b.Height; y++) for (int x = 0; x < b.Width; x += 2)
                        {
                            Color c = b.GetPixel(x, y);
                            if (c.R > 235 && c.G > 150 && c.G < 205 && c.B > 195) blush = true;
                            if (c.R > 100 && c.R < 150 && c.G > 170 && c.B > 235) sky = true;
                        }
                        Runner.True(blush && sky, (dark ? "dark" : "light") + ": the Unlock button has the Veil gradient (blush " + blush + ", sky " + sky + ")");
                        if (!string.IsNullOrEmpty(snap)) { Directory.CreateDirectory(snap); b.Save(Path.Combine(snap, "password-" + (dark ? "dark" : "light") + ".png"), System.Drawing.Imaging.ImageFormat.Png); }
                    }
                }
            }
            finally { Theme.Apply(wasDark); Program.AppRoot = saved; }
        }

        /// <summary>7.6.3: the per-folder gallery (StartMuse) must read its page files, update check and APK from the SAME real,
        /// installed app folder the always-on one already uses - never a stand-in like the Windows Temp folder (a mounted
        /// gallery used to answer /velora.apk and /velora-app.json from Temp while it was open).</summary>
        public static void Test_AgentAppFolder_IsTheRealInstalledFolder_NeverTemp()
        {
            string saved = Program.AppRoot;
            string tmp = Path.Combine(Path.GetTempPath(), "velora-tests", "appfolder-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(Path.Combine(tmp, "app"));
            File.WriteAllText(Path.Combine(tmp, "app", "index.html"), "<html></html>");
            Program.AppRoot = tmp;
            try
            {
                string got = Agent.AppFolder();
                Runner.Equal(Path.Combine(tmp, "app"), got, "the real app folder, not a stand-in");
                Runner.True(got != Path.GetTempPath().TrimEnd('\\'), "never just the bare Windows Temp folder (the old bug)");
            }
            finally { Program.AppRoot = saved; }
        }

        /// <summary>5.2.1: the Protect a folder window in Velora's look - a step rail, Velora buttons, rounded fields, no stray
        /// "-" label; every step drawn in dark and light (VELORA_SNAP saves wizard-dark-1.png ... wizard-light-4.png).</summary>
        public static void Test_ProtectWizard_UsesTheVeloraLook()
        {
            string saved = Program.AppRoot;
            string tmp = Path.Combine(Path.GetTempPath(), "velora-tests", "brand-root"); Directory.CreateDirectory(Path.Combine(tmp, "brand", "png"));
            string src = Path.Combine(Runner.SourceDir, "..", "..", "assets", "brand");
            File.Copy(Path.Combine(src, "png", "icon-96.png"), Path.Combine(tmp, "brand", "png", "icon-96.png"), true);
            foreach (string f in Directory.GetFiles(src, "*.ico")) File.Copy(f, Path.Combine(tmp, "brand", Path.GetFileName(f)), true);
            Program.AppRoot = tmp;
            string snap = Environment.GetEnvironmentVariable("VELORA_SNAP");
            bool wasDark = Theme.Dark;
            System.Reflection.MethodInfo go = typeof(AddFolderForm).GetMethod("GoTo", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            try
            {
                foreach (bool dark in new[] { true, false })
                {
                    Theme.Apply(dark);
                    using (AddFolderForm w = new AddFolderForm(new System.Collections.Generic.List<FolderInfo>()))
                    {
                        Runner.True(w.AcceptButton is VeloraButton && ((VeloraButton)w.AcceptButton).Primary, "Next is Velora's Veil button");
                        int rails = 0, stray = 0;
                        foreach (Control c in All(w)) { if (c is StepRail) rails++; if (c is Label && c.Visible && c.Text.Trim() == "-") stray++; }
                        Runner.Equal(1, rails, "the steps are drawn as a rail");
                        Runner.Equal(0, stray, "no stray '-' label");
                        for (int i = 0; i < 4; i++)
                        {
                            go.Invoke(w, new object[] { i });
                            using (Bitmap b = Draw(w))
                            {
                                Color corner = b.GetPixel(b.Width - 4, b.Height - 4), want = Theme.Back;
                                Runner.True(Math.Abs(corner.R - want.R) < 6 && Math.Abs(corner.G - want.G) < 6 && Math.Abs(corner.B - want.B) < 6, (dark ? "dark" : "light") + " step " + (i + 1) + ": Velora's background");
                                if (!string.IsNullOrEmpty(snap)) { Directory.CreateDirectory(snap); b.Save(Path.Combine(snap, "wizard-" + (dark ? "dark" : "light") + "-" + (i + 1) + ".png"), System.Drawing.Imaging.ImageFormat.Png); }
                            }
                        }
                        w.Hide();
                    }
                }
            }
            finally { Theme.Apply(wasDark); Program.AppRoot = saved; }
        }

        private static System.Collections.Generic.IEnumerable<Control> All(Control root)
        {
            foreach (Control c in root.Controls) { yield return c; foreach (Control d in All(c)) yield return d; }
        }
    }
}
