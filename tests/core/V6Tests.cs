// Velora - tests/core/V6Tests.cs (6.0): made-up data under %TEMP% only. WRITTEN, NOT RUN until the owner says "run the tests".
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SecureFolder;

namespace VeloraTests
{
    public static class V6Tests
    {
        private static string Temp() { string d = Path.Combine(Path.GetTempPath(), "velora-v6-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); return d; }

        public static void Test_Sealed_File_Offers_Copy_After_Main_And_Newer_Main_Wins()
        {
            string d = Temp();
            try
            {
                string f = Path.Combine(d, "x.dat"); byte[] data = Encoding.ASCII.GetBytes("hello certificate");
                Safety.WriteSealed(f, data);
                Runner.True(File.Exists(f + ".sum") && File.Exists(f + ".copy"), "checksum and copy sit beside the file");
                Runner.True(File.ReadAllText(f) == "hello certificate", "the main file keeps its exact old format");
                File.WriteAllText(f, "written by an older Velora after a rollback");
                List<byte[]> c = Safety.Candidates(f);
                Runner.True(c.Count == 2 && Encoding.ASCII.GetString(c[0]).StartsWith("written by an older") && Encoding.ASCII.GetString(c[1]) == "hello certificate",
                    "the main file is tried first (a newer state is never replaced by a stale copy); the copy only follows");
                File.Delete(f);
                c = Safety.Candidates(f);
                Runner.True(c.Count == 1 && Encoding.ASCII.GetString(c[0]) == "hello certificate", "a missing main file falls back to the copy");
            }
            finally { try { Directory.Delete(d, true); } catch { } }
        }

        public static void Test_Sealed_File_Without_Sidecars_Reads_As_Is()
        {
            string d = Temp();
            try
            {
                string f = Path.Combine(d, "old.dat"); File.WriteAllText(f, "from 5.2.3");
                List<byte[]> c = Safety.Candidates(f);
                Runner.True(c.Count == 1 && Encoding.ASCII.GetString(c[0]) == "from 5.2.3", "a file made by an older Velora is read as it is");
            }
            finally { try { Directory.Delete(d, true); } catch { } }
        }

        private static int RawStatus(VeloraServer s, string method, string path, string cookie, string extraHeader)
        {
            using (System.Net.Sockets.TcpClient c = new System.Net.Sockets.TcpClient("127.0.0.1", s.Port))
            {
                c.ReceiveTimeout = 20000;
                System.Net.Sockets.NetworkStream ns = c.GetStream();
                string q = method + " " + path + " HTTP/1.1\r\nHost: 127.0.0.1:" + s.Port + "\r\nOrigin: http://127.0.0.1:" + s.Port + "\r\nX-Velora: 1\r\nCookie: " + VeloraServer.CookieName + "=" + cookie + "\r\n"
                    + (extraHeader ?? "") + (method == "POST" ? "Content-Length: 0\r\n" : "") + "Connection: close\r\n\r\n";
                byte[] bytes = Encoding.ASCII.GetBytes(q); ns.Write(bytes, 0, bytes.Length);
                MemoryStream ms = new MemoryStream(); ns.CopyTo(ms);
                return int.Parse(Encoding.UTF8.GetString(ms.ToArray()).Split(' ')[1]);
            }
        }

        public static void Test_Gallery_Refuses_A_Request_Another_Site_Started()
        {
            string folder = Runner.NewFolder("xsite");
            using (VeloraServer s = ServerTests.NewServer(new ServerTests.FakeHost()))
            {
                string cookie = ServerTests.WindowSession(s);
                MuseDoor door = new MuseDoor(folder, Path.GetFileName(folder), Path.GetTempPath());
                door.StartMounted(s.Port);
                s.Mount(door, Http.FolderId(folder));
                try
                {
                    Runner.Equal(403, RawStatus(s, "POST", "/api/marks?keys=0123456789ab&kind=r&value=3&on=1", cookie, "Sec-Fetch-Site: cross-site\r\n"), "a mark request that another website started is refused");
                    Runner.Equal(403, RawStatus(s, "GET", "/api/places", cookie, "Sec-Fetch-Site: cross-site\r\n"), "so is the places list");
                    Runner.True(RawStatus(s, "GET", "/api/places", cookie, "Sec-Fetch-Site: same-origin\r\n") != 403, "the page's own request (same-origin) is not refused");
                }
                finally { try { door.Dispose(); } catch { } }
            }
        }

        private static string GpsJpeg(string dir, string name, bool withGps, string ns, string ew)
        {
            string path = Path.Combine(dir, name);
            using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(40, 30))
            {
                string plain = Path.Combine(dir, "plain-" + name); bmp.Save(plain, System.Drawing.Imaging.ImageFormat.Jpeg);
                if (!withGps) { File.Move(plain, path); return path; }
                using (FileStream src = File.OpenRead(plain))
                {
                    System.Windows.Media.Imaging.BitmapDecoder dec = System.Windows.Media.Imaging.BitmapDecoder.Create(src, System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                    System.Windows.Media.Imaging.BitmapFrame fr = System.Windows.Media.Imaging.BitmapFrame.Create(dec.Frames[0]);
                    System.Windows.Media.Imaging.BitmapMetadata md = new System.Windows.Media.Imaging.BitmapMetadata("jpg");
                    md.SetQuery("/app1/ifd/gps", new System.Windows.Media.Imaging.BitmapMetadata("gps"));
                    md.SetQuery("/app1/ifd/gps/{ulong=1}", ns);
                    md.SetQuery("/app1/ifd/gps/{ulong=2}", new ulong[] { (1UL << 32) | 12UL, (1UL << 32) | 30UL, (100UL << 32) | 0UL });      // 12 deg 30 min 0 s = 12.5
                    md.SetQuery("/app1/ifd/gps/{ulong=3}", ew);
                    md.SetQuery("/app1/ifd/gps/{ulong=4}", new ulong[] { (1UL << 32) | 77UL, (1UL << 32) | 15UL, (1UL << 32) | 0UL });         // 77 deg 15 min = 77.25
                    System.Windows.Media.Imaging.JpegBitmapEncoder enc = new System.Windows.Media.Imaging.JpegBitmapEncoder();
                    enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(fr, null, md, null));
                    using (FileStream o = File.Create(path)) enc.Save(o);
                }
                File.Delete(plain);
            }
            return path;
        }

        public static void Test_Places_Reads_The_Position_A_Photo_Carries()
        {
            string d = Temp();
            try
            {
                string pn; try { pn = GpsJpeg(d, "north-east.jpg", true, "N", "E"); } catch (Exception ex) { throw new Exception("making the test photo: " + ex.Message); }
                int[] a; try { a = MuseDoor.ReadPosition(pn); } catch (Exception ex) { throw new Exception("reading it: " + ex.Message); }
                Runner.True(a != null && a[0] == 125000 && a[1] == 772500, "12 deg 30 min N and 77 deg 15 min E read as 12.5000 / 77.2500 (got " + (a == null ? "nothing" : a[0] + " / " + a[1]) + ")");
                int[] c = MuseDoor.ReadPosition(GpsJpeg(d, "south-west.jpg", true, "S", "W"));
                Runner.True(c != null && c[0] == -125000 && c[1] == -772500, "south and west are negative (got " + (c == null ? "nothing" : c[0] + " / " + c[1]) + ")");
                Runner.True(MuseDoor.ReadPosition(GpsJpeg(d, "none.jpg", false, null, null)) == null, "a photo with no position gives nothing");
                File.WriteAllText(Path.Combine(d, "broken.jpg"), "not a picture");
                bool threw = false; try { MuseDoor.ReadPosition(Path.Combine(d, "broken.jpg")); } catch { threw = true; }
                Runner.True(threw, "a broken file makes the reader throw (the page-side worker catches that and records no position)");
            }
            finally { try { Directory.Delete(d, true); } catch { } }
        }

        public static void Test_Scan_Counts_Without_Names()
        {
            string d = Temp();
            try
            {
                File.WriteAllText(Path.Combine(d, "a.txt"), "x");
                SafetyReport r = Safety.Scan(d, 1000);
                Runner.True(r.Total == 0 && r.Summary().IndexOf("a.txt") < 0, "a plain folder has nothing to report and the summary has no names");
                List<string> files = new List<string>(Safety.SafeFiles(d));
                Runner.True(files.Count == 1, "SafeFiles lists the plain file");
            }
            finally { try { Directory.Delete(d, true); } catch { } }
        }

        public static void Test_Marks_Are_Validated_And_Kept()
        {
            string d = Temp();
            try
            {
                LibraryStore s = new LibraryStore(d);
                string why; List<string> k = new List<string> { "0123456789ab" };
                Runner.True(s.SetMarks(k, "r", "4", true, false, out why), "a 4-star rating is accepted");
                Runner.True(!s.SetMarks(k, "r", "9", true, false, out why), "a 9-star rating is refused");
                Runner.True(!s.SetMarks(new List<string> { "zz" }, "r", "3", true, false, out why), "a bad photo key is refused");
                Runner.True(s.SetMarks(k, "t", "holiday", true, false, out why) && s.SetMarks(k, "t", "family", true, false, out why), "two tags on one photo");
                string json = s.MarksJson(null);
                Runner.True(json.Contains("\"r\",\"4\"") && json.Contains("holiday") && json.Contains("family"), "the marks come back in the library JSON");
                Runner.True(s.SetMarks(k, "t", "holiday", false, false, out why) && s.MarksJson(null).IndexOf("holiday") < 0, "a tag can be removed alone");
                Runner.True(File.Exists(Path.Combine(d, ".velora", "marks.txt")), "marks live only in .velora");
                s.SetMarks(k, "v", "20000", true, false, out why);
                Runner.True(s.SetMarks(new List<string>(), "v", "", true, true, out why) && s.MarksJson(null).IndexOf("\"v\"") < 0, "forgetting what was viewed clears only the v marks");
                Runner.True(s.MarksJson(null).Contains("\"r\",\"4\""), "other marks survive");
            }
            finally { try { Directory.Delete(d, true); } catch { } }
        }

        public static void Test_Suggested_Password_Is_Long_And_Different()
        {
            string a = ProtectOptions.Suggest(), b = ProtectOptions.Suggest();
            Runner.True(a.Length >= 24 && a != b, "a suggested password is long and not repeated");
        }
    }
}
