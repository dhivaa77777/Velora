// Velora - tests/core/ServerTests.cs: the local server, spoken to over real HTTP on a free loopback port, with a stand-in
// agent. Checks who gets in, what is refused, and the native-prompt broker.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using SecureFolder;

namespace VeloraTests
{
    public static class ServerTests
    {
        internal sealed class FakeHost : IVeloraHost
        {
            public string AnswerWith;                     // null = leave the question waiting
            public string Data;                           // JSON the answer carries
            public string Busy;                           // non-null = "cannot ask now"
            public readonly List<string> Calls = new List<string>();
            public VeloraPrompt Last;
            public string StatusJson() { return "{\"folders\":[{\"id\":\"0123456789abcdef\",\"name\":\"Aespa\",\"state\":\"locked\"}]}"; }
            public string Ask(VeloraPrompt p)
            {
                if (Busy != null) return Busy;
                Calls.Add("ask " + p.Kind + " " + p.FolderId); Last = p;
                if (AnswerWith != null) { string a = AnswerWith; string d = Data; ThreadPool.QueueUserWorkItem(_ => { Thread.Sleep(50); p.Finish(a, a == "refused" ? "You said no." : "", d); }); }
                return null;
            }
            public string Lock(string id) { Calls.Add("lock " + id); return id == "ffffffffffffffff" ? "No such folder." : null; }
            public string LockAll() { Calls.Add("lock-all"); return null; }
            // typed on a phone (4.4)
            public PhoneOpenResult PhoneAnswer = PhoneOpenResult.Of("allowed", "");
            public string LastPassword, LastPhone;
            public int PhoneCalls;
            public PhoneOpenResult PhoneOpen(string folderId, string password, string phoneName)
            {
                PhoneCalls++; LastPassword = password; LastPhone = phoneName; Calls.Add("phone-open " + folderId);
                return PhoneAnswer;
            }
            public readonly List<string> Notes = new List<string>();
            public void Note(string title, string detail) { Notes.Add(title + " | " + detail); }
        }

        internal sealed class Reply { public int Code; public string Head = "", Body = ""; public string Cookie; public string Location; }

