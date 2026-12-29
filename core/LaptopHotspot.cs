// Velora 7.2.0 - LaptopHotspot.cs: the PC's OWN hotspot, for routers that stop Wi-Fi devices from seeing each other. The PC stays on its
// Wi-Fi and also makes a small network of its own (Windows "Wi-Fi Direct", legacy mode: any phone joins it like a normal Wi-Fi). It shares
// no internet. Only offered on a PC that can do it (asked every time, so a USB Wi-Fi added later counts), only while the owner switched it
// on and phones are allowed, and never while this PC is on a blocked or work network. The hotspot stops by itself when Velora stops.
using System;
using System.Collections.Generic;
using System.IO;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    /// <summary>The radio itself, apart from the rules, so the tests can use a pretend one.</summary>
    internal abstract class HotspotRadio
    {
        /// <summary>This PC has a Wi-Fi adapter that can make a hotspot.</summary>
        public abstract bool Capable { get; }
        public abstract bool Running { get; }
        /// <summary>Starts it. Null = started, otherwise why not, in words.</summary>
        public abstract string Start(string name, string password);
        public abstract void Stop();
        /// <summary>The PC's address inside its own hotspot; "" until Windows has given it one.</summary>
        public abstract string Address { get; }
    }

    /// <summary>Windows' own Wi-Fi Direct, reached by reflection (this code is compiled without the Windows Runtime references).</summary>
    internal sealed class WindowsHotspotRadio : HotspotRadio
    {
        private const string Lib = ", Windows.Devices.WiFiDirect, ContentType=WindowsRuntime";
        private object publisher;
        private object listener, ticket;                                                     // 7.6.2: who hears a phone asking to join
        private readonly Dictionary<string, object> joined = new Dictionary<string, object>();   // phones taken up, held while the hotspot runs
        private bool capable;
        private DateTime asked = DateTime.MinValue;

        public override bool Capable
        {
            get
            {
                if (DateTime.UtcNow - asked < TimeSpan.FromSeconds(60)) return capable;
                bool found = false;
                try
                {
                    // "vwifimp" is the driver of Windows' Wi-Fi Direct adapter: the same word in every language
                    using (ManagementObjectSearcher q = new ManagementObjectSearcher("SELECT ServiceName FROM Win32_NetworkAdapter WHERE ServiceName='vwifimp'"))
                        foreach (ManagementObject mo in q.Get()) found = true;
                }
                catch (Exception ex) { Program.Trace("laptop hotspot: adapters not read: " + ex.Message); }
                capable = found; asked = DateTime.UtcNow;
                return found;
            }
        }

        public override bool Running
        {
            get
            {
                if (publisher == null) return false;
                try { return Convert.ToInt32(Get(publisher, "Status")) == 1; }        // 0 made, 1 started, 2 stopped, 3 given up
                catch (Exception ex) { Diag.Note("LaptopHotspot", ex); return false; }
            }
        }

        public override string Start(string name, string password)
        {
            if (Running) return null;
            Stop();
            try
            {
                Type pt = Type.GetType("Windows.Devices.WiFiDirect.WiFiDirectAdvertisementPublisher" + Lib, true);
                Type ct = Type.GetType("Windows.Security.Credentials.PasswordCredential, Windows.Security.Credentials, ContentType=WindowsRuntime", true);
                object p = Activator.CreateInstance(pt);
                object ad = Get(p, "Advertisement");
                Set(ad, "IsAutonomousGroupOwnerEnabled", true);
                object legacy = Get(ad, "LegacySettings");
                Set(legacy, "IsEnabled", true);
                Set(legacy, "Ssid", name);
                object cred = Activator.CreateInstance(ct);
                Set(cred, "Password", password);
                Set(legacy, "Passphrase", cred);
                Listen();                                                                    // before it starts: the first phone too
                pt.GetMethod("Start").Invoke(p, null);
                publisher = p;
                for (int i = 0; i < 40 && Convert.ToInt32(Get(p, "Status")) == 0; i++) System.Threading.Thread.Sleep(100);
                if (Running)
                {
                    for (int i = 0; i < 60 && Address.Length == 0; i++) System.Threading.Thread.Sleep(100);   // Windows takes a moment to give it the address
                    return null;
                }
                Stop();
                return "Windows did not start the hotspot. Check that Wi-Fi is on and Windows' own Mobile hotspot is off.";
            }
            catch (Exception ex)
            {
                Exception e = ex.InnerException ?? ex;
                Stop();
                return "Windows could not make a hotspot here: " + e.Message;
            }
        }

        public override void Stop()
        {
            object p = publisher; publisher = null;
            Unlisten();
            if (p == null) return;
            try { p.GetType().GetMethod("Stop").Invoke(p, null); } catch (Exception ex) { Diag.Note("LaptopHotspot", ex); }
        }

        /// <summary>7.6.2: WINDOWS DROPS A PHONE AFTER TWO MINUTES unless the program that made the hotspot takes the connection up.
        /// Velora never did: the phone joined, lost the hotspot exactly two minutes later, and after a few rounds said "Request rejected".</summary>
        internal bool Listen()
        {
            if (listener != null) return true;
            try
            {
                Type lt = Type.GetType("Windows.Devices.WiFiDirect.WiFiDirectConnectionListener" + Lib, true);
                object l = Activator.CreateInstance(lt);
                EventInfo asked = lt.GetEvent("ConnectionRequested");
                Delegate heard = Delegate.CreateDelegate(asked.EventHandlerType, this, typeof(WindowsHotspotRadio).GetMethod("Asked", BindingFlags.Instance | BindingFlags.NonPublic));
                // (a Windows event cannot be added with AddEventHandler: its add method is called itself, and gives back what removes it)
                ticket = asked.GetAddMethod().Invoke(l, new object[] { heard });
                listener = l;
                return true;
            }
            catch (Exception ex) { Diag.Note("LaptopHotspot", ex.InnerException ?? ex); return false; }
        }

        private void Unlisten()
        {
            object l = listener; listener = null;
            if (l != null)
                try { l.GetType().GetEvent("ConnectionRequested").GetRemoveMethod().Invoke(l, new object[] { ticket }); }
                catch (Exception ex) { Diag.Note("LaptopHotspot", ex.InnerException ?? ex); }
            lock (joined) { foreach (object d in joined.Values) Release(d); joined.Clear(); }
        }

        // Windows calls this (object, object stand for its own two types): a phone asks to join
        private void Asked(object sender, object args)
        {
            try
            {
                object request = args.GetType().GetMethod("GetConnectionRequest").Invoke(args, null);
                string id = (string)Get(Get(request, "DeviceInformation"), "Id");
                ThreadPool.QueueUserWorkItem(delegate
                {
                    string err = Accept(id);
                    Program.Trace("laptop hotspot: a phone asked to join: " + (err == null ? "taken up" : err));
                    Release(request);
                });
            }
            catch (Exception ex) { Diag.Note("LaptopHotspot", ex.InnerException ?? ex); }
        }

        /// <summary>Takes up one phone's connection. Null = done, otherwise why not.</summary>
        internal string Accept(string id)
        {
            try
            {
                lock (joined) { object old; if (joined.TryGetValue(id, out old)) { Release(old); joined.Remove(id); } }   // the same phone again
                Type dt = Type.GetType("Windows.Devices.WiFiDirect.WiFiDirectDevice" + Lib, true);
                MethodInfo from = dt.GetMethod("FromIdAsync", new Type[] { typeof(string) });
                object op = from.Invoke(null, new object[] { id });
                PropertyInfo status = from.ReturnType.GetInterface("Windows.Foundation.IAsyncInfo").GetProperty("Status");
                int now = 0;                                                                 // 0 working, 1 done, 2 cancelled, 3 failed
                for (int i = 0; i < 300 && (now = Convert.ToInt32(status.GetValue(op, null))) == 0; i++) Thread.Sleep(100);
                if (now != 1) return "Windows did not take it up (" + now + ")";
                object device = from.ReturnType.GetMethod("GetResults").Invoke(op, null);
                if (device == null) return "Windows gave no connection";
                lock (joined) joined[id] = device;
                return null;
            }
            catch (Exception ex) { return (ex.InnerException ?? ex).Message; }
        }

        private static void Release(object thing)
        {
            try { IDisposable d = thing as IDisposable; if (d != null) d.Dispose(); }
            catch (Exception ex) { Diag.Note("LaptopHotspot", ex); }
        }

        public override string Address
        {
            get
            {
                if (!Running) return "";
                try
                {
                    foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                    {
                        if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                        foreach (UnicastIPAddressInformation ip in ni.GetIPProperties().UnicastAddresses)
                        {
                            if (ip.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                            string a = ip.Address.ToString();
                            if (a == "192.168.137.1") return a;                            // the address Windows gives a PC inside its own hotspot
                        }
                    }
                }
                catch (Exception ex) { Diag.Note("LaptopHotspot", ex); }
                return "";
            }
        }

        private static object Get(object o, string name) { return o.GetType().GetProperty(name).GetValue(o, null); }
        private static void Set(object o, string name, object value) { o.GetType().GetProperty(name).SetValue(o, value, null); }
    }

    /// <summary>The owner's switch, the hotspot's name and password, and the rules for when it may run.</summary>
    internal sealed class LaptopHotspot : IDisposable
    {
        private readonly string dir;
        private readonly HotspotRadio radio;
        private readonly object sync = new object();
        private string why = "";

        public LaptopHotspot(string folder, HotspotRadio radio) { dir = folder; this.radio = radio; }

        private string SwitchFile { get { return Path.Combine(dir, "laptop-hotspot"); } }
        private string NameFile { get { return Path.Combine(dir, "laptop-hotspot-name"); } }

        public bool Capable { get { return radio.Capable; } }
        public bool On { get { return File.Exists(SwitchFile); } }
        public bool Running { get { return radio.Running; } }
        public string Address { get { return radio.Address; } }
        public string Why { get { lock (sync) return why; } }
        public string Name { get { return Saved()[0]; } }
        public string Password { get { return Saved()[1]; } }

        public void Turn(bool on)
        {
            lock (sync)
            {
                if (on) { Directory.CreateDirectory(dir); File.WriteAllText(SwitchFile, "1"); }
                else { if (File.Exists(SwitchFile)) File.Delete(SwitchFile); radio.Stop(); why = ""; }
            }
        }

        /// <summary>The name and password are made once and kept, so a phone that joined before joins again by itself.</summary>
        private string[] Saved()
        {
            lock (sync)
            {
                try
                {
                    if (File.Exists(NameFile))
                    {
                        string[] f = File.ReadAllLines(NameFile);
                        if (f.Length >= 2 && f[0].Length > 0 && f[1].Length >= 8) return new string[] { f[0], f[1] };
                    }
                }
                catch (Exception ex) { Diag.Note("LaptopHotspot", ex); }
                string[] made = new string[] { "Velora-" + Pick(4), Pick(12) };
                try { Directory.CreateDirectory(dir); File.WriteAllLines(NameFile, made); } catch (Exception ex) { Diag.Note("LaptopHotspot", ex); }
                return made;
            }
        }

        private static string Pick(int length)
        {
            const string letters = "abcdefghjkmnpqrstuvwxyz23456789";       // no letters or digits that look alike
            byte[] raw = new byte[length];
            using (RandomNumberGenerator g = RandomNumberGenerator.Create()) g.GetBytes(raw);
            StringBuilder b = new StringBuilder();
            foreach (byte x in raw) b.Append(letters[x % letters.Length]);
            return b.ToString();
        }

        /// <summary>Makes the radio match the switch and the rules. Returns the address phones reach the PC on, "" when it is not up.</summary>
        /// <param name="phonesAllowed">"Let paired phones connect" is on.</param>
        /// <param name="refused">Why the network this PC is on forbids a hotspot; "" when nothing does.</param>
        public string Keep(bool phonesAllowed, string refused)
        {
            lock (sync)
            {
                if (!On) { radio.Stop(); why = ""; return ""; }
                if (!phonesAllowed) { radio.Stop(); why = "Phones are switched off."; return ""; }
                if (!string.IsNullOrEmpty(refused)) { radio.Stop(); why = refused; return ""; }
                if (!radio.Capable) { radio.Stop(); why = "This PC has no Wi-Fi that can make a hotspot."; return ""; }
                if (!radio.Running)
                {
                    string[] s = Saved();
                    string err = radio.Start(s[0], s[1]);
                    if (err != null) { why = err; return ""; }
                }
                string address = radio.Address;
                why = address.Length > 0 ? "" : "The hotspot is starting…";
                return address;
            }
        }

        public void Dispose() { lock (sync) radio.Stop(); }
    }
}
