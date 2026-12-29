// Velora - tools/DevHost.cs: a stand-in agent for trying the app in a browser while developing. Sample folders only
// (no real folder is ever read or changed); native questions are answered "yes" by itself after a short pause.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using SecureFolder;

namespace VeloraDev
{
    public static class Dev
    {

        /// <summary>6.8.11: the phone-hotspot way as the dev server shows it (the dev server's own test door is not a PhoneServer): awake until the Conductor rests it.</summary>
        private sealed class DevWay : ILink
        {
            private readonly string id, label; private volatile bool resting;
            public DevWay(string id, string label) { this.id = id; this.label = label; }
            public string Id { get { return id; } }
            public string Label { get { return label; } }
            public bool Enabled { get { return true; } }
            public bool NetworkPresent { get { return true; } }
            public bool Busy { get { return false; } }
            public LinkState State { get { return resting ? LinkState.Resting : LinkState.Active; } }
            public void Wake() { resting = false; }
            public string Rest() { resting = true; return null; }
            public void EndLive() { }
            public void Refresh() { }
        }
        sealed class F { public string Id, Name, State; public bool Hard, Enc, Hide, Rec; public int Auto = -1, Wrong; public long Last, Out, Tamper; }

        sealed class Host : IVeloraHost, IGalleryFolders
        {
            public VeloraServer Server;
            MuseDoor current;                                            // the sample gallery that is mounted now
            void MountSample(F f)
            {
                if (Server.GalleryFolder == f.Id || !GalleryChoice.Shows(f.Id)) return;   // 5.1.1: a folder kept out of the gallery never mounts
                MuseDoor d = new MuseDoor(SampleGallery(), f.Name, Path.GetTempPath(), paths => true);   // sample photos only; saving one asks nothing, as in the app
                d.ChoiceId = f.Id;
                d.OpenFolder = id => { lock (folders) return folders.Exists(x => x.Id == id && x.State == "open") ? SampleGallery() : null; };
                d.StartMounted(Server.Port);
                Server.Mount(d, f.Id); current = d;
            }
            // 5.1.1 Settings > Gallery folders: an open sample folder lists the sample gallery's subfolders
            public List<string[]> GalleryFolders()
            {
                lock (folders) return folders.ConvertAll(f => new[] { f.Id, f.Name, f.State, f.State == "open" ? SampleGallery() : null });
            }
            public void GalleryChoiceChanged(string id)
            {
                if (Server.GalleryFolder != id) return;
                if (!GalleryChoice.Shows(id)) Server.Unmount(); else if (current != null) current.ReloadChoice();
            }
            readonly List<F> folders = new List<F>();
            public Host()
            {
                long now = (DateTime.UtcNow.Ticks - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks) / 10000;
                folders.Add(new F { Id = Http.FolderId(@"D:\Sample\Aespa"), Name = "Aespa", State = "locked", Hard = true, Enc = true, Hide = true, Rec = true, Last = now - 3600000 * 5, Wrong = 2 });
                folders.Add(new F { Id = Http.FolderId(@"D:\Sample\Travel 2026"), Name = "Travel 2026", State = "locked", Hard = true, Auto = 15, Last = now - 86400000L * 3 });
                folders.Add(new F { Id = Http.FolderId(@"D:\Sample\Family"), Name = "Family", State = "locked", Last = now - 86400000L * 40, Out = 0, Tamper = now - 86400000L });
            }
            public string StatusJson()
            {
                lock (folders)
                {
                    StringBuilder sb = new StringBuilder("{\"helper\":true,\"idleMinutes\":5,\"panicKey\":\"Win+Alt+L\",\"pcLock\":true,\"phone\":false,\"folders\":[");
                    for (int i = 0; i < folders.Count; i++)
                    {
                        F f = folders[i]; if (i > 0) sb.Append(',');
                        sb.Append("{\"id\":\"" + f.Id + "\",\"name\":" + Http.Json(f.Name) + ",\"state\":\"" + f.State + "\",\"gallery\":" + (Server.GalleryFolder == f.Id ? "true" : "false") + ",\"inGallery\":" + B(GalleryChoice.Shows(f.Id))
                            + ",\"hardened\":" + B(f.Hard) + ",\"encrypted\":" + B(f.Enc) + ",\"hidden\":" + B(f.Hide) + ",\"recovery\":" + B(f.Rec) + ",\"autoLock\":" + f.Auto
                            + ",\"securing\":\"\",\"lastOpened\":" + f.Last + ",\"wrongSinceOpened\":" + f.Wrong + ",\"attemptsLeft\":" + (3 - Math.Min(2, f.Wrong)) + ",\"lockedOutUntil\":" + f.Out + ",\"tamperRepaired\":" + f.Tamper + "}");
                    }
                    return sb.Append("]}").ToString();
                }
            }
            static string B(bool b) { return b ? "true" : "false"; }
            F Find(string id) { lock (folders) return folders.Find(x => x.Id == id); }
            public string Lock(string id) { F f = Find(id); if (f == null) return "No such folder."; lock (folders) f.State = "locked"; if (Server.GalleryFolder == id) Server.Unmount(); return null; }
            public string LockAll() { lock (folders) foreach (F f in folders) f.State = "locked"; Server.Unmount(); return null; }
            /// <summary>The sample folders' password for "typed on the phone" (the dev host has no helper): 3 wrong = locked out, like the real one.</summary>
            public const string PhonePassword = "dev-password-123";
            readonly List<string> notes = new List<string>();
            public List<string> Notes { get { lock (notes) return new List<string>(notes); } }
            public void Note(string title, string detail) { lock (notes) notes.Add(title); Console.WriteLine("  [note in every folder's log] " + title); }

