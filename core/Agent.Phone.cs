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
                    phoneServer = new PhoneServer(phone, () => server);
                    if (server != null) server.Phone = phone;
                    if (muse != null) muse.Phone = phone;
                }
                catch (Exception ex) { Program.Trace("phone setup failed: " + ex.Message); phone = null; return; }
            }
            // 5.1: after a battery rest the door is built again around the SAME pairings
            if (phoneServer == null)
            {
                try { phoneServer = new PhoneServer(phone, () => server); phoneDirty = true; }
                catch (Exception ex) { Program.Trace("phone door could not start again: " + ex.Message); return; }
            }
            // Velora 4.5.2: the door follows the networks by EVENT (Windows says when an address or connection changes) instead of
            // asking Windows' network-profile service (WMI) every 4 seconds all day. It still looks again when Phones is switched
            // on or off, every 10 s while it waits for a Private network to appear (a network's Public/Private mark changes
            // without any event), and every 30 s as a safety net.
            if (!phoneHooked)
            {
                phoneHooked = true;
                NetworkChange.NetworkAddressChanged += (s, e) => phoneDirty = true;
                NetworkChange.NetworkAvailabilityChanged += (s, e) => phoneDirty = true;
                tray.BalloonTipClicked += (s, e) => { string route = balloonRoute; balloonRoute = null; if (route != null) OpenVeloraWindow(route); };
            }
            CheckReconnect();
            bool on = false, listening = false;
            try { on = phone.Enabled; listening = on && phone.Addresses != null && phone.Addresses().Count > 0; } catch (System.Exception dx) { Diag.Note("Agent.Phone", dx); }
            TimeSpan age = DateTime.UtcNow - phoneLast;
            if (phoneDirty || on != phoneWasOn || (on && age > TimeSpan.FromSeconds(listening ? 30 : 10)))
            {
                phoneDirty = false; phoneWasOn = on; phoneLast = DateTime.UtcNow;
                PhoneServer door = phoneServer;
                ThreadPool.QueueUserWorkItem(_ => { try { if (door != null) door.Refresh(); } catch (Exception ex) { Program.Trace("phone refresh: " + ex.Message); } });
            }
        }

        private volatile bool phoneDirty = true;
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
            Notify("This laptop has a new address on the hotspot (" + key.Split(',')[0] + ") and no paired phone has found it yet. If your phone says \"Not connected\", click here and scan the Reconnect code - it takes a few seconds.",
                ToolTipIcon.Info, "#/devices");
            LogEvent(null, "Phone address changed", "The phone door opened on " + key + ", an address no paired phone has reached before. Devices shows a Reconnect code (scan it once with the phone's camera).");
        }

        /// <summary>Runs on the phone door's thread: asks you on the laptop and waits (up to 2 minutes) for the answer.</summary>
        private bool ConfirmPhone(string name, string number) { return ConfirmPhone(name, number, null); }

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
