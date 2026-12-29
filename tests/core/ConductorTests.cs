// Velora 6.8.8 - tests/core/ConductorTests.cs: the Link contract and the Conductor (step C of docs/HOME-WIFI-PLAN.md).
// Only ONE way of connecting is awake at a time; a change waits 20 s; a running Beam batch is not cut for up to 2 minutes; the hotspot door,
// wrapped behind the contract, behaves as before while it is awake. Made-up links stand in for the home Wi-Fi way (it is built in step F);
// the real hotspot door is tested on loopback. Time is passed in, so nothing here waits. Mode files live in throwaway folders.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading;
using SecureFolder;

namespace VeloraTests
{
    public static class ConductorTests
    {
        private sealed class Fake : ILink
        {
            public string id; public bool enabled = true, present, busy, resting; public List<string> calls; public string restNote;
            public Fake(string id, bool resting, List<string> calls) { this.id = id; this.resting = resting; this.calls = calls; }
            public string Id { get { return id; } }
            public string Label { get { return id; } }
            public bool Enabled { get { return enabled; } }
            public bool NetworkPresent { get { return present; } }
            public bool Busy { get { return busy; } }
            public LinkState State { get { return !enabled ? LinkState.Off : resting ? LinkState.Resting : LinkState.Active; } }
            public void Wake() { if (!resting) return; resting = false; calls.Add(id + ".wake"); }
            public string Rest() { if (resting) return null; resting = true; calls.Add(id + ".rest"); return restNote; }
            public void EndLive() { calls.Add(id + ".endlive"); }
            public void Refresh() { }
        }

        private static readonly DateTime T0 = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
        private static DateTime At(double s) { return T0.AddSeconds(s); }
        private static void Fresh() { Conductor.UseFile(Path.Combine(Runner.NewFolder("conductor"), "conductor.txt")); }
        private static string Calls(List<string> c) { return string.Join(",", c.ToArray()); }

        // hotspot awake, home resting (the way the two start), a conductor on Automatic with a log
        private static Conductor Make(out Fake hot, out Fake home, out List<string> calls, out List<string> log)
        {
            Fresh();
            calls = new List<string>(); log = new List<string>();
            hot = new Fake("hotspot", false, calls); home = new Fake("home", true, calls);
            Conductor c = new Conductor();
            List<string> lg = log;
            c.Log = t => lg.Add(t);
            c.SetHotspot(hot); c.SetHome(home);
            return c;
        }

        public static void Test_HotspotAlone_StaysAwake_NothingChangesYet()
        {
            Fresh();
            List<string> calls = new List<string>();
            Fake hot = new Fake("hotspot", false, calls);
            Conductor c = new Conductor(); c.SetHotspot(hot);                  // the home way does not exist yet (step F)
            for (int s = 0; s < 600; s += 5)
            {
                hot.present = (s / 60) % 2 == 0;                               // its network comes and goes
                c.Tick(At(s));
            }
            Runner.Equal("", Calls(calls), "the hotspot way is never rested or woken: it simply stays as it is");
            Runner.True(hot.State == LinkState.Active && !c.NeedsTick, "Active, and nothing is waiting");
            hot.enabled = false; c.Tick(At(700));
            hot.enabled = true; hot.resting = true; c.Tick(At(701));              // woken at once when nothing else is awake
            Runner.True(hot.State == LinkState.Active && Calls(calls) == "hotspot.wake", "waking into an empty place needs no delay");
        }

