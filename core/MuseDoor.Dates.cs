// Velora 6.1 - MuseDoor.Dates.cs: GET /api/datehints - the Date Detective's guesses (see DateHints.cs).
//   { total, untrusted, hints: [[photoKey, guessedDateMs, "name"|"near"], ...] }
// "untrusted" = photos whose date is only the file's date (no date inside the picture). File names are read on the laptop and
// never sent: the page gets keys, dates and the kind of clue. Nothing is written; a Contact Sheet photo is never included.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SecureFolder
{
    internal sealed partial class MuseDoor
    {
        private void DateHintsReply(Stream s, HttpReq r, bool keep)
        {
            List<DateHints.Item> items = new List<DateHints.Item>();
            int untrusted = 0;
            lock (scanLock)
            {
                foreach (Photo p in photos)
                {
                    if (p.Gone || SheetName.IsMatch(p.Muse ?? "")) continue;
                    long fileMs = (p.Mtime - 621355968000000000L) / TimeSpan.TicksPerMillisecond;
                    bool trusted = Math.Abs(p.Taken - fileMs) > 1000;
                    if (!trusted) untrusted++;
                    string name = ""; try { name = Path.GetFileNameWithoutExtension(p.Path ?? ""); } catch (System.Exception dx) { Diag.Note("MuseDoor.Dates", dx); }
                    items.Add(new DateHints.Item { Key = p.Key, Name = name, Taken = p.Taken, Trusted = trusted });
                }
            }
            long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
            List<DateHints.Hint> hints = DateHints.Infer(items, now);
            StringBuilder sb = new StringBuilder("{\"total\":" + items.Count + ",\"untrusted\":" + untrusted + ",\"hints\":[");
            for (int i = 0; i < hints.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("[\"").Append(hints[i].Key).Append("\",").Append(hints[i].Ms).Append(",\"").Append(hints[i].Source).Append("\"]");
            }
            JsonReply(s, r, 200, sb.Append("]}").ToString(), keep);
        }
    }
}
