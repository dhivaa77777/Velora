// Velora 6.3 - tests/core/BeamTests.cs: BEAM (file transfer between a paired phone and the laptop over the hotspot).
// Two layers: the engine itself (every fail-safe: a cut connection, a full disk, a restart, a damaged part, a repeated part, a name clash, a program file, path tricks, a
// protected Inbox, cancel, pause, a file that changed) and the real HTTP routes through the phone door's own handler (who may do what, the whole upload and download,
// the gallery pausing). Everything lives in throwaway folders under %TEMP%\velora-tests.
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
    public static class BeamTests
    {
        private const string Dev = "dev-aaaa";
        private const int Small = 64 * 1024;                  // the chunk size most tests use (the real one is 8 MB: see Test_BigFile_...)

        // ---------------- helpers ----------------
        private sealed class Rig : IDisposable
        {
            public BeamEngine E; public string Cfg, Inbox;
            public Rig(int chunk)
            {
                Cfg = Runner.NewFolder("beamcfg"); Inbox = Runner.NewFolder("beaminbox");
                E = new BeamEngine(Cfg); E.AwakeEnabled = false; E.Chunk = chunk;
                Runner.True(E.SetInbox(Inbox) == null, "the Inbox is accepted");
                Runner.True(E.SetEnabled(true) == null, "Beam switches on");
            }
            public void Dispose() { E.Dispose(); }
        }

        private static string Sha(byte[] d, long off, int len) { using (SHA256 h = SHA256.Create()) return Http.Hex(h.ComputeHash(d, (int)off, len)); }
        private static string ShaAll(byte[] d) { return Sha(d, 0, d.Length); }

        private static string Chain(byte[] d, int chunk)
        {
            using (SHA256 h = SHA256.Create())
            {
                for (int off = 0; off < d.Length; off += chunk)
                {
                    int len = Math.Min(chunk, d.Length - off);
                    using (SHA256 one = SHA256.Create()) { byte[] dg = one.ComputeHash(d, off, len); h.TransformBlock(dg, 0, dg.Length, null, 0); }
                }
                h.TransformFinalBlock(new byte[0], 0, 0);
                return Http.Hex(h.Hash);
            }
        }

        private static byte[] Data(int n, int seed)
        {
            byte[] b = new byte[n]; new Random(seed).NextBytes(b); return b;
        }

        private static string Listing(params object[] nameData)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < nameData.Length; i += 2) sb.Append(((byte[])nameData[i + 1]).Length).Append("\t0\t").Append(Uri.EscapeDataString((string)nameData[i])).Append('\n');
            return sb.ToString();
        }

        /// <summary>Prepares, answers the laptop's question with yes, and starts: the batch is running.</summary>
        private static BeamBatch Begin(Rig r, string skip, params object[] nameData)
        {
            BeamBatch b;
            BeamResult res = r.E.Prepare(Dev, "Test Pixel", Listing(nameData), out b);
            Runner.Equal(200, res.Code, "prepare: " + res.Error);
            Runner.Equal("asking", b.State, "the laptop has not answered yet");
            Runner.Equal(409, r.E.Start(b.Id, Dev, "").Code, "cannot start before the owner answers");
            VeloraPrompt pr = new VeloraPrompt(); r.E.Asked(b, pr, null); pr.Finish("allowed", "");
            res = r.E.Start(b.Id, Dev, skip);
            Runner.Equal(200, res.Code, "start: " + res.Error);
            Runner.Equal("running", b.State, "running");
            return b;
        }

        private static BeamResult Chunk(Rig r, BeamBatch b, int idx, byte[] data, long off, string hashOverride, string chain)
        {
            int len = (int)Math.Min(r.E.Chunk, data.Length - off);
            return r.E.WriteChunk(b.Id, Dev, idx, off, len, hashOverride ?? Sha(data, off, len), chain, new MemoryStream(data, (int)off, len));
        }

        private static void SendFrom(Rig r, BeamBatch b, int idx, byte[] data, long from)
        {
            for (long off = from; off < data.Length; off += r.E.Chunk)
            {
                bool last = off + r.E.Chunk >= data.Length;
                BeamResult res = Chunk(r, b, idx, data, off, null, last ? Chain(data, r.E.Chunk) : null);
                Runner.Equal(200, res.Code, "chunk at " + off + ": " + res.Error);
            }
        }

        private static void WaitFile(BeamBatch b, int idx, params string[] states)
        {
            for (int i = 0; i < 600; i++)
            {
                string s = b.Files[idx].State;
                foreach (string w in states) if (s == w) return;
                Thread.Sleep(25);
            }
            throw new Exception("file " + idx + " stayed " + b.Files[idx].State + " (" + b.Files[idx].Error + ")");
        }

        private static void WaitBatch(BeamBatch b, string state)
        {
            for (int i = 0; i < 600; i++) { if (b.State == state) return; Thread.Sleep(25); }
            throw new Exception("batch stayed " + b.State + " (wanted " + state + ")");
        }

        private static bool Same(string path, byte[] data) { byte[] got = File.ReadAllBytes(path); if (got.Length != data.Length) return false; for (int i = 0; i < got.Length; i++) if (got[i] != data[i]) return false; return true; }

        // ---------------- names ----------------
        public static void Test_Names_PathTricksAndLookAlikes()
        {
            Runner.Equal("evil.txt", BeamNames.Clean("..\\..\\evil.txt"), "dot-dot path");
            Runner.Equal("x.dll", BeamNames.Clean("C:\\Windows\\System32\\x.dll"), "drive path");
            Runner.Equal("passwd", BeamNames.Clean("/etc/passwd"), "unix path");
            Runner.Equal("a.txt_stream", BeamNames.Clean("a.txt:stream"), "alternate data stream");
            Runner.Equal("_nul.txt", BeamNames.Clean("nul.txt"), "device name with extension");
            Runner.Equal("_CON", BeamNames.Clean("CON"), "device name");
            Runner.Equal("_COM1.log", BeamNames.Clean("COM1.log"), "COM1");
            Runner.Equal("file", BeamNames.Clean(""), "empty");
            Runner.Equal("file", BeamNames.Clean("..."), "only dots");
            Runner.Equal("file", BeamNames.Clean(".."), "dot-dot alone");
            Runner.Equal("name.exe", BeamNames.Clean("name.exe. . "), "trailing dots and spaces cannot hide an extension");
            Runner.Equal("invoicefdp.exe", BeamNames.Clean("invoice\u202Efdp.exe"), "right-to-left override removed");
            Runner.Equal("ab.txt", BeamNames.Clean("a\u200Bb.txt"), "zero-width removed");
            Runner.Equal("a_b_c.txt", BeamNames.Clean("a<b>c.txt"), "forbidden characters");
            Runner.Equal("\u5199\u771f \u2665 \u00fc.jpg", BeamNames.Clean("\u5199\u771f \u2665 \u00fc.jpg"), "unicode kept");
            Runner.Equal(".gitignore", BeamNames.Clean(".gitignore"), "a name that is only an extension stays");
            string lone = BeamNames.Clean("a\ud800b.txt");
            Runner.Equal("a_b.txt", lone, "a lone surrogate");
            string longName = BeamNames.Clean(new string('x', 400) + ".jpg");
            Runner.True(longName.Length <= 120 && longName.EndsWith(".jpg"), "long names are cut, the extension stays: " + longName.Length);
            foreach (string n in new[] { "a", "..\\a", "a|b", "A.TXT" }) Runner.True(BeamNames.Clean(n).IndexOfAny(Path.GetInvalidFileNameChars()) < 0, "valid Windows name: " + n);
        }

        public static void Test_Names_ProgramsAreRecognised()
        {
            foreach (string n in new[] { "setup.exe", "RUN.BAT", "x.PS1", "a.cmd", "evil.scr", "doc.pdf.exe", "s.vbs", "h.hta", "l.lnk", "i.msi", "x.js", "m.docm", "x.jar", "w.reg" })
                Runner.True(BeamNames.IsProgram(n), "held: " + n);
            foreach (string n in new[] { "photo.jpg", "song.mp3", "movie.mp4", "archive.zip", "notes.txt", "exe", "report.pdf", "a.exe.txt", "x.png" })
                Runner.True(!BeamNames.IsProgram(n), "not held: " + n);
        }

        public static void Test_Names_UniqueNeverOverwrites()
        {
            string d = Runner.NewFolder("beamnames");
            Runner.Equal(Path.Combine(d, "a.jpg"), BeamNames.Unique(d, "a.jpg"), "free name stays");
            File.WriteAllText(Path.Combine(d, "a.jpg"), "1");
            Runner.Equal(Path.Combine(d, "a (2).jpg"), BeamNames.Unique(d, "a.jpg"), "second");
            File.WriteAllText(Path.Combine(d, "a (2).jpg"), "2");
            Runner.Equal(Path.Combine(d, "a (3).jpg"), BeamNames.Unique(d, "a.jpg"), "third");
        }

        // ---------------- receiving ----------------
        public static void Test_Receive_WholeFile_CheckedThenRenamed()
        {
            using (Rig r = new Rig(Small))
            {
                byte[] a = Data(Small * 3 + 1234, 1), z = Data(10, 2);
                BeamBatch b = Begin(r, "", "photo one.jpg", a, "tiny.txt", z);
                SendFrom(r, b, 0, a, 0);
                // while the check runs the file is still a .part: it appears in the Inbox only after the check
                WaitFile(b, 0, "done");
                Runner.True(Same(Path.Combine(r.Inbox, "Beam_Images", "photo one.jpg"), a), "the file is in the Inbox, byte for byte");
                Runner.Equal(ShaAll(a), b.Files[0].Sha, "the whole-file SHA-256 was worked out");
                SendFrom(r, b, 1, z, 0);
                WaitFile(b, 1, "done");
                WaitBatch(b, "done");
                Runner.True(Same(Path.Combine(r.Inbox, "Beam_Text", "tiny.txt"), z), "second file too");
                Runner.True(!Directory.Exists(Path.Combine(r.Inbox, BeamNames.PartFolder)) || Directory.GetFiles(Path.Combine(r.Inbox, BeamNames.PartFolder)).Length == 0, "no .part or state file is left behind");
                Runner.True(r.E.HistoryJson().Contains("photo one.jpg") && r.E.HistoryJson().Contains("Test Pixel"), "the history list has it");
            }
        }

        public static void Test_Receive_ProgressIsLiveAndPlain()
        {
            using (Rig r = new Rig(Small))
            {
                byte[] a = Data(Small * 2, 3);
                BeamBatch b = Begin(r, "", "p.bin", a);
                Chunk(r, b, 0, a, 0, null, null);
                string j = r.E.StatusJsonOne(b, true);
                Runner.True(j.Contains("\"bytes\":" + Small) && j.Contains("\"total\":" + (Small * 2)) && j.Contains("\"have\":" + Small), "status shows 'X of Y' and the resume point: " + j);
                Runner.True(j.Contains("\"chunk\":" + Small), "the phone is told the chunk size");
            }
        }

        public static void Test_Receive_RepeatedOverlappingAndSkippedChunks_AreRefused()
        {
            using (Rig r = new Rig(Small))
            {
                byte[] a = Data(Small * 4, 4);
                BeamBatch b = Begin(r, "", "a.bin", a);
                Runner.Equal(200, Chunk(r, b, 0, a, 0, null, null).Code, "first chunk");
                BeamResult again = Chunk(r, b, 0, a, 0, null, null);
                Runner.True(again.Code == 409 && again.Json.Contains("\"have\":" + Small), "the same chunk again: refused, and told where to continue: " + again.Json);
                BeamResult skip = Chunk(r, b, 0, a, Small * 2, null, null);
                Runner.True(skip.Code == 409 && skip.Json.Contains("\"have\":" + Small), "a chunk further on (one skipped): refused");
                BeamResult overlap = r.E.WriteChunk(b.Id, Dev, 0, Small / 2, Small, Sha(a, Small / 2, Small), null, new MemoryStream(a, Small / 2, Small));
                Runner.Equal(409, overlap.Code, "an overlapping chunk: refused");
                BeamResult wrongSize = r.E.WriteChunk(b.Id, Dev, 0, Small, 1000, Sha(a, Small, 1000), null, new MemoryStream(a, Small, 1000));
                Runner.Equal(400, wrongSize.Code, "a chunk of the wrong size: refused");
                BeamResult past = r.E.WriteChunk(b.Id, Dev, 0, Small * 5, Small, Sha(a, 0, Small), null, new MemoryStream(a, 0, Small));
                Runner.Equal(400, past.Code, "a chunk past the end of the file: refused");
                Runner.Equal(400, r.E.WriteChunk(b.Id, Dev, 7, 0, Small, Sha(a, 0, Small), null, new MemoryStream(a, 0, Small)).Code, "a file number that does not exist");
                Runner.Equal(Small, (int)b.Files[0].Have, "nothing but the first chunk was stored");
                SendFrom(r, b, 0, a, Small);
                WaitFile(b, 0, "done");
                Runner.True(Same(Path.Combine(r.Inbox, "a.bin"), a), "and the file is still exactly right");
            }
        }

        public static void Test_Receive_DamagedChunk_IsThrownAway()
        {
            using (Rig r = new Rig(Small))
            {
                byte[] a = Data(Small * 2, 5);
                BeamBatch b = Begin(r, "", "a.bin", a);
                BeamResult bad = Chunk(r, b, 0, a, 0, new string('0', 64), null);
                Runner.Equal(422, bad.Code, "a chunk whose checksum differs");
                Runner.Equal(0, (int)b.Files[0].Have, "not counted");
                string part = Path.Combine(r.Inbox, BeamNames.PartFolder, b.Id + "-0.part");
                Runner.True(!File.Exists(part) || new FileInfo(part).Length == 0, "the .part file holds nothing of it");
                Runner.Equal(400, r.E.WriteChunk(b.Id, Dev, 0, 0, Small, "nothex", null, new MemoryStream(a, 0, Small)).Code, "a missing checksum is refused");
                SendFrom(r, b, 0, a, 0);
                WaitFile(b, 0, "done");
                Runner.True(Same(Path.Combine(r.Inbox, "a.bin"), a), "the right chunk after the damaged one works");
            }
        }

        private sealed class CutStream : Stream
        {
            private readonly byte[] data; private int pos; private readonly int cutAt;
            public CutStream(byte[] d, int cutAt) { data = d; this.cutAt = cutAt; }
            public override int Read(byte[] buffer, int offset, int count)
            {
                if (pos >= cutAt) throw new IOException("the hotspot was cut");
                int n = Math.Min(Math.Min(count, cutAt - pos), data.Length - pos);
                Array.Copy(data, pos, buffer, offset, n); pos += n; return n;
            }
            public override bool CanRead { get { return true; } } public override bool CanSeek { get { return false; } } public override bool CanWrite { get { return false; } }
            public override long Length { get { return data.Length; } } public override long Position { get { return pos; } set { throw new NotSupportedException(); } }
            public override void Flush() { } public override long Seek(long o, SeekOrigin s) { throw new NotSupportedException(); }
            public override void SetLength(long v) { throw new NotSupportedException(); } public override void Write(byte[] b, int o, int c) { throw new NotSupportedException(); }
        }

        public static void Test_Receive_HotspotCut_KeepsWhatWasStored_AndResumes()
        {
            using (Rig r = new Rig(Small))
            {
                byte[] a = Data(Small * 5 + 100, 6);
                BeamBatch b = Begin(r, "", "movie.mp4", a);
                Runner.Equal(200, Chunk(r, b, 0, a, 0, null, null).Code, "chunk 1");
                Runner.Equal(200, Chunk(r, b, 0, a, Small, null, null).Code, "chunk 2");
                // chunk 3 breaks half way
                BeamResult cut = r.E.WriteChunk(b.Id, Dev, 0, Small * 2, Small, Sha(a, Small * 2, Small), null, new CutStream(a.Skip2(Small * 2, Small), Small / 2));
                Runner.Equal(499, cut.Code, "the broken connection is noticed");
                Runner.Equal("interrupted", b.State, "the transfer is 'interrupted' (the gallery is freed)");
                Runner.True(!r.E.Running, "nothing is running now");
                string part = Path.Combine(r.Inbox, BeamNames.PartFolder, b.Id + "-0.part");
                Runner.Equal(Small * 2L, new FileInfo(part).Length, "the half chunk was cut off the .part file");
                // the phone is back: it asks where to continue ("how many bytes do you have?")
                BeamResult st = r.E.Status(b.Id, Dev);
                Runner.True(st.Json.Contains("\"have\":" + (Small * 2)), "resume point = two whole chunks: " + st.Json);
                Runner.Equal(200, r.E.Resume(b.Id, Dev).Code, "continue");
                SendFrom(r, b, 0, a, Small * 2);
                WaitFile(b, 0, "done");
                Runner.True(Same(Path.Combine(r.Inbox, "Beam_Video", "movie.mp4"), a), "after the cut the file is complete and exact");
            }
        }

        public static void Test_Receive_PhoneGoneSilently_ThenSameBatchContinues()
        {
            using (Rig r = new Rig(Small))
            {
                byte[] a = Data(Small * 3, 7);
                BeamBatch b = Begin(r, "", "x.bin", a);
                Chunk(r, b, 0, a, 0, null, null);
                // a different paired phone cannot see, resume or cancel it
                Runner.Equal(404, r.E.Status(b.Id, "dev-bbbb").Code, "another phone: no such transfer");
                Runner.Equal(404, r.E.Resume(b.Id, "dev-bbbb").Code, "another phone cannot resume it");
                Runner.Equal(404, r.E.Cancel(b.Id, "dev-bbbb").Code, "another phone cannot cancel it");
                Runner.Equal(404, r.E.WriteChunk(b.Id, "dev-bbbb", 0, Small, Small, Sha(a, Small, Small), null, new MemoryStream(a, Small, Small)).Code, "another phone cannot add a chunk");
                SendFrom(r, b, 0, a, Small);
                WaitFile(b, 0, "done");
            }
        }

        public static void Test_Receive_DiskFull_PausesAndContinuesLater()
        {
            using (Rig r = new Rig(Small))
            {
                byte[] a = Data(Small * 3, 8);
                BeamBatch b = Begin(r, "", "big.bin", a);
                Runner.Equal(200, Chunk(r, b, 0, a, 0, null, null).Code, "the first chunk fits");
                r.E.FreeSpace = p => 10 * 1024;                              // the drive fills up
                BeamResult full = Chunk(r, b, 0, a, Small, null, null);
                Runner.True(full.Code == 507 && full.Json.Contains("diskfull"), "a full drive is said plainly: " + full.Json);
                Runner.Equal("paused", b.State, "the transfer is paused, not lost");
                Runner.True(b.Message.Contains("full"), "the message says why: " + b.Message);
                Runner.Equal(Small, (int)b.Files[0].Have, "what was stored is kept");
                r.E.FreeSpace = p => 100L * 1024 * 1024 * 1024;              // the owner made room
                Runner.Equal(200, r.E.Resume(b.Id, Dev).Code, "continue");
                SendFrom(r, b, 0, a, Small);
                WaitFile(b, 0, "done");
                Runner.True(Same(Path.Combine(r.Inbox, "big.bin"), a), "complete after the drive was cleaned");
            }
        }

        public static void Test_Prepare_NotEnoughSpace_IsRefusedBeforeAnythingIsSent()
        {
            using (Rig r = new Rig(Small))
            {
                r.E.FreeSpace = p => 100L * 1024 * 1024;
                BeamBatch b;
                BeamResult res = r.E.Prepare(Dev, "Pixel", (5L * 1024 * 1024 * 1024) + "\t0\tbig.mkv\n", out b);
                Runner.True(res.Code == 507 && res.Error.Contains("free space") && b == null, "refused with the numbers: " + res.Error);
            }
        }

        public static void Test_Receive_DamageOnTheLaptopDisk_IsFoundAndSentAgain()
        {
            using (Rig r = new Rig(Small))
            {
                byte[] a = Data(Small * 4 + 5, 9);
                int once = 0;
                r.E.BeforeCheck = part =>
                {
                    if (Interlocked.Increment(ref once) != 1) return;
                    using (FileStream fs = new FileStream(part, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)) { fs.Seek(Small + 10, SeekOrigin.Begin); fs.WriteByte(0xEE); }   // a bit flips in chunk 2
                };
                BeamBatch b = Begin(r, "", "doc.bin", a);
                SendFrom(r, b, 0, a, 0);
                // the check finds chunk 2 differs from what the phone sent and cuts the file back to there
                for (int i = 0; i < 400 && !(b.Files[0].State == "sending" && b.Files[0].Have == Small); i++) Thread.Sleep(25);
                Runner.True(b.Files[0].State == "sending" && b.Files[0].Have == Small, "rolled back to the damaged chunk: " + b.Files[0].State + " have=" + b.Files[0].Have);
                Runner.True(!File.Exists(Path.Combine(r.Inbox, "doc.bin")), "a damaged file never reaches the Inbox");
                SendFrom(r, b, 0, a, b.Files[0].Have);
                WaitFile(b, 0, "done");
                Runner.True(Same(Path.Combine(r.Inbox, "doc.bin"), a), "after sending that part again the file is exact");
            }
        }

        /// <summary>The stored chunk list must match the file's own size before it is ever trusted - a mismatch (however it happened) is
        /// treated like a bad chunk and sent again, never placed as if it had been fully checked.</summary>
        public static void Test_Receive_ChunkCountMismatch_IsRefused_NeverPlacedHalfChecked()
        {
            using (Rig r = new Rig(Small))
            {
                byte[] a = Data(Small * 4 + 5, 11);
                BeamBatch b = Begin(r, "", "doc.bin", a);
                int once = 0;
                r.E.BeforeCheck = part =>
                {
                    if (Interlocked.Increment(ref once) != 1) return;
                    b.Files[0].Chunks.RemoveAt(b.Files[0].Chunks.Count - 1);   // the record no longer matches f.Size/Chunk, though every byte is really on disk
                };
                SendFrom(r, b, 0, a, 0);
                for (int i = 0; i < 400 && b.Files[0].State != "sending"; i++) Thread.Sleep(25);
                Runner.True(b.Files[0].State == "sending" && b.Files[0].Have == 0, "a chunk-count mismatch is rolled all the way back, not guessed at");
                Runner.True(!File.Exists(Path.Combine(r.Inbox, "doc.bin")), "never placed in the Inbox half-checked");
                SendFrom(r, b, 0, a, 0);
                WaitFile(b, 0, "done");
                Runner.True(Same(Path.Combine(r.Inbox, "doc.bin"), a), "sent again from scratch, the file is exact");
            }
        }

        public static void Test_Receive_WrongChainChecksum_FailsTheFile()
        {
            using (Rig r = new Rig(Small))
            {
                byte[] a = Data(Small + 10, 10);
                BeamBatch b = Begin(r, "", "x.bin", a);
                Chunk(r, b, 0, a, 0, null, null);
                Runner.Equal(200, Chunk(r, b, 0, a, Small, null, new string('a', 64)).Code, "last chunk with a wrong overall checksum is stored");
                WaitFile(b, 0, "failed");
                Runner.True(!File.Exists(Path.Combine(r.Inbox, "x.bin")), "and never reaches the Inbox");
            }
        }

        public static void Test_NameClash_NeverOverwrites_AndAgainIsOffered()
        {
            using (Rig r = new Rig(Small))
            {
                Directory.CreateDirectory(Path.Combine(r.Inbox, "Beam_Text"));
                File.WriteAllText(Path.Combine(r.Inbox, "Beam_Text", "a.txt"), "ORIGINAL OLD");
                byte[] a = Data(500, 11);
                BeamBatch b = Begin(r, "", "a.txt", a);
                Runner.True(!b.Files[0].Dup, "different size: a plain name clash, not 'the same file'");
                SendFrom(r, b, 0, a, 0);
                WaitFile(b, 0, "done");
                Runner.Equal("ORIGINAL OLD", File.ReadAllText(Path.Combine(r.Inbox, "Beam_Text", "a.txt")), "the old file is untouched");
                Runner.True(Same(Path.Combine(r.Inbox, "Beam_Text", "a (2).txt"), a), "the new one is 'a (2).txt'");
                // the SAME file again (same name and size): it is marked, so the phone can Skip it or Keep both
                BeamBatch c;
                Runner.Equal(200, r.E.Prepare(Dev, "Pixel", Listing("a (2).txt", a), out c).Code, "prepare again");
                Runner.True(c.Files[0].Dup, "'a (2).txt' with the same size is marked as already there");
                VeloraPrompt pr = new VeloraPrompt(); r.E.Asked(c, pr, null); pr.Finish("allowed", "");
                Runner.Equal(200, r.E.Start(c.Id, Dev, "0").Code, "Skip it");
                Runner.Equal("skipped", c.Files[0].State, "skipped files are never sent");
                WaitBatch(c, "done");                                            // nothing left to send: the batch is simply finished
                BeamBatch d;
                Runner.Equal(200, r.E.Prepare(Dev, "Pixel", Listing("a (2).txt", a), out d).Code, "and again, to keep both");
                pr = new VeloraPrompt(); r.E.Asked(d, pr, null); pr.Finish("allowed", "");
                r.E.Start(d.Id, Dev, "");
                SendFrom(r, d, 0, a, 0);
                WaitFile(d, 0, "done");
                Runner.True(Same(Path.Combine(r.Inbox, "Beam_Text", "a (2) (2).txt"), a), "Keep both: it gets its own number");
            }
        }

        public static void Test_ArrivingFiles_GoToAFolderOfTheirKind()
        {
            using (Rig r = new Rig(Small))
            {
                Directory.CreateDirectory(Path.Combine(r.Inbox, "Videos"));          // the owner already has one
                Directory.CreateDirectory(Path.Combine(r.Inbox, "PDF"));             // ...and one that is a protected folder
                File.WriteAllText(Path.Combine(r.Inbox, "Excel"), "a file, not a folder");
                string keep = Path.Combine(r.Inbox, "PDF");
                byte[][] data = { Data(900, 31), Data(901, 32), Data(902, 33), Data(903, 34), Data(904, 35), Data(905, 36) };
                string[] names = { "clip.MKV", "notes.md", "report.pdf", "sheet.xlsx", "thing.xyz", "pack.zip" };
                BeamBatch b = Begin(r, "", names[0], data[0], names[1], data[1], names[2], data[2], names[3], data[3], names[4], data[4], names[5], data[5]);
                r.E.ProtectedPaths = () => new string[] { keep };
                Runner.Equal(0, Directory.GetDirectories(r.Inbox, "Beam_*").Length, "no folder is made before a file has arrived");
                for (int i = 0; i < names.Length; i++) { SendFrom(r, b, i, data[i], 0); WaitFile(b, i, "done"); }
                Runner.True(Same(Path.Combine(r.Inbox, "Videos", "clip.MKV"), data[0]), "a video goes into the Videos folder that is there");
                Runner.True(!Directory.Exists(Path.Combine(r.Inbox, "Beam_Video")), "...so no second one is made");
                Runner.True(Same(Path.Combine(r.Inbox, "Beam_Markdown", "notes.md"), data[1]), "no folder for Markdown: Beam_Markdown is made");
                Runner.True(Same(Path.Combine(r.Inbox, "Beam_PDF", "report.pdf"), data[2]) && Directory.GetFileSystemEntries(keep).Length == 0, "a protected folder is never written into");
                Runner.True(Same(Path.Combine(r.Inbox, "Beam_Excel", "sheet.xlsx"), data[3]), "a file with the folder's name is left alone");
                Runner.True(Same(Path.Combine(r.Inbox, "thing.xyz"), data[4]), "an unknown kind stays in the Inbox itself");
                Runner.True(Same(Path.Combine(r.Inbox, "Beam_ZIP", "pack.zip"), data[5]), "a zip goes to Beam_ZIP");
                Runner.Equal("Videos|Beam_Markdown|", b.Files[0].Folder + "|" + b.Files[1].Folder + "|" + b.Files[4].Folder, "the page is told where each went");
                Runner.Equal(0, Directory.GetDirectories(r.Inbox, "Beam_Images").Length, "nothing is made for a kind that never came");
                r.E.ProtectedPaths = null;                  // (an Inbox with a protected folder inside takes no new batch at all)
                byte[] mp4 = Data(906, 37);
                BeamBatch c = Begin(r, "", "second.mp4", mp4);
                SendFrom(r, c, 0, mp4, 0); WaitFile(c, 0, "done");
                Runner.True(Same(Path.Combine(r.Inbox, "Videos", "second.mp4"), mp4), "mp4 and mkv share the one video folder");
            }
        }

        /// <summary>7.6.3 (Preserve Subfolders): a file sent with a trustworthy subfolder keeps its own place in the Inbox, several
        /// levels deep; one with no subfolder at all still sorts by kind exactly as before; and a path-traversal attempt, a drive
        /// letter, and Beam's own reserved folder names in the subfolder are all refused and fall back to the kind sort, never
        /// followed - a subfolder is a nice-to-have the sender cannot be trusted about, never a way around anything else here.</summary>
        public static void Test_PreserveSubfolders_RecreatesTheRealStructure_OrFallsBackSafely()
        {
            using (Rig r = new Rig(Small))
            {
                byte[] a = Data(900, 51), b2 = Data(901, 52), c = Data(902, 53), d = Data(903, 54), e = Data(904, 55), f2 = Data(905, 56);
                string listing =
                    a.Length + "\t0\t" + Uri.EscapeDataString("photo1.jpg") + "\t\t\t" + Uri.EscapeDataString("Trip/Day 1") + "\n" +
                    b2.Length + "\t0\t" + Uri.EscapeDataString("photo2.jpg") + "\n" +                                                            // no subfolder at all: sorted by kind, as always
                    c.Length + "\t0\t" + Uri.EscapeDataString("evil.jpg") + "\t\t\t" + Uri.EscapeDataString("../../../evil") + "\n" +            // a path-traversal attempt
                    d.Length + "\t0\t" + Uri.EscapeDataString("held.jpg") + "\t\t\t" + Uri.EscapeDataString("Held by Velora") + "\n" +           // Beam's own reserved folder
                    e.Length + "\t0\t" + Uri.EscapeDataString("drive.jpg") + "\t\t\t" + Uri.EscapeDataString("C:/windows") + "\n" +              // a drive letter
                    f2.Length + "\t0\t" + Uri.EscapeDataString("dots.jpg") + "\t\t\t" + Uri.EscapeDataString("Trip/.../x") + "\n";               // nothing but dots, mid-path
                BeamBatch b;
                BeamResult res = r.E.Prepare(Dev, "Test Pixel", listing, out b);
                Runner.Equal(200, res.Code, "prepare: " + res.Error);
                VeloraPrompt pr = new VeloraPrompt(); r.E.Asked(b, pr, null); pr.Finish("allowed", "");
                Runner.Equal(200, r.E.Start(b.Id, Dev, "").Code, "start");
                SendFrom(r, b, 0, a, 0); SendFrom(r, b, 1, b2, 0); SendFrom(r, b, 2, c, 0); SendFrom(r, b, 3, d, 0); SendFrom(r, b, 4, e, 0); SendFrom(r, b, 5, f2, 0);
                for (int i = 0; i < 6; i++) WaitFile(b, i, "done");
                Runner.True(Same(Path.Combine(r.Inbox, "Trip", "Day 1", "photo1.jpg"), a), "its own place, two levels deep, is really there");
                Runner.Equal(Path.Combine("Trip", "Day 1"), b.Files[0].Folder, "the page is told the real subfolder, every level of it");
                Runner.True(Same(Path.Combine(r.Inbox, "Beam_Images", "photo2.jpg"), b2), "no subfolder at all: the usual kind sort, unchanged");
                Runner.True(Same(Path.Combine(r.Inbox, "Beam_Images", "evil.jpg"), c), "a path-traversal attempt never escapes the Inbox - it falls back to the kind sort");
                Runner.True(!Directory.Exists(Path.Combine(r.Inbox, "evil")) && !Directory.Exists(Path.GetFullPath(Path.Combine(r.Inbox, "..", "evil"))), "no such folder was ever made, inside the Inbox or beside it");
                Runner.True(Same(Path.Combine(r.Inbox, "Beam_Images", "held.jpg"), d), "Beam's own reserved folder name in a subfolder is refused, not reused as a real folder");
                Runner.True(Same(Path.Combine(r.Inbox, "Beam_Images", "drive.jpg"), e), "a drive letter in a subfolder is refused outright");
                Runner.True(Same(Path.Combine(r.Inbox, "Beam_Images", "dots.jpg"), f2), "a segment that is nothing but dots is refused, not quietly turned into a real folder named \"file\"");
            }
        }

        /// <summary>7.6.3 (Preserve Subfolders): BeamSort.SafeSegments is plain maths (no disk) - every trick it must catch, in one place.</summary>
        public static void Test_SafeSegments_PureLogic()
        {
            CollectionAssert(new[] { "Trip", "Day 1" }, BeamSort.SafeSegments("Trip/Day 1"), "a plain path, forward slashes");
            CollectionAssert(new[] { "Trip", "Day 1" }, BeamSort.SafeSegments("Trip\\Day 1"), "a plain path, backslashes (Windows-style)");
            Runner.True(BeamSort.SafeSegments("") == null, "an empty path has nothing to preserve");
            Runner.True(BeamSort.SafeSegments(null) == null, "no path at all");
            Runner.True(BeamSort.SafeSegments("..") == null, "\"..\" alone");
            Runner.True(BeamSort.SafeSegments("a/../b") == null, "\"..\" in the middle");
            Runner.True(BeamSort.SafeSegments(".") == null, "\".\" alone");
            Runner.True(BeamSort.SafeSegments("a/.../b") == null, "a segment that is nothing but dots");
            Runner.True(BeamSort.SafeSegments("a//b") == null, "an empty segment (a doubled slash)");
            Runner.True(BeamSort.SafeSegments("/a/b") == null, "a leading slash");
            Runner.True(BeamSort.SafeSegments("a/b/") == null, "a trailing slash");
            Runner.True(BeamSort.SafeSegments("C:/a") == null, "a drive letter");
            Runner.True(BeamSort.SafeSegments("a/Held by Velora/b") == null, "Beam's own Held folder, anywhere in the path");
            Runner.True(BeamSort.SafeSegments("a/.beam-incoming/b") == null, "Beam's own in-progress folder, anywhere in the path");
            Runner.True(BeamSort.SafeSegments("HELD BY VELORA") == null, "the reserved names are refused whatever the case");
            List<string> deep = new List<string>(); for (int i = 0; i < BeamEngine.MaxRelDepth + 1; i++) deep.Add("x");
            Runner.True(BeamSort.SafeSegments(string.Join("/", deep)) == null, "deeper than MaxRelDepth is refused outright");
            List<string> ok = new List<string>(); for (int i = 0; i < BeamEngine.MaxRelDepth; i++) ok.Add("x");
            Runner.True(BeamSort.SafeSegments(string.Join("/", ok)) != null, "exactly MaxRelDepth is still fine");
            Runner.True(BeamSort.SafeSegments("a:b") == null, "any letter-then-colon start is refused - .NET's own Path.Combine treats it as a drive-relative path and would ignore the Inbox entirely");
            CollectionAssert(new[] { "a_b" }, BeamSort.SafeSegments("a<b"), "an ordinary forbidden character is cleaned (BeamNames.Clean), not refused outright");
        }

        private static void CollectionAssert(string[] want, List<string> got, string why)
        {
            Runner.True(got != null && got.Count == want.Length, why + " (count)");
            if (got == null) return;
            for (int i = 0; i < want.Length; i++) Runner.Equal(want[i], got[i], why + " [" + i + "]");
        }

        /// <summary>7.6.3: Quick Note - a short text "file" that bypasses the kind folders and can be read back, text intact, for the laptop to show inline.</summary>
        public static void Test_QuickNote_StaysInTheInboxItself_AndReadsBackAsSent()
        {
            using (Rig r = new Rig(Small))
            {
                byte[] text = Encoding.UTF8.GetBytes("Pick up milk on the way home - and don't forget the birthday!");
                byte[] photo = Data(900, 41);
                string listing = text.Length + "\t0\t" + Uri.EscapeDataString("Quick note.txt") + "\tnote\n" + photo.Length + "\t0\t" + Uri.EscapeDataString("holiday.jpg") + "\n";
                BeamBatch b;
                BeamResult res = r.E.Prepare(Dev, "Test Pixel", listing, out b);
                Runner.Equal(200, res.Code, "prepare: " + res.Error);
                Runner.True(b.Files[0].IsNote && !b.Files[1].IsNote, "only the first line is marked as a note");
                Runner.True(!b.Files[0].Held, "a note is never held as a program, whatever its name");
                VeloraPrompt pr = new VeloraPrompt(); r.E.Asked(b, pr, null); pr.Finish("allowed", "");
                Runner.Equal(200, r.E.Start(b.Id, Dev, "").Code, "start");
                SendFrom(r, b, 0, text, 0); SendFrom(r, b, 1, photo, 0);
                WaitFile(b, 0, "done"); WaitFile(b, 1, "done");
                Runner.Equal("", b.Files[0].Folder, "a note stays in the Inbox itself, never sorted into Beam_Text");
                Runner.True(!Directory.Exists(Path.Combine(r.Inbox, "Beam_Text")), "no kind folder is made for a note");
                Runner.True(Same(Path.Combine(r.Inbox, "Quick note.txt"), text), "the bytes on disk are exactly what was sent");
                BeamResult read = r.E.ReadNote(b.Id, 0);
                Runner.Equal(200, read.Code, "read the note back: " + read.Error);
                Runner.True(read.Json.Contains("Pick up milk"), "the note's own text comes back: " + read.Json);
                Runner.Equal(404, r.E.ReadNote("not-a-real-id", 0).Code, "an unknown batch has no note to read");
                Runner.Equal(400, r.E.ReadNote(b.Id, 1).Code, "a real file (not a note) refuses to be read back as one");
            }
        }

        public static void Test_QuickNote_TooLong_IsRefusedBeforeAnythingIsSent()
        {
            using (Rig r = new Rig(Small))
            {
                string listing = (BeamEngine.NoteMaxSize + 1) + "\t0\t" + Uri.EscapeDataString("Quick note.txt") + "\tnote\n";
                BeamBatch b;
                BeamResult res = r.E.Prepare(Dev, "Test Pixel", listing, out b);
                Runner.Equal(400, res.Code, "a note longer than NoteMaxSize is refused at prepare time, not discovered later");
            }
        }

        /// <summary>7.6.3: Accept-Prompt Thumbnail Preview - a 5th listing field, a small base64 picture, is kept for the question
        /// alone (never a reason to refuse the batch), capped at BeamEngine.MaxThumbs files and BeamEngine.MaxThumbBytes each.</summary>
        public static void Test_PrepareThumbnails_KeptCappedAndFoundByPrompt()
        {
            using (Rig r = new Rig(Small))
            {
                string small = Convert.ToBase64String(Data(40, 1));
                string tooBig = Convert.ToBase64String(new byte[BeamEngine.MaxThumbBytes + 1]);
                StringBuilder listing = new StringBuilder();
                for (int i = 0; i < 5; i++) listing.Append("9\t0\t").Append(Uri.EscapeDataString("p" + i + ".jpg")).Append('\t').Append('\t').Append(i == 3 ? tooBig : small).Append('\n');
                BeamBatch b;
                BeamResult res = r.E.Prepare(Dev, "Test Pixel", listing.ToString(), out b);
                Runner.Equal(200, res.Code, "prepare: " + res.Error);
                Runner.True(b.Files[0].Thumb != null && b.Files[1].Thumb != null && b.Files[2].Thumb != null, "the first 3 files keep their small preview");
                Runner.True(b.Files[3].Thumb == null, "a preview over MaxThumbBytes is simply left out");
                Runner.True(b.Files[4].Thumb == null, "a 6th preview is left out too (MaxThumbs already reached)");
                VeloraPrompt pr = new VeloraPrompt(); r.E.Asked(b, pr, null);
                System.Collections.Generic.List<byte[]> thumbs = r.E.ThumbsFor(pr);
                Runner.Equal(3, thumbs.Count, "ThumbsFor finds exactly the kept previews, by the prompt it belongs to");
                Runner.Equal(0, r.E.ThumbsFor(new VeloraPrompt()).Count, "an unrelated prompt (no batch of its own) gets none");
            }
        }

        public static void Test_Programs_AreHeldAside_UntilTheOwnerSaysOk()
        {
            using (Rig r = new Rig(Small))
            {
                byte[] a = Data(3000, 12), pic = Data(3000, 13);
                BeamBatch b = Begin(r, "", "setup.exe", a, "holiday.jpg", pic);
                Runner.True(b.Files[0].Held && !b.Files[1].Held, "only the program is held");
                SendFrom(r, b, 0, a, 0); SendFrom(r, b, 1, pic, 0);
                WaitFile(b, 0, "held"); WaitFile(b, 1, "done");
                Runner.True(!File.Exists(Path.Combine(r.Inbox, "setup.exe")), "the program is NOT in the Inbox");
                string held = Path.Combine(r.Inbox, BeamNames.HeldFolder, "setup.exe");
                Runner.True(File.Exists(held), "it waits in the Held folder");
                Runner.True(r.E.StatusJson(null, true).Contains("setup.exe"), "the laptop page lists it");
                Runner.True(r.E.QuestionText(b).Contains("1 program file"), "the owner's question mentions it");
                Runner.Equal(404, r.E.ReleaseHeld("..\\holiday.jpg").Code, "path tricks cannot reach another file");
                Runner.Equal(404, r.E.ReleaseHeld("C:\\Windows\\notepad.exe").Code, "nor a drive path");
                Runner.Equal(404, r.E.DiscardHeld("nope.exe").Code, "nor a name that is not there");
                Runner.Equal(200, r.E.ReleaseHeld("setup.exe").Code, "the owner says OK");
                Runner.True(Same(Path.Combine(r.Inbox, "setup.exe"), a), "now it is in the Inbox");
                Runner.True(!Directory.Exists(Path.Combine(r.Inbox, BeamNames.HeldFolder)), "the empty Held folder is removed");
                // discard
                BeamBatch c = Begin(r, "", "x.ps1", a);
                SendFrom(r, c, 0, a, 0); WaitFile(c, 0, "held");
                Runner.Equal(200, r.E.DiscardHeld("x.ps1").Code, "or throws it away");
                Runner.True(!File.Exists(Path.Combine(r.Inbox, BeamNames.HeldFolder, "x.ps1")), "gone");
            }
        }

        public static void Test_Names_FromThePhone_AreCleanedOnTheLaptop()
        {
            using (Rig r = new Rig(Small))
            {
                byte[] a = Data(100, 14);
                BeamBatch b = Begin(r, "", "..\\..\\Windows\\evil.txt", a, "nul", a, "photo.jpg:hidden", a, "a\u202Efdp.exe", a);
                Runner.Equal("evil.txt", b.Files[0].Name, "dot-dot");
                Runner.Equal("_nul", b.Files[1].Name, "device name");
                Runner.Equal("photo.jpg_hidden", b.Files[2].Name, "data stream");
                Runner.True(b.Files[3].Held, "a look-alike program is still a program");
                for (int i = 0; i < 4; i++) SendFrom(r, b, i, a, 0);
                for (int i = 0; i < 4; i++) WaitFile(b, i, "done", "held");
                Runner.True(File.Exists(Path.Combine(r.Inbox, "Beam_Text", "evil.txt")) && File.Exists(Path.Combine(r.Inbox, "_nul")) && File.Exists(Path.Combine(r.Inbox, "photo.jpg_hidden")), "all landed inside the Inbox");
                Runner.True(!File.Exists(Path.Combine(Path.GetDirectoryName(r.Inbox), "evil.txt")) && !File.Exists(Path.Combine(r.Inbox, "..", "Windows", "evil.txt")), "nothing escaped the Inbox");
            }
        }

        public static void Test_Receive_ZeroByteAndManyFiles()
        {
            using (Rig r = new Rig(Small))
            {
                byte[] empty = new byte[0], one = Data(1, 15);
                BeamBatch b = Begin(r, "", "empty.txt", empty, "one.bin", one, "empty2.txt", empty);
                WaitFile(b, 0, "done"); WaitFile(b, 2, "done");
                Runner.Equal(0L, new FileInfo(Path.Combine(r.Inbox, "Beam_Text", "empty.txt")).Length, "an empty file arrives");
                SendFrom(r, b, 1, one, 0);
                WaitBatch(b, "done");
                Runner.True(Same(Path.Combine(r.Inbox, "one.bin"), one), "a one-byte file arrives");
            }
        }

        public static void Test_Receive_ManyFilesInOneBatch()
        {
            using (Rig r = new Rig(Small))
            {
                List<object> list = new List<object>(); List<byte[]> datas = new List<byte[]>();
                for (int i = 0; i < 40; i++) { byte[] d = Data(100 + i * 700, 100 + i); datas.Add(d); list.Add("file " + i + ".bin"); list.Add(d); }
                BeamBatch b = Begin(r, "", list.ToArray());
                for (int i = 0; i < 40; i++) SendFrom(r, b, i, datas[i], 0);
                WaitBatch(b, "done");
                for (int i = 0; i < 40; i++) Runner.True(Same(Path.Combine(r.Inbox, "file " + i + ".bin"), datas[i]), "file " + i);
                Runner.True(r.E.StatusJsonOne(b, true).Contains("\"filesDone\":40"), "40 of 40");
            }
        }

        public static void Test_Cancel_RemovesTheLeftovers_AndStopsChunks()
        {
            using (Rig r = new Rig(Small))
            {
                byte[] a = Data(Small * 3, 16);
                BeamBatch b = Begin(r, "", "x.bin", a);
                Chunk(r, b, 0, a, 0, null, null);
                Runner.Equal(200, r.E.Cancel(b.Id, Dev).Code, "the phone cancels");
                Runner.Equal("cancelled", b.State, "cancelled");
                Runner.Equal(409, Chunk(r, b, 0, a, Small, null, null).Code, "a late chunk is refused");
                string pd = Path.Combine(r.Inbox, BeamNames.PartFolder);
                for (int i = 0; i < 80 && Directory.Exists(pd) && Directory.GetFiles(pd).Length > 0; i++) Thread.Sleep(50);
                Runner.True(!Directory.Exists(pd) || Directory.GetFiles(pd).Length == 0, "the .part and state files are deleted");
                Runner.True(Directory.GetFiles(r.Inbox).Length == 0, "nothing was put in the Inbox");
                // the laptop cancels another one
                BeamBatch c = Begin(r, "", "y.bin", a);
                Runner.Equal(200, r.E.Cancel(c.Id, null).Code, "the laptop cancels");
                Runner.True(c.Message.Contains("laptop"), "and the phone is told where it was cancelled: " + c.Message);
            }
        }

        public static void Test_Pause_StopsChunks_AndFreesTheGallery_ResumeContinues()
        {
            using (Rig r = new Rig(Small))
            {
                byte[] a = Data(Small * 3, 17);
                BeamBatch b = Begin(r, "", "x.bin", a);
                Runner.True(r.E.Running, "running: the phone gallery is paused");
                Chunk(r, b, 0, a, 0, null, null);
                Runner.Equal(200, r.E.Pause(null, "Paused on the laptop.").Code, "the Pause transfer button");
                Runner.Equal("paused", b.State, "paused");
                Runner.True(!r.E.Running, "the gallery is free again at once");
                BeamResult late = Chunk(r, b, 0, a, Small, null, null);
                Runner.True(late.Code == 409 && late.Json.Contains("paused"), "a chunk while paused: refused, and it says why");
                Runner.Equal(200, r.E.Resume(b.Id, Dev).Code, "continue");
                Runner.True(r.E.Running, "running again");
                SendFrom(r, b, 0, a, Small);
                WaitFile(b, 0, "done");
                Runner.True(!r.E.Running, "finished: not running");
            }
        }

        public static void Test_Restart_PowerCut_TheTransferContinuesFromTheStateFile()
        {
            string cfg = Runner.NewFolder("beamcfg"), inbox = Runner.NewFolder("beaminbox");
            byte[] a = Data(Small * 5 + 77, 18);
            string id;
            using (BeamEngine e1 = new BeamEngine(cfg, Small) { AwakeEnabled = false })
            {
                Runner.True(e1.SetInbox(inbox) == null && e1.SetEnabled(true) == null, "set up");
                BeamBatch b;
                Runner.Equal(200, e1.Prepare(Dev, "Pixel", Listing("movie.mkv", a), out b).Code, "prepare");
                VeloraPrompt pr = new VeloraPrompt(); e1.Asked(b, pr, null); pr.Finish("allowed", ""); e1.Start(b.Id, Dev, "");
                id = b.Id;
                for (int off = 0; off < Small * 3; off += Small) Runner.Equal(200, e1.WriteChunk(id, Dev, 0, off, Small, Sha(a, off, Small), null, new MemoryStream(a, off, Small)).Code, "chunk");
                // a power cut in the middle of the 4th chunk: some bytes made it to the .part file, nothing was recorded
                string part = Path.Combine(inbox, BeamNames.PartFolder, id + "-0.part");
                using (FileStream fs = new FileStream(part, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) fs.Write(new byte[] { 9, 9, 9, 9, 9 }, 0, 5);
            }
            // Velora starts again: a new engine on the same folders
            using (BeamEngine e2 = new BeamEngine(cfg, Small) { AwakeEnabled = false })
            {
                string j = e2.StatusJson(null, true);
                Runner.True(j.Contains(id) && j.Contains("interrupted"), "the transfer is remembered and 'interrupted': " + j);
                Runner.True(e2.Enabled && e2.Inbox == inbox, "the switch and the Inbox are remembered");
                BeamResult st = e2.Status(id, Dev);
                Runner.True(st.Json.Contains("\"have\":" + (Small * 3)), "the resume point is three whole chunks (the torn bytes do not count): " + st.Json);
                Runner.Equal(200, e2.Resume(id, Dev).Code, "the phone is back and continues");
                for (int off = Small * 3; off < a.Length; off += Small)
                {
                    int len = Math.Min(Small, a.Length - off); bool last = off + Small >= a.Length;
                    BeamResult res = e2.WriteChunk(id, Dev, 0, off, len, Sha(a, off, len), last ? Chain(a, Small) : null, new MemoryStream(a, off, len));
                    Runner.Equal(200, res.Code, "chunk at " + off + ": " + res.Error);
                }
                string target = Path.Combine(inbox, "Beam_Video", "movie.mkv");
                for (int i = 0; i < 400 && !File.Exists(target); i++) Thread.Sleep(25);
                Runner.True(Same(target, a), "complete and exact after a restart with torn bytes");
            }
        }

        public static void Test_Restart_StateOfAnotherPhoneStaysHidden_AndOldLeftoversAreCleaned()
        {
            string cfg = Runner.NewFolder("beamcfg"), inbox = Runner.NewFolder("beaminbox");
            byte[] a = Data(Small * 2, 19);
            string id;
            using (BeamEngine e1 = new BeamEngine(cfg, Small) { AwakeEnabled = false })
            {
                e1.SetInbox(inbox); e1.SetEnabled(true);
                BeamBatch b; e1.Prepare(Dev, "Pixel", Listing("x.bin", a), out b);
                VeloraPrompt pr = new VeloraPrompt(); e1.Asked(b, pr, null); pr.Finish("allowed", ""); e1.Start(b.Id, Dev, "");
                e1.WriteChunk(b.Id, Dev, 0, 0, Small, Sha(a, 0, Small), null, new MemoryStream(a, 0, Small));
                id = b.Id;
            }
            using (BeamEngine e2 = new BeamEngine(cfg) { AwakeEnabled = false })
            {
                Runner.Equal(404, e2.Status(id, "dev-bbbb").Code, "another phone cannot see it after a restart either");
                Runner.True(!e2.StatusJson("dev-bbbb", false).Contains(id), "and it is not in its list");
            }
            // a week later the state and the .part are cleaned up by themselves
            string sf = Path.Combine(inbox, BeamNames.PartFolder, id + ".state");
            File.SetLastWriteTimeUtc(sf, DateTime.UtcNow.AddDays(-8));
            using (BeamEngine e3 = new BeamEngine(cfg) { AwakeEnabled = false })
            {
                Runner.True(!File.Exists(sf) && !File.Exists(Path.Combine(inbox, BeamNames.PartFolder, id + "-0.part")), "old leftovers are removed");
            }
        }

        public static void Test_Switch_OffByDefault_NeedsAnInbox_AndOffMeansOff()
        {
            string cfg = Runner.NewFolder("beamcfg"), inbox = Runner.NewFolder("beaminbox");
            using (BeamEngine e = new BeamEngine(cfg) { AwakeEnabled = false })
            {
                Runner.True(!e.Enabled, "off until the owner switches it on");
                Runner.True(e.SetEnabled(true) != null, "cannot switch on without an Inbox");
                BeamBatch b;
                Runner.Equal(403, e.Prepare(Dev, "Pixel", "5\t0\ta.txt\n", out b).Code, "while off, a phone is refused");
                Runner.True(e.SetInbox(inbox) == null && e.SetEnabled(true) == null, "now on");
                Runner.Equal(200, e.Prepare(Dev, "Pixel", "5\t0\ta.txt\n", out b).Code, "accepted");
                VeloraPrompt pr = new VeloraPrompt(); e.Asked(b, pr, null); pr.Finish("allowed", ""); e.Start(b.Id, Dev, "");
                Runner.True(e.Running, "running");
                Runner.True(e.SetEnabled(false) == null, "switched off in Settings");
                Runner.True(!e.Running, "a running transfer is paused when Beam is switched off");
                Runner.Equal(403, e.Start(b.Id, Dev, "").Code, "nothing continues while off");
            }
            using (BeamEngine again = new BeamEngine(cfg) { AwakeEnabled = false })
                Runner.True(!again.Enabled && again.Inbox == inbox, "the choice survives a restart (off, with its Inbox)");
        }

        public static void Test_Inbox_NeverAProtectedOrSystemFolder()
        {
            string cfg = Runner.NewFolder("beamcfg"), prot = Runner.NewFolder("beamprot"), parent = Runner.NewFolder("beamparent");
            string inside = Path.Combine(prot, "sub"); Directory.CreateDirectory(inside);
            string holding = Path.Combine(parent, "holding"); Directory.CreateDirectory(holding);
            using (BeamEngine e = new BeamEngine(cfg) { AwakeEnabled = false })
            {
                e.ProtectedPaths = () => new List<string> { prot, holding };
                Runner.True(e.SetInbox(prot) != null, "a protected folder is refused");
                Runner.True(e.SetInbox(inside) != null, "a folder inside a protected folder is refused");
                Runner.True(e.SetInbox(parent) != null, "a folder that CONTAINS a protected folder is refused too");
                Runner.True(e.SetInbox(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) != null, "the Windows folder is refused");
                Runner.True(e.SetInbox(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)) != null, "Program Files is refused");
                Runner.True(e.SetInbox("C:\\") != null, "a drive's top is refused");
                Runner.True(e.SetInbox(Path.Combine(cfg, "missing")) != null, "a folder that does not exist is refused");
                Runner.True(e.SetInbox("") != null, "nothing is refused");
                Runner.True(e.SetInbox("\\\\server\\share\\x") != null, "a network share is refused");
                e.ProtectedPaths = () => { throw new InvalidOperationException("still starting"); };
                string fine = Runner.NewFolder("beamfine");
                Runner.True(e.SetInbox(fine) != null, "while Velora cannot tell which folders are protected, nothing is accepted");
                e.ProtectedPaths = () => new List<string>();
                Runner.True(e.SetInbox(fine) == null, "an ordinary folder is fine");
            }
        }

        public static void Test_Inbox_ChangeRefusedWhileTransfersAreUnfinished()
        {
            using (Rig r = new Rig(Small))
            {
                byte[] a = Data(Small * 2, 20);
                BeamBatch b = Begin(r, "", "x.bin", a);
                Chunk(r, b, 0, a, 0, null, null);
                string other = Runner.NewFolder("beamother");
                Runner.True(r.E.SetInbox(other) != null, "another Inbox is refused while a transfer is unfinished");
                r.E.Cancel(b.Id, null);
                Runner.True(r.E.SetInbox(other) == null, "after it is over it can change");
            }
        }

        public static void Test_Gentle_SlowsTheRateDown()
        {
            using (Rig r = new Rig(1024 * 1024))
            {
                byte[] a = Data(1024 * 1024, 21);
                BeamBatch b = Begin(r, "", "x.bin", a);
                r.E.SetGentle(2);                                                // very gentle: 4 MB/s
                System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
                Runner.Equal(200, Chunk(r, b, 0, a, 0, null, Chain(a, 1024 * 1024)).Code, "chunk");
                Runner.True(w.ElapsedMilliseconds >= 200, "1 MB at 4 MB/s takes at least ~250 ms (took " + w.ElapsedMilliseconds + ")");
                WaitFile(b, 0, "done");
            }
        }

        public static void Test_OneChunkAtATime_ForOneFile()
        {
            using (Rig r = new Rig(Small))
            {
                byte[] a = Data(Small * 2, 22);
                BeamBatch b = Begin(r, "", "x.bin", a);
                ManualResetEvent hold = new ManualResetEvent(false), started = new ManualResetEvent(false);
                BlockStream blocker = new BlockStream(Data(Small, 22).Length, hold, started);
                BeamResult first = null;
                Thread t = new Thread(() => { first = r.E.WriteChunk(b.Id, Dev, 0, 0, Small, Sha(a, 0, Small), null, new BlockStream(a, 0, Small, hold, started)); }) { IsBackground = true };
                t.Start();
                Runner.True(started.WaitOne(5000), "the first chunk is arriving");
                BeamResult second = Chunk(r, b, 0, a, 0, null, null);
                Runner.True(second.Code == 409 && second.Error.Contains("already arriving"), "a second chunk of the same file at the same time: refused: " + second.Error);
                hold.Set(); t.Join(5000);
                Runner.Equal(200, first.Code, "the first one completes");
            }
        }

        private sealed class BlockStream : Stream
        {
            private readonly byte[] d; private int pos; private readonly int end; private readonly ManualResetEvent hold, started;
            public BlockStream(int dummy, ManualResetEvent hold, ManualResetEvent started) { this.hold = hold; this.started = started; d = new byte[0]; }
            public BlockStream(byte[] data, int off, int len, ManualResetEvent hold, ManualResetEvent started) { d = data; pos = off; end = off + len; this.hold = hold; this.started = started; }
            public override int Read(byte[] buffer, int offset, int count) { started.Set(); hold.WaitOne(10000); int n = Math.Min(count, end - pos); if (n <= 0) return 0; Array.Copy(d, pos, buffer, offset, n); pos += n; return n; }
            public override bool CanRead { get { return true; } } public override bool CanSeek { get { return false; } } public override bool CanWrite { get { return false; } }
            public override long Length { get { return end; } } public override long Position { get { return pos; } set { throw new NotSupportedException(); } }
            public override void Flush() { } public override long Seek(long o, SeekOrigin s) { throw new NotSupportedException(); }
            public override void SetLength(long v) { throw new NotSupportedException(); } public override void Write(byte[] b, int o, int c) { throw new NotSupportedException(); }
        }

        public static void Test_Rate_PrepareIsLimited_AndOpenBatchesAreCapped()
        {
            using (Rig r = new Rig(Small))
            {
                BeamBatch b; int ok = 0, refused = 0;
                for (int i = 0; i < 10; i++) { BeamResult res = r.E.Prepare(Dev, "Pixel", "5\t0\ta" + i + ".txt\n", out b); if (res.Code == 200) ok++; else if (res.Code == 429) refused++; }
                Runner.True(ok <= 6 && refused >= 4, "a flood of 'prepare' is slowed down: ok=" + ok + " refused=" + refused);
            }
        }

        public static void Test_Doctor_HistoryAndActivityNoteNeverHoldFileNames()
        {
            using (Rig r = new Rig(Small))
            {
                List<string> notes = new List<string>();
                r.E.Note = (t, d) => notes.Add(t + " | " + d);
                byte[] a = Data(200, 23);
                BeamBatch b = Begin(r, "", "secret holiday plan.pdf", a);
                SendFrom(r, b, 0, a, 0);
                WaitBatch(b, "done");
                Runner.True(notes.Count == 1 && notes[0].Contains("received 1 file") && !notes[0].Contains("secret") && !notes[0].Contains("holiday"), "the activity note has counts only: " + string.Join(";", notes.ToArray()));
                Runner.True(r.E.HistoryJson().Contains("secret holiday plan.pdf"), "the history list (on this PC, for the owner) has the name");
                r.E.ClearHistory();
                Runner.True(!r.E.HistoryJson().Contains("secret"), "and can be cleared");
            }
        }

        public static void Test_WifiBand_IsReadFromNetshText()
        {
            string five = "    Name                   : Wi-Fi\r\n    State                  : connected\r\n    SSID                   : iQ15R\r\n    Radio type             : 802.11ac\r\n    Band                   : 5 GHz\r\n    Channel                : 161\r\n    Receive rate (Mbps)    : 866.7\r\n    Transmit rate (Mbps)   : 866.7\r\n    Signal                 : 87%\r\n";
            string j = BeamWifi.Parse(five);
            Runner.True(j.Contains("\"band\":\"5 GHz\"") && j.Contains("\"channel\":161") && j.Contains("\"rate\":866") && j.Contains("\"signal\":87") && j.Contains("802.11ac"), "5 GHz: " + j);
            string two = "    State                  : connected\r\n    Radio type             : 802.11n\r\n    Channel                : 11\r\n    Receive rate (Mbps)    : 144.4\r\n    Signal                 : 87%\r\n";
            Runner.True(BeamWifi.Parse(two).Contains("\"band\":\"2.4 GHz\""), "no Band line: worked out from the channel");
            Runner.Equal("null", BeamWifi.Parse("    State                  : disconnected\r\n"), "not connected");
            Runner.True(!BeamWifi.Parse(five).Contains("iQ15R"), "the network name is never kept");
        }

        // ---------------- laptop -> phone ----------------
        public static void Test_Offer_ProtectedFilesAndFoldersAreNeverSent()
        {
            using (Rig r = new Rig(Small))
            {
                string prot = Runner.NewFolder("beamprot"), ok = Runner.NewFolder("beamok");
                File.WriteAllText(Path.Combine(prot, "secret.jpg"), "secret");
                File.WriteAllText(Path.Combine(ok, "fine.mp4"), "fine");
                r.E.ProtectedPaths = () => new List<string> { prot };
                BeamBatch b;
                BeamResult none = r.E.Offer(new List<string> { Path.Combine(prot, "secret.jpg"), ok }, out b);
                Runner.True(none.Code == 400 && b == null, "a file in a protected folder, and a folder, are both refused: " + none.Error);
                BeamResult res = r.E.Offer(new List<string> { Path.Combine(prot, "secret.jpg"), Path.Combine(ok, "fine.mp4"), Path.Combine(ok, "missing.mp4") }, out b);
                Runner.True(res.Code == 200 && b.Files.Count == 1 && b.Files[0].Name == "fine.mp4", "only the ordinary file is offered");
                Runner.True(b.Message.Contains("2 files were left out"), "and the owner is told: " + b.Message);
                Runner.True(!r.E.StatusJson(null, true).Contains(prot), "the protected folder's path is nowhere in the status");
            }
        }

        // 7.6.1: the Android app asks twice for every file (its screen first, then the app, which saves it). A small file goes out in
        // full to the first, so the second found the transfer "over" and the file was never saved on the phone.
        public static void Test_Offer_TheAppsSecondRequestIsServed_ForASmallFileToo()
        {
            using (Rig r = new Rig(Small))
            {
                string d = Runner.NewFolder("beamsend");
                string p = Path.Combine(d, "note.pdf"); File.WriteAllBytes(p, Data(5000, 9));
                BeamBatch b; r.E.Offer(new List<string> { p }, out b);
                r.E.Accept(b.Id, Dev, "iQOO");
                BeamFile f, g; BeamBatch bb;
                Runner.True(r.E.CheckServe(b.Id, Dev, 0, out bb, out f) == null, "the screen's request");
                r.E.ServeEnd(b, f, 0, f.Size, 0, true);
                Runner.Equal("done", b.State, "every byte went out");
                DateTime finished = b.Finished;
                BeamResult second = r.E.CheckServe(b.Id, Dev, 0, out bb, out g);
                Runner.True(second == null, "the app's own request is served: " + (second == null ? "" : second.Code + " " + second.Error));
                Runner.True(r.E.Sent(b, g, 100, 100, System.Diagnostics.Stopwatch.StartNew()), "and it is not cut after its first piece");
                r.E.ServeEnd(b, g, 0, g.Size, 100, true);
                Runner.True(b.State == "done" && b.Finished == finished, "the transfer is not counted a second time");
                Runner.Equal(404, r.E.CheckServe(b.Id, "dev-bbbb", 0, out bb, out g).Code, "another phone still gets nothing");
                b.Finished = DateTime.UtcNow - BeamEngine.FetchAgainFor - TimeSpan.FromSeconds(1);
                Runner.Equal(410, r.E.CheckServe(b.Id, Dev, 0, out bb, out g).Code, "later the offer is gone");
            }
        }

        public static void Test_Offer_TwoRequestsAtOnce_TheSecondIsNotCutWhenTheFirstFinishes()
        {
            using (Rig r = new Rig(Small))
            {
                string d = Runner.NewFolder("beamsend");
                string p = Path.Combine(d, "clip.mp4"); File.WriteAllBytes(p, Data(5000, 10));
                BeamBatch b; r.E.Offer(new List<string> { p }, out b); r.E.Accept(b.Id, Dev, "iQOO");
                BeamFile f, g; BeamBatch bb;
                r.E.CheckServe(b.Id, Dev, 0, out bb, out f); r.E.CheckServe(b.Id, Dev, 0, out bb, out g);      // both are on the way
                r.E.ServeEnd(b, f, 0, f.Size, 0, true);                                                       // the first happens to end first
                Runner.True(r.E.Sent(b, g, 100, 100, System.Diagnostics.Stopwatch.StartNew()), "the second carries on");
                b.State = "cancelled";
                Runner.True(!r.E.Sent(b, g, 100, 200, System.Diagnostics.Stopwatch.StartNew()), "a cancel still stops it");
                Runner.Equal(410, r.E.CheckServe(b.Id, Dev, 0, out bb, out g).Code, "and a cancelled transfer is never served again");
            }
        }

        public static void Test_Offer_AcceptedByOnePhoneOnly_AndAFileThatChangedIsRefused()
        {
            using (Rig r = new Rig(Small))
            {
                string d = Runner.NewFolder("beamsend");
                string p = Path.Combine(d, "movie.mp4"); File.WriteAllBytes(p, Data(5000, 24));
                BeamBatch b; Runner.Equal(200, r.E.Offer(new List<string> { p }, out b).Code, "offer");
                BeamFile f; BeamBatch bb;
                Runner.Equal(404, r.E.CheckServe(b.Id, Dev, 0, out bb, out f).Code, "no download before the phone accepted (a phone that has not accepted is not the owner of it)");
                Runner.Equal(200, r.E.Accept(b.Id, Dev, "Pixel").Code, "the phone takes it");
                Runner.Equal(404, r.E.Accept(b.Id, "dev-bbbb", "Other").Code, "a second phone cannot take an offer that is already taken");
                Runner.True(r.E.CheckServe(b.Id, Dev, 0, out bb, out f) == null, "the owner may download");
                Runner.Equal(404, r.E.CheckServe(b.Id, "dev-bbbb", 0, out bb, out f).Code, "the other phone may not");
                File.AppendAllText(p, "more");                                   // the file changes after it was offered
                BeamResult changed = r.E.CheckServe(b.Id, Dev, 0, out bb, out f);
                Runner.True(changed != null && changed.Code == 409 && changed.Error.Contains("changed"), "a file that changed is refused: " + (changed != null ? changed.Error : "null"));
            }
        }

        public static void Test_Offer_EveryFileOut_ButTheLastConnectionEndedEarly_IsDoneNotStuck()
        {
            using (Rig r = new Rig(Small))
            {
                string d = Runner.NewFolder("beamsend");
                string p = Path.Combine(d, "a.bin"); File.WriteAllBytes(p, Data(5000, 7));
                BeamBatch b; Runner.Equal(200, r.E.Offer(new List<string> { p }, out b).Code, "offer");
                Runner.Equal(200, r.E.Accept(b.Id, Dev, "Pixel").Code, "accepted");
                BeamFile f; BeamBatch bb; Runner.True(r.E.CheckServe(b.Id, Dev, 0, out bb, out f) == null, "serving");
                r.E.ServeEnd(b, f, 0, f.Size, 0, false);                         // all bytes went out, the phone closed the connection a moment early
                Runner.Equal("done", b.State, "a batch whose every byte arrived is done, not interrupted");
                Runner.True(r.E.StatusJsonOne(b, false).Contains("\"finished\":") && !r.E.StatusJsonOne(b, false).Contains("\"finished\":0,"), "the status says when it finished");
                // the other order: cut part-way, continued, and the last piece ends early again
                BeamBatch c; Runner.Equal(200, r.E.Offer(new List<string> { p }, out c).Code, "offer 2");
                r.E.Accept(c.Id, Dev, "Pixel"); BeamFile g;
                Runner.True(r.E.CheckServe(c.Id, Dev, 0, out bb, out g) == null, "serving 2");
                r.E.ServeEnd(c, g, 0, 2500, 0, false);
                Runner.Equal("interrupted", c.State, "cut half way");
                Runner.Equal(200, r.E.Resume(c.Id, Dev).Code, "continue");
                Runner.True(r.E.CheckServe(c.Id, Dev, 0, out bb, out g) == null, "serving the rest");
                r.E.ServeEnd(c, g, 2500, 2500, 0, false);
                Runner.Equal("done", c.State, "the rest arrived: done");
                // a batch that is "interrupted" although every file is there (an older run) finishes when the phone taps Continue
                BeamBatch e; Runner.Equal(200, r.E.Offer(new List<string> { p }, out e).Code, "offer 3");
                r.E.Accept(e.Id, Dev, "Pixel"); BeamFile h;
                Runner.True(r.E.CheckServe(e.Id, Dev, 0, out bb, out h) == null, "serving 3");
                h.State = "done"; e.State = "interrupted";
                Runner.Equal(200, r.E.Resume(e.Id, Dev).Code, "continue 3");
                Runner.Equal("done", e.State, "Continue on a finished batch finishes it");
            }
        }

        // ---------------- the real routes, through the phone door's own handler ----------------
        internal sealed class HttpRig : IDisposable
        {
            public ServerTests.FakeHost Host = new ServerTests.FakeHost();
            public VeloraServer Server; public PhoneAccess Phone; public BeamEngine E;
            public string Cookie, Device, Cookie2, LaptopCookie, Inbox;
            public HttpRig()
            {
                Server = ServerTests.NewServer(Host);
                string phoneDir = Runner.NewFolder("beamphone");
                Phone = new PhoneAccess(phoneDir); Phone.Enabled = true; Server.Phone = Phone; Phone.Confirm = (n, num) => true;
                Cookie = Pair("Pixel One"); Device = Cookie.Split('.')[0];
                Cookie2 = Pair("Pixel Two");
                LaptopCookie = ServerTests.WindowSession(Server);
                Inbox = Runner.NewFolder("beaminbox");
                E = new BeamEngine(Runner.NewFolder("beamcfg")) { AwakeEnabled = false, Chunk = Small };
                Server.Beam = E;
                Host.AnswerWith = "allowed";
            }
            private string Pair(string name) { string m; string link = Phone.StartPairing("127.0.0.1", out m); return Phone.Claim(link.Substring(link.IndexOf("c=") + 2).Split('&')[0], name); }
            public void TurnOn() { Runner.True(E.SetInbox(Inbox) == null && E.SetEnabled(true) == null, "Beam on"); }
            public void Dispose() { E.Dispose(); Server.Dispose(); }
        }

        internal sealed class BReply { public int Code; public string Head = "", Text = ""; public byte[] Body = new byte[0]; }

        internal static BReply Remote(HttpRig rig, string method, string path, string cookie, byte[] body, bool origin = true, bool header = true, string extra = "")
        {
            TcpListener l = new TcpListener(IPAddress.Loopback, 0); l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port;
            string self = "https://127.0.0.1:" + port;
            Thread t = new Thread(() => { try { using (TcpClient c = l.AcceptTcpClient()) using (NetworkStream ns = c.GetStream()) rig.Server.ServeRemote(ns, self, rig.Phone); } catch { } }) { IsBackground = true };
            t.Start();
            try
            {
                using (TcpClient c = new TcpClient("127.0.0.1", port))
                {
                    c.ReceiveTimeout = 60000;
                    NetworkStream ns = c.GetStream();
                    StringBuilder q = new StringBuilder();
                    q.Append(method).Append(' ').Append(path).Append(" HTTP/1.1\r\nHost: 127.0.0.1:").Append(port).Append("\r\n");
                    if (origin) q.Append("Origin: ").Append(self).Append("\r\n");
                    if (header) q.Append("X-Velora: 1\r\n");
                    if (cookie != null) q.Append("Cookie: sfphone=").Append(cookie).Append("\r\n");
                    q.Append(extra);
                    if (method == "POST") q.Append("Content-Length: ").Append(body == null ? 0 : body.Length).Append("\r\n");
                    q.Append("Connection: close\r\n\r\n");
                    byte[] head = Encoding.ASCII.GetBytes(q.ToString()); ns.Write(head, 0, head.Length);
                    if (body != null && body.Length > 0) ns.Write(body, 0, body.Length);
                    MemoryStream ms = new MemoryStream(); ns.CopyTo(ms);
                    byte[] all = ms.ToArray();
                    int split = -1; for (int i = 0; i + 3 < all.Length; i++) if (all[i] == 13 && all[i + 1] == 10 && all[i + 2] == 13 && all[i + 3] == 10) { split = i; break; }
                    BReply r = new BReply { Head = Encoding.ASCII.GetString(all, 0, split) };
                    r.Body = new byte[all.Length - split - 4]; Array.Copy(all, split + 4, r.Body, 0, r.Body.Length);
                    r.Text = Encoding.UTF8.GetString(r.Body);
                    r.Code = int.Parse(r.Head.Split(' ')[1]);
                    return r;
                }
            }
            finally { try { l.Stop(); } catch { } }
        }

        private static string Field(string json, string name) { return ServerTests.Field(json, name); }

        public static void Test_Http_OffUnpairedAndForbidden()
        {
            using (HttpRig rig = new HttpRig())
            {
                Runner.Equal(401, Remote(rig, "GET", "/api/v1/beam/status", null, null).Code, "an unpaired phone gets nothing");
                Runner.Equal(401, Remote(rig, "POST", "/api/v1/beam/chunk?b=x&f=0&o=0&n=1&h=x", "abc.def", new byte[1]).Code, "a made-up key gets nothing");
                BReply st = Remote(rig, "GET", "/api/v1/beam/status", rig.Cookie, null);
                Runner.True(st.Code == 200 && st.Text.Contains("\"enabled\":false"), "a paired phone is told Beam is off: " + st.Text);
                BReply prep = Remote(rig, "POST", "/api/v1/beam/prepare", rig.Cookie, Encoding.UTF8.GetBytes("5\t0\ta.txt\n"));
                Runner.True(prep.Code == 403 && prep.Text.Contains("\"off\":true"), "while off, the phone cannot send: " + prep.Text);
                Runner.True(rig.Host.Calls.TrueNone("ask beam-allow"), "and the owner is not even asked");
                rig.TurnOn();
                Runner.Equal(403, Remote(rig, "POST", "/api/v1/beam/prepare", rig.Cookie, Encoding.UTF8.GetBytes("5\t0\ta.txt\n"), origin: false).Code, "no Origin: refused");
                Runner.Equal(403, Remote(rig, "POST", "/api/v1/beam/prepare", rig.Cookie, Encoding.UTF8.GetBytes("5\t0\ta.txt\n"), header: false).Code, "no Velora header: refused");
                // laptop-only things are not reachable from a phone
                foreach (string p in new[] { "/api/v1/beam/settings?on=0", "/api/v1/beam/release?name=a.exe", "/api/v1/beam/discard?name=a.exe", "/api/v1/beam/forget?b=1", "/api/v1/beam/clear-history", "/api/v1/prompts?kind=beam-inbox", "/api/v1/prompts?kind=beam-pick" })
                {
                    BReply res = Remote(rig, "POST", p, rig.Cookie, null);
                    Runner.True(res.Code == 404 || res.Code == 403, "a phone cannot " + p + " (got " + res.Code + ")");
                }
                Runner.True(rig.E.Enabled, "and Beam is still on");
                Runner.Equal(404, Remote(rig, "GET", "/api/v1/beam/history", rig.Cookie, null).Code, "the history is the laptop's only");
                BReply sp = Remote(rig, "GET", "/api/v1/beam/status", rig.Cookie, null);
                Runner.True(!sp.Text.Contains("\"inbox\"") && !sp.Text.Contains(rig.Inbox), "the phone is never told the Inbox path: " + sp.Text);
            }
        }

        public static void Test_Http_LaptopSettings_OnlyFromTheLaptop_WithItsSession()
        {
            using (HttpRig rig = new HttpRig())
            {
                Runner.Equal(401, ServerTests.Call(rig.Server, "POST", "/api/v1/beam/settings?on=1", null, true).Code, "no session: refused");
                ServerTests.Reply no = ServerTests.Call(rig.Server, "POST", "/api/v1/beam/settings?on=1", rig.LaptopCookie, true);
                Runner.True(no.Code == 409 && no.Body.Contains("Inbox"), "switching on without an Inbox is refused with a plain reason: " + no.Body);
                rig.E.SetInbox(rig.Inbox);
                ServerTests.Reply yes = ServerTests.Call(rig.Server, "POST", "/api/v1/beam/settings?on=1&gentle=1", rig.LaptopCookie, true);
                Runner.True(yes.Code == 200 && yes.Body.Contains("\"enabled\":true") && yes.Body.Contains("\"gentle\":1") && yes.Body.Contains("\"inbox\""), "now on, gentle, and the laptop is told the Inbox: " + yes.Body);
                Runner.True(rig.Host.Notes.Exists(n => n.StartsWith("Beam switched ON")), "the switch is noted in the activity log");
                Runner.Equal(403, ServerTests.Call(rig.Server, "POST", "/api/v1/beam/settings?on=0", rig.LaptopCookie, false).Code, "a POST from another page is refused");
                ServerTests.Reply status = ServerTests.Call(rig.Server, "GET", "/api/v1/status", rig.LaptopCookie, false);
                Runner.True(status.Body.Contains("\"beam\":{\"on\":true,\"running\":false"), "the ordinary status carries the short Beam summary: " + status.Body);
            }
        }

        private static string Listing1(string name, byte[] d) { return d.Length + "\t0\t" + Uri.EscapeDataString(name) + "\n"; }

        public static void Test_Http_UploadEndToEnd_ThenGalleryPausedWhileRunning()
        {
            using (HttpRig rig = new HttpRig())
            {
                rig.TurnOn();
                byte[] a = Data(Small * 3 + 999, 30), b2 = Data(2222, 31);
                BReply prep = Remote(rig, "POST", "/api/v1/beam/prepare", rig.Cookie, Encoding.UTF8.GetBytes(Listing1("one.bin", a) + Listing1("two.bin", b2)));
                Runner.Equal(200, prep.Code, "prepare: " + prep.Text);
                Runner.True(rig.Host.Calls.Exists(c => c.StartsWith("ask beam-allow")), "the owner was asked ONE question");
                Runner.True(rig.Host.Last.Info.Contains("2 files") && rig.Host.Last.Info.Contains("Pixel One"), "naming the phone and the count: " + rig.Host.Last.Info);
                string id = Field(prep.Text, "id");
                BReply poll = null;
                for (int i = 0; i < 100; i++) { poll = Remote(rig, "GET", "/api/v1/beam/batch?b=" + id, rig.Cookie, null); if (Field(poll.Text, "state") != "asking") break; Thread.Sleep(50); }
                Runner.Equal("ready", Field(poll.Text, "state"), "the owner said yes");
                Runner.Equal(404, Remote(rig, "GET", "/api/v1/beam/batch?b=" + id, rig.Cookie2, null).Code, "the other phone cannot see this batch");
                Runner.Equal(200, Remote(rig, "POST", "/api/v1/beam/start?b=" + id, rig.Cookie, null).Code, "start");
                // the phone gallery waits while the transfer runs (the app itself and Beam keep working)
                Runner.Equal(423, Remote(rig, "GET", "/api/library", rig.Cookie, null).Code, "gallery data: held back");
                Runner.Equal(423, Remote(rig, "GET", "/t/abcdef", rig.Cookie, null).Code, "photos: held back");
                Runner.Equal(423, Remote(rig, "GET", "/api/v1/music/library", rig.Cookie, null).Code, "songs: held back");
                Runner.Equal(200, Remote(rig, "GET", "/api/v1/beam/status", rig.Cookie, null).Code, "Beam itself still answers");
                Runner.Equal(200, Remote(rig, "GET", "/", rig.Cookie, null).Code, "the app frame still loads");
                BReply sum = Remote(rig, "GET", "/api/v1/status", rig.Cookie, null);
                Runner.True(sum.Text.Contains("\"beam\":{\"on\":true,\"running\":true"), "the status tells every page: " + sum.Text);
                // chunks, each streamed
                for (int off = 0; off < a.Length; off += Small)
                {
                    int len = Math.Min(Small, a.Length - off); byte[] part = new byte[len]; Array.Copy(a, off, part, 0, len);
                    bool last = off + Small >= a.Length;
                    BReply c = Remote(rig, "POST", "/api/v1/beam/chunk?b=" + id + "&f=0&o=" + off + "&n=" + len + "&h=" + Sha(a, off, len) + (last ? "&all=" + Chain(a, Small) : ""), rig.Cookie, part);
                    Runner.Equal(200, c.Code, "chunk " + off + ": " + c.Text);
                }
                BReply bad = Remote(rig, "POST", "/api/v1/beam/chunk?b=" + id + "&f=1&o=0&n=" + b2.Length + "&h=" + new string('0', 64), rig.Cookie, b2);
                Runner.Equal(422, bad.Code, "a damaged chunk over HTTP: 422");
                BReply good = Remote(rig, "POST", "/api/v1/beam/chunk?b=" + id + "&f=1&o=0&n=" + b2.Length + "&h=" + Sha(b2, 0, b2.Length) + "&all=" + Chain(b2, Small), rig.Cookie, b2);
                Runner.Equal(200, good.Code, "and the right one");
                for (int i = 0; i < 200; i++) { poll = Remote(rig, "GET", "/api/v1/beam/batch?b=" + id, rig.Cookie, null); if (Field(poll.Text, "state") == "done") break; Thread.Sleep(50); }
                Runner.Equal("done", Field(poll.Text, "state"), "done: " + poll.Text);
                Runner.True(Same(Path.Combine(rig.Inbox, "one.bin"), a) && Same(Path.Combine(rig.Inbox, "two.bin"), b2), "both files are in the Inbox, exact");
                Runner.True(Remote(rig, "GET", "/api/library", rig.Cookie, null).Code != 423, "finished: the gallery is free again");
            }
        }

        public static void Test_Http_PauseFreesTheGallery_AndAnotherPhoneMayPause_ButNotCancel()
        {
            using (HttpRig rig = new HttpRig())
            {
                rig.TurnOn();
                byte[] a = Data(Small * 2, 32);
                BReply prep = Remote(rig, "POST", "/api/v1/beam/prepare", rig.Cookie, Encoding.UTF8.GetBytes(Listing1("x.bin", a)));
                string id = Field(prep.Text, "id");
                for (int i = 0; i < 100 && Field(Remote(rig, "GET", "/api/v1/beam/batch?b=" + id, rig.Cookie, null).Text, "state") == "asking"; i++) Thread.Sleep(50);
                Remote(rig, "POST", "/api/v1/beam/start?b=" + id, rig.Cookie, null);
                Runner.Equal(423, Remote(rig, "GET", "/api/library", rig.Cookie2, null).Code, "the OTHER phone's gallery waits too (the hotspot is shared)");
                Runner.Equal(200, Remote(rig, "POST", "/api/v1/beam/pause", rig.Cookie2, null).Code, "the other phone's Pause transfer button works");
                Runner.True(Remote(rig, "GET", "/api/library", rig.Cookie2, null).Code != 423, "the gallery is free");
                Runner.Equal(404, Remote(rig, "POST", "/api/v1/beam/cancel?b=" + id, rig.Cookie2, null).Code, "but only the owner (or the laptop) can cancel");
                Runner.Equal(200, Remote(rig, "POST", "/api/v1/beam/resume?b=" + id, rig.Cookie, null).Code, "the owner continues");
                Runner.Equal(200, ServerTests.Call(rig.Server, "POST", "/api/v1/beam/pause", rig.LaptopCookie, true).Code, "the laptop pauses");
                Runner.Equal(200, ServerTests.Call(rig.Server, "POST", "/api/v1/beam/cancel?b=" + id, rig.LaptopCookie, true).Code, "and cancels");
                Runner.Equal("cancelled", rig.E.StatusJson(null, true).Contains("\"state\":\"cancelled\"") ? "cancelled" : "?", "cancelled");
            }
        }

        public static void Test_Http_Download_RangesResumeAndCountedLive()
        {
            using (HttpRig rig = new HttpRig())
            {
                rig.TurnOn();
                string d = Runner.NewFolder("beamsend");
                byte[] movie = Data(Small * 40 + 123, 33);
                string p = Path.Combine(d, "my movie.mp4"); File.WriteAllBytes(p, movie);
                BeamBatch b; Runner.Equal(200, rig.E.Offer(new List<string> { p }, out b).Code, "the laptop offers it");
                Runner.True(Remote(rig, "GET", "/api/v1/beam/status", rig.Cookie, null).Text.Contains("my movie.mp4"), "the phone sees the offer");
                Runner.True(!Remote(rig, "GET", "/api/v1/beam/status", rig.Cookie2, null).Text.Contains("\"state\":\"ready\""), "(not yet taken)");
                Runner.Equal(404, Remote(rig, "GET", "/api/v1/beam/get?b=" + b.Id + "&f=0", rig.Cookie, null).Code, "no download before accepting... or 409");
                Runner.Equal(200, Remote(rig, "POST", "/api/v1/beam/accept?b=" + b.Id, rig.Cookie, null).Code, "accept");
                // the whole file
                BReply whole = Remote(rig, "GET", "/api/v1/beam/get?b=" + b.Id + "&f=0&x=1", rig.Cookie, null);
                Runner.Equal(200, whole.Code, "download");
                Runner.True(whole.Head.Contains("Accept-Ranges: bytes") && whole.Head.Contains("attachment; filename=\"my movie.mp4\"") && whole.Head.Contains("application/octet-stream"), "the browser is told to save it, and that it can resume");
                Runner.True(whole.Body.Length == movie.Length && Same2(whole.Body, movie), "every byte is right");
                BReply st = Remote(rig, "GET", "/api/v1/beam/batch?b=" + b.Id, rig.Cookie, null);
                Runner.True(rig.E.StatusJsonOne(b, true).Contains("\"state\":\"done\""), "counted as done once every byte went out");
                // a second batch for the resume test
                BeamBatch c; rig.E.Offer(new List<string> { p }, out c); Remote(rig, "POST", "/api/v1/beam/accept?b=" + c.Id, rig.Cookie, null);
                // the first half only: the connection is cut by the phone
                int half = movie.Length / 2;
                byte[] got = ReadPartial(rig, "/api/v1/beam/get?b=" + c.Id + "&f=0", rig.Cookie, "", 600 * 1024);
                Runner.True(got.Length > 0 && got.Length < movie.Length, "the cut happened part-way: " + got.Length);
                for (int i = 0; i < 100 && c.State == "running"; i++) Thread.Sleep(30);
                Runner.Equal("interrupted", c.State, "the laptop noticed: interrupted (the gallery is free)");
                BReply rest = Remote(rig, "GET", "/api/v1/beam/get?b=" + c.Id + "&f=0", rig.Cookie, null, extra: "Range: bytes=" + got.Length + "-\r\n");
                Runner.True(rest.Code == 206 && rest.Head.Contains("Content-Range: bytes " + got.Length + "-" + (movie.Length - 1) + "/" + movie.Length), "the browser resumes with a Range: 206: " + rest.Head);
                byte[] joined = new byte[got.Length + rest.Body.Length]; Array.Copy(got, joined, got.Length); Array.Copy(rest.Body, 0, joined, got.Length, rest.Body.Length);
                Runner.True(joined.Length == movie.Length && Same2(joined, movie), "the two pieces make the exact file");
                for (int i = 0; i < 100 && c.State != "done"; i++) Thread.Sleep(30);
                Runner.Equal("done", c.State, "done after the resume");
                b.Finished = DateTime.UtcNow.AddMinutes(-3);                       // the short time for the app's second request is over
                Runner.Equal(410, Remote(rig, "GET", "/api/v1/beam/get?b=" + b.Id + "&f=0", rig.Cookie, null, extra: "Range: bytes=999999999-\r\n").Code, "once finished the offer is gone: 410");
            }
        }

        private static bool Same2(byte[] x, byte[] y) { if (x.Length != y.Length) return false; for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false; return true; }

        private static byte[] ReadPartial(HttpRig rig, string path, string cookie, string extra, int bytes)
        {
            TcpListener l = new TcpListener(IPAddress.Loopback, 0); l.Start();
            int port = ((IPEndPoint)l.LocalEndpoint).Port; string self = "https://127.0.0.1:" + port;
            Thread t = new Thread(() => { try { using (TcpClient c = l.AcceptTcpClient()) using (NetworkStream ns = c.GetStream()) rig.Server.ServeRemote(ns, self, rig.Phone); } catch { } }) { IsBackground = true };
            t.Start();
            try
            {
                TcpClient c2 = new TcpClient("127.0.0.1", port);
                c2.ReceiveTimeout = 30000;
                NetworkStream ns2 = c2.GetStream();
                byte[] q = Encoding.ASCII.GetBytes("GET " + path + " HTTP/1.1\r\nHost: 127.0.0.1:" + port + "\r\nCookie: sfphone=" + cookie + "\r\n" + extra + "Connection: close\r\n\r\n");
                ns2.Write(q, 0, q.Length);
                MemoryStream ms = new MemoryStream(); byte[] buf = new byte[16384];
                while (ms.Length < bytes + 2000) { int n = ns2.Read(buf, 0, buf.Length); if (n <= 0) break; ms.Write(buf, 0, n); }
                byte[] all = ms.ToArray();
                int split = -1; for (int i = 0; i + 3 < all.Length; i++) if (all[i] == 13 && all[i + 1] == 10 && all[i + 2] == 13 && all[i + 3] == 10) { split = i; break; }
                int body = Math.Min(bytes, all.Length - split - 4);
                byte[] result = new byte[body]; Array.Copy(all, split + 4, result, 0, body);
                c2.Client.LingerState = new LingerOption(true, 0);               // a hard cut, like a hotspot dropping
                c2.Close();
                return result;
            }
            finally { try { l.Stop(); } catch { } }
        }

        public static void Test_Http_SpeedCheck_NumbersOnlyNothingStored()
        {
            using (HttpRig rig = new HttpRig())
            {
                Runner.Equal(403, Remote(rig, "GET", "/api/v1/beam/speed/down?n=1", rig.Cookie, null).Code, "off: no speed check");
                rig.TurnOn();
                BReply down = Remote(rig, "GET", "/api/v1/beam/speed/down?n=2", rig.Cookie, null);
                Runner.True(down.Code == 200 && down.Body.Length == 2 * 1024 * 1024, "2 MB of made-up bytes come down");
                BReply up = Remote(rig, "POST", "/api/v1/beam/speed/up", rig.Cookie, new byte[1024 * 1024]);
                Runner.Equal(200, up.Code, "1 MB goes up and is thrown away");
                Runner.Equal(200, Remote(rig, "POST", "/api/v1/beam/speed/result?down=12.4&up=8.1", rig.Cookie, null).Code, "the phone reports what it measured");
                BReply st = ServerTestsLaptop(rig, "/api/v1/beam/status");
                Runner.True(st.Text.Contains("\"speedtest\":{\"device\":\"Pixel One\",\"down\":12.4,\"up\":8.1"), "the laptop shows it: " + st.Text);
                Runner.Equal(400, Remote(rig, "POST", "/api/v1/beam/speed/result?down=-5&up=abc", rig.Cookie, null).Code, "nonsense numbers are refused");
                Runner.True(Directory.GetFiles(rig.Inbox).Length == 0, "nothing was written anywhere");
            }
        }

        private static BReply ServerTestsLaptop(HttpRig rig, string path)
        {
            ServerTests.Reply r = ServerTests.Call(rig.Server, "GET", path, rig.LaptopCookie, false);
            return new BReply { Code = r.Code, Text = r.Body };
        }

        // ---------------- a big file with the real chunk size ----------------
        public static void Test_BigFile_OneGigabyte_RealChunkSize_ResumeInTheMiddle()
        {
            string tmp = Path.GetTempPath();
            long free = new DriveInfo(Path.GetPathRoot(tmp)).AvailableFreeSpace;
            if (free < 6L * 1024 * 1024 * 1024) { Console.WriteLine("        (skipped: less than 6 GB free)"); return; }
            string cfg = Runner.NewFolder("beamcfg"), inbox = Runner.NewFolder("beaminbox");
            using (BeamEngine e = new BeamEngine(cfg) { AwakeEnabled = false })
            {
                Runner.True(e.SetInbox(inbox) == null && e.SetEnabled(true) == null, "on");
                long size = 1024L * 1024 * 1024 + 4321;                          // just over 1 GB: 129 chunks of 8 MB, the last one short
                int chunk = BeamEngine.ChunkSize;
                BeamBatch b;
                Runner.Equal(200, e.Prepare(Dev, "Pixel", size + "\t0\tbig.iso.bin\n", out b).Code, "prepare");
                VeloraPrompt pr = new VeloraPrompt(); e.Asked(b, pr, null); pr.Finish("allowed", ""); e.Start(b.Id, Dev, "");
                byte[] block = Data(chunk, 77);
                SHA256 truth = SHA256.Create(); SHA256 chain = SHA256.Create();
                int chunks = (int)((size + chunk - 1) / chunk), cutAt = chunks / 2;
                List<string> hashes = new List<string>();
                System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < chunks; i++)
                {
                    long off = (long)i * chunk; int len = (int)Math.Min(chunk, size - off);
                    block[0] = (byte)i; block[len - 1] = (byte)(i * 7);          // every chunk differs
                    string h = Sha(block, 0, len); hashes.Add(h);
                    truth.TransformBlock(block, 0, len, null, 0);
                    byte[] dg = FromHex(h); chain.TransformBlock(dg, 0, dg.Length, null, 0);
                    if (i == cutAt)
                    {
                        // the hotspot is cut in the middle of this chunk
                        BeamResult cut = e.WriteChunk(b.Id, Dev, 0, off, len, h, null, new CutStream(CopyOf(block, len), len / 3));
                        Runner.Equal(499, cut.Code, "cut");
                        Runner.Equal("interrupted", b.State, "interrupted");
                        Runner.Equal(200, e.Resume(b.Id, Dev).Code, "and the phone resumes");
                        Runner.Equal(off, e.Status(b.Id, Dev).Json.Contains("\"have\":" + off) ? off : -1L, "the resume point is exactly where the stored bytes end");
                    }
                    bool last = i == chunks - 1; string chainHex = null;
                    if (last) { truth.TransformFinalBlock(new byte[0], 0, 0); chain.TransformFinalBlock(new byte[0], 0, 0); chainHex = Http.Hex(chain.Hash); }
                    BeamResult res = e.WriteChunk(b.Id, Dev, 0, off, len, h, chainHex, new MemoryStream(block, 0, len));
                    Runner.Equal(200, res.Code, "chunk " + i + ": " + res.Error);
                }
                long sent = w.ElapsedMilliseconds;
                for (int i = 0; i < 4000 && b.Files[0].State != "done"; i++) Thread.Sleep(25);
                Runner.Equal("done", b.Files[0].State, "checked and placed: " + b.Files[0].Error);
                string target = Path.Combine(inbox, "big.iso.bin");
                Runner.Equal(size, new FileInfo(target).Length, "the size is exact");
                Runner.Equal(Http.Hex(truth.Hash), b.Files[0].Sha, "the whole-file SHA-256 matches what was sent");
                using (SHA256 h2 = SHA256.Create()) using (FileStream fs = File.OpenRead(target)) Runner.Equal(Http.Hex(truth.Hash), Http.Hex(h2.ComputeHash(fs)), "and the file on the disk really has it");
                Console.WriteLine("        1 GB through the engine in " + (sent / 1000.0).ToString("0.0") + " s (" + (size / 1048576.0 / Math.Max(0.001, sent / 1000.0)).ToString("0") + " MB/s incl. disk), then checked");
            }
        }

        private static byte[] FromHex(string h) { byte[] r = new byte[h.Length / 2]; for (int i = 0; i < r.Length; i++) r[i] = Convert.ToByte(h.Substring(i * 2, 2), 16); return r; }

        private static byte[] CopyOf(byte[] src, int len) { byte[] d = new byte[len]; Array.Copy(src, d, len); return d; }
    }

    internal static class BeamTestExt
    {
        public static byte[] Skip2(this byte[] d, int off, int len) { byte[] r = new byte[len]; Array.Copy(d, off, r, 0, len); return r; }
        public static bool TrueNone(this List<string> calls, string prefix) { foreach (string c in calls) if (c.StartsWith(prefix)) return false; return true; }
    }
}
