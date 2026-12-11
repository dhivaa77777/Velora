// Velora - tests/core/MusicTests.cs (4.5.5): "My songs" - the songs in a music folder (D:\Music\Pop) played by Velora's player.
// Only audio files of the folders in music-folders.txt are listed; a song is reached by an opaque id; a Range request works (a player starts
// at once and can jump about); a protected folder is never read; nothing at all without a session.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using SecureFolder;

namespace VeloraTests
{
    public static class MusicTests
    {
        private static byte[] Bytes(int n, int seed) { byte[] b = new byte[n]; for (int i = 0; i < n; i++) b[i] = (byte)((i * 31 + seed) & 255); return b; }

        /// <summary>A music folder with a few songs, a text file and a nested folder; and its folders file.</summary>
        private static string Make(out string listFile, out string songsDir)
        {
            string root = Runner.NewFolder("music");
            songsDir = Path.Combine(root, "Pop"); Directory.CreateDirectory(songsDir);
            File.WriteAllBytes(Path.Combine(songsDir, "aespa - Drama.mp3"), Bytes(200000, 1));
            File.WriteAllBytes(Path.Combine(songsDir, "IVE - LOVE DIVE.mp3"), Bytes(5000, 2));
            File.WriteAllBytes(Path.Combine(songsDir, "No Artist Here.m4a"), Bytes(3000, 3));
            File.WriteAllText(Path.Combine(songsDir, "notes.txt"), "not a song");
            File.WriteAllBytes(Path.Combine(songsDir, "photo.jpg"), Bytes(100, 4));
            string deeper = Path.Combine(songsDir, "Solo", "Extra"); Directory.CreateDirectory(deeper);
            File.WriteAllBytes(Path.Combine(deeper, "LISA - MONEY.mp3"), Bytes(4000, 5));
            string tooDeep = Path.Combine(deeper, "Way", "Down"); Directory.CreateDirectory(tooDeep);
            File.WriteAllBytes(Path.Combine(tooDeep, "Hidden - Far.mp3"), Bytes(1000, 6));
            listFile = Path.Combine(root, "music-folders.txt");
            File.WriteAllText(listFile, "# my songs\r\n" + songsDir + "\r\n");
            return root;
        }

        public static void Test_Music_ListsOnlySongs_WithArtistAndTitle()
        {
            string list, dir; Make(out list, out dir);
            MusicLibrary m = new MusicLibrary(list);
            List<string> problems; List<MusicTrack> t = m.Tracks(out problems);
            Runner.Equal(4, t.Count, "four songs (two mp3, the m4a, one inside two folders); no txt/jpg, nothing deeper than two levels");
            Runner.True(problems.Count == 0, "no problems");
            MusicTrack drama = t.Find(x => x.Title == "Drama");
            Runner.True(drama != null && drama.Artist == "aespa" && drama.Ext == "mp3" && drama.Size == 200000, "artist and title come from 'Artist - Title'");
            MusicTrack alone = t.Find(x => x.Title == "No Artist Here");
            Runner.True(alone != null && alone.Artist == "", "a name without ' - ' is only a title");
            Runner.True(t[0].Artist == "" && t[1].Artist == "aespa", "sorted by artist, then title");
            Runner.True(drama.Id.Length == 16 && m.Find(drama.Id) != null && m.Find(drama.Id).Path == drama.Path, "found again by its id");
            Runner.True(new MusicLibrary(list).Find(drama.Id) != null, "the id is the same next time (a hash of the path)");
            string json = m.Json();
            Runner.True(json.Contains("\"title\":\"Drama\"") && json.Contains("\"folders\":[\"Pop\"]") && !json.Contains(dir) && !json.Contains(drama.Path.Replace("\\", "\\\\")), "the list shows the folder NAME and no path");
        }

        public static void Test_Music_IdsOnly_NeverAPath()
        {
            string list, dir; Make(out list, out dir);
            MusicLibrary m = new MusicLibrary(list);
            Runner.True(m.Find(null) == null && m.Find("") == null && m.Find("..") == null, "no id");
            Runner.True(m.Find("..\\..\\windows\\win.ini") == null && m.Find("c:\\windows\\win.ini") == null, "a path is not an id");
            Runner.True(m.Find("0123456789abcdef") == null && m.Find("0123456789ABCDEF") == null, "an unknown id finds nothing");
            Runner.True(m.Find(MusicLibrary.IdOf(Path.Combine(dir, "notes.txt"))) == null, "even the right hash of a file that is not a song finds nothing");
        }

