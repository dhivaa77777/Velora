// Velora - Agent.PhoneOpen.cs (4.4, gap 51): opening a folder with its password typed ON A PAIRED PHONE.
// Everything about WHO may do this is decided in the server (Server.cs PhoneUnlock: paired phone, its switch, shared folder,
// try limits). This file is the agent's half: it makes the opening behave EXACTLY like the one started from the PC:
//   * the password is checked by the helper (the same UNLOCK command, the same lockout: 3 wrong = locked 1 hour and Windows
//     locked, whoever typed them) - the helper also writes "typed on the phone X" into the folder's sealed activity log
//   * the opened folder is marked as open the way AskToEnter does it (Authorized, LastInside, monitor.Refresh), and its
//     gallery is plugged in - but NO window opens on the PC (nobody is there to look at it)
//   * while it is being opened nothing on the PC re-locks it or asks for it a second time ("entryFolder" + "MuseWanted")
//   * the PC window thread is never held while the helper works (a big hardened folder takes seconds)
//   * a wrong password shows no window and no message box on the PC; the PC only gets a tray notice
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace SecureFolder
{
    internal sealed partial class Agent
    {
        private int phoneOpening;                      // 1 while a password typed on a phone is being checked (one at a time)
        private bool quietOpen;                        // StartMuse: do not open Velora's window on this PC

        PhoneOpenResult IVeloraHost.PhoneOpen(string folderId, string password, string phoneName)
        {
            if (Interlocked.CompareExchange(ref phoneOpening, 1, 0) != 0)
                return PhoneOpenResult.Of("busy", "A folder is already being opened. Try again in a moment.");
            try
            {
                // 1. on the window thread: may it start? (and mark the folder "being opened by Velora")
                Guarded g = null;
                PhoneOpenResult done = OnUi(() => BeginPhoneOpen(folderId, phoneName, out g));
                if (done != null) return done;
                // 2. here, NOT on the window thread: the helper checks the password and restores the folder (can take seconds)
                string[] reply = null; string error = null;
                try { reply = Helper.Call("UNLOCK", g.Root, password, "phone:" + phoneName); }
                catch (HelperError e) { error = e.Message; }
                catch (HelperUnavailable e) { error = e.Message; }
                catch (Exception e) { error = "Velora could not open it: " + e.Message; }
                password = null;
                // 3. back on the window thread: finish exactly as the PC's own opening does
                return OnUi(() => FinishPhoneOpen(g, phoneName, reply, error));
            }
            finally { Interlocked.Exchange(ref phoneOpening, 0); }
        }

        private PhoneOpenResult BeginPhoneOpen(string folderId, string phoneName, out Guarded found)
        {
            found = null;
            if (exiting) return PhoneOpenResult.Of("error", "Velora is closing.");
            if (helperDown) return PhoneOpenResult.Of("error", "Velora's helper is not running on the laptop, so no folder can be opened. Restart the laptop.");
            Guarded g = ById(folderId);
            if (g == null || g.Missing) return PhoneOpenResult.Of("error", "That folder is not available.");
            if (g.Authorized) { OpenQuietly(g); return PhoneOpenResult.Of("allowed", ""); }         // already open: nothing to type, just show it
            if (g.MuseWanted || g.BrowseWanted || entryFolder != null || activeDialog != null || pendingPrompt != null || actionRunning)
                return PhoneOpenResult.Of("busy", "Velora on the laptop is asking something on its screen. Try again in a moment.");
            DateTime until = new DateTime(g.Info.LockedUntilTicks, DateTimeKind.Utc);
            if (until > DateTime.UtcNow) return LockedOut(until);
            entryFolder = g; g.MuseWanted = true;       // "being opened by Velora": the PC neither re-locks it nor asks for it too
            found = g;
            return null;
        }

        private PhoneOpenResult FinishPhoneOpen(Guarded g, string phoneName, string[] reply, string error)
        {
            if (entryFolder == g) entryFolder = null;
            g.MuseWanted = false;
            if (reply != null)
            {
                // success - the same marks AskToEnter makes, then the gallery without a window on the PC
                g.Authorized = true;
                g.LastInside = DateTime.UtcNow;
                g.LockPending = false;
                monitor.Refresh(g.Root);
                PhoneOpenResult ok = PhoneOpenResult.Of("allowed", "");
                try
                {
                    ok.Alerts = int.Parse(reply[0]);
                    if (ok.Alerts > 0) ok.AlertLastMs = (long.Parse(reply[1]) - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks) / TimeSpan.TicksPerMillisecond;
                    g.SeenAlerts = 0;
                }
                catch (System.Exception dx) { Diag.Note("Agent.PhoneOpen", dx); }
                OpenQuietly(g);
                Notify("\"" + g.Info.Name + "\" was opened from the phone \"" + phoneName + "\". It locks again when you lock it there, or after " + (g.Info.IdleMinutes >= 0 ? g.Info.IdleMinutes : idleMinutes) + " idle minutes.", ToolTipIcon.Info);
                UpdateTray();
                Changed();
                return ok;
            }
            // not opened: the helper counted it (a wrong password, or a lockout); look at the folder's state at once - the
            // "3 in a row" rule (Windows locks) is applied by this same refresh
            try { Refresh(); } catch (System.Exception dx) { Diag.Note("Agent.PhoneOpen", dx); }
            DateTime until = new DateTime(g.Info.LockedUntilTicks, DateTimeKind.Utc);
            if (until > DateTime.UtcNow)
            {
                Notify("A wrong password was typed on the phone \"" + phoneName + "\" for \"" + g.Info.Name + "\". The folder is locked out until " + until.ToLocalTime().ToString("t") + ".", ToolTipIcon.Warning);
                return LockedOut(until);
            }
            if (error != null && error.StartsWith("Wrong"))
            {
                int left = Math.Max(0, FolderConfig.MaxTries - g.Info.Failures);
                Notify("A wrong password was typed on the phone \"" + phoneName + "\" for \"" + g.Info.Name + "\" (" + left + " attempt" + (left == 1 ? "" : "s") + " left).", ToolTipIcon.Warning);
                PhoneOpenResult w = PhoneOpenResult.Of("wrong", "Wrong password. " + left + " attempt" + (left == 1 ? "" : "s") + " left before Windows locks and the folder is locked for 1 hour.");
                w.AttemptsLeft = left;
                return w;
            }
            return PhoneOpenResult.Of("error", string.IsNullOrEmpty(error) ? "Velora could not open the folder." : error);
        }

        private static PhoneOpenResult LockedOut(DateTime until)
        {
            PhoneOpenResult r = PhoneOpenResult.Of("lockedout", "Locked out after " + FolderConfig.MaxTries + " wrong attempts. No password is accepted until " + until.ToLocalTime().ToString("t") + ".");
            r.LockedUntilMs = (until.Ticks - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks) / TimeSpan.TicksPerMillisecond;
            return r;
        }

        /// <summary>Plugs the open folder's gallery in without opening a window on this PC.</summary>
        private void OpenQuietly(Guarded g)
        {
            quietOpen = true;
            try { StartMuse(g); }
            finally { quietOpen = false; }
        }

        void IVeloraHost.Note(string title, string detail)
        {
            OnUi(() =>
            {
                foreach (Guarded g in guarded) LogEvent(g.Root, title, detail);
                Notify(title + ".", ToolTipIcon.Info);
                return (string)null;
            });
        }
    }
}
