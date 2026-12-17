// Velora 6.8 - tests/core/BeamQueueTests.cs: BEAM ONE TRANSFER AT A TIME (the queue), crash recovery of the queue, and the per-adapter Wi-Fi label.
// The rules (owner, 15 Dec 2026): only ONE batch moves at a time across ALL phones and BOTH directions; order = the order the owner said Yes;
// when the moving batch ends the next starts by itself; a batch that loses its connection stops and its phone goes to the BACK of the line;
// nothing can leave the lane stuck. All in throwaway folders under %TEMP%\velora-tests.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using SecureFolder;

namespace VeloraTests
{
    public static class BeamQueueTests
    {
        private const string DevA = "dev-aaaa", DevB = "dev-bbbb", DevC = "dev-cccc";
        private const int Small = 64 * 1024;

        private sealed class Rig : IDisposable
        {
            public BeamEngine E; public string Cfg, Inbox;
            public Rig() : this(TimeSpan.FromMinutes(2), TimeSpan.FromSeconds(60)) { }
            public Rig(TimeSpan stall, TimeSpan grant)
            {
                Cfg = Runner.NewFolder("beamcfg"); Inbox = Runner.NewFolder("beaminbox");
                E = new BeamEngine(Cfg, Small, stall, grant) { AwakeEnabled = false };
                Runner.True(E.SetInbox(Inbox) == null && E.SetEnabled(true) == null, "Beam is on");
            }
            public void Dispose() { E.Dispose(); }
        }

        private static byte[] Data(int n, int seed) { byte[] b = new byte[n]; new Random(seed).NextBytes(b); return b; }
        private static string Sha(byte[] d, long off, int len) { using (System.Security.Cryptography.SHA256 h = System.Security.Cryptography.SHA256.Create()) return Http.Hex(h.ComputeHash(d, (int)off, len)); }
        private static string Chain(byte[] d)
        {
            using (System.Security.Cryptography.SHA256 h = System.Security.Cryptography.SHA256.Create())
            {
                for (int off = 0; off < d.Length; off += Small)
                {
                    int len = Math.Min(Small, d.Length - off);
                    using (System.Security.Cryptography.SHA256 one = System.Security.Cryptography.SHA256.Create()) { byte[] dg = one.ComputeHash(d, off, len); h.TransformBlock(dg, 0, dg.Length, null, 0); }
                }
                h.TransformFinalBlock(new byte[0], 0, 0);
                return Http.Hex(h.Hash);
            }
        }
        private static string Listing(string name, byte[] d) { return d.Length + "\t0\t" + Uri.EscapeDataString(name) + "\n"; }

        /// <summary>The phone lists a file; the laptop's question exists but is not answered yet.</summary>
        private static BeamBatch Prep(Rig r, string dev, string devName, string file, byte[] data, out VeloraPrompt pr)
        {
            BeamBatch b;
            BeamResult res = r.E.Prepare(dev, devName, Listing(file, data), out b);
            Runner.Equal(200, res.Code, "prepare " + file + ": " + res.Error);
            pr = new VeloraPrompt(); r.E.Asked(b, pr, null);
            return b;
        }

        /// <summary>Prepared and answered Yes (not started).</summary>
        private static BeamBatch Yes(Rig r, string dev, string devName, string file, byte[] data)
        {
            VeloraPrompt pr; BeamBatch b = Prep(r, dev, devName, file, data, out pr);
            pr.Finish("allowed", "");
            Runner.Equal("ready", b.State, "the owner said yes: ready");
            return b;
        }

        private static BeamResult Chunk(Rig r, BeamBatch b, string dev, byte[] data, long off)
        {
            int len = (int)Math.Min(Small, data.Length - off); bool last = off + Small >= data.Length;
            return r.E.WriteChunk(b.Id, dev, 0, off, len, Sha(data, off, len), last ? Chain(data) : null, new MemoryStream(data, (int)off, len));
        }

        private static void SendAll(Rig r, BeamBatch b, string dev, byte[] data, long from)
        {
            for (long off = from; off < data.Length; off += Small)
            {
                BeamResult res = Chunk(r, b, dev, data, off);
                Runner.Equal(200, res.Code, "chunk at " + off + ": " + res.Error);
            }
        }

        private static void WaitBatch(BeamBatch b, string state)
        {
            for (int i = 0; i < 600; i++) { if (b.State == state) return; Thread.Sleep(20); }
            throw new Exception("batch stayed " + b.State + " (wanted " + state + ")");
        }

        private static bool Same(string path, byte[] data) { if (!File.Exists(path)) return false; byte[] got = File.ReadAllBytes(path); if (got.Length != data.Length) return false; for (int i = 0; i < got.Length; i++) if (got[i] != data[i]) return false; return true; }
        private static string Field(string json, string name) { return ServerTests.Field(json, name); }

        // ================= the order =================
        public static void Test_Queue_YesOrderDecides_SecondWaits_NextStartsByItself()
        {
            using (Rig r = new Rig())
            {
                byte[] a = Data(Small * 2 + 5, 1), b2 = Data(Small * 2 + 9, 2);
                VeloraPrompt prA, prB;
                BeamBatch A = Prep(r, DevA, "Pixel A", "a.bin", a, out prA), B = Prep(r, DevB, "Pixel B", "b.bin", b2, out prB);
                prB.Finish("allowed", ""); prA.Finish("allowed", "");               // the owner said Yes to B FIRST, then to A
                Runner.True(B.Ticket > 0 && B.Ticket < A.Ticket, "B's Yes came first, so B is first in line (tickets " + B.Ticket + " < " + A.Ticket + ")");
                // A's phone is quicker: it starts first - but B has the owner's first Yes and a moment to start: A waits
                BeamResult sa = r.E.Start(A.Id, DevA, "");
                Runner.Equal(200, sa.Code, "A's start is not an error: " + sa.Error);
                Runner.Equal("queued", A.State, "A waits (B said yes first)");
                Runner.True(!r.E.Running, "nothing moves yet");
                Runner.Equal(200, r.E.Start(B.Id, DevB, "").Code, "B starts");
                Runner.Equal("running", B.State, "B moves");
                Runner.Equal("queued", A.State, "A waits for B");
                string sj = r.E.StatusJsonOne(A, true);
                Runner.True(sj.Contains("\"pos\":1") && sj.Contains("Pixel B (1 file)"), "A is told its place and who it waits for: " + sj);
                BeamResult refused = Chunk(r, A, DevA, a, 0);
                Runner.True(refused.Code == 409 && refused.Json.Contains("\"queued\":true"), "A's chunk is refused (not its turn): " + refused.Code + " " + refused.Json);
                Runner.Equal(0L, A.Files[0].Have, "nothing of A was stored");
                SendAll(r, B, DevB, b2, 0);
                WaitBatch(B, "done");
                WaitBatch(A, "running");                                              // the next starts BY ITSELF
                Runner.Equal(1, r.E.RunningCount(), "exactly one moves");
                SendAll(r, A, DevA, a, 0);
                WaitBatch(A, "done");
                Runner.True(Same(Path.Combine(r.Inbox, "a.bin"), a) && Same(Path.Combine(r.Inbox, "b.bin"), b2), "both files are exact");
                Runner.Equal(0, r.E.RunningCount(), "the lane is free again");
            }
        }

