// Velora - tests/core/LocalOnlyTests.cs: the LOCAL ONLY policy (docs/PRIVACY.md), checked in the code itself, so a
// later change that would send anything off this laptop (or off the phone) fails the tests.
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SecureFolder;

namespace VeloraTests
{
    public static class LocalOnlyTests
    {
        private static string Repo { get { return Path.GetFullPath(Path.Combine(Runner.SourceDir, "..", "..")); } }

        public static void Test_WebApp_HasNoOutsideAddress()
        {
            // every page, script, style and the manifest: no http(s):// or //host address except the SVG name tag
            Regex url = new Regex(@"(https?:)?//[a-z0-9.-]+\.[a-z]{2,}", RegexOptions.IgnoreCase);
            string[] files = Directory.GetFiles(Path.Combine(Repo, "app"), "*", SearchOption.AllDirectories)
                .Where(f => new[] { ".js", ".html", ".css", ".webmanifest", ".svg" }.Contains(Path.GetExtension(f).ToLowerInvariant())).ToArray();
            Runner.True(files.Length > 30, "app files found (" + files.Length + ")");
            foreach (string f in files)
                foreach (Match m in url.Matches(File.ReadAllText(f)))
                {
                    string v = m.Value.ToLowerInvariant();
                    if (v.EndsWith("www.w3.org")) continue;                                    // xmlns="http://www.w3.org/2000/svg": a name, not a request
                    if (Regex.IsMatch(m.Value, @"^//[a-z0-9.-]+\.[a-z]{2,}$", RegexOptions.IgnoreCase) && Path.GetExtension(f) == ".js") continue;   // a // comment
                    throw new Exception("outside address in " + f.Substring(Repo.Length) + ": " + m.Value);
                }
        }

        public static void Test_Fetches_AreSameOriginOnly()
        {
            foreach (string f in Directory.GetFiles(Path.Combine(Repo, "app"), "*.js", SearchOption.AllDirectories))
            {
                string s = File.ReadAllText(f);
                foreach (Match m in Regex.Matches(s, @"(?<!\w)fetch\(\s*([^,)]+)"))     // 5.0: the word fetch( only (the Image Hub's prefetch() is not a request)
                {
                    string arg = m.Groups[1].Value.Trim();
                    Runner.True(arg.StartsWith("'/") || arg.StartsWith("path") || arg.StartsWith("e.request"), "fetch to a relative Velora address only: " + Path.GetFileName(f) + " -> " + arg);
                }
                foreach (string banned in new[] { "sendBeacon", "new WebSocket", "XMLHttpRequest", "navigator.share", "EventSource(" })
                    Runner.True(!s.Contains(banned), banned + " is not used (" + Path.GetFileName(f) + ")");
            }
        }

        public static void Test_Engine_MakesNoOutgoingConnections()
        {
            // the C# engine only ever LISTENS (127.0.0.1, and the phone door on Private networks); it never connects out
            foreach (string f in Directory.GetFiles(Path.Combine(Repo, "core"), "*.cs"))
            {
                string s = File.ReadAllText(f);
                foreach (string banned in new[] { "WebClient", "HttpClient", "WebRequest", "new TcpClient(", "UdpClient", "Dns.GetHost", "SmtpClient", "FtpWebRequest", ".ConnectAsync(" })
                    Runner.True(!s.Contains(banned), banned + " must not appear in " + Path.GetFileName(f));
                foreach (Match m in Regex.Matches(s, @"new TcpListener\(([^,]+),"))
                {
                    string a = m.Groups[1].Value.Trim();
                    Runner.True(a == "IPAddress.Loopback" || (Path.GetFileName(f) == "PhoneServer.cs" && a == "IPAddress.Parse(a)") || (Path.GetFileName(f) == "HomeEngine.cs" && a == "IPAddress.Parse(want)")      /* 6.8.11: the home Wi-Fi door listens on the ONE marked home address (never "all addresses") */, "listens only on this PC (or the Private-network phone door): " + Path.GetFileName(f) + " " + a);
                }
            }
        }

