// Velora - tests/core/ActivityTests.cs: the helper's log lines become the page's activity JSON, newest first, nothing lost.
using System;
using System.Collections.Generic;
using System.Text;
using SecureFolder;

namespace VeloraTests
{
    public static class ActivityTests
    {
        public static void Test_LogLines_BecomeJson()
        {
            string detail = Convert.ToBase64String(Encoding.UTF8.GetBytes("2 photos <b>\"quoted\"</b>\nline 2"));
            string[] lines = {
                "OK",
                "2026-11-28 10:00:00\tAespa\tOpened\t",
                "2026-11-28 10:05:00\tAespa\tWrong Open password\t",
                "2026-11-28 10:06:00\t-\tPanic key: all locked\t" + detail,
                "garbage line"
            };
            string json = VaultActions.ActivityJson(lines);
            Runner.True(json.StartsWith("{\"integrity\":\"OK\""), "integrity first");
            Runner.True(json.IndexOf("Panic key") < json.IndexOf("Wrong Open") && json.IndexOf("Wrong Open") < json.IndexOf("\"Opened\""), "newest first");
            Runner.True(json.Contains("\"kind\":\"security\"") && json.Contains("\"kind\":\"access\""), "grouped like the old window");
            Runner.True(json.Contains(@"\u003cb\u003e") && !json.Contains("<b>"), "details are escaped (no HTML gets through)");
            Runner.True(json.Contains("\"folder\":\"\""), "'-' means all folders");
            Runner.True(!json.Contains("garbage"), "malformed lines are skipped");
        }

        public static void Test_WhatArrivedWasCopiedAndBeamed_IsFiledWhereTheOwnerLooks()
        {
            foreach (string s in new[] { "1 item added", "12 items added", "4 items pasted in" }) Runner.Equal("in", VaultActions.Classify(s), s);
            foreach (string s in new[] { "1 item copied", "3 items cut", "2 items copied out", "1 item saved from Muse" }) Runner.Equal("out", VaultActions.Classify(s), s);
            foreach (string s in new[] { "Beam: received 3 files", "Beam: sent 1 file", "Beam: files allowed" }) Runner.Equal("beam", VaultActions.Classify(s), s);
            Runner.Equal("security", VaultActions.Classify("Beam: files refused"), "a refusal stays under Security");
            Runner.Equal("settings", VaultActions.Classify("Songs: folder added"), "a songs folder is not an item put into a protected folder");
        }

        public static void Test_Watcher_GivesOnlyNewLinesToThePageThatReadTheLog_AndEnds()
        {
            DateTime now = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
            Func<string, string[]> real = ActivityWatch.Tail;
            try
            {
                string asked = null;
                ActivityWatch.Tail = t => { asked = t; return new[] { "OK", "2026-01-01 10:01:00\tF\t2 items added\t" }; };
                string json = ActivityWatch.Start(new[] { "OK", "2026-01-01 10:00:00\tF\tOpened\t", "WATCH\tabc123" }, now);
                Runner.True(json.StartsWith("{\"watch\":\"") && !json.Contains("abc123"), "the page gets its own key, never the helper's ticket");
                string key = json.Substring(10, 32);
                Runner.True(ActivityWatch.Since("0000", now) == null && ActivityWatch.Since(null, now) == null, "no key, nothing");
                string fresh = ActivityWatch.Since(key, now.AddMinutes(1));
                Runner.True(fresh.Contains("2 items added") && fresh.Contains("\"kind\":\"in\"") && asked == "abc123", "the new line, filed under Added");
                Runner.True(ActivityWatch.Since(key, now.AddMinutes(ActivityWatch.Minutes + 1)) == null, "it ends after 10 minutes");
            }
            finally { ActivityWatch.Tail = real; }
            List<string> all = new List<string> { "a", "b", "c" };
            Runner.Equal("c", string.Join(",", ActivityWatch.After(all, "b").ToArray()), "only what came after");
            Runner.Equal(0, ActivityWatch.After(all, "c").Count, "nothing new");
            Runner.Equal(3, ActivityWatch.After(all, null).Count, "an empty log before: all of it");
            Runner.Equal(0, ActivityWatch.After(all, "gone").Count, "an old line that was pruned away: nothing is repeated");
        }

        public static void Test_BrokenLog_IsReported()
        {
            string json = VaultActions.ActivityJson(new[] { "BROKEN|entry 4 was changed" });
            Runner.True(json.Contains("\"integrity\":\"BROKEN\"") && json.Contains("entry 4 was changed"), "a broken chain is passed on");
        }
    }
}
