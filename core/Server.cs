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
            System.Threading.ThreadPool.QueueUserWorkItem(_ => { try { AppPolicy.StartCheck(); } catch { } });   // 5.1: the policy checks itself once (trace log)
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
            try { if (listener != null) listener.Stop(); } catch { }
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
            if (old != null && old != door) try { old.Dispose(); } catch { }
            Changed();
        }

        /// <summary>Closes the gallery (the folder locked): its memory copies are dropped at once.</summary>
        public void Unmount()
        {
            MuseDoor old;
            lock (gate) { old = gallery; gallery = null; galleryFolder = null; }
            if (old != null) try { old.Dispose(); } catch { }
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
        public void ServeRemote(Stream s, string self, PhoneAccess access)
        {
            for (int n = 0; n < 100 && !closed; n++)
            {
                HttpReq r = Http.Read(s);
                if (r == null) return;
                if (r.Method == "POST" && !Http.ReadBody(s, r, MaxBody)) return;
                r.Remote = true; r.Self = self;
                r.Device = access.DeviceFromCookie(Http.Header(r, "Cookie"));
                if (r.Device != null && access.NoteContact(r.Device, self)) Changed();   // 4.5.3: a paired phone has reached this address (it need not be re-paired here)
                bool keep = !"close".Equals(Http.Header(r, "Connection"), StringComparison.OrdinalIgnoreCase);
                if (!HostOk(r)) { Http.Send(s, r, 421, "text/plain", Encoding.UTF8.GetBytes("Wrong host"), false, null); return; }
                // the app frame itself comes from Velora (a plugged-in gallery has no page files of its own)
                if (r.Method != "POST" && (r.Path == "/" || r.Path == "/index.html" || r.Path.StartsWith("/app/") || r.Path == "/manifest.webmanifest" || r.Path == "/sw.js" || r.Path == "/favicon.ico"))
                {
                    string name = r.Path == "/" || r.Path == "/index.html" ? "index.html" : r.Path == "/favicon.ico" ? "icons/favicon.ico" : r.Path.StartsWith("/app/") ? r.Path.Substring(5) : r.Path.Substring(1);
                    AppFile(s, r, name, keep);
                }
                else if (r.Path.StartsWith("/api/v1/"))
                {
                    if (r.Device == null && r.Path != "/api/v1/hello") { Http.JsonReply(s, r, 401, "{\"error\":\"This phone is not paired.\",\"unpaired\":true}", keep); }
                    // (4.4) as on the laptop's door: a POST must come from Velora's own page (same origin + the Velora header)
                    else if (r.Method == "POST" && (!SameOrigin(r) || Http.Header(r, "X-Velora") != "1")) { Http.JsonReply(s, r, 403, "{\"error\":\"refused\"}", keep); }
                    else Api(r, s, keep, r.Device != null ? "phone" : null, null);
                }
                else
                {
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
                        if (r.Method == "POST" && !Http.ReadBody(s, r, MaxBody)) { Http.Send(s, r, 413, "text/plain", Encoding.UTF8.GetBytes("Too large"), false, null); return; }
                        bool keep = !"close".Equals(Http.Header(r, "Connection"), StringComparison.OrdinalIgnoreCase);
                        Handle(r, s, keep);
                        if (!keep) return;
                    }
                }
                catch { }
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

        // ================= the API =================

        private void Api(HttpReq r, Stream s, bool keep, string kind, Session ses)
        {
            string p = r.Path.Substring("/api/v1".Length);
            if (p == "/hello" && r.Method != "POST")
            {
                MuseDoor d; lock (gate) d = gallery;
                Http.JsonReply(s, r, 200, "{\"app\":\"Velora\",\"version\":" + Http.Json(version) + ",\"session\":" + Http.Json(kind)
                    + ",\"gallery\":" + Http.Json(kind != null && d != null ? galleryFolder : null)
                    // 5.1: what the installer found about this PC's graphics chip (GpuEngine.cs) - for the laptop's own window only
                    + (kind != null && kind != "phone" ? ",\"gpu\":" + Http.Json(GpuEngine.InstallState) + ",\"gpuName\":" + Http.Json(GpuEngine.InstallName) : "") + "}", keep);
                return;
            }
            // asking to be let in is the only thing a page without a session may do
            if (p == "/prompts" && r.Method == "POST" && Http.Arg(r, "kind") == "session") { AskSession(r, s, keep, kind); return; }
            if (p.StartsWith("/prompts/") && r.Method != "POST" && kind == null) { PromptReply(r, s, keep, null, p.Substring(9)); return; }
            if (kind == null) { Http.JsonReply(s, r, 401, "{\"locked\":true}", keep); return; }

            // 5.1: the Velora policy (core/AppPolicy.cs) - its rules and the live checks, for Settings > Policy (nothing personal)
            if (p == "/policy" && r.Method != "POST") { Http.JsonReply(s, r, 200, AppPolicy.Json(kind != "phone"), keep); return; }

            // 5.1.1: Settings > Gallery folders (core/GalleryChoice.cs). The laptop's own window only: folder and subfolder
            // names never go to a phone, and a phone cannot change what the gallery shows.
            if (p == "/gallery-folders") { GalleryFolders(r, s, keep, kind); return; }

            if (p == "/status" && r.Method != "POST")
            {
                string st;
                try { st = host.StatusJson(); } catch (Exception ex) { Http.JsonReply(s, r, 503, "{\"error\":" + Http.Json(ex.Message) + "}", keep); return; }
                MuseDoor d; lock (gate) d = gallery;
                string gf = d != null ? galleryFolder : null;
                if (kind == "phone")
                {
                    // a phone sees ONLY the folders chosen for phones on the laptop (names of the others never leave it)
                    PhoneAccess pa = phone;
                    st = OnlyFolders(st, id => pa != null && pa.IsShared(id));
                    if (gf != null && (pa == null || !pa.IsShared(gf))) gf = null;
                }
                bool typingOn = kind == "phone" && r.Remote && r.Device != null && phone != null && phone.CanType(r.Device);
                Http.JsonReply(s, r, 200, "{\"session\":" + Http.Json(kind) + ",\"gallery\":" + Http.Json(gf) + ",\"v\":" + Interlocked.Read(ref version_) + ",\"typing\":" + (typingOn ? "true" : "false") + ",\"host\":" + st + "}", keep);
                return;
            }
            if (p == "/events" && r.Method != "POST") { Events(r, s, keep); return; }
            if (p == "/prompts" && r.Method == "POST") { AskOther(r, s, keep, kind, ses); return; }
            if (p.StartsWith("/prompts/") && r.Method != "POST") { PromptReply(r, s, keep, ses, p.Substring(9)); return; }
            if ((p == "/music/library" || p.StartsWith("/music/file/")) && r.Method != "POST") { MusicApi(r, s, keep, p); return; }      // 4.5.5: My songs (a session or a paired phone)
            if (p == "/phone/unlock" && r.Method == "POST") { PhoneUnlock(r, s, keep); return; }
            if (p == "/phone" || p.StartsWith("/phone/")) { PhoneApi(r, s, keep, p); return; }
            if (r.Method == "POST" && p == "/lock-all") { Result(s, r, keep, host.LockAll()); Changed(); return; }
            if (r.Method == "POST" && p.StartsWith("/folders/") && p.EndsWith("/lock"))
            {
                string id = p.Substring(9, p.Length - 9 - 5);
                if (kind == "phone" && (phone == null || !phone.IsShared(id))) { Http.JsonReply(s, r, 403, "{\"error\":\"Not shared with phones.\"}", keep); return; }
                Result(s, r, keep, host.Lock(id)); Changed(); return;
            }
            if (r.Method == "POST" && p == "/session/end")
            {
                if (ses != null) lock (gate) sessions.Remove(ses.Token);
                Http.Send(s, r, 200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes("{\"ok\":true}"), keep,
                    new string[] { "Set-Cookie: " + CookieName + "=; Path=/; HttpOnly; SameSite=Strict; Max-Age=0" });
                return;
            }
            Http.JsonReply(s, r, 404, "{\"error\":\"unknown\"}", keep);
        }

        /// <summary>GET /api/v1/music/library (the list) and GET /api/v1/music/file/ID (one song, with Range). Only songs of the folders in music-folders.txt.</summary>
        private void MusicApi(HttpReq r, Stream s, bool keep, string p)
        {
            MusicLibrary m = Music;
            if (p == "/music/library") { Http.JsonReply(s, r, 200, m.Json(), keep); return; }
            MusicTrack t = m.Find(p.Substring("/music/file/".Length));
            if (t == null) { Http.JsonReply(s, r, 404, "{\"error\":\"not found\"}", keep); return; }
            Http.SendFile(s, r, t.Path, t.Type, keep);
        }

        private static string Ms(DateTime t)
        {
            if (t == DateTime.MinValue) return "0";
            return ((t.ToUniversalTime().Ticks - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks) / TimeSpan.TicksPerMillisecond).ToString();
        }

        private static void Result(Stream s, HttpReq r, bool keep, string err)
        {
            if (err == null) Http.JsonReply(s, r, 200, "{\"ok\":true}", keep);
            else Http.JsonReply(s, r, 409, "{\"error\":" + Http.Json(err) + "}", keep);
        }

        private void Events(HttpReq r, Stream s, bool keep)
        {
            long since; long.TryParse(Http.Arg(r, "since"), out since);
            DateTime until = DateTime.UtcNow.AddSeconds(25);
            long v;
            lock (evLock)
            {
                while ((v = version_) <= since && !closed)
                {
                    int left = (int)(until - DateTime.UtcNow).TotalMilliseconds;
                    if (left <= 0) break;
                    Monitor.Wait(evLock, left);
                }
            }
            Http.JsonReply(s, r, 200, "{\"v\":" + v + "}", keep);
        }

    }
}
