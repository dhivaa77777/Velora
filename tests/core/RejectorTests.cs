// Velora 6.8.6 - tests/core/RejectorTests.cs: the Wi-Fi rejector (step A of docs/HOME-WIFI-PLAN.md).
// The owner's own list of blocked networks (kept on this PC only), "Only my marked networks", the strong block (no door and no live
// connection on a refused network), Unblock is a native question only the PC can answer, and nothing about it touches the internet.
// Made-up names and addresses only (loopback stands in for a network); lists live in throwaway files under %TEMP%\velora-tests.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using SecureFolder;

namespace VeloraTests
{
    public static class RejectorTests
    {
        private static string Repo { get { return Path.GetFullPath(Path.Combine(Runner.SourceDir, "..", "..")); } }
        private static string Fresh() { string f = Path.Combine(Runner.NewFolder("rejector"), "rejector.txt"); Rejector.UseFile(f); return f; }
        private static void Done() { Rejector.UseFile(null); Rejector.IsMarked = null; NetGuard.UseWords(); }

        public static void Test_List_WordsAndNetworks_AreKept_AndSurviveARestart()
        {
            string f = Fresh();
            try
            {
                Runner.True(Rejector.Entries().Count == 0 && !Rejector.Only, "starts empty, and 'only my marked networks' is off");
                Runner.True(Rejector.AddWord("  Hostel ") == null && Rejector.AddWord("hostel") == null, "a word is added once (lower-case)");
                Runner.True(Rejector.AddWord("ab") != null, "two letters are refused (they would block almost every network)");
                Runner.True(Rejector.AddWord("192.168.1.1") != null, "an address is not a name part");
                Runner.True(Rejector.AddWord("a|b c") != null && Rejector.AddWord(new string('x', 61)) != null, "odd or too long words are refused");
                Runner.True(Rejector.AddNet("Campus Wifi", "AA:BB:CC:DD:EE:FF", "wifi.campus.example.com") == null, "a network is added by what it is");
                Runner.True(Rejector.AddNet("Campus Wifi 4", "aa-bb-cc-dd-ee-ff", "wifi.campus.example.com") == null && Rejector.Entries().Count == 2, "the same network again (Windows' counter) is the same entry");
                Rejector.Only = true;
                Runner.True(File.Exists(f) && !File.Exists(f + ".tmp"), "the file is written whole (no half-made file is left)");
                Rejector.UseFile(f);                                                           // "restart": read it again from the disk
                Runner.True(Rejector.Entries().Count == 2 && Rejector.Only, "the list and the switch survive a restart");
                Runner.True(Rejector.Words().Contains("hostel"), "the word is in the list");
                RejectorEntry net = Rejector.Entries().Find(e => e.Kind == "net");
                Runner.True(net != null && net.Mac == "aabbccddeeff" && net.Suffix == "wifi.campus.example.com", "the router's hardware address is stored plain, the suffix lower-case");
                Runner.True(Rejector.Remove(net.Id) && Rejector.Entries().Count == 1 && !Rejector.Remove(net.Id), "Remove takes one entry off, once");
                Rejector.Only = false;
                Rejector.UseFile(f);
                Runner.True(!Rejector.Only && Rejector.Entries().Count == 1, "the switch is saved off again");
                File.WriteAllText(f, "garbage\r\nword|ab|1\r\nnet||x|y|1\r\nword|valid word|5\r\n");
                Rejector.UseFile(f);
                Runner.True(Rejector.Entries().Count == 1 && Rejector.Words().Contains("valid word"), "a damaged file never stops Velora: bad lines are skipped");
            }
            finally { Done(); }
        }

        public static void Test_OwnersWords_ReachNetGuard_AndAreNeverLearnedFrom()
        {
            Fresh();
            try
            {
                Runner.True(!NetGuard.NameIsBlocked("My Hostel LAN", NetGuard.Extra()), "before: not blocked");
                Rejector.AddWord("hostel");
                Runner.True(NetGuard.Extra().Contains("hostel"), "the owner's word is in NetGuard's list");
                Runner.True(NetGuard.NameIsBlocked("My Hostel LAN", NetGuard.Extra()) && NetGuard.NameIsBlocked("hostel.example.com", NetGuard.Extra()), "networks with it in their name are blocked");
                Runner.True(!NetGuard.NameIsBlocked("Pixel 8 hotspot", NetGuard.Extra()), "other networks are not");
                Runner.True(!NetGuard.BuiltInHit("My Hostel LAN"), "it is the owner's rule, not a built-in one (so Unblock may remove it)");
                Rejector.Remove(Rejector.Entries()[0].Id);
                Runner.True(!NetGuard.NameIsBlocked("My Hostel LAN", NetGuard.Extra()), "Unblock: the network is allowed again at once");
                string ng = File.ReadAllText(Path.Combine(Repo, "core", "NetGuard.cs"));
                Runner.True(ng.Contains("learnable"), "a word the owner typed in Settings is not copied into the learned list (a gateway address like 192.168.1.1 could block a home)");
            }
            finally { Done(); }
        }

