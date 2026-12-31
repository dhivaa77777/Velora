// SecureFolder - MuseDoor.SaveAdd.cs
// Part of class MuseDoor (split from MuseDoor.cs for readability: the code is unchanged). 
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SecureFolder
{
    internal sealed partial class MuseDoor
    {
        // ---------------- phase 2: saving (Copy-out) and adding (Paste-in) ----------------
        private static bool ReadBody(Stream s, HttpReq r) { return Http.ReadBody(s, r, MaxUpload); }

        private static string Arg(HttpReq r, string name) { return Http.Arg(r, name); }

        private void JsonReply(Stream s, HttpReq r, int code, string json, bool keep) { Http.JsonReply(s, r, code, json, keep); }

        /// <summary>POST /api/save?id=N - asks the agent for the Copy-out password (the request waits for your answer).</summary>
        private void Save(Stream s, HttpReq r, bool keep)
        {
            int id;
            Photo p = Find(Arg(r, "id"), out id);
            if (p == null) { JsonReply(s, r, 404, "{\"error\":\"No such photo.\"}", keep); return; }
            if (askSave == null) { JsonReply(s, r, 403, "{\"error\":\"Saving is not available here.\"}", keep); return; }
            if (Interlocked.CompareExchange(ref saveBusy, 1, 0) != 0) { JsonReply(s, r, 409, "{\"error\":\"A Copy-out question is already open in Velora. Answer it first.\"}", keep); return; }
            bool ok;
            try { ok = askSave(new List<string> { p.Path }); }
            catch { ok = false; }
            finally { Interlocked.Exchange(ref saveBusy, 0); }
            if (closed) return;
            if (!ok) { JsonReply(s, r, 200, "{\"ok\":false}", keep); return; }
            byte[] k = new byte[24];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(k);
            string token = Hex(k);
            Ticket tk = new Ticket(); tk.Path = p.Path; tk.Until = DateTime.UtcNow.AddMinutes(2);
            tk.Name = Safe(p.Muse + " - " + Path.GetFileName(p.Path));
            lock (scanLock) tickets[token] = tk;
            JsonReply(s, r, 200, "{\"ok\":true,\"file\":\"/api/file/" + token + "\",\"name\":" + Json(tk.Name) + "}", keep);
        }

        /// <summary>
        /// POST /api/favs?key=K&amp;on=1|0 (one photo) or ?keys=K,K,...&amp;on=1 (favourites brought over from the old Muse app).
        /// Kept in the folder's .velora, so they are the same on the laptop and on paired phones.
        /// </summary>
        private void Fav(Stream s, HttpReq r, bool keep)
        {
            if (store == null) { JsonReply(s, r, 503, "{\"error\":\"Favourites are not available.\"}", keep); return; }
            bool on = Arg(r, "on") == "1";
            List<string> keys = new List<string>();
            if (Arg(r, "key").Length > 0) keys.Add(Arg(r, "key"));
            foreach (string k in Arg(r, "keys").Split(',')) if (k.Length > 0) keys.Add(k);
            if (keys.Count == 0 || keys.Count > 5000) { JsonReply(s, r, 400, "{\"error\":\"Which photo?\"}", keep); return; }
            foreach (string k in keys) store.SetFav(k, on);
            lock (scanLock) Rebuild();
            JsonReply(s, r, 200, "{\"ok\":true}", keep);
        }

        /// <summary>POST /api/marks?keys=K,K&amp;kind=r&amp;value=5&amp;on=1|0 (6.0): a mark on photos; kind=v&amp;forget=1 forgets what was viewed. See Library.Marks.cs.</summary>
        private void Marks(Stream s, HttpReq r, bool keep)
        {
            if (store == null) { JsonReply(s, r, 503, "{\"error\":\"Marks are not available.\"}", keep); return; }
            List<string> keys = new List<string>();
            foreach (string k in Arg(r, "keys").Split(',')) if (k.Length > 0) keys.Add(k);
            bool forget = Arg(r, "forget") == "1";
            if (!forget && (keys.Count == 0 || keys.Count > 500)) { JsonReply(s, r, 400, "{\"error\":\"Which photos?\"}", keep); return; }
            string why;
            if (!store.SetMarks(keys, Arg(r, "kind"), Arg(r, "value"), Arg(r, "on") != "0", forget, out why)) { JsonReply(s, r, 400, "{\"error\":\"Not a valid mark (" + why + ").\"}", keep); return; }
            if (Arg(r, "kind") != "v") lock (scanLock) Rebuild();      // viewing history is not shown anywhere, so it never makes every open page re-read the library
            JsonReply(s, r, 200, "{\"ok\":true}", keep);
        }

        /// <summary>POST /api/book-song?muse=NAME&amp;track=ID (7.6.3): save (or clear, track="") which "My songs" track plays while
        /// reading that person's own Memory Book. See Library.BookSong.cs.</summary>
        private void BookSong(Stream s, HttpReq r, bool keep)
        {
            if (store == null) { JsonReply(s, r, 503, "{\"error\":\"Not available.\"}", keep); return; }
            string why;
            if (!store.SetBookSong(Arg(r, "muse"), Arg(r, "track"), out why)) { JsonReply(s, r, 400, "{\"error\":\"Not a valid choice (" + why + ").\"}", keep); return; }
            lock (scanLock) Rebuild();            // /api/library's cached JSON (libraryJson) must pick up the change right away
            JsonReply(s, r, 200, "{\"ok\":true}", keep);
        }

        /// <summary>The Android app asks twice for one download: its screen first (which only hands the address over), then the app itself,
        /// which saves it. So a link the app's screen has asked for stays for one more go; anything else gets it once.</summary>
        private static bool FirstOfTwo(HttpReq r, ref bool shown)
        {
            if (shown || Http.Header(r, "User-Agent").IndexOf(" VeloraApp/", StringComparison.Ordinal) < 0) return false;
            shown = true; return true;
        }

        /// <summary>GET /api/file/&lt;token&gt; - the approved original file, once, within 2 minutes.</summary>
        private void Download(Stream s, HttpReq r, string token, bool keep)
        {
            Ticket tk = null;
            lock (scanLock)
            {
                if (tickets.TryGetValue(token, out tk) && !FirstOfTwo(r, ref tk.Shown)) tickets.Remove(token);
                foreach (string old in new List<string>(tickets.Keys)) if (tickets[old].Until < DateTime.UtcNow) tickets.Remove(old);
            }
            if (tk == null || tk.Until < DateTime.UtcNow) { NotFound(s, r, keep); return; }
            byte[] data;
            try { data = File.ReadAllBytes(tk.Path); } catch { NotFound(s, r, keep); return; }
            string ext = Path.GetExtension(tk.Name).ToLowerInvariant();
            string type = ext == ".png" ? "image/png" : ext == ".gif" ? "image/gif" : ext == ".webp" ? "image/webp" : ext == ".bmp" ? "image/bmp"
                : ext == ".heic" || ext == ".heif" ? "image/heic" : ext == ".tif" || ext == ".tiff" ? "image/tiff" : "image/jpeg";
            string ascii = AsciiName(tk.Name);
            Send(s, r, 200, type, data, keep, new string[] {
                "Content-Disposition: attachment; filename=\"" + ascii + "\"; filename*=UTF-8''" + Uri.EscapeDataString(tk.Name) });
        }

        private static string AsciiName(string name)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in name) sb.Append(c >= 32 && c < 127 && c != '"' && c != '\\' ? c : '_');
            return sb.ToString();
        }

        private static string Safe(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            name = name.Trim().TrimEnd('.');
            if (name.Length > 120) name = name.Substring(0, 80) + name.Substring(name.Length - 40);
            return name.Length == 0 ? "photo.jpg" : name;
        }

        /// <summary>
        /// POST /api/add?muse=Name&amp;name=file.jpg (body = the photo) - writes it into that muse's folder. SecureFolder's
        /// paste guard then sees a new item, sets it aside and asks the Paste-in password, exactly as for any other paste.
        /// </summary>
        private void AddPhoto(Stream s, HttpReq r, bool keep)
        {
            string muse = Arg(r, "muse"), name = Safe(Path.GetFileName(Arg(r, "name")));
            string ext = Path.GetExtension(name).ToLowerInvariant();
            if (Array.IndexOf(Exts, ext) < 0) { JsonReply(s, r, 400, "{\"error\":\"Only photos can be added (JPEG, PNG, GIF, BMP, TIFF, WebP, HEIC).\"}", keep); return; }
            if (r.Body.Length == 0) { JsonReply(s, r, 400, "{\"error\":\"The file is empty.\"}", keep); return; }
            // the folder: an existing muse only (no new folders, no paths)
            string dir = null;
            lock (scanLock)
            {
                if (libraryJson == null) { JsonReply(s, r, 409, "{\"error\":\"The folder is still being read. Try again in a moment.\"}", keep); return; }
                foreach (Photo p in photos) if (p.Muse == muse && !p.Gone) { dir = muse == "Unsorted" && Path.GetDirectoryName(p.Path) == root ? root : Path.Combine(root, muse); break; }
            }
            if (dir == null || !Directory.Exists(dir) || !PathCanon.IsInside(dir, root)) { JsonReply(s, r, 404, "{\"error\":\"No such muse.\"}", keep); return; }
            // must really be a photo
            try
            {
                using (MemoryStream ms = new MemoryStream(r.Body, false))
                {
                    BitmapDecoder d = BitmapDecoder.Create(ms, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                    if (d.Frames.Count == 0 || d.Frames[0].PixelWidth <= 0) throw new InvalidDataException();
                }
            }
            catch { JsonReply(s, r, 400, "{\"error\":\"This file is not a photo Windows can read.\"}", keep); return; }
            // never replace an existing file
            string path = Path.Combine(dir, name), stem = Path.GetFileNameWithoutExtension(name);
            for (int n = 2; File.Exists(path) || Directory.Exists(path); n++) path = Path.Combine(dir, stem + " (" + n + ")" + ext);
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) fs.Write(r.Body, 0, r.Body.Length);
            }
            catch (Exception ex) { JsonReply(s, r, 500, "{\"error\":" + Json("Could not add it: " + ex.Message) + "}", keep); return; }
            Arrival a = new Arrival(); a.Path = path; a.Muse = muse; a.Name = Path.GetFileName(path); a.At = DateTime.UtcNow;
            lock (scanLock) arrivals.Add(a);
            if (arrivalTimer == null) arrivalTimer = new Timer(CheckArrivals, null, 500, 500);
            JsonReply(s, r, 200, "{\"ok\":true,\"name\":" + Json(a.Name) + "}", keep);
        }

        /// <summary>
        /// GET /api/added - what became of the photos added from the page. While the Paste-in question is open the
        /// file is set aside (not in the folder); once allowed it is back and joins the gallery; rejected ones never return.
        /// </summary>
        private void Added(Stream s, HttpReq r, bool keep)
        {
            StringBuilder sb = new StringBuilder("{\"items\":[");
            lock (scanLock)
            {
                for (int i = 0; i < arrivals.Count; i++)
                {
                    Arrival a = arrivals[i];
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"name\":").Append(Json(a.Name)).Append(",\"muse\":").Append(Json(a.Muse)).Append(",\"state\":\"").Append(a.State).Append("\",\"key\":\"").Append(a.Id >= 0 && a.Id < photos.Count ? photos[a.Id].Key : "").Append("\"}");
                }
            }
            sb.Append("]}");
            JsonReply(s, r, 200, sb.ToString(), keep);
        }

        private void CheckArrivals(object _)
        {
            if (closed) return;
            lock (scanLock)
            {
                if (arrivals.Count == 0) return;
                DateTime now = DateTime.UtcNow;
                bool changed = false;
                foreach (Arrival a in arrivals)
                {
                    bool there = File.Exists(a.Path);
                    if (a.State == "sent")
                    {
                        if (!there) { a.State = "waiting"; a.Changed = now; }
                        else if (now - a.At > TimeSpan.FromSeconds(OneLock.CopyPasteGuards ? 30 : 2) && !Held(a.Path)) changed |= Join(a);   // never set aside (no paste guard in 4.2): it is in
                    }
                    else if (a.State == "waiting")
                    {
                        if (there && !Held(a.Path)) changed |= Join(a);
                        else if (now - a.Changed > TimeSpan.FromMinutes(10)) a.State = "rejected";
                    }
                }
                if (changed) Rebuild();
                arrivals.RemoveAll(a => (a.State == "in" || a.State == "rejected") && now - a.At > TimeSpan.FromMinutes(15));
            }
        }
    }
}