        public static void Test_Queue_OlderYes_HasAMomentToStart_ThenALaterYesMayGo()
        {
            using (Rig r = new Rig())
            {
                r.E.YesHold = TimeSpan.FromMilliseconds(350);
                byte[] a = Data(Small, 3), b2 = Data(Small, 4);
                BeamBatch B = Yes(r, DevB, "Pixel B", "b.bin", b2), A = Yes(r, DevA, "Pixel A", "a.bin", a);
                r.E.Start(A.Id, DevA, "");
                Runner.Equal("queued", A.State, "A holds back for B's earlier Yes");
                Thread.Sleep(500);                                                    // B's phone never started (a dialog on it, a locked screen ...)
                r.E.Watchdog();
                Runner.Equal("running", A.State, "after the moment is over A is not kept waiting for a phone that is not there");
                r.E.Start(B.Id, DevB, "");
                Runner.Equal("queued", B.State, "B comes back behind A");
            }
        }

        public static void Test_Queue_ManyYes_RunInTheOrderOfTheYes_NotOfTheRequests()
        {
            using (Rig r = new Rig())
            {
                r.E.YesHold = TimeSpan.Zero;
                byte[] d = Data(Small, 5);
                VeloraPrompt p1, p2, p3, p4;
                BeamBatch w = Prep(r, DevA, "A", "w.bin", d, out p1), x = Prep(r, DevB, "B", "x.bin", d, out p2), y = Prep(r, DevC, "C", "y.bin", d, out p3), z = Prep(r, DevA, "A", "z.bin", d, out p4);
                // requests arrived w, x, y, z - the owner answers y, z, w, x
                p3.Finish("allowed", ""); p4.Finish("allowed", ""); p1.Finish("allowed", ""); p2.Finish("allowed", "");
                // the lane is free: whoever starts first moves (w); the others take their place by the order of the Yes
                r.E.Start(w.Id, DevA, ""); r.E.Start(x.Id, DevB, ""); r.E.Start(z.Id, DevA, ""); r.E.Start(y.Id, DevC, "");
                Runner.Equal("running", w.State, "w started on a free lane");
                Runner.True(r.E.StatusJsonOne(y, false).Contains("\"pos\":1") && r.E.StatusJsonOne(z, false).Contains("\"pos\":2") && r.E.StatusJsonOne(x, false).Contains("\"pos\":3"), "the line is y, z, x (the order of the Yes, not of the starts)");
                r.E.Cancel(w.Id, null); Runner.Equal("running", y.State, "w gone: y (answered first) moves");
                r.E.Cancel(y.Id, null); Runner.Equal("running", z.State, "then z");
                r.E.Cancel(z.Id, null); Runner.Equal("running", x.State, "then x");
                Runner.Equal(1, r.E.RunningCount(), "one at a time");
            }
        }

        // ================= a lost connection, a stall, a phone that never starts =================
        public static void Test_Queue_RunningLosesItsConnection_NextStarts_AndTheReturnerGoesToTheBack()
        {
            using (Rig r = new Rig())
            {
                r.E.YesHold = TimeSpan.Zero;
                byte[] a = Data(Small * 3, 6), b2 = Data(Small * 2, 7), c = Data(Small * 2, 8);
                BeamBatch A = Yes(r, DevA, "Pixel A", "a.bin", a), B = Yes(r, DevB, "Pixel B", "b.bin", b2), C = Yes(r, DevC, "Pixel C", "c.bin", c);
                r.E.Start(A.Id, DevA, ""); r.E.Start(B.Id, DevB, ""); r.E.Start(C.Id, DevC, "");
                Runner.True(A.State == "running" && B.State == "queued" && C.State == "queued", "A moves, B and C wait");
                Runner.Equal(200, Chunk(r, A, DevA, a, 0).Code, "A sends a part");
                // A's connection breaks in the middle of the next part
                BeamResult cut = r.E.WriteChunk(A.Id, DevA, 0, Small, Small, Sha(a, Small, Small), null, new CutStream(a, Small, Small / 2));
                Runner.Equal(499, cut.Code, "the broken connection is noticed");
                Runner.Equal("interrupted", A.State, "A is stopped");
                Runner.Equal("running", B.State, "B starts at once (it was first in line)");
                Runner.Equal("queued", C.State, "C still waits");
                // A's phone is back: it goes to the BACK of the line (behind C, who was already waiting)
                Runner.Equal(200, r.E.Resume(A.Id, DevA).Code, "A continues");
                Runner.Equal("queued", A.State, "A waits behind");
                string aj = r.E.StatusJsonOne(A, false);
                Runner.True(aj.Contains("\"pos\":2") && r.E.StatusJsonOne(C, false).Contains("\"pos\":1"), "line: B moving, C, then A: " + aj);
                SendAll(r, B, DevB, b2, 0); WaitBatch(B, "done");
                Runner.Equal("running", C.State, "C is next, not A"); Runner.Equal("queued", A.State, "A still waits");
                SendAll(r, C, DevC, c, 0); WaitBatch(C, "done");
                WaitBatch(A, "running");
                Runner.Equal(Small, (int)A.Files[0].Have, "A continues from the byte it had");
                SendAll(r, A, DevA, a, Small); WaitBatch(A, "done");
                Runner.True(Same(Path.Combine(r.Inbox, "a.bin"), a), "A is exact after all that");
            }
        }

        private sealed class CutStream : Stream
        {
            private readonly byte[] data; private readonly int start, cutAt; private int pos;
            public CutStream(byte[] d, int start, int cutAt) { data = d; this.start = start; this.cutAt = cutAt; }
            public override int Read(byte[] buffer, int offset, int count)
            {
                if (pos >= cutAt) throw new IOException("the hotspot was cut");
                int n = Math.Min(count, cutAt - pos); Array.Copy(data, start + pos, buffer, offset, n); pos += n; return n;
            }
            public override bool CanRead { get { return true; } } public override bool CanSeek { get { return false; } } public override bool CanWrite { get { return false; } }
            public override long Length { get { return data.Length; } } public override long Position { get { return pos; } set { throw new NotSupportedException(); } }
            public override void Flush() { } public override long Seek(long o, SeekOrigin s) { throw new NotSupportedException(); }
            public override void SetLength(long v) { throw new NotSupportedException(); } public override void Write(byte[] b, int o, int c) { throw new NotSupportedException(); }
        }

