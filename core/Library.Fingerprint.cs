// SecureFolder - Library.Fingerprint.cs
// Part of class LibraryStore (split from Library.cs in 6.1, WP-57: the code is unchanged). Fingerprints: how a renamed or moved photo is
// recognised so that its details, screen copies, marks and heart follow it (6.1, WP-14).
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace SecureFolder
{
    internal sealed partial class LibraryStore
    {
        // ---------------- 6.1 (WP-14): fingerprints, so a renamed or moved photo is recognised ----------------
        // The copies, the marks and the hearts are keyed by a photo's PLACE (KeyOf). Moving or renaming a photo used to start it from nothing. Now the
        // index also keeps a short fingerprint of every photo (its size and the first and last 32 KB). When a photo shows up at a new place, and a photo
        // with the SAME size, time and fingerprint is no longer at its old place, the new one takes over the old one's details, copies, marks and
        // heart. A copy (the old photo is still there) is never treated as a move. The marks stay keyed by place - nothing about them changes.
        private Dictionary<string, List<string>> sig;                 // "size|mtime" -> places that have a fingerprint (inside sync)

        private void SigAdd(string rel, Entry e)                      // inside sync
        {
            if (sig == null || e.Fp == null || e.Fp.Length != 16) return;
            List<string> l; string k = e.Size + "|" + e.Mtime;
            if (!sig.TryGetValue(k, out l)) sig[k] = l = new List<string>();
            if (!l.Contains(rel)) l.Add(rel);
        }

        /// <summary>16 hex of SHA-1 over the size and the first and last 32 KB of the file (the whole file when it is small); null if it cannot be read.</summary>
        public static string Fingerprint(string path)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (SHA1 sha = SHA1.Create())
                {
                    long len = fs.Length; const int Part = 32768;
                    byte[] head = new byte[(int)Math.Min(len, Part)];
                    int got = 0; while (got < head.Length) { int n = fs.Read(head, got, head.Length - got); if (n <= 0) break; got += n; }
                    sha.TransformBlock(BitConverter.GetBytes(len), 0, 8, null, 0);
                    sha.TransformBlock(head, 0, got, null, 0);
                    if (len > Part)
                    {
                        long tail = Math.Min(Part, len - Part);
                        byte[] t = new byte[(int)tail];
                        fs.Position = len - tail;
                        int g2 = 0; while (g2 < t.Length) { int n = fs.Read(t, g2, t.Length - g2); if (n <= 0) break; g2 += n; }
                        sha.TransformBlock(t, 0, g2, null, 0);
                    }
                    sha.TransformFinalBlock(new byte[0], 0, 0);
                    return Http.Hex(sha.Hash).Substring(0, 16);
                }
            }
            catch (System.Exception dx) { Diag.Note("Library.Fingerprint", dx); return null; }
        }

        /// <summary>Remembers a photo's fingerprint (the photo itself is unchanged).</summary>
        public void SetFp(string rel, long size, long mtime, string fp)
        {
            if (fp == null || fp.Length != 16) return;
            lock (sync)
            {
                Entry e;
                if (!index.TryGetValue(rel, out e) || e.Size != size || e.Mtime != mtime || e.Fp == fp) return;
                e.Fp = fp; dirty = true; SigAdd(rel, e);
            }
        }

        /// <summary>A photo that has just turned up at <paramref name="newRel"/>: the facts of the photo that used to be somewhere else, if it is
        /// the same one (same size, time and fingerprint) and its old place is empty now. oldRel is that old place. Otherwise null.</summary>
        public Entry FindMoved(string newRel, string newPath, long size, long mtime, out string oldRel)
        {
            oldRel = null;
            List<string> cand;
            lock (sync)
            {
                if (sig == null) { sig = new Dictionary<string, List<string>>(StringComparer.Ordinal); foreach (KeyValuePair<string, Entry> kv in index) SigAdd(kv.Key, kv.Value); }
                List<string> l;
                if (!sig.TryGetValue(size + "|" + mtime, out l)) return null;
                cand = new List<string>(l);
            }
            string fp = null;
            foreach (string rel in cand)
            {
                if (string.Equals(rel, newRel, StringComparison.OrdinalIgnoreCase)) continue;
                try { if (File.Exists(Path.Combine(root, rel))) continue; } catch (System.Exception dx) { Diag.Note("Library.FindMoved", dx); continue; }   // still there: a copy, not a move
                Entry e; lock (sync) { if (!index.TryGetValue(rel, out e)) continue; }
                if (e.Fp == null || e.Fp.Length != 16) continue;
                if (fp == null) { fp = Fingerprint(newPath); if (fp == null) return null; }
                if (e.Fp == fp) { oldRel = rel; return e; }
            }
            return null;
        }

        /// <summary>The photo that was at <paramref name="oldRel"/> is now at <paramref name="newRel"/>: its screen copies, marks and heart follow it.</summary>
        public void Moved(string oldRel, string newRel, long mtime)
        {
            string ok = KeyOf(oldRel), nk = KeyOf(newRel);
            if (ok == nk) return;
            foreach (int px in new int[] { 480, 1000, 1800, 2560 })
            {
                byte[] b = ReadCopy(ok, px, mtime);
                if (b != null) WriteCopy(nk, px, mtime, b);
            }
            lock (sync)
            {
                MoveMarks(ok, nk);
                if (favs.Remove(ok)) { favs.Add(nk); SaveFavs(); }
                dirty = true;
            }
        }
    }
}