        public static void Test_Music_ProtectedFolder_NeverRead()
        {
            string list, dir; string root = Make(out list, out dir);
            // 1. the music folder IS a protected folder, or lies inside one: not used at all
            foreach (string prot in new[] { dir, root })
            {
                MusicLibrary m = new MusicLibrary(list) { ProtectedPaths = () => new[] { prot } };
                List<string> problems; List<MusicTrack> t = m.Tracks(out problems);
                Runner.True(t.Count == 0 && problems.Count == 1 && problems[0].Contains("protected"), "the music folder is (or is inside) a protected one: nothing read (" + prot + ")");
            }
            // 1b. a protected folder INSIDE the music folder: that part is skipped, the rest plays
            MusicLibrary inner = new MusicLibrary(list) { ProtectedPaths = () => new[] { Path.Combine(dir, "Solo") } };
            List<string> pi; List<MusicTrack> ti = inner.Tracks(out pi);
            Runner.True(ti.Count == 3 && ti.TrueForAll(x => !x.Path.Contains("Solo")) && pi.Count == 0, "a protected folder inside the music folder is skipped, the other songs play (" + ti.Count + ")");
            // 2. cannot tell which folders are protected = do not read
            MusicLibrary bad = new MusicLibrary(list) { ProtectedPaths = () => { throw new Exception("helper not answering"); } };
            List<string> p2; Runner.True(bad.Tracks(out p2).Count == 0, "if the protected list cannot be read, nothing is read");
            // 3. a different, unrelated protected folder changes nothing
            MusicLibrary ok = new MusicLibrary(list) { ProtectedPaths = () => new[] { Path.Combine(Path.GetTempPath(), "somewhere-else") } };
            Runner.True(ok.Tracks(out p2).Count == 4, "an unrelated protected folder does not matter");
            // 4. (5.0.1) read once, then the list cannot be read for a moment: the last list is used (the songs do not vanish)
            int calls = 0;
            MusicLibrary flaky = new MusicLibrary(list) { ProtectedPaths = () => { if (++calls > 1) throw new Exception("busy"); return new[] { Path.Combine(Path.GetTempPath(), "somewhere-else") }; } };
            Runner.True(flaky.Tracks(out p2).Count == 4, "first read: the songs");
            File.SetLastWriteTimeUtc(list, DateTime.UtcNow.AddSeconds(5));                 // forces a new scan
            Runner.True(flaky.Tracks(out p2).Count == 4 && calls > 1, "the list could not be read the second time: the last one is used, the songs stay");
            // 5. (5.0.3) Velora still starting (the list is not known yet): nothing is read and it says why; once the list is known the
            //    songs come back within about 2 s (not after 20) - and no change of the folders file is needed for that
            bool ready = false;
            MusicLibrary starting = new MusicLibrary(list) { ProtectedPaths = () => { if (!ready) throw new InvalidOperationException("Velora is still starting"); return new[] { Path.Combine(Path.GetTempPath(), "somewhere-else") }; } };
            Runner.True(starting.Tracks(out p2).Count == 0 && p2.Count == 1 && p2[0].Contains("still starting") && p2[0].Contains("could not check the protected folders"), "still starting: no song is read, and the reason says so (" + string.Join(" | ", p2) + ")");
            ready = true;
            Runner.True(starting.Tracks(out p2).Count == 0, "the answer is kept for a moment (no new scan at once)");
            System.Threading.Thread.Sleep(2300);
            Runner.True(starting.Tracks(out p2).Count == 4 && p2.Count == 0, "about 2 s later it looks again by itself: the songs are back");
        }

