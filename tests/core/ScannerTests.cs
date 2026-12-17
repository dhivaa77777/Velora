// Velora 6.8.12 - tests/core/ScannerTests.cs: the phone's "Scan a Velora code" box (step G of docs/HOME-WIFI-PLAN.md, section 6b), checked in the code itself.
// The camera is used to READ a code and for nothing else: no picture is saved, shown back, recorded or sent; the camera light is on only while the box is
// open (60 seconds at the most); only a Velora pairing link is ever opened, after the address was shown. The reading itself (many made-up pictures, turned,
// tilted, grainy, damaged) and every link rule are in tests/ui/tools.mjs (plain node, no browser). Reads only the repository's own files.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using SecureFolder;

namespace VeloraTests
{
    public static class ScannerTests
    {
        private static string Repo { get { return Path.GetFullPath(Path.Combine(Runner.SourceDir, "..", "..")); } }
        private static string Js(string rel) { return File.ReadAllText(Path.Combine(Repo, "app", "js", rel.Replace('/', Path.DirectorySeparatorChar))); }
        private static string Code(string rel) { return Regex.Replace(Js(rel), @"(?<![:'""\\])//[^\r\n]*|/\*.*?\*/", "", RegexOptions.Singleline); }     // the code, not the comments

        public static void Test_Scanner_TheCameraOnlyReadsCodes_NothingIsSavedShownBackOrSent()
        {
            // the camera is asked for in ONE place in the whole app
            int users = 0;
            foreach (string f in Directory.GetFiles(Path.Combine(Repo, "app"), "*.js", SearchOption.AllDirectories))
            {
                string c = File.ReadAllText(f);
                if (c.Contains("getUserMedia")) { users++; Runner.True(Path.GetFileName(f) == "scanner.js", "only scanner.js may use the camera, not " + Path.GetFileName(f)); }
                Runner.True(!Regex.IsMatch(c, @"capture\s*=\s*[""'](environment|user)?[""']") && !Regex.IsMatch(c, @"setAttribute\(\s*[""']capture"), Path.GetFileName(f) + " must not use a capture input");
            }
            Runner.Equal(1, users, "exactly one file asks for the camera");
            // the files of the scanner never make a picture into a file, a link, a recording or a message, and never keep one
            string[] banned = { "toDataURL", "toBlob", "convertToBlob", "MediaRecorder", "ImageCapture", "takePhoto", "createObjectURL", "captureStream", "FileReader", "XMLHttpRequest", "sendBeacon", "WebSocket", "indexedDB", "sessionStorage", "navigator.share", "download", "Capture", "Record", "Take a photo" };
            foreach (string f in new[] { "core/scanner.js", "lib/qrread.js", "lib/veloralink.js" })
            {
                string c = Code(f);
                foreach (string b in banned) Runner.True(!c.Contains(b), f + " must not contain " + b);
                Runner.True(!Regex.IsMatch(c, @"(?<![\w.])fetch\("), f + " sends nothing");
                Runner.True(!c.Contains("localStorage"), f + " stores nothing");
                Runner.True(!c.Contains("data:image"), f + " makes no picture address");
            }
            string s = Code("core/scanner.js");
            Runner.True(s.Contains("audio: false"), "no microphone");
            Runner.True(Regex.IsMatch(s, @"getTracks\(\)\.forEach\(t => t\.stop\(\)\)") && s.Contains("video.srcObject = null"), "switching off ends every camera track and lets go of the stream");
            Runner.True(s.Contains("canvas.width = 0") && s.Contains("canvas = null"), "the last frame is dropped");
            Runner.True(s.Contains("LIFE_MS = 60000") && s.Contains("setTimeout(() =>") && s.Contains("fail('The camera was switched off after a minute"), "the camera is never on longer than a minute");
            Runner.True(s.Contains("visibilitychange") && s.Contains("pagehide") && s.Contains("document.hidden"), "it goes off when the page leaves the screen");
            Runner.True(s.Contains("function found(text) {\n    stopCamera();") || Regex.IsMatch(s, @"function found\(text\) \{\s*stopCamera\(\);"), "the camera goes off the moment ANY code is read");
            Runner.True(s.Contains("if (!box.isConnected) close()"), "and when the page replaces the box");
            // the camera is switched off in every reply, except the phone's own app page (which needs it for the scan box)
            string head = System.Text.Encoding.ASCII.GetString(Http.HeadBytes(200, "text/plain", 0, false, null));
            Runner.True(head.Contains("Permissions-Policy: camera=(), microphone=()"), "every ordinary reply keeps the camera off");
            string srv = File.ReadAllText(Path.Combine(Repo, "core", "Server.cs"));
            Runner.True(srv.Contains("if (r.Remote && name == \"index.html\") extra = new[] { \"Permissions-Policy: camera=(self), microphone=(), geolocation=(), payment=(), usb=()\" };"), "only the phone's app page may use the camera (own address only; no microphone, no location)");
            Runner.True(System.Text.RegularExpressions.Regex.Matches(srv, "camera=\\(self\\)").Count == 1, "in exactly one place");
            // there is no capture button: every button the box has is Close, Connect, Scan again or Try the camera again
            int buttons = Regex.Matches(s, @"h\('button").Count, named = Regex.Matches(s, @"'(Close|Connect|Scan again|Try the camera again)'\)").Count;
            Runner.True(buttons >= 4 && buttons == named, "every button is one of the four plain ones (" + buttons + " buttons, " + named + " named so)");
        }

