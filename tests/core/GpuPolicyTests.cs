// Velora - tests/core/GpuPolicyTests.cs: THE GPU POLICY (5.1, core/GpuPolicy.cs) with a made-up clock - the charger
// plugged in and pulled out, a loose cable, a weak charger, a battery-care limit, crashes, the flicker guard, low battery.
// Pure rules: nothing on this PC is read or changed.
using System;
using System.Collections.Generic;
using SecureFolder;

namespace VeloraTests
{
    public static class GpuPolicyTests
    {
        static GpuChip Intel() { return GpuEngine.Make("Intel(R) UHD Graphics", 0x8086, 0x9a68, 128, 0, 65357, 0); }
        static GpuChip Nvidia() { return GpuEngine.Make("NVIDIA GeForce RTX 2050", 0x10de, 0x25ad, 3962, 0, 70726, 0); }
        static List<GpuChip> Both() { return new List<GpuChip> { Intel(), Nvidia() }; }
        static GpuPower Mains() { return new GpuPower { HasBattery = true, PluggedIn = true, Charging = true, Percent = 80 }; }
        static GpuPower Full() { return new GpuPower { HasBattery = true, PluggedIn = true, Charging = false, Percent = 100 }; }
        static GpuPower OnBattery(int pct = 70) { return new GpuPower { HasBattery = true, PluggedIn = false, Percent = pct }; }
        static GpuDecision D(GpuPower p, bool flicker = false, ICollection<string> aside = null) { return GpuEngine.Decide("auto", Both(), p, "yes", aside, flicker); }

        // a tiny engine loop over the gate, as GpuEngine.Watch runs it (without Windows)
        sealed class Sim
        {
            public readonly GpuGate Gate = new GpuGate();
            public GpuDecision Current;
            public int Switches;
            public string LastWhy = "";
            public Sim(GpuPower start) { Gate.Power(start, 0); Current = D(start); }
            public void Tick(GpuPower p, double now, bool immediate = false)
            {
                Gate.Power(p, now);
                GpuDecision wanted = D(p, Gate.Flickering);
                double wait; string why;
                if (Gate.May(Current, wanted, immediate, now, out wait, out why)) { Current = wanted; Gate.Switched(now); Switches++; }
                LastWhy = why;
            }
            /// <summary>Runs the 1 s check from..to (inclusive) with the same power.</summary>
            public void Run(GpuPower p, double from, double to) { for (double t = from; t <= to; t++) Tick(p, t); }
            public bool OnCard { get { return Current.Strong; } }
        }

        public static void Test_GpuPolicy_MainsMeansNotDraining()
        {
            Runner.True(Mains().OnMains && Full().OnMains, "plugged in + charging, and plugged in + full (not charging): mains power");
            GpuPower care = Full(); care.Percent = 80;
            Runner.True(care.OnMains && D(care).Strong, "plugged in, held at 80% by battery care: still the card (" + D(care).Rule + ")");
            GpuPower weak = Full(); weak.Draining = true;
            Runner.True(!weak.OnMains && weak.Saving, "plugged in but the battery is going down: not mains power");
            GpuDecision d = D(weak);
            Runner.True(!d.Strong && d.Rule == "R7" && d.Reason.Contains("too weak"), "a charger too weak to keep up: the built-in chip (" + d.Reason + ")");
            Runner.True(new GpuPower { HasBattery = false }.OnMains, "a desktop is always on mains power");
            Runner.True(D(OnBattery()).Rule == "R7" && D(Mains()).Rule == "R6", "battery R7, mains R6");
            Runner.True(GpuEngine.Decide("8086:9a68", Both(), OnBattery(), "yes").Rule == "R9", "the built-in chip on a laptop: R9, allowed always");
            Runner.True(OnBattery(55).Words.Contains("on battery") && Full().Words.Contains("battery care") && weak.Words.Contains("too weak"), "the power in plain words");
        }

        public static void Test_GpuPolicy_PullTheChargerOut()
        {
            Sim s = new Sim(Mains());
            Runner.True(s.OnCard, "plugged in: the card");
            s.Run(OnBattery(), 100, 102);
            Runner.True(s.OnCard && s.LastWhy == "G1", "pulled out: waits (G1), still the card after 2 s");
            s.Run(OnBattery(), 103, 104);
            Runner.True(!s.OnCard && s.Switches == 1, "pulled out for 4 s: the built-in chip");
            s.Run(OnBattery(), 105, 200);
            Runner.True(s.Switches == 1, "then stays put: no more switches");
        }

