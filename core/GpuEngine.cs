// Velora - GpuEngine.cs (5.1): THE GPU SUPPORT ENGINE (engine side). One place that knows everything about graphics
// chips; the rest of Velora only asks it. Its page side is app/js/core/gpu.js.
//
//   What it knows                                                    file
//     the installer's answer   gpu.txt: yes | no (gpu-check.ps1)     GpuEngine.cs        InstallState, InstallName
//     the chips                every chip Windows can draw with      GpuEngine.Chips.cs  Chips(), Recommended()
//     the power                battery, charger, Energy saver        GpuEngine.Chips.cs  Power()
//     the owner's choice       Settings > This window > Graphics     GpuEngine.Chips.cs  Choice(), Choose()
//     the decision             which chip draws NOW, and why         GpuEngine.Chips.cs  Decide(), Current
//
//   Who is connected                                  how
//     AppWindow.cs (Velora's window)      starts on Current.Arguments; listens to Changed -> switches chip on the same page
//     Agent.Velora.cs (Edge fallback)     WindowArguments when it starts
//     Server.cs (/api/v1/hello)           InstallState / InstallName for the page (laptop sessions only)
//     gpu-check.ps1 (install, update)     writes gpu.txt
//     the page (core/gpu.js)              through the window: chips, choice, what draws, switch hand-shake
//
//   The watcher   every 3 s while a window listens: charger pulled out / plugged in, Energy saver on / off -> the
//                 decision again; if the chip to use is different, Changed is raised (once).
//   Photo copies are NOT a GPU job: measured slower than the CPU (see MuseDoor.WarmWorkers). The GPU helps the CPU by
//   taking ALL the drawing, so the CPU is free for the photo work.
// Security: only reads what Windows reports; nothing is sent anywhere; Windows' own graphics settings are never written;
// the choice file holds no secret and a choice only comes from Velora's own window.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace SecureFolder
{
    internal static partial class GpuEngine
    {
        // ================= the installer's answer (gpu.txt in the program folder) =================
        public const string InstallFile = "gpu.txt";
        private static readonly object sync = new object();
        private static bool installLoaded;
        private static string installState = "unknown", installName = "";

        /// <summary>"yes", "no" or "unknown" (no gpu.txt: an install before 5.1, a dev run, the tests).</summary>
        public static string InstallState { get { LoadInstall(); return installState; } }
        /// <summary>What the installer found (may be empty).</summary>
        public static string InstallName { get { LoadInstall(); return installName; } }

        private static void LoadInstall()
        {
            lock (sync)
            {
                if (installLoaded) return;
                installLoaded = true;
                if (string.IsNullOrEmpty(Program.AppRoot)) return;
                try
                {
                    string f = Path.Combine(Program.AppRoot, InstallFile);
                    if (File.Exists(f)) ParseInstall(File.ReadAllLines(f), out installState, out installName);
                }
                catch (System.Exception dx) { Diag.Note("GpuEngine", dx); }
            }
        }

        /// <summary>Reads "gpu=yes|no" and "name=..." lines; anything else is ignored (used by the tests too).</summary>
        public static void ParseInstall(string[] lines, out string gpuState, out string gpuName)
        {
            gpuState = "unknown"; gpuName = "";
            foreach (string raw in lines ?? new string[0])
            {
                string line = (raw ?? "").Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant(), val = line.Substring(eq + 1).Trim();
                if (key == "gpu") { string v = val.ToLowerInvariant(); if (v == "yes" || v == "no") gpuState = v; }
                else if (key == "name") gpuName = Clean(val, 120);
            }
        }

        // ================= the decision now, the watcher and the change signal (follows GpuPolicy.cs) =================
        // Windows tells the engine at once when the power changes (SystemEvents: plugged in / pulled out, Energy saver,
        // sleep and wake, a screen or dock added or removed); a 1-second check backs that up. Every wish to change chip goes
        // through the Gate (GpuPolicy G1-G5): a loose cable or a short dip never makes the window flicker between chips.
        private static GpuDecision current;
        private static readonly GpuGate gate = new GpuGate();
        private static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        private static Timer watcher;
        private static Action<GpuDecision> changed;
        private static List<GpuChip> chipsCache; private static double chipsAt = -1000; private static string chipsSig = "";
        private static double batteryAt = -1000;
        private static string lastSummary = "", waitingFor = "";
        private static readonly HashSet<string> setAside = new HashSet<string>();
        private static readonly Dictionary<string, List<double>> crashes = new Dictionary<string, List<double>>();
        private static readonly List<string[]> history = new List<string[]>();      // { time, from, to, rule, reason }
        private static bool eventsOn;
        // 7.0 hardening H2: while Windows sleeps, wakes up or is locked its power readings blink and a window restart would fail or
        // flash - no switch is made then (only the owner's own choice, a removed chip or a crashed chip may go through, G5).
        private static bool asleep, sessionLocked; private static double holdUntil = -1;
        internal const double WakeHold = 8, UnlockHold = 5;
        /// <summary>The last switch was the owner's choice, a removed chip or a crashed chip (G5): the window must not wait for a quiet moment.</summary>
        internal static bool LastWasImmediate;
        /// <summary>True while a switch must wait for Windows to settle (asleep, just woke, locked, just unlocked).</summary>
        internal static bool Settling(double now) { return asleep || sessionLocked || now < holdUntil; }

        private static double Now { get { return clock.Elapsed.TotalSeconds; } }

        // 6.3.1 (10 Dec 2026): NO MORE AUTOMATIC SWITCHING WHEN THE POWER CHANGES. After a blue screen (PAGE_FAULT_IN_NONPAGED_AREA,
        // nvlddmkm.sys - the NVIDIA driver) at the moment the power dropped, the engine no longer watches the charger / battery / Energy
        // saver, no longer asks Windows for the chip list or the battery (DXGI / WMI) every few seconds, and never moves the window from
        // one chip to the other while it runs. The chip is chosen ONCE when the window opens (the recommended one - the graphics card when
        // there is one - or the owner's choice in Settings) and kept. Only the owner's own choice (Settings) or a chip that crashed twice
        // can still change it. Set to true to bring the old behaviour back (the policy rules R7/G1-G7 are all still there and tested).
        internal static readonly bool PowerSwitching = false;

        /// <summary>The power the decision sees: the real one only when power switching is on; otherwise "no power rules" (R5).</summary>
        private static GpuPower DecisionPower() { return PowerSwitching ? Power() : new GpuPower(); }

        /// <summary>Same as Decide, with the words fixed for a laptop that does not switch by power.</summary>
        private static GpuDecision DecideFor(string choice, List<GpuChip> chips, GpuPower power, bool flicker)
        {
            GpuDecision d = Decide(choice, chips, power, InstallState, setAside, flicker);
            if (!PowerSwitching && d.Rule == "R5") d.Reason = d.Reason.Replace("a desktop PC, no power rules", "kept for the whole run - Velora does not switch chips when the power changes");
            return d;
        }

        /// <summary>Which chip should draw now (decided on first use, then kept up to date by the watcher).</summary>
        public static GpuDecision Current { get { lock (sync) { if (current == null) { if (PowerSwitching) RefreshBattery(Now); current = DecideFor(Choice(), Chips(), DecisionPower(), gate.Flickering); } return current; } } }

        /// <summary>The start arguments for a browser window that draws for Velora (no switching: the Edge fallback).</summary>
        public static string WindowArguments { get { return Current.Arguments; } }

        /// <summary>Chips that crashed twice within 10 minutes this run (GpuPolicy R4).</summary>
        public static ICollection<string> SetAside() { lock (sync) return new List<string>(setAside); }
        /// <summary>The flicker guard holds the built-in chip (GpuPolicy G4).</summary>
        public static bool FlickerHold { get { lock (sync) return gate.Flickering; } }
        /// <summary>What a change is waiting for (a rule and seconds), or "" - for Settings.</summary>
        public static string Waiting { get { lock (sync) return waitingFor; } }

        /// <summary>Raised (on a worker thread) when the chip to use changes, or what Settings shows changes (same chip:
        /// the window only refreshes Settings). The watcher and Windows' power signals run while anyone listens.</summary>
        public static event Action<GpuDecision> Changed
        {
            add { lock (sync) { changed += value; Listen(true); } }
            remove { lock (sync) { changed -= value; if (changed == null) Listen(false); } }
        }

        private static void Listen(bool on)
        {
            if (!PowerSwitching) return;          // 6.3.1: no timer, no Windows power signals - the chip is chosen once (see PowerSwitching)
            if (on && watcher == null) watcher = new Timer(_ => Watch(false), null, 1000, 1000);
            if (!on && watcher != null) { watcher.Dispose(); watcher = null; }
            if (on == eventsOn) return;
            eventsOn = on;
            try
            {
                if (on)
                {
                    Microsoft.Win32.SystemEvents.PowerModeChanged += OnPower;
                    Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplay;
                    Microsoft.Win32.SystemEvents.SessionSwitch += OnSession;
                }
                else
                {
                    Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPower;
                    Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplay;
                    Microsoft.Win32.SystemEvents.SessionSwitch -= OnSession;
                }
            }
            catch (Exception ex) { Program.Trace("gpu engine: Windows power signals not available (" + ex.Message + ") - the 1 s check covers it"); }
        }

        private static void OnPower(object s, Microsoft.Win32.PowerModeChangedEventArgs e)
        {
            // plugged in / pulled out / Energy saver = StatusChange; after sleep the chips are listed again
            if (e.Mode == Microsoft.Win32.PowerModes.Suspend) lock (sync) asleep = true;
            if (e.Mode == Microsoft.Win32.PowerModes.Resume) lock (sync) { chipsAt = -1000; asleep = false; holdUntil = Now + WakeHold; }
            batteryAt = -1000;
            ThreadPool.QueueUserWorkItem(_ => Watch(false));
        }

        private static void OnSession(object s, Microsoft.Win32.SessionSwitchEventArgs e)
        {
            lock (sync)
            {
                if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock) sessionLocked = true;
                else if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock) { sessionLocked = false; holdUntil = Math.Max(holdUntil, Now + UnlockHold); }
            }
        }

        private static void OnDisplay(object s, EventArgs e) { lock (sync) chipsAt = -1000; ThreadPool.QueueUserWorkItem(_ => Watch(false)); }

        /// <summary>The owner chose in Settings: saved, decided again at once (G5).</summary>
        public static void Choose(string choice)
        {
            try { SaveChoice(choice); } catch (Exception ex) { Program.Trace("gpu engine: choice not saved: " + ex.Message); }
            // choosing a set-aside chip by name gives it one more try (R4: Settings says so)
            lock (sync) { string v = ValidChoice(choice); if (setAside.Remove(v)) crashes.Remove(v); }
            Watch(true);
        }

        /// <summary>The window's graphics process ended unexpectedly on this chip. Twice in 10 minutes: set aside (R4).</summary>
        public static void ReportCrash(string chipId)
        {
            if (string.IsNullOrEmpty(chipId)) return;
            bool aside = false;
            lock (sync)
            {
                double now = Now;
                List<double> l;
                if (!crashes.TryGetValue(chipId, out l)) crashes[chipId] = l = new List<double>();
                l.Add(now);
                l.RemoveAll(x => now - x > GpuPolicy.CrashWindow);
                if (l.Count >= GpuPolicy.CrashLimit && setAside.Add(chipId)) aside = true;
            }
            Program.Trace("gpu engine: the graphics process crashed on " + chipId + (aside ? " - set aside until Velora restarts (R4)" : ""));
            if (aside) ThreadPool.QueueUserWorkItem(_ => Watch(true));       // called on the window's own thread: never block it
        }

        /// <summary>The last changes (newest first), for Settings: { time, from, to, rule, reason }.</summary>
        public static List<string[]> History() { lock (sync) { List<string[]> l = new List<string[]>(history); l.Reverse(); return l; } }

        /// <summary>Chips, cached: listed again every 15 s, after sleep, or when a screen / dock / card comes or goes.</summary>
        private static List<GpuChip> ChipsCached(double now, out bool listChanged)
        {
            listChanged = false;
            if (now - chipsAt < 15 && chipsCache != null) return chipsCache;
            chipsAt = now;
            List<GpuChip> l = Chips();
            string sig = l == null ? "?" : string.Join("|", l.ConvertAll(c => c.Id + "@" + c.Luid).ToArray());
            if (chipsCache != null && sig != chipsSig) listChanged = true;
            chipsCache = l; chipsSig = sig;
            return l;
        }

        /// <summary>
        /// Decides again (GpuPolicy) and, through the Gate, switches when it may. force = the owner's choice (at once).
        /// Raises Changed when the chip changes, or when what Settings shows changes.
        /// </summary>
        public static void Watch(bool force)
        {
            // One watch at a time. The 1 s check skips a turn while another watch runs; the owner's choice waits for it.
            if (force) Monitor.Enter(watching);
            else if (!Monitor.TryEnter(watching)) return;
            try { WatchOnce(force); }
            finally { Monitor.Exit(watching); }
        }

        private static readonly object watching = new object();

        private static void WatchOnce(bool force)
        {
            Action<GpuDecision> tell = null;
            GpuDecision now = null;
            // the slow reads from Windows (the battery driver, the chip list) happen OUTSIDE the decision lock,
            // so the window asking "which chip now?" never waits for Windows
            double t = Now;
            if (PowerSwitching && (force || t - batteryAt >= 5)) { batteryAt = t; RefreshBattery(t); }
            bool listChanged;
            if (force) chipsAt = -1000;
            List<GpuChip> chips = ChipsCached(t, out listChanged);
            GpuPower p = DecisionPower();
            lock (sync)
            {
                gate.Power(p, t);
                GpuDecision wanted = DecideFor(Choice(), chips, p, gate.Flickering);
                if (current == null) { current = wanted; lastSummary = current.Rule + current.Reason + p.Words + GpuPolicy.BatteryEffects(p); now = current; tell = changed; }   // the first decision: told too
                else
                {
                    bool chipGone = current.Chip != null && (chips == null || !chips.Exists(c => c.Luid == current.Chip.Luid));
                    bool immediate = force || listChanged || chipGone || (current.Chip != null && setAside.Contains(current.Chip.Id));
                    double wait = 0; string why = "";
                    bool settling = !immediate && wanted.Arguments != current.Arguments && Settling(t);   // H2
                    if (!settling && gate.May(current, wanted, immediate, t, out wait, out why))
                    {
                        history.Add(new[] { DateTime.Now.ToString("HH:mm:ss"), Label(current), Label(wanted), wanted.Rule + "/" + why, wanted.Reason });
                        if (history.Count > 12) history.RemoveAt(0);
                        gate.Switched(t); LastWasImmediate = immediate;
                        current = wanted; waitingFor = ""; lastSummary = current.Rule + current.Reason + p.Words + GpuPolicy.BatteryEffects(p);
                        now = current; tell = changed;
                    }
                    else
                    {
                        string w = wanted.Arguments == current.Arguments ? "" : settling ? "G7" : why + " " + Math.Max(0, (int)Math.Ceiling(wait)) + " s";
                        if (settling) why = "G7";
                        // same chip: keep the newest reason (the power words change) - Settings is refreshed when it changes
                        if (wanted.Arguments == current.Arguments) current = wanted;
                        // Settings is told when the rule that holds a change starts or ends - not every second of the countdown
                        string summary = current.Rule + current.Reason + p.Words + (w == "" ? "" : why) + GpuPolicy.BatteryEffects(p);
                        if (summary != lastSummary) { now = current; tell = changed; }
                        lastSummary = summary; waitingFor = w;
                    }
                }
            }
            if (tell != null)
            {
                Program.Trace("gpu engine: " + now.Mode + (now.Chip != null ? " " + now.Chip.Name : "") + " [" + now.Rule + "] (" + now.Reason + ")");
                try { tell(now); } catch (Exception ex) { Program.Trace("gpu engine: a listener failed: " + ex.Message); }
            }
        }

        private static string Label(GpuDecision d) { return d == null ? "-" : d.Mode == "none" ? "the CPU" : d.Mode == "windows" ? "Windows decides" : d.Chip != null ? d.Chip.Name : "?"; }

        /// <summary>Tests only: forget everything the watcher learned.</summary>
        internal static void ResetForTests()
        {
            lock (sync) { asleep = false; sessionLocked = false; holdUntil = -1; current = null; chipsCache = null; chipsAt = -1000; chipsSig = ""; setAside.Clear(); crashes.Clear(); history.Clear(); waitingFor = ""; lastSummary = ""; }
            ResetBatteryForTests();
        }
    }
}
