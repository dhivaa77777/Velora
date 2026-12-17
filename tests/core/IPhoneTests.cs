// Velora - tests/core/IPhoneTests.cs (6.7): what an iPhone is given to trust.
// Policy rule H4: the profile an iPhone installs holds ONE certificate payload - the same public certificate Android gets - and nothing
// else: no private key, no VPN / proxy / Wi-Fi / restriction payload, nothing that can switch an iPhone setting. Made-up data only
// (a throwaway folder under %TEMP%\velora-tests); no phone, no network.
using System;
using System.Collections.Generic;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using SecureFolder;

namespace VeloraTests
{
    public static class IPhoneTests
    {
        public static void Test_IPhone_Profile_IsOnlyTheCertificate_AndNothingElse()
        {
            PhoneAccess a = new PhoneAccess(Runner.NewFolder("iphone-profile"));
            byte[] der = a.CaCertificate, profile = a.CaProfile();
            string text = new UTF8Encoding(false).GetString(profile);

            Runner.True(text.StartsWith("<?xml") && text.Contains("<plist version=\"1.0\">") && text.TrimEnd().EndsWith("</plist>"), "a property list");

            // every payload type that appears anywhere: the profile itself ("Configuration") and ONE certificate payload
            List<string> types = new List<string>();
            foreach (Match m in Regex.Matches(text, @"<key>PayloadType</key>\s*<string>([^<]*)</string>")) types.Add(m.Groups[1].Value);
            types.Sort(StringComparer.Ordinal);
            Runner.Equal("Configuration,com.apple.security.root", string.Join(",", types.ToArray()), "the payload types");

            // the certificate inside is the public certificate: the same bytes Android gets, with no private key
            Match d = Regex.Match(text, @"<key>PayloadContent</key>\s*<data>\s*([^<]*?)\s*</data>");
            Runner.True(d.Success, "the certificate payload carries the certificate");
            byte[] inside = Convert.FromBase64String(Regex.Replace(d.Groups[1].Value, @"\s", ""));
            Runner.True(Convert.ToBase64String(inside) == Convert.ToBase64String(der), "the profile carries the same certificate as /ca.crt");
            X509Certificate2 cert = new X509Certificate2(inside);
            Runner.True(!cert.HasPrivateKey, "no private key is in the certificate");
            Runner.True(text.IndexOf("PRIVATE KEY", StringComparison.OrdinalIgnoreCase) < 0, "the words PRIVATE KEY are nowhere in the profile");

            // the limits stay on the certificate: it can vouch only for private addresses (name constraints, critical)
            bool limited = false;
            foreach (X509Extension e in cert.Extensions) if (e.Oid.Value == "2.5.29.30" && e.Critical) limited = true;
            Runner.True(limited, "the certificate keeps its critical name constraints (private addresses only)");

            // nothing here can lock the owner in or hide itself
            Runner.True(Regex.IsMatch(text, @"<key>PayloadRemovalDisallowed</key>\s*<false/>"), "the profile can be removed at any time");
            foreach (string bad in new[] { "com.apple.vpn", "proxy", "wifi", "restrictions", "dnsSettings", "webClip", "PayloadScope", "PasswordPolicy" })
                Runner.True(text.IndexOf(bad, StringComparison.OrdinalIgnoreCase) < 0, "no '" + bad + "' anywhere in the profile");

            // the same certificate always gives the same profile, so installing it again replaces it instead of piling up
            Runner.True(Convert.ToBase64String(a.CaProfile()) == Convert.ToBase64String(profile), "the same certificate gives the same profile");
            int ids = 0;
            foreach (Match u in Regex.Matches(text, @"<key>PayloadUUID</key>\s*<string>([^<]*)</string>")) { Guid g; Runner.True(Guid.TryParse(u.Groups[1].Value, out g), "a real UUID: " + u.Groups[1].Value); ids++; }
            Runner.Equal(2, ids, "two payload ids (the profile and its certificate)");
        }

        /// <summary>Policy H6: one phone engine; the only per-phone thing on the server is the certificate table, and Android's row is what it always was.</summary>
        public static void Test_PhoneCerts_EveryKindOfPhoneHasItsOffer_AndAndroidIsUnchanged()
        {
            PhoneAccess a = new PhoneAccess(Runner.NewFolder("phone-certs"));
            byte[] der = a.CaCertificate;

            PhoneCertOffer droid = PhoneCerts.For("/ca.crt");
            Runner.True(droid != null && droid.Platform == "android", "Android has its offer");
            Runner.Equal("application/x-x509-ca-cert", droid.ContentType, "Android's content type is what it always was");
            Runner.Equal(1, droid.Headers.Length, "Android gets exactly one extra header");
            Runner.Equal("Content-Disposition: attachment; filename=\"Velora-Muse.crt\"", droid.Headers[0], "Android still gets a download named Velora-Muse.crt");
            Runner.True(Convert.ToBase64String(droid.Body(a)) == Convert.ToBase64String(der), "Android gets the public certificate itself");

            PhoneCertOffer crt = PhoneCerts.For("/ca-ios.crt"), prof = PhoneCerts.For("/ca.mobileconfig");
            Runner.True(crt != null && prof != null && crt.Platform == "ios" && prof.Platform == "ios", "an iPhone has the plain file and the profile");
            foreach (string h in crt.Headers) Runner.True(!h.StartsWith("Content-Disposition: attachment"), "the iPhone file is not forced to download (that would save it to Files)");
            Runner.Equal("application/x-apple-aspen-config", prof.ContentType, "the profile has Apple's type");
            Runner.True(Convert.ToBase64String(crt.Body(a)) == Convert.ToBase64String(der), "the iPhone file is the same certificate");

            List<string> paths = new List<string>();
            foreach (PhoneCertOffer o in PhoneCerts.All)
            {
                Runner.True(!paths.Contains(o.Path), "no path twice: " + o.Path); paths.Add(o.Path);
                Runner.True(o.Body(a).Length > 300, o.Path + " has a body");
                if (o.ContentType == "application/x-x509-ca-cert") Runner.True(!new X509Certificate2(o.Body(a)).HasPrivateKey, o.Path + " carries no private key");
            }
            Runner.True(PhoneCerts.For("/ca.pfx") == null && PhoneCerts.For("/ca.key") == null && PhoneCerts.For("/") == null, "nothing else is offered");
        }
    }
}
