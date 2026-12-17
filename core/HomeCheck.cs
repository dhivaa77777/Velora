// Velora 6.8.11 - core/HomeCheck.cs: the home Wi-Fi SELF-TEST (plan sections 2, 4 and 12C).
// What it answers: "does a phone really reach this laptop through the home Wi-Fi, and how fast, with no internet in between?"
// Only the owner starts it (one button in Settings > Network, never automatic). The LAPTOP never connects to anything: it only waits (3 minutes at
// most) with the door it already has. A paired phone that is on the home Wi-Fi sees "a test is waiting" in its normal status and then, by itself,
// sends 12 tiny messages and fetches/sends about 2 MB in each direction through the home door, and reports the numbers. Why the phone does the
// measuring: a laptop talking to its own address never leaves the laptop, so it could not tell a router that keeps phones away from the laptop
// ("guest Wi-Fi", "client isolation", two routers, a phone VPN). A round trip of a few milliseconds from the PHONE proves the path is local.
// Nothing is stored beyond the last result (memory only). The words below are the ones the owner reads.
using System;
using System.Collections.Generic;
using System.Net;
using System.Text;

namespace SecureFolder
{
    /// <summary>What the test saw (all numbers come from the phone; the laptop adds where the phone came from).</summary>
    internal sealed class HomeCheckInput
    {
        public bool PhoneReached;           // a phone answered through the HOME door during the test
        public bool PhoneUsedHotspot;       // the phone that answered came in through the phone-hotspot door instead
        public bool PhoneFailed;            // the phone said it could not reach the home address
        public double RttMs;                // the middle round trip, milliseconds
        public double DownMBs, UpMBs;       // megabytes a second
        public string PhoneAddress = "", LaptopAddress = "";
        public int Prefix;                  // the size of the laptop's network (24 = a /24)
        public string NetworkName = "";
    }

    internal sealed class HomeCheckResult
    {
        public string Level = "none";       // good | slow | warn | bad | none
        public string Title = "", Text = "";
        public double RttMs, DownMBs, UpMBs;
        public string Phone = "";           // the phone's own name (laptop's Devices list)
    }

    internal sealed class HomeCheck
    {
        public static readonly TimeSpan Window = TimeSpan.FromMinutes(3);
        public const int MaxPings = 24;
        public const long MaxBytes = 2L * 1024 * 1024;               // each way, per test: "a few MB at most"
        private readonly object sync = new object();
        private string id = "";
        private DateTime until = DateTime.MinValue, armedAt = DateTime.MinValue;
        private HomeCheckResult last;
        private bool answered;
        private long used;                                            // bytes moved in this test (both ways)
        private string networkName = "", laptopAddress = ""; private int prefix;
        /// <summary>Tests only: the clock.</summary>
        internal Func<DateTime> Clock = delegate { return DateTime.UtcNow; };

        /// <summary>The owner pressed the button: a test waits for a phone for three minutes. Returns its id, or "" when one was started a few seconds ago.</summary>
        public string Arm(string networkName, string laptopAddress, int prefix)
        {
            lock (sync)
            {
                DateTime now = Clock();
                if (until > now && now - armedAt < TimeSpan.FromSeconds(5)) return "";
                id = Http.RandomHex(8); armedAt = now; until = now + Window; last = null; answered = false; used = 0;
                this.networkName = networkName ?? ""; this.laptopAddress = laptopAddress ?? ""; this.prefix = prefix;
                return id;
            }
        }

        public void Cancel() { lock (sync) { until = DateTime.MinValue; id = ""; } }

        /// <summary>The test that is waiting for a phone right now: its id and the seconds left (or "" / 0).</summary>
        public string Waiting(out int secondsLeft)
        {
            lock (sync)
            {
                DateTime now = Clock();
                if (id.Length == 0 || answered || now >= until) { secondsLeft = 0; return ""; }
                secondsLeft = (int)Math.Ceiling((until - now).TotalSeconds);
                return id;
            }
        }

