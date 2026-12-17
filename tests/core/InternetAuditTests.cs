// Velora 6.8.7 (step B of docs/HOME-WIFI-PLAN.md) - tests/core/InternetAuditTests.cs: "NOTHING GOES TO THE INTERNET", as scans that fail the moment a
// later change could reach outside. The audit itself (every place that could, and what stops it) is in docs/INTERNET-AUDIT.md.
// These add to LocalOnlyTests (which already scans the web app for outside addresses, the page's fetch calls, the engine's outgoing-connection
// words, the reply headers and the window's flags): here the scans are wider - every C# source, every installed script, the certificates,
// the window's navigation rule and the web app's quiet tricks (prefetch, ping, workers, refresh, pop-ups).
// Reads only the repository's own files and makes made-up certificates; sends nothing anywhere.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using SecureFolder;

namespace VeloraTests
{
    public static class InternetAuditTests
    {
        private static string Repo { get { return Path.GetFullPath(Path.Combine(Runner.SourceDir, "..", "..")); } }

        public static void Test_Core_HasNoCodeThatCanReachOut()
        {
            // the engine only LISTENS and answers; this list is wider than LocalOnlyTests' one (sockets, pings, name look-ups, client TLS, web sockets, proxies)
            string[] banned = { "System.Net.Http", "WebClient", "HttpClient", "WebRequest", "HttpWebRequest", "FtpWebRequest", "SmtpClient", "ClientWebSocket", "WebProxy", "ServicePointManager",
                                "AuthenticateAsClient", "new Socket(", "new Ping(", "NetworkInformation.Ping", "Dns.", "new TcpClient(", "UdpClient", ".ConnectAsync(", ".GetResponse(",
                                "DownloadString", "DownloadFile", "UploadData", "BitsTransfer", "new WebBrowser" };
            int files = 0;
            foreach (string f in Directory.GetFiles(Path.Combine(Repo, "core"), "*.cs"))
            {
                files++;
                string s = File.ReadAllText(f);
                foreach (string b in banned) Runner.True(!s.Contains(b), Path.GetFileName(f) + " must not contain " + b);
            }
            Runner.True(files > 50, "core files found (" + files + ")");
        }

        public static void Test_Core_AddressLiterals_AreLocalOrNames()
        {
            // every http(s):// written in the C# is this PC (127.0.0.1 / localhost), the start of an address built from the door's own private address,
            // or a name that is never fetched (Apple's profile header, in a profile Velora only SERVES; the W3C name tag)
            Regex url = new Regex(@"https?://[^\s""'<>)]*");
            List<string> bad = new List<string>();
            foreach (string f in Directory.GetFiles(Path.Combine(Repo, "core"), "*.cs"))
                foreach (Match m in url.Matches(File.ReadAllText(f)))
                {
                    string v = m.Value.ToLowerInvariant();
                    bool ok = v == "https://" || v == "http://" || v.StartsWith("http://127.0.0.1") || v.StartsWith("http://localhost")
                              || v.StartsWith("https://10.") || v.StartsWith("https://192.168.") || v.StartsWith("https://<laptop")
                              || v.StartsWith("http://www.apple.com/dtds/propertylist-1.0.dtd") || v.StartsWith("http://www.w3.org/");
                    if (!ok) bad.Add(Path.GetFileName(f) + ": " + m.Value);
                }
            Runner.True(bad.Count == 0, "an address that is not this PC or a private door address: " + string.Join("; ", bad.ToArray()));
        }

        public static void Test_Scripts_HaveNoNetworkCommands()
        {
            // the scripts that are installed or run by the owner (install, update, rollback, uninstall, go-back, Velora.ps1 ...) never download, ping or look up a name
            Regex banned = new Regex(@"Invoke-WebRequest|Invoke-RestMethod|\biwr\b|\birm\b|\bcurl\b|\bwget\b|Start-BitsTransfer|bitsadmin|urlcache|DownloadFile|DownloadString|Net\.WebClient|System\.Net\.Http|Test-NetConnection|Test-Connection|Resolve-DnsName|\bnslookup\b|\bping\b|\btracert\b|https?://", RegexOptions.IgnoreCase);
            List<string> files = Directory.GetFiles(Path.Combine(Repo, "scripts"), "*.ps1").ToList();
            files.AddRange(Directory.GetFiles(Repo, "*.cmd"));
            Runner.True(files.Count >= 8, "scripts found (" + files.Count + ")");
            foreach (string f in files)
            {
                string[] lines = File.ReadAllLines(f);
                for (int i = 0; i < lines.Length; i++)
                    Runner.True(!banned.IsMatch(lines[i]), Path.GetFileName(f) + " line " + (i + 1) + " reaches for the network: " + lines[i].Trim());
            }
        }

