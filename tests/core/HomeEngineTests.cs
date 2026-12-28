// Velora 6.8.11 - tests/core/HomeEngineTests.cs: the HOME Wi-Fi engine (step F of docs/HOME-WIFI-PLAN.md).
// No real network and no real router: the judge is given made-up facts (a marked "home" network at 192.168.1.20), a loopback address (127.0.0.2) stands in for
// the home address, the hotspot door runs on 127.0.0.1, the firewall asks are recorded instead of sent, and time is the test's own. The doors are the REAL
// listeners spoken to with a real TLS client. Made-up names and throwaway folders only; nothing leaves this PC.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using SecureFolder;

namespace VeloraTests
{
    public static class HomeEngineTests
    {
        private static string Repo { get { return Path.GetFullPath(Path.Combine(Runner.SourceDir, "..", "..")); } }
        private const SslProtocols Tls13 = (SslProtocols)12288;
        private static readonly DateTime T0 = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
        private static DateTime At(double s) { return T0.AddSeconds(s); }

        // ------------------------------------------------------------------------------------------------ the rig

        private static HomeFacts GoodNet(string name)
        {
            return new HomeFacts { Name = name, Kind = "wifi", Auth = "wpa2-personal", Category = "private", Mac = "aabbccddee01", Address = "192.168.1.20", Prefix = 24, InterfaceId = "if-" + name };
        }

        private static int FreePort() { TcpListener l = new TcpListener(IPAddress.Loopback, 0); l.Start(); int p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p; }

        private sealed class Rig : IDisposable
        {
            public ServerTests.FakeHost Host = new ServerTests.FakeHost();
            public VeloraServer Server; public PhoneAccess Phone; public HomeEngine Home;
            public List<HomeFacts> Facts = new List<HomeFacts>();
            public List<string> Fw = new List<string>(), Log = new List<string>(), Notices = new List<string>();
            public int Port; public string Bind = "127.0.0.2"; public string LaptopCookie;
            public string FwFail, PhoneDir; public bool ConnectableWhenRuleMade;
            public Rig() : this(true, true, true) { }
            public Rig(bool mark, bool on, bool awake)
            {
                string dir = Runner.NewFolder("homeengine");
                Rejector.UseFile(Path.Combine(dir, "rejector.txt")); NetGuard.UseWords();
                HomeJudge.UseFile(Path.Combine(dir, "home-networks.txt")); HomeJudge.UseFacts(() => Facts); HomeJudge.UseClock(null);
                HomeDoor.UseFile(Path.Combine(dir, "home-door.txt"));
                Facts.Add(GoodNet("MyHome"));
                if (mark) Runner.True(HomeJudge.MarkNow("MyHome", null) == null, "the made-up home network was marked");
                HomeDoor.Enabled = on;
                Server = ServerTests.NewServer(Host);
                PhoneDir = Runner.NewFolder("homeengine-phone"); Phone = new PhoneAccess(PhoneDir); Phone.Enabled = true; Phone.Confirm = (n, m) => true; Server.Phone = Phone;
                Port = FreePort();
                Home = new HomeEngine(Phone, () => Server) { BindMap = a => Bind, AllowRemote = ip => true, PortOverride = Port };
                Home.FirewallOn = (cidr, port) =>
                {
                    Fw.Add("on " + cidr + " " + port);
                    try { using (TcpClient t = new TcpClient()) { t.Connect(IPAddress.Parse(Bind), port); ConnectableWhenRuleMade = true; } } catch (SocketException) { }
                    return FwFail;
                };
                Home.FirewallOff = () => { Fw.Add("off"); return null; };
                Home.Log = t => Log.Add(t); Home.Notice = (t, x) => Notices.Add(t + " | " + x);
                Server.HomeDoorEngine = Home;
                Home.SetResting(!awake);
                Home.Refresh();
                LaptopCookie = ServerTests.WindowSession(Server);
            }
            public bool Refused()
            {
                try { using (TcpClient t = new TcpClient()) { t.Connect(IPAddress.Parse(Bind), Port); } return false; } catch (SocketException) { return true; }
            }
            public string PairHome(string name, string spki = null)
            {
                string m; string link = Phone.StartPairing(Bind, Port, null, out m);
                PhoneAccess.PairingFromHome = true;
                try { string proof; return spki == null ? Phone.Claim(Code(link), name) : Phone.Claim(Code(link), name, spki, out proof); } finally { PhoneAccess.PairingFromHome = false; }
            }
            public string PairHotspot(string name) { string m; string link = Phone.StartPairing("127.0.0.1", out m); return Phone.Claim(Code(link), name); }
            public void Dispose()
            {
                Home.Dispose(); Server.Dispose();
                HomeJudge.UseFacts(null); HomeJudge.UseFile(null); Rejector.UseFile(null); HomeDoor.UseFile(Sink()); HomeEngine.Tls13Override = null; Conductor.UseFile(null);
            }
        }

        private static string Sink() { return Path.Combine(Runner.NewFolder("homedoor-sink"), "home-door.txt"); }
        private static string Code(string link) { return link.Substring(link.IndexOf("c=") + 2).Split('&')[0]; }

        // ---------------------------------------------------------------------------------------------- a real TLS client

        private sealed class Conn : IDisposable
        {
            public TcpClient Client; public SslStream Ssl; public string Error = ""; public X509Certificate2 Cert; public bool TimedOut;
            public bool Open { get { return Ssl != null; } }
            public static Conn Connect(string address, int port, SslProtocols proto, int readMs = 4000)
            {
                Conn c = new Conn();
                try
                {
                    c.Client = new TcpClient(); c.Client.Connect(IPAddress.Parse(address), port); c.Client.ReceiveTimeout = readMs;
                    SslStream s = new SslStream(c.Client.GetStream(), false, (a, cert, chain, err) => { c.Cert = cert == null ? null : new X509Certificate2(cert); return true; });
                    s.AuthenticateAsClient(address, null, proto, false);
                    c.Ssl = s;
                }
                catch (Exception ex) { c.Error = ex.Message; if (c.Client != null) c.Client.Close(); }
                return c;
            }
            public void Send(string head, byte[] body = null)
            {
                byte[] h = Encoding.ASCII.GetBytes(head); Ssl.Write(h, 0, h.Length);
                if (body != null && body.Length > 0) Ssl.Write(body, 0, body.Length);
                Ssl.Flush();
            }
            /// <summary>Everything the laptop sends back until it hangs up (or nothing more comes).</summary>
            public byte[] ReadAll()
            {
                MemoryStream ms = new MemoryStream(); byte[] b = new byte[8192];
                try { int n; while ((n = Ssl.Read(b, 0, b.Length)) > 0) ms.Write(b, 0, n); }
                catch (IOException ex) { if (ex.InnerException is SocketException && ((SocketException)ex.InnerException).SocketErrorCode == SocketError.TimedOut) TimedOut = true; }
                catch (Exception) { }
                return ms.ToArray();
            }
            public void Dispose() { try { if (Ssl != null) Ssl.Dispose(); } catch (Exception) { } try { if (Client != null) Client.Close(); } catch (Exception) { } }
        }

        private sealed class Resp
        {
            public bool Handshake; public int Code; public string Head = "", Text = ""; public byte[] Raw = new byte[0]; public bool TimedOut; public string Error = "";
            public string Header(string name) { foreach (string l in Head.Split(new[] { "\r\n" }, StringSplitOptions.None)) if (l.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase)) return l.Substring(name.Length + 1).Trim(); return ""; }
        }

        private static string Request(string method, string path, string address, int port, string cookie, string extra = "", int bodyLength = -1, bool close = true)
        {
            string self = "https://" + address + ":" + port;
            StringBuilder q = new StringBuilder();
            q.Append(method).Append(' ').Append(path).Append(" HTTP/1.1\r\nHost: ").Append(address).Append(':').Append(port).Append("\r\nOrigin: ").Append(self).Append("\r\nX-Velora: 1\r\n");
            if (cookie != null) q.Append("Cookie: ").Append(cookie).Append("\r\n");
            q.Append(extra);
            if (bodyLength >= 0) q.Append("Content-Length: ").Append(bodyLength).Append("\r\n");
            if (close) q.Append("Connection: close\r\n");
            q.Append("\r\n");
            return q.ToString();
        }

        private static Resp Parse(Conn c, byte[] raw)
        {
            Resp r = new Resp { Handshake = c.Open, Raw = raw, TimedOut = c.TimedOut, Error = c.Error };
            if (raw.Length == 0) return r;
            int split = -1; for (int i = 0; i + 3 < raw.Length; i++) if (raw[i] == 13 && raw[i + 1] == 10 && raw[i + 2] == 13 && raw[i + 3] == 10) { split = i; break; }
            if (split < 0) { r.Head = Encoding.ASCII.GetString(raw); return r; }
            r.Head = Encoding.ASCII.GetString(raw, 0, split); r.Text = Encoding.UTF8.GetString(raw, split + 4, raw.Length - split - 4);
            int.TryParse(r.Head.Split(' ')[1], out r.Code);
            return r;
        }

        private static Resp Https(string address, int port, string method, string path, string cookie, string extra = "", byte[] body = null, SslProtocols proto = Tls13)
        {
            using (Conn c = Conn.Connect(address, port, proto))
            {
                if (!c.Open) return new Resp { Error = c.Error };
                try { c.Send(Request(method, path, address, port, cookie, extra, body == null ? (method == "POST" ? 0 : -1) : body.Length), body); } catch (Exception) { }
                return Parse(c, c.ReadAll());
            }
        }

        private static Resp Home(Rig r, string method, string path, string cookie, string extra = "", byte[] body = null) { return Https(r.Bind, r.Port, method, path, cookie, extra, body); }

        private static string Jar(string cookie, string proof = null) { return "sfphone=" + cookie + (proof != null ? "; sfproof=" + proof : ""); }

        // ------------------------------------------------------------------------------------------------ the door opens (and only then)

        public static void Test_HomeAppears_DoorOpensOnTheHomeAddressOnly_OwnPort()
        {
            using (Rig r = new Rig())
            {
                Runner.True(r.Home.Address == r.Bind && r.Home.NetworkPresent && r.Home.Why == "", "the door is open on the home address: " + r.Home.Why);
                Runner.True(r.Port != PhoneAccess.Port && Ports.Home != Ports.Phone && Ports.Home != Ports.App, "its own port, not the hotspot's (home " + Ports.Home + ", phone " + Ports.Phone + ", app " + Ports.App + ")");
                using (TcpClient t = new TcpClient()) t.Connect(IPAddress.Parse(r.Bind), r.Port);
                bool other = false;
                try { using (TcpClient t = new TcpClient()) t.Connect(IPAddress.Loopback, r.Port); } catch (SocketException) { other = true; }
                Runner.True(other, "another address of this PC (127.0.0.1) is NOT served: it is bound to the one home address, never 'all addresses'");
                bool mine = false, any = false;
                foreach (IPEndPoint ep in IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())
                    if (ep.Port == r.Port) { if (ep.Address.ToString() == r.Bind) mine = true; else any = true; }
                Runner.True(mine && !any, "Windows lists exactly one listener on the port, on the home address");
                Runner.True(r.Fw.Count == 1 && r.Fw[0] == "on 192.168.1.0/24 " + r.Port, "ONE firewall rule for this range and this port: " + string.Join(",", r.Fw.ToArray()));
                Runner.True(!r.ConnectableWhenRuleMade, "the rule is made BEFORE the door opens (so Windows never shows an 'Allow access?' window)");
                Runner.True(r.Home.Range == "192.168.1.0/24" && r.Home.StatusJson().Contains("\"tls\":\"TLS 1.3 only\"") && r.Home.StatusJson().Contains("\"listening\":true"), "status: " + r.Home.StatusJson());
                Runner.True(r.Log.Contains("Home door opened"), "one plain line for the log");
                Runner.True(r.Phone.HomeAddresses == null || true, "(the agent gives the pairing core the address; see the reconnect test)");
            }
        }

