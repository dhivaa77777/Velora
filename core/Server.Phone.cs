// Velora - Server.Phone.cs (5.0: split out of Server.cs by responsibility - the code is unchanged)
// The phone door API: a phone opening a folder with its password, the laptop phone settings, folders shown to phones.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    internal sealed partial class VeloraServer
    {
        /// <summary>The laptop's phone settings: GET /phone, POST /phone/enable?on=1|0, /phone/pair, /phone/remove?id= (never from a phone).</summary>
        /// <summary>The status with only the folders <paramref name="keep"/> accepts (folder objects hold no nested objects).</summary>
        internal static string OnlyFolders(string status, Func<string, bool> keep)
        {
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(status, "\"folders\":\\[(.*)\\]");
            if (!m.Success) return status;
            List<string> kept = new List<string>();
            foreach (System.Text.RegularExpressions.Match f in System.Text.RegularExpressions.Regex.Matches(m.Groups[1].Value, "\\{\"id\":\"([0-9a-f]{16})\"[^{}]*\\}"))
                if (keep(f.Groups[1].Value)) kept.Add(f.Value);
            return status.Substring(0, m.Groups[1].Index) + string.Join(",", kept.ToArray()) + status.Substring(m.Groups[1].Index + m.Groups[1].Length);
        }

        /// <summary>
        /// POST /api/v1/phone/unlock (body: folder=ID&amp;password=...) - a paired phone opens a folder with the password typed on the
        /// phone. EVERY rule is enforced here, in this order, whatever the page does:
        ///   only through the phone door, by a paired phone; the phone's own switch is on (set only on the laptop); same origin +
        ///   the Velora header; a 16-hex folder id that is shared with phones; the password is read from the BODY only (never the
        ///   address), 1-256 characters; at most 6 tries a minute and, after 3 wrong in a row, a 15 minute pause for that phone;
        ///   then the agent checks it with the helper (the folder's own lockout still applies on top). The password is never
        ///   logged, stored, or sent back.
        /// </summary>
        private void PhoneUnlock(HttpReq r, Stream s, bool keep)
        {
            PhoneAccess pa = phone;
            if (!r.Remote || r.Device == null || pa == null) { Http.JsonReply(s, r, 403, "{\"error\":\"Only a paired phone can do this.\"}", keep); return; }
            if (!SameOrigin(r) || Http.Header(r, "X-Velora") != "1") { Http.JsonReply(s, r, 403, "{\"error\":\"refused\"}", keep); return; }
            if (!pa.Enabled) { Http.JsonReply(s, r, 403, "{\"error\":\"Phone access is switched off on the laptop.\"}", keep); return; }
            if (!pa.CanType(r.Device)) { Http.JsonReply(s, r, 403, "{\"error\":\"Typing the password on this phone is switched off. Switch it on, on the laptop: Velora → Devices.\",\"off\":true}", keep); return; }
            string folder = Http.BodyArg(r, "folder");
            if (!System.Text.RegularExpressions.Regex.IsMatch(folder, "^[0-9a-f]{16}$")) { Http.JsonReply(s, r, 400, "{\"error\":\"Choose a folder.\"}", keep); return; }
            if (!pa.IsShared(folder)) { Http.JsonReply(s, r, 403, "{\"error\":\"This folder is not shared with phones. Choose it on the laptop: Velora → Devices.\"}", keep); return; }
            string pw = Http.BodyArg(r, "password");
            if (pw.Length == 0 || pw.Length > 256) { Http.JsonReply(s, r, 400, "{\"error\":\"Type the folder's password.\"}", keep); return; }
            string gate = pa.TypingGate(r.Device);
            if (gate != null) { Http.JsonReply(s, r, 429, "{\"error\":" + Http.Json(gate) + "}", keep); return; }
            PhoneOpenResult res;
            try { res = host.PhoneOpen(folder, pw, pa.DeviceName(r.Device)); }
            catch (Exception ex) { res = PhoneOpenResult.Of("error", "Velora could not check it: " + ex.Message); }
            pw = null;
            if (res.State == "wrong") pa.TypingResult(r.Device, false);
            else if (res.State == "allowed") pa.TypingResult(r.Device, true);
            StringBuilder sb = new StringBuilder("{\"state\":").Append(Http.Json(res.State));
            if (res.Message.Length > 0) sb.Append(",\"error\":").Append(Http.Json(res.Message));
            if (res.State == "wrong") sb.Append(",\"attemptsLeft\":").Append(res.AttemptsLeft);
            if (res.State == "lockedout") sb.Append(",\"until\":").Append(res.LockedUntilMs);
            if (res.State == "allowed") sb.Append(",\"alerts\":").Append(res.Alerts).Append(",\"alertLast\":").Append(res.AlertLastMs);
            Http.JsonReply(s, r, 200, sb.Append('}').ToString(), keep);
            Changed();
        }

        private void PhoneApi(HttpReq r, Stream s, bool keep, string p)
        {
            if (r.Remote) { Http.JsonReply(s, r, 403, "{\"error\":\"Only on the laptop.\"}", keep); return; }
            PhoneAccess a = phone;
            if (a == null) { Http.JsonReply(s, r, 503, "{\"error\":\"Phone access is not available.\"}", keep); return; }
            List<string> addrs = a.Addresses != null ? a.Addresses() : new List<string>();
            string why = a.Why != null ? a.Why() : "";
            if (p == "/phone" && r.Method != "POST")
            {
                StringBuilder sb = new StringBuilder("{\"enabled\":");
                sb.Append(a.Enabled ? "true" : "false").Append(",\"addresses\":[");
                for (int i = 0; i < addrs.Count; i++) { if (i > 0) sb.Append(','); sb.Append(Http.Json(addrs[i])); }
                sb.Append("],\"reconnect\":").Append(a.NeedsReconnect() ? "true" : "false");           // true: no remembered phone knows today's address
                sb.Append(",\"publicNets\":[");                                                         // connected hotspots Windows calls Public (4.5.3)
                List<string> pn = a.PublicNets != null ? a.PublicNets() : new List<string>();
                for (int i = 0; i < pn.Count; i++) { if (i > 0) sb.Append(','); sb.Append(Http.Json(pn[i])); }
                sb.Append("],\"trusted\":[");
                List<string> tr = a.TrustedHotspots;
                for (int i = 0; i < tr.Count; i++) { if (i > 0) sb.Append(','); sb.Append(Http.Json(tr[i])); }
                sb.Append("],\"why\":").Append(Http.Json(why)).Append(",\"shared\":[");
                List<string> sh = a.Shared;
                for (int i = 0; i < sh.Count; i++) { if (i > 0) sb.Append(','); sb.Append(Http.Json(sh[i])); }
                sb.Append("],\"phones\":[");
                List<PhoneDevice> list = a.Devices;
                for (int i = 0; i < list.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"id\":").Append(Http.Json(list[i].Id)).Append(",\"name\":").Append(Http.Json(list[i].Name))
                      .Append(",\"added\":").Append(Ms(list[i].Added)).Append(",\"seen\":").Append(Ms(list[i].LastSeen)).Append(",\"typing\":").Append(list[i].CanType ? "true" : "false").Append('}');
                }
                Http.JsonReply(s, r, 200, sb.Append("]}").ToString(), keep);
                return;
            }
            if (r.Method != "POST") { Http.JsonReply(s, r, 404, "{\"error\":\"unknown\"}", keep); return; }
            if (p == "/phone/share")
            {
                string fid = Http.Arg(r, "id");
                if (!System.Text.RegularExpressions.Regex.IsMatch(fid, "^[0-9a-f]{16}$")) { Http.JsonReply(s, r, 400, "{\"error\":\"bad folder\"}", keep); return; }
                a.SetShared(fid, Http.Arg(r, "on") == "1"); Http.JsonReply(s, r, 200, "{\"ok\":true}", keep); Changed(); return;
            }
            if (p == "/phone/typing")
            {
                // laptop only (PhoneApi refuses every phone): may this paired phone open folders by typing their password on itself?
                string did = Http.Arg(r, "id"); bool on = Http.Arg(r, "on") == "1";
                string pname = a.DeviceName(did);
                if (!a.SetCanType(did, on)) { Http.JsonReply(s, r, 404, "{\"error\":\"No such phone.\"}", keep); return; }
                try
                {
                    host.Note(on ? "Typing passwords on a phone switched ON" : "Typing passwords on a phone switched off",
                        on ? "The paired phone \"" + pname + "\" can now open the folders shared with phones by typing their password on the phone itself (not only on this PC). It was switched on here, in Velora on this PC."
                           : "The paired phone \"" + pname + "\" can no longer type a folder's password on the phone; opening a folder from it is asked on this PC again.");
                }
                catch (System.Exception dx) { Diag.Note("Server.Phone", dx); }
                Http.JsonReply(s, r, 200, "{\"ok\":true}", keep); Changed(); return;
            }
            if (p == "/phone/private")
            {
                // laptop only: mark one connected Public network (a hotspot) Private; "always=1" also trusts that hotspot's name for next time
                string net = Http.Arg(r, "name");
                if (net.Length == 0 || net.Length > 200 || a.MakePrivate == null) { Http.JsonReply(s, r, 400, "{\"error\":\"Bad request.\"}", keep); return; }
                string err = a.MakePrivate(net);
                if (err != null) { Http.JsonReply(s, r, 409, "{\"error\":" + Http.Json(err) + "}", keep); Changed(); return; }
                string trusted = Http.Arg(r, "always") == "1" ? a.SetTrustedHotspot(net, true) : null;
                try
                {
                    host.Note("Hotspot marked Private" + (trusted != null ? " and trusted" : ""),
                        "The network \"" + net + "\" was marked Private in Windows from Velora's Devices page, so phones can connect on it." +
                        (trusted != null ? " Its name (\"" + trusted + "\") is now trusted: Velora marks it Private by itself whenever it appears. Remove it in Devices to stop that." : ""));
                }
                catch (System.Exception dx) { Diag.Note("Server.Phone", dx); }
                Http.JsonReply(s, r, 200, "{\"ok\":true}", keep); Changed(); return;
            }
            if (p == "/phone/trust")
            {
                string net = Http.Arg(r, "name"); bool on = Http.Arg(r, "on") == "1";
                string stored = a.SetTrustedHotspot(net, on);
                if (stored == null) { Http.JsonReply(s, r, 400, "{\"error\":\"Bad request.\"}", keep); return; }
                try { host.Note(on ? "Hotspot trusted" : "Hotspot no longer trusted", on ? "Velora marks the hotspot \"" + stored + "\" Private by itself whenever it appears." : "The hotspot \"" + stored + "\" is no longer marked Private by itself."); } catch (System.Exception dx) { Diag.Note("Server.Phone", dx); }
                Http.JsonReply(s, r, 200, "{\"ok\":true}", keep); Changed(); return;
            }
            if (p == "/phone/enable") { a.Enabled = Http.Arg(r, "on") == "1"; Http.JsonReply(s, r, 200, "{\"ok\":true}", keep); Changed(); return; }
            if (p == "/phone/removeall") { int n = a.RemoveAll(); Http.JsonReply(s, r, 200, "{\"ok\":true,\"n\":" + n + "}", keep); Changed(); return; }
            if (p == "/phone/remove") { bool ok = a.Remove(Http.Arg(r, "id")); Http.JsonReply(s, r, 200, "{\"ok\":" + (ok ? "true" : "false") + "}", keep); Changed(); return; }
            if (p == "/phone/pair")
            {
                if (addrs.Count == 0) { Http.JsonReply(s, r, 409, "{\"error\":" + Http.Json(why.Length > 0 ? why : "The phone door is not open yet.") + "}", keep); return; }
                string match;
                List<PhoneDevice> known = a.Devices;
                // 4.5.3: the phone is named after its hotspot (the Windows name of the network this address is on), so nobody types a name and the
                // same hotspot is always the same phone. Without a usable network name, a reconnecting single phone keeps its own name.
                string hint = a.NetworkName != null ? a.NetworkName(addrs[0]) : "";
                if (string.IsNullOrWhiteSpace(hint)) hint = Http.Arg(r, "reconnect") == "1" && known.Count == 1 ? known[0].Name : null;
                string url = a.StartPairing(addrs[0], hint, out match);
                Http.JsonReply(s, r, 200, "{\"name\":" + Http.Json(hint ?? "") + ",\"url\":" + Http.Json(url) + ",\"number\":\"" + match + "\",\"address\":" + Http.Json(addrs[0]) + "}", keep);
                return;
            }
            Http.JsonReply(s, r, 404, "{\"error\":\"unknown\"}", keep);
        }
    }
}