        public static void Test_Music_MissingFolder_IsReported_NotFatal()
        {
            string root = Runner.NewFolder("music-missing");
            string list = Path.Combine(root, "music-folders.txt");
            File.WriteAllText(list, Path.Combine(root, "nowhere") + "\r\n\r\n   \r\n");
            MusicLibrary m = new MusicLibrary(list);
            List<string> problems; Runner.True(m.Tracks(out problems).Count == 0 && problems.Count == 1 && problems[0].Contains("not found"), "reported, no crash");
            Runner.True(m.Json().Contains("\"tracks\":[]"), "an empty list");
            // 5.0.3 (review problem 6): the problem names the folder only - the list also goes to the phone
            Runner.True(problems[0] == "nowhere - not found" && !m.Json().Contains(":\\\\") && !m.Json().Contains(root.Replace("\\", "\\\\")), "the problem names the folder, never its path: " + problems[0]);
            Runner.True(MusicLibrary.NoPaths("Access to the path 'D:\\Music\\Pop\\x.mp3' is denied.") == "Access to the path '(a path)' is denied.", "a Windows error text loses its path: " + MusicLibrary.NoPaths("Access to the path 'D:\\Music\\Pop\\x.mp3' is denied."));
            Runner.True(MusicLibrary.Label("D:\\Music\\Pop\\") == "Pop" && MusicLibrary.Label("D:\\") == "D:", "folder labels");
            Runner.True(new MusicLibrary(Path.Combine(root, "no-such-file.txt")).Tracks(out problems).Count == 0, "no folders file = no songs");
        }

        // ---- over the server ----
        private sealed class Raw { public int Code; public string Head, ContentRange; public byte[] Body; }

        private static Raw Get(VeloraServer s, string path, string cookie, string range, string method = "GET")
        {
            using (TcpClient c = new TcpClient("127.0.0.1", s.Port))
            {
                c.ReceiveTimeout = 30000;
                NetworkStream ns = c.GetStream();
                string q = method + " " + path + " HTTP/1.1\r\nHost: 127.0.0.1:" + s.Port + "\r\n" + (cookie != null ? "Cookie: " + VeloraServer.CookieName + "=" + cookie + "\r\n" : "")
                    + (range != null ? "Range: " + range + "\r\n" : "") + "Connection: close\r\n\r\n";
                byte[] b = Encoding.ASCII.GetBytes(q); ns.Write(b, 0, b.Length);
                MemoryStream ms = new MemoryStream(); ns.CopyTo(ms);
                byte[] all = ms.ToArray();
                string text = Encoding.GetEncoding(28591).GetString(all);
                int split = text.IndexOf("\r\n\r\n");
                Raw r = new Raw { Head = text.Substring(0, split), Body = new byte[all.Length - split - 4] };
                Array.Copy(all, split + 4, r.Body, 0, r.Body.Length);
                r.Code = int.Parse(r.Head.Split(' ')[1]);
                foreach (string line in r.Head.Split(new[] { "\r\n" }, StringSplitOptions.None)) if (line.StartsWith("Content-Range: ")) r.ContentRange = line.Substring(15);
                return r;
            }
        }

