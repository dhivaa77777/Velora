// Velora - Server.Api.cs (split from Server.cs in 6.1, WP-57: the code is unchanged)
// Part of class VeloraServer: the /api/v1 handlers (status, folders, password prompts, music, events).
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    internal sealed partial class VeloraServer
    {
        // ================= the API =================

        private void Api(HttpReq r, Stream s, bool keep, string kind, Session ses)
        {
            string p = r.Path.Substring("/api/v1".Length);
            if (p == "/hello" && r.Method != "POST")
            {
                MuseDoor d; lock (gate) d = gallery;
                Http.JsonReply(s, r, 200, "{\"app\":\"Velora\",\"version\":" + Http.Json(version) + ",\"session\":" + Http.Json(kind)
                    + ",\"gallery\":" + Http.Json(kind != null && d != null ? galleryFolder : null)
                    // 5.1: what the installer found about this PC's graphics chip (GpuEngine.cs) - for the laptop's own window only
                    + (kind != null && kind != "phone" ? ",\"gpu\":" + Http.Json(GpuEngine.InstallState) + ",\"gpuName\":" + Http.Json(GpuEngine.InstallName) : "")
                    // 7.2.0: Atelier is there only with a graphics card of its own (AtelierEngine.cs), on the PC itself
                    + (kind != null && kind != "phone" && !r.Remote && AtelierEngine.Available ? ",\"atelier\":true" : "")
                    // 7.6.0: a paired phone paints on its own screen, so this PC's card does not matter; the agents' switches go with it
                    + (kind == "phone" ? ",\"atelier\":true,\"atAgents\":[" + AgentsForPhone() + "]" : "")
                    // 7.1.1: does this PC's copy carry the owner's own add-ons (app\local, never published)? Only then does the page look for them
                    + (kind != null && kind != "phone" && File.Exists(Path.Combine(appDir, "local", "local.js")) ? ",\"local\":true" : "") + "}", keep);
                return;
            }
            // asking to be let in is the only thing a page without a session may do
            if (p == "/prompts" && r.Method == "POST" && Http.Arg(r, "kind") == "session") { AskSession(r, s, keep, kind); return; }
            if (p.StartsWith("/prompts/") && r.Method != "POST" && kind == null) { PromptReply(r, s, keep, null, p.Substring(9)); return; }
            if (kind == null) { Http.JsonReply(s, r, 401, "{\"locked\":true}", keep); return; }

            // 5.1: the Velora policy (core/AppPolicy.cs) - its rules and the live checks, for Settings > Policy (nothing personal)
            if (V6Api(r, s, keep, kind, p)) return;                                      // 6.0: protect-options, doctor (Server.V6.cs)
            // 7.3.0: the Activity watcher (ActivityWatch.cs): new lines for the page that read this log with its password; this PC's own window only
            if (p == "/activity/live" && r.Method == "POST")
            {
                if (kind == "phone" || r.Remote) { Http.JsonReply(s, r, 403, "{\"error\":\"Do this on the laptop.\"}", keep); return; }
                string fresh = ActivityWatch.Since(Http.Arg(r, "k"), DateTime.UtcNow);
                if (fresh == null) Http.JsonReply(s, r, 410, "{\"error\":\"Read the activity again.\"}", keep); else Http.JsonReply(s, r, 200, fresh, keep);
                return;
            }
            if (p == "/agents" || p.StartsWith("/agents/")) { AgentsApi(r, s, keep, kind, p); return; }               // 7.3.0 (Server.Agents.cs)
            if (p == "/policy" && r.Method != "POST") { Http.JsonReply(s, r, 200, AppPolicy.Json(kind != "phone"), keep); return; }

            // 5.1.1: Settings > Gallery folders (core/GalleryChoice.cs). The laptop's own window only: folder and subfolder
            // names never go to a phone, and a phone cannot change what the gallery shows.
            if (p == "/gallery-folders") { GalleryFolders(r, s, keep, kind); return; }
            if (p == "/master" && r.Method != "POST") { MasterStatus(r, s, keep, kind); return; }              // 7.0.0: is a master password set? (Server.Master.cs)

            if (p == "/status" && r.Method != "POST")
            {
                string st;
                try { st = host.StatusJson(); } catch (Exception ex) { Http.JsonReply(s, r, 503, "{\"error\":" + Http.Json(ex.Message) + "}", keep); return; }
                MuseDoor d; lock (gate) d = gallery;
                string gf = d != null ? galleryFolder : null;
                if (kind == "phone")
                {
                    // a phone sees ONLY the folders chosen for phones on the laptop (names of the others never leave it)
                    PhoneAccess pa = phone;
                    st = OnlyFolders(st, id => pa != null && pa.IsShared(id));
                    if (gf != null && (pa == null || !pa.IsShared(gf))) gf = null;
                }
                bool typingOn = kind == "phone" && r.Remote && r.Device != null && phone != null && phone.CanType(r.Device);
                Http.JsonReply(s, r, 200, "{\"session\":" + Http.Json(kind) + ",\"gallery\":" + Http.Json(gf) + ",\"v\":" + Interlocked.Read(ref version_) + ",\"typing\":" + (typingOn ? "true" : "false") + ",\"beam\":" + Beam.SummaryJson() + HomeTestJson(r, kind) + ",\"host\":" + st + "}", keep);
                return;
            }
            if (p == "/events" && r.Method != "POST") { Events(r, s, keep); return; }
            if (p == "/prompts" && r.Method == "POST") { AskOther(r, s, keep, kind, ses); return; }
            if (p.StartsWith("/prompts/") && r.Method != "POST") { PromptReply(r, s, keep, ses, p.Substring(9)); return; }
            if (p == "/beam" || p.StartsWith("/beam/")) { BeamApi(r, s, keep, kind, p); return; }
            if (p == "/places" && r.Method != "POST") { PlacesApi(r, s, keep); return; }                                // 6.8.12: the places this phone knows (Server.HomeDoor.cs)
            if (p.StartsWith("/home/")) { HomeDoorApi(r, s, keep, kind, p); return; }                                  // 6.8.11: the home Wi-Fi self-test, phone side (Server.HomeDoor.cs)
            // 6.4: the songs folders and the song analyser. Changing anything is for the laptop's own window only - a phone can read the analysis, never write.
            if (p == "/music/folders" && r.Method != "POST") { if (r.Remote) { Http.JsonReply(s, r, 403, "{\"error\":\"Do this on the laptop.\"}", keep); return; } Http.JsonReply(s, r, 200, Music.FoldersJson(), keep); return; }
            if (p == "/music/folders/remove" && r.Method == "POST")
            {
                if (r.Remote) { Http.JsonReply(s, r, 403, "{\"error\":\"Do this on the laptop.\"}", keep); return; }
                int at; if (!int.TryParse(Http.Arg(r, "i"), out at) || at < 0) { Http.JsonReply(s, r, 400, "{\"error\":\"Choose a folder.\"}", keep); return; }
                string gone = Music.RemoveFolder(at); Result(s, r, keep, gone); if (gone == null) Changed(); return;
            }
            if (p == "/music/analysis" && r.Method != "POST")
            {
                if (r.Remote && BeamBusy) { Http.JsonReply(s, r, 423, "{\"beamBusy\":true,\"error\":\"A file transfer is running.\"}", keep); return; }
                Http.JsonReply(s, r, 200, Music.AnalysisJson(), keep); return;
            }
            if (p.StartsWith("/music/analysis/") && r.Method == "POST")
            {
                if (r.Remote) { Http.JsonReply(s, r, 403, "{\"error\":\"Do this on the laptop.\"}", keep); return; }
                string bad = Music.SaveAnalysis(p.Substring("/music/analysis/".Length), r.Body == null ? "" : Encoding.UTF8.GetString(r.Body));
                Result(s, r, keep, bad); return;
            }
            if ((p == "/music/library" || p.StartsWith("/music/file/")) && r.Method != "POST")
            {
                if (r.Remote && BeamBusy) { Http.JsonReply(s, r, 423, "{\"beamBusy\":true,\"error\":\"A file transfer is running. The songs wait for it.\"}", keep); return; }
                MusicApi(r, s, keep, p); return;
            }      // 4.5.5: My songs (a session or a paired phone)
            if (p == "/phone/unlock" && r.Method == "POST") { PhoneUnlock(r, s, keep); return; }
            if (p == "/phone/bye" && r.Method == "POST") { PhoneBye(r, s, keep); return; }
            if (p == "/phone" || p.StartsWith("/phone/")) { PhoneApi(r, s, keep, p); return; }
            if (r.Method == "POST" && p == "/lock-all") { Result(s, r, keep, host.LockAll()); Changed(); return; }
            if (r.Method == "POST" && p.StartsWith("/folders/") && p.EndsWith("/lock"))
            {
                string id = p.Substring(9, p.Length - 9 - 5);
                if (kind == "phone" && (phone == null || !phone.IsShared(id))) { Http.JsonReply(s, r, 403, "{\"error\":\"Not shared with phones.\"}", keep); return; }
                Result(s, r, keep, host.Lock(id)); Changed(); return;
            }
            if (r.Method == "POST" && p == "/session/end")
            {
                if (ses != null) lock (gate) sessions.Remove(ses.Token);
                Http.Send(s, r, 200, "application/json; charset=utf-8", Encoding.UTF8.GetBytes("{\"ok\":true}"), keep,
                    new string[] { "Set-Cookie: " + CookieName + "=; Path=/; HttpOnly; SameSite=Strict; Max-Age=0" });
                return;
            }
            Http.JsonReply(s, r, 404, "{\"error\":\"unknown\"}", keep);
        }

        /// <summary>GET /api/v1/music/library (the list) and GET /api/v1/music/file/ID (one song, with Range). Only songs of the folders in music-folders.txt.</summary>
        private void MusicApi(HttpReq r, Stream s, bool keep, string p)
        {
            MusicLibrary m = Music;
            if (p == "/music/library") { Http.JsonReply(s, r, 200, m.Json(), keep); return; }
            MusicTrack t = m.Find(p.Substring("/music/file/".Length));
            if (t == null) { Http.JsonReply(s, r, 404, "{\"error\":\"not found\"}", keep); return; }
            Http.SendFile(s, r, t.Path, t.Type, keep);
        }

        private static string Ms(DateTime t)
        {
            if (t == DateTime.MinValue) return "0";
            return ((t.ToUniversalTime().Ticks - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks) / TimeSpan.TicksPerMillisecond).ToString();
        }

        private static void Result(Stream s, HttpReq r, bool keep, string err)
        {
            if (err == null) Http.JsonReply(s, r, 200, "{\"ok\":true}", keep);
            else Http.JsonReply(s, r, 409, "{\"error\":" + Http.Json(err) + "}", keep);
        }

        private void Events(HttpReq r, Stream s, bool keep)
        {
            long since; long.TryParse(Http.Arg(r, "since"), out since);
            DateTime until = DateTime.UtcNow.AddSeconds(25);
            long v;
            lock (evLock)
            {
                while ((v = version_) <= since && !closed)
                {
                    int left = (int)(until - DateTime.UtcNow).TotalMilliseconds;
                    if (left <= 0) break;
                    Monitor.Wait(evLock, left);
                }
            }
            Http.JsonReply(s, r, 200, "{\"v\":" + v + "}", keep);
        }

    }
}
