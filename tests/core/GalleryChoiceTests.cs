// Velora - GalleryChoiceTests.cs (5.1.1): which folders and subfolders the gallery shows. Made-up folders under %TEMP% only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;
using SecureFolder;

namespace VeloraTests
{
    internal static class GalleryChoiceTests
    {
        const string A = "0123456789abcdef", B = "fedcba9876543210";

        static void Fresh()
        {
            GalleryChoice.FileOverride = Path.Combine(Runner.NewFolder("gchoice"), "gallery.dat");
        }

        public static void Test_GalleryChoice_DefaultShowsEverything()
        {
            Fresh();
            Runner.True(GalleryChoice.Shows(A), "a folder with no choice is shown");
            Runner.Equal(0, GalleryChoice.Skipped(A).Count, "and no subfolder is left out");
            Runner.True(!File.Exists(GalleryChoice.FileOverride), "nothing is written until a choice is made");
        }

        public static void Test_GalleryChoice_SetAndUnset()
        {
            Fresh();
            GalleryChoice.SetShows(A, false);
            string k = GalleryChoice.SubKey("Karina");
            GalleryChoice.SetSub(B, k, false);
            Runner.True(!GalleryChoice.Shows(A), "folder A is off");
            Runner.True(GalleryChoice.Shows(B), "folder B is still on");
            Runner.True(GalleryChoice.Skipped(B).Contains(k), "B's subfolder is left out");
            GalleryChoice.SetShows(A, true); GalleryChoice.SetSub(B, k, true);
            Runner.True(GalleryChoice.Shows(A) && GalleryChoice.Skipped(B).Count == 0, "switched back on");
            GalleryChoice.SetShows(A, false); GalleryChoice.Forget(A);
            Runner.True(GalleryChoice.Shows(A), "a forgotten folder is back to the default");
            bool threw = false; try { GalleryChoice.SetShows("..\\x", false); } catch (ArgumentException) { threw = true; }
            Runner.True(threw, "a bad folder id is refused");
            threw = false; try { GalleryChoice.SetSub(A, "Karina", false); } catch (ArgumentException) { threw = true; }
            Runner.True(threw, "a name instead of a code is refused");
        }

        public static void Test_GalleryChoice_FileIsEncrypted_NoNames()
        {
            Fresh();
            GalleryChoice.SetShows(A, false);
            GalleryChoice.SetSub(B, GalleryChoice.SubKey("Winter"), false);
            byte[] raw = File.ReadAllBytes(GalleryChoice.FileOverride);
            string asText = Encoding.UTF8.GetString(raw) + Encoding.Unicode.GetString(raw);
            Runner.True(!asText.Contains(A) && !asText.Contains(B), "the folder ids are not readable in the file");
            Runner.True(!asText.Contains("Winter") && !asText.Contains(GalleryChoice.SubKey("Winter")), "nor the subfolder or its code");
            Runner.True(!GalleryChoice.Shows(A), "but the app reads it back");
            File.WriteAllBytes(GalleryChoice.FileOverride, new byte[] { 1, 2, 3 });
            Runner.True(GalleryChoice.Shows(A), "a damaged file = everything shown (nothing is hidden by accident)");
        }

        public static void Test_GalleryChoice_Subfolders_FollowTheScanRules()
        {
            string f = Runner.NewFolder("gsubs");
            foreach (string n in new[] { "Winter", "aespa", "Karina" }) Directory.CreateDirectory(Path.Combine(f, n));
            Directory.CreateDirectory(Path.Combine(f, LibraryStore.DirName));
            List<string[]> subs = GalleryChoice.Subfolders(f);
            Runner.Equal(3, subs.Count, "three subfolders, Velora's own folder not listed");
            Runner.Equal("aespa", subs[0][0], "sorted by name, any case");
            Runner.Equal(GalleryChoice.SubKey("Winter"), subs[2][1], "each with its code");
            Runner.Equal(0, GalleryChoice.Subfolders(Path.Combine(f, "nope")).Count, "a missing folder gives an empty list");
        }

