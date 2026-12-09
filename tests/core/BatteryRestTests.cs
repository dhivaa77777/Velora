// Velora - tests/core/BatteryRestTests.cs: BATTERY REST (5.1, core/BatteryRest.cs + core/Agent.Rest.cs) with a made-up
// clock and made-up battery readings: a desktop PC, charging, unplugged below 30 %, the warning, plugging in, the 29/30 %
// wobble, bad readings, a crash while resting, and the retry timings. Nothing on this PC is read or changed.
using System;
using System.IO;
using System.Text.RegularExpressions;
using SecureFolder;

namespace VeloraTests
{
    public static class BatteryRestTests
    {
        static string Root { get { return Path.GetFullPath(Path.Combine(Runner.SourceDir, "..", "..")); } }
        static RestPower Desktop() { return new RestPower { HasBattery = false, PluggedIn = true, Percent = -1 }; }
        static RestPower Battery(int pct) { return new RestPower { HasBattery = true, PluggedIn = false, Percent = pct }; }
        static RestPower Charging(int pct) { return new RestPower { HasBattery = true, PluggedIn = true, Charging = true, Percent = pct }; }
        static RestPower PluggedNotCharging(int pct) { return new RestPower { HasBattery = true, PluggedIn = true, Charging = false, Percent = pct }; }
        static RestPower Unknown() { return new RestPower { Ok = false }; }

        /// <summary>Feeds the same reading every 2 s from..to; returns the last thing the gate asked for (null = nothing).</summary>
        static string Run(RestGate g, RestPower p, double from, double to)
        {
            string said = null;
            for (double t = from; t <= to; t += 2) { string a = g.Step(p, t); if (a != null) said = a; }
            return said;
        }

        public static void Test_BatteryRest_RestsBelow30NotCharging()
        {
            Runner.True(RestPolicy.Wants(Battery(29)), "29 % on battery asks to rest");
            Runner.True(RestPolicy.Wants(Battery(1)), "1 % on battery asks to rest");
            Runner.True(!RestPolicy.Wants(Battery(30)), "30 % does not (below 30 only)");
            Runner.True(RestPolicy.Wants(PluggedNotCharging(20)), "plugged in but NOT charging still rests (battery mode)");
            RestGate g = new RestGate();
            Runner.Equal("warn", g.Step(Battery(25), 0), "first a warning");
            Runner.Equal("rest", Run(g, Battery(25), 2, 60), "then rest after 60 s");
            Runner.Equal(RestGate.Resting, g.State, "resting");
        }

        public static void Test_BatteryRest_ChargingNeverRests()
        {
            foreach (int pct in new[] { 1, 5, 15, 29, 50 })
                Runner.True(!RestPolicy.Wants(Charging(pct)), "charging at " + pct + " % never rests");
            RestGate g = new RestGate();
            Runner.True(Run(g, Charging(3), 0, 600) == null, "ten minutes charging at 3 %: nothing happens");
            Runner.Equal(RestGate.Awake, g.State, "awake");
        }

        public static void Test_BatteryRest_DesktopAndUnknownNeverRest()
        {
            RestGate g = new RestGate();
            Runner.True(Run(g, Desktop(), 0, 600) == null, "a desktop PC (no battery) never rests");
            Runner.True(!RestPolicy.Wants(new RestPower { HasBattery = true, Percent = -1 }), "a battery without a level never rests");
            RestGate u = new RestGate();
            Runner.True(Run(u, Unknown(), 0, 600) == null, "unreadable power never rests");
            Runner.Equal(RestGate.Awake, u.State, "awake");
            // the real reading on this machine never throws and is either a battery or not
            RestPower here = RestPolicy.Read();
            Runner.True(here != null && here.Words.Length > 0, "reading this PC works: " + here.Words);
        }

        public static void Test_BatteryRest_WarnsThenRests_PlugInCancels()
        {
            RestGate g = new RestGate();
            Runner.Equal("warn", g.Step(Battery(28), 0), "warning");
            Runner.True(Run(g, Battery(28), 2, 58) == null, "nothing more for the 60 s");
            Runner.True(Math.Abs(g.WarnLeft(30) - 30) < 0.01, "30 s left at 30 s");
            Runner.Equal("cancel", g.Step(Charging(28), 59), "plugging in during the warning cancels it");
            Runner.Equal(RestGate.Awake, g.State, "awake again");
            Runner.Equal("warn", g.Step(Battery(27), 100), "unplugged again: a new full warning");
            Runner.True(g.Step(Battery(27), 150) == null, "not yet at 50 s");
            Runner.Equal("rest", g.Step(Battery(27), 160), "rests at 60 s");
        }

        public static void Test_BatteryRest_WakeNeeds10sChargingOr33()
        {
            RestGate g = Resting();
            Runner.True(g.Step(Charging(20), 200) == null && g.Step(Charging(20), 208) == null, "charging 8 s: still resting");
            Runner.Equal("wake", g.Step(Charging(20), 210), "charging 10 s: back");
            g = Resting();
            g.Step(Charging(20), 200); g.Step(Battery(20), 206);
            Runner.True(g.Step(Charging(20), 208) == null && g.Step(Charging(20), 216) == null, "a loose cable restarts the 10 s");
            Runner.Equal("wake", g.Step(Charging(20), 218), "10 s steady: back");
            g = Resting();
            Runner.True(Run(g, Battery(30), 200, 400) == null && Run(g, Battery(32), 400, 600) == null, "30-32 % on battery: stays resting");
            Runner.Equal("wake", Run(g, Battery(33), 600, 612), "33 %: back");
        }

