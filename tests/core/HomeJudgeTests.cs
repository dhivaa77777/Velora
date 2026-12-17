// Velora 6.8.10 - tests/core/HomeJudgeTests.cs: the home-network judge (step E of docs/HOME-WIFI-PLAN.md, sections 4 and 6c).
// No real network is used: the facts are made-up (or text samples of "netsh wlan show interfaces"), the list lives in a throwaway file under
// %TEMP%\velora-tests, and the clock is the test's own. Made-up names only; loopback/door tests use no real network either.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SecureFolder;

namespace VeloraTests
{
    public static class HomeJudgeTests
    {
        private static string Repo { get { return Path.GetFullPath(Path.Combine(Runner.SourceDir, "..", "..")); } }
        private static List<HomeFacts> cur;
        private static DateTime[] clock;
        private static List<string> logged;

        private static string Fresh()
        {
            string dir = Runner.NewFolder("homejudge");
            string f = Path.Combine(dir, "home-networks.txt");
            Rejector.UseFile(Path.Combine(dir, "rejector.txt"));
            NetGuard.UseWords();
            HomeJudge.UseFile(f);
            cur = new List<HomeFacts>();
            clock = new[] { new DateTime(2027, 1, 10, 9, 0, 0, DateTimeKind.Utc) };
            logged = new List<string>();
            HomeJudge.UseFacts(() => cur);
            HomeJudge.UseClock(() => clock[0]);
            HomeJudge.Log = (t, x) => logged.Add(t + " | " + x);
            HomeJudge.OnRouterDifferent = null;
            return f;
        }

        private static void Done()
        {
            HomeJudge.UseFacts(null); HomeJudge.UseClock(null); HomeJudge.Log = null; HomeJudge.OnRouterDifferent = null; HomeJudge.UseFile(null);
            Rejector.UseFile(null); Rejector.IsMarked = null; NetGuard.UseWords();
        }

        /// <summary>A good home Wi-Fi: WPA2-Personal, Private, a /24, the router 'aabbccddee01'.</summary>
        private static HomeFacts Good(string name)
        {
            return new HomeFacts { Name = name, Kind = "wifi", Auth = "wpa2-personal", Category = "private", Mac = "aabbccddee01", Address = "192.168.1.20", Prefix = 24, InterfaceId = "if-" + name };
        }

        private static HomeNet Only(string name) { return HomeJudge.Find(name); }
        private static HomeVerdict V(HomeFacts f) { return HomeJudge.Judge(f, HomeJudge.Entries(), clock[0]); }

        private const string TwoAdapters =
            "There are 3 interfaces on the system: \r\n\r\n" +
            "    Name                   : Wi-Fi\r\n    Description            : Intel(R) Wi-Fi 6 AX201 160MHz\r\n    GUID                   : 9c157371-1798-4107-8632-ede546f72ceb\r\n" +
            "    Physical address       : aa:bb:cc:dd:ee:ff\r\n    State                  : connected\r\n    SSID                   : HomeNet\r\n    BSSID                  : 11:22:33:44:55:66\r\n" +
            "    Network type           : Infrastructure\r\n    Radio type             : 802.11ax\r\n    Authentication         : WPA3-Personal\r\n    Cipher                 : CCMP\r\n" +
            "    Channel                : 36\r\n    Receive rate (Mbps)    : 866\r\n    Signal                 : 91%\r\n\r\n" +
            "    Name                   : Wi-Fi 2\r\n    Description            : USB Wi-Fi\r\n    GUID                   : 11111111-2222-3333-4444-555555555555\r\n" +
            "    State                  : connected\r\n    SSID                   : Campus\r\n    BSSID                  : 66:55:44:33:22:11\r\n    Authentication         : WPA2-Enterprise\r\n    Cipher                 : CCMP\r\n    Channel                : 6\r\n\r\n" +
            "    Name                   : Wi-Fi 3\r\n    Description            : Old card\r\n    GUID                   : aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee\r\n    State                  : disconnected\r\n";

        // ------------------------------------------------------------------------------------------------ reading

        public static void Test_NetshSamples_AreReadInVelorasWords()
        {
            List<WifiAdapter> all = BeamWifi.ParseAll(TwoAdapters);
            Runner.True(all.Count == 3, "three blocks: " + all.Count);
            Runner.True(all[0].Ssid == "HomeNet" && all[0].Auth == "WPA3-Personal" && all[1].Ssid == "Campus" && all[1].Auth == "WPA2-Enterprise", "the SSID and the authentication of each adapter");
            Runner.True(HomeJudge.AuthKind(all[0].Auth) == "wpa3-personal" && HomeJudge.AuthKind(all[1].Auth) == "enterprise", "WPA3-Personal and WPA2-Enterprise");
            Runner.True(all[2].Auth == "" && !all[2].Connected, "a disconnected adapter has nothing to judge");
            Runner.True(BeamWifi.Parse(TwoAdapters).Contains("\"band\""), "the old reader (Beam) still gives the same JSON");
            string[,] words = {
                { "WPA2-Personal", "wpa2-personal" }, { "WPA3-Personal", "wpa3-personal" }, { "WPA3-SAE", "wpa3-personal" }, { "WPA2-Personal/WPA3-Personal", "wpa2-wpa3" }, { "WPA2-Personal and WPA3-Personal", "wpa2-wpa3" },
                { "WPA-Personal", "wpa-personal" }, { "WPA-Enterprise", "enterprise" }, { "WPA3-Enterprise 192 Bits", "enterprise" }, { "802.1X", "enterprise" }, { "WPA2-Enterprise", "enterprise" },
                { "Open", "open" }, { "Enhanced Open", "open" }, { "OWE", "open" }, { "Shared", "wep" }, { "WEP", "wep" }, { "", "unknown" }, { "Authentifizierung ohne Namen", "unknown" } };
            for (int i = 0; i < words.GetLength(0); i++) Runner.True(HomeJudge.AuthKind(words[i, 0]) == words[i, 1], "'" + words[i, 0] + "' is " + words[i, 1] + " (was " + HomeJudge.AuthKind(words[i, 0]) + ")");
            string[,] win = { { "Open80211", "open" }, { "SharedKey80211", "wep" }, { "WpaPsk", "wpa-personal" }, { "RsnaPsk", "wpa2-personal" }, { "Rsna", "enterprise" }, { "Wpa3Sae", "wpa3-personal" }, { "Wpa3Enterprise", "enterprise" }, { "Owe", "open" }, { "Ihv", "unknown" }, { "", "unknown" } };
            for (int i = 0; i < win.GetLength(0); i++) Runner.True(HomeJudge.AuthKindWin(win[i, 0]) == win[i, 1], "Windows' own '" + win[i, 0] + "' is " + win[i, 1]);
        }

