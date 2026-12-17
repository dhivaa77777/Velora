// Velora 6.7 - PhoneCerts.cs: the ONE table of what a phone may download to trust Velora, per kind of phone.
// The phone engine (pairing, the phone door, the gallery, Beam) does not care which phone it talks to. Only this table - and the page's
// platform adapters (app/js/core/platforms/) - know that Android and iPhone take the same public certificate in different wrappers:
//     /ca.crt            Android and any other phone: the certificate as a download (unchanged since 4.x)
//     /ca-ios.crt        iPhone: the same certificate WITHOUT "attachment" (Safari hands it to Settings; a forced download saves it to Files)
//     /ca.mobileconfig   iPhone: the same certificate as a one-payload Apple profile (PhoneAccess.CaProfile)
// All three carry the PUBLIC certificate only. A new kind of phone = one new row here, one adapter file in the page, one test.
using System;
using System.Collections.Generic;

namespace SecureFolder
{
    internal sealed class PhoneCertOffer
    {
        public string Path, Platform, ContentType;
        public string[] Headers;
        public Func<PhoneAccess, byte[]> Body;
    }

    internal static class PhoneCerts
    {
        public static readonly PhoneCertOffer[] All =
        {
            new PhoneCertOffer { Path = "/ca.crt", Platform = "android", ContentType = "application/x-x509-ca-cert",
                Headers = new[] { "Content-Disposition: attachment; filename=\"Velora-Muse.crt\"" }, Body = a => a.CaCertificate },
            new PhoneCertOffer { Path = "/ca-ios.crt", Platform = "ios", ContentType = "application/x-x509-ca-cert",
                Headers = new[] { "Cache-Control: no-store" }, Body = a => a.CaCertificate },
            new PhoneCertOffer { Path = "/ca.mobileconfig", Platform = "ios", ContentType = "application/x-apple-aspen-config",
                Headers = new[] { "Content-Disposition: inline; filename=\"Velora.mobileconfig\"", "Cache-Control: no-store" }, Body = a => a.CaProfile() }
        };

        /// <summary>The offer for this path, or null.</summary>
        public static PhoneCertOffer For(string path)
        {
            foreach (PhoneCertOffer o in All) if (o.Path == path) return o;
            return null;
        }
    }
}
