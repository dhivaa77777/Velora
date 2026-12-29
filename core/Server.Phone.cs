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

        // ---------------- 6.8.6: the Wi-Fi rejector (laptop only; PhoneApi has already refused every phone) ----------------

        private static string RejectorJson(PhoneAccess a)
        {
            StringBuilder sb = new StringBuilder("{\"only\":").Append(Rejector.Only ? "true" : "false");
            sb.Append(",\"builtin\":").Append(NetGuard.BuiltInWords.Length).Append(",\"learned\":").Append(NetGuard.LearnedCount()).Append(",\"entries\":[");
            List<RejectorEntry> es = Rejector.Entries();
            for (int i = 0; i < es.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("{\"id\":").Append(Http.Json(es[i].Id)).Append(",\"kind\":").Append(Http.Json(es[i].Kind)).Append(",\"label\":").Append(Http.Json(es[i].Label)).Append(",\"added\":").Append(es[i].Added).Append('}');
            }
            sb.Append("],\"now\":[");
            List<CurrentNet> now = Rejector.Current();
            for (int i = 0; i < now.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("{\"name\":").Append(Http.Json(now[i].Name)).Append(",\"kind\":").Append(Http.Json(now[i].Kind)).Append(",\"category\":").Append(Http.Json(now[i].Category))
                  .Append(",\"blocked\":").Append(now[i].Blocked ? "true" : "false").Append(",\"by\":").Append(Http.Json(now[i].By))
                  .Append(",\"marked\":").Append(a.IsTrustedHotspot(now[i].Name) ? "true" : "false").Append('}');
            }
            return sb.Append("]}").ToString();
        }

        private void RejectorPost(HttpReq r, Stream s, bool keep, PhoneAccess a, string what)
        {
            string err = null, title = null, text = null;
            if (what == "block-net")
            {
                string name = Http.Arg(r, "name");
                CurrentNet found = null;
                foreach (CurrentNet c in Rejector.Current()) if (string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) { found = c; break; }
                if (found == null) err = "That network is not connected any more.";
                else err = Rejector.AddNet(found.Name, found.Mac, found.Suffix);
                title = "Wi-Fi rejector: a network was blocked"; text = "A network this PC was on was added to the Wi-Fi rejector list in Settings. Velora opens no phone door on it and sends nothing on it.";
            }
            else if (what == "block-word")
            {
                err = Rejector.AddWord(Http.Arg(r, "word"));
                title = "Wi-Fi rejector: a name part was blocked"; text = "A part of a network name was added to the Wi-Fi rejector list in Settings. Networks with it in their name are never used.";
            }
            else if (what == "only")
            {
                bool on = Http.Arg(r, "on") == "1";
                Rejector.Only = on;
                title = on ? "Wi-Fi rejector: only marked networks" : "Wi-Fi rejector: marked-only mode off";
                text = on ? "Velora now works only on networks you marked (phone hotspots you trusted and your home network). Any other network is not used." : "Velora is back to using any Private network Windows lists (except blocked ones).";
            }
            else { Http.JsonReply(s, r, 404, "{\"error\":\"unknown\"}", keep); return; }
            if (err != null) { Http.JsonReply(s, r, 409, "{\"error\":" + Http.Json(err) + "}", keep); return; }
            try { host.Note(title, text); } catch (System.Exception dx) { Diag.Note("Server.Phone", dx); }
            if (a.RefreshNow != null) a.RefreshNow();                    // the door follows at once
            Http.JsonReply(s, r, 200, "{\"ok\":true}", keep); Changed();
        }

        // ---------------- 7.2.0: the PC's own hotspot (laptop only; PhoneApi has already refused every phone) ----------------

        private static string LaptopJson(PhoneAccess a)
        {
            LaptopHotspot h = a.Laptop;
            bool capable = h != null && h.Capable, on = capable && h.On;
            return "{\"capable\":" + (capable ? "true" : "false") + ",\"on\":" + (on ? "true" : "false") + ",\"running\":" + (on && h.Running ? "true" : "false")
                + ",\"address\":" + Http.Json(on ? h.Address : "") + ",\"name\":" + Http.Json(on ? h.Name : "") + ",\"password\":" + Http.Json(on ? h.Password : "")
                + ",\"why\":" + Http.Json(on ? h.Why : "") + "}";
        }

        private void LaptopSwitch(HttpReq r, Stream s, bool keep, PhoneAccess a, bool on)
        {
            LaptopHotspot h = a.Laptop;
            if (h == null || (on && !h.Capable)) { Http.JsonReply(s, r, 409, "{\"error\":\"This PC has no Wi-Fi that can make a hotspot.\"}", keep); return; }
            h.Turn(on);
            if (a.RefreshNow != null) a.RefreshNow();
            // wait (at most 8 s) until the door on the hotspot is open, so the page can show the codes at once
            for (int i = 0; on && i < 80; i++)
            {
                string address = h.Address;
                if (address.Length > 0 && a.Addresses != null && a.Addresses().Contains(address)) break;
                Thread.Sleep(100);
            }
            try
            {
                host.Note(on ? "Laptop hotspot switched on" : "Laptop hotspot switched off",
                    on ? "This PC makes its own Wi-Fi for phones (it shares no internet). Only paired phones can see anything in Velora. Switch it off in Settings > Network or in Devices."
                       : "The PC's own hotspot was switched off.");
            }
            catch (System.Exception dx) { Diag.Note("Server.Phone", dx); }
            string why = on && !h.Running ? h.Why : "";
            if (why.Length > 0) { Http.JsonReply(s, r, 409, "{\"error\":" + Http.Json(why) + "}", keep); Changed(); return; }
            Http.JsonReply(s, r, 200, "{\"ok\":true}", keep); Changed();
        }

        /// POST /api/v1/phone/bye - a paired phone says Velora is being closed on it: the folder locks now, not after the away time.
        /// It can only ever lock sooner.
        private void PhoneBye(HttpReq r, Stream s, bool keep)
        {
            if (!r.Remote || r.Device == null || !SameOrigin(r) || Http.Header(r, "X-Velora") != "1") { Http.JsonReply(s, r, 403, "{\"error\":\"Only a paired phone can do this.\"}", keep); return; }
            MuseDoor d; lock (gate) d = gallery;
            if (d != null) d.PhoneLeft();
            Http.JsonReply(s, r, 200, "{\"ok\":true}", keep);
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
                // 6.7: when the laptop has TWO private networks at once (a Wi-Fi card and a Wi-Fi dongle, each on a different phone's hotspot) every
                // door is listed with its network's name, so Devices can pair a phone on the network THAT phone is on
                sb.Append("],\"nets\":[");
                for (int i = 0; i < addrs.Count; i++) { if (i > 0) sb.Append(','); sb.Append("{\"address\":").Append(Http.Json(addrs[i])).Append(",\"name\":").Append(Http.Json(a.NetworkName != null ? (a.NetworkName(addrs[i]) ?? "") : "")).Append('}'); }
                { HomeEngine he1 = HomeDoorEngine; string ha = he1 != null ? he1.Address : ""; if (ha.Length > 0) sb.Append(addrs.Count > 0 ? "," : "").Append("{\"address\":").Append(Http.Json(ha)).Append(",\"name\":\"Home Wi-Fi\",\"home\":true,\"port\":").Append(he1.Port).Append('}'); }       // 6.8.11: the home door is listed too (its own port)
                sb.Append("],\"laptop\":").Append(LaptopJson(a));
                sb.Append(",\"reconnect\":").Append(a.NeedsReconnect() ? "true" : "false");           // true: no remembered phone knows today's address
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
                // 6.8.11: a phone paired at the hotspot AND at home is ONE phone in Devices (grouped by name); "places" says where it is known
                List<string> done = new List<string>();
                for (int i = 0; i < list.Count; i++)
                {
                    string nm = (list[i].Name ?? "").Trim().ToLowerInvariant();
                    if (done.Contains(nm)) continue;
                    done.Add(nm);
                    DateTime added = DateTime.MaxValue, seen = DateTime.MinValue; bool typing = false, hot = false, home = false; StringBuilder ids = new StringBuilder();
                    bool app = false;
                    foreach (PhoneDevice g in list)
                    {
                        if ((g.Name ?? "").Trim().ToLowerInvariant() != nm) continue;
                        if (ids.Length > 0) ids.Append(','); ids.Append(Http.Json(g.Id));
                        if (g.Added < added) added = g.Added; if (g.LastSeen > seen) seen = g.LastSeen; typing |= g.CanType; if (g.Home) home = true; else hot = true;
                        if (a.UsesApp(g.Id)) app = true;
                    }
                    List<string[]> pls = a.PlacesOf(list[i].Id);                                                  // 6.8.12: how this phone is connected now (the place it reached last) and that adapter's Wi-Fi label
                    string via = pls.Count > 0 ? pls[0][1] : (home && !hot ? "home" : "hotspot"), wifi = pls.Count > 0 ? BeamWifi.JsonFor(pls[0][0]) : "null";
                    if (pls.Count > 0 && a.Laptop != null && pls[0][0] == a.Laptop.Address) via = "laptop";          // 7.2.0: through the PC's own hotspot
                    if (done.Count > 1) sb.Append(',');
                    sb.Append("{\"id\":").Append(Http.Json(list[i].Id)).Append(",\"ids\":[").Append(ids).Append("],\"name\":").Append(Http.Json(list[i].Name))
                      .Append(",\"app\":").Append(app ? "true" : "false").Append(",\"places\":[").Append(hot ? "\"hotspot\"" : "").Append(hot && home ? "," : "").Append(home ? "\"home\"" : "").Append("],\"via\":").Append(Http.Json(via)).Append(",\"wifi\":").Append(wifi).Append(",\"added\":").Append(Ms(added)).Append(",\"seen\":").Append(Ms(seen)).Append(",\"typing\":").Append(typing ? "true" : "false").Append('}');
                }
                Http.JsonReply(s, r, 200, sb.Append("]}").ToString(), keep);
                return;
            }
            if (p == "/phone/rejector" && r.Method != "POST") { Http.JsonReply(s, r, 200, RejectorJson(a), keep); return; }
            if (p == "/phone/home" && r.Method != "POST") { Http.JsonReply(s, r, 200, HomeJson(), keep); return; }
            if (p == "/phone/network" && r.Method != "POST") { Http.JsonReply(s, r, 200, NetworkJson(a), keep); return; }                 // 6.8.11: ways of connecting + the home Wi-Fi way (Server.HomeDoor.cs)
            if (r.Method != "POST") { Http.JsonReply(s, r, 404, "{\"error\":\"unknown\"}", keep); return; }
            if (p.StartsWith("/phone/rejector/")) { RejectorPost(r, s, keep, a, p.Substring(16)); return; }
            if (p.StartsWith("/phone/home/")) { HomePost(r, s, keep, p.Substring(12)); return; }
            if (p.StartsWith("/phone/network/")) { NetworkPost(r, s, keep, a, p.Substring(15)); return; }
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
                bool okType = a.SetCanType(did, on); foreach (string other in a.OtherPlaces(did)) a.SetCanType(other, on);
                if (!okType) { Http.JsonReply(s, r, 404, "{\"error\":\"No such phone.\"}", keep); return; }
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
            if (p == "/phone/laptop") { LaptopSwitch(r, s, keep, a, Http.Arg(r, "on") == "1"); return; }
            if (p == "/phone/enable") { a.Enabled = Http.Arg(r, "on") == "1"; Http.JsonReply(s, r, 200, "{\"ok\":true}", keep); Changed(); return; }
            if (p == "/phone/removeall") { int n = a.RemoveAll(); Http.JsonReply(s, r, 200, "{\"ok\":true,\"n\":" + n + "}", keep); Changed(); return; }
            if (p == "/phone/remove") { bool ok = a.RemoveEverywhere(Http.Arg(r, "id")) > 0; Http.JsonReply(s, r, 200, "{\"ok\":" + (ok ? "true" : "false") + "}", keep); Changed(); return; }
            if (p == "/phone/pair")
            {
                // 6.8.11: when the home door is open its address and port are offered too (with the hotspot door closed it is the default)
                HomeEngine hePair = HomeDoorEngine; string homeAddr = hePair != null ? hePair.Address : "";
                if (homeAddr.Length > 0) { addrs = new List<string>(addrs); addrs.Add(homeAddr); }
                if (addrs.Count == 0) { Http.JsonReply(s, r, 409, "{\"error\":" + Http.Json(why.Length > 0 ? why : "The phone door is not open yet.") + "}", keep); return; }
                string match;
                List<PhoneDevice> known = a.Devices;
                // 4.5.3: the phone is named after its hotspot (the Windows name of the network this address is on), so nobody types a name and the
                // same hotspot is always the same phone. Without a usable network name, a reconnecting single phone keeps its own name.
                // 6.7: with two private networks the owner picks the one the phone is on (address=...); none given = the first, as always
                string use = addrs[0], want = Http.Arg(r, "address");
                if (want.Length > 0) { if (!addrs.Contains(want)) { Http.JsonReply(s, r, 400, "{\"error\":\"That is not an address this laptop is listening on.\"}", keep); return; } use = want; }
                string hint = a.NetworkName != null ? a.NetworkName(use) : "";
                bool useHome = homeAddr.Length > 0 && use == homeAddr;
                bool useLaptop = a.Laptop != null && use == a.Laptop.Address;             // 7.2.0: the PC's own hotspot: the network name is Velora's own, never the phone's
                if (useHome || useLaptop) { string same = a.DeviceName(Http.Arg(r, "as")); hint = same.Length > 0 ? same : ""; }          // 6.8.11: "this is the same phone as ..." - it offers the same name, so the home entry joins that phone in Devices
                if (string.IsNullOrWhiteSpace(hint)) hint = Http.Arg(r, "reconnect") == "1" && known.Count == 1 ? known[0].Name : null;
                string url = useHome ? a.StartPairing(use, hePair.Port, hint, out match) : a.StartPairing(use, hint, out match);
                Http.JsonReply(s, r, 200, "{\"name\":" + Http.Json(hint ?? "") + ",\"url\":" + Http.Json(url) + ",\"number\":\"" + match + "\",\"address\":" + Http.Json(use) + "}", keep);
                return;
            }
            Http.JsonReply(s, r, 404, "{\"error\":\"unknown\"}", keep);
        }
    }
}
