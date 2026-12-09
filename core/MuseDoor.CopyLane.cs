// Velora - MuseDoor.CopyLane.cs (5.0 Copy Lane)
// Part of class MuseDoor. How the screen-sized copies (t 480 / g 1000 / m 1800 / l 2560) are made and shared:
//   1. memory      the last 256 MB of copies (CacheCap), least recently used out first
//   2. cache.pack  copies made on an earlier visit, while the photo is unchanged (size cap: see Library.cs, 5.0)
//   3. make it     decode + shrink + a fresh JPEG (Shrink in MuseDoor.Images.cs), at most (cores - 1) at a time
// 5.0 adds:
//   * ONE make per copy: when several pages / tiles / phones ask for the same copy at the same moment, the first one
//     makes it and the others wait for that result (before: each made its own, the same work two or three times)
//   * page requests first: the background warm-up yields while any page waits (as in 4.x), and it never tidies the
//     pack while a page waits
//   * no extra pre-making on disk: the phone / browser asks for the likely-next photos itself (Image Hub 'next' lane),
//     so only copies someone will see are made (owner decision Q2: fewer private copies on disk)
// SECURITY: unchanged from 4.x - copies are fresh JPEGs (no EXIF / location / camera data), kept only in memory and in
// the folder's own .velora pack (inside the protected folder, locked with it); nothing is made after the door closes.
using System;
using System.Collections.Generic;
using System.Threading;

namespace SecureFolder
{
    internal sealed partial class MuseDoor
    {
        private int foreground;                                            // photo requests from a page being answered right now
        private sealed class Making { public readonly ManualResetEvent Done = new ManualResetEvent(false); public byte[] Data; }
        private readonly Dictionary<string, Making> making = new Dictionary<string, Making>(StringComparer.Ordinal);   // inside cacheLock
        private long laneMade, laneShared, laneMemory, lanePack;           // counters (diagnostics and tests)

        /// <summary>Copy Lane counters: made / shared (waited for another request's work) / from memory / from the pack.</summary>
        internal long[] LaneStats { get { return new[] { Interlocked.Read(ref laneMade), Interlocked.Read(ref laneShared), Interlocked.Read(ref laneMemory), Interlocked.Read(ref lanePack) }; } }

        /// <summary>Velora: what a page is waiting for comes first; the background warm-up pauses while any page request runs.</summary>
        private byte[] Copy(int id, Photo p, int px, out string type, bool background = false)
        {
            if (background) { type = "image/jpeg"; return CopyNow(id, p, px, out type); }
            Interlocked.Increment(ref foreground);
            try { return CopyNow(id, p, px, out type); }
            finally { Interlocked.Decrement(ref foreground); }
        }

        /// <summary>True while a page is waiting for a photo (the warm-up then waits).</summary>
        private bool PageWaiting { get { return Interlocked.CompareExchange(ref foreground, 0, 0) > 0; } }

        private byte[] CopyNow(int id, Photo p, int px, out string type)
        {
            type = "image/jpeg";
            // 5.1.1: by the photo's own code and time, not its place in the list - a re-read of the folder (a subfolder
            // ticked or unticked in Settings > Gallery folders) changes the places, and a place could then show another photo
            string ck = p.Key + ":" + px + ":" + p.Mtime;
            Making m; bool mine;
            lock (cacheLock)
            {
                byte[] hit;
                if (cache.TryGetValue(ck, out hit)) { cacheOrder.Remove(ck); cacheOrder.AddLast(ck); Interlocked.Increment(ref laneMemory); return hit; }
                if (closed) return null;
                mine = !making.TryGetValue(ck, out m);
                if (mine) { m = new Making(); making[ck] = m; }
            }
            if (!mine)
            {
                // another request is making this very copy: wait for it (at most 30 s), then use its result
                Interlocked.Increment(ref laneShared);
                return m.Done.WaitOne(30000) && !closed ? m.Data : null;
            }
            try
            {
                byte[] data = store != null ? store.ReadCopy(p.Key, px, p.Mtime) : null;   // made on an earlier visit, photo unchanged
                if (data != null) { Interlocked.Increment(ref lanePack); Remember(ck, data); m.Data = data; return data; }
                encoders.WaitOne();
                try
                {
                    if (closed) return null;
                    data = Shrink(p, px);
                }
                catch (Exception ex) { Program.Trace("muse copy failed: " + ex.Message); return null; }
                finally { encoders.Release(); }
                if (data == null) return null;
                Interlocked.Increment(ref laneMade);
                if (store != null && !closed) store.WriteCopy(p.Key, px, p.Mtime, data);
                Remember(ck, data);
                m.Data = data;
                return data;
            }
            finally
            {
                lock (cacheLock) making.Remove(ck);
                m.Done.Set();
            }
        }

        private void Remember(string ck, byte[] data)
        {
            lock (cacheLock)
            {
                if (closed) return;
                if (!cache.ContainsKey(ck))
                {
                    cache[ck] = data; cacheOrder.AddLast(ck); cacheBytes += data.Length;
                    while (cacheBytes > CacheCap && cacheOrder.Count > 0)
                    {
                        string old = cacheOrder.First.Value; cacheOrder.RemoveFirst();
                        cacheBytes -= cache[old].Length; cache.Remove(old);
                    }
                }
            }
        }
    }
}
