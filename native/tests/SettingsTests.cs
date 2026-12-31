// Velora (native) - SettingsTests.cs: VeloraClient's Settings parsers (master password, Velora Doctor, Home
// network, Wi-Fi rejector) against the exact JSON shapes app/js/views/settings/master.js, safety.js and
// network.js read.
using System.Collections.Generic;

namespace VeloraNativeTests
{
    public static class SettingsTests
    {
        public static void Test_MasterState_SetAndFolderCount()
        {
            Dictionary<string, object> d = VeloraNative.Json.ParseObject("{\"set\":true,\"folders\":3,\"locked\":false}");
            VeloraNative.MasterState s = VeloraNative.VeloraClient.ParseMasterState(d);
            Assert.True(s.Ok, "ok");
            Assert.True(s.Set, "set");
            Assert.Equal(3, s.Folders, "folder count");
            Assert.True(!s.Locked, "not locked");
            Assert.True(s.HelperAvailable, "helper available when the key is absent");
        }

        public static void Test_MasterState_EmptyMeansNotOk()
        {
            VeloraNative.MasterState s = VeloraNative.VeloraClient.ParseMasterState(null);
            Assert.True(!s.Ok, "not ok with no data");
        }

        public static void Test_DoctorFacts()
        {
            Dictionary<string, object> d = VeloraNative.Json.ParseObject(
                "{\"at\":\"just now\",\"facts\":[{\"s\":\"ok\",\"t\":\"Helper is running.\"},{\"s\":\"warn\",\"t\":\"Low disk space.\"}]}");
            VeloraNative.DoctorReport r = VeloraNative.VeloraClient.ParseDoctorReport(d);
            Assert.True(r.Ok, "ok");
            Assert.Equal("just now", r.At, "at");
            Assert.Equal(2, r.Facts.Count, "fact count");
            Assert.Equal("ok", r.Facts[0].Status, "first fact status");
            Assert.Equal("Low disk space.", r.Facts[1].Text, "second fact text");
        }

        public static void Test_HomeNetworkShape()
        {
            Dictionary<string, object> d = VeloraNative.Json.ParseObject(
                "{\"notice\":true,\"nets\":[{\"name\":\"Home-5G\",\"kind\":\"wifi\",\"state\":\"new\",\"text\":\"Could be your home.\",\"canMark\":true,\"canPrivate\":false}]," +
                "\"marked\":[{\"id\":\"m1\",\"name\":\"Home-5G\",\"here\":true,\"expired\":false,\"daysLeft\":300}]}");
            VeloraNative.HomeNetworkState s = VeloraNative.VeloraClient.ParseHomeNetworkState(d);
            Assert.True(s.Ok, "ok");
            Assert.True(s.Notice, "notice");
            Assert.Equal(1, s.Nets.Count, "net count");
            Assert.True(s.Nets[0].CanMark, "can mark");
            Assert.True(!s.Nets[0].CanPrivate, "cannot make private when it can be marked");
            Assert.Equal(1, s.Marked.Count, "marked count");
            Assert.True(s.Marked[0].Here, "here now");
            Assert.Equal(300, s.Marked[0].DaysLeft, "days left");
        }

        public static void Test_RejectorShape()
        {
            Dictionary<string, object> d = VeloraNative.Json.ParseObject(
                "{\"only\":false,\"builtin\":2,\"learned\":1," +
                "\"now\":[{\"name\":\"CollegeWifi\",\"kind\":\"wifi\",\"blocked\":true,\"by\":\"owner\"}]," +
                "\"entries\":[{\"id\":\"e1\",\"label\":\"CollegeWifi\",\"kind\":\"net\"}]}");
            VeloraNative.RejectorState s = VeloraNative.VeloraClient.ParseRejectorState(d);
            Assert.True(s.Ok, "ok");
            Assert.True(!s.Only, "only off");
            Assert.Equal(2, s.Builtin, "builtin count");
            Assert.Equal(1, s.Learned, "learned count");
            Assert.Equal(1, s.Now.Count, "now count");
            Assert.True(s.Now[0].Blocked, "blocked");
            Assert.Equal("owner", s.Now[0].By, "blocked by");
            Assert.Equal(1, s.Entries.Count, "entries count");
            Assert.Equal("CollegeWifi", s.Entries[0].Label, "entry label");
        }
    }
}
