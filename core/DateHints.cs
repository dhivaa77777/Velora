// Velora 6.1 - DateHints.cs: THE DATE DETECTIVE'S BRAIN. Many photos reach a folder on one day (copied, downloaded, restored), so the
// date the file carries is only the day it was copied. This works out a better guess for such a photo - without reading a pixel and
// without writing anything:
//   1. "name"  the file name holds a date  (IMG_20240301_123456, 2024-03-01 10.15.22, WhatsApp Image 2024-03-01, PXL_20240301,
//              a 10-digit Unix time)  -> that date
//   2. "near"  the name is a camera number (IMG_4521) and the photos numbered just before / after it have a known date
//              (from their own names, or a real EXIF date)  -> a date between them
// Only photos whose date is just the file's date (no EXIF date inside) get a hint - a real EXIF date is never questioned.
// The page never sees a file name: only (photo key, guessed date, source). Pure functions, tested with made-up names
// (tests/core/DateHintsTests.cs). Contact Sheet photos are left out by the caller. C# 5.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SecureFolder
{
    internal static class DateHints
    {
        internal sealed class Item { public string Key, Name; public long Taken; public bool Trusted; }   // Trusted: Taken came from the picture (EXIF), not from the file
        internal sealed class Hint { public string Key, Source; public long Ms; }

        private static readonly Regex Ymd = new Regex(@"(?<!\d)((?:19|20)\d\d)[-_. ]?(0[1-9]|1[0-2])[-_. ]?(0[1-9]|[12]\d|3[01])(?!\d)(?:[-_. T]{0,2}([01]\d|2[0-3])[-_. :]?([0-5]\d)[-_. :]?([0-5]\d)(?!\d))?", RegexOptions.Compiled);
        private static readonly Regex Epoch = new Regex(@"(?<!\d)(1[0-9]{9})(?:[0-9]{3})?(?!\d)", RegexOptions.Compiled);
        private static readonly Regex Seq = new Regex(@"^(.*?)(\d{3,6})\D*$", RegexOptions.Compiled);
        private const long Day = 86400000L;
        private static readonly DateTime Zero = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        /// <summary>The date a file name holds (ms since 1970, UTC), or -1. A date after "now" or before 1990 is no date.</summary>
        public static long FromName(string name, long nowMs)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            Match m = Ymd.Match(name);
            if (m.Success)
            {
                try
                {
                    int y = int.Parse(m.Groups[1].Value), mo = int.Parse(m.Groups[2].Value), d = int.Parse(m.Groups[3].Value);
                    int hh = m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : 12, mi = m.Groups[5].Success ? int.Parse(m.Groups[5].Value) : 0, ss = m.Groups[6].Success ? int.Parse(m.Groups[6].Value) : 0;
                    DateTime local = new DateTime(y, mo, d, hh, mi, ss, DateTimeKind.Local);
                    long ms = (long)(local.ToUniversalTime() - Zero).TotalMilliseconds;
                    if (y >= 1990 && ms <= nowMs + Day) return ms;
                }
                catch (ArgumentOutOfRangeException) { }
            }
            Match e = Epoch.Match(name);
            if (e.Success)
            {
                long sec = long.Parse(e.Groups[1].Value), ms2 = sec * 1000;
                if (sec >= 631152000L && ms2 <= nowMs + Day) return ms2;       // 1990 .. now
            }
            return -1;
        }

        /// <summary>"IMG_" and 4521 from "IMG_4521" (no date in the name), or null.</summary>
        public static bool Number(string name, out string prefix, out int number)
        {
            prefix = null; number = 0;
            if (string.IsNullOrEmpty(name)) return false;
            Match m = Seq.Match(name);
            if (!m.Success) return false;
            prefix = m.Groups[1].Value.ToLowerInvariant();
            return int.TryParse(m.Groups[2].Value, out number);
        }

        private sealed class Ref { public int N; public long Ms; }

        /// <summary>The guesses for photos that carry only their file's date. Never more than 20000.</summary>
        public static List<Hint> Infer(List<Item> items, long nowMs)
        {
            List<Hint> hints = new List<Hint>();
            Dictionary<string, long> byName = new Dictionary<string, long>(StringComparer.Ordinal);
            Dictionary<string, List<Ref>> refs = new Dictionary<string, List<Ref>>(StringComparer.Ordinal);
            foreach (Item it in items)
            {
                long nd = FromName(it.Name, nowMs);
                if (nd >= 0) byName[it.Key] = nd;
                string pre; int num;
                // a photo whose date is known (from its name, or really inside the picture) is a reference for its numbered neighbours
                long known = nd >= 0 ? nd : it.Trusted ? it.Taken : -1;
                if (known >= 0 && Number(it.Name, out pre, out num))
                {
                    List<Ref> l; if (!refs.TryGetValue(pre, out l)) refs[pre] = l = new List<Ref>();
                    l.Add(new Ref { N = num, Ms = known });
                }
            }
            foreach (List<Ref> l in refs.Values) l.Sort(delegate (Ref a, Ref b) { return a.N.CompareTo(b.N); });
            foreach (Item it in items)
            {
                if (hints.Count >= 20000) break;
                if (it.Trusted) continue;                                              // a real picture date is never questioned
                long nd;
                if (byName.TryGetValue(it.Key, out nd))
                {
                    if (Math.Abs(nd - it.Taken) > 36L * 3600000L) hints.Add(new Hint { Key = it.Key, Ms = nd, Source = "name" });
                    continue;
                }
                string pre; int num;
                if (!Number(it.Name, out pre, out num)) continue;
                List<Ref> rs;
                if (!refs.TryGetValue(pre, out rs)) continue;
                Ref lo = null, hi = null;
                foreach (Ref r in rs) { if (r.N < num) lo = r; else if (r.N > num) { hi = r; break; } }
                long ms = -1;
                bool disagree = lo != null && hi != null && num - lo.N <= 12 && hi.N - num <= 12 && Math.Abs(hi.Ms - lo.Ms) > 3 * Day;   // close neighbours from different times: no guess
                if (disagree) { }
                else if (lo != null && hi != null && num - lo.N <= 40 && hi.N - num <= 40 && Math.Abs(hi.Ms - lo.Ms) <= 3 * Day)
                    ms = lo.Ms + (long)((hi.Ms - lo.Ms) * ((double)(num - lo.N) / (hi.N - lo.N)));
                else if (lo != null && !(hi != null && hi.N - num < num - lo.N) && num - lo.N <= 12) ms = lo.Ms;
                else if (hi != null && hi.N - num <= 12) ms = hi.Ms;
                if (ms >= 0 && Math.Abs(ms - it.Taken) > 36L * 3600000L) hints.Add(new Hint { Key = it.Key, Ms = ms, Source = "near" });
            }
            return hints;
        }
    }
}