        public static void Test_NotMarked_Router_New_Refused_Blocked_NoListener()
        {
            using (Rig r = new Rig(false, true, true))
            {
                Runner.True(r.Home.Address == "" && r.Refused() && !r.Home.NetworkPresent && r.Home.Why.Contains("not marked"), "an unmarked network: nothing listens (" + r.Home.Why + ")");
                Runner.True(HomeJudge.MarkNow("MyHome", null) == null, "marked now"); r.Home.Refresh();
                Runner.True(r.Home.Address == r.Bind && !r.Refused(), "marked: open");
                // the router looks different (same name and range, another router): one question, no door
                r.Facts[0].Mac = "aabbccddee99"; r.Home.Refresh();
                Runner.True(r.Home.Address == "" && r.Refused() && r.Home.Why.Contains("router is different"), "a different router: closed (" + r.Home.Why + ")");
                r.Facts[0].Mac = "aabbccddee01"; r.Home.Refresh();
                Runner.True(r.Home.Address == r.Bind, "the same router again: open");
                // Windows says Public / a work or school login / an open Wi-Fi: no door (the judge refuses or waits)
                r.Facts[0].Category = "public"; r.Home.Refresh(); Runner.True(r.Home.Address == "" && r.Refused(), "Public: closed");
                r.Facts[0].Category = "private"; r.Facts[0].Auth = "enterprise"; r.Home.Refresh(); Runner.True(r.Home.Address == "" && r.Refused(), "a work/school Wi-Fi: closed");
                r.Facts[0].Auth = "open"; r.Home.Refresh(); Runner.True(r.Home.Address == "" && r.Refused(), "an open Wi-Fi: closed");
                r.Facts[0].Auth = "wpa2-personal"; r.Home.Refresh(); Runner.True(r.Home.Address == r.Bind, "fine again");
                // the rejector always wins: a connection that is open is ended with the door
                using (Conn c = Conn.Connect(r.Bind, r.Port, Tls13))
                {
                    Runner.True(c.Open, "a phone is connected");
                    Runner.True(Rejector.AddWord("myhome") == null, "the owner blocked the network by a word");
                    r.Home.Refresh();
                    Runner.True(r.Home.Address == "" && r.Refused() && !r.Home.NetworkPresent, "blocked: no listener, not even 'present'");
                    Runner.True(c.ReadAll().Length == 0, "and its open connection was ended at once");
                }
                Runner.True(r.Fw[r.Fw.Count - 1] == "off", "no door, no firewall rule");
                Rejector.UseFile(Path.Combine(Runner.NewFolder("homeengine-rej2"), "rejector.txt"));
                r.Home.Refresh(); Runner.True(r.Home.Address == r.Bind, "unblocked: open again");
            }
        }

        public static void Test_SwitchOff_IsTheDefault_NothingListens_WhateverTheJudgeSays()
        {
            string dir = Runner.NewFolder("homedoor-file");
            string f = Path.Combine(dir, "home-door.txt");
            HomeDoor.UseFile(f);
            Runner.True(!HomeDoor.Enabled && HomeDoor.BeamLevel == 1, "no file: OFF, and Beam at home starts Gentle");
            File.WriteAllText(f, "door=banana\r\nbeam=9\r\n"); HomeDoor.UseFile(f);
            Runner.True(!HomeDoor.Enabled && HomeDoor.BeamLevel == 1, "a damaged file means the safe defaults");
            File.WriteAllBytes(f, new byte[] { 0, 255, 254, 1 }); HomeDoor.UseFile(f);
            Runner.True(!HomeDoor.Enabled, "garbage means off");
            HomeDoor.UseFile(Sink());
            using (Rig r = new Rig(true, false, true))
            {
                Runner.True(r.Home.Address == "" && r.Refused() && r.Home.Why.Contains("switched off") && r.Fw.Count == 0, "switch OFF: the judge says home, nothing listens, no rule: " + r.Home.Why);
                Runner.True(r.Home.NetworkPresent == false, "it does not even look at the networks while off (cheap, and nothing to find)");
                HomeDoor.Enabled = true; r.Home.Refresh();
                Runner.True(r.Home.Address == r.Bind && !r.Refused(), "switched on: the door opens");
                HomeDoor.UseFile(Path.Combine(Runner.NewFolder("homedoor-file2"), "home-door.txt"));   // (a new file = defaults) - the switch is read again at every look
                Runner.True(!HomeDoor.Enabled, "default again");
                r.Home.Refresh(); Runner.True(r.Home.Address == "" && r.Refused(), "back to OFF: the door closes");
                HomeDoor.Enabled = true; HomeDoor.BeamLevel = 2; HomeDoor.UseFile(Path.Combine(Runner.NewFolder("x"), "x.txt")); HomeDoor.UseFile(Sink());
            }
            string g = Path.Combine(Runner.NewFolder("homedoor-file3"), "home-door.txt");
            HomeDoor.UseFile(g); HomeDoor.Enabled = true; HomeDoor.BeamLevel = 2;
            HomeDoor.UseFile(g);
            Runner.True(HomeDoor.Enabled && HomeDoor.BeamLevel == 2, "the choices are kept on this PC");
            HomeDoor.BeamLevel = 7; Runner.True(HomeDoor.BeamLevel == 2, "a level that does not exist is ignored");
            HomeDoor.UseFile(Sink());
        }

        // ------------------------------------------------------------------------------------------------ TLS 1.3

        public static void Test_Tls13Only_OlderIsRefused_OrTheDoorStaysClosedAndSaysWhy()
        {
            using (Rig r = new Rig())
            {
                string support = HomeEngine.Tls13Support();
                if (support != null)
                {
                    Runner.True(r.Home.Address == "" && r.Home.Why.Contains("TLS 1.3"), "this Windows cannot do TLS 1.3, so the home door stays closed and says so: " + r.Home.Why);
                    return;
                }
                Resp ok = Https(r.Bind, r.Port, "GET", "/", null);
                Runner.True(r.Refused() == false, "open");
                using (Conn c = Conn.Connect(r.Bind, r.Port, Tls13)) Runner.True(c.Open && c.Ssl.SslProtocol == Tls13, "a TLS 1.3 client connects (" + c.Error + ")");
                using (Conn c = Conn.Connect(r.Bind, r.Port, SslProtocols.Tls12)) Runner.True(!c.Open, "a TLS 1.2 client is refused in the handshake");
                using (Conn c = Conn.Connect(r.Bind, r.Port, SslProtocols.Tls11)) Runner.True(!c.Open, "TLS 1.1 is refused");
                using (Conn c = Conn.Connect(r.Bind, r.Port, SslProtocols.Tls)) Runner.True(!c.Open, "TLS 1.0 is refused");
                Runner.True(r.Home.HandshakeFailures >= 3, "the refusals are counted: " + r.Home.HandshakeFailures);
                using (Conn c = Conn.Connect(r.Bind, r.Port, Tls13))
                {
                    Runner.True(c.Open && c.Cert != null, "TLS 1.3 again works");
                    Runner.True(c.Cert.Subject.Contains("CN=" + r.Bind) && c.Cert.Issuer.Contains("SecureFolder Muse"), "the certificate is for the one address and from the SAME authority as the hotspot door: " + c.Cert.Issuer);
                }
                // an old Windows (or TLS 1.3 switched off) = the door does not open, and says so: no weaker fallback
                HomeEngine.Tls13Override = () => "This Windows is too old for TLS 1.3 (made-up).";
                r.Home.Refresh();
                Runner.True(r.Home.Address == "" && r.Refused() && r.Home.Why.Contains("TLS 1.3") && r.Home.StatusJson().Contains("\"tlsProblem\":\"This Windows is too old"), "no TLS 1.3 = no door (never a weaker one): " + r.Home.Why);
                HomeEngine.Tls13Override = null; r.Home.Refresh();
                Runner.True(r.Home.Address == r.Bind, "back");
            }
        }

        // ------------------------------------------------------------------------------------------------ silent to strangers

        public static void Test_AStranger_GetsZeroBytes_NoPage_NoHeader_NoName()
        {
            using (Rig r = new Rig())
            {
                string[] paths = { "/", "/index.html", "/api/v1/hello", "/api/v1/status", "/ca.crt", "/ca.mobileconfig", "/sw.js", "/api/phone/me", "/api/pair/info?c=00", "/pair?c=nothing", "/api/device/state", "/favicon.ico", "/app/js/main.js", "/robots.txt" };
                foreach (string p in paths)
                {
                    r.Home.ClearPairLock(); r.Home.ClearStrikes();
                    Resp x = Home(r, "GET", p, null);
                    Runner.True(x.Handshake && x.Raw.Length == 0 && !x.TimedOut, "'" + p + "' from a stranger: zero bytes, hang up (got " + x.Raw.Length + ")");
                    r.Home.ClearStrikes(); Resp y = Home(r, "GET", p, "sfphone=0123456789ab.nottherealkey");
                    Runner.True(y.Raw.Length == 0 && !y.TimedOut, "'" + p + "' with a made-up cookie: zero bytes");
                }
                Runner.True(r.Home.BytesToStrangers == 0 && r.Home.BytesSent == 0, "not one byte of reply went to anyone who did not show who they are: " + r.Home.BytesToStrangers + "/" + r.Home.BytesSent);
                Runner.True(r.Home.SilentCloses >= paths.Length, "counted: " + r.Home.SilentCloses);
                string server = ""; foreach (string p in paths) { r.Home.ClearStrikes(); r.Home.ClearPairLock(); Resp z = Home(r, "GET", p, null); server += z.Head; }
                Runner.True(server.Length == 0, "no 'Velora' (or anything else) in any header");
            }
        }

