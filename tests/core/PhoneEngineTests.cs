// Velora - tests/core/PhoneEngineTests.cs (6.7): the ONE phone engine with several phones and several networks at once.
// Questions the owner asked, answered by running them (no real phone and no real Wi-Fi: each "network" is a loopback address, 127.0.0.1 and
// 127.0.0.2, served by the same real request handler (VeloraServer.ServeRemote) that the encrypted phone door uses):
//   - an Android phone and an iPhone paired together, both busy at the same moment, never see each other, and what one gets is its own;
//   - removing one leaves the other paired;
//   - a laptop with TWO private networks (a Wi-Fi card and a dongle, each on a different phone's hotspot) lists both, and the owner can start
//     a pairing on the network the phone is on (address=...); with no choice it is the first, exactly as before; a made-up address is refused;
//   - phones on the two networks work at the same time.
// Made-up data only (throwaway folders under %TEMP%\velora-tests).
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using SecureFolder;

namespace VeloraTests
{
    public static class PhoneEngineTests
    {
        private const string AndroidUa = "Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36";
        private const string IPhoneUa = "Mozilla/5.0 (iPhone; CPU iPhone OS 17_4 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.4 Mobile/15E148 Safari/604.1";

        private sealed class Rig : IDisposable
        {
            public ServerTests.FakeHost Host = new ServerTests.FakeHost();
            public VeloraServer Server;
            public PhoneAccess Phone;
            public string LaptopCookie;
            public List<string> Doors = new List<string> { "127.0.0.1", "127.0.0.2" };      // the laptop's two private networks (stand-ins)
            public Rig()
            {
                Server = ServerTests.NewServer(Host);
                Phone = new PhoneAccess(Runner.NewFolder("phone-engine")); Phone.Enabled = true; Server.Phone = Phone;
                Phone.Confirm = (name, number) => true;
                Phone.Addresses = () => new List<string>(Doors);
                Phone.NetworkName = a => a == "127.0.0.1" ? "Pixel hotspot" : a == "127.0.0.2" ? "iPhone hotspot" : "";
                LaptopCookie = ServerTests.WindowSession(Server);
            }
            public string Pair(string address, string name)                                  // the cookie of a newly paired phone
            {
                string match; string link = Phone.StartPairing(address, out match);
                return Phone.Claim(link.Substring(link.IndexOf("c=") + 2).Split('&')[0], name);
            }
            public void Dispose() { Server.Dispose(); }
        }

        /// <summary>One request through the phone door on one of the laptop's addresses (the handler the encrypted door uses), as one kind of phone.</summary>
        private static ServerTests.Reply Door(Rig rig, string address, string method, string path, string cookie, string userAgent)
        {
            TcpListener l = new TcpListener(IPAddress.Parse(address), 0); l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            string self = "https://" + address + ":" + port;
            Thread t = new Thread(() =>
            {
                try { using (TcpClient c = l.AcceptTcpClient()) using (NetworkStream ns = c.GetStream()) rig.Server.ServeRemote(ns, self, rig.Phone); } catch { }
            }) { IsBackground = true };
            t.Start();
            try
            {
                using (TcpClient c = new TcpClient(address, port))
                {
                    c.ReceiveTimeout = 30000;
                    NetworkStream ns = c.GetStream();
                    StringBuilder q = new StringBuilder();
                    q.Append(method).Append(' ').Append(path).Append(" HTTP/1.1\r\nHost: ").Append(address).Append(':').Append(port).Append("\r\nUser-Agent: ").Append(userAgent).Append("\r\n");
                    q.Append("Origin: ").Append(self).Append("\r\nX-Velora: 1\r\n");
                    if (cookie != null) q.Append("Cookie: sfphone=").Append(cookie).Append("\r\n");
                    q.Append("Connection: close\r\n\r\n");
                    byte[] head = Encoding.ASCII.GetBytes(q.ToString()); ns.Write(head, 0, head.Length);
                    MemoryStream ms = new MemoryStream(); ns.CopyTo(ms);
                    string all = Encoding.UTF8.GetString(ms.ToArray());
                    int split = all.IndexOf("\r\n\r\n");
                    ServerTests.Reply r = new ServerTests.Reply { Head = all.Substring(0, split), Body = all.Substring(split + 4) };
                    r.Code = int.Parse(r.Head.Split(' ')[1]);
                    return r;
                }
            }
            finally { try { l.Stop(); } catch { } }
        }