        public static void Test_MatchesNet_ByNameRouterOrSuffix_NeverByAGenericName()
        {
            Fresh();
            try
            {
                Runner.True(Rejector.AddNet("Campus Wifi", "aa:bb:cc:dd:ee:ff", "wifi.campus.example.com") == null, "added");
                Runner.True(Rejector.MatchesNet("Campus Wifi 3", "", ""), "the same name (Windows' counter ignored)");
                Runner.True(Rejector.MatchesNet("Something else", "AABBCCDDEEFF", ""), "the same router, whatever the name");
                Runner.True(Rejector.MatchesNet("Something else", "", "WIFI.campus.example.com"), "the same DNS suffix");
                Runner.True(!Rejector.MatchesNet("Home Wifi", "112233445566", "lan"), "another network is not caught");
                Rejector.UseFile(Path.Combine(Runner.NewFolder("rejector"), "r2.txt"));
                Runner.True(Rejector.AddNet("Network", "", "") != null && Rejector.AddNet("Unidentified network", "", "lan") != null, "a plain Windows name with nothing else to tell it apart is refused (and 'lan' is no suffix)");
                Runner.True(Rejector.AddNet("Network 2", "010203040506", "") == null, "with the router's hardware address it is fine");
                Runner.True(!Rejector.MatchesNet("Network", "", "") && !Rejector.MatchesNet("Network 7", "", ""), "but a generic name alone never matches another network");
                Runner.True(Rejector.MatchesNet("Network", "010203040506", ""), "the same router does");
                Runner.True(!Rejector.HasNetEntries() == false, "net entries are known (the router address is only read when there are some)");
            }
            finally { Done(); }
        }

        public static void Test_InstallerWords_CannotBeRemovedFromSettings()
        {
            Fresh();
            NetGuard.UseWords("examplecollege");
            try
            {
                Runner.True(Rejector.Entries().Count == 0, "the installer's words are not on the owner's list");
                Runner.True(!Rejector.Remove("examplecollege") && !Rejector.Remove(""), "there is no way to remove one");
                Rejector.AddWord("hostel");
                foreach (RejectorEntry e in Rejector.Entries()) Rejector.Remove(e.Id);
                Runner.True(NetGuard.BuiltInHit("ExampleCollege Guest") && NetGuard.NameIsBlocked("ExampleCollege Guest", NetGuard.Extra()), "removing every owner entry changes nothing for the installer's words");
                Runner.True(NetGuard.BuiltInHit("lab.example.edu"), "and any .edu name stays refused");
                Runner.True(Rejector.AddWord("examplecollege") == null && Rejector.Entries().Count == 1, "the owner may add the same word to their own list (harmless)");
            }
            finally { Done(); }
        }

        public static void Test_OnlyMyMarkedNetworks_IsOffByDefault_AndAllowsOnlyMarked()
        {
            Fresh();
            try
            {
                Runner.True(Rejector.OnlyAllows("Any network") && Rejector.OnlyAllows(null), "off: every network is allowed as before");
                Rejector.Only = true;
                Runner.True(!Rejector.OnlyAllows("Pixel hotspot"), "on, and nothing is marked: nothing is allowed");
                Rejector.IsMarked = n => PhoneAccess.HotspotBase(n) == "Pixel hotspot";
                Runner.True(Rejector.OnlyAllows("Pixel hotspot 12") && !Rejector.OnlyAllows("Campus Wifi") && !Rejector.OnlyAllows(""), "on: only a marked network (Windows' counter ignored)");
                Rejector.Only = false;
                Runner.True(Rejector.OnlyAllows("Campus Wifi"), "off again: all allowed");
            }
            finally { Done(); }
        }

