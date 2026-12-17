// Velora - tests/core/GraphicsTests.cs: which graphics chip the window draws with (5.1, GpuEngine.cs) - every brand, laptops
// and desktops, on battery and plugged in, Energy saver, the owner's choice.
using System;
using System.Collections.Generic;
using System.IO;
using SecureFolder;

namespace VeloraTests
{
    public static class GraphicsTests
    {
        static GpuChip Intel() { return GpuEngine.Make("Intel(R) UHD Graphics", 0x8086, 0x9a68, 128, 0, 65357, 0); }
        static GpuChip Nvidia() { return GpuEngine.Make("NVIDIA GeForce RTX 2050", 0x10de, 0x25ad, 3962, 0, 70726, 0); }
        static GpuChip AmdBuiltIn() { return GpuEngine.Make("AMD Radeon(TM) Graphics", 0x1002, 0x1681, 512 - 1, 0, 5, 0); }
        static GpuChip AmdCard() { return GpuEngine.Make("AMD Radeon RX 7800 XT", 0x1002, 0x747e, 16368, 0, 7, 0); }
        static GpuPower Desktop() { return new GpuPower { HasBattery = false, PluggedIn = true }; }
        static GpuPower Plugged() { return new GpuPower { HasBattery = true, PluggedIn = true }; }
        static GpuPower Battery() { return new GpuPower { HasBattery = true, PluggedIn = false }; }
        static GpuPower Saver() { return new GpuPower { HasBattery = true, PluggedIn = true, Saver = true }; }
        static List<GpuChip> L(params GpuChip[] c) { return new List<GpuChip>(c); }

        public static void Test_Graphics_ChipsAreDescribed()
        {
            GpuChip n = Nvidia(), i = Intel();
            Runner.True(n.Brand == "NVIDIA" && n.Separate && n.Id == "10de:25ad" && n.Luid == "0,70726", "NVIDIA: a separate card, id and Windows number");
            Runner.True(i.Brand == "Intel" && !i.Separate, "Intel UHD: built in");
            Runner.True(AmdCard().Separate && AmdCard().Brand == "AMD" && !AmdBuiltIn().Separate, "AMD card vs AMD built in");
            Runner.True(GpuEngine.Make("Microsoft Basic Render Driver", 0x1414, 0x8c, 0, 0, 1, 2) == null, "Windows' software fallback is never listed");
            Runner.True(GpuEngine.Make("<b>x</b>", 0x8086, 1, 0, 0, 1, 0).Name.IndexOf('<') < 0, "names are plain text");
        }

        public static void Test_Graphics_RecommendsTheStrongestCard()
        {
            Runner.True(GpuEngine.Recommended(L(Intel(), Nvidia())).Brand == "NVIDIA", "Intel + NVIDIA: NVIDIA");
            Runner.True(GpuEngine.Recommended(L(AmdBuiltIn(), Nvidia(), AmdCard())).Name.Contains("7800"), "two cards: the one with more memory");
            Runner.True(GpuEngine.Recommended(L(Intel())).Brand == "Intel", "only built in: built in");
            Runner.True(GpuEngine.Recommended(L()) == null, "none: none");
        }

        public static void Test_Graphics_ChargingRule()
        {
            GpuDecision d = GpuEngine.Decide("auto", L(Intel(), Nvidia()), Plugged(), "yes");
            Runner.True(d.Mode == "chip" && d.Chip.Brand == "NVIDIA" && d.Strong && d.Arguments == " --use-adapter-luid=0,70726", "laptop plugged in: NVIDIA (" + d.Reason + ")");
            d = GpuEngine.Decide("auto", L(Intel(), Nvidia()), Battery(), "yes");
            Runner.True(d.Chip.Brand == "Intel" && !d.Strong && d.Reason.Contains("battery"), "laptop on battery: Intel (" + d.Reason + ")");
            d = GpuEngine.Decide("auto", L(Intel(), Nvidia()), Saver(), "yes");
            Runner.True(d.Chip.Brand == "Intel" && d.Reason.Contains("saving"), "Energy saver on: Intel (" + d.Reason + ")");
            d = GpuEngine.Decide("10de:25ad", L(Intel(), Nvidia()), Battery(), "yes");
            Runner.True(d.Chip.Brand == "Intel", "NVIDIA chosen, on battery: still Intel");
            d = GpuEngine.Decide("auto", L(AmdCard()), Desktop(), "yes");
            Runner.True(d.Chip.Brand == "AMD" && d.Strong, "desktop: no charging rule");
            d = GpuEngine.Decide("auto", L(Nvidia()), Battery(), "yes");
            Runner.True(d.Chip.Brand == "NVIDIA", "a laptop whose only chip is a card keeps it on battery (better than the CPU)");
        }

