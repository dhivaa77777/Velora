// Velora - GpuEngine.Chips.cs (5.1): the GPU support engine's knowledge - the chips (DXGI), the power (battery, charger,
// Energy saver), the owner's choice and the decision rules (the charging rule). Overview: GpuEngine.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SecureFolder
{
    internal sealed class GpuChip
    {
        public string Id = "", Name = "", Brand = "", Luid = "";
        public long OwnMb;
        public bool Separate;
    }

    internal sealed class GpuPower
    {
        public bool HasBattery, PluggedIn = true, Saver, Charging, Draining;
        public int Percent = -1;
        /// <summary>Mains power (GpuPolicy R6): no battery, or plugged in with the battery NOT draining - charging, full, or
        /// held by a battery-care limit (plugged in + not charging is fine; plugged in + discharging = a charger too weak).</summary>
        public bool OnMains { get { return !HasBattery || (PluggedIn && !Draining); } }
        /// <summary>A laptop that must spare its battery (R7): not on mains power, or Windows is saving energy.</summary>
        public bool Saving { get { return HasBattery && (!OnMains || Saver); } }
        /// <summary>In plain words, for Settings.</summary>
        public string Words
        {
            get
            {
                if (!HasBattery) return "A desktop PC: no battery.";
                string s = "Battery" + (Percent >= 0 ? " " + Percent + "%" : "") + " \u00b7 ";
                s += !PluggedIn ? "on battery" : Draining ? "plugged in, but the charger is too weak - the battery is going down" : Charging ? "charging" : "plugged in (full or held by battery care)";
                return s + (Saver ? " \u00b7 Windows is saving energy" : "") + ".";
            }
        }
    }

    internal sealed class GpuDecision
    {
        public string Mode = "windows";            // "chip" | "windows" | "none"
        public GpuChip Chip;
        public string Reason = "", Rule = "";
        public bool Strong { get { return Mode == "chip" && Chip != null && Chip.Separate; } }
        /// <summary>The window's extra start arguments for this decision.</summary>
        public string Arguments { get { return Mode == "none" ? " --disable-gpu" : Mode == "chip" && Chip != null && Chip.Luid != "" ? " --use-adapter-luid=" + Chip.Luid : ""; } }
    }

    internal static partial class GpuEngine
    {
        // ---------------- the chips ----------------
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct AdapterDesc1
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
            public uint VendorId, DeviceId, SubSysId, Revision;
            public UIntPtr DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
            public uint LuidLow; public int LuidHigh; public uint Flags;
        }
        [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDXGIFactory1
        {
            void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
            [PreserveSig] int EnumAdapters(uint i, out IntPtr a); void MakeWindowAssociation(); void GetWindowAssociation();
            void CreateSwapChain(); void CreateSoftwareAdapter();
            [PreserveSig] int EnumAdapters1(uint i, [MarshalAs(UnmanagedType.Interface)] out IDXGIAdapter1 a);
            [PreserveSig] int IsCurrent();
        }
        [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDXGIAdapter1
        {
            void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
            void EnumOutputs(); void GetDesc(); void CheckInterfaceSupport();
            [PreserveSig] int GetDesc1(out AdapterDesc1 d);
        }
        [DllImport("dxgi.dll")] private static extern int CreateDXGIFactory1(ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IDXGIFactory1 f);

        /// <summary>The graphics chips Windows can draw with (null when Windows could not say).</summary>
        public static List<GpuChip> Chips()
        {
            try
            {
                Guid g = typeof(IDXGIFactory1).GUID; IDXGIFactory1 f;
                if (CreateDXGIFactory1(ref g, out f) != 0 || f == null) return null;
                List<GpuChip> list = new List<GpuChip>();
                try
                {
                    for (uint i = 0; i < 16; i++)
                    {
                        IDXGIAdapter1 a;
                        if (f.EnumAdapters1(i, out a) != 0 || a == null) break;
                        try
                        {
                            AdapterDesc1 d;
                            if (a.GetDesc1(out d) != 0) continue;
                            GpuChip c = Make(d.Description, d.VendorId, d.DeviceId, (long)((ulong)d.DedicatedVideoMemory / (1024UL * 1024UL)), d.LuidHigh, d.LuidLow, d.Flags);
                            if (c != null && !list.Exists(x => x.Luid == c.Luid)) list.Add(c);
                        }
                        finally { Marshal.ReleaseComObject(a); }
                    }
                }
                finally { Marshal.ReleaseComObject(f); }
                return list;
            }
            catch (Exception ex) { Program.Trace("graphics: chips not listed: " + ex.Message); return null; }
        }

        /// <summary>One adapter as Windows describes it; null for the software fallback (used by the tests too).</summary>
        public static GpuChip Make(string name, uint vendor, uint device, long ownMb, int luidHigh, uint luidLow, uint flags)
        {
            const uint Software = 2, Microsoft = 0x1414;
            if ((flags & Software) != 0 || vendor == Microsoft) return null;
            name = Clean(name, 100);
            if (name == "") return null;
            GpuChip c = new GpuChip();
            c.Name = name;
            c.Id = vendor.ToString("x4") + ":" + device.ToString("x4");
            c.Brand = vendor == 0x10de ? "NVIDIA" : vendor == 0x1002 || vendor == 0x1022 ? "AMD" : vendor == 0x8086 ? "Intel" : vendor == 0x5143 || vendor == 0x4d4f4351 ? "Qualcomm" : vendor == 0x13b5 ? "Arm" : "Other";
            c.OwnMb = Math.Max(0, ownMb);
            c.Separate = c.OwnMb >= 512;
            c.Luid = luidHigh.ToString(CultureInfo.InvariantCulture) + "," + luidLow.ToString(CultureInfo.InvariantCulture);
            return c;
        }

        internal static string Clean(string s, int max)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char ch in (s ?? "").Trim()) if (!char.IsControl(ch) && ch != '<' && ch != '>' && ch != '"' && ch != '\\') sb.Append(ch);
            return sb.Length > max ? sb.ToString(0, max) : sb.ToString();
        }

        /// <summary>Velora's recommendation: the separate card with the most memory, else the built-in chip (null: none).</summary>
        public static GpuChip Recommended(List<GpuChip> chips)
        {
            GpuChip best = null;
            foreach (GpuChip c in chips ?? new List<GpuChip>())
                if (best == null || (c.Separate && !best.Separate) || (c.Separate == best.Separate && c.OwnMb > best.OwnMb)) best = c;
            return best;
        }

        private static GpuChip PowerSaving(List<GpuChip> chips)
        {
            GpuChip best = null;
            foreach (GpuChip c in chips ?? new List<GpuChip>()) if (!c.Separate && best == null) best = c;
            return best;
        }

        // ---------------- power ----------------
        [StructLayout(LayoutKind.Sequential)]
        private struct SystemPowerStatus { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
        [DllImport("kernel32", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetSystemPowerStatus(out SystemPowerStatus s);
        [DllImport("powrprof.dll")] private static extern uint PowerGetEffectiveOverlayScheme(out Guid scheme);
        private static readonly Guid BestEfficiency = new Guid("961cc777-2547-4f9d-8174-7d86181b8a7a");

        // ---- what Windows reports can blink (after sleep, on a dock, a driver busy): "unknown" must never turn a laptop on battery into
        // ---- a desktop PC on mains (that would wake the separate card on the battery). Once a battery has been seen, an unknown or failed
        // ---- reading keeps the last good one (7.0 hardening H1).
        private static bool everBattery, lastPlugged = true;
        private static readonly object powerSync = new object();

        /// <summary>Battery, charger and Windows' energy saving right now (a desktop: no battery, plugged in).</summary>
        public static GpuPower Power()
        {
            bool ok = false; SystemPowerStatus s = new SystemPowerStatus();
            try { ok = GetSystemPowerStatus(out s); } catch { ok = false; }
            GpuPower p = FromStatus(ok, s.ACLineStatus, s.BatteryFlag, s.BatteryLifePercent, s.SystemStatusFlag);
            try { Guid g; if (PowerGetEffectiveOverlayScheme(out g) == 0 && g == BestEfficiency) p.Saver = true; } catch (System.Exception dx) { Diag.Note("GpuEngine.Chips", dx); }   // "Best power efficiency" (older Windows: not there)
            p.Draining = p.HasBattery && p.PluggedIn && !p.Charging && drainingSteady;            // kept up to date by the watcher (RefreshBattery)
            return p;
        }

        /// <summary>Turns Windows' power-status numbers into a GpuPower (pure apart from the "a battery was seen" memory; tests feed it).
        /// ac: 0 battery, 1 mains, 255 unknown. flag: 128 no battery, 255 unknown, bit 8 charging. percent: 0-100, 255 unknown.</summary>
        internal static GpuPower FromStatus(bool ok, byte ac, byte flag, byte percent, byte sysFlag)
        {
            GpuPower p = new GpuPower();
            lock (powerSync)
            {
                if (!ok)
                {
                    if (everBattery) { p.HasBattery = true; p.PluggedIn = lastPlugged; }          // a failed read on a laptop: keep what was known
                    return p;
                }
                bool batteryKnown = flag != 255, has = batteryKnown && flag != 128;
                if (has) everBattery = true;
                if (!batteryKnown && everBattery) has = true;                                       // 255 = unknown: still the laptop it was
                p.HasBattery = has;
                if (ac == 255) p.PluggedIn = everBattery ? lastPlugged : true;                     // unknown charger: the last known state
                else { p.PluggedIn = ac != 0; lastPlugged = p.PluggedIn; }
                p.Saver = sysFlag == 1;                                                             // Windows' Energy / Battery saver is on
                p.Percent = percent <= 100 ? percent : -1;
                p.Charging = has && batteryKnown && (flag & 8) != 0;                                // 8 = charging (255 would set every bit)
            }
            return p;
        }

        // ---- a charger too weak to keep up (plugged in, battery going down) - read from Windows' battery driver ----
        // Steady, not a blink: draining counts after 15 s of discharging on mains power, and ends after 60 s without
        // (a heavy moment can drain a battery for a few seconds even on a good charger).
        private static bool drainingSteady;
        private static double drainSince = -1, calmSince = -1;
        private static double trendAt = -1; private static int trendPct = -1;
        internal const double DrainOn = 15, DrainOff = 60;

        /// <summary>Called by the watcher every few seconds (now = seconds on any steady clock).</summary>
        internal static void RefreshBattery(double now)
        {
            bool? discharging = null;
            try
            {
                using (System.Management.ManagementObjectSearcher q = new System.Management.ManagementObjectSearcher(@"root\wmi", "SELECT PowerOnline, Discharging, Charging FROM BatteryStatus"))
                    foreach (System.Management.ManagementBaseObject o in q.Get())
                        using (o)
                        {
                            bool online = o["PowerOnline"] is bool && (bool)o["PowerOnline"], dis = o["Discharging"] is bool && (bool)o["Discharging"];
                            if (online) discharging = (discharging ?? false) || dis;
                        }
            }
            catch { discharging = null; }
            GpuPower raw = new GpuPower();
            try { SystemPowerStatus s; if (GetSystemPowerStatus(out s)) { raw = FromStatus(true, s.ACLineStatus, s.BatteryFlag, s.BatteryLifePercent, s.SystemStatusFlag); } } catch (System.Exception dx) { Diag.Note("GpuEngine.Chips", dx); }
            if (discharging == null)
            {
                // no battery driver answer: the percentage on mains power going down 2 points or more within 5 minutes
                if (!raw.HasBattery || !raw.PluggedIn || raw.Charging || raw.Percent < 0) { trendAt = -1; discharging = false; }
                else
                {
                    if (trendAt < 0 || raw.Percent > trendPct || now - trendAt > 300) { trendAt = now; trendPct = raw.Percent; }
                    discharging = trendPct - raw.Percent >= 2;
                }
            }
            NoteDraining(discharging == true && raw.HasBattery && raw.PluggedIn && !raw.Charging, now);
        }

        /// <summary>The steadiness of "draining" (tests drive it with their own clock).</summary>
        internal static void NoteDraining(bool discharging, double now)
        {
            if (discharging) { calmSince = -1; if (drainSince < 0) drainSince = now; if (now - drainSince >= DrainOn) drainingSteady = true; }
            else { drainSince = -1; if (calmSince < 0) calmSince = now; if (now - calmSince >= DrainOff) drainingSteady = false; }
        }

        internal static bool DrainingSteady { get { return drainingSteady; } }
        internal static void ResetBatteryForTests() { drainingSteady = false; drainSince = calmSince = trendAt = -1; trendPct = -1; lock (powerSync) { everBattery = false; lastPlugged = true; } }
        // ---------------- the choice ----------------
        /// <summary>Tests only: a made-up folder for the choice file (never the owner's own).</summary>
        internal static string ChoiceFolder = null;
        private static string ChoiceFile { get { return Path.Combine(ChoiceFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Velora"), "graphics.txt"); } }

        /// <summary>"auto" (the recommendation), "windows", "none" or a chip id ("10de:25ad").</summary>
        public static string Choice()
        {
            try
            {
                string file = ChoiceFile;
                if (!File.Exists(file)) return "auto";                        // 7.0.0: no choice made yet is normal (the recommendation), not an error to log every time the window opens
                foreach (string line in File.ReadAllLines(file))
                    if (line.StartsWith("choice=", StringComparison.Ordinal)) return ValidChoice(line.Substring(7).Trim());
            }
            catch (System.Exception dx) { Diag.Note("GpuEngine.Chips", dx); }       // a file that exists but cannot be read IS worth a line
            return "auto";
        }

        public static string ValidChoice(string c)
        {
            c = (c ?? "").Trim().ToLowerInvariant();
            if (c == "auto" || c == "windows" || c == "none") return c;
            if (c.Length == 9 && c[4] == ':') { foreach (char ch in c) if (ch != ':' && !Uri.IsHexDigit(ch)) return "auto"; return c; }
            return "auto";
        }

        public static void SaveChoice(string choice)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ChoiceFile));
            File.WriteAllText(ChoiceFile, "# Velora: which graphics chip the window draws with (Settings > This window > Graphics)\r\nchoice=" + ValidChoice(choice) + "\r\n");
        }

        /// <summary>What to draw with now, by the GPU POLICY's rules (GpuPolicy.cs: R1-R8). installer = gpu.txt's answer (R2);
        /// setAside = chips that crashed (R4); flickerHold = the flicker guard keeps the built-in chip (G4).</summary>
        public static GpuDecision Decide(string choice, List<GpuChip> chips, GpuPower power, string installer, ICollection<string> setAside = null, bool flickerHold = false)
        {
            GpuDecision d = new GpuDecision();
            choice = ValidChoice(choice);
            power = power ?? new GpuPower();
            if (choice == "none") { d.Mode = "none"; d.Rule = "R1"; d.Reason = "you chose no graphics chip"; return d; }
            if (chips == null)
            {
                d.Rule = "R2";
                if (installer == "no") { d.Mode = "none"; d.Reason = "no usable graphics chip was found"; }
                else { d.Mode = "windows"; d.Reason = "Windows could not list the graphics chips, so Windows decides"; }
                return d;
            }
            List<GpuChip> usable = setAside == null || setAside.Count == 0 ? chips : chips.FindAll(c => !setAside.Contains(c.Id));
            if (usable.Count == 0) { d.Mode = "none"; d.Rule = chips.Count > 0 ? "R4" : "R2"; d.Reason = chips.Count > 0 ? "every graphics chip crashed, so the CPU draws until Velora restarts" : "this PC has no graphics chip Velora can use"; return d; }
            if (choice == "windows") { d.Mode = "windows"; d.Rule = "R3"; d.Reason = "you chose Windows' own graphics settings"; return d; }
            GpuChip want = null;
            if (choice != "auto") want = usable.Find(c => c.Id == choice);
            bool chosen = want != null;
            bool crashed = choice != "auto" && want == null && chips.Exists(c => c.Id == choice);
            if (want == null) want = Recommended(usable);
            d.Mode = "chip"; d.Chip = want;
            string who = chosen ? "your choice" : crashed ? "the chip you chose crashed, so the next one" : choice != "auto" ? "recommended (the chip you chose is not in this PC now)" : "recommended";
            if (!power.HasBattery) { d.Rule = "R5"; d.Reason = who + " - a desktop PC, no power rules"; return d; }
            if (want.Separate && (power.Saving || flickerHold))
            {
                GpuChip saver = PowerSaving(usable);
                if (saver != null)
                {
                    d.Chip = saver;
                    d.Rule = flickerHold && !power.Saving ? "G4" : "R7";
                    d.Reason = flickerHold && !power.Saving ? "the power kept coming and going, so the card waits until the power is steady for 10 minutes"
                        : !power.PluggedIn ? "on battery: the built-in chip saves it"
                        : power.Draining ? "the charger is too weak to keep up: the built-in chip"
                        : "Windows is saving energy: the built-in chip";
                    return d;
                }
                d.Rule = "R8"; d.Reason = who + " - the only chip, so it is kept on battery too (better than the CPU)";
                return d;
            }
            d.Rule = want.Separate ? "R6" : "R9";
            d.Reason = want.Separate ? who + " - on mains power" : who;
            if (crashed) d.Rule = "R4";
            return d;
        }

        /// <summary>Now, for this PC (with the engine's crash list and flicker guard).</summary>
        public static GpuDecision DecideNow() { return Decide(Choice(), Chips(), Power(), InstallState, SetAside(), FlickerHold); }

        /// <summary>Everything Settings shows, as JSON (for Velora's own window only).</summary>
        public static string StatusJson(GpuDecision now)
        {
            List<GpuChip> chips = Chips();
            GpuPower p = Power();
            GpuChip rec = Recommended(chips);
            StringBuilder sb = new StringBuilder("{\"chips\":[");
            if (chips != null)
                for (int i = 0; i < chips.Count; i++)
                {
                    GpuChip c = chips[i];
                    if (i > 0) sb.Append(',');
                    sb.Append("{\"id\":").Append(Http.Json(c.Id)).Append(",\"name\":").Append(Http.Json(c.Name)).Append(",\"brand\":").Append(Http.Json(c.Brand))
                      .Append(",\"mb\":").Append(c.OwnMb.ToString(CultureInfo.InvariantCulture)).Append(",\"separate\":").Append(c.Separate ? "true" : "false")
                      .Append(",\"recommended\":").Append(rec != null && rec.Id == c.Id ? "true" : "false").Append('}');
                }
            sb.Append("],\"listed\":").Append(chips != null ? "true" : "false");
            sb.Append(",\"choice\":").Append(Http.Json(Choice()));
            sb.Append(",\"power\":{\"battery\":").Append(p.HasBattery ? "true" : "false").Append(",\"plugged\":").Append(p.PluggedIn ? "true" : "false")
              .Append(",\"charging\":").Append(p.Charging ? "true" : "false").Append(",\"draining\":").Append(p.Draining ? "true" : "false")
              .Append(",\"mains\":").Append(p.OnMains ? "true" : "false")
              .Append(",\"saver\":").Append(p.Saver ? "true" : "false").Append(",\"percent\":").Append(p.Percent.ToString(CultureInfo.InvariantCulture))
              .Append(",\"words\":").Append(Http.Json(p.Words)).Append(",\"effects\":").Append(Http.Json(GpuPolicy.BatteryEffects(p))).Append('}');
            if (now != null)
                sb.Append(",\"using\":{\"mode\":").Append(Http.Json(now.Mode)).Append(",\"chip\":").Append(Http.Json(now.Chip != null ? now.Chip.Name : ""))
                  .Append(",\"id\":").Append(Http.Json(now.Chip != null ? now.Chip.Id : "")).Append(",\"strong\":").Append(now.Strong ? "true" : "false")
                  .Append(",\"rule\":").Append(Http.Json(now.Rule)).Append(",\"reason\":").Append(Http.Json(now.Reason)).Append('}');
            // the GPU policy: its rules, what a change waits for, what was set aside, the last changes (GpuPolicy.cs)
            sb.Append(",\"policy\":{\"waiting\":").Append(Http.Json(Waiting)).Append(",\"flicker\":").Append(FlickerHold ? "true" : "false").Append(",\"setAside\":[");
            int k = 0; foreach (string id in SetAside()) sb.Append(k++ > 0 ? "," : "").Append(Http.Json(id));
            sb.Append("],\"rules\":[");
            for (int i = 0; i < GpuPolicy.Rules.Length; i++) sb.Append(i > 0 ? "," : "").Append("[").Append(Http.Json(GpuPolicy.Rules[i][0])).Append(',').Append(Http.Json(GpuPolicy.Rules[i][1])).Append(']');
            sb.Append("],\"history\":[");
            k = 0; foreach (string[] hrow in History()) { sb.Append(k++ > 0 ? "," : "").Append('['); for (int j = 0; j < hrow.Length; j++) sb.Append(j > 0 ? "," : "").Append(Http.Json(hrow[j])); sb.Append(']'); }
            sb.Append("]}");
            return sb.Append('}').ToString();
        }
    }
}
