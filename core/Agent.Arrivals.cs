// Velora - part of class Agent (7.1.1): Activity says what was put into an open folder (ArrivalLog.cs does the listening).
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace SecureFolder
{
    internal sealed partial class Agent
    {
        /// <summary>Called by the heartbeat: listens on every folder that is open, writes what has settled, stops when a folder closes.</summary>
        private void WatchArrivals()
        {
            foreach (Guarded g in guarded)
            {
                bool want = g.Authorized && !g.Missing && !g.LockPending;
                if (!want) { StopArrivals(g); continue; }
                if (g.Arrivals == null)
                {
                    if (!Directory.Exists(g.Root)) continue;
                    ArrivalLog a = new ArrivalLog(g.Root);
                    if (a.Start()) g.Arrivals = a;
                    continue;
                }
                List<string> added = g.Arrivals.Take(DateTime.UtcNow, false);
                WriteArrivals(g, added, false);
                AgentDuplicates(g, added);
            }
        }

        /// <summary>The folder is closing: write what is still waiting (now, while the files are still there) and stop listening.</summary>
        private void StopArrivals(Guarded g)
        {
            ArrivalLog a = g.Arrivals;
            if (a == null) return;
            g.Arrivals = null;
            a.Dispose();
            WriteArrivals(g, a.Take(DateTime.UtcNow, true), true);
        }

        private readonly CopyNote copies = new CopyNote();

        /// <summary>7.3.0: Copy or Cut of items in an open folder is written down. The clipboard is only read, never cleared or changed,
        /// and it is not even read while every folder is locked.</summary>
        private void NoteCopy()
        {
            if (exiting || !guarded.Exists(x => x.Authorized && !x.Missing)) return;
            bool cut;
            List<string> files = ClipboardGuard.ReadFiles(out cut);
            if (files == null || files.Count == 0 || !copies.Fresh(files, cut, DateTime.UtcNow)) return;
            foreach (Guarded g in guarded)
            {
                if (!g.Authorized || g.Missing) continue;
                List<string> mine = CopyNote.Inside(g.Root, files);
                if (mine.Count > 0) WriteCopy(g.Root, g.Info.Name, mine, cut);
            }
        }

        private static void WriteCopy(string root, string name, List<string> paths, bool cut)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    string baseDir = root.TrimEnd('\\');
                    List<KeyValuePair<string, string>> list = paths.ConvertAll(p => new KeyValuePair<string, string>(p.Length > baseDir.Length + 1 ? p.Substring(baseDir.Length + 1) : name, p));
                    string n = paths.Count == 1 ? "1 item" : paths.Count + " items";
                    LogEvent(root, n + (cut ? " cut" : " copied"), n + (cut ? " cut (Ctrl+X)" : " copied (Ctrl+C)") + " from \"" + name + "\" while it was open. From the clipboard they can be pasted anywhere.\nFrom: "
                        + root + "\n\n" + DescribeItems(list));
                }
                catch (System.Exception dx) { Diag.Note("Agent.Arrivals", dx); }
            });
        }

        private void WriteArrivals(Guarded g, List<string> paths, bool now)
        {
            if (paths.Count == 0) return;
            string root = g.Root, name = g.Info.Name;
            WaitCallback write = _ =>
            {
                try
                {
                    string baseDir = root.TrimEnd('\\');
                    List<KeyValuePair<string, string>> list = paths.ConvertAll(p => new KeyValuePair<string, string>(p.Substring(baseDir.Length + 1), p));
                    string n = paths.Count == 1 ? "1 item" : paths.Count + " items";
                    LogEvent(root, n + " added", n + " added to \"" + name + "\" while it was open (pasted, moved, saved or downloaded into it).\nInto: " + root + "\n\n" + DescribeItems(list));
                }
                catch (System.Exception dx) { Diag.Note("Agent.Arrivals", dx); }
            };
            if (now) write(null); else ThreadPool.QueueUserWorkItem(write);
        }
    }
}