        public static void Test_HomeAppears_HomeLeads_AfterTwentySeconds_OldWayRestsFirst()
        {
            Fake hot, home; List<string> calls, log;
            Conductor c = Make(out hot, out home, out calls, out log);
            hot.present = true; home.present = true;
            c.Tick(At(0));
            Runner.True(c.NeedsTick && hot.State == LinkState.Active && home.State == LinkState.Resting, "nothing moves at once");
            c.Tick(At(19));
            Runner.Equal("", Calls(calls), "still nothing after 19 s");
            c.Tick(At(20));
            Runner.Equal("hotspot.rest,hotspot.endlive,home.wake", Calls(calls), "the old way closes first (its idle connections end), then the new one opens");
            Runner.True(home.State == LinkState.Active && hot.State == LinkState.Resting, "home leads, hotspot rests");
            Runner.Equal("Home Wi-Fi took over", log[0], "one plain line, no names");
            c.Tick(At(21)); c.Tick(At(60));
            Runner.Equal(3, calls.Count, "stable: nothing more happens");
            // the home network goes away: the trusted hotspot is still there -> it takes over again, at once (7.6.1: the phone was
            // left at "Try again" for these 20 s; there is nothing to flap between when the old way's network is gone)
            home.present = false;
            c.Tick(At(100)); c.Tick(At(102));
            Runner.True(home.State == LinkState.Active, "a two-second drop moves nothing");
            c.Tick(At(103));
            Runner.True(hot.State == LinkState.Active && home.State == LinkState.Resting && log[1] == "Phone hotspot took over", "hotspot way back after 3 s");
        }

        public static void Test_HomeLost_ForAMomentOnly_CausesNoSwitch()
        {
            Fake hot, home; List<string> calls, log;
            Conductor c = Make(out hot, out home, out calls, out log);
            hot.present = true; home.present = true; c.Tick(At(0)); c.Tick(At(20));
            int before = calls.Count;
            for (int s = 30; s <= 60; s++) { home.present = s % 3 == 0 ? false : true; c.Tick(At(s)); }        // one-second drops
            Runner.Equal(before, calls.Count, "short drops of the home Wi-Fi never move the doors");
        }

        public static void Test_TheAgentLooksAgainSoonAfterANetworkChange()
        {
            Func<double, double, bool, bool> due = (look, change, listening) => Conductor.LookDue(false, false, true, listening, TimeSpan.FromSeconds(look), TimeSpan.FromSeconds(change));
            Runner.True(Conductor.LookDue(true, false, true, true, TimeSpan.Zero, TimeSpan.FromHours(1)), "a change is looked at at once");
            Runner.True(due(4, 8, true), "8 s after a change, with another door open: looks again (Windows may only now have named the network)");
            Runner.True(!due(2, 8, true), "not more than every few seconds");
            Runner.True(!due(4, 60, true) && due(31, 60, true), "later, with a door open: every 30 s");
            Runner.True(!due(4, 60, false) && due(11, 60, false), "later, with no door: every 10 s");
            Runner.True(!Conductor.LookDue(false, false, false, false, TimeSpan.FromHours(1), TimeSpan.Zero), "Phones off: no looking");
        }

        public static void Test_NeitherNetwork_NobodyIsChanged()
        {
            Fake hot, home; List<string> calls, log;
            Conductor c = Make(out hot, out home, out calls, out log);
            hot.present = true; home.present = true; c.Tick(At(0)); c.Tick(At(20));
            Runner.True(home.State == LinkState.Active, "home leads");
            hot.present = false; home.present = false;
            for (int s = 30; s < 300; s += 10) c.Tick(At(s));
            Runner.True(home.State == LinkState.Active && hot.State == LinkState.Resting && !c.NeedsTick, "no network anywhere: the way that was awake stays awake (no door could open anyway; it opens at once when its network is back)");
            home.present = true; c.Tick(At(400));
            Runner.Equal(3, calls.Count, "and nothing was switched while waiting");
        }

        public static void Test_AFlappingWifi_CausesNoSwitch()
        {
            Fake hot, home; List<string> calls, log;
            Conductor c = Make(out hot, out home, out calls, out log);
            hot.present = true;
            for (int s = 0; s <= 10; s++) { home.present = (s / 2) % 2 == 0; c.Tick(At(s)); }          // on-off-on-off-on-off in 10 s
            home.present = false; c.Tick(At(11)); c.Tick(At(60));
            Runner.Equal("", Calls(calls), "five flaps in ten seconds: the doors never moved");
            // a Wi-Fi that comes and STAYS is used once it has stayed 20 s (the wait starts again after the last flap)
            home.present = true; c.Tick(At(100)); c.Tick(At(119));
            Runner.True(home.State == LinkState.Resting, "19 s: not yet");
            c.Tick(At(120));
            Runner.True(home.State == LinkState.Active && hot.State == LinkState.Resting, "20 s: now");
        }

