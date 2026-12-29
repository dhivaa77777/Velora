// Velora 6.8.8 - core/Conductor.cs: the CONDUCTOR (step C of docs/HOME-WIFI-PLAN.md, section 1b): the one small part that says which link
// is awake. Only ONE way of connecting is awake at a time (the other rests: door closed, nothing listening, still linked to the shared core).
// With only the hotspot link registered (everything until step F) the hotspot simply stays Active, so nothing changes for the owner.
// It has no thread and no clock of its own: the agent's heartbeat calls Tick(now), so the tests can drive time. Local only: it sends nothing.
using System;
using System.Collections.Generic;
using System.IO;

namespace SecureFolder
{
    /// <summary>The owner's rule for "which way to connect" (Settings > Network, step G).</summary>
    internal enum LinkMode { Automatic, HomeOnly, HotspotOnly, Both }

    internal sealed class LinkInfo
    {
        public string Id, Label; public LinkState State; public bool NetworkPresent, Busy;
    }

    internal sealed class Conductor
    {
        /// <summary>A change from one way to the other must hold this long first (a Wi-Fi that flaps must not make the doors jump around).</summary>
        public static readonly TimeSpan SwitchDelay = TimeSpan.FromSeconds(20);
        /// <summary>The way that leads has lost its own network and the other way's network is there (home Wi-Fi left for the phone's
        /// hotspot): there is nothing to flap between, so only this short look - with the full wait the phone was left at "Try again".</summary>
        public static readonly TimeSpan GoneDelay = TimeSpan.FromSeconds(3);
        /// <summary>After a change of network Windows needs a while to name it: the agent looks again every few seconds for this long.</summary>
        public static readonly TimeSpan Settling = TimeSpan.FromSeconds(30);

        /// <summary>Is it time for the agent to look at the networks again? (The phone door opens only on what the last look found.)</summary>
        public static bool LookDue(bool changed, bool switched, bool on, bool listening, TimeSpan sinceLook, TimeSpan sinceChange)
        {
            if (changed || switched) return true;
            if (!on) return false;
            if (sinceChange < Settling && sinceLook > TimeSpan.FromSeconds(3)) return true;      // also while another door (the PC's own hotspot) is open
            return sinceLook > TimeSpan.FromSeconds(listening ? 30 : 10);
        }

        /// <summary>A running Beam batch keeps its connection on the way that is resting for at most this long.</summary>
        public static readonly TimeSpan BatchGrace = TimeSpan.FromMinutes(2);

        private readonly object sync = new object();
        private ILink hotspot, home;
        private LinkMode mode = LinkMode.Automatic;
        private bool modeChanged;
        private string pendingKey;
        private DateTime pendingSince;
        private readonly Dictionary<ILink, DateTime> graceUntil = new Dictionary<ILink, DateTime>();

        /// <summary>One plain line, no names, for the activity log ("Home Wi-Fi took over").</summary>
        public Action<string> Log;

