// Velora - tests/core/AtelierTests.cs: ATELIER (7.2.0). Which PCs get it (a graphics card of its own with room enough),
// and keeping one of its videos: only a video, only inside the open folder, never over a file; a phone (7.6.0) may keep one there
// too, but can never name a place on this PC or take one out without the yes.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using SecureFolder;

namespace VeloraTests
{
    public static class AtelierTests
    {
        static List<GpuChip> One(string name, uint vendor, long ownMb)
        {
            return new List<GpuChip> { GpuEngine.Make(name, vendor, 0x1234, ownMb, 0, 1, 0) };
        }

        public static void Test_Atelier_OnlyWithACardOfItsOwn()
        {
            List<GpuChip> both = new List<GpuChip> { GpuEngine.Make("Intel(R) UHD Graphics", 0x8086, 0x9a68, 128, 0, 65357, 0),
                GpuEngine.Make("NVIDIA GeForce RTX 2050", 0x10de, 0x25ad, 3962, 0, 70726, 0) };
            Runner.True(AtelierEngine.Can(both), "a laptop with an RTX 2050 has Atelier");
            Runner.True(!AtelierEngine.Can(One("Intel(R) UHD Graphics", 0x8086, 128)), "a built-in Intel chip does not");
            Runner.True(!AtelierEngine.Can(One("AMD Radeon(TM) Graphics", 0x1002, 4096)), "a Ryzen's built-in graphics does not, however much memory it is given");
            Runner.True(!AtelierEngine.Can(One("NVIDIA GeForce MX350", 0x10de, 2004)), "a small card with 2 GB does not");
            Runner.True(!AtelierEngine.Can(new List<GpuChip>()), "no chip listed: no Atelier");
        }

