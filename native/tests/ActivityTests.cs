// Velora (native) - ActivityTests.cs: VeloraClient.ParseActivity against the exact JSON shape
// core/Server.Prompts.cs + VaultActions.Activity send for kind=activity (see app/js/views/activity.js too).
using System.Collections.Generic;

namespace VeloraNativeTests
{
    public static class ActivityTests
    {
        public static void Test_EntriesWithTimestampAndWithout()
        {
            Dictionary<string, object> data = VeloraNative.Json.ParseObject(
                "{\"integrity\":\"OK\",\"watch\":\"w1\",\"entries\":[" +
                "{\"kind\":\"access\",\"text\":\"Opened\",\"t\":1700000000000,\"folder\":\"Personal\"}," +
                "{\"kind\":\"settings\",\"text\":\"Renamed\",\"when\":\"earlier\",\"detail\":\"Old -> New\"}" +
                "]}");
            VeloraNative.ActivityResult r = VeloraNative.VeloraClient.ParseActivity(data);
            Assert.True(r.Ok, "Ok");
            Assert.Equal("OK", r.Integrity, "integrity");
            Assert.Equal("w1", r.Watch, "watch key");
            Assert.Equal(2, r.Entries.Count, "entry count");
            Assert.Equal("Opened", r.Entries[0].Text, "first entry text");
            Assert.True(r.Entries[0].T.HasValue, "first entry has a timestamp");
            Assert.Equal("Personal", r.Entries[0].Folder, "first entry folder");
            Assert.True(!r.Entries[1].T.HasValue, "second entry has no timestamp");
            Assert.Equal("earlier", r.Entries[1].When, "second entry when");
            Assert.Equal("Old -> New", r.Entries[1].Detail, "second entry detail");
        }

        public static void Test_BrokenIntegrityWithReason()
        {
            Dictionary<string, object> data = VeloraNative.Json.ParseObject(
                "{\"integrity\":\"BROKEN\",\"why\":\"a line was removed\",\"entries\":[]}");
            VeloraNative.ActivityResult r = VeloraNative.VeloraClient.ParseActivity(data);
            Assert.Equal("BROKEN", r.Integrity, "integrity");
            Assert.Equal("a line was removed", r.Why, "why");
            Assert.Equal(0, r.Entries.Count, "entry count");
        }

        public static void Test_NoDataMeansEmptyNotError()
        {
            VeloraNative.ActivityResult r = VeloraNative.VeloraClient.ParseActivity(null);
            Assert.True(r.Ok, "still Ok with no data");
            Assert.Equal(0, r.Entries.Count, "entry count");
        }

        public static void Test_NoWatchKeyMeansNoLiveUpdates()
        {
            Dictionary<string, object> data = VeloraNative.Json.ParseObject("{\"integrity\":\"OK\",\"entries\":[]}");
            VeloraNative.ActivityResult r = VeloraNative.VeloraClient.ParseActivity(data);
            Assert.True(r.Watch == null, "no watch key present");
        }
    }
}
