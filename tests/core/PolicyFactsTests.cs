// Velora 7.0.0 - tests/core/PolicyFactsTests.cs: the policy's EXACT NUMBERS and the whole-app security rules added with them (S11, P11).
// The numbers come from the constants the program really uses (AppPolicy.Facts); the policy document prints them between two markers (tools/make-policy-pdf.ps1 refreshes
// them) and the PDF prints the same table. Here: the document's table is exactly the code's, the figures that are words (AES-256, DPAPI ...) really are in the code, every
// door listens on one named address and checks its requests, and no person's name is kept in the browser's storage.
using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using SecureFolder;

namespace VeloraTests
{
    public static class PolicyFactsTests
    {
        private static string Repo { get { return Path.GetFullPath(Path.Combine(Runner.SourceDir, "..", "..")); } }
        private static string Read(string rel) { return File.ReadAllText(Path.Combine(Repo, rel.Replace('/', Path.DirectorySeparatorChar))); }
        private static string Code(string rel) { return Regex.Replace(Read(rel), @"(?<![:""'\\])//[^\r\n]*|/\*.*?\*/", "", RegexOptions.Singleline); }

        public static void Test_PolicyFacts_AreInTheDocumentExactlyAsTheCodeSaysThem()
        {
            string md = Read("docs/VELORA-POLICY.md").Replace("\r\n", "\n");
            Match m = Regex.Match(md, @"<!-- facts:start -->\n(.*?)\n<!-- facts:end -->", RegexOptions.Singleline);
            Runner.True(m.Success, "the policy document has its numbers section");
            Runner.Equal(AppPolicy.FactsMarkdown().TrimEnd(), m.Groups[1].Value.TrimEnd(), "the document's table is what the code says now (run tools\\make-policy-pdf.ps1)");
            Runner.True(AppPolicy.Facts().Count >= 15, "the table is detailed: " + AppPolicy.Facts().Count + " exact figures");
            foreach (string[] f in AppPolicy.Facts()) Runner.True(f[0].Length > 0 && f[1].Length > 0 && f[2].Length > 8 && File.Exists(Path.Combine(Repo, f[3].Replace('/', Path.DirectorySeparatorChar))), "a figure with its place in the code: " + f[1] + " -> " + f[3]);
            Runner.True(Read("tools/policy-pdf/policy.html").Contains("P.facts") && AppPolicy.Json(true).Contains("\"facts\":["), "the PDF prints the same table");
        }

        public static void Test_PolicyFacts_TheFiguresThatAreWords_ReallyAreInTheCode()
        {
            string crypto = Code("core/Crypto.cs");
            Runner.True(crypto.Contains("aes.KeySize = 256") && crypto.Contains("CipherMode.CBC") && crypto.Contains("HMACSHA256") && crypto.Contains("GenerateIV") && crypto.Contains("DataProtectionScope.LocalMachine") && crypto.Contains("SHA256"), "AES-256-CBC + HMAC-SHA256 with a fresh IV, DPAPI for this machine, PBKDF2-SHA256");
            Runner.True(Regex.IsMatch(crypto, @"FixedTimeEquals\(expected,") && crypto.IndexOf("FixedTimeEquals(expected,", StringComparison.Ordinal) < crypto.IndexOf("aes.Key = encKey; aes.IV = Slice(sealedData", StringComparison.Ordinal), "the check is made before anything is decrypted");
            Runner.True(HelperService.PasswordRules("short1") != null && HelperService.PasswordRules("abcdefghi") != null && HelperService.PasswordRules("12345678") != null && HelperService.PasswordRules("abcdefg1") == null, "a new password: 8+ characters, letters and numbers");
            Runner.True(PeopleInfo.Types.Length == 10, "ten People-info column types");
            string tm = Read("app/js/lib/terramath.js");
            Runner.True(Regex.IsMatch(tm, @"grand:\s*\{[^}]*max:\s*120") && Regex.IsMatch(tm, @"compact:\s*\{[^}]*max:\s*200"), "Terra: Grand 120, Compact 200");
            Runner.True(HomeEngine.Tls13Only == (System.Security.Authentication.SslProtocols)12288, "the home door is TLS 1.3 only");
        }

        public static void Test_PolicyFacts_EveryListenerBindsOneNamedAddress_AndChecksHostAndOrigin()
        {
            foreach (string f in Directory.GetFiles(Path.Combine(Repo, "core"), "*.cs"))
            {
                string c = Regex.Replace(File.ReadAllText(f), @"(?<![:""'\\])//[^\r\n]*|/\*.*?\*/", "", RegexOptions.Singleline), n = Path.GetFileName(f);
                Runner.True(!Regex.IsMatch(c, @"IPAddress\.(Any|IPv6Any)\b") && !Regex.IsMatch(c, @"new\s+TcpListener\(\s*(IPAddress\.Any|0)"), n + " listens on no wildcard address");
                foreach (Match m in Regex.Matches(c, @"new\s+TcpListener\(([^,]+),"))
                    Runner.True(m.Groups[1].Value.Contains("IPAddress.Loopback") || m.Groups[1].Value.Contains("IPAddress.Parse"), n + ": a listener is made for one named address: " + m.Groups[1].Value.Trim());
            }
            string srv = Code("core/Server.cs"), door = Code("core/MuseDoor.Http.cs");
            Runner.True(srv.Contains("IPAddress.Loopback"), "Velora's window listens on this PC's loopback");
            Runner.True(srv.Contains("HostOk(r)") && srv.Contains("SameOrigin(r)") && srv.Contains("\"X-Velora\""), "the window checks Host, origin and Velora's header");
            Runner.True(door.Contains("HostOk(r)") && door.Contains("SameOrigin(r)") && (door.Contains("\"X-Muse\"") || door.Contains("\"X-Velora\"")) && door.Contains("Authorized(r)"), "the gallery door checks Host, origin, header and the session before a change");
            string he = Code("core/HomeEngine.cs"), ps = Code("core/PhoneServer.cs");
            Runner.True(he.Contains("IPAddress.Parse(want)") && ps.Contains("IPAddress.Parse(a)"), "the home door and the hotspot door bind the one address they were given");
        }

        public static void Test_PolicyFacts_NoPersonNameInBrowserStorage()
        {
            string bd = Code("app/js/gallery/birthday.js"), pe = Code("app/js/gallery/people.js");
            Runner.True(bd.Contains("'velora.birthday.seen.' + ref(name)") && !Regex.IsMatch(bd, @"velora\.birthday\.seen\.'\s*\+\s*name"), "what a birthday card remembers is kept under a code, not a name");
            Runner.True(pe.Contains("localStorage.removeItem('velora.birthdays')") && pe.Contains("delete old[w]"), "an old list of birthdays kept in the browser is emptied once its birthdays are in the folder");
            foreach (string f in Directory.GetFiles(Path.Combine(Repo, "app", "js"), "*.js", SearchOption.AllDirectories))
            {
                string c = Regex.Replace(File.ReadAllText(f), @"(?<![:'""\\])//[^\r\n]*|/\*.*?\*/", "", RegexOptions.Singleline);
                Runner.True(!Regex.IsMatch(c, @"(local|session)Storage\.setItem\([^,)]*\+\s*(name|m\.name|muse\.name|who|person)\b"), Path.GetFileName(f) + " keeps nothing in the browser's storage under a person's name");
            }
        }
    }
}
