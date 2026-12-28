// SecureFolder - Agent.Helper.cs
// Part of class Agent (split from Agent.cs for readability: the code is unchanged). 
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SecureFolder
{
    internal sealed partial class Agent
    {
        // ---------------- helper connection ----------------
        private void Heartbeat()
        {
            if (exiting) return;
            tick++;
            RefreshSoon();                       // every 2 s: also catches wrong attempts quickly
            AutoLockIdle();
            WatchArrivals();                     // 7.1.1: Activity says what was put into an open folder
            if (RestTick()) return;              // 5.1 battery rest (Agent.Rest.cs): only the folders' security runs
            EnsureServer();                      // the Velora app always finds an answer at 127.0.0.1:<app port>
            EnsurePhone();                       // the phone door (Agent.Phone.cs)
            CloseAbandonedMuse();
            AgentsTick();                        // 7.3.0: the seven agents (Agent.Watchers.cs)
        }

        /// <summary>The gallery closes (and the folder locks) when nobody is looking any more: 40 seconds for a page on the laptop; for a phone,
        /// the folder's own auto-lock time, so stepping into another app for a moment does not lock it (5 minutes when auto-lock is off).</summary>
        private void CloseAbandonedMuse()
        {
            MuseDoor d = muse; Guarded g = museFolder;
            if (d == null || g == null) return;
            int m = g.Info.IdleMinutes >= 0 ? g.Info.IdleMinutes : idleMinutes;
            if (m <= 0) m = 5;
            if (!d.Abandoned(MuseQuiet, TimeSpan.FromMinutes(m))) return;
            CloseMuse("Nobody was looking any more: the page on the PC was closed, Velora was closed on the phone, or a phone stayed away for " + m + " minute" + (m == 1 ? "" : "s") + " (Velora closed, or another app in front).");
        }

        private bool fetching;

        /// <summary>
        /// Asks the helper for the current state on a worker thread and applies the answer on the window thread.
        /// The windows never wait for the helper (which may be busy checking a password or opening a folder).
        /// </summary>
        private void RefreshSoon()
        {
            if (fetching || exiting) return;
            fetching = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                List<FolderInfo> list = null; int idle = 0; string hk = null; bool down = false;
                DateTime asked = DateTime.UtcNow;
                try { Helper.Call("PING"); list = FolderInfo.ListAll(out idle, out hk); }
                catch (HelperUnavailable) { down = true; }
                catch (System.Exception dx) { Diag.Note("Agent.Helper", dx); }
                Post(() =>
                {
                    fetching = false;
                    if (down)
                    {
                        if (!helperDown) { helperDown = true; Notify("The Velora helper is not running, so folders cannot be opened. Restart the PC or reinstall Velora.", ToolTipIcon.Error); }
                        UpdateTray();
                        return;
                    }
                    if (list == null) return;
                    if (helperDown) Notify("Connected to the Velora helper again.", ToolTipIcon.Info);
                    helperDown = false;
                    Apply(list, idle, hk, asked);
                    if (firstRun)
                    {
                        firstRun = false;
                        Post(() => { OfferMaster(); if (guarded.Count == 0) FirstFolder(); });      // 7.0.0: first the one-time offer of a master password, then (fresh install) the first folder
                    }
                });
            });
        }

        private void AutoLockIdle()
        {
            if (helperDown) return;
            // Auto-lock after inactivity: each folder uses its own time, or the default.
            TimeSpan pcIdle = Idle.Time;
            List<string> idled = new List<string>();
            foreach (Guarded g in guarded)
            {
                int m = g.Info.IdleMinutes >= 0 ? g.Info.IdleMinutes : idleMinutes;
                // Velora: someone really using this folder's gallery (on the laptop or a paired phone: touching, scrolling,
                // typing while the page is on screen) is activity too - an open page nobody uses is NOT (it still locks).
                TimeSpan idle = pcIdle;
                MuseDoor d = muse;
                if (d != null && museFolder == g && d.LastActive != DateTime.MinValue) { TimeSpan used = DateTime.UtcNow - d.LastActive; if (used < idle) idle = used; }
                if (!g.Authorized || m <= 0 || idle < TimeSpan.FromMinutes(m)) continue;
                g.Authorized = false;
                monitor.Eject(g.Root);
                g.PromptAfter = DateTime.UtcNow.AddSeconds(1.5);
                TryLock(g);
                idled.Add(g.Info.Name);
                LogEvent(g.Root, "Auto-locked (" + m + " min idle)", "\"" + g.Info.Name + "\" was locked automatically: no keyboard or mouse on the PC and nobody using its gallery (laptop or phone) for " + m + " minute" + (m == 1 ? "" : "s") + ".\nAuto-lock time used: " + (g.Info.IdleMinutes >= 0 ? "this folder's own setting" : "the default") + ".");
            }
            if (idled.Count > 0) Notify("Locked after inactivity: " + string.Join(", ", idled.ToArray()), ToolTipIcon.Info);
        }

        /// <summary>Panic key: lock everything immediately and close any window showing a protected folder.</summary>
        private void PanicLock() { PanicLock(true); }

        private void PanicLock(bool byKey)
        {
            List<string> open = new List<string>();
            foreach (Guarded g in guarded) if (g.Authorized) open.Add(g.Info.Name);
            LockAll(true);
            Notify(byKey ? "Panic key: all folders locked." : "All folders locked.", ToolTipIcon.Info);
            LogEvent(null, byKey ? "Panic key - all locked" : "Locked all (tray menu)",
                (byKey ? "The panic key (" + PanicKey.Describe(hotkeySpec) + ") was pressed." : "\"Lock all now\" was chosen from the tray icon.")
                + " Every protected folder was locked and any window showing one was closed.\nOpen at that moment: " + (open.Count > 0 ? string.Join(", ", open.ToArray()) : "none"));
        }

        /// <summary>Adds an entry to the activity log (kept by the helper). Never blocks the app.</summary>
        private static void LogEvent(string folderPath, string text) { LogEvent(folderPath, text, ""); }

        /// <summary>Adds a line to the activity log: a short text for the list and the full explanation shown when clicked.</summary>
        private static void LogEvent(string folderPath, string text, string detail)
        {
            string p = folderPath ?? "";
            ThreadPool.QueueUserWorkItem(_ => { try { Helper.Call("LOGEVENT", p, text, detail ?? ""); } catch (System.Exception dx) { Diag.Note("Agent.Helper", dx); } });
        }

        private static string Size(long b)
        {
            if (b < 1024) return b + " bytes";
            if (b < 1024 * 1024) return (b / 1024.0).ToString("0.#") + " KB";
            if (b < 1024L * 1024 * 1024) return (b / (1024.0 * 1024)).ToString("0.#") + " MB";
            return (b / (1024.0 * 1024 * 1024)).ToString("0.##") + " GB";
        }

        /// <summary>
        /// The file list for a log entry: every file with its size; folders are listed with every file inside them
        /// (up to 400 lines). Each pair is (name to show, where the item is right now).
        /// </summary>
        private static string DescribeItems(List<KeyValuePair<string, string>> items)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            int lines = 0, files = 0; long total = 0;
            foreach (KeyValuePair<string, string> kv in items)
            {
                try
                {
                    if (File.Exists(kv.Value))
                    {
                        long len = new FileInfo(kv.Value).Length; files++; total += len;
                        if (lines++ < 400) sb.Append("  - ").Append(kv.Key).Append("   (").Append(Size(len)).Append(")\n");
                    }
                    else if (Directory.Exists(kv.Value))
                    {
                        List<FileInfo> inside = new List<FileInfo>();
                        try { inside.AddRange(new DirectoryInfo(kv.Value).GetFiles("*", SearchOption.AllDirectories)); } catch (System.Exception dx) { Diag.Note("Agent.Helper", dx); }
                        long sum = 0; foreach (FileInfo fi in inside) sum += fi.Length;
                        files += inside.Count; total += sum;
                        if (lines++ < 400) sb.Append("  - ").Append(kv.Key).Append("\\   (folder: ").Append(inside.Count).Append(inside.Count == 1 ? " file, " : " files, ").Append(Size(sum)).Append(")\n");
                        string baseDir = kv.Value.TrimEnd('\\');
                        foreach (FileInfo fi in inside)
                            if (lines++ < 400) sb.Append("        ").Append(kv.Key).Append('\\').Append(fi.FullName.Substring(baseDir.Length + 1)).Append("   (").Append(Size(fi.Length)).Append(")\n");
                    }
                    else if (lines++ < 400) sb.Append("  - ").Append(kv.Key).Append("   (no longer there)\n");
                }
                catch (System.Exception dx) { Diag.Note("Agent.Helper", dx); }
            }
            if (lines > 400) sb.Append("  ... and ").Append(lines - 400).Append(" more\n");
            return "Total: " + files + (files == 1 ? " file, " : " files, ") + Size(total) + "\n" + sb.ToString();
        }

        public string Hotkey { get { return hotkeySpec; } }

        public void OpenFolder(FolderInfo f)
        {
            try { Process.Start("explorer.exe", "\"" + f.FolderPath + "\""); } catch (System.Exception dx) { Diag.Note("Agent.Helper", dx); }
        }

        public void LockFolder(FolderInfo f)
        {
            Guarded g = guarded.Find(x => x.Root.Equals(f.FolderPath, StringComparison.OrdinalIgnoreCase));
            if (g == null) return;
            g.Authorized = false;
            monitor.Eject(g.Root);
            g.PromptAfter = DateTime.UtcNow.AddSeconds(1.5);
            TryLock(g);
            Refresh();
        }

        public void LockEverything() { PanicLock(false); Refresh(); }

        /// <summary>Dashboard "Browse &amp; search": asks the Open password if it is locked, then opens the browser window.</summary>
        public void Browse(FolderInfo f)
        {
            Guarded g = guarded.Find(x => x.Root.Equals(f.FolderPath, StringComparison.OrdinalIgnoreCase));
            if (g == null || g.Missing) return;
            Form open = g.BrowserForm;
            if (open != null) { try { open.BeginInvoke((Action)(() => { if (open.WindowState == FormWindowState.Minimized) open.WindowState = FormWindowState.Normal; Theme.ForceForeground(open); })); } catch (System.Exception dx) { Diag.Note("Agent.Helper", dx); } return; }
            if (g.BrowserOpen) return;                                  // starting up
            if (g.Authorized) { OpenBrowser(g); return; }
            if (activeDialog != null)
            {
                try { Theme.ForceForeground(activeDialog); } catch (System.Exception dx) { Diag.Note("Agent.Helper", dx); }
                Notify("Answer the Velora window that is already open first.", ToolTipIcon.Info);
                return;
            }
            g.BrowseWanted = true;
            try { AskToEnter(g, true); }
            finally { g.BrowseWanted = false; }
        }

        /// <summary>Opens the browser window on its own thread (like the dashboard). While it is open the folder counts as in use.</summary>
        private void OpenBrowser(Guarded g)
        {
            if (g.BrowserOpen) return;
            g.BrowserOpen = true;
            g.LastInside = DateTime.UtcNow;
            string root = g.Root, name = g.Info.Name;
            Thread t = new Thread(() =>
            {
                try
                {
                    using (BrowseForm b = new BrowseForm(root, name))
                    {
                        g.BrowserForm = b;
                        Application.Run(b);
                    }
                }
                catch (Exception ex) { Program.Trace("browser failed: " + ex); }
                finally
                {
                    g.BrowserForm = null;
                    Post(() => { g.BrowserOpen = false; g.LastInside = DateTime.UtcNow; });   // leaving it locks as usual (unless Explorer is still inside)
                }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Name = "Browser";
            t.Start();
            LogEvent(g.Root, "Opened in Browse & search", "\"" + name + "\" was opened in the dashboard's Browse & search window.\nFolder: " + root);
        }
    }
}
