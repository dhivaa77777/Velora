// Velora 7.1.1 - tests/core/ArrivalLogTests.cs: Activity says what was put into an open folder, and only that (ArrivalLog.cs). Pure rules first, then a real
// watcher on a made-up folder under the test root.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using SecureFolder;

namespace VeloraTests
{
    public static class ArrivalLogTests
    {
        private const string R = @"D:\Sample\Open";
        private static readonly DateTime T = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        private static List<string> Settled(ArrivalLog a) { return a.Take(T.AddSeconds(120), false); }

        public static void Test_Arrivals_NewItemsAreListedOnceAfterAQuietMoment()
        {
            ArrivalLog a = new ArrivalLog(R);
            a.Created(R + @"\one.jpg", T); a.Created(R + @"\two.jpg", T.AddSeconds(1)); a.Created(R + @"\one.jpg", T.AddSeconds(1));
            Runner.Equal(0, a.Take(T.AddSeconds(3), false).Count, "still arriving: nothing is written yet");
            Runner.Equal(2, a.Take(T.AddSeconds(7), false).Count, "quiet for a moment: both, once each");
            Runner.Equal(0, a.Take(T.AddSeconds(60), false).Count, "written once only");
        }

        public static void Test_Copies_OnlyItemsFromTheOpenFolderCountAndOnce()
        {
            List<string> clip = new List<string> { R + @"\one.jpg", R + @"\Trip\two.jpg", R + @"\.velora\x", R + " (2)\\three.jpg", @"C:\Other\four.jpg" };
            Runner.Equal(2, CopyNote.Inside(R, clip).Count, "only what really is inside the folder");
            Runner.Equal(1, CopyNote.Inside(R + @"\", new List<string> { R }).Count, "copying the whole folder counts");
            CopyNote n = new CopyNote();
            Runner.True(n.Fresh(clip, false, T), "a copy");
            Runner.True(!n.Fresh(clip, false, T.AddSeconds(1)), "announced twice by Windows: written once");
            Runner.True(n.Fresh(clip, true, T.AddSeconds(2)), "now cut");
            Runner.True(n.Fresh(clip, true, T.AddSeconds(30)), "the same again later is a new one");
        }

        public static void Test_Arrivals_TempHiddenMovesAndSavesAreNotNewItems()
        {
            ArrivalLog a = new ArrivalLog(R);
            foreach (string p in new[] { @"\.velora\marks.txt", @"\film.mp4.crdownload", @"\~$report.docx", @"\x.tmp", @"\desktop.ini" }) a.Created(R + p, T);
            a.Deleted(R + @"\a\photo.jpg", T); a.Created(R + @"\b\photo.jpg", T.AddSeconds(1));                      // moved inside the folder
            a.Renamed(R + @"\old name.txt", R + @"\new name.txt", T);                                                  // an old file renamed
            a.Renamed(R + @"\doc.docx", R + @"\~wrl1.tmp", T); a.Renamed(R + @"\~wrd2.tmp", R + @"\doc.docx", T.AddSeconds(1));   // saved again
            Runner.Equal(0, Settled(a).Count, "none of these is an item the owner added");
        }

        public static void Test_Arrivals_DownloadsNewFoldersAndFoldersWithFiles()
        {
            ArrivalLog a = new ArrivalLog(R);
            a.Created(R + @"\film.mp4.crdownload", T); a.Renamed(R + @"\film.mp4.crdownload", R + @"\film.mp4", T.AddSeconds(2));
            a.Created(R + @"\New folder", T); a.Renamed(R + @"\New folder", R + @"\Trip", T.AddSeconds(2));
            a.Created(R + @"\Trip\1.jpg", T.AddSeconds(3));
            List<string> got = a.Take(T.AddSeconds(3), true);
            Runner.Equal(2, got.Count, "a finished download and the new folder (its files belong to the folder's line)");
            Runner.True(got.Contains(R + @"\film.mp4") && got.Contains(R + @"\Trip"), "under their real names");
        }

        public static void Test_Arrivals_ARealFolderIsWatched()
        {
            string root = Runner.NewFolder("arrivals");
            using (ArrivalLog a = new ArrivalLog(root))
            {
                Runner.True(a.Start(), "the folder is watched");
                File.WriteAllText(Path.Combine(root, "pasted.txt"), "x");
                List<string> got = new List<string>();
                for (int i = 0; i < 50 && got.Count == 0; i++) { Thread.Sleep(100); got = a.Take(DateTime.UtcNow.AddSeconds(60), false); }
                Runner.Equal(1, got.Count, "the file that was put in");
            }
            File.Delete(Path.Combine(root, "pasted.txt"));
        }
    }
}
