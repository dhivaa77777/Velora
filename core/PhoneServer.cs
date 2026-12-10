// SecureFolder - PhoneServer.cs
// The phone door's listener: HTTPS on the phone port (ports.txt, 8766 by default), ONLY on the laptop's addresses on networks you marked "Private" in
// Windows (Settings > Network > your hotspot > Private network) and only while "Phones" is switched on. Never on a
// Public network (college Wi-Fi, cafés), never on loopback, never on the internet. Each encrypted connection is handed
// to whatever answers Muse right now (the open folder's door, or the gate) - see MuseDoor.Phone.cs.
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Threading;

namespace SecureFolder
{
    internal sealed class PhoneServer : IDisposable
    {
        private readonly PhoneAccess access;
        private readonly Func<VeloraServer> target;                         // the Velora server (agent)
        private readonly Dictionary<string, TcpListener> listeners = new Dictionary<string, TcpListener>();
        private readonly object sync = new object();
        private volatile bool closed;
        private string why = "Phones are switched off.";

        public PhoneServer(PhoneAccess access, Func<VeloraServer> target)
        {
            this.access = access;
            this.target = target;
            access.Addresses = () => { lock (sync) return new List<string>(listeners.Keys); };
            access.Why = () => why;
            access.PublicNets = () => { lock (sync) return new List<string>(publicIdx.Keys); };
            access.MakePrivate = MakePrivate;
            access.NetworkName = a => { lock (sync) { string n; return a != null && addrName.TryGetValue(a, out n) ? n : ""; } };
        }

        // 4.5.3: the door's address -> the Windows name of its network (without Windows' counter). A phone is named after its hotspot.
        private readonly Dictionary<string, string> addrName = new Dictionary<string, string>();

        // 4.5.3: connected networks Windows calls Public (name -> interface number), from the last look. Never a blocked (college) network.
        private readonly Dictionary<string, int> publicIdx = new Dictionary<string, int>();
        private readonly Dictionary<string, DateTime> autoTried = new Dictionary<string, DateTime>();

        /// <summary>Marks a connected Public network Private through the helper. Null = done, otherwise the reason it was not.</summary>
        public string MakePrivate(string name)
        {
            int index;
            lock (sync) { if (!publicIdx.TryGetValue(name ?? "", out index)) return "That network is not listed as Public any more."; }
            string err = Helper.Try("NETPRIVATE", index.ToString(), name);
            if (err == null) { try { Refresh(); } catch (System.Exception dx) { Diag.Note("PhoneServer", dx); } }
            return err;
        }

        private readonly object refreshSync = new object();

        /// <summary>Called every few seconds (agent heartbeat): opens / closes listeners to match the Private networks now.</summary>
        public void Refresh() { lock (refreshSync) RefreshOnce(); }

        private void RefreshOnce()
        {
            if (closed) return;
            List<string> want = new List<string>();
            string reason;
            if (!access.Enabled) reason = "Phones are switched off.";
            else
            {
                List<string> publicNets;
                Dictionary<string, int> idx;
                want = PrivateAddresses(out publicNets, out idx);
                lock (sync) { publicIdx.Clear(); foreach (KeyValuePair<string, int> kv in idx) if (publicNets.Contains(kv.Key)) publicIdx[kv.Key] = kv.Value; }
                // a hotspot the owner trusts is marked Private by itself (once a minute at most per network: a refusal is not retried in a loop)
                foreach (string n in new List<string>(publicNets))
                {
                    DateTime last;
                    if (!access.IsTrustedHotspot(n) || (autoTried.TryGetValue(n, out last) && DateTime.UtcNow - last < TimeSpan.FromMinutes(1))) continue;
                    autoTried[n] = DateTime.UtcNow;
                    int index;
                    string err = publicIdx.TryGetValue(n, out index) ? Helper.Try("NETPRIVATE", index.ToString(), n) : "gone";
                    if (err != null) { Program.Trace("trusted hotspot not marked Private: " + err); continue; }
                    want = PrivateAddresses(out publicNets, out idx);                       // look again: it is Private now
                    lock (sync) { publicIdx.Clear(); foreach (KeyValuePair<string, int> kv in idx) if (publicNets.Contains(kv.Key)) publicIdx[kv.Key] = kv.Value; }
                    break;
                }
                reason = want.Count > 0 ? "" : publicNets.Count > 0
                    ? "\"" + string.Join("\", \"", publicNets.ToArray()) + "\" is a Public network in Windows. Make it Private (Settings > Network > Wi-Fi > " + publicNets[0] + " > Private network) to use Muse on your phone."
                    : "The laptop is not on a Private network (connect it to your phone's hotspot).";
            }
            lock (sync)
            {
                foreach (string a in new List<string>(listeners.Keys))
                    if (!want.Contains(a)) { try { listeners[a].Stop(); } catch (System.Exception dx) { Diag.Note("PhoneServer", dx); } listeners.Remove(a); }
                foreach (string a in want)
                {
                    if (listeners.ContainsKey(a)) continue;
                    try
                    {
                        TcpListener l = new TcpListener(IPAddress.Parse(a), PhoneAccess.Port);
                        l.ExclusiveAddressUse = true;
                        l.Start(32);
                        listeners[a] = l;
                        string addr = a;
                        Thread t = new Thread(() => Accept(l, addr)); t.IsBackground = true; t.Name = "PhoneDoor " + a; t.Start();
                    }
                    catch (Exception ex) { reason = "Port " + PhoneAccess.Port + " could not be opened on " + a + ": " + ex.Message; }
                }
                why = listeners.Count > 0 ? "" : reason;
            }
        }

