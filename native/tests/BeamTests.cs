// Velora (native) - BeamTests.cs: VeloraClient.ParseBeamStatus against the exact JSON shape GET /api/v1/beam/status
// sends (see app/js/core/beam.js's status() and app/js/views/beam.js's cardFor()).
using System.Collections.Generic;

namespace VeloraNativeTests
{
    public static class BeamTests
    {
        public static void Test_EnabledWithOneRunningBatch()
        {
            Dictionary<string, object> d = VeloraNative.Json.ParseObject(
                "{\"enabled\":true,\"inbox\":\"C:\\\\Beam Inbox\",\"gentle\":false," +
                "\"wifi\":{\"adapter\":\"Wi-Fi\",\"band\":\"5 GHz\",\"rate\":433,\"signal\":80}," +
                "\"batches\":[{\"id\":\"b1\",\"state\":\"running\",\"dir\":\"up\",\"device\":\"Pixel 8a\"," +
                "\"filesTotal\":2,\"filesDone\":1,\"bytes\":500000,\"total\":1000000,\"speed\":12.5," +
                "\"files\":[{\"i\":0,\"name\":\"a.jpg\",\"state\":\"done\",\"size\":500000,\"have\":500000}," +
                "{\"i\":1,\"name\":\"b.jpg\",\"state\":\"sending\",\"size\":500000,\"have\":0}]}]," +
                "\"held\":[{\"name\":\"setup.exe\",\"size\":2048}]}");
            VeloraNative.BeamStatus s = VeloraNative.VeloraClient.ParseBeamStatus(d);
            Assert.True(s.Ok, "ok");
            Assert.True(s.Enabled, "enabled");
            Assert.Equal("C:\\Beam Inbox", s.Inbox, "inbox path");
            Assert.True(s.Wifi != null, "wifi present");
            Assert.Equal("5 GHz", s.Wifi.Band, "wifi band");
            Assert.Equal(1, s.Batches.Count, "batch count");
            Assert.Equal("running", s.Batches[0].State, "batch state");
            Assert.Equal("Pixel 8a", s.Batches[0].Device, "batch device");
            Assert.Equal(2, s.Batches[0].Files.Count, "file count");
            Assert.Equal("done", s.Batches[0].Files[0].State, "first file state");
            Assert.Equal(1, s.Held.Count, "held count");
            Assert.Equal("setup.exe", s.Held[0].Name, "held file name");
        }

        public static void Test_DisabledHasNoBatches()
        {
            Dictionary<string, object> d = VeloraNative.Json.ParseObject("{\"enabled\":false,\"inbox\":null,\"batches\":[],\"held\":[]}");
            VeloraNative.BeamStatus s = VeloraNative.VeloraClient.ParseBeamStatus(d);
            Assert.True(!s.Enabled, "disabled");
            Assert.Equal(0, s.Batches.Count, "no batches");
        }

        public static void Test_MultipleWifiAdapters()
        {
            Dictionary<string, object> d = VeloraNative.Json.ParseObject(
                "{\"enabled\":true,\"wifis\":[{\"adapter\":\"Wi-Fi\",\"band\":\"2.4 GHz\"},{\"adapter\":\"USB dongle\",\"band\":\"5 GHz\"}],\"batches\":[],\"held\":[]}");
            VeloraNative.BeamStatus s = VeloraNative.VeloraClient.ParseBeamStatus(d);
            Assert.Equal(2, s.Wifis.Count, "wifi adapter count");
            Assert.Equal("USB dongle", s.Wifis[1].Adapter, "second adapter name");
        }

        public static void Test_EmptyMeansNotOk()
        {
            VeloraNative.BeamStatus s = VeloraNative.VeloraClient.ParseBeamStatus(null);
            Assert.True(!s.Ok, "not ok with no data");
        }

        public static void Test_HistoryItems()
        {
            Dictionary<string, object> d = VeloraNative.Json.ParseObject(
                "{\"items\":[{\"at\":1700000000000,\"dir\":\"up\",\"name\":\"photo.jpg\",\"device\":\"Pixel 8a\",\"size\":123456,\"speed\":11.2,\"result\":\"done\"}," +
                "{\"at\":1700000001000,\"dir\":\"down\",\"name\":\"video.mp4\",\"device\":\"Pixel 8a\",\"size\":99,\"speed\":0,\"result\":\"cancelled\"}]}");
            VeloraNative.BeamHistory h = VeloraNative.VeloraClient.ParseBeamHistory(d);
            Assert.True(h.Ok, "ok");
            Assert.Equal(2, h.Items.Count, "item count");
            Assert.Equal("photo.jpg", h.Items[0].Name, "first item name");
            Assert.Equal("done", h.Items[0].Result, "first item result");
            Assert.Equal("cancelled", h.Items[1].Result, "second item result");
        }

        public static void Test_HistoryEmptyMeansNotOk()
        {
            VeloraNative.BeamHistory h = VeloraNative.VeloraClient.ParseBeamHistory(null);
            Assert.True(!h.Ok, "not ok with no data");
        }
    }
}
