// Velora 7.6.3 - Library.BookSong.cs: SAVED STORY SOUNDTRACKS. A person's own Memory Book (js/gallery/book.js) can remember one song
// from "My songs" (Music.cs) as its soundtrack, so it plays the same one each time that book is opened. Lives in the folder's
// .velora\booksong.txt - one line
//   museName <TAB> trackId
// written the same crash-safe way as marks.txt, never next to an original, removed with .velora when protection is removed.
// The "everyone" random book has no stable identity (a fresh shuffle every open), so it is never given a saved song - only a
// named person's own book (#/gallery/book/<person>) is. A line that does not parse is skipped, never fatal.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SecureFolder
{
    internal sealed partial class LibraryStore
    {
        private Dictionary<string, string> bookSongs;               // museName -> trackId (16 hex chars; never empty - a cleared choice is just removed)
        private const int MaxBookSongs = 2000;
        private const int MaxMuseNameLen = 200;

        private void EnsureBookSongs()                              // inside sync
        {
            if (bookSongs != null) return;
            bookSongs = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!usable) return;
            try
            {
                string p = Path.Combine(dir, "booksong.txt");
                if (!File.Exists(p)) return;
                foreach (string l in File.ReadAllLines(p, Encoding.UTF8))
                {
                    string[] q = l.Split('\t');
                    if (q.Length != 2) continue;
                    string why; if (!BookSongOk(q[0], q[1], out why)) continue;
                    bookSongs[q[0]] = q[1];
                    if (bookSongs.Count >= MaxBookSongs) break;
                }
            }
            catch (Exception ex) { Program.Trace("booksong read: " + ex.Message); }
        }

        private static bool BookSongOk(string muse, string trackId, out string why)
        {
            why = "";
            if (string.IsNullOrEmpty(muse) || muse.Length > MaxMuseNameLen || muse.IndexOf('\t') >= 0 || muse.IndexOf('\n') >= 0 || muse.IndexOf('\r') >= 0) { why = "person"; return false; }
            if (trackId == null || trackId.Length != 16 || !IsHex(trackId)) { why = "song"; return false; }
            return true;
        }

        /// <summary>Sets (trackId given) or clears (trackId "") the saved soundtrack for one person's book. Returns false when refused.</summary>
        public bool SetBookSong(string muse, string trackId, out string why)
        {
            why = "";
            lock (sync)
            {
                EnsureBookSongs();
                if (string.IsNullOrEmpty(trackId))
                {
                    if (string.IsNullOrEmpty(muse) || muse.Length > MaxMuseNameLen) { why = "person"; return false; }
                    bookSongs.Remove(muse);
                }
                else
                {
                    if (!BookSongOk(muse, trackId, out why)) return false;
                    if (bookSongs.Count >= MaxBookSongs && !bookSongs.ContainsKey(muse)) { why = "full"; return false; }
                    bookSongs[muse] = trackId;
                }
                SaveBookSongs();
                return true;
            }
        }

        /// <summary>The saved soundtracks as JSON for /api/library: [["person","trackId"],...].</summary>
        public string BookSongsJson()
        {
            lock (sync)
            {
                EnsureBookSongs();
                StringBuilder sb = new StringBuilder("[");
                int n = 0;
                foreach (KeyValuePair<string, string> kv in bookSongs)
                {
                    if (n++ > 0) sb.Append(',');
                    sb.Append('[').Append(Http.Json(kv.Key)).Append(",\"").Append(kv.Value).Append("\"]");
                }
                return sb.Append(']').ToString();
            }
        }

        private void SaveBookSongs()                                 // inside sync
        {
            if (!usable) return;
            try
            {
                StringBuilder sb = new StringBuilder();
                foreach (KeyValuePair<string, string> kv in bookSongs) sb.Append(kv.Key).Append('\t').Append(kv.Value).Append('\n');
                WriteAtomic(Path.Combine(dir, "booksong.txt"), new UTF8Encoding(false).GetBytes(sb.ToString()));
            }
            catch (Exception ex) { Program.Trace("booksong write: " + ex.Message); }
        }
    }
}
