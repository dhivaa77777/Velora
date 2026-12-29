// SecureFolder - MuseDoor.Phone.cs
// Part of class MuseDoor: Muse on a phone (see Phone.cs and PhoneServer.cs).
//   PHONE side (https://<laptop address>:8766, encrypted):
//     GET  /pair?c=CODE           from the QR code: opens the page in pairing mode
//     GET  /api/pair/info?c=CODE  the 4-digit number to compare with the laptop
//     POST /api/pair/claim?c=CODE&name=...   (same origin + X-Muse) the laptop asks you; yes = this phone is remembered
//     GET  /ca.crt                the certificate to install once on the phone (public part only)
//     GET  /ca.mobileconfig, /ca-ios.crt   the same certificate for an iPhone (6.7): a one-payload profile, or the plain file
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
                string cookieDevice;
                r.Device = access.DeviceFromRequest(Header(r, "Cookie"), out cookieDevice);              // 6.8.9: a phone with a device key also needs its proof cookie
                r.CookieDevice = cookieDevice;
                bool keep = !closed && !"close".Equals(Header(r, "Connection"), StringComparison.OrdinalIgnoreCase);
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
                if (r.Device == null && !frame && r.CookieDevice != null) JsonReply(s, r, 401, "{\"locked\":true,\"proof\":true}", keep);       // 6.8.9: a known phone whose proof ran out is told to prove itself - not a bad request
                else if (r.Device == null && !frame) { access.NoteBad(); JsonReply(s, r, 401, "{\"locked\":true,\"unpaired\":true}", keep); }
                else Handle(r, s, keep);
            }
            return true;
        }

        private bool PhoneRoute(HttpReq r, Stream s, bool keep, PhoneAccess access)
        {
            string p = r.Path;
            // 7.6.0: a phone keeps an Atelier video only in a folder that is shared with phones (MuseDoor.Atelier.cs does the rest)
            if (p == "/api/atelier" && r.Method == "POST" && r.Device != null && Arg(r, "folder").Length > 0 && !access.IsShared(Arg(r, "folder")))
            { JsonReply(s, r, 403, "{\"error\":\"This folder is not shared with phones.\"}", keep); return true; }
            if (p == "/pair" && r.Method == "GET")
            {
                string hint = Arg(r, "n");                                  // a phone coming back: the name it had (see PhoneAccess.StartPairing)
                if (hint.Length > 60) hint = hint.Substring(0, 60);
                string loc = "Location: /#pair=" + Uri.EscapeDataString(Arg(r, "c")) + (hint.Length > 0 ? "&n=" + Uri.EscapeDataString(hint) : "");
                // 6.8.11: on the HOME door the phone that opened the pairing link with a valid code gets a short pairing cookie, so the page and the certificate files are let in (they carry no code)
                Send(s, r, 303, "text/plain", new byte[0], keep, r.HomeDoor ? new string[] { loc, access.NewPairSession() } : new string[] { loc });
                return true;
            }
            // the certificate downloads: ONE table for every kind of phone (PhoneCerts.cs); /ca.crt is exactly what Android has always got
            PhoneCertOffer offer = r.Method == "GET" ? PhoneCerts.For(p) : null;
            if (offer != null)
            {
                Send(s, r, 200, offer.ContentType, offer.Body(access), keep, offer.Headers);
                return true;
            }
            // 7.2.0: the Velora Android app itself, handed over by the laptop (same Wi-Fi or hotspot, no internet). It holds nothing secret; the
            // home door gives it only after the pairing link, like the certificate files
            if (p == "/velora.apk" && r.Method == "GET")
            {
                string apk = System.IO.Path.Combine(appDir, "apk", "velora.apk");
                if (System.IO.File.Exists(apk)) Send(s, r, 200, "application/vnd.android.package-archive", System.IO.File.ReadAllBytes(apk), keep, new string[] { "Content-Disposition: attachment; filename=\"Velora.apk\"" });
                else Send(s, r, 404, "text/plain", System.Text.Encoding.UTF8.GetBytes("This copy of Velora has no app file."), keep, new string[0]);
                return true;
            }
            // 7.2.0: which app this laptop carries (its number), so an installed app can offer the newer one
            if (p == "/velora-app.json" && r.Method == "GET")
            {
                string v = System.IO.Path.Combine(appDir, "apk", "velora.json");
                JsonReply(s, r, 200, System.IO.File.Exists(v) ? System.IO.File.ReadAllText(v).Trim() : "{}", keep);
                return true;
            }
            if (p == "/api/phone/me" && r.Method == "GET")
            {
                JsonReply(s, r, 200, "{\"paired\":" + (r.Device != null ? "true" : "false") + ",\"name\":" + Json(r.Device != null ? access.DeviceName(r.Device) : "") + ",\"remote\":true}", keep);
                return true;
            }
            // 6.8.9: device keys (core/Phone.Keys.cs). Every route needs the phone's long cookie; the changing ones also the page's own origin and header.
            if (p.StartsWith("/api/device/", StringComparison.Ordinal))
            {
                string me = r.CookieDevice;
                bool change = r.Method == "POST" && SameOrigin(r) && (Header(r, "X-Muse") == "1" || Header(r, "X-Velora") == "1");
                if (p == "/api/device/state" && r.Method == "GET")
                {
                    JsonReply(s, r, 200, "{\"paired\":" + (me != null ? "true" : "false") + ",\"id\":" + Json(me ?? "") + ",\"keyed\":" + (access.DeviceHasKey(me) ? "true" : "false") + ",\"proven\":" + (r.Device != null ? "true" : "false") + "}", keep);
                    return true;
                }
                if (me == null) { JsonReply(s, r, 401, "{\"error\":\"Not paired.\"}", keep); return true; }
                if (p == "/api/device/key" && change)
                {
                    string err = access.RegisterKey(me, Arg(r, "k"));
                    JsonReply(s, r, err == null ? 200 : 409, err == null ? "{\"ok\":true}" : "{\"error\":" + Json(err) + "}", keep);
                    return true;
                }
                if (p == "/api/device/challenge" && r.Method == "GET")
                {
                    string n = access.NewNonce(me);
                    JsonReply(s, r, n != null ? 200 : 409, n != null ? "{\"nonce\":\"" + n + "\"}" : "{\"error\":\"No key to prove.\"}", keep);
                    return true;
                }
                if (p == "/api/device/prove" && change)
                {
                    string tok = access.Prove(me, Arg(r, "n"), Arg(r, "s"));
                    if (tok == null) { JsonReply(s, r, 403, "{\"error\":\"The proof was refused.\"}", keep); return true; }
                    Send(s, r, 200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes("{\"ok\":true}"), keep, new string[] { PhoneAccess.ProofCookieHeader(tok) });
                    return true;
                }
                if (p == "/api/device/rekey" && change)
                {
                    string number, ticket;
                    string err = access.RekeyStart(me, Arg(r, "k"), out number, out ticket);
                    JsonReply(s, r, err == null ? 200 : 409, err == null ? "{\"number\":\"" + number + "\",\"ticket\":\"" + ticket + "\"}" : "{\"error\":" + Json(err) + "}", keep);
                    return true;
                }
                if (p == "/api/device/rekey/claim" && change)
                {
                    string dev, proof;
                    if (!access.RekeyClaim(Arg(r, "t"), out dev, out proof) || dev != me) { JsonReply(s, r, 403, "{\"error\":\"Not allowed (refused on the laptop, or it expired).\"}", keep); return true; }
                    Send(s, r, 200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes("{\"ok\":true}"), keep, new string[] { PhoneAccess.ProofCookieHeader(proof) });
                    return true;
                }
                JsonReply(s, r, 404, "{\"error\":\"No such route.\"}", keep);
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
                string proof;
                string cookie; PhoneAccess.PairingFromHome = r.HomeDoor;               // 6.8.11: a phone paired on the home door gets a HOME entry (the hotspot entry of the same phone is left alone)
                try { cookie = access.Claim(Arg(r, "c"), name, Arg(r, "k"), out proof); } finally { PhoneAccess.PairingFromHome = false; }           // waits for your answer on the laptop (6.8.9: and takes the phone's new public key, if it sent one)
                if (cookie == null) { JsonReply(s, r, 403, "{\"error\":\"Not paired (refused on the laptop, or the code expired).\"}", keep); return true; }
                Send(s, r, 200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes("{\"ok\":true}"), keep, proof == null ? new string[] { PhoneAccess.CookieHeader(cookie) } : new string[] { PhoneAccess.CookieHeader(cookie), PhoneAccess.ProofCookieHeader(proof) });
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
                string use = addrs[0], want = Arg(r, "address");                         // 6.7: two private networks - the owner picks the one the phone is on
                if (want.Length > 0) { if (!addrs.Contains(want)) { JsonReply(s, r, 400, "{\"error\":\"That is not an address this laptop is listening on.\"}", keep); return true; } use = want; }
                string url = a.StartPairing(use, out match);
                JsonReply(s, r, 200, "{\"url\":" + Json(url) + ",\"number\":\"" + match + "\",\"address\":" + Json(use) + "}", keep);
                return true;
            }
            NotFound(s, r, keep);
            return true;
        }
    }
}
