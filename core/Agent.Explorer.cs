// SecureFolder - Agent.Explorer.cs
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
        // ---------------- Explorer tabs and Save/Open boxes ----------------
        private void OnPoll(List<string> tabs, Dictionary<IntPtr, string> dialogs)
        {
            if (exiting) return;
            if (drops != null) drops.Update(tabs);                 // only with the old copy-out / paste-in guards (off since 4.2)
            DateTime now = DateTime.UtcNow;
            Guarded ask = null;
            foreach (Guarded g in guarded)
            {
                if (g.Missing) continue;
                g.Tabs = tabs.FindAll(t => PathCanon.IsInside(t, g.Root));
                g.Dialogs = new List<IntPtr>();
                foreach (KeyValuePair<IntPtr, string> d in dialogs)
                    if (PathCanon.IsInside(d.Value, g.Root)) g.Dialogs.Add(d.Key);
                g.Declined.IntersectWith(g.Dialogs);
                bool wantsIn = g.Tabs.Count > 0 || g.Dialogs.Exists(h => !g.Declined.Contains(h));
                // Being inside = an Explorer tab (or a search in it), a Save/Open box, or the dashboard's browser.
                if (g.Tabs.Count > 0 || g.Dialogs.Count > 0 || g.InUseByApp)
                {
                    g.LastInside = now;
                    if (wantsIn && !g.Authorized && activeDialog == null && now >= g.PromptAfter && ask == null && !helperDown) ask = g;
                }
                else
                {
                    if (entryPrompt != null && entryFolder == g && !g.InUseByApp) { entryPrompt.DialogResult = DialogResult.Abort; entryPrompt.Close(); }
                    if (g.Authorized && now - g.LastInside > LeaveGrace)
                    {
                        g.Authorized = false;
                        TryLock(g);
                    }
                }
                if (!g.Authorized && g.LockPending && now >= g.NextLockRetry) TryLock(g);
            }
            if (ask != null) AskToEnter(ask);
        }

        private void AskToEnter(Guarded g) { AskToEnter(g, false); }

        private void AskToEnter(Guarded g, bool browse) { AskToEnter(g, browse, false); }

        private void AskToEnter(Guarded g, bool browse, bool openMuse)
        {
            string why = openMuse ? "Enter the Open password to open this folder in Muse (your browser, this PC only)."
                : browse ? "Enter the Open password to browse and search this folder."
                : g.Tabs.Count > 0 ? "Enter the Open password for this folder."
                : "A Save / Open box is showing this folder. Enter the Open password to use it.";
            DateTime until = new DateTime(g.Info.LockedUntilTicks, DateTimeKind.Utc);
            if (until > DateTime.UtcNow)
                why = "LOCKED OUT after " + FolderConfig.MaxTries + " wrong attempts. No password is accepted until " + until.ToLocalTime().ToString("t") + ".";
            else why += " You have " + (FolderConfig.MaxTries - Math.Min(g.Info.Failures, FolderConfig.MaxTries - 1)) + " attempt" + (FolderConfig.MaxTries - g.Info.Failures == 1 ? "" : "s") + ".";
            Guarded target = g;
            using (PasswordForm f = new PasswordForm("Velora", Glyph.Lock, "\"" + g.Info.Name + "\" is locked", why, null,
                new string[] { "Open password" }, "Unlock", "Cancel", null,
                v => Unlock(target, v[0]),
                g.Info.RecoveryEnabled ? (Action)(() => RecoveryForm.Run(null, target.Info, PwKind.Open)) : null))
            {
                entryPrompt = f; entryFolder = g;
                DialogResult r = ShowDialog(f);
                entryPrompt = null; entryFolder = null;
                if (r == DialogResult.OK && f.AbortRequested)
                {
                    // Opened, but meanwhile you left the folder / pressed Win+L / the panic key: lock it again at once.
                    g.Authorized = false;
                    monitor.Eject(g.Root);
                    g.PromptAfter = DateTime.UtcNow.AddSeconds(1.5);
                    TryLock(g);
                }
                else if (r == DialogResult.OK)
                {
                    g.Authorized = true;
                    g.LastInside = DateTime.UtcNow;
                    g.LockPending = false;
                    monitor.Refresh(g.Root);
                    if (browse) OpenBrowser(g);
                    if (openMuse) StartMuse(g);
                }
                else
                {
                    monitor.Eject(g.Root);
                    foreach (IntPtr d in g.Dialogs) g.Declined.Add(d);
                    g.PromptAfter = DateTime.UtcNow.AddSeconds(1.5);
                }
            }
            UpdateTray();
            ProcessApprovals();
        }

        private string Unlock(Guarded g, string pw)
        {
            PasteGuard pg = g.Paste;
            try
            {
                // May take a while for an encrypted or hardened folder - the window stays responsive meanwhile.
                // Reply: intruder report (2 fields), then the paths of the items that came back.
                string[] reply = Helper.Call("UNLOCK", g.Root, pw);          // runs on the password window's worker thread
                string[] restored = new string[Math.Max(0, reply.Length - 2)];
                Array.Copy(reply, Math.Min(2, reply.Length), restored, 0, restored.Length);
                Program.Trace("unlocked, restored: " + string.Join(" | ", restored));
                // Each restored item causes exactly one "added" event; mark each as ours (one-shot).
                if (pg != null) foreach (string p in restored) pg.Ignore(p);
                // Intruder report: wrong attempts made while you were away.
                try
                {
                    int n = int.Parse(reply[0]);
                    if (n > 0)
                    {
                        string when = new DateTime(long.Parse(reply[1]), DateTimeKind.Utc).ToLocalTime().ToString("g");
                        string name = g.Info.Name;
                        Post(() => NoteForm.Tell(null, "Velora - intruder alert", Glyph.Shield, "Wrong passwords while it was locked",
                            "While \"" + name + "\" was locked, " + n + " wrong password or answer attempt" + (n == 1 ? " was" : "s were")
                            + " made (the last one at " + when + ").\n\nActivity in Velora shows the details."));
                    }
                    Post(() => g.SeenAlerts = 0);
                }
                catch (System.Exception dx) { Diag.Note("Agent.Explorer", dx); }
                return null;
            }
            catch (HelperError e) { Post(RefreshSoon); return e.Message; }
            catch (HelperUnavailable e) { return e.Message; }
        }

        private void TryLock(Guarded g)
        {
            if (g.Missing) return;
            StopArrivals(g);                                   // 7.1.1: write down what arrived while the files are still there
            CloseBrowser(g);                                   // a locked folder cannot stay open in the browser
            g.BrowseWanted = false;
            if (museFolder == g) CloseMuse("The folder was locked (left, Lock now, auto-lock, Win+L, sleep or the panic key).");   // ...nor in Muse
            if (g.Paste != null) { try { g.Paste.HoldNow(); } catch (System.Exception dx) { Diag.Note("Agent.Explorer", dx); } }   // nothing unapproved may be locked in
            try
            {
                string[] failed = Helper.Call("LOCK", g.Root);
                g.LockPending = failed.Length > 0;
                if (g.LockPending)
                {
                    g.NextLockRetry = DateTime.UtcNow.AddSeconds(3);
                    if (DateTime.UtcNow - g.LastBusyNotice > TimeSpan.FromSeconds(45))
                    {
                        g.LastBusyNotice = DateTime.UtcNow;
                        Notify("Can't finish locking \"" + g.Info.Name + "\" - \"" + failed[0] + "\"" + (failed.Length > 1 ? " and " + (failed.Length - 1) + " more are" : " is")
                            + " open in another program. Close it and the folder will lock automatically.", ToolTipIcon.Warning);
                    }
                }
                else RecentCleaner.CleanAsync(g.Root);
            }
            catch (Exception ex)
            {
                g.LockPending = true; g.NextLockRetry = DateTime.UtcNow.AddSeconds(5);
                if (!(ex is HelperUnavailable)) Notify("Locking \"" + g.Info.Name + "\" failed: " + ex.Message, ToolTipIcon.Error);
            }
            UpdateTray();
        }

        private void LockAll(bool eject)
        {
            if (entryPrompt != null) { entryPrompt.DialogResult = DialogResult.Abort; entryPrompt.Close(); }
            foreach (Guarded g in guarded)
            {
                g.Authorized = false;
                if (eject) monitor.Eject(g.Root);
                g.PromptAfter = DateTime.UtcNow.AddSeconds(eject ? 1.5 : 0);
                TryLock(g);
            }
        }
    }
}
