// Velora - HomeJudge.cs (6.8.10, step E of docs/HOME-WIFI-PLAN.md): the home-network judge.
// It reads FACTS about the networks this PC is on (all local: Windows' own network list, "netsh wlan show interfaces", the adapter's address
// and mask, the router's hardware address from Windows' neighbour table) and gives a plain verdict. It only JUDGES and REMEMBERS:
//   * automatic refusals (no question is even offered): a work / school (802.1X, domain) network, an open Wi-Fi, WEP, a network Windows says
//     needs a sign-in page (Windows' OWN state, no probe is sent), anything on the rejector lists (the installer's words, any .edu name, the
//     owner's list: they always beat marking), an address that is not private, a network bigger than /22 (/23 and /22 are allowed with a notice);
//     Windows' category Public is not a refusal but "make it Private first" (the existing button).
//   * fingerprint = { the router's hardware address, the subnet, the name }. TWO OF THREE must match to call it the same network. With the
//     router's address among the two (a firmware update renamed it, the range was changed) it is the same network and the record follows it.
//     With only name + range (the router's address is different: a new router, a mesh main unit swapped, or a FAKE with the same name) the
//     owner is asked once: "Looks like your home network but the router is different. Still home?". A new router with a new name and range
//     is simply a new network.
//   * marking is the owner's Yes in a native Velora window on this PC (Agent.Home.cs); the page can only start the question. A marked network
//     stays trusted about a year without being seen; every sighting renews the year; after that Velora asks again.
//   * the list is kept ON THIS PC ONLY (%LOCALAPPDATA%\Velora\home-networks.txt, never in the program folder). No name or hardware address is
//     ever written to the activity log, and nothing here connects anywhere or opens any door (the home door is step F).
// File format (UTF-8, one entry per line):  notice=0  |  home|<id>|<name>|<router hardware address>|<subnet>|<auth>|<added ms>|<seen ms>
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;

namespace SecureFolder
{
    /// <summary>What Velora can read about one network this PC is on. Auth: wpa3-personal, wpa2-personal, wpa2-wpa3, wpa-personal, enterprise, open, wep, unknown ("" = a cable).</summary>
    internal sealed class HomeFacts
    {
        public string Name = "", Kind = "", Auth = "", Category = "", Mac = "", Suffix = "", Address = "", InterfaceId = "", By = "";
        public int Prefix;                       // 24 = a /24; 0 = could not be read
        public bool SignIn;                      // Windows itself says this network needs a sign-in page (a captive portal)
        public string Subnet { get { return HomeJudge.SubnetOf(Address, Prefix); } }
    }

    internal sealed class HomeEntry
    {
        public string Id = "", Name = "", Mac = "", Subnet = "", Auth = "";
        public long Added, Seen;
    }

    internal sealed class HomeVerdict
    {
        public string State = "unsure";          // refused | unsure | public | wait | new | home | router
        public string Reason = "";               // refused: rejector, edu, enterprise, open, wep, domain, portal, address, big
        public string Text = "", Notice = "";
        public HomeEntry Match;                  // the marked network this one is (home / router), or the one that ran out (new + Stale)
        public bool Stale;                       // a marked network of this fingerprint ran out (not seen for over a year)
        public bool CanMark { get { return State == "new" || State == "router"; } }
        public bool OfferPrivate { get { return State == "public"; } }
    }

    internal sealed class HomeNet { public HomeFacts Facts; public HomeVerdict Verdict; }

    internal static class HomeJudge
    {
        public const int TrustDays = 365;                         // "about a year" without being seen
        private const int MaxEntries = 20;
        private static readonly object sync = new object();
        private static string fileOverride;
        private static List<HomeEntry> cache;
        private static bool noticeOn = true;
        private static Func<List<HomeFacts>> factsOverride;
        private static Func<DateTime> clock = delegate { return DateTime.UtcNow; };

        /// <summary>The activity log (title, text). Set by the agent. Nothing passed here ever holds a network name or a hardware address.</summary>
        internal static Action<string, string> Log;
        /// <summary>Called once per appearance when a marked network is back with a different router (the agent shows a notice on this PC).</summary>
        internal static Action OnRouterDifferent;