        public static void Test_StrongBlock_NoDoorAndNoLiveConnectionOnARefusedNetwork()
        {
            Fresh();
            string dir = Runner.NewFolder("rejector-door");
            PhoneAccess access = new PhoneAccess(dir); access.Enabled = true;
            PhoneServer door = new PhoneServer(access, () => null);
            TcpClient old = null;
            try
            {
                bool refuse = false;
                door.WantOverride = () => { Rejector.BeginRound(); if (refuse) { Rejector.Saw("test-if", new[] { "127.0.0.1" }); return new List<string>(); } return new List<string> { "127.0.0.1" }; };      // BeginRound: this PC's real networks must not matter
                door.Refresh();
                Runner.True(access.Addresses().Contains("127.0.0.1"), "the door is open on a network that is not refused");
                old = new TcpClient(); old.Connect(IPAddress.Loopback, PhoneAccess.Port);
                Thread.Sleep(300);
                refuse = true;
                door.Refresh();
                Runner.True(access.Addresses().Count == 0, "the refused network has no door any more");
                Runner.True(access.Why().Contains("blocked"), "and the page says why: " + access.Why());
                bool closed = false;
                try { old.ReceiveTimeout = 4000; byte[] b = new byte[16]; closed = old.GetStream().Read(b, 0, 16) == 0; } catch (IOException) { closed = true; } catch (SocketException) { closed = true; } catch (ObjectDisposedException) { closed = true; } catch (InvalidOperationException) { closed = true; }
                Runner.True(closed, "a connection that was already open on it is ended too");
                bool refused = false;
                try { using (TcpClient n = new TcpClient()) n.Connect(IPAddress.Loopback, PhoneAccess.Port); } catch (SocketException) { refused = true; }
                Runner.True(refused, "nothing answers a new connection on it");
                refuse = false;
                door.Refresh();
                Runner.True(access.Addresses().Contains("127.0.0.1"), "when the network is gone from the list the door comes back by itself");
            }
            finally { try { if (old != null) old.Close(); } catch { } door.Dispose(); Rejector.BeginRound(); Done(); }
        }

        public static void Test_OnlyMode_ClosesTheDoorOnAnUnmarkedNetwork()
        {
            Fresh();
            PhoneAccess access = new PhoneAccess(Runner.NewFolder("rejector-only")); access.Enabled = true;
            PhoneServer door = new PhoneServer(access, () => null);
            try
            {
                bool skip = false;
                door.WantOverride = () => { Rejector.BeginRound(); if (skip) { Rejector.SawSkipped(new[] { "127.0.0.1" }); return new List<string>(); } return new List<string> { "127.0.0.1" }; };
                door.Refresh();
                Runner.True(access.Addresses().Count == 1, "open");
                Rejector.TakeNotice();                                                         // (this PC's own real networks may have been noted by the first look)
                skip = true; door.Refresh();
                Runner.True(access.Addresses().Count == 0 && access.Why().Contains("Only my marked networks"), "only-mode closes it with a plain reason: " + access.Why());
                Runner.True(!Rejector.TakeNotice(), "only-mode writes no 'blocked network' notice (nothing was blocked)");
            }
            finally { door.Dispose(); Rejector.BeginRound(); Done(); }
        }

        public static void Test_ActivityNotice_OncePerNewNetwork_WithoutAnyName()
        {
            Rejector.BeginRound(); Rejector.EndRound(); Rejector.TakeNotice();
            Rejector.BeginRound(); Rejector.Saw("if-1", new[] { "10.9.9.9" }); Rejector.EndRound();
            Runner.True(Rejector.TakeNotice() && !Rejector.TakeNotice(), "one notice for a refused network that has just appeared");
            Rejector.BeginRound(); Rejector.Saw("if-1", new[] { "10.9.9.9" }); Rejector.EndRound();
            Runner.True(!Rejector.TakeNotice(), "the same network seen again every few seconds is not noted again");
            Rejector.BeginRound(); Rejector.EndRound();
            Rejector.BeginRound(); Rejector.Saw("if-1", new[] { "10.9.9.9" }); Rejector.EndRound();
            Runner.True(Rejector.TakeNotice(), "after it was gone, a new visit is noted");
            Rejector.BeginRound(); Rejector.EndRound(); Rejector.TakeNotice();
            string ap = File.ReadAllText(Path.Combine(Repo, "core", "Agent.Phone.cs"));
            int i = ap.IndexOf("a blocked network was seen");
            Runner.True(i > 0, "the line is written by the agent");
            Runner.True(!ap.Substring(i, 330).Contains("NetworkName") && !ap.Substring(i, 330).Contains("profile"), "and carries no network name");
        }

