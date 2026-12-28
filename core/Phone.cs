// SecureFolder - Phone.cs
// Muse on your phone, over your phone's hotspot (or any network you marked "Private" in Windows).
// This file keeps what the phone door needs; the listener is PhoneServer.cs, the routes are MuseDoor.Phone.cs.
//
//  * Encryption: SecureFolder makes its own small certificate authority (CA) once. It is NAME-CONSTRAINED: it can
//    only vouch for private network addresses (10.x, 172.16-31.x, 192.168.x) and for no domain names at all, so even
//    when you install it on your phone it can never be used to impersonate a real website. The CA's private key is
//    kept encrypted with your Windows account (DPAPI). For each address the laptop gets on a network, a server
//    certificate is made from it (in memory).
//  * Remembered phones: pairing gives a phone a random 256-bit device key, kept in its browser as a Secure, HttpOnly,
//    SameSite=Strict cookie. Only a SHA-256 hash of it is stored here (encrypted with DPAPI). Remove a phone and its
//    key stops working at once.
//  * Pairing: the laptop shows a QR code with a one-time code (5 minutes) and a 4-digit number; the phone shows the same
//    number and the laptop asks you to confirm it. Nothing is paired without you saying yes on the laptop.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace SecureFolder
{
    internal sealed class PhoneDevice
    {
        public string Id, Name, TokenHash;
        public DateTime Added, LastSeen;
        /// <summary>Velora 4.4 (gap 51): this phone may open a folder by typing its password ON THE PHONE. Off until it is switched on
        /// for this phone, on the laptop, and only on the laptop.</summary>
        public bool CanType;
        /// <summary>6.8.9: the public half (base64 SubjectPublicKeyInfo, P-256) of the key the phone made at pairing; null = a phone paired before keys (works as before).</summary>
        public string PublicKey;
        /// <summary>6.8.11: this entry was paired through the HOME Wi-Fi door (its own address, its own cookie and key). The same phone paired in both places is two small entries here but ONE phone in Devices (grouped by name). Saved as an 8th field only for such a phone.</summary>
        public bool Home;
    }

    internal sealed partial class PhoneAccess
    {
        /// <summary>The phone door's port: ports.txt in the program folder (5.0.5), 8766 when there is none.</summary>
        public static int Port { get { return Ports.Phone; } }
        private const string CookieName = "sfphone";
        private readonly string dir;
        internal string Folder { get { return dir; } }
        /// <summary>7.2.0: the PC's own hotspot (made by the hotspot door).</summary>
        internal LaptopHotspot Laptop;
        private readonly object sync = new object();
        private X509Certificate2 ca;                                        // with its private key (memory only)
        private readonly Dictionary<string, X509Certificate2> serverCerts = new Dictionary<string, X509Certificate2>();
        private List<PhoneDevice> devices = new List<PhoneDevice>();
        private string pairCode, pairMatch, pairAddress;
        private DateTime pairUntil;

        /// <summary>Asks you on the laptop: allow this phone? (name, 4-digit number) - true = yes. Set by the agent.</summary>
        public Func<string, string, bool> Confirm;
        /// <summary>Velora 4.5.3: the same question when the phone has the name of one already remembered (it is the same phone coming back on
        /// a new address): (name, 4-digit number, the earlier entry that will be replaced). Falls back to <see cref="Confirm"/> when not set.</summary>
        public Func<string, string, PhoneDevice, bool> ConfirmReplace;
        /// <summary>The addresses the phone door is listening on right now, and why it may not be (set by PhoneServer).</summary>
        public Func<List<string>> Addresses;
        public Func<string> Why;
        /// <summary>6.8.11: the address the HOME Wi-Fi door listens on right now (empty = not open). Set by the home engine; the reconnect hint counts it too.</summary>
        public Func<List<string>> HomeAddresses;
        /// <summary>Connected networks Windows has marked Public that Velora could open the door on if they were Private (names), and the act of
        /// marking one Private (null = done, otherwise why not). Set by PhoneServer; the laptop's Devices page shows the button.</summary>
        public Func<List<string>> PublicNets;
        public Func<string, string> MakePrivate;
        /// <summary>6.8.6: ask the phone door to look at the networks again now (set by PhoneServer; the Wi-Fi rejector uses it so a block takes effect at once).</summary>
        public Action RefreshNow;
        /// <summary>The Windows name of the network one of the door's addresses belongs to, without the counter ("Pixel 8a 57" -> "Pixel 8a"), or "".
        /// A phone is named after its hotspot, so nobody types a name and the same hotspot is always the same phone. Set by PhoneServer.</summary>
        public Func<string, string> NetworkName;
        /// <summary>The port written into pairing links (the real door's port; only the dev host's test door differs).</summary>
        public int LinkPort = Port;

        public PhoneAccess() : this(Path.Combine(Program.UserDir, "phone")) { }

        /// <param name="folder">Where the certificate authority and the remembered phones are kept (tests use their own).</param>
        public PhoneAccess(string folder)
        {
            dir = folder;
            Directory.CreateDirectory(dir);
            LoadDevices();
            LoadContacts();
        }

        // ---------------- on / off ----------------
        public bool Enabled
        {
            get { return File.Exists(Path.Combine(dir, "enabled")); }
            set { string f = Path.Combine(dir, "enabled"); if (value) File.WriteAllText(f, "1"); else if (File.Exists(f)) File.Delete(f); }
        }

        // ---------------- trusted hotspots (4.5.3) ----------------
        // Windows marks every new hotspot connection Public until someone says otherwise, and the phone door only opens on Private
        // networks. The owner may say "this is MY phone's hotspot": Velora then marks it Private by itself each time it appears (through the
        // helper, which refuses college networks). Matched by the hotspot's name with the number Windows appends ("Pixel 8a 57" = "Pixel 8a").
        private string TrustedFile { get { return Path.Combine(dir, "trusted-hotspots.txt"); } }

        /// <summary>The network name without the counter Windows adds to a name it has seen before ("Pixel 8a 57" -> "Pixel 8a").</summary>
        public static string HotspotBase(string profileName)
        {
            string n = (profileName ?? "").Trim();
            int k = n.LastIndexOf(' ');
            if (k > 0 && k < n.Length - 1) { bool digits = true; for (int i = k + 1; i < n.Length; i++) if (n[i] < '0' || n[i] > '9') digits = false; if (digits) n = n.Substring(0, k).TrimEnd(); }
            return n;
        }

        public List<string> TrustedHotspots
        {
            get
            {
                lock (sync)
                {
                    List<string> l = new List<string>();
                    try { if (File.Exists(TrustedFile)) foreach (string s in File.ReadAllLines(TrustedFile)) { string t = s.Trim(); if (t.Length > 0 && t.Length <= 60 && !l.Contains(t)) l.Add(t); } } catch (System.Exception dx) { Diag.Note("Phone", dx); }
                    return l;
                }
            }
        }

        public bool IsTrustedHotspot(string profileName)
        {
            string b = HotspotBase(profileName);
            if (b.Length == 0) return false;
            foreach (string t in TrustedHotspots) if (string.Equals(t, b, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Trust (or stop trusting) the hotspot whose Windows name is <paramref name="profileName"/>. Returns the stored name.</summary>
        public string SetTrustedHotspot(string profileName, bool on)
        {
            string b = HotspotBase(profileName);
            if (b.Length == 0 || b.Length > 60 || b.IndexOfAny(new[] { '\r', '\n', '\t' }) >= 0) return null;
            lock (sync)
            {
                List<string> l = TrustedHotspots;
                l.RemoveAll(x => string.Equals(x, b, StringComparison.OrdinalIgnoreCase));
                if (on) l.Add(b);
                try { if (l.Count == 0) { if (File.Exists(TrustedFile)) File.Delete(TrustedFile); } else File.WriteAllLines(TrustedFile, l.ToArray()); } catch (System.Exception dx) { Diag.Note("Phone", dx); }
            }
            return b;
        }

        // ---------------- which folders phones may see (chosen on the laptop; none until chosen) ----------------
        private string SharedFile { get { return Path.Combine(dir, "shared.txt"); } }
        public bool IsShared(string folderId)
        {
            if (string.IsNullOrEmpty(folderId)) return false;
            try { return File.Exists(SharedFile) && Array.IndexOf(File.ReadAllLines(SharedFile), folderId) >= 0; } catch { return false; }
        }
        public List<string> Shared { get { try { return File.Exists(SharedFile) ? new List<string>(File.ReadAllLines(SharedFile)) : new List<string>(); } catch { return new List<string>(); } } }
        public void SetShared(string folderId, bool on)
        {
            lock (sync)
            {
                List<string> l = Shared; l.Remove(folderId);
                if (on) l.Add(folderId);
                File.WriteAllLines(SharedFile, l.ToArray());
            }
        }

        // ---------------- certificates ----------------
        /// <summary>The CA certificate the phone installs once (public part only, DER).</summary>
        public byte[] CaCertificate { get { lock (sync) { EnsureCa(); return ca.Export(X509ContentType.Cert); } } }

        /// <summary>SHA-256 of the certificate file, short enough for a QR code (base64url).</summary>
        internal string CaMark()
        {
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(CaCertificate)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        /// <summary>6.7 (iPhone): the same public certificate wrapped in an Apple configuration profile (.mobileconfig) with ONE payload,
        /// "com.apple.security.root" - a certificate and nothing else (no VPN, no proxy, no Wi-Fi, no restriction, no private key).
        /// iPhone shows it under Settings > General > VPN and Device Management, where its words can be read and it can be removed.
        /// It is not signed (Velora has no Apple signing key), so the iPhone says "Not Signed" - that is expected. Pure; tested.</summary>
        public byte[] CaProfile()
        {
            byte[] der = CaCertificate;
            string b64 = Convert.ToBase64String(der, Base64FormattingOptions.InsertLineBreaks);
            string id;
            using (SHA256 h = SHA256.Create()) id = Hex(h.ComputeHash(der));
            // two fixed-shape ids made from the certificate itself: the same certificate always gives the same profile (installing again replaces it)
            string u1 = id.Substring(0, 8) + "-" + id.Substring(8, 4) + "-4" + id.Substring(13, 3) + "-8" + id.Substring(17, 3) + "-" + id.Substring(20, 12);
            string u2 = id.Substring(32, 8) + "-" + id.Substring(40, 4) + "-4" + id.Substring(45, 3) + "-8" + id.Substring(49, 3) + "-" + id.Substring(52, 12);
            const string what = "Lets this iPhone trust Velora on your own PC, only at private addresses such as your hotspot. It cannot vouch for any website. To remove it: Settings, General, VPN and Device Management, tap this profile, Remove Profile.";
            StringBuilder sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n<plist version=\"1.0\">\n<dict>\n");
            sb.Append("\t<key>PayloadContent</key>\n\t<array>\n\t\t<dict>\n");
            sb.Append("\t\t\t<key>PayloadCertificateFileName</key>\n\t\t\t<string>Velora-Muse.cer</string>\n");
            sb.Append("\t\t\t<key>PayloadContent</key>\n\t\t\t<data>\n").Append(b64).Append("\n\t\t\t</data>\n");
            sb.Append("\t\t\t<key>PayloadDescription</key>\n\t\t\t<string>").Append(what).Append("</string>\n");
            sb.Append("\t\t\t<key>PayloadDisplayName</key>\n\t\t\t<string>Velora (this PC only)</string>\n");
            sb.Append("\t\t\t<key>PayloadIdentifier</key>\n\t\t\t<string>velora.phone.ca.certificate</string>\n");
            sb.Append("\t\t\t<key>PayloadType</key>\n\t\t\t<string>com.apple.security.root</string>\n");
            sb.Append("\t\t\t<key>PayloadUUID</key>\n\t\t\t<string>").Append(u1.ToUpperInvariant()).Append("</string>\n");
            sb.Append("\t\t\t<key>PayloadVersion</key>\n\t\t\t<integer>1</integer>\n\t\t</dict>\n\t</array>\n");
            sb.Append("\t<key>PayloadDescription</key>\n\t<string>").Append(what).Append("</string>\n");
            sb.Append("\t<key>PayloadDisplayName</key>\n\t<string>Velora (this PC only)</string>\n");
            sb.Append("\t<key>PayloadIdentifier</key>\n\t<string>velora.phone.ca</string>\n");
            sb.Append("\t<key>PayloadOrganization</key>\n\t<string>Velora</string>\n");
            sb.Append("\t<key>PayloadRemovalDisallowed</key>\n\t<false/>\n");
            sb.Append("\t<key>PayloadType</key>\n\t<string>Configuration</string>\n");
            sb.Append("\t<key>PayloadUUID</key>\n\t<string>").Append(u2.ToUpperInvariant()).Append("</string>\n");
            sb.Append("\t<key>PayloadVersion</key>\n\t<integer>1</integer>\n</dict>\n</plist>\n");
            return new UTF8Encoding(false).GetBytes(sb.ToString());
        }

        private void EnsureCa()
        {
            if (ca != null) return;
            string f = Path.Combine(dir, "ca.dat");
            if (File.Exists(f))
            {
                try
                {
                    // 6.0: read through the checksum; a damaged file is read from its copy (the file's own format is unchanged)
                    bool loaded = false;
                    foreach (byte[] raw in Safety.Candidates(f))                  // the file first, then its copy; the first that opens is used
                    {
                        try
                        {
                            byte[] pfx = ProtectedData.Unprotect(raw, Entropy, DataProtectionScope.CurrentUser);
                            ca = new X509Certificate2(pfx, (string)null, X509KeyStorageFlags.Exportable | X509KeyStorageFlags.UserKeySet);
                            loaded = true; break;
                        }
                        catch { ca = null; }
                    }
                    if (loaded && ca.NotAfter > DateTime.Now.AddDays(30)) return;
                    if (!loaded) Safety.KeepBroken(f);      // an unreadable certificate is kept aside before a new one is made
                }
                catch { Safety.KeepBroken(f); }
            }
            using (RSA key = RSA.Create(2048))
            {
                CertificateRequest req = new CertificateRequest("CN=SecureFolder Muse (this PC only), O=SecureFolder", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
                req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
                req.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(req.PublicKey, false));
                req.CertificateExtensions.Add(new X509Extension("2.5.29.30", NameConstraints(), true));
                using (X509Certificate2 made = req.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddYears(10)))
                {
                    byte[] pfx = made.Export(X509ContentType.Pfx);
                    Safety.WriteSealed(f, ProtectedData.Protect(pfx, Entropy, DataProtectionScope.CurrentUser));
                    ca = new X509Certificate2(pfx, (string)null, X509KeyStorageFlags.Exportable | X509KeyStorageFlags.UserKeySet);
                }
            }
            serverCerts.Clear();
        }

        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("SecureFolder.Muse.Phone.v1");

        /// <summary>
        /// Name constraints (RFC 5280): permitted = the private IPv4 ranges, plus one DNS name that never exists
        /// ("invalid", RFC 2606) so NO real domain name is allowed; excluded = every IPv6 address.
        /// </summary>
        private static byte[] NameConstraints()
        {
            List<byte[]> permitted = new List<byte[]>
            {
                Subtree(0x87, new byte[] { 10, 0, 0, 0, 255, 0, 0, 0 }),
                Subtree(0x87, new byte[] { 172, 16, 0, 0, 255, 240, 0, 0 }),
                Subtree(0x87, new byte[] { 192, 168, 0, 0, 255, 255, 0, 0 }),
                Subtree(0x82, Encoding.ASCII.GetBytes("invalid"))
            };
            List<byte[]> excluded = new List<byte[]> { Subtree(0x87, new byte[32]) };
            return Der(0x30, Concat(Der(0xA0, Concat(permitted.ToArray())), Der(0xA1, Concat(excluded.ToArray()))));
        }
        private static byte[] Subtree(byte tag, byte[] value) { return Der(0x30, Der(tag, value)); }
        private static byte[] Der(byte tag, byte[] content)
        {
            List<byte> b = new List<byte> { tag };
            int n = content.Length;
            if (n < 0x80) b.Add((byte)n);
            else if (n < 0x100) { b.Add(0x81); b.Add((byte)n); }
            else { b.Add(0x82); b.Add((byte)(n >> 8)); b.Add((byte)n); }
            b.AddRange(content);
            return b.ToArray();
        }
        private static byte[] Concat(params byte[][] parts) { List<byte> b = new List<byte>(); foreach (byte[] p in parts) b.AddRange(p); return b.ToArray(); }

        /// <summary>The server certificate for one of the laptop's addresses (made from the CA, kept in memory).</summary>
        public X509Certificate2 ServerCertificate(string address)
        {
            lock (sync)
            {
                EnsureCa();
                X509Certificate2 c;
                if (serverCerts.TryGetValue(address, out c) && c.NotAfter > DateTime.Now.AddDays(2)) return c;
                using (RSA key = RSA.Create(2048))
                {
                    CertificateRequest req = new CertificateRequest("CN=" + address + ", O=SecureFolder Muse", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                    req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
                    req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
                    req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));
                    SubjectAlternativeNameBuilder san = new SubjectAlternativeNameBuilder();
                    san.AddIpAddress(IPAddress.Parse(address));
                    req.CertificateExtensions.Add(san.Build(false));
                    byte[] serial = new byte[16];
                    using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(serial);
                    serial[0] &= 0x7F;
                    using (X509Certificate2 signed = req.Create(ca, DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(390), serial))
                    using (X509Certificate2 withKey = signed.CopyWithPrivateKey(key))
                    {
                        // SChannel (used by SslStream) needs the key in a key store: round-trip through PFX
                        c = new X509Certificate2(withKey.Export(X509ContentType.Pfx), (string)null, X509KeyStorageFlags.UserKeySet);
                    }
                }
                serverCerts[address] = c;
                return c;
            }
        }

        // ---------------- remembered phones ----------------
        private string DevicesFile { get { return Path.Combine(dir, "devices.dat"); } }

        private void LoadDevices()
        {
            List<PhoneDevice> list = new List<PhoneDevice>();
            try
            {
                if (File.Exists(DevicesFile))
                {
                    string text = null;
                    foreach (byte[] raw in Safety.Candidates(DevicesFile))        // the file first, then its copy; the first that opens is used
                    {
                        try { text = Encoding.UTF8.GetString(ProtectedData.Unprotect(raw, Entropy, DataProtectionScope.CurrentUser)); break; } catch { text = null; }
                    }
                    if (text == null) throw new InvalidDataException("devices unreadable");
                    foreach (string line in text.Split('\n'))
                    {
                        string[] f = line.Split('\t');
                        if (f.Length < 5) continue;
                        list.Add(new PhoneDevice { Id = f[0], Name = f[1], TokenHash = f[2], Added = new DateTime(long.Parse(f[3]), DateTimeKind.Utc), LastSeen = new DateTime(long.Parse(f[4]), DateTimeKind.Utc),
                            CanType = f.Length > 5 && f[5].Trim() == "1",       // (a list written by an older Velora has 5 fields: off)
                            PublicKey = f.Length > 6 && f[6].Trim().Length > 0 ? f[6].Trim() : null,
                            Home = f.Length > 7 && f[7].Trim() == "1" });     // 6.8.9: the 7th field (older versions ignore it)
                    }
                }
            }
            catch { Safety.KeepBroken(DevicesFile); }      // 6.0: an unreadable list is kept aside before it can be rewritten
            devices = list;
        }

        private void SaveDevices()
        {
            StringBuilder sb = new StringBuilder();
            foreach (PhoneDevice d in devices) sb.Append(d.Id).Append('\t').Append(d.Name.Replace('\t', ' ').Replace('\n', ' ')).Append('\t').Append(d.TokenHash).Append('\t').Append(d.Added.Ticks).Append('\t').Append(d.LastSeen.Ticks).Append('\t').Append(d.CanType ? "1" : "0").Append(string.IsNullOrEmpty(d.PublicKey) && !d.Home ? "" : "\t" + (d.PublicKey ?? "")).Append(d.Home ? "\t1" : "").Append('\n');   // 6.8.9: a 7th field ONLY for a phone that has a key (every other line is byte-for-byte what it was)
            Safety.WriteSealed(DevicesFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(sb.ToString()), Entropy, DataProtectionScope.CurrentUser));
        }

        public List<PhoneDevice> Devices { get { lock (sync) return new List<PhoneDevice>(devices); } }

        /// <summary>6.0 (WP-08): signs out every remembered phone at once (each must be paired again). Returns how many.</summary>
        public int RemoveAll()
        {
            lock (sync)
            {
                int n = devices.Count;
                if (n > 0) { List<PhoneDevice> gone = new List<PhoneDevice>(devices); devices.Clear(); SaveDevices(); foreach (PhoneDevice g in gone) { typing.Remove(g.Id); ForgetContacts(g.Id); } }
                return n;
            }
        }

        /// <summary>6.8.11: removes a phone everywhere: its entry and the other place's entry of the same name (a phone paired at the hotspot and at home is ONE phone in Devices). Returns how many entries went.</summary>
        public int RemoveEverywhere(string id)
        {
            lock (sync)
            {
                PhoneDevice d = devices.Find(x => x.Id == id);
                if (d == null) return 0;
                List<PhoneDevice> gone = devices.FindAll(x => x.Id == id || SameName(x.Name, d.Name));
                foreach (PhoneDevice g in gone) { devices.Remove(g); typing.Remove(g.Id); ForgetContacts(g.Id); }
                SaveDevices();
                return gone.Count;
            }
        }

        public bool Remove(string id)
        {
            lock (sync)
            {
                int n = devices.RemoveAll(d => d.Id == id);
                if (n > 0) { SaveDevices(); typing.Remove(id); ForgetContacts(id); }
                return n > 0;
            }
        }

        // ---------------- where each phone was last reached (4.5.3) ----------------
        // A phone's app is tied to the address it was paired on. Your phone's hotspot hands the laptop a different address each time it
        // is switched on, so the app on the phone can no longer find it. Remembering which addresses a paired phone has really reached
        // lets the laptop notice "this address is new - no phone knows it" and offer a one-scan reconnect. (Private addresses only, no secret.)
        private readonly List<string[]> contacts = new List<string[]>();         // [deviceId, address], oldest first
        private string ContactsFile { get { return Path.Combine(dir, "contacts.txt"); } }

        private void LoadContacts()
        {
            contacts.Clear();
            try
            {
                if (File.Exists(ContactsFile))
                    foreach (string line in File.ReadAllLines(ContactsFile)) { string[] f = line.Split('\t'); if (f.Length == 2 && f[0].Length > 0 && f[1].Length > 0) contacts.Add(f); }
            }
            catch (System.Exception dx) { Diag.Note("Phone", dx); }
        }

        private void SaveContacts()
        {
            try
            {
                List<string> lines = new List<string>();
                foreach (string[] c in contacts) lines.Add(c[0] + "\t" + c[1]);
                File.WriteAllLines(ContactsFile, lines.ToArray());
            }
            catch (System.Exception dx) { Diag.Note("Phone", dx); }
        }

        private void ForgetContacts(string id) { if (contacts.RemoveAll(c => c[0] == id) > 0) SaveContacts(); }

        private bool NoteContactLocked(string id, string address)
        {
            if (contacts.Exists(c => c[0] == id && c[1] == address)) return false;
            contacts.Add(new[] { id, address });
            while (contacts.Count > 40) contacts.RemoveAt(0);
            SaveContacts();
            return true;
        }

        /// <summary>A paired phone just got an answer on one of the door's addresses ("https://10.1.2.3:8766" or the bare address).
        /// True when this phone had not reached that address before (open pages then refresh: the reconnect hint goes away).</summary>
        public bool NoteContact(string id, string self)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(self)) return false;
            string a = self;
            int k = a.IndexOf("://", StringComparison.Ordinal); if (k >= 0) a = a.Substring(k + 3);
            k = a.LastIndexOf(':'); if (k > 0) a = a.Substring(0, k);
            lock (sync) return NoteContactLocked(id, a);
        }

        /// <summary>
        /// True when phones are remembered, the door is open on some address(es), and NO remembered phone has ever reached any of them:
        /// the phone's app is then looking at an old address. <paramref name="key"/> names the current address set (changes with it).
        /// </summary>
        public bool NeedsReconnect(out string key)
        {
            key = "";
            List<string> addrs = null;
            try { addrs = Addresses != null ? Addresses() : null; Func<List<string>> ha = HomeAddresses; if (ha != null) { List<string> h = ha(); if (h != null && h.Count > 0) { if (addrs == null) addrs = new List<string>(); else addrs = new List<string>(addrs); addrs.AddRange(h); } } } catch (System.Exception dx) { Diag.Note("Phone", dx); }       // 6.8.11: the home door counts too
            // 7.2.0: the PC's own hotspot is no "new address" to nag about: a phone joins it when the owner asks it to
            if (addrs != null && Laptop != null && Laptop.On) { string own = Laptop.Address; if (own.Length > 0) addrs.Remove(own); }
            if (addrs == null || addrs.Count == 0) return false;
            addrs.Sort(StringComparer.Ordinal);
            key = string.Join(",", addrs.ToArray());
            lock (sync)
            {
                if (devices.Count == 0) return false;
                foreach (string a in addrs) foreach (PhoneDevice d in devices) if (contacts.Exists(c => c[0] == d.Id && c[1] == a)) return false;
                return true;
            }
        }

        public bool NeedsReconnect() { string k; return NeedsReconnect(out k); }

        /// <summary>The remembered phone a Cookie header belongs to, or null.</summary>
        public string DeviceFromCookie(string cookie)
        {
            if (string.IsNullOrEmpty(cookie)) return null;
            foreach (string part in cookie.Split(';'))
            {
                string p = part.Trim();
                if (!p.StartsWith(CookieName + "=")) continue;
                string[] v = p.Substring(CookieName.Length + 1).Split('.');
                if (v.Length != 2) return null;
                string hash = Sha(v[1]);
                lock (sync)
                {
                    PhoneDevice d = devices.Find(x => x.Id == v[0]);
                    if (d == null || !SameText(d.TokenHash, hash)) return null;
                    if (DateTime.UtcNow - d.LastSeen > TimeSpan.FromMinutes(10)) { d.LastSeen = DateTime.UtcNow; try { SaveDevices(); } catch (System.Exception dx) { Diag.Note("Phone", dx); } }
                    return d.Id;
                }
            }
            return null;
        }

        public string DeviceName(string id) { lock (sync) { PhoneDevice d = devices.Find(x => x.Id == id); return d != null ? d.Name : ""; } }

        // ---------------- pairing ----------------
        /// <summary>Starts pairing on one of the laptop's addresses: returns the address the QR code shows, and the 4-digit number.</summary>
        public string StartPairing(string address, out string match) { return StartPairing(address, null, out match); }

        /// <param name="nameHint">A phone coming back: its earlier name, put in the link so the phone offers the SAME name (the pairing then replaces the old entry).</param>
        public string StartPairing(string address, string nameHint, out string match)
        {
            lock (sync)
            {
                pairBlocked = DateTime.MinValue; badPairs.Clear();                // the owner asked for a new code: a fresh start
                pairCode = Hex(Random(16));
                int n = BitConverter.ToUInt16(Random(2), 0) % 9000 + 1000;
                pairMatch = n.ToString();
                pairAddress = address;
                pairUntil = DateTime.UtcNow.AddMinutes(5);
                match = pairMatch;
                // 7.2.0: the mark of this laptop's certificate. The Velora Android app reads it off the screen with its camera and then only ever
                // talks to a laptop that holds exactly this certificate (a browser ignores it)
                string start = "https://" + address + ":" + LinkPort + "/pair?c=" + pairCode, mark = "&f=" + CaMark();
                string label = string.IsNullOrWhiteSpace(nameHint) ? "" : "&n=" + Uri.EscapeDataString(nameHint.Trim());
                if (start.Length + label.Length + mark.Length > 210) label = "";           // the QR code on Devices holds 213 characters; the name is only a convenience
                return start + label + mark;
            }
        }

        /// <summary>6.8.8: closes an open pairing window (the way it was opened on is going to rest). True when one was open.</summary>
        public bool ClosePairing()
        {
            lock (sync)
            {
                bool was = pairCode != null && DateTime.UtcNow < pairUntil;
                pairCode = null;
                return was;
            }
        }

        /// <summary>What the phone shows while you confirm on the laptop (the same 4-digit number), or null if the code is not valid.</summary>
        public string PairingNumber(string code)
        {
            lock (sync)
            {
                if (DateTime.UtcNow < pairBlocked) return null;
                if (pairCode != null && DateTime.UtcNow < pairUntil && SameText(code, pairCode)) return pairMatch;
                BadPair();
                return null;
            }
        }

        // 6.0 (WP-17): a pairing code is a 32-letter secret that lives 5 minutes; still, wrong guesses are budgeted. Five wrong codes within
        // five minutes close the open pairing (the owner shows a new code) and refuse every pairing question for one minute.
        private readonly List<DateTime> badPairs = new List<DateTime>();
        private DateTime pairBlocked = DateTime.MinValue;
        private void BadPair()                                                      // inside sync
        {
            DateTime n = DateTime.UtcNow;
            badPairs.RemoveAll(t => n - t > TimeSpan.FromMinutes(5));
            badPairs.Add(n);
            NoteWrongPairing(badPairs.Count);
            if (badPairs.Count >= 5) { pairCode = null; pairBlocked = n.AddMinutes(1); badPairs.Clear(); Program.Trace("phone pairing: five wrong codes - the open code was closed for a minute"); }
        }
        /// <summary>True while pairing questions are refused after too many wrong codes (shown to the owner as a reason).</summary>
        public bool PairingPaused { get { lock (sync) return DateTime.UtcNow < pairBlocked; } }

        /// <summary>
        /// The phone claims the code: you are asked on the laptop (this waits for your answer). Returns the cookie
        /// value for the phone ("id.key"), or null when refused / expired. A code works once.
        /// </summary>
        /// <summary>6.8.11: set by the door that is handling this pairing (the home door): the phone gets an entry of ITS place, and an entry of the other place (same name) is left alone.</summary>
        [ThreadStatic] public static bool PairingFromHome;

        public string Claim(string code, string phoneName) { return Claim(code, phoneName, (string)null); }

        public string Claim(string code, string phoneName, string spki)
        {
            string match, address;
            PhoneDevice old;
            lock (sync)
            {
                if (DateTime.UtcNow < pairBlocked) return null;
                if (pairCode == null || DateTime.UtcNow > pairUntil || !SameText(code, pairCode)) { BadPair(); return null; }
                match = pairMatch; address = pairAddress;
                pairCode = null;                                           // one use
                old = devices.Find(x => SameName(x.Name, phoneName) && x.Home == PairingFromHome);      // the same phone coming back on a new address? (6.8.11: in the same place: a hotspot entry and a home entry of one phone live side by side)
            }
            bool ok = old != null && ConfirmReplace != null ? ConfirmReplace(phoneName, match, old) : Confirm != null && Confirm(phoneName, match);
            if (!ok) return null;
            string token = Hex(Random(32));
            PhoneDevice d = new PhoneDevice { Id = Hex(Random(6)), Name = phoneName.Trim(), TokenHash = Sha(token), Added = DateTime.UtcNow, LastSeen = DateTime.UtcNow, Home = PairingFromHome };
            ECParameters keyCheck;
            if (!string.IsNullOrEmpty(spki) && ValidSpki(spki, out keyCheck)) d.PublicKey = spki.Trim();      // 6.8.9: the owner's Yes covers the key too
            lock (sync)
            {
                // 4.5.3: a phone with the same name as a remembered one REPLACES it (you said Yes to exactly that on the laptop), so a
                // phone that has to be paired again after its address changed does not pile up as "ALEX, ALEX, ALEX". The earlier
                // entry stops working; what you chose for that phone (typing passwords on it) is kept, as the question said.
                List<PhoneDevice> gone = devices.FindAll(x => SameName(x.Name, phoneName) && x.Home == d.Home);
                foreach (PhoneDevice g in gone) { devices.Remove(g); typing.Remove(g.Id); ForgetContacts(g.Id); if (g.CanType) d.CanType = true; }
                devices.Add(d); SaveDevices();
                if (!string.IsNullOrEmpty(address)) NoteContactLocked(d.Id, address);      // it has just reached this address (it paired on it)
            }
            return d.Id + "." + token;
        }

        private static bool SameName(string a, string b) { return string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase); }

        public static string CookieHeader(string value)
        {
            // about 400 days (the most browsers keep a cookie); Secure + HttpOnly + SameSite=Strict
            return "Set-Cookie: " + CookieName + "=" + value + "; Path=/; Max-Age=34560000; Secure; HttpOnly; SameSite=Strict";
        }

        // ---------------- helpers ----------------
        private static byte[] Random(int n) { byte[] b = new byte[n]; using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(b); return b; }
        private static string Hex(byte[] b) { StringBuilder sb = new StringBuilder(); foreach (byte x in b) sb.Append(x.ToString("x2")); return sb.ToString(); }
        private static string Sha(string s) { using (SHA256 h = SHA256.Create()) return Hex(h.ComputeHash(Encoding.UTF8.GetBytes(s))); }
        private static bool SameText(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0; for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }
    }
}
