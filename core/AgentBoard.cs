// Velora 7.3.0 - AgentBoard.cs: the nine "agents" (owner). An agent is one small part of Velora with one job: no AI, no internet,
// nothing runs on its own. They live inside the tray program (Agent.Watchers.cs) and speak through this board: which are on, and
// what each has to say now. What it says is kept in memory only (it can name files of an open folder) and goes when that folder locks.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SecureFolder
{
    internal sealed class AgentNotice
    {
        public string Agent = "", Text = "", Detail = "", Folder = "";
        public readonly List<KeyValuePair<string, string>> Buttons = new List<KeyValuePair<string, string>>();   // id, label
        public Func<string, string> Run;              // what a button does: returns the new sentence to show ("" = the notice is finished)
        public long Id;
        public bool Busy;

        public AgentNotice Button(string id, string label) { Buttons.Add(new KeyValuePair<string, string>(id, label)); return this; }
    }

    internal static class AgentBoard
    {
        /// <summary>id, name, what it does - in the order Settings shows them.</summary>
        public static readonly string[][] All = new string[][]
        {
            new string[] { "backup", "Backup", "Plug in a USB drive and it offers to copy what is new in your open folders." },
            new string[] { "phone", "Phone connection", "When your phone cannot reach this PC, it says why." },
            new string[] { "atelier", "Atelier queue", "Makes several videos one after another, while you are in Atelier and the laptop is plugged in." },
            new string[] { "adapt", "Adapting agent", "Reads each picture before Atelier draws it, and sets brushes, light and colour to suit it." },
            new string[] { "colour", "Colour agent", "While Atelier draws, it picks each painting's colours and mixes them the way paint does." },
            new string[] { "beam", "Beam mover", "After photos or videos arrive by Beam, offers to move them into a protected folder." },
            new string[] { "health", "Health check", "Checks Velora once a week. Speaks only when something is wrong." },
            new string[] { "duplicates", "Duplicate spotter", "Says when files you add are exactly the same as ones already in the folder. Deletes nothing." },
            new string[] { "birthday", "Birthdays", "Says that someone in your open folder has a birthday today. No name in the pop-up." }
        };

        private static readonly object gate = new object();
        private static readonly Dictionary<string, AgentNotice> notices = new Dictionary<string, AgentNotice>(StringComparer.Ordinal);
        private static long seq;
        internal static string FileOverride = null;                         // tests only

        private static string FilePath { get { return FileOverride ?? Path.Combine(Program.UserDir, "agents.txt"); } }

        public static bool Known(string id) { foreach (string[] a in All) if (a[0] == id) return true; return false; }

        private static Dictionary<string, string> Read()
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                if (File.Exists(FilePath))
                    foreach (string line in File.ReadAllLines(FilePath)) { int i = line.IndexOf('='); if (i > 0) d[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim(); }
            }
            catch (System.Exception dx) { Diag.Note("AgentBoard", dx); }
            return d;
        }

        private static void Keep(string key, string value)
        {
            lock (gate)
            {
                Dictionary<string, string> d = Read(); d[key] = value;
                StringBuilder sb = new StringBuilder();
                foreach (KeyValuePair<string, string> kv in d) sb.Append(kv.Key).Append('=').Append(kv.Value).Append("\r\n");
                try { Directory.CreateDirectory(Path.GetDirectoryName(FilePath)); File.WriteAllText(FilePath, sb.ToString()); }
                catch (System.Exception dx) { Diag.Note("AgentBoard", dx); }
            }
        }

        /// <summary>Every agent is on until the owner switches it off.</summary>
        public static bool On(string id) { string v; lock (gate) return Known(id) && !(Read().TryGetValue(id, out v) && v == "0"); }

        public static void Set(string id, bool on)
        {
            if (!Known(id)) return;
            Keep(id, on ? "1" : "0");
            if (!on) Clear(id);
        }

        /// <summary>True (and remembered) when this job was last done <paramref name="days"/> or more days ago.</summary>
        public static bool Due(string job, DateTime today, int days)
        {
            string v; DateTime last;
            lock (gate)
            {
                if (Read().TryGetValue("last." + job, out v) && DateTime.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out last)
                    && last <= today.Date && (today.Date - last).TotalDays < days) return false;
                Keep("last." + job, today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                return true;
            }
        }

        /// <summary>One notice per agent: a newer one replaces it. Nothing is taken from an agent that is switched off.</summary>
        public static bool Post(AgentNotice n)
        {
            if (!On(n.Agent)) return false;
            lock (gate) { n.Id = ++seq; notices[n.Agent] = n; return true; }
        }

        public static AgentNotice Get(string id) { lock (gate) { AgentNotice n; return notices.TryGetValue(id, out n) ? n : null; } }
        public static void Clear(string id) { lock (gate) notices.Remove(id); }

        /// <summary>A folder locked: what was said about it goes.</summary>
        public static void ClearFolder(string root)
        {
            lock (gate)
                foreach (string k in new List<string>(notices.Keys))
                    if (string.Equals(notices[k].Folder, root, StringComparison.OrdinalIgnoreCase)) notices.Remove(k);
        }

        internal static void Reset() { lock (gate) { notices.Clear(); seq = 0; } }

        /// <summary>A button of a notice. null = that notice is no longer there.</summary>
        public static string Press(string id, long notice, string button)
        {
            AgentNotice n;
            lock (gate)
            {
                if (!notices.TryGetValue(id ?? "", out n) || n.Id != notice) return null;
                if (button == "dismiss") { notices.Remove(id); return ""; }
                if (n.Busy || n.Run == null || !n.Buttons.Exists(b => b.Key == button)) return null;
                n.Busy = true;
            }
            string said;
            try { said = n.Run(button) ?? ""; }
            catch (System.Exception ex) { Diag.Note("AgentBoard", ex); said = "That did not work: " + ex.Message; }
            lock (gate)
            {
                AgentNotice now;
                if (notices.TryGetValue(id, out now) && now == n)
                {
                    if (said.Length == 0) notices.Remove(id);
                    else { n.Text = said; n.Detail = ""; n.Buttons.Clear(); n.Button("dismiss", "OK"); n.Run = null; n.Busy = false; }
                }
            }
            return said;
        }

        public static string Json()
        {
            StringBuilder sb = new StringBuilder("{\"agents\":[");
            for (int i = 0; i < All.Length; i++)
                sb.Append(i > 0 ? "," : "").Append("{\"id\":").Append(Http.Json(All[i][0])).Append(",\"name\":").Append(Http.Json(All[i][1]))
                  .Append(",\"what\":").Append(Http.Json(All[i][2])).Append(",\"on\":").Append(On(All[i][0]) ? "true" : "false").Append('}');
            sb.Append("],\"notices\":[");
            lock (gate)
            {
                bool first = true;
                foreach (string[] a in All)
                {
                    AgentNotice n;
                    if (!notices.TryGetValue(a[0], out n)) continue;
                    sb.Append(first ? "" : ",").Append("{\"agent\":").Append(Http.Json(n.Agent)).Append(",\"id\":").Append(n.Id)
                      .Append(",\"text\":").Append(Http.Json(n.Text)).Append(",\"detail\":").Append(Http.Json(n.Detail)).Append(",\"busy\":").Append(n.Busy ? "true" : "false").Append(",\"buttons\":[");
                    for (int i = 0; i < n.Buttons.Count; i++) sb.Append(i > 0 ? "," : "").Append("{\"id\":").Append(Http.Json(n.Buttons[i].Key)).Append(",\"label\":").Append(Http.Json(n.Buttons[i].Value)).Append('}');
                    sb.Append("]}");
                    first = false;
                }
            }
            return sb.Append("]}").ToString();
        }
    }
}