        public static void Test_Certificates_CanOnlyVouchForPrivateAddresses_AndCarryNoOutsideAddress()
        {
            PhoneAccess access = new PhoneAccess(Runner.NewFolder("audit-certs"));
            byte[] der = access.CaCertificate;
            using (X509Certificate2 ca = new X509Certificate2(der))
            {
                X509Extension nc = null;
                foreach (X509Extension e in ca.Extensions) if (e.Oid.Value == "2.5.29.30") nc = e;
                Runner.True(nc != null && nc.Critical, "the authority carries CRITICAL name constraints");
                byte[] raw = nc.RawData;
                Runner.Equal(3, Count(raw, new byte[] { 0x87, 0x08 }), "exactly three permitted address ranges (10/8, 172.16/12, 192.168/16)");
                Runner.True(Count(raw, new byte[] { 10, 0, 0, 0, 255, 0, 0, 0 }) == 1 && Count(raw, new byte[] { 172, 16, 0, 0, 255, 240, 0, 0 }) == 1 && Count(raw, new byte[] { 192, 168, 0, 0, 255, 255, 0, 0 }) == 1, "the three are the private ranges");
                Runner.True(Count(raw, new byte[] { 0x87, 0x20 }) == 1, "every IPv6 address is excluded");
                Runner.True(Count(raw, Encoding.ASCII.GetBytes("invalid")) == 1 && Count(raw, Encoding.ASCII.GetBytes(".com")) == 0, "the only name allowed is one that never exists");
                Runner.True(!Contains(der, "http"), "the authority names no web address (no revocation or issuer look-up)");
            }
            using (X509Certificate2 srv = access.ServerCertificate("10.1.2.3"))
            {
                foreach (X509Extension e in srv.Extensions)
                    Runner.True(e.Oid.Value != "1.3.6.1.5.5.7.1.1" && e.Oid.Value != "2.5.29.31" && e.Oid.Value != "1.3.6.1.5.5.7.48.1", "a door certificate has no issuer-info, revocation-list or OCSP address: " + e.Oid.Value);
                Runner.True(!Contains(srv.RawData, "http"), "a door certificate names no web address");
                Runner.True(srv.Subject.Contains("CN=10.1.2.3") && srv.NotAfter < DateTime.Now.AddDays(391), "it is for ONE address and 390 days");
            }
            string ps = File.ReadAllText(Path.Combine(Repo, "core", "PhoneServer.cs"));
            Runner.True(ps.Contains("b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168)"), "a door opens only on a private address");
            Runner.True(!ps.Contains("IPAddress.Any") && !ps.Contains("IPAddress.IPv6"), "never on 'every address'");
        }

        public static void Test_Window_RefusesEveryAddressThatIsNotVelorasOwn()
        {
            string w = File.ReadAllText(Path.Combine(Repo, "core", "AppWindow.cs"));
            Runner.True(w.Contains("web.NavigationStarting += (s, a) => { if (!Ours(a.Uri))") && w.Contains("web.FrameNavigationStarting += (s, a) => { if (!Ours(a.Uri))"), "navigation and frames outside Velora's own address are cancelled");
            Runner.True(w.Contains("web.NewWindowRequested += (s, a) => { a.Handled = true; }"), "no pop-up window is ever opened");
            Runner.True(Regex.IsMatch(w, @"bool Ours\(string uri\)\s*\{\s*return uri == origin \|\| uri\.StartsWith\(origin \+ ""/"", StringComparison\.Ordinal\);\s*\}"), "'ours' means exactly Velora's own origin (not a look-alike such as 127.0.0.1.example.com)");
            Runner.True(w.Contains("AddWebResourceRequestedFilter(\"*\", CoreWebView2WebResourceContext.All)"), "every request the page makes passes the window's own filter");
            Runner.True(AppWindow.LocalOnlyArguments.Contains("MAP * ~NOTFOUND , EXCLUDE 127.0.0.1 , EXCLUDE localhost"), "no name can be looked up at all, except this PC");
            foreach (string flag in new[] { "--disable-quic", "--force-webrtc-ip-handling-policy=disable_non_proxied_udp", "--no-pings", "--disable-background-networking", "--disable-component-update", "--disable-sync" })
                Runner.True(AppWindow.LocalOnlyArguments.Contains(flag), "window flag " + flag);
            string a = File.ReadAllText(Path.Combine(Repo, "core", "Agent.Velora.cs"));
            Runner.True(Regex.Matches(a, @"UseShellExecute = true").Count == 1 && a.Contains("string url = entry +"), "the one 'default browser' fallback opens only Velora's own entry address (built from the local entry)");
            Runner.True(File.ReadAllText(Path.Combine(Repo, "core", "Server.cs")).Contains("return \"http://127.0.0.1:\" + Port + \"/enter?t=\""), "and that entry address is this PC");
        }

