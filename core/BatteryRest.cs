// Velora - BatteryRest.cs (5.1): THE BATTERY REST ENGINE - the rules and the timing. Owner (8 Dec 2026): on a laptop
// below 30 % that is NOT charging, the whole of Velora closes except the folders' security - the phone door too (paired
// phones are kept, only the door closes); charging again (or a desktop PC, which has no battery) = Velora as usual. It cannot
// be switched off. The agent does the closing and the coming back (Agent.Rest.cs); this file only DECIDES, with a clock
// passed in, so every rule is tested (tests/core/BatteryRestTests.cs). The rules are in the Velora policy (group B).
//
//   B1  A laptop below 30 % that is not charging rests: the window, the local app server, the gallery, the music and
//       the phone door close. The folders' security never rests (the SYSTEM helper, the locks, the guards, auto-lock,
//       the panic key).
//   B2  Charging (plugged in and Windows says charging) = never rests, whatever the level.
//   B3  A desktop PC (no battery), or a battery Windows cannot read = never rests.
//   B4  Warning first: "Velora rests in 60 s - plug in to keep it open". Plugging in during the warning cancels it.
//   B5  Before resting every open folder is locked (security first; a dying battery never leaves a folder open).
//   B6  Paired phones, their keys and the certificate are kept; only the door closes, and it opens again by itself.
//   B7  Coming back: charging steadily for 10 s, or the battery at 33 % or more -> everything comes back by itself
//       (the window is not opened by itself). 33, not 30: a reading that wobbles at 29/30 % never flips it.
//   B8  Always on: no setting turns it off.
//   B9  Recovery: every step is checked after it ran and retried until it holds (2, 5, 15, 30 s, then every 60 s - never
//       gives up); a step that hangs is cut off after 20 s; the state is written down at each step, so after a crash or
//       a restart Velora finishes the job; 3 failed power readings in a row = "unknown": an awake Velora stays awake
//       (never a false close), a resting one stays resting until a good reading (never a flip-flop).
using System;
using System.Runtime.InteropServices;

namespace SecureFolder
{
    /// <summary>One reading of the battery (Ok = Windows answered).</summary>
    internal sealed class RestPower
    {
        public bool Ok = true, HasBattery, PluggedIn, Charging;
        public int Percent = -1;
        public string Words
        {
            get
            {
                if (!Ok) return "the battery could not be read";
                if (!HasBattery) return "no battery (a desktop PC)";
                return "battery " + (Percent >= 0 ? Percent + " %" : "?") + ", " + (Charging ? "charging" : PluggedIn ? "plugged in but not charging" : "on battery");
            }
        }
    }

    internal static class RestPolicy
    {
        public const int Below = 30, WakeAt = 33, BadReads = 3;
        public const double WarnFor = 60, WakeHold = 10, StepTimeout = 20;
        /// <summary>The waits between retries of a step that did not hold (then every 60 s, for ever).</summary>
        public static readonly double[] Retry = { 2, 5, 15, 30, 60 };

        /// <summary>B1-B3: does this reading ask Velora to rest?</summary>
        public static bool Wants(RestPower p)
        {
            return p != null && p.Ok && p.HasBattery && p.Percent >= 0 && p.Percent < Below && !(p.PluggedIn && p.Charging);
        }

        /// <summary>B7: may a resting Velora come back on this reading?</summary>
        public static bool MayWake(RestPower p)
        {
            if (p == null || !p.Ok) return false;                                  // B9: unknown keeps it resting
            if (!p.HasBattery) return true;                                        // the battery is gone: a mains-only machine now
            return (p.PluggedIn && p.Charging) || p.Percent >= WakeAt;
        }

        /// <summary>The wait before retry number n (0 = the first retry).</summary>
        public static double RetryAfter(int n) { return Retry[Math.Max(0, Math.Min(n, Retry.Length - 1))]; }

