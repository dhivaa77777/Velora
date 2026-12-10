// Velora - GpuPolicy.cs (5.1): THE GPU POLICY - the written rules the GPU support engine (GpuEngine.cs) follows to choose the
// graphics chip, and the guards that keep a switch from ever being sloppy. Everything here is plain data + pure functions
// with a clock passed in, so every rule is tested (tests/core/GpuPolicyTests.cs). Settings shows the same rules.
//
//   WHICH CHIP (Rule)                                                              -> the chip
//   R1  You chose "No graphics chip"                                                  the CPU draws
//   R2  Windows could not list the chips                                              installer's answer / Windows
//   R3  You chose "Let Windows decide"                                                Windows' own settings
//   R4  A chip that crashed twice in 10 minutes is set aside until Velora restarts    the next chip
//   R5  A desktop PC (no battery): no power rules                                     your choice / the strongest
//   R6  A laptop draws with a SEPARATE card only on MAINS POWER:
//         plugged in AND the battery is not draining (charging, full, or held by a
//         battery-care limit) AND Windows is not saving energy                       your choice / the strongest
//   R7  Otherwise (battery, a charger too weak to keep up, Energy saver,
//         "Best power efficiency")                                                    the built-in chip
//   R8  A laptop whose only chip is a separate card keeps it (better than the CPU)
//   R9  A built-in chip may always draw, on battery or mains (it uses little power)
//
//   WHEN TO SWITCH (the Gate - steadiness, so a loose cable never makes it flicker)
//   G1  To a WEAKER chip (power gone): after power has stayed gone 4 s               - the battery is spared at once
//   G2  To a STRONGER chip (power back): after mains power has been steady 20 s
//   G3  At least 45 s between two switches toward a stronger chip
//   G4  Flicker guard: after 3 switches within 10 minutes, no more switches UP to the card until
//       power has been steady for 10 minutes (switches down to save the battery still happen)
//   G5  Your own choice, a chip removed (dock, eGPU, Remote Desktop) or a crashed chip: at once
//
//   EFFECTS ON BATTERY (told to the page's Resource Manager)
//   E1  On battery at 20 % or less: lighter effects;  at 10 % or less: calm effects
//
//   NEVER: Windows' own graphics settings are never written; nothing is sent anywhere.
using System;
using System.Collections.Generic;

namespace SecureFolder
{
    internal static class GpuPolicy
    {
        // ---- the timings (seconds) ----
        public const double WeakerHold = 4, StrongerHold = 20, StrongerCooldown = 45, FlickerWindow = 600, FlickerQuietFor = 600;
        public const int FlickerSwitches = 3, CrashLimit = 2;
        public const double CrashWindow = 600;
        public const int LowBattery = 20, VeryLowBattery = 10;

        /// <summary>The rules in plain words, for Settings (id, text).</summary>
        public static readonly string[][] Rules = {
            new[] { "R1", "You chose “No graphics chip”: the CPU draws." },
            new[] { "R2", "Windows could not list the chips: Windows decides (or the CPU, if the installer found none)." },
            new[] { "R3", "You chose “Let Windows decide”: Windows’ own graphics settings choose." },
            new[] { "R4", "A chip that crashes twice in 10 minutes is set aside until Velora restarts." },
            new[] { "R5", "A desktop PC has no battery: no power rules, the strongest chip (or your choice)." },
            new[] { "R6", "A laptop uses a separate card only on mains power: plugged in, the battery not draining (charging, full, or held by a battery-care limit), and Windows not saving energy." },
            new[] { "R7", "On battery, with a charger too weak to keep up, or with Energy saver: the built-in chip." },
            new[] { "R8", "A laptop whose only chip is a separate card keeps it on battery too (better than the CPU)." },
            new[] { "R9", "A built-in chip may always draw, on battery or mains (it uses little power)." },
            new[] { "G1", "Power gone: the switch to the built-in chip waits 4 s (a loose cable is not a switch)." },
            new[] { "G2", "Power back: the switch to the card waits until mains power has been steady for 20 s." },
            new[] { "G3", "At least 45 s between two switches up to the card." },
            new[] { "G4", "Flicker guard: after 3 switches in 10 minutes the card waits until the power has been steady for 10 minutes." },
            new[] { "G5", "Your own choice, a chip removed (dock, external card, Remote Desktop) or a crashed chip: at once." },
            new[] { "E1", "On battery at 20 % or less the effects get lighter, at 10 % calm." },
            new[] { "G6", "If Windows cannot read the battery for a moment (after sleep, on a dock), Velora keeps the last good reading - a laptop never turns into a desktop PC." },
            new[] { "G7", "While Windows sleeps, wakes up (8 s) or is locked, no switch is made; the window never restarts behind a lock screen." },
            new[] { "G8", "A switch to a stronger chip never restarts the window while you are working: it waits until the page has been quiet for 30 s with no music, slideshow or open photo; a switch to save the battery waits for 3 s of quiet." },
            new[] { "G9", "6.3.1: the chip is chosen once when the window opens; a change of power (charger out or in, Energy saver, sleep) never switches it while Velora runs, and Velora does not watch the battery or list the chips in the background. Rules R6-R8 and G1-G4 stay in the code but are switched off." },
            new[] { "N1", "Windows’ settings are never changed, and nothing is sent anywhere." } };