        public static void Test_WebApp_HasNoQuietWaysOut()
        {
            // beyond LocalOnlyTests' scan of addresses and fetch calls: the small tricks that make a browser talk without a visible request
            Regex tricks = new Regex(@"rel\s*=\s*[""']?(preconnect|dns-prefetch|prefetch|prerender|preload)[^>]*href\s*=\s*[""']?(https?:)?//|http-equiv\s*=\s*[""']?refresh[""']?\s+content\s*=\s*[""'][^""']*url\s*=|\sping\s*=\s*[""']|importScripts\s*\(\s*[""']https?:|new\s+Worker\s*\(\s*[""']https?:|window\.open\s*\(|new\s+RTCPeerConnection|navigator\.sendBeacon|new\s+EventSource|new\s+WebSocket|<iframe[^>]+src\s*=\s*[""']https?:", RegexOptions.IgnoreCase);
            int files = 0;
            foreach (string f in Directory.GetFiles(Path.Combine(Repo, "app"), "*", SearchOption.AllDirectories))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext != ".js" && ext != ".html" && ext != ".css") continue;
                files++;
                Match m = tricks.Match(File.ReadAllText(f));
                Runner.True(!m.Success, Path.GetFileName(f) + " has a way out: " + m.Value);
            }
            Runner.True(files > 30, "app files found (" + files + ")");
            Runner.True(File.ReadAllText(Path.Combine(Repo, "app", "sw.js")).Contains("http-equiv=\"refresh\" content=\"6\""), "the one page refresh is the phone's 'not connected' page trying its OWN address again (no address inside it)");
            string sw = File.ReadAllText(Path.Combine(Repo, "app", "sw.js"));
            Runner.True(sw.Contains("new URL(e.request.url)") || sw.Contains("url.origin"), "the service worker looks at where a request goes");
            Runner.True(Regex.IsMatch(sw, @"origin\s*!==?\s*(self\.)?location\.origin|origin\s*===?\s*(self\.)?location\.origin"), "and answers only its own origin");
        }

        public static void Test_PolicyAndPrivacyText_StillSayNothingLeaves()
        {
            string p = File.ReadAllText(Path.Combine(Repo, "docs", "PRIVACY.md"));
            Runner.True(p.Contains("never sends anything"), "the privacy page still says Velora never sends anything off this laptop");
            Runner.True(File.Exists(Path.Combine(Repo, "docs", "INTERNET-AUDIT.md")), "the audit document is kept with the code");
            string audit = File.ReadAllText(Path.Combine(Repo, "docs", "INTERNET-AUDIT.md"));
            foreach (string must in new[] { "InternetAuditTests", "LocalOnlyTests", "firewall", "powershell.exe", "msedge" })
                Runner.True(audit.Contains(must), "the audit document names " + must);
        }

        private static int Count(byte[] hay, byte[] needle)
        {
            int n = 0;
            for (int i = 0; i + needle.Length <= hay.Length; i++)
            {
                bool same = true;
                for (int j = 0; j < needle.Length && same; j++) if (hay[i + j] != needle[j]) same = false;
                if (same) n++;
            }
            return n;
        }
        private static bool Contains(byte[] hay, string ascii) { return Count(hay, Encoding.ASCII.GetBytes(ascii)) > 0; }
    }
}
