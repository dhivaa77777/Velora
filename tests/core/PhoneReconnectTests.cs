// Velora - tests/core/PhoneReconnectTests.cs (4.5.3): the one-scan reconnect.
// Your phone's hotspot gives the laptop a new address every time, and a phone's app is tied to the address it was paired on. So:
//   * the laptop remembers which addresses a paired phone has really reached, and says "no phone knows today's address" (reconnect)
//   * pairing again with the SAME name replaces the old entry (you are told so, and say Yes) instead of piling up duplicates
//   * the Reconnect link can carry the name the phone had, so the phone offers it again
using System;
using System.Collections.Generic;
using System.IO;
using SecureFolder;

namespace VeloraTests
{
    public static class PhoneReconnectTests
    {
        private static string Pair(PhoneAccess a, string address, string name)
        {
            string match; string link = a.StartPairing(address, out match);
            return a.Claim(link.Substring(link.IndexOf("c=") + 2).Split('&')[0], name);
        }

        private static PhoneAccess WithAddress(string dir, string address)
        {
            PhoneAccess a = new PhoneAccess(dir);
            a.Confirm = (n, m) => true;
            a.Addresses = () => new List<string> { address };
            return a;
        }

        public static void Test_Reconnect_NoPhones_NoAddress_IsNotNeeded()
        {
            string dir = Runner.NewFolder("reconnect-none");
            PhoneAccess a = new PhoneAccess(dir);
            a.Addresses = () => new List<string> { "10.1.1.1" };
            Runner.True(!a.NeedsReconnect(), "no phone is remembered: nothing to reconnect");
            a.Confirm = (n, m) => true;
            Pair(a, "10.1.1.1", "Phone");
            a.Addresses = () => new List<string>();
            Runner.True(!a.NeedsReconnect(), "the door is not open on any address: nothing to say yet");
            a.Addresses = null;
            Runner.True(!a.NeedsReconnect(), "no door at all");
        }

        public static void Test_Reconnect_NewAddress_IsFlagged_UntilAPhoneReachesIt_AndItIsRemembered()
        {
            string dir = Runner.NewFolder("reconnect-flag");
            PhoneAccess a = WithAddress(dir, "10.243.118.228");
            string id = Pair(a, "10.243.118.228", "ALEX").Split('.')[0];
            Runner.True(!a.NeedsReconnect(), "the address a phone paired on is known to it");
            a.Addresses = () => new List<string> { "10.133.44.228" };         // tomorrow: the hotspot picked another range
            string key;
            Runner.True(a.NeedsReconnect(out key) && key == "10.133.44.228", "a new address no phone has reached: reconnect (key " + key + ")");
            Runner.True(a.NoteContact(id, "https://10.133.44.228:8766"), "the phone (or a reconnect) reached it");
            Runner.True(!a.NoteContact(id, "https://10.133.44.228:8766"), "the same contact again changes nothing");
            Runner.True(!a.NeedsReconnect(), "the phone knows it now");
            // kept across a restart, and a different address is flagged again
            PhoneAccess b = WithAddress(dir, "10.133.44.228");
            Runner.True(!b.NeedsReconnect(), "remembered after a restart");
            b.Addresses = () => new List<string> { "172.20.10.2" };
            Runner.True(b.NeedsReconnect(), "yet another address: flagged again");
            b.Addresses = () => new List<string> { "172.20.10.2", "10.243.118.228" };
            Runner.True(!b.NeedsReconnect(), "one of the door's addresses being known is enough");
            Runner.True(!b.NoteContact("", "x") && !b.NoteContact(id, ""), "empty input is ignored");
        }