        /// <summary>5.1.2: each subfolder carries its picture count (all levels, pictures only, dot folders skipped).</summary>
        public static void Test_GalleryChoice_Subfolders_CountPictures()
        {
            string f = Runner.NewFolder("gcount");
            string w = Path.Combine(f, "Winter"); Directory.CreateDirectory(Path.Combine(w, "2024"));
            Directory.CreateDirectory(Path.Combine(w, ".hidden"));
            File.WriteAllText(Path.Combine(w, "a.jpg"), "x"); File.WriteAllText(Path.Combine(w, "b.PNG"), "x");
            File.WriteAllText(Path.Combine(w, "2024", "c.webp"), "x"); File.WriteAllText(Path.Combine(w, "notes.txt"), "x");
            File.WriteAllText(Path.Combine(w, ".hidden", "d.jpg"), "x");
            Directory.CreateDirectory(Path.Combine(f, "Empty"));
            List<string[]> subs = GalleryChoice.Subfolders(f);
            Runner.Equal("0", subs[0][2], "an empty subfolder counts 0");
            Runner.Equal("3", subs[1][2], "pictures at every level, not text files, not dot folders");
        }

        public static void Test_GalleryChoice_SetAllSubs()
        {
            Fresh();
            string[] keys = { GalleryChoice.SubKey("Winter"), GalleryChoice.SubKey("Karina") };
            GalleryChoice.SetAllSubs(A, keys, false);
            Runner.Equal(2, GalleryChoice.Skipped(A).Count, "untick all");
            GalleryChoice.SetAllSubs(A, keys, true);
            Runner.Equal(0, GalleryChoice.Skipped(A).Count, "tick all");
            bool threw = false; try { GalleryChoice.SetAllSubs("Not an id", keys, true); } catch (ArgumentException) { threw = true; }
            Runner.True(threw, "a bad folder id is refused");
        }

        /// <summary>The gallery leaves out an unticked subfolder; its photos stay on disk.</summary>
        public static void Test_GalleryChoice_ScanLeavesOutUntickedSubfolder()
        {
            Fresh();
            string f = Runner.NewFolder("gscan");
            foreach (string n in new[] { "Aespa", "Ive" })
            {
                Directory.CreateDirectory(Path.Combine(f, n));
                using (Bitmap b = new Bitmap(40, 30)) { using (Graphics g = Graphics.FromImage(b)) g.Clear(Color.Teal); b.Save(Path.Combine(f, n, "a.jpg"), ImageFormat.Jpeg); }
            }
            string id = Http.FolderId(f);
            GalleryChoice.SetSub(id, GalleryChoice.SubKey("Ive"), false);
            using (VeloraServer s = ServerTests.NewServer(new ServerTests.FakeHost()))
            {
                string cookie = ServerTests.WindowSession(s);
                MuseDoor door = new MuseDoor(f, Path.GetFileName(f), Path.GetTempPath());
                door.ChoiceId = id;
                door.StartMounted(s.Port);
                s.Mount(door, id);
                string lib = "";
                for (int i = 0; i < 100; i++)
                {
                    lib = ServerTests.Call(s, "GET", "/api/library", cookie, false).Body;
                    if (!lib.Contains("\"loading\"") && lib.Contains("Aespa")) break;
                    Thread.Sleep(100);
                }
                Runner.True(lib.Contains("Aespa"), "the ticked subfolder is in the gallery");
                Runner.True(!lib.Contains("\"Ive\""), "the unticked one is not");
                Runner.True(File.Exists(Path.Combine(f, "Ive", "a.jpg")), "its photo is untouched on disk");
                // ticked again: it comes back
                GalleryChoice.SetSub(id, GalleryChoice.SubKey("Ive"), true);
                door.ReloadChoice();
                for (int i = 0; i < 100 && !lib.Contains("\"Ive\""); i++) { Thread.Sleep(100); lib = ServerTests.Call(s, "GET", "/api/library", cookie, false).Body; }
                Runner.True(lib.Contains("\"Ive\""), "ticked again, the subfolder is back in the gallery");
                // a heart on a photo of a subfolder that is left out stays saved, but is not sent while it is hidden
                string ive = lib.Substring(lib.IndexOf("\"Ive\"")); ive = ive.Substring(ive.IndexOf("[[\"") + 3, 12);
                Runner.Equal(200, ServerTests.Call(s, "POST", "/api/favs?key=" + ive + "&on=1", cookie, true).Code, "a heart on Ive's photo");
                GalleryChoice.SetSub(id, GalleryChoice.SubKey("Ive"), false); door.ReloadChoice();
                for (int i = 0; i < 100 && lib.Contains("\"Ive\""); i++) { Thread.Sleep(100); lib = ServerTests.Call(s, "GET", "/api/library", cookie, false).Body; }
                Runner.True(!lib.Contains(ive), "while Ive is left out, neither the photo nor its heart is sent");
                GalleryChoice.SetSub(id, GalleryChoice.SubKey("Ive"), true); door.ReloadChoice();
                for (int i = 0; i < 100 && !lib.Contains("\"Ive\""); i++) { Thread.Sleep(100); lib = ServerTests.Call(s, "GET", "/api/library", cookie, false).Body; }
                Runner.True(lib.Contains("\"favs\":[\"" + ive + "\"]"), "back again: the heart was kept");
                door.Dispose();
            }
        }

