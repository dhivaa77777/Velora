// SecureFolder - MuseDoor.Arrivals.cs
// Part of class MuseDoor (split from MuseDoor.cs for readability: the code is unchanged). 
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SecureFolder
{
    internal sealed partial class MuseDoor
    {
        // ---------------- photos added from the page ----------------
        /// <summary>The photo is back in the folder: add it to the gallery (caller holds scanLock).</summary>
        private bool Join(Arrival a)
        {
            List<Photo> one = new List<Photo>();
            Add(a.Path, a.Muse, one);
            int known;
            if (byPath.TryGetValue(a.Path, out known)) { a.Id = known; a.State = "in"; return false; }   // the folder watcher got it first
            if (one.Count != 1) { a.State = "rejected"; return false; }
            photos.Add(one[0]); a.Id = photos.Count - 1; a.State = "in"; byPath[a.Path] = a.Id; byKey[one[0].Key] = a.Id;
            return true;
        }
        /// <summary>True while the paste guard still has the file (it is being written, or set aside and moved back just now).</summary>
        private static bool Held(string path)
        {
            try { using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) { } return false; }
            catch { return true; }
        }

    }
}