        /// <summary>Is this a step DOWN in drawing power (toward the CPU / a built-in chip)?</summary>
        public static bool IsWeaker(GpuDecision from, GpuDecision to)
        {
            return Rank(to) < Rank(from);
        }

        private static int Rank(GpuDecision d)
        {
            if (d == null) return 0;
            if (d.Mode == "none") return 0;
            if (d.Mode == "windows") return 1;
            return d.Strong ? 3 : 2;
        }

        /// <summary>The effects level the battery asks for: null (no limit), "lite" or "calm" (E1).</summary>
        public static string BatteryEffects(GpuPower p)
        {
            if (p == null || !p.HasBattery || p.OnMains || p.Percent < 0) return null;
            return p.Percent <= VeryLowBattery ? "calm" : p.Percent <= LowBattery ? "lite" : null;
        }
    }

    /// <summary>
    /// The Gate: given what the rules want NOW, says whether the engine may switch NOW (G1-G5). Holds its own memory
    /// (when the wish started, past switches, the flicker guard). The clock is passed in (seconds), so tests can drive it.
    /// </summary>
    internal sealed class GpuGate
    {
        private string wishArgs;                  // what the rules want, if different from what is in use
        private double wishSince;
        private double lastSwitch = double.NegativeInfinity, lastPowerChange = double.NegativeInfinity;
        private readonly List<double> switches = new List<double>();
        private bool lastMains, seenPower, flickering;

        /// <summary>Tell the gate about the power now (power changes keep the flicker guard on; steady power ends it).</summary>
        public void Power(GpuPower p, double now)
        {
            bool mains = p == null || p.OnMains;
            if (seenPower && mains != lastMains) lastPowerChange = now;
            lastMains = mains; seenPower = true;
            if (flickering && now - lastPowerChange >= GpuPolicy.FlickerQuietFor) { flickering = false; switches.Clear(); }
        }

        /// <summary>True while the flicker guard keeps the built-in chip (G4).</summary>
        public bool Flickering { get { return flickering; } }

        /// <summary>
        /// May the engine change from <paramref name="current"/> to <paramref name="wanted"/> at <paramref name="now"/>?
        /// immediate = G5 (the owner's choice, a chip removed, a crashed chip). wait = seconds still to wait; why = the rule.
        /// </summary>
        public bool May(GpuDecision current, GpuDecision wanted, bool immediate, double now, out double wait, out string why)
        {
            wait = 0; why = "";
            if (current != null && wanted.Arguments == current.Arguments) { wishArgs = null; why = "no change"; return false; }
            if (wanted.Arguments != wishArgs) { wishArgs = wanted.Arguments; wishSince = now; }
            if (immediate) { why = "G5"; return true; }
            if (GpuPolicy.IsWeaker(current, wanted))
            {
                wait = GpuPolicy.WeakerHold - (now - wishSince);
                why = "G1";
                return wait <= 0;
            }
            Prune(now);
            if (!flickering && switches.Count >= GpuPolicy.FlickerSwitches) flickering = true;     // the next switch up would be one too many
            if (flickering) { wait = GpuPolicy.FlickerQuietFor - (now - lastPowerChange); why = "G4"; return false; }
            double hold = GpuPolicy.StrongerHold - (now - wishSince), cool = GpuPolicy.StrongerCooldown - (now - lastSwitch);
            wait = Math.Max(hold, cool);
            why = hold > 0 ? "G2" : cool > 0 ? "G3" : "G2";
            return wait <= 0;
        }

        /// <summary>A switch happened (for G3 and G4).</summary>
        public void Switched(double now)
        {
            lastSwitch = now; wishArgs = null;
            switches.Add(now);
            Prune(now);
        }

        private void Prune(double now) { switches.RemoveAll(t => now - t > GpuPolicy.FlickerWindow); }
    }
}