        // ---- 6.4: the owner's own folders (Settings > My songs) and the song analyser ----
        public static void Test_Music_AddAndRemoveFolders_SafeAndKeepsTheFile()
        {
            string root = Runner.NewFolder("music-add");
            string a = Path.Combine(root, "A"), b = Path.Combine(root, "B"), inner = Path.Combine(a, "Inner"), prot = Path.Combine(root, "Prot");
            foreach (string d in new[] { a, b, inner, prot }) Directory.CreateDirectory(d);
            File.WriteAllBytes(Path.Combine(a, "x - one.mp3"), Bytes(3000, 1)); File.WriteAllBytes(Path.Combine(b, "y - two.mp3"), Bytes(3000, 2));
            string list = Path.Combine(root, "music-folders.txt");
            File.WriteAllText(list, "# my own note\r\n");
            MusicLibrary m = new MusicLibrary(list);
            m.ProtectedPaths = () => new[] { prot };
            Runner.True(m.AddFolder(a) == null, "a normal folder is added");
            Runner.True(m.AddFolder(a) != null && m.AddFolder(inner) != null, "the same folder, or one inside it, is refused (its songs are already used)");
            Runner.True(m.AddFolder(root) != null, "a folder that CONTAINS one already used is refused too");
            Runner.True(m.AddFolder(Path.Combine(root, "nowhere")) != null, "a folder that is not there is refused");
            Runner.True(m.AddFolder(prot) != null && m.AddFolder(Path.Combine(prot, "sub")) != null, "a protected folder is refused");
            Runner.True(m.AddFolder("\\\\server\\share\\music") != null, "a network folder is refused");
            Runner.True(m.AddFolder(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) != null, "a Windows folder is refused");
            Runner.True(m.AddFolder(b) == null, "a second folder is added");
            List<string> p; Runner.Equal(2, m.Tracks(out p).Count, "both folders play at once (the list was re-read)");
            string text = File.ReadAllText(list);
            Runner.True(text.Contains("# my own note") && text.Contains(a) && text.Contains(b), "the file keeps the owner's own note and has both folders");
            string json = m.FoldersJson();
            Runner.True(json.Contains("\"songs\":1") && json.Contains("\"name\":\"A\"") && json.Contains("\"max\":20"), "the laptop sees each folder with its song count: " + json);
            Runner.True(m.RemoveFolder(0) == null, "the first folder is taken off");
            Runner.True(m.Tracks(out p).Count == 1 && File.Exists(Path.Combine(a, "x - one.mp3")), "its song is gone from the list but the file is untouched");
            Runner.True(File.ReadAllText(list).Contains("# my own note") && !File.ReadAllText(list).Contains(a), "the note stays, the folder is gone");
            Runner.True(m.RemoveFolder(5) != null && m.RemoveFolder(-1) != null, "a position that is not there is refused");
        }

        public static void Test_Music_Analysis_OnlyForKnownSongs_PlainNumbersOnly()
        {
            string list, dir; Make(out list, out dir);
            MusicLibrary m = new MusicLibrary(list);
            List<string> p; MusicTrack drama = m.Tracks(out p).Find(x => x.Title == "Drama");
            string good = "{\"v\":1,\"bpm\":120,\"strength\":0.42,\"key\":\"A minor\",\"feel\":\"driving\",\"dur\":201.5,\"loud\":44.2,\"beats\":[0.5,1.0,1.5,2.0],\"sec\":[1,1.2,0.4]}";
            Runner.True(m.SaveAnalysis(drama.Id, good) == null, "a proper result is kept");
            string all = m.AnalysisJson();
            Runner.True(all.Contains(drama.Id) && all.Contains("\"bpm\":120") && all.Contains("\"sz\":200000"), "and given back with the size of the song: " + all);
            Runner.True(!all.Contains(dir.Replace("\\", "/")) && !all.Contains(Path.GetFileName(drama.Path)), "no path or file name is in it");
            Runner.True(m.SaveAnalysis("0000000000000000", good) != null && m.SaveAnalysis("../x", good) != null, "a song that is not on the list: refused");
            foreach (string bad in new[] { "", "{}x", "[1]", "{\"a\":\"<script>\"}", "{\"bpm\":1e9}", "{\"key\":\"C:\\\\Windows\"}", "{\"BPM\":1}", "{\"beats\":[1,2,\"x\"]}", new string(' ', 30000) })
                Runner.True(m.SaveAnalysis(drama.Id, bad) != null, "refused: " + (bad.Length > 30 ? "a huge text" : bad));
            Runner.True(m.SaveAnalysis(drama.Id, "{\"v\":1,\"sz\":5,\"bpm\":99}") == null && m.AnalysisJson().Contains("\"sz\":200000") && !m.AnalysisJson().Contains("\"sz\":5"), "a size sent by the page is never believed: the laptop writes the real one");
            File.WriteAllBytes(drama.Path, Bytes(210000, 9));
            Runner.True(new MusicLibrary(list).AnalysisJson() == "{}", "a song that changed (new size) is not trusted: it will be listened to again");
            File.WriteAllBytes(drama.Path, Bytes(200000, 1));
            MusicLibrary m2 = new MusicLibrary(list); List<string> p2; m2.Tracks(out p2);
            Runner.True(m2.SaveAnalysis(drama.Id, good) == null, "kept again");
            File.Delete(drama.Path);
            Runner.True(new MusicLibrary(list).AnalysisJson() == "{}", "a song that is gone takes its result with it");
        }