        public static void Test_Http_LaptopOnly_ListBlockWordOnly_AndNoNameInTheActivityLine()
        {
            Fresh();
            ServerTests.FakeHost host = new ServerTests.FakeHost();
            using (VeloraServer server = ServerTests.NewServer(host))
            {
                PhoneAccess phone = new PhoneAccess(Runner.NewFolder("rejector-http")); phone.Enabled = true; server.Phone = phone;
                string laptop = ServerTests.WindowSession(server);
                try
                {
                    ServerTests.Reply list = ServerTests.Call(server, "GET", "/api/v1/phone/rejector", laptop, true);
                    Runner.True(list.Code == 200 && list.Body.Contains("\"only\":false") && list.Body.Contains("\"entries\":[]") && list.Body.Contains("\"now\":["), "the laptop reads the list: " + list.Body);
                    ServerTests.Reply add = ServerTests.Call(server, "POST", "/api/v1/phone/rejector/block-word?word=Secretname", laptop, true);
                    Runner.True(add.Code == 200 && Rejector.Words().Contains("secretname"), "block by word: " + add.Body);
                    Runner.True(host.Notes.Exists(n => n.StartsWith("Wi-Fi rejector")) && !host.Notes.Exists(n => n.ToLowerInvariant().Contains("secretname")), "the activity line is written and holds no name");
                    ServerTests.Reply bad = ServerTests.Call(server, "POST", "/api/v1/phone/rejector/block-word?word=ab", laptop, true);
                    Runner.True(bad.Code == 409 && bad.Body.Contains("3 letters"), "a short word is refused in plain words: " + bad.Body);
                    ServerTests.Reply gone = ServerTests.Call(server, "POST", "/api/v1/phone/rejector/block-net?name=No+such+network", laptop, true);
                    Runner.True(gone.Code == 409, "a network that is not connected cannot be blocked: " + gone.Body);
                    ServerTests.Reply only = ServerTests.Call(server, "POST", "/api/v1/phone/rejector/only?on=1", laptop, true);
                    Runner.True(only.Code == 200 && Rejector.Only, "the switch is set");
                    Runner.True(ServerTests.Call(server, "GET", "/api/v1/phone/rejector", laptop, true).Body.Contains("\"only\":true"), "and shown");
                    Runner.True(ServerTests.Call(server, "POST", "/api/v1/phone/rejector/only?on=0", laptop, true).Code == 200 && !Rejector.Only, "and off again");
                    Runner.True(ServerTests.Call(server, "POST", "/api/v1/phone/rejector/nonsense", laptop, true).Code == 404, "an unknown route is refused");
                    ServerTests.Reply noSession = ServerTests.Call(server, "GET", "/api/v1/phone/rejector", null, true);
                    Runner.True(noSession.Code == 401 || noSession.Code == 403, "no session, no list: " + noSession.Code);
                }
                finally { Done(); }
            }
        }

        public static void Test_Unblock_IsANativeQuestion_ThatOnlyTheLaptopCanStart_AndTheAgentAnswers()
        {
            Fresh();
            ServerTests.FakeHost host = new ServerTests.FakeHost();
            using (VeloraServer server = ServerTests.NewServer(host))
            {
                PhoneAccess phone = new PhoneAccess(Runner.NewFolder("rejector-unblock")); phone.Enabled = true; server.Phone = phone;
                string laptop = ServerTests.WindowSession(server);
                try
                {
                    Rejector.AddWord("hostel");
                    string id = Rejector.Entries()[0].Id;
                    ServerTests.Reply ask = ServerTests.Call(server, "POST", "/api/v1/prompts?kind=rejector-unblock&entry=" + id, laptop, true);
                    Runner.True(ask.Code == 202 && host.Last != null && host.Last.Kind == "rejector-unblock" && host.Last.Info == id, "the page may START the question (a native window answers it): " + ask.Code + " " + ask.Body);
                    Runner.True(Rejector.Entries().Count == 1, "starting it removes nothing: only the window on the PC does");
                    string ag = File.ReadAllText(Path.Combine(Repo, "core", "Agent.Rejector.cs"));
                    // 7.0.0: the question is the Velora-wide one - the master password OR the Open password of ANY protected folder (it used to be "the first folder's" Open password)
                    Runner.True(ag.Contains("PasswordForm.AskApp") && !ag.Contains("PasswordForm.AskOpen") && !ag.Contains("guarded[0]") && ag.Contains("Rejector.Remove("), "the window asks the master password or any folder's Open password, and only after it removes the entry");
                    string rt = File.ReadAllText(Path.Combine(Repo, "core", "Server.Phone.cs"));
                    Runner.True(!rt.Contains("Rejector.Remove("), "no web route removes an entry by itself");
                }
                finally { Done(); }
            }
        }

        public static void Test_Rejector_SendsNothingAnywhere_AndKeepsItsListOnThisPcOnly()
        {
            string src = File.ReadAllText(Path.Combine(Repo, "core", "Rejector.cs"));
            foreach (string bad in new[] { "WebClient", "HttpClient", "WebRequest", "Dns.", "Ping", "new Socket", "http://", "https://", "TcpClient", "UdpClient" })
                Runner.True(!src.Contains(bad), "Rejector.cs does not use " + bad);
            Runner.True(src.Contains("SpecialFolder.LocalApplicationData") && !src.Contains("AppRoot"), "the list is in the user's local data, never in the program folder");
            Rejector.UseFile(null);
            Runner.True(Rejector.FilePath.EndsWith(Path.Combine("Velora", "rejector.txt")), "the default place: " + Rejector.FilePath);
            Done();
        }
    }
}