        public static void Test_Reconnect_RemovedPhone_ForgetsItsAddresses()
        {
            string dir = Runner.NewFolder("reconnect-remove");
            PhoneAccess a = WithAddress(dir, "10.1.1.1");
            string id = Pair(a, "10.1.1.1", "One").Split('.')[0];
            Pair(a, "10.2.2.2", "Two");
            Runner.True(a.Remove(id), "removed");
            a.Addresses = () => new List<string> { "10.1.1.1" };
            Runner.True(a.NeedsReconnect(), "the removed phone's address does not count for the phone that is left");
            Runner.True(File.ReadAllText(Path.Combine(dir, "contacts.txt")).IndexOf(id) < 0, "its lines are gone from the file");
        }

        public static void Test_Reconnect_SameName_ReplacesTheOldPhone_AndKeepsItsTypingSetting()
        {
            string dir = Runner.NewFolder("reconnect-replace");
            PhoneAccess a = WithAddress(dir, "10.243.118.228");
            string oldValue = Pair(a, "10.243.118.228", "ALEX"), oldId = oldValue.Split('.')[0];
            Runner.True(a.SetCanType(oldId, true), "typing switched on for the old entry");
            string other = Pair(a, "10.243.118.228", "Someone else");
            int plain = 0, replace = 0; PhoneDevice shown = null;
            a.Confirm = (n, m) => { plain++; return true; };
            a.ConfirmReplace = (n, m, old) => { replace++; shown = old; return true; };
            a.Addresses = () => new List<string> { "10.133.44.228" };
            string value = Pair(a, "10.133.44.228", "  alex ");
            Runner.True(value != null, "paired");
            Runner.Equal(1, replace, "you were asked the replacing question once");
            Runner.Equal(0, plain, "and not the plain one");
            Runner.True(shown != null && shown.Id == oldId && shown.CanType, "the question was given the earlier entry (and that typing is on)");
            Runner.Equal(2, a.Devices.Count, "ALEX replaced, Someone else untouched - no duplicate");
            string newId = value.Split('.')[0];
            Runner.True(newId != oldId && a.DeviceName(newId) == "alex", "a new entry with a new key (name trimmed: '" + a.DeviceName(newId) + "')");
            Runner.True(a.DeviceFromCookie("sfphone=" + oldValue) == null, "the old key stops working");
            Runner.True(a.DeviceFromCookie("sfphone=" + value) == newId, "the new key works");
            Runner.True(a.DeviceFromCookie("sfphone=" + other) != null, "the other phone still works");
            Runner.True(a.CanType(newId), "what you chose for that phone (typing) is kept, as the question said");
            Runner.True(!a.NeedsReconnect(), "and the phone has reached today's address by pairing on it");
            Runner.Equal(2, new PhoneAccess(dir).Devices.Count, "kept after a restart");
        }

        public static void Test_Reconnect_Refused_ChangesNothing_AndOtherNamesAreSeparatePhones()
        {
            string dir = Runner.NewFolder("reconnect-refuse");
            PhoneAccess a = WithAddress(dir, "10.1.1.1");
            string oldValue = Pair(a, "10.1.1.1", "ALEX"), oldId = oldValue.Split('.')[0];
            a.ConfirmReplace = (n, m, old) => false;
            Runner.True(Pair(a, "10.1.1.1", "ALEX") == null, "No on the laptop: not paired");
            Runner.True(a.Devices.Count == 1 && a.DeviceFromCookie("sfphone=" + oldValue) == oldId, "the old phone is exactly as it was");
            int replace = 0; a.ConfirmReplace = (n, m, old) => { replace++; return true; };
            Runner.True(Pair(a, "10.1.1.1", "A second phone") != null && replace == 0, "another name is another phone: no replacing question");
            Runner.Equal(2, a.Devices.Count, "both are remembered");
            // without the replacing question wired (older callers) the plain question is used and the replacing still happens
            PhoneAccess b = WithAddress(Runner.NewFolder("reconnect-plain"), "10.1.1.1");
            Pair(b, "10.1.1.1", "Same");
            Pair(b, "10.1.1.1", "same");
            Runner.Equal(1, b.Devices.Count, "same name = same phone, even with only the plain question");
        }

