// Velora - Server.Sessions.cs (5.0: split out of Server.cs by responsibility - the code is unchanged)
// Who gets in: one-time entry links (60 s, work once), the session cookie, finding the session of a request.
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
        private Session SessionOf(HttpReq r)
        {
            string t = Http.Cookie(r, CookieName);
            if (t.Length != 64) return null;
            lock (gate)
            {
                Session s;
                if (!sessions.TryGetValue(t, out s)) return null;
                // a browser window that has not been back for 8 hours (closed, forgotten, laptop asleep overnight) must ask
                // again; an open page renews itself through its live connection, so it never notices
                if (s.Kind == "browser" && DateTime.UtcNow - s.LastSeen > BrowserIdle) { sessions.Remove(t); return null; }
                s.LastSeen = DateTime.UtcNow;
                return s;
            }
        }

        // ================= sessions =================

        private string NewEntry(string kind)
        {
            string t = Http.RandomHex(32);
            lock (gate)
            {
                entries.RemoveAll(e => e.Until < DateTime.UtcNow);
                entries.Add(new Entry { Ticket = t, Kind = kind, Until = DateTime.UtcNow.AddSeconds(60) });
            }
            return t;
        }

        private void Enter(HttpReq r, Stream s, bool keep)
        {
            if (r.Remote) { NotFound(s, r, keep); return; }           // laptop sessions never start from a phone
            string t = Http.Arg(r, "t");
            Entry found = null;
            lock (gate)
            {
                entries.RemoveAll(e => e.Until < DateTime.UtcNow);
                foreach (Entry e in entries) if (Http.SameSecret(e.Ticket, t)) { found = e; break; }
                if (found != null) entries.Remove(found);              // works once
            }
            if (found == null) { Http.Send(s, r, 303, "text/plain", new byte[0], keep, new string[] { "Location: /" }); return; }
            Session ses = new Session { Token = Http.RandomHex(32), Kind = found.Kind, Created = DateTime.UtcNow, LastSeen = DateTime.UtcNow };
            lock (gate) sessions[ses.Token] = ses;
            // optional view to land on: only an in-app route like "#/vault/0123456789abcdef" (never another address)
            string to = Http.Arg(r, "to");
            if (!System.Text.RegularExpressions.Regex.IsMatch(to, @"^#/[a-z0-9/_-]{0,80}$")) to = "";
            Http.Send(s, r, 303, "text/plain", new byte[0], keep, new string[] {
                "Location: /" + to,
                "Set-Cookie: " + CookieName + "=" + ses.Token + "; Path=/; HttpOnly; SameSite=Strict" });
            Changed();
        }
    }
}
