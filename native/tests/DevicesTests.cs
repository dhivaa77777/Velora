// Velora (native) - DevicesTests.cs: VeloraClient.ParsePhoneState against the exact JSON shape GET /api/v1/phone
// sends (see app/js/views/devices.js's "p" and app/js/core/store.js's refresh()).
using System.Collections.Generic;

namespace VeloraNativeTests
{
    public static class DevicesTests
    {
        public static void Test_BasicFields()
        {
            Dictionary<string, object> p = VeloraNative.Json.ParseObject(
                "{\"enabled\":true,\"why\":null,\"reconnect\":false," +
                "\"addresses\":[\"192.168.49.1\"],\"publicNets\":[],\"trusted\":[\"MyPhone\"],\"shared\":[\"f1\"]," +
                "\"nets\":[{\"address\":\"192.168.1.20\",\"name\":\"Home\",\"home\":true}]," +
                "\"phones\":[{\"id\":\"d1\",\"name\":\"Pixel 8a\",\"app\":true,\"typing\":false,\"added\":1700000000000,\"seen\":1700000005000}]}");
            VeloraNative.PhoneState s = VeloraNative.VeloraClient.ParsePhoneState(p);
            Assert.True(s.Enabled, "enabled");
            Assert.Equal(1, s.Addresses.Count, "addresses count");
            Assert.Equal("192.168.1.20", s.HomeAddress, "home address");
            Assert.Equal(1, s.Trusted.Count, "trusted count");
            Assert.Equal(1, s.Shared.Count, "shared count");
            Assert.Equal(1, s.Phones.Count, "phones count");
            Assert.Equal("Pixel 8a", s.Phones[0].Name, "phone name");
            Assert.True(s.Phones[0].App, "phone is the app");
            Assert.True(!s.Phones[0].Typing, "typing off");
        }

        public static void Test_NoLaptopHotspotWhenNotCapable()
        {
            Dictionary<string, object> p = VeloraNative.Json.ParseObject(
                "{\"enabled\":false,\"phones\":[],\"laptop\":{\"capable\":false}}");
            VeloraNative.PhoneState s = VeloraNative.VeloraClient.ParsePhoneState(p);
            Assert.True(s.Laptop == null, "no laptop hotspot when not capable");
        }

        public static void Test_LaptopHotspotWhenCapable()
        {
            Dictionary<string, object> p = VeloraNative.Json.ParseObject(
                "{\"enabled\":false,\"phones\":[],\"laptop\":{\"capable\":true,\"running\":true,\"on\":true," +
                "\"address\":\"192.168.137.1\",\"name\":\"Velora-ABC\",\"password\":\"secret123\"}}");
            VeloraNative.PhoneState s = VeloraNative.VeloraClient.ParsePhoneState(p);
            Assert.True(s.Laptop != null, "laptop hotspot present");
            Assert.True(s.Laptop.On, "laptop hotspot on");
            Assert.Equal("Velora-ABC", s.Laptop.Name, "laptop hotspot name");
        }

        public static void Test_NoHomeNetWhenNoneMarkedHome()
        {
            Dictionary<string, object> p = VeloraNative.Json.ParseObject(
                "{\"enabled\":true,\"phones\":[],\"nets\":[{\"address\":\"10.0.0.5\",\"name\":\"Office\",\"home\":false}]}");
            VeloraNative.PhoneState s = VeloraNative.VeloraClient.ParsePhoneState(p);
            Assert.True(s.HomeAddress == null, "no home address");
        }
    }
}