        public static void Test_SubnetAndSizes_AreReadFromTheMask()
        {
            Runner.True(HomeJudge.SubnetOf("192.168.1.20", 24) == "192.168.1.0/24" && HomeJudge.SubnetOf("192.168.3.77", 23) == "192.168.2.0/23" && HomeJudge.SubnetOf("10.1.200.9", 22) == "10.1.200.0/22", "network addresses");
            Runner.True(HomeJudge.SubnetOf("192.168.1.20", 0) == "" && HomeJudge.SubnetOf("nonsense", 24) == "", "unreadable = empty");
            Runner.True(HomeJudge.PrefixOf(System.Net.IPAddress.Parse("255.255.255.0")) == 24 && HomeJudge.PrefixOf(System.Net.IPAddress.Parse("255.255.252.0")) == 22 && HomeJudge.PrefixOf(System.Net.IPAddress.Parse("255.255.0.0")) == 16, "masks to sizes");
            Runner.True(HomeJudge.PrefixOf(System.Net.IPAddress.Parse("255.0.255.0")) == 0, "a mask with holes is not a network mask");
            Runner.True(HomeJudge.IsPrivateV4("192.168.0.4") && HomeJudge.IsPrivateV4("10.0.0.2") && HomeJudge.IsPrivateV4("172.16.5.5") && HomeJudge.IsPrivateV4("172.31.1.1"), "private ranges");
            Runner.True(!HomeJudge.IsPrivateV4("172.32.0.1") && !HomeJudge.IsPrivateV4("8.8.8.8") && !HomeJudge.IsPrivateV4("100.64.0.5") && !HomeJudge.IsPrivateV4("169.254.1.1") && !HomeJudge.IsPrivateV4(""), "public, carrier-grade and link-local are not private");
            Runner.True(HomeJudge.RouterEnd("AA:BB:CC:DD:3F:A2") == "3F:A2" && HomeJudge.RouterEnd("") == "", "only the ending of the router's address is shown");
        }

        public static void Test_ReadingThisPc_DoesNotThrow_AndWritesNothing()
        {
            string f = Fresh();
            try
            {
                HomeJudge.UseFacts(null);                                                  // the REAL reading of this PC's networks (read only)
                List<HomeFacts> real = HomeJudge.ReadFacts();
                foreach (HomeFacts x in real)
                    Runner.True(x.Name != null && x.Kind != null && x.Auth != null && x.Category != null && x.Mac != null && x.Address != null && x.Prefix >= 0 && x.Prefix <= 32, "every fact is filled in (never null)");
                List<HomeNet> nets = HomeJudge.Nets();
                Runner.True(nets != null, "the judge ran on the real facts");
                Runner.True(!File.Exists(f), "looking writes nothing");
            }
            finally { Done(); }
        }

        // ------------------------------------------------------------------------------------------------ refusals

