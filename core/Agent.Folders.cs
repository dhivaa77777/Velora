// SecureFolder - Agent.Folders.cs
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
        // ---------------- folder state from the helper ----------------
        private static void CloseBrowser(Guarded g)
        {
            Form b = g.BrowserForm;
            if (b == null) return;
            try { b.BeginInvoke((Action)(() => b.Close())); } catch (System.Exception dx) { Diag.Note("Agent.Folders", dx); }
        }
        public bool HotkeyFree(string spec) { return panic.IsFree(spec); }

        public List<FolderInfo> Folders { get { return guarded.ConvertAll(g => g.Info); } }
        public int IdleMinutes { get { return idleMinutes; } }

        /// <summary>Gets the current state from the helper and applies it now (used right after an action).</summary>
        public void Refresh()
        {
            List<FolderInfo> list;
            string hk; int idle;
            DateTime asked = DateTime.UtcNow;
            try { list = FolderInfo.ListAll(out idle, out hk); }
            catch { return; }
            Apply(list, idle, hk, asked);
        }

        /// <summary>What the dashboard shows (its own thread reads this; the list is replaced, never changed).</summary>
        private volatile List<FolderInfo> snapshot = new List<FolderInfo>();
        /// <summary>5.0.3: true once the helper has answered at least once. Before that the list above is EMPTY because it is not
        /// known yet - not because nothing is protected (music must then read nothing; review problem 2).</summary>
        private volatile bool folderListKnown;

        /// <param name="asked">When the helper was asked: an answer older than a folder's opening says nothing about it.</param>
        private void Apply(List<FolderInfo> list, int idle, string hk, DateTime asked)
        {
            idleMinutes = idle;
            if (hk != hotkeySpec)
            {
                hotkeySpec = hk;
                if (panic.Set(hk)) hotkeyWarned = false;
                else if (!hotkeyWarned)
                {
                    hotkeyWarned = true;
                    Notify("The panic key " + PanicKey.Describe(hk) + " is being used by another program. Choose another one in Settings.", ToolTipIcon.Warning);
                }
            }
            foreach (Guarded g in new List<Guarded>(guarded))
                if (!list.Exists(f => f.FolderPath.Equals(g.Root, StringComparison.OrdinalIgnoreCase))) StopGuard(g);
            foreach (FolderInfo f in list)
            {
                Guarded g = guarded.Find(x => x.Root.Equals(f.FolderPath, StringComparison.OrdinalIgnoreCase));
                if (g == null) { g = StartGuard(f); g.SeenTamper = f.TamperTicks; g.SeenFailures = f.Failures; }   // an existing lockout never re-locks Windows (e.g. after signing in again)
                g.Info = f;
                if (g.Missing != f.Missing)
                {
                    g.Missing = f.Missing;
                    if (!f.Missing && g.Paste == null) AttachPasteGuard(g);
                    if (f.Missing) Notify("Protected folder not found:\n" + f.FolderPath, ToolTipIcon.Warning);
                }
                if (!f.Unlocked && g.Authorized && g.AuthorizedAt < asked) g.Authorized = false;   // the helper locked it (e.g. watchdog)
                // Open in the helper but not opened by you here (e.g. an opening that finished after you left): lock it.
                if (f.Unlocked && !g.Authorized && entryFolder != g && !g.Missing && asked > g.AuthorizedAt && DateTime.UtcNow >= g.NextLockRetry)
                {
                    g.NextLockRetry = DateTime.UtcNow.AddSeconds(3);
                    TryLock(g);
                }
                if (f.AlertCount > g.SeenAlerts && f.AlertCount >= 3)
                    Notify("WARNING: " + f.AlertCount + " wrong password attempts on \"" + f.Name + "\" (last at "
                        + new DateTime(f.AlertLastTicks, DateTimeKind.Utc).ToLocalTime().ToString("t") + "). Someone may be trying to get in.", ToolTipIcon.Warning);
                g.SeenAlerts = f.AlertCount;
                // 3rd wrong attempt: lock Windows (like Win+L) - whoever made them, wherever from. Once per lockout.
                if (FolderInfo.PcLock && f.Failures >= FolderConfig.MaxTries && f.Failures > g.SeenFailures)
                {
                    string why = f.Failures + " wrong attempts in a row on \"" + f.Name + "\"";
                    LogEvent(f.FolderPath, "WINDOWS LOCKED (3 wrong)", "Windows was locked (like Win+L) because of " + why + ". The folder is locked out for 1 hour; getting back into Windows needs your Windows password or PIN.");
                    lockWindowsPending = why;
                }
                g.SeenFailures = f.Failures;
                if (f.TamperTicks > g.SeenTamper)
                {
                    g.SeenTamper = f.TamperTicks;
                    Notify("Someone tried to change the protection of \"" + f.Name + "\" at " + new DateTime(f.TamperTicks, DateTimeKind.Utc).ToLocalTime().ToString("t")
                        + ". It was restored automatically.", ToolTipIcon.Warning);
                }
            }
            snapshot = guarded.ConvertAll(x => x.Info);
            folderListKnown = true;
            UpdateTray();
            if (lockWindowsPending != null)
            {
                string why = lockWindowsPending;
                lockWindowsPending = null;
                if (entryPrompt != null) { entryPrompt.DialogResult = DialogResult.Abort; entryPrompt.Close(); }
                LockAll(true);
                WindowsLock.Now(why);
            }
        }

        private string lockWindowsPending;

        private Guarded StartGuard(FolderInfo f)
        {
            Guarded g = new Guarded();
            g.Info = f;
            g.Vault = new Vault(f.FolderPath);
            g.Missing = f.Missing;
            guarded.Add(g);
            if (!f.Missing) AttachPasteGuard(g);
            return g;
        }

        private void AttachPasteGuard(Guarded g)
        {
            if (!OneLock.CopyPasteGuards) { OneLock.ReleaseHeld(g.Root); return; }   // no paste guard: leftovers go back, never deleted
            try
            {
                g.Paste = new PasteGuard(g.Vault);
                g.Paste.Batch += items => Post(() => OnNewItems(g, items));
                g.Paste.Start();
            }
            catch { g.Paste = null; }
        }

        private void StopGuard(Guarded g)
        {
            StopArrivals(g);
            if (g.Paste != null) { g.Paste.Dispose(); g.Paste = null; }
            if (museFolder == g) CloseMuse("The folder is no longer protected.");
            foreach (Approval a in approvals) if (a.G == g && a.Done != null) a.Done(false);
            approvals.RemoveAll(a => a.G == g);
            guarded.Remove(g);
        }

        private bool IsHoldingPath(string path)
        {
            foreach (Guarded g in guarded) if (g.Paste != null && g.Paste.Hold.Contains(path)) return true;
            foreach (HoldingArea h in outboxes.Values) if (h != null && h.Contains(path)) return true;
            return false;
        }

        private void FirstFolder()
        {
            if (activeDialog != null || guarded.Count > 0) return;
            using (AddFolderForm a = new AddFolderForm(Folders))
            {
                if (ShowDialog(a) == DialogResult.OK)
                {
                    Refresh();
                    NoteForm.Tell(null, "Velora", Glyph.Lock, "\"" + guarded[guarded.Count - 1].Info.Name + "\" is now protected",
                        "Opening it (Explorer, a Save / Open box or Velora) asks for its password - the only password it has.\n\n" +
                        "While it is open you copy, paste and save in it like any normal folder.\n\n" +
                        "Everything locks when you leave, after " + idleMinutes + " idle minutes, on Win+L and at sign-out.\n\n" +
                        "More folders and settings: double-click the lock icon in the taskbar tray.");
                }
            }
        }

        public string RemoveFolder(FolderInfo f, string openPw)
        {
            Guarded g = guarded.Find(x => x.Root.Equals(f.FolderPath, StringComparison.OrdinalIgnoreCase));
            if (g != null && g.Paste != null) { g.Paste.Dispose(); g.Paste = null; }   // restoring is not a "paste"
            string r = Helper.Try("REMOVE", f.FolderPath, openPw);
            if (r != null) { if (g != null && !g.Missing) AttachPasteGuard(g); return r; }
            if (g != null) StopGuard(g);
            OneLock.CleanupAfterRemove(f.FolderPath);                           // 4.2: a fully normal folder again (no hidden leftovers)
            try { GalleryChoice.Forget(Http.FolderId(f.FolderPath)); } catch (Exception ex) { Program.Trace("gallery folders: forget failed (" + ex.Message + ")"); }   // 5.1.1: no trace left
            Refresh();
            snapshot = guarded.ConvertAll(x => x.Info);
            return null;
        }

        public void RunUninstaller()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe",
                    "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(Program.AppRoot, "uninstall.ps1") + "\"");
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex) { NoteForm.Tell(null, "Velora", Glyph.Shield, "Uninstall did not start", "Uninstall was cancelled or failed: " + ex.Message); }
        }

        private void Post(Action a)
        {
            if (exiting) return;
            try { ui.BeginInvoke(a); } catch (System.Exception dx) { Diag.Note("Agent.Folders", dx); }
        }
    }
}