        /// <summary>Tests only: keep the list in this file (null = the real %LOCALAPPDATA%\Velora\home-networks.txt) and forget everything remembered in memory.</summary>
        internal static void UseFile(string path) { lock (sync) { fileOverride = path; cache = null; noticeOn = true; lastSig = ""; lastObserved = DateTime.MinValue; noticed.Clear(); cachedNets = null; } }
        /// <summary>Tests and the dev server: use these facts instead of reading the networks (null = read them).</summary>
        internal static void UseFacts(Func<List<HomeFacts>> f) { lock (sync) { factsOverride = f; cachedNets = null; } }
        /// <summary>Tests only: use this clock (null = the real one).</summary>
        internal static void UseClock(Func<DateTime> c) { lock (sync) { clock = c ?? (Func<DateTime>)(delegate { return DateTime.UtcNow; }); } }

        internal static string FilePath
        {
            get { return fileOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Velora", "home-networks.txt"); }
        }

        private static DateTime Now() { return clock(); }
        internal static long NowMs() { return Ms(Now()); }
        private static long Ms(DateTime t) { return (long)(t.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; }

        // ---------------- the owner's marked networks (this PC only) ----------------

        private static void Load()
        {
            if (cache != null) return;
            List<HomeEntry> l = new List<HomeEntry>();
            bool notice = true;
            try
            {
                if (File.Exists(FilePath))
                    foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        string t = (line ?? "").Trim();
                        if (t.Length == 0 || t.StartsWith("#")) continue;
                        if (t == "notice=0") { notice = false; continue; }
                        string[] p = t.Split('|');
                        if (p[0] != "home" || p.Length < 8 || p[1].Length == 0 || p[2].Length == 0 || l.Count >= MaxEntries) continue;
                        HomeEntry e = new HomeEntry { Id = p[1], Name = p[2], Mac = Rejector.NormMac(p[3]), Subnet = p[4], Auth = p[5] };
                        long.TryParse(p[6], out e.Added); long.TryParse(p[7], out e.Seen);
                        if (e.Mac.Length == 0 || e.Subnet.Length == 0) continue;                  // without the router's address and the range it can prove nothing
                        l.Add(e);
                    }
            }
            catch (Exception ex) { Program.Trace("home networks list unreadable: " + ex.Message); }
            cache = l; noticeOn = notice;
        }

        private static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                StringBuilder sb = new StringBuilder("# Velora home networks you marked. Kept on this PC only (never in the program folder, never sent anywhere).\r\n");
                if (!noticeOn) sb.Append("notice=0\r\n");
                foreach (HomeEntry e in cache)
                    sb.Append("home|").Append(e.Id).Append('|').Append(e.Name).Append('|').Append(e.Mac).Append('|').Append(e.Subnet).Append('|').Append(e.Auth).Append('|').Append(e.Added).Append('|').Append(e.Seen).Append("\r\n");
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));            // whole file first, then swapped in: never half a list
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
            }
            catch (Exception ex) { Program.Trace("home networks list not saved: " + ex.Message); }
        }

        private static HomeEntry Copy(HomeEntry e) { return new HomeEntry { Id = e.Id, Name = e.Name, Mac = e.Mac, Subnet = e.Subnet, Auth = e.Auth, Added = e.Added, Seen = e.Seen }; }

        /// <summary>The marked networks (copies).</summary>
        internal static List<HomeEntry> Entries()
        {
            lock (sync) { Load(); List<HomeEntry> r = new List<HomeEntry>(); foreach (HomeEntry e in cache) r.Add(Copy(e)); return r; }
        }

        /// <summary>"Tell me when my home router looks different" (default on).</summary>
        internal static bool NoticeOn
        {
            get { lock (sync) { Load(); return noticeOn; } }
            set { lock (sync) { Load(); if (noticeOn == value) return; noticeOn = value; Save(); } }
        }

        /// <summary>Forget removes a marked network. True when it was there.</summary>
        internal static bool Forget(string id)
        {
            bool done = false;
            lock (sync)
            {
                Load();
                int i = cache.FindIndex(delegate (HomeEntry e) { return e.Id == id; });
                if (i >= 0) { cache.RemoveAt(i); Save(); done = true; cachedNets = null; }
            }
            if (done) Say("Home network: forgotten", "A marked home network was forgotten in Settings > Network. Velora no longer trusts it as home.");
            return done;
        }

        private static void Say(string title, string text)
        {
            Action<string, string> l = Log;
            if (l == null) return;
            try { l(title, text); } catch (Exception ex) { Program.Trace("home network log: " + ex.Message); }
        }

        // ---------------- small pure helpers ----------------

        internal static string SubnetOf(string address, int prefix)
        {
            IPAddress ip;
            if (prefix <= 0 || prefix > 32 || !IPAddress.TryParse(address ?? "", out ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return "";
            byte[] b = ip.GetAddressBytes();
            uint v = ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
            uint mask = prefix == 32 ? 0xFFFFFFFFu : ~(0xFFFFFFFFu >> prefix);
            v &= mask;
            return ((v >> 24) & 255) + "." + ((v >> 16) & 255) + "." + ((v >> 8) & 255) + "." + (v & 255) + "/" + prefix;
        }

        internal static int PrefixOf(IPAddress mask)
        {
            if (mask == null || mask.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return 0;
            int n = 0; bool zero = false;
            foreach (byte b in mask.GetAddressBytes())
                for (int i = 7; i >= 0; i--)
                {
                    bool one = (b & (1 << i)) != 0;
                    if (one && zero) return 0;                                                  // a mask with holes is not a network mask
                    if (one) n++; else zero = true;
                }
            return n;
        }

        internal static bool IsPrivateV4(string address)
        {
            IPAddress ip;
            if (!IPAddress.TryParse(address ?? "", out ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;
            byte[] b = ip.GetAddressBytes();
            return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
        }

        /// <summary>The router's hardware address, shown by its ending only: "3F:A2". "" when unknown.</summary>
        internal static string RouterEnd(string mac)
        {
            string m = Rejector.NormMac(mac);
            return m.Length == 12 ? (m.Substring(8, 2) + ":" + m.Substring(10, 2)).ToUpperInvariant() : "";
        }

        private static string NameKey(string name) { return PhoneAccess.HotspotBase(name ?? "").Trim().ToLowerInvariant(); }

        /// <summary>What "netsh wlan show interfaces" calls the Authentication, in Velora's own words (see HomeFacts.Auth).</summary>
        internal static string AuthKind(string netsh)
        {
            string v = (netsh ?? "").Trim().ToLowerInvariant();
            if (v.Length == 0) return "unknown";
            if (v.Contains("enterprise") || v.Contains("802.1x") || v.Contains("eap")) return "enterprise";
            if (v == "open" || v.Contains("owe") || v.Contains("enhanced open") || v == "none") return "open";
            if (v.Contains("wep") || v.Contains("shared")) return "wep";
            bool w3 = v.Contains("wpa3") || v.Contains("sae"), w2 = v.Contains("wpa2") || v.Contains("rsna");
            if (w3 && w2) return "wpa2-wpa3";
            if (w3) return "wpa3-personal";
            if (w2) return "wpa2-personal";
            if (v.StartsWith("wpa")) return "wpa-personal";
            return "unknown";                                       // another language's word: the Windows list is asked instead (WinRT, below)
        }

        /// <summary>Windows' own NetworkAuthenticationType (the same words in every language), in Velora's words.</summary>
        internal static string AuthKindWin(string type)
        {
            switch ((type ?? "").Trim())
            {
                case "None": case "Open80211": case "Owe": case "WpaNone": return "open";
                case "SharedKey80211": return "wep";
                case "Wpa": case "Rsna": case "Wpa3": case "Wpa3Enterprise192Bits": case "Wpa3Enterprise": return "enterprise";
                case "WpaPsk": return "wpa-personal";
                case "RsnaPsk": return "wpa2-personal";
                case "Wpa3Sae": return "wpa3-personal";
                default: return "unknown";
            }
        }

        internal static string AuthText(string auth)
        {
            switch (auth)
            {
                case "wpa3-personal": return "password-protected (WPA3)";
                case "wpa2-personal": return "password-protected (WPA2)";
                case "wpa2-wpa3": return "password-protected (WPA2/WPA3)";
                case "wpa-personal": return "password-protected (old WPA)";
                case "enterprise": return "work or school login (802.1X)";
                case "open": return "no password";
                case "wep": return "very old protection (WEP)";
                case "": return "cable";
                default: return "protection not known";
            }
        }

        // ---------------- the judge (pure: facts + the list + the clock in, a verdict out) ----------------

        private static string RejectorSays(HomeFacts f)
        {
            if (!string.IsNullOrEmpty(f.By)) return f.By;
            if (NetGuard.BuiltInHit(f.Name, f.Suffix)) return "built-in";
            if (Rejector.OwnerWordHit(f.Name, f.Suffix) || Rejector.MatchesNet(f.Name, f.Mac, f.Suffix)) return "owner";
            return "";
        }

        private static bool IsEdu(string s)
        {
            string n = (s ?? "").Trim().ToLowerInvariant();
            return n.EndsWith(".edu") || n.Contains(".edu.") || n.Contains(".edu ") || n == "edu";
        }

        private static HomeVerdict Refuse(string reason, string text)
        {
            return new HomeVerdict { State = "refused", Reason = reason, Text = text };
        }

        internal static HomeVerdict Judge(HomeFacts f, List<HomeEntry> entries, DateTime now)
        {
            // 1. the rejector's lists beat everything, marking included
            string by = RejectorSays(f);
            if (by.Length > 0)
            {
                if (IsEdu(f.Name) || IsEdu(f.Suffix)) return Refuse("edu", "This is a college network. Velora never calls a college network home.");
                if (by == "owner") return Refuse("rejector", "You blocked this network in Settings > Network, so it can never be your home network. Unblock it there first if that was a mistake.");
                if (by == "learned") return Refuse("rejector", "Velora learned that this is the same network as one that is blocked, so it can never be your home network.");
                return Refuse("rejector", "This network is on the installer's block list, so Velora never uses it and it cannot be your home network.");
            }
            // 2. what a home network is not
            if (f.Category == "domain") return Refuse("domain", "Windows says this PC is on a work (domain) network. Velora never calls that home.");
            if (f.SignIn) return Refuse("portal", "Windows says this network needs a sign-in page first (a hotel, cafe or college style Wi-Fi). Velora never calls that home.");
            if (f.Kind == "wifi")
            {
                if (f.Auth == "enterprise") return Refuse("enterprise", "This Wi-Fi needs a personal login (a work or school network). Velora never calls that home.");
                if (f.Auth == "open") return Refuse("open", "This Wi-Fi has no password, so anyone can join it. Velora never calls that home.");
                if (f.Auth == "wep") return Refuse("wep", "This Wi-Fi uses a very old protection (WEP) that is easy to break. Velora does not call it home. Switch the router to WPA2 or WPA3 first.");
                if (string.IsNullOrEmpty(f.Auth) || f.Auth == "unknown") return new HomeVerdict { State = "unsure", Reason = "auth", Text = "Velora could not read how this Wi-Fi is protected, so it cannot call it home. Look again in a moment." };
            }
            if (!IsPrivateV4(f.Address)) return Refuse("address", "This network gives this PC an address that is not a home-style private address, so Velora cannot use it as home.");
            if (f.Prefix <= 0) return new HomeVerdict { State = "unsure", Reason = "size", Text = "Velora could not read how big this network is. Look again in a moment." };
            if (f.Prefix < 22) return Refuse("big", "This network is far bigger than a home network (more than a /22). Velora never calls that home.");
            if (f.Prefix > 30) return Refuse("address", "This network is too small to be a home network (a /" + f.Prefix + "), so Velora cannot use it as home.");
            // 3. Windows' own category
            if (f.Category == "public") return new HomeVerdict { State = "public", Reason = "public", Text = "Windows calls this network Public. Make it Private first (the button below), then Velora can look at it again." };
            if (f.Category != "private") return new HomeVerdict { State = "unsure", Reason = "category", Text = "Velora could not ask Windows about this network. Look again in a moment." };
            // 4. the fingerprint needs the router's hardware address
            if (string.IsNullOrEmpty(f.Mac)) return new HomeVerdict { State = "wait", Reason = "router", Text = "Velora cannot see your router's hardware address yet. Wait a few seconds and look again." };

            string notice = "";
            if (f.Prefix < 24) notice = "This network is bigger than most homes (a /" + f.Prefix + ", up to " + ((1 << (32 - f.Prefix)) - 2) + " devices). Velora allows it. Make sure it really is your home.";
            if (f.Kind == "wifi" && f.Auth == "wpa-personal") notice = (notice.Length > 0 ? notice + " " : "") + "This Wi-Fi uses the older WPA protection. It works, but WPA2 or WPA3 in the router is safer.";

            // 5. is it a network the owner marked? (two of three: router address, subnet, name)
            HomeEntry best = null; bool bestSame = false; int bestKey = 0;
            string subnet = f.Subnet, name = NameKey(f.Name);
            foreach (HomeEntry e in entries ?? new List<HomeEntry>())
            {
                bool macEq = f.Mac.Length > 0 && e.Mac == f.Mac, subEq = subnet.Length > 0 && e.Subnet == subnet, nameEq = name.Length > 0 && !Rejector.GenericName(f.Name) && NameKey(e.Name) == name;
                int count = (macEq ? 1 : 0) + (subEq ? 1 : 0) + (nameEq ? 1 : 0);
                if (count < 2) continue;
                bool same = macEq;                                            // the router itself is one of the two: the same network
                int key = (same ? 100 : 50) + count * 10;
                if (key > bestKey || (key == bestKey && best != null && e.Seen > best.Seen)) { best = e; bestSame = same; bestKey = key; }
            }
            HomeVerdict v = new HomeVerdict { Notice = notice };
            bool stale = best != null && Ms(now) - best.Seen > (long)TrustDays * 86400000L;
            if (best != null && !stale)
            {
                v.Match = best;
                if (bestSame) { v.State = "home"; v.Text = "This is your home network. Velora trusts it (marked, and seen again now)."; }
                else { v.State = "router"; v.Text = "Looks like your home network but the router is different. Still home?"; }
                return v;
            }
            v.State = "new"; v.Match = best; v.Stale = stale;
            v.Text = stale ? "You marked a network like this before, but it was not seen for over a year, so Velora asks again. If it is your home, you can mark it."
                           : "This looks like a home network (password-protected, private, a normal size). If it is yours, you can mark it as your home network.";
            return v;
        }

        /// <summary>What marking would show the owner, in plain words (the native window and the page use the same lines).</summary>
        internal static string Describe(HomeFacts f)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(f.Kind == "wifi" ? "Wi-Fi \u201C" + f.Name + "\u201D, " + AuthText(f.Auth) : "Cable network \u201C" + f.Name + "\u201D");
            string end = RouterEnd(f.Mac);
            if (end.Length > 0) sb.Append("\nRouter address ends in ").Append(end);
            string sub = f.Subnet;
            if (sub.Length > 0) sb.Append("\nNetwork ").Append(sub.Substring(0, sub.LastIndexOf('.') + 1)).Append("x (/").Append(f.Prefix).Append(')');
            return sb.ToString();
        }

        /// <summary>The fingerprint as one string (so "the network changed while you were answering" can be noticed).</summary>
        internal static string Print(HomeFacts f) { return (f.Mac ?? "") + "|" + f.Subnet + "|" + NameKey(f.Name); }

        // ---------------- reading the facts (read only; nothing is sent, nothing is changed) ----------------

        private sealed class WinProfile { public string AdapterId = "", Name = "", Level = "", Auth = ""; }

        /// <summary>Windows' own connection profiles (WinRT: the same list the Network flyout uses): which adapter, its connectivity level and its security type.</summary>
        private static List<WinProfile> WinProfiles()
        {
            List<WinProfile> r = new List<WinProfile>();
            try
            {
                Type t = Type.GetType("Windows.Networking.Connectivity.NetworkInformation, Windows, ContentType=WindowsRuntime");
                if (t == null) return r;
                IEnumerable list = t.GetMethod("GetConnectionProfiles").Invoke(null, null) as IEnumerable;
                if (list == null) return r;
                foreach (object p in list)
                {
                    try
                    {
                        Type pt = p.GetType();
                        WinProfile w = new WinProfile();
                        w.Level = Convert.ToString(pt.GetMethod("GetNetworkConnectivityLevel").Invoke(p, null));
                        if (w.Level == "None") continue;                                                   // a saved network that is not connected now
                        w.Name = Convert.ToString(pt.GetProperty("ProfileName").GetValue(p, null));
                        object ad = pt.GetProperty("NetworkAdapter").GetValue(p, null);
                        if (ad != null) w.AdapterId = Convert.ToString(ad.GetType().GetProperty("NetworkAdapterId").GetValue(ad, null)).Trim('{', '}').ToLowerInvariant();
                        object sec = pt.GetProperty("NetworkSecuritySettings").GetValue(p, null);
                        if (sec != null) w.Auth = Convert.ToString(sec.GetType().GetProperty("NetworkAuthenticationType").GetValue(sec, null));
                        r.Add(w);
                    }
                    catch (Exception ex) { Program.Trace("home judge: a Windows profile was not read: " + ex.Message); }
                }
            }
            catch (Exception ex) { Program.Trace("home judge: Windows profiles not read: " + ex.Message); }
            return r;
        }

        private static string GuidKey(string id) { return (id ?? "").Trim().Trim('{', '}').ToLowerInvariant(); }

        /// <summary>The facts of every network this PC is on now (the real reading).</summary>
        internal static List<HomeFacts> ReadFacts()
        {
            List<HomeFacts> result = new List<HomeFacts>();
            List<CurrentNet> now = Rejector.Current();                                               // name, kind, category, router address, suffix, rejector answer
            if (now.Count == 0) return result;
            List<WifiAdapter> wifi = new List<WifiAdapter>();
            bool anyWifi = false;
            foreach (CurrentNet c in now) if (c.Kind == "wifi") anyWifi = true;
            if (anyWifi) { try { wifi = BeamWifi.ParseAll(BeamWifi.ReadText()); } catch (Exception ex) { Program.Trace("home judge: netsh not read: " + ex.Message); } }
            List<WinProfile> win = WinProfiles();
            Dictionary<string, NetworkInterface> byId = new Dictionary<string, NetworkInterface>();
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces()) byId[GuidKey(ni.Id)] = ni;
            foreach (CurrentNet c in now)
            {
                HomeFacts f = new HomeFacts { Name = c.Name, Kind = c.Kind, Category = c.Category, Mac = c.Mac ?? "", Suffix = c.Suffix ?? "", InterfaceId = c.InterfaceId ?? "", By = c.By ?? "" };
                NetworkInterface ni; byId.TryGetValue(GuidKey(c.InterfaceId), out ni);
                if (ni != null)
                    try
                    {
                        foreach (UnicastIPAddressInformation u in ni.GetIPProperties().UnicastAddresses)
                        {
                            if (u.Address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || u.Address.ToString().StartsWith("169.254.")) continue;
                            f.Address = u.Address.ToString(); f.Prefix = PrefixOf(u.IPv4Mask);
                            break;
                        }
                    }
                    catch (Exception ex) { Program.Trace("home judge: address not read: " + ex.Message); }
                WinProfile wp = null;
                foreach (WinProfile w in win) if (w.AdapterId == GuidKey(c.InterfaceId)) { wp = w; break; }
                if (wp != null && wp.Level == "ConstrainedInternetAccess") f.SignIn = true;                // Windows' own "sign-in needed" state (no probe from Velora)
                if (c.Kind == "wifi")
                {
                    foreach (WifiAdapter a in wifi)
                        if (a.Connected && (GuidKey(a.Guid) == GuidKey(c.InterfaceId) || (ni != null && string.Equals(a.Name, ni.Name, StringComparison.OrdinalIgnoreCase)))) { f.Auth = AuthKind(a.Auth); break; }
                    if ((string.IsNullOrEmpty(f.Auth) || f.Auth == "unknown") && wp != null) f.Auth = AuthKindWin(wp.Auth);   // another language's words: ask Windows' list
                    if (string.IsNullOrEmpty(f.Auth)) f.Auth = "unknown";
                }
                result.Add(f);
            }
            return result;
        }

        // ---------------- judging what is connected now ----------------

        /// <summary>Every network this PC is on, with its verdict.</summary>
        internal static List<HomeNet> Nets()
        {
            Func<List<HomeFacts>> src; List<HomeEntry> entries;
            lock (sync) { src = factsOverride; Load(); entries = new List<HomeEntry>(); foreach (HomeEntry e in cache) entries.Add(Copy(e)); }
            List<HomeFacts> facts;
            try { facts = src != null ? src() : ReadFacts(); } catch (Exception ex) { Program.Trace("home judge: facts not read: " + ex.Message); facts = new List<HomeFacts>(); }
            DateTime now = Now();
            List<HomeNet> r = new List<HomeNet>();
            foreach (HomeFacts f in facts) r.Add(new HomeNet { Facts = f, Verdict = Judge(f, entries, now) });
            return r;
        }

        private static List<HomeNet> cachedNets; private static DateTime cachedAt = DateTime.MinValue;

        private static List<HomeNet> NetsCached()
        {
            lock (sync) { if (cachedNets != null && (Now() - cachedAt).TotalSeconds < 15) return cachedNets; }
            List<HomeNet> n = Nets();
            lock (sync) { cachedNets = n; cachedAt = Now(); }
            return n;
        }

        internal static HomeNet Find(string name)
        {
            foreach (HomeNet n in Nets()) if (string.Equals(n.Facts.Name, name ?? "", StringComparison.OrdinalIgnoreCase)) return n;
            return null;
        }

        // ---------------- marking (only after the owner's Yes in a Velora window on this PC) ----------------

        /// <summary>The lines of the native question for this network (title, heading, text, yes, no).</summary>
        internal static string[] AskText(HomeNet n)
        {
            if (n.Verdict.State == "router")
                return new[] { "Velora - Still your home network?", "Still your home network?",
                    "This looks like your home network, but the router is different:\n\n" + Describe(n.Facts) + "\n\nA new router, a swapped mesh unit or someone else's Wi-Fi with the same name would all look like this.\n\nChoose Yes only if you changed the router yourself or know it is yours. Velora remembers it on this PC only and sends nothing anywhere.", "Yes, it is still home", "No" };
            return new[] { "Velora - Is this your home network?", "Is this your home network?",
                "Velora found:\n\n" + Describe(n.Facts) + (n.Verdict.Notice.Length > 0 ? "\n\n" + n.Verdict.Notice : "") + "\n\nChoose Yes only if this is YOUR home network (not a college, office, hostel, cafe or a neighbour's). Velora remembers it on this PC only for about a year, and sends nothing anywhere. This does not open any door by itself.", "Yes, this is my home", "No" };
        }

        /// <summary>Marks the connected network called <paramref name="name"/> as home. <paramref name="print"/> is what the owner was shown (Print): if the network changed while the question was open, nothing is marked. Null = done, otherwise the reason in plain words.</summary>
        internal static string MarkNow(string name, string print)
        {
            HomeNet n = Find(name);
            if (n == null) return "That network is not connected any more.";
            if (print != null && Print(n.Facts) != print) return "The network changed while you were answering, so nothing was marked. Look again and ask once more.";
            HomeVerdict v = n.Verdict;
            if (v.State == "home") return "This network is already marked as your home.";
            if (!v.CanMark) return v.Text;
            string nm = (n.Facts.Name ?? "").Trim();
            if (nm.Length == 0 || nm.Length > 120 || nm.IndexOfAny(new[] { '|', '\r', '\n', '\t' }) >= 0) return "This network's name has characters Velora cannot store.";
            long t = Ms(Now());
            bool updated = false;
            lock (sync)
            {
                Load();
                HomeEntry e = null;
                if (v.Match != null) e = cache.Find(delegate (HomeEntry x) { return x.Id == v.Match.Id; });
                if (e == null)
                {
                    if (cache.Count >= MaxEntries) return "You already have " + MaxEntries + " home networks marked. Forget one first.";
                    e = new HomeEntry { Id = Http.RandomHex(12), Added = t };
                    cache.Add(e);
                }
                else updated = true;
                e.Name = nm; e.Mac = n.Facts.Mac; e.Subnet = n.Facts.Subnet; e.Auth = n.Facts.Auth ?? ""; e.Seen = t;
                Save(); cachedNets = null;
            }
            Say(updated ? "Home network: updated" : "Home network: marked", updated ? "The owner confirmed on this PC that a marked home network is still home (its router or range changed). The record was updated." : "The owner marked the network this PC is on as home, after confirming on this PC. It is kept on this PC only.");
            return null;
        }

        // ---------------- watching (called by the agent when the networks change) ----------------

        private static string lastSig = ""; private static DateTime lastObserved = DateTime.MinValue;
        private static readonly HashSet<string> noticed = new HashSet<string>();

        private static string Signature()
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    sb.Append(ni.Id).Append('=');
                    foreach (UnicastIPAddressInformation u in ni.GetIPProperties().UnicastAddresses) if (u.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) sb.Append(u.Address).Append(',');
                    sb.Append(';');
                }
            }
            catch (Exception ex) { Program.Trace("home judge: signature: " + ex.Message); }
            return sb.ToString();
        }

        /// <summary>Looks at the networks only when they changed (or every 10 minutes); renews the year of a marked network that is here again.</summary>
        internal static void Observe()
        {
            string sig = Signature();
            lock (sync)
            {
                if (sig == lastSig && (Now() - lastObserved).TotalMinutes < 10) return;
                lastSig = sig; lastObserved = Now();
            }
            ObserveNow();
        }

        /// <summary>One look now: renews marked networks that are here, and asks the agent for a notice (once per appearance) when the router looks different.</summary>
        internal static void ObserveNow()
        {
            List<HomeNet> nets = Nets();
            bool tell = false; string changed = null;
            lock (sync)
            {
                Load();
                HashSet<string> present = new HashSet<string>();
                long t = Ms(Now());
                foreach (HomeNet n in nets)
                {
                    HomeVerdict v = n.Verdict;
                    if (v.State == "home" && v.Match != null)
                    {
                        HomeEntry e = cache.Find(delegate (HomeEntry x) { return x.Id == v.Match.Id; });
                        if (e == null) continue;
                        bool dirty = false;
                        if (t - e.Seen > 12L * 3600000L) { e.Seen = t; dirty = true; }
                        string sub = n.Facts.Subnet, nm = (n.Facts.Name ?? "").Trim();
                        if (sub.Length > 0 && e.Subnet != sub) { e.Subnet = sub; dirty = true; changed = "range"; }                 // the router's address matched: the range or the name followed it
                        if (nm.Length > 0 && nm.Length <= 120 && nm.IndexOfAny(new[] { '|', '\r', '\n', '\t' }) < 0 && !Rejector.GenericName(nm) && NameKey(e.Name) != NameKey(nm)) { e.Name = nm; dirty = true; changed = "name"; }
                        if (dirty) { Save(); cachedNets = null; }
                    }
                    else if (v.State == "router" && v.Match != null)
                    {
                        string key = v.Match.Id + "|" + n.Facts.InterfaceId;
                        present.Add(key);
                        if (noticed.Add(key) && noticeOn) tell = true;
                    }
                }
                noticed.RemoveWhere(delegate (string k) { return !present.Contains(k); });                                           // it can be noticed again when it comes back
            }
            if (changed != null) Say("Home network: details followed the router", "A marked home network kept its router, but its " + changed + " changed (for example after a router update). The record followed it.");
            if (tell)
            {
                Say("Home network: the router looks different", "A network looks like a marked home network but its router is different. Settings > Network asks whether it is still home. Nothing was changed.");
                Action a = OnRouterDifferent;
                if (a != null) { try { a(); } catch (Exception ex) { Program.Trace("home judge notice: " + ex.Message); } }
            }
        }

        // ---------------- "Only my marked networks" (the rejector's strict mode): a marked home network counts ----------------

        /// <summary>True when the interface is on a network that is judged HOME right now (marked, the router matches, every refusal passed). Used only when the strict mode is on.</summary>
        internal static bool AllowsInOnlyMode(string interfaceId)
        {
            lock (sync) { Load(); if (cache.Count == 0) return false; }
            foreach (HomeNet n in NetsCached())
                if (GuidKey(n.Facts.InterfaceId) == GuidKey(interfaceId)) return n.Verdict.State == "home";
            return false;
        }
    }
}
