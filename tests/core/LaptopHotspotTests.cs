// Velora - tests/core/LaptopHotspotTests.cs (7.2.0): the PC's own hotspot, with a pretend radio (no real hotspot is made here).
//   * it runs only while the owner switched it on, phones are allowed, the PC can make one, and the network does not forbid it
//   * its name and password are made once and kept, so a phone joins again by itself
//   * the phone door opens on it (even while the phone-hotspot way rests) and closes with it, and it is not a "new address" to nag about
using System;
using System.Collections.Generic;
using SecureFolder;

namespace VeloraTests
{
    public static class LaptopHotspotTests
    {
        private sealed class Pretend : HotspotRadio
        {
            public bool Can = true, Up; public string Fails, At = "127.0.0.2"; public int Starts;
            public override bool Capable { get { return Can; } }
            public override bool Running { get { return Up; } }
            public override string Start(string name, string password) { Starts++; if (Fails != null) return Fails; Up = true; return null; }
            public override void Stop() { Up = false; }
            public override string Address { get { return Up ? At : ""; } }
        }

        // 7.6.2: Windows drops a phone after two minutes unless the connection is taken up. No hotspot is made here: only that
        // Velora can hear Windows asking, and can answer it (a made-up phone is refused by Windows, not by our own code).
        public static void Test_LaptopHotspot_WindowsIsHeardAndAnswered()
        {
            WindowsHotspotRadio radio = new WindowsHotspotRadio();
            if (!radio.Capable) return;                                        // a PC without such Wi-Fi has nothing to hear
            Runner.True(radio.Listen(), "Velora listens for a phone asking to join");
            string why = radio.Accept("not-a-phone");
            Runner.True(why != null && why.IndexOf("Object reference", StringComparison.Ordinal) < 0 && why.IndexOf("Method", StringComparison.Ordinal) < 0, "a made-up phone: Windows' own answer, not a broken call: " + why);
            System.Console.WriteLine("  (Windows said: " + why + ")");
            radio.Stop();
            Runner.True(radio.Listen(), "and again after a stop");
            radio.Stop();
        }

        public static void Test_LaptopHotspot_RunsOnlyWhenEverythingAllowsIt()
        {
            string dir = Runner.NewFolder("laptop-hotspot-rules");
            Pretend radio = new Pretend();
            LaptopHotspot h = new LaptopHotspot(dir, radio);
            Runner.True(!h.On && h.Keep(true, "") == "" && radio.Starts == 0, "off until the owner switches it on");
            h.Turn(true);
            Runner.Equal("127.0.0.2", h.Keep(true, ""), "switched on: it runs");
            h.Keep(true, "");
            Runner.Equal(1, radio.Starts, "a running hotspot is not started again");
            Runner.True(h.Keep(false, "") == "" && !radio.Up, "phones switched off: it stops");
            h.Keep(true, "");
            Runner.True(h.Keep(true, "blocked here") == "" && !radio.Up && h.Why == "blocked here", "a blocked or work network: it stops and says why");
            Runner.True(h.Keep(true, "") != "", "back on another network: it runs again");
            radio.Up = false;                                                   // Windows gave up (Mobile hotspot switched on, say)
            radio.Fails = "not now";
            Runner.True(h.Keep(true, "") == "" && h.Why == "not now", "a failed start says why");
            radio.Fails = null; radio.Can = false;
            Runner.True(h.Keep(true, "") == "" && h.Why.Length > 0, "a PC without Wi-Fi: never started");
            radio.Can = true; h.Keep(true, ""); h.Turn(false);
            Runner.True(!radio.Up && !h.On && h.Keep(true, "") == "", "switched off: it stops and stays off");
        }

        public static void Test_LaptopHotspot_NameAndPassword_AreMadeOnceAndKept()
        {
            string dir = Runner.NewFolder("laptop-hotspot-name");
            LaptopHotspot a = new LaptopHotspot(dir, new Pretend());
            string name = a.Name, password = a.Password;
            Runner.True(System.Text.RegularExpressions.Regex.IsMatch(name, "^Velora-[a-z2-9]{4}$"), "the name: " + name);
            Runner.True(System.Text.RegularExpressions.Regex.IsMatch(password, "^[a-z2-9]{12}$"), "a long enough password");
            LaptopHotspot b = new LaptopHotspot(dir, new Pretend());
            Runner.True(b.Name == name && b.Password == password, "the same after a restart");
            Runner.True(new LaptopHotspot(Runner.NewFolder("laptop-hotspot-name2"), new Pretend()).Password != password, "another PC, another password");
        }

        public static void Test_LaptopHotspot_TheDoorOpensOnIt_AndClosesWithIt()
        {
            string dir = Runner.NewFolder("laptop-hotspot-door");
            Pretend radio = new Pretend();
            PhoneAccess a = new PhoneAccess(dir);
            a.Laptop = new LaptopHotspot(dir, radio);
            using (PhoneServer door = new PhoneServer(a, () => null))
            {
                door.WantOverride = () => new List<string>();                   // no other network
                a.Enabled = true;
                door.Refresh();
                Runner.Equal(0, a.Addresses().Count, "switched off: no door");
                a.Laptop.Turn(true);
                door.Refresh();
                Runner.True(a.Addresses().Contains("127.0.0.2"), "the door is open on the PC's own hotspot");
                door.SetResting(true);
                door.Refresh();
                Runner.True(a.Addresses().Contains("127.0.0.2"), "and stays open while the phone-hotspot way rests");
                a.Laptop.Turn(false);
                door.Refresh();
                Runner.Equal(0, a.Addresses().Count, "switched off again: closed");
                a.Laptop.Turn(true); door.Refresh();
                a.Enabled = false; door.Refresh();
                Runner.True(a.Addresses().Count == 0 && !radio.Up, "phones off: no door and no hotspot");
                a.Enabled = true; door.Refresh();
            }
            Runner.True(!radio.Up, "Velora stopping takes the hotspot with it");
        }

        public static void Test_LaptopHotspot_ItsAddress_IsNotANewAddressToNagAbout()
        {
            string dir = Runner.NewFolder("laptop-hotspot-nag");
            Pretend radio = new Pretend();
            PhoneAccess a = new PhoneAccess(dir);
            a.Confirm = (n, m) => true;
            a.Addresses = () => new List<string> { "10.1.1.1" };
            string match; string link = a.StartPairing("10.1.1.1", out match);
            a.Claim(link.Substring(link.IndexOf("c=") + 2).Split('&')[0], "Phone");
            a.Laptop = new LaptopHotspot(dir, radio);
            a.Laptop.Turn(true); a.Laptop.Keep(true, "");
            a.Addresses = () => new List<string> { "127.0.0.2" };
            Runner.True(!a.NeedsReconnect(), "only the PC's own hotspot is new: nothing to say");
        }
    }
}