        private static string Post(VeloraServer s, string path, string cookie, byte[] body, string site)
        {
            using (TcpClient c = new TcpClient("127.0.0.1", s.Port))
            {
                c.ReceiveTimeout = 30000;
                NetworkStream ns = c.GetStream();
                byte[] head = Encoding.ASCII.GetBytes("POST " + path + " HTTP/1.1\r\nHost: 127.0.0.1:" + s.Port + "\r\nCookie: " + VeloraServer.CookieName + "=" + cookie
                    + "\r\nOrigin: http://127.0.0.1:" + s.Port + "\r\nSec-Fetch-Site: " + site + "\r\nX-Velora: 1\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n");
                ns.Write(head, 0, head.Length); ns.Write(body, 0, body.Length);
                MemoryStream ms = new MemoryStream(); ns.CopyTo(ms);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        private static int Code(string reply) { return int.Parse(reply.Split(' ')[1]); }

        /// <summary>What the door answers a paired phone (its pairing and origin are the phone tests' business).</summary>
        private static int Phone(MuseDoor door, string what, string query, byte[] body)
        {
            HttpReq r = new HttpReq(); r.Remote = true; r.Method = "POST"; r.Query = query; r.Body = body;
            MemoryStream reply = new MemoryStream();
            typeof(MuseDoor).GetMethod(what, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(door, new object[] { reply, r, false });
            return Code(Encoding.UTF8.GetString(reply.ToArray()));
        }

        public static void Test_Atelier_AFolderOfOnesOwnChoosing()
        {
            byte[] mp4 = new byte[64]; Encoding.ASCII.GetBytes("ftypisom").CopyTo(mp4, 4);
            string dir = Runner.NewFolder("atelier-out");
            string name = AtelierEngine.KeepIn("\"" + dir + "\"", "Ann", "oil", "mp4", mp4);           // "Copy as path" brings quotes
            Runner.True(File.Exists(Path.Combine(dir, name)) && name.StartsWith("Ann (Oil) - "), "kept straight in that folder: " + name);
            Runner.True(AtelierEngine.KeepIn(dir, "Ann", "oil", "mp4", mp4) != name, "never over a file");
            Runner.True(AtelierEngine.CheckOutside(Path.Combine(dir, "nothing here")) != null, "a folder that is not there");
            Runner.True(AtelierEngine.CheckOutside("Videos") != null && AtelierEngine.CheckOutside("\\\\server\\share") != null, "not a full path on this PC");
            Runner.True(AtelierEngine.CheckOutside(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) != null, "not one of Windows' own");
        }

        /// <summary>7.6.3: Charcoal & white chalk and Sumi-e ink wash each name a saved video like every other style does.</summary>
        public static void Test_Atelier_NewStylesNameTheirVideo()
        {
            byte[] mp4 = new byte[64]; Encoding.ASCII.GetBytes("ftypisom").CopyTo(mp4, 4);
            string dir = Runner.NewFolder("atelier-charcoal");
            string name = AtelierEngine.KeepIn(dir, "Ann", "charcoal", "mp4", mp4);
            Runner.True(name.StartsWith("Ann (Charcoal) - "), "its own word, like every other style: " + name);
            string dir2 = Runner.NewFolder("atelier-sumi");
            string name2 = AtelierEngine.KeepIn(dir2, "Ann", "sumi", "mp4", mp4);
            Runner.True(name2.StartsWith("Ann (Sumi-e) - "), "its own word too: " + name2);
            string dir3 = Runner.NewFolder("atelier-lino");
            string name3 = AtelierEngine.KeepIn(dir3, "Ann", "lino", "mp4", mp4);
            Runner.True(name3.StartsWith("Ann (Linocut) - "), "and Linocut: " + name3);
        }

        public static void Test_Atelier_ThePictureReader()
        {
            byte[] blank = new byte[200 * 200];
            List<int[]> none = FaceFinder.Find(blank, 200, 200);
            Runner.True(none == null || none.Count == 0, "a blank sheet has no face");
            Runner.True(FaceFinder.Find(new byte[10], 200, 200) == null, "bytes that are not the picture: not looked at");
            string folder = Runner.NewFolder("atelier-reader");
            using (VeloraServer s = ServerTests.NewServer(new ServerTests.FakeHost()))
            {
                string cookie = ServerTests.WindowSession(s);
                MuseDoor door = new MuseDoor(folder, Path.GetFileName(folder), Path.GetTempPath());
                door.StartMounted(s.Port);
                s.Mount(door, Http.FolderId(folder));
                try
                {
                    string ok = Post(s, "/api/atelier/faces?w=200&h=200", cookie, blank, "same-origin");
                    Runner.True(Code(ok) == 200 && ok.Contains("\"faces\":"), "the reader answers with the faces it found");
                    Runner.Equal(400, Code(Post(s, "/api/atelier/faces?w=300&h=200", cookie, blank, "same-origin")), "a size that does not fit is refused");
                    Runner.True(Code(Post(s, "/api/atelier/faces?w=200&h=200", cookie, blank, "cross-site")) != 200, "another website may not ask");
                }
                finally { try { door.Dispose(); } catch { } }
            }
        }

        public static void Test_Atelier_TheAppMayAskTwiceForOneDownload()
        {
            System.Reflection.MethodInfo again = typeof(MuseDoor).GetMethod("FirstOfTwo", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            HttpReq app = new HttpReq(); app.Headers["User-Agent"] = "Mozilla/5.0 (Linux; Android 16) VeloraApp/1.5 (code 6)";
            HttpReq browser = new HttpReq(); browser.Headers["User-Agent"] = "Mozilla/5.0 (Linux; Android 16) Chrome/140";
            object[] a = new object[] { app, false };
            Runner.True((bool)again.Invoke(null, a), "the app's screen asks: the link stays");
            Runner.True(!(bool)again.Invoke(null, a), "the app saves it: now the link is gone");
            Runner.True(!(bool)again.Invoke(null, new object[] { browser, false }), "a browser gets it once");
        }

        public static void Test_Atelier_KeepsAVideoInsideTheFolder()
        {
            string folder = Runner.NewFolder("atelier");
            byte[] mp4 = new byte[64]; Encoding.ASCII.GetBytes("ftypisom").CopyTo(mp4, 4);
            using (VeloraServer s = ServerTests.NewServer(new ServerTests.FakeHost()))
            {
                string cookie = ServerTests.WindowSession(s);
                MuseDoor door = new MuseDoor(folder, Path.GetFileName(folder), Path.GetTempPath());
                door.StartMounted(s.Port);
                s.Mount(door, Http.FolderId(folder));
                try
                {
                    string kept = Path.Combine(folder, AtelierEngine.VideoFolder);
                    Runner.Equal(200, Code(Post(s, "/api/atelier?muse=Ann&ext=mp4", cookie, mp4, "same-origin")), "a video is kept");
                    Runner.Equal(200, Code(Post(s, "/api/atelier?muse=Ann&ext=mp4", cookie, mp4, "same-origin")), "and a second one");
                    Runner.Equal(2, Directory.GetFiles(kept, "Ann - *.mp4").Length, "the second never overwrites the first");
                    Runner.Equal(400, Code(Post(s, "/api/atelier?muse=Ann&ext=mp4", cookie, Encoding.ASCII.GetBytes("MZ this is a program, not a video"), "same-origin")), "something that is not a video is refused");
                    Runner.Equal(400, Code(Post(s, "/api/atelier?muse=Ann&ext=exe", cookie, mp4, "same-origin")), "so is any other kind of file name");
                    Runner.Equal(403, Code(Post(s, "/api/atelier?muse=Ann&ext=mp4", cookie, mp4, "cross-site")), "another website cannot send one");
                    Runner.Equal(200, Code(Post(s, "/api/atelier?muse=..%5C..%5Coutside&ext=mp4", cookie, mp4, "same-origin")), "a name with a path in it");
                    Runner.Equal(3, Directory.GetFiles(kept).Length, "...still lands inside the videos folder");
                    Runner.Equal(200, Code(Post(s, "/api/atelier?muse=Bea&style=oil&ext=mp4", cookie, mp4, "same-origin")), "a painting's video");
                    Runner.Equal(1, Directory.GetFiles(kept, "Bea (Oil) - *.mp4").Length, "its name says which style");
                    Runner.Equal(200, Code(Post(s, "/api/atelier?muse=Cee&style=..%5Cx&ext=mp4", cookie, mp4, "same-origin")), "a made-up style");
                    Runner.Equal(1, Directory.GetFiles(kept, "Cee - *.mp4").Length, "...is simply left out of the name");

                    Runner.Equal(403, Phone(door, "AtelierSave", "muse=Ann&ext=mp4&to=" + Uri.EscapeDataString(Runner.NewFolder("atelier-phone-out")), mp4), "a phone cannot name a place on this PC");
                    Runner.Equal(403, Phone(door, "AtelierSave", "check=1&to=C%3A%5CUsers", new byte[0]), "nor ask about one");
                    Runner.Equal(403, Phone(door, "AtelierSend", "permit=made-up&muse=Ann&ext=mp4", mp4), "no video goes to a phone without the yes");
                    Runner.Equal(200, Phone(door, "AtelierSave", "muse=Dee&ext=mp4", mp4), "a phone keeps one in the open folder");
                    Runner.Equal(1, Directory.GetFiles(kept, "Dee - *.mp4").Length, "...inside the videos folder");
                }
                finally { try { door.Dispose(); } catch { } }
            }
        }
    }
}
