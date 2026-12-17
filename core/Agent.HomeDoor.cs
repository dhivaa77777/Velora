// Velora 6.8.11 - Agent.HomeDoor.cs: the laptop's side of the HOME Wi-Fi engine (core/HomeEngine.cs, step F of docs/HOME-WIFI-PLAN.md).
// Makes the engine, registers it with the Conductor (the one that says which way is awake), gives it the activity log and the one kind of notice it
// may show (on THIS laptop only), and tells Beam to go gently on the home Wi-Fi. The engine only listens; nothing here connects anywhere.
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace SecureFolder
{
    internal sealed partial class Agent
    {
        private HomeEngine homeEngine;

        /// <summary>(Re)builds the home engine around the SAME pairings and registers it. Called with the phone door's own setup.</summary>
        private void BindHomeEngine()
        {
            PhoneAccess pa = phone; Conductor cd = conductor;
            if (pa == null || cd == null) return;
            if (homeEngine == null)
            {
                HomeEngine he = new HomeEngine(pa, () => server);
                he.Log = t => LogEvent(null, "Way of connecting: " + t, "The home Wi-Fi way (Settings > Network). No network name, address or phone name is written here.");
                he.Notice = (title, text) => Notify(title + ". " + text, ToolTipIcon.Warning, "#/settings/network");
                pa.HomeAddresses = () => { string a = he.Address; return a.Length > 0 ? new List<string> { a } : new List<string>(); };
                homeEngine = he;
            }
            HomeEngine eng = homeEngine;
            cd.SetHome(new HomeLink(eng, () => { VeloraServer s = server; return s != null && s.BeamBusyOn(true); }));
            BindHomeServer();
        }

        /// <summary>Gives the app server the engine, the Conductor and the Beam courtesy rule (also after the server was made again).</summary>
        private void BindHomeServer()
        {
            VeloraServer s = server;
            if (s == null) return;
            s.HomeDoorEngine = homeEngine; s.WayConductor = conductor;
            s.WaysChanged = () => { phoneDirty = true; Conductor c = conductor; if (c != null) System.Threading.ThreadPool.QueueUserWorkItem(_ => { try { c.Tick(DateTime.UtcNow); HomeEngine h = homeEngine; if (h != null) h.Refresh(); PhoneServer d = phoneServer; if (d != null) d.Refresh(); } catch (Exception ex) { Program.Trace("home door: " + ex.Message); } }); };
            // plan 12C: on the home Wi-Fi Beam starts gentle (the owner's own home speed, default Gentle 10 MB/s); the hotspot way keeps the owner's Beam setting
            s.BeamGentleFilter = (owner, device) => { VeloraServer v = server; return v != null && v.PhoneIsHome(device) ? HomeDoor.BeamLevel : owner; };
        }

        /// <summary>The home engine's part of the heartbeat: it looks at the networks (the judge) only when the switch is on.</summary>
        private void RefreshHomeEngine()
        {
            HomeEngine h = homeEngine;
            if (h == null) return;
            try { h.Refresh(); } catch (Exception ex) { Program.Trace("home door refresh: " + ex.Message); }
        }

        private void CloseHomeEngine()
        {
            HomeEngine h = homeEngine; homeEngine = null;
            if (conductor != null) conductor.SetHome(null);
            if (h != null) Cut("home door", h.Dispose);
        }
    }
}
