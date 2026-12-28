// Velora - Rejector.cs (6.8.6, step A of docs/HOME-WIFI-PLAN.md): the Wi-Fi rejector.
// The OWNER's own list of networks Velora must never use, and a stricter switch "Only my marked networks".
//   * NetGuard.cs (4.5.1) already refuses networks by words from blocked-words.txt (written at install, admin-only) and by what it
//     learned. That list could not be changed from the app. This file adds the owner's list, kept ON THIS PC ONLY in
//     %LOCALAPPDATA%\Velora\rejector.txt (never in the program folder, never in GitHub). Both lists are used; the installer's words
//     and the owner's list beat everything, and the installer's words can NOT be removed here.
//   * A blocked network gets: no phone door (PhoneServer opens no listener there and closes live connections), so no Beam, no gallery,
//     no pairing; no "Make it Private"; one activity line without any name. It resumes by itself when the network is gone.
//   * Nothing here connects anywhere. It only reads Windows' own local network information (network profiles, the neighbour table).
// File format (one entry per line, UTF-8):  only=1   |   word|<word>|<added ms>   |   net|<name>|<router hardware address>|<dns suffix>|<added ms>
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;

namespace SecureFolder
{
    internal sealed class RejectorEntry
    {
        public string Id, Kind;                  // Kind: "word" or "net"
        public string Label;                     // a word, or the network's name (what the owner reads)
        public string Mac = "", Suffix = "";     // net only
        public long Added;
    }

    internal sealed class CurrentNet
    {
        public string Name = "", Mac = "", Suffix = "", Kind = "", Category = "", InterfaceId = "";
        public bool Blocked;
        public string By = "";                   // "installer" | "owner" | "learned" | ""
    }

    internal static class Rejector
    {
        private static readonly object sync = new object();
        private static string fileOverride;
        private static List<RejectorEntry> cache;
        private static bool only;

        /// <summary>Tests only: keep the owner's list in this file instead of %LOCALAPPDATA%\Velora\rejector.txt.</summary>
        internal static void UseFile(string path) { lock (sync) { fileOverride = path; cache = null; only = false; } }

        internal static string FilePath
        {
            get { return fileOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Velora", "rejector.txt"); }
        }

        // ---------------- the owner's list ----------------

        private static void Load()
        {
            if (cache != null) return;
            List<RejectorEntry> l = new List<RejectorEntry>();
            bool o = false;
            try
            {
                if (File.Exists(FilePath))
                    foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        string t = (line ?? "").Trim();
                        if (t.Length == 0 || t.StartsWith("#")) continue;
                        if (t == "only=1") { o = true; continue; }
                        string[] p = t.Split('|');
                        long added = 0;
                        if (p[0] == "word" && p.Length >= 2 && p[1].Length >= 3) { if (p.Length > 2) long.TryParse(p[2], out added); l.Add(MakeWord(p[1], added)); }
                        else if (p[0] == "net" && p.Length >= 4 && p[1].Length > 0) { if (p.Length > 4) long.TryParse(p[4], out added); l.Add(MakeNet(p[1], p[2], p[3], added)); }
                    }
            }
            catch (Exception ex) { Program.Trace("rejector list unreadable: " + ex.Message); }
            cache = l; only = o;
        }

        private static RejectorEntry MakeWord(string w, long added)
        {
            return new RejectorEntry { Kind = "word", Label = w, Added = added, Id = Hash("word:" + w) };
        }

        private static RejectorEntry MakeNet(string name, string mac, string suffix, long added)
        {
            mac = NormMac(mac); suffix = (suffix ?? "").Trim().ToLowerInvariant();
            return new RejectorEntry { Kind = "net", Label = name, Mac = mac, Suffix = suffix, Added = added, Id = Hash("net:" + PhoneAccess.HotspotBase(name).ToLowerInvariant() + "|" + mac + "|" + suffix) };
        }

