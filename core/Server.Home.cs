// Velora - Server.Home.cs (6.8.10, step E): the laptop-only routes of the home-network judge (Settings > Network > Home network).
//   GET  /api/v1/phone/home          what the judge sees on this PC's networks, the marked networks, the notice switch
//   POST /api/v1/phone/home/forget   ?id=  forget one marked network (it can only make Velora trust LESS)
//   POST /api/v1/phone/home/notice   ?on=1|0  "tell me when my home router looks different"
// There is NO route that marks a network: marking is the prompt "home-mark" (a native Velora window on this PC). PhoneApi has already
// refused every phone before these run. Nothing here opens a door or sends anything; no network name reaches the activity log.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SecureFolder
{
    internal sealed partial class VeloraServer
    {
        private static string HomeJson()
        {
            StringBuilder sb = new StringBuilder("{\"notice\":").Append(HomeJudge.NoticeOn ? "true" : "false").Append(",\"days\":").Append(HomeJudge.TrustDays).Append(",\"nets\":[");
            List<HomeNet> nets = HomeJudge.Nets();
            List<string> here = new List<string>();
            for (int i = 0; i < nets.Count; i++)
            {
                HomeFacts f = nets[i].Facts; HomeVerdict v = nets[i].Verdict;
                if (i > 0) sb.Append(',');
                if (v.Match != null && v.State == "home") here.Add(v.Match.Id);
                sb.Append("{\"name\":").Append(Http.Json(f.Name)).Append(",\"kind\":").Append(Http.Json(f.Kind)).Append(",\"auth\":").Append(Http.Json(f.Auth ?? "")).Append(",\"authText\":").Append(Http.Json(HomeJudge.AuthText(f.Auth ?? "")))
                  .Append(",\"category\":").Append(Http.Json(f.Category)).Append(",\"subnet\":").Append(Http.Json(f.Subnet)).Append(",\"routerEnd\":").Append(Http.Json(HomeJudge.RouterEnd(f.Mac)))
                  .Append(",\"state\":").Append(Http.Json(v.State)).Append(",\"reason\":").Append(Http.Json(v.Reason)).Append(",\"text\":").Append(Http.Json(v.Text)).Append(",\"notice\":").Append(Http.Json(v.Notice))
                  .Append(",\"stale\":").Append(v.Stale ? "true" : "false").Append(",\"canMark\":").Append(v.CanMark ? "true" : "false").Append(",\"canPrivate\":").Append(v.OfferPrivate ? "true" : "false")
                  .Append(",\"id\":").Append(Http.Json(v.Match != null && (v.State == "home" || v.State == "router") ? v.Match.Id : "")).Append('}');
            }
            sb.Append("],\"marked\":[");
            List<HomeEntry> es = HomeJudge.Entries();
            long now = HomeJudge.NowMs();
            for (int i = 0; i < es.Count; i++)
            {
                if (i > 0) sb.Append(',');
                HomeEntry e = es[i];
                long ms = e.Seen + (long)HomeJudge.TrustDays * 86400000L - now;
                long left = ms < 0 ? -1 : (ms + 86399999L) / 86400000L;                                    // days of trust left without being seen (a part of a day counts as a day)
                sb.Append("{\"id\":").Append(Http.Json(e.Id)).Append(",\"name\":").Append(Http.Json(e.Name)).Append(",\"routerEnd\":").Append(Http.Json(HomeJudge.RouterEnd(e.Mac)))
                  .Append(",\"subnet\":").Append(Http.Json(e.Subnet)).Append(",\"auth\":").Append(Http.Json(HomeJudge.AuthText(e.Auth))).Append(",\"added\":").Append(e.Added).Append(",\"seen\":").Append(e.Seen)
                  .Append(",\"daysLeft\":").Append(left < 0 ? 0 : left).Append(",\"expired\":").Append(left < 0 ? "true" : "false").Append(",\"here\":").Append(here.Contains(e.Id) ? "true" : "false").Append('}');
            }
            return sb.Append("]}").ToString();
        }

        private void HomePost(HttpReq r, Stream s, bool keep, string what)
        {
            if (what == "forget")
            {
                if (!HomeJudge.Forget(Http.Arg(r, "id"))) { Http.JsonReply(s, r, 404, "{\"error\":\"That network is not on the list any more.\"}", keep); return; }
            }
            else if (what == "notice")
            {
                HomeJudge.NoticeOn = Http.Arg(r, "on") == "1";
            }
            else { Http.JsonReply(s, r, 404, "{\"error\":\"unknown\"}", keep); return; }
            Http.JsonReply(s, r, 200, "{\"ok\":true}", keep); Changed();
        }
    }
}
