// SecureFolder - MuseDoor.Phone.cs
// Part of class MuseDoor: Muse on a phone (see Phone.cs and PhoneServer.cs).
//   PHONE side (https://<laptop address>:8766, encrypted):
//     GET  /pair?c=CODE           from the QR code: opens the page in pairing mode
//     GET  /api/pair/info?c=CODE  the 4-digit number to compare with the laptop
//     POST /api/pair/claim?c=CODE&name=...   (same origin + X-Muse) the laptop asks you; yes = this phone is remembered
//     GET  /ca.crt                the certificate to install once on the phone (public part only)
//     GET  /api/phone/me          {"paired":true/false,"name":...}
//     everything else             only for a remembered phone (its device cookie); same pages and photos as the laptop
//   LAPTOP side (http://127.0.0.1, with this session's key):
//     GET  /api/phone/status      on/off, the addresses it listens on (or why not), remembered phones
//     POST /api/phone/enable?on=1|0     POST /api/phone/pair     POST /api/phone/remove?id=
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SecureFolder
{
    internal sealed partial class MuseDoor
    {
        /// <summary>Phone settings and remembered phones (set by the agent on every door and on the gate).</summary>
        public PhoneAccess Phone;

        /// <summary>Serves one encrypted phone connection (called by PhoneServer after the TLS handshake).</summary>
        public void ServeRemote(Stream s, string self, PhoneAccess access)
        {
            for (int n = 0; n < 100; n++)
            {
                HttpReq r = Read(s);
                if (r == null) return;
                if (r.Method == "POST" && !ReadBody(s, r)) return;
                r.Remote = true; r.Self = self;
                r.Device = access.DeviceFromCookie(Header(r, "Cookie"));                bool keep = !closed && !"close".Equals(Header(r, "Connection"), StringComparison.OrdinalIgnoreCase);
                if (!ServeRemoteOne(r, s, keep, access)) return;
                if (!keep) return;
            }
        }

        /// <summary>One phone request (already marked Remote, Self and Device). False = hang up.</summary>
        public bool ServeRemoteOne(HttpReq r, Stream s, bool keep, PhoneAccess access)
        {
            if (r.Device != null) access.NoteGood();                                    // 6.1 (WP-17)
            if (!HostOk(r)) { Send(s, r, 421, "text/plain", Encoding.UTF8.GetBytes("Wrong host"), false, null); return false; }
            if (!PhoneRoute(r, s, keep, access))
            {
                // an unpaired phone gets only the app frame and the pairing routes
                bool frame = r.Method != "POST" && (r.Path == "/" || r.Path == "/index.html" || r.Path.StartsWith("/app/") || r.Path == "/manifest.webmanifest" || r.Path == "/sw.js" || r.Path == "/favicon.ico" || r.Path == "/api/state");
                if (r.Device == null && !frame) { access.NoteBad(); JsonReply(s, r, 401, "{\"locked\":true,\"unpaired\":true}", keep); }
                else Handle(r, s, keep);
            }
            return true;
        }

        private bool PhoneRoute(HttpReq r, Stream s, bool keep, PhoneAccess access)
        {
            string p = r.Path;
            if (p == "/pair" && r.Method == "GET")
            {
                string hint = Arg(r, "n");                                  // a phone coming back: the name it had (see PhoneAccess.StartPairing)
                if (hint.Length > 60) hint = hint.Substring(0, 60);
                Send(s, r, 303, "text/plain", new byte[0], keep, new string[] { "Location: /#pair=" + Uri.EscapeDataString(Arg(r, "c")) + (hint.Length > 0 ? "&n=" + Uri.EscapeDataString(hint) : "") });
                return true;
            }
            if (p == "/ca.crt" && r.Method == "GET")
            {
                Send(s, r, 200, "application/x-x509-ca-cert", access.CaCertificate, keep, new string[] { "Content-Disposition: attachment; filename=\"Velora-Muse.crt\"" });
                return true;
            }
            if (p == "/api/phone/me" && r.Method == "GET")
            {
                JsonReply(s, r, 200, "{\"paired\":" + (r.Device != null ? "true" : "false") + ",\"name\":" + Json(r.Device != null ? access.DeviceName(r.Device) : "") + ",\"remote\":true}", keep);
                return true;
            }
            if (p == "/api/pair/info" && r.Method == "GET")
            {
                string num = access.PairingNumber(Arg(r, "c"));
                JsonReply(s, r, num != null ? 200 : 404, num != null ? "{\"number\":\"" + num + "\"}" : "{\"error\":\"This pairing code has expired. Make a new one on the laptop.\"}", keep);
                return true;
            }
            if (p == "/api/pair/claim" && r.Method == "POST")
            {
                if (!SameOrigin(r) || (Header(r, "X-Muse") != "1" && Header(r, "X-Velora") != "1")) { JsonReply(s, r, 403, "{\"error\":\"refused\"}", false); return true; }
                string name = Arg(r, "name");
                if (name.Length == 0 || name.Length > 60) name = "Phone";
                string cookie = access.Claim(Arg(r, "c"), name);           // waits for your answer on the laptop
                if (cookie == null) { JsonReply(s, r, 403, "{\"error\":\"Not paired (refused on the laptop, or the code expired).\"}", keep); return true; }
                Send(s, r, 200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes("{\"ok\":true}"), keep, new string[] { PhoneAccess.CookieHeader(cookie) });
                return true;
            }
            return false;
        }

        /// <summary>The laptop's phone settings (only from the laptop itself, with this session's key). True when answered.</summary>
        private bool PhoneAdmin(HttpReq r, Stream s, bool keep)
        {
            if (r.Remote || !r.Path.StartsWith("/api/phone/")) return false;
            PhoneAccess a = Phone;
            if (a == null) { JsonReply(s, r, 503, "{\"error\":\"Phone access is not available.\"}", keep); return true; }
            if (r.Path == "/api/phone/status" && r.Method == "GET")
            {
                List<string> addrs = a.Addresses != null ? a.Addresses() : new List<string>();
                StringBuilder sb = new StringBuilder("{\"enabled\":");
                sb.Append(a.Enabled ? "true" : "false").Append(",\"addresses\":[");
                for (int i = 0; i < addrs.Count; i++) { if (i > 0) sb.Append(','); sb.Append(Json(addrs[i])); }
                sb.Append("],\"why\":").Append(Json(a.Why != null ? a.Why() : "")).Append(",\"phones\":[");
                List<PhoneDevice> list = a.Devices;
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"id\":").Append(Json(list[i].Id)).Append(",\"name\":").Append(Json(list[i].Name))
                      .Append(",\"added\":").Append(Json(list[i].Added.ToLocalTime().ToString("d MMM yyyy")))
                      .Append(",\"seen\":").Append(Json(list[i].LastSeen.ToLocalTime().ToString("d MMM, HH:mm"))).Append('}');
                }
                JsonReply(s, r, 200, sb.Append("]}").ToString(), keep);
                return true;
            }
            if (r.Method != "POST") { NotFound(s, r, keep); return true; }
            if (r.Path == "/api/phone/enable") { a.Enabled = Arg(r, "on") == "1"; JsonReply(s, r, 200, "{\"ok\":true}", keep); return true; }
            if (r.Path == "/api/phone/removeall") { JsonReply(s, r, 200, "{\"ok\":true,\"n\":" + a.RemoveAll() + "}", keep); return true; }
            if (r.Path == "/api/phone/remove") { JsonReply(s, r, 200, "{\"ok\":" + (a.Remove(Arg(r, "id")) ? "true" : "false") + "}", keep); return true; }
            if (r.Path == "/api/phone/pair")
            {
                List<string> addrs = a.Addresses != null ? a.Addresses() : new List<string>();
                if (addrs.Count == 0) { JsonReply(s, r, 409, "{\"error\":" + Json(a.Why != null && a.Why().Length > 0 ? a.Why() : "The phone door is not open yet.") + "}", keep); return true; }
                string match;
                string url = a.StartPairing(addrs[0], out match);
                JsonReply(s, r, 200, "{\"url\":" + Json(url) + ",\"number\":\"" + match + "\",\"address\":" + Json(addrs[0]) + "}", keep);
                return true;
            }
            NotFound(s, r, keep);
            return true;
        }
    }
}