        public static void Test_Refusals_NoQuestionIsOffered()
        {
            Fresh();
            try
            {
                HomeVerdict ok = V(Good("Casa"));
                Runner.True(ok.State == "new" && ok.CanMark && ok.Notice.Length == 0, "a normal WPA2 /24 Private network may be marked: " + ok.State);
                HomeFacts f;
                f = Good("Work"); f.Auth = "enterprise"; Runner.True(V(f).State == "refused" && V(f).Reason == "enterprise" && !V(f).CanMark, "802.1X / Enterprise");
                f = Good("Cafe"); f.Auth = "open"; Runner.True(V(f).Reason == "open" && !V(f).CanMark, "an open Wi-Fi");
                f = Good("Old"); f.Auth = "wep"; Runner.True(V(f).Reason == "wep" && !V(f).CanMark, "WEP");
                f = Good("Corp"); f.Category = "domain"; Runner.True(V(f).Reason == "domain" && !V(f).CanMark, "a domain (work) network");
                f = Good("Hotel"); f.SignIn = true; Runner.True(V(f).Reason == "portal" && !V(f).CanMark, "Windows says it needs a sign-in page");
                f = Good("Big"); f.Prefix = 21; f.Address = "10.4.8.9"; Runner.True(V(f).Reason == "big" && !V(f).CanMark, "bigger than /22 (a /21)");
                f = Good("Huge"); f.Prefix = 16; f.Address = "10.4.8.9"; Runner.True(V(f).Reason == "big", "a /16");
                f = Good("Pub"); f.Address = "8.8.4.4"; Runner.True(V(f).Reason == "address" && !V(f).CanMark, "a public address");
                f = Good("Cgn"); f.Address = "100.64.3.4"; Runner.True(V(f).Reason == "address", "a carrier-grade address");
                f = Good("Tiny"); f.Prefix = 31; Runner.True(V(f).State == "refused", "a /31");
                f = Good("Pubcat"); f.Category = "public";
                Runner.True(V(f).State == "public" && V(f).OfferPrivate && !V(f).CanMark, "Windows says Public: the existing 'Make it Private' is offered, no question");
                f = Good("PubWork"); f.Category = "public"; f.Auth = "enterprise"; Runner.True(V(f).State == "refused", "Public AND Enterprise: refused, not offered Private");
                f = Good("A"); f.Auth = "unknown"; Runner.True(V(f).State == "unsure" && !V(f).CanMark, "protection not readable: not called home");
                f = Good("B"); f.Category = ""; Runner.True(V(f).State == "unsure", "category not readable");
                f = Good("C"); f.Prefix = 0; Runner.True(V(f).State == "unsure", "size not readable");
                f = Good("D"); f.Mac = ""; Runner.True(V(f).State == "wait" && !V(f).CanMark, "the router's hardware address not seen yet: wait");
                // allowed with a plain notice
                f = Good("Mesh"); f.Prefix = 23; f.Address = "192.168.3.40"; Runner.True(V(f).CanMark && V(f).Notice.Contains("/23") && V(f).Notice.Contains("510"), "a /23 is allowed, with a notice: " + V(f).Notice);
                f = Good("Isp"); f.Prefix = 22; f.Address = "10.0.5.40"; Runner.True(V(f).CanMark && V(f).Notice.Contains("/22") && V(f).Notice.Contains("1022"), "a /22 is allowed, with a notice: " + V(f).Notice);
                f = Good("Old2"); f.Auth = "wpa-personal"; Runner.True(V(f).CanMark && V(f).Notice.Contains("WPA"), "old WPA is allowed, with a notice");
                f = Good("Wire"); f.Kind = "cable"; f.Auth = ""; f.Name = "Network"; Runner.True(V(f).CanMark, "a laptop on a CABLE can be home too (no Wi-Fi protection to read)");
                f = Good("Mixed"); f.Auth = "wpa2-wpa3"; Runner.True(V(f).CanMark && V(f).Notice.Length == 0, "WPA2/WPA3 mixed");
                f = Good("Three"); f.Auth = "wpa3-personal"; f.Address = "172.20.1.9"; Runner.True(V(f).CanMark, "WPA3 on a 172.16-31 range");
                // the page-level numbers: nothing was marked by looking
                Runner.True(HomeJudge.Entries().Count == 0, "judging marks nothing");
            }
            finally { Done(); }
        }

        public static void Test_Rejector_AlwaysBeatsMarking_InstallerWordsOwnerListAndEdu()
        {
            Fresh();
            try
            {
                cur.Add(Good("Casa Verde"));
                Runner.True(HomeJudge.MarkNow("Casa Verde", null) == null && V(cur[0]).State == "home", "marked, and it is home");
                // the owner blocks its name: the mark does not help
                Rejector.AddWord("casa");
                HomeVerdict v = V(cur[0]);
                Runner.True(v.State == "refused" && v.Reason == "rejector" && v.Text.Contains("You blocked") && !v.CanMark, "the owner's word beats the mark: " + v.Text);
                Runner.True(!HomeJudge.AllowsInOnlyMode("if-Casa Verde"), "and it does not count in 'only my marked networks'");
                Runner.True(HomeJudge.MarkNow("Casa Verde", null) != null, "marking it again says no");
                foreach (RejectorEntry e in Rejector.Entries()) Rejector.Remove(e.Id);
                Runner.True(V(cur[0]).State == "home", "Unblock: the mark works again (it was only paused)");
                // the owner blocks the network by what it IS (the router)
                Rejector.AddNet("Other Name", "aa:bb:cc:dd:ee:01", "");
                Runner.True(V(cur[0]).Reason == "rejector", "the same router on the owner's list is refused");
                foreach (RejectorEntry e in Rejector.Entries()) Rejector.Remove(e.Id);
                // the installer's words (admin only) and any .edu name
                NetGuard.UseWords("verde");
                v = V(cur[0]);
                Runner.True(v.Reason == "rejector" && v.Text.Contains("installer"), "the installer's word beats it: " + v.Text);
                NetGuard.UseWords();
                HomeFacts f = Good("Dorm"); f.Suffix = "wifi.somewhere.edu";
                Runner.True(V(f).Reason == "edu" && V(f).Text.Contains("college") && !V(f).CanMark, "any .edu name");
                f = Good("lab.example.edu"); Runner.True(V(f).Reason == "edu", ".edu in the name");
                // a rejector answer carried by the facts (Rejector.Current says 'learned')
                f = Good("Learned"); f.By = "learned"; Runner.True(V(f).Reason == "rejector" && V(f).Text.Contains("same network"), "learned from a blocked network");
                f = Good("Builtin"); f.By = "built-in"; Runner.True(V(f).Reason == "rejector", "built-in");
            }
            finally { Done(); }
        }

        // ------------------------------------------------------------------------------------------------ fingerprint

