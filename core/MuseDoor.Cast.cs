// Velora 6.2 - MuseDoor.Cast.cs: CAST TO LAPTOP. A paired phone says "show this photo on the laptop"; the laptop's gallery window asks "what was sent last?" and shows it big.
//   POST /api/cast?key=<12-hex photo key>   (the phone only)  -> { ok, n }      remembers ONE photo key and a counter, in memory, for this folder's door only
//   GET  /api/cast                          (the laptop only) -> { n, key, ago } the last key, its counter and how many seconds ago it was sent
// Rules: only a key of a photo that is in this open folder is accepted (a Contact Sheet photo is refused, like everywhere else); nothing is written to disk; the key is forgotten when the
// door closes (lock) and after 10 minutes; at most one cast every 300 ms (a phone cannot flood the laptop's window). The laptop's reply is never sent to a phone, so a phone cannot read
// what another phone cast. The picture itself still travels through the ordinary /m/ and /o/ routes, which already need the laptop's session or a paired phone.
using System;
using System.Text;

namespace SecureFolder
{
    internal sealed partial class MuseDoor
    {
        private string castKey = "";
        private int castN;
        private DateTime castAt = DateTime.MinValue;

        private void CastSend(System.IO.Stream s, HttpReq r, bool keep)
        {
            if (!r.Remote) { JsonReply(s, r, 403, "{\"error\":\"Cast is sent from a phone.\"}", keep); return; }
            string k = Arg(r, "key");
            int id; Photo p = (k != null && k.Length == 12) ? Find(k, out id) : null;
            if (p == null || SheetName.IsMatch(p.Muse ?? "")) { JsonReply(s, r, 404, "{\"error\":\"Not a photo of this folder.\"}", keep); return; }
            int n;
            lock (scanLock)
            {
                if ((DateTime.UtcNow - castAt).TotalMilliseconds < 300) { JsonReply(s, r, 429, "{\"error\":\"Too fast.\"}", keep); return; }
                castKey = p.Key; castAt = DateTime.UtcNow; n = ++castN;
            }
            JsonReply(s, r, 200, "{\"ok\":true,\"n\":" + n + "}", keep);
        }

        private void CastAsk(System.IO.Stream s, HttpReq r, bool keep)
        {
            if (r.Remote) { JsonReply(s, r, 200, "{\"n\":0,\"key\":\"\",\"ago\":0}", keep); return; }
            string k; int n; double ago;
            lock (scanLock)
            {
                ago = castAt == DateTime.MinValue ? 0 : (DateTime.UtcNow - castAt).TotalSeconds;
                if (castKey.Length > 0 && ago > 600) castKey = "";
                k = castKey; n = castN;
            }
            JsonReply(s, r, 200, "{\"n\":" + n + ",\"key\":\"" + k + "\",\"ago\":" + ((int)ago) + "}", keep);
        }
    }
}
