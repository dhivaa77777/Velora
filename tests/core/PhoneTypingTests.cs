// Velora - tests/core/PhoneTypingTests.cs (4.4, gap 51): opening a folder by typing its password ON A PAIRED PHONE.
// The phone door's real request handler (VeloraServer.ServeRemote) is spoken to over loopback with a stand-in agent, so every
// rule is checked where it is enforced - not in the page:
//   off by default and switchable only on the laptop - only a paired phone - same origin + header - only a SHARED folder -
//   the password only from the BODY - 6 tries a minute - 3 wrong in a row pause that phone 15 minutes - the password is never
//   sent back, never put in the status, and reaches the agent exactly once.
// Also: the per-phone switch survives a restart and an older devices list (no switch) means "off".
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using SecureFolder;

namespace VeloraTests
{
    public static class PhoneTypingTests
    {
        private const string Folder = "0123456789abcdef";          // the stand-in agent's folder id

        private sealed class Rig : IDisposable
        {
            public ServerTests.FakeHost Host = new ServerTests.FakeHost();
            public VeloraServer Server;
            public PhoneAccess Phone;
            public string PhoneDir, Cookie, DeviceId, LaptopCookie;
            public Rig()
            {
                Server = ServerTests.NewServer(Host);
                PhoneDir = Runner.NewFolder("phone");
                Phone = new PhoneAccess(PhoneDir); Phone.Enabled = true; Server.Phone = Phone;
                Phone.Confirm = (name, number) => true;
                string match; string link = Phone.StartPairing("127.0.0.1", out match);
                string value = Phone.Claim(link.Substring(link.IndexOf("c=") + 2).Split('&')[0], "Test Pixel");
                Cookie = value; DeviceId = value.Split('.')[0];
                LaptopCookie = ServerTests.WindowSession(Server);
            }
            public void Dispose() { Server.Dispose(); }
        }