        private static string Header(ServerTests.Reply r, string name)
        {
            foreach (string line in r.Head.Split(new[] { "\r\n" }, StringSplitOptions.None))
                if (line.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase)) return line.Substring(name.Length + 1).Trim();
            return "";
        }

        /// <summary>What one phone does on its door, over and over; every wrong answer is added to <paramref name="wrong"/>.</summary>
        private static void Busy(Rig rig, string address, string cookie, string ua, bool apple, string myName, List<string> wrong)
        {
            for (int i = 0; i < 12; i++)
            {
                try
                {
                    ServerTests.Reply me = Door(rig, address, "GET", "/api/phone/me", cookie, ua);
                    if (me.Code != 200 || !me.Body.Contains("\"paired\":true") || !me.Body.Contains("\"name\":\"" + myName + "\"")) lock (wrong) wrong.Add(myName + " me: " + me.Code + " " + me.Body);
                    ServerTests.Reply st = Door(rig, address, "GET", "/api/v1/status", cookie, ua);
                    if (st.Code != 200) lock (wrong) wrong.Add(myName + " status: " + st.Code);
                    // the certificate it is offered: its own kind only (the offers are public and need no pairing)
                    ServerTests.Reply crt = Door(rig, address, "GET", apple ? "/ca-ios.crt" : "/ca.crt", null, ua);
                    bool crtOk = crt.Code == 200 && Header(crt, "Content-Type").StartsWith("application/x-x509-ca-cert") && (apple ? Header(crt, "Content-Disposition") == "" : Header(crt, "Content-Disposition").StartsWith("attachment"));
                    if (!crtOk) lock (wrong) wrong.Add(myName + " certificate: " + crt.Code + " " + crt.Head);
                    if (apple)
                    {
                        ServerTests.Reply prof = Door(rig, address, "GET", "/ca.mobileconfig", null, ua);
                        if (prof.Code != 200 || !Header(prof, "Content-Type").StartsWith("application/x-apple-aspen-config") || !prof.Body.Contains("com.apple.security.root")) lock (wrong) wrong.Add(myName + " profile: " + prof.Code);
                    }
                }
                catch (Exception ex) { lock (wrong) wrong.Add(myName + " threw " + ex.Message); }
            }
        }

        public static void Test_Engine_AndroidAndIPhone_TogetherAndAtTheSameTime()
        {
            using (Rig rig = new Rig())
            {
                string droid = rig.Pair("127.0.0.1", "Pixel 8"), apple = rig.Pair("127.0.0.2", "iPhone");
                Runner.Equal(2, rig.Phone.Devices.Count, "both phones are remembered");
                Runner.True(droid.Split('.')[0] != apple.Split('.')[0], "each has its own identity");

                List<string> wrong = new List<string>();
                Thread a = new Thread(() => Busy(rig, "127.0.0.1", droid, AndroidUa, false, "Pixel 8", wrong));
                Thread b = new Thread(() => Busy(rig, "127.0.0.2", apple, IPhoneUa, true, "iPhone", wrong));
                Thread a2 = new Thread(() => Busy(rig, "127.0.0.1", droid, AndroidUa, false, "Pixel 8", wrong));      // the Android phone has two tabs open
                a.Start(); b.Start(); a2.Start(); a.Join(); b.Join(); a2.Join();
                Runner.True(wrong.Count == 0, "no wrong answer for either phone while both were busy: " + string.Join(" | ", wrong.ToArray()));

                // an unpaired phone gets nothing private on either door, whatever it calls itself
                Runner.Equal(401, Door(rig, "127.0.0.1", "GET", "/api/v1/status", null, IPhoneUa).Code, "an unpaired phone is refused on door 1");
                Runner.Equal(401, Door(rig, "127.0.0.2", "GET", "/api/v1/status", "abc.def", AndroidUa).Code, "a made-up key is refused on door 2");

                // taking one phone away leaves the other exactly as it was
                Runner.True(rig.Phone.Remove(droid.Split('.')[0]), "the Android phone is removed");
                Runner.Equal(401, Door(rig, "127.0.0.1", "GET", "/api/v1/status", droid, AndroidUa).Code, "the removed phone is refused");
                ServerTests.Reply still = Door(rig, "127.0.0.2", "GET", "/api/phone/me", apple, IPhoneUa);
                Runner.True(still.Code == 200 && still.Body.Contains("\"paired\":true") && still.Body.Contains("iPhone"), "the iPhone is still paired");
                Runner.Equal(200, Door(rig, "127.0.0.2", "GET", "/api/v1/status", apple, IPhoneUa).Code, "and still gets its pages");
            }
        }

