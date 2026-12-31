// Velora (native) - VeloraClient.cs: the only place this app talks to Velora's existing local server
// (http://127.0.0.1:<port>/api/v1/...). Nothing here is new backend logic - every call is one the web page
// (app/js/core/api.js) already makes, read the same way: ask Velora in a native window, wait for the answer.
// Passwords are NEVER handled here - they are typed into Velora's own existing native window, exactly as they
// are for the web page and for a browser tab, per docs/VELORA-POLICY.md (S6, S9).
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace VeloraNative
{
    public sealed class FolderSummary
    {
        public string Id, Name, State;     // state: "open" | "locked" | "missing"
    }

    public sealed class PhotoEntry
    {
        public string Key, Color;
        public int W, H;
        public long Taken;
    }

    /// <summary>The result of asking Velora something in a native window (open, allow-this-window, ...).</summary>
    public sealed class PromptAnswer
    {
        public string State;               // waiting | allowed | refused | cancelled | error | busy | wrong | lockedout
        public string Message;
    }

    public sealed class VeloraClient : IDisposable
    {
        private readonly HttpClient http;
        private readonly string baseUrl;

        public VeloraClient(int port)
        {
            baseUrl = "http://127.0.0.1:" + port;
            HttpClientHandler handler = new HttpClientHandler();
            handler.CookieContainer = new CookieContainer();
            handler.UseCookies = true;
            handler.AllowAutoRedirect = true;
            http = new HttpClient(handler);
            http.BaseAddress = new Uri(baseUrl + "/");
            http.DefaultRequestHeaders.Add("X-Velora", "1");
            http.Timeout = TimeSpan.FromSeconds(30);
        }

        public void Dispose() { http.Dispose(); }

        /// <summary>ports.txt lives beside the installed program (Program Files\SecureFolder); no file there (a dev
        /// run, or an install from before 5.0.5) means the port every earlier Velora used: 8765.</summary>
        public static int DiscoverPort()
        {
            string[] roots = {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
            };
            foreach (string root in roots)
            {
                if (string.IsNullOrEmpty(root)) continue;
                string file = Path.Combine(root, "SecureFolder", "ports.txt");
                try
                {
                    if (!File.Exists(file)) continue;
                    int p = ReadAppPort(File.ReadAllLines(file));
                    if (p > 0) return p;
                }
                catch { /* unreadable: fall through to the default */ }
            }
            return 8765;
        }

        /// <summary>Reads an "app=N" line (1024-65535); anything missing or wrong falls back to 0 (caller uses the default).
        /// Pulled out as its own function so it can be tested without touching a real install.</summary>
        public static int ReadAppPort(string[] lines)
        {
            foreach (string raw in lines ?? new string[0])
            {
                string line = (raw ?? "").Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                if (line.Substring(0, eq).Trim().ToLowerInvariant() != "app") continue;
                int n;
                if (int.TryParse(line.Substring(eq + 1).Trim(), out n) && n >= 1024 && n <= 65535) return n;
            }
            return 0;
        }

        private async Task<Dictionary<string, object>> GetJsonAsync(string pathAndQuery)
        {
            HttpResponseMessage resp = await http.GetAsync(pathAndQuery);
            string text = await resp.Content.ReadAsStringAsync();
            return Json.ParseObject(text);
        }

        private async Task<Dictionary<string, object>> PostJsonAsync(string path, string query)
        {
            HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, path + "?" + query);
            req.Headers.Add("Origin", baseUrl);
            HttpResponseMessage resp = await http.SendAsync(req);
            string text = await resp.Content.ReadAsStringAsync();
            return Json.ParseObject(text);
        }

        /// <summary>True once this app already has, or has just been given, a session (the native "Allow this window?"
        /// question, exactly like a browser tab asks). onStatus reports progress in plain words for the window to show.</summary>
        public async Task<bool> EnsureSessionAsync(Action<string> onStatus)
        {
            Dictionary<string, object> hello = await GetJsonAsync("api/v1/hello");
            if (Json.Str(hello, "session", null) != null) return true;

            onStatus("Asking the laptop for permission to open Velora...");
            // a fresh prompt always comes back {"id":...,"state":"waiting"[,"secret":...]} - a problem (busy, too soon
            // again) is a different HTTP status with only {"error":...} and no "id", never a different "state" value
            Dictionary<string, object> first = await PostJsonAsync("api/v1/prompts", "kind=session");
            string id = Json.Str(first, "id", null);
            string secret = Json.Str(first, "secret", null);
            if (id == null) { onStatus(Json.Str(first, "error", "Velora did not answer.")); return false; }

            for (int i = 0; i < 60; i++)        // up to ~25 minutes, same patience as the web page
            {
                string q = "api/v1/prompts/" + id + "?wait=25" + (secret != null ? "&secret=" + Uri.EscapeDataString(secret) : "");
                Dictionary<string, object> ans = await GetJsonAsync(q);
                string state = Json.Str(ans, "state", "error");
                if (state == "waiting") continue;
                if (state == "allowed")
                {
                    string enter = Json.Str(ans, "enter", null);
                    if (enter == null) { onStatus("Velora said yes, but gave no way in."); return false; }
                    await http.GetAsync(enter);       // sets the session cookie
                    return true;
                }
                onStatus(state == "refused" ? "You said no to this window on the laptop." : "No answer from Velora.");
                return false;
            }
            onStatus("No answer from the laptop in time.");
            return false;
        }

        public async Task<List<FolderSummary>> GetFoldersAsync()
        {
            Dictionary<string, object> status = await GetJsonAsync("api/v1/status");
            Dictionary<string, object> host = Json.Obj(status.ContainsKey("host") ? status["host"] : null);
            List<FolderSummary> result = new List<FolderSummary>();
            foreach (object fo in Json.Arr(host, "folders"))
            {
                Dictionary<string, object> f = Json.Obj(fo);
                if (f == null) continue;
                FolderSummary s = new FolderSummary();
                s.Id = Json.Str(f, "id", "");
                s.Name = Json.Str(f, "name", "");
                s.State = Json.Str(f, "state", "locked");
                result.Add(s);
            }
            return result;
        }

        /// <summary>Asks Velora to open a folder: its own native Open-password window appears on the laptop (the
        /// password is typed there, never in this app), and this waits for the result.</summary>
        public async Task<PromptAnswer> OpenFolderAsync(string folderId)
        {
            // same shape as the session prompt above: success is always {"id":...,"state":"waiting"} - go straight to
            // polling; a problem (another question already open, folder missing...) has no "id", only {"error":...}
            Dictionary<string, object> first = await PostJsonAsync("api/v1/prompts", "kind=open&folder=" + Uri.EscapeDataString(folderId));
            string id = Json.Str(first, "id", null);
            if (id == null) return new PromptAnswer { State = "error", Message = Json.Str(first, "error", "Velora did not answer.") };

            for (int i = 0; i < 60; i++)
            {
                Dictionary<string, object> ans = await GetJsonAsync("api/v1/prompts/" + id + "?wait=25");
                string state = Json.Str(ans, "state", "error");
                if (state == "waiting") continue;
                return new PromptAnswer { State = state, Message = Json.Str(ans, "message", "") };
            }
            return new PromptAnswer { State = "cancelled", Message = "No answer." };
        }

/// <summary>The open folder's photo list (the same /api/library the gallery page reads). Just after a folder opens,
        /// Velora is still scanning its files - /api/library answers {"loading":true,...} until that finishes, so this
        /// polls (the same waiting the web page's own code does) instead of reading an empty list too early.</summary>
        public async Task<List<PhotoEntry>> GetLibraryAsync(Action<string> onStatus)
        {
            Dictionary<string, object> lib = null;
            for (int i = 0; i < 60; i++)        // up to a minute of scanning (a huge folder) - plenty for milestone 1
            {
                lib = await GetJsonAsync("api/library");
                if (!Json.Bool(lib, "loading", false)) break;
                object scanned;
                lib.TryGetValue("scanned", out scanned);
                onStatus("Still reading the folder's photos" + (scanned != null ? " (" + Convert.ToInt32((double)scanned) + " found so far)" : "") + "...");
                await Task.Delay(500);
            }
            List<PhotoEntry> result = new List<PhotoEntry>();
            foreach (object museObj in Json.Arr(lib, "muses"))
            {
                Dictionary<string, object> muse = Json.Obj(museObj);
                if (muse == null) continue;
                foreach (object photoObj in Json.Arr(muse, "photos"))
                {
                    List<object> arr = photoObj as List<object>;
                    if (arr == null || arr.Count < 5) continue;
                    PhotoEntry p = new PhotoEntry();
                    p.Key = (string)arr[0];
                    p.W = Convert.ToInt32((double)arr[1]);
                    p.H = Convert.ToInt32((double)arr[2]);
                    p.Taken = Convert.ToInt64((double)arr[3]);
                    p.Color = arr[4] as string;
                    result.Add(p);
                }
            }
            return result;
        }

        /// <summary>One photo's bytes at a given size: 't' thumbnail, 'g' grid, 'm' medium, 'l' large, 'o' original.</summary>
        public async Task<byte[]> GetImageAsync(string key, char size)
        {
            HttpResponseMessage resp = await http.GetAsync(size + "/" + key);
            if (!resp.IsSuccessStatusCode) return null;
            return await resp.Content.ReadAsByteArrayAsync();
        }
    }
}
