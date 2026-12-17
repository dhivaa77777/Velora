// Velora 6.3 - Beam.Wifi.cs: which Wi-Fi band this laptop is on (2.4 GHz is slow, 5 GHz is about four times faster), so Beam can say why a transfer is as fast as it is.
// Read with Windows' own "netsh wlan show interfaces" (read only, nothing is changed), at most every 20 seconds, in the background. No network name is kept or shown.
// 6.8: that command prints ONE BLOCK PER Wi-Fi adapter. A laptop with two adapters (two networks, two phones) used to show the first connected one for everybody.
// Now every block is read, the door address a phone connected to is matched to its adapter (System.Net.NetworkInformation), and the phone is shown THAT adapter's
// band, rate and signal. A phone on a cable, on a hotspot-sharing adapter or on an address that is not Wi-Fi gets no label at all (null), never a wrong one.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    /// <summary>One block of "netsh wlan show interfaces": one Wi-Fi adapter.</summary>
    internal sealed class WifiAdapter
    {
        public string Name = "", Description = "", Guid = "", Band = "", Radio = "";
        public string Ssid = "", Auth = "";                 // 6.8.10: what the home-network judge reads (the SSID is never sent or logged; Auth is e.g. "WPA2-Personal")
        public bool Connected;
        public int Channel, Rate, Signal;

        public string Json()
        {
            string band = Band;
            if (string.IsNullOrEmpty(band) && Channel > 0) band = Channel <= 14 ? "2.4 GHz" : "5 GHz";
            return "{\"band\":" + Http.Json(band ?? "") + ",\"channel\":" + Channel + ",\"rate\":" + Rate + ",\"signal\":" + Signal + ",\"radio\":" + Http.Json(Radio ?? "") + "}";
        }
    }

    internal static class BeamWifi
    {
        private static string json = "null";
        private static List<WifiAdapter> adapters = new List<WifiAdapter>();
        private static DateTime asked = DateTime.MinValue;
        private static int busy;

        /// <summary>The first connected adapter: {"band":"5 GHz","channel":161,"rate":866,"signal":87,"radio":"802.11ac"} or null (not on Wi-Fi / cannot be read).</summary>
        public static string Json()
        {
            Touch();
            return json;
        }

        /// <summary>The Wi-Fi of the adapter that carries the connection to <paramref name="address"/> (the laptop's own address a phone connected to), or "null" when that is not a connected Wi-Fi adapter.</summary>
        public static string JsonFor(string address)
        {
            Touch();
            string[] who = null;
            try { Func<string, string[]> f = AdapterOf; who = f != null ? f(address) : null; } catch (System.Exception dx) { Diag.Note("Beam.Wifi", dx); }
            if (who == null) return "null";
            List<WifiAdapter> list = adapters;
            return Pick(list, who[0], who.Length > 1 ? who[1] : "");
        }

        /// <summary>Every connected adapter as [{"adapter":"Wi-Fi 2","band":...}] (the laptop's own pages list them all).</summary>
        public static string JsonAll()
        {
            Touch();
            StringBuilder sb = new StringBuilder("[");
            bool first = true;
            foreach (WifiAdapter a in adapters)
            {
                if (!a.Connected) continue;
                if (!first) sb.Append(','); first = false;
                string j = a.Json();
                sb.Append("{\"adapter\":").Append(Http.Json(a.Name)).Append(',').Append(j.Substring(1));
            }
            return sb.Append(']').ToString();
        }

        private static void Touch()
        {
            if (DateTime.UtcNow - asked > TimeSpan.FromSeconds(20) && Interlocked.CompareExchange(ref busy, 1, 0) == 0)
            {
                asked = DateTime.UtcNow;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { Feed(ReadText()); } catch (System.Exception dx) { Diag.Note("Beam.Wifi", dx); }
                    finally { Interlocked.Exchange(ref busy, 0); }
                });
            }
        }

        /// <summary>Takes the text of "netsh wlan show interfaces" (null = could not be read) and remembers what it says. The tests feed it directly.</summary>
        internal static void Feed(string text)
        {
            json = text == null ? "null" : Parse(text);
            adapters = text == null ? new List<WifiAdapter>() : ParseAll(text);
            asked = DateTime.UtcNow;
        }

        /// <summary>Maps an address of this laptop to { adapter name, adapter id } (null = unknown). Replaceable by the tests.</summary>
        public static Func<string, string[]> AdapterOf = DefaultAdapterOf;

        private static string[] DefaultAdapterOf(string address)
        {
            IPAddress ip;
            if (string.IsNullOrEmpty(address) || !IPAddress.TryParse(address, out ip)) return null;
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                try
                {
                    foreach (UnicastIPAddressInformation u in ni.GetIPProperties().UnicastAddresses)
                        if (u.Address.Equals(ip)) return new string[] { ni.Name, ni.Id };
                }
                catch (System.Exception dx) { Diag.Note("Beam.Wifi", dx); }
            }
            return null;
        }

        private static string Trim(string guid) { return (guid ?? "").Trim().Trim('{', '}').ToLowerInvariant(); }

        /// <summary>The JSON of the connected adapter called <paramref name="name"/> (or with that id), "null" when there is none (public for the tests).</summary>
        public static string Pick(IList<WifiAdapter> list, string name, string id)
        {
            string g = Trim(id);
            foreach (WifiAdapter a in list)
            {
                if (!a.Connected) continue;
                if ((g.Length > 0 && Trim(a.Guid) == g) || (name != null && name.Length > 0 && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))) return a.Json();
            }
            return "null";
        }

        /// <summary>All the adapter blocks of the netsh text (connected or not). Public for the tests.</summary>
        public static List<WifiAdapter> ParseAll(string text)
        {
            List<WifiAdapter> all = new List<WifiAdapter>();
            WifiAdapter cur = null; HashSet<string> seen = null;
            foreach (string raw in (text ?? "").Split('\n'))
            {
                int colon = raw.IndexOf(" : ");
                if (colon <= 0) continue;
                string k = raw.Substring(0, colon).Trim(), val = raw.Substring(colon + 3).Trim();
                if (k.Length == 0) continue;
                if (k.Equals("Name", StringComparison.OrdinalIgnoreCase) || cur == null) { cur = new WifiAdapter(); seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); all.Add(cur); }
                if (!seen.Add(k)) continue;                                              // the first line with a name wins inside a block
                if (k.Equals("Name", StringComparison.OrdinalIgnoreCase)) cur.Name = val;
                else if (k.Equals("Description", StringComparison.OrdinalIgnoreCase)) cur.Description = val;
                else if (k.Equals("GUID", StringComparison.OrdinalIgnoreCase)) cur.Guid = val;
                else if (k.Equals("SSID", StringComparison.OrdinalIgnoreCase)) cur.Ssid = val;
                else if (k.Equals("Authentication", StringComparison.OrdinalIgnoreCase)) cur.Auth = val;
                else if (k.Equals("State", StringComparison.OrdinalIgnoreCase)) cur.Connected = val.Equals("connected", StringComparison.OrdinalIgnoreCase);
                else if (k.Equals("Band", StringComparison.OrdinalIgnoreCase)) cur.Band = val;
                else if (k.Equals("Radio type", StringComparison.OrdinalIgnoreCase)) cur.Radio = val;
                else if (k.Equals("Channel", StringComparison.OrdinalIgnoreCase)) { int c; int.TryParse(val, out c); cur.Channel = c; }
                else if (k.Equals("Receive rate (Mbps)", StringComparison.OrdinalIgnoreCase)) { double d; if (double.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) cur.Rate = (int)d; }
                else if (k.Equals("Signal", StringComparison.OrdinalIgnoreCase)) { int s; int.TryParse(val.TrimEnd('%', ' '), out s); cur.Signal = s; }
            }
            return all;
        }

        /// <summary>Turns the text of "netsh wlan show interfaces" into the JSON of its FIRST CONNECTED adapter ("null" when none is connected). Public for the tests.</summary>
        public static string Parse(string text)
        {
            foreach (WifiAdapter a in ParseAll(text)) if (a.Connected) return a.Json();
            return "null";
        }

        /// <summary>6.8.10: the text of "netsh wlan show interfaces" (null = could not be read). Read only.</summary>
        internal static string ReadText()
        {
            ProcessStartInfo psi = new ProcessStartInfo("netsh", "wlan show interfaces") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8 };
            using (Process p = Process.Start(psi))
            {
                string text = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(5000)) { try { p.Kill(); } catch (System.Exception dx) { Diag.Note("Beam.Wifi", dx); } return null; }
                return text;
            }
        }
    }
}