        public static void Test_BatteryRest_WobbleAt29And30NeverFlips()
        {
            RestGate g = Resting();
            int wakes = 0;
            for (double t = 200; t < 1400; t += 2) if (g.Step(Battery(((int)t / 2) % 2 == 0 ? 29 : 30), t) != null) wakes++;
            Runner.Equal(0, wakes, "29/30 % wobble while resting: no flip");
            RestGate a = new RestGate();
            int said = 0;
            for (double t = 0; t < 120; t += 2) if (a.Step(Battery(t % 4 == 0 ? 29 : 30), t) != null) said++;
            Runner.Equal(RestGate.Awake, a.State, "29/30 % wobble while awake: each 30 % cancels the warning, it never rests");
            Runner.True(said > 0, "it did warn on each dip");
        }

        public static void Test_BatteryRest_BadReadingsNeverCloseOrFlip()
        {
            RestGate g = new RestGate();
            g.Step(Battery(25), 0);
            Runner.True(g.Step(Unknown(), 2) == null && g.Step(Unknown(), 4) == null, "one or two bad readings change nothing");
            Runner.Equal("cancel", g.Step(Unknown(), 6), "three in a row while warning: cancelled (never close on unknown)");
            g = Resting();
            Runner.True(Run(g, Unknown(), 200, 800) == null, "resting + unknown readings: stays resting");
            Runner.Equal(RestGate.Resting, g.State, "still resting");
            g.Step(Charging(20), 802);
            g.Step(Unknown(), 806); g.Step(Unknown(), 808); g.Step(Unknown(), 810);
            Runner.True(g.Step(Charging(20), 814) == null, "bad readings in the middle restart the 10 s");
        }

        public static void Test_BatteryRest_CrashWhileRestingRestsAgain()
        {
            RestGate g = new RestGate();
            Runner.Equal("rest", g.Resume("resting", Battery(20), 0), "restart while resting, battery still low: rests at once (no warning)");
            Runner.Equal(RestGate.Resting, g.State, "resting");
            Runner.Equal("rest", new RestGate().Resume("entering", Battery(20), 0), "a crash half-way through resting: finished");
            Runner.True(new RestGate().Resume("resting", Charging(20), 0) == null, "restart while resting but charging now: awake");
            Runner.True(new RestGate().Resume("awake", Battery(20), 0) == null, "restart while awake: the normal warning path");
            Runner.True(new RestGate().Resume("", Battery(20), 0) == null, "no state file: the normal warning path");
            Runner.True(new RestGate().Resume("resting", Unknown(), 0) == null, "restart with unknown power: not closed on unknown");
        }

        public static void Test_BatteryRest_RetriesUntilItHolds()
        {
            RestStep s = new RestStep("rest");
            double now = 0;
            double[] waits = { 2, 5, 15, 30, 60, 60, 60, 60 };
            foreach (double w in waits)
            {
                s.Ran(false, "the app server is still running", now);
                Runner.True(!s.Due(now + w - 0.5), "not due before " + w + " s");
                Runner.True(s.Due(now + w), "due after " + w + " s");
                now += w;
            }
            Runner.Equal(8, s.Tries, "eight tries and still going: it never gives up");
            s.Ran(true, "", now);
            Runner.True(s.Done && !s.Due(now + 1000), "held: no more tries");
            Runner.True(RestPolicy.StepTimeout == 20, "a hung part is cut off after 20 s");
        }

        public static void Test_BatteryRest_LocksFirstAndKeepsPhones()
        {
            string src = File.ReadAllText(Path.Combine(Root, "core", "Agent.Rest.cs"));
            Match m = Regex.Match(src, @"private void DoRest\(\)\s*\{(.*?)\n        \}", RegexOptions.Singleline);
            Runner.True(m.Success, "DoRest found");
            string body = m.Groups[1].Value;
            int lockAt = body.IndexOf("LockAll(true)", StringComparison.Ordinal);
            Runner.True(lockAt >= 0, "resting locks every open folder");
            foreach (string close in new[] { "CloseMuse(", "CloseForRest(", "server = null", "phoneServer = null" })
            {
                int at = body.IndexOf(close, StringComparison.Ordinal);
                Runner.True(at > lockAt, close + " comes after the folders are locked");
            }
            Runner.True(!Regex.IsMatch(body, @"\bphone\s*=\s*null") && !body.Contains("Forget") && !body.Contains("Unpair"), "the paired phones are kept");
            Runner.True(Regex.IsMatch(src, @"if \(!g\.Missing && \(g\.Authorized \|\| g\.Info\.Unlocked\)\)\s*\{\s*problem"), "the check after resting fails while a folder is still open");
        }

        public static void Test_BatteryRest_CannotBeSwitchedOff()
        {
            string agent = File.ReadAllText(Path.Combine(Root, "core", "Agent.Rest.cs"));
            string settings = File.ReadAllText(Path.Combine(Root, "app", "js", "views", "settings", "topics.js"));
            Runner.True(!Regex.IsMatch(agent, @"\b(Settings|Prefs|Config|Options)\.\w") && !agent.Contains("restEnabled"), "no setting is read");
            Runner.True(!settings.Contains("restEnabled") && !Regex.IsMatch(settings, @"Battery rest[^\n]*(toggle|switch\()"), "Settings shows it read-only");
            Runner.True(settings.Contains("'Always on'"), "Settings says Always on");
            string helper = File.ReadAllText(Path.Combine(Root, "core", "Agent.Helper.cs"));
            Runner.True(helper.Contains("if (RestTick()) return;"), "the heartbeat always runs it");
        }

        static RestGate Resting()
        {
            RestGate g = new RestGate();
            g.Step(Battery(20), 0);
            g.Step(Battery(20), 60);
            Runner.Equal(RestGate.Resting, g.State, "set-up: resting");
            return g;
        }
    }
}