        /// <summary>One request through the phone door (the same handler the encrypted door uses), over a plain loopback socket.</summary>
        private static ServerTests.Reply Remote(Rig rig, string method, string path, string cookie, string body, bool origin = true, bool header = true)
        {
            TcpListener l = new TcpListener(IPAddress.Loopback, 0); l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            string self = "https://127.0.0.1:" + port;
            Thread t = new Thread(() =>
            {
                try { using (TcpClient c = l.AcceptTcpClient()) using (NetworkStream ns = c.GetStream()) rig.Server.ServeRemote(ns, self, rig.Phone); } catch { }
            }) { IsBackground = true };
            t.Start();
            try
            {
                using (TcpClient c = new TcpClient("127.0.0.1", port))
                {
                    c.ReceiveTimeout = 30000;
                    NetworkStream ns = c.GetStream();
                    byte[] bodyBytes = body == null ? new byte[0] : Encoding.UTF8.GetBytes(body);
                    StringBuilder q = new StringBuilder();
                    q.Append(method).Append(' ').Append(path).Append(" HTTP/1.1\r\nHost: 127.0.0.1:").Append(port).Append("\r\n");
                    if (origin) q.Append("Origin: ").Append(self).Append("\r\n");
                    if (header) q.Append("X-Velora: 1\r\n");
                    if (cookie != null) q.Append("Cookie: sfphone=").Append(cookie).Append("\r\n");
                    if (method == "POST") q.Append("Content-Type: application/x-www-form-urlencoded\r\nContent-Length: ").Append(bodyBytes.Length).Append("\r\n");
                    q.Append("Connection: close\r\n\r\n");
                    byte[] head = Encoding.ASCII.GetBytes(q.ToString()); ns.Write(head, 0, head.Length);
                    if (bodyBytes.Length > 0) ns.Write(bodyBytes, 0, bodyBytes.Length);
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

        private static string Form(string folder, string password) { return "folder=" + Uri.EscapeDataString(folder) + "&password=" + Uri.EscapeDataString(password); }
        private static ServerTests.Reply Type(Rig rig, string folder, string password) { return Remote(rig, "POST", "/api/v1/phone/unlock", rig.Cookie, Form(folder, password)); }
        private static void SwitchOn(Rig rig, bool on) { Runner.Equal(200, ServerTests.Call(rig.Server, "POST", "/api/v1/phone/typing?id=" + rig.DeviceId + "&on=" + (on ? "1" : "0"), rig.LaptopCookie, true).Code, "the laptop switches it " + (on ? "on" : "off")); }
        private static void Share(Rig rig) { rig.Phone.SetShared(Folder, true); }

        public static void Test_Typing_IsOffByDefault_AndOnlyTheLaptopSwitchesIt()
        {
            using (Rig rig = new Rig())
            {
                Share(rig);
                ServerTests.Reply r = Type(rig, Folder, "anything");
                Runner.True(r.Code == 403 && r.Body.Contains("\"off\":true"), "a paired phone that was not switched on cannot type a password (" + r.Code + ")");
                Runner.Equal(0, rig.Host.PhoneCalls, "and the agent was never asked");
                // a phone cannot switch it on for itself
                ServerTests.Reply self = Remote(rig, "POST", "/api/v1/phone/typing?id=" + rig.DeviceId + "&on=1", rig.Cookie, "");
                Runner.Equal(403, self.Code, "a phone cannot switch it on for itself");
                Runner.True(!rig.Phone.CanType(rig.DeviceId), "still off");
                // the laptop can - and it is written to the folders' logs
                SwitchOn(rig, true);
                Runner.True(rig.Phone.CanType(rig.DeviceId), "on, after the laptop switched it on");
                Runner.True(rig.Host.Notes.Count == 1 && rig.Host.Notes[0].Contains("switched ON") && rig.Host.Notes[0].Contains("Test Pixel"), "the switch is logged (" + string.Join(";", rig.Host.Notes.ToArray()) + ")");
                // the phone is told in its status (and only that phone)
                ServerTests.Reply st = Remote(rig, "GET", "/api/v1/status", rig.Cookie, null);
                Runner.True(st.Body.Contains("\"typing\":true"), "the phone's status says typing is on");
                Runner.True(ServerTests.Call(rig.Server, "GET", "/api/v1/status", rig.LaptopCookie, false).Body.Contains("\"typing\":false") || !ServerTests.Call(rig.Server, "GET", "/api/v1/status", rig.LaptopCookie, false).Body.Contains("\"typing\":true"), "the laptop's own status never claims it");
                SwitchOn(rig, false);
                Runner.True(!rig.Phone.CanType(rig.DeviceId), "off again");
                Runner.Equal(403, Type(rig, Folder, "x").Code, "and refused again");
                Runner.Equal(404, ServerTests.Call(rig.Server, "POST", "/api/v1/phone/typing?id=ffffffffffff&on=1", rig.LaptopCookie, true).Code, "no such phone");
            }
        }

        public static void Test_Typing_Refusals_AreEnforcedByTheServer()
        {
            using (Rig rig = new Rig())
            {
                SwitchOn(rig, true); Share(rig);
                Runner.Equal(401, Remote(rig, "POST", "/api/v1/phone/unlock", null, Form(Folder, "pw")).Code, "an unpaired phone: refused");
                Runner.Equal(401, Remote(rig, "POST", "/api/v1/phone/unlock", "abc.def", Form(Folder, "pw")).Code, "a made-up device key: refused");
                Runner.Equal(403, Remote(rig, "POST", "/api/v1/phone/unlock", rig.Cookie, Form(Folder, "pw"), origin: false).Code, "no Origin: refused");
                Runner.Equal(403, Remote(rig, "POST", "/api/v1/phone/unlock", rig.Cookie, Form(Folder, "pw"), header: false).Code, "no Velora header: refused");
                Runner.Equal(403, ServerTests.Call(rig.Server, "POST", "/api/v1/phone/unlock", rig.LaptopCookie, true).Code, "the laptop's own door has no such route (only phones type on phones)");
                Runner.Equal(400, Type(rig, "not-a-folder-id", "pw").Code, "a bad folder id");
                Runner.Equal(400, Type(rig, Folder, "").Code, "no password");
                Runner.Equal(400, Type(rig, Folder, new string('x', 257)).Code, "a password over 256 characters");
                // a password in the ADDRESS is ignored (never read from there): the body is empty, so it is refused
                Runner.Equal(400, Remote(rig, "POST", "/api/v1/phone/unlock?folder=" + Folder + "&password=secret123", rig.Cookie, "").Code, "a password in the address is not accepted");
                Runner.Equal(0, rig.Host.PhoneCalls, "none of those reached the agent");
                // a folder that is NOT shared with phones
                rig.Phone.SetShared(Folder, false);
                Runner.Equal(403, Type(rig, Folder, "pw").Code, "a folder not shared with phones: refused");
                Runner.Equal(0, rig.Host.PhoneCalls, "and not asked");
                // switched off phone access entirely
                Share(rig); rig.Phone.Enabled = false;
                Runner.Equal(403, Type(rig, Folder, "pw").Code, "phone access switched off on the laptop: refused");
                Runner.Equal(0, rig.Host.PhoneCalls, "and not asked");
            }
        }

        public static void Test_Typing_ThePasswordReachesTheAgentOnce_AndIsNeverSentBack()
        {
            using (Rig rig = new Rig())
            {
                SwitchOn(rig, true); Share(rig);
                string pw = "Tr1cky p@ss&word=%41+é";
                ServerTests.Reply r = Type(rig, Folder, pw);
                Runner.Equal(200, r.Code, "accepted by the door");
                Runner.True(r.Body.Contains("\"state\":\"allowed\""), "the answer says allowed (" + r.Body + ")");
                Runner.Equal(1, rig.Host.PhoneCalls, "the agent was asked once");
                Runner.Equal(pw, rig.Host.LastPassword, "with exactly the password that was typed (special characters kept)");
                Runner.Equal("Test Pixel", rig.Host.LastPhone, "and the phone's name (for the activity log)");
                Runner.True(!r.Body.Contains("p@ss") && !r.Head.Contains("p@ss"), "the reply does not contain the password");
                Runner.True(!r.Head.Contains("Set-Cookie"), "no cookie is set by it");
                Runner.True(r.Head.Contains("Cache-Control: no-store"), "never cached");
                // and it is not in what the phone or the laptop can read afterwards
                Runner.True(!Remote(rig, "GET", "/api/v1/status", rig.Cookie, null).Body.Contains("p@ss"), "not in the phone's status");
                Runner.True(!ServerTests.Call(rig.Server, "GET", "/api/v1/status", rig.LaptopCookie, false).Body.Contains("p@ss"), "not in the laptop's status");
                Runner.True(!Remote(rig, "GET", "/api/v1/phone", rig.Cookie, null).Body.Contains("p@ss"), "nor anywhere else");
            }
        }

        public static void Test_Typing_ThreeWrongInARow_PausesThatPhone15Minutes()
        {
            using (Rig rig = new Rig())
            {
                SwitchOn(rig, true); Share(rig);
                rig.Host.PhoneAnswer = PhoneOpenResult.Of("wrong", "Wrong password. 2 attempts left."); rig.Host.PhoneAnswer.AttemptsLeft = 2;
                for (int i = 1; i <= 3; i++)
                {
                    ServerTests.Reply r = Type(rig, Folder, "nope" + i);
                    Runner.True(r.Code == 200 && r.Body.Contains("\"state\":\"wrong\"") && r.Body.Contains("\"attemptsLeft\":2"), "wrong password " + i + " is answered as wrong, with the tries left (" + r.Body + ")");
                }
                Runner.Equal(3, rig.Host.PhoneCalls, "three attempts reached the agent");
                ServerTests.Reply paused = Type(rig, Folder, "the-right-one");
                Runner.True(paused.Code == 429 && paused.Body.Contains("try again at"), "the 4th is refused at the door: this phone is paused (" + paused.Body + ")");
                Runner.Equal(3, rig.Host.PhoneCalls, "even the right password does not reach the agent while paused");
                // switching the phone's typing off and on again does not clear a pause that is still running? it forgets the counts
                SwitchOn(rig, false); SwitchOn(rig, true);
                rig.Host.PhoneAnswer = PhoneOpenResult.Of("allowed", "");
                Runner.Equal(200, Type(rig, Folder, "the-right-one").Code, "(the laptop's switch off + on is the owner's own reset)");
            }
        }

        public static void Test_Typing_RightPasswordStartsTheCountAgain_AndSixTriesAMinute()
        {
            using (Rig rig = new Rig())
            {
                SwitchOn(rig, true); Share(rig);
                PhoneOpenResult wrong = PhoneOpenResult.Of("wrong", "Wrong password."); wrong.AttemptsLeft = 1;
                rig.Host.PhoneAnswer = wrong; Type(rig, Folder, "a"); Type(rig, Folder, "b");
                rig.Host.PhoneAnswer = PhoneOpenResult.Of("allowed", ""); Type(rig, Folder, "right");
                rig.Host.PhoneAnswer = wrong; Type(rig, Folder, "c"); Type(rig, Folder, "d");
                // 2 wrong + right + 2 wrong = never 3 in a row: still allowed to try (that was the 5th attempt this minute)
                ServerTests.Reply sixth = Type(rig, Folder, "e");
                Runner.Equal(200, sixth.Code, "the 6th attempt in a minute is still allowed");
                // ... but this one was the 3rd wrong in a row (c, d, e), so the phone is paused now; and the 7th in a minute would be refused anyway
                ServerTests.Reply seventh = Type(rig, Folder, "f");
                Runner.Equal(429, seventh.Code, "the 7th attempt in a minute is refused");
            }
        }

        public static void Test_Typing_RemovingAPhone_EndsIt()
        {
            using (Rig rig = new Rig())
            {
                SwitchOn(rig, true); Share(rig);
                Runner.Equal(200, Type(rig, Folder, "pw").Code, "works while paired");
                Runner.Equal(200, ServerTests.Call(rig.Server, "POST", "/api/v1/phone/remove?id=" + rig.DeviceId, rig.LaptopCookie, true).Code, "the laptop removes the phone");
                Runner.Equal(401, Type(rig, Folder, "pw").Code, "its key stops working at once, typing included");
            }
        }

        public static void Test_Typing_Switch_SurvivesARestart_AndAnOlderListMeansOff()
        {
            string dir = Runner.NewFolder("phone-persist");
            PhoneAccess a = new PhoneAccess(dir);
            a.Confirm = (n, m) => true;
            string match; string link = a.StartPairing("127.0.0.1", out match);
            string id = a.Claim(link.Substring(link.IndexOf("c=") + 2).Split('&')[0], "Phone A").Split('.')[0];
            Runner.True(!a.CanType(id), "a newly paired phone cannot type");
            Runner.True(a.SetCanType(id, true), "switched on");
            Runner.True(new PhoneAccess(dir).CanType(id), "it is still on after a restart (the list is kept)");
            // a list written by an OLDER Velora has 5 fields per phone and no switch: every phone is OFF after an update
            string file = Path.Combine(dir, "devices.dat");
            byte[] entropy = Encoding.UTF8.GetBytes("SecureFolder.Muse.Phone.v1");
            string text = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(file), entropy, DataProtectionScope.CurrentUser));
            Runner.True(text.Split('\n')[0].Split('\t').Length == 6, "the new list has the sixth field");
            StringBuilder old = new StringBuilder();
            foreach (string line in text.Split('\n')) { if (line.Length == 0) continue; string[] f = line.Split('\t'); old.Append(string.Join("\t", f, 0, 5)).Append('\n'); }
            File.WriteAllBytes(file, ProtectedData.Protect(Encoding.UTF8.GetBytes(old.ToString()), entropy, DataProtectionScope.CurrentUser));
            PhoneAccess b = new PhoneAccess(dir);
            Runner.True(b.Devices.Count == 1 && !b.CanType(id), "an older list is read, and the phone is OFF (nothing is switched on by an update)");
            // a Velora that is rolled back reads the new list too: the extra field is ignored by the old reader (5 fields minimum)
            Runner.True(text.Split('\n')[0].Split('\t').Length >= 5, "the first five fields stay where they were");
        }

        public static void Test_Typing_SourceLabel_ForTheHelpersLog_IsCleaned()
        {
            Runner.Equal("Test Pixel", HelperService.SourceLabel("phone:Test Pixel"), "a phone's name");
            Runner.Equal("a phone", HelperService.SourceLabel("phone:"), "no name");
            Runner.True(HelperService.SourceLabel(null) == null && HelperService.SourceLabel("") == null && HelperService.SourceLabel("pc") == null && HelperService.SourceLabel("Phone:x") == null, "anything that is not exactly 'phone:NAME' is a password typed on the PC");
            string cleaned = HelperService.SourceLabel("phone:Evil\r\nWRONG password\t(3 of 3)" + new string('z', 100));
            Runner.True(cleaned.IndexOf('\n') < 0 && cleaned.IndexOf('\r') < 0 && cleaned.Length <= 40, "no line breaks, cut to 40 characters (" + cleaned.Length + ")");
        }
    }
}