        public static void Test_Queue_StallWatchdog_StopsASilentTransfer_AndFreesTheLane()
        {
            using (Rig r = new Rig(TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(30)))
            {
                r.E.YesHold = TimeSpan.Zero;
                byte[] a = Data(Small * 3, 9), b2 = Data(Small, 10);
                BeamBatch A = Yes(r, DevA, "Pixel A", "a.bin", a), B = Yes(r, DevB, "Pixel B", "b.bin", b2);
                r.E.Start(A.Id, DevA, ""); r.E.Start(B.Id, DevB, "");
                Runner.Equal(200, Chunk(r, A, DevA, a, 0).Code, "A moved a part");
                r.E.Watchdog();
                Runner.Equal("running", A.State, "bytes moved a moment ago: not a stall");
                Thread.Sleep(150); r.E.Status(B.Id, DevB);                           // B's phone keeps asking: it is still here
                Thread.Sleep(450); r.E.Status(B.Id, DevB);
                r.E.Watchdog();
                Runner.Equal("interrupted", A.State, "no byte for a while: A is stopped");
                Runner.True(A.Message.Contains("No data"), "and the reason is plain: " + A.Message);
                Runner.Equal("running", B.State, "the lane was freed: B starts");
                Runner.Equal(1, r.E.RunningCount(), "one at a time");
                // A is not lost: its phone continues later (back of the line)
                Runner.Equal(200, r.E.Resume(A.Id, DevA).Code, "A's phone is back");
                Runner.Equal("queued", A.State, "behind B");
                SendAll(r, B, DevB, b2, 0); WaitBatch(B, "done"); WaitBatch(A, "running");
                SendAll(r, A, DevA, a, Small); WaitBatch(A, "done");
                Runner.True(Same(Path.Combine(r.Inbox, "a.bin"), a), "A is exact");
            }
        }

        public static void Test_Queue_ATurnNotStartedInTime_IsLost_AndPassedOn()
        {
            using (Rig r = new Rig(TimeSpan.FromMinutes(5), TimeSpan.FromMilliseconds(400)))
            {
                r.E.YesHold = TimeSpan.Zero;
                byte[] a = Data(Small, 11), b2 = Data(Small, 12);
                BeamBatch A = Yes(r, DevA, "Pixel A", "a.bin", a), B = Yes(r, DevB, "Pixel B", "b.bin", b2);
                r.E.Start(A.Id, DevA, ""); r.E.Start(B.Id, DevB, "");
                Runner.Equal("running", A.State, "A has the lane");
                Thread.Sleep(250); r.E.Status(B.Id, DevB);                           // B's phone is waiting politely
                Thread.Sleep(250); r.E.Status(B.Id, DevB);
                r.E.Watchdog();                                                       // A's phone never sent a byte
                Runner.Equal("interrupted", A.State, "A lost its turn");
                Runner.True(A.Message.Contains("did not start"), "with a plain reason: " + A.Message);
                Runner.Equal("running", B.State, "B has the lane");
                Runner.Equal(200, r.E.Resume(A.Id, DevA).Code, "A's phone comes back");
                Runner.Equal("queued", A.State, "behind B");
            }
        }

        public static void Test_Queue_AWaitingPhoneThatVanished_IsPassedBy_AndKeepsItsPlaceWhenBack()
        {
            using (Rig r = new Rig(TimeSpan.FromMinutes(5), TimeSpan.FromMilliseconds(500)))
            {
                r.E.YesHold = TimeSpan.Zero;
                byte[] a = Data(Small, 13), b2 = Data(Small, 14), c = Data(Small, 15);
                BeamBatch A = Yes(r, DevA, "A", "a.bin", a), B = Yes(r, DevB, "B", "b.bin", b2), C = Yes(r, DevC, "C", "c.bin", c);
                r.E.Start(A.Id, DevA, ""); r.E.Start(B.Id, DevB, ""); r.E.Start(C.Id, DevC, "");
                Thread.Sleep(700);                                                    // B's phone goes silent; A and C keep asking
                r.E.Status(A.Id, DevA); r.E.Status(C.Id, DevC);
                SendAll(r, A, DevA, a, 0); WaitBatch(A, "done");
                Runner.Equal("running", C.State, "C goes first: B's phone is not there");
                Runner.Equal("queued", B.State, "B keeps its place");
                r.E.Status(B.Id, DevB);                                               // B's phone is back
                SendAll(r, C, DevC, c, 0); WaitBatch(C, "done");
                WaitBatch(B, "running");
            }
        }

        // ================= both directions share the lane =================
        private static string OfferFile(string name, int size, int seed)
        {
            string d = Runner.NewFolder("beamsend"); string p = Path.Combine(d, name); File.WriteAllBytes(p, Data(size, seed)); return p;
        }

        public static void Test_Queue_UpAndDown_ShareOneLane_BothWays()
        {
            using (Rig r = new Rig())
            {
                r.E.YesHold = TimeSpan.Zero;
                // the laptop sends first; the phone's upload waits
                string p = OfferFile("movie.mp4", 5000, 20);
                BeamBatch down; Runner.Equal(200, r.E.Offer(new List<string> { p }, out down).Code, "the laptop offers");
                byte[] a = Data(Small, 21);
                BeamBatch up = Yes(r, DevB, "Pixel B", "up.bin", a);
                Runner.Equal(200, r.E.Accept(down.Id, DevA, "Pixel A").Code, "phone A takes the offer");
                Runner.Equal("running", down.State, "the download has the lane");
                r.E.Start(up.Id, DevB, "");
                Runner.Equal("queued", up.State, "the upload waits for the download");
                BeamFile f; BeamBatch bb;
                Runner.True(r.E.CheckServe(down.Id, DevA, 0, out bb, out f) == null, "the download is served");
                Runner.Equal(409, Chunk(r, up, DevB, a, 0).Code, "the upload may not send");
                r.E.ServeEnd(down, f, 0, f.Size, 0, true);
                Runner.Equal("done", down.State, "the download is done");
                Runner.Equal("running", up.State, "the upload starts by itself");
                SendAll(r, up, DevB, a, 0); WaitBatch(up, "done");

                // the other way round: the upload moves, the phone's accept waits
                byte[] c = Data(Small * 2, 22);
                BeamBatch up2 = Yes(r, DevB, "Pixel B", "up2.bin", c);
                r.E.Start(up2.Id, DevB, ""); Runner.Equal("running", up2.State, "the upload has the lane");
                BeamBatch down2; r.E.Offer(new List<string> { p }, out down2);
                Runner.Equal(200, r.E.Accept(down2.Id, DevA, "Pixel A").Code, "the phone accepts");
                Runner.Equal("queued", down2.State, "the download waits");
                BeamResult wait = r.E.CheckServe(down2.Id, DevA, 0, out bb, out f);
                Runner.True(wait != null && wait.Code == 409 && wait.Json.Contains("\"queued\":true"), "the phone's request is told to wait: " + (wait != null ? wait.Json : "null"));
                Runner.True(r.E.StatusJsonOne(down2, false).Contains("\"after\":\"Pixel B (1 file)\""), "and who it waits for");
                SendAll(r, up2, DevB, c, 0); WaitBatch(up2, "done");
                Runner.Equal("running", down2.State, "now the download");
                Runner.True(r.E.CheckServe(down2.Id, DevA, 0, out bb, out f) == null, "the phone's next request is served");
                // a download that loses the phone while another waits: the other goes, the phone goes behind
                byte[] d = Data(Small, 23);
                BeamBatch up3 = Yes(r, DevB, "Pixel B", "up3.bin", d); r.E.Start(up3.Id, DevB, "");
                Runner.Equal("queued", up3.State, "an upload waits behind the download");
                r.E.ServeEnd(down2, f, 0, 1000, 0, false);
                Runner.Equal("interrupted", down2.State, "the download lost its phone");
                Runner.Equal("running", up3.State, "the upload goes");
                Runner.Equal(200, r.E.Resume(down2.Id, DevA).Code, "the phone is back");
                Runner.Equal("queued", down2.State, "and waits behind");
                Runner.Equal(1, r.E.RunningCount(), "one at a time");
            }
        }