        public static void Test_ARunningBatch_IsNotCutAtOnce_ButOnlyForTwoMinutes()
        {
            // the batch ends by itself after 30 s
            Fake hot, home; List<string> calls, log;
            Conductor c = Make(out hot, out home, out calls, out log);
            hot.present = true; home.present = true; hot.busy = true;
            c.Tick(At(0)); c.Tick(At(20));
            Runner.Equal("hotspot.rest,home.wake", Calls(calls), "the door closes, but the running batch's connection is kept (no endlive)");
            Runner.True(c.NeedsTick, "the conductor keeps looking");
            c.Tick(At(40)); c.Tick(At(49));
            Runner.Equal(2, calls.Count, "still kept while the batch runs");
            hot.busy = false; c.Tick(At(50));
            Runner.Equal("hotspot.rest,home.wake,hotspot.endlive", Calls(calls), "the batch ended: the lane is free and the old connection ends");
            Runner.True(!c.NeedsTick, "nothing left to watch");

            // the batch does not end: the connection is closed after 2 minutes at most
            Conductor c2 = Make(out hot, out home, out calls, out log);
            hot.present = true; home.present = true; hot.busy = true;
            c2.Tick(At(0)); c2.Tick(At(20));                                   // switched at 20 s
            c2.Tick(At(20 + 119));
            Runner.Equal(2, calls.Count, "119 s after the switch: still kept");
            c2.Tick(At(20 + 120));
            Runner.Equal("hotspot.rest,home.wake,hotspot.endlive", Calls(calls), "120 s: closed anyway");
        }

        public static void Test_AWayThatWakesAgainIsNotCutByTheOldGrace()
        {
            Fake hot, home; List<string> calls, log;
            Conductor c = Make(out hot, out home, out calls, out log);
            hot.present = true; home.present = true; hot.busy = true;
            c.Tick(At(0)); c.Tick(At(20));                                     // hotspot rests, keeps its batch
            c.Mode = LinkMode.HotspotOnly; c.Tick(At(30));                     // the owner changes his mind
            Runner.True(hot.State == LinkState.Active && home.State == LinkState.Resting, "hotspot only");
            hot.busy = false; c.Tick(At(35));
            Runner.True(!calls.Contains("hotspot.endlive"), "a way that is awake again is not told to end its connections");
        }

        public static void Test_Modes_HomeOnly_HotspotOnly_Both_AreAtOnce_AndKept()
        {
            Fake hot, home; List<string> calls, log;
            Conductor c = Make(out hot, out home, out calls, out log);
            hot.present = true; home.present = false;
            c.Mode = LinkMode.HomeOnly; Runner.True(c.NeedsTick, "a choice is applied at the next look");
            c.Tick(At(0));
            Runner.True(home.State == LinkState.Active && hot.State == LinkState.Resting, "Home only: home awake even before its network is there; the hotspot rests - at once, no 20 s");
            c.Mode = LinkMode.HotspotOnly; c.Tick(At(1));
            Runner.True(hot.State == LinkState.Active && home.State == LinkState.Resting, "Hotspot only");
            home.present = true; c.Tick(At(2)); c.Tick(At(100));
            Runner.True(hot.State == LinkState.Active, "Hotspot only ignores the home network");
            c.Mode = LinkMode.Both; c.Tick(At(101));
            Runner.True(hot.State == LinkState.Active && home.State == LinkState.Active, "Both at once: both awake");
            c.Mode = LinkMode.Automatic; c.Tick(At(102));
            Runner.True(home.State == LinkState.Active && hot.State == LinkState.Resting && !c.NeedsTick, "back to Automatic with the home network there: home leads at once (the owner chose it, no 20 s wait)");
            // the choice is kept on this PC
            Runner.True(new Conductor().Mode == LinkMode.Automatic, "kept");
            c.Mode = LinkMode.Both;
            Runner.True(new Conductor().Mode == LinkMode.Both, "a new Conductor (a restart) reads the same choice");
            Conductor.UseFile(null);
        }

