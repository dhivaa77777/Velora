// Velora 6.8.11 - core/HomeEngine.cs: the HOME Wi-Fi ENGINE (step F of docs/HOME-WIFI-PLAN.md, sections 1, 1b, 3, 12).
// A second way for phones to reach this laptop, separate from the phone-hotspot door (PhoneServer): its own class, its own listener, its own port
// (Ports.Home, 8767), its own state, its own switch, its own failure. It shares the certificate authority, the paired phones, the rejector and the
// ONE Beam lane with the hotspot way (through PhoneAccess and VeloraServer) and nothing else.
//
// WHEN IT LISTENS - only when ALL of this is true (anything else = no listener at all, a connect is refused):
//   1. the owner turned "Home Wi-Fi way" on (default OFF);
//   2. the Conductor has woken this way (one way awake at a time, or both in the owner's "Both" mode);
//   3. the judge (HomeJudge) says a connected network is a MARKED HOME network (state "home": never "router", "new", refused or blocked);
//   4. this Windows can do TLS 1.3 (the home door speaks TLS 1.3 and nothing older);
//   5. the Windows Firewall rule (this program + this port + this range + Private) could be made (by the helper, never by the app itself).
// WHAT IT OPENS: ONE TCP listener bound to the ONE home address (never "all addresses"). No UDP, no multicast, no broadcast, no mDNS, no scanning,
// no connection out. It sends nothing when idle.
// SILENT TO STRANGERS (plan 12D): a connection that is not from the home range, is over its limits, is slow, fails the TLS 1.3 handshake, or whose
// first request is not (a) from a paired phone, (b) carrying the valid pairing code while the owner's pairing window is open, or (c) a page/certificate
// request of a phone that opened the pairing link, gets NOTHING back: the connection is closed with zero bytes of reply (no page, no header, no name).
// Honest limit: the TLS handshake itself answers - with TLS 1.3 that reveals nothing about Velora (the certificate is encrypted), but a port scanner sees one open port.
// Local only: this class only LISTENS; it never connects anywhere.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    /// <summary>Wraps one encrypted connection: counts what is written, and until the phone has shown who it is, limits how long and how much it may send.</summary>
    internal sealed class GuardStream : Stream
    {
        private readonly Stream inner; private readonly Action<int, bool> onWrite; private readonly TimeSpan window; private readonly int headerBudget;
        private DateTime deadline; private int budget;
        /// <summary>A paired phone: no limits except the connection's own timeouts.</summary>
        public volatile bool Authed;
        public long Written;

        public GuardStream(Stream inner, TimeSpan window, int headerBudget, Action<int, bool> onWrite)
        {
            this.inner = inner; this.window = window; this.headerBudget = headerBudget; this.onWrite = onWrite; Rearm();
        }

        /// <summary>Starts a fresh allowance for the next request (header bytes and time).</summary>
        public void Rearm() { deadline = DateTime.UtcNow + window; budget = headerBudget; }

        private void Check()
        {
            if (Authed) return;
            if (DateTime.UtcNow > deadline) throw new IOException("the request took too long");
            if (budget <= 0) throw new IOException("the request is too big");
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Check();
            int n = inner.Read(buffer, offset, Authed ? count : Math.Min(count, budget));
            if (!Authed && n > 0) budget -= n;
            return n;
        }

        public override int ReadByte()
        {
            Check();
            int b = inner.ReadByte();
            if (!Authed && b >= 0) budget--;
            return b;
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Written += count;
            Action<int, bool> w = onWrite; if (w != null) w(count, Authed);
            inner.Write(buffer, offset, count);
        }

        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return true; } }
        public override long Length { get { throw new NotSupportedException(); } }
        public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
        public override void Flush() { inner.Flush(); }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
    }

    internal sealed class HomeEngine : IDisposable
    {
        // ---- limits (L10) ----
        public const int MaxOpen = 32, MaxPerAddress = 8, StrikeLimit = 8, PreAuthHeaderBytes = 8192, PreAuthBodyBytes = 4096;
        public static readonly TimeSpan FirstRequestWindow = TimeSpan.FromSeconds(8);
        public static readonly TimeSpan PairLock = TimeSpan.FromMinutes(5);
        public const int WrongCodesBeforeLock = 3;
        /// <summary>TLS 1.3 as the number SChannel uses (the .NET Framework enum may not name it).</summary>
        internal const SslProtocols Tls13Only = (SslProtocols)12288;

        private readonly PhoneAccess access;
        private readonly Func<VeloraServer> target;
        private readonly object sync = new object(), refreshSync = new object();
        private volatile bool closed, resting = true, network;
        private TcpListener listener;
        private string listenKey = "", bind = "", home = "", why = "The home Wi-Fi way is switched off.", ruleKey = "", netName = "";
        private int prefix;
        private bool ruleOn;
        private DateTime fwRetryAfter = DateTime.MinValue; private string fwReason = "";      // when Windows Firewall refused the rule: no new try for a minute (the helper is not asked at every look)
        private readonly Dictionary<string, int> perAddress = new Dictionary<string, int>();
        private readonly List<TcpClient> live = new List<TcpClient>();
        private int open;
        private long sent, sentToStrangers, refusedCount, silentCount, handshakeFailures;
        private readonly Strikes strikes = new Strikes();
        private readonly List<DateTime> wrongCodes = new List<DateTime>();
        private DateTime pairLockUntil = DateTime.MinValue, lastWrongNote = DateTime.MinValue;
        private volatile string tlsNote = "";

        /// <summary>The self-test (HomeCheck.cs): only the owner starts it.</summary>
        public readonly HomeCheck Check = new HomeCheck();

        // ---- what the agent (and the tests) can plug in ----
        /// <summary>One plain line for the activity log (no names, no addresses).</summary>
        public Action<string> Log;
        /// <summary>A notice shown ON THE LAPTOP only (title, text). Nothing is ever shown on, or sent to, any other device.</summary>
        public Action<string, string> Notice;
        /// <summary>Tests: the networks the judge sees (null = the judge's own list).</summary>
        internal Func<List<HomeNet>> NetsSource = delegate { return HomeJudge.Nets(); };
        /// <summary>Tests: the address to really listen on for a home address (a loopback address stands in for the home one).</summary>
        internal Func<string, string> BindMap = null;
        /// <summary>Tests: who counts as "on the home range" (null = the same range as the laptop's home address).</summary>
        internal Func<IPAddress, bool> AllowRemote = null;
        /// <summary>Make / remove the firewall rule: (range, port) -> null or the reason. The real ones ask the helper.</summary>
        internal Func<string, int, string> FirewallOn = HomeFirewall.Ask;
        internal Func<string> FirewallOff = HomeFirewall.AskOff;
        /// <summary>Tests: the port (0 = Ports.Home).</summary>
        internal int PortOverride = 0;
        /// <summary>Tests: null = what Windows can do; otherwise the reason text TLS 1.3 is not there.</summary>
        internal static Func<string> Tls13Override = null;

        public HomeEngine(PhoneAccess access, Func<VeloraServer> target) { this.access = access; this.target = target; }

        public int Port { get { return PortOverride > 0 ? PortOverride : Ports.Home; } }
        public bool Resting { get { return resting; } }
        public void SetResting(bool r) { resting = r; }
        /// <summary>A marked home network is there (judge says "home") whether or not the door may open on it.</summary>
        public bool NetworkPresent { get { return network; } }
        /// <summary>The address the door listens on right now, or "".</summary>
        public string Address { get { lock (sync) return bind; } }
        public string Why { get { lock (sync) return why; } }
        public string RuleText { get { lock (sync) return ruleOn ? HomeFirewall.RuleName : ""; } }
        public bool Enabled { get { return HomeDoor.Enabled && access.Enabled; } }
        public int OpenCount { get { return Volatile.Read(ref open); } }
        /// <summary>Bytes of reply sent in total, and to connections that never showed who they were (this must stay 0).</summary>
        public long BytesSent { get { return Interlocked.Read(ref sent); } }
        public long BytesToStrangers { get { return Interlocked.Read(ref sentToStrangers); } }
        public long SilentCloses { get { return Interlocked.Read(ref silentCount); } }
        public long RefusedBeforeHandshake { get { return Interlocked.Read(ref refusedCount); } }
        public long HandshakeFailures { get { return Interlocked.Read(ref handshakeFailures); } }
        public string TlsNote { get { return tlsNote; } }
        /// <summary>The range of the home network the door serves ("192.168.1.0/24") or "".</summary>
        public string Range { get { lock (sync) return listenKey.Length > 0 ? HomeFirewall.Cidr(SubnetKey(), prefix) : ""; } }
        private string SubnetKey() { return HomeJudge.SubnetOf(home, prefix); }

        // ---------------- TLS 1.3 ----------------

        /// <summary>Null = this Windows can do TLS 1.3 on a door (Windows 11 / Server 2022 and newer, not switched off); otherwise the plain reason. No connection is made to find out.</summary>
        internal static string Tls13Support()
        {
            Func<string> o = Tls13Override;
            if (o != null) return o();
            try
            {
                object b = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber", null);
                int build; if (b == null || !int.TryParse(Convert.ToString(b), out build)) return "Velora could not tell whether this Windows can do TLS 1.3, so the home door stays closed.";
                if (build < 20348) return "This Windows is too old for TLS 1.3 (it needs Windows 11 or newer). The home door speaks TLS 1.3 only, so it stays closed. The phone-hotspot way still works.";
                object en = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\SecurityProviders\SCHANNEL\Protocols\TLS 1.3\Server", "Enabled", null);
                if (en != null && Convert.ToInt64(en) == 0) return "TLS 1.3 is switched off in this Windows, so the home door stays closed.";
            }
            catch (Exception ex) { Diag.Note("HomeEngine", ex); return "Velora could not tell whether this Windows can do TLS 1.3, so the home door stays closed."; }
            return null;
        }

        // ---------------- looking at the networks, opening and closing the door ----------------

        public void Refresh() { lock (refreshSync) RefreshOnce(); }

        private static string NotHomeText(List<HomeNet> nets)
        {
            if (nets.Count == 0) return "This PC is not on a network right now.";
            foreach (HomeNet n in nets) if (n.Verdict.State == "router") return "A network looks like your home but its router is different. Say whether it is still home (Settings > Network > Home network).";
            foreach (HomeNet n in nets) if (n.Verdict.State == "new") return "This network is not marked as your home network yet (Settings > Network > Home network). Nothing listens on it.";
            foreach (HomeNet n in nets) if (n.Verdict.State == "public" || n.Verdict.State == "wait" || n.Verdict.State == "unsure") return n.Verdict.Text;
            foreach (HomeNet n in nets) if (n.Verdict.State == "refused") return "This network is not used as home: " + n.Verdict.Text;
            return "This PC is not on a marked home network.";
        }

        private void RefreshOnce()
        {
            if (closed) return;
            bool on = HomeDoor.Enabled && access.Enabled;                                                   // the master switch "Let paired phones connect" (Devices) closes this door too
            HomeNet pick = null; string reason = "";
            List<HomeNet> nets = new List<HomeNet>();
            if (on)
            {
                try { nets = NetsSource() ?? nets; } catch (Exception ex) { Diag.Note("HomeEngine", ex); }
                foreach (HomeNet n in nets) if (n.Verdict.State == "home" && HomeJudge.IsPrivateV4(n.Facts.Address) && n.Facts.Prefix >= 22 && n.Facts.Prefix <= 30) { pick = n; break; }
            }
            network = pick != null;
            string want = null, cidr = "", homeAddr = "";
            if (!HomeDoor.Enabled) reason = "The home Wi-Fi way is switched off (Settings > Network). Nothing listens on the home Wi-Fi.";
            else if (!access.Enabled) reason = "Phones are switched off (Devices > Let paired phones connect), so the home door is closed too.";
            else if (pick == null) reason = NotHomeText(nets);                                              // not on a marked home network: say that first, awake or resting
            else if (resting) reason = "The home Wi-Fi way is resting: another way of connecting is in charge now.";
            else
            {
                string tls = Tls13Support();
                if (tls != null) { reason = tls; tlsNote = tls; }
                else
                {
                    tlsNote = "";
                    if (DateTime.UtcNow >= fwRetryAfter) fwReason = "";
                    homeAddr = pick.Facts.Address;
                    cidr = HomeFirewall.Cidr(pick.Facts.Subnet, pick.Facts.Prefix);
                    if (cidr.Length == 0) reason = "This network's range is not one the home door can serve.";
                    else { Func<string, string> map = BindMap; want = map != null ? map(homeAddr) : homeAddr; }
                }
            }

            string key = want == null ? "" : want + "|" + cidr + "|" + Port;
            string oldBind, oldHome; bool changed;
            lock (sync) { changed = key != listenKey; oldBind = bind; oldHome = home; }
            if (changed)
            {
                bool wasListening;
                lock (sync) { wasListening = listener != null; if (listener != null) { try { listener.Stop(); } catch (Exception ex) { Diag.Note("HomeEngine", ex); } listener = null; } listenKey = ""; bind = ""; home = ""; }
                if (wasListening)
                {
                    if (access.PairingAddress == oldBind) access.ClosePairing();                       // a pairing window of a door that closed cannot be used
                    access.ClosePairSessions();
                    bool refused = false;
                    foreach (HomeNet n in nets) if (n.Verdict.State == "refused" && (n.Facts.Address == oldHome || n.Facts.Address == oldBind)) refused = true;
                    if (!on || refused) CloseAllLive();                                                // switched off, or the network is now refused: its connections end too
                }
                if (want != null)
                {
                    string rk = cidr + "|" + Port;
                    string err = null; bool fresh = false;
                    if (DateTime.UtcNow < fwRetryAfter) err = fwReason;
                    else if (!(ruleOn && ruleKey == rk)) { err = FirewallOn(cidr, Port); if (err == null) { ruleOn = true; ruleKey = rk; } else { fwRetryAfter = DateTime.UtcNow.AddSeconds(60); fwReason = err; fresh = true; } }
                    if (err != null)
                    {
                        reason = "Windows Firewall would not make the home door's rule (" + err + "). The door stays closed.";
                        if (fresh) { try { FirewallOff(); } catch (Exception ex) { Diag.Note("HomeEngine", ex); } }          // a half-made rule goes (once, not at every look)
                        ruleOn = false; ruleKey = "";
                    }
                    else
                    {
                        try
                        {
                            TcpListener l = new TcpListener(IPAddress.Parse(want), Port);
                            l.ExclusiveAddressUse = true;
                            l.Start(16);
                            lock (sync) { listener = l; listenKey = key; bind = want; home = homeAddr; prefix = pick.Facts.Prefix; netName = pick.Facts.Name ?? ""; }
                            string addr = want;
                            Thread t = new Thread(() => Accept(l, addr)); t.IsBackground = true; t.Name = "HomeDoor " + want; t.Start();
                            Say("Home door opened");
                        }
                        catch (Exception ex) { reason = "Port " + Port + " could not be opened on " + want + ": " + ex.Message; }
                    }
                }
                if (wasListening && want == null) Say("Home door closed");
            }
            bool listening;
            lock (sync) { listening = listener != null; why = listening ? "" : reason; }
            if (!listening && ruleOn) { try { FirewallOff(); } catch (Exception ex) { Diag.Note("HomeEngine", ex); } ruleOn = false; ruleKey = ""; }      // no door = no rule
        }

        private void Say(string line) { Action<string> l = Log; if (l != null) { try { l(line); } catch (Exception ex) { Diag.Note("HomeEngine", ex); } } }

        /// <summary>Ends every connection that is still open on this door.</summary>
        public void CloseAllLive()
        {
            List<TcpClient> all;
            lock (sync) { all = new List<TcpClient>(live); live.Clear(); }
            foreach (TcpClient c in all) { try { c.Close(); } catch (Exception ex) { Diag.Note("HomeEngine", ex); } }
        }

        /// <summary>The way is going to rest: an open pairing window that was made for this door is closed. True when one was.</summary>
        public bool ClosePairingHere()
        {
            string b; lock (sync) b = bind;
            if (b.Length > 0 && access.PairingAddress == b) { access.ClosePairing(); return true; }
            return false;
        }

        // ---------------- the door ----------------

        private void Accept(TcpListener l, string address)
        {
            while (!closed)
            {
                TcpClient c;
                try { c = l.AcceptTcpClient(); }
                catch (Exception) { return; }                                                                // stopped
                if (Interlocked.Increment(ref open) > MaxOpen) { Interlocked.Decrement(ref open); Interlocked.Increment(ref refusedCount); try { c.Close(); } catch (Exception ex) { Diag.Note("HomeEngine", ex); } continue; }
                ThreadPool.QueueUserWorkItem(_ => { try { Serve(c, address); } finally { Interlocked.Decrement(ref open); } });
            }
        }

        private bool RemoteAllowed(IPAddress ip)
        {
            Func<IPAddress, bool> f = AllowRemote;
            if (f != null) return f(ip);
            string h; int p; lock (sync) { h = home; p = prefix; }
            IPAddress a;
            if (p < 22 || p > 30 || !IPAddress.TryParse(h, out a) || ip.AddressFamily != AddressFamily.InterNetwork) return false;
            byte[] x = a.GetAddressBytes(), y = ip.GetAddressBytes();
            uint m = 0xFFFFFFFFu << (32 - p);
            uint u = ((uint)x[0] << 24) | ((uint)x[1] << 16) | ((uint)x[2] << 8) | x[3], v = ((uint)y[0] << 24) | ((uint)y[1] << 16) | ((uint)y[2] << 8) | y[3];
            return (u & m) == (v & m);
        }

        private void Serve(TcpClient c, string address)
        {
            string ra = ""; bool counted = false;
            try
            {
                IPAddress rip = ((IPEndPoint)c.Client.RemoteEndPoint).Address;
                ra = rip.ToString();
                if (!RemoteAllowed(rip)) { Interlocked.Increment(ref refusedCount); return; }                  // not from the home range: nothing, not even a handshake
                if (strikes.Locked(ra)) { Interlocked.Increment(ref refusedCount); return; }
                lock (sync)
                {
                    int n; perAddress.TryGetValue(ra, out n);
                    if (n >= MaxPerAddress) { Interlocked.Increment(ref refusedCount); return; }
                    perAddress[ra] = n + 1; counted = true; live.Add(c);
                }
                c.ReceiveTimeout = 4000; c.SendTimeout = 15000; c.NoDelay = true;
                PhoneAccess.RemoteNow = ra;
                TcpClient conn = c;
                using (Timer shake = new Timer(delegate { try { conn.Close(); } catch (Exception ex) { Diag.Note("HomeEngine", ex); } }, null, 10000, Timeout.Infinite))
                using (SslStream ssl = new SslStream(c.GetStream(), false))
                {
                    try { ssl.AuthenticateAsServer(access.ServerCertificate(address), false, Tls13Only, false); }
                    catch (Exception) { Interlocked.Increment(ref handshakeFailures); strikes.Strike(ra, Note); return; }   // an older TLS, a scanner, noise: nothing is said back
                    shake.Change(Timeout.Infinite, Timeout.Infinite);
                    if (ssl.SslProtocol != Tls13Only) { Interlocked.Increment(ref handshakeFailures); return; }                // never anything below TLS 1.3 (checked again, whatever was offered)
                    GuardStream g = new GuardStream(ssl, FirstRequestWindow, PreAuthHeaderBytes, (n, authed) => { Interlocked.Add(ref sent, n); if (!authed) Interlocked.Add(ref sentToStrangers, n); });
                    VeloraServer v = target();
                    if (v == null) return;
                    string who = ra;
                    v.ServeRemote(g, "https://" + address + ":" + Port, access, r => Admit(r, who, g, conn));
                }
            }
            catch (Exception ex) { Diag.Note("HomeEngine", ex); }
            finally
            {
                if (counted) lock (sync) { int n; if (perAddress.TryGetValue(ra, out n)) { if (n <= 1) perAddress.Remove(ra); else perAddress[ra] = n - 1; } live.Remove(c); }
                try { c.Close(); } catch (Exception ex) { Diag.Note("HomeEngine", ex); }
            }
        }

        private void Note(string t) { Say(t); }

        // ---------------- who is let in (plan 12D) ----------------

        private static bool PairingPage(string p)
        {
            return p == "/" || p == "/index.html" || p.StartsWith("/app/", StringComparison.Ordinal) || p == "/manifest.webmanifest" || p == "/sw.js" || p == "/favicon.ico"
                || p == "/api/phone/me" || p == "/api/v1/hello" || p == "/api/state" || p == "/velora.apk" || PhoneCerts.For(p) != null;
        }

        // 7.1.1: a phone's browser asks for the app's name and icons WITHOUT the pairing cookie when it installs Velora as an app. The home door
        // answered nothing, so "Install" said "This app cannot be installed" (seen on the owner's phone). Those few public pictures are now also
        // given to an address a paired phone has just used; everyone else still gets no answer at all.
        private static readonly TimeSpan KnownFor = TimeSpan.FromMinutes(10);
        private readonly Dictionary<string, DateTime> knownAddress = new Dictionary<string, DateTime>();

        private static bool InstallAsset(string p) { return p == "/manifest.webmanifest" || p == "/favicon.ico" || p.StartsWith("/app/icons/", StringComparison.Ordinal); }

        private static long ContentLength(HttpReq r) { long n; return long.TryParse(Http.Header(r, "Content-Length"), out n) ? n : 0; }

        /// <summary>Looks at one request's headers (nothing else has been read yet). False = hang up, sending nothing.</summary>
        internal bool Admit(HttpReq r, string remote, GuardStream g, TcpClient conn)
        {
            r.HomeDoor = true;
            string cookie = Http.Header(r, "Cookie");
            string cookieDevice;
            access.DeviceFromRequest(cookie, out cookieDevice);
            if (cookieDevice != null)                                                                         // a paired phone (data still needs its proof: the shared code answers that)
            {
                g.Authed = true; try { conn.ReceiveTimeout = 20000; } catch (Exception ex) { Diag.Note("HomeEngine", ex); }
                strikes.Good(remote);
                lock (sync) { if (knownAddress.Count > 64) knownAddress.Clear(); knownAddress[remote] = DateTime.UtcNow; }
                return true;
            }
            string p = r.Path ?? "";
            if (ContentLength(r) > PreAuthBodyBytes || Http.Header(r, "Transfer-Encoding").Length > 0) return Silent(remote);
            if (p == "/pair" || p.StartsWith("/api/pair/", StringComparison.Ordinal))
            {
                if (DateTime.UtcNow < pairLockUntil) return Silent(remote);                                  // locked for every source
                if (access.PairingValid(Http.Arg(r, "c"))) { g.Rearm(); return true; }
                WrongTry(remote);
                return Silent(remote);
            }
            if (r.Method == "GET" && PairingPage(p) && access.PairSessionOk(cookie)) { g.Rearm(); return true; }
            if (r.Method == "GET" && InstallAsset(p))
            {
                DateTime seen; bool known;
                lock (sync) known = knownAddress.TryGetValue(remote, out seen) && DateTime.UtcNow - seen < KnownFor;
                if (known) { g.Rearm(); return true; }
            }
            return Silent(remote);
        }

        private bool Silent(string remote)
        {
            Interlocked.Increment(ref silentCount);
            strikes.Strike(remote, Note);
            return false;
        }

        private void WrongTry(string remote)
        {
            bool locked = false; bool notify = false;
            lock (sync)
            {
                DateTime now = DateTime.UtcNow;
                wrongCodes.RemoveAll(t => now - t > TimeSpan.FromMinutes(5));
                wrongCodes.Add(now);
                if (wrongCodes.Count >= WrongCodesBeforeLock) { pairLockUntil = now + PairLock; wrongCodes.Clear(); locked = true; }
                else if (now - lastWrongNote > TimeSpan.FromMinutes(2)) { lastWrongNote = now; notify = true; }
            }
            if (locked)
            {
                access.ClosePairing();
                Say("Home door: pairing locked for 5 minutes after wrong codes");
                Notify("Pairing on the home Wi-Fi is locked", "A device on your home Wi-Fi tried a wrong or expired pairing code several times. Pairing on the home Wi-Fi is locked for 5 minutes, for every phone. Nothing was allowed. If it was you, wait and make a new code.");
            }
            else if (notify)
            {
                Say("Home door: a pairing try with a wrong code");
                Notify("Someone tried to pair on your home Wi-Fi", "A device on your home Wi-Fi tried to pair with a wrong or expired code. Nothing was allowed. If it was not you, nobody can pair without the code in your QR.");
            }
        }

        private void Notify(string title, string text) { Action<string, string> n = Notice; if (n != null) { try { n(title, text); } catch (Exception ex) { Diag.Note("HomeEngine", ex); } } }

        /// <summary>True while pairing on the home door is locked after wrong codes (every source).</summary>
        public bool PairingLocked { get { return DateTime.UtcNow < pairLockUntil; } }
        /// <summary>Tests: end the lock.</summary>
        internal void ClearPairLock() { pairLockUntil = DateTime.MinValue; }

        /// <summary>Per-address strikes: 8 silent closes in a minute pause that address for 60 s, doubling to 15 minutes. A paired phone's good request clears it.</summary>
        private sealed class Strikes
        {
            private sealed class S { public int Count, Level; public DateTime Start, Until; }
            private readonly Dictionary<string, S> map = new Dictionary<string, S>();
            public bool Locked(string a) { lock (map) { S s; return map.TryGetValue(a, out s) && DateTime.UtcNow < s.Until; } }
            public void Good(string a) { lock (map) map.Remove(a); }
            public void Strike(string a, Action<string> note)
            {
                bool first = false;
                lock (map)
                {
                    S s;
                    if (!map.TryGetValue(a, out s))
                    {
                        if (map.Count > 400) { foreach (string k in new List<string>(map.Keys)) if (DateTime.UtcNow > map[k].Until + TimeSpan.FromMinutes(30)) map.Remove(k); if (map.Count > 400) return; }
                        map[a] = s = new S { Start = DateTime.UtcNow };
                    }
                    if (DateTime.UtcNow - s.Start > TimeSpan.FromMinutes(1)) { s.Start = DateTime.UtcNow; s.Count = 0; }
                    if (++s.Count < StrikeLimit) return;
                    s.Count = 0; s.Start = DateTime.UtcNow;
                    s.Until = DateTime.UtcNow.AddSeconds(Math.Min(900, 60 * Math.Pow(2, Math.Min(4, s.Level)))); first = s.Level == 0; s.Level++;
                }
                if (first && note != null) note("Home door: an address was paused (it kept knocking without a paired phone's key)");
            }
            public void Clear() { lock (map) map.Clear(); }
            public bool AnyLocked() { lock (map) { foreach (S s in map.Values) if (DateTime.UtcNow < s.Until) return true; return false; } }
        }

        public bool AnyAddressPaused { get { return strikes.AnyLocked(); } }
        /// <summary>Tests: ask the firewall again at once.</summary>
        internal void ClearFirewallBackoff() { fwRetryAfter = DateTime.MinValue; fwReason = ""; }
        /// <summary>Tests: forget the paused addresses.</summary>
        internal void ClearStrikes() { strikes.Clear(); }

        // ---------------- plain status for the laptop's Settings page ----------------

        public string StatusJson()
        {
            string a, w, rule, r; int pfx;
            lock (sync) { a = bind; w = why; rule = ruleOn ? HomeFirewall.RuleName : ""; pfx = prefix; }
            r = a.Length > 0 ? Range : "";
            return "{\"enabled\":" + (Enabled ? "true" : "false") + ",\"resting\":" + (resting ? "true" : "false") + ",\"network\":" + (network ? "true" : "false")
                + ",\"listening\":" + (a.Length > 0 ? "true" : "false") + ",\"address\":" + Http.Json(a) + ",\"port\":" + Port + ",\"range\":" + Http.Json(r) + ",\"why\":" + Http.Json(w)
                + ",\"tls\":" + Http.Json(a.Length > 0 ? "TLS 1.3 only" : "TLS 1.3 only (when the door is open)") + ",\"tlsProblem\":" + Http.Json(tlsNote)
                + ",\"rule\":" + Http.Json(rule) + ",\"open\":" + OpenCount + ",\"pairLocked\":" + (PairingLocked ? "true" : "false") + ",\"paused\":" + (AnyAddressPaused ? "true" : "false") + "}";
        }

        public string NetworkName { get { lock (sync) return netName; } }
        public string HomeAddress { get { lock (sync) return home; } }
        public int PrefixLength { get { lock (sync) return prefix; } }

        public void Dispose()
        {
            closed = true;
            TcpListener l;
            lock (sync) { l = listener; listener = null; listenKey = ""; bind = ""; }
            if (l != null) { try { l.Stop(); } catch (Exception ex) { Diag.Note("HomeEngine", ex); } }
            CloseAllLive();
            access.ClosePairSessions();
            if (ruleOn) { try { FirewallOff(); } catch (Exception ex) { Diag.Note("HomeEngine", ex); } ruleOn = false; }
        }
    }

    /// <summary>The home Wi-Fi engine behind the Link contract (Link.cs): the Conductor wakes it and rests it like the hotspot way.</summary>
    internal sealed class HomeLink : ILink
    {
        private readonly HomeEngine engine; private readonly Func<bool> busy;
        public HomeLink(HomeEngine engine, Func<bool> busy) { this.engine = engine; this.busy = busy; }
        public string Id { get { return "home"; } }
        public string Label { get { return "Home Wi-Fi"; } }
        public bool Enabled { get { return engine.Enabled; } }
        public bool NetworkPresent { get { return engine.NetworkPresent; } }
        public bool Busy { get { try { return busy != null && busy(); } catch (Exception ex) { Diag.Note("HomeLink", ex); return false; } } }
        public LinkState State { get { return !engine.Enabled ? LinkState.Off : engine.Resting ? LinkState.Resting : LinkState.Active; } }

        public void Wake()
        {
            if (!engine.Resting) return;
            engine.SetResting(false);
            engine.Refresh();
        }

        public string Rest()
        {
            if (engine.Resting) return null;
            engine.SetResting(true);
            bool pairing = engine.ClosePairingHere();
            engine.Refresh();
            return pairing ? "A pairing window on the home Wi-Fi way was closed." : null;
        }

        public void EndLive() { engine.CloseAllLive(); }
        public void Refresh() { engine.Refresh(); }
    }
}