        /// <summary>
        /// The laptop's IPv4 addresses on networks whose Windows network category is Private (Windows' network profiles,
        /// MSFT_NetConnectionProfile), and the names of connected networks that are Public.
        /// </summary>
        private List<string> PrivateAddresses(out List<string> publicNets, out Dictionary<string, int> publicIdx)
        {
            Dictionary<string, string> names;
            List<string> r = PrivateAddresses(out publicNets, out publicIdx, out names);
            lock (sync) { addrName.Clear(); foreach (KeyValuePair<string, string> kv in names) addrName[kv.Key] = kv.Value; }
            return r;
        }

        private static List<string> PrivateAddresses(out List<string> publicNets, out Dictionary<string, int> publicIdx, out Dictionary<string, string> addrNames)
        {
            List<string> result = new List<string>();
            addrNames = new Dictionary<string, string>();
            publicNets = new List<string>();
            publicIdx = new Dictionary<string, int>();                    // Public network name -> interface number (to mark it Private)
            // Windows' own network profiles (the same list as Settings > Network): interface number -> Public / Private / Domain
            HashSet<int> privateIfs = new HashSet<int>();
            Dictionary<int, string> names = new Dictionary<int, string>();
            try
            {
                using (System.Management.ManagementObjectSearcher q = new System.Management.ManagementObjectSearcher(@"root\StandardCimv2", "SELECT InterfaceIndex, NetworkCategory, Name FROM MSFT_NetConnectionProfile"))
                    foreach (System.Management.ManagementObject mo in q.Get())
                    {
                        int index = Convert.ToInt32(mo["InterfaceIndex"]), category = Convert.ToInt32(mo["NetworkCategory"]);   // 0 public, 1 private, 2 domain
                        string pname = Convert.ToString(mo["Name"]);
                        names[index] = pname;
                        if (category == 1) privateIfs.Add(index);
                        else if (category == 0) { if (!publicNets.Contains(pname)) publicNets.Add(pname); publicIdx[pname] = index; }
                    }
            }
            catch (Exception ex) { Program.Trace("network profiles failed: " + ex.Message); }
            List<string> extra = NetGuard.Extra();
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                IPv4InterfaceProperties v4 = null;
                try { v4 = ni.GetIPProperties().GetIPv4Properties(); } catch (System.Exception dx) { Diag.Note("PhoneServer", dx); }
                if (v4 == null) continue;
                string profile; names.TryGetValue(v4.Index, out profile);
                // the college network (a blocked network, under any name) is never used, even when Windows calls it Private
                if (NetGuard.IsBlocked(ni, profile, extra)) { Program.Trace("phone door: skipped a blocked network"); publicNets.Remove(profile ?? ""); continue; }
                if (!privateIfs.Contains(v4.Index)) continue;
                foreach (UnicastIPAddressInformation ip in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ip.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    byte[] b = ip.Address.GetAddressBytes();
                    bool isPrivate = b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
                    if (isPrivate) { result.Add(ip.Address.ToString()); addrNames[ip.Address.ToString()] = PhoneAccess.HotspotBase(profile); }      // the certificate authority only covers private ranges
                }
            }
            return result;
        }

        private void Accept(TcpListener l, string address)
        {
            while (!closed)
            {
                TcpClient c;
                try { c = l.AcceptTcpClient(); }
                catch { return; }                                          // stopped
                // 4.5.1: at most 48 phone connections at once (a flood from one hotspot cannot starve the laptop)
                if (Interlocked.Increment(ref open) > MaxOpen) { Interlocked.Decrement(ref open); try { c.Close(); } catch (System.Exception dx) { Diag.Note("PhoneServer", dx); } continue; }
                ThreadPool.QueueUserWorkItem(_ => { try { Serve(c, address); } finally { Interlocked.Decrement(ref open); } });
            }
        }

        private int open;
        internal const int MaxOpen = 48;

        private void Serve(TcpClient c, string address)
        {
            using (c)
            {
                try
                {
                    c.ReceiveTimeout = 20000; c.SendTimeout = 30000; c.NoDelay = true;
                    string ra = null; try { ra = ((IPEndPoint)c.Client.RemoteEndPoint).Address.ToString(); } catch (System.Exception dx) { Diag.Note("PhoneServer", dx); }
                    PhoneAccess.RemoteNow = ra;
                    if (access.IsLockedOut(ra)) return;                    // 6.1 (WP-17): a paused address is refused before the handshake
                    using (SslStream ssl = new SslStream(c.GetStream(), false))
                    {
                        ssl.AuthenticateAsServer(access.ServerCertificate(address), false, SslProtocols.None /* Windows picks: TLS 1.2 / 1.3 */, false);
                        VeloraServer v = target();
                        if (v == null) return;
                        v.ServeRemote(ssl, "https://" + address + ":" + PhoneAccess.Port, access);
                    }
                }
                catch (Exception ex) { Program.Trace("phone connection: " + ex.Message); }
            }
        }

        public void Dispose()
        {
            closed = true;
            lock (sync) { foreach (TcpListener l in listeners.Values) try { l.Stop(); } catch (System.Exception dx) { Diag.Note("PhoneServer", dx); } listeners.Clear(); }
        }
    }
}
