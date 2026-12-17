// Velora 6.8.11 - core/Phone.Home.cs: what the HOME Wi-Fi door (core/HomeEngine.cs) needs from the shared pairing core (step F of docs/HOME-WIFI-PLAN.md).
// Part of class PhoneAccess. The certificate authority, devices.dat and ca.dat are the same files in the same place as for the hotspot door:
// nothing here changes how they are stored. It adds three small things:
//   * PairingValid: is this pairing code valid right now? (does not use it up; a wrong one is counted like any wrong code)
//   * a pairing SESSION: when a phone opens the QR link with a valid code on the home door, it gets a short cookie ("sfpair", 10 minutes, memory
//     only). Only with that cookie (or the code itself) may a stranger-to-the-laptop load the pairing page and the certificate files; without
//     it the home door answers nothing at all (plan section 12D).
//   * StartPairing with the port of the door the phone will use (the home door has its own port).
// Local only: nothing here connects anywhere.
using System;
using System.Collections.Generic;

namespace SecureFolder
{
    internal sealed partial class PhoneAccess
    {
        private const string PairCookie = "sfpair";
        public static readonly TimeSpan PairSessionLife = TimeSpan.FromMinutes(10);
        private readonly Dictionary<string, DateTime> pairSessions = new Dictionary<string, DateTime>();       // SHA-256 of the cookie value -> until

        /// <summary>True when an unexpired pairing code is open (the owner pressed "pair a phone" in the last 5 minutes and nobody used it yet).</summary>
        public bool PairingOpen { get { lock (sync) return pairCode != null && DateTime.UtcNow < pairUntil; } }

        /// <summary>The address the open pairing window was made for (or "").</summary>
        public string PairingAddress { get { lock (sync) return pairCode != null && DateTime.UtcNow < pairUntil ? (pairAddress ?? "") : ""; } }

        /// <summary>Is this code the open pairing code? It is NOT used up (the claim does that). A wrong or expired code counts as a bad try
        /// (five in five minutes close the code for a minute, for every source). False while pairing questions are paused.</summary>
        public bool PairingValid(string code)
        {
            lock (sync)
            {
                if (DateTime.UtcNow < pairBlocked) return false;
                if (pairCode != null && DateTime.UtcNow < pairUntil && SameText(code ?? "", pairCode)) return true;
                BadPair();
                return false;
            }
        }

        /// <summary>Starts pairing on one of the laptop's addresses, with the port of the door the phone will use (the home door has its own).</summary>
        public string StartPairing(string address, int port, string nameHint, out string match)
        {
            string link = StartPairing(address, nameHint, out match);
            string from = ":" + LinkPort + "/pair?";
            int k = link.IndexOf(from, StringComparison.Ordinal);
            if (k >= 0 && port != LinkPort) link = link.Substring(0, k) + ":" + port + "/pair?" + link.Substring(k + from.Length);
            return link;
        }

        /// <summary>A phone opened the pairing link with a valid code on the home door: it gets a short cookie so its next requests (the page, the
        /// certificate files) are let in. Returns the whole Set-Cookie header line. Lax (not Strict) on purpose: the first request comes from a
        /// scanned code, a link from another app, and Strict cookies are not sent then.</summary>
        public string NewPairSession()
        {
            string token = Hex(Random(24));
            lock (sync)
            {
                DateTime now = DateTime.UtcNow;
                foreach (string k in new List<string>(pairSessions.Keys)) if (pairSessions[k] < now) pairSessions.Remove(k);
                if (pairSessions.Count >= 20) pairSessions.Clear();
                pairSessions[Sha(token)] = now + PairSessionLife;
            }
            return "Set-Cookie: " + PairCookie + "=" + token + "; Path=/; Max-Age=" + (int)PairSessionLife.TotalSeconds + "; Secure; HttpOnly; SameSite=Lax";
        }

        /// <summary>Does this Cookie header hold a live pairing session?</summary>
        public bool PairSessionOk(string cookie)
        {
            string v = CookieValue(cookie, PairCookie);
            if (v == null || v.Length > 100) return false;
            string h = Sha(v);
            lock (sync) { DateTime until; return pairSessions.TryGetValue(h, out until) && DateTime.UtcNow < until; }
        }

        /// <summary>The other entries of the same phone (same name, the other place): a phone paired at the hotspot and at home is two small entries here, one phone in Devices.</summary>
        public List<string> OtherPlaces(string id)
        {
            List<string> r = new List<string>();
            lock (sync)
            {
                PhoneDevice d = devices.Find(x => x.Id == id);
                if (d == null) return r;
                foreach (PhoneDevice o in devices) if (o.Id != id && SameName(o.Name, d.Name)) r.Add(o.Id);
            }
            return r;
        }

        /// <summary>6.8.12: the places this phone has really reached, newest first: [address, "home" | "hotspot"]. A phone paired at both places is one phone (same name).
        /// Only addresses THIS phone's entries reached are listed - never another phone's, never a guess.</summary>
        public List<string[]> PlacesOf(string id)
        {
            List<string[]> r = new List<string[]>();
            lock (sync)
            {
                PhoneDevice d = devices.Find(x => x.Id == id);
                if (d == null) return r;
                for (int i = contacts.Count - 1; i >= 0 && r.Count < 6; i--)
                {
                    PhoneDevice e = devices.Find(x => x.Id == contacts[i][0]);
                    if (e == null || !SameName(e.Name, d.Name)) continue;
                    string door = e.Home ? "home" : "hotspot", addr = contacts[i][1];
                    if (!r.Exists(p => p[0] == addr && p[1] == door)) r.Add(new[] { addr, door });
                }
            }
            return r;
        }

        /// <summary>Ends every pairing session (the home door closed).</summary>
        public void ClosePairSessions() { lock (sync) pairSessions.Clear(); }
    }
}