            public PhoneOpenResult PhoneOpen(string folderId, string password, string phoneName)
            {
                F f = Find(folderId);
                if (f == null) return PhoneOpenResult.Of("error", "That folder is not available.");
                long now = (DateTime.UtcNow.Ticks - 621355968000000000L) / 10000;
                lock (folders)
                {
                    if (f.State == "open") return PhoneOpenResult.Of("allowed", "");
                    if (f.Out > now) { PhoneOpenResult lo = PhoneOpenResult.Of("lockedout", "Locked out after 3 wrong attempts."); lo.LockedUntilMs = f.Out; return lo; }
                    if (password != PhonePassword)
                    {
                        f.Wrong++;
                        if (f.Wrong >= 3) { f.Out = now + 3600000; PhoneOpenResult lo = PhoneOpenResult.Of("lockedout", "Locked out after 3 wrong attempts."); lo.LockedUntilMs = f.Out; Server.Changed(); return lo; }
                        PhoneOpenResult w = PhoneOpenResult.Of("wrong", "Wrong password. " + (3 - f.Wrong) + " attempts left."); w.AttemptsLeft = 3 - f.Wrong; Server.Changed(); return w;
                    }
                    f.State = "open"; f.Wrong = 0; f.Last = now;
                }
                Thread.Sleep(600);                                         // a real folder takes a moment
                MountSample(f);
                Console.WriteLine("  [no window] " + f.Name + " opened from the phone " + phoneName);
                Server.Changed();
                return PhoneOpenResult.Of("allowed", "");
            }

