// Velora 6.8.11 - core/HomeDoor.cs: the OWNER'S settings of the home Wi-Fi door (step F of docs/HOME-WIFI-PLAN.md).
// Kept on this PC only, in %LOCALAPPDATA%\Velora\home-door.txt (never in the app folder, never in GitHub, nothing sent anywhere):
//     door=0|1     the switch "Home Wi-Fi way" (Settings > Network). DEFAULT OFF: until the owner turns it on, nothing listens on the home Wi-Fi,
//                  whatever the judge says about the network.
//     beam=0|1|2   Beam's speed on the home Wi-Fi: 0 off, 1 Gentle (10 MB/s), 2 Very gentle (4 MB/s). DEFAULT 1 (plan section 12C: a home Wi-Fi
//                  is shared with the family, so Beam starts gentle there; the owner may choose faster).
// A missing or damaged file means the defaults (closed, Gentle). The file is written whole (temp file + replace).
using System;
using System.IO;

namespace SecureFolder
{
    internal static class HomeDoor
    {
        public const int BeamDefault = 1;
        private static readonly object sync = new object();
        private static string fileOverride;
        private static bool loaded, door;
        private static int beam = BeamDefault;

        /// <summary>Tests only: keep the settings in this file (null = the real one) and forget what was read.</summary>
        internal static void UseFile(string path) { lock (sync) { fileOverride = path; loaded = false; door = false; beam = BeamDefault; } }

        internal static string FilePath { get { return fileOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Velora", "home-door.txt"); } }

        private static void Load()
        {
            if (loaded) return;
            loaded = true; door = false; beam = BeamDefault;
            try
            {
                if (!File.Exists(FilePath)) return;
                foreach (string raw in File.ReadAllLines(FilePath))
                {
                    string l = (raw ?? "").Trim();
                    if (l == "door=1") door = true;
                    else if (l == "door=0") door = false;
                    else if (l.StartsWith("beam=", StringComparison.Ordinal)) { int g; if (int.TryParse(l.Substring(5), out g) && g >= 0 && g <= 2) beam = g; }
                }
            }
            catch (Exception ex) { Diag.Note("HomeDoor", ex); door = false; beam = BeamDefault; }       // damaged = the safe defaults
        }

        private static void Save()
        {
            try
            {
                string f = FilePath;
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                string tmp = f + ".tmp";
                File.WriteAllText(tmp, "door=" + (door ? "1" : "0") + "\r\nbeam=" + beam + "\r\n");
                if (File.Exists(f)) File.Replace(tmp, f, null); else File.Move(tmp, f);
            }
            catch (Exception ex) { Diag.Note("HomeDoor", ex); }
        }

        /// <summary>The owner's switch "Home Wi-Fi way". Off by default.</summary>
        public static bool Enabled
        {
            get { lock (sync) { Load(); return door; } }
            set { lock (sync) { Load(); if (door == value) return; door = value; Save(); } }
        }

        /// <summary>Beam's speed level on the home Wi-Fi (0 off, 1 Gentle 10 MB/s, 2 Very gentle 4 MB/s).</summary>
        public static int BeamLevel
        {
            get { lock (sync) { Load(); return beam; } }
            set { lock (sync) { Load(); if (value < 0 || value > 2 || beam == value) return; beam = value; Save(); } }
        }
    }
}