        public static void Test_Scanner_OnlyAVeloraLinkIsOpened_AfterTheAddressWasShown()
        {
            string l = Js("lib/veloralink.js"), s = Code("core/scanner.js");
            Runner.True(l.Contains(@"^https:\/\/") && l.Contains(@"\/pair\?c=([0-9a-f]{32})") && l.Contains("privateV4") && l.Contains("port < 1024 || port > 65535"), "the link rule: https, a private address, a port, Velora's own path, a 32-letter code");
            Runner.True(l.Contains("String(+p) !== p"), "no leading zeros in the address");
            Runner.True(l.Contains("url: 'https://' + host + ':' + port + '/pair?c='"), "the address that is opened is built again from the checked parts");
            Runner.True(Regex.Matches(s, @"location\.").Count == 1 && s.Contains("location.assign(v.link.url)"), "the only place the scanner navigates is the checked link");
            Runner.True(s.Contains("Connect to ") && s.Contains("data-scan-host") && s.Contains("data-scan-go"), "the address is shown first and the owner presses Connect");
            Runner.True(s.IndexOf("v.velora") < s.IndexOf("location.assign"), "a code that is not a Velora link never reaches the navigation");
            Runner.True(s.Contains("This is not a Velora code."), "any other code: 'This is not a Velora code.'");
            // the pairing itself still needs the laptop's Yes and the matching numbers (nothing in the scanner decides anything)
            string p = File.ReadAllText(Path.Combine(Repo, "core", "Phone.cs"));
            Runner.True(p.Contains("Confirm") && p.Contains("pairMatch"), "the laptop still asks and the numbers still must match");
        }

        public static void Test_PhoneConnectScreen_PlacesStayOnThePhone_AndTriesAreSlowAndPolite()
        {
            string c = Js("views/connect.js"), m = Js("main.js"), p = Code("core/places.js"), sw = File.ReadAllText(Path.Combine(Repo, "app", "sw.js"));
            Runner.True(c.Contains("SCHEDULE = [5, 15, 60]"), "5 s, 15 s, then every 60 s");
            Runner.True(m.Contains("[5, 15, 60][Math.min(misses, 2)]") && m.Contains("document.hidden") && m.Contains("visibilitychange"), "the page tries slowly and not while the screen is off");
            Runner.True(m.Contains("misses = 0;"), "a connection starts the slow tries from the beginning");
            Runner.True(c.Contains("Not connected to your laptop") && c.Contains("Try again") && c.Contains("Scan a Velora code") && c.Contains("Places this phone knows"), "the screen says why, offers Try again, the scanner and the places");
            Runner.True(p.Contains("localStorage.getItem(KEY)") && p.Contains("velora.places") && p.Contains("privateV4") && !Regex.IsMatch(p, @"(?<![\w.])fetch\("), "the places are kept on the phone, and each is checked again before it is a link");
            Runner.True(p.Contains("get('/api/v1/places')"), "they come from the laptop, for this phone only");
            // the service worker keeps every file the screen needs, so it opens with no laptop at all
            foreach (string f in new[] { "/app/js/views/connect.js", "/app/js/core/scanner.js", "/app/js/core/places.js", "/app/js/lib/qrread.js", "/app/js/lib/veloralink.js", "/app/css/connect.css" })
                Runner.True(sw.Contains("'" + f + "'"), "sw.js keeps " + f);
            Runner.True(File.ReadAllText(Path.Combine(Repo, "app", "index.html")).Contains("/app/css/connect.css"), "index.html links connect.css");
        }
    }
}