        public static void Test_Fingerprint_TwoOfThree_DecidesIfItIsTheSameNetwork()
        {
            Fresh();
            try
            {
                cur.Add(Good("Casa")); HomeJudge.MarkNow("Casa", null);
                string id = HomeJudge.Entries()[0].Id;
                HomeFacts x;
                Runner.True(V(Good("Casa")).State == "home", "3 of 3");
                // mesh node swapped: the phone/laptop sees another access point, but the ROUTER's address, range and name are the same
                x = Good("Casa"); Runner.True(V(x).State == "home" && V(x).Match.Id == id, "a mesh node swap (same router, name and range) changes nothing");
                // firmware update renamed the Wi-Fi: router + range
                x = Good("Casa-5G"); Runner.True(V(x).State == "home", "a new name, same router and range: still home (2 of 3 with the router)");
                // the router's range was changed (DHCP range, new /23): router + name
                x = Good("Casa"); x.Prefix = 23; x.Address = "192.168.1.20"; Runner.True(V(x).State == "home", "same router and name, new range: still home");
                // new router, same name, same range: asked once
                x = Good("Casa"); x.Mac = "112233445566";
                HomeVerdict v = V(x);
                Runner.True(v.State == "router" && v.CanMark && !v.OfferPrivate && v.Text == "Looks like your home network but the router is different. Still home?", "new router + same name + same range is NOT home: it is asked once: " + v.State + " / " + v.Text);
                // a fake: same name, other router, other range
                x = Good("Casa"); x.Mac = "665544332211"; x.Address = "10.9.0.7"; Runner.True(V(x).State == "new" && V(x).Match == null, "a fake with the same name but another router and range is a NEW network (1 of 3)");
                // same range only / same router only
                x = Good("Elsewhere"); x.Mac = "0a0b0c0d0e0f"; Runner.True(V(x).State == "new" && V(x).Match == null, "same range only (1 of 3)");
                x = Good("Elsewhere"); x.Address = "10.10.10.10"; Runner.True(V(x).State == "new" && V(x).Match == null, "same router only (1 of 3): not the same network");
                // a plain Windows name is no proof of anything
                // a plain Windows name (a cable network called "Network") is no proof of anything: the same range alone is 1 of 3
                HomeFacts wire = Good("Network"); wire.Kind = "cable"; wire.Auth = ""; wire.Mac = "3c3c3c3c3c3c"; wire.Address = "10.20.0.5";
                cur.Clear(); cur.Add(wire); Runner.True(HomeJudge.MarkNow("Network", null) == null, "a cable network is marked");
                x = Good("Network"); x.Kind = "cable"; x.Auth = ""; x.Mac = "4d4d4d4d4d4d"; x.Address = "10.20.0.9"; Runner.True(V(x).State == "new" && V(x).Match == null, "another router with the plain name \"Network\" on the same range is a different network");
                // a new router with a new name and range = a new network, can be marked on its own
                x = Good("Nuevo"); x.Mac = "010101010101"; x.Address = "192.168.50.7";
                cur.Clear(); cur.Add(x);
                Runner.True(HomeJudge.MarkNow("Nuevo", null) == null && HomeJudge.Entries().Count == 3, "a different name AND range AND router is another network: three marked");
            }
            finally { Done(); }
        }

        public static void Test_NewRouterSameNameAndRange_OneQuestion_ThenTheRecordIsUpdated()
        {
            Fresh();
            try
            {
                cur.Add(Good("Casa")); HomeJudge.MarkNow("Casa", null);
                string id = HomeJudge.Entries()[0].Id;
                cur[0].Mac = "112233445566";                                                  // the router was replaced
                HomeNet n = Only("Casa");
                Runner.True(n.Verdict.State == "router" && n.Verdict.Match.Id == id, "the question is about the marked network");
                string[] ask = HomeJudge.AskText(n);
                Runner.True(ask[2].Contains("router is different") && ask[2].Contains("55:66") && !ask[2].Contains("11:22:33:44:55:66") && ask[3].Contains("still home") && ask[4] == "No", "the window says so, shows only the ending of the router's address: " + ask[2]);
                string print = HomeJudge.Print(n.Facts);
                Runner.True(HomeJudge.MarkNow("Casa", print) == null, "Yes");
                List<HomeEntry> es = HomeJudge.Entries();
                Runner.True(es.Count == 1 && es[0].Id == id && es[0].Mac == "112233445566", "the SAME record now holds the new router (no second entry)");
                Runner.True(V(cur[0]).State == "home", "and it is home again");
                Runner.True(logged.Count == 2 && logged[1].StartsWith("Home network: updated"), "one plain log line for the update: " + string.Join(" // ", logged.ToArray()));
                // the old router is no longer the home router
                cur[0].Mac = "aabbccddee01"; Runner.True(V(cur[0]).State == "router", "the OLD router now looks different");
            }
            finally { Done(); }
        }

