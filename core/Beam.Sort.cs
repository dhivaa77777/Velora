// Velora 7.3 - Beam.Sort.cs: a file that arrives by Beam goes to a folder of its KIND inside the Inbox.
//   * a folder the owner already has for that kind ("Video" or "Videos", "Pictures", "PDF" ...) is used; otherwise "Beam_<kind>" is made
//   * the kind comes from the ending of the (already cleaned) name; an ending Velora does not know stays in the Inbox itself
//   * a link to somewhere else, or a folder touching a protected folder, is never written into (the Inbox itself is used)
using System;
using System.Collections.Generic;
using System.IO;

namespace SecureFolder
{
    internal static class BeamSort
    {
        // the kind | its endings | names the owner may already have for it
        private static readonly string[][] Kinds =
        {
            new string[] { "Video", ".mp4 .mkv .mov .avi .wmv .webm .m4v .flv .3gp .mpg .mpeg .mts .m2ts", "Video|Videos" },
            new string[] { "Images", ".jpg .jpeg .png .gif .bmp .webp .heic .heif .tif .tiff .svg .avif .ico .dng .raw .cr2 .cr3 .nef .arw .psd", "Images|Image|Pictures|Picture|Photos" },
            new string[] { "Audio", ".mp3 .m4a .aac .wav .flac .ogg .opus .wma .amr .mid", "Audio|Music|Songs" },
            new string[] { "PDF", ".pdf", "PDF|PDFs" },
            new string[] { "Word", ".doc .docx .dotx .rtf .odt", "Word|Word Documents" },
            new string[] { "Excel", ".xls .xlsx .xlsb .xltx .csv .ods", "Excel|Spreadsheets" },
            new string[] { "PowerPoint", ".ppt .pptx .pps .ppsx .odp", "PowerPoint|Presentations|Slides" },
            new string[] { "Markdown", ".md .markdown", "Markdown|MD" },
            new string[] { "Text", ".txt .log", "Text" },
            new string[] { "ZIP", ".zip .rar .7z .tar .gz .tgz .bz2 .xz", "ZIP|Zips|Archives" },
            new string[] { "APK", ".apk .apks .xapk", "APK|APKs" },
            new string[] { "Books", ".epub .mobi .azw3", "Books|Ebooks" }
        };

        private static string[] Row(string name)
        {
            string ext = string.IsNullOrEmpty(name) ? "" : Path.GetExtension(name).ToLowerInvariant();
            if (ext.Length == 0) return null;
            foreach (string[] k in Kinds) if ((" " + k[1] + " ").IndexOf(" " + ext + " ", StringComparison.Ordinal) >= 0) return k;
            return null;
        }

        /// <summary>"Video", "Images" ... or "" for an ending Velora does not know.</summary>
        public static string Kind(string name) { string[] k = Row(name); return k == null ? "" : k[0]; }

        /// <summary>The folder names a file of this name may go to, the owner's own names first and "Beam_kind" last. Empty for an unknown kind.</summary>
        public static List<string> Names(string name)
        {
            List<string> list = new List<string>();
            string[] k = Row(name);
            if (k == null) return list;
            list.AddRange(k[2].Split('|'));
            list.Add("Beam_" + k[0]);
            return list;
        }
    }

    internal sealed partial class BeamEngine
    {
        /// <summary>Where a file of this name is saved: see the top of this file.</summary>
        private string FolderFor(string inbox, string name)
        {
            List<string> names = BeamSort.Names(name);
            if (names.Count == 0) return inbox;
            foreach (string folder in names)
            {
                string d = Path.Combine(inbox, folder);
                if (Directory.Exists(d) && UsableFolder(d)) return d;
            }
            string made = Path.Combine(inbox, names[names.Count - 1]);
            try { if (!Directory.Exists(made) && !File.Exists(made)) Directory.CreateDirectory(made); }
            catch (System.Exception dx) { Diag.Note("Beam", dx); }
            return Directory.Exists(made) && UsableFolder(made) ? made : inbox;
        }

        private bool UsableFolder(string dir)
        {
            try { return (new DirectoryInfo(dir).Attributes & FileAttributes.ReparsePoint) == 0 && TouchesProtected(dir) == null; }
            catch (System.Exception dx) { Diag.Note("Beam", dx); return false; }
        }
    }
}