        public static void Test_Reconnect_LaptopStatus_AndPairLink_OverTheRealServer()
        {
            ServerTests.FakeHost host = new ServerTests.FakeHost();
            VeloraServer server = ServerTests.NewServer(host);
            try
            {
                PhoneAccess phone = WithAddress(Runner.NewFolder("reconnect-server"), "127.0.0.1");
                phone.Enabled = true; server.Phone = phone;
                Pair(phone, "127.0.0.1", "ALEX");
                string laptop = ServerTests.WindowSession(server);
                ServerTests.Reply st = ServerTests.Call(server, "GET", "/api/v1/phone", laptop, true);
                Runner.True(st.Code == 200 && st.Body.Contains("\"reconnect\":false"), "the phone knows this address: " + st.Body);
                phone.Addresses = () => new List<string> { "10.133.44.228" };
                st = ServerTests.Call(server, "GET", "/api/v1/phone", laptop, true);
                Runner.True(st.Body.Contains("\"reconnect\":true"), "a new address: the Devices page is told to show the Reconnect code: " + st.Body);
                ServerTests.Reply ordinary = ServerTests.Call(server, "POST", "/api/v1/phone/pair", laptop, true);
                Runner.True(ordinary.Code == 200 && ordinary.Body.IndexOf("u0026n=") < 0, "Add a phone: no name in the link: " + ordinary.Body);       // (JSON writes & as &)
                ServerTests.Reply back = ServerTests.Call(server, "POST", "/api/v1/phone/pair?reconnect=1", laptop, true);
                Runner.True(back.Code == 200 && back.Body.Contains("u0026n=ALEX\\u0026f="), "Reconnect with one remembered phone: its name is in the link: " + back.Body);
                Pair(phone, "10.9.9.9", "Second");
                back = ServerTests.Call(server, "POST", "/api/v1/phone/pair?reconnect=1", laptop, true);
                Runner.True(back.Code == 200 && back.Body.IndexOf("u0026n=") < 0, "with two phones nobody is guessed: " + back.Body);
                // the phone is named after its hotspot: the Windows name of the network the address is on (no counter), in the link and in the answer
                phone.NetworkName = a => a == "10.133.44.228" ? PhoneAccess.HotspotBase("Pixel 8a 57") : "";
                ServerTests.Reply named = ServerTests.Call(server, "POST", "/api/v1/phone/pair", laptop, true);
                Runner.True(named.Code == 200 && named.Body.Contains("\"name\":\"Pixel 8a\"") && named.Body.Contains("u0026n=Pixel%208a"), "Add a phone: named after the hotspot: " + named.Body);
                phone.NetworkName = a => "";
                ServerTests.Reply none = ServerTests.Call(server, "POST", "/api/v1/phone/pair", laptop, true);
                Runner.True(none.Code == 200 && none.Body.Contains("\"name\":\"\"") && none.Body.IndexOf("u0026n=") < 0, "no usable network name: no name in the link (the phone asks): " + none.Body);
            }
            finally { server.Dispose(); }
        }

        public static void Test_Reconnect_Link_CarriesTheNameHint_OnlyWhenGiven()
        {
            PhoneAccess a = WithAddress(Runner.NewFolder("reconnect-link"), "10.1.1.1");
            string m;
            string plain = a.StartPairing("10.1.1.1", out m);
            Runner.True(plain.IndexOf("&n=") < 0 && plain.StartsWith("https://10.1.1.1:8766/pair?c="), "the ordinary link has no name: " + plain);
            string hinted = a.StartPairing("10.1.1.1", "ALEX #1 & co", out m);
            Runner.True(hinted.Contains("&n=ALEX%20%231%20%26%20co&f="), "the name is escaped into the link: " + hinted);
            Runner.True(a.StartPairing("10.1.1.1", "   ", out m).IndexOf("&n=") < 0, "a blank name is no hint");
        }
    }
}