        // ---- reading Windows (kernel32: a plain status call, no service, nothing sent anywhere) ----
        [StructLayout(LayoutKind.Sequential)]
        private struct Sps { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
        [DllImport("kernel32", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetSystemPowerStatus(out Sps s);

        /// <summary>The battery now (tests may give their own).</summary>
        public static RestPower Read()
        {
            RestPower p = new RestPower();
            try
            {
                Sps s;
                if (!GetSystemPowerStatus(out s)) { p.Ok = false; return p; }
                if (s.BatteryFlag == 255) { p.Ok = false; return p; }               // "unknown status"
                p.HasBattery = s.BatteryFlag != 128;                                   // 128 = no system battery
                p.PluggedIn = s.ACLineStatus == 1;
                p.Charging = p.HasBattery && (s.BatteryFlag & 8) != 0;
                p.Percent = s.BatteryLifePercent <= 100 ? s.BatteryLifePercent : -1;
                if (p.HasBattery && p.Percent < 0) p.Ok = false;                      // a battery without a level: unknown
            }
            catch { p.Ok = false; }
            return p;
        }
    }

    /// <summary>
    /// The decision over time: awake -> warning (60 s) -> resting -> (10 s steady) awake. Step() is called with each reading
    /// (every 2 s and at every Windows power event) and says what the agent must do now.
    /// </summary>
    internal sealed class RestGate
    {
        public const string Awake = "awake", Warning = "warning", Resting = "resting";
        public string State = Awake;
        private double since = -1, wakeSince = -1;
        private int bad;
        private RestPower last;

        /// <summary>Seconds left in the warning (0 when not warning).</summary>
        public double WarnLeft(double now) { return State == Warning ? Math.Max(0, RestPolicy.WarnFor - (now - since)) : 0; }
        /// <summary>The last good reading (null before one).</summary>
        public RestPower Last { get { return last; } }

        /// <summary>One reading. Returns what to do: null (nothing), "warn", "cancel", "rest" or "wake".</summary>
        public string Step(RestPower p, double now)
        {
            if (p == null || !p.Ok)
            {
                bad++;
                if (bad < RestPolicy.BadReads) return null;                          // a single bad reading changes nothing
                if (State == Warning) { State = Awake; since = -1; return "cancel"; } // unknown: never close on it
                wakeSince = -1;
                return null;                                                           // resting stays resting
            }
            bad = 0; last = p;
            bool wants = RestPolicy.Wants(p);
            switch (State)
            {
                case Awake:
                    if (!wants) return null;
                    State = Warning; since = now;
                    return "warn";
                case Warning:
                    if (!wants) { State = Awake; since = -1; return "cancel"; }
                    if (now - since < RestPolicy.WarnFor) return null;
                    State = Resting; since = now; wakeSince = -1;
                    return "rest";
                default:                                                               // resting
                    if (!RestPolicy.MayWake(p)) { wakeSince = -1; return null; }
                    if (wakeSince < 0) wakeSince = now;
                    if (now - wakeSince < RestPolicy.WakeHold) return null;
                    State = Awake; since = -1; wakeSince = -1;
                    return "wake";
            }
        }

        /// <summary>Starting up after a crash or a restart (B9): go straight to resting when the power still asks for it
        /// (nothing is open yet, so no warning is needed).</summary>
        public string Resume(string journalState, RestPower p, double now)
        {
            if (journalState != Resting && journalState != "entering") return null;
            if (p != null && p.Ok && RestPolicy.Wants(p)) { State = Resting; since = now; wakeSince = -1; return "rest"; }
            return null;
        }
    }

    /// <summary>
    /// The recovery side (B9) for one kind of step ("rest" or "wake"): whether it held, when to try again, how many tries.
    /// </summary>
    internal sealed class RestStep
    {
        public readonly string Name;
        public int Tries;
        public double NextAt = -1;
        public bool Done;
        public string Problem = "";
        public RestStep(string name) { Name = name; }

        /// <summary>The step ran; held = everything it should do is true now.</summary>
        public void Ran(bool held, string problem, double now)
        {
            if (held) { Done = true; Problem = ""; NextAt = -1; return; }
            Problem = problem ?? "";
            NextAt = now + RestPolicy.RetryAfter(Tries);
            Tries++;
        }

        public bool Due(double now) { return !Done && NextAt >= 0 && now >= NextAt; }
    }
}