            public string Ask(VeloraPrompt p)
            {
                Console.WriteLine("  [native window] " + p.Kind + " " + (p.FolderId ?? ""));
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    Thread.Sleep(1200);
                    F f = p.FolderId != null ? Find(p.FolderId) : null;
                    if (p.Kind == "open" && f != null)
                    {
                        lock (folders) { f.State = "open"; f.Wrong = 0; f.Last = (DateTime.UtcNow.Ticks - 621355968000000000L) / 10000; }
                        MountSample(f);
                    }
                    if (p.Kind == "beam-inbox" || p.Kind == "beam-pick") { BeamAnswer(p); Server.Changed(); return; }   // 6.3 Beam
                    if (p.Kind == "atelier-folder") { string to = Path.Combine(Path.GetTempPath(), "velora-dev-atelier"); Directory.CreateDirectory(to); p.Finish("allowed", "", "{\"path\":" + Http.Json(to) + "}"); return; }
                    if (p.Kind == "home-mark") { string why = HomeJudge.MarkNow(p.Info ?? "", null); p.Finish(why == null ? "allowed" : "error", why ?? ""); Server.Changed(); return; }   // 6.8.10: stands in for the Yes window
                    if (p.Kind == "master") { p.Finish("allowed", ""); Server.Changed(); return; }                // 7.0.0: stands in for the native master-password windows (nothing real is asked or set in the dev server)
                    if (p.Kind == "rejector-unblock") { bool gone = Rejector.Remove(p.Info ?? ""); p.Finish(gone ? "allowed" : "error", gone ? "" : "That entry is not on the list any more."); Server.Changed(); return; }   // 6.8.6: stands in for the Open-password window
                    string data = p.Kind == "activity" ? Activity(f) : null;
                    p.Finish("allowed", "", data);
                    Server.Changed();
                });
                return null;
            }
            /// <summary>6.3 Beam: the stand-in for the laptop's folder and file windows (throwaway folders in %TEMP% only).</summary>
            void BeamAnswer(VeloraPrompt p)
            {
                BeamEngine be = Server.Beam;
                if (p.Kind == "beam-inbox")
                {
                    string inbox = Path.Combine(Path.GetTempPath(), "velora-dev-beam-inbox"); Directory.CreateDirectory(inbox);
                    string why = be.SetInbox(inbox);
                    p.Finish(why == null ? "allowed" : "error", why ?? "");
                }
                else
                {
                    string dir = Path.Combine(Path.GetTempPath(), "velora-dev-beam-send"); Directory.CreateDirectory(dir);
                    string file = Path.Combine(dir, "hello from the laptop.bin");
                    byte[] data = new byte[3 * 1024 * 1024 + 17]; new Random(5).NextBytes(data); File.WriteAllBytes(file, data);
                    BeamBatch made; BeamResult res = be.Offer(new List<string> { file }, out made);
                    p.Finish(res.Code == 200 ? "allowed" : "error", res.Code == 200 ? "" : res.Error);
                }
            }

            static string Activity(F f)
            {
                DateTime t = DateTime.Now;
                string[] lines = {
                    "OK",
                    t.AddDays(-2).ToString("yyyy-MM-dd HH:mm:ss") + "\t" + f.Name + "\tOpened\t",
                    t.AddDays(-2).AddMinutes(20).ToString("yyyy-MM-dd HH:mm:ss") + "\t" + f.Name + "\tCopied out 2 photos\t" + Convert.ToBase64String(Encoding.UTF8.GetBytes("stage 1.jpg -> Desktop\nstage 2.jpg -> Desktop")),
                    t.AddDays(-2).AddMinutes(31).ToString("yyyy-MM-dd HH:mm:ss") + "\t" + f.Name + "\tAuto-locked after 5 minutes\t",
                    t.AddDays(-1).ToString("yyyy-MM-dd HH:mm:ss") + "\t" + f.Name + "\tWrong Open password\t",
                    t.AddHours(-3).ToString("yyyy-MM-dd HH:mm:ss") + "\t" + f.Name + "\tPasted in 4 photos\t",
                    t.AddHours(-1).ToString("yyyy-MM-dd HH:mm:ss") + "\t-\tPanic key: all locked\t",
                    t.AddMinutes(-40).ToString("yyyy-MM-dd HH:mm:ss") + "\t" + f.Name + "\t12 items added\t",
                    t.AddMinutes(-20).ToString("yyyy-MM-dd HH:mm:ss") + "\t" + f.Name + "\tBeam: received 3 files\t",
                    t.AddMinutes(-2).ToString("yyyy-MM-dd HH:mm:ss") + "\t" + f.Name + "\tOpened in the gallery\t"
                };
                // a stand-in watcher: one new line arrives at the first look after the log was read
                bool told = false;
                ActivityWatch.Tail = ticket =>
                {
                    if (told) return new string[0];
                    told = true;
                    return new[] { "OK", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\t" + f.Name + "\t2 items copied\t" };
                };
                List<string> all = new List<string>(lines);
                all.Add("WATCH\tdev");
                return ActivityWatch.Start(all.ToArray(), DateTime.UtcNow);
            }
        }