        public static void Test_ModeFile_DamagedOrUnknown_MeansAutomatic()
        {
            Fresh();
            string f = Path.Combine(Runner.NewFolder("conductor-bad"), "conductor.txt");
            Conductor.UseFile(f);
            Runner.True(Conductor.LoadMode() == LinkMode.Automatic, "no file");
            File.WriteAllText(f, "mode=Banana\r\n"); Runner.True(Conductor.LoadMode() == LinkMode.Automatic, "unknown word");
            File.WriteAllText(f, "mode=7\r\n"); Runner.True(Conductor.LoadMode() == LinkMode.Automatic, "a number that is no mode");
            File.WriteAllBytes(f, new byte[] { 0, 1, 2, 255, 254 }); Runner.True(Conductor.LoadMode() == LinkMode.Automatic, "garbage");
            File.WriteAllText(f, "mode=HomeOnly\r\n"); Runner.True(Conductor.LoadMode() == LinkMode.HomeOnly, "a good file");
            Conductor.UseFile(null);
        }

        public static void Test_OffWay_IsNeverChosen_AndAPairingWindowOnARestingWayIsReported()
        {
            Fake hot, home; List<string> calls, log;
            Conductor c = Make(out hot, out home, out calls, out log);
            hot.present = true; home.present = true; home.enabled = false;           // the owner switched the home way off
            c.Tick(At(0)); c.Tick(At(60));
            Runner.True(hot.State == LinkState.Active && home.State == LinkState.Off && Calls(calls) == "", "an Off way is never woken, and the hotspot stays");
            home.enabled = true; hot.restNote = "A pairing window on the phone-hotspot way was closed.";
            c.Tick(At(100)); c.Tick(At(120));
            Runner.True(log.Contains("A pairing window on the phone-hotspot way was closed.") && log.Contains("Home Wi-Fi took over"), "closing an open pairing window is written as a plain line");
            hot.enabled = false; home.enabled = false; c.Tick(At(200));
            Runner.True(hot.State == LinkState.Off && home.State == LinkState.Off, "both Off: the conductor does nothing");
            List<LinkInfo> st = c.Status();
            Runner.True(st.Count == 2 && st[0].Id == "home" && st[1].Id == "hotspot", "status lists the home way, then the hotspot way");
        }

