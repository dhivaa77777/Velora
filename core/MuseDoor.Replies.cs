// SecureFolder - MuseDoor.Replies.cs
// Part of class MuseDoor (split from MuseDoor.cs for readability): replies - original files, page files, the "locked" page, and sending. 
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
        /// <summary>
        /// GET /o/&lt;n&gt; - the original photo file, unchanged (full resolution, full quality), when the browser can show it
        /// (JPEG, PNG, GIF, WebP, BMP - recognised by its content, so a WebP named ".jpg" works too). HEIC and TIFF, which
        /// browsers cannot show, get the full-quality 2560 px copy instead. Never cached by the browser (no-store).
        /// </summary>
        private void Original(Stream s, HttpReq r, bool keep)
        {
            // Velora: HEIC / TIFF get a FULL-RESOLUTION near-lossless copy (no size cap), kept in .velora so it is made once
            int id; Photo p = Find(r.Path.Substring(3), out id);
            if (p == null) { NotFound(s, r, keep); return; }
            // 6.0 (WP-54): a JPEG / PNG / GIF / WebP / BMP is streamed from the file in pieces (no whole file in memory; a range can be asked for);
            // only the first bytes are read here to see what it is
            byte[] data; string type;
            try
            {
                byte[] head = new byte[16]; int got;
                using (FileStream fs = new FileStream(p.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) got = fs.Read(head, 0, 16);
                if (got >= 12) { byte[] h12 = new byte[got]; Array.Copy(head, h12, got); type = Sniff(h12); } else type = null;
            }
            catch { NotFound(s, r, keep); return; }
            if (type != null) { Http.SendFile(s, r, p.Path, type, keep); return; }
            {
                data = Copy(id, p, Math.Max(p.W, p.H), out type);
                if (data == null) { NotFound(s, r, keep); return; }
            }
            Send(s, r, 200, type, data, keep, null);
        }

        private static string Sniff(byte[] b)
        {
            if (b.Length < 12) return null;
            if (b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "image/jpeg";
            if (b[0] == 0x89 && b[1] == 'P' && b[2] == 'N' && b[3] == 'G') return "image/png";
            if (b[0] == 'G' && b[1] == 'I' && b[2] == 'F') return "image/gif";
            if (b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P') return "image/webp";
            if (b[0] == 'B' && b[1] == 'M') return "image/bmp";
            return null;
        }
        private void Touch() { Touch(false); }
        private void Touch(bool fromPhone) { long now = DateTime.UtcNow.Ticks; Interlocked.Exchange(ref lastSeenTicks, now); if (fromPhone) Interlocked.Exchange(ref phoneSeenTicks, now); }

        private void NotFound(Stream s, HttpReq r, bool keep) { Send(s, r, 404, "text/plain", Encoding.UTF8.GetBytes("Not found"), keep, null); }

        private void App(Stream s, HttpReq r, string name, bool keep)
        {
            // only the Muse page files: lower-case names, at most two folders deep (css/, js/, js/views/), known types, no ".."
            if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"^[a-z0-9-]+(/[a-z0-9-]+){0,2}\.(html|css|js|svg|png|webmanifest)$")) { NotFound(s, r, keep); return; }
            string path = Path.GetFullPath(Path.Combine(appDir, name.Replace('/', '\\')));
            if (!path.StartsWith(Path.GetFullPath(appDir).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) { NotFound(s, r, keep); return; }
            string ext = Path.GetExtension(name).ToLowerInvariant();
            string type = ext == ".html" ? "text/html; charset=utf-8" : ext == ".css" ? "text/css; charset=utf-8" : ext == ".js" ? "text/javascript; charset=utf-8"
                : ext == ".svg" ? "image/svg+xml" : ext == ".png" ? "image/png" : ext == ".webmanifest" ? "application/manifest+json" : null;
            if (type == null) { NotFound(s, r, keep); return; }
            Send(s, r, 200, type, File.ReadAllBytes(path), keep, null);
        }

        private static byte[] Page(string title, string text)
        {
            return Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'><title>Muse - locked</title>"
                + "<body style=\"margin:0;min-height:100vh;display:grid;place-items:center;background:#08070d;color:#f5f2fb;font:15px 'Segoe UI Variable Text','Segoe UI',system-ui,sans-serif;text-align:center\">"
                + "<div><div style='font-size:44px'>&#128274;</div><h1 style=\"font:300 34px Bahnschrift,sans-serif;letter-spacing:.08em;text-transform:uppercase;margin:10px 0\">" + title + "</h1><p style='color:#a8a0bd'>" + text + "</p></div>");
        }

        private void Send(Stream s, HttpReq r, int code, string type, byte[] body, bool keep, string[] extra) { Http.Send(s, r, code, type, body, keep, extra); }
    }
}
