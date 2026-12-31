// Velora - AtelierEngine.cs (7.2.0, owner): THE ATELIER ENGINE (engine side) - an artist draws one of your photos in front of
// you, pencil first, then paint. Its page side is app/js/atelier/ (plan.js looks at the photo and lays out every stroke,
// draw.js moves the pencil and brush with the graphics card, styles.js holds the paint styles).
//   Who gets it    a PC with a graphics card of its own, about 4 GB or more (never a chip built into the processor)
//   What it keeps  a video, only if asked, where you say: "Atelier videos" in an open protected folder (locks with it) or a folder you pick
// The gallery only lends it the photos of the open folder; MuseDoor.Atelier.cs is the door the video comes in by.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace SecureFolder
{
    internal static class AtelierEngine
    {
        /// <summary>A "4 GB" card reports a little less than 4096 MB.</summary>
        public const long CardMb = 3500;
        public const string VideoFolder = "Atelier videos";

        public static bool Can(List<GpuChip> chips)
        {
            if (chips == null) return false;
            foreach (GpuChip c in chips)
                if (c.Separate && c.OwnMb >= CardMb && !Regex.IsMatch(c.Name, "Radeon(\\(TM\\))? Graphics|UHD Graphics|Iris", RegexOptions.IgnoreCase)) return true;
            return false;
        }

        private static bool? available;
        /// <summary>Asked once: cards do not appear while Velora runs.</summary>
        public static bool Available { get { if (available == null) available = Can(GpuEngine.Chips()); return available.Value; } }

        // the paint styles of app/js/atelier/styles.js, as they appear in a video's name (nothing else from the page gets there)
        private static string StyleWord(string style)
        {
            switch (style)
            {
                case "oil": return " (Oil)";
                case "water": return " (Watercolour)";
                case "pastel": return " (Pastel)";
                case "impression": return " (Impressionist)";
                case "pencil": return " (Pencil)";
                case "charcoal": return " (Charcoal)";
                case "sumi": return " (Sumi-e)";
                case "lino": return " (Linocut)";
                default: return "";
            }
        }

        /// <summary>Is this a video Atelier can have made? (By what is in it, not by what it is called.)</summary>
        public static bool IsVideo(byte[] b, string ext)
        {
            if (b == null) return false;
            if (ext == "mp4") return b.Length > 12 && b[4] == 'f' && b[5] == 't' && b[6] == 'y' && b[7] == 'p';
            if (ext == "webm") return b.Length > 4 && b[0] == 0x1A && b[1] == 0x45 && b[2] == 0xDF && b[3] == 0xA3;
            return false;
        }

        /// <summary>Keeps the video in root\Atelier videos under a new name (never over a file). who: the person, already made safe for a file name.</summary>
        public static string Keep(string root, string who, string style, string ext, byte[] video)
        {
            if (!IsVideo(video, ext)) throw new InvalidDataException("That is not a video Atelier made.");
            string dir = Path.Combine(root, VideoFolder);
            Directory.CreateDirectory(dir);
            if (!PathCanon.IsInside(dir, root) || (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) throw new IOException("The folder is not a plain folder.");
            return Put(dir, who, style, ext, video);
        }

        /// <summary>A pasted path: "Copy as path" in Windows puts quotes around it.</summary>
        public static string CleanPath(string path) { return (path ?? "").Trim().Trim('"').Trim(); }

        /// <summary>7.5.0 (owner): may a video go into this folder of the user's own choosing? Null, or why not.</summary>
        public static string CheckOutside(string path)
        {
            path = CleanPath(path);
            if (path.Length < 3 || path.Length > 240 || !Regex.IsMatch(path, "^[A-Za-z]:\\\\")) return "Give the full path of a folder on this PC, such as D:\\Videos.";
            string full;
            try
            {
                full = Path.GetFullPath(path);
                if (new DriveInfo(Path.GetPathRoot(full)).DriveType == DriveType.Network) return "Choose a folder on this PC, not a network drive.";
            }
            catch (Exception) { return "That is not a folder on this PC."; }
            if (!Directory.Exists(full)) return "There is no folder at that path.";
            foreach (Environment.SpecialFolder own in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData })
            {
                string no = Environment.GetFolderPath(own);
                if (no.Length > 0 && PathCanon.IsInside(full, no)) return "Choose an ordinary folder, not one of Windows' own.";
            }
            return null;
        }

        /// <summary>Keeps the video straight in a folder CheckOutside has allowed.</summary>
        public static string KeepIn(string dir, string who, string style, string ext, byte[] video)
        {
            if (!IsVideo(video, ext)) throw new InvalidDataException("That is not a video Atelier made.");
            string why = CheckOutside(dir);
            if (why != null) throw new InvalidDataException(why);
            return Put(Path.GetFullPath(CleanPath(dir)), who, style, ext, video);
        }

        private static string Stem(string who, string style)
        {
            if (who.Length > 60) who = who.Substring(0, 60);
            return who + StyleWord(style) + " - " + DateTime.Now.ToString("dd-MM-yyyy HH.mm", CultureInfo.InvariantCulture);
        }

        /// <summary>7.6.0: what a video sent to a phone is called there (the same words as on this PC).</summary>
        public static string Name(string who, string style, string ext) { return Stem(who, style) + "." + ext; }

        private static string Put(string dir, string who, string style, string ext, byte[] video)
        {
            string stem = Stem(who, style), name = stem + "." + ext;
            for (int n = 2; File.Exists(Path.Combine(dir, name)) || Directory.Exists(Path.Combine(dir, name)); n++) name = stem + " (" + n + ")." + ext;
            using (FileStream fs = new FileStream(Path.Combine(dir, name), FileMode.CreateNew, FileAccess.Write, FileShare.None)) fs.Write(video, 0, video.Length);
            return name;
        }
    }
}
