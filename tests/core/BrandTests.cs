// Velora - tests/core/BrandTests.cs: the logo files exist, are complete, and load as Windows icons.
using System;
using System.IO;
using SecureFolder;

namespace VeloraTests
{
    public static class BrandTests
    {
        static string Dir { get { return Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Runner.SourceDir)), "assets", "brand"); } }

        public static void Test_EveryIconLoadsWithAllSizes()
        {
            foreach (string n in new[] { "velora.ico", "velora-locked.ico", "favicon.ico", "tray-open.ico", "tray-locked.ico", "tray-open-ink.ico", "tray-locked-ink.ico" })
            {
                string p = Path.Combine(Dir, n);
                Runner.True(File.Exists(p), n + " exists");
                using (System.Drawing.Icon ic = new System.Drawing.Icon(p, 16, 16)) Runner.Equal(16, ic.Width, n + " has a real 16 px picture");
                using (System.Drawing.Icon ic = new System.Drawing.Icon(p, 32, 32)) Runner.Equal(32, ic.Width, n + " has a real 32 px picture");
            }
        }

        public static void Test_PhoneAndWebIcons()
        {
            foreach (string n in new[] { "icon-192.png", "icon-512.png", "icon-maskable-512.png", "icon-180.png", "icon-1024.png" })
            {
                string p = Path.Combine(Dir, "png", n);
                Runner.True(File.Exists(p), n + " exists");
                using (System.Drawing.Image im = System.Drawing.Image.FromFile(p)) Runner.Equal(int.Parse(n.Substring(n.LastIndexOf('-') + 1).Replace(".png", "")), im.Width, n + " size");
            }
        }
    }
}
