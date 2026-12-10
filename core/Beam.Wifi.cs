// Velora 6.3 - Beam.Wifi.cs: which Wi-Fi band this laptop is on (2.4 GHz is slow, 5 GHz is about four times faster), so Beam can say why a transfer is as fast as it is.
// Read with Windows' own "netsh wlan show interfaces" (read only, nothing is changed), at most every 20 seconds, in the background. No network name is kept or shown.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    internal static class BeamWifi
    {
        private static string json = "null";
        private static DateTime asked = DateTime.MinValue;
        private static int busy;

        /// <summary>{"band":"5 GHz","channel":161,"rate":866,"signal":87,"radio":"802.11ac"} or null (not on Wi-Fi / cannot be read).</summary>
        public static string Json()
        {
            if (DateTime.UtcNow - asked > TimeSpan.FromSeconds(20) && Interlocked.CompareExchange(ref busy, 1, 0) == 0)
            {
                asked = DateTime.UtcNow;
                ThreadPool.QueueUserWorkItem(_ => { try { json = Read(); } catch (System.Exception dx) { Diag.Note("Beam.Wifi", dx); } finally { Interlocked.Exchange(ref busy, 0); } });
            }
            return json;
        }

        /// <summary>Turns the text of "netsh wlan show interfaces" into the JSON above (public for the tests).</summary>
        public static string Parse(string text)
        {
            Dictionary<string, string> v = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool connected = false;
            foreach (string raw in (text ?? "").Split('\n'))
            {
                int colon = raw.IndexOf(" : ");
                if (colon <= 0) { int c2 = raw.IndexOf(':'); if (c2 <= 0 || raw.IndexOf("SSID", StringComparison.OrdinalIgnoreCase) >= 0) continue; colon = c2; }
                string k = raw.Substring(0, colon).Trim(), val = raw.Substring(colon + 1).Trim().TrimStart(':').Trim();
                if (k.Equals("State", StringComparison.OrdinalIgnoreCase)) connected = val.Equals("connected", StringComparison.OrdinalIgnoreCase);
                if (connected && !v.ContainsKey(k)) v[k] = val;
            }
            if (!connected) return "null";
            string band; v.TryGetValue("Band", out band);
            int channel = 0, rate = 0, signal = 0;
            string t;
            if (v.TryGetValue("Channel", out t)) int.TryParse(t, out channel);
            if (v.TryGetValue("Receive rate (Mbps)", out t)) { double d; if (double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) rate = (int)d; }
            if (v.TryGetValue("Signal", out t)) int.TryParse(t.TrimEnd('%', ' '), out signal);
            if (string.IsNullOrEmpty(band) && channel > 0) band = channel <= 14 ? "2.4 GHz" : "5 GHz";
            string radio; v.TryGetValue("Radio type", out radio);
            return "{\"band\":" + Http.Json(band ?? "") + ",\"channel\":" + channel + ",\"rate\":" + rate + ",\"signal\":" + signal + ",\"radio\":" + Http.Json(radio ?? "") + "}";
        }

        private static string Read()
        {
            ProcessStartInfo psi = new ProcessStartInfo("netsh", "wlan show interfaces") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8 };
            using (Process p = Process.Start(psi))
            {
                string text = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(5000)) { try { p.Kill(); } catch (System.Exception dx) { Diag.Note("Beam.Wifi", dx); } return "null"; }
                return Parse(text);
            }
        }
    }
}