        public static void Test_GpuPolicy_LooseCableIsNotASwitch()
        {
            Sim s = new Sim(Mains());
            // the plug drops out for 2 s, three times
            for (int i = 0; i < 3; i++) { s.Run(OnBattery(), 100 + i * 10, 101 + i * 10); s.Run(Mains(), 102 + i * 10, 109 + i * 10); }
            Runner.True(s.OnCard && s.Switches == 0, "a loose cable (2 s drops): never switched");
        }

        public static void Test_GpuPolicy_PlugBackInWaitsForSteadyPower()
        {
            Sim s = new Sim(OnBattery());
            Runner.True(!s.OnCard, "on battery: the built-in chip");
            s.Run(Mains(), 100, 118);
            Runner.True(!s.OnCard && s.LastWhy == "G2", "plugged in for 18 s: still waiting (G2)");
            s.Run(Mains(), 119, 120);
            Runner.True(s.OnCard && s.Switches == 1, "plugged in steadily for 20 s: the card");
            // a dip in the middle starts the wait again
            s = new Sim(OnBattery());
            s.Run(Mains(), 100, 110); s.Run(OnBattery(), 111, 112); s.Run(Mains(), 113, 130);
            Runner.True(!s.OnCard, "a dip after 10 s: the 20 s start again (not on the card at 130)");
            s.Run(Mains(), 131, 133);
            Runner.True(s.OnCard, "20 s after the dip: the card");
        }

        public static void Test_GpuPolicy_CooldownBetweenSwitchesUp()
        {
            Sim s = new Sim(Mains());
            s.Run(OnBattery(), 100, 104);                    // down at 104
            s.Run(Mains(), 105, 125);                        // up at ~125 (20 s steady; 45 s cooldown counts from the last switch)
            Runner.True(!s.OnCard && s.LastWhy == "G3", "back on the card waits for the 45 s cooldown (G3)");
            s.Run(Mains(), 126, 149);
            Runner.True(s.OnCard && s.Switches == 2, "after 45 s: the card");
        }

        public static void Test_GpuPolicy_FlickerGuard()
        {
            Sim s = new Sim(Mains());
            double t = 100;
            // power going and coming every minute: down (4 s), up (after cooldown) ...
            for (int i = 0; i < 2; i++) { s.Run(OnBattery(), t, t + 5); t += 6; s.Run(Mains(), t, t + 50); t += 51; }
            Runner.True(s.Switches == 3 && s.Gate.Flickering && !s.OnCard, "3 switches within 10 minutes: the guard is on and the 4th (up to the card) never happens (" + s.Switches + ")");
            s.Run(Mains(), t, t + 300); t += 301;
            Runner.True(s.Switches == 3, "no flip-flop while the guard is on");
            Runner.True(!s.OnCard && D(Mains(), s.Gate.Flickering).Rule == "G4", "mains for 5 minutes: still the built-in chip (G4)");
            s.Run(Mains(), t, t + 330); t += 331;
            Runner.True(!s.Gate.Flickering, "power steady for 10 minutes: the guard ends");
            s.Run(Mains(), t, t + 25);
            Runner.True(s.OnCard, "and the card comes back");
        }

        public static void Test_GpuPolicy_ImmediateCases()
        {
            Sim s = new Sim(OnBattery());
            s.Tick(Mains(), 100, true);
            Runner.True(s.OnCard && s.LastWhy == "G5", "the owner's choice / a chip removed / a crash: at once (G5)");
            GpuGate g = new GpuGate();
            double w; string why;
            Runner.True(!g.May(D(Mains()), D(Mains()), true, 0, out w, out why) && why == "no change", "the same chip: never a switch, even when forced");
        }

        public static void Test_GpuPolicy_WeakChargerIsSteady()
        {
            GpuEngine.ResetBatteryForTests();
            try
            {
                for (int t = 0; t <= 10; t++) GpuEngine.NoteDraining(true, t);
                Runner.True(!GpuEngine.DrainingSteady, "a few seconds of draining (a heavy moment): not yet a weak charger");
                for (int t = 11; t <= 16; t++) GpuEngine.NoteDraining(true, t);
                Runner.True(GpuEngine.DrainingSteady, "draining for 15 s on the charger: a charger too weak to keep up");
                for (int t = 17; t <= 60; t++) GpuEngine.NoteDraining(false, t);
                Runner.True(GpuEngine.DrainingSteady, "not draining for 44 s: still counted as weak (no flicker)");
                for (int t = 61; t <= 80; t++) GpuEngine.NoteDraining(false, t);
                Runner.True(!GpuEngine.DrainingSteady, "not draining for 60 s: the charger keeps up again");
            }
            finally { GpuEngine.ResetBatteryForTests(); }
        }

