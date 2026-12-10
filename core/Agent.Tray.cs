// SecureFolder - Agent.Tray.cs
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
        // ---------------- tray ----------------
        private void BuildMenu()
        {
            ContextMenuStrip m = tray.ContextMenuStrip;
            m.Items.Clear();
            ToolStripMenuItem open = new ToolStripMenuItem("Open Velora", null, (s, e) => OpenVeloraWindow("#/home"));
            open.Font = new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold);
            m.Items.Add(open);
            if (Resting) { open.Enabled = false; m.Items.Add(new ToolStripMenuItem("Resting: battery low and not charging - plug in") { Enabled = false }); }   // 5.1 battery rest
            if (helperDown) m.Items.Add(new ToolStripMenuItem("Helper not running") { Enabled = false });
            if (guarded.Count > 0) m.Items.Add(new ToolStripSeparator());
            foreach (Guarded g in guarded)
            {
                string state = g.Missing ? "not found" : (g.Authorized ? "open" : (g.LockPending ? "locking..."
                    : (g.Info.Securing.Length > 0 ? "locked, securing " + g.Info.Securing : "locked")));
                Guarded gg = g;
                string id = Http.FolderId(g.Root);
                ToolStripMenuItem it = new ToolStripMenuItem(g.Info.Name + "  -  " + state);
                it.Image = (g.Authorized ? openIcon : lockedIcon).ToBitmap();
                if (!g.Missing)
                {
                    it.DropDownItems.Add("Open in the gallery" + (g.MuseOpen ? "  (open)" : ""), null, (s, e) => Post(() => OpenMuse(gg.Info)));
                    it.DropDownItems.Add("Open in File Explorer", null, (s, e) => { try { Process.Start("explorer.exe", "\"" + gg.Root + "\""); } catch (System.Exception dx) { Diag.Note("Agent.Tray", dx); } });
                    if (g.Authorized) it.DropDownItems.Add("Lock now", null, (s, e) => Post(() => LockFolder(gg.Info)));
                }
                it.DropDownItems.Add("Folder page...", null, (s, e) => OpenVeloraWindow("#/vault/" + id));
                m.Items.Add(it);
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Lock all now" + (hotkeySpec.Length > 0 ? "   (" + PanicKey.Describe(hotkeySpec) + ")" : ""), null, (s, e) => PanicLock(false));
            m.Items.Add("Settings...", null, (s, e) => OpenVeloraWindow("#/settings"));
        }

        /// <summary>The tray's double-click and "Settings": Velora's own window (the old dashboard's place).</summary>
        private void ShowSettings() { OpenVeloraWindow("#/home"); }

        /// <summary>
        /// What the dashboard (on its own thread) may ask of the app. Reads come from the latest snapshot; actions
        /// run on the app's own thread, which keeps all the folder guards on one thread as before.
        /// </summary>
        private sealed class DashHost : IFolderHost
        {
            private readonly Agent a;
            public DashHost(Agent agent) { a = agent; }

            private void On(Action f) { a.ui.Invoke(f); }
            private T On<T>(Func<T> f) { return (T)a.ui.Invoke(f); }

            public List<FolderInfo> Folders { get { return a.snapshot; } }
            public int IdleMinutes { get { return a.idleMinutes; } }
            public string Hotkey { get { return a.hotkeySpec ?? ""; } }
            public void Refresh() { On(a.Refresh); }
            public string RemoveFolder(FolderInfo f, string openPw) { return On(() => a.RemoveFolder(f, openPw)); }
            public void RunUninstaller() { a.RunUninstaller(); }
            public bool HotkeyFree(string spec) { return On(() => a.HotkeyFree(spec)); }
            public void OpenFolder(FolderInfo f) { a.OpenFolder(f); }
            public void LockFolder(FolderInfo f) { On(() => a.LockFolder(f)); }
            public void LockEverything() { On(a.LockEverything); }
            // Not waited for: the password window it may show belongs to the app, and the dashboard stays usable meanwhile.
            public void Browse(FolderInfo f) { try { a.ui.BeginInvoke((Action)(() => a.Browse(f))); } catch (System.Exception dx) { Diag.Note("Agent.Tray", dx); } }
            public void OpenMuse(FolderInfo f) { try { a.ui.BeginInvoke((Action)(() => a.OpenMuse(f))); } catch (System.Exception dx) { Diag.Note("Agent.Tray", dx); } }
            public bool MuseOpen(FolderInfo f) { Guarded m = a.museFolder; return m != null && m.Root.Equals(f.FolderPath, StringComparison.OrdinalIgnoreCase); }
        }

        public bool MuseOpen(FolderInfo f) { Guarded m = museFolder; return m != null && m.Root.Equals(f.FolderPath, StringComparison.OrdinalIgnoreCase); }

        public void OpenSettingsSoon()
        {
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 1500;
            t.Tick += (s, e) => { t.Stop(); t.Dispose(); if (guarded.Count > 0) ShowSettings(); };
            t.Start();
        }

        // ---------------- helpers ----------------
        private DialogResult ShowDialog(Form f)
        {
            activeDialog = f;
            Program.Trace("show " + f.GetType().Name + " '" + f.Text + "'");
            try { DialogResult r = f.ShowDialog(); Program.Trace("closed " + f.GetType().Name + " " + r); return r; }
            finally { activeDialog = null; }
        }

        private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if ((e.Reason == SessionSwitchReason.SessionLock && ProtectOptions.On("lockscreen")) || e.Reason == SessionSwitchReason.ConsoleDisconnect || e.Reason == SessionSwitchReason.RemoteDisconnect)   // 6.0: Lock on Windows lock is a switch (default on)
                Post(() => LockAll(false));
        }

        private void UpdateTray()
        {
            int open = guarded.FindAll(g => g.Authorized).Count;
            tray.Icon = open > 0 ? openIcon : lockedIcon;
            string tip = helperDown ? "Velora: helper not running"
                : "Velora: " + guarded.Count + " folder" + (guarded.Count == 1 ? "" : "s") + (open > 0 ? ", " + open + " unlocked" : ", all locked");
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            ChangedIfDifferent();                                          // open Velora pages refresh at once - but ONLY when something they show changed
        }

        private void Notify(string text, ToolTipIcon icon) { Notify(text, icon, null); }

        /// <summary>A tray message. With a route ("#/devices") a click on the message opens Velora's window at that page.</summary>
        private void Notify(string text, ToolTipIcon icon, string route)
        {
            balloonRoute = route;
            try { tray.ShowBalloonTip(6000, "Velora", text, icon); } catch (System.Exception dx) { Diag.Note("Agent.Tray", dx); }
        }

        private volatile string balloonRoute;

        private void StartSettingsListener()
        {
            Thread t = new Thread(() =>
            {
                using (EventWaitHandle ev = new EventWaitHandle(false, EventResetMode.AutoReset, Program.SettingsEventName))
                    while (!exiting) if (ev.WaitOne(1000)) Post(ShowSettings);
            });
            t.IsBackground = true;
            t.Start();
        }
    }
}