        public bool IsWaiting { get { int s; return Waiting(out s).Length > 0; } }

        /// <summary>A phone asks to move test bytes (a ping needs none). False = not allowed (no test waiting, wrong id, or more than the few MB).</summary>
        public bool MayMove(string testId, long bytes)
        {
            lock (sync)
            {
                if (id.Length == 0 || testId != id || answered || Clock() >= until) return false;
                if (bytes < 0 || used + bytes > 2 * MaxBytes + 64 * 1024) return false;
                used += bytes;
                return true;
            }
        }

        public bool MayPing(string testId) { lock (sync) return id.Length > 0 && testId == id && !answered && Clock() < until; }

        /// <summary>The phone's numbers arrived. Returns the plain result, or null when no test is waiting or the id is wrong.</summary>
        public HomeCheckResult Report(string testId, string phoneName, bool viaHome, bool failed, double rttMs, double down, double up, string phoneAddress)
        {
            lock (sync)
            {
                if (id.Length == 0 || testId != id || answered || Clock() >= until) return null;
                answered = true;
                HomeCheckInput i = new HomeCheckInput { PhoneReached = viaHome && !failed, PhoneUsedHotspot = !viaHome && !failed, PhoneFailed = failed, RttMs = Clamp(rttMs, 0, 60000), DownMBs = Clamp(down, 0, 5000), UpMBs = Clamp(up, 0, 5000),
                    PhoneAddress = phoneAddress ?? "", LaptopAddress = laptopAddress, Prefix = prefix, NetworkName = networkName };
                last = Explain(i);
                last.Phone = phoneName ?? "";
                return last;
            }
        }

        private static double Clamp(double v, double lo, double hi) { return double.IsNaN(v) || double.IsInfinity(v) ? lo : v < lo ? lo : v > hi ? hi : v; }

        /// <summary>The state for the laptop's Settings page: idle | waiting | done | timeout.</summary>
        public string State(out HomeCheckResult result, out int secondsLeft)
        {
            lock (sync)
            {
                result = last; secondsLeft = 0;
                if (id.Length == 0) return "idle";
                if (answered) return "done";
                DateTime now = Clock();
                if (now >= until)
                {
                    if (last == null) last = Explain(new HomeCheckInput { NetworkName = networkName, LaptopAddress = laptopAddress, Prefix = prefix });     // nobody answered in time
                    result = last; return "timeout";
                }
                secondsLeft = (int)Math.Ceiling((until - now).TotalSeconds);
                return "waiting";
            }
        }

        // ---------------- the words ----------------

        private static bool SameRange(string a, string b, int prefix)
        {
            IPAddress x, y;
            if (prefix < 8 || prefix > 30 || !IPAddress.TryParse(a, out x) || !IPAddress.TryParse(b, out y)) return true;       // cannot tell: say nothing
            byte[] p = x.GetAddressBytes(), q = y.GetAddressBytes();
            if (p.Length != 4 || q.Length != 4) return true;
            uint m = prefix == 0 ? 0 : 0xFFFFFFFFu << (32 - prefix);
            uint u = ((uint)p[0] << 24) | ((uint)p[1] << 16) | ((uint)p[2] << 8) | p[3], v = ((uint)q[0] << 24) | ((uint)q[1] << 16) | ((uint)q[2] << 8) | q[3];
            return (u & m) == (v & m);
        }

        private static string Num(double v) { return v >= 100 ? ((int)Math.Round(v)).ToString() : v >= 10 ? v.ToString("0.#") : v.ToString("0.##"); }

