// SecureFolder - Agent.Phone.cs
// Part of class Agent: Muse on your phone (Phone.cs, PhoneServer.cs, MuseDoor.Phone.cs).
// The agent owns the phone settings, keeps the encrypted phone door matched to your Private networks (every few
// seconds), and asks you on the laptop before any new phone is remembered.
using System;
using System.Net.NetworkInformation;
using System.Threading;
using System.Windows.Forms;

namespace SecureFolder
{
    internal sealed partial class Agent
    {
        private PhoneAccess phone;
        private PhoneServer phoneServer;
        private Conductor conductor;                                           // 6.8.8: says which way of connecting is awake (only the hotspot way exists until step F)

        /// <summary>6.8.8: puts today's phone door behind the Link contract and (re)registers it with the Conductor.</summary>
        private void BindConductor()
        {
            PhoneServer door = phoneServer; PhoneAccess pa = phone;
            if (door == null || pa == null) return;
            if (conductor == null)
            {
                conductor = new Conductor();
                conductor.Log = t => LogEvent(null, "Way of connecting: " + t, "Only one way of connecting is awake at a time (Settings > Network). No names are written here.");
            }
            conductor.SetHotspot(new HotspotLink(door, pa, () => { VeloraServer s = server; return s != null && s.BeamBusyOn(false); }));     // 6.8.11: busy = a batch on THIS way
            BindHomeEngine();                                                                                                         // 6.8.11: the home Wi-Fi way (Agent.HomeDoor.cs)
        }

        private void EnsurePhone()
        {
            if (exiting || Resting) return;                                  // 5.1 battery rest: the door stays closed (the pairings stay)
            if (phone == null)
            {
                try
                {
                    phone = new PhoneAccess();
                    phone.Confirm = ConfirmPhone;
                    phone.ConfirmReplace = ConfirmPhone;
                    phone.Note = t => LogEvent(null, "Phone door: an address was paused", t);
                    phone.KeyNote = t => LogEvent(null, "Phone device key", t);                                        // 6.8.9: no phone names are written here
                    phone.PairNote = t => LogEvent(null, "Phone door: a wrong pairing code was tried", t);
                    phone.ConfirmRekey = ConfirmRekey;
                    BindHomeJudge();                                                                                   // 6.8.10: the home-network judge (Agent.Home.cs)
                    phoneServer = new PhoneServer(phone, () => server);
                    BindConductor();
                    if (server != null) server.Phone = phone;
                    if (muse != null) muse.Phone = phone;
                }
                catch (Exception ex) { Program.Trace("phone setup failed: " + ex.Message); phone = null; return; }
            }
            // 5.1: after a battery rest the door is built again around the SAME pairings
            if (phoneServer == null)
            {
                try { phoneServer = new PhoneServer(phone, () => server); BindConductor(); phoneDirty = true; }
                catch (Exception ex) { Program.Trace("phone door could not start again: " + ex.Message); return; }
            }
            // Velora 4.5.2: the door follows the networks by EVENT (Windows says when an address or connection changes) instead of
            // asking Windows' network-profile service (WMI) every 4 seconds all day. It still looks again when Phones is switched
            // on or off, every 10 s while it waits for a Private network to appear (a network's Public/Private mark changes
            // without any event), and every 30 s as a safety net.
            if (!phoneHooked)
            {
                phoneHooked = true;
                NetworkChange.NetworkAddressChanged += (s, e) => { Interlocked.Exchange(ref netChanged, DateTime.UtcNow.Ticks); phoneDirty = true; };
                NetworkChange.NetworkAvailabilityChanged += (s, e) => { Interlocked.Exchange(ref netChanged, DateTime.UtcNow.Ticks); phoneDirty = true; };
                tray.BalloonTipClicked += (s, e) => { string route = balloonRoute; balloonRoute = null; if (route != null) OpenVeloraWindow(route); };
            }
            CheckReconnect();
            Conductor cd = conductor;
            if (cd != null && cd.NeedsTick) ThreadPool.QueueUserWorkItem(_ => { try { cd.Tick(DateTime.UtcNow); } catch (Exception ex) { Program.Trace("conductor: " + ex.Message); } });   // a switch is waiting out its delay
            bool on = false, listening = false;
            try { on = phone.Enabled; listening = on && phone.Addresses != null && phone.Addresses().Count > 0; } catch (System.Exception dx) { Diag.Note("Agent.Phone", dx); }
            TimeSpan age = DateTime.UtcNow - phoneLast;
            TimeSpan sinceChange = DateTime.UtcNow - new DateTime(Interlocked.Read(ref netChanged), DateTimeKind.Utc);
            if (Conductor.LookDue(phoneDirty, on != phoneWasOn, on, listening, age, sinceChange))
            {
                phoneDirty = false; phoneWasOn = on; phoneLast = DateTime.UtcNow;
                PhoneServer door = phoneServer;
                ThreadPool.QueueUserWorkItem(_ => { try { if (door != null) door.Refresh(); RefreshHomeEngine(); if (cd != null) cd.Tick(DateTime.UtcNow); if (Rejector.TakeNotice()) LogEvent(null, "Wi-Fi rejector: a blocked network was seen", "This PC joined a network that is blocked (by the installer's list, by you in Settings, or learned). Velora opened no phone door on it and sent nothing on it. The network's name is not written here."); } catch (Exception ex) { Program.Trace("phone refresh: " + ex.Message); } try { HomeJudge.Observe(); } catch (Exception ex) { Program.Trace("home judge: " + ex.Message); } });
            }
        }

        private volatile bool phoneDirty = true;
        private long netChanged;                                                // when Windows last said a network changed (UTC ticks)
        private bool phoneHooked, phoneWasOn;
        private DateTime phoneLast = DateTime.MinValue;

