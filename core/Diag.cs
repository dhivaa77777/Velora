// SecureFolder - Diag.cs (6.1, WP-56): ONE small logger for problems that used to be swallowed in silence.
// Where a failure is harmless (a file that is not there, a window that closed) the code may ignore it - but it now says so in a comment or lets
// Diag.Note write ONE short line. A line holds the time, the place (a short name), the kind of exception and its message with every path
// replaced by <path> - never a file name, never a folder name, never a password, never the stack. The same place and kind is written at most once a
// minute, the file stops at 200 KB (the old half is kept as diag.old), and Diag can never throw. The Doctor ("Check this PC") shows only the COUNT.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace SecureFolder
{
    internal static class Diag
    {
        private static readonly object sync = new object();
        private static readonly Dictionary<string, long> lastAt = new Dictionary<string, long>();
        private static readonly Regex Paths = new Regex(@"([A-Za-z]:[\\/][^""'<>|*?\r\n]*)|([\\/]{2}[^""'<>|*?\r\n]+)", RegexOptions.Compiled);
        private const long Cap = 200 * 1024;
        private static int count;

        /// <summary>Where the lines go: the user's Velora folder (the test folder when SECUREFOLDER_HOME is set).</summary>
        public static string FilePath
        {
            get
            {
                string over = Environment.GetEnvironmentVariable("SECUREFOLDER_HOME");
                string dir = !string.IsNullOrEmpty(over) ? over : Program.UserDir;
                return Path.Combine(dir, "diag.log");
            }
        }

        /// <summary>How many problems were noted since this program started (counts only).</summary>
        public static int Count { get { return count; } }

        /// <summary>The text with every drive path and network path replaced, cut to 160 characters, on one line.</summary>
        public static string Scrub(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = Paths.Replace(s, "<path>").Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
            return s.Length > 160 ? s.Substring(0, 160) : s;
        }

        public static void Note(string area, Exception e)
        {
            if (e == null) return;
            Write(area, e.GetType().Name, e.Message);
        }

        public static void Note(string area, string what)
        {
            Write(area, "note", what);
        }

        private static void Write(string area, string kind, string message)
        {
            try
            {
                string key = area + "|" + kind;
                long now = Environment.TickCount;
                lock (sync)
                {
                    long before;
                    if (lastAt.TryGetValue(key, out before) && now - before >= 0 && now - before < 60000) return;
                    lastAt[key] = now;
                    count++;
                    string p = FilePath;
                    string dir = Path.GetDirectoryName(p);
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    FileInfo fi = new FileInfo(p);
                    if (fi.Exists && fi.Length > Cap)
                    {
                        string old = Path.Combine(dir, "diag.old");
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(p, old);
                    }
                    File.AppendAllText(p, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\t" + Scrub(area) + "\t" + Scrub(kind) + "\t" + Scrub(message) + Environment.NewLine);
                }
            }
            catch (Exception)
            {
                // the logger must never be the thing that fails
            }
        }
    }
}
