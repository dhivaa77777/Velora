// Velora - ActivityWatch.cs (7.3.0): the watcher for Activity. It has one job: after you read a folder's log with its password, it
// fetches the lines written since and hands them to that same page, so the list keeps up by itself. It ends after 10 minutes (as long as
// the page keeps what it read), it stores nothing, and without the password nothing is ever watched.
using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace SecureFolder
{
    internal static class ActivityWatch
    {
        public const int Minutes = 10, Max = 20;
        private sealed class Watch { public string Ticket; public DateTime Until; }
        private static readonly object sync = new object();
        private static readonly Dictionary<string, Watch> watches = new Dictionary<string, Watch>();

        /// <summary>Asks the helper for the lines written since the last look (a stand-in in the tests and on the dev server).</summary>
        internal static Func<string, string[]> Tail = ticket => Helper.Call("LOGTAIL", ticket);

        /// <summary>The helper's GETLOG reply -> the page's JSON, with the key of this page's watch in it.</summary>
        public static string Start(string[] lines, DateTime now)
        {
            string json = VaultActions.ActivityJson(lines), ticket = null;
            foreach (string l in lines) if (l.StartsWith("WATCH\t", StringComparison.Ordinal)) ticket = l.Substring(6);
            if (ticket == null) return json;
            string key = NewKey();
            lock (sync)
            {
                Forget(now);
                if (watches.Count >= Max) watches.Clear();
                Watch w = new Watch(); w.Ticket = ticket; w.Until = now.AddMinutes(Minutes);
                watches[key] = w;
            }
            return "{\"watch\":\"" + key + "\"," + json.Substring(1);
        }

        /// <summary>What was written since the last look, as the page's JSON. Null = that watch has ended: the password is needed again.</summary>
        public static string Since(string key, DateTime now)
        {
            Watch w;
            lock (sync) { Forget(now); if (string.IsNullOrEmpty(key) || !watches.TryGetValue(key, out w)) return null; }
            try { return VaultActions.ActivityJson(Tail(w.Ticket)); }
            catch (HelperUnavailable) { return VaultActions.ActivityJson(new string[0]); }     // busy for a moment: ask again
            catch (Exception ex) { Diag.Note("ActivityWatch", ex); lock (sync) watches.Remove(key); return null; }
        }

        /// <summary>The lines that came after <paramref name="last"/> (null = there was nothing yet, so all of them).</summary>
        internal static List<string> After(List<string> lines, string last)
        {
            if (last == null) return new List<string>(lines);
            int i = lines.LastIndexOf(last);
            return i < 0 ? new List<string>() : lines.GetRange(i + 1, lines.Count - i - 1);
        }

        internal static string NewKey()
        {
            byte[] b = new byte[16];
            using (RandomNumberGenerator r = RandomNumberGenerator.Create()) r.GetBytes(b);
            return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
        }

        private static void Forget(DateTime now)
        {
            List<string> old = new List<string>();
            foreach (KeyValuePair<string, Watch> kv in watches) if (now > kv.Value.Until) old.Add(kv.Key);
            foreach (string k in old) watches.Remove(k);
        }
    }
}