        public static void Test_Queue_AnOfferedDownload_NeverStartsUntilTheLaneIsFree_EvenIfAskedDirectly()
        {
            using (Rig r = new Rig())
            {
                string p = OfferFile("x.bin", 3000, 24);
                BeamBatch down; r.E.Offer(new List<string> { p }, out down);
                BeamFile f; BeamBatch bb;
                Runner.Equal(404, r.E.CheckServe(down.Id, DevA, 0, out bb, out f).Code, "no download before accepting");
                r.E.Accept(down.Id, DevA, "A");
                BeamBatch down2; r.E.Offer(new List<string> { p }, out down2); r.E.Accept(down2.Id, DevB, "B");
                Runner.Equal("running", down.State, "the first accept has the lane");
                Runner.Equal("queued", down2.State, "the second waits");
                Runner.Equal(409, r.E.CheckServe(down2.Id, DevB, 0, out bb, out f).Code, "even a direct request is refused");
                Runner.True(r.E.CheckServe(down.Id, DevA, 0, out bb, out f) == null, "the first is served");
            }
        }

        // ================= Pause, Resume, Cancel, Run next =================
        public static void Test_Queue_PauseThenContinue_GoesToTheBack_AndRunNextMovesAWaitingBatchUp()
        {
            using (Rig r = new Rig())
            {
                r.E.YesHold = TimeSpan.Zero;
                byte[] d = Data(Small * 2, 30);
                BeamBatch A = Yes(r, DevA, "A", "a.bin", d), B = Yes(r, DevB, "B", "b.bin", d), C = Yes(r, DevC, "C", "c.bin", d);
                r.E.Start(A.Id, DevA, ""); r.E.Start(B.Id, DevB, ""); r.E.Start(C.Id, DevC, "");
                Runner.Equal(200, r.E.RunNext(C.Id).Code, "the owner presses Run next on C");
                Runner.True(r.E.StatusJsonOne(C, false).Contains("\"pos\":1") && r.E.StatusJsonOne(B, false).Contains("\"pos\":2"), "C is now first in line");
                Runner.Equal(409, r.E.RunNext(A.Id).Code, "the moving batch is not 'waiting'");
                Runner.Equal(404, r.E.RunNext("nope").Code, "no such batch");
                r.E.Pause(A.Id, "Paused on the laptop.");
                Runner.Equal("paused", A.State, "paused");
                Runner.Equal("running", C.State, "pausing frees the lane at once: C (run next) goes");
                Runner.Equal(200, r.E.Resume(A.Id, DevA).Code, "continue A");
                Runner.Equal("queued", A.State, "A is behind everyone now");
                Runner.True(r.E.StatusJsonOne(B, false).Contains("\"pos\":1") && r.E.StatusJsonOne(A, false).Contains("\"pos\":2"), "line: C moving, B, A");
                // a waiting batch may be paused or cancelled: it leaves the line and nobody else is disturbed
                r.E.Pause(B.Id, "Paused."); Runner.Equal("paused", B.State, "a waiting batch can be paused");
                Runner.True(r.E.StatusJsonOne(A, false).Contains("\"pos\":1"), "A moves up");
                Runner.Equal(200, r.E.Cancel(A.Id, DevA).Code, "a waiting batch can be cancelled"); Runner.Equal("cancelled", A.State, "cancelled");
                Runner.Equal("running", C.State, "C was never disturbed");
                Runner.Equal(1, r.E.RunningCount(), "one at a time");
            }
        }

        // ================= nothing can ever be two at once =================
        public static void Test_Queue_ManyThreads_NeverTwoRunning_AndEveryBatchArrives()
        {
            using (Rig r = new Rig())
            {
                r.E.YesHold = TimeSpan.Zero;
                string[] devs = { DevA, DevB, DevC };
                int n = 6;
                BeamBatch[] bs = new BeamBatch[n]; byte[][] datas = new byte[n][];
                for (int i = 0; i < n; i++) { datas[i] = Data(Small * 2 + 17 * i, 40 + i); bs[i] = Yes(r, devs[i % 3], "Phone " + (i % 3), "f" + i + ".bin", datas[i]); }
                int maxRunning = 0; bool stop = false; int errors = 0; string firstError = "";
                Thread monitor = new Thread(() => { while (!stop) { int c = r.E.RunningCount(); if (c > maxRunning) maxRunning = c; } }) { IsBackground = true };
                monitor.Start();
                Thread chaos = new Thread(() =>
                {
                    Random rnd = new Random(5);
                    for (int k = 0; k < 40 && !stop; k++)
                    {
                        Thread.Sleep(rnd.Next(2, 8));
                        string id = null; for (int i = 0; i < n; i++) if (bs[i].State == "running") { id = bs[i].Id; break; }
                        if (id != null) { r.E.Pause(id, "chaos"); Thread.Sleep(2); r.E.Resume(id, null); }
                    }
                }) { IsBackground = true };
                List<Thread> ts = new List<Thread>();
                for (int i = 0; i < n; i++)
                {
                    int me = i;
                    Thread t = new Thread(() =>
                    {
                        try
                        {
                            string dev = devs[me % 3]; BeamBatch b = bs[me]; byte[] d = datas[me];
                            r.E.Start(b.Id, dev, "");
                            DateTime end = DateTime.UtcNow.AddSeconds(40);
                            while (b.State != "done" && DateTime.UtcNow < end)
                            {
                                string st = b.State;
                                if (st == "running")
                                {
                                    long have = b.Files[0].Have;
                                    if (have < d.Length && b.Files[0].State != "verifying") Chunk(r, b, dev, d, have);
                                    else Thread.Sleep(2);
                                }
                                else if (st == "paused" || st == "interrupted") { r.E.Resume(b.Id, dev); Thread.Sleep(2); }
                                else Thread.Sleep(2);
                            }
                            if (b.State != "done") throw new Exception("batch " + me + " stayed " + b.State);
                        }
                        catch (Exception ex) { Interlocked.Increment(ref errors); firstError = ex.Message; }
                    }) { IsBackground = true };
                    ts.Add(t);
                }
                chaos.Start(); foreach (Thread t in ts) t.Start();
                foreach (Thread t in ts) t.Join();
                stop = true; chaos.Join(); monitor.Join();
                Runner.Equal(0, errors, "every thread finished: " + firstError);
                Runner.True(maxRunning <= 1, "never two running at the same time (saw " + maxRunning + ")");
                for (int i = 0; i < n; i++) Runner.True(Same(Path.Combine(r.Inbox, "f" + i + ".bin"), datas[i]), "file " + i + " is exact");
                Runner.Equal(0, r.E.RunningCount(), "the lane is free at the end");
            }
        }

