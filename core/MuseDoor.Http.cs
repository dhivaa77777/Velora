// SecureFolder - MuseDoor.Http.cs
// Part of class MuseDoor (split from MuseDoor.cs for readability: the code is unchanged). 
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SecureFolder
{
    internal sealed partial class MuseDoor
    {
        // ---------------- HTTP ----------------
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
                    c.ReceiveTimeout = 15000; c.SendTimeout = 30000; c.NoDelay = true;
                    Stream s = c.GetStream();
                    // keep-alive: up to 100 requests per connection (the gallery asks for many photos)
                    for (int n = 0; n < 100; n++)
                    {
                        HttpReq r = Read(s);
                        if (r == null) return;
                        if (r.Method == "POST" && !ReadBody(s, r)) return;
                        bool keep = !closed && !"close".Equals(Header(r, "Connection"), StringComparison.OrdinalIgnoreCase);
                        Handle(r, s, keep);
                        if (!keep) return;
                    }
                }
                catch (System.Exception dx) { Diag.Note("MuseDoor.Http", dx); }
            }
        }

        private static HttpReq Read(Stream s) { return Http.Read(s); }

        private static string Header(HttpReq r, string name) { return Http.Header(r, name); }

        private bool HostOk(HttpReq r)
        {
            string h = Header(r, "Host");
            if (r.Remote) return r.Self.Length > 8 && h == r.Self.Substring(r.Self.IndexOf("//") + 2);   // the phone door: its own address only
            return h == "127.0.0.1:" + Port || h == "localhost:" + Port;
        }

        /// <summary>A POST from the page itself: its own origin (other websites cannot fake this in a browser).</summary>
        private bool SameOrigin(HttpReq r)
        {
            string origin = Header(r, "Origin");
            if (r.Remote) return origin == r.Self;
            return origin == "http://127.0.0.1:" + Port || origin == "http://localhost:" + Port;
        }

        private bool Authorized(HttpReq r)
        {
            if (r.Remote) return r.Device != null && !gate && !closed;       // a remembered phone (never the laptop's session key)
            if (mounted) return !closed;                                   // Velora: the server checked this window's session
            string cookie = Header(r, "Cookie");
            foreach (string part in cookie.Split(';'))
            {
                string p = part.Trim();
                if (p.StartsWith(CookieName + "=") && SameKey(p.Substring(CookieName.Length + 1))) return true;
            }
            return false;
        }

        private bool SameKey(string given)
        {
            if (gate) return false;                           // the gate never lets anyone in
            if (closed) return false;                         // a closed door's key never works again
            if (given == null || given.Length != key.Length) return false;
            int diff = 0;
            for (int i = 0; i < key.Length; i++) diff |= key[i] ^ given[i];
            return diff == 0;
        }

        private void Handle(HttpReq r, Stream s, bool keep)
        {
            if (closed)
            {
                // a connection the browser kept open from before the door closed: answer "locked" and hang up
                if (r.Path.StartsWith("/api/")) Send(s, r, 401, "application/json", Encoding.UTF8.GetBytes("{\"locked\":true}"), false, null);
                else Send(s, r, 401, "text/html; charset=utf-8", Page("Muse is locked", "Open it again from Velora."), false, null);
                return;
            }
            if (r.Method != "GET" && r.Method != "HEAD" && r.Method != "POST") { Send(s, r, 405, "text/plain", Encoding.UTF8.GetBytes("Not allowed"), keep, null); return; }
            if (!HostOk(r)) { Send(s, r, 421, "text/plain", Encoding.UTF8.GetBytes("Wrong host"), false, null); return; }
            if (PublicRoute(r, s, keep)) return;                         // the app frame + the open/claim handshake (MuseDoor.Gate.cs)
            // 6.0 (WP-08): a request another website started in the browser (it says so itself) is refused; the page's own requests say same-origin
            if (string.Equals(Header(r, "Sec-Fetch-Site"), "cross-site", StringComparison.OrdinalIgnoreCase) && r.Path != "/open") { Send(s, r, 403, "text/plain", Encoding.UTF8.GetBytes("Refused"), false, null); return; }
            if (gate)
            {
                // the gate has no folder: everything else is "locked"
                if (r.Path.StartsWith("/api/")) Send(s, r, 401, "application/json", Encoding.UTF8.GetBytes("{\"locked\":true,\"gate\":true}"), keep, null);
                else Send(s, r, 401, "text/plain", Encoding.UTF8.GetBytes("Locked"), keep, null);
                return;
            }
            if (r.Method == "POST")
            {
                // only the Muse page itself may ask for a change: its own origin + a header other sites cannot send without asking first
                if (!SameOrigin(r) || (Header(r, "X-Muse") != "1" && Header(r, "X-Velora") != "1") || !Authorized(r)) { Send(s, r, 403, "application/json", Encoding.UTF8.GetBytes("{\"error\":\"refused\"}"), false, null); return; }
                Touch(r.Remote);
                if (PhoneAdmin(r, s, keep)) return;                      // the laptop's phone settings (MuseDoor.Phone.cs)
                if (r.Path == "/api/save") { Save(s, r, keep); return; }
                if (r.Path == "/api/favs") { Fav(s, r, keep); return; }
                if (r.Path == "/api/marks") { Marks(s, r, keep); return; }
                if (r.Path == "/api/book-song") { BookSong(s, r, keep); return; }                // 7.6.3 (MuseDoor.SaveAdd.cs)
                if (r.Path == "/api/add") { AddPhoto(s, r, keep); return; }
                if (r.Path == "/api/atelier") { AtelierSave(s, r, keep); return; }                 // 7.2.0 (MuseDoor.Atelier.cs)
                if (r.Path == "/api/atelier/faces") { AtelierFaces(s, r, keep); return; }         // 7.5.0 (the picture reader)
                if (r.Path == "/api/atelier/ask") { AtelierAskOut(s, r, keep); return; }          // 7.6.0: a phone, before a video goes to its Downloads
                if (r.Path == "/api/atelier/send") { AtelierSend(s, r, keep); return; }           // 7.6.0
                if (r.Path == "/api/people/columns" || r.Path == "/api/people/cells") { PeopleChange(s, r, keep); return; }   // 7.0.0 (People info; MuseDoor.People.cs) - the laptop only
                if (r.Path == "/api/cast") { CastSend(s, r, keep); return; }                    // 6.2 (Cast to laptop; MuseDoor.Cast.cs)
                Send(s, r, 404, "application/json", Encoding.UTF8.GetBytes("{\"error\":\"unknown\"}"), keep, null);
                return;
            }

            if (r.Path == "/open")
            {
                if (r.Remote) { NotFound(s, r, keep); return; }             // the laptop's session key never works from a phone
                string given = "";
                foreach (string kv in r.Query.Split('&')) if (kv.StartsWith("k=")) given = kv.Substring(2);
                if (!SameKey(given)) { Send(s, r, 403, "text/html; charset=utf-8", Page("This Muse link is no longer valid", "Open the gallery again from Velora."), keep, null); return; }
                Touch();
                // the key leaves the address bar: keep it as a cookie only this site can use, then go to the gallery
                Send(s, r, 303, "text/plain", new byte[0], keep, new string[] {
                    "Location: /",
                    "Set-Cookie: " + CookieName + "=" + key + "; Path=/; HttpOnly; SameSite=Strict" });
                return;
            }

            if (!Authorized(r))
            {
                if (r.Path.StartsWith("/api/")) Send(s, r, 401, "application/json", Encoding.UTF8.GetBytes("{\"locked\":true}"), keep, null);
                else Send(s, r, 401, "text/html; charset=utf-8", Page("Muse is locked", "Open it from Velora: choose the folder, then Gallery."), keep, null);
                return;
            }
            Touch(r.Remote);
            if (PhoneAdmin(r, s, keep)) return;

            if (r.Path == "/api/ping")
            {
                // the small 5-second check: the announced version + the warm-up progress (so pages show progress without
                // downloading the list); "active=1" = someone is really using a page right now (counts against auto-lock)
                if (Arg(r, "active") == "1") Interlocked.Exchange(ref lastActiveTicks, DateTime.UtcNow.Ticks);
                int v; lock (scanLock) v = libVersion;
                Send(s, r, 200, "application/json", Encoding.UTF8.GetBytes("{\"ok\":true,\"v\":" + v + ",\"warm\":[" + warmDone + "," + warmTotal + "]}"), keep, null);
                return;
            }
            if (r.Path == "/api/library")
            {
                string json;
                lock (scanLock) json = libraryJson;
                if (json == null) json = "{\"loading\":true,\"scanned\":" + scanned + "}";
                Send(s, r, 200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json), keep, null);
                return;
            }
            if (r.Path.StartsWith("/api/file/")) { Download(s, r, r.Path.Substring(10), keep); return; }
            if (r.Path.StartsWith("/api/atelier/take/")) { AtelierTake(s, r, r.Path.Substring(18), keep); return; }
            if (r.Path == "/api/added") { Added(s, r, keep); return; }
            if (r.Path == "/api/people") { PeopleReply(s, r, keep); return; }                              // 7.0.0 (People info; MuseDoor.People.cs)
            if (r.Path == "/api/datehints") { DateHintsReply(s, r, keep); return; }              // 6.1 (Date Detective; MuseDoor.Dates.cs)
            if (r.Path == "/api/places") { PlacesReply(s, r, keep); return; }                 // 6.0 (Places page; Library: MuseDoor.Places.cs)
            if (r.Path == "/api/cast") { CastAsk(s, r, keep); return; }                         // 6.2 (Cast to laptop; MuseDoor.Cast.cs)
            if (r.Path.StartsWith("/o/")) { Original(s, r, keep); return; }
            if (r.Path.StartsWith("/z/"))
            {
                // 6.0 (WP-12): the zoomed-in part of one photo: /z/<key>?x=&y=&w=&h=&px= (fractions of the picture; px at most 2400)
                int zid; Photo zp = Find(r.Path.Substring(3), out zid);
                double zx, zy, zw, zh; int zpx;
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                if (zp == null || !double.TryParse(Arg(r, "x"), System.Globalization.NumberStyles.Float, inv, out zx) || !double.TryParse(Arg(r, "y"), System.Globalization.NumberStyles.Float, inv, out zy)
                    || !double.TryParse(Arg(r, "w"), System.Globalization.NumberStyles.Float, inv, out zw) || !double.TryParse(Arg(r, "h"), System.Globalization.NumberStyles.Float, inv, out zh)
                    || !int.TryParse(Arg(r, "px"), out zpx) || zw <= 0 || zh <= 0 || zx < 0 || zy < 0 || zx + zw > 1.001 || zy + zh > 1.001) { NotFound(s, r, keep); return; }
                zpx = Math.Max(256, Math.Min(2400, zpx));
                byte[] zimg = null;
                encoders.WaitOne();
                try { zimg = closed ? null : Region(zp, zx, zy, zw, zh, zpx); } catch (Exception zex) { Program.Trace("muse region failed: " + zex.Message); }
                finally { encoders.Release(); }
                if (zimg == null) { NotFound(s, r, keep); return; }
                Send(s, r, 200, "image/jpeg", zimg, keep, null);
                return;
            }
            if (r.Path.StartsWith("/t/") || r.Path.StartsWith("/g/") || r.Path.StartsWith("/m/") || r.Path.StartsWith("/l/"))
            {
                int id;
                Photo p = Find(r.Path.Substring(3), out id);
                if (p == null) { NotFound(s, r, keep); return; }
                string type;
                byte[] img = Copy(id, p, r.Path[1] == 't' ? SmallPx : r.Path[1] == 'g' ? GridPx : r.Path[1] == 'm' ? MediumPx : LargePx, out type);
                if (img == null) { NotFound(s, r, keep); return; }
                Send(s, r, 200, type, img, keep, null);
                return;
            }
            NotFound(s, r, keep);
        }
    }
}
