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

    public sealed class ActivityEntry
    {
        public string Kind, Text, Detail, When, Folder;
        public long? T;         // epoch milliseconds, when known (otherwise show When as-is)
    }

    /// <summary>A folder's sealed activity log, read after its Open password - same shape as app/js/views/activity.js.</summary>
    public sealed class ActivityResult
    {
        public bool Ok;
        public string Message;              // set when Ok is false
        public List<ActivityEntry> Entries = new List<ActivityEntry>();
        public string Integrity;            // "OK" or a reason it is not
        public string Why;
        public string Watch;                // a key for GetActivityLiveAsync, while watching stays worthwhile (~10 min)
    }

    /// <summary>A plain call (enable a toggle, remove a phone, ...) that Velora refused - its "error" message,
    /// same as app/js/core/api.js's ApiError.</summary>
    public sealed class ApiException : Exception
    {
        public ApiException(string message) : base(message) { }
    }

    public sealed class PairedPhone
    {
        public string Id, Name, Via;
        public bool App, Typing, ConnectedNow;
        public long Added, Seen;
    }

    public sealed class LaptopHotspot
    {
        public bool Capable, Running, On;
        public string Address, Name, Password, Why;
    }

    /// <summary>Everything the Devices page shows - same shape as GET /api/v1/phone (app/js/views/devices.js's "p").</summary>
    public sealed class PhoneState
    {
        public bool Enabled;
        public string Why;
        public List<string> Addresses = new List<string>();        // this PC reachable on its phone's hotspot
        public string HomeAddress;                                  // set when a network here is marked "home" (null otherwise)
        public List<string> PublicNets = new List<string>();        // network names Windows calls Public (phone door stays shut)
        public bool Reconnect;
        public List<PairedPhone> Phones = new List<PairedPhone>();
        public List<string> Shared = new List<string>();            // folder ids shown on phones
        public List<string> Trusted = new List<string>();           // hotspot names marked Private by themselves
        public LaptopHotspot Laptop;                                 // null where this PC cannot make its own hotspot
    }

    public sealed class PairResult
    {
        public string Url, Number, Address, Name;
    }

    public sealed class AgentInfo
    {
        public string Id, Name, What;
        public bool On;
    }

    public sealed class AgentNoticeButton
    {
        public string Id, Label;
    }

    /// <summary>Something one agent wants to say, with its own buttons (a button whose id starts with "#" is a page
    /// to go to, not something to send back to Velora - app/js/core/agents.js's press()).</summary>
    public sealed class AgentNotice
    {
        public string Agent, Id, Text, Detail;
        public List<AgentNoticeButton> Buttons = new List<AgentNoticeButton>();
    }

    public sealed class AgentsResult
    {
        public List<AgentInfo> Agents = new List<AgentInfo>();
        public List<AgentNotice> Notices = new List<AgentNotice>();
    }

    /// <summary>GET /api/v1/master - whether Velora's own (optional, separate from any folder's) master password is
    /// set. Changing it still only happens in Velora's own native window (kind=master).</summary>
    public sealed class MasterState
    {
        public bool Ok, Set, Locked, HelperAvailable = true;
        public int Folders;
    }

    public sealed class DoctorFact
    {
        public string Status, Text;        // Status: "ok" | "warn" | "bad"
    }

    public sealed class DoctorReport
    {
        public bool Ok;
        public string At;
        public List<DoctorFact> Facts = new List<DoctorFact>();
    }

    public sealed class HomeNetwork
    {
        public string Name, Kind, AuthText, RouterEnd, Subnet, State, Text, Notice;
        public bool CanMark, CanPrivate;
    }

    public sealed class MarkedHomeNetwork
    {
        public string Id, Name, RouterEnd, Subnet;
        public bool Here, Expired;
        public int DaysLeft;
    }

    public sealed class HomeNetworkState
    {
        public bool Ok;
        public List<HomeNetwork> Nets = new List<HomeNetwork>();
        public List<MarkedHomeNetwork> Marked = new List<MarkedHomeNetwork>();
        public bool Notice;
    }

    public sealed class NetworkNow
    {
        public string Name, Kind, By;      // By: "built-in" | "owner" | "learned" when Blocked
        public bool Marked, Blocked;
    }

    public sealed class BlockedEntry
    {
        public string Id, Label, Kind;
    }

    public sealed class RejectorState
    {
        public bool Ok;
        public List<NetworkNow> Now = new List<NetworkNow>();
        public List<BlockedEntry> Entries = new List<BlockedEntry>();
        public bool Only;
        public int Builtin, Learned;
    }

    public sealed class BeamFile
    {
        public int I;
        public string Name, State, Saved, Folder, Err;
        public long Size, Have;
        public bool Dup;
    }

    /// <summary>One Beam transfer, in either direction - app/js/views/beam.js's "b".</summary>
    public sealed class BeamBatch
    {
        public string Id, State, Dir, Device, Msg;         // Dir: "up" (to this PC) | "down" (from this PC)
        public int FilesTotal, FilesDone, Pos, Cur;
        public long Bytes, Total, Finished, Created;
        public double Speed, Eta;
        public List<BeamFile> Files = new List<BeamFile>();
    }

    public sealed class BeamWifi
    {
        public string Adapter, Band;
        public int Rate, Signal;
    }

    public sealed class BeamHeldFile
    {
        public string Name;
        public long Size;
    }

    public sealed class BeamStatus
    {
        public bool Ok, Enabled, Gentle;
        public string Inbox;
        public BeamWifi Wifi;
        public List<BeamWifi> Wifis = new List<BeamWifi>();
        public List<BeamBatch> Batches = new List<BeamBatch>();
        public List<BeamHeldFile> Held = new List<BeamHeldFile>();
    }

    public sealed class BeamHistoryItem
    {
        public long At, Size;
        public string Dir, Name, Device, Result;
        public double Speed;
    }

    public sealed class BeamHistory
    {
        public bool Ok;
        public List<BeamHistoryItem> Items = new List<BeamHistoryItem>();
    }

    public sealed class BeamSpeedResult
    {
        public double Down, Up;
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

        private sealed class HttpJsonResult
        {
            public HttpStatusCode Status;
            public Dictionary<string, object> Body;
        }

        private async Task<HttpJsonResult> PostJsonFullAsync(string path, string query)
        {
            HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, path + "?" + query);
            req.Headers.Add("Origin", baseUrl);
            HttpResponseMessage resp = await http.SendAsync(req);
            string text = await resp.Content.ReadAsStringAsync();
            return new HttpJsonResult { Status = resp.StatusCode, Body = Json.ParseObject(text) };
        }

        private async Task<Dictionary<string, object>> PostJsonAsync(string path, string query)
        {
            HttpJsonResult r = await PostJsonFullAsync(path, query);
            return r.Body;
        }

        /// <summary>A plain POST with no prompt/polling involved (a toggle, a remove, ...) - throws ApiException with
        /// Velora's own message when it refuses, same as app/js/core/api.js's post().</summary>
        private async Task<Dictionary<string, object>> PostOrThrowAsync(string path, string query)
        {
            HttpJsonResult r = await PostJsonFullAsync(path, query);
            int code = (int)r.Status;
            if (code < 200 || code >= 300) throw new ApiException(Json.Str(r.Body, "error", "Something went wrong (" + code + ")."));
            return r.Body;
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

        /// <summary>Asks Velora something in a native window and waits for the answer (app/js/core/api.js's ask(),
        /// minus the session kind, which EnsureSessionAsync handles on its own because it also needs the "enter"
        /// link). Shared by every other kind: open, master, home-mark, rejector-unblock, activity, ...</summary>
        private async Task<PromptAnswer> AskAsync(string kind, string extraQuery)
        {
            string q = "kind=" + kind + (string.IsNullOrEmpty(extraQuery) ? "" : "&" + extraQuery);
            Dictionary<string, object> first = await PostJsonAsync("api/v1/prompts", q);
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

        /// <summary>Asks Velora to open a folder: its own native Open-password window appears on the laptop (the
        /// password is typed there, never in this app), and this waits for the result.</summary>
        public Task<PromptAnswer> OpenFolderAsync(string folderId)
        {
            return AskAsync("open", "folder=" + Uri.EscapeDataString(folderId));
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

        /// <summary>Reads a folder's sealed activity log. Same as opening it: Velora's own native password window
        /// appears if the folder is not open yet (app/js/views/activity.js's "read" + kind=activity).</summary>
        public async Task<ActivityResult> AskActivityAsync(string folderId)
        {
            Dictionary<string, object> first = await PostJsonAsync("api/v1/prompts", "kind=activity&folder=" + Uri.EscapeDataString(folderId));
            string id = Json.Str(first, "id", null);
            if (id == null) return new ActivityResult { Ok = false, Message = Json.Str(first, "error", "Velora did not answer.") };

            for (int i = 0; i < 60; i++)
            {
                Dictionary<string, object> ans = await GetJsonAsync("api/v1/prompts/" + id + "?wait=25");
                string state = Json.Str(ans, "state", "error");
                if (state == "waiting") continue;
                if (state == "allowed")
                {
                    object dataObj;
                    Dictionary<string, object> data = ans.TryGetValue("data", out dataObj) ? Json.Obj(dataObj) : null;
                    return ParseActivity(data);
                }
                return new ActivityResult
                {
                    Ok = false,
                    Message = state == "refused" ? "You did not finish the password window." : Json.Str(ans, "message", state)
                };
            }
            return new ActivityResult { Ok = false, Message = "No answer." };
        }

        /// <summary>New entries written since the last read, while the folder's own Activity page is open (the same
        /// 10-minute watch the web page polls every 3 seconds). Returns null once the watch key has lapsed.</summary>
        public async Task<ActivityResult> GetActivityLiveAsync(string watchKey)
        {
            HttpJsonResult r = await PostJsonFullAsync("api/v1/activity/live", "k=" + Uri.EscapeDataString(watchKey));
            if (r.Status == HttpStatusCode.Gone) return null;        // 410: Velora stopped keeping this watch open
            return ParseActivity(r.Body);
        }

        /// <summary>Where Velora can be seen by phones, and which phones are paired (app/js/views/devices.js's "p").
        /// Null means phone access is not available at all right now (an older Velora, or it is off at the OS level).</summary>
        public async Task<PhoneState> GetPhoneStateAsync()
        {
            Dictionary<string, object> p = await GetJsonAsync("api/v1/phone");
            if (p == null || p.Count == 0) return null;
            return ParsePhoneState(p);
        }

        internal static PhoneState ParsePhoneState(Dictionary<string, object> p)
        {
            PhoneState s = new PhoneState();
            s.Enabled = Json.Bool(p, "enabled", false);
            s.Why = Json.Str(p, "why", null);
            s.Reconnect = Json.Bool(p, "reconnect", false);
            foreach (object a in Json.Arr(p, "addresses")) if (a is string) s.Addresses.Add((string)a);
            foreach (object n in Json.Arr(p, "publicNets")) if (n is string) s.PublicNets.Add((string)n);
            foreach (object t in Json.Arr(p, "trusted")) if (t is string) s.Trusted.Add((string)t);
            foreach (object f in Json.Arr(p, "shared")) if (f is string) s.Shared.Add((string)f);
            foreach (object no in Json.Arr(p, "nets"))
            {
                Dictionary<string, object> n = Json.Obj(no);
                if (n != null && Json.Bool(n, "home", false)) s.HomeAddress = Json.Str(n, "address", null);
            }
            foreach (object po in Json.Arr(p, "phones"))
            {
                Dictionary<string, object> d = Json.Obj(po);
                if (d == null) continue;
                PairedPhone ph = new PairedPhone();
                ph.Id = Json.Str(d, "id", "");
                ph.Name = Json.Str(d, "name", "");
                ph.App = Json.Bool(d, "app", false);
                ph.Typing = Json.Bool(d, "typing", false);
                ph.Via = Json.Str(d, "via", null);
                object added, seen;
                ph.Added = (d.TryGetValue("added", out added) && added is double) ? Convert.ToInt64((double)added) : 0;
                ph.Seen = (d.TryGetValue("seen", out seen) && seen is double) ? Convert.ToInt64((double)seen) : 0;
                ph.ConnectedNow = ph.Seen > 0 && (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - ph.Seen) < 120000;
                s.Phones.Add(ph);
            }
            Dictionary<string, object> lap = p.ContainsKey("laptop") ? Json.Obj(p["laptop"]) : null;
            if (lap != null && Json.Bool(lap, "capable", false))
            {
                s.Laptop = new LaptopHotspot
                {
                    Capable = true,
                    Running = Json.Bool(lap, "running", false),
                    On = Json.Bool(lap, "on", false),
                    Address = Json.Str(lap, "address", null),
                    Name = Json.Str(lap, "name", null),
                    Password = Json.Str(lap, "password", null),
                    Why = Json.Str(lap, "why", null)
                };
            }
            return s;
        }

        public Task SetPhoneEnabledAsync(bool on) { return PostOrThrowAsync("api/v1/phone/enable", "on=" + (on ? "1" : "0")); }
        public Task SetLaptopHotspotAsync(bool on) { return PostOrThrowAsync("api/v1/phone/laptop", "on=" + (on ? "1" : "0")); }
        public Task SetPhoneTypingAsync(string id, bool on) { return PostOrThrowAsync("api/v1/phone/typing", "id=" + Uri.EscapeDataString(id) + "&on=" + (on ? "1" : "0")); }
        public Task SetFolderSharedAsync(string folderId, bool on) { return PostOrThrowAsync("api/v1/phone/share", "id=" + Uri.EscapeDataString(folderId) + "&on=" + (on ? "1" : "0")); }
        public Task RemovePhoneAsync(string id) { return PostOrThrowAsync("api/v1/phone/remove", "id=" + Uri.EscapeDataString(id)); }
        public Task RemoveAllPhonesAsync() { return PostOrThrowAsync("api/v1/phone/removeall", ""); }
        public Task UntrustNetworkAsync(string name) { return PostOrThrowAsync("api/v1/phone/trust", "name=" + Uri.EscapeDataString(name) + "&on=0"); }

        public Task MakeNetworkPrivateAsync(string name, bool always)
        {
            string q = "name=" + Uri.EscapeDataString(name);
            if (always) q += "&always=1";
            return PostOrThrowAsync("api/v1/phone/private", q);
        }

        /// <summary>Starts adding (or reconnecting) a phone: Velora makes a one-time pairing link and a short number to
        /// check by eye. Scanning that link into a QR code for the phone's camera is not built yet (noted in the
        /// README, next to the GPU question) - for now the link is shown as plain text to type or send instead.</summary>
        public async Task<PairResult> StartPairAsync(bool reconnect)
        {
            string q = reconnect ? "reconnect=1" : "";
            Dictionary<string, object> r = await PostOrThrowAsync("api/v1/phone/pair", q);
            return new PairResult
            {
                Url = Json.Str(r, "url", ""),
                Number = Json.Str(r, "number", ""),
                Address = Json.Str(r, "address", null),
                Name = Json.Str(r, "name", null)
            };
        }

        /// <summary>Whether Velora's own master password is set (views/settings/master.js). It can never open a
        /// folder; it only confirms changes to Velora itself.</summary>
        public async Task<MasterState> GetMasterStateAsync()
        {
            return ParseMasterState(await GetJsonAsync("api/v1/master"));
        }

        internal static MasterState ParseMasterState(Dictionary<string, object> d)
        {
            if (d == null || d.Count == 0) return new MasterState { Ok = false };
            return new MasterState
            {
                Ok = true,
                Set = Json.Bool(d, "set", false),
                Folders = (int)Json.Num(d, "folders", 0),
                Locked = Json.Bool(d, "locked", false),
                HelperAvailable = !d.ContainsKey("helper") || Json.Bool(d, "helper", true)
            };
        }

        /// <summary>action is "set" (set or change it) or "clear" (remove it) - Velora's own native window asks for
        /// whichever password currently confirms changes (the master password, or any one folder's Open password).</summary>
        public Task<PromptAnswer> AskMasterAsync(string action)
        {
            return AskAsync("master", "action=" + Uri.EscapeDataString(action));
        }

        /// <summary>Velora Doctor: a quick look at Velora and this PC, with no file or folder names
        /// (views/settings/safety.js's doctorCard()).</summary>
        public async Task<DoctorReport> GetDoctorReportAsync()
        {
            return ParseDoctorReport(await GetJsonAsync("api/v1/doctor"));
        }

        internal static DoctorReport ParseDoctorReport(Dictionary<string, object> d)
        {
            DoctorReport r = new DoctorReport { Ok = d != null && d.Count > 0 };
            if (!r.Ok) return r;
            r.At = Json.Str(d, "at", "");
            foreach (object fo in Json.Arr(d, "facts"))
            {
                Dictionary<string, object> f = Json.Obj(fo);
                if (f == null) continue;
                r.Facts.Add(new DoctorFact { Status = Json.Str(f, "s", "ok"), Text = Json.Str(f, "t", "") });
            }
            return r;
        }

        /// <summary>Which network this PC is on could be your home, and which networks are already marked
        /// (views/settings/network.js's homeCard()). Judges only: nothing is opened, nothing sent.</summary>
        public async Task<HomeNetworkState> GetHomeNetworkAsync()
        {
            return ParseHomeNetworkState(await GetJsonAsync("api/v1/phone/home"));
        }

        internal static HomeNetworkState ParseHomeNetworkState(Dictionary<string, object> d)
        {
            HomeNetworkState s = new HomeNetworkState { Ok = d != null && d.Count > 0 };
            if (!s.Ok) return s;
            s.Notice = Json.Bool(d, "notice", false);
            foreach (object no in Json.Arr(d, "nets"))
            {
                Dictionary<string, object> n = Json.Obj(no);
                if (n == null) continue;
                s.Nets.Add(new HomeNetwork
                {
                    Name = Json.Str(n, "name", ""), Kind = Json.Str(n, "kind", ""), AuthText = Json.Str(n, "authText", null),
                    RouterEnd = Json.Str(n, "routerEnd", null), Subnet = Json.Str(n, "subnet", null), State = Json.Str(n, "state", ""),
                    Text = Json.Str(n, "text", ""), Notice = Json.Str(n, "notice", null),
                    CanMark = Json.Bool(n, "canMark", false), CanPrivate = Json.Bool(n, "canPrivate", false)
                });
            }
            foreach (object mo in Json.Arr(d, "marked"))
            {
                Dictionary<string, object> m = Json.Obj(mo);
                if (m == null) continue;
                s.Marked.Add(new MarkedHomeNetwork
                {
                    Id = Json.Str(m, "id", ""), Name = Json.Str(m, "name", ""), RouterEnd = Json.Str(m, "routerEnd", null), Subnet = Json.Str(m, "subnet", null),
                    Here = Json.Bool(m, "here", false), Expired = Json.Bool(m, "expired", false), DaysLeft = (int)Json.Num(m, "daysLeft", 0)
                });
            }
            return s;
        }

        public Task<PromptAnswer> AskHomeMarkAsync(string networkName) { return AskAsync("home-mark", "name=" + Uri.EscapeDataString(networkName)); }
        public Task ForgetHomeNetworkAsync(string id) { return PostOrThrowAsync("api/v1/phone/home/forget", "id=" + Uri.EscapeDataString(id)); }
        public Task SetHomeNoticeAsync(bool on) { return PostOrThrowAsync("api/v1/phone/home/notice", "on=" + (on ? "1" : "0")); }

        /// <summary>Networks Velora must never use (views/settings/network.js's card()) - a school, college, office or
        /// public network gets no phone door, no Beam and no phone gallery, and Velora sends nothing on it.</summary>
        public async Task<RejectorState> GetRejectorAsync()
        {
            return ParseRejectorState(await GetJsonAsync("api/v1/phone/rejector"));
        }

        internal static RejectorState ParseRejectorState(Dictionary<string, object> d)
        {
            RejectorState s = new RejectorState { Ok = d != null && d.Count > 0 };
            if (!s.Ok) return s;
            s.Only = Json.Bool(d, "only", false);
            s.Builtin = (int)Json.Num(d, "builtin", 0);
            s.Learned = (int)Json.Num(d, "learned", 0);
            foreach (object no in Json.Arr(d, "now"))
            {
                Dictionary<string, object> n = Json.Obj(no);
                if (n == null) continue;
                s.Now.Add(new NetworkNow { Name = Json.Str(n, "name", ""), Kind = Json.Str(n, "kind", ""), Marked = Json.Bool(n, "marked", false), Blocked = Json.Bool(n, "blocked", false), By = Json.Str(n, "by", null) });
            }
            foreach (object eo in Json.Arr(d, "entries"))
            {
                Dictionary<string, object> e = Json.Obj(eo);
                if (e == null) continue;
                s.Entries.Add(new BlockedEntry { Id = Json.Str(e, "id", ""), Label = Json.Str(e, "label", ""), Kind = Json.Str(e, "kind", "") });
            }
            return s;
        }

        public Task BlockNetworkAsync(string name) { return PostOrThrowAsync("api/v1/phone/rejector/block-net", "name=" + Uri.EscapeDataString(name)); }
        public Task BlockWordAsync(string word) { return PostOrThrowAsync("api/v1/phone/rejector/block-word", "word=" + Uri.EscapeDataString(word)); }
        public Task<PromptAnswer> AskUnblockAsync(string entryId) { return AskAsync("rejector-unblock", "entry=" + Uri.EscapeDataString(entryId)); }
        public Task SetRejectorOnlyAsync(bool on) { return PostOrThrowAsync("api/v1/phone/rejector/only", "on=" + (on ? "1" : "0")); }

        /// <summary>Beam's status: on/off, the Inbox, Wi-Fi band, every active transfer, and any held program file
        /// (app/js/core/beam.js's status()). The laptop side never chunks or hashes a file itself - sending FROM
        /// this PC still goes through Velora's own native file picker (kind=beam-pick); this app only watches and
        /// controls what Velora is already doing, the same as the web page does.</summary>
        public async Task<BeamStatus> GetBeamStatusAsync()
        {
            return ParseBeamStatus(await GetJsonAsync("api/v1/beam/status"));
        }

        internal static BeamStatus ParseBeamStatus(Dictionary<string, object> d)
        {
            BeamStatus s = new BeamStatus { Ok = d != null && d.Count > 0 };
            if (!s.Ok) return s;
            s.Enabled = Json.Bool(d, "enabled", false);
            s.Inbox = Json.Str(d, "inbox", null);
            s.Gentle = Json.Bool(d, "gentle", false);
            if (d.ContainsKey("wifi")) s.Wifi = ParseWifi(Json.Obj(d["wifi"]));
            foreach (object wo in Json.Arr(d, "wifis")) { BeamWifi w = ParseWifi(Json.Obj(wo)); if (w != null) s.Wifis.Add(w); }
            foreach (object bo in Json.Arr(d, "batches"))
            {
                Dictionary<string, object> b = Json.Obj(bo);
                if (b == null) continue;
                BeamBatch batch = new BeamBatch
                {
                    Id = Json.Str(b, "id", ""), State = Json.Str(b, "state", ""), Dir = Json.Str(b, "dir", ""),
                    Device = Json.Str(b, "device", null), Msg = Json.Str(b, "msg", null),
                    FilesTotal = (int)Json.Num(b, "filesTotal", 0), FilesDone = (int)Json.Num(b, "filesDone", 0),
                    Pos = (int)Json.Num(b, "pos", 0), Cur = (int)Json.Num(b, "cur", -1),
                    Bytes = (long)Json.Num(b, "bytes", 0), Total = (long)Json.Num(b, "total", 0),
                    Finished = (long)Json.Num(b, "finished", 0), Created = (long)Json.Num(b, "created", 0),
                    Speed = Json.Num(b, "speed", 0), Eta = Json.Num(b, "eta", -1)
                };
                foreach (object fo in Json.Arr(b, "files"))
                {
                    Dictionary<string, object> f = Json.Obj(fo);
                    if (f == null) continue;
                    batch.Files.Add(new BeamFile
                    {
                        I = (int)Json.Num(f, "i", 0), Name = Json.Str(f, "name", ""), State = Json.Str(f, "state", ""),
                        Saved = Json.Str(f, "saved", null), Folder = Json.Str(f, "folder", null), Err = Json.Str(f, "err", null),
                        Size = (long)Json.Num(f, "size", 0), Have = (long)Json.Num(f, "have", 0), Dup = Json.Bool(f, "dup", false)
                    });
                }
                s.Batches.Add(batch);
            }
            foreach (object ho in Json.Arr(d, "held"))
            {
                Dictionary<string, object> h = Json.Obj(ho);
                if (h == null) continue;
                s.Held.Add(new BeamHeldFile { Name = Json.Str(h, "name", ""), Size = (long)Json.Num(h, "size", 0) });
            }
            return s;
        }

        private static BeamWifi ParseWifi(Dictionary<string, object> w)
        {
            if (w == null) return null;
            return new BeamWifi { Adapter = Json.Str(w, "adapter", null), Band = Json.Str(w, "band", null), Rate = (int)Json.Num(w, "rate", 0), Signal = (int)Json.Num(w, "signal", 0) };
        }

        /// <summary>Choosing the Beam Inbox folder, choosing files to send to a phone, and opening the Inbox all
        /// happen in Velora's own native windows - this app never reads a file path or file bytes for Beam itself.</summary>
        public Task<PromptAnswer> AskBeamInboxAsync() { return AskAsync("beam-inbox", ""); }
        public Task<PromptAnswer> AskBeamPickAsync() { return AskAsync("beam-pick", ""); }
        public Task<PromptAnswer> AskBeamOpenAsync() { return AskAsync("beam-open", ""); }

        public Task SetBeamEnabledAsync(bool on) { return PostOrThrowAsync("api/v1/beam/settings", "on=" + (on ? "1" : "0")); }
        public Task PauseBeamAsync(string id) { return PostOrThrowAsync("api/v1/beam/pause", "b=" + Uri.EscapeDataString(id)); }
        public Task ResumeBeamAsync(string id) { return PostOrThrowAsync("api/v1/beam/resume", "b=" + Uri.EscapeDataString(id)); }
        public Task CancelBeamAsync(string id) { return PostOrThrowAsync("api/v1/beam/cancel", "b=" + Uri.EscapeDataString(id)); }
        public Task RunNextBeamAsync(string id) { return PostOrThrowAsync("api/v1/beam/run-next", "b=" + Uri.EscapeDataString(id)); }
        public Task ForgetBeamAsync(string id) { return PostOrThrowAsync("api/v1/beam/forget", "b=" + Uri.EscapeDataString(id)); }
        public Task ReleaseHeldAsync(string name) { return PostOrThrowAsync("api/v1/beam/release", "name=" + Uri.EscapeDataString(name)); }
        public Task DiscardHeldAsync(string name) { return PostOrThrowAsync("api/v1/beam/discard", "name=" + Uri.EscapeDataString(name)); }

        /// <summary>Everything that finished, newest first - stays on this laptop; the activity log only ever
        /// records counts, never names (app/js/views/beam.js's drawHistory()).</summary>
        public async Task<BeamHistory> GetBeamHistoryAsync()
        {
            return ParseBeamHistory(await GetJsonAsync("api/v1/beam/history"));
        }

        internal static BeamHistory ParseBeamHistory(Dictionary<string, object> d)
        {
            BeamHistory h = new BeamHistory { Ok = d != null && d.Count > 0 };
            if (!h.Ok) return h;
            foreach (object io in Json.Arr(d, "items"))
            {
                Dictionary<string, object> i = Json.Obj(io);
                if (i == null) continue;
                h.Items.Add(new BeamHistoryItem
                {
                    At = (long)Json.Num(i, "at", 0), Dir = Json.Str(i, "dir", ""), Name = Json.Str(i, "name", ""),
                    Device = Json.Str(i, "device", ""), Size = (long)Json.Num(i, "size", 0), Speed = Json.Num(i, "speed", 0),
                    Result = Json.Str(i, "result", "")
                });
            }
            return h;
        }

        public Task ClearBeamHistoryAsync() { return PostOrThrowAsync("api/v1/beam/clear-history", ""); }

        /// <summary>The link-speed check (Devices/Beam): downloads a throwaway 8 MB from Velora, uploads a
        /// throwaway 4 MB back, times both, and tells Velora the result. Nothing is saved anywhere on either side -
        /// same as app/js/core/beam.js's speedCheck().</summary>
        public async Task<BeamSpeedResult> RunBeamSpeedCheckAsync(Action<string> onStep)
        {
            if (onStep != null) onStep("Measuring the way from the laptop...");
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            HttpResponseMessage dr = await http.GetAsync("api/v1/beam/speed/down?n=8");
            if (!dr.IsSuccessStatusCode)
            {
                string body = await dr.Content.ReadAsStringAsync();
                Dictionary<string, object> d = Json.ParseObject(body);
                throw new ApiException(Json.Str(d, "error", "The check could not start."));
            }
            byte[] downBytes = await dr.Content.ReadAsByteArrayAsync();
            double downSeconds = sw.Elapsed.TotalSeconds;
            double down = (downBytes.Length / 1048576.0) / Math.Max(0.001, downSeconds);

            if (onStep != null) onStep("Measuring the way to the laptop...");
            byte[] upBytes = new byte[4 * 1048576];
            Random rnd = new Random();
            byte[] head = new byte[65536];
            rnd.NextBytes(head);
            Array.Copy(head, upBytes, head.Length);
            sw.Restart();
            HttpContent content = new ByteArrayContent(upBytes);
            content.Headers.Add("Content-Type", "application/octet-stream");
            HttpResponseMessage ur = await http.PostAsync("api/v1/beam/speed/up", content);
            double upSeconds = sw.Elapsed.TotalSeconds;
            if (!ur.IsSuccessStatusCode) throw new ApiException("The upload check failed.");
            double up = 4.0 / Math.Max(0.001, upSeconds);

            BeamSpeedResult result = new BeamSpeedResult { Down = down, Up = up };
            try { await PostOrThrowAsync("api/v1/beam/speed/result", "down=" + down.ToString("0.00") + "&up=" + up.ToString("0.00")); }
            catch (ApiException) { /* the numbers are still useful to show even if Velora could not log them */ }
            return result;
        }

        /// <summary>The agents (core/AgentBoard.cs), each with its own on/off switch, and anything one currently
        /// wants to say (app/js/core/agents.js's read()).</summary>
        public async Task<AgentsResult> GetAgentsAsync()
        {
            Dictionary<string, object> d = await GetJsonAsync("api/v1/agents");
            return ParseAgents(d);
        }

        public async Task<AgentsResult> SetAgentOnAsync(string id, bool on)
        {
            Dictionary<string, object> d = await PostOrThrowAsync("api/v1/agents/set", "id=" + Uri.EscapeDataString(id) + "&on=" + (on ? "1" : "0"));
            return ParseAgents(d);
        }

        /// <summary>Answers one of an agent's own notice buttons (never a "#..." page button - the page handles those
        /// itself without calling Velora).</summary>
        public async Task<AgentsResult> PressAgentButtonAsync(string agentId, string noticeId, string buttonId)
        {
            Dictionary<string, object> d = await PostOrThrowAsync("api/v1/agents/press",
                "id=" + Uri.EscapeDataString(agentId) + "&n=" + Uri.EscapeDataString(noticeId) + "&b=" + Uri.EscapeDataString(buttonId));
            return ParseAgents(d);
        }

        internal static AgentsResult ParseAgents(Dictionary<string, object> d)
        {
            AgentsResult r = new AgentsResult();
            if (d == null) return r;
            foreach (object ao in Json.Arr(d, "agents"))
            {
                Dictionary<string, object> a = Json.Obj(ao);
                if (a == null) continue;
                r.Agents.Add(new AgentInfo { Id = Json.Str(a, "id", ""), Name = Json.Str(a, "name", ""), What = Json.Str(a, "what", ""), On = Json.Bool(a, "on", false) });
            }
            foreach (object no in Json.Arr(d, "notices"))
            {
                Dictionary<string, object> n = Json.Obj(no);
                if (n == null) continue;
                AgentNotice notice = new AgentNotice { Agent = Json.Str(n, "agent", ""), Id = Json.Str(n, "id", ""), Text = Json.Str(n, "text", ""), Detail = Json.Str(n, "detail", null) };
                foreach (object bo in Json.Arr(n, "buttons"))
                {
                    Dictionary<string, object> b = Json.Obj(bo);
                    if (b == null) continue;
                    notice.Buttons.Add(new AgentNoticeButton { Id = Json.Str(b, "id", ""), Label = Json.Str(b, "label", "") });
                }
                r.Notices.Add(notice);
            }
            return r;
        }

        /// <summary>internal (not private) so native/tests/ActivityTests.cs can check it against real /api/library-style
        /// JSON without needing a live Velora to talk to.</summary>
        internal static ActivityResult ParseActivity(Dictionary<string, object> data)
        {
            ActivityResult r = new ActivityResult { Ok = true };
            if (data == null) return r;
            r.Integrity = Json.Str(data, "integrity", "OK");
            r.Why = Json.Str(data, "why", null);
            r.Watch = Json.Str(data, "watch", null);
            foreach (object eo in Json.Arr(data, "entries"))
            {
                Dictionary<string, object> e = Json.Obj(eo);
                if (e == null) continue;
                ActivityEntry en = new ActivityEntry();
                en.Kind = Json.Str(e, "kind", "");
                en.Text = Json.Str(e, "text", "");
                en.Detail = Json.Str(e, "detail", null);
                en.When = Json.Str(e, "when", null);
                en.Folder = Json.Str(e, "folder", null);
                object tv;
                en.T = (e.TryGetValue("t", out tv) && tv is double) ? (long?)Convert.ToInt64((double)tv) : null;
                r.Entries.Add(en);
            }
            return r;
        }
    }
}