        // ---- one-scan reconnect (4.5.3) ----
        // Your phone's hotspot gives the laptop a different address every time, and the app on the phone is tied to the address it was
        // paired on. When the door opens on an address that no remembered phone has ever reached, and none does within a minute, the
        // laptop says so once (click it: Devices opens with the Reconnect code already showing). Nothing is changed or opened by itself.
        private string reconnectFor = "", reconnectNoticed = "";
        private DateTime reconnectSince = DateTime.MinValue;

        private void CheckReconnect()
        {
            string key = ""; bool need = false;
            try { need = phone != null && phone.Enabled && phone.NeedsReconnect(out key); } catch (System.Exception dx) { Diag.Note("Agent.Phone", dx); }
            if (!need) { reconnectFor = ""; reconnectSince = DateTime.MinValue; return; }
            if (key != reconnectFor) { reconnectFor = key; reconnectSince = DateTime.UtcNow; return; }          // a new address: give the phone a minute to find it
            if (DateTime.UtcNow - reconnectSince < TimeSpan.FromSeconds(60) || reconnectNoticed == key) return;
            reconnectNoticed = key;
            Notify("This laptop has a new address (" + key.Split(',')[0] + ") and no paired phone has found it yet. If your phone says \"Not connected\", click here and scan the Reconnect code - it takes a few seconds.",
                ToolTipIcon.Info, "#/devices");
            LogEvent(null, "Phone address changed", "A phone door (hotspot or home Wi-Fi) opened on " + key + ", an address no paired phone has reached before. Devices shows a Reconnect code (scan it once with the phone's camera).");
        }

        /// <summary>Runs on the phone door's thread: asks you on the laptop and waits (up to 2 minutes) for the answer.</summary>
        private bool ConfirmPhone(string name, string number) { return ConfirmPhone(name, number, null); }

        /// <summary>6.8.9: a phone that lost its device key asks for a new one. Same comparison number as pairing; only a Yes on this laptop changes it.</summary>
        private bool ConfirmRekey(string name, string number)
        {
            bool answer = false;
            using (ManualResetEvent done = new ManualResetEvent(false))
            {
                ManualResetEvent ev = done;
                Post(() =>
                {
                    try
                    {
                        using (Form owner = new Form())
                        {
                            owner.TopMost = true; owner.ShowInTaskbar = false; owner.StartPosition = FormStartPosition.CenterScreen; owner.Size = new System.Drawing.Size(1, 1);
                            owner.Show(); owner.Activate();
                            answer = NoteForm.Ask(owner, "Velora - New key for a phone?", Glyph.Shield, "Give this phone a new key?",
                                "The phone you paired as:\n\n" + name + "\n\nlost its device key (its browser cleared the saved data) and asks for a new one.\n\nDoes the phone show this number?\n\n" + number +
                                "\n\nChoose Yes only if it is YOUR phone and you just asked for this. If you did not, choose No: then nobody can use that phone's old cookie.",
                                "Yes, it matches", "No");
                        }
                    }
                    catch { answer = false; }
                    try { ev.Set(); } catch (System.Exception dx) { Diag.Note("Agent.Phone", dx); }
                });
                done.WaitOne(TimeSpan.FromMinutes(2));
            }
            LogEvent(null, answer ? "Phone got a new device key" : "Phone new-key request refused", "A paired phone asked for a new device key. Result: " + (answer ? "ALLOWED." : "REFUSED (its old cookie stays useless without the key)."));
            return answer;
        }

        private bool ConfirmPhone(string name, string number, PhoneDevice replaces)
        {
            bool answer = false;
            using (ManualResetEvent done = new ManualResetEvent(false))
            {
                ManualResetEvent ev = done;
                Post(() =>
                {
                    try
                    {
                        using (Form owner = new Form())
                        {
                            owner.TopMost = true; owner.ShowInTaskbar = false; owner.StartPosition = FormStartPosition.CenterScreen; owner.Size = new System.Drawing.Size(1, 1);
                            owner.Show(); owner.Activate();
                            string again = replaces == null ? "" :
                                "\n\nThis is the name of a phone you already paired (last seen " + replaces.LastSeen.ToLocalTime().ToString("d MMM, HH:mm") + "). If it is the same phone coming back, Yes " +
                                "replaces the earlier entry" + (replaces.CanType ? " and keeps its setting \"type folder passwords on the phone\" ON" : "") +
                                ". If it is a different phone, choose No and give it its own name.";
                            answer = NoteForm.Ask(owner, "Velora - Allow this phone?", Glyph.Shield, "Allow this phone?",
                                "A phone wants to see Muse on this laptop:\n\n" + name + "\n\nDoes the phone show this number?\n\n" + number +
                                "\n\nChoose Yes only if it is YOUR phone and the number matches. It will be remembered (remove it any time in Devices)." + again,
                                "Yes, it matches", "No");
                        }
                    }
                    catch { answer = false; }
                    try { ev.Set(); } catch (System.Exception dx) { Diag.Note("Agent.Phone", dx); }
                });
                done.WaitOne(TimeSpan.FromMinutes(2));
            }
            LogEvent(null, answer ? "Phone paired" : "Phone pairing refused",
                "A phone (\"" + name + "\") asked to view Muse over the phone door. Result: " + (answer ? "ALLOWED - it is remembered until you remove it." : "REFUSED.") +
                (replaces != null && answer ? " It replaced the earlier phone of the same name" + (replaces.CanType ? " (typing folder passwords on the phone stays ON)." : ".") : ""));
            return answer;
        }
    }
}
