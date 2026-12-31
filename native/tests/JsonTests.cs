// Velora (native) - tests\JsonTests.cs: checks the small JSON reader against the real shapes Velora's server sends.
using System.Collections.Generic;
using VeloraNative;

namespace VeloraNativeTests
{
    public static class JsonTests
    {
        public static void Test_PlainObject()
        {
            Dictionary<string, object> o = Json.ParseObject("{\"app\":\"Velora\",\"session\":null,\"ok\":true}");
            Assert.Equal("Velora", Json.Str(o, "app", null), "app");
            Assert.Equal(null, Json.Str(o, "session", null), "a JSON null reads back as no session, same as a missing one");
            Assert.True(Json.Bool(o, "ok", false), "ok should read as true");
        }

        public static void Test_MissingKeyFallsBack()
        {
            Dictionary<string, object> o = Json.ParseObject("{}");
            Assert.Equal("default", Json.Str(o, "nope", "default"), "missing key");
            Assert.True(Json.Arr(o, "nope").Count == 0, "missing array key is empty, not null");
        }

        public static void Test_EscapedString()
        {
            Dictionary<string, object> o = Json.ParseObject("{\"name\":\"Say \\\"hi\\\"\\nnext line\"}");
            Assert.Equal("Say \"hi\"\nnext line", Json.Str(o, "name", null), "escapes");
        }

        public static void Test_LibraryShape()
        {
            // the real shape BuildLibrary (core\MuseDoor.Library.cs) sends: muses -> photos -> [key,w,h,taken,"colour"]
            string json = "{\"folder\":\"Family\",\"total\":2,\"muses\":[{\"name\":\"Family\",\"photos\":["
                + "[\"abc123\",1200,800,1700000000,\"#ffcc00\"],[\"def456\",900,1600,1700000500,\"#112233\"]]}],\"favs\":[],\"dups\":[]}";
            Dictionary<string, object> lib = Json.ParseObject(json);
            List<object> muses = Json.Arr(lib, "muses");
            Assert.Equal(1, muses.Count, "one muse group");
            Dictionary<string, object> muse = Json.Obj(muses[0]);
            List<object> photos = Json.Arr(muse, "photos");
            Assert.Equal(2, photos.Count, "two photos");
            List<object> first = (List<object>)photos[0];
            Assert.Equal("abc123", first[0], "photo key");
            Assert.Equal(1200.0, first[1], "photo width");
        }

        public static void Test_NestedArraysOfStrings()
        {
            Dictionary<string, object> o = Json.ParseObject("{\"dups\":[[\"a\",\"b\"],[\"c\"]]}");
            List<object> dups = Json.Arr(o, "dups");
            Assert.Equal(2, dups.Count, "two duplicate groups");
            Assert.Equal(2, ((List<object>)dups[0]).Count, "first group has two keys");
        }
    }
}