        // ================= crash and restart =================
        public static void Test_Queue_Restart_EverythingIsInterrupted_LaneIsFree_AndPhonesReQueueAsTheyReturn()
        {
            string cfg = Runner.NewFolder("beamcfg"), inbox = Runner.NewFolder("beaminbox");
            byte[] a = Data(Small * 3, 50), b2 = Data(Small * 2, 51);
            string ida, idb;
            using (BeamEngine e1 = new BeamEngine(cfg, Small) { AwakeEnabled = false })
            {
                e1.YesHold = TimeSpan.Zero;
                Runner.True(e1.SetInbox(inbox) == null && e1.SetEnabled(true) == null, "set up");
                BeamBatch A, B; e1.Prepare(DevA, "A", Listing("a.bin", a), out A); e1.Prepare(DevB, "B", Listing("b.bin", b2), out B);
                VeloraPrompt p1 = new VeloraPrompt(), p2 = new VeloraPrompt(); e1.Asked(A, p1, null); e1.Asked(B, p2, null); p1.Finish("allowed", ""); p2.Finish("allowed", "");
                e1.Start(A.Id, DevA, ""); e1.Start(B.Id, DevB, "");
                Runner.True(A.State == "running" && B.State == "queued", "A moves, B waits");
                Runner.Equal(200, e1.WriteChunk(A.Id, DevA, 0, 0, Small, Sha(a, 0, Small), null, new MemoryStream(a, 0, Small)).Code, "a part of A is stored");
                ida = A.Id; idb = B.Id;
                // the power goes: nothing is saved but the state files
            }
            using (BeamEngine e2 = new BeamEngine(cfg, Small) { AwakeEnabled = false })
            {
                e2.YesHold = TimeSpan.Zero;
                string j = e2.StatusJson(null, true);
                Runner.True(!j.Contains("\"state\":\"running\"") && !j.Contains("\"state\":\"queued\""), "after the restart nobody is running or queued: " + j);
                Runner.Equal(0, e2.RunningCount(), "the lane is free (it is never stored)");
                Runner.Equal(2, CountOf(j, "\"state\":\"interrupted\""), "both are interrupted");
                // B's phone is back first: B goes; then A's phone: A waits behind B
                Runner.Equal(200, e2.Resume(idb, DevB).Code, "B's phone returns first");
                Runner.Equal(200, e2.Resume(ida, DevA).Code, "A's phone returns second");
                BeamBatch B2 = Find(e2, idb), A2 = Find(e2, ida);
                Runner.Equal("running", B2.State, "B (back first) moves"); Runner.Equal("queued", A2.State, "A waits behind");
                Runner.Equal(Small, (int)A2.Files[0].Have, "A kept the part it had");
                for (int off = 0; off < b2.Length; off += Small) { int len = Math.Min(Small, b2.Length - off); bool last = off + Small >= b2.Length; Runner.Equal(200, e2.WriteChunk(idb, DevB, 0, off, len, Sha(b2, off, len), last ? Chain(b2) : null, new MemoryStream(b2, off, len)).Code, "B chunk"); }
                for (int i = 0; i < 400 && A2.State != "running"; i++) Thread.Sleep(20);
                Runner.Equal("running", A2.State, "when B ends A starts by itself");
                for (int off = Small; off < a.Length; off += Small) { int len = Math.Min(Small, a.Length - off); bool last = off + Small >= a.Length; Runner.Equal(200, e2.WriteChunk(ida, DevA, 0, off, len, Sha(a, off, len), last ? Chain(a) : null, new MemoryStream(a, off, len)).Code, "A chunk"); }
                for (int i = 0; i < 400 && A2.State != "done"; i++) Thread.Sleep(20);
                Runner.True(Same(Path.Combine(inbox, "a.bin"), a) && Same(Path.Combine(inbox, "b.bin"), b2), "both files are exact after the restart");
            }
        }

