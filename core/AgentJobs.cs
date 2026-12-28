// Velora 7.3.0 - AgentJobs.cs: what the agents actually do, apart from the tray program, so each job can be tested on its own.
// None of them deletes anything of the owner's. Every job that reads an open folder asks "is it still open?" as it goes.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace SecureFolder
{
    internal static class AgentJobs
    {
        private const string Own = ".velora";

        private static string Rel(string root, string path) { return path.Substring(root.TrimEnd('\\').Length + 1); }

        /// <summary>The owner's own files of an open folder: not Velora's picture cache and index (they are made again by themselves), but
        /// its small text files yes (people info, favourites).</summary>
        private static bool Worth(string rel)
        {
            string name = Path.GetFileName(rel);
            if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || name.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase)) return false;
            if (rel.StartsWith(Own + "\\", StringComparison.OrdinalIgnoreCase)) return name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);
            return true;
        }

        // ------------------------------------------------------------- backup
        public static string BackupFolder(string drive, string folderName)
        {
            string safe = folderName ?? "";
            foreach (char c in Path.GetInvalidFileNameChars()) safe = safe.Replace(c, '_');
            safe = safe.Trim().TrimEnd('.');
            return Path.Combine(Path.Combine(drive, "Velora backup"), safe.Length == 0 ? "Folder" : safe);
        }

        /// <summary>Files (relative names) that the drive does not have yet, or has in an older or different-sized copy.</summary>
        public static List<string> NotYetCopied(string root, string dest, out long bytes)
        {
            List<string> r = new List<string>(); bytes = 0;
            foreach (string f in Safety.SafeFiles(root))
            {
                string rel = Rel(root, f);
                if (!Worth(rel)) continue;
                try
                {
                    FileInfo a = new FileInfo(f), b = new FileInfo(Path.Combine(dest, rel));
                    if (b.Exists && b.Length == a.Length && (a.LastWriteTimeUtc - b.LastWriteTimeUtc).TotalSeconds <= 3) continue;   // USB sticks keep time in 2 s steps
                    r.Add(rel); bytes += a.Length;
                }
                catch (System.Exception dx) { Diag.Note("AgentJobs.backup", dx); }
            }
            return r;
        }

        /// <summary>Copies the listed files. Stops as soon as the folder is no longer open: a half copy is taken away again, so nothing on
        /// the drive is ever a broken or half-locked file. Returns how many were copied; <paramref name="failed"/> counts the rest.</summary>
        public static int Copy(string root, string dest, List<string> rels, Func<bool> stillOpen, out int failed)
        {
            int done = 0; failed = 0;
            foreach (string rel in rels)
            {
                if (!stillOpen()) break;
                string to = Path.Combine(dest, rel), part = to + ".velora-part";
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    File.Copy(Path.Combine(root, rel), part, true);
                    if (!stillOpen()) { File.Delete(part); break; }
                    File.SetAttributes(part, FileAttributes.Normal);
                    if (File.Exists(to)) { File.SetAttributes(to, FileAttributes.Normal); File.Delete(to); }      // the drive's own older copy
                    File.Move(part, to);
                    done++;
                }
                catch (System.Exception dx)
                {
                    Diag.Note("AgentJobs.backup", dx); failed++;
                    try { if (File.Exists(part)) File.Delete(part); } catch (System.Exception d2) { Diag.Note("AgentJobs.backup", d2); }
                }
            }
            return done;
        }

        // ------------------------------------------------------------- duplicates
        private static string Print(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                return Convert.ToBase64String(sha.ComputeHash(s));
        }

        /// <summary>Which of the newly added items are exactly the same, byte for byte, as a file that was already there (names, relative).
        /// Only files of the same size are ever read, so a large folder costs little.</summary>
        public static List<string> AlreadyThere(string root, IList<string> added, Func<bool> stillOpen)
        {
            List<string> fresh = new List<string>(), found = new List<string>();
            foreach (string p in added)
            {
                if (fresh.Count >= 2000) break;
                if (Directory.Exists(p)) fresh.AddRange(Safety.SafeFiles(p));
                else if (File.Exists(p)) fresh.Add(p);
            }
            if (fresh.Count == 0) return found;
            HashSet<string> isNew = new HashSet<string>(fresh, StringComparer.OrdinalIgnoreCase);
            Dictionary<long, List<string>> bySize = new Dictionary<long, List<string>>();
            foreach (string f in Safety.SafeFiles(root))
            {
                if (isNew.Contains(f) || Rel(root, f).StartsWith(Own + "\\", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    long n = new FileInfo(f).Length; List<string> l;
                    if (!bySize.TryGetValue(n, out l)) bySize[n] = l = new List<string>();
                    l.Add(f);
                }
                catch (System.Exception dx) { Diag.Note("AgentJobs.duplicates", dx); }
            }
            Dictionary<string, string> prints = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string f in fresh)
            {
                if (!stillOpen()) return new List<string>();
                try
                {
                    long n = new FileInfo(f).Length; List<string> same;
                    if (n == 0) continue;
                    if (!bySize.TryGetValue(n, out same)) { bySize[n] = new List<string> { f }; continue; }      // a second copy in the same paste is found too
                    string mine = Print(f); bool twin = false;
                    foreach (string o in same)
                    {
                        string theirs;
                        if (!prints.TryGetValue(o, out theirs)) prints[o] = theirs = Print(o);
                        if (theirs == mine) { twin = true; break; }
                    }
                    if (twin) found.Add(Rel(root, f)); else same.Add(f);
                }
                catch (System.Exception dx) { Diag.Note("AgentJobs.duplicates", dx); }
            }
            return found;
        }

        // ------------------------------------------------------------- Beam mover
        public static bool IsPhotoOrVideo(string path)
        {
            string kind = BeamSort.Kind(Path.GetFileName(path ?? ""));
            return kind == "Images" || kind == "Video";
        }

        /// <summary>Moves files into "From Beam" inside an open folder. A name already there gets " (2)", " (3)": nothing is overwritten.</summary>
        public static int MoveInto(IList<string> files, string root, Func<bool> stillOpen)
        {
            string dir = Path.Combine(root, "From Beam");
            if (!stillOpen()) return 0;
            Directory.CreateDirectory(dir);
            if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) throw new InvalidOperationException("\"From Beam\" is a link, not a folder. Nothing was moved.");
            int done = 0;
            foreach (string f in files)
            {
                if (!stillOpen()) break;
                try
                {
                    if (!File.Exists(f)) continue;
                    string name = Path.GetFileNameWithoutExtension(f), ext = Path.GetExtension(f), to = Path.Combine(dir, name + ext);
                    for (int i = 2; File.Exists(to) || Directory.Exists(to); i++) to = Path.Combine(dir, name + " (" + i + ")" + ext);
                    File.Move(f, to);
                    done++;
                }
                catch (System.Exception dx) { Diag.Note("AgentJobs.beam", dx); }
            }
            return done;
        }

        // ------------------------------------------------------------- birthdays
        public static int BirthdaysOn(string peopleText, DateTime day)
        {
            if (string.IsNullOrEmpty(peopleText)) return 0;
            PeopleInfo p = PeopleInfo.Parse(peopleText);
            int n = 0;
            foreach (Dictionary<string, string> row in p.Rows.Values)
            {
                string v, on;
                if (row.TryGetValue(PeopleInfo.OnId, out on) && on == "0") continue;
                if (!row.TryGetValue(PeopleInfo.BirthdayId, out v) || !PeopleInfo.IsoDate(v)) continue;
                string md = v.Substring(v.Length - 5);                                     // "MM-dd", with or without a year
                if (md == day.ToString("MM-dd", System.Globalization.CultureInfo.InvariantCulture)
                    || (md == "02-29" && day.Month == 2 && day.Day == 28 && !DateTime.IsLeapYear(day.Year))) n++;
            }
            return n;
        }

        // ------------------------------------------------------------- health
        /// <summary>The Doctor's facts that are worth interrupting somebody for. Notes about small past problems, and protections the
        /// owner switched off on purpose, are left to Settings.</summary>
        public static List<string> Problems(string doctorJson)
        {
            List<string> r = new List<string>();
            foreach (Match m in Regex.Matches(doctorJson ?? "", "\\{\"s\":\"(warn|bad)\",\"t\":\"((?:\\\\.|[^\"\\\\])*)\""))
            {
                string t = Regex.Unescape(m.Groups[2].Value);
                if (m.Groups[1].Value == "warn" && (t.StartsWith("The error log", StringComparison.Ordinal) || t.StartsWith("Velora noted", StringComparison.Ordinal) || t.Contains("extra protections are on"))) continue;
                r.Add(t);
            }
            return r;
        }

        // ------------------------------------------------------------- phone connection
        /// <summary>null when nothing is wrong: phones off, none paired, or another way of connecting has taken over on purpose.</summary>
        public static string PhoneTrouble(bool enabled, int paired, string why)
        {
            if (!enabled || paired == 0 || string.IsNullOrEmpty(why) || why.Contains("is resting") || why == "Phones are switched off.") return null;
            return why;
        }
    }
}