        private static string Hash(string s)
        {
            using (SHA1 h = SHA1.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-", "").ToLowerInvariant().Substring(0, 12);
        }

        private static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                StringBuilder sb = new StringBuilder("# Velora Wi-Fi rejector: networks Velora never uses. Kept on this PC only.\r\n");
                if (only) sb.Append("only=1\r\n");
                foreach (RejectorEntry e in cache)
                {
                    if (e.Kind == "word") sb.Append("word|").Append(e.Label).Append('|').Append(e.Added).Append("\r\n");
                    else sb.Append("net|").Append(e.Label).Append('|').Append(e.Mac).Append('|').Append(e.Suffix).Append('|').Append(e.Added).Append("\r\n");
                }
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));            // whole file first, then swapped in: never half a list
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
            }
            catch (Exception ex) { Program.Trace("rejector list not saved: " + ex.Message); }
        }

        /// <summary>The owner's entries (a copy).</summary>
        internal static List<RejectorEntry> Entries() { lock (sync) { Load(); return new List<RejectorEntry>(cache); } }

        /// <summary>The owner's words, lower-case (NetGuard.Extra adds them to its own list).</summary>
        internal static List<string> Words()
        {
            List<string> r = new List<string>();
            lock (sync) { Load(); foreach (RejectorEntry e in cache) if (e.Kind == "word") r.Add(e.Label); }
            return r;
        }

        /// <summary>Block by a part of the network's name. Null = done, otherwise the reason in plain words.</summary>
        internal static string AddWord(string word)
        {
            string w = (word ?? "").Trim().ToLowerInvariant();
            if (w.Length < 3) return "Use at least 3 letters (a shorter word would block almost every network).";
            if (w.Length > 60) return "That word is too long.";
            if (w.IndexOfAny(new[] { '|', '\r', '\n', '\t' }) >= 0) return "Use only letters, numbers and spaces.";
            System.Net.IPAddress ip;
            if (System.Net.IPAddress.TryParse(w, out ip)) return "Type a part of the network's name, not an address.";
            lock (sync)
            {
                Load();
                RejectorEntry e = MakeWord(w, Ms());
                foreach (RejectorEntry x in cache) if (x.Id == e.Id) return null;
                cache.Add(e); Save();
            }
            return null;
        }

        /// <summary>Block one network by what it IS: its name, its router's hardware address and its DNS suffix. Null = done.</summary>
        internal static string AddNet(string name, string mac, string suffix)
        {
            string n = (name ?? "").Trim();
            if (n.Length == 0 || n.Length > 120) return "That network has no name Velora can use.";
            if (n.IndexOfAny(new[] { '|', '\r', '\n', '\t' }) >= 0) return "That network's name has characters Velora cannot store.";
            string sfx = (suffix ?? "").Trim().ToLowerInvariant();
            if (sfx.IndexOf('.') < 0) sfx = "";                                      // "lan", "home" ... are on thousands of home routers: never a reason
            string m = NormMac(mac);
            if (GenericName(n) && m.Length == 0 && sfx.Length == 0) return "Windows gives this network only a plain name (\"" + n + "\") and Velora cannot tell it apart from others. Block it by a word instead.";
            lock (sync)
            {
                Load();
                RejectorEntry e = MakeNet(n, m, sfx, Ms());
                foreach (RejectorEntry x in cache) if (x.Id == e.Id) return null;
                cache.Add(e); Save();
            }
            return null;
        }

        /// <summary>Takes one of the OWNER's entries off the list. The installer's words are not here and can not be removed.</summary>
        internal static bool Remove(string id)
        {
            lock (sync)
            {
                Load();
                int i = cache.FindIndex(e => e.Id == id);
                if (i < 0) return false;
                cache.RemoveAt(i); Save();
                return true;
            }
        }

        /// <summary>"Only my marked networks": Velora works only on the networks the owner marked (for now: the phone hotspots he trusts). Off by default.</summary>
        internal static bool Only
        {
            get { lock (sync) { Load(); return only; } }
            set { lock (sync) { Load(); if (only == value) return; only = value; Save(); } }
        }

        /// <summary>Set by the phone door: is this network one the owner marked? (trusted hotspot)</summary>
        internal static Func<string, bool> IsMarked;

        internal static bool OnlyAllows(string profileName)
        {
            if (!Only) return true;
            Func<string, bool> m = IsMarked;
            return m != null && m(profileName ?? "");
        }

        private static long Ms() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; }

        // ---------------- matching ----------------

        private static readonly string[] generic = { "network", "unidentified network", "ethernet", "wi-fi", "wifi", "wlan", "local area connection" };

        /// <summary>A name many different networks carry (Windows' own placeholders): never matched by name alone.</summary>
        internal static bool GenericName(string name)
        {
            string b = PhoneAccess.HotspotBase(name).ToLowerInvariant();
            return b.Length == 0 || Array.IndexOf(generic, b) >= 0;
        }

        internal static string NormMac(string mac)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in mac ?? "") if (Uri.IsHexDigit(c)) sb.Append(char.ToLowerInvariant(c));
            return sb.Length == 12 ? sb.ToString() : "";
        }

        /// <summary>True when this network is on the owner's list as a whole network (same name, or same router, or same DNS suffix).</summary>
        internal static bool MatchesNet(string profileName, string mac, string suffix)
        {
            string name = PhoneAccess.HotspotBase(profileName).ToLowerInvariant();
            string m = NormMac(mac), s = (suffix ?? "").Trim().ToLowerInvariant();
            lock (sync)
            {
                Load();
                foreach (RejectorEntry e in cache)
                {
                    if (e.Kind != "net") continue;
                    if (e.Mac.Length > 0 && e.Mac == m) return true;
                    if (e.Suffix.Length > 0 && e.Suffix == s) return true;
                    if (name.Length > 0 && !GenericName(e.Label) && PhoneAccess.HotspotBase(e.Label).ToLowerInvariant() == name) return true;
                }
            }
            return false;
        }

        /// <summary>Does one of the owner's words appear in any of these names?</summary>
        internal static bool OwnerWordHit(params string[] names)
        {
            List<string> w = Words();
            foreach (string n in names)
            {
                string t = (n ?? "").Trim().ToLowerInvariant();
                if (t.Length == 0) continue;
                foreach (string x in w) if (t.Contains(x)) return true;
            }
            return false;
        }

        internal static bool HasNetEntries() { lock (sync) { Load(); return cache.Exists(e => e.Kind == "net"); } }

        // ---------------- one line in the activity log when a blocked network is seen (never its name) ----------------

        private static readonly HashSet<string> seenNow = new HashSet<string>(), seenBefore = new HashSet<string>();
        private static readonly HashSet<string> blockedAddr = new HashSet<string>();
        private static bool noticePending;

        private static int skippedNow;
        internal static void BeginRound() { lock (sync) { seenNow.Clear(); blockedAddr.Clear(); skippedNow = 0; } }

        /// <summary>How many refused networks the last look found (blocked / only-marked mode).</summary>
        internal static int RefusedNow { get { lock (sync) return seenNow.Count; } }
        internal static int SkippedByOnlyMode { get { lock (sync) return skippedNow; } }

        /// <summary>"Only my marked networks" skipped this network (no notice is written for it, but its door closes at once).</summary>
        internal static void SawSkipped(IEnumerable<string> addresses)
        {
            lock (sync) { skippedNow++; if (addresses != null) foreach (string a in addresses) blockedAddr.Add(a); }
        }

        /// <summary>A refused network was seen (its interface id, never its name) with these IPv4 addresses.</summary>
        internal static void Saw(string interfaceId, IEnumerable<string> addresses)
        {
            lock (sync)
            {
                seenNow.Add(interfaceId ?? "");
                if (addresses != null) foreach (string a in addresses) blockedAddr.Add(a);
            }
        }

        internal static void EndRound()
        {
            lock (sync)
            {
                foreach (string k in seenNow) if (!seenBefore.Contains(k)) noticePending = true;     // a NEW refused network, not the same one again every few seconds
                seenBefore.Clear(); foreach (string k in seenNow) seenBefore.Add(k);
            }
        }

        /// <summary>True once per newly seen refused network: the caller writes one activity line.</summary>
        internal static bool TakeNotice() { lock (sync) { bool n = noticePending; noticePending = false; return n; } }

        /// <summary>Is this laptop address on a network the rejector refuses right now?</summary>
        internal static bool IsRefusedAddress(string address) { lock (sync) return blockedAddr.Contains(address ?? ""); }

        // ---------------- what Windows says about the networks this PC is on now (read only) ----------------

        /// <summary>The router's hardware address, from Windows' neighbour table (nothing is sent). "" when Windows does not have it.</summary>
        internal static string GatewayMac(NetworkInterface ni)
        {
            try
            {
                IPv4InterfaceProperties v4 = ni.GetIPProperties().GetIPv4Properties();
                if (v4 == null) return "";
                foreach (GatewayIPAddressInformation g in ni.GetIPProperties().GatewayAddresses)
                {
                    if (g.Address == null || g.Address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || g.Address.ToString() == "0.0.0.0") continue;
                    using (System.Management.ManagementObjectSearcher q = new System.Management.ManagementObjectSearcher(@"root\StandardCimv2",
                        "SELECT LinkLayerAddress, State FROM MSFT_NetNeighbor WHERE InterfaceIndex=" + v4.Index + " AND IPAddress='" + g.Address + "'"))
                        foreach (System.Management.ManagementObject mo in q.Get())
                        {
                            string m = NormMac(Convert.ToString(mo["LinkLayerAddress"]));
                            if (m.Length > 0 && m != "000000000000") return m;
                        }
                }
            }
            catch (Exception ex) { Program.Trace("gateway address not read: " + ex.Message); }
            return "";
        }

        /// <summary>The networks this PC is on now, for the Settings page: name, kind, Windows' category, and whether Velora refuses it (and by whom).</summary>
        internal static List<CurrentNet> Current()
        {
            List<CurrentNet> result = new List<CurrentNet>();
            Dictionary<int, string> names = new Dictionary<int, string>(), cats = new Dictionary<int, string>();
            try
            {
                using (System.Management.ManagementObjectSearcher q = new System.Management.ManagementObjectSearcher(@"root\StandardCimv2", "SELECT InterfaceIndex, NetworkCategory, Name FROM MSFT_NetConnectionProfile"))
                    foreach (System.Management.ManagementObject mo in q.Get())
                    {
                        int index = Convert.ToInt32(mo["InterfaceIndex"]), cat = Convert.ToInt32(mo["NetworkCategory"]);
                        names[index] = Convert.ToString(mo["Name"]); cats[index] = cat == 0 ? "public" : cat == 1 ? "private" : "domain";
                    }
            }
            catch (Exception ex) { Program.Trace("network profiles failed: " + ex.Message); }
            List<string> extra = NetGuard.Extra();
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                IPv4InterfaceProperties v4 = null; IPInterfaceProperties ip = null;
                try { ip = ni.GetIPProperties(); v4 = ip.GetIPv4Properties(); } catch (Exception dx) { Diag.Note("Rejector", dx); }
                if (v4 == null || ip == null) continue;
                bool hasIp = false;
                foreach (UnicastIPAddressInformation u in ip.UnicastAddresses) if (u.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !u.Address.ToString().StartsWith("169.254.")) hasIp = true;
                if (!hasIp) continue;
                bool own = false;                                  // 7.2.0: this PC's own hotspot (Windows gives it this address) is not a network the PC is on
                foreach (UnicastIPAddressInformation u in ip.UnicastAddresses) if (u.Address.ToString() == "192.168.137.1") own = true;
                if (own) continue;
                string profile; names.TryGetValue(v4.Index, out profile);
                string cat; cats.TryGetValue(v4.Index, out cat);
                string suffix = (ip.DnsSuffix ?? "").Trim().ToLowerInvariant();
                CurrentNet c = new CurrentNet
                {
                    Name = string.IsNullOrWhiteSpace(profile) ? ni.Name : profile, Suffix = suffix.IndexOf('.') >= 0 ? suffix : "", Category = cat ?? "",
                    Kind = ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "wifi" : "cable", InterfaceId = ni.Id
                };
                c.Mac = GatewayMac(ni);
                if (NetGuard.BuiltInHit(c.Name, suffix, ni.Description, ni.Name)) c.By = "built-in";                       // the installer's words or any .edu name: cannot be removed here
                else if (OwnerWordHit(c.Name, suffix, ni.Description, ni.Name) || MatchesNet(c.Name, c.Mac, c.Suffix)) c.By = "owner";
                else if (NetGuard.IsBlocked(ni, c.Name, extra)) c.By = "learned";
                c.Blocked = c.By.Length > 0;
                result.Add(c);
            }
            return result;
        }
    }
}
