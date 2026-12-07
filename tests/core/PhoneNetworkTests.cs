// Velora - tests/core/PhoneNetworkTests.cs (4.5.3): "Make it Private" and trusted hotspots.
// Windows marks every new hotspot connection Public, and the phone door opens only on Private networks. The helper may mark ONE kind of
// network Private - a connected, Public, private-address one that is not a college network - and the laptop's Devices page / a trusted
// hotspot name asks for it. Everything outside Windows is passed in, so these run without touching any real network.
using System;
using System.Collections.Generic;
using System.IO;
using SecureFolder;

namespace VeloraTests
{
    public static class PhoneNetworkTests
    {
        private static NetProfiles.Profile P(int index, string name, int category) { return new NetProfiles.Profile { Index = index, Name = name, Category = category }; }

        private static string Try(List<NetProfiles.Profile> list, int index, string name, string checkResult, out List<int> set)
        {
            List<int> done = new List<int>();
            string r = NetProfiles.MakePrivate(index, name, () => list, (i, n) => checkResult, i => done.Add(i));
            set = done;
            return r;
        }

        public static void Test_NetPrivate_PublicHotspot_IsMarkedPrivate()
        {
            List<int> set;
            string r = Try(new List<NetProfiles.Profile> { P(7, "Pixel 8a 57", 0), P(9, "Home", 1) }, 7, "Pixel 8a 57", null, out set);
            Runner.True(r == null && set.Count == 1 && set[0] == 7, "marked Private (" + r + ")");
        }

        public static void Test_NetPrivate_Refuses_Everything_Else()
        {
            List<int> set;
            List<NetProfiles.Profile> nets = new List<NetProfiles.Profile> { P(7, "Pixel 8a 57", 0), P(8, "examplecollege.edu", 0), P(9, "Office", 2), P(10, "Home", 1), P(11, "Campus.EDU", 0) };
            Runner.True(Try(nets, 99, "ghost", null, out set) != null && set.Count == 0, "not connected: refused");
            Runner.True(Try(nets, 7, "Other name", null, out set) != null && set.Count == 0, "the number must match the name Windows gave");
            Runner.True(Try(nets, 8, "examplecollege.edu", null, out set) != null && set.Count == 0, "the college network is never changed");
            Runner.True(Try(nets, 11, "Campus.EDU", null, out set) != null && set.Count == 0, "no .edu network either");
            Runner.True(Try(nets, 9, "Office", null, out set) != null && set.Count == 0, "a work / domain network is never touched");
            Runner.True(Try(nets, 10, "Home", null, out set) == null && set.Count == 0, "already Private: fine, nothing changed");
            Runner.True(Try(nets, 7, "Pixel 8a 57", "No private address", out set) == "No private address" && set.Count == 0, "the interface check can refuse (public address / blocked by a remembered gateway)");
            Runner.True(Try(nets, 7, "  ", null, out set) != null && set.Count == 0, "a blank name is refused");
        }

