// SecureFolder - Phone.Gate.cs
// Part of class PhoneAccess (split from Phone.cs in 6.1, WP-57: the code is unchanged). What keeps a phone door from being worn down:
//   * typing a folder's password on a paired phone: 3 wrong in a row pause that phone for 15 minutes, 6 tries a minute at most (4.4)
//   * the escalating lockout of an ADDRESS that keeps asking without a valid phone key (6.1, WP-17)
using System;
using System.Collections.Generic;

namespace SecureFolder
{
    internal sealed partial class PhoneAccess
    {
        // ---------------- typing a folder's password on a phone (4.4) ----------------
        private sealed class TypingState { public readonly List<DateTime> Recent = new List<DateTime>(); public int WrongInARow; public DateTime BlockedUntil; }
        private readonly Dictionary<string, TypingState> typing = new Dictionary<string, TypingState>();
        /// <summary>Wrong passwords in a row from one phone before it is paused, and for how long.</summary>
        public const int TypingWrongLimit = 3;
        public static readonly TimeSpan TypingPause = TimeSpan.FromMinutes(15);
        public const int TypingPerMinute = 6;

        /// <summary>True if this paired phone may type a folder's password on itself (off unless switched on, on the laptop).</summary>
        public bool CanType(string id) { lock (sync) { PhoneDevice d = devices.Find(x => x.Id == id); return d != null && d.CanType; } }

        /// <summary>Switches it on or off for one phone. False if there is no such phone. Switching off also forgets its try counts.</summary>
        public bool SetCanType(string id, bool on)
        {
            lock (sync)
            {
                PhoneDevice d = devices.Find(x => x.Id == id);
                if (d == null) return false;
                if (d.CanType != on) { d.CanType = on; SaveDevices(); }
                typing.Remove(id);
                return true;
            }
        }

        /// <summary>
        /// Called before every attempt: null = go ahead, otherwise why not. At most 6 attempts a minute per phone, and after
        /// 3 wrong passwords in a row the phone is paused for 15 minutes (the folder's own lockout - 3 wrong = locked 1 hour
        /// and Windows locked - applies on top, whoever typed them).
        /// </summary>
        public string TypingGate(string id)
        {
            lock (sync)
            {
                TypingState t; if (!typing.TryGetValue(id, out t)) { t = new TypingState(); typing[id] = t; }
                DateTime now = DateTime.UtcNow;
                if (t.BlockedUntil > now) return "Too many wrong passwords from this phone. It can try again at " + t.BlockedUntil.ToLocalTime().ToString("t") + ".";
                t.Recent.RemoveAll(x => now - x > TimeSpan.FromMinutes(1));
                if (t.Recent.Count >= TypingPerMinute) return "Too many tries in a minute. Wait a moment and try again.";
                t.Recent.Add(now);
                return null;
            }
        }

        /// <summary>After an attempt: right = the count of wrong ones in a row starts again; wrong = it grows (3 = paused 15 minutes).</summary>
        public void TypingResult(string id, bool right)
        {
            lock (sync)
            {
                TypingState t; if (!typing.TryGetValue(id, out t)) return;
                if (right) { t.WrongInARow = 0; return; }
                if (++t.WrongInARow >= TypingWrongLimit) { t.BlockedUntil = DateTime.UtcNow + TypingPause; t.WrongInARow = 0; }
            }
        }

        // ---- 6.1 (WP-17): escalating lockout of an ADDRESS that keeps asking without a valid phone key ----
        // A paired phone is never touched by this. An address that sends StrikeLimit or more requests inside a minute without a valid key (beyond
        // the app page and the pairing routes) is refused for 30 s, then 60 s, 2 min ... up to 15 min while it keeps doing it; one good request
        // from that address clears the record. The refusal happens before the encrypted handshake, so a flood costs the laptop almost nothing.
        // The first lockout of an address is written to the Activity log (no photo, no folder name - only that an address was paused).
        public const int StrikeLimit = 30;
        private sealed class Strike { public int Count, Level; public DateTime Start, Until; }
        private readonly Dictionary<string, Strike> strikes = new Dictionary<string, Strike>(StringComparer.Ordinal);
        [ThreadStatic] public static string RemoteNow;                 // the address of the phone connection this thread is serving
        /// <summary>Set by the agent: one short line for the Activity log when an address is paused.</summary>
        public Action<string> Note;

        public bool IsLockedOut(string addr)
        {
            if (string.IsNullOrEmpty(addr)) return false;
            lock (sync) { Strike s; return strikes.TryGetValue(addr, out s) && DateTime.UtcNow < s.Until; }
        }

        /// <summary>This connection's address asked for something it may not have (no valid key).</summary>
        public void NoteBad()
        {
            string addr = RemoteNow; if (string.IsNullOrEmpty(addr)) return;
            bool first = false;
            lock (sync)
            {
                Strike s;
                if (!strikes.TryGetValue(addr, out s))
                {
                    if (strikes.Count > 400) { foreach (string k in new List<string>(strikes.Keys)) if (DateTime.UtcNow > strikes[k].Until + TimeSpan.FromMinutes(30)) strikes.Remove(k); if (strikes.Count > 400) return; }
                    strikes[addr] = s = new Strike { Start = DateTime.UtcNow };
                }
                if (DateTime.UtcNow - s.Start > TimeSpan.FromMinutes(1)) { s.Start = DateTime.UtcNow; s.Count = 0; }
                if (++s.Count < StrikeLimit) return;
                s.Count = 0; s.Start = DateTime.UtcNow;
                double secs = Math.Min(900, 30 * Math.Pow(2, Math.Min(5, s.Level)));
                s.Until = DateTime.UtcNow.AddSeconds(secs); first = s.Level == 0; s.Level++;
            }
            Action<string> n = Note;
            if (first && n != null) { try { n("An address on the phone door was paused for 30 seconds: it kept asking without a paired phone's key. It is paused longer each time it continues."); } catch (System.Exception dx) { Diag.Note("Phone.Strike", dx); } }
        }

        /// <summary>A request with a valid key arrived from this connection's address: its record is cleared.</summary>
        public void NoteGood()
        {
            string addr = RemoteNow; if (string.IsNullOrEmpty(addr)) return;
            lock (sync) { if (strikes.Count > 0) strikes.Remove(addr); }
        }
    }
}