        /// <summary>7.0.0: nobody has chosen a chip yet is the normal state (the recommendation applies): it must not be logged as a problem each time the window opens.</summary>
        public static void Test_Graphics_NoChoiceYet_IsNormal_AndLogsNothing()
        {
            string old = GpuEngine.ChoiceFolder;
            try
            {
                GpuEngine.ChoiceFolder = Runner.NewFolder("graphics-nochoice");
                int before = Diag.Count;
                Runner.Equal("auto", GpuEngine.Choice(), "no file: the recommendation");
                Runner.Equal("auto", GpuEngine.Choice(), "and again");
                Runner.Equal(before, Diag.Count, "nothing was written to the error log");
                GpuEngine.SaveChoice("none");
                Runner.Equal("none", GpuEngine.Choice(), "a saved choice is still read");
                File.WriteAllText(Path.Combine(GpuEngine.ChoiceFolder, "graphics.txt"), "garbage without a choice line");
                Runner.Equal("auto", GpuEngine.Choice(), "a file with no choice line is the recommendation too");
            }
            finally { GpuEngine.ChoiceFolder = old; }
        }

        public static void Test_Graphics_OwnersChoice()
        {
            GpuDecision d = GpuEngine.Decide("8086:9a68", L(Intel(), Nvidia()), Plugged(), "yes");
            Runner.True(d.Chip.Brand == "Intel" && d.Reason.Contains("your choice"), "the built-in chip on purpose");
            d = GpuEngine.Decide("windows", L(Intel(), Nvidia()), Plugged(), "yes");
            Runner.True(d.Mode == "windows" && d.Arguments == "", "Windows decides: no argument");
            d = GpuEngine.Decide("none", L(Intel(), Nvidia()), Plugged(), "yes");
            Runner.True(d.Mode == "none" && d.Arguments == " --disable-gpu", "none: the CPU draws");
            d = GpuEngine.Decide("1002:747e", L(Intel(), Nvidia()), Plugged(), "yes");
            Runner.True(d.Chip.Brand == "NVIDIA" && d.Reason.Contains("not in this PC"), "a chip that was taken out: the recommendation");
            d = GpuEngine.Decide("auto", null, Plugged(), "no");
            Runner.True(d.Mode == "none", "Windows could not list chips + installer found none: the CPU");
            d = GpuEngine.Decide("auto", null, Plugged(), "yes");
            Runner.True(d.Mode == "windows", "Windows could not list chips: Windows decides");
            d = GpuEngine.Decide("auto", L(), Plugged(), "yes");
            Runner.True(d.Mode == "none", "no chip at all: the CPU");
            Runner.True(GpuEngine.ValidChoice("--evil") == "auto" && GpuEngine.ValidChoice("10DE:25AD") == "10de:25ad" && GpuEngine.ValidChoice("zz:zz") == "auto", "only valid choices are kept");
        }

        public static void Test_Graphics_EngineTellsListenersOnce()
        {
            // the GPU support engine's change signal, with the choice file in a made-up folder under %TEMP%
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "velora-gpu-engine-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            System.IO.Directory.CreateDirectory(dir);
            GpuEngine.ChoiceFolder = dir;
            List<string> heard = new List<string>();
            Action<GpuDecision> l = d => { lock (heard) heard.Add(d.Mode); };
            try
            {
                GpuEngine.Changed += l;
                GpuEngine.Choose("none");
                Runner.True(GpuEngine.Current.Mode == "none" && GpuEngine.WindowArguments == " --disable-gpu", "choosing none: the engine and its window arguments follow");
                GpuEngine.Choose("auto");
                Runner.True(GpuEngine.Current.Mode != "none", "back to the recommendation: " + GpuEngine.Current.Mode);
                lock (heard) Runner.True(heard.Count == 2 && heard[0] == "none", "every listener was told each time: " + string.Join(",", heard.ToArray()));
                GpuEngine.Watch(false);
                lock (heard) Runner.True(heard.Count == 2, "nothing changed: nobody is told again");
                Runner.True(System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "graphics.txt")).Contains("choice=auto"), "the choice was written to the made-up folder only");
            }
            finally
            {
                GpuEngine.Changed -= l;
                GpuEngine.ChoiceFolder = null;
                GpuEngine.Watch(true);
                try { System.IO.Directory.Delete(dir, true); } catch { }
            }
        }

        public static void Test_Graphics_ThisPc()
        {
            List<GpuChip> chips = GpuEngine.Chips();
            Runner.True(chips != null, "Windows lists this PC's chips");
            string names = ""; foreach (GpuChip c in chips) names += c.Name + (c.Separate ? " (card, " : " (built in, ") + c.OwnMb + " MB); ";
            GpuPower p = GpuEngine.Power();
            Runner.True(true, "this PC: " + names + " battery=" + p.HasBattery + " plugged=" + p.PluggedIn + " saver=" + p.Saver);
            string json = GpuEngine.StatusJson(GpuEngine.DecideNow());
            Runner.True(json.StartsWith("{\"chips\":[") && json.Contains("\"using\""), "Settings gets the list: " + json);
        }
    }
}