        /// <summary>Three short sine tones (2 s each) in %TEMP%elora-dev-music, and the folders file that lists them - the test music library.</summary>
        static string SampleMusic()
        {
            string dir = Path.Combine(Path.GetTempPath(), "velora-dev-music", "Tones"), list = Path.Combine(Path.GetTempPath(), "velora-dev-music", "music-folders.txt");
            Directory.CreateDirectory(dir);
            string[] names = { "Test Artist - Low Tone.wav", "Test Artist - Mid Tone.wav", "Other Band - High Tone.wav" };
            double[] hz = { 220, 440, 880 };
            for (int k = 0; k < names.Length; k++)
            {
                string f = Path.Combine(dir, names[k]);
                if (File.Exists(f)) continue;
                int rate = 22050, n = rate * 2;
                using (BinaryWriter w = new BinaryWriter(File.Create(f)))
                {
                    w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                    w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
                    w.Write(System.Text.Encoding.ASCII.GetBytes("data")); w.Write(n * 2);
                    for (int i = 0; i < n; i++) w.Write((short)(Math.Sin(2 * Math.PI * hz[k] * i / rate) * 6000));
                }
            }
            // 6.4: one real-length test song for the song analyser: an A minor chord with a click on every half second (120 beats a minute), 24 s
            string song = Path.Combine(dir, "Test Artist - Click Song.wav");
            if (!File.Exists(song))
            {
                int rate = 22050, n = rate * 24; short[] pcm = new short[n]; Random rr = new Random(3);
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / rate, v = 0.12 * (Math.Sin(2 * Math.PI * 220 * t) + Math.Sin(2 * Math.PI * 261.63 * t) + Math.Sin(2 * Math.PI * 329.63 * t));
                    int into = i % (rate / 2); if (into < 400) v += (rr.NextDouble() * 2 - 1) * Math.Exp(-into / 60.0) * 0.8;
                    pcm[i] = (short)(Math.Max(-1, Math.Min(1, v)) * 20000);
                }
                using (BinaryWriter w = new BinaryWriter(File.Create(song)))
                {
                    w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                    w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
                    w.Write(System.Text.Encoding.ASCII.GetBytes("data")); w.Write(n * 2);
                    foreach (short x in pcm) w.Write(x);
                }
            }

