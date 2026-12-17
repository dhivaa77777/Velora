// Velora - Ports.cs: which local ports this install uses (5.0.5).
//
// The installer picks two free ports the first time Velora is put on a PC and writes them to ports.txt in the program
// folder (C:\Program Files\SecureFolder\ports.txt):
//     app=8765      the local server the Velora window talks to (127.0.0.1 only)
//     phone=8766    the phone door (HTTPS, Private networks only)
// An update never changes the file, so a phone paired once keeps working. No file (an install made before 5.0.5, a dev
// run, the tests) = 8765 / 8766, the ports every earlier Velora used.
//
// Security: the program folder can only be changed by an administrator, so an ordinary program cannot move Velora to
// another port. Anything outside 1024-65535, a bad line or the same port twice is ignored (the default is used).
using System;
using System.IO;

namespace SecureFolder
{
    internal static class Ports
    {
        public const int AppDefault = 8765, PhoneDefault = 8766, HomeDefault = 8767;
        public const string FileName = "ports.txt";
        private static readonly object sync = new object();
        private static bool loaded;
        private static int app = AppDefault, phone = PhoneDefault, home = HomeDefault;

        /// <summary>The local server's port (127.0.0.1).</summary>
        public static int App { get { Load(); return app; } }
        /// <summary>The phone door's port.</summary>
        public static int Phone { get { Load(); return phone; } }
        /// <summary>6.8.11: the HOME Wi-Fi door's port (home=N in ports.txt; 8767 when there is none). Always different from the other two.</summary>
        public static int Home { get { Load(); return home; } }

        private static void Load()
        {
            lock (sync)
            {
                if (loaded) return;
                loaded = true;
                if (string.IsNullOrEmpty(Program.AppRoot)) return;
                try
                {
                    string f = Path.Combine(Program.AppRoot, FileName);
                    if (!File.Exists(f)) return;
                    int a, p;
                    Parse(File.ReadAllLines(f), out a, out p);
                    app = a; phone = p; home = ParseHome(File.ReadAllLines(f), a, p);
                }
                catch (System.Exception dx) { Diag.Note("Ports", dx); }
            }
        }

        /// <summary>6.8.11: the home door's port from a "home=N" line (1024-65535, not the app or phone port); otherwise the first free number from 8767 up.</summary>
        public static int ParseHome(string[] lines, int appPort, int phonePort)
        {
            foreach (string raw in lines ?? new string[0])
            {
                string line = (raw ?? "").Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0 || line.Substring(0, eq).Trim().ToLowerInvariant() != "home") continue;
                int n;
                if (int.TryParse(line.Substring(eq + 1).Trim(), out n) && n >= 1024 && n <= 65535 && n != appPort && n != phonePort) return n;
            }
            int d = HomeDefault;
            while (d == appPort || d == phonePort) d++;
            return d;
        }

        /// <summary>Reads "app=N" and "phone=N" lines; anything wrong falls back to the defaults (used by the tests too).</summary>
        public static void Parse(string[] lines, out int appPort, out int phonePort)
        {
            appPort = AppDefault; phonePort = PhoneDefault;
            foreach (string raw in lines ?? new string[0])
            {
                string line = (raw ?? "").Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                int n;
                if (!int.TryParse(line.Substring(eq + 1).Trim(), out n) || n < 1024 || n > 65535) continue;
                if (key == "app") appPort = n;
                else if (key == "phone") phonePort = n;
            }
            if (appPort == phonePort) { appPort = AppDefault; phonePort = PhoneDefault; }
        }
    }
}