        internal static VeloraServer NewServer(FakeHost h)
        {
            string app = Runner.NewFolder("app");
            File.WriteAllText(Path.Combine(app, "index.html"), "<!doctype html><title>Velora</title>");
            Directory.CreateDirectory(Path.Combine(app, "css"));
            File.WriteAllText(Path.Combine(app, "css", "tokens.css"), ":root{}");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(app), "secret.txt"), "outside the app folder");
            VeloraServer s = new VeloraServer(h, app, "4.0.0-test", 0);
            s.Start();
            return s;
        }

        internal static Reply Call(VeloraServer s, string method, string path, string cookie, bool page, string host = null)
        {
            using (TcpClient c = new TcpClient("127.0.0.1", s.Port))
            {
                c.ReceiveTimeout = 40000;
                NetworkStream ns = c.GetStream();
                StringBuilder q = new StringBuilder();
                q.Append(method).Append(' ').Append(path).Append(" HTTP/1.1\r\nHost: ").Append(host ?? "127.0.0.1:" + s.Port).Append("\r\n");
                if (page) q.Append("Origin: http://127.0.0.1:").Append(s.Port).Append("\r\nX-Velora: 1\r\n");
                if (cookie != null) q.Append("Cookie: ").Append(VeloraServer.CookieName).Append('=').Append(cookie).Append("\r\n");
                if (method == "POST") q.Append("Content-Length: 0\r\n");
                q.Append("Connection: close\r\n\r\n");
                byte[] b = Encoding.ASCII.GetBytes(q.ToString()); ns.Write(b, 0, b.Length);
                MemoryStream ms = new MemoryStream(); ns.CopyTo(ms);
                string all = Encoding.UTF8.GetString(ms.ToArray());
                int split = all.IndexOf("\r\n\r\n");
                Reply r = new Reply { Head = all.Substring(0, split), Body = all.Substring(split + 4) };
                r.Code = int.Parse(r.Head.Split(' ')[1]);
                foreach (string line in r.Head.Split(new[] { "\r\n" }, StringSplitOptions.None))
                {
                    if (line.StartsWith("Set-Cookie: " + VeloraServer.CookieName + "=")) { string v = line.Substring(12 + VeloraServer.CookieName.Length + 1); r.Cookie = v.Substring(0, v.IndexOf(';')); }
                    if (line.StartsWith("Location: ")) r.Location = line.Substring(10);
                }
                return r;
            }
        }

        internal static string Field(string json, string name)
        {
            int i = json.IndexOf("\"" + name + "\":");
            if (i < 0) return null;
            i += name.Length + 3;
            if (json[i] == '"') { int e = json.IndexOf('"', i + 1); return json.Substring(i + 1, e - i - 1); }
            int end = i; while (end < json.Length && json[end] != ',' && json[end] != '}') end++;
            return json.Substring(i, end - i);
        }

        internal static string WindowSession(VeloraServer s)
        {
            string url = s.NewWindowEntry();
            Reply r = Call(s, "GET", url.Substring(url.IndexOf("/enter")), null, false);
            Runner.Equal(303, r.Code, "entry redirects");
            Runner.True(r.Cookie != null && r.Cookie.Length == 64, "entry sets a session cookie");
            return r.Cookie;
        }

        public static void Test_AppFrameIsOpen_ApiNeedsASession()
        {
            FakeHost h = new FakeHost(); using (VeloraServer s = NewServer(h))
            {
                Runner.Equal(200, Call(s, "GET", "/", null, false).Code, "app page");
                Runner.Equal(200, Call(s, "GET", "/app/css/tokens.css", null, false).Code, "app file");
                Reply hello = Call(s, "GET", "/api/v1/hello", null, false);
                Runner.True(hello.Code == 200 && Field(hello.Body, "session") == "null", "hello works without a session and says so");
                Runner.Equal(401, Call(s, "GET", "/api/v1/status", null, false).Code, "status needs a session (no folder names for strangers)");
                Runner.Equal(401, Call(s, "GET", "/api/library", null, false).Code, "gallery needs a session");
                Runner.True(Call(s, "GET", "/", null, false).Head.Contains("Cache-Control: no-store"), "replies are never cached");
            }
        }

        public static void Test_AppFiles_NoWayOut()
        {
            FakeHost h = new FakeHost(); using (VeloraServer s = NewServer(h))
            {
                foreach (string p in new[] { "/app/../secret.txt", "/app/..%5csecret.txt", "/app/css/../../secret.txt", "/app/CSS/tokens.css", "/app/css/tokens.css.bak", "/app/%2e%2e/secret.txt" })
                    Runner.Equal(404, Call(s, "GET", p, null, false).Code, "refused: " + p);
            }
        }

        public static void Test_WrongHost_IsRefused()
        {
            FakeHost h = new FakeHost(); using (VeloraServer s = NewServer(h))
            {
                Runner.Equal(421, Call(s, "GET", "/", null, false, "evil.example:" + s.Port).Code, "DNS-rebinding host refused");
                Runner.Equal(421, Call(s, "GET", "/", null, false, "127.0.0.1:1").Code, "wrong port in host refused");
            }
        }

        public static void Test_WindowEntry_WorksOnceAndGivesASession()
        {
            FakeHost h = new FakeHost(); using (VeloraServer s = NewServer(h))
            {
                string url = s.NewWindowEntry();
                string path = url.Substring(url.IndexOf("/enter"));
                Reply first = Call(s, "GET", path, null, false);
                Runner.True(first.Cookie != null, "first use lets the window in");
                Runner.True(first.Head.Contains("HttpOnly") && first.Head.Contains("SameSite=Strict"), "cookie is HttpOnly + SameSite=Strict");
                Runner.True(Call(s, "GET", path, null, false).Cookie == null, "second use of the same link does nothing");
                Reply st = Call(s, "GET", "/api/v1/status", first.Cookie, false);
                Runner.True(st.Code == 200 && st.Body.Contains("\"session\":\"window\"") && st.Body.Contains("Aespa"), "status with the session");
                Runner.Equal(401, Call(s, "GET", "/api/v1/status", new string('a', 64), false).Code, "a made-up session is refused");
            }
        }

        public static void Test_EntryRoute_OnlyInsideTheApp()
        {
            FakeHost h = new FakeHost(); using (VeloraServer s = NewServer(h))
            {
                string u = s.NewWindowEntry(); string p = u.Substring(u.IndexOf("/enter"));
                Runner.Equal("/#/vault/0123456789abcdef", Call(s, "GET", p + "&to=%23%2Fvault%2F0123456789abcdef", null, false).Location, "lands on the asked view");
                foreach (string evil in new[] { "%2F%2Fevil.example", "https%3A%2F%2Fevil.example", "%23%2F..%2F..%0d%0aSet-Cookie%3A%20x%3D1", "javascript%3Aalert(1)" })
                {
                    u = s.NewWindowEntry(); p = u.Substring(u.IndexOf("/enter"));
                    Reply r = Call(s, "GET", p + "&to=" + evil, null, false);
                    Runner.Equal("/", r.Location, "refused target " + evil);
                    Runner.True(!r.Head.Contains("x=1"), "no header injection");
                }
            }
        }

        public static void Test_Posts_NeedOriginAndHeader()
        {
            FakeHost h = new FakeHost(); using (VeloraServer s = NewServer(h))
            {
                string c = WindowSession(s);
                Runner.Equal(403, Call(s, "POST", "/api/v1/lock-all", c, false).Code, "a POST without the page's origin + header is refused");
                Runner.True(!h.Calls.Contains("lock-all"), "nothing was locked by the refused request");
                Runner.Equal(200, Call(s, "POST", "/api/v1/lock-all", c, true).Code, "the page itself can lock all");
                Runner.True(h.Calls.Contains("lock-all"), "the agent was asked to lock all");
                Runner.Equal(401, Call(s, "POST", "/api/v1/lock-all", null, true).Code, "no session, no locking");
            }
        }

        public static void Test_BrowserSession_OnlyAfterANativeYes()
        {
            FakeHost h = new FakeHost { AnswerWith = "allowed" }; using (VeloraServer s = NewServer(h))
            {
                Reply ask = Call(s, "POST", "/api/v1/prompts?kind=session", null, true);
                Runner.Equal(202, ask.Code, "asking is accepted");
                string id = Field(ask.Body, "id"), secret = Field(ask.Body, "secret");
                Runner.True(h.Calls.Contains("ask session "), "the agent showed its native question");
                Runner.Equal(404, Call(s, "GET", "/api/v1/prompts/" + id + "?wait=5", null, false).Code, "without the secret nobody reads the answer");
                Reply ans = Call(s, "GET", "/api/v1/prompts/" + id + "?wait=5&secret=" + secret, null, false);
                Runner.True(Field(ans.Body, "state") == "allowed", "answer: allowed");
                string enter = Field(ans.Body, "enter");
                Runner.True(enter != null && enter.StartsWith("/enter?t="), "an entry link is given");
                Reply e = Call(s, "GET", enter, null, false);
                Runner.True(e.Cookie != null, "the entry link gives a session");
                Runner.True(Call(s, "GET", "/api/v1/status", e.Cookie, false).Body.Contains("\"session\":\"browser\""), "it is a browser session");
                Runner.Equal(404, Call(s, "GET", "/api/v1/prompts/" + id + "?secret=" + secret, null, false).Code, "an answer is read once");
            }
        }

        public static void Test_BrowserSession_NoMeansNo_AndNoSpam()
        {
            FakeHost h = new FakeHost { AnswerWith = "refused" }; using (VeloraServer s = NewServer(h))
            {
                Reply ask = Call(s, "POST", "/api/v1/prompts?kind=session", null, true);
                Reply ans = Call(s, "GET", "/api/v1/prompts/" + Field(ask.Body, "id") + "?wait=5&secret=" + Field(ask.Body, "secret"), null, false);
                Runner.True(Field(ans.Body, "state") == "refused" && Field(ans.Body, "enter") == null, "refused: no entry link");
                Runner.Equal(429, Call(s, "POST", "/api/v1/prompts?kind=session", null, true).Code, "asking again at once is refused (no question spam)");
                Runner.Equal(0, s.SessionCount(null), "no session exists");
            }
        }

        public static void Test_OnlyOneWindowAsksAtATime()
        {
            FakeHost h = new FakeHost(); using (VeloraServer s = NewServer(h))      // the first question stays open
            {
                Runner.Equal(202, Call(s, "POST", "/api/v1/prompts?kind=session", null, true).Code, "first asks");
                Runner.Equal(409, Call(s, "POST", "/api/v1/prompts?kind=session", null, true).Code, "second is told someone is already asking");
            }
        }

        public static void Test_OpenPrompt_BelongsToItsSession()
        {
            FakeHost h = new FakeHost { AnswerWith = "allowed" }; using (VeloraServer s = NewServer(h))
            {
                string a = WindowSession(s), b = WindowSession(s);
                Runner.Equal(401, Call(s, "POST", "/api/v1/prompts?kind=open&folder=0123456789abcdef", null, true).Code, "no session: cannot ask to open");
                Reply ask = Call(s, "POST", "/api/v1/prompts?kind=open&folder=0123456789abcdef", a, true);
                Runner.Equal(202, ask.Code, "a session can ask to open a folder");
                Runner.True(h.Calls.Contains("ask open 0123456789abcdef"), "the agent got the folder id");
                string id = Field(ask.Body, "id");
                Runner.Equal(404, Call(s, "GET", "/api/v1/prompts/" + id, b, false).Code, "another window cannot read the answer");
                Runner.True(Field(Call(s, "GET", "/api/v1/prompts/" + id + "?wait=5", a, false).Body, "state") == "allowed", "the asker reads it");
            }
        }

        public static void Test_AgentBusy_IsReported()
        {
            FakeHost h = new FakeHost { Busy = "Answer the Velora window that is already open first." }; using (VeloraServer s = NewServer(h))
            {
                string c = WindowSession(s);
                Reply r = Call(s, "POST", "/api/v1/prompts?kind=open&folder=0123456789abcdef", c, true);
                Runner.True(r.Code == 409 && r.Body.Contains("already open"), "busy is passed to the page");
            }
        }

        public static void Test_LockOneFolder_AndUnknownFolder()
        {
            FakeHost h = new FakeHost(); using (VeloraServer s = NewServer(h))
            {
                string c = WindowSession(s);
                Runner.Equal(200, Call(s, "POST", "/api/v1/folders/0123456789abcdef/lock", c, true).Code, "lock one");
                Runner.True(h.Calls.Contains("lock 0123456789abcdef"), "agent locked that folder");
                Runner.Equal(409, Call(s, "POST", "/api/v1/folders/ffffffffffffffff/lock", c, true).Code, "unknown folder is an error");
            }
        }

        public static void Test_Events_WakeUpOnChange()
        {
            FakeHost h = new FakeHost(); using (VeloraServer s = NewServer(h))
            {
                string c = WindowSession(s);
                string v = Field(Call(s, "GET", "/api/v1/status", c, false).Body, "v");
                ThreadPool.QueueUserWorkItem(_ => { Thread.Sleep(300); s.Changed(); });
                DateTime t0 = DateTime.UtcNow;
                Reply e = Call(s, "GET", "/api/v1/events?since=" + v, c, false);
                double ms = (DateTime.UtcNow - t0).TotalMilliseconds;
                Runner.True(long.Parse(Field(e.Body, "v")) > long.Parse(v), "a newer version is reported");
                Runner.True(ms > 200 && ms < 5000, "it waited for the change and then answered at once (" + (int)ms + " ms)");
            }
        }

        public static void Test_SignOut_EndsTheSession()
        {
            FakeHost h = new FakeHost(); using (VeloraServer s = NewServer(h))
            {
                string c = WindowSession(s);
                Runner.Equal(200, Call(s, "POST", "/api/v1/session/end", c, true).Code, "sign out");
                Runner.Equal(401, Call(s, "GET", "/api/v1/status", c, false).Code, "the old cookie no longer works");
            }
        }

        public static void Test_Font_IsKept_EverythingElse_NeverStored()
        {
            string app = Runner.NewFolder("app-font");
            File.WriteAllText(Path.Combine(app, "index.html"), "<!doctype html><title>Velora</title>");
            Directory.CreateDirectory(Path.Combine(app, "css")); File.WriteAllText(Path.Combine(app, "css", "app.css"), "body{}");
            Directory.CreateDirectory(Path.Combine(app, "fonts")); File.WriteAllBytes(Path.Combine(app, "fonts", "roboto-flex-v1.woff"), new byte[] { 0x77, 0x4F, 0x46, 0x46 });
            File.WriteAllText(Path.Combine(app, "fonts", "OFL.txt"), "licence");
            using (VeloraServer s = new VeloraServer(new FakeHost(), app, "4.0.0-test", 0))
            {
                s.Start();
                Reply f = Call(s, "GET", "/app/fonts/roboto-flex-v1.woff", null, false);
                Runner.True(f.Code == 200 && f.Head.Contains("Content-Type: font/woff"), "the font is served (" + f.Code + ")");
                Runner.True(f.Head.Contains("Cache-Control: public, max-age=31536000, immutable") && !f.Head.Contains("no-store"), "the font is kept for a year (downloaded once)");
                Reply c = Call(s, "GET", "/app/css/app.css", null, false);
                Runner.True(c.Head.Contains("Cache-Control: no-store"), "everything else is never stored");
                Runner.Equal(404, Call(s, "GET", "/app/fonts/OFL.txt", null, false).Code, "only known file types are served");
            }
        }

        public static void Test_BrowserSession_ExpiresAfter8HoursAway()
        {
            using (VeloraServer s = NewServer(new FakeHost()))
            {
                string c = WindowSession(s);
                // make it a browser session last seen 9 hours ago (as if the tab was left behind overnight)
                System.Reflection.BindingFlags F = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
                System.Collections.IDictionary map = (System.Collections.IDictionary)typeof(VeloraServer).GetField("sessions", F).GetValue(s);
                foreach (object ses in map.Values)
                {
                    ses.GetType().GetField("Kind").SetValue(ses, "browser");
                    ses.GetType().GetField("LastSeen").SetValue(ses, DateTime.UtcNow.AddHours(-9));
                }
                Runner.Equal(401, Call(s, "GET", "/api/v1/status", c, false).Code, "a browser session away for 9 hours must ask again");
            }
        }

        internal static byte[] CallBytes(VeloraServer s, string path, string cookie)
        {
            using (TcpClient c = new TcpClient("127.0.0.1", s.Port))
            {
                NetworkStream ns = c.GetStream();
                byte[] q = Encoding.ASCII.GetBytes("GET " + path + " HTTP/1.1\r\nHost: 127.0.0.1:" + s.Port + "\r\nCookie: " + VeloraServer.CookieName + "=" + cookie + "\r\nConnection: close\r\n\r\n");
                ns.Write(q, 0, q.Length);
                MemoryStream ms = new MemoryStream(); ns.CopyTo(ms);
                byte[] all = ms.ToArray();
                for (int i = 0; i + 3 < all.Length; i++)
                    if (all[i] == 13 && all[i + 1] == 10 && all[i + 2] == 13 && all[i + 3] == 10) { byte[] body = new byte[all.Length - i - 4]; Array.Copy(all, i + 4, body, 0, body.Length); return body; }
                return new byte[0];
            }
        }

        public static void Test_MountedGallery_ServesOriginalsByteForByte_AndStopsWhenLocked()
        {
            FakeHost h = new FakeHost(); using (VeloraServer s = NewServer(h))
            {
                string folder = Runner.NewFolder("gallery");
                Directory.CreateDirectory(Path.Combine(folder, "Aespa"));
                string photo = Path.Combine(folder, "Aespa", "stage.jpg");
                using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(3000, 2000))
                {
                    using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp))
                    using (System.Drawing.Drawing2D.LinearGradientBrush br = new System.Drawing.Drawing2D.LinearGradientBrush(new System.Drawing.Rectangle(0, 0, 3000, 2000), System.Drawing.Color.HotPink, System.Drawing.Color.SkyBlue, 30f))
                        g.FillRectangle(br, 0, 0, 3000, 2000);
                    bmp.Save(photo, System.Drawing.Imaging.ImageFormat.Jpeg);
                }
                byte[] original = File.ReadAllBytes(photo);
                MuseDoor door = new MuseDoor(folder, "gallery", Path.GetTempPath());
                door.StartMounted(s.Port);
                s.Mount(door, Http.FolderId(folder));
                string c = WindowSession(s);
                string lib = "";
                for (int i = 0; i < 100; i++) { lib = Call(s, "GET", "/api/library", c, false).Body; if (!lib.Contains("\"loading\"")) break; Thread.Sleep(100); }
                Runner.True(lib.Contains("Aespa"), "the library lists the muse");
                byte[] served = CallBytes(s, "/o/0", c);
                Runner.Equal(original.Length, served.Length, "original size");
                Runner.True(Crypto.FixedTimeEquals(original, served), "the original is served byte for byte (quality never drops)");
                Runner.True(CallBytes(s, "/t/0", c).Length > 1000, "a grid copy is made");
                Runner.Equal(401, Call(s, "GET", "/o/0", null, false).Code, "no session, no photo");
                s.Unmount();
                Runner.True(door.Closed, "locking closes the gallery");
                Runner.Equal(401, Call(s, "GET", "/o/0", c, false).Code, "after locking even the window's session gets nothing");
            }
        }

        public static void Test_PromptKinds_AndFolderRules()
        {
            FakeHost h = new FakeHost(); using (VeloraServer s = NewServer(h))
            {
                string c = WindowSession(s);
                Runner.Equal(400, Call(s, "POST", "/api/v1/prompts?kind=format-disk&folder=0123456789abcdef", c, true).Code, "unknown kinds are refused");
                Runner.Equal(400, Call(s, "POST", "/api/v1/prompts?kind=activity", c, true).Code, "folder actions need a folder");
                Runner.Equal(400, Call(s, "POST", "/api/v1/prompts?kind=remove&folder=../../x", c, true).Code, "a malformed folder id is refused");
                Runner.Equal(202, Call(s, "POST", "/api/v1/prompts?kind=protect", c, true).Code, "protecting a new folder needs no folder");
                Runner.True(h.Calls.Contains("ask protect "), "the agent got it");
            }
        }

        public static void Test_AnswerCarriesData_OnlyToTheAsker()
        {
            FakeHost h = new FakeHost { AnswerWith = "allowed", Data = "{\"integrity\":\"OK\",\"entries\":[]}" }; using (VeloraServer s = NewServer(h))
            {
                string c = WindowSession(s);
                Reply ask = Call(s, "POST", "/api/v1/prompts?kind=activity&folder=0123456789abcdef", c, true);
                Reply ans = Call(s, "GET", "/api/v1/prompts/" + Field(ask.Body, "id") + "?wait=5", c, false);
                Runner.True(ans.Body.Contains("\"data\":{\"integrity\":\"OK\""), "the activity comes back with the answer");
            }
        }

        public static void Test_PhoneSettings_NeedASession()
        {
            FakeHost h = new FakeHost(); using (VeloraServer s = NewServer(h))
            {
                Runner.Equal(401, Call(s, "GET", "/api/v1/phone", null, false).Code, "no session: no phone settings");
                Runner.Equal(503, Call(s, "GET", "/api/v1/phone", WindowSession(s), false).Code, "no phone access in this test: says so");
            }
        }

        public static void Test_GalleryRoutes_WithoutAnOpenFolder()
        {
            FakeHost h = new FakeHost(); using (VeloraServer s = NewServer(h))
            {
                string c = WindowSession(s);
                Reply r = Call(s, "GET", "/api/library", c, false);
                Runner.True(r.Code == 401 && r.Body.Contains("locked"), "nothing mounted: locked");
            }
        }
    }
}