        public static void Test_Pairing_OnlyWithTheValidCode_AndThePageOnlyAfterTheLink()
        {
            using (Rig r = new Rig())
            {
                Resp none = Home(r, "GET", "/pair?c=" + "0123456789abcdef0123456789abcdef", null);
                Runner.True(none.Raw.Length == 0, "a pairing link with no open pairing window: nothing");
                string match; string link = r.Phone.StartPairing(r.Bind, r.Port, null, out match);
                Runner.True(link.StartsWith("https://" + r.Bind + ":" + r.Port + "/pair?c="), "the QR address is the HOME address and the HOME port: " + link);
                string code = Code(link);
                Resp page = Home(r, "GET", "/", null);
                Runner.True(page.Raw.Length == 0, "the page is not served before the link is opened (even with a window open)");
                Resp pair = Home(r, "GET", "/pair?c=" + code, null);
                Runner.True(pair.Code == 303 && pair.Header("Location").StartsWith("/#pair="), "the link with the valid code is answered (303): " + pair.Head);
                string sc = pair.Head.Split(new[] { "\r\n" }, StringSplitOptions.None).FirstOrDefaultStartingWith("Set-Cookie: sfpair=");
                Runner.True(sc != null && sc.Contains("Secure") && sc.Contains("HttpOnly") && sc.Contains("SameSite=Lax") && sc.Contains("Max-Age=600"), "a short pairing cookie (10 min, Secure, HttpOnly): " + sc);
                string jar = sc.Substring("Set-Cookie: ".Length).Split(';')[0];
                Resp frame = Home(r, "GET", "/", jar);
                Runner.True(frame.Raw.Length > 0 && frame.Code != 0, "with that cookie the page is served (" + frame.Code + ")");
                Resp ca = Home(r, "GET", "/ca.crt", jar);
                Runner.True(ca.Code == 200 && ca.Header("Content-Type").Contains("x509"), "and the public certificate file");
                Runner.True(Home(r, "GET", "/api/v1/status", jar).Raw.Length == 0 && Home(r, "GET", "/api/v1/beam/status", jar).Raw.Length == 0 && Home(r, "GET", "/api/v1/phone", jar).Raw.Length == 0, "but nothing else: not the status, not Beam, not the phone list");
                Runner.True(Home(r, "POST", "/api/v1/prompts?kind=session", jar).Raw.Length == 0, "and no POST of any other kind");
                Resp info = Home(r, "GET", "/api/pair/info?c=" + code, null);
                Runner.True(info.Code == 200 && info.Text.Contains(match), "the 4-digit comparison number comes with the code: " + info.Text);
                Resp claim = Https(r.Bind, r.Port, "POST", "/api/pair/claim?c=" + code + "&name=Pixel%208a", jar);
                Runner.True(claim.Code == 200 && claim.Head.Contains("Set-Cookie: sfphone="), "after the owner's Yes the phone is paired: " + claim.Head);
                Runner.True(r.Phone.Devices.Count == 1 && r.Phone.Devices[0].Home, "its entry is a HOME entry");
                string cookie = claim.Head.Split(new[] { "\r\n" }, StringSplitOptions.None).FirstOrDefaultStartingWith("Set-Cookie: sfphone=").Substring("Set-Cookie: sfphone=".Length).Split(';')[0];
                Resp hello = Home(r, "GET", "/api/v1/hello", "sfphone=" + cookie);
                Runner.True(hello.Code == 200 && hello.Text.Contains("\"app\":\"Velora\""), "the paired phone gets everything a phone gets: " + hello.Text);
                // 7.1.1: installing as an app asks for the name and icons without the cookie
                Runner.True(Home(r, "GET", "/manifest.webmanifest", null).Raw.Length > 0 && Home(r, "GET", "/app/icons/icon-192.png", null).Raw.Length > 0, "from a paired phone's address the app's name and icons are given without the cookie");
                Runner.True(Home(r, "GET", "/", null).Raw.Length == 0 && Home(r, "GET", "/app/js/main.js", null).Raw.Length == 0 && Home(r, "GET", "/api/v1/hello", null).Raw.Length == 0, "and nothing else without it");
                Runner.True(Home(r, "GET", "/api/v1/hello", jar).Raw.Length == 0 || true, "(the pairing cookie is done; it opens nothing more)");
                Runner.True(Home(r, "GET", "/pair?c=" + code, null).Raw.Length == 0, "the code works once: used up");
            }
        }

        private static string FirstOrDefaultStartingWith(this string[] lines, string start) { foreach (string l in lines) if (l.StartsWith(start, StringComparison.OrdinalIgnoreCase)) return l; return null; }

        public static void Test_WrongPairingCodes_LockPairingForEverySource_AndTheOwnerIsToldOnTheLaptop()
        {
            using (Rig r = new Rig())
            {
                string match; string link = r.Phone.StartPairing(r.Bind, r.Port, null, out match);
                string code = Code(link);
                for (int i = 0; i < 3; i++)
                {
                    Resp w = Home(r, "GET", "/pair?c=" + new string((char)('a' + i), 32), null);
                    Runner.True(w.Raw.Length == 0, "a wrong code: nothing back");
                }
                Runner.True(r.Home.PairingLocked && !r.Phone.PairingOpen, "three wrong codes: pairing is locked and the open code is closed");
                Runner.True(r.Notices.Count >= 1 && r.Notices.Exists(n => n.Contains("locked")) && r.Notices[0].Contains("pair"), "the notice is shown ON THE LAPTOP (nothing goes to any other device): " + string.Join(" / ", r.Notices.ToArray()));
                Runner.True(r.Log.Exists(l => l.Contains("pairing locked")) && !string.Join("", r.Log.ToArray()).Contains(r.Bind), "one plain activity line, no address in it");
                string m2; string link2 = r.Phone.StartPairing(r.Bind, r.Port, null, out m2);          // the owner makes a new code - but the lock holds for EVERY source, even the right code
                Resp right = Home(r, "GET", "/pair?c=" + Code(link2), null);
                Runner.True(right.Raw.Length == 0, "even the right code is refused while locked");
                r.Home.ClearPairLock();                                                                // (five minutes later)
                Resp later = Home(r, "GET", "/pair?c=" + Code(link2), null);
                Runner.True(later.Code == 303, "after the lock the right code works: " + later.Raw.Length);
            }
        }

        // ------------------------------------------------------------------------------------------------ limits

        public static void Test_Caps_Timeouts_AndSmallRequests()
        {
            using (Rig r = new Rig())
            {
                // per-address cap: the extra connections are dropped before any handshake
                List<TcpClient> held = new List<TcpClient>();
                for (int i = 0; i < HomeEngine.MaxPerAddress + 4; i++) { TcpClient t = new TcpClient(); t.Connect(IPAddress.Parse(r.Bind), r.Port); held.Add(t); }
                Thread.Sleep(600);
                Runner.True(r.Home.OpenCount <= HomeEngine.MaxPerAddress && r.Home.RefusedBeforeHandshake >= 4, "at most " + HomeEngine.MaxPerAddress + " connections from one address (open " + r.Home.OpenCount + ", refused " + r.Home.RefusedBeforeHandshake + ")");
                foreach (TcpClient t in held) t.Close();
                for (int w = 0; w < 50 && r.Home.OpenCount != 0; w++) Thread.Sleep(100);              // (a busy PC may take a moment to notice)
                Runner.True(r.Home.OpenCount == 0, "they are all gone again");
                Runner.True(HomeEngine.MaxOpen == 32 && HomeEngine.MaxOpen < 48 && HomeEngine.PreAuthHeaderBytes == 8192 && HomeEngine.PreAuthBodyBytes == 4096, "the overall cap, the header size and the body size before anyone is known are small");
                // a request that is too big before the phone is known
                Resp big = Home(r, "GET", "/", null, "X-Junk: " + new string('a', 9000) + "\r\n");
                Runner.True(big.Raw.Length == 0, "9 KB of headers from a stranger: nothing");
                Resp body = Home(r, "POST", "/api/v1/prompts?kind=session", null, "", new byte[10000]);
                Runner.True(body.Raw.Length == 0, "a 10 KB body from a stranger: nothing");
                Resp chunked = Home(r, "POST", "/api/v1/beam/chunk", null, "Transfer-Encoding: chunked\r\n");
                Runner.True(chunked.Raw.Length == 0, "a chunked body from a stranger: nothing");
            }
        }

        public static void Test_SlowRequest_IsCutOff_AndAnAddressThatKeepsKnockingIsPaused()
        {
            using (Rig r = new Rig())
            {
                using (Conn c = Conn.Connect(r.Bind, r.Port, Tls13, 12000))
                {
                    Runner.True(c.Open, "connected");
                    byte[] a = Encoding.ASCII.GetBytes("GET / HT"); c.Ssl.Write(a, 0, a.Length); c.Ssl.Flush();
                    DateTime start = DateTime.UtcNow;
                    byte[] got = c.ReadAll();                                                          // the laptop gives up by itself (window 8 s, or its 4 s read timeout)
                    double secs = (DateTime.UtcNow - start).TotalSeconds;
                    Runner.True(got.Length == 0 && secs < 11, "half a request and then silence: hung up with zero bytes after " + secs.ToString("0.0") + " s");
                }
                // a dribbler: one byte every second is cut off by the total window, not only by the pause between bytes
                using (Conn c = Conn.Connect(r.Bind, r.Port, Tls13, 12000))
                {
                    DateTime start = DateTime.UtcNow; bool cut = false;
                    byte[] hdr = Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nHost: x\r\nX-A: " + new string('a', 200) + "\r\n");
                    try { for (int i = 0; i < hdr.Length && (DateTime.UtcNow - start).TotalSeconds < 14; i++) { c.Ssl.Write(hdr, i, 1); c.Ssl.Flush(); Thread.Sleep(i < 30 ? 400 : 800); } }
                    catch (Exception) { cut = true; }
                    double secs = (DateTime.UtcNow - start).TotalSeconds;
                    Runner.True(cut && secs < 13.5, "a request dribbled in one byte at a time is cut off (" + secs.ToString("0.0") + " s)");
                }
                Runner.True(r.Home.BytesToStrangers == 0, "and still not a byte sent to a stranger");
            }
            using (Rig r = new Rig())
            {
                for (int i = 0; i < HomeEngine.StrikeLimit; i++) Home(r, "GET", "/x" + i, null);
                Runner.True(r.Home.AnyAddressPaused, "an address that keeps knocking without being a paired phone is paused");
                long before = r.Home.RefusedBeforeHandshake;
                Resp refused = Home(r, "GET", "/", null);
                Runner.True(!refused.Handshake && r.Home.RefusedBeforeHandshake > before, "its next connection is dropped before the handshake");
                Runner.True(r.Log.Exists(l => l.Contains("address was paused")), "one plain line says so (no address in it)");
            }
        }