        public static void Test_Marking_ChecksAgainAfterTheYes_AndRefusesWhatIsNotAllowed()
        {
            Fresh();
            try
            {
                Runner.True(HomeJudge.MarkNow("Nowhere", null).Contains("not connected"), "a network that is not here");
                cur.Add(Good("Casa"));
                string print = HomeJudge.Print(cur[0]);
                cur[0].Mac = "ffeeddccbb99";                                                  // the network changed while the window was open
                Runner.True(HomeJudge.MarkNow("Casa", print).Contains("changed while you were answering") && HomeJudge.Entries().Count == 0, "the fingerprint shown is the fingerprint marked");
                cur[0].Mac = "aabbccddee01"; cur[0].Auth = "open";
                Runner.True(HomeJudge.MarkNow("Casa", null).Contains("no password") && HomeJudge.Entries().Count == 0, "a refusal is refused again at the Yes");
                cur[0].Auth = "wpa2-personal";
                Runner.True(HomeJudge.MarkNow("Casa", HomeJudge.Print(cur[0])) == null && HomeJudge.Entries().Count == 1, "ok");
                Runner.True(HomeJudge.MarkNow("Casa", null).Contains("already"), "marking twice is a no-op");
                HomeFacts odd = Good("Bad|Name"); odd.Mac = "010203040506"; odd.Address = "192.168.9.9"; cur.Add(odd);
                Runner.True(HomeJudge.MarkNow("Bad|Name", null).Contains("characters") && HomeJudge.Entries().Count == 1, "a name Velora cannot store");
                cur.Clear();
                for (int i = 0; i < 20; i++) { HomeFacts g = Good("Net" + i); g.Mac = "0000000000" + (10 + i); g.Address = "192.168." + (10 + i) + ".5"; cur.Clear(); cur.Add(g); string r = HomeJudge.MarkNow(g.Name, null); if (i < 19) Runner.True(r == null, "marked " + i + ": " + r); else Runner.True(r != null && r.Contains("20"), "the 21st is refused: " + r); }
                Runner.True(HomeJudge.Entries().Count == 20, "twenty at most");
            }
            finally { Done(); }
        }

        // ------------------------------------------------------------------------------------------------ a year

        public static void Test_YearOfTrust_RenewedBySeeingItAgain_AskedAgainAfterwards()
        {
            Fresh();
            try
            {
                cur.Add(Good("Casa")); HomeJudge.MarkNow("Casa", null);
                string id = HomeJudge.Entries()[0].Id;
                DateTime t0 = clock[0];
                clock[0] = t0.AddDays(300); Runner.True(V(cur[0]).State == "home", "300 days away: still trusted (a student away for weeks is not asked again)");
                clock[0] = t0.AddDays(364); Runner.True(V(cur[0]).State == "home", "364 days: still trusted");
                clock[0] = t0.AddDays(366); HomeVerdict v = V(cur[0]);
                Runner.True(v.State == "new" && v.Stale && v.CanMark && v.Match != null && v.Match.Id == id && v.Text.Contains("over a year"), "a year and a day unseen: asked again, said in plain words: " + v.Text);
                // seeing it again renews the year
                clock[0] = t0.AddDays(300); HomeJudge.ObserveNow();
                Runner.True(HomeJudge.Entries()[0].Seen > HomeJudge.Entries()[0].Added, "seeing it renews the year");
                clock[0] = t0.AddDays(300 + 364); Runner.True(V(cur[0]).State == "home", "364 days after the last time it was seen");
                clock[0] = t0.AddDays(300 + 366); Runner.True(V(cur[0]).State == "new" && V(cur[0]).Stale, "366 days after");
                // a router that looks different AND ran out is only a new network to mark
                cur[0].Mac = "112233445566"; Runner.True(V(cur[0]).State == "new", "an expired record with a different router is just a new network");
                cur[0].Mac = "aabbccddee01";
                // marking an expired one renews the SAME record
                Runner.True(HomeJudge.MarkNow("Casa", null) == null && HomeJudge.Entries().Count == 1 && HomeJudge.Entries()[0].Id == id, "marking again updates the same record");
                Runner.True(V(cur[0]).State == "home", "home again");
                // a daily sighting does not rewrite the file every time
                string file = HomeJudge.FilePath; DateTime w = File.GetLastWriteTimeUtc(file);
                clock[0] = clock[0].AddHours(1); HomeJudge.ObserveNow();
                Runner.True(File.GetLastWriteTimeUtc(file) == w, "one sighting an hour later is not written again");
            }
            finally { Done(); }
        }

        public static void Test_Observe_FollowsTheRouter_WhenNameOrRangeChanged()
        {
            Fresh();
            try
            {
                cur.Add(Good("Casa")); HomeJudge.MarkNow("Casa", null);
                cur[0].Name = "Casa-5G"; HomeJudge.ObserveNow();
                Runner.True(HomeJudge.Entries()[0].Name == "Casa-5G", "the record follows the new name (the router is the same)");
                cur[0].Prefix = 23; HomeJudge.ObserveNow();
                Runner.True(HomeJudge.Entries()[0].Subnet == "192.168.0.0/23", "and the new range: " + HomeJudge.Entries()[0].Subnet);
                Runner.True(logged.Exists(l => l.StartsWith("Home network: details followed")), "one plain line says so");
                Runner.True(V(cur[0]).State == "home", "still home");
                // a router that looks different is NOT followed
                cur[0].Mac = "112233445566"; cur[0].Name = "Casa-5G"; HomeJudge.ObserveNow();
                Runner.True(HomeJudge.Entries()[0].Mac == "aabbccddee01", "a different router is never followed silently");
            }
            finally { Done(); }
        }

