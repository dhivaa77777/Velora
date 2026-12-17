// Velora - Http.cs: the small HTTP/1.1 plumbing shared by the Velora server and the gallery (no HttpListener: it needs
// admin URL reservations; a raw loopback socket does not). Requests are read with hard limits; every reply carries the
// same strict security headers and "no-store", so the browser never keeps a copy of anything Velora shows.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace SecureFolder
{
    /// <summary>One HTTP request (headers + optional body).</summary>
    internal sealed class HttpReq
    {
        public string Method, Path, Query = "";
        public byte[] Body = new byte[0];
        public Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>True when it came from a phone over the encrypted phone door.</summary>
        public bool Remote;
        /// <summary>The address the request came in on, e.g. "https://10.243.118.228:8766" (phone door only).</summary>
        public string Self = "";
        /// <summary>The remembered phone that sent it (checked from its device cookie), or null.</summary>
        public string Device;
        /// <summary>6.8.9: the phone the long cookie names, even when it has a key and has not shown its proof (null = not a remembered phone).</summary>
        public string CookieDevice;
        /// <summary>6.8.11: the request came in through the HOME Wi-Fi door (core/HomeEngine.cs), not the phone-hotspot door.</summary>
        public bool HomeDoor;
        /// <summary>6.3 (Beam): a big body that is NOT read into memory - the handler reads it from here, straight to disk. Null for every other request.</summary>
        public BodyReader Stream;
    }

    /// <summary>6.3 (Beam): reads exactly Content-Length bytes of a request body from the connection, a piece at a time.</summary>
    internal sealed class BodyReader : Stream
    {
        private readonly Stream inner; private readonly long total; private long left;
        public BodyReader(Stream inner, long length) { this.inner = inner; total = length; left = length; }
        /// <summary>Bytes of the body not read yet.</summary>
        public long Left { get { return left; } }
        public override long Length { get { return total; } }
        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return false; } }
        public override long Position { get { return total - left; } set { throw new NotSupportedException(); } }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (left <= 0) return 0;
            int n = inner.Read(buffer, offset, (int)Math.Min(count, left));
            if (n > 0) left -= n;
            return n;
        }
        /// <summary>Reads and throws away what is left (a refused part: the phone then gets a clean answer). Stops quietly if the connection breaks.</summary>
        public void Drain()
        {
            byte[] b = new byte[64 * 1024];
            try { while (left > 0) { if (Read(b, 0, b.Length) <= 0) break; } } catch (System.Exception dx) { Diag.Note("Http", dx); }
        }
    }

    internal static class Http
    {
        public const int MaxHeader = 16384;

        /// <summary>Reads the request line + headers (at most 16 KB). Null = connection closed or malformed.</summary>
        public static HttpReq Read(Stream s)
        {
            byte[] buf = new byte[MaxHeader]; int len = 0;
            while (true)
            {
                if (len >= buf.Length) return null;
                int b = s.ReadByte();
                if (b < 0) return null;
                buf[len++] = (byte)b;
                if (len >= 4 && buf[len - 1] == '\n' && buf[len - 2] == '\r' && buf[len - 3] == '\n' && buf[len - 4] == '\r') break;
            }
            string[] lines = Encoding.ASCII.GetString(buf, 0, len).Split(new string[] { "\r\n" }, StringSplitOptions.None);
            string[] first = lines[0].Split(' ');
            if (first.Length < 3) return null;
            HttpReq r = new HttpReq();
            r.Method = first[0];
            string target = first[1];
            int q = target.IndexOf('?');
            r.Path = q >= 0 ? target.Substring(0, q) : target;
            if (q >= 0) r.Query = target.Substring(q + 1);
            for (int i = 1; i < lines.Length; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon > 0) r.Headers[lines[i].Substring(0, colon).Trim()] = lines[i].Substring(colon + 1).Trim();
            }
            return r;
        }

        /// <summary>Reads a Content-Length body of at most <paramref name="max"/> bytes (chunked bodies are refused).</summary>
        public static bool ReadBody(Stream s, HttpReq r, int max)
        {
            int len;
            string cl = Header(r, "Content-Length");
            if (cl.Length == 0) { if (Header(r, "Transfer-Encoding").Length > 0) return false; r.Body = new byte[0]; return true; }
            if (!int.TryParse(cl, out len) || len < 0 || len > max) return false;
            byte[] b = new byte[len]; int got = 0;
            while (got < len) { int n = s.Read(b, got, len - got); if (n <= 0) return false; got += n; }
            r.Body = b;
            return true;
        }

        /// <summary>6.3 (Beam): opens the body as a stream of exactly Content-Length bytes (at most <paramref name="max"/>) instead of reading it all. False = refuse the request.</summary>
        public static bool OpenStream(Stream s, HttpReq r, long max)
        {
            long len;
            if (Header(r, "Transfer-Encoding").Length > 0 || !long.TryParse(Header(r, "Content-Length"), out len) || len < 0 || len > max) return false;
            r.Stream = new BodyReader(s, len);
            return true;
        }

        public static string Header(HttpReq r, string name) { string v; return r.Headers.TryGetValue(name, out v) ? v : ""; }

        public static string Arg(HttpReq r, string name)
        {
            foreach (string kv in r.Query.Split('&'))
                if (kv.StartsWith(name + "=")) { try { return Uri.UnescapeDataString(kv.Substring(name.Length + 1).Replace('+', ' ')); } catch { return ""; } }
            return "";
        }

        /// <summary>
        /// A field of an application/x-www-form-urlencoded POST BODY. Used for secrets (a password typed on a phone): unlike the
        /// address, a body is never put in a history, a log line or a Referer.
        /// </summary>
        public static string BodyArg(HttpReq r, string name)
        {
            if (r.Body == null || r.Body.Length == 0 || r.Body.Length > 4096) return "";
            string text;
            try { text = Encoding.UTF8.GetString(r.Body); } catch { return ""; }
            foreach (string kv in text.Split('&'))
                if (kv.StartsWith(name + "=")) { try { return Uri.UnescapeDataString(kv.Substring(name.Length + 1).Replace('+', ' ')); } catch { return ""; } }
            return "";
        }

        public static string Cookie(HttpReq r, string name)
        {
            foreach (string part in Header(r, "Cookie").Split(';'))
            {
                string p = part.Trim();
                if (p.StartsWith(name + "=")) return p.Substring(name.Length + 1);
            }
            return "";
        }

        internal static byte[] HeadBytes(int code, string type, long length, bool keep, string[] extra)
        {
            StringBuilder h = new StringBuilder();
            h.Append("HTTP/1.1 ").Append(code).Append(' ').Append(Reason(code)).Append("\r\n");
            h.Append("Content-Type: ").Append(type).Append("\r\n");
            h.Append("Content-Length: ").Append(length).Append("\r\n");
            // never stored, unless a reply says otherwise (only Velora's font does)
            bool ownCache = false;
            if (extra != null) foreach (string x in extra) if (x.StartsWith("Cache-Control:", StringComparison.OrdinalIgnoreCase)) ownCache = true;
            if (!ownCache) h.Append("Cache-Control: no-store, max-age=0\r\nPragma: no-cache\r\n");
            h.Append("X-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nReferrer-Policy: no-referrer\r\n");
            h.Append("Cross-Origin-Resource-Policy: same-origin\r\nCross-Origin-Opener-Policy: same-origin\r\n");
            bool ownPolicy = false;                                                                      // 6.8.12: the phone's app page says camera=(self) itself (the scan box); every other reply keeps the camera off
            if (extra != null) foreach (string x in extra) if (x.StartsWith("Permissions-Policy:", StringComparison.OrdinalIgnoreCase)) ownPolicy = true;
            if (!ownPolicy) h.Append("Permissions-Policy: camera=(), microphone=(), geolocation=(), payment=(), usb=()\r\n");
            h.Append("Content-Security-Policy: default-src 'self'; img-src 'self' blob: data:; media-src 'self' blob:; style-src 'self' 'unsafe-inline'; script-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'; object-src 'none'; frame-src 'none'\r\n");
            if (extra != null) foreach (string x in extra) h.Append(x).Append("\r\n");
            h.Append(keep ? "Connection: keep-alive\r\n" : "Connection: close\r\n");
            h.Append("\r\n");
            return Encoding.ASCII.GetBytes(h.ToString());
        }

        public static void Send(Stream s, HttpReq r, int code, string type, byte[] body, bool keep, string[] extra)
        {
            byte[] head = HeadBytes(code, type, body.Length, keep, extra);
            s.Write(head, 0, head.Length);
            if (r == null || r.Method != "HEAD") { if (body.Length > 0) s.Write(body, 0, body.Length); }
            s.Flush();
        }

        /// <summary>
        /// Sends a file from disk in pieces (a song is some megabytes), answering a Range request ("bytes=a-b", "bytes=a-", "bytes=-n") with 206 so
        /// a player can start at once and jump about; a Range that cannot be met gets 416. Several ranges are not supported (the whole file is sent).
        /// The caller has already decided that this file may be sent.
        /// </summary>
        public static void SendFile(Stream s, HttpReq r, string path, string type, bool keep)
        {
            long total;
            FileStream fs;
            try { fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); total = fs.Length; }
            catch { JsonReply(s, r, 404, "{\"error\":\"not found\"}", keep); return; }
            using (fs)
            {
                long from = 0, to = total - 1; int code = 200;
                string range = Header(r, "Range");
                if (range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase) && range.IndexOf(',') < 0)
                {
                    string spec = range.Substring(6).Trim(); int dash = spec.IndexOf('-'); long a, b; bool ok = false;
                    if (dash >= 0)
                    {
                        string sa = spec.Substring(0, dash).Trim(), sb = spec.Substring(dash + 1).Trim();
                        if (sa.Length == 0 && long.TryParse(sb, out b) && b > 0) { a = Math.Max(0, total - b); from = a; to = total - 1; ok = true; }
                        else if (long.TryParse(sa, out a) && a >= 0) { from = a; to = sb.Length == 0 ? total - 1 : (long.TryParse(sb, out b) ? Math.Min(b, total - 1) : -1); ok = to >= from; }
                    }
                    if (!ok || from >= total)
                    {
                        byte[] h416 = HeadBytes(416, "text/plain", 0, keep, new string[] { "Content-Range: bytes */" + total, "Accept-Ranges: bytes" });
                        s.Write(h416, 0, h416.Length); s.Flush(); return;
                    }
                    code = 206;
                }
                long len = to - from + 1;
                List<string> extra = new List<string> { "Accept-Ranges: bytes" };
                if (code == 206) extra.Add("Content-Range: bytes " + from + "-" + to + "/" + total);
                byte[] head = HeadBytes(code, type, len, keep, extra.ToArray());
                s.Write(head, 0, head.Length);
                if (r != null && r.Method == "HEAD") { s.Flush(); return; }
                byte[] buf = new byte[64 * 1024];
                fs.Seek(from, SeekOrigin.Begin);
                long left = len;
                while (left > 0)
                {
                    int n = fs.Read(buf, 0, (int)Math.Min(buf.Length, left));
                    if (n <= 0) break;
                    s.Write(buf, 0, n); left -= n;
                }
                s.Flush();
            }
        }

        public static void JsonReply(Stream s, HttpReq r, int code, string json, bool keep)
        {
            Send(s, r, code, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json), keep, null);
        }

        public static string Reason(int code)
        {
            switch (code)
            {
                case 410: return "Gone"; case 411: return "Length Required"; case 422: return "Unprocessable Entity"; case 423: return "Locked"; case 499: return "Client Closed"; case 500: return "Internal Server Error"; case 507: return "Insufficient Storage";
                case 200: return "OK"; case 202: return "Accepted"; case 206: return "Partial Content"; case 416: return "Range Not Satisfiable"; case 303: return "See Other"; case 400: return "Bad Request";
                case 401: return "Unauthorized"; case 403: return "Forbidden"; case 404: return "Not Found"; case 405: return "Method Not Allowed";
                case 409: return "Conflict"; case 413: return "Payload Too Large"; case 421: return "Misdirected Request"; case 429: return "Too Many Requests";
                case 503: return "Service Unavailable";
                default: return "Error";
            }
        }

        public static string Hex(byte[] b)
        {
            StringBuilder sb = new StringBuilder(b.Length * 2);
            foreach (byte x in b) sb.Append(x.ToString("x2"));
            return sb.ToString();
        }

        public static string RandomHex(int bytes)
        {
            byte[] b = new byte[bytes];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
            return Hex(b);
        }

        /// <summary>A JSON string literal; also escapes &lt; &gt; &amp; so it is safe inside HTML.</summary>
        public static string Json(string s)
        {
            if (s == null) return "null";
            StringBuilder sb = new StringBuilder("\"");
            foreach (char ch in s)
            {
                if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
                else if (ch < 0x20 || ch == '<' || ch == '>' || ch == '&' || ch == (char)0x2028 || ch == (char)0x2029) sb.Append("\\u").Append(((int)ch).ToString("x4"));
                else sb.Append(ch);
            }
            return sb.Append('"').ToString();
        }

        /// <summary>Constant-time comparison of two secrets.</summary>
        public static bool SameSecret(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length || a.Length == 0) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        /// <summary>A stable, non-revealing id for a protected folder (the same across restarts; the path cannot be read back).</summary>
        public static string FolderId(string folderPath)
        {
            using (SHA256 h = SHA256.Create())
                return Hex(h.ComputeHash(Encoding.UTF8.GetBytes("velora-folder:" + Path.GetFullPath(folderPath).TrimEnd('\\').ToLowerInvariant()))).Substring(0, 16);
        }
    }
}
