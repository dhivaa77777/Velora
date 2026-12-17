// Velora 6.8.11 - Server.HomeDoor.cs: the routes of the HOME Wi-Fi way (step F of docs/HOME-WIFI-PLAN.md).
//   LAPTOP only (the window; PhoneApi has already refused every phone):
//     GET  /api/v1/phone/network                 which way is in charge, each way's state and why, the switch, Beam's home speed, the self-test
//     POST /api/v1/phone/network/mode?m=         Automatic | HomeOnly | HotspotOnly | Both     ("Which way to connect")
//     POST /api/v1/phone/network/door?on=0|1     the switch "Home Wi-Fi way" (default OFF; with it off nothing listens on the home Wi-Fi)
//     POST /api/v1/phone/network/beam?level=0|1|2  Beam's speed on the home Wi-Fi (default 1 = Gentle, 10 MB/s)
//     POST /api/v1/phone/network/selftest        the owner's button: a test waits 3 minutes for a paired phone on the home Wi-Fi
//     POST /api/v1/phone/network/selftest/cancel
//   PHONE (a paired phone that came in through the HOME door, while the owner's test is waiting; /api/v1/home/*):
//     GET  /home/ping?t=      GET /home/blob?t=&n=  (n bytes, at most 1 MB each, 2 MB in all)     POST /home/up?t=  (up to 1 MB)     POST /home/result?t=&rtt=&down=&up=&failed=
// Nothing here connects anywhere: the laptop only waits; the phone does the measuring through the door it already has.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SecureFolder
{
    internal sealed partial class VeloraServer
    {
        /// <summary>The Conductor (set by the agent; tests put their own in).</summary>
        internal Conductor WayConductor;
        /// <summary>Called after the owner changes a way (the agent looks at the networks again at once).</summary>
        internal Action WaysChanged;

        private static string StateWord(LinkState s) { return s == LinkState.Active ? "active" : s == LinkState.Resting ? "resting" : "off"; }

        /// <summary>Plain words: why this way is in the state it is in.</summary>
        private string HotspotWhy(PhoneAccess a, ILinkLike l)
        {
            if (l.State == LinkState.Off) return "Phones are switched off (Devices).";
            List<string> addrs = a != null && a.Addresses != null ? a.Addresses() : new List<string>();
            if (l.State == LinkState.Active && addrs.Count > 0) return "Open for phones on your phone hotspot (" + addrs.Count + " address" + (addrs.Count == 1 ? "" : "es") + ").";
            string w = a != null && a.Why != null ? a.Why() : "";
            return w.Length > 0 ? w : l.State == LinkState.Resting ? "Resting: another way of connecting is in charge now." : "Waiting for a phone-hotspot network.";
        }

        /// <summary>A way as the page needs it (so the same words work for the real links and for tests).</summary>
        internal sealed class ILinkLike { public string Id = "", Label = ""; public LinkState State; public bool Present, Busy; }

        private string NetworkJson(PhoneAccess a)
        {
            Conductor cd = WayConductor; HomeEngine he = HomeDoorEngine;
            StringBuilder sb = new StringBuilder("{\"mode\":").Append(Http.Json((cd != null ? cd.Mode : LinkMode.Automatic).ToString()))
                .Append(",\"door\":").Append(HomeDoor.Enabled ? "true" : "false").Append(",\"beam\":").Append(HomeDoor.BeamLevel).Append(",\"ways\":[");
            List<LinkInfo> infos = cd != null ? cd.Status() : new List<LinkInfo>();
            bool first = true;
            foreach (LinkInfo i in infos)
            {
                ILinkLike l = new ILinkLike { Id = i.Id, Label = i.Label, State = i.State, Present = i.NetworkPresent, Busy = i.Busy };
                string why = i.Id == "home" ? (he != null ? (i.State == LinkState.Active && he.Address.Length > 0 ? "Open on your home Wi-Fi: only phones of this home range, TLS 1.3 only, silent to everyone else." : he.Why) : "") : HotspotWhy(a, l);
                if (!first) sb.Append(','); first = false;
                sb.Append("{\"id\":").Append(Http.Json(i.Id)).Append(",\"label\":").Append(Http.Json(i.Label)).Append(",\"state\":").Append(Http.Json(StateWord(i.State)))
                  .Append(",\"present\":").Append(i.NetworkPresent ? "true" : "false").Append(",\"busy\":").Append(i.Busy ? "true" : "false").Append(",\"why\":").Append(Http.Json(why)).Append('}');
            }
            sb.Append("],\"home\":").Append(he != null ? he.StatusJson() : "null");
            sb.Append(",\"selftest\":");
            if (he == null) sb.Append("null");
            else
            {
                HomeCheckResult res; int left;
                string st = he.Check.State(out res, out left);
                sb.Append("{\"state\":").Append(Http.Json(st)).Append(",\"left\":").Append(left);
                if (res != null) sb.Append(",\"result\":{\"level\":").Append(Http.Json(res.Level)).Append(",\"title\":").Append(Http.Json(res.Title)).Append(",\"text\":").Append(Http.Json(res.Text))
                    .Append(",\"rtt\":").Append(res.RttMs.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)).Append(",\"down\":").Append(res.DownMBs.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture))
                    .Append(",\"up\":").Append(res.UpMBs.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)).Append(",\"phone\":").Append(Http.Json(res.Phone)).Append('}');
                sb.Append('}');
            }
            return sb.Append('}').ToString();
        }

        private void NetworkPost(HttpReq r, Stream s, bool keep, PhoneAccess a, string what)
        {
            Conductor cd = WayConductor; HomeEngine he = HomeDoorEngine;
            if (what == "mode")
            {
                LinkMode m;
                string w = Http.Arg(r, "m");
                if (cd == null || !Enum.TryParse<LinkMode>(w, false, out m) || !Enum.IsDefined(typeof(LinkMode), m)) { Http.JsonReply(s, r, 400, "{\"error\":\"Choose Automatic, Home only, Hotspot only or Both.\"}", keep); return; }
                cd.Mode = m; cd.OwnerChoice();
                try { host.Note("Way of connecting: " + (m == LinkMode.Automatic ? "automatic (home first)" : m == LinkMode.HomeOnly ? "home Wi-Fi only" : m == LinkMode.HotspotOnly ? "phone hotspot only" : "both at once"), "The owner changed Settings > Network > Which way to connect. No network name is written here."); } catch (Exception dx) { Diag.Note("Server.HomeDoor", dx); }
            }
            else if (what == "door")
            {
                bool on = Http.Arg(r, "on") == "1";
                HomeDoor.Enabled = on;
                if (cd != null) cd.OwnerChoice();
                try { host.Note(on ? "Home Wi-Fi way switched ON" : "Home Wi-Fi way switched off", on ? "The owner switched the home Wi-Fi way on in Settings > Network. It opens a door only on a network marked as home, only for paired phones." : "The owner switched the home Wi-Fi way off. Nothing listens on the home Wi-Fi."); } catch (Exception dx) { Diag.Note("Server.HomeDoor", dx); }
            }
            else if (what == "beam")
            {
                int level;
                if (!int.TryParse(Http.Arg(r, "level"), out level) || level < 0 || level > 2) { Http.JsonReply(s, r, 400, "{\"error\":\"Choose Off, Gentle or Very gentle.\"}", keep); return; }
                HomeDoor.BeamLevel = level;
            }
            else if (what == "selftest")
            {
                if (he == null) { Http.JsonReply(s, r, 409, "{\"error\":\"The home Wi-Fi way is not available.\"}", keep); return; }
                if (he.Address.Length == 0) { Http.JsonReply(s, r, 409, "{\"error\":" + Http.Json("The home door is not open, so no phone can test it. " + he.Why) + "}", keep); return; }
                string id = he.Check.Arm(he.NetworkName, he.Address, he.PrefixLength);
                if (id.Length == 0) { Http.JsonReply(s, r, 429, "{\"error\":\"A test was started a moment ago.\"}", keep); return; }
            }
            else if (what == "selftest/cancel")
            {
                if (he != null) he.Check.Cancel();
            }
            else { Http.JsonReply(s, r, 404, "{\"error\":\"unknown\"}", keep); return; }
            Action ch = WaysChanged; if (ch != null) { try { ch(); } catch (Exception dx) { Diag.Note("Server.HomeDoor", dx); } }
            Http.JsonReply(s, r, 200, "{\"ok\":true}", keep); Changed();
        }

        /// <summary>",\"homeTest\":{...}" while the owner's test is waiting and this phone came in through the home door; otherwise nothing.</summary>
        private string HomeTestJson(HttpReq r, string kind)
        {
            HomeEngine he = HomeDoorEngine;
            if (he == null || kind != "phone" || !r.Remote || !r.HomeDoor || r.Device == null) return "";
            int left; string id = he.Check.Waiting(out left);
            return id.Length == 0 ? "" : ",\"homeTest\":{\"id\":" + Http.Json(id) + ",\"left\":" + left + "}";
        }

        /// <summary>GET /api/v1/places (a paired phone): where this laptop can be reached by THIS phone - the phone hotspot and the home Wi-Fi - so the phone's "Not connected" screen can offer them.</summary>
        private void PlacesApi(HttpReq r, Stream s, bool keep)
        {
            PhoneAccess pa = phone;
            if (!r.Remote || r.Device == null || pa == null) { Http.JsonReply(s, r, 403, "{\"error\":\"Only a paired phone.\"}", keep); return; }
            HomeEngine he = HomeDoorEngine;
            int hot = pa.LinkPort, home = he != null ? he.Port : Ports.Home;
            StringBuilder sb = new StringBuilder("{\"here\":\"").Append(r.HomeDoor ? "home" : "hotspot").Append("\",\"places\":[");
            bool first = true;
            foreach (string[] p in pa.PlacesOf(r.Device))
            {
                int port = p[1] == "home" ? home : hot;
                if (!first) sb.Append(','); first = false;
                sb.Append("{\"door\":").Append(Http.Json(p[1])).Append(",\"label\":").Append(Http.Json(p[1] == "home" ? "Home Wi-Fi" : "Phone hotspot")).Append(",\"address\":").Append(Http.Json(p[0])).Append(",\"port\":").Append(port).Append(",\"url\":").Append(Http.Json("https://" + p[0] + ":" + port + "/")).Append('}');
            }
            Http.JsonReply(s, r, 200, sb.Append("]}").ToString(), keep);
        }

        private static long NumArg(HttpReq r, string name, long max) { long n; return long.TryParse(Http.Arg(r, name), out n) && n >= 0 ? Math.Min(n, max) : 0; }
        private static double DblArg(HttpReq r, string name) { double d; return double.TryParse(Http.Arg(r, name), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d) ? d : 0; }

        private void HomeDoorApi(HttpReq r, Stream s, bool keep, string kind, string p)
        {
            HomeEngine he = HomeDoorEngine;
            if (!r.Remote || r.Device == null || he == null) { Http.JsonReply(s, r, 403, "{\"error\":\"Only a paired phone on the home Wi-Fi.\"}", keep); return; }
            string sub = p.Substring("/home".Length), t = Http.Arg(r, "t");
            if (r.Method == "POST" && (!SameOrigin(r) || Http.Header(r, "X-Velora") != "1")) { Http.JsonReply(s, r, 403, "{\"error\":\"refused\"}", keep); return; }
            if (sub == "/ping" && r.Method != "POST")
            {
                if (!he.Check.MayPing(t)) { Http.JsonReply(s, r, 404, "{\"error\":\"No test is waiting.\"}", keep); return; }
                Http.JsonReply(s, r, 200, "{\"ok\":true}", keep); return;
            }
            if (sub == "/blob" && r.Method != "POST")
            {
                long n = NumArg(r, "n", 1024 * 1024);
                if (n <= 0 || !he.Check.MayMove(t, n)) { Http.JsonReply(s, r, 404, "{\"error\":\"No test is waiting.\"}", keep); return; }
                Http.Send(s, r, 200, "application/octet-stream", new byte[n], keep, new string[] { "Cache-Control: no-store" });
                return;
            }
            if (sub == "/up" && r.Method == "POST")
            {
                long left = r.Stream != null ? r.Stream.Left : 0;
                if (left <= 0 || left > 1024 * 1024 || !he.Check.MayMove(t, left)) { Http.JsonReply(s, r, 409, "{\"error\":\"No test is waiting, or the upload is too big.\"}", false); return; }
                r.Stream.Drain();
                Http.JsonReply(s, r, 200, "{\"ok\":true}", keep); return;
            }
            if (sub == "/result" && r.Method == "POST")
            {
                string name = phone != null ? phone.DeviceName(r.Device) : "";
                bool failed = Http.Arg(r, "failed") == "1";
                HomeCheckResult res = he.Check.Report(t, name, r.HomeDoor, failed, DblArg(r, "rtt"), DblArg(r, "down"), DblArg(r, "up"), PhoneAccess.RemoteNow);
                if (res == null) { Http.JsonReply(s, r, 404, "{\"error\":\"No test is waiting.\"}", keep); return; }
                try { host.Note("Home Wi-Fi test finished: " + res.Title, "A paired phone ran the owner's home Wi-Fi test. Result: " + res.Level + ". No phone name, network name or address is written here."); } catch (Exception dx) { Diag.Note("Server.HomeDoor", dx); }
                Http.JsonReply(s, r, 200, "{\"ok\":true}", keep); Changed(); return;
            }
            Http.JsonReply(s, r, 404, "{\"error\":\"unknown\"}", keep);
        }
    }
}
