// Velora - Service.Watch.cs (7.3.0): the helper's side of the Activity watcher (ActivityWatch.cs). After a log was read with the folder's
// Open password, the helper hands out a ticket that gives only the NEW lines of that one folder, for 10 minutes. It is kept in memory.
using System;
using System.Collections.Generic;
using System.IO;

namespace SecureFolder
{
    internal sealed partial class HelperService
    {
        private sealed class LogWatch { public string Folder, Last; public DateTime Until; public long Length = -1; }
        private readonly Dictionary<string, LogWatch> logWatches = new Dictionary<string, LogWatch>();

        /// <summary><paramref name="read"/> = the reply just given (integrity first). Returns the ticket.</summary>
        private string StartLogWatch(FolderConfig f, List<string> read)
        {
            string ticket = ActivityWatch.NewKey();
            lock (logSync)
            {
                List<string> old = new List<string>();
                foreach (KeyValuePair<string, LogWatch> kv in logWatches) if (DateTime.UtcNow > kv.Value.Until) old.Add(kv.Key);
                foreach (string k in old) logWatches.Remove(k);
                if (logWatches.Count >= ActivityWatch.Max) logWatches.Clear();
                LogWatch w = new LogWatch();
                w.Folder = f.FolderPath; w.Until = DateTime.UtcNow.AddMinutes(ActivityWatch.Minutes);
                w.Last = read.Count > 1 ? read[read.Count - 1] : null;
                logWatches[ticket] = w;
            }
            return ticket;
        }

        /// <summary>The lines written since the last look: integrity first, then oldest to newest. Empty = nothing new.</summary>
        private List<string> TailLog(string ticket)
        {
            lock (logSync)
            {
                LogWatch w;
                FolderConfig f = null;
                if (logWatches.TryGetValue(ticket, out w) && DateTime.UtcNow <= w.Until)
                    foreach (FolderConfig x in cfg.Folders) if (x.FolderPath.Equals(w.Folder, StringComparison.OrdinalIgnoreCase)) f = x;
                if (f == null) { logWatches.Remove(ticket); throw new HelperError("That watch has ended. Read the activity again."); }
                long length = File.Exists(LogPath) ? new FileInfo(LogPath).Length : 0;
                if (length == w.Length) return new List<string>();                     // nothing was written: the file is not read
                List<string> read = ReadActivity(f);
                List<string> mine = read.GetRange(1, read.Count - 1);
                List<string> fresh = ActivityWatch.After(mine, w.Last);
                w.Length = length;
                if (mine.Count > 0) w.Last = mine[mine.Count - 1];
                if (fresh.Count > 0) fresh.Insert(0, read[0]);
                return fresh;
            }
        }
    }
}
