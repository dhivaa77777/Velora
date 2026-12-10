// SecureFolder - Service.Log.cs
// Part of class HelperService (split from Service.cs for readability: the code is unchanged). 
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    internal sealed partial class HelperService
    {
        // ---------------- activity log ----------------
        // One line per event: time | folder name | short text | details (base64) | folder path | seal.
        // Each line's seal is an HMAC over the line AND the previous seal (a chain); the newest seal is also kept in
        // a separate file. Editing, removing or inserting entries - even the newest ones - breaks the chain, and the
        // log window then shows "Log integrity: BROKEN". Entries older than a year are dropped automatically; there
        // is deliberately no way to clear the log.
        private readonly object logSync = new object();
        private string lastSeal;
        [ThreadStatic] private static string caller;          // Windows account of the app/program that sent the current request

        private static string LogPath { get { return Path.Combine(Config.AppDir, "activity.log"); } }
        private static string TailPath { get { return Path.Combine(Config.AppDir, "activity.tail"); } }

        private string Seal(string prev, string body)
        {
            if (cfg.LogKey == null) { cfg.LogKey = Crypto.RandomBytes(32); if (!broken) cfg.Save(); }
            using (System.Security.Cryptography.HMACSHA256 h = new System.Security.Cryptography.HMACSHA256(cfg.LogKey))
                return Convert.ToBase64String(h.ComputeHash(Encoding.UTF8.GetBytes((prev ?? "") + "|" + body)));
        }

        private void Activity(FolderConfig f, string text) { Activity(f, text, ""); }

        private void Activity(FolderConfig f, string text, string detail)
        {
            lock (logSync)
            {
                try
                {
                    string p = LogPath;
                    if (lastSeal == null)
                    {
                        if (File.Exists(TailPath)) lastSeal = File.ReadAllText(TailPath).Trim();
                        else if (File.Exists(p)) { string[] all = File.ReadAllLines(p); for (int i = all.Length - 1; i >= 0; i--) { string[] q = all[i].Split('\t'); if (q.Length >= 6) { lastSeal = q[5]; break; } } }
                        if (lastSeal == null) lastSeal = "";
                    }
                    Rotate(p);
                    string who = caller ?? "Velora (protected helper)";
                    string full = (detail ?? "").TrimEnd() + ((detail ?? "").Trim().Length > 0 ? "\n\n" : "") + "Windows account: " + who;
                    string body = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\t" + (f != null ? f.Name : "-") + "\t" + text.Replace('\t', ' ')
                        + "\t" + Convert.ToBase64String(Encoding.UTF8.GetBytes(full)) + "\t" + (f != null ? f.FolderPath : "");
                    string seal = Seal(lastSeal, body);
                    File.AppendAllText(p, body + "\t" + seal + Environment.NewLine);
                    lastSeal = seal;
                    File.WriteAllText(TailPath, seal);
                }
                catch (System.Exception dx) { Diag.Note("Service.Log", dx); }
            }
        }

        /// <summary>Keeps one year of entries (and at most ~5 MB). Never clears the log otherwise.</summary>
        private DateTime nextRotateCheck = DateTime.MinValue;

        private void Rotate(string p)
        {
            if (!File.Exists(p)) return;
            FileInfo fi = new FileInfo(p);
            // Reading the whole log is only needed once a day (or when it grows past the size limit), not on every entry.
            if (DateTime.UtcNow < nextRotateCheck && fi.Length < 5 * 1024 * 1024) return;
            nextRotateCheck = DateTime.UtcNow.AddHours(12);
            if (fi.Length < 5 * 1024 * 1024 && fi.CreationTime > DateTime.Now.AddDays(-30)) return;
            string[] all = File.ReadAllLines(p);
            if (all.Length == 0) return;
            DateTime first;
            bool old = DateTime.TryParse(all[0].Split('\t')[0], out first) && first < DateTime.Now.AddDays(-365);
            if (fi.Length < 5 * 1024 * 1024 && !old) return;
            List<string> keep = new List<string>();
            foreach (string l in all) { DateTime t; if (DateTime.TryParse(l.Split('\t')[0], out t) && t >= DateTime.Now.AddDays(-365)) keep.Add(l); }
            if (keep.Count > 0 && Encoding.UTF8.GetByteCount(string.Join("\n", keep.ToArray())) > 4 * 1024 * 1024) keep = keep.GetRange(keep.Count * 3 / 10, keep.Count - keep.Count * 3 / 10);
            File.WriteAllLines(p, keep.ToArray());       // the first kept entry becomes the start of the chain
        }

        /// <summary>"OK|entries|first date" or "BROKEN|where".</summary>
        private string VerifyLog(string[] all)
        {
            string prev = null; int sealedCount = 0; string firstDate = all.Length > 0 ? all[0].Split('\t')[0] : "";
            for (int i = 0; i < all.Length; i++)
            {
                string[] q = all[i].Split('\t');
                if (q.Length < 6)
                {
                    if (prev != null) return "BROKEN|an unsealed entry was inserted at " + q[0];
                    continue;                                              // entries from before sealing existed
                }
                string body = string.Join("\t", q, 0, 5);
                if (prev != null && Seal(prev, body) != q[5]) return "BROKEN|entries were changed, inserted or removed around " + q[0];
                prev = q[5]; sealedCount++;
            }
            string tail = File.Exists(TailPath) ? File.ReadAllText(TailPath).Trim() : null;
            if (prev != null && tail != null && tail != prev) return "BROKEN|the newest entries were removed (last valid entry: " + all[all.Length - 1].Split('\t')[0] + ")";
            if (prev == null && tail != null && tail.Length > 0) return "BROKEN|the log was emptied or replaced";
            return "OK|" + all.Length + "|" + firstDate;
        }

        /// <summary>The integrity status, then this folder's entries (and general ones) - never other folders' entries.</summary>
        private List<string> ReadActivity(FolderConfig f)
        {
            lock (logSync)
            {
                string[] all = File.Exists(LogPath) ? File.ReadAllLines(LogPath) : new string[0];
                List<string> mine = new List<string>();
                foreach (string l in all)
                {
                    string[] q = l.Split('\t');
                    if (q.Length < 3) continue;
                    bool general = q[1] == "-";
                    bool ours = q.Length >= 5 && q[4].Length > 0 ? q[4].Equals(f.FolderPath, StringComparison.OrdinalIgnoreCase) : q[1] == f.Name;
                    if (general || ours) mine.Add(string.Join("\t", q, 0, Math.Min(4, q.Length)));
                }
                if (mine.Count > 3000) mine = mine.GetRange(mine.Count - 3000, 3000);
                mine.Insert(0, VerifyLog(all));
                return mine;
            }
        }
    }
}