        public static void Test_RealHotspotDoor_RestingClosesTheDoor_WakingBringsItBack_SamePairings()
        {
            Fresh();
            string rf = Path.Combine(Runner.NewFolder("conductor-rej"), "rejector.txt"); Rejector.UseFile(rf);
            PhoneAccess access = new PhoneAccess(Runner.NewFolder("conductor-door")); access.Enabled = true;
            PhoneServer door = new PhoneServer(access, () => null);
            HotspotLink link = new HotspotLink(door, access, () => false);
            TcpClient open = null;
            try
            {
                bool refuse = false;
                door.WantOverride = () => { Rejector.BeginRound(); if (refuse) { Rejector.Saw("test-if", new[] { "127.0.0.1" }); return new List<string>(); } return new List<string> { "127.0.0.1" }; };
                byte[] caBefore = access.CaCertificate;
                door.Refresh();
                Runner.True(link.State == LinkState.Active && link.NetworkPresent && access.Addresses().Contains("127.0.0.1"), "awake: the door is open exactly as before");
                string match; access.StartPairing("127.0.0.1", out match);
                open = new TcpClient(); open.Connect(IPAddress.Loopback, PhoneAccess.Port); Thread.Sleep(300);

                string note = link.Rest();
                Runner.True(link.State == LinkState.Resting && access.Addresses().Count == 0, "resting: no listener is left");
                Runner.True(link.NetworkPresent, "it still SEES its network (a light local look) while it rests");
                Runner.True(note != null && !access.ClosePairing(), "the open pairing window was closed and reported");
                Runner.True(access.Why().Contains("resting"), "the page's reason is plain: " + access.Why());
                bool refused = false;
                try { using (TcpClient t = new TcpClient()) t.Connect(IPAddress.Loopback, PhoneAccess.Port); } catch (SocketException) { refused = true; }
                Runner.True(refused, "a new connection is refused (nothing answers)");
                Runner.True(!Closed(open), "the connection that was already open stays until EndLive");
                Runner.True(link.Rest() == null, "resting twice does nothing");
                door.Refresh(); door.Refresh();
                Runner.True(access.Addresses().Count == 0, "the door's normal refresh does not reopen a resting door");
                link.EndLive();
                Runner.True(Closed(open), "EndLive ends it");

                // the owner's rejector still wins over everything: a refused network is not 'present'
                refuse = true; link.Refresh();
                Runner.True(!link.NetworkPresent, "a blocked network is not present, resting or not");
                refuse = false;

                link.Wake();
                Runner.True(link.State == LinkState.Active && access.Addresses().Contains("127.0.0.1") && link.NetworkPresent, "woken: the door is back");
                using (TcpClient t = new TcpClient()) t.Connect(IPAddress.Loopback, PhoneAccess.Port);
                Runner.True(Convert.ToBase64String(SHA256.Create().ComputeHash(caBefore)) == Convert.ToBase64String(SHA256.Create().ComputeHash(access.CaCertificate)), "the same certificate authority: phones that were paired still trust it");
                link.Wake();
                access.Enabled = false; door.Refresh();
                Runner.True(link.State == LinkState.Off, "switched off by the owner = Off");
            }
            finally { if (open != null) open.Close(); door.Dispose(); Rejector.BeginRound(); Rejector.UseFile(null); Conductor.UseFile(null); }
        }

        public static void Test_ConductorWithTheRealDoor_HomeTakesOver_DoorCloses_ThenOpensAgain()
        {
            Fresh();
            Rejector.UseFile(Path.Combine(Runner.NewFolder("conductor-rej2"), "rejector.txt"));
            PhoneAccess access = new PhoneAccess(Runner.NewFolder("conductor-door2")); access.Enabled = true;
            PhoneServer door = new PhoneServer(access, () => null);
            List<string> calls = new List<string>();
            Fake home = new Fake("home", true, calls);
            try
            {
                door.WantOverride = () => { Rejector.BeginRound(); return new List<string> { "127.0.0.1" }; };
                door.Refresh();
                Conductor c = new Conductor();
                c.SetHotspot(new HotspotLink(door, access, () => false)); c.SetHome(home);
                home.present = false; c.Tick(At(0));
                Runner.True(access.Addresses().Count == 1, "no home way: the hotspot door is open as always");
                home.present = true; c.Tick(At(10));
                Runner.True(access.Addresses().Count == 1, "10 s: the door is still open");
                c.Tick(At(30));
                Runner.True(access.Addresses().Count == 0 && home.State == LinkState.Active, "after the wait the hotspot door is closed and home leads");
                home.present = false; c.Tick(At(100)); c.Tick(At(121));
                Runner.True(access.Addresses().Count == 1 && home.State == LinkState.Resting, "home gone: the hotspot door is open again");
            }
            finally { door.Dispose(); Rejector.BeginRound(); Rejector.UseFile(null); Conductor.UseFile(null); }
        }

        private static bool Closed(TcpClient c)
        {
            try { return c.Client.Poll(700000, SelectMode.SelectRead) && c.Client.Available == 0; } catch (Exception) { return true; }
        }
    }
}
