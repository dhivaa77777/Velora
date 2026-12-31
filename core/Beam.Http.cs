// Velora 6.3 - Beam.Http.cs: the /api/v1/beam/... routes of the Velora server (Beam itself is in Beam*.cs).
//   PHONE (a paired phone, over the encrypted door):
//     GET  /beam/status                        the settings, the Wi-Fi band, its own transfers (and the laptop's open offers)
//     POST /beam/prepare   (body: size TAB modified-ms TAB url-encoded-name, one file per line)   -> {id}; the laptop asks its owner ONE question
//     GET  /beam/batch?b=                      the answer to the question + every file's resume point ("how many bytes do you have?")
//     POST /beam/start?b=&skip=0,2             go (the files in "skip" are left out)
//     POST /beam/chunk?b=&f=&o=&n=&h=[&all=]   ONE chunk (the body is streamed to disk); h = its SHA-256; o = where it belongs
//     POST /beam/pause | /resume | /cancel ?b=  (pause: any paired phone; resume + cancel: that phone's own transfer)
//     POST /beam/accept?b=                     take the laptop's offer; GET /beam/get?b=&f=  downloads one file (Range = resume)
//     GET  /beam/speed/down?n=  POST /beam/speed/up  POST /beam/speed/result?down=&up=     the link speed check (nothing is stored)
//   LAPTOP (its own window only):  status, history, settings (on / gentle), pause / resume / cancel / forget, held (release / discard),
//     note (the text of an arrived Quick Note, 7.6.3), and through the native-question route: beam-inbox (choose the Inbox), beam-pick
//     (choose files to send), beam-open (show the Inbox).
// Every answer says plainly what is wrong; a phone that is not paired never gets here (Server.cs); a switched-off Beam answers "off" to everything.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    internal sealed partial class VeloraServer
    {
        private BeamEngine beam;
        /// <summary>Beam (file transfer). Made on first use in Velora's own folder; the tests put their own in.</summary>
        public BeamEngine Beam
        {
            get
            {
                lock (gate)
                {
                    if (beam == null) { beam = new BeamEngine(Program.UserDir); beam.Changed = Changed; }
                    beam.GentleFilter = GentleThroughServer;
                    return beam;
                }
            }
            set { lock (gate) { beam = value; if (beam != null) { beam.Changed = Changed; beam.GentleFilter = GentleThroughServer; } } }
        }

        /// <summary>6.8.11: the home Wi-Fi courtesy speed (set by the agent): (the owner's level, the phone) -> the level that applies. Null = the owner's level for everyone.</summary>
        internal Func<int, string, int> BeamGentleFilter;
        private int GentleThroughServer(int owner, string device) { Func<int, string, int> f = BeamGentleFilter; return f != null ? f(owner, device) : owner; }

        internal bool BeamBusy { get { BeamEngine b; lock (gate) b = beam; return b != null && b.Running; } }

        // 6.8.11: which way (phone hotspot / home Wi-Fi) each paired phone used last. The Conductor asks "is a Beam batch running on THIS way?" so a way
        // that rests keeps its running batch for the grace time while the other way is not held up by a batch that is not on it.
        private readonly Dictionary<string, bool> doorOf = new Dictionary<string, bool>();
        private readonly object doorLock = new object();
        private void NoteDoor(string device, bool home) { lock (doorLock) { if (doorOf.Count > 400 && !doorOf.ContainsKey(device)) doorOf.Clear(); doorOf[device] = home; } }
        /// <summary>The way a paired phone last used: true = home Wi-Fi, false = phone hotspot (a phone not seen since Velora started counts as the hotspot).</summary>
        internal bool PhoneIsHome(string device) { lock (doorLock) { bool h; return device != null && doorOf.TryGetValue(device, out h) && h; } }
        /// <summary>A Beam batch is moving data for a phone that uses the home Wi-Fi way (true) or the phone-hotspot way (false).</summary>
        internal bool BeamBusyOn(bool home) { BeamEngine b; lock (gate) b = beam; return b != null && b.RunningWhere(d => PhoneIsHome(d) == home); }

        /// <summary>6.8.11: the home Wi-Fi engine (set by the agent; the tests put their own in). Null = no home way.</summary>
        internal HomeEngine HomeDoorEngine;

        /// <summary>Phone requests that would fight a running transfer for the hotspot: the gallery's data, the photos, the songs. (Pairing and the app itself are never held back.)</summary>
        internal static bool IsGalleryTraffic(string path)
        {
            if (path.StartsWith("/api/v1/music/")) return true;
            if (path.StartsWith("/api/v1/")) return false;
            if (path.StartsWith("/o/") || path.StartsWith("/t/") || path.StartsWith("/g/") || path.StartsWith("/m/") || path.StartsWith("/l/") || path.StartsWith("/z/")) return true;
            if (path.StartsWith("/api/pair/") || path == "/api/phone/me" || path == "/api/state") return false;
            return path.StartsWith("/api/");
        }

        /// <summary>6.8: the laptop address a phone connected to ("https://192.168.43.5:8766" -> "192.168.43.5").</summary>
        private static string SelfAddress(HttpReq r)
        {
            string self = r.Self ?? "";
            int i = self.IndexOf("//"); if (i < 0) return "";
            string rest = self.Substring(i + 2); int c = rest.LastIndexOf(':');
            return c > 0 ? rest.Substring(0, c) : rest;
        }

        private static bool Streamed(HttpReq r)
        {
            return r.Method == "POST" && (r.Path == "/api/v1/beam/chunk" || r.Path == "/api/v1/beam/speed/up" || r.Path == "/api/v1/home/up");
        }

        private static void Reply(Stream s, HttpReq r, bool keep, BeamResult res)
        {
            // a failed chunk whose body was not read: take the rest of it off the wire (up to 16 MB) so the phone receives the answer instead of a reset
            if (r.Stream != null && r.Stream.Left > 0) { if (r.Stream.Left <= 16L * 1024 * 1024) r.Stream.Drain(); }
            bool k = keep && !(r.Stream != null && r.Stream.Left > 0);
            Http.JsonReply(s, r, res.Code, res.Json, k);
        }

        private void BeamApi(HttpReq r, Stream s, bool keep, string kind, string p)
        {
            BeamEngine e = Beam;
            bool phoneSide = r.Remote && r.Device != null, laptop = !r.Remote;
            if (!phoneSide && !laptop) { Http.JsonReply(s, r, 403, "{\"error\":\"Only a paired phone or the laptop.\"}", false); return; }
            string device = phoneSide ? r.Device : null, devName = phoneSide && phone != null ? phone.DeviceName(r.Device) : "";
            string sub = p.Substring("/beam".Length);

            // ---- both ----
            if (sub == "/status" && r.Method != "POST") { Http.JsonReply(s, r, 200, e.StatusJson(device, laptop, phoneSide ? SelfAddress(r) : null), keep); return; }

            // ---- the laptop only ----
            if (laptop)
            {
                if (sub == "/history" && r.Method != "POST") { Http.JsonReply(s, r, 200, e.HistoryJson(), keep); return; }
                if (sub == "/note" && r.Method != "POST")
                {
                    int fi; if (!int.TryParse(Http.Arg(r, "f"), out fi)) { Reply(s, r, keep, BeamResult.Fail(400, "Bad request.")); return; }
                    Reply(s, r, keep, e.ReadNote(Http.Arg(r, "b"), fi)); return;
                }
                if (r.Method == "POST")
                {
                    if (sub == "/settings")
                    {
                        string on = Http.Arg(r, "on"), gentle = Http.Arg(r, "gentle"), queue = Http.Arg(r, "queue");
                        if (gentle.Length > 0) { int g; if (int.TryParse(gentle, out g)) e.SetGentle(g); }
                        if (queue.Length > 0) { e.SetOneAtATime(queue != "0"); try { host.Note(queue != "0" ? "Beam: one transfer at a time ON" : "Beam: one transfer at a time off", "The Beam setting \"One transfer at a time\" was changed to " + (queue != "0" ? "on" : "off") + " in Velora on this PC."); } catch (System.Exception dx) { Diag.Note("Server.Beam", dx); } }
                        if (on.Length > 0)
                        {
                            string why = e.SetEnabled(on == "1");
                            if (why != null) { Http.JsonReply(s, r, 409, "{\"error\":" + Http.Json(why) + "}", keep); return; }
                            try { host.Note(on == "1" ? "Beam switched ON" : "Beam switched off", on == "1" ? "File transfer with paired phones (Beam) was switched on in Velora on this PC." : "File transfer with paired phones (Beam) was switched off in Velora on this PC."); } catch (System.Exception dx) { Diag.Note("Server.Beam", dx); }
                        }
                        Reply(s, r, keep, BeamResult.Ok(e.StatusJson(null, true)));
                        return;
                    }
                    if (sub == "/release") { Reply(s, r, keep, e.ReleaseHeld(Http.Arg(r, "name"))); return; }
                    if (sub == "/discard") { Reply(s, r, keep, e.DiscardHeld(Http.Arg(r, "name"))); return; }
                    if (sub == "/forget") { Reply(s, r, keep, e.Forget(Http.Arg(r, "b"))); return; }
                    if (sub == "/run-next") { Reply(s, r, keep, e.RunNext(Http.Arg(r, "b"))); return; }
                    if (sub == "/clear-history") { e.ClearHistory(); Reply(s, r, keep, BeamResult.Ok("{\"ok\":true}")); return; }
                }
            }

            // ---- the paired phone ----
            if (sub == "/pause" && r.Method == "POST") { Reply(s, r, keep, e.Pause(Http.Arg(r, "b"), phoneSide ? "Paused on the phone." : "Paused on the laptop.")); return; }
            if (sub == "/resume" && r.Method == "POST") { Reply(s, r, keep, e.Resume(Http.Arg(r, "b"), device)); return; }
            if (sub == "/cancel" && r.Method == "POST") { Reply(s, r, keep, e.Cancel(Http.Arg(r, "b"), device)); return; }
            if (!phoneSide) { Http.JsonReply(s, r, 404, "{\"error\":\"unknown\"}", keep); return; }

            if (sub == "/prepare" && r.Method == "POST") { BeamPrepare(r, s, keep, e, device, devName); return; }
            if (sub == "/start" && r.Method == "POST") { Reply(s, r, keep, e.Start(Http.Arg(r, "b"), device, Http.Arg(r, "skip"))); return; }
            if (sub == "/batch" && r.Method != "POST") { Reply(s, r, keep, e.Status(Http.Arg(r, "b"), device)); return; }
            if (sub == "/accept" && r.Method == "POST") { Reply(s, r, keep, e.Accept(Http.Arg(r, "b"), device, devName)); return; }
            if (sub == "/chunk" && r.Method == "POST") { BeamChunk(r, s, keep, e, device); return; }
            if (sub == "/get" && r.Method != "POST") { BeamGet(r, s, keep, e, device); return; }
            if (sub == "/speed/down" && r.Method != "POST") { BeamSpeedDown(r, s, keep, e); return; }
            if (sub == "/speed/up" && r.Method == "POST") { BeamSpeedUp(r, s, keep, e); return; }
            if (sub == "/speed/result" && r.Method == "POST")
            {
                if (!e.Enabled) { Reply(s, r, keep, BeamResult.Fail(403, "Beam is switched off on the laptop.")); return; }
                double d, u; var inv = System.Globalization.CultureInfo.InvariantCulture;
                if (!double.TryParse(Http.Arg(r, "down"), System.Globalization.NumberStyles.Float, inv, out d) || !double.TryParse(Http.Arg(r, "up"), System.Globalization.NumberStyles.Float, inv, out u) || d < 0 || u < 0 || d > 10000 || u > 10000)
                { Reply(s, r, keep, BeamResult.Fail(400, "Bad numbers.")); return; }
                e.SetSpeed(devName, d, u);
                Reply(s, r, keep, BeamResult.Ok("{\"ok\":true}"));
                return;
            }
            Http.JsonReply(s, r, 404, "{\"error\":\"unknown\"}", keep);
        }

        private void BeamPrepare(HttpReq r, Stream s, bool keep, BeamEngine e, string device, string devName)
        {
            if (r.Body.Length > 1024 * 1024) { Reply(s, r, keep, BeamResult.Fail(413, "That list is too long.")); return; }
            BeamBatch b;
            string listing = Encoding.UTF8.GetString(r.Body);
            BeamResult res = e.Prepare(device, devName, listing, out b);
            if (res.Code != 200 || b == null) { Reply(s, r, keep, res); return; }
            // ONE native question for the whole batch (the same kind of window as "Allow this window?")
            VeloraPrompt pr = new VeloraPrompt { Id = Http.RandomHex(12), Kind = "beam-allow", Device = device, Info = e.QuestionText(b) };
            string err = null;
            try { err = host.Ask(pr); } catch (Exception ex) { err = ex.Message; }
            if (err != null) { e.Forget(b.Id); Reply(s, r, keep, BeamResult.Fail(409, err)); return; }
            e.Asked(b, pr, null);
            Reply(s, r, keep, BeamResult.Ok(e.StatusJsonOne(b, true)));
        }

        private void BeamChunk(HttpReq r, Stream s, bool keep, BeamEngine e, string device)
        {
            if (r.Stream == null) { Reply(s, r, keep, BeamResult.Fail(411, "A length is needed.")); return; }
            long f, o, n;
            if (!long.TryParse(Http.Arg(r, "f"), out f) || !long.TryParse(Http.Arg(r, "o"), out o) || !long.TryParse(Http.Arg(r, "n"), out n) || f < 0 || f > BeamEngine.MaxFiles) { Reply(s, r, keep, BeamResult.Fail(400, "Bad request.")); return; }
            if (n != r.Stream.Length) { Reply(s, r, keep, BeamResult.Fail(400, "The part's length does not match.")); return; }
            BeamResult res;
            try { res = e.WriteChunk(Http.Arg(r, "b"), device, (int)f, o, n, Http.Arg(r, "h"), Http.Arg(r, "all"), r.Stream); }
            catch (System.Exception ex) { Diag.Note("Server.Beam", ex); res = BeamResult.Fail(500, "Velora could not store that part: " + ex.Message); res.Close = true; }
            if (res.Code == 499) { return; }                                            // the connection is gone: nothing to answer
            Reply(s, r, keep, res);
        }

        private void BeamGet(HttpReq r, Stream s, bool keep, BeamEngine e, string device)
        {
            int index; int.TryParse(Http.Arg(r, "f"), out index);
            BeamBatch b; BeamFile f;
            BeamResult bad = e.CheckServe(Http.Arg(r, "b"), device, index, out b, out f);
            if (bad != null) { Reply(s, r, keep, bad); return; }
            long total = f.Size, from = 0, to = total - 1; int code = 200;
            string etag = "\"" + f.SrcTicks.ToString("x") + "-" + total.ToString("x") + "\"";
            string range = Http.Header(r, "Range"), ifRange = Http.Header(r, "If-Range");
            if (range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase) && range.IndexOf(',') < 0 && (ifRange.Length == 0 || ifRange == etag))
            {
                string spec = range.Substring(6).Trim(); int dash = spec.IndexOf('-'); long a, z; bool ok = false;
                if (dash >= 0)
                {
                    string sa = spec.Substring(0, dash).Trim(), sz = spec.Substring(dash + 1).Trim();
                    if (sa.Length == 0 && long.TryParse(sz, out z) && z > 0) { from = Math.Max(0, total - z); to = total - 1; ok = true; }
                    else if (long.TryParse(sa, out a) && a >= 0) { from = a; to = sz.Length == 0 ? total - 1 : (long.TryParse(sz, out z) ? Math.Min(z, total - 1) : -1); ok = to >= from; }
                }
                if (!ok || from >= total)
                {
                    byte[] h416 = Http.HeadBytes(416, "text/plain", 0, keep, new string[] { "Content-Range: bytes */" + total, "Accept-Ranges: bytes" });
                    s.Write(h416, 0, h416.Length); s.Flush(); return;
                }
                code = 206;
            }
            long len = total == 0 ? 0 : to - from + 1;
            List<string> extra = new List<string> { "Accept-Ranges: bytes", "ETag: " + etag, "Content-Disposition: attachment; filename=\"" + AsciiName(f.Name) + "\"; filename*=UTF-8''" + Uri.EscapeDataString(f.Name), "Cache-Control: no-store" };
            if (code == 206) extra.Add("Content-Range: bytes " + from + "-" + to + "/" + total);
            byte[] head = Http.HeadBytes(code, "application/octet-stream", len, keep, extra.ToArray());
            long sent = 0, counted = 0; bool completed = false;
            try
            {
                s.Write(head, 0, head.Length);
                if (r.Method != "HEAD" && len > 0)
                {
                    System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                    using (FileStream fs = new FileStream(f.Source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        fs.Seek(from, SeekOrigin.Begin);
                        byte[] buf = new byte[64 * 1024];
                        long left = len;
                        while (left > 0)
                        {
                            int n = fs.Read(buf, 0, (int)Math.Min(buf.Length, left));
                            if (n <= 0) break;
                            s.Write(buf, 0, n);
                            left -= n; sent += n; counted += n;
                            if (!e.Sent(b, f, n, sent, watch)) break;           // paused or cancelled: hang up (the phone's download pauses; nothing is lost)
                        }
                        completed = left == 0;
                    }
                    s.Flush();
                }
                else completed = true;
                // the file must still be the one that was offered when the last byte went out
                if (completed && new FileInfo(f.Source).LastWriteTimeUtc.Ticks != f.SrcTicks) { completed = false; sent = 0; }
            }
            catch (System.Exception ex) { Diag.Note("Server.Beam", ex); completed = false; }
            e.ServeEnd(b, f, from, sent, counted, completed);
            if (!completed) throw new IOException("download ended early");          // closes the connection
        }

        private static string AsciiName(string name)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in name) sb.Append(c >= 32 && c < 127 && c != '"' && c != '\\' ? c : '_');
            return sb.ToString();
        }

        // ---- the link speed check: made-up bytes out, bytes thrown away in; nothing is stored ----
        private int speedBusy;

        private void BeamSpeedDown(HttpReq r, Stream s, bool keep, BeamEngine e)
        {
            if (!e.Enabled) { Reply(s, r, keep, BeamResult.Fail(403, "Beam is switched off on the laptop.")); return; }
            int mb; if (!int.TryParse(Http.Arg(r, "n"), out mb) || mb < 1 || mb > 64) mb = 8;
            if (Interlocked.CompareExchange(ref speedBusy, 1, 0) != 0) { Reply(s, r, keep, BeamResult.Fail(429, "A speed check is already running.")); return; }
            try
            {
                byte[] buf = new byte[256 * 1024];
                new Random().NextBytes(buf);                                          // not compressible, so the number is honest
                long total = (long)mb * 1024 * 1024;
                byte[] head = Http.HeadBytes(200, "application/octet-stream", total, keep, null);
                s.Write(head, 0, head.Length);
                for (long left = total; left > 0;) { int n = (int)Math.Min(buf.Length, left); s.Write(buf, 0, n); left -= n; }
                s.Flush();
            }
            finally { Interlocked.Exchange(ref speedBusy, 0); }
        }

        private void BeamSpeedUp(HttpReq r, Stream s, bool keep, BeamEngine e)
        {
            if (r.Stream == null || !e.Enabled) { Reply(s, r, keep, BeamResult.Fail(403, "Beam is switched off on the laptop.")); return; }
            if (r.Stream.Length > 64L * 1024 * 1024) { Reply(s, r, keep, BeamResult.Fail(413, "Too big for a speed check.")); return; }
            if (Interlocked.CompareExchange(ref speedBusy, 1, 0) != 0) { Reply(s, r, keep, BeamResult.Fail(429, "A speed check is already running.")); return; }
            try
            {
                byte[] buf = new byte[256 * 1024];
                while (r.Stream.Left > 0) { if (r.Stream.Read(buf, 0, buf.Length) <= 0) return; }
                Reply(s, r, keep, BeamResult.Ok("{\"ok\":true}"));
            }
            finally { Interlocked.Exchange(ref speedBusy, 0); }
        }
    }
}
