// Velora - AppWindow.cs: Velora's own app window (Microsoft Edge WebView2, Microsoft-signed files, no download).
//  * one window; opening Velora again brings it to the front (and goes to the asked view)
//  * a private profile in %LOCALAPPDATA%\Velora\WebView: no extensions, no dev tools, no status bar, no other site
//  * it can only show Velora's own address: any other link is refused (never opened), no pop-ups, no permissions
//  * dark from the first frame (no white flash), Velora icon, dark title bar, remembers its size and place
//  * when it closes, its session ends (the gallery then closes by itself after its quiet time, as before)
// WebView2's managed library is loaded from <AppRoot>\lib\webview2 (or Visual Studio's copy while developing).
using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace SecureFolder
{
    internal sealed class AppWindow : Form
    {
        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)] private static extern IntPtr LoadLibrary(string path);

        private static AppWindow current;
        private static Thread thread;
        private static readonly object sync = new object();

        private readonly string origin, first;
        private readonly Action closed;
        private CoreWebView2Controller controller;
        private CoreWebView2 web;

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

        /// <summary>Opens the window at the entry link (or brings the open one forward and goes to <paramref name="route"/>). False = not possible here.</summary>
        public static bool Show(string entryUrl, string route, Action onClosed)
        {
            lock (sync)
            {
                AppWindow w = current;
                if (w != null && !w.IsDisposed)
                {
                    try { w.BeginInvoke((Action)(() => w.Bring(route))); } catch { }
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
                        using (AppWindow win = new AppWindow(entryUrl + (string.IsNullOrEmpty(route) ? "" : "&to=" + Uri.EscapeDataString(route)), onClosed))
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

        private AppWindow(string entryUrl, Action onClosed)
        {
            first = entryUrl;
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
                CoreWebView2EnvironmentOptions opt = new CoreWebView2EnvironmentOptions();
                // LOCAL ONLY (docs/PRIVACY.md): this window talks to Velora on this PC and to nothing else.
                opt.AreBrowserExtensionsEnabled = false;
                opt.AllowSingleSignOnUsingOSPrimaryAccount = false;       // never signed in to a Microsoft account
                opt.IsCustomCrashReportingEnabled = true;                 // crash reports stay on this PC (never sent to Microsoft)
                opt.EnableTrackingPrevention = true;
                opt.AdditionalBrowserArguments = LocalOnlyArguments;
                string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Velora", "WebView");
                Directory.CreateDirectory(data);
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, data, opt);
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
                    if (m.IndexOf("\"fullscreen\"", StringComparison.Ordinal) < 0) return;
                    SetFull(m.IndexOf("\"on\":true", StringComparison.Ordinal) >= 0);
                };
                web.DocumentTitleChanged += (s, a) => { string t = web.DocumentTitle; Text = string.IsNullOrEmpty(t) || t == "Velora" ? "Velora" : t + " - Velora"; };
                web.Navigate(first);
            }
            catch (Exception ex)
            {
                Program.Trace("app window: webview failed: " + ex);
                MessageBox.Show(this, "Velora's window could not start (" + ex.Message + "). It will open in your browser instead.", "Velora");
                Close();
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
            if (web != null) try { web.PostWebMessageAsJson("{\"full\":" + (on ? "true" : "false") + "}"); } catch { }   // the page shows the right button state
        }

        private void Bring(string route)
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Theme.ForceForeground(this);
            if (web != null && !string.IsNullOrEmpty(route) && route.StartsWith("#/"))
                try { web.ExecuteScriptAsync("location.hash = " + Http.Json(route) + ";"); } catch { }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (controller != null) controller.Bounds = ClientRectangle;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (full) SetFull(false);                                   // remember the normal size, not the full-screen one
            SaveBounds();
            try { if (controller != null) controller.Close(); } catch { }
            base.OnFormClosed(e);
            if (closed != null) try { closed(); } catch { }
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
            catch { }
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