        public static void Test_Hotspot_BaseName_AndTrust()
        {
            Runner.Equal("Pixel 8a", PhoneAccess.HotspotBase("Pixel 8a 57"), "the counter Windows adds is dropped");
            Runner.Equal("Pixel 8a", PhoneAccess.HotspotBase("Pixel 8a"), "a plain name stays");
            Runner.Equal("57", PhoneAccess.HotspotBase("57"), "a name that is only a number stays");
            Runner.Equal("Cafe Wifi", PhoneAccess.HotspotBase("Cafe Wifi 2 "), "spaces trimmed");
            string dir = Runner.NewFolder("hotspot-trust");
            PhoneAccess a = new PhoneAccess(dir);
            Runner.True(!a.IsTrustedHotspot("Pixel 8a 57") && a.TrustedHotspots.Count == 0, "nothing is trusted by default");
            Runner.Equal("Pixel 8a", a.SetTrustedHotspot("Pixel 8a 57", true), "trusted by its base name");
            Runner.True(a.IsTrustedHotspot("Pixel 8a 58") && a.IsTrustedHotspot("pixel 8a") && a.IsTrustedHotspot("Pixel 8a"), "later sessions of the same hotspot match, whatever the number or case");
            Runner.True(!a.IsTrustedHotspot("Pixel 8a Pro 3") && !a.IsTrustedHotspot("Other 57") && !a.IsTrustedHotspot(""), "other names do not");
            Runner.True(new PhoneAccess(dir).IsTrustedHotspot("Pixel 8a 99"), "kept after a restart");
            Runner.True(a.SetTrustedHotspot("bad\nname", true) == null && a.SetTrustedHotspot("", true) == null && a.TrustedHotspots.Count == 1, "a bad or empty name is not stored");
            a.SetTrustedHotspot("Pixel 8a 3", false);
            Runner.True(!a.IsTrustedHotspot("Pixel 8a 57") && !File.Exists(Path.Combine(dir, "trusted-hotspots.txt")), "stop trusting: gone (and the file is removed)");
        }

        public static void Test_Hotspot_LaptopStatus_AndButtons_OverTheRealServer()
        {
            ServerTests.FakeHost host = new ServerTests.FakeHost();
            VeloraServer server = ServerTests.NewServer(host);
            try
            {
                PhoneAccess phone = new PhoneAccess(Runner.NewFolder("hotspot-server"));
                phone.Enabled = true; server.Phone = phone;
                List<string> publicNow = new List<string> { "Pixel 8a 57" };
                List<string> asked = new List<string>();
                phone.PublicNets = () => new List<string>(publicNow);
                phone.MakePrivate = n => { asked.Add(n); if (n != "Pixel 8a 57") return "That network is not listed as Public any more."; publicNow.Clear(); return null; };
                string laptop = ServerTests.WindowSession(server);
                ServerTests.Reply st = ServerTests.Call(server, "GET", "/api/v1/phone", laptop, true);
                Runner.True(st.Body.Contains("\"publicNets\":[\"Pixel 8a 57\"]") && st.Body.Contains("\"trusted\":[]"), "the Devices page is told which hotspot is Public: " + st.Body);
                ServerTests.Reply bad = ServerTests.Call(server, "POST", "/api/v1/phone/private?name=Elsewhere", laptop, true);
                Runner.True(bad.Code == 409 && bad.Body.Contains("not listed as Public") && phone.TrustedHotspots.Count == 0, "a refusal is passed on, nothing is trusted: " + bad.Body);
                ServerTests.Reply ok = ServerTests.Call(server, "POST", "/api/v1/phone/private?name=Pixel%208a%2057&always=1", laptop, true);
                Runner.True(ok.Code == 200 && asked.Count == 2 && phone.IsTrustedHotspot("Pixel 8a 60"), "marked Private and trusted by name: " + ok.Body);
                st = ServerTests.Call(server, "GET", "/api/v1/phone", laptop, true);
                Runner.True(st.Body.Contains("\"publicNets\":[]") && st.Body.Contains("\"trusted\":[\"Pixel 8a\"]"), "now Private, and listed as trusted: " + st.Body);
                Runner.Equal(200, ServerTests.Call(server, "POST", "/api/v1/phone/trust?name=Pixel%208a&on=0", laptop, true).Code, "stop trusting");
                Runner.True(phone.TrustedHotspots.Count == 0, "gone");
                publicNow.Add("Cafe"); asked.Clear();
                ServerTests.Call(server, "POST", "/api/v1/phone/private?name=Cafe", laptop, true);
                Runner.True(phone.TrustedHotspots.Count == 0, "the plain button does NOT trust the name");
                Runner.Equal(401, ServerTests.Call(server, "POST", "/api/v1/phone/private?name=Cafe", null, true).Code, "nobody without the laptop's session can ask");
            }
            finally { server.Dispose(); }
        }
    }
}