        public static void Test_EveryReply_TellsTheBrowser_SelfOnly()
        {
            using (MemoryStream ms = new MemoryStream())
            {
                Http.Send(ms, null, 200, "text/html", new byte[0], false, null);
                string head = System.Text.Encoding.ASCII.GetString(ms.ToArray());
                foreach (string must in new[] { "default-src 'self'", "connect-src 'self'", "script-src 'self'", "frame-ancestors 'none'", "form-action 'none'", "Referrer-Policy: no-referrer", "Cache-Control: no-store" })
                    Runner.True(head.Contains(must), "every reply says: " + must);
            }
            string all = string.Join("\n", Directory.GetFiles(Path.Combine(Repo, "core"), "*.cs").Select(File.ReadAllText));
            Runner.Equal(1, Regex.Matches(all, "\"HTTP/1\\.1 ").Count, "exactly one place writes replies (so none can skip those rules)");
        }

        public static void Test_Window_BackgroundServicesOff()
        {
            foreach (string flag in new[] { "--disable-background-networking", "--disable-component-update", "--disable-sync", "--disable-domain-reliability", "--disable-client-side-phishing-detection", "--no-pings", "--metrics-recording-only", "--disable-breakpad", "msSmartScreenProtection" })
                Runner.True(AppWindow.LocalOnlyArguments.Contains(flag), "window: " + flag);
            Runner.True(Agent.EdgeAppArgs("http://127.0.0.1:8765/enter?t=x", @"C:\p").Contains("--disable-background-networking"), "the fallback window gets the same");
            string src = File.ReadAllText(Path.Combine(Repo, "core", "AppWindow.cs"));
            foreach (string must in new[] { "IsReputationCheckingRequired = false", "AllowSingleSignOnUsingOSPrimaryAccount = false", "IsCustomCrashReportingEnabled = true", "AddWebResourceRequestedFilter(\"*\"", "AreBrowserExtensionsEnabled = false" })
                Runner.True(src.Contains(must), "window: " + must);
        }

        public static void Test_CollegeNetwork_IsNeverUsed()
        {
            // 4.5.1: a blocked network (under any name) gets no phone door; a phone hotspot still does.
            // 5.0.5: the words come from blocked-words.txt in the program folder, not from the code
            NetGuard.UseWords("examplecollege", "excol", "# a comment", "x");
            try
            {
                foreach (string bad in new[] { "examplecollege.edu", "ExampleCollege.EDU", "ExCol-Guest", "EXCOL WiFi", "campus.example.edu", "hostel.excol.in" })
                    Runner.True(NetGuard.NameIsBlocked(bad, null), "blocked: " + bad);
                foreach (string good in new[] { "Pixel 8 hotspot", "iPhone", "Home-5G", "DESKTOP-ABC 1234", "" })
                    Runner.True(!NetGuard.NameIsBlocked(good, null), "allowed: " + good);
                Runner.True(NetGuard.BuiltInWords.Length == 2, "comments and one-letter words are left out of the list");
            }
            finally { NetGuard.UseWords(); }
            Runner.True(NetGuard.NameIsBlocked("lab.example.edu", null) && !NetGuard.NameIsBlocked("ExCol-Guest", null), "no words: only .edu names");
            Runner.True(NetGuard.NameIsBlocked("My Hostel", new System.Collections.Generic.List<string> { "hostel" }), "the owner's own list works");
            Runner.True(!NetGuard.NameIsBlocked("Pixel", new System.Collections.Generic.List<string> { "10.0.0.1" }), "an address in the list is not a name word");
            string ps = File.ReadAllText(Path.Combine(Repo, "core", "PhoneServer.cs"));
            Runner.True(ps.Contains("NetGuard.IsBlocked("), "the phone door asks NetGuard for every network");
            foreach (string flag in new[] { "--host-resolver-rules=", "EXCLUDE 127.0.0.1", "--force-webrtc-ip-handling-policy=disable_non_proxied_udp", "--disable-quic" })
                Runner.True(AppWindow.LocalOnlyArguments.Contains(flag), "window sends nothing to any network: " + flag);
        }

        public static void Test_PhoneTitle_AndAddresses_CarryNoNames()
        {
            string router = File.ReadAllText(Path.Combine(Repo, "app", "js", "core", "router.js"));
            Runner.True(router.Contains("location.protocol === 'https:' ? 'Velora'"), "on the phone the title is always just Velora");
            foreach (string f in Directory.GetFiles(Path.Combine(Repo, "app", "js", "gallery"), "*.js"))
            {
                string s = File.ReadAllText(f);
                Runner.True(!Regex.IsMatch(s, @"'#/gallery/(muse|reel)/' \+ (enc|encodeURIComponent)\((m|p|prev|next)\.(name|muse)\)"), "no person's name in a gallery address: " + Path.GetFileName(f));
            }
        }
    }
}