        public static void Test_RouterDifferent_NoticeOncePerAppearance_AndCanBeSwitchedOff()
        {
            Fresh();
            try
            {
                int shown = 0; HomeJudge.OnRouterDifferent = () => shown++;
                cur.Add(Good("Casa")); HomeJudge.MarkNow("Casa", null);
                HomeJudge.ObserveNow(); Runner.True(shown == 0, "nothing to say while it is the same router");
                cur[0].Mac = "112233445566";
                HomeJudge.ObserveNow(); HomeJudge.ObserveNow(); HomeJudge.ObserveNow();
                Runner.True(shown == 1, "one notice, not one every look: " + shown);
                cur.Clear(); HomeJudge.ObserveNow();
                cur.Add(Good("Casa")); cur[0].Mac = "112233445566"; HomeJudge.ObserveNow();
                Runner.True(shown == 2, "after it was gone and came back it is told again: " + shown);
                Runner.True(HomeJudge.Entries()[0].Mac == "aabbccddee01", "the notice changed nothing");
                HomeJudge.NoticeOn = false; cur.Clear(); HomeJudge.ObserveNow(); cur.Add(Good("Casa")); cur[0].Mac = "112233445566"; HomeJudge.ObserveNow();
                Runner.True(shown == 2, "switched off: no notice");
                string f = HomeJudge.FilePath;
                HomeJudge.UseFile(f);                                                           // restart
                Runner.True(!HomeJudge.NoticeOn, "the switch is kept");
                HomeJudge.NoticeOn = true;
                Runner.True(HomeJudge.NoticeOn && HomeJudge.Entries().Count == 1, "and on again");
            }
            finally { Done(); }
        }

        // ------------------------------------------------------------------------------------------------ strict mode, forget, storage

        public static void Test_OnlyMyMarkedNetworks_CountsAMarkedHomeNetwork_ButNotALookAlike()
        {
            Fresh();
            try
            {
                Rejector.Only = true;
                cur.Add(Good("Casa"));
                Runner.True(!HomeJudge.AllowsInOnlyMode("if-Casa"), "nothing is marked yet: the strict mode allows nothing");
                HomeJudge.MarkNow("Casa", null);
                Runner.True(HomeJudge.AllowsInOnlyMode("if-Casa") && HomeJudge.AllowsInOnlyMode("{IF-CASA}"), "a marked home network counts (the interface id is compared without braces or case)");
                Runner.True(!Rejector.OnlyAllows("Casa"), "the name alone still proves nothing to the old check (a fake with the name is not enough)");
                cur[0].Mac = "112233445566"; clock[0] = clock[0].AddSeconds(20);                 // (a look is kept 15 seconds)
                Runner.True(!HomeJudge.AllowsInOnlyMode("if-Casa"), "the same name with another router does NOT count");
                HomeFacts other = Good("Other"); other.Mac = "0f0f0f0f0f0f"; other.Address = "10.4.4.4";
                cur.Clear(); cur.Add(other); clock[0] = clock[0].AddSeconds(20); Runner.True(!HomeJudge.AllowsInOnlyMode("if-Other"), "another network does not count");
                Runner.True(!HomeJudge.AllowsInOnlyMode("if-nothing"), "an unknown interface does not count");
                string ps = File.ReadAllText(Path.Combine(Repo, "core", "PhoneServer.cs"));
                Runner.True(ps.Contains("!Rejector.OnlyAllows(profile) && !HomeJudge.AllowsInOnlyMode(ni.Id)"), "the phone door asks the judge before it skips a network in the strict mode");
                Rejector.Only = false;
            }
            finally { Done(); }
        }

        public static void Test_Forget_RemovesIt_AndTheListSurvivesARestart()
        {
            string file = Fresh();
            try
            {
                cur.Add(Good("Casa")); HomeJudge.MarkNow("Casa", null);
                HomeFacts b = Good("Beach"); b.Mac = "0a0b0c0d0e0f"; b.Address = "10.2.2.2"; cur.Add(b); HomeJudge.MarkNow("Beach", null);
                Runner.True(File.Exists(file) && !File.Exists(file + ".tmp"), "the file is written whole");
                HomeJudge.UseFile(file);                                                        // "restart"
                List<HomeEntry> es = HomeJudge.Entries();
                Runner.True(es.Count == 2 && es.Exists(e => e.Name == "Casa" && e.Mac == "aabbccddee01" && e.Subnet == "192.168.1.0/24" && e.Auth == "wpa2-personal"), "both survive a restart, with the fingerprint");
                Runner.True(V(cur[0]).State == "home" && V(cur[1]).State == "home", "and are trusted again");
                Runner.True(HomeJudge.Forget(es[0].Id) && HomeJudge.Entries().Count == 1 && !HomeJudge.Forget(es[0].Id) && !HomeJudge.Forget(""), "Forget removes one, once");
                Runner.True(V(cur[0]).State != "home", "a forgotten network is not trusted any more");
                Runner.True(logged.Exists(l => l.StartsWith("Home network: forgotten")), "one plain line");
                File.WriteAllText(file, "garbage\r\nhome|x\r\nhome|id1|Name|zz|192.168.1.0/24|wpa2-personal|1|2\r\nhome|id2|Good Name|aa:bb:cc:dd:ee:02|192.168.7.0/24|wpa2-personal|5|6\r\n");
                HomeJudge.UseFile(file);
                Runner.True(HomeJudge.Entries().Count == 1 && HomeJudge.Entries()[0].Name == "Good Name" && HomeJudge.Entries()[0].Mac == "aabbccddee02", "a damaged file never stops Velora: bad lines are skipped");
                File.Delete(file); HomeJudge.UseFile(file);
                Runner.True(HomeJudge.Entries().Count == 0, "no file = an empty list");
            }
            finally { Done(); }
        }