        public static void Test_Engine_TwoNetworks_EachPhoneIsPairedOnItsOwn()
        {
            using (Rig rig = new Rig())
            {
                // the laptop lists both doors, with the name of each network
                ServerTests.Reply status = ServerTests.Call(rig.Server, "GET", "/api/v1/phone", rig.LaptopCookie, false);
                Runner.True(status.Code == 200 && status.Body.Contains("\"addresses\":[\"127.0.0.1\",\"127.0.0.2\"]"), "both addresses are listed: " + status.Body);
                Runner.True(status.Body.Contains("\"nets\":[{\"address\":\"127.0.0.1\",\"name\":\"Pixel hotspot\"},{\"address\":\"127.0.0.2\",\"name\":\"iPhone hotspot\"}]"), "each with its network's name: " + status.Body);

                // no choice = the first network, exactly as before 6.7
                ServerTests.Reply def = ServerTests.Call(rig.Server, "POST", "/api/v1/phone/pair", rig.LaptopCookie, true);
                Runner.True(def.Code == 200 && def.Body.Contains("https://127.0.0.1:") && def.Body.Contains("\"name\":\"Pixel hotspot\""), "no choice: the first network (" + def.Body + ")");

                // a choice = that network's address and name (the phone is named after ITS hotspot)
                ServerTests.Reply two = ServerTests.Call(rig.Server, "POST", "/api/v1/phone/pair?address=127.0.0.2", rig.LaptopCookie, true);
                Runner.True(two.Code == 200 && two.Body.Contains("https://127.0.0.2:") && two.Body.Contains("\"address\":\"127.0.0.2\"") && two.Body.Contains("\"name\":\"iPhone hotspot\""), "the second network is used when asked for (" + two.Body + ")");
                Runner.True(!two.Body.Contains("https://127.0.0.1:"), "and the QR code does not point at the first network");

                // an address that is not one of the laptop's doors is refused (a made-up or public address can never be put in a QR code)
                foreach (string bad in new[] { "8.8.8.8", "10.9.9.9", "127.0.0.3", "evil.example", "127.0.0.1%20" })
                    Runner.Equal(400, ServerTests.Call(rig.Server, "POST", "/api/v1/phone/pair?address=" + bad, rig.LaptopCookie, true).Code, "refused: " + bad);

                // a phone on each network is paired through its own code, then both work at once
                string link = Between(two.Body, "\"url\":\"", "\"").Replace("\\/", "/").Replace("\\u0026", "&");
                string iphone = rig.Phone.Claim(CodeOf(link), "iPhone hotspot");
                Runner.True(iphone != null, "the phone on the second network is paired");
                ServerTests.Reply again = ServerTests.Call(rig.Server, "POST", "/api/v1/phone/pair?address=127.0.0.1", rig.LaptopCookie, true);
                string link1 = Between(again.Body, "\"url\":\"", "\"").Replace("\\/", "/").Replace("\\u0026", "&");
                string pixel = rig.Phone.Claim(CodeOf(link1), "Pixel hotspot");
                Runner.True(pixel != null && rig.Phone.Devices.Count == 2, "the phone on the first network is paired too");

                List<string> wrong = new List<string>();
                Thread a = new Thread(() => Busy(rig, "127.0.0.1", pixel, AndroidUa, false, "Pixel hotspot", wrong));
                Thread b = new Thread(() => Busy(rig, "127.0.0.2", iphone, IPhoneUa, true, "iPhone hotspot", wrong));
                a.Start(); b.Start(); a.Join(); b.Join();
                Runner.True(wrong.Count == 0, "both networks answer their own phone at the same time: " + string.Join(" | ", wrong.ToArray()));

                // each phone reached its own door when it paired: nothing to reconnect
                Runner.True(!rig.Phone.NeedsReconnect(), "both phones know their doors: no reconnect hint");
                // both hotspots give the laptop NEW addresses (as they do): the hint names both new doors, and goes away once a phone reaches one
                rig.Doors = new List<string> { "127.0.0.3", "127.0.0.4" };
                string key;
                Runner.True(rig.Phone.NeedsReconnect(out key) && key == "127.0.0.3,127.0.0.4", "the hint names both new doors (" + key + ")");
                rig.Phone.NoteContact(iphone.Split('.')[0], "https://127.0.0.4:8766");
                Runner.True(!rig.Phone.NeedsReconnect(), "once a phone reached one of them the hint is gone");
            }
        }


