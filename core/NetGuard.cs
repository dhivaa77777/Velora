// Velora - NetGuard.cs: networks Velora must never touch (4.5.1).
// Networks you name (a college or office network, under any name it shows up as) are off limits: Velora never opens its
// phone door there, even if Windows has the network marked Private, and never sends a single packet to it.
// A network is recognised by what it IS, not only by its Wi-Fi name (names change: "campus.edu", "Campus-Guest", ...):
//   * the network's name, the adapter's DNS suffix or description containing a blocked word, or any ".edu" name
//     (blocked words: blocked-words.txt in the program folder, one per line, written at install, admin-only. 5.0.5:
//     the words are no longer in the code, so the published source names nobody's network)
//   * the same default gateway or DNS suffix as a network seen before under a blocked name (remembered in
//     %LOCALAPPDATA%\Velora\blocked-networks.txt, which you may also edit: one word, suffix or gateway per line)
// This file only decides; PhoneServer.cs acts on it. Nothing here connects anywhere.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;

namespace SecureFolder
{
    internal static class NetGuard
    {
        public const string WordsFile = "blocked-words.txt";
        private static readonly object sync = new object();
        private static string[] words;

        /// <summary>Words that mark a blocked network anywhere in its name, DNS suffix or adapter description: the lines of
        /// blocked-words.txt in the program folder (none when there is no such file).</summary>
        internal static string[] BuiltInWords
        {
            get
            {
                lock (sync)
                {
                    if (words != null) return words;
                    List<string> w = new List<string>();
                    try
                    {
                        string f = string.IsNullOrEmpty(Program.AppRoot) ? "" : Path.Combine(Program.AppRoot, WordsFile);
                        if (f.Length > 0 && File.Exists(f)) w = ParseWords(File.ReadAllLines(f, Encoding.UTF8));
                    }
                    catch (Exception ex) { Program.Trace("blocked words unreadable: " + ex.Message); }
                    words = w.ToArray();
                    return words;
                }
            }
        }

        /// <summary>One word per line, lower-cased; blank lines, "#" comments and words shorter than 3 letters are left out
        /// (a one-letter word would block every network).</summary>
        internal static List<string> ParseWords(IEnumerable<string> lines)
        {
            List<string> r = new List<string>();
            foreach (string line in lines ?? new string[0])
            {
                string t = (line ?? "").Trim().ToLowerInvariant();
                if (t.Length >= 3 && !t.StartsWith("#") && !r.Contains(t)) r.Add(t);
            }
            return r;
        }

        /// <summary>Tests only: use these words instead of the file.</summary>
        internal static void UseWords(params string[] w) { lock (sync) words = ParseWords(w).ToArray(); }

        internal static string ListFile
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Velora", "blocked-networks.txt"); }
        }