        public static void Test_TheList_IsKeptOnThisPcOnly_AndNothingIsSentAnywhere()
        {
            string src = File.ReadAllText(Path.Combine(Repo, "core", "HomeJudge.cs"));
            foreach (string bad in new[] { "WebClient", "HttpClient", "WebRequest", "Dns.", "Ping", "new Socket", "http://", "https://", "TcpClient", "TcpListener", "UdpClient", "SendTo(", "Connect(" })
                Runner.True(!src.Contains(bad), "HomeJudge.cs does not use " + bad);
            Runner.True(src.Contains("SpecialFolder.LocalApplicationData") && !src.Contains("AppRoot") && !src.Contains("ProgramFiles"), "the list is in the user's local data, never in the program folder");
            HomeJudge.UseFile(null);
            Runner.True(HomeJudge.FilePath.EndsWith(Path.Combine("Velora", "home-networks.txt")), "the default place: " + HomeJudge.FilePath);
            Runner.True(string.IsNullOrEmpty(Program.AppRoot) || !HomeJudge.FilePath.StartsWith(Program.AppRoot), "not in the program folder");
            foreach (string name in new[] { "Beam.Wifi.cs", "Agent.Home.cs", "Server.Home.cs" })
            {
                string s = File.ReadAllText(Path.Combine(Repo, "core", name));
                foreach (string bad in new[] { "WebClient", "HttpClient", "new Socket", "TcpClient", "UdpClient" }) Runner.True(!s.Contains(bad), name + " does not use " + bad);
            }
        }

        public static void Test_ActivityLog_NeverHoldsANetworkNameOrAHardwareAddress()
        {
            Fresh();
            try
            {
                HomeFacts f = Good("SecretHomeName77"); f.Suffix = "secret.suffix.example"; f.Mac = "aabbccddee01"; f.Address = "192.168.77.20";
                cur.Add(f);
                int told = 0; HomeJudge.OnRouterDifferent = () => told++;
                HomeJudge.MarkNow("SecretHomeName77", null);
                f.Name = "SecretHomeName77-5G"; HomeJudge.ObserveNow();                          // followed the name
                f.Mac = "112233445566"; f.Name = "SecretHomeName77-5G"; HomeJudge.ObserveNow();   // router looks different
                Runner.True(HomeJudge.MarkNow("SecretHomeName77-5G", null) == null, "updated");
                HomeJudge.Forget(HomeJudge.Entries()[0].Id);
                Runner.True(logged.Count >= 4, "several lines were written: " + logged.Count);
                string all = string.Join("\n", logged.ToArray()).ToLowerInvariant();
                foreach (string secret in new[] { "secrethomename", "secret.suffix", "aabbccddee01", "aa:bb:cc", "112233445566", "11:22:33", "192.168.77", "ee:01", "55:66", "wpa2" })
                    Runner.True(!all.Contains(secret), "the activity lines hold no '" + secret + "': " + all);
                foreach (string line in logged) Runner.True(line.StartsWith("Home network:"), "one family of plain lines: " + line);
                string agent = File.ReadAllText(Path.Combine(Repo, "core", "Agent.Home.cs"));
                Runner.True(!agent.Contains("LogEvent(null, \"") || agent.IndexOf("LogEvent(null, title, text)") > 0, "the agent only forwards the judge's lines");
                Runner.True(agent.Contains("Notify(\"Looks like your home network but the router is different. Click here"), "the one notice carries no name");
            }
            finally { Done(); }
        }

        // ------------------------------------------------------------------------------------------------ nothing is opened; routes

        public static void Test_TheJudgeOnlyJudges_NoDoorIsOpened_ByMarkingOrLooking()
        {
            Fresh();
            PhoneAccess access = new PhoneAccess(Runner.NewFolder("homejudge-door")); access.Enabled = true;
            PhoneServer door = new PhoneServer(access, () => null);
            try
            {
                door.WantOverride = () => { Rejector.BeginRound(); return new List<string>(); };           // this PC is on no network the old door may use
                cur.Add(Good("Casa"));
                HomeJudge.MarkNow("Casa", null); HomeJudge.ObserveNow(); HomeJudge.Nets();
                door.Refresh();
                Runner.True(access.Addresses().Count == 0, "marking a home network opens no door (the home door is step F; it stays closed)");
                string conductor = File.ReadAllText(Path.Combine(Repo, "core", "Conductor.cs")) + File.ReadAllText(Path.Combine(Repo, "core", "Link.cs"));
                Runner.True(!conductor.Contains("HomeJudge"), "the Conductor and the Link contract do not use the judge yet (step F joins them)");
                string src = File.ReadAllText(Path.Combine(Repo, "core", "HomeJudge.cs"));
                Runner.True(!src.Contains("Listener") && !src.Contains("Wake(") && !src.Contains("MakePrivate"), "the judge has no listener, no wake and does not change the Windows category by itself");
            }
            finally { door.Dispose(); Rejector.BeginRound(); Done(); }
        }

