// Velora - AppWindow.cs: Velora's own app window (Microsoft Edge WebView2, Microsoft-signed files, no download).
//  * one window; opening Velora again brings it to the front (and goes to the asked view)
//  * a private profile in %LOCALAPPDATA%\Velora\WebView: no extensions, no dev tools, no status bar, no other site
//  * it can only show Velora's own address: any other link is refused (never opened), no pop-ups, no permissions
//  * dark from the first frame (no white flash), Velora icon, dark title bar, remembers its size and place
//  * when it closes, its session ends (the gallery then closes by itself after its quiet time, as before)
// WebView2's managed library is loaded from <AppRoot>\lib\webview2 (or Visual Studio's copy while developing).
using System;
using System.Drawing;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace SecureFolder
{
    internal sealed class AppWindow : Form
    {
        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)] private static extern IntPtr LoadLibrary(string path);

        /// <summary>6.5 (Beam): files dropped on the Beam page. The Agent sets it; it gets the dropped paths and answers { state, message } (the same checks as "Choose files").</summary>
        public static Func<List<string>, string[]> BeamDrop;

        private static AppWindow current;
        private static Thread thread;
        private static readonly object sync = new object();

        private readonly string origin, first;
        private readonly Action closed;
        private readonly Func<string> renew;                 // 5.1: a fresh entry for this window (its old session ends) - for a graphics switch
        private CoreWebView2Environment env;
        private CoreWebView2Controller controller;
        private CoreWebView2 web;
        // 5.1 graphics (the GPU support engine, GpuEngine.cs): the chip this window draws with now, and a switch waiting for the page
        private GpuDecision decision, target;
        private string currentArgs = "";
        private bool switching, pending;
        private DateTime heard;
        private System.Windows.Forms.Timer watch;                     // only: a page that does not answer a switch
        private Action<GpuDecision> engineChanged;                   // listening to the GPU engine (GpuEngine.Changed)

        /// <summary>The folder holding WebView2Loader.dll + Microsoft.Web.WebView2.Core.dll, or null if WebView2 is not usable.</summary>
        public static string LibDir()
        {
            string[] candidates = {
                Path.Combine(Path.Combine(Program.AppRoot, "lib"), "webview2"),
                Environment.ExpandEnvironmentVariables(@"%ProgramFiles%\Microsoft Visual Studio\2022\Community\Common7\IDE\PrivateAssemblies")
            };
            foreach (string c in candidates)
                if (File.Exists(Path.Combine(c, "WebView2Loader.dll")) && File.Exists(Path.Combine(c, "Microsoft.Web.WebView2.Core.dll"))) return c;
            return null;
        }

        /// <summary>5.1 battery rest: is Velora's window open?</summary>
        public static bool IsOpen { get { lock (sync) { AppWindow w = current; return (w != null && !w.IsDisposed) || (thread != null && thread.IsAlive); } } }

        /// <summary>5.1 battery rest: closes Velora's window (on its own thread; the check afterwards sees whether it closed).</summary>
        public static void CloseForRest()
        {
            AppWindow w; lock (sync) w = current;
            if (w == null || w.IsDisposed) return;
            try { w.BeginInvoke((Action)(() => { try { w.Close(); } catch (System.Exception dx) { Diag.Note("AppWindow", dx); } })); } catch (System.Exception dx) { Diag.Note("AppWindow", dx); }
        }

        /// <summary>Opens the window at the entry link (or brings the open one forward and goes to <paramref name="route"/>). False = not possible here.</summary>
        public static bool Show(string entryUrl, string route, Action onClosed) { return Show(entryUrl, route, onClosed, null); }

        /// <summary>As above; renewEntry gives a fresh entry link when the window must restart its browser part (graphics switch).</summary>
        public static bool Show(string entryUrl, string route, Action onClosed, Func<string> renewEntry)
        {
            lock (sync)
            {
                AppWindow w = current;
                if (w != null && !w.IsDisposed)
                {
                    try { w.BeginInvoke((Action)(() => w.Bring(route))); } catch (System.Exception dx) { Diag.Note("AppWindow", dx); }
                    return true;
                }
                if (thread != null && thread.IsAlive) return true;           // starting up
                string lib = LibDir();
                if (lib == null) return false;
                if (LoadLibrary(Path.Combine(lib, "WebView2Loader.dll")) == IntPtr.Zero) return false;
                Thread t = new Thread(() =>
                {
                    try
                    {
                        Application.EnableVisualStyles();
                        using (AppWindow win = new AppWindow(entryUrl + (string.IsNullOrEmpty(route) ? "" : "&to=" + Uri.EscapeDataString(route)), onClosed, renewEntry))
                        {
                            current = win;
                            Application.Run(win);
                        }
                    }
                    catch (Exception ex) { Program.Trace("app window failed: " + ex); }
                    finally { current = null; }
                });
                t.SetApartmentState(ApartmentState.STA);
                t.IsBackground = true;
                t.Name = "AppWindow";
                thread = t;
                t.Start();
                return true;
            }
        }

        private AppWindow(string entryUrl, Action onClosed, Func<string> renewEntry)
        {
            first = entryUrl;
            renew = renewEntry;
            Uri u = new Uri(entryUrl);
            origin = u.Scheme + "://" + u.Authority;
            closed = onClosed;
            Text = "Velora";
            Icon = Theme.WindowIcon();
            BackColor = Color.FromArgb(11, 9, 16);
            StartPosition = FormStartPosition.Manual;
            MinimumSize = new Size(760, 560);
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Rectangle want = LoadBounds();
            bool visible = false;
            foreach (Screen sc in Screen.AllScreens) if (sc.WorkingArea.IntersectsWith(want)) visible = true;
            if (want.Width < MinimumSize.Width || !visible)
                want = new Rectangle(wa.X + (wa.Width - Math.Min(1320, wa.Width - 40)) / 2, wa.Y + (wa.Height - Math.Min(860, wa.Height - 40)) / 2, Math.Min(1320, wa.Width - 40), Math.Min(860, wa.Height - 40));
            Bounds = want;
            if (LoadMaximized()) WindowState = FormWindowState.Maximized;
            KeyPreview = true;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.ApplyWindowChrome(this, false);                          // no Mica behind the web page (it can flash)
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Theme.ForceForeground(this);
            try
            {
                decision = GpuEngine.Current;                              // 5.1: which graphics chip (the GPU support engine)
                Program.Trace("app window: graphics " + decision.Mode + (decision.Chip != null ? " " + decision.Chip.Name : "") + " (" + decision.Reason + ")");
                await StartWeb(first);
            }
            catch (Exception ex)
            {
                Program.Trace("app window: webview failed: " + ex);
                MessageBox.Show(this, "Velora's window could not start (" + ex.Message + "). It will open in your browser instead.", "Velora");
                Close();
                return;
            }
            // 5.1: the GPU engine watches the charger / Energy saver / the owner's choice and tells this window when the chip changes
            engineChanged = d => { try { BeginInvoke((Action)Recheck); } catch (System.Exception dx) { Diag.Note("AppWindow", dx); } };
            GpuEngine.Changed += engineChanged;
            watch = new System.Windows.Forms.Timer { Interval = 3000 };
            watch.Tick += (s, a) => Watch();
            watch.Start();
        }

        /// <summary>Starts the browser part of the window on the chosen graphics chip and opens <paramref name="url"/>.</summary>
        private async Task StartWeb(string url)
        {
            {
                CoreWebView2EnvironmentOptions opt = new CoreWebView2EnvironmentOptions();
                // LOCAL ONLY (docs/PRIVACY.md): this window talks to Velora on this PC and to nothing else.
                opt.AreBrowserExtensionsEnabled = false;
                opt.AllowSingleSignOnUsingOSPrimaryAccount = false;       // never signed in to a Microsoft account
                opt.IsCustomCrashReportingEnabled = true;                 // crash reports stay on this PC (never sent to Microsoft)
                opt.EnableTrackingPrevention = true;
                currentArgs = (decision ?? GpuEngine.Current).Arguments;
                opt.AdditionalBrowserArguments = LocalOnlyArguments + currentArgs;   // 5.1: the chosen graphics chip, or none (GpuEngine.cs)
                string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Velora", "WebView");
                Directory.CreateDirectory(data);
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, data, opt);
                this.env = env;
                controller = await env.CreateCoreWebView2ControllerAsync(Handle);
                controller.DefaultBackgroundColor = Color.FromArgb(11, 9, 16);
                controller.Bounds = ClientRectangle;
                web = controller.CoreWebView2;
                CoreWebView2Settings st = web.Settings;
                st.AreDevToolsEnabled = false;
                st.IsStatusBarEnabled = false;
                st.AreDefaultContextMenusEnabled = false;
                st.IsPasswordAutosaveEnabled = false;
                st.IsGeneralAutofillEnabled = false;
                st.AreBrowserAcceleratorKeysEnabled = false;            // no print / find / view-source shortcuts
                st.IsZoomControlEnabled = true;
                st.IsReputationCheckingRequired = false;                  // no SmartScreen: Velora's addresses are never sent for checking
                // every request the page makes goes to Velora itself; anything else is refused before it leaves
                web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
                web.WebResourceRequested += (s, a) =>
                {
                    if (Ours(a.Request.Uri)) return;
                    Program.Trace("app window: blocked a request to " + a.Request.Uri);
                    a.Response = env.CreateWebResourceResponse(null, 403, "Blocked: Velora is local only", "");
                };
                web.NavigationStarting += (s, a) => { if (!Ours(a.Uri)) { a.Cancel = true; Program.Trace("app window: refused " + a.Uri); } };
                web.FrameNavigationStarting += (s, a) => { if (!Ours(a.Uri)) a.Cancel = true; };
                web.NewWindowRequested += (s, a) => { a.Handled = true; };
                web.PermissionRequested += (s, a) => { a.State = CoreWebView2PermissionState.Deny; };
                web.ContainsFullScreenElementChanged += (s, a) => SetFull(web.ContainsFullScreenElement);   // an element's own full screen (if WebView2 allows it)
                // F11 / ⛶ in the page: the page asks THIS window to go full screen (only Velora's own pages can ask)
                web.WebMessageReceived += (s, a) =>
                {
                    if (!Ours(a.Source)) return;
                    string m = a.WebMessageAsJson ?? "";
                    if (m.IndexOf("\"beamdrop\"", StringComparison.Ordinal) >= 0) { DropMessage(a); return; }
                    if (m.IndexOf("\"graphics\"", StringComparison.Ordinal) >= 0) { GraphicsMessage(m); return; }
                    if (m.IndexOf("\"fullscreen\"", StringComparison.Ordinal) < 0) return;
                    SetFull(m.IndexOf("\"on\":true", StringComparison.Ordinal) >= 0);
                };
                // GPU policy R4: the graphics part of the browser crashed. Twice in 10 minutes on one chip -> that chip is set aside
                // and the engine moves the window to a safe one (the browser restarts its graphics part by itself after one crash).
                web.ProcessFailed += (s, a) =>
                {
                    if (a.ProcessFailedKind != CoreWebView2ProcessFailedKind.GpuProcessExited) return;
                    GpuDecision d = decision;
                    Program.Trace("app window: the graphics part stopped (" + (d != null && d.Chip != null ? d.Chip.Name : "no chip") + ")");
                    if (d != null && d.Chip != null) GpuEngine.ReportCrash(d.Chip.Id);
                };
                CoreWebView2 w = web;
                web.DocumentTitleChanged += (s, a) => { string t = w.DocumentTitle; Text = string.IsNullOrEmpty(t) || t == "Velora" ? "Velora" : t + " - Velora"; };
                web.Navigate(url);
            }
        }

        // ================= 5.1: graphics - connected to the GPU support engine (GpuEngine.cs) =================
        // The browser part of a window draws with ONE graphics chip, chosen when it starts. When the right chip changes (the
        // charger is pulled out, Energy saver goes on, the owner picks another chip in Settings) the window:
        //   1. tells the page ("graphicsSwitch"); the page answers "busy" while photos are being added or saved (it is
        //      waited for) and "ready" when it is safe - then it fades out
        //   2. remembers the page's address (#/...), closes its browser part and waits for it to end
        //   3. starts it again on the new chip with a fresh entry (the old window session ends; folders stay open, the
        //      gallery stays plugged in - they belong to the Helper, not to the window), at the same address
        // Never stuck: a page that does not answer for 15 s is switched anyway, and if the new start fails the window starts
        // again exactly as before (no switch).

        /// <summary>6.5: the Beam page was given files (drag and drop). Only the real paths of the dropped files are taken (from the browser part, not from the page's words).</summary>
        private void DropMessage(CoreWebView2WebMessageReceivedEventArgs a)
        {
            List<string> paths = new List<string>();
            try { if (a.AdditionalObjects != null) foreach (object o in a.AdditionalObjects) { CoreWebView2File f = o as CoreWebView2File; if (f != null && !string.IsNullOrEmpty(f.Path) && paths.Count < 500) paths.Add(f.Path); } }
            catch (System.Exception dx) { Diag.Note("AppWindow", dx); }
            Func<List<string>, string[]> handler = BeamDrop;
            CoreWebView2 w = web;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string[] r = new string[] { "error", "Nothing could be read from what was dropped. Use Choose files." };
                try { if (paths.Count > 0 && handler != null) r = handler(paths); } catch (System.Exception ex) { Diag.Note("AppWindow", ex); r = new string[] { "error", "Those files could not be offered." }; }
                try { BeginInvoke((Action)(() => { try { w.PostWebMessageAsJson("{\"beamdrop\":{\"state\":" + Http.Json(r[0]) + ",\"message\":" + Http.Json(r[1]) + "}}"); } catch (System.Exception dx) { Diag.Note("AppWindow", dx); } })); } catch (System.Exception dx) { Diag.Note("AppWindow", dx); }
            });
        }

        private void GraphicsMessage(string m)
        {
            if (m.IndexOf("\"get\"", StringComparison.Ordinal) >= 0) { PostGraphics(); return; }
            if (m.IndexOf("\"busy\"", StringComparison.Ordinal) >= 0) { heard = DateTime.UtcNow; return; }
            if (m.IndexOf("\"ready\"", StringComparison.Ordinal) >= 0) { if (pending) DoSwitch(); return; }
            int i = m.IndexOf("\"choice\":\"", StringComparison.Ordinal);
            if (i >= 0)
            {
                int j = m.IndexOf('"', i + 10);
                if (j < 0) return;
                string pick = m.Substring(i + 10, j - i - 10);
                System.Threading.ThreadPool.QueueUserWorkItem(_ => GpuEngine.Choose(pick));   // off the window's thread (Windows is asked); Changed -> Recheck
            }
        }

        private void PostGraphics()
        {
            if (web == null) return;
            try { web.PostWebMessageAsJson("{\"graphics\":" + GpuEngine.StatusJson(decision) + "}"); } catch (System.Exception dx) { Diag.Note("AppWindow", dx); }
        }

        private void Watch()
        {
            if (switching) return;
            if (pending)
            {
                if ((DateTime.UtcNow - heard).TotalSeconds > 15) { Program.Trace("graphics: the page did not answer - switching anyway"); DoSwitch(); }
                return;
            }
        }

        /// <summary>The engine's decision; a different chip -> asks the page, then switches. Same chip -> Settings gets the news.</summary>
        private void Recheck()
        {
            if (switching) return;
            GpuDecision now = GpuEngine.Current;
            if (now.Arguments == currentArgs)
            {
                // the wish went away again (charger back before the switch): the page may already be faded for it - tell it to come back (H3)
                if (pending && web != null) try { web.PostWebMessageAsJson("{\"graphicsCancel\":true}"); } catch (System.Exception dx) { Diag.Note("AppWindow", dx); }
                pending = false; decision = now; PostGraphics(); return;
            }
            target = now; pending = true; heard = DateTime.UtcNow;
            bool urgentSwitch = GpuEngine.LastWasImmediate;                  // the owner's own choice, a removed or crashed chip: no waiting for a quiet moment
            Program.Trace("graphics: switch to " + now.Mode + (now.Chip != null ? " " + now.Chip.Name : "") + " (" + now.Reason + ")");
            if (web == null) { DoSwitch(); return; }
            try { web.PostWebMessageAsJson("{\"graphicsSwitch\":{\"to\":" + Http.Json(now.Chip != null ? now.Chip.Name : now.Mode) + ",\"reason\":" + Http.Json(now.Reason) + ",\"weaker\":" + (GpuPolicy.IsWeaker(decision, now) ? "true" : "false") + ",\"urgent\":" + (urgentSwitch ? "true" : "false") + "}}"); }
            catch { DoSwitch(); }
        }

        private async void DoSwitch()
        {
            if (switching || target == null) return;
            switching = true; pending = false;
            GpuDecision before = decision, next = target;
            target = null;
            try
            {
                string route = null;
                try { string h = await web.ExecuteScriptAsync("location.hash"); route = h != null && h.Length > 2 && h.StartsWith("\"#/") ? h.Substring(1, h.Length - 2) : null; } catch (System.Exception dx) { Diag.Note("AppWindow", dx); }
                if (route != null && (route.IndexOf('"') >= 0 || route.IndexOf('\\') >= 0)) route = null;
                Invalidate();
                CoreWebView2Environment oldEnv = env;
                TaskCompletionSource<bool> ended = new TaskCompletionSource<bool>();
                if (oldEnv != null) oldEnv.BrowserProcessExited += (s, a) => ended.TrySetResult(true);
                try { if (controller != null) controller.Close(); } catch (System.Exception dx) { Diag.Note("AppWindow", dx); }
                controller = null; web = null;
                await Task.WhenAny(ended.Task, Task.Delay(8000));
                string entry = renew != null ? renew() : null;
                if (entry == null) { Program.Trace("graphics: no fresh entry - the window closes"); Close(); return; }
                string url = entry + (route != null ? "&to=" + Uri.EscapeDataString(route) : "");
                decision = next;
                Exception failed = null;
                try { await StartWeb(url); }
                catch (Exception ex) { failed = ex; }
                if (failed != null)
                {
                    Program.Trace("graphics: start on the new chip failed (" + failed.Message + ") - starting as before");
                    decision = before;
                    try { if (controller != null) controller.Close(); } catch (System.Exception dx) { Diag.Note("AppWindow", dx); }
                    controller = null; web = null;
                    await StartWeb(renew() ?? url);
                }
            }
            catch (Exception ex)
            {
                Program.Trace("graphics: switch failed: " + ex);
                MessageBox.Show(this, "Velora's window could not restart (" + ex.Message + "). Open Velora again from the Start menu.", "Velora");
                Close();
            }
            finally
            {
                switching = false; Invalidate();
                if (!IsDisposed && GpuEngine.Current.Arguments != currentArgs) try { BeginInvoke((Action)Recheck); } catch (System.Exception dx) { Diag.Note("AppWindow", dx); }   // it changed again meanwhile
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (!switching) return;
            using (Font f = new Font("Segoe UI", 11f))
            using (Brush b = new SolidBrush(Color.FromArgb(200, 190, 215)))
            {
                StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                e.Graphics.DrawString("Switching graphics chip...", f, b, ClientRectangle, sf);
            }
        }

        /// <summary>
        /// The browser engine's own background services, all off: no background network fetches, no component or
        /// update downloads, no phishing / SmartScreen look-ups, no sync, no reliability or usage pings, no metrics upload.
        /// </summary>
        internal const string LocalOnlyArguments =
            "--no-first-run --disable-background-networking --disable-component-update --disable-sync --disable-domain-reliability " +
            "--disable-client-side-phishing-detection --no-pings --metrics-recording-only --disable-breakpad " +
            "--host-resolver-rules=\"MAP * ~NOTFOUND , EXCLUDE 127.0.0.1 , EXCLUDE localhost\" --force-webrtc-ip-handling-policy=disable_non_proxied_udp --disable-quic " +   // 4.5.1: no DNS look-up and no packet to any network, whichever Wi-Fi it is
            "--disable-features=msSmartScreenProtection,msEdgeShoppingAssistant,msWebOOUI,msEdgeSidebarV2,msUndersideButton,msImplicitSignin,msDiagnosticDataForceOptIn";

        private bool Ours(string uri)
        {
            return uri == origin || uri.StartsWith(origin + "/", StringComparison.Ordinal);
        }

        private bool full;
        private FormBorderStyle savedBorder;
        private FormWindowState savedState;

        /// <summary>Full screen: no frame, over the taskbar (and back exactly as it was).</summary>
        private void SetFull(bool on)
        {
            if (on == full) return;
            full = on;
            if (on)
            {
                savedBorder = FormBorderStyle; savedState = WindowState;
                WindowState = FormWindowState.Normal;            // a maximized window must be restored first, or it keeps the taskbar free
                FormBorderStyle = FormBorderStyle.None;
                WindowState = FormWindowState.Maximized;
            }
            else
            {
                FormBorderStyle = savedBorder;
                WindowState = savedState;
            }
            if (controller != null) controller.Bounds = ClientRectangle;
            if (web != null) try { web.PostWebMessageAsJson("{\"full\":" + (on ? "true" : "false") + "}"); } catch (System.Exception dx) { Diag.Note("AppWindow", dx); }   // the page shows the right button state
        }

        private void Bring(string route)
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Theme.ForceForeground(this);
            if (web != null && !string.IsNullOrEmpty(route) && route.StartsWith("#/"))
                try { web.ExecuteScriptAsync("location.hash = " + Http.Json(route) + ";"); } catch (System.Exception dx) { Diag.Note("AppWindow", dx); }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (controller != null) controller.Bounds = ClientRectangle;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (engineChanged != null) { GpuEngine.Changed -= engineChanged; engineChanged = null; }
            if (watch != null) { watch.Stop(); watch.Dispose(); watch = null; }
            if (full) SetFull(false);                                   // remember the normal size, not the full-screen one
            SaveBounds();
            try { if (controller != null) controller.Close(); } catch (System.Exception dx) { Diag.Note("AppWindow", dx); }
            base.OnFormClosed(e);
            if (closed != null) try { closed(); } catch (System.Exception dx) { Diag.Note("AppWindow", dx); }
        }

        // ---- size and place (per user, not secret) ----
        private static string BoundsFile { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Velora", "window.txt"); } }

        private void SaveBounds()
        {
            try
            {
                Rectangle b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                Directory.CreateDirectory(Path.GetDirectoryName(BoundsFile));
                File.WriteAllText(BoundsFile, b.X + "," + b.Y + "," + b.Width + "," + b.Height + "," + (WindowState == FormWindowState.Maximized ? "1" : "0"));
            }
            catch (System.Exception dx) { Diag.Note("AppWindow", dx); }
        }

        private static string[] Saved() { try { return File.ReadAllText(BoundsFile).Split(','); } catch { return new string[0]; } }

        private static Rectangle LoadBounds()
        {
            string[] p = Saved(); int x, y, w, h;
            if (p.Length >= 4 && int.TryParse(p[0], out x) && int.TryParse(p[1], out y) && int.TryParse(p[2], out w) && int.TryParse(p[3], out h)) return new Rectangle(x, y, w, h);
            return Rectangle.Empty;
        }

        private static bool LoadMaximized() { string[] p = Saved(); return p.Length >= 5 && p[4] == "1"; }
    }
}
