// Velora - tests/core/ActivityTests.cs: the helper's log lines become the page's activity JSON, newest first, nothing lost.
using System;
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

        public static void Test_BrokenLog_IsReported()
        {
            string json = VaultActions.ActivityJson(new[] { "BROKEN|entry 4 was changed" });
            Runner.True(json.Contains("\"integrity\":\"BROKEN\"") && json.Contains("entry 4 was changed"), "a broken chain is passed on");
        }
    }
}