        // ---- the owner's mode, kept on this PC (so a restart keeps it) ----
        private static string modeFile;
        public static void UseFile(string path) { modeFile = path; }
        private static string ModeFile { get { return modeFile ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Velora", "conductor.txt"); } }

        public static LinkMode LoadMode()
        {
            try
            {
                if (!File.Exists(ModeFile)) return LinkMode.Automatic;
                foreach (string l in File.ReadAllLines(ModeFile))
                    if (l.StartsWith("mode=", StringComparison.Ordinal))
                    {
                        LinkMode m;
                        if (Enum.TryParse<LinkMode>(l.Substring(5).Trim(), true, out m) && Enum.IsDefined(typeof(LinkMode), m)) return m;
                    }
            }
            catch (Exception ex) { Diag.Note("Conductor", ex); }
            return LinkMode.Automatic;                                                  // a missing or damaged file means the default
        }

        public static void SaveMode(LinkMode m)
        {
            try
            {
                string f = ModeFile;
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                string tmp = f + ".tmp";
                File.WriteAllText(tmp, "mode=" + m + "\r\n");
                if (File.Exists(f)) File.Replace(tmp, f, null); else File.Move(tmp, f);
            }
            catch (Exception ex) { Diag.Note("Conductor", ex); }
        }

        public Conductor() { mode = LoadMode(); }

        public LinkMode Mode
        {
            get { lock (sync) return mode; }
            set { lock (sync) { if (mode == value) return; mode = value; modeChanged = true; pendingKey = null; } SaveMode(value); }
        }

        /// <summary>The owner changed something that decides which way leads (the home switch): the next Tick acts at once, without the 20 s wait (the owner chose it, nothing flaps).</summary>
        public void OwnerChoice() { lock (sync) { modeChanged = true; pendingKey = null; } }

        /// <summary>Registers the phone-hotspot link (a new one replaces the old: the door is built again after a battery rest).</summary>
        public void SetHotspot(ILink link) { lock (sync) { if (hotspot != null) graceUntil.Remove(hotspot); hotspot = link; pendingKey = null; } }
        /// <summary>Registers the home Wi-Fi link (step F; null until then).</summary>
        public void SetHome(ILink link) { lock (sync) { if (home != null) graceUntil.Remove(home); home = link; pendingKey = null; } }

        /// <summary>True while a switch is waiting out its delay or a resting way still holds a running batch: the agent then ticks every heartbeat.</summary>
        public bool NeedsTick { get { lock (sync) return pendingKey != null || graceUntil.Count > 0 || modeChanged; } }

        public List<LinkInfo> Status()
        {
            lock (sync)
            {
                List<LinkInfo> r = new List<LinkInfo>();
                foreach (ILink l in new[] { home, hotspot })
                    if (l != null) r.Add(new LinkInfo { Id = l.Id, Label = l.Label, State = l.State, NetworkPresent = l.NetworkPresent, Busy = l.Busy });
                return r;
            }
        }

        private static bool Awake(ILink l) { return l != null && l.State == LinkState.Active; }

        /// <summary>Which links should be awake now (the rule of plan section 1b, points 1-4).</summary>
        private void Desired(out bool wantHome, out bool wantHotspot)
        {
            bool homeOn = home != null && home.Enabled, hotOn = hotspot != null && hotspot.Enabled;
            wantHome = false; wantHotspot = false;
            switch (mode)
            {
                case LinkMode.Both: wantHome = homeOn; wantHotspot = hotOn; return;
                case LinkMode.HomeOnly: wantHome = homeOn; return;
                case LinkMode.HotspotOnly: wantHotspot = hotOn; return;
            }
            // Automatic, one at a time, home first
            if (homeOn && home.NetworkPresent) { wantHome = true; return; }                        // 1: on a marked home network: home leads
            if (hotOn && hotspot.NetworkPresent) { wantHotspot = true; return; }                   // 2: else a trusted hotspot
            // 3: neither network is there: whoever is awake stays as it is (no door could open anyway; it opens at once when its network is back)
            if (Awake(home) && homeOn) { wantHome = true; return; }
            wantHotspot = hotOn;
        }

        /// <summary>Called by the agent's heartbeat (and by the tests with their own clock).</summary>
        public void Tick(DateTime now)
        {
            lock (sync)
            {
                bool wantHome, wantHotspot;
                Desired(out wantHome, out wantHotspot);
                List<ILink> toRest = new List<ILink>(), toWake = new List<ILink>();
                foreach (KeyValuePair<ILink, bool> kv in new[] { new KeyValuePair<ILink, bool>(home, wantHome), new KeyValuePair<ILink, bool>(hotspot, wantHotspot) })
                {
                    ILink l = kv.Key;
                    if (l == null || !l.Enabled) continue;
                    if (kv.Value && !Awake(l)) toWake.Add(l);
                    else if (!kv.Value && Awake(l)) toRest.Add(l);
                }

                if (toRest.Count == 0) { pendingKey = null; modeChanged = false; foreach (ILink l in toWake) Wake(l, false); }   // waking into an empty place needs no delay
                else if (modeChanged) { modeChanged = false; pendingKey = null; Apply(toRest, toWake, now); }                      // the owner chose: at once
                else
                {
                    bool gone = toWake.Count > 0 && toRest.TrueForAll(l => !l.NetworkPresent) && toWake.TrueForAll(l => l.NetworkPresent);
                    string key = Key(toRest) + ">" + Key(toWake);
                    if (key != pendingKey) { pendingKey = key; pendingSince = now; }                                                 // (re)start the wait
                    else if (now - pendingSince >= (gone ? GoneDelay : SwitchDelay)) { pendingKey = null; Apply(toRest, toWake, now); }
                }

                // a way that rests may keep ONE running batch for a short time, then its connections end
                foreach (ILink l in new List<ILink>(graceUntil.Keys))
                    if (!l.Busy || now >= graceUntil[l]) { graceUntil.Remove(l); try { l.EndLive(); } catch (Exception ex) { Diag.Note("Conductor", ex); } }
            }
        }

        private static string Key(List<ILink> ls) { List<string> ids = new List<string>(); foreach (ILink l in ls) ids.Add(l.Id); ids.Sort(); return string.Join(",", ids.ToArray()); }

        private void Wake(ILink l, bool announce)
        {
            graceUntil.Remove(l);
            try { l.Wake(); } catch (Exception ex) { Diag.Note("Conductor", ex); }
            if (announce) Say(l.Id == "home" ? "Home Wi-Fi took over" : "Phone hotspot took over");
        }

        private void Apply(List<ILink> toRest, List<ILink> toWake, DateTime now)
        {
            foreach (ILink l in toRest)                                                    // the old way first: its door closes, then the new one opens
            {
                string note = null;
                try { note = l.Rest(); } catch (Exception ex) { Diag.Note("Conductor", ex); }
                bool busy = l.Busy;
                if (busy) graceUntil[l] = now + BatchGrace;
                else { try { l.EndLive(); } catch (Exception ex) { Diag.Note("Conductor", ex); } }
                if (note != null) Say(note);
            }
            foreach (ILink l in toWake) Wake(l, true);
            if (toWake.Count == 0 && toRest.Count > 0) Say("Everything is resting: no way of connecting is in charge");
        }

        private void Say(string line) { Action<string> log = Log; if (log != null) { try { log(line); } catch (Exception ex) { Diag.Note("Conductor", ex); } } }
    }
}