        private static BeamBatch Find(BeamEngine e, string id)
        {
            // the engine keeps batches by id; the public way in is the status
            System.Reflection.FieldInfo fi = typeof(BeamEngine).GetField("batches", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Dictionary<string, BeamBatch> d = (Dictionary<string, BeamBatch>)fi.GetValue(e);
            lock (typeof(BeamQueueTests)) return d[id];
        }

        private static int CountOf(string text, string what) { int n = 0, i = 0; while ((i = text.IndexOf(what, i, StringComparison.Ordinal)) >= 0) { n++; i += what.Length; } return n; }

        public static void Test_Queue_StateFiles_AreWrittenWholeOrNotAtAll_AndADamagedOneNeverStopsTheStart()
        {
            string cfg = Runner.NewFolder("beamcfg"), inbox = Runner.NewFolder("beaminbox");
            byte[] a = Data(Small * 2, 52);
            string id;
            using (BeamEngine e1 = new BeamEngine(cfg, Small) { AwakeEnabled = false })
            {
                e1.SetInbox(inbox); e1.SetEnabled(true);
                BeamBatch A; e1.Prepare(DevA, "A", Listing("a.bin", a), out A);
                VeloraPrompt p = new VeloraPrompt(); e1.Asked(A, p, null); p.Finish("allowed", ""); e1.Start(A.Id, DevA, "");
                id = A.Id;
                string sf = Path.Combine(inbox, BeamNames.PartFolder, id + ".state");
                string text = File.ReadAllText(sf);
                Runner.True(text.TrimEnd().EndsWith("END"), "the state file ends with its end mark");
                Runner.True(!File.Exists(sf + ".tmp"), "no half-written copy is left behind");
                Runner.True(File.ReadAllText(Path.Combine(cfg, "beam.txt")).Contains("queue=1") && !File.Exists(Path.Combine(cfg, "beam.txt.tmp")), "the settings file is replaced whole too");
            }
            // a state file that was cut short (a disk that does not replace in one step) and a leftover temp file
            string pd = Path.Combine(inbox, BeamNames.PartFolder), good = Path.Combine(pd, id + ".state");
            string whole = File.ReadAllText(good);
            File.WriteAllText(good, whole.Substring(0, whole.Length - 8));              // the END mark and a bit more are missing
            File.WriteAllText(Path.Combine(pd, "feedfacefeedface.state.tmp"), "BEAM1\nv=2\nid=feedfacefeedface\n");
            File.WriteAllText(Path.Combine(pd, "0123456789abcdef.state"), "this is not a state file at all");
            using (BeamEngine e2 = new BeamEngine(cfg, Small) { AwakeEnabled = false })
            {
                Runner.True(e2.Enabled, "Velora starts normally with damaged state files around");
                Runner.True(!e2.StatusJson(null, true).Contains(id), "the cut-short one is not trusted");
                Runner.True(File.Exists(good + ".bad") && !File.Exists(Path.Combine(pd, "feedfacefeedface.state.tmp")), "it is set aside (not deleted) and the temp leftover is cleaned");
                BeamBatch B; Runner.Equal(200, e2.Prepare(DevB, "B", Listing("b.bin", a), out B).Code, "and new transfers work");
            }
        }

        // ================= the switch =================
        public static void Test_Queue_SwitchOff_IsTheOldWay_SeveralMayMoveTogether_AndTheChoiceIsKept()
        {
            string cfg = Runner.NewFolder("beamcfg"), inbox = Runner.NewFolder("beaminbox");
            using (BeamEngine e = new BeamEngine(cfg, Small) { AwakeEnabled = false })
            {
                Runner.True(e.OneAtATime, "on by default");
                e.SetInbox(inbox); e.SetEnabled(true);
                e.SetOneAtATime(false);
                byte[] a = Data(Small * 2, 60), b2 = Data(Small * 2, 61);
                BeamBatch A, B; e.Prepare(DevA, "A", Listing("a.bin", a), out A); e.Prepare(DevB, "B", Listing("b.bin", b2), out B);
                VeloraPrompt p1 = new VeloraPrompt(), p2 = new VeloraPrompt(); e.Asked(A, p1, null); e.Asked(B, p2, null); p1.Finish("allowed", ""); p2.Finish("allowed", "");
                e.Start(A.Id, DevA, ""); e.Start(B.Id, DevB, "");
                Runner.True(A.State == "running" && B.State == "running", "off: both move together, as before 6.8");
                Runner.Equal(200, e.WriteChunk(A.Id, DevA, 0, 0, Small, Sha(a, 0, Small), null, new MemoryStream(a, 0, Small)).Code, "A's part is taken");
                Runner.Equal(200, e.WriteChunk(B.Id, DevB, 0, 0, Small, Sha(b2, 0, Small), null, new MemoryStream(b2, 0, Small)).Code, "B's part is taken");
                string p = OfferFile("x.bin", 2000, 62);
                BeamBatch down; e.Offer(new List<string> { p }, out down); e.Accept(down.Id, DevC, "C");
                Runner.Equal("ready", down.State, "off: a taken offer is 'ready' like before and runs at the phone's first request");
                BeamFile f; BeamBatch bb; Runner.True(e.CheckServe(down.Id, DevC, 0, out bb, out f) == null, "served");
                Runner.Equal("running", down.State, "and running with the others");
                Runner.Equal(3, e.RunningCount(), "three at once, the old way");
                // switching it ON again while they run: the ones that run finish, new ones wait
                e.SetOneAtATime(true);
                byte[] c = Data(Small, 63); BeamBatch C; e.Prepare(DevC, "C", Listing("c.bin", c), out C);
                VeloraPrompt p3 = new VeloraPrompt(); e.Asked(C, p3, null); p3.Finish("allowed", ""); e.Start(C.Id, DevC, "");
                Runner.Equal("queued", C.State, "on again: a new one waits while others still run");
                e.Pause(A.Id, "x"); e.Pause(B.Id, "x"); e.Pause(down.Id, "x");
                Runner.Equal("running", C.State, "when the lane is free it goes");
            }
            using (BeamEngine again = new BeamEngine(cfg, Small) { AwakeEnabled = false })
                Runner.True(again.OneAtATime, "the last choice (on) is kept");
            using (BeamEngine off = new BeamEngine(cfg, Small) { AwakeEnabled = false })
            {
                off.SetOneAtATime(false);
            }
            using (BeamEngine off2 = new BeamEngine(cfg, Small) { AwakeEnabled = false })
                Runner.True(!off2.OneAtATime, "off is kept too");
        }

        public static void Test_Queue_SwitchOffForBeam_PausesWaitingBatchesToo()
        {
            using (Rig r = new Rig())
            {
                r.E.YesHold = TimeSpan.Zero;
                byte[] d = Data(Small, 64);
                BeamBatch A = Yes(r, DevA, "A", "a.bin", d), B = Yes(r, DevB, "B", "b.bin", d);
                r.E.Start(A.Id, DevA, ""); r.E.Start(B.Id, DevB, "");
                Runner.True(r.E.SetEnabled(false) == null, "Beam is switched off");
                Runner.True(A.State == "paused" && B.State == "paused", "the moving one and the waiting one are both paused");
                Runner.Equal(0, r.E.RunningCount(), "nothing runs");
            }
        }

        // ================= the turn is checked again when it begins =================
        public static void Test_Queue_WhenATurnBegins_TheFreeSpaceIsLookedAtAgain_AndTheNextOneGoes()
        {
            using (Rig r = new Rig())
            {
                r.E.YesHold = TimeSpan.Zero;
                byte[] a = Data(Small, 70), b2 = Data(Small * 3, 71), c = Data(Small, 72);
                BeamBatch A = Yes(r, DevA, "A", "a.bin", a), B = Yes(r, DevB, "B", "b.bin", b2), C = Yes(r, DevC, "C", "c.bin", c);
                r.E.Start(A.Id, DevA, ""); r.E.Start(B.Id, DevB, ""); r.E.Start(C.Id, DevC, "");
                // while A moves, the drive fills up (another program): B fits no more when its turn comes, C needs less
                long big = 100L * 1024 * 1024 * 1024;
                r.E.FreeSpace = p => A.State == "done" ? BeamEngine.SpaceMargin + Small + 10 : big;
                SendAll(r, A, DevA, a, 0); WaitBatch(A, "done");
                WaitBatch(B, "paused");
                Runner.True(B.Message.Contains("free space"), "B is paused with a plain reason: " + B.Message);
                WaitBatch(C, "running");
                Runner.Equal(1, r.E.RunningCount(), "C got the turn instead");
                // room is made; B's phone continues: it goes behind
                r.E.FreeSpace = p => big;
                Runner.Equal(200, r.E.Resume(B.Id, DevB).Code, "B continues");
                Runner.Equal("queued", B.State, "behind C");
            }
        }

        public static void Test_Queue_WhenATurnBegins_TheInboxIsCheckedAgain()
        {
            using (Rig r = new Rig())
            {
                r.E.YesHold = TimeSpan.Zero;
                byte[] a = Data(Small, 73), b2 = Data(Small, 74);
                BeamBatch A = Yes(r, DevA, "A", "a.bin", a), B = Yes(r, DevB, "B", "b.bin", b2);
                r.E.Start(A.Id, DevA, ""); r.E.Start(B.Id, DevB, "");
                r.E.ProtectedPaths = () => new List<string> { r.Inbox };                 // the Inbox became a protected folder meanwhile
                SendAll(r, A, DevA, a, 0);
                // A is checked at every part, so it may be refused or not; what matters: B is not started into a bad Inbox
                for (int i = 0; i < 200 && B.State == "queued"; i++) Thread.Sleep(20);
                Runner.True(B.State == "paused" || B.State == "running", "B was looked at");
                Runner.True(B.State == "paused" && B.Message.Contains("Inbox"), "the Inbox is not ready, so B is paused with that reason: " + B.State + " " + B.Message);
            }
        }

        // ================= what the pages are told =================
        public static void Test_Queue_StatusJson_CarriesTheLine_AndEachPhoneSeesOnlyItsOwn()
        {
            using (Rig r = new Rig())
            {
                r.E.YesHold = TimeSpan.Zero;
                byte[] d = Data(Small, 80);
                BeamBatch A = Yes(r, DevA, "Pixel A", "a.bin", d), B = Yes(r, DevB, "Pixel B", "b.bin", d);
                r.E.Start(A.Id, DevA, ""); r.E.Start(B.Id, DevB, "");
                string forB = r.E.StatusJson(DevB, false);
                Runner.True(forB.Contains("\"one\":true") && forB.Contains("\"state\":\"queued\"") && forB.Contains("\"pos\":1") && forB.Contains("Pixel A (1 file)"), "phone B is told it waits after Pixel A: " + forB);
                Runner.True(!forB.Contains(A.Id), "and does not see the other batch itself");
                string forLaptop = r.E.StatusJson(null, true);
                Runner.True(forLaptop.Contains(A.Id) && forLaptop.Contains(B.Id), "the laptop sees the whole line");
                BeamResult st = r.E.Status(B.Id, DevB);
                Runner.Equal("queued", Field(st.Json, "state"), "the batch status says queued");
                Runner.True(!r.E.Running || r.E.RunningId == A.Id, "the gallery pause follows the moving batch only");
                r.E.Pause(A.Id, "x");
                Runner.Equal("running", B.State, "B goes when A is paused");
                Runner.True(r.E.Running, "now the gallery waits");
            }
        }

        // ================= the real routes =================
        public static void Test_Queue_Http_TwoPhones_OneLane_LaptopRunNext_AndTheSwitch()
        {
            using (BeamTests.HttpRig rig = new BeamTests.HttpRig())
            {
                rig.TurnOn(); rig.E.YesHold = TimeSpan.Zero;
                byte[] a = Data(Small * 2, 90), b2 = Data(Small * 2, 91);
                string idA = Prepare(rig, rig.Cookie, "a.bin", a), idB = Prepare(rig, rig.Cookie2, "b.bin", b2);
                WaitReady(rig, rig.Cookie, idA); WaitReady(rig, rig.Cookie2, idB);
                BeamTests.BReply sa = BeamTests.Remote(rig, "POST", "/api/v1/beam/start?b=" + idA, rig.Cookie, null);
                BeamTests.BReply sb = BeamTests.Remote(rig, "POST", "/api/v1/beam/start?b=" + idB, rig.Cookie2, null);
                Runner.True(sa.Code == 200 && Field(sa.Text, "state") == "running", "the first phone's start: running: " + sa.Text);
                Runner.True(sb.Code == 200 && Field(sb.Text, "state") == "queued" && sb.Text.Contains("\"pos\":1") && sb.Text.Contains("Pixel One"), "the second is told it waits (not an error): " + sb.Text);
                BeamTests.BReply c409 = BeamTests.Remote(rig, "POST", "/api/v1/beam/chunk?b=" + idB + "&f=0&o=0&n=" + Small + "&h=" + Sha(b2, 0, Small), rig.Cookie2, Copy(b2, 0, Small));
                Runner.True(c409.Code == 409 && c409.Text.Contains("\"queued\":true"), "its chunk is refused with 'queued': " + c409.Code + " " + c409.Text);
                // laptop only: Run next / settings
                Runner.True(BeamTests.Remote(rig, "POST", "/api/v1/beam/run-next?b=" + idB, rig.Cookie2, null).Code >= 403, "a phone cannot press Run next");
                ServerTests.Reply rn = ServerTests.Call(rig.Server, "POST", "/api/v1/beam/run-next?b=" + idB, rig.LaptopCookie, true);
                Runner.Equal(200, rn.Code, "the laptop may: " + rn.Body);
                ServerTests.Reply off = ServerTests.Call(rig.Server, "POST", "/api/v1/beam/settings?queue=0", rig.LaptopCookie, true);
                Runner.True(off.Code == 200 && off.Body.Contains("\"one\":false"), "the laptop switches it off: " + off.Body);
                Runner.True(BeamTests.Remote(rig, "POST", "/api/v1/beam/settings?queue=1", rig.Cookie, null).Code >= 403, "a phone cannot change the switch");
                Runner.Equal("running", rig.E.StatusJson(null, true).Contains("\"id\":\"" + idB + "\",\"dir\":\"up\",\"state\":\"running\"") ? "running" : "?", "off: the waiting one starts at once (the old way)");
                ServerTests.Reply on = ServerTests.Call(rig.Server, "POST", "/api/v1/beam/settings?queue=1", rig.LaptopCookie, true);
                Runner.True(on.Code == 200 && on.Body.Contains("\"one\":true"), "and on again: " + on.Body);
                Runner.True(rig.Host.Notes.Exists(n => n.StartsWith("Beam: one transfer at a time")), "each change is noted in the activity log");
            }
        }

        private static byte[] Copy(byte[] d, int off, int len) { byte[] r = new byte[len]; Array.Copy(d, off, r, 0, len); return r; }

        private static string Prepare(BeamTests.HttpRig rig, string cookie, string name, byte[] d)
        {
            BeamTests.BReply prep = BeamTests.Remote(rig, "POST", "/api/v1/beam/prepare", cookie, Encoding.UTF8.GetBytes(d.Length + "\t0\t" + Uri.EscapeDataString(name) + "\n"));
            Runner.Equal(200, prep.Code, "prepare: " + prep.Text);
            return Field(prep.Text, "id");
        }

        private static void WaitReady(BeamTests.HttpRig rig, string cookie, string id)
        {
            for (int i = 0; i < 100; i++) { if (Field(BeamTests.Remote(rig, "GET", "/api/v1/beam/batch?b=" + id, cookie, null).Text, "state") != "asking") return; Thread.Sleep(30); }
            throw new Exception("the question was not answered");
        }

        // ================= Wi-Fi: one label per adapter =================
        private const string TwoAdapters =
            "There are 2 interfaces on the system: \r\n\r\n" +
            "    Name                   : Wi-Fi\r\n    Description            : Intel(R) Wi-Fi 6 AX201 160MHz\r\n    GUID                   : 11111111-aaaa-bbbb-cccc-000000000001\r\n    Physical address       : aa:bb:cc:dd:ee:01\r\n    State                  : connected\r\n    SSID                   : HomeNet\r\n    BSSID                  : 11:22:33:44:55:66\r\n    Network type           : Infrastructure\r\n    Radio type             : 802.11n\r\n    Band                   : 2.4 GHz\r\n    Channel                : 6\r\n    Receive rate (Mbps)    : 72.2\r\n    Transmit rate (Mbps)   : 72.2\r\n    Signal                 : 61%\r\n\r\n" +
            "    Name                   : Wi-Fi 2\r\n    Description            : USB Wireless Adapter\r\n    GUID                   : 22222222-aaaa-bbbb-cccc-000000000002\r\n    Physical address       : aa:bb:cc:dd:ee:02\r\n    State                  : connected\r\n    SSID                   : PhoneHotspot\r\n    BSSID                  : 66:55:44:33:22:11\r\n    Network type           : Infrastructure\r\n    Radio type             : 802.11ac\r\n    Band                   : 5 GHz\r\n    Channel                : 149\r\n    Receive rate (Mbps)    : 866.7\r\n    Transmit rate (Mbps)   : 866.7\r\n    Signal                 : 88%\r\n\r\n" +
            "    Name                   : Wi-Fi 3\r\n    Description            : Old dongle\r\n    GUID                   : 33333333-aaaa-bbbb-cccc-000000000003\r\n    State                  : disconnected\r\n";

        public static void Test_Wifi_EveryAdapterBlockIsRead_AndEachPhoneGetsItsOwnAdaptersBand()
        {
            List<WifiAdapter> all = BeamWifi.ParseAll(TwoAdapters);
            Runner.Equal(3, all.Count, "three adapter blocks");
            Runner.True(all[0].Name == "Wi-Fi" && all[0].Connected && all[0].Band == "2.4 GHz" && all[0].Rate == 72 && all[0].Signal == 61, "the first: 2.4 GHz");
            Runner.True(all[1].Name == "Wi-Fi 2" && all[1].Connected && all[1].Band == "5 GHz" && all[1].Channel == 149 && all[1].Rate == 866, "the second: 5 GHz");
            Runner.True(!all[2].Connected, "the third is not connected");
            Runner.True(BeamWifi.Parse(TwoAdapters).Contains("\"band\":\"2.4 GHz\""), "the old reader still gives the first connected adapter: " + BeamWifi.Parse(TwoAdapters));
            Runner.True(BeamWifi.Pick(all, "Wi-Fi 2", "").Contains("\"band\":\"5 GHz\""), "picked by name");
            Runner.True(BeamWifi.Pick(all, "whatever", "{22222222-AAAA-BBBB-CCCC-000000000002}").Contains("\"band\":\"5 GHz\""), "picked by adapter id (braces and capitals do not matter)");
            Runner.Equal("null", BeamWifi.Pick(all, "Wi-Fi 3", ""), "a disconnected adapter has no label");
            Runner.Equal("null", BeamWifi.Pick(all, "Ethernet", "{99999999-0000-0000-0000-000000000000}"), "a cable (not in the Wi-Fi list) has no label");
            string json = BeamWifi.Pick(all, "Wi-Fi 2", "");
            Runner.True(!json.Contains("PhoneHotspot") && !json.Contains("HomeNet") && !json.Contains("aa:bb"), "no network name or address is kept");
        }

        public static void Test_Wifi_APhonesDoorAddress_IsMappedToItsAdapter_InTheBeamStatus()
        {
            Func<string, string[]> keep = BeamWifi.AdapterOf;
            try
            {
                BeamWifi.Feed(TwoAdapters);
                BeamWifi.AdapterOf = ip => ip == "192.168.43.5" ? new string[] { "Wi-Fi", "{11111111-aaaa-bbbb-cccc-000000000001}" } : ip == "192.168.137.1" ? new string[] { "Wi-Fi 2", "{22222222-aaaa-bbbb-cccc-000000000002}" } : ip == "192.168.1.9" ? new string[] { "Ethernet", "{44444444-0000-0000-0000-000000000004}" } : null;
                using (Rig r = new Rig())
                {
                    string one = r.E.StatusJson(DevA, false, "192.168.43.5"), two = r.E.StatusJson(DevB, false, "192.168.137.1");
                    Runner.True(one.Contains("\"wifi\":{\"band\":\"2.4 GHz\"") && !one.Contains("5 GHz"), "the phone on the first network sees 2.4 GHz: " + one);
                    Runner.True(two.Contains("\"wifi\":{\"band\":\"5 GHz\"") && !two.Contains("2.4 GHz"), "the phone on the second network sees 5 GHz: " + two);
                    Runner.True(r.E.StatusJson(DevA, false, "192.168.1.9").Contains("\"wifi\":null"), "a phone that came over a cable gets no label");
                    Runner.True(r.E.StatusJson(DevA, false, "10.9.9.9").Contains("\"wifi\":null"), "an address that belongs to no adapter gets no label");
                    string lap = r.E.StatusJson(null, true);
                    Runner.True(lap.Contains("\"wifis\":[") && lap.Contains("\"adapter\":\"Wi-Fi 2\"") && lap.Contains("\"adapter\":\"Wi-Fi\"") && !lap.Contains("Wi-Fi 3"), "the laptop's own page lists every connected adapter: " + lap);
                    Runner.True(!lap.Contains("PhoneHotspot") && !lap.Contains("HomeNet"), "no network names");
                }
            }
            finally { BeamWifi.AdapterOf = keep; BeamWifi.Feed(null); }
        }

        public static void Test_Wifi_TheRealMapping_FindsTheAdapterOfALocalAddress_OrNothing()
        {
            // the built-in lookup (System.Net.NetworkInformation): the loopback address belongs to no Wi-Fi adapter, and a made-up address to none at all
            Runner.Equal("null", BeamWifi.JsonFor("203.0.113.77"), "an address this laptop does not have: no label");
            Runner.Equal("null", BeamWifi.JsonFor("not an address"), "nonsense: no label");
            Runner.Equal("null", BeamWifi.JsonFor(""), "empty: no label");
        }
    }
}