        /// <summary>Each door of the laptop speaks TLS with a certificate made for ITS OWN address, from the same certificate authority the phone trusted once.</summary>
        public static void Test_Engine_EachDoorHasItsOwnCertificate_FromTheSameAuthority()
        {
            PhoneAccess a = new PhoneAccess(Runner.NewFolder("phone-tls"));
            X509Certificate2 ca = new X509Certificate2(a.CaCertificate);
            Dictionary<string, string> seen = new Dictionary<string, string>();
            TcpListener l1 = new TcpListener(IPAddress.Parse("127.0.0.1"), 0), l2 = new TcpListener(IPAddress.Parse("127.0.0.2"), 0);
            l1.Start(); l2.Start();
            try
            {
                foreach (TcpListener l in new[] { l1, l2 })
                {
                    TcpListener mine = l; string address = ((IPEndPoint)mine.LocalEndpoint).Address.ToString();
                    Thread t = new Thread(() =>
                    {
                        try { using (TcpClient c = mine.AcceptTcpClient()) using (SslStream ssl = new SslStream(c.GetStream(), false)) { ssl.AuthenticateAsServer(a.ServerCertificate(address), false, SslProtocols.None, false); ssl.WriteByte(1); ssl.Flush(); ssl.ReadByte(); } } catch { }
                    }) { IsBackground = true };
                    t.Start();
                    string got = null;
                    using (TcpClient c = new TcpClient(address, ((IPEndPoint)mine.LocalEndpoint).Port))
                    using (SslStream ssl = new SslStream(c.GetStream(), false, (snd, cert, chain, err) => { got = new X509Certificate2(cert).GetCertHashString() + "|" + new X509Certificate2(cert).Issuer + "|" + San(new X509Certificate2(cert)) + "|" + new X509Certificate2(cert).Verify(); return true; }))
                    {
                        ssl.AuthenticateAsClient(address);
                        ssl.ReadByte(); ssl.WriteByte(2); ssl.Flush();
                    }
                    t.Join(5000);
                    Runner.True(got != null, "the handshake on " + address + " worked");
                    seen[address] = got;
                }
            }
            finally { l1.Stop(); l2.Stop(); }
            string[] p1 = seen["127.0.0.1"].Split('|'), p2 = seen["127.0.0.2"].Split('|');
            Runner.True(p1[0] != p2[0], "each address has its own certificate");
            Runner.True(p1[1] == ca.Subject && p2[1] == ca.Subject, "both are signed by the one authority the phone trusted (" + p1[1] + ")");
            Runner.True(seen["127.0.0.1"].Contains("127.0.0.1") && !p1[2].Contains("127.0.0.2"), "door 1's certificate names only door 1's address (" + p1[2] + ")");
            Runner.True(seen["127.0.0.2"].Contains("127.0.0.2") && !p2[2].Contains("127.0.0.1"), "door 2's certificate names only door 2's address (" + p2[2] + ")");
            Runner.True(object.ReferenceEquals(a.ServerCertificate("127.0.0.1"), a.ServerCertificate("127.0.0.1")), "the certificate of a door is made once and kept");
        }

        private static string San(X509Certificate2 c) { foreach (X509Extension e in c.Extensions) if (e.Oid.Value == "2.5.29.17") return e.Format(false); return ""; }

        /// <summary>The pairing code in a link like https://10.0.0.5:8766/pair?c=CODE&n=Name.</summary>
        private static string CodeOf(string link) { string c = link.Substring(link.IndexOf("c=") + 2); int k = c.IndexOf('&'); return k < 0 ? c : c.Substring(0, k); }

        private static string Between(string s, string a, string b)
        {
            int i = s.IndexOf(a, StringComparison.Ordinal); if (i < 0) return "";
            i += a.Length; int j = s.IndexOf(b, i, StringComparison.Ordinal);
            return j < 0 ? "" : s.Substring(i, j - i);
        }
    }
}