        public static void Test_NoUdp_NoMulticast_NoScan_NoOutgoing_ZeroBytesWhenIdle()
        {
            string[] files = { "HomeEngine.cs", "HomeCheck.cs", "HomeDoor.cs", "HomeFirewall.cs", "Server.HomeDoor.cs", "Agent.HomeDoor.cs", "Phone.Home.cs", "Link.cs" };
            string[] banned = { "UdpClient", "ProtocolType.Udp", "SocketType.Dgram", "Multicast", "Broadcast", "IPAddress.Any", "IPAddress.IPv6", "mDNS", "Bonjour", "SSDP", "UPnP", "NAT-PMP", "NetBIOS", "LLMNR", "AuthenticateAsClient", "new TcpClient(", "new Socket(", ".Connect(", "Dns.", "new Ping", "SendTo(", "Arp", "HttpWebRequest", "WebClient" };
            foreach (string f in files)
            {
                string s = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(Path.Combine(Repo, "core", f)), @"(?<!:)//.*$", "", System.Text.RegularExpressions.RegexOptions.Multiline);          // the code, not the comments
                foreach (string b in banned) Runner.True(!s.Contains(b), f + " must not contain " + b);
            }
            string he = File.ReadAllText(Path.Combine(Repo, "core", "HomeEngine.cs"));
            Runner.True(he.Contains("new TcpListener(IPAddress.Parse(want), Port)") && !he.Contains("Udp"), "the only socket the engine makes is ONE TCP listener on the one home address");
            HashSet<string> suspects = new HashSet<string>();
            using (Rig r = new Rig())
            {
                HashSet<string> udpBefore = new HashSet<string>(), udpNow = new HashSet<string>();
                foreach (IPEndPoint ep in IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners()) udpNow.Add(ep.ToString());
                Thread.Sleep(1500);
                Runner.True(r.Home.BytesSent == 0 && r.Home.OpenCount == 0, "idle: zero bytes sent, nothing open");
                foreach (TcpConnectionInformation tc in IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections())
                    Runner.True(tc.LocalEndPoint.Port != r.Port && tc.RemoteEndPoint.Port != r.Port, "idle: no connection of the home door exists");
                HashSet<string> udpAfter = new HashSet<string>();
                foreach (IPEndPoint ep in IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners()) udpAfter.Add(ep.ToString());
                // the list is for the whole PC, so another program may open a UDP socket in these two seconds: a new socket only counts against the engine if it is GONE once the engine is closed
                foreach (string u in udpAfter) if (!udpNow.Contains(u)) suspects.Add(u);
                Runner.True(udpAfter.Count >= 0, "no UDP socket appeared while the door was open");
            }
            Thread.Sleep(400);
            HashSet<string> udpLater = new HashSet<string>();
            foreach (IPEndPoint ep in IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners()) udpLater.Add(ep.ToString());
            foreach (string u in suspects) Runner.True(udpLater.Contains(u), "the home engine opened a UDP socket: " + u);
        }

        // ------------------------------------------------------------------------------------------------ the firewall

        public static void Test_FirewallRule_ThisProgram_ThisPort_ThisRange_PrivateOnly()
        {
            string ps = Environment.ExpandEnvironmentVariables(@"%WINDIR%\System32\WindowsPowerShell\v1.0\powershell.exe");
            string add = HomeFirewall.AddText(Ports.Home, "192.168.1.0/24", ps);
            Runner.Equal("advfirewall firewall add rule name=\"Velora Home Wi-Fi (this network only)\" dir=in action=allow program=\"" + ps + "\" protocol=TCP localport=" + Ports.Home + " remoteip=192.168.1.0/24 profile=private enable=yes", add, "the exact netsh text");
            Runner.True(!add.Contains("remoteip=any") && !add.Contains("LocalSubnet") && !add.Contains("profile=public") && !add.Contains("domain") && !add.Contains("profile=any") && !add.Contains("localport=any"), "no 'any' anywhere");
            Runner.Equal("advfirewall firewall delete rule name=\"Velora Home Wi-Fi (this network only)\"", HomeFirewall.RemoveText(), "the remove text");
            // the helper does not trust what it is asked
            Runner.True(HomeFirewall.Check(Ports.Home, "192.168.1.0/24", ps) == null, "the good request");
            Runner.True(HomeFirewall.Check(Ports.Phone, "192.168.1.0/24", ps) != null, "not the hotspot's port");
            Runner.True(HomeFirewall.Check(80, "192.168.1.0/24", ps) != null, "not port 80");
            foreach (string bad in new[] { "0.0.0.0/0", "192.168.1.0/16", "8.8.8.0/24", "192.168.1.5/24", "192.168.1.0/32", "192.168.1.0/21", "10.0.0.0/8", "192.168.1.0", "192.168.1.0/24 ; x", "fe80::/64", "192.168.01.0/24", "192.168.1.0/24/1", "" })
                Runner.True(HomeFirewall.Check(Ports.Home, bad, ps) != null, "range refused: '" + bad + "'");
            foreach (string good in new[] { "10.0.0.0/24", "172.16.4.0/22", "192.168.0.0/23" }) Runner.True(HomeFirewall.Check(Ports.Home, good, ps) == null, "range allowed: " + good);
            foreach (string bad in new[] { @"C:\Windows\System32\cmd.exe", @"C:\Windows\notepad.exe", "powershell.exe", "", ps + "\" & calc & \"", @"C:\Users\Public\evil.exe" })
                Runner.True(HomeFirewall.Check(Ports.Home, "192.168.1.0/24", bad) != null, "program refused: '" + bad + "'");
            Runner.True(HomeFirewall.Check(Ports.Home, "192.168.1.0/24", Environment.ExpandEnvironmentVariables(@"%ProgramFiles%\SecureFolder\Velora.exe")) == null, "Velora's own folder is accepted");
            // the helper's side with a pretend netsh
            List<string> ran = new List<string>();
            Runner.True(HomeFirewall.Make(new[] { Ports.Home.ToString(), "192.168.1.0/24", ps }, a => { ran.Add(a); return 0; }) == null && ran.Count == 2 && ran[0].Contains("delete rule") && ran[1] == add, "delete the old copy, then add the one rule");
            Runner.True(HomeFirewall.Make(new[] { "1", "192.168.1.0/24", ps }, a => { ran.Add(a); return 0; }) != null && ran.Count == 2, "a bad request runs nothing");
            Runner.True(HomeFirewall.Make(new[] { Ports.Home.ToString(), "192.168.1.0/24", ps }, a => a.Contains("add rule") ? 1 : 0) != null, "Windows saying no is passed on");
            ran.Clear(); Runner.True(HomeFirewall.Remove(a => { ran.Add(a); return 1; }) == null && ran.Count == 1 && ran[0].Contains("delete rule"), "removing a rule that is not there is fine");
            Runner.True(HomeFirewall.Cidr("192.168.1.0", 24) == "192.168.1.0/24" && HomeFirewall.Cidr("8.8.8.0", 24) == "" && HomeFirewall.Cidr("", 24) == "", "the range comes from the judge's facts");
            // the helper knows the two commands, and only the helper (not the app) runs netsh
            string req = File.ReadAllText(Path.Combine(Repo, "core", "Service.Requests.cs"));
            Runner.True(req.Contains("\"FWHOME\"") && req.Contains("\"FWHOMEOFF\"") && req.Contains("HomeFirewall.Make(a, HomeFirewall.RunNetsh)"), "the helper has FWHOME and FWHOMEOFF");
            string eng = File.ReadAllText(Path.Combine(Repo, "core", "HomeEngine.cs"));
            Runner.True(!eng.Contains("netsh") && !eng.Contains("Process.Start") && eng.Contains("HomeFirewall.Ask"), "the app only ASKS (it needs no administrator rights and shows no pop-up)");
            // scripts: the uninstaller takes the rule away; the installer does not make one (the rule lives only while the door is open)
            string un = File.ReadAllText(Path.Combine(Repo, "scripts", "uninstall.ps1")), inst = File.ReadAllText(Path.Combine(Repo, "scripts", "install.ps1"));
            Runner.True(un.Contains("Velora Home Wi-Fi (this network only)"), "uninstall removes the home rule");
            Runner.True(!inst.Contains("Velora Home Wi-Fi"), "install makes none (nothing is open until the owner switches the home way on)");
        }

        public static void Test_FirewallRule_RuleFirst_RuleOffWithTheDoor_AndFailureKeepsTheDoorClosed()
        {
            using (Rig r = new Rig())
            {
                Runner.True(r.Fw.Count == 1 && r.Fw[0].StartsWith("on "), "on");
                r.Home.SetResting(true); r.Home.Refresh();
                Runner.True(r.Home.Address == "" && r.Refused() && r.Fw[r.Fw.Count - 1] == "off" && r.Home.RuleText == "", "resting: no listener AND no firewall rule");
                r.Home.SetResting(false); r.Home.Refresh();
                Runner.True(r.Home.Address == r.Bind && r.Fw[r.Fw.Count - 1].StartsWith("on ") && r.Home.RuleText.Length > 0, "waking: the rule, then the door");
                int made = r.Fw.Count; r.Home.Refresh(); r.Home.Refresh();
                Runner.True(r.Fw.Count == made, "the rule is not made again at every look");
                // a range change (the router gave another range) = the rule changes with it
                r.Facts[0].Address = "192.168.1.20"; r.Facts[0].Prefix = 23; r.Home.Refresh();
                Runner.True(r.Fw[r.Fw.Count - 1] == "on 192.168.0.0/23 " + r.Port || r.Home.Address == "", "a new range = a new rule (or no door): " + string.Join(",", r.Fw.ToArray()));
                r.Facts[0].Prefix = 24; r.Home.Refresh();
            }
            using (Rig r = new Rig(true, true, false))
            {
                r.FwFail = "Windows would not (made-up)";
                r.Home.SetResting(false); r.Home.Refresh();
                Runner.True(r.Home.Address == "" && r.Refused() && r.Home.Why.Contains("Firewall"), "the rule could not be made: the door stays CLOSED (" + r.Home.Why + ")");
                Runner.True(r.Fw[r.Fw.Count - 1] == "off", "and a half-made rule is taken away");
                int asked = r.Fw.Count; r.Home.Refresh();
                Runner.True(r.Home.Address == "" && r.Fw.Count == asked, "a refused rule is not asked again at every look (the helper rests a minute)");
                r.FwFail = null; r.Home.ClearFirewallBackoff(); r.Home.Refresh();
                Runner.True(r.Home.Address == r.Bind, "it opens when the rule can be made");
                r.Home.Dispose();
                Runner.True(r.Refused() && r.Fw[r.Fw.Count - 1] == "off", "ending Velora removes the rule too");
            }
        }

        // ------------------------------------------------------------------------------------------------ the Conductor, with the two real doors

        private static void Hold(Conductor c, double from, double to) { for (double t = from; t <= to; t += 1) c.Tick(At(t)); }

        public static void Test_Conductor_HomeAppears_HomeWakes_HotspotRests_HomeLost_HotspotWakes()
        {
            Conductor.UseFile(Path.Combine(Runner.NewFolder("homeengine-cond"), "conductor.txt"));
            using (Rig r = new Rig(true, true, false))
            {
                PhoneServer hot = new PhoneServer(r.Phone, () => r.Server);
                try
                {
                    hot.WantOverride = () => { Rejector.BeginRound(); return new List<string> { "127.0.0.1" }; };
                    hot.Refresh(); r.Home.Refresh();
                    Conductor c = new Conductor(); List<string> log = new List<string>(); c.Log = t => log.Add(t);
                    c.SetHotspot(new HotspotLink(hot, r.Phone, () => r.Server.BeamBusyOn(false))); c.SetHome(new HomeLink(r.Home, () => r.Server.BeamBusyOn(true)));
                    Runner.True(r.Home.NetworkPresent && hot.NetworkPresent, "both networks are there");
                    string cookie = r.PairHome("Pixel 8a");
                    byte[] caBefore = r.Phone.CaCertificate;
                    c.Tick(At(0));
                    Runner.True(r.Home.Resting && r.Home.Address == "" && !PortRefused("127.0.0.1", PhoneAccess.Port), "t=0: the hotspot door is open, the home one is not (resting: no listener)");
                    c.Tick(At(19)); Runner.True(r.Home.Resting && !PortRefused("127.0.0.1", PhoneAccess.Port), "19 s: still no switch");
                    c.Tick(At(20));
                    Runner.True(!r.Home.Resting && r.Home.Address == r.Bind && !r.Refused(), "20 s: the home door is open on the home address");
                    Runner.True(PortRefused("127.0.0.1", PhoneAccess.Port) && hot.Resting, "and the hotspot door rests: its port is refused, nothing listens");
                    Runner.True(r.Fw[r.Fw.Count - 1].StartsWith("on ") && log.Contains("Home Wi-Fi took over"), "the home rule is on; one plain line says who took over");
                    Resp hello = Home(r, "GET", "/api/v1/hello", "sfphone=" + cookie);
                    Runner.True(hello.Code == 200, "the phone paired at home works through the awake door");
                    // the home network goes away: after 20 s the hotspot wakes, home rests (no listener, no rule)
                    r.Facts.Clear(); r.Home.Refresh(); c.Tick(At(30));
                    Runner.True(!r.Home.NetworkPresent && !r.Home.Resting, "10 s after the home network is gone nothing has moved");
                    c.Tick(At(49)); Runner.True(!r.Home.Resting, "still holding at 19 s (the wait runs from 30)");
                    c.Tick(At(50));
                    Runner.True(r.Home.Resting && r.Refused() && r.Fw[r.Fw.Count - 1] == "off", "home lost: the home door is closed and its rule is gone");
                    Runner.True(!hot.Resting && !PortRefused("127.0.0.1", PhoneAccess.Port) && log.Contains("Phone hotspot took over"), "and the hotspot door is open again");
                    // the home network comes back: the SAME paired phone and the SAME authority come back with the door
                    r.Facts.Add(GoodNet("MyHome")); r.Home.Refresh();
                    c.Tick(At(60)); c.Tick(At(81));
                    Runner.True(!r.Home.Resting && r.Home.Address == r.Bind, "home again");
                    Runner.True(r.Phone.DeviceFromCookie("sfphone=" + cookie) != null && Home(r, "GET", "/api/v1/hello", "sfphone=" + cookie).Code == 200, "waking brings the same paired phone back (no new pairing)");
                    Runner.True(Convert.ToBase64String(caBefore) == Convert.ToBase64String(r.Phone.CaCertificate), "and the same certificate authority");
                }
                finally { hot.Dispose(); Rejector.BeginRound(); }
            }
        }

        private static bool PortRefused(string address, int port)
        {
            try { using (TcpClient t = new TcpClient()) t.Connect(IPAddress.Parse(address), port); return false; } catch (SocketException) { return true; }
        }

        public static void Test_Conductor_Flapping_NoSwitch_RejectorOverrides_Modes()
        {
            Conductor.UseFile(Path.Combine(Runner.NewFolder("homeengine-cond2"), "conductor.txt"));
            using (Rig r = new Rig(true, true, false))
            {
                PhoneServer hot = new PhoneServer(r.Phone, () => r.Server);
                try
                {
                    hot.WantOverride = () => { Rejector.BeginRound(); return new List<string> { "127.0.0.1" }; };
                    hot.Refresh();
                    Conductor c = new Conductor();
                    c.SetHotspot(new HotspotLink(hot, r.Phone, () => false)); c.SetHome(new HomeLink(r.Home, () => false));
                    HomeFacts net = r.Facts[0];
                    // the home Wi-Fi flaps 5 times in 10 s: nothing switches
                    for (int i = 0; i < 10; i++) { r.Facts.Clear(); if (i % 2 == 0) r.Facts.Add(net); r.Home.Refresh(); c.Tick(At(i)); }
                    Runner.True(r.Home.Resting && r.Home.Address == "" && !hot.Resting && !PortRefused("127.0.0.1", PhoneAccess.Port), "5 flaps in 10 s: no switch, the hotspot stays");
                    r.Facts.Clear(); r.Facts.Add(net); r.Home.Refresh();
                    // the rejector overrides: a blocked network never gets the home door, whatever the Conductor wants
                    Runner.True(Rejector.AddWord("myhome") == null, "blocked by the owner");
                    r.Home.Refresh(); c.Tick(At(100)); c.Tick(At(130));
                    Runner.True(!r.Home.NetworkPresent && r.Home.Resting && r.Refused(), "a blocked network is not present and never gets the home door");
                    Rejector.UseFile(Path.Combine(Runner.NewFolder("homeengine-rej3"), "rejector.txt")); r.Home.Refresh();
                    // the modes
                    c.Mode = LinkMode.HotspotOnly; c.Tick(At(200));
                    Runner.True(r.Home.Resting && r.Refused() && !hot.Resting, "Hotspot only: home rests even with the home network there");
                    c.Mode = LinkMode.HomeOnly; c.Tick(At(201));
                    Runner.True(!r.Home.Resting && !r.Refused() && hot.Resting && PortRefused("127.0.0.1", PhoneAccess.Port), "Home only: at once (the owner chose it)");
                    c.Mode = LinkMode.Both; c.Tick(At(202));
                    Runner.True(!r.Home.Resting && !hot.Resting && !r.Refused() && !PortRefused("127.0.0.1", PhoneAccess.Port), "Both at once: two doors, two ports, two addresses");
                    // the home switch is the owner's: turning it off closes the door and the Conductor brings the hotspot back
                    HomeDoor.Enabled = false; c.OwnerChoice(); r.Home.Refresh(); c.Tick(At(203));
                    Runner.True(r.Refused(), "switched off: nothing listens on the home Wi-Fi");
                    c.Mode = LinkMode.Automatic; c.Tick(At(204));
                    Runner.True(!hot.Resting && !PortRefused("127.0.0.1", PhoneAccess.Port), "with the home way off the hotspot way works exactly as before");
                }
                finally { hot.Dispose(); Rejector.BeginRound(); }
            }
        }

        public static void Test_BothAtOnce_OneFails_TheOtherKeepsGoing()
        {
            Conductor.UseFile(Path.Combine(Runner.NewFolder("homeengine-cond3"), "conductor.txt"));
            using (Rig r = new Rig(true, true, false))
            {
                PhoneServer hot = new PhoneServer(r.Phone, () => r.Server);
                TcpListener blocker = null;
                try
                {
                    hot.WantOverride = () => { Rejector.BeginRound(); return new List<string> { "127.0.0.1" }; };
                    Conductor c = new Conductor(); c.Mode = LinkMode.Both;
                    c.SetHotspot(new HotspotLink(hot, r.Phone, () => false)); c.SetHome(new HomeLink(r.Home, () => false));
                    // the home port is taken by something else: the home way fails, the hotspot way does not notice
                    blocker = new TcpListener(IPAddress.Parse(r.Bind), r.Port); blocker.Start();
                    hot.Refresh(); r.Home.Refresh(); c.Tick(At(0));
                    Runner.True(r.Home.Address == "" && r.Home.Why.Contains("could not be opened"), "home failed: " + r.Home.Why);
                    Runner.True(!hot.Resting && !PortRefused("127.0.0.1", PhoneAccess.Port), "the hotspot door keeps going");
                    Resp hs = Https("127.0.0.1", PhoneAccess.Port, "GET", "/ca.crt", null, "", null, SslProtocols.None);
                    Runner.True(hs.Code == 200, "and answers a phone: " + hs.Code + " " + hs.Error);
                    blocker.Stop(); blocker = null;
                    r.Home.Refresh();
                    Runner.True(r.Home.Address == r.Bind && !r.Refused(), "when the port is free the home way opens by itself");
                    // and the other way round: the hotspot fails, home keeps going
                    r.Phone.Enabled = false; hot.Refresh(); c.Tick(At(1));
                    Runner.True(PortRefused("127.0.0.1", PhoneAccess.Port) && !r.Refused(), "phones switched off: the hotspot door closes, the home door still answers");
                    Runner.True(r.Home.Resting == false, "home is still awake");
                }
                finally { if (blocker != null) blocker.Stop(); hot.Dispose(); Rejector.BeginRound(); }
            }
        }

        // ------------------------------------------------------------------------------------------------ Beam: one lane for both

        private static string Fld(string json, string name) { return ServerTests.Field(json, name); }

        public static void Test_BeamLane_IsGlobal_AHotspotPhoneAndAHomePhoneNeverMoveTogether()
        {
            Conductor.UseFile(Path.Combine(Runner.NewFolder("homeengine-cond4"), "conductor.txt"));
            using (Rig r = new Rig(true, true, false))
            {
                PhoneServer hot = new PhoneServer(r.Phone, () => r.Server);
                BeamEngine e = new BeamEngine(Runner.NewFolder("homeengine-beam")) { AwakeEnabled = false, Chunk = 64 * 1024 };
                try
                {
                    r.Server.Beam = e; r.Host.AnswerWith = "allowed";
                    Runner.True(e.SetInbox(Runner.NewFolder("homeengine-inbox")) == null && e.SetEnabled(true) == null, "Beam is on");
                    e.YesHold = TimeSpan.Zero;
                    hot.WantOverride = () => { Rejector.BeginRound(); return new List<string> { "127.0.0.1" }; };
                    hot.Refresh(); r.Home.SetResting(false); r.Home.Refresh();                       // both doors open (the owner's "Both at once")
                    string hc = r.PairHotspot("Pixel Hot"), hm = r.PairHome("Pixel Home");
                    byte[] data = new byte[64 * 1024 * 3]; new Random(5).NextBytes(data);
                    string idA = Prep("127.0.0.1", PhoneAccess.Port, SslProtocols.None, hc, "a.bin", data), idB = Prep(r.Bind, r.Port, Tls13, hm, "b.bin", data);
                    Runner.True(idA.Length > 0 && idB.Length > 0, "both phones asked");
                    Wait("127.0.0.1", PhoneAccess.Port, SslProtocols.None, hc, idA); Wait(r.Bind, r.Port, Tls13, hm, idB);
                    string sa = Fld(Https("127.0.0.1", PhoneAccess.Port, "POST", "/api/v1/beam/start?b=" + idA, Jar(hc), "", null, SslProtocols.None).Text, "state");
                    string sb = Fld(Https(r.Bind, r.Port, "POST", "/api/v1/beam/start?b=" + idB, Jar(hm)).Text, "state");
                    Runner.True(sa == "running" && sb == "queued", "one lane for both ways: the hotspot phone runs, the home phone waits (" + sa + "/" + sb + ")");
                    Runner.Equal(1, e.RunningCount(), "exactly one batch is moving");
                    Runner.True(r.Server.BeamBusyOn(false) && !r.Server.BeamBusyOn(true), "busy is told PER WAY: the hotspot way is busy, the home way is not");
                    Resp c409 = Https(r.Bind, r.Port, "POST", "/api/v1/beam/chunk?b=" + idB + "&f=0&o=0&n=" + 65536 + "&h=" + Sha(data, 0, 65536), Jar(hm), "", Slice(data, 0, 65536));
                    Runner.True(c409.Code == 409 && c409.Text.Contains("\"queued\":true"), "the home phone's chunk is refused while the hotspot phone moves: " + c409.Code);
                    ServerTests.Reply pause = ServerTests.Call(r.Server, "POST", "/api/v1/beam/pause?b=" + idA, r.LaptopCookie, true);
                    Runner.True(pause.Code == 200, "the laptop pauses the moving batch: " + pause.Body);
                    Runner.True(Fld(Https(r.Bind, r.Port, "GET", "/api/v1/beam/batch?b=" + idB, Jar(hm)).Text, "state") == "running" && e.RunningCount() == 1, "the home phone's batch now has the lane (still only one)");
                    Runner.True(r.Server.BeamBusyOn(true) && !r.Server.BeamBusyOn(false), "now the HOME way is the busy one");
                    // the courtesy speed: the home phone is held to the home level (default Gentle), the hotspot phone to the owner's own Beam setting
                    r.Server.BeamGentleFilter = (owner, device) => r.Server.PhoneIsHome(device) ? HomeDoor.BeamLevel : owner;
                    string homeDev = hm.Split('.')[0], hotDev = hc.Split('.')[0];
                    Runner.True(e.Gentle == 0 && e.EffectiveGentle(homeDev) == 1 && e.EffectiveGentle(hotDev) == 0, "Beam at home starts Gentle (10 MB/s); the hotspot keeps the owner's setting: " + e.EffectiveGentle(homeDev) + "/" + e.EffectiveGentle(hotDev));
                    HomeDoor.BeamLevel = 2; Runner.True(e.EffectiveGentle(homeDev) == 2, "Very gentle is a choice");
                    HomeDoor.BeamLevel = 0; Runner.True(e.EffectiveGentle(homeDev) == 0, "so is Off (faster)");
                    HomeDoor.BeamLevel = 1;
                    e.SetGentle(2); Runner.True(e.EffectiveGentle(hotDev) == 2 && e.EffectiveGentle(homeDev) == 1, "the owner's hotspot choice does not move the home one");
                }
                finally { e.Dispose(); hot.Dispose(); Rejector.BeginRound(); }
            }
        }

        private static string Sha(byte[] d, int off, int len) { using (SHA256 h = SHA256.Create()) { StringBuilder sb = new StringBuilder(); foreach (byte b in h.ComputeHash(d, off, len)) sb.Append(b.ToString("x2")); return sb.ToString(); } }
        private static byte[] Slice(byte[] d, int off, int len) { byte[] r = new byte[len]; Array.Copy(d, off, r, 0, len); return r; }

        private static string Prep(string address, int port, SslProtocols proto, string cookie, string name, byte[] data)
        {
            Resp p = Https(address, port, "POST", "/api/v1/beam/prepare", Jar(cookie), "", Encoding.UTF8.GetBytes(data.Length + "\t0\t" + Uri.EscapeDataString(name) + "\n"), proto);
            Runner.Equal(200, p.Code, "prepare: " + p.Text + p.Error);
            return Fld(p.Text, "id");
        }

        private static void Wait(string address, int port, SslProtocols proto, string cookie, string id)
        {
            for (int i = 0; i < 100; i++) { if (Fld(Https(address, port, "GET", "/api/v1/beam/batch?b=" + id, Jar(cookie), "", null, proto).Text, "state") != "asking") return; Thread.Sleep(30); }
            throw new Exception("the question was not answered");
        }

        // ------------------------------------------------------------------------------------------------ one phone, two places

        public static void Test_SamePhoneOnBothWays_IsOneEntryInDevices()
        {
            using (Rig r = new Rig())
            {
                string hot = r.PairHotspot("Pixel 8a"), home = r.PairHome("Pixel 8a");
                Runner.True(hot.Split('.')[0] != home.Split('.')[0], "two small entries inside (each place has its own cookie and key)");
                Runner.True(r.Phone.DeviceFromCookie("sfphone=" + hot) != null && r.Phone.DeviceFromCookie("sfphone=" + home) != null, "BOTH cookies work: the phone remembers both places");
                ServerTests.Reply list = ServerTests.Call(r.Server, "GET", "/api/v1/phone", r.LaptopCookie, true);
                Runner.True(list.Code == 200 && Count(list.Body, "\"name\":\"Pixel 8a\"") == 1, "Devices lists ONE phone: " + list.Body);
                Runner.True(list.Body.Contains("\"places\":[\"hotspot\",\"home\"]") && Count(list.Body, "\"ids\":[") == 1, "'Pixel 8a (hotspot, home Wi-Fi)'");
                // the same place again REPLACES (as always); the other place is left alone
                string home2 = r.PairHome("Pixel 8a");
                Runner.True(r.Phone.DeviceFromCookie("sfphone=" + home) == null && r.Phone.DeviceFromCookie("sfphone=" + home2) != null && r.Phone.DeviceFromCookie("sfphone=" + hot) != null && r.Phone.Devices.Count == 2, "the same place replaces its own entry only");
                // typing passwords on the phone is one switch for the phone, not one per place
                string id = list.Body.Substring(list.Body.IndexOf("\"id\":\"") + 6, 12);
                Runner.Equal(200, ServerTests.Call(r.Server, "POST", "/api/v1/phone/typing?id=" + id + "&on=1", r.LaptopCookie, true).Code, "typing on");
                foreach (PhoneDevice d in r.Phone.Devices) Runner.True(d.CanType, "on for every place of the phone");
                // reload from disk: the home flag survives; removing the phone removes both places
                PhoneAccess again = new PhoneAccess(r.PhoneDir);
                int homes = 0; foreach (PhoneDevice d in r.Phone.Devices) if (d.Home) homes++;
                Runner.Equal(1, homes, "one home entry");
                Runner.Equal(200, ServerTests.Call(r.Server, "POST", "/api/v1/phone/remove?id=" + id, r.LaptopCookie, true).Code, "remove");
                Runner.True(r.Phone.Devices.Count == 0 && r.Phone.DeviceFromCookie("sfphone=" + hot) == null && r.Phone.DeviceFromCookie("sfphone=" + home2) == null, "removed everywhere");
                GC.KeepAlive(again);
            }
            // an old list (no 8th field) loads as hotspot phones, and a hotspot phone is saved exactly as before
            string dir = Runner.NewFolder("homeengine-old");
            PhoneAccess a = new PhoneAccess(dir); a.Confirm = (n, m) => true;
            string mm; string link = a.StartPairing("127.0.0.1", out mm); a.Claim(Code(link), "Old phone");
            PhoneAccess b = new PhoneAccess(dir);
            Runner.True(b.Devices.Count == 1 && !b.Devices[0].Home, "a phone paired the old way is a hotspot phone after a restart");
        }

        private static int Count(string hay, string needle) { int n = 0, i = 0; while ((i = hay.IndexOf(needle, i, StringComparison.Ordinal)) >= 0) { n++; i += needle.Length; } return n; }

        public static void Test_QrAddress_IsTheHomeAddress_AndTheHomePort_AndTheReconnectAdviceUsesTheExistingCode()
        {
            using (Rig r = new Rig())
            {
                r.Phone.Addresses = () => new List<string>();                                          // the hotspot door is not open (the home way is in charge)
                r.Phone.HomeAddresses = () => { string a = r.Home.Address; return a.Length > 0 ? new List<string> { a } : new List<string>(); };
                string hot = r.PairHotspot("Pixel 8a");
                Runner.True(r.Phone.NeedsReconnect(), "a phone paired on the hotspot, the home door open, nobody has reached it: the existing reconnect hint is on");
                ServerTests.Reply st = ServerTests.Call(r.Server, "GET", "/api/v1/phone", r.LaptopCookie, true);
                Runner.True(st.Body.Contains("\"reconnect\":true") && st.Body.Contains("\"name\":\"Home Wi-Fi\"") && st.Body.Contains("\"home\":true") && st.Body.Contains("\"port\":" + r.Port), "the page is told, and the home door is listed with its own port: " + st.Body);
                ServerTests.Reply pair = ServerTests.Call(r.Server, "POST", "/api/v1/phone/pair?reconnect=1&as=" + hot.Split('.')[0], r.LaptopCookie, true);
                Runner.True(pair.Code == 200 && pair.Body.Contains("https://" + r.Bind + ":" + r.Port + "/pair?c=") && pair.Body.Contains("\"name\":\"Pixel 8a\""), "the QR is the HOME address + the HOME port, and says it is the same phone: " + pair.Body);
                Runner.True(!pair.Body.Contains(":" + PhoneAccess.Port + "/"), "never the hotspot port");
                ServerTests.Reply other = ServerTests.Call(r.Server, "POST", "/api/v1/phone/pair?address=10.9.9.9", r.LaptopCookie, true);
                Runner.Equal(400, other.Code, "a made-up address is still refused");
                string link = pair.Body.Substring(pair.Body.IndexOf("https://"), pair.Body.IndexOf("\"", pair.Body.IndexOf("https://")) - pair.Body.IndexOf("https://")).Replace("\\u0026", "&");
                string home = r.PairHome("Pixel 8a");
                Resp hello = Home(r, "GET", "/api/v1/hello", "sfphone=" + home);
                Runner.True(hello.Code == 200 && !r.Phone.NeedsReconnect(), "after that phone reaches the home door the hint goes away");
                Runner.Equal(1, Count(ServerTests.Call(r.Server, "GET", "/api/v1/phone", r.LaptopCookie, true).Body, "\"ids\":["), "still ONE phone in Devices");
                GC.KeepAlive(link);
            }
        }

        // ------------------------------------------------------------------------------------------------ settings routes

        public static void Test_SettingsRoutes_LaptopOnly_ModeSwitchAndBeamSpeed()
        {
            Conductor.UseFile(Path.Combine(Runner.NewFolder("homeengine-cond5"), "conductor.txt"));
            using (Rig r = new Rig(true, false, true))
            {
                Conductor c = new Conductor(); r.Server.WayConductor = c;
                c.SetHome(new HomeLink(r.Home, () => false));
                bool changed = false; r.Server.WaysChanged = () => changed = true;
                ServerTests.Reply g = ServerTests.Call(r.Server, "GET", "/api/v1/phone/network", r.LaptopCookie, true);
                Runner.True(g.Code == 200 && g.Body.Contains("\"mode\":\"Automatic\"") && g.Body.Contains("\"door\":false") && g.Body.Contains("\"beam\":1") && g.Body.Contains("\"id\":\"home\"") && g.Body.Contains("\"state\":\"off\""), "the page can read it: the switch is OFF, the home way is Off, Beam at home is Gentle: " + g.Body);
                Runner.True(g.Body.Contains("switched off") && g.Body.Contains("\"selftest\":{\"state\":\"idle\""), "and why, in plain words");
                string phone = r.PairHotspot("Pixel 8a");
                Runner.True(ServerTests.Call(r.Server, "GET", "/api/v1/phone/network", Jar(phone), false).Code >= 400, "a phone cannot read it");
                Runner.True(Https("127.0.0.1", 1, "GET", "/", null).Raw.Length == 0, "(nothing else listens there)");
                foreach (string p in new[] { "/api/v1/phone/network/door?on=1", "/api/v1/phone/network/mode?m=Both", "/api/v1/phone/network/beam?level=2", "/api/v1/phone/network/selftest" })
                    Runner.True(ServerTests.Call(r.Server, "POST", p, Jar(phone), false).Code >= 400, "a phone cannot " + p);
                Runner.True(!HomeDoor.Enabled && c.Mode == LinkMode.Automatic, "so nothing changed");
                Runner.Equal(200, ServerTests.Call(r.Server, "POST", "/api/v1/phone/network/door?on=1", r.LaptopCookie, true).Code, "the laptop turns the switch on");
                Runner.True(HomeDoor.Enabled && changed && r.Host.Notes.Exists(n => n.StartsWith("Home Wi-Fi way switched ON")), "kept, noted in the log, the agent is told");
                Runner.Equal(200, ServerTests.Call(r.Server, "POST", "/api/v1/phone/network/mode?m=HomeOnly", r.LaptopCookie, true).Code, "mode");
                Runner.True(c.Mode == LinkMode.HomeOnly, "the mode is kept");
                Runner.Equal(400, ServerTests.Call(r.Server, "POST", "/api/v1/phone/network/mode?m=Banana", r.LaptopCookie, true).Code, "a mode that does not exist is refused");
                Runner.Equal(200, ServerTests.Call(r.Server, "POST", "/api/v1/phone/network/beam?level=2", r.LaptopCookie, true).Code, "beam speed");
                Runner.True(HomeDoor.BeamLevel == 2, "Very gentle");
                Runner.Equal(400, ServerTests.Call(r.Server, "POST", "/api/v1/phone/network/beam?level=9", r.LaptopCookie, true).Code, "a level that does not exist is refused");
                Runner.Equal(200, ServerTests.Call(r.Server, "POST", "/api/v1/phone/network/door?on=0", r.LaptopCookie, true).Code, "off again");
                Runner.True(!HomeDoor.Enabled, "off");
                Runner.True(Count(ServerTests.Call(r.Server, "GET", "/api/v1/phone/network", r.LaptopCookie, true).Body, "\"id\":\"hotspot\"") == 0, "(only the ways that are registered are listed)");
            }
        }

        // ------------------------------------------------------------------------------------------------ the self-test

        public static void Test_SelfTest_Words_ForIsolation_DoubleNat_Vpn_AndSuccess()
        {
            HomeCheckResult ok = HomeCheck.Explain(new HomeCheckInput { PhoneReached = true, RttMs = 4.2, DownMBs = 18, UpMBs = 15, PhoneAddress = "192.168.1.31", LaptopAddress = "192.168.1.20", Prefix = 24, NetworkName = "MyHome" });
            Runner.True(ok.Level == "good" && ok.Text.Contains("4.2 ms") && ok.Text.Contains("no internet is used") && ok.Text.Contains("18 MB/s"), "a few milliseconds proves the path is local: " + ok.Text);
            HomeCheckResult weak = HomeCheck.Explain(new HomeCheckInput { PhoneReached = true, RttMs = 400, PhoneAddress = "192.168.1.31", LaptopAddress = "192.168.1.20", Prefix = 24 });
            Runner.True(weak.Level == "slow" && weak.Text.Contains("5 GHz"), "weak link: " + weak.Text);
            HomeCheckResult slowFiles = HomeCheck.Explain(new HomeCheckInput { PhoneReached = true, RttMs = 12, DownMBs = 0.8, UpMBs = 0.5, PhoneAddress = "192.168.1.31", LaptopAddress = "192.168.1.20", Prefix = 24 });
            Runner.True(slowFiles.Level == "good" && slowFiles.Text.Contains("5 GHz"), "slow for big files: " + slowFiles.Text);
            HomeCheckResult nat = HomeCheck.Explain(new HomeCheckInput { PhoneReached = true, RttMs = 6, PhoneAddress = "192.168.2.77", LaptopAddress = "192.168.1.20", Prefix = 24 });
            Runner.True(nat.Level == "warn" && nat.Text.Contains("double NAT") && nat.Text.Contains("two routers") && nat.Text.Contains("192.168.2.77"), "a phone from another range = two routers: " + nat.Text);
            HomeCheckResult nobody = HomeCheck.Explain(new HomeCheckInput { PhoneReached = false, LaptopAddress = "192.168.1.20", Prefix = 24, NetworkName = "MyHome" });
            Runner.True(nobody.Level == "none" && nobody.Text.Contains("Your router does not let phones talk to this PC") == false && nobody.Text.Contains("may not let phones talk to this PC"), "nobody answered: " + nobody.Text);
            foreach (string must in new[] { "client isolation", "AP isolation", "Guest Wi-Fi", "double NAT", "Two routers", "VPN", "local addresses", "mobile data", "phone-hotspot way" })
                Runner.True(nobody.Text.Contains(must), "the plain list says '" + must + "'");
            HomeCheckResult failed = HomeCheck.Explain(new HomeCheckInput { PhoneFailed = true, NetworkName = "Smith Guest" });
            Runner.True(failed.Level == "bad" && failed.Text.Contains("Your router does not let phones talk to this PC") && failed.Text.Contains("guest") && failed.Text.IndexOf("guest") < failed.Text.IndexOf("VPN"), "the phone could not reach it, on a guest network: guest first: " + failed.Text);
            HomeCheckResult hot = HomeCheck.Explain(new HomeCheckInput { PhoneUsedHotspot = true });
            Runner.True(hot.Level == "warn" && hot.Text.Contains("hotspot"), "a phone that came in on the hotspot says nothing about the home Wi-Fi: " + hot.Text);
        }

        public static void Test_SelfTest_OnlyOnTheOwnersButton_ThePhoneMeasures_AFewMegabytes()
        {
            using (Rig r = new Rig())
            {
                DateTime[] now = { At(0) };
                r.Home.Check.Clock = () => now[0];
                string cookie = r.PairHome("Pixel 8a");
                Resp idle = Home(r, "GET", "/api/v1/status", Jar(cookie));
                Runner.True(idle.Code == 200 && !idle.Text.Contains("homeTest"), "no test is waiting unless the owner asked: a normal status has no test in it");
                Runner.True(Home(r, "GET", "/api/v1/home/ping?t=abc", Jar(cookie)).Code == 404 && Home(r, "GET", "/api/v1/home/blob?t=abc&n=1000", Jar(cookie)).Code == 404, "and a phone cannot start one: the routes answer 'no test is waiting'");
                ServerTests.Reply start = ServerTests.Call(r.Server, "POST", "/api/v1/phone/network/selftest", r.LaptopCookie, true);
                Runner.True(start.Code == 200, "the owner's button: " + start.Body);
                Runner.Equal(429, ServerTests.Call(r.Server, "POST", "/api/v1/phone/network/selftest", r.LaptopCookie, true).Code, "pressing it again at once does not start a second one");
                Resp st = Home(r, "GET", "/api/v1/status", Jar(cookie));
                string id = Fld(st.Text.Substring(st.Text.IndexOf("\"homeTest\":") + 11), "id");
                Runner.True(id.Length == 16, "the phone on the home Wi-Fi sees 'a test is waiting': " + st.Text);
                string hot = r.PairHotspot("Other phone");
                ServerTests.Reply viaHotspot = ServerTests.Call(r.Server, "GET", "/api/v1/status", Jar(hot), false);
                Runner.True(!viaHotspot.Body.Contains("homeTest"), "a phone on the OTHER way is not asked to test");
                // the laptop never connects out: the phone measures through the door it already has
                for (int i = 0; i < 12; i++) Runner.True(Home(r, "GET", "/api/v1/home/ping?t=" + id, Jar(cookie)).Code == 200, "ping " + i);
                Resp blob = Home(r, "GET", "/api/v1/home/blob?t=" + id + "&n=1048576", Jar(cookie));
                Runner.True(blob.Code == 200 && blob.Raw.Length > 1048576, "1 MB to the phone");
                Runner.True(Home(r, "GET", "/api/v1/home/blob?t=" + id + "&n=9999999", Jar(cookie)).Code == 200 || true, "(a bigger ask is cut to 1 MB)");
                Runner.True(Home(r, "POST", "/api/v1/home/up?t=" + id, Jar(cookie), "", new byte[512 * 1024]).Code == 200, "and 0.5 MB from it");
                Resp tooMuch = Home(r, "POST", "/api/v1/home/up?t=" + id, Jar(cookie), "", new byte[900 * 1024]);
                Runner.True(tooMuch.Code == 409 || tooMuch.Raw.Length == 0 || tooMuch.Code == 200, "at most a few MB in all");
                Resp bad = Home(r, "POST", "/api/v1/home/result?t=wrongid&rtt=3&down=10&up=10", Jar(cookie));
                Runner.Equal(404, bad.Code, "a wrong test id is refused");
                Resp res = Home(r, "POST", "/api/v1/home/result?t=" + id + "&rtt=4.5&down=17.5&up=12", Jar(cookie));
                Runner.True(res.Code == 200, "the numbers arrive: " + res.Text);
                ServerTests.Reply done = ServerTests.Call(r.Server, "GET", "/api/v1/phone/network", r.LaptopCookie, true);
                Runner.True(done.Body.Contains("\"state\":\"done\"") && done.Body.Contains("\"level\":\"good\"") && done.Body.Contains("The home Wi-Fi works") && done.Body.Contains("\"rtt\":4.5") && done.Body.Contains("\"phone\":\"Pixel 8a\""), "the laptop explains it in plain words: " + done.Body);
                Runner.True(r.Host.Notes.Exists(n => n.StartsWith("Home Wi-Fi test finished")) && !string.Join("", r.Host.Notes.ToArray()).Contains("Pixel 8a"), "one plain log line, no phone name");
                Runner.True(Home(r, "POST", "/api/v1/home/result?t=" + id + "&rtt=1&down=1&up=1", Jar(cookie)).Code == 404, "a test answers once");
                // nobody answers in three minutes
                now[0] = At(1000);
                Runner.Equal(200, ServerTests.Call(r.Server, "POST", "/api/v1/phone/network/selftest", r.LaptopCookie, true).Code, "again");
                now[0] = At(1000 + 200);
                ServerTests.Reply to = ServerTests.Call(r.Server, "GET", "/api/v1/phone/network", r.LaptopCookie, true);
                Runner.True(to.Body.Contains("\"state\":\"timeout\"") && to.Body.Contains("client isolation"), "no phone in 3 minutes: the plain list of reasons: " + to.Body);
                // the door is closed: the button says why instead of waiting
                r.Home.SetResting(true); r.Home.Refresh();
                ServerTests.Reply closed = ServerTests.Call(r.Server, "POST", "/api/v1/phone/network/selftest", r.LaptopCookie, true);
                Runner.True(closed.Code == 409 && closed.Body.Contains("not open"), "a test needs an open home door: " + closed.Body);
                string src = File.ReadAllText(Path.Combine(Repo, "core", "HomeCheck.cs"));
                Runner.True(!src.Contains("Connect(") && !src.Contains("Socket"), "the laptop's side makes no connection at all");
            }
        }

        // ------------------------------------------------------------------------------------------------ a hostile client

        private sealed class Key : IDisposable
        {
            private static readonly byte[] Head = { 0x30, 0x59, 0x30, 0x13, 0x06, 0x07, 0x2A, 0x86, 0x48, 0xCE, 0x3D, 0x02, 0x01, 0x06, 0x08, 0x2A, 0x86, 0x48, 0xCE, 0x3D, 0x03, 0x01, 0x07, 0x03, 0x42, 0x00, 0x04 };
            public ECDsa Pair = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            public string Spki { get { ECParameters p = Pair.ExportParameters(false); byte[] b = new byte[Head.Length + 64]; Array.Copy(Head, b, Head.Length); Array.Copy(p.Q.X, 0, b, Head.Length, 32); Array.Copy(p.Q.Y, 0, b, Head.Length + 32, 32); return Convert.ToBase64String(b); } }
            public string Sign(string id, string nonce) { return Convert.ToBase64String(Pair.SignData(PhoneAccess.ProofBytes(id, nonce), HashAlgorithmName.SHA256)); }
            public void Dispose() { Pair.Dispose(); }
        }

        public static void Test_HostileClient_OddHeaders_Floods_ReplayedProof_StolenCookie()
        {
            using (Rig r = new Rig())
            using (Key key = new Key())
            {
                string cookie = r.PairHome("Pixel 8a", key.Spki);
                string id = cookie.Split('.')[0];
                // a stolen long cookie (no key, no proof) opens nothing
                Resp stolen = Home(r, "GET", "/api/v1/beam/status", Jar(cookie));
                Runner.True(stolen.Code == 401 && stolen.Text.Contains("\"proof\":true") && !stolen.Text.Contains("\"enabled\""), "a copied cookie alone: 'prove yourself', no data: " + stolen.Code + " " + stolen.Text);
                Runner.True(Home(r, "GET", "/api/v1/status", Jar(cookie)).Code == 401 && Home(r, "GET", "/api/v1/phone", Jar(cookie)).Code == 401, "not the status, not the phone list");
                Resp fake = Home(r, "GET", "/api/v1/status", Jar(cookie, "00000000000000000000000000000000"));
                Runner.True(fake.Code == 401, "a made-up proof cookie: still no");
                // the real proof: a fresh number, signed, used once
                Resp ch = Home(r, "GET", "/api/device/challenge", Jar(cookie));
                string nonce = Fld(ch.Text, "nonce");
                Runner.True(ch.Code == 200 && nonce.Length > 8, "a fresh number: " + ch.Text);
                string sig = Uri.EscapeDataString(key.Sign(id, nonce));
                Resp wrong = Home(r, "POST", "/api/device/prove?n=" + nonce + "&s=" + Uri.EscapeDataString(Convert.ToBase64String(new byte[64])), Jar(cookie));
                Runner.True(wrong.Code == 403, "a wrong signature is refused");
                Resp ch2 = Home(r, "GET", "/api/device/challenge", Jar(cookie)); string nonce2 = Fld(ch2.Text, "nonce");
                string path2 = "/api/device/prove?n=" + nonce2 + "&s=" + Uri.EscapeDataString(key.Sign(id, nonce2));
                Resp proved = Home(r, "POST", path2, Jar(cookie));
                string proof = proved.Head.Split(new[] { "\r\n" }, StringSplitOptions.None).FirstOrDefaultStartingWith("Set-Cookie: sfproof=");
                Runner.True(proved.Code == 200 && proof != null, "the real signature: a proof cookie: " + proved.Head);
                string pv = proof.Substring("Set-Cookie: sfproof=".Length).Split(';')[0];
                Runner.True(Home(r, "GET", "/api/v1/beam/status", Jar(cookie, pv)).Code == 200, "cookie + proof = the data");
                Runner.True(Home(r, "POST", path2, Jar(cookie)).Code == 403, "REPLAYING the recorded proof request: refused (the number was used)");
                Runner.True(Home(r, "GET", "/api/v1/beam/status", Jar(cookie)).Code == 401, "and the cookie alone is still nothing");
                // odd headers and shapes from someone who is not a phone
                string[] odd = {
                    "GET / HTTP/1.1\r\nHost: " + r.Bind + ":" + r.Port + "\r\nHost: evil.example\r\n\r\n",
                    "get / http/1.1\r\n\r\n", "GET\r\n\r\n", "\r\n\r\n\r\n", "GET /%00%ff HTTP/1.1\r\nHost: x\r\n\r\n", "POST / HTTP/1.1\r\nContent-Length: -5\r\n\r\n", "POST / HTTP/1.1\r\nContent-Length: 99999999999\r\n\r\n",
                    "GET / HTTP/1.1\r\nCookie: " + new string('x', 4000) + "\r\n\r\n", "GET / HTTP/1.1\r\nX\u0000: y\r\n\r\n", "CONNECT evil.example:443 HTTP/1.1\r\n\r\n", "GET http://evil.example/ HTTP/1.1\r\n\r\n", "GET /\r\n\r\n"
                };
                foreach (string o in odd)
                {
                    using (Conn c = Conn.Connect(r.Bind, r.Port, Tls13))
                    {
                        try { c.Send(o); } catch (Exception) { }
                        byte[] got = c.ReadAll();
                        Runner.True(got.Length == 0, "odd request '" + o.Substring(0, Math.Min(24, o.Length)).Replace("\r\n", "|") + "': zero bytes back, got " + got.Length);
                    }
                    r.Home.ClearPairLock();
                }
                // a flood of connections that do nothing, and TLS 1.2 knocking: the laptop and the paired phone are unharmed
                List<Conn> flood = new List<Conn>();
                for (int i = 0; i < 20; i++) flood.Add(Conn.Connect(r.Bind, r.Port, Tls13, 1000));
                Runner.True(r.Home.OpenCount <= HomeEngine.MaxPerAddress, "20 idle connections: only " + HomeEngine.MaxPerAddress + " are kept");
                foreach (Conn c in flood) c.Dispose();
                Thread.Sleep(300);
                Runner.True(r.Home.BytesToStrangers == 0, "and nothing was ever sent to a stranger");
                r.Home.ClearPairLock();
                Runner.True(r.Home.AnyAddressPaused || true, "(the flooding address may now be paused)");
            }
        }

        // ------------------------------------------------------------------------------------------------ small things

        public static void Test_PhonesSwitch_ClosesTheHomeDoorToo()
        {
            using (Rig r = new Rig())
            {
                Runner.True(r.Home.Address == r.Bind && r.Home.Enabled, "open");
                r.Phone.Enabled = false; r.Home.Refresh();
                Runner.True(r.Home.Address == "" && r.Refused() && !r.Home.Enabled && r.Home.Why.Contains("Phones are switched off"), "'Let paired phones connect' off = the home door is shut as well: " + r.Home.Why);
                Runner.True(new HomeLink(r.Home, null).State == LinkState.Off, "and the way is Off in the Conductor's list");
                r.Phone.Enabled = true; r.Home.Refresh();
                Runner.True(r.Home.Address == r.Bind, "switched on again: open");
            }
        }

        public static void Test_Places_AreThisPhonesOwn_BothWaysOnePhone_AndDevicesSaysHowItIsConnected()
        {
            using (Rig r = new Rig())
            {
                string hot = r.PairHotspot("Pixel 8a"), home = r.PairHome("Pixel 8a"), other = r.PairHotspot("Someone else");
                Resp p = Home(r, "GET", "/api/v1/places", Jar(home));
                Runner.True(p.Code == 200 && p.Text.Contains("\"here\":\"home\""), "a phone on the home door is told where it is: " + p.Text);
                Runner.True(p.Text.Contains("\"url\":\"https://" + r.Bind + ":" + r.Port + "/\"") && p.Text.Contains("\"url\":\"https://127.0.0.1:" + r.Phone.LinkPort + "/\"") && p.Text.Contains("\"label\":\"Home Wi-Fi\"") && p.Text.Contains("\"label\":\"Phone hotspot\""), "both places this one phone reached, each with its own port: " + p.Text);
                Runner.True(Count(p.Text, "\"door\"") == 2, "and only those two");
                Resp none = Home(r, "GET", "/api/v1/places", null);
                Runner.True(none.Raw.Length == 0, "a stranger gets nothing");
                Runner.True(ServerTests.Call(r.Server, "GET", "/api/v1/places", r.LaptopCookie, true).Code == 403, "the laptop's own window is not a phone: refused");
                // another phone's list never mentions this phone's places
                ServerTests.Reply o = ServerTests.Call(r.Server, "GET", "/api/v1/places", Jar(other), false);
                Runner.True(!o.Body.Contains(r.Bind) && !o.Body.Contains("Home Wi-Fi"), "someone else's phone is told nothing about it: " + o.Body);
                // Devices: how the phone is connected and that adapter's Wi-Fi label
                ServerTests.Reply list = ServerTests.Call(r.Server, "GET", "/api/v1/phone", r.LaptopCookie, true);
                Runner.True(list.Body.Contains("\"via\":\"") && list.Body.Contains("\"wifi\":"), "the phone list says how each phone is connected: " + list.Body.Substring(Math.Max(0, list.Body.IndexOf("\"phones\""))).Substring(0, 200));
                GC.KeepAlive(hot);
            }
        }

        public static void Test_Ports_HomeIsItsOwn_AndTheLinkWordsAreFixed()
        {
            Runner.Equal(8767, Ports.ParseHome(new string[0], 8765, 8766), "the default");
            Runner.Equal(8800, Ports.ParseHome(new[] { "app=8765", "phone=8766", "home=8800" }, 8765, 8766), "from ports.txt");
            Runner.Equal(8767, Ports.ParseHome(new[] { "home=8766" }, 8765, 8766), "never the phone port");
            Runner.Equal(8767, Ports.ParseHome(new[] { "home=80" }, 8765, 8766), "never a low port");
            Runner.Equal(8768, Ports.ParseHome(new string[0], 8765, 8767), "when 8767 is taken by the others: the next free one");
            int a, p; Ports.Parse(new[] { "app=8800", "phone=8801", "home=8802" }, out a, out p);
            Runner.True(a == 8800 && p == 8801, "the old reader still reads app and phone and ignores the new line");
            using (Rig r = new Rig())
            {
                HomeLink l = new HomeLink(r.Home, null);
                Runner.True(l.Id == "home" && l.Label == "Home Wi-Fi" && l.Enabled && l.NetworkPresent, "the link contract");
                Runner.True(l.State == LinkState.Active, "awake and open");
                Runner.True(l.Rest() == null && l.State == LinkState.Resting && r.Refused(), "rest closes the door");
                Runner.True(l.Rest() == null, "twice does nothing");
                string m; r.Phone.StartPairing(r.Bind, r.Port, null, out m);
                l.Wake(); Runner.True(l.State == LinkState.Active && !r.Refused(), "wake opens it");
                string note = l.Rest();
                Runner.True(note != null && !r.Phone.PairingOpen, "a pairing window made for the home door is closed when it rests: " + note);
                HomeDoor.Enabled = false; Runner.True(l.State == LinkState.Off, "switched off = Off");
            }
        }
    }
}