        private const string WhyList =
            "The usual reasons:\n" +
            "• Guest Wi-Fi or \"client isolation\" (also called AP isolation): the router keeps phones and laptops apart. Join the main Wi-Fi, or switch client isolation off in the router.\n" +
            "• Two routers (double NAT): the phone and this laptop are on different routers, so they are on different networks. Put both on the same router.\n" +
            "• A VPN on the phone that blocks local addresses (\"block connections outside the VPN\"): switch it off, or allow local network access in it.\n" +
            "• The phone is on mobile data or another Wi-Fi, not this one.\n" +
            "The phone-hotspot way does not have these problems: it still works.";

        /// <summary>Turns what the test saw into plain words. Pure (tested).</summary>
        internal static HomeCheckResult Explain(HomeCheckInput i)
        {
            HomeCheckResult r = new HomeCheckResult { RttMs = i.RttMs, DownMBs = i.DownMBs, UpMBs = i.UpMBs };
            bool guest = (i.NetworkName ?? "").IndexOf("guest", StringComparison.OrdinalIgnoreCase) >= 0 || (i.NetworkName ?? "").IndexOf("visitor", StringComparison.OrdinalIgnoreCase) >= 0;
            if (i.PhoneUsedHotspot)
            {
                r.Level = "warn"; r.Title = "That phone used the hotspot way";
                r.Text = "The phone that answered came in through the phone-hotspot way, not through the home Wi-Fi, so this test says nothing about your home Wi-Fi. Put the phone on the same home Wi-Fi as this laptop and run the test again.";
                return r;
            }
            if (!i.PhoneReached)
            {
                r.Level = i.PhoneFailed ? "bad" : "none";
                r.Title = i.PhoneFailed ? "The phone could not reach this laptop" : "No phone answered";
                string lead = i.PhoneFailed
                    ? "A phone is on the Velora page but it could not reach this laptop through the home Wi-Fi.\n\nYour router does not let phones talk to this PC (or something on the phone stops it).\n\n"
                    : "No phone reached this laptop through the home Wi-Fi in the three minutes. Make sure a paired phone is on the same Wi-Fi with the Velora page open, then try again.\n\nIf it still fails, your router may not let phones talk to this PC.\n\n";
                r.Text = lead + (guest ? "This Wi-Fi's name says \"guest\": guest networks almost always keep devices apart. That is the most likely reason.\n\n" : "") + WhyList;
                return r;
            }
            bool otherRange = i.PhoneAddress.Length > 0 && i.LaptopAddress.Length > 0 && !SameRange(i.PhoneAddress, i.LaptopAddress, i.Prefix);
            string speed = "Round trip about " + Num(i.RttMs) + " ms" + (i.DownMBs > 0 || i.UpMBs > 0 ? ", about " + Num(i.DownMBs) + " MB/s to the phone and " + Num(i.UpMBs) + " MB/s from it" : "") + ".";
            if (otherRange)
            {
                r.Level = "warn"; r.Title = "It works, but from a different range";
                r.Text = "The phone reached this laptop, but it came from another part of your network (" + i.PhoneAddress + " while this laptop is on " + i.LaptopAddress + "). That usually means two routers one behind the other (double NAT). It works now; if it stops after a router restart, this is the reason. " + speed;
                return r;
            }
            if (i.RttMs > 150)
            {
                r.Level = "slow"; r.Title = "It works, but the link is weak";
                r.Text = "The phone reaches this laptop, but each round trip takes a long time (" + Num(i.RttMs) + " ms). Move closer to the router, use the 5 GHz Wi-Fi, or expect Beam to be slow. " + speed;
                return r;
            }
            string small = i.RttMs <= 30 ? "A round trip this short means the path stays inside your home: no internet is used." : "That is a normal Wi-Fi round trip. The path stays inside your home: no internet is used.";
            r.Level = "good"; r.Title = "The home Wi-Fi works";
            r.Text = "The phone reaches this laptop directly through your router. " + speed + " " + small + (i.DownMBs > 0 && Math.Min(i.DownMBs, i.UpMBs) < 2 ? " Speed is low for big files: the 5 GHz Wi-Fi is faster." : "");
            return r;
        }
    }
}