        /// <summary>Pure rule on names: true for a name holding a blocked word ("Campus-WiFi" with "campus"), "lab.somewhere.edu", false for "Pixel hotspot".</summary>
        internal static bool NameIsBlocked(string name, IEnumerable<string> extra)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            string n = name.Trim().ToLowerInvariant();
            foreach (string w in BuiltInWords) if (n.Contains(w)) return true;
            if (n.EndsWith(".edu") || n.Contains(".edu.") || n.Contains(".edu ") || n == "edu") return true;   // any college / university network
            if (extra != null)
                foreach (string e in extra)
                    if (e.Length > 0 && !LooksLikeAddress(e) && n.Contains(e)) return true;
            return false;
        }

        private static bool LooksLikeAddress(string s) { System.Net.IPAddress a; return System.Net.IPAddress.TryParse(s, out a); }

        /// <summary>6.8.6: true for the rules the owner can NOT take off in Settings: the installer's words and any ".edu" name.</summary>
        internal static bool BuiltInHit(params string[] names)
        {
            foreach (string name in names)
            {
                if (string.IsNullOrWhiteSpace(name)) continue;
                string n = name.Trim().ToLowerInvariant();
                foreach (string w in BuiltInWords) if (n.Contains(w)) return true;
                if (n.EndsWith(".edu") || n.Contains(".edu.") || n.Contains(".edu ") || n == "edu") return true;
            }
            return false;
        }

        /// <summary>What the owner / earlier visits added: lower-cased words, DNS suffixes and gateway addresses (6.8.6: plus the owner's own words from Settings).</summary>
        internal static List<string> Extra()
        {
            List<string> r = new List<string>();
            try { r.AddRange(Rejector.Words()); } catch (Exception ex) { Program.Trace("rejector words: " + ex.Message); }
            try
            {
                lock (sync)
                    if (File.Exists(ListFile))
                        foreach (string line in File.ReadAllLines(ListFile, Encoding.UTF8))
                        {
                            string t = line.Trim().ToLowerInvariant();
                            if (t.Length > 0 && !t.StartsWith("#")) r.Add(t);
                        }
            }
            catch (Exception ex) { Program.Trace("blocked-networks list unreadable: " + ex.Message); }
            return r;
        }

        /// <summary>How many entries Velora learned by itself (the same network seen under another name). Shown as a number only.</summary>
        internal static int LearnedCount() { int n = 0; try { lock (sync) if (File.Exists(ListFile)) foreach (string line in File.ReadAllLines(ListFile, Encoding.UTF8)) { string t = line.Trim(); if (t.Length > 0 && !t.StartsWith("#")) n++; } } catch (Exception ex) { Program.Trace("blocked-networks list unreadable: " + ex.Message); } return n; }

        private static void Remember(IEnumerable<string> fingerprints)
        {
            try
            {
                lock (sync)
                {
                    List<string> have = Extra();
                    List<string> add = fingerprints.Where(f => !string.IsNullOrEmpty(f) && !have.Contains(f)).Distinct().ToList();
                    if (add.Count == 0) return;
                    Directory.CreateDirectory(Path.GetDirectoryName(ListFile));
                    File.AppendAllText(ListFile, string.Join("\r\n", add.ToArray()) + "\r\n", Encoding.UTF8);
                }
            }
            catch (Exception ex) { Program.Trace("blocked-networks list not saved: " + ex.Message); }
        }

        /// <summary>
        /// True when this connection belongs to a blocked network. profileName is Windows' name for the network
        /// (the Wi-Fi name). A blocked network's gateway and DNS suffix are remembered, so the same network is still
        /// blocked when it appears under another name.
        /// </summary>
        internal static bool IsBlocked(NetworkInterface ni, string profileName, List<string> extra)
        {
            IPInterfaceProperties p = null;
            try { p = ni.GetIPProperties(); } catch (System.Exception dx) { Diag.Note("NetGuard", dx); }
            string suffix = p == null ? "" : (p.DnsSuffix ?? "").Trim().ToLowerInvariant();
            List<string> gateways = new List<string>();
            if (p != null)
                foreach (GatewayIPAddressInformation g in p.GatewayAddresses)
                    if (g.Address != null && g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && g.Address.ToString() != "0.0.0.0")
                        gateways.Add(g.Address.ToString());

            bool byName = NameIsBlocked(profileName, extra) || NameIsBlocked(suffix, extra) || NameIsBlocked(ni.Description, extra) || NameIsBlocked(ni.Name, extra);
            bool byPrint = (suffix.Length > 0 && extra.Contains(suffix)) || gateways.Any(g => extra.Contains(g));
            // 6.8.6: a network the owner blocked in Settings (by what it IS: its name, its router's hardware address, its DNS suffix)
            bool byOwner = Rejector.HasNetEntries() && Rejector.MatchesNet(profileName, Rejector.GatewayMac(ni), suffix);
            // what the installer's list or the old learned list caught is still learned from; what only the owner's own Settings words caught is
            // NOT written into the learned list (so Unblock in Settings really unblocks, and a gateway address like 192.168.1.1 is never learned from a word)
            List<string> legacy = extra.Where(e => !Rejector.Words().Contains(e)).ToList();
            bool learnable = NameIsBlocked(profileName, legacy) || NameIsBlocked(suffix, legacy) || NameIsBlocked(ni.Description, legacy) || NameIsBlocked(ni.Name, legacy);
            if (byName && learnable)                                              // learn: the same network under another name is still this network
            {
                List<string> learn = new List<string>();
                if (suffix.Length > 0) learn.Add(suffix);
                learn.AddRange(gateways);
                Remember(learn);
            }
            return byName || byPrint || byOwner;
        }
    }
}
