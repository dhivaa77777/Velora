// Velora 6.0 - MuseDoor.Places.cs: GET /api/places - where photos were taken, from the position some photos carry in themselves (EXIF GPS).
//   { done, total, points: [[photoKey, latitude*10000, longitude*10000], ...] }   (4 decimals = about 11 metres)
// Read only when the Places page is opened (never while the gallery warms up), one photo at a time at low priority, only the
// picture's header is read, nothing is written anywhere: the positions live in memory until the door closes. A Contact Sheet
// photo is never read. No map is downloaded (the page draws its own board); no position ever leaves the laptop and the phones
// already paired with it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Media.Imaging;

namespace SecureFolder
{
    internal sealed partial class MuseDoor
    {
        private readonly Dictionary<string, int[]> places = new Dictionary<string, int[]>(StringComparer.Ordinal);   // key -> {lat, lon} (null = none)
        private readonly HashSet<string> placeDone = new HashSet<string>(StringComparer.Ordinal);
        private Thread placeWorker;
        private int placeTotal;
        private static readonly Regex SheetName = new Regex(@"^contact[ _-]*sheets?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private void PlacesReply(Stream s, HttpReq r, bool keep)
        {
            lock (places) { if (placeWorker == null) StartPlaces(); }
            StringBuilder sb = new StringBuilder();
            lock (places)
            {
                sb.Append("{\"done\":").Append(placeDone.Count).Append(",\"total\":").Append(placeTotal).Append(",\"points\":[");
                int n = 0;
                foreach (KeyValuePair<string, int[]> kv in places)
                {
                    if (kv.Value == null) continue;
                    if (n++ > 0) sb.Append(',');
                    sb.Append("[\"").Append(kv.Key).Append("\",").Append(kv.Value[0]).Append(',').Append(kv.Value[1]).Append(']');
                }
                sb.Append("]}");
            }
            JsonReply(s, r, 200, sb.ToString(), keep);
        }

        private void StartPlaces()                                  // inside lock (places)
        {
            List<Photo> todo = new List<Photo>();
            lock (scanLock) foreach (Photo p in photos) if (!p.Gone && !SheetName.IsMatch(p.Muse ?? "")) todo.Add(p);
            placeTotal = todo.Count;
            Thread t = new Thread(() =>
            {
                foreach (Photo p in todo)
                {
                    if (closed) return;
                    int[] pos = null;
                    try { pos = ReadPosition(p.Path); } catch (System.Exception dx) { Diag.Note("MuseDoor.Places", dx); }
                    lock (places) { places[p.Key] = pos; placeDone.Add(p.Key); }
                    Thread.Sleep(1);
                }
            });
            t.IsBackground = true; t.Name = "Places"; t.Priority = ThreadPriority.BelowNormal;
            placeWorker = t; t.Start();
        }

        private static double Dms(object v)
        {
            ulong[] a = v as ulong[];
            if (a == null || a.Length < 3) return double.NaN;
            double d = 0, div = 1;
            for (int i = 0; i < 3; i++)
            {
                uint num = (uint)(a[i] & 0xFFFFFFFFUL), den = (uint)(a[i] >> 32);
                if (den == 0) return double.NaN;
                d += ((double)num / den) / div; div *= 60;
            }
            return d;
        }

        internal static int[] ReadPosition(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                BitmapDecoder dec = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                BitmapMetadata m = dec.Frames[0].Metadata as BitmapMetadata;
                if (m == null || !m.ContainsQuery("/app1/ifd/gps/{ulong=2}") || !m.ContainsQuery("/app1/ifd/gps/{ulong=4}")) return null;
                double lat = Dms(m.GetQuery("/app1/ifd/gps/{ulong=2}")), lon = Dms(m.GetQuery("/app1/ifd/gps/{ulong=4}"));
                if (double.IsNaN(lat) || double.IsNaN(lon)) return null;
                object ns = m.ContainsQuery("/app1/ifd/gps/{ulong=1}") ? m.GetQuery("/app1/ifd/gps/{ulong=1}") : null;
                object ew = m.ContainsQuery("/app1/ifd/gps/{ulong=3}") ? m.GetQuery("/app1/ifd/gps/{ulong=3}") : null;
                if (ns != null && ns.ToString().StartsWith("S", StringComparison.OrdinalIgnoreCase)) lat = -lat;
                if (ew != null && ew.ToString().StartsWith("W", StringComparison.OrdinalIgnoreCase)) lon = -lon;
                if (lat < -90 || lat > 90 || lon < -180 || lon > 180 || (lat == 0 && lon == 0)) return null;
                return new int[] { (int)Math.Round(lat * 10000), (int)Math.Round(lon * 10000) };
            }
        }
    }
}
