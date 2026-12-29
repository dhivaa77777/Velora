// Velora - Agent.Velora.cs: the agent's side of the one local server (Server.cs). Replaces SecureFolder's
// Agent.Gate.cs (gate/door swap and claim tickets).
//  * keeps the server up at 127.0.0.1:<app port> (ports.txt, 8765 by default; retries if the port is busy)
//  * answers the server: status, lock, lock all, and the NATIVE questions a page may ask for
//      session  "Allow this window to open Velora?"  (a browser / installed app; Velora's own window never asks)
//      open     the usual Open-password window for one folder; when it is right, that folder's gallery is plugged in
//  * every call from the server runs on the agent's window thread (the same thread as the tray and every dialog)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace SecureFolder
{
    internal sealed partial class Agent : IVeloraHost
    {
        /// <summary>Velora's version, from the VERSION file installed next to it (an update brings a new one: open pages and the
        /// phone app see the change and reload into the new Velora).</summary>
        public static string Version
        {
            get
            {
                try { string f = Path.Combine(Program.AppRoot, "VERSION"); if (File.Exists(f)) { string v = File.ReadAllText(f).Trim(); if (v.Length > 0 && v.Length < 40) return v; } } catch (System.Exception dx) { Diag.Note("Agent.Velora", dx); }
                return "4.1.0";
            }
        }
        private VeloraServer server;
        private DateTime serverRetry;
        private bool serverWarned;
        /// <summary>The page question waiting for the Open password that is being asked right now (open prompts).</summary>
        private VeloraPrompt pendingPrompt;

        /// <summary>Where Velora's own web app files are installed - the one real folder every door (the always-on frame AND any
        /// per-folder gallery) must read its page files, the update-check reply and the APK from. Never a stand-in like the Temp folder.</summary>
        public static string AppFolder()
        {
            string app = Path.Combine(Program.AppRoot, "app");
            if (!File.Exists(Path.Combine(app, "index.html"))) app = Path.Combine(Program.AppRoot, "muse");   // until the new app is installed
            return app;
        }

        /// <summary>Called every 2 s (Heartbeat): keeps the server up.</summary>
        private void EnsureServer()
        {
            if (server != null || exiting || Resting || DateTime.UtcNow < serverRetry) return;   // 5.1: never while resting (BatteryRest B1)
            string app = AppFolder();
            if (!File.Exists(Path.Combine(app, "index.html"))) { serverRetry = DateTime.UtcNow.AddMinutes(1); return; }
            VeloraServer s = new VeloraServer(this, app, Version, Ports.App);
            // 4.5.5: music never reads inside a protected folder. 5.0.1: read from the dashboard's snapshot (a list that is replaced,
            // never changed, so the server's thread can read it safely) - the live list could fail there, and "cannot tell" made
            // every music folder count as protected (the owner's D:\Music\Pop showed no songs)
            // 5.0.3 (review problem 2): until the helper has answered once the list is not known - "not known" must never mean
            // "nothing is protected", so music reads nothing until then (Music.cs looks again 2 s later by itself)
            s.Music.ProtectedPaths = () =>
            {
                if (!folderListKnown) throw new InvalidOperationException("Velora is still starting");
                List<FolderInfo> l = snapshot;
                return l == null ? new List<string>() : l.FindAll(f => f != null && !string.IsNullOrEmpty(f.FolderPath)).ConvertAll(f => f.FolderPath);
            };
            // 6.3 (Beam): never an Inbox inside / next to a protected folder, never a file sent out of one; the activity log gets counts only
            s.Beam.ProtectedPaths = s.Music.ProtectedPaths;
            s.Beam.Note = (t, d) => { try { ((IVeloraHost)this).Note(t, d); } catch (System.Exception dx) { Diag.Note("Agent.Velora", dx); } };
            s.Beam.Received = files => Post(() => AgentBeam(files));
            try { s.Start(); s.Phone = phone; server = s; serverWarned = false; BindHomeServer(); }
            catch (Exception ex)
            {
                s.Dispose();
                serverRetry = DateTime.UtcNow.AddSeconds(15);
                Program.Trace("server failed: " + ex.Message);
                if (!serverWarned) { serverWarned = true; Notify(ex.Message, ToolTipIcon.Warning); }
            }
        }

        private void OpenVeloraWindow() { OpenVeloraWindow(null); }

        /// <summary>Opens Velora's own window (WebView2) at a view such as "#/vault"; if that is not possible, the default browser.</summary>
        private void OpenVeloraWindow(string route)
        {
            if (RefusedWhileResting()) return;                               // 5.1 battery rest: a plain message instead
            EnsureServer();
            VeloraServer s = server;
            if (s == null) { Notify("Velora's app could not start (see the earlier message).", ToolTipIcon.Error); return; }
            string entry = s.NewWindowEntry();
            bool shown = false;
            AppWindow.BeamDrop = BeamDropped;
            try { shown = AppWindow.Show(entry, route, () => { VeloraServer v = server; if (v != null) v.EndSessions("window"); },
                () => { VeloraServer v = server; if (v == null) return null; v.EndSessions("window"); return v.NewWindowEntry(); }); }   // 5.1: a graphics switch restarts the window's browser part
            catch (Exception ex) { Program.Trace("app window: " + ex.Message); }
            if (shown) return;
            string url = entry + (route != null ? "&to=" + Uri.EscapeDataString(route) : "");
            if (StartEdgeApp(url)) return;
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }       // last resort: the default browser
            catch (Exception ex) { Program.Trace("window start failed: " + ex.Message); }
        }

        /// <summary>
        /// Fallback window (gap 4): Microsoft Edge in app mode with Velora's OWN private profile and every extension off,
        /// so no extension, history or sync of your normal browser ever sees Velora's pages.
        /// </summary>
        internal static bool StartEdgeApp(string url)
        {
            foreach (Environment.SpecialFolder pf in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles })
            {
                string edge = Path.Combine(Environment.GetFolderPath(pf), @"Microsoft\Edge\Application\msedge.exe");
                if (!File.Exists(edge)) continue;
                try
                {
                    string profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Velora\EdgeApp");
                    Directory.CreateDirectory(profile);
                    Process.Start(new ProcessStartInfo(edge, EdgeAppArgs(url, profile)) { UseShellExecute = false });
                    return true;
                }
                catch (Exception ex) { Program.Trace("edge app window: " + ex.Message); }
            }
            return false;
        }

        internal static string EdgeAppArgs(string url, string profile)
        {
            return "--app=\"" + url + "\" --user-data-dir=\"" + profile + "\" --disable-extensions --no-default-browser-check " + AppWindow.LocalOnlyArguments + GpuEngine.WindowArguments;
        }

        private void Changed() { VeloraServer s = server; if (s != null) s.Changed(); }

        private string lastShown;

        /// <summary>
        /// Velora (gap 34): the 2-second heartbeat refreshes the tray, and that used to tell every open page "status
        /// changed" EVERY time - so Home, Vault and the folder pages rebuilt themselves every 2 s (reloading, jumping
        /// back while scrolling). Now pages are woken only when what they show really changed. The hardening progress
        /// counts only as busy / not busy here (its numbers change every few seconds while a lock is being secured).
        /// </summary>
        private void ChangedIfDifferent()
        {
            string now;
            try { now = System.Text.RegularExpressions.Regex.Replace(BuildStatus(), "\"securing\":\"\\d+/\\d+\"", "\"securing\":\"busy\""); }
            catch { Changed(); return; }
            if (now == lastShown) return;
            lastShown = now;
            Changed();
        }

        // ---------------- IVeloraHost (called on the server's threads) ----------------

        private T OnUi<T>(Func<T> f)
        {
            if (!ui.InvokeRequired) return f();
            return (T)ui.Invoke(f);
        }

        private Guarded ById(string id)
        {
            return guarded.Find(g => Http.FolderId(g.Root) == id);
        }

        string IVeloraHost.StatusJson() { return OnUi(BuildStatus); }

        private string BuildStatus()
        {
            StringBuilder sb = new StringBuilder("{");
            sb.Append("\"helper\":").Append(helperDown ? "false" : "true");
            sb.Append(",\"idleMinutes\":").Append(idleMinutes);
            sb.Append(",\"panicKey\":").Append(Http.Json(PanicKey.Describe(hotkeySpec)));
            sb.Append(",\"pcLock\":").Append(FolderInfo.PcLock ? "true" : "false");
            sb.Append(",\"phone\":").Append(phone != null && phone.Enabled ? "true" : "false");
            sb.Append(",\"protect\":").Append(ProtectOptions.Json());          // 6.0: the More protection switches (kept on this PC)
            sb.Append(",\"rest\":").Append(RestJson());                    // 5.1 battery rest (read only: it cannot be switched off)
            sb.Append(",\"folders\":[");
            bool first = true;
            foreach (Guarded g in guarded)
            {
                FolderInfo f = g.Info;
                if (!first) sb.Append(','); first = false;
                long now = DateTime.UtcNow.Ticks;
                sb.Append("{\"id\":\"").Append(Http.FolderId(g.Root)).Append('"');
                sb.Append(",\"name\":").Append(Http.Json(f.Name));
                sb.Append(",\"state\":").Append(Http.Json(g.Missing || f.Missing ? "missing" : g.Authorized ? "open" : "locked"));
                sb.Append(",\"gallery\":").Append(museFolder == g ? "true" : "false");
                sb.Append(",\"inGallery\":").Append(GalleryChoice.Shows(Http.FolderId(g.Root)) ? "true" : "false");   // 5.1.1: Settings > Gallery folders
                sb.Append(",\"hardened\":").Append(f.Hardened ? "true" : "false");
                sb.Append(",\"encrypted\":").Append(f.Encrypted ? "true" : "false");
                sb.Append(",\"hidden\":").Append(f.HideLocked ? "true" : "false");
                sb.Append(",\"recovery\":").Append(f.RecoveryEnabled ? "true" : "false");
                sb.Append(",\"recoveryCode\":").Append(f.RecoveryCode ? "true" : "false").Append(",\"pin\":").Append(OneLock.CopyPasteGuards && f.PinMode ? "true" : "false").Append(",\"onePassword\":").Append(OneLock.CopyPasteGuards ? "false" : "true");
                sb.Append(",\"autoLock\":").Append(f.IdleMinutes);
                sb.Append(",\"securing\":").Append(Http.Json(f.Securing ?? ""));
                sb.Append(",\"lastOpened\":").Append(Ms(f.LastOpenedTicks));
                sb.Append(",\"wrongSinceOpened\":").Append(f.AlertCount);
                sb.Append(",\"attemptsLeft\":").Append(Math.Max(0, FolderConfig.MaxTries - f.Failures));
                sb.Append(",\"lockedOutUntil\":").Append(f.LockedUntilTicks > now ? Ms(f.LockedUntilTicks) : "0");
                sb.Append(",\"tamperRepaired\":").Append(Ms(f.TamperTicks));
                sb.Append('}');
            }
            return sb.Append("]}").ToString();
        }

        private static string Ms(long utcTicks)
        {
            if (utcTicks <= 0) return "0";
            return ((utcTicks - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks) / TimeSpan.TicksPerMillisecond).ToString();
        }

        string IVeloraHost.Lock(string folderId)
        {
            return OnUi(() =>
            {
                Guarded g = ById(folderId);
                if (g == null) return "No such folder.";
                LockFolder(g.Info);
                return (string)null;
            });
        }

        string IVeloraHost.LockAll() { return OnUi(() => { LockEverything(); return (string)null; }); }

        string IVeloraHost.Ask(VeloraPrompt p)
        {
            return OnUi(() =>
            {
                if (exiting) return "Velora is closing.";
                if (activeDialog != null || pendingPrompt != null || actionRunning)
                {
                    try { if (activeDialog != null) Theme.ForceForeground(activeDialog); } catch (System.Exception dx) { Diag.Note("Agent.Velora", dx); }
                    return "Answer the Velora window that is already open first.";
                }
                if (p.Kind == "session") { Post(() => AskAllowWindow(p)); return null; }
                if (p.Kind == "music-add") { Post(() => MusicAsk(p)); return null; }                          // 6.4: choose a songs folder (Agent.Music.cs)
                if (p.Kind == "atelier-folder") { Post(() => AtelierAsk(p)); return null; }                 // 7.5.0: "Browse" when saving a video (Agent.Atelier.cs)
                if (p.Kind == "home-mark") { Post(() => HomeAsk(p)); return null; }                                // 6.8.10: "This is my home network" asks in a native window (Agent.Home.cs)
                if (p.Kind == "master") { Post(() => MasterAsk(p)); return null; }                           // 7.0.0: set / change / remove the Velora master password (Agent.Master.cs)
                if (p.Kind == "rejector-unblock") { Post(() => RejectorAsk(p)); return null; }               // 6.8.6: Unblock asks for the Open password in a native window (Agent.Rejector.cs)
                if (p.Kind.StartsWith("beam-")) { Post(() => BeamAsk(p)); return null; }                   // 6.3: Beam's native windows (Agent.Beam.cs)
                if (p.Kind == "open")
                {
                    Guarded g = ById(p.FolderId);
                    if (g == null || g.Missing) return "That folder is not available.";
                    if (helperDown) return "The Velora helper is not running, so folders cannot be opened. Restart the PC.";
                    Post(() => OpenFromPage(g, p));
                    return null;
                }
                // everything else: a native Velora window on its own thread (like the old dashboard), one at a time
                Guarded target = p.FolderId != null ? ById(p.FolderId) : null;
                if (p.FolderId != null && (target == null || target.Missing)) return "That folder is not available.";
                if (helperDown) return "The Velora helper is not running. Restart the PC.";
                if (p.Kind == "explorer") { OpenFolder(target.Info); p.Finish("allowed", ""); return null; }
                if (p.Kind == "browse") { Browse(target.Info); p.Finish("allowed", ""); return null; }
                if ((p.Kind == "settings" || p.Kind == "options" || p.Kind == "password" || p.Kind == "recovery" || p.Kind == "activity" || p.Kind == "remove" || p.Kind == "check") && target == null)
                    return "Choose a folder.";
                RunAction(p, target != null ? target.Info : null);
                return null;
            });
        }

        private volatile bool actionRunning;

        /// <summary>Runs one vault action (VaultActions.cs) on its own window thread and reports the result to the page.</summary>
        private void RunAction(VeloraPrompt p, FolderInfo f)
        {
            actionRunning = true;
            DashHost proxy = new DashHost(this);
            System.Threading.Thread t = new System.Threading.Thread(() =>
            {
                ActionResult res = ActionResult.Error("Nothing happened.");
                try
                {
                    using (Form owner = new Form())
                    {
                        owner.TopMost = true; owner.ShowInTaskbar = false; owner.StartPosition = FormStartPosition.CenterScreen;
                        owner.FormBorderStyle = FormBorderStyle.None; owner.Size = new System.Drawing.Size(1, 1); owner.Opacity = 0;
                        owner.Show(); owner.Activate();
                        switch (p.Kind)
                        {
                            case "options": res = VaultActions.Options(owner, proxy, f); break;
                            case "password": res = VaultActions.ChangePassword(owner, proxy, f); break;
                            case "recovery": res = VaultActions.ChangeRecovery(owner, proxy, f); break;
                            case "settings": res = VaultActions.Settings(owner, proxy, f); break;
                            case "kit": res = VaultActions.Kit(owner, proxy, f); break;
                            case "activity": res = VaultActions.Activity(owner, f); break;
                            case "check": res = VaultActions.Check(owner, f); break;                  // 6.0 WP-04
                            case "remove": res = VaultActions.Remove(owner, proxy, f); break;
                            case "protect": res = VaultActions.Protect(owner, proxy, f); break;
                            default: res = ActionResult.Error("Unknown question."); break;
                        }
                    }
                }
                catch (Exception ex) { Program.Trace("action " + p.Kind + " failed: " + ex); res = ActionResult.Error(ex.Message); }
                finally
                {
                    p.Finish(res.State, res.Message, res.Data);
                    actionRunning = false;
                    Post(() => { RefreshSoon(); ProcessApprovals(); Changed(); });
                }
            });
            t.SetApartmentState(System.Threading.ApartmentState.STA);
            t.IsBackground = true;
            t.Name = "VaultAction";
            t.Start();
        }

        /// <summary>A browser window / installed app asks to use Velora: a native yes / no (the page never sees more than the answer).</summary>
        private void AskAllowWindow(VeloraPrompt p)
        {
            bool yes;
            using (Form owner = new Form())
            {
                owner.TopMost = true; owner.ShowInTaskbar = false; owner.StartPosition = FormStartPosition.CenterScreen; owner.Size = new System.Drawing.Size(1, 1);
                owner.Show(); owner.Activate();
                activeDialog = owner;
                try
                {
                    yes = NoteForm.Ask(owner, "Velora - Allow this window?", Glyph.Shield, "Allow this window?",
                        "A browser window on this PC wants to open Velora.\n\nChoose Yes only if YOU just opened Velora in a browser or as an installed app. "
                        + "It can then see your folders' names and status, and ask you to open a folder (the password is still typed here, never in the page).",
                        "Yes, allow", "No");
                }
                finally { activeDialog = null; }
            }
            p.Finish(yes ? "allowed" : "refused", yes ? "" : "Velora said no.");
            LogEvent(null, yes ? "Browser window allowed" : "Browser window refused",
                "A browser window / installed app on this PC asked to open Velora. Result: " + (yes ? "ALLOWED (until Velora closes)." : "REFUSED."));
            Changed();
        }

        /// <summary>The page asked to open a folder: the usual Open-password window; when it is right, the gallery is plugged in.</summary>
        private void OpenFromPage(Guarded g, VeloraPrompt p)
        {
            if (g.Authorized)
            {
                pendingPrompt = p;                                         // the asking page is already open: no second window
                try { StartMuse(g); } finally { pendingPrompt = null; }
                p.Finish("allowed", ""); Changed(); return;
            }
            if (g.MuseWanted) { p.Finish("error", "Its password is already being asked."); return; }
            pendingPrompt = p;
            g.MuseWanted = true;
            try { AskToEnter(g, false, true); }
            finally { g.MuseWanted = false; pendingPrompt = null; }
            if (g.Authorized) p.Finish("allowed", "");
            else
            {
                DateTime until = new DateTime(g.Info.LockedUntilTicks, DateTimeKind.Utc);
                p.Finish("refused", until > DateTime.UtcNow ? "Locked out until " + until.ToLocalTime().ToString("t") + "." : "The folder stays locked.");
            }
            Changed();
        }
    }
}