        public static void Test_Music_Server_FoldersAndAnalysis_PhoneReadsOnly()
        {
            string list, dir; Make(out list, out dir);
            using (BeamTests.HttpRig rig = new BeamTests.HttpRig())
            {
                rig.Server.Music = new MusicLibrary(list);
                List<string> p; MusicTrack t = rig.Server.Music.Tracks(out p)[1];
                string body = "{\"v\":1,\"bpm\":100}";
                Runner.Equal(401, BeamTests.Remote(rig, "GET", "/api/v1/music/analysis", null, null).Code, "no pairing: nothing");
                Runner.Equal(403, BeamTests.Remote(rig, "GET", "/api/v1/music/folders", rig.Cookie, null).Code, "a phone never sees the laptop's folder paths");
                Runner.Equal(403, BeamTests.Remote(rig, "POST", "/api/v1/music/folders/remove?i=0", rig.Cookie, null).Code, "a phone cannot take a folder off");
                Runner.Equal(403, BeamTests.Remote(rig, "POST", "/api/v1/music/analysis/" + t.Id, rig.Cookie, Encoding.UTF8.GetBytes(body)).Code, "a phone cannot save a result");
                Runner.Equal(200, BeamTests.Remote(rig, "GET", "/api/v1/music/analysis", rig.Cookie, null).Code, "a phone may read what was heard (for its own beat features)");
                Runner.Equal(1, rig.Server.Music.Folders().Count, "the list is untouched");
                string c = rig.LaptopCookie;
                Runner.Equal(200, Get(rig.Server, "/api/v1/music/folders", c, null).Code, "the laptop sees its folders");
                Runner.True(Encoding.UTF8.GetString(Get(rig.Server, "/api/v1/music/folders", c, null).Body).Contains("\"songs\":4"), "with the number of songs");
                Runner.Equal(401, Get(rig.Server, "/api/v1/music/folders", null, null).Code, "no session: no folders");
                Runner.Equal(401, Post(rig.Server, "/api/v1/music/analysis/" + t.Id, null, body).Code, "no session: no saving");
                Runner.Equal(200, Post(rig.Server, "/api/v1/music/analysis/" + t.Id, c, body).Code, "the laptop saves what it heard");
                Runner.True(Encoding.UTF8.GetString(Get(rig.Server, "/api/v1/music/analysis", c, null).Body).Contains("\"bpm\":100"), "and reads it back");
                Runner.Equal(400, Post(rig.Server, "/api/v1/music/folders/remove?i=x", c, "").Code, "a position that is not a number");
                Runner.Equal(409, Post(rig.Server, "/api/v1/music/analysis/" + t.Id, c, "{\"x\":\"<b>\"}").Code, "a result that is not plain numbers is refused");
            }
        }

        private static Raw Post(VeloraServer s, string path, string cookie, string body)
        {
            using (TcpClient c = new TcpClient("127.0.0.1", s.Port))
            {
                c.ReceiveTimeout = 30000;
                NetworkStream ns = c.GetStream();
                byte[] bb = Encoding.UTF8.GetBytes(body ?? "");
                string q = "POST " + path + " HTTP/1.1\r\nHost: 127.0.0.1:" + s.Port + "\r\nOrigin: http://127.0.0.1:" + s.Port + "\r\nX-Velora: 1\r\n" + (cookie != null ? "Cookie: " + VeloraServer.CookieName + "=" + cookie + "\r\n" : "") + "Content-Length: " + bb.Length + "\r\nConnection: close\r\n\r\n";
                byte[] b = Encoding.ASCII.GetBytes(q); ns.Write(b, 0, b.Length); ns.Write(bb, 0, bb.Length);
                MemoryStream ms = new MemoryStream(); ns.CopyTo(ms);
                byte[] all = ms.ToArray();
                string text = Encoding.GetEncoding(28591).GetString(all);
                int split = text.IndexOf("\r\n\r\n");
                Raw r = new Raw { Head = text.Substring(0, split), Body = new byte[all.Length - split - 4] };
                Array.Copy(all, split + 4, r.Body, 0, r.Body.Length);
                r.Code = int.Parse(r.Head.Split(' ')[1]);
                return r;
            }
        }

