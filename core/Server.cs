// Velora - Server.cs: the one local server (http://127.0.0.1:<app port>, 8765 unless ports.txt says otherwise), always on while Velora runs.
//
// It replaces SecureFolder's gate/door swap (a gate that answered when nothing was open, then stepped aside for a door):
// one server owns the address, the app, the API and the password-prompt broker; the open folder's gallery (MuseDoor)
// plugs into it, and the phone door (PhoneServer) hands its encrypted connections to it.
//
// WHO GETS IN (sessions, kept in memory only - they all end when Velora exits)
//   window   Velora's own app window. The agent asks for a one-time entry link (60 s, works once) and opens it.
//   browser  An installed app / browser tab. It asks; Velora shows a NATIVE "Allow this window?" question; only a yes
//            gives it a one-time entry link (claimed with a secret only that page holds).
//   phone    A remembered phone over the encrypted phone door (its device cookie; no laptop session ever works there).
//   A session is an HttpOnly, SameSite=Strict cookie the page's scripts can never read.
//
// WHAT EVERY REQUEST MUST PASS
//   Host header = 127.0.0.1:port / localhost:port (stops DNS-rebinding pages); POSTs: same Origin + "X-Velora: 1" (other
//   websites cannot send that header without a preflight, which this server never answers); every reply "no-store".
//
// THE API (v1; JSON)
//   GET  /api/v1/hello                 {"app":"Velora","version":...,"session":kind|null}            (no session needed)
//   GET  /api/v1/status                the host's status (folders, alerts, phone...)                 (session)
//   GET  /api/v1/events?since=N        long-poll: returns as soon as anything changes (or after 25 s) (session)
//   POST /api/v1/prompts?kind=K[&folder=ID]   asks the user in a native window; kind = open | session | ...
//                                      -> {"id":..., "state":"waiting"[, "secret":... for kind=session]}
//   GET  /api/v1/prompts/ID?wait=S     the answer: waiting | allowed | refused | cancelled | error (+ message; + entry
//                                      link for an allowed session prompt). Only the asker can read it.
//   POST /api/v1/folders/ID/lock       POST /api/v1/lock-all        POST /api/v1/session/end
//   GET  /api/v1/policy                the Velora policy: rules + live checks (5.1, AppPolicy.cs)    (session)
//   GET  /enter?t=TICKET               swaps a one-time entry ticket for the session cookie, then goes to /
//   gallery routes (/api/library, /o/ /t/ /g/ /m/ /l/, /api/save, /api/add, ...) -> the mounted gallery, with a session
// Passwords are NEVER sent to this server: they are typed into Velora's native windows only.
// 5.0: split by responsibility (code unchanged) - Server.Types.cs (host interface, phone result, native question),
// Server.Sessions.cs (entry links, cookies), Server.Phone.cs (phone door API), Server.Prompts.cs (native-question broker).
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    internal sealed partial class VeloraServer : IDisposable
    {
        public const int DefaultPort = Ports.AppDefault;   // the real port is Ports.App (ports.txt, 5.0.5)
        public const string CookieName = "velora";
        private const int MaxBody = 80 * 1024 * 1024;
        private const long MaxStream = 64L * 1024 * 1024;                            // 6.3 (Beam): the biggest streamed body (a chunk is 8 MB; a speed check up to 64 MB)
        private const int MaxUnknownDeviceBody = 16 * 1024;                          // every phone-door route reachable before a device is known (pairing, device keys) carries its data in the address, not the body

        private sealed class Session { public string Token, Kind; public DateTime Created, LastSeen; }
        internal static readonly TimeSpan BrowserIdle = TimeSpan.FromHours(8);
        private sealed class Entry { public string Ticket, Kind; public DateTime Until; }

        private readonly IVeloraHost host;
        private readonly string appDir, version;
        private readonly int wantPort;
        private TcpListener listener;
        private Thread acceptThread;
        private volatile bool closed;

        private readonly object gate = new object();
        private readonly Dictionary<string, Session> sessions = new Dictionary<string, Session>();
        private readonly List<Entry> entries = new List<Entry>();
        private readonly Dictionary<string, VeloraPrompt> prompts = new Dictionary<string, VeloraPrompt>();
        private DateTime sessionAskAfter = DateTime.MinValue;       // after a refused "allow this window?" - no question spam

        private long version_ = 1;                                   // goes up on every change (events long-poll)
        private readonly object evLock = new object();

        private MuseDoor gallery;                                    // the open folder's gallery, if any
        private string galleryFolder;
        private MuseDoor frame;                                      // a folder-less door: app frame + phone pairing routes

        private PhoneAccess phone;
        /// <summary>Phone settings (pairing routes on the frame, the phone panel in the gallery).</summary>
        public PhoneAccess Phone
        {
            get { return phone; }
            set { phone = value; MuseDoor f = frame; if (f != null) f.Phone = value; MuseDoor g = gallery; if (g != null && g.Phone == null) g.Phone = value; }
        }

        private MusicLibrary music;
        /// <summary>"My songs": the songs in the folders listed in music-folders.txt (see Music.cs).</summary>
        public MusicLibrary Music
        {
            get { lock (gate) { if (music == null) music = new MusicLibrary(Path.Combine(Program.UserDir, "music-folders.txt")); return music; } }
            set { lock (gate) music = value; }
        }

        public int Port { get; private set; }
        public string GalleryFolder { get { return galleryFolder; } }

        /// <param name="port">Ports.App for real use (8765 unless the installer chose another); 0 = any free port (tests).</param>
        public VeloraServer(IVeloraHost host, string appDir, string version, int port)
        {
            this.host = host; this.appDir = appDir; this.version = version; wantPort = port;
        }

        public void Start()
        {
            System.Threading.ThreadPool.QueueUserWorkItem(_ => { try { AppPolicy.StartCheck(); } catch (System.Exception dx) { Diag.Note("Server", dx); } });   // 5.1: the policy checks itself once (trace log)
            TcpListener l = new TcpListener(IPAddress.Loopback, wantPort);
            l.ExclusiveAddressUse = true;
            try { l.Start(64); }
            catch (SocketException) { throw new InvalidOperationException("Port " + wantPort + " is in use by another program, so Velora cannot start its app."); }
            listener = l;
            Port = ((IPEndPoint)l.LocalEndpoint).Port;
            frame = MuseDoor.CreateGate(appDir);
            frame.Phone = phone;
            acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "VeloraServer" };
            acceptThread.Start();
        }

        public void Dispose()
        {
            if (closed) return;
            closed = true;
            try { if (listener != null) listener.Stop(); } catch (System.Exception dx) { Diag.Note("Server", dx); }
            lock (gate)
            {
                sessions.Clear(); entries.Clear();
                foreach (VeloraPrompt p in prompts.Values) p.Finish("cancelled", "Velora closed.");
                prompts.Clear();
            }
            Unmount();
            Changed();
        }

        // ================= for the agent =================

        /// <summary>A one-time link (60 s) that lets Velora's own window in.</summary>
        public string NewWindowEntry() { return "http://127.0.0.1:" + Port + "/enter?t=" + NewEntry("window"); }

        /// <summary>Plugs an open folder's gallery in (the previous one is closed).</summary>
        public void Mount(MuseDoor door, string folderId)
        {
            MuseDoor old;
            if (door.Phone == null) door.Phone = phone;
            lock (gate) { old = gallery; gallery = door; galleryFolder = folderId; }
            if (old != null && old != door) try { old.Dispose(); } catch (System.Exception dx) { Diag.Note("Server", dx); }
            Changed();
        }

        /// <summary>Closes the gallery (the folder locked): its memory copies are dropped at once.</summary>
        public void Unmount()
        {
            MuseDoor old;
            lock (gate) { old = gallery; gallery = null; galleryFolder = null; }
            if (old != null) try { old.Dispose(); } catch (System.Exception dx) { Diag.Note("Server", dx); }
            Changed();
        }

        /// <summary>Ends every session of one kind (or all, kind = null), e.g. when the window closes.</summary>
        public void EndSessions(string kind)
        {
            lock (gate)
            {
                List<string> gone = new List<string>();
                foreach (Session s in sessions.Values) if (kind == null || s.Kind == kind) gone.Add(s.Token);
                foreach (string t in gone) sessions.Remove(t);
            }
            Changed();
        }

        public int SessionCount(string kind) { lock (gate) { int n = 0; foreach (Session s in sessions.Values) if (kind == null || s.Kind == kind) n++; return n; } }

        /// <summary>Something changed (folder opened/locked, alert...): every waiting page refreshes.</summary>
        public void Changed()
        {
            lock (evLock) { version_++; Monitor.PulseAll(evLock); }
        }

        /// <summary>One encrypted phone connection (after the TLS handshake in PhoneServer).</summary>
        public void ServeRemote(Stream s, string self, PhoneAccess access) { ServeRemote(s, self, access, null); }

        /// <summary>6.8.11: the same, with a gate for the HOME Wi-Fi door: <paramref name="admit"/> sees every request's headers before anything is read or answered; false = hang up without sending a single byte.</summary>
        public void ServeRemote(Stream s, string self, PhoneAccess access, Func<HttpReq, bool> admit)
        {
            for (int n = 0; n < 100 && !closed; n++)
            {
                HttpReq r = Http.Read(s);
                if (r == null) return;
                if (admit != null) { bool ok; try { ok = admit(r); } catch (System.Exception dx) { Diag.Note("Server.Home", dx); ok = false; } if (!ok) return; }
                r.Remote = true; r.Self = self;
                // the Host header is checked as early as possible - it only needs r.Remote/r.Self and the request's own headers, so a
                // wrong-Host request is refused before its device key is looked up, before its body is read, and before it is ever
                // counted as a device contact
                if (!HostOk(r)) { Http.Send(s, r, 421, "text/plain", Encoding.UTF8.GetBytes("Wrong host"), false, null); return; }
                string cookieDevice;
                r.Device = access.DeviceFromRequest(Http.Header(r, "Cookie"), out cookieDevice);       // 6.8.9: a phone that has a device key also needs its proof cookie (read from the headers, so this is known before any POST body is read)
                r.CookieDevice = cookieDevice;
                // Every pairing/device-key route (claim, key, challenge, prove, rekey) carries its data in the address, not the body - a
                // device Velora does not yet recognise never has a real reason to send more than a few bytes. So before the full-size
                // read, a device that is not yet known is held to a small cap instead: the large-allocation risk is gone, and nothing a
                // real phone does (pairing, or anything once it is known) needs more than this. The body is left unread on refusal, so
                // the connection is always closed rather than reused.
                if (r.Method == "POST" && r.Device == null)
                {
                    long declared;
                    if (long.TryParse(Http.Header(r, "Content-Length"), out declared) && declared > MaxUnknownDeviceBody)
                    { Http.Send(s, r, 413, "text/plain", Encoding.UTF8.GetBytes("Too large"), false, null); return; }
                }
                if (r.Method == "POST" && (Streamed(r) ? !Http.OpenStream(s, r, r.Device == null ? MaxUnknownDeviceBody : MaxStream) : !Http.ReadBody(s, r, r.Device == null ? MaxUnknownDeviceBody : MaxBody))) return;
                if (r.Device != null) { access.NoteGood(); NoteDoor(r.Device, r.HomeDoor); }       // 6.1 (WP-17); 6.8.11: which way this phone is using now (Beam's "busy" is told per way)
                if (r.Device != null && access.NoteContact(r.Device, self)) Changed();   // 4.5.3: a paired phone has reached this address (it need not be re-paired here)
                if (r.Device != null) access.NoteClient(r.Device, Http.Header(r, "User-Agent"));   // 7.2.0: the app or a browser (Devices shows it)
                bool keep = !"close".Equals(Http.Header(r, "Connection"), StringComparison.OrdinalIgnoreCase);
                // the app frame itself comes from Velora (a plugged-in gallery has no page files of its own)
                if (r.Method != "POST" && (r.Path == "/" || r.Path == "/index.html" || r.Path.StartsWith("/app/") || r.Path == "/manifest.webmanifest" || r.Path == "/sw.js" || r.Path == "/favicon.ico"))
                {
                    string name = r.Path == "/" || r.Path == "/index.html" ? "index.html" : r.Path == "/favicon.ico" ? "icons/favicon.ico" : r.Path.StartsWith("/app/") ? r.Path.Substring(5) : r.Path.Substring(1);
                    AppFile(s, r, name, keep);
                }
                else if (r.Path.StartsWith("/api/v1/"))
                {
                    if (r.Device == null && r.Path != "/api/v1/hello" && r.CookieDevice != null) Http.JsonReply(s, r, 401, "{\"error\":\"This phone must prove itself with its key.\",\"locked\":true,\"proof\":true}", keep);   // 6.8.9: a known phone whose proof ran out - never counted as a bad request
                    else if (r.Device == null && r.Path != "/api/v1/hello") { access.NoteBad(); Http.JsonReply(s, r, 401, "{\"error\":\"This phone is not paired.\",\"unpaired\":true}", keep); }
                    // (4.4) as on the laptop's door: a POST must come from Velora's own page (same origin + the Velora header)
                    else if (r.Method == "POST" && (!SameOrigin(r) || Http.Header(r, "X-Velora") != "1")) { Http.JsonReply(s, r, 403, "{\"error\":\"refused\"}", keep); }
                    else Api(r, s, keep, r.Device != null ? "phone" : null, null);
                    if (r.Stream != null && r.Stream.Left > 0 && r.Stream.Left <= 1024 * 1024) r.Stream.Drain();   // a small refused body is read off first, so the answer is not lost to a connection reset
                    if (r.Stream != null && r.Stream.Left > 0) return;                      // 6.3: a body that was not read to the end: the connection cannot be reused
                }
                else
                {
                    // 6.3 (Beam): while a file transfer is moving, the gallery, the photos and the songs wait (the hotspot is for the transfer)
                    if (r.Device != null && IsGalleryTraffic(r.Path) && BeamBusy) { Http.JsonReply(s, r, 423, "{\"beamBusy\":true,\"error\":\"A file transfer is running. The gallery waits for it.\"}", keep); if (!keep) return; continue; }
                    MuseDoor d; string gf; lock (gate) { d = gallery; gf = galleryFolder; }
                    if (d != null && !access.IsShared(gf)) d = null;              // an open folder NOT shared with phones: the phone gets nothing of it
                    if (!(d ?? frame).ServeRemoteOne(r, s, keep, access)) return;
                }
                if (!keep) return;
            }
        }

        // ================= HTTP =================

        private void AcceptLoop()
        {
            while (!closed)
            {
                TcpClient c;
                try { c = listener.AcceptTcpClient(); }
                catch { if (closed) return; Thread.Sleep(50); continue; }
                ThreadPool.QueueUserWorkItem(_ => Serve(c));
            }
        }

        private void Serve(TcpClient c)
        {
            using (c)
            {
                try
                {
                    c.ReceiveTimeout = 30000; c.SendTimeout = 30000; c.NoDelay = true;
                    Stream s = c.GetStream();
                    for (int n = 0; n < 100 && !closed; n++)
                    {
                        HttpReq r = Http.Read(s);
                        if (r == null) return;
                        if (r.Method == "POST" && (Streamed(r) ? !Http.OpenStream(s, r, MaxStream) : !Http.ReadBody(s, r, MaxBody))) { Http.Send(s, r, 413, "text/plain", Encoding.UTF8.GetBytes("Too large"), false, null); return; }
                        bool keep = !"close".Equals(Http.Header(r, "Connection"), StringComparison.OrdinalIgnoreCase);
                        Handle(r, s, keep);
                        if (r.Stream != null && r.Stream.Left > 0 && r.Stream.Left <= 1024 * 1024) r.Stream.Drain();   // a small refused body is read off first, so the answer is not lost to a connection reset
                        if (r.Stream != null && r.Stream.Left > 0) return;
                        if (!keep) return;
                    }
                }
                catch (System.Exception dx) { Diag.Note("Server", dx); }
            }
        }

        private bool HostOk(HttpReq r)
        {
            string h = Http.Header(r, "Host");
            if (r.Remote) return r.Self.Length > 8 && h == r.Self.Substring(r.Self.IndexOf("//") + 2);
            return h == "127.0.0.1:" + Port || h == "localhost:" + Port;
        }

        private bool SameOrigin(HttpReq r)
        {
            string origin = Http.Header(r, "Origin");
            if (r.Remote) return origin == r.Self;
            return origin == "http://127.0.0.1:" + Port || origin == "http://localhost:" + Port;
        }

        private void Handle(HttpReq r, Stream s, bool keep)
        {
            if (r.Method != "GET" && r.Method != "HEAD" && r.Method != "POST") { Http.Send(s, r, 405, "text/plain", Encoding.UTF8.GetBytes("Not allowed"), false, null); return; }
            if (!HostOk(r)) { Http.Send(s, r, 421, "text/plain", Encoding.UTF8.GetBytes("Wrong host"), false, null); return; }
            if (r.Method == "POST" && (!SameOrigin(r) || Http.Header(r, "X-Velora") != "1"))
            { Http.JsonReply(s, r, 403, "{\"error\":\"refused\"}", false); return; }

            Session ses = SessionOf(r);
            string p = r.Path;

            // ---- open to everyone on this PC: the app frame, the hello, the entry handshake ----
            if (r.Method != "POST")
            {
                if (p == "/" || p == "/index.html") { AppFile(s, r, "index.html", keep); return; }
                if (p.StartsWith("/app/")) { AppFile(s, r, p.Substring(5), keep); return; }
                if (p == "/manifest.webmanifest") { AppFile(s, r, "manifest.webmanifest", keep); return; }
                if (p == "/sw.js") { AppFile(s, r, "sw.js", keep); return; }
                if (p == "/favicon.ico") { AppFile(s, r, "icons/favicon.ico", keep); return; }
                // 7.2.0: Devices > "Save the Android app file": the laptop's own window may download it (to hand it over by cable or Quick Share)
                if (p == "/velora.apk")
                {
                    string apk = Path.Combine(appDir, "apk", "velora.apk");
                    if (File.Exists(apk)) Http.Send(s, r, 200, "application/vnd.android.package-archive", File.ReadAllBytes(apk), keep, new string[] { "Content-Disposition: attachment; filename=\"Velora.apk\"" });
                    else NotFound(s, r, keep);
                    return;
                }
                if (p == "/enter") { Enter(r, s, keep); return; }
            }
            if (p.StartsWith("/api/v1/")) { Api(r, s, keep, ses != null ? ses.Kind : null, ses); return; }

            // ---- everything else is the gallery: a session AND an open (mounted) gallery ----
            if (ses == null) { Locked(s, r, keep, "Velora is locked", "Open it from the Velora app."); return; }
            MuseDoor d; lock (gate) d = gallery;
            if (d == null || d.Closed) { Locked(s, r, keep, "Nothing is open", "Open a folder in Velora first."); return; }
            d.ServeMounted(r, s, keep);
        }

        private static void Locked(Stream s, HttpReq r, bool keep, string title, string text)
        {
            if (r.Path.StartsWith("/api/")) Http.JsonReply(s, r, 401, "{\"locked\":true}", keep);
            else Http.Send(s, r, 401, "text/html; charset=utf-8", Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8><title>Velora</title><body style=\"margin:0;min-height:100vh;display:grid;place-items:center;background:#0b0910;color:#f5f2fb;font:15px 'Segoe UI',system-ui,sans-serif;text-align:center\"><div><h1 style=\"font:300 30px Bahnschrift,sans-serif;letter-spacing:.18em;text-transform:uppercase\">" + title + "</h1><p style='color:#b9b1cc'>" + text + "</p></div>"), keep, null);
        }

        private void AppFile(Stream s, HttpReq r, string name, bool keep)
        {
            // only the app's own files: lower-case names, at most three folders deep, known types, no ".."
            if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"^[a-z0-9-]+(/[a-z0-9-]+){0,3}\.(html|css|js|svg|png|ico|webmanifest|woff2|woff|pdf)$")) { NotFound(s, r, keep); return; }
            string root = Path.GetFullPath(appDir).TrimEnd('\\');
            string path = Path.GetFullPath(Path.Combine(root, name.Replace('/', '\\')));
            if (!path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) { NotFound(s, r, keep); return; }
            string ext = Path.GetExtension(name).ToLowerInvariant();
            string type = ext == ".html" ? "text/html; charset=utf-8" : ext == ".css" ? "text/css; charset=utf-8" : ext == ".js" ? "text/javascript; charset=utf-8"
                : ext == ".svg" ? "image/svg+xml" : ext == ".png" ? "image/png" : ext == ".ico" ? "image/x-icon" : ext == ".woff2" ? "font/woff2" : ext == ".woff" ? "font/woff" : ext == ".pdf" ? "application/pdf"
                : "application/manifest+json";
            // the font is not private and never changes under its name (a new version gets a new name): kept for a year,
            // so the phone downloads it once. Everything else stays "no-store".
            string[] extra = name.StartsWith("fonts/") ? new[] { "Cache-Control: public, max-age=31536000, immutable" } : null;
            // 6.8.12: the PHONE's app page may use the camera for the "Scan a Velora code" box (core/scanner.js) and nothing else: no microphone, no location. The laptop's window and every other reply keep the camera off.
            if (r.Remote && name == "index.html") extra = new[] { "Permissions-Policy: camera=(self), microphone=(), geolocation=(), payment=(), usb=()" };
            Http.Send(s, r, 200, type, File.ReadAllBytes(path), keep, extra);
        }

        private void GalleryFolders(HttpReq r, Stream s, bool keep, string kind)
        {
            if (kind == "phone") { Http.JsonReply(s, r, 403, "{\"pcOnly\":true}", keep); return; }
            IGalleryFolders host2 = host as IGalleryFolders;
            if (host2 == null) { Http.JsonReply(s, r, 503, "{\"error\":\"not available\"}", keep); return; }
            List<string[]> list;
            try { list = host2.GalleryFolders(); } catch (Exception ex) { Http.JsonReply(s, r, 503, "{\"error\":" + Http.Json(ex.Message) + "}", keep); return; }
            if (r.Method == "POST")
            {
                string id = Http.Arg(r, "id"), show = Http.Arg(r, "show"), sub = Http.Arg(r, "sub"), on = Http.Arg(r, "on"), every = Http.Arg(r, "all");
                string[] f = list.Find(x => x[0] == id);
                if (f == null) { Http.JsonReply(s, r, 400, "{\"error\":\"No such folder.\"}", keep); return; }
                if (show == "0" || show == "1") GalleryChoice.SetShows(id, show == "1");
                else if ((every == "0" || every == "1") && f[3] != null) GalleryChoice.SetAllSubs(id, GalleryChoice.Subfolders(f[3]).ConvertAll(x => x[1]), every == "1");   // 5.1.2: tick / untick all
                else if ((on == "0" || on == "1") && f[3] != null && GalleryChoice.Subfolders(f[3]).Exists(x => x[1] == sub)) GalleryChoice.SetSub(id, sub, on == "1");
                else { Http.JsonReply(s, r, 400, "{\"error\":\"Open the folder first to choose its subfolders.\"}", keep); return; }
                host2.GalleryChoiceChanged(id);
                Changed();
                Http.JsonReply(s, r, 200, "{\"ok\":true}", keep);
                return;
            }
            StringBuilder sb = new StringBuilder("{\"folders\":[");
            for (int i = 0; i < list.Count; i++) { if (i > 0) sb.Append(','); GalleryChoice.AppendJson(sb, list[i][0], list[i][1], list[i][2], list[i][3]); }
            Http.JsonReply(s, r, 200, sb.Append("]}").ToString(), keep);
        }

        private static void NotFound(Stream s, HttpReq r, bool keep) { Http.Send(s, r, 404, "text/plain", Encoding.UTF8.GetBytes("Not found"), keep, null); }

    }
}
