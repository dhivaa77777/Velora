// Velora - Agent.Rest.cs (5.1): the agent's side of BATTERY REST (the rules and timing: BatteryRest.cs). Owner, 8 Dec 2026:
// a laptop below 30 % that is not charging -> everything of Velora closes except the folders' security; charging -> back.
//   RESTS    every open folder is locked (B5), the gallery closes, Velora's window closes, the local app server stops
//            (so a browser window or the installed app cannot reach anything), the phone door closes (paired phones are
//            kept - only the door closes, B6). Music lives in the server: it stops with it.
//   STAYS    the SYSTEM helper (locks, vaults, watchdog), the guards, auto-lock, the panic key, the tray icon, the
//            activity log - the folders' security never rests.
//   COMES BACK  when charging (10 s steady) or at 33 %: the server and the phone door start again by themselves.
// Recovery (B9): each step is checked right after it ran and re-run until it holds (2, 5, 15, 30, then every 60 s, never
// giving up); a part that hangs is left behind after 20 s (the check notices and the next try repeats it); the state is
// written to %LOCALAPPDATA%\Velora\rest.txt at every step, so after a crash or a restart (the helper's watchdog starts the
// agent again) Velora rests again at once if the battery still asks for it. A desktop PC has no battery and never rests.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace SecureFolder
{
    internal sealed partial class Agent
    {
        private readonly RestGate restGate = new RestGate();
        private readonly Stopwatch restClock = Stopwatch.StartNew();
        private RestStep restStep;                     // the step being made to hold (rest or wake), with its retries
        private bool restStarted, restHooked, restWarnedStuck;
        private double RestNow { get { return restClock.Elapsed.TotalSeconds; } }

        /// <summary>True while Velora rests (B1): the heartbeat then keeps only the folders' security running.</summary>
        internal bool Resting { get { return restGate.State == RestGate.Resting; } }

        private static string RestFile { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Velora", "rest.txt"); } }

        /// <summary>Called by the heartbeat (every 2 s) and at every Windows power event. Returns true while resting.</summary>
        private bool RestTick()
        {
            if (exiting) return Resting;
            if (!restHooked)
            {
                restHooked = true;
                try { Microsoft.Win32.SystemEvents.PowerModeChanged += (s, e) => Post(() => RestTick()); }   // plugged / unplugged / sleep: at once
                catch (Exception ex) { Program.Trace("rest: Windows power signals not available (" + ex.Message + ") - the 2 s check covers it"); }
            }
            double now = RestNow;
            RestPower p = RestPolicy.Read();
            string act = null;
            if (!restStarted)
            {
                restStarted = true;
                string was = ReadRestFile();
                act = restGate.Resume(was, p, now);                                    // B9: after a crash / restart
                if (act == null && (was == RestGate.Resting || was == "entering")) { Program.Trace("rest: was resting when Velora stopped; " + p.Words + " - awake"); WriteRestFile(RestGate.Awake, p.Words); }
                if (act != null) Program.Trace("rest: was resting when Velora stopped and " + p.Words + " - resting again at once");
            }
            if (act == null) act = restGate.Step(p, now);
            switch (act)
            {
                case "warn":
                    WriteRestFile(RestGate.Warning, p.Words);
                    Notify("Battery " + p.Percent + " % and not charging: Velora rests in " + (int)RestPolicy.WarnFor + " seconds. Open folders will be locked first. Plug in the charger to keep Velora open.", ToolTipIcon.Warning);
                    Changed();
                    break;
                case "cancel":
                    WriteRestFile(RestGate.Awake, p.Words);
                    Notify(restGate.Last != null && restGate.Last.Charging ? "Charging: Velora stays open." : "Velora stays open.", ToolTipIcon.Info);
                    Changed();
                    break;
                case "rest": BeginStep("rest", p); break;
                case "wake": BeginStep("wake", p); break;
            }
            // B9: a step that did not hold is run again when its time comes
            if (restStep != null && restStep.Due(now)) RunStep();
            // while resting, anything that came back by mistake is closed again (cheap check every 2 s)
            if (Resting && restStep != null && restStep.Done)
            {
                string problem;
                if (!RestHolds(out problem)) { Program.Trace("rest: did not hold any more (" + problem + ") - closing again"); restStep = new RestStep("rest"); RunStep(); }
            }
            return Resting;
        }

        private void BeginStep(string name, RestPower p)
        {
            restWarnedStuck = false;
            WriteRestFile(name == "rest" ? "entering" : "waking", p.Words);
            LogEvent(null, name == "rest" ? "Battery rest" : "Back from battery rest",
                name == "rest" ? "The battery was below " + RestPolicy.Below + " % and not charging (" + p.Words + "). Velora locked every folder and closed its window, its app server, the gallery and the phone door. The folders' security kept running. Paired phones were kept."
                               : "The laptop was charging again (" + p.Words + "). Velora's app server and phone door started again.");
            restStep = new RestStep(name);
            RunStep();
        }

        /// <summary>Runs the current step and checks it held (B9). Never throws.</summary>
        private void RunStep()
        {
            RestStep st = restStep;
            if (st == null) return;
            string problem = "";
            bool held = false;
            try
            {
                if (st.Name == "rest") { DoRest(); held = RestHolds(out problem); }
                else { DoWake(); held = WakeHolds(out problem); }
            }
            catch (Exception ex) { problem = ex.Message; Program.Trace("rest: " + st.Name + " failed: " + ex); }
            st.Ran(held, problem, RestNow);
            if (held)
            {
                WriteRestFile(st.Name == "rest" ? RestGate.Resting : RestGate.Awake, restGate.Last != null ? restGate.Last.Words : "");
                Program.Trace("rest: " + st.Name + " holds" + (st.Tries > 0 ? " after " + (st.Tries + 1) + " tries" : ""));
                if (st.Name == "rest") Notify("Velora is resting to save the battery. Your folders stay locked and protected. Plug in the charger and Velora comes back by itself.", ToolTipIcon.Info);
                else { Notify("Charging: Velora is back.", ToolTipIcon.Info); Changed(); }
            }
            else
            {
                Program.Trace("rest: " + st.Name + " not complete yet (" + problem + ") - try " + st.Tries + ", again in " + RestPolicy.RetryAfter(st.Tries - 1) + " s");
                if (st.Tries >= 3 && !restWarnedStuck)
                {
                    restWarnedStuck = true;
                    Notify(st.Name == "rest" ? "Velora is resting, but " + problem + ". It keeps trying; the folders' guards stay on." : "Velora could not start again yet (" + problem + "). It keeps trying by itself.", ToolTipIcon.Warning);
                }
            }
            UpdateTray();
        }

        /// <summary>Closes everything except the folders' security (B1, B5, B6). Every part on its own: one failing never stops the rest.</summary>
        private void DoRest()
        {
            // B5: security first - every open folder is locked (the agent re-tries a lock the helper did not finish by itself)
            bool anyOpen = false;
            foreach (Guarded g in guarded) if (!g.Missing && (g.Authorized || g.Info.Unlocked)) anyOpen = true;
            if (anyOpen) try { LockAll(true); RefreshSoon(); } catch (Exception ex) { Program.Trace("rest: lock all: " + ex.Message); }
            try { CloseMuse("Velora rested: the battery was low and not charging."); } catch (Exception ex) { Program.Trace("rest: gallery: " + ex.Message); }
            try { AppWindow.CloseForRest(); } catch (Exception ex) { Program.Trace("rest: window: " + ex.Message); }
            VeloraServer s = server; server = null;
            if (s != null) Cut("app server", () => { s.EndSessions(null); s.Dispose(); });
            PhoneServer ps = phoneServer; phoneServer = null;                         // B6: the door only; `phone` (the pairings) stays
            if (ps != null) Cut("phone door", ps.Dispose);
            CloseHomeEngine();                                                        // 6.8.11: the home door too (its firewall rule goes with it)
        }

        /// <summary>Is everything that should be closed closed? (problem = the first thing that is not)</summary>
        private bool RestHolds(out string problem)
        {
            problem = "";
            foreach (Guarded g in guarded)
                if (!g.Missing && (g.Authorized || g.Info.Unlocked)) { problem = "the folder \"" + g.Info.Name + "\" is not locked yet"; return false; }
            if (server != null) { problem = "the app server is still running"; return false; }
            if (phoneServer != null) { problem = "the phone door is still open"; return false; }
            if (homeEngine != null) { problem = "the home Wi-Fi door is still open"; return false; }
            if (muse != null) { problem = "the gallery is still open"; return false; }
            if (AppWindow.IsOpen) { problem = "Velora's window is still open"; return false; }
            if (stuck.Count > 0) { problem = "the " + string.Join(", ", new List<string>(stuck).ToArray()) + " did not stop in " + (int)RestPolicy.StepTimeout + " s"; return false; }
            return true;
        }

        private void DoWake()
        {
            EnsureServer();
            EnsurePhone();
        }

        private bool WakeHolds(out string problem)
        {
            problem = "";
            if (server == null) { problem = "the app server did not start"; return false; }
            if (phone != null && phoneServer == null) { problem = "the phone door did not start"; return false; }
            return true;
        }

        // ---- a part that hangs is left behind after 20 s (B9) ----
        private readonly HashSet<string> stuck = new HashSet<string>();
        private void Cut(string what, Action a)
        {
            ManualResetEvent done = new ManualResetEvent(false);
            ThreadPool.QueueUserWorkItem(_ => { try { a(); } catch (Exception ex) { Program.Trace("rest: " + what + ": " + ex.Message); } finally { done.Set(); } });
            ThreadPool.RegisterWaitForSingleObject(done, (st, timedOut) =>
            {
                if (timedOut)
                {
                    Program.Trace("rest: the " + what + " did not stop in " + (int)RestPolicy.StepTimeout + " s - left behind");
                    Post(() => stuck.Add(what));
                    ThreadPool.RegisterWaitForSingleObject(done, (s2, t2) => Post(() => stuck.Remove(what)), null, -1, true);   // it finished late: cleared
                }
                else Post(() => stuck.Remove(what));
            }, null, TimeSpan.FromSeconds(RestPolicy.StepTimeout), true);
        }

        /// <summary>Refuses what would start Velora's app while resting (tray "Open Velora", gallery). True = refused.</summary>
        private bool RefusedWhileResting()
        {
            if (!Resting) return false;
            RestPower p = restGate.Last;
            Notify("Velora is resting to save the battery (" + (p != null ? p.Words : "battery low") + "). Plug in the charger and it comes back by itself. Your folders stay locked and protected.", ToolTipIcon.Info);
            return true;
        }

        /// <summary>For Settings (read only - B8: it cannot be switched off).</summary>
        private string RestJson()
        {
            RestPower p = restGate.Last ?? RestPolicy.Read();
            return "{\"battery\":" + (p.Ok && p.HasBattery ? "true" : "false") + ",\"state\":" + Http.Json(restGate.State)
                + ",\"left\":" + ((int)Math.Ceiling(restGate.WarnLeft(RestNow))).ToString() + ",\"below\":" + RestPolicy.Below + "}";
        }

        // ---- the state on disk (B9): written whole, then swapped in, so a power cut never leaves half a file ----
        private static string ReadRestFile()
        {
            try
            {
                foreach (string line in File.ReadAllLines(RestFile))
                    if (line.StartsWith("state=", StringComparison.Ordinal)) return line.Substring(6).Trim();
            }
            catch (System.Exception dx) { Diag.Note("Agent.Rest", dx); }
            return "";
        }

        private static void WriteRestFile(string state, string words)
        {
            try
            {
                string f = RestFile, tmp = f + ".new";
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllText(tmp, "# Velora battery rest (BatteryRest.cs) - written by Velora; nothing private in it\r\nstate=" + state + "\r\nat=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\npower=" + (words ?? "") + "\r\n");
                if (File.Exists(f)) File.Replace(tmp, f, null); else File.Move(tmp, f);
            }
            catch (Exception ex) { Program.Trace("rest: state file: " + ex.Message); }
        }
    }
}