        public static void Test_Music_Server_NeedsASession()
        {
            string list, dir; Make(out list, out dir);
            using (VeloraServer s = ServerTests.NewServer(new ServerTests.FakeHost()))
            {
                s.Music = new MusicLibrary(list);
                List<string> p0; string id = s.Music.Tracks(out p0)[1].Id;
                Runner.Equal(401, Get(s, "/api/v1/music/library", null, null).Code, "no session: no list");
                Runner.Equal(401, Get(s, "/api/v1/music/file/" + id, null, null).Code, "no session: no song");
                Runner.Equal(401, Get(s, "/api/v1/music/file/" + id, "not-a-real-session", null).Code, "a wrong session: no song");
            }
        }

        public static void Test_Music_Server_PlaysWithRange()
        {
            string list, dir; Make(out list, out dir);
            using (VeloraServer s = ServerTests.NewServer(new ServerTests.FakeHost()))
            {
                s.Music = new MusicLibrary(list);
                string c = ServerTests.WindowSession(s);
                Raw lib = Get(s, "/api/v1/music/library", c, null);
                string json = Encoding.UTF8.GetString(lib.Body);
                Runner.True(lib.Code == 200 && json.Contains("\"title\":\"LOVE DIVE\"") && json.Contains("\"artist\":\"IVE\""), "the list, with a session");
                List<string> p1; MusicTrack drama = s.Music.Tracks(out p1).Find(x => x.Title == "Drama");
                byte[] whole = File.ReadAllBytes(drama.Path);
                string url = "/api/v1/music/file/" + drama.Id;

                Raw all = Get(s, url, c, null);
                Runner.True(all.Code == 200 && all.Head.Contains("Content-Type: audio/mpeg") && all.Head.Contains("Accept-Ranges: bytes") && all.Body.Length == whole.Length, "the whole song, as audio/mpeg");
                Runner.True(Runner.Contains(all.Body, whole) && all.Body.Length == whole.Length, "every byte of it");
                Raw head = Get(s, url, c, null, "HEAD");
                Runner.True(head.Code == 200 && head.Body.Length == 0 && head.Head.Contains("Content-Length: " + whole.Length), "HEAD: the size, no body");

                Raw from = Get(s, url, c, "bytes=1000-1999");
                Runner.True(from.Code == 206 && from.ContentRange == "bytes 1000-1999/" + whole.Length && from.Body.Length == 1000 && from.Body[0] == whole[1000] && from.Body[999] == whole[1999], "a piece from the middle");
                Raw open = Get(s, url, c, "bytes=199000-");
                Runner.True(open.Code == 206 && open.Body.Length == 1000 && open.ContentRange == "bytes 199000-199999/200000", "from a point to the end");
                Raw tail = Get(s, url, c, "bytes=-500");
                Runner.True(tail.Code == 206 && tail.Body.Length == 500 && tail.Body[0] == whole[whole.Length - 500], "the last 500 bytes");
                Raw beyond = Get(s, url, c, "bytes=999999-");
                Runner.True(beyond.Code == 416 && beyond.ContentRange == "bytes */200000", "past the end: 416 with the size");
                Raw crazy = Get(s, url, c, "bytes=abc-def");
                Runner.True(crazy.Code == 416, "nonsense: 416");
                Raw clipped = Get(s, url, c, "bytes=199990-999999999");
                Runner.True(clipped.Code == 206 && clipped.Body.Length == 10, "an end past the file is cut to the file");

                Runner.Equal(404, Get(s, "/api/v1/music/file/0000000000000000", c, null).Code, "an unknown id");
                Runner.Equal(404, Get(s, "/api/v1/music/file/..%2f..%2fwindows%2fwin.ini", c, null).Code, "a path is not an id");
                Runner.Equal(404, Get(s, "/api/v1/music/file/" + MusicLibrary.IdOf(Path.Combine(dir, "notes.txt")), c, null).Code, "a file that is not a song");
            }
        }
    }
}