            File.WriteAllText(list, dir + Environment.NewLine);
            return list;
        }

        /// <summary>Throwaway sample photos under %TEMP% (made once): three muses of colourful pictures + one duplicate.</summary>
        static string SampleGallery()
        {
            // 5.0 measuring: VELORA_DEV_GALLERY may point at a bigger MADE-UP set (tools/make-test-photos.ps1), only under %TEMP%
            string big = Environment.GetEnvironmentVariable("VELORA_DEV_GALLERY");
            if (!string.IsNullOrEmpty(big) && Directory.Exists(big) && Path.GetFullPath(big).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)) return big;
            string root = Path.Combine(Path.GetTempPath(), "velora-dev-gallery");
            if (Directory.Exists(root)) return root;
            Random rnd = new Random(7);
            string[] muses = { "Karina", "Winter", "Giselle", "Contact Sheet" };   // the last one: a folder that Swipe, Feed and Orbit must skip
            System.Drawing.Color[][] palettes = {
                new[] { System.Drawing.Color.HotPink, System.Drawing.Color.MediumPurple, System.Drawing.Color.LightSkyBlue },
                new[] { System.Drawing.Color.SteelBlue, System.Drawing.Color.PowderBlue, System.Drawing.Color.Lavender },
                new[] { System.Drawing.Color.Coral, System.Drawing.Color.Gold, System.Drawing.Color.Orchid } };
            for (int m = 0; m < muses.Length; m++)
            {
                string dir = Path.Combine(root, muses[m]); Directory.CreateDirectory(dir);
                for (int i = 0; i < 14; i++)
                {
                    bool tall = rnd.Next(3) > 0; int w = tall ? 1200 : 1800, hgt = tall ? 1700 : 1200;
                    using (System.Drawing.Bitmap b = new System.Drawing.Bitmap(w, hgt))
                    {
                        using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(b))
                        {
                            System.Drawing.Color c1 = palettes[m % 3][rnd.Next(3)], c2 = palettes[(m + 1) % 3][rnd.Next(3)];
                            using (System.Drawing.Drawing2D.LinearGradientBrush br = new System.Drawing.Drawing2D.LinearGradientBrush(new System.Drawing.Rectangle(0, 0, w, hgt), c1, c2, rnd.Next(360)))
                                g.FillRectangle(br, 0, 0, w, hgt);
                            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                            for (int k = 0; k < 6; k++)
                                using (System.Drawing.SolidBrush sb = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(70 + rnd.Next(120), 255, 255, 255)))
                                { int r = 80 + rnd.Next(320); g.FillEllipse(sb, rnd.Next(w), rnd.Next(hgt), r, r); }
                            using (System.Drawing.Font font = new System.Drawing.Font("Bahnschrift", 90))
                                g.DrawString(muses[m] + " " + (i + 1), font, System.Drawing.Brushes.White, 60, hgt - 200);
                        }
                        b.Save(Path.Combine(dir, muses[m].ToLower() + "-" + (i + 1).ToString("00") + ".jpg"), System.Drawing.Imaging.ImageFormat.Jpeg);
                    }
                }
            }
            File.Copy(Path.Combine(root, "Karina", "karina-01.jpg"), Path.Combine(root, "Winter", "copy of karina-01.jpg"));
            return root;
        }

        public static void Run(string appDir, int port, string urlFile)
        {
            // "On this day": three sample photos dated today, 1 / 2 / 3 years ago (sample files in %TEMP% only)
            string sample = SampleGallery();
            // 5.1.1: the gallery-folder choices of the dev server live in a throwaway file (never the real %LOCALAPPDATA%\Velora\gallery.dat)
            GalleryChoice.FileOverride = Path.Combine(Path.GetTempPath(), "velora-dev-gallery-choice.dat");
            // 7.3.0: the agents' switches in a throwaway file, and one sample notice (the dev server has no tray program to say anything)
            AgentBoard.FileOverride = Path.Combine(Path.GetTempPath(), "velora-dev-agents.txt");
            try { File.Delete(AgentBoard.FileOverride); } catch { }
            AgentNotice sampleNotice = new AgentNotice { Agent = "beam", Text = "2 photos and videos arrived by Beam.", Detail = "Sample: your Beam folder is not protected.", Run = b => "Moved 2 files into the sample folder." };
            sampleNotice.Button("move0", "Move into Sample").Button("dismiss", "Not now");
            AgentBoard.Post(sampleNotice);
            // 6.8.6: the Wi-Fi rejector's list of the dev server lives in a throwaway file too (never the real %LOCALAPPDATA%\Velora\rejector.txt)
            Rejector.UseFile(Path.Combine(Path.GetTempPath(), "velora-dev-rejector.txt"));
            try { File.Delete(Path.Combine(Path.GetTempPath(), "velora-dev-rejector.txt")); } catch { }
            // 6.8.10: the home-network judge of the dev server: its list is a throwaway file in %TEMP% and the networks it "sees" are three made-up ones
            // (a good home Wi-Fi, an open cafe Wi-Fi, a network Windows calls Public) - never this PC's real networks, never the real home-networks.txt
            string devHome = Path.Combine(Path.GetTempPath(), "velora-dev-home.txt");
            try { File.Delete(devHome); } catch { }
            HomeJudge.UseFile(devHome);
            HomeJudge.UseFacts(() => new List<HomeFacts> {
                new HomeFacts { Name = "Dev Home Wifi", Kind = "wifi", Auth = "wpa2-personal", Category = "private", Mac = "aabbccddee01", Address = "192.168.1.20", Prefix = 24, InterfaceId = "dev-if-1" },
                new HomeFacts { Name = "Dev Cafe Open", Kind = "wifi", Auth = "open", Category = "private", Mac = "0a0b0c0d0e0f", Address = "10.5.5.5", Prefix = 24, InterfaceId = "dev-if-2" },
                new HomeFacts { Name = "Dev Public Wifi", Kind = "wifi", Auth = "wpa2-personal", Category = "public", Mac = "0102030405aa", Address = "172.20.1.9", Prefix = 24, InterfaceId = "dev-if-3" } });
            try { File.Delete(GalleryChoice.FileOverride); } catch { }
            string[] karina = Directory.GetFiles(Path.Combine(sample, "Karina"), "*.jpg"), winter = Directory.GetFiles(Path.Combine(sample, "Winter"), "*.jpg");
            Array.Sort(karina); Array.Sort(winter);
            File.SetLastWriteTime(karina[1], DateTime.Now.AddYears(-1)); File.SetLastWriteTime(karina[2], DateTime.Now.AddYears(-3)); File.SetLastWriteTime(winter[1], DateTime.Now.AddYears(-2));
            Host h = new Host();
            // tools/update-keeps-phone.mjs: serve another release's app files (VELORA_DEV_APP) and report another version
            // (VELORA_DEV_VERSION), to rehearse an update against a phone that is already paired
            string useApp = Environment.GetEnvironmentVariable("VELORA_DEV_APP"), useVersion = Environment.GetEnvironmentVariable("VELORA_DEV_VERSION");
            VeloraServer s = new VeloraServer(h, string.IsNullOrEmpty(useApp) ? appDir : useApp, string.IsNullOrEmpty(useVersion) ? "4.0.0-dev" : useVersion, port);
            h.Server = s;
            s.Music = new MusicLibrary(SampleMusic());                       // 4.5.5: three short test tones (never a real song)
            // 6.3 Beam: its settings, Inbox and files live in throwaway folders in %TEMP% (never the real Velora data)
            string beamHome = Path.Combine(Path.GetTempPath(), "velora-dev-beam");
            try { Directory.Delete(beamHome, true); } catch { }
            try { Directory.Delete(Path.Combine(Path.GetTempPath(), "velora-dev-beam-inbox"), true); } catch { }
            try { Directory.Delete(Path.Combine(Path.GetTempPath(), "velora-dev-atelier"), true); } catch { }
            BeamEngine beam = new BeamEngine(beamHome); beam.AwakeEnabled = false; beam.ProtectedPaths = () => new List<string>(); s.Beam = beam;
            s.Start();
            string entry = s.NewWindowEntry();
            File.WriteAllText(urlFile, entry);
            Console.WriteLine("Velora dev server on http://127.0.0.1:" + port + "  (sample folders only: " + sample + ")");
            Console.WriteLine("Window entry (60 s, once): " + entry);
            // THE PHONE DOOR, for testing phones without a hotspot: the real encrypted door (TLS with Velora's own
            // certificate, the real pairing and phone-only rules), on a test-only port of THIS PC (port + 6). The real
            // app only ever opens it on Private networks (your hotspot); here pairing is answered "yes" by itself.
            PhoneAccess phone = new PhoneAccess(Path.Combine(Path.GetTempPath(), "velora-dev-phone"));
            phone.Enabled = true;
            Action renewPair = null;                                       // a pairing code works once (as on a real phone): a fresh one after each pairing
            phone.ConfirmRekey = (name, number) => { Console.WriteLine("  [native window] allow a NEW KEY for a phone (" + number + ")"); return true; };      // 6.8.9: stands in for the laptop's Yes window
            phone.Confirm = (name, number) => { Console.WriteLine("  [native window] allow phone " + name + " (" + number + ")"); ThreadPool.QueueUserWorkItem(_ => { Thread.Sleep(400); if (renewPair != null) renewPair(); }); return true; };
            s.Phone = phone;
            // 6.8.11: the HOME Wi-Fi way of the dev server. Its switch and the Conductor's mode are throwaway files in %TEMP% (never the real ones). The home engine
            // sees the three made-up networks above; it "listens" only on loopback (127.0.0.2, a test port) and never asks the helper for a firewall rule.
            string devDoor = Path.Combine(Path.GetTempPath(), "velora-dev-home-door.txt"), devCond = Path.Combine(Path.GetTempPath(), "velora-dev-conductor.txt");
            try { File.Delete(devDoor); File.Delete(devCond); } catch { }
            HomeDoor.UseFile(devDoor); Conductor.UseFile(devCond);
            HomeEngine homeEngine = new HomeEngine(phone, () => s) { BindMap = a => "127.0.0.2", AllowRemote = ip => true, PortOverride = port + 7 };
            homeEngine.FirewallOn = (cidr, p) => null; homeEngine.FirewallOff = () => null;
            Conductor conductor = new Conductor();
            conductor.SetHotspot(new DevWay("hotspot", "Phone hotspot"));
            conductor.SetHome(new HomeLink(homeEngine, () => false));
            s.HomeDoorEngine = homeEngine; s.WayConductor = conductor;
            Action wake = () => { try { homeEngine.Refresh(); conductor.Tick(DateTime.UtcNow); homeEngine.Refresh(); } catch (Exception ex) { Console.WriteLine("home door: " + ex.Message); } };
            s.WaysChanged = () => ThreadPool.QueueUserWorkItem(_ => wake());
            new Thread(() => { while (true) { Thread.Sleep(2000); wake(); } }) { IsBackground = true }.Start();
            int phonePort = port + 6;
            // VELORA_DEV_LAN=1 (tools/virtual-phone.mjs): act as if this PC were on a private hotspot, so the laptop's
            // Devices page offers "Add a phone" and shows a real QR code that points at this test door.
            if (Environment.GetEnvironmentVariable("VELORA_DEV_LAN") == "1")
            {
                phone.Addresses = () => new List<string> { "127.0.0.1" };
                phone.LinkPort = phonePort;
                Console.WriteLine("Pretending to be on a private network (VELORA_DEV_LAN=1)");
            }
            // VELORA_DEV_HOTSPOT=1: a PC that can make its own hotspot (a pretend radio - no real one is touched); phones use the same test door
            if (Environment.GetEnvironmentVariable("VELORA_DEV_HOTSPOT") == "1")
            {
                LaptopHotspot lh = new LaptopHotspot(Path.Combine(Path.GetTempPath(), "velora-dev-phone"), new PretendRadio());
                lh.Turn(false);
                phone.Laptop = lh; phone.LinkPort = phonePort;
                phone.Addresses = () => lh.Running ? new List<string> { "127.0.0.1" } : new List<string>();
                phone.RefreshNow = () => lh.Keep(phone.Enabled, "");
                Console.WriteLine("Pretending this PC can make its own hotspot (VELORA_DEV_HOTSPOT=1)");
            }
            System.Net.Sockets.TcpListener pl = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, phonePort);
            pl.Start();
            new Thread(() =>
            {
                while (true)
                {
                    System.Net.Sockets.TcpClient c = pl.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        using (c)
                        using (System.Net.Security.SslStream ssl = new System.Net.Security.SslStream(c.GetStream(), false))
                        {
                            try
                            {
                                ssl.AuthenticateAsServer(phone.ServerCertificate("127.0.0.1"), false, System.Security.Authentication.SslProtocols.None, false);
                                s.ServeRemote(ssl, "https://127.0.0.1:" + phonePort, phone);
                            }
                            catch { }
                        }
                    });
                }
            }) { IsBackground = true }.Start();
            string pairFile = Path.Combine(Path.GetDirectoryName(urlFile), ".dev-pair.txt");
            Action newPair = () => { string match; File.WriteAllText(pairFile, phone.StartPairing("127.0.0.1", out match).Replace(":" + PhoneAccess.Port + "/", ":" + phonePort + "/")); };
            newPair(); renewPair = newPair;
            Console.WriteLine("Phone door (test): https://127.0.0.1:" + phonePort + "  pairing link in " + pairFile);
            new Thread(() => { while (true) { Thread.Sleep(240000); newPair(); } }) { IsBackground = true }.Start();
            // like the real Velora app: a heartbeat wakes every open page every 2 s (the cause of gap 34). Pages must stay
            // perfectly still when nothing they show changed - the browser tests check exactly that under this load.
            new Thread(() => { while (true) { Thread.Sleep(2000); s.Changed(); } }) { IsBackground = true }.Start();
            // a fresh entry link every 50 s, so the browser can always get in while developing
            while (true) { Thread.Sleep(50000); File.WriteAllText(urlFile, s.NewWindowEntry()); }
        }

        private sealed class PretendRadio : HotspotRadio
        {
            private bool up;
            public override bool Capable { get { return true; } }
            public override bool Running { get { return up; } }
            public override string Start(string name, string password) { up = true; return null; }
            public override void Stop() { up = false; }
            public override string Address { get { return up ? "127.0.0.1" : ""; } }
        }
    }
}
