// Velora - tests/core/DateHintsTests.cs (6.1): the Date Detective's guesses (core/DateHints.cs) with made-up file names only.
using System;
using System.Collections.Generic;
using SecureFolder;

namespace VeloraTests
{
    public static class DateHintsTests
    {
        static readonly long Now = (long)(new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc) - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        static long Ms(int y, int m, int d, int hh = 12, int mi = 0, int ss = 0) { return (long)(new DateTime(y, m, d, hh, mi, ss, DateTimeKind.Local).ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; }
        static DateHints.Item It(string key, string name, long taken, bool trusted = false) { return new DateHints.Item { Key = key, Name = name, Taken = taken, Trusted = trusted }; }

        public static void Test_DateHints_ReadsDatesFromNames()
        {
            Runner.Equal(Ms(2024, 3, 1, 12, 34, 56), DateHints.FromName("IMG_20240301_123456", Now), "IMG_yyyymmdd_hhmmss");
            Runner.Equal(Ms(2024, 3, 1), DateHints.FromName("WhatsApp Image 2024-03-01 at 10.15.22", Now) >= 0 ? Ms(2024, 3, 1) : -1, "a dashed date is found");
            Runner.Equal(Ms(2023, 7, 9), DateHints.FromName("PXL_20230709", Now), "a date alone is noon that day");
            Runner.Equal(1709290000000L, DateHints.FromName("1709290000000", Now), "a 13-digit Unix time");
            Runner.Equal(-1L, DateHints.FromName("IMG_4521", Now), "a camera number is no date");
            Runner.Equal(-1L, DateHints.FromName("IMG_20301301_000000", Now), "month 13 is no date");
            Runner.Equal(-1L, DateHints.FromName("IMG_20991201", Now), "a date in the future is no date");
            Runner.Equal(-1L, DateHints.FromName("IMG_18500101", Now), "before 1990 is no date");
            Runner.Equal(-1L, DateHints.FromName("", Now), "an empty name");
        }

        public static void Test_DateHints_OnlyFileDatesAreQuestioned()
        {
            long copied = Ms(2026, 12, 1);
            var items = new List<DateHints.Item> {
                It("aaaaaaaaaaaa", "IMG_20240301_101500", copied),                 // file date only: name says March 2024
                It("bbbbbbbbbbbb", "IMG_20240302_101500", Ms(2024, 3, 2, 10, 15), true),   // real EXIF date: left alone
                It("cccccccccccc", "IMG_20240301_101500", Ms(2024, 3, 1, 10, 15)),   // file date already right
            };
            var h = DateHints.Infer(items, Now);
            Runner.Equal(1, h.Count, "one guess: " + h.Count);
            Runner.True(h[0].Key == "aaaaaaaaaaaa" && h[0].Source == "name", "from the name");
        }

        public static void Test_DateHints_NeighboursFillCameraNumbers()
        {
            long copied = Ms(2026, 12, 1);
            var items = new List<DateHints.Item> {
                It("000000000001", "IMG_4520", Ms(2025, 6, 10, 9, 0), true),
                It("000000000002", "IMG_4521", copied),                             // between two known days
                It("000000000003", "IMG_4522", Ms(2025, 6, 11, 9, 0), true),
                It("000000000004", "IMG_9000", copied),                             // far from every known photo: no guess
                It("000000000005", "DSC_4521", copied),                             // another prefix: no neighbours
            };
            var h = DateHints.Infer(items, Now);
            Runner.Equal(1, h.Count, "only IMG_4521 is guessed: " + h.Count);
            Runner.True(h[0].Key == "000000000002" && h[0].Source == "near", "from its neighbours");
            Runner.True(h[0].Ms >= Ms(2025, 6, 10, 9, 0) && h[0].Ms <= Ms(2025, 6, 11, 9, 0), "a date between the two");
        }

        public static void Test_DateHints_NeighboursThatDisagreeGiveNoGuess()
        {
            long copied = Ms(2026, 12, 1);
            var items = new List<DateHints.Item> {
                It("000000000001", "IMG_4520", Ms(2020, 1, 1), true),
                It("000000000002", "IMG_4521", copied),
                It("000000000003", "IMG_4522", Ms(2025, 6, 11), true),
            };
            var h = DateHints.Infer(items, Now);
            Runner.Equal(0, h.Count, "neighbours years apart give no guess: " + h.Count);
        }
    }
}