        public static void Test_Http_LaptopOnly_ReadForgetNotice_AndNoRouteCanMark()
        {
            Fresh();
            ServerTests.FakeHost host = new ServerTests.FakeHost();
            using (VeloraServer server = ServerTests.NewServer(host))
            {
                PhoneAccess phone = new PhoneAccess(Runner.NewFolder("homejudge-http")); phone.Enabled = true; server.Phone = phone;
                string laptop = ServerTests.WindowSession(server);
                HomeJudge.Log = (t, x) => host.Note(t, x);
                try
                {
                    cur.Add(Good("SecretHome"));
                    HomeFacts o = Good("Cafe"); o.Auth = "open"; o.Mac = "010101010101"; o.Address = "10.5.5.5"; cur.Add(o);
                    HomeFacts pb = Good("Pubnet"); pb.Category = "public"; pb.Mac = "020202020202"; pb.Address = "10.6.6.6"; cur.Add(pb);
                    ServerTests.Reply list = ServerTests.Call(server, "GET", "/api/v1/phone/home", laptop, true);
                    Runner.True(list.Code == 200 && list.Body.Contains("\"notice\":true") && list.Body.Contains("\"days\":365") && list.Body.Contains("\"marked\":[]"), "the laptop reads the judge: " + list.Body);
                    Runner.True(list.Body.Contains("\"state\":\"new\"") && list.Body.Contains("\"canMark\":true") && list.Body.Contains("\"reason\":\"open\"") && list.Body.Contains("\"canPrivate\":true") && list.Body.Contains("\"routerEnd\":\"EE:01\""), "each network has its verdict in plain fields: " + list.Body);
                    Runner.True(!list.Body.ToLowerInvariant().Contains("aabbccddee01") && !list.Body.Contains("aa:bb:cc"), "the full hardware address never goes to the page");
                    ServerTests.Reply ask = ServerTests.Call(server, "POST", "/api/v1/prompts?kind=home-mark&name=SecretHome", laptop, true);
                    Runner.True(ask.Code == 202 && host.Last != null && host.Last.Kind == "home-mark" && host.Last.Info == "SecretHome", "the page may START the question: " + ask.Code + " " + ask.Body);
                    Runner.True(HomeJudge.Entries().Count == 0, "starting it marks nothing: only the window on the PC does");
                    Runner.True(ServerTests.Call(server, "POST", "/api/v1/phone/home/mark?name=SecretHome", laptop, true).Code == 404 && HomeJudge.Entries().Count == 0, "there is no web route that marks");
                    HomeJudge.MarkNow("SecretHome", null);
                    list = ServerTests.Call(server, "GET", "/api/v1/phone/home", laptop, true);
                    Runner.True(list.Body.Contains("\"state\":\"home\"") && list.Body.Contains("\"here\":true") && list.Body.Contains("\"daysLeft\":365") && list.Body.Contains("\"name\":\"SecretHome\""), "marked, here, a year left: " + list.Body);
                    string id = HomeJudge.Entries()[0].Id;
                    Runner.True(ServerTests.Call(server, "POST", "/api/v1/phone/home/notice?on=0", laptop, true).Code == 200 && !HomeJudge.NoticeOn, "the notice switch");
                    Runner.True(ServerTests.Call(server, "POST", "/api/v1/phone/home/forget?id=nope", laptop, true).Code == 404, "forgetting what is not there");
                    Runner.True(ServerTests.Call(server, "POST", "/api/v1/phone/home/forget?id=" + id, laptop, true).Code == 200 && HomeJudge.Entries().Count == 0, "Forget");
                    Runner.True(host.Notes.Exists(n => n.StartsWith("Home network")) && !host.Notes.Exists(n => n.ToLowerInvariant().Contains("secrethome")), "the activity line is written and holds no name");
                    Runner.True(ServerTests.Call(server, "POST", "/api/v1/phone/home/nonsense", laptop, true).Code == 404, "an unknown route is refused");
                    ServerTests.Reply noSession = ServerTests.Call(server, "GET", "/api/v1/phone/home", null, true);
                    Runner.True(noSession.Code == 401 || noSession.Code == 403, "no session, no answer: " + noSession.Code);
                    string rt = File.ReadAllText(Path.Combine(Repo, "core", "Server.Home.cs")) + File.ReadAllText(Path.Combine(Repo, "core", "Server.Phone.cs"));
                    Runner.True(!rt.Contains("MarkNow("), "no web route calls the marking");
                    string ag = File.ReadAllText(Path.Combine(Repo, "core", "Agent.Home.cs"));
                    Runner.True(ag.Contains("NoteForm.Ask") && ag.Contains("HomeJudge.MarkNow(") && ag.IndexOf("NoteForm.Ask") < ag.IndexOf("HomeJudge.MarkNow("), "the native window asks first, and only after the Yes it marks");
                    Runner.True(Array.IndexOf(VeloraServer.Kinds, "home-mark") >= 0, "the prompt kind is known");
                }
                finally { Done(); }
            }
        }

        public static void Test_TheWindow_ShowsWhatWasFound_InPlainWords()
        {
            Fresh();
            try
            {
                HomeFacts f = Good("Casa"); f.Mac = "aabbccdd3fa2";
                cur.Add(f);
                string d = HomeJudge.Describe(f);
                Runner.True(d.Contains("Wi-Fi “Casa”") && d.Contains("password-protected (WPA2)") && d.Contains("Router address ends in 3F:A2") && d.Contains("192.168.1.x (/24)"), "name, protection, router ending, range: " + d);
                string[] t = HomeJudge.AskText(Only("Casa"));
                Runner.True(t[1] == "Is this your home network?" && t[2].Contains(d) && t[2].Contains("YOUR home network") && t[2].Contains("sends nothing anywhere") && t[3].StartsWith("Yes") && t[4] == "No", "the question: " + t[2]);
                f.Prefix = 22; f.Address = "10.0.5.4";
                Runner.True(HomeJudge.AskText(Only("Casa"))[2].Contains("/22"), "the bigger-range notice is in the question too");
                f.Kind = "cable"; f.Auth = ""; f.Prefix = 24; f.Address = "192.168.1.20";
                Runner.True(HomeJudge.Describe(f).StartsWith("Cable network"), "a cable network is described as one");
                Runner.True(HomeJudge.Print(f).Contains("aabbccdd3fa2") && HomeJudge.Print(f).Contains("192.168.1.0/24"), "the fingerprint is the router, the range and the name");
            }
            finally { Done(); }
        }
    }
}