        sealed class Host : IVeloraHost, IGalleryFolders
        {
            public string Root; public readonly List<string> Changed = new List<string>();
            public string StatusJson() { return "{\"folders\":[]}"; }
            public string Ask(VeloraPrompt p) { return "no"; }
            public string Lock(string id) { return null; }
            public string LockAll() { return null; }
            public PhoneOpenResult PhoneOpen(string a, string b, string c) { return PhoneOpenResult.Of("error", ""); }
            public void Note(string t, string d) { }
            public List<string[]> GalleryFolders()
            {
                return new List<string[]> { new[] { A, "Aespa", "open", Root }, new[] { B, "Locked one", "locked", null } };
            }
            public void GalleryChoiceChanged(string id) { Changed.Add(id); }
        }

        public static void Test_GalleryChoice_ServerRoute()
        {
            Fresh();
            Host h = new Host { Root = Runner.NewFolder("groute") };
            Directory.CreateDirectory(Path.Combine(h.Root, "Winter"));
            string app = Runner.NewFolder("app");
            File.WriteAllText(Path.Combine(app, "index.html"), "<!doctype html><title>Velora</title>");
            using (VeloraServer s = new VeloraServer(h, app, "4.0.0-test", 0))
            {
                s.Start();
                Runner.Equal(401, ServerTests.Call(s, "GET", "/api/v1/gallery-folders", null, false).Code, "needs a session");
                string c = ServerTests.WindowSession(s);
                ServerTests.Reply g = ServerTests.Call(s, "GET", "/api/v1/gallery-folders", c, true);
                Runner.Equal(200, g.Code, "the laptop's window can read it");
                Runner.True(g.Body.Contains("\"Winter\"") && g.Body.Contains("\"on\":true"), "the open folder lists its subfolder, ticked: " + g.Body);
                Runner.True(g.Body.Contains("\"Locked one\"") && !g.Body.Substring(g.Body.IndexOf("Locked one")).Contains("subs"), "a locked folder shows no subfolders");
                string k = GalleryChoice.SubKey("Winter");
                Runner.Equal(200, ServerTests.Call(s, "POST", "/api/v1/gallery-folders?id=" + A + "&sub=" + k + "&on=0", c, true).Code, "untick a subfolder");
                Runner.True(GalleryChoice.Skipped(A).Contains(k) && h.Changed.Contains(A), "stored and the gallery told");
                Runner.Equal(400, ServerTests.Call(s, "POST", "/api/v1/gallery-folders?id=" + B + "&sub=" + k + "&on=0", c, true).Code, "a locked folder's subfolders cannot be chosen");
                Runner.Equal(400, ServerTests.Call(s, "POST", "/api/v1/gallery-folders?id=" + A + "&sub=aaaaaaaaaaaa&on=0", c, true).Code, "an unknown subfolder is refused");
                Runner.Equal(400, ServerTests.Call(s, "POST", "/api/v1/gallery-folders?id=1111111111111111&show=0", c, true).Code, "an unknown folder is refused");
                Runner.Equal(200, ServerTests.Call(s, "POST", "/api/v1/gallery-folders?id=" + A + "&all=1", c, true).Code, "tick all");
                Runner.Equal(0, GalleryChoice.Skipped(A).Count, "every subfolder shown again");
                Runner.Equal(200, ServerTests.Call(s, "POST", "/api/v1/gallery-folders?id=" + A + "&all=0", c, true).Code, "untick all");
                Runner.True(GalleryChoice.Skipped(A).Contains(k), "every subfolder left out");
                Runner.Equal(400, ServerTests.Call(s, "POST", "/api/v1/gallery-folders?id=" + B + "&all=0", c, true).Code, "a locked folder cannot be ticked all");
                Runner.True(ServerTests.Call(s, "GET", "/api/v1/gallery-folders", c, true).Body.Contains("\"photos\":0"), "subfolders carry a picture count");
                Runner.Equal(200, ServerTests.Call(s, "POST", "/api/v1/gallery-folders?id=" + B + "&show=0", c, true).Code, "switch a folder off");
                Runner.True(!GalleryChoice.Shows(B), "stored");
            }
        }
    }
}
