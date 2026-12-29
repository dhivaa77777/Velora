// Velora - MuseDoor.Atelier.cs (7.2.0): the door an Atelier video comes in by - the laptop's own window, or (7.6.0) a paired phone.
// What is kept, where and under which name is the Atelier engine's business (AtelierEngine.cs).
//   A phone paints on its own screen. It may ask where the faces are, keep a video in a protected folder that is shared with phones,
//   or send it to its own Downloads - by the same rule as saving a photo there. It never names a place on this PC.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    internal sealed partial class MuseDoor
    {
        /// <summary>POST /api/atelier/faces?w=W&amp;h=H (body = the photo in grey, one byte a dot): where its faces are. Nothing is kept.</summary>
        private void AtelierFaces(Stream s, HttpReq r, bool keep)
        {
            int w, h;
            if (!int.TryParse(Arg(r, "w"), out w) || !int.TryParse(Arg(r, "h"), out h) || w < 16 || h < 16 || w > 4096 || h > 4096 || r.Body == null || r.Body.Length != w * h)
            { JsonReply(s, r, 400, "{\"error\":\"Not a picture.\"}", keep); return; }
            List<int[]> faces = FaceFinder.Find(r.Body, w, h);
            StringBuilder b = new StringBuilder("{\"faces\":");
            if (faces == null) b.Append("null");
            else
            {
                b.Append('[');
                for (int i = 0; i < faces.Count; i++) b.Append(i > 0 ? "," : "").Append('[').Append(faces[i][0]).Append(',').Append(faces[i][1]).Append(',').Append(faces[i][2]).Append(',').Append(faces[i][3]).Append(']');
                b.Append(']');
            }
            JsonReply(s, r, 200, b.Append('}').ToString(), keep);
        }

        /// <summary>The root of another protected folder, only while it is open (null: locked or unknown). Set by the agent.</summary>
        public Func<string, string> OpenFolder;
        /// <summary>A line for this folder's activity (title, detail). Set by the agent.</summary>
        public Action<string, string> Note;

        /// <summary>POST /api/atelier?muse=Name&amp;style=oil&amp;ext=mp4 (body = the video), and where the user said: &amp;folder=ID (a protected
        /// folder that is open) or &amp;to=path (any ordinary folder). check=1 with to= only asks whether that path will do.</summary>
        private void AtelierSave(Stream s, HttpReq r, bool keep)
        {
            string to = AtelierEngine.CleanPath(Arg(r, "to")), other = Arg(r, "folder");
            if (r.Remote && (to.Length > 0 || Arg(r, "check").Length > 0)) { JsonReply(s, r, 403, "{\"error\":\"A phone cannot choose a place on the laptop.\"}", keep); return; }
            if (Arg(r, "check") == "1")
            {
                string why = AtelierEngine.CheckOutside(to);
                if (why != null) JsonReply(s, r, 400, "{\"error\":" + Json(why) + "}", keep); else JsonReply(s, r, 200, "{\"ok\":true}", keep);
                return;
            }
            string name, where;
            try
            {
                string muse = Safe(Path.GetFileName(Arg(r, "muse")));
                if (to.Length > 0)
                {
                    name = AtelierEngine.KeepIn(to, muse, Arg(r, "style"), Arg(r, "ext"), r.Body);
                    where = Path.GetFullPath(to);
                    if (Note != null) Note("Atelier: video saved outside the protected folder", name + "\nTo: " + where);
                }
                else
                {
                    string into = root;
                    if (other.Length > 0 && other != Http.FolderId(root))
                    {
                        into = OpenFolder == null ? null : OpenFolder(other);
                        if (into == null) { JsonReply(s, r, 409, "{\"error\":\"That protected folder is locked. Open it first.\"}", keep); return; }
                    }
                    name = AtelierEngine.Keep(into, muse, Arg(r, "style"), Arg(r, "ext"), r.Body);
                    where = AtelierEngine.VideoFolder;
                }
            }
            catch (InvalidDataException ex) { JsonReply(s, r, 400, "{\"error\":" + Json(ex.Message) + "}", keep); return; }
            catch (Exception ex) { JsonReply(s, r, 500, "{\"error\":" + Json("Could not save it: " + ex.Message) + "}", keep); return; }
            JsonReply(s, r, 200, "{\"ok\":true,\"name\":" + Json(name) + ",\"folder\":" + Json(where) + "}", keep);
        }

        // ---------- 7.6.0: a video to the phone's own Downloads. Held in memory only, for one download ----------
        private sealed class PhoneVideo { public byte[] Data; public string Name, Type; public DateTime Until; public bool Shown; }
        private sealed class Permit { public int Left; public DateTime Until; }
        private readonly Dictionary<string, PhoneVideo> phoneVideos = new Dictionary<string, PhoneVideo>();
        private readonly Dictionary<string, Permit> permits = new Dictionary<string, Permit>();

        private static string NewToken()
        {
            byte[] k = new byte[24];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(k);
            return Hex(k);
        }

        /// <summary>POST /api/atelier/ask?keys=K,K (one key per video): may these pictures leave the folder? The same question as
        /// for saving a photo (askSave: the Copy-out password on this PC when copy guards are on). Yes = a permit for that many videos.</summary>
        private void AtelierAskOut(Stream s, HttpReq r, bool keep)
        {
            if (!r.Remote) { JsonReply(s, r, 403, "{\"error\":\"Only a phone asks this.\"}", keep); return; }
            string[] keys = Arg(r, "keys").Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (keys.Length < 1 || keys.Length > 60) { JsonReply(s, r, 400, "{\"error\":\"Choose up to 60 videos at a time.\"}", keep); return; }
            List<string> paths = new List<string>();
            foreach (string key in keys)
            {
                int id;
                Photo p = Find(key, out id);
                if (p == null) { JsonReply(s, r, 404, "{\"error\":\"That photo is no longer there.\"}", keep); return; }
                if (!paths.Contains(p.Path)) paths.Add(p.Path);
            }
            if (askSave == null) { JsonReply(s, r, 403, "{\"error\":\"Saving is not available here.\"}", keep); return; }
            if (Interlocked.CompareExchange(ref saveBusy, 1, 0) != 0) { JsonReply(s, r, 409, "{\"error\":\"A Copy-out question is already open on the laptop. Answer it first.\"}", keep); return; }
            bool ok;
            try { ok = askSave(paths); }
            catch { ok = false; }
            finally { Interlocked.Exchange(ref saveBusy, 0); }
            if (closed) return;
            if (!ok) { JsonReply(s, r, 200, "{\"ok\":false}", keep); return; }
            string token = NewToken();
            lock (scanLock)
            {
                foreach (string old in new List<string>(permits.Keys)) if (permits[old].Until < DateTime.UtcNow) permits.Remove(old);
                Permit pm = new Permit(); pm.Left = keys.Length; pm.Until = DateTime.UtcNow.AddMinutes(30); permits[token] = pm;
            }
            JsonReply(s, r, 200, "{\"ok\":true,\"permit\":\"" + token + "\"}", keep);
        }

        /// <summary>POST /api/atelier/send?permit=&amp;muse=&amp;style=&amp;ext= (body = the video): holds it for one download by the phone.</summary>
        private void AtelierSend(Stream s, HttpReq r, bool keep)
        {
            if (!r.Remote) { JsonReply(s, r, 403, "{\"error\":\"Only a phone asks this.\"}", keep); return; }
            string ext = Arg(r, "ext");
            if (!AtelierEngine.IsVideo(r.Body, ext)) { JsonReply(s, r, 400, "{\"error\":\"That is not a video Atelier made.\"}", keep); return; }
            string name = AtelierEngine.Name(Safe(Path.GetFileName(Arg(r, "muse"))), Arg(r, "style"), ext), token = NewToken();
            lock (scanLock)
            {
                Permit pm;
                if (!permits.TryGetValue(Arg(r, "permit"), out pm) || pm.Until < DateTime.UtcNow || pm.Left < 1) { pm = null; }
                if (pm == null) { token = null; }
                else
                {
                    pm.Left--;
                    foreach (string old in new List<string>(phoneVideos.Keys)) if (phoneVideos[old].Until < DateTime.UtcNow) phoneVideos.Remove(old);
                    if (phoneVideos.Count >= 2) phoneVideos.Clear();                       // never more than two videos in memory
                    PhoneVideo v = new PhoneVideo(); v.Data = r.Body; v.Name = name; v.Type = ext == "mp4" ? "video/mp4" : "video/webm"; v.Until = DateTime.UtcNow.AddMinutes(3);
                    phoneVideos[token] = v;
                }
            }
            if (token == null) { JsonReply(s, r, 403, "{\"error\":\"Press Save again.\"}", keep); return; }
            if (Note != null) Note("Atelier: video sent to a phone", name);
            JsonReply(s, r, 200, "{\"ok\":true,\"name\":" + Json(name) + ",\"file\":\"/api/atelier/take/" + token + "\"}", keep);
        }

        /// <summary>GET /api/atelier/take/TOKEN: the video, once.</summary>
        private void AtelierTake(Stream s, HttpReq r, string token, bool keep)
        {
            PhoneVideo v = null;
            lock (scanLock) if (phoneVideos.TryGetValue(token, out v) && !FirstOfTwo(r, ref v.Shown)) phoneVideos.Remove(token);
            if (v == null || v.Until < DateTime.UtcNow) { NotFound(s, r, keep); return; }
            Send(s, r, 200, v.Type, v.Data, keep, new string[] {
                "Content-Disposition: attachment; filename=\"" + AsciiName(v.Name) + "\"; filename*=UTF-8''" + Uri.EscapeDataString(v.Name) });
        }

        /// <summary>The door closes (the folder locks): nothing of it stays in memory.</summary>
        private void DropAtelier() { phoneVideos.Clear(); permits.Clear(); }
    }
}