        public static void Test_GpuPolicy_CrashedChipIsSetAside()
        {
            HashSet<string> aside = new HashSet<string> { "10de:25ad" };
            GpuDecision d = D(Mains(), false, aside);
            Runner.True(d.Chip.Brand == "Intel", "the card crashed twice: the built-in chip, even on mains (" + d.Rule + ")");
            d = GpuEngine.Decide("10de:25ad", Both(), Mains(), "yes", aside);
            Runner.True(d.Chip.Brand == "Intel" && d.Rule == "R4" && d.Reason.Contains("crashed"), "the owner's chosen card crashed: the next one, said plainly");
            aside.Add("8086:9a68");
            d = D(Mains(), false, aside);
            Runner.True(d.Mode == "none" && d.Rule == "R4", "every chip crashed: the CPU draws");
            d = GpuEngine.Decide("auto", new List<GpuChip> { Nvidia() }, OnBattery(), "yes");
            Runner.True(d.Strong && d.Rule == "R8", "only a card on a laptop: kept on battery (R8)");
        }

        // 7.0 hardening H1: an unknown or failed power reading on a laptop must keep the last good one (never a desktop on mains)
        public static void Test_GpuPolicy_UnknownReadingKeepsTheLaptopOnBattery()
        {
            GpuEngine.ResetBatteryForTests();
            GpuPower a = GpuEngine.FromStatus(true, 0, 1, 70, 0);            // battery, not charging, 70 %
            Runner.True(a.HasBattery && !a.PluggedIn && !a.OnMains && a.Percent == 70, "on battery is read as on battery");
            GpuPower b = GpuEngine.FromStatus(true, 255, 255, 255, 0);        // Windows blinks: everything unknown
            Runner.True(b.HasBattery && !b.PluggedIn && !b.Charging, "unknown keeps the laptop on battery (no 'charging' from 255)");
            GpuPower c = GpuEngine.FromStatus(false, 0, 0, 0, 0);             // the call itself failed
            Runner.True(c.HasBattery && !c.PluggedIn, "a failed read keeps the last state");
            Runner.True(D(c).Mode == "chip" && !D(c).Strong, "so the built-in chip still draws");
            GpuPower d = GpuEngine.FromStatus(true, 1, 9, 80, 0);             // charger back, charging
            Runner.True(d.PluggedIn && d.Charging && d.OnMains, "plugged in and charging");
            GpuPower e = GpuEngine.FromStatus(true, 255, 255, 255, 0);
            Runner.True(e.HasBattery && e.PluggedIn && !e.Charging, "unknown after plugging in keeps 'plugged in'");
            GpuEngine.ResetBatteryForTests();
            GpuPower desk = GpuEngine.FromStatus(true, 1, 128, 255, 0);       // a desktop: no battery
            Runner.True(!desk.HasBattery && desk.OnMains, "a desktop is a desktop");
            GpuPower desk2 = GpuEngine.FromStatus(true, 255, 255, 255, 0);
            Runner.True(!desk2.HasBattery && desk2.PluggedIn, "a PC that never had a battery stays a desktop on unknown");
            GpuEngine.ResetBatteryForTests();
        }

        // 7.0 hardening H2: sleep, wake and lock hold every switch that is not the owner's own
        public static void Test_GpuPolicy_NoSwitchWhileSettling()
        {
            GpuEngine.ResetForTests();
            Runner.True(!GpuEngine.Settling(100), "awake and unlocked: free to switch");
            Runner.True(GpuEngine.WakeHold >= 5 && GpuEngine.UnlockHold >= 3, "the holds are not zero");
        }

        public static void Test_GpuPolicy_LowBatteryEffects()
        {
            Runner.True(GpuPolicy.BatteryEffects(OnBattery(50)) == null, "50% on battery: full effects");
            Runner.True(GpuPolicy.BatteryEffects(OnBattery(20)) == "lite", "20%: lighter");
            Runner.True(GpuPolicy.BatteryEffects(OnBattery(9)) == "calm", "9%: calm");
            GpuPower low = Mains(); low.Percent = 5;
            Runner.True(GpuPolicy.BatteryEffects(low) == null, "5% but charging: full effects");
            Runner.True(GpuPolicy.BatteryEffects(new GpuPower { HasBattery = false }) == null, "a desktop: full effects");
            Runner.True(GpuPolicy.Rules.Length >= 14, "Settings gets every rule: " + GpuPolicy.Rules.Length);
        }
    }
}
