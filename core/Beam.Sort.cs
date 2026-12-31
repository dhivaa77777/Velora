// Velora 7.3 - Beam.Sort.cs: a file that arrives by Beam goes to a folder of its KIND inside the Inbox.
//   * a folder the owner already has for that kind ("Video" or "Videos", "Pictures", "PDF" ...) is used; otherwise "Beam_<kind>" is made
//   * the kind comes from the ending of the (already cleaned) name; an ending Velora does not know stays in the Inbox itself
//   * a link to somewhere else, or a folder touching a protected folder, is never written into (the Inbox itself is used)
//
// 7.6.3 (Preserve Subfolders): when the OTHER device sent a file as part of a whole folder, it says which subfolder - a relative
// path such as "Trip/Day 1" - never trusted as is. SafeSegments (plain, no disk) turns it into a list of folder names that are
// safe to create, or null when any part of it cannot be trusted; SubfolderFor (BeamEngine, below) then builds and checks the
// real folder one level at a time, the same way UsableFolder already checks a kind folder (no link, never touching a protected
// folder) - and a file whose subfolder cannot be trusted simply falls back to being sorted by kind, exactly as it always was.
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

        /// <summary>Plain maths, no disk: the other device's raw subfolder ("Trip/Day 1", "Trip\Day 1") turned into a list of folder
        /// names that are safe to create, in order - or null when ANY part of it cannot be trusted, with no partial result.
        /// A "." or ".." segment (or one that is nothing but dots and spaces) is refused here, before BeamNames.Clean ever sees it -
        /// Clean turns "." or ".." into "" and then "" into "file", so left unchecked a ".." would silently become a real folder
        /// literally named "file" instead of being refused. A drive letter, an empty segment, and Beam's own reserved folder names
        /// (Held by Velora, .beam-incoming) are refused the same way, before cleaning.</summary>
        public static List<string> SafeSegments(string rel)
        {
            if (string.IsNullOrWhiteSpace(rel)) return null;
            string[] raw = rel.Replace('\\', '/').Split('/');
            if (raw.Length == 0 || raw.Length > BeamEngine.MaxRelDepth) return null;
            List<string> list = new List<string>(raw.Length);
            foreach (string seg0 in raw)
            {
                string seg = (seg0 ?? "").Trim();
                if (seg.Length == 0) return null;                                          // "//" or a leading/trailing slash
                if (seg.Trim('.', ' ').Length == 0) return null;                           // ".", "..", "...", or all spaces
                if (seg.Length >= 2 && seg[1] == ':') return null;                         // a drive letter ("C:...")
                if (string.Equals(seg, BeamNames.HeldFolder, StringComparison.OrdinalIgnoreCase)) return null;
                if (string.Equals(seg, BeamNames.PartFolder, StringComparison.OrdinalIgnoreCase)) return null;
                string cleaned = BeamNames.Clean(seg);
                if (cleaned.Length == 0) return null;
                list.Add(cleaned);
            }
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

        /// <summary>7.6.3 (Preserve Subfolders): the real folder for a file sent as part of a whole folder, built one level at a
        /// time under <paramref name="inbox"/> from BeamSort.SafeSegments(rel) - each new level is created only after the one
        /// above it was confirmed not a link and not touching a protected folder (UsableFolder), so a symlink planted partway
        /// through cannot be walked into. Returns null - never partly built, the caller falls back to sorting by kind - the
        /// moment anything about the path cannot be trusted or does not fit under Windows' path length limit.</summary>
        private string SubfolderFor(string inbox, string rel)
        {
            List<string> segs = BeamSort.SafeSegments(rel);
            if (segs == null) return null;
            string dir = inbox;
            foreach (string seg in segs)
            {
                string next;
                try { next = Path.Combine(dir, seg); } catch (System.Exception dx) { Diag.Note("Beam", dx); return null; }
                if (next.Length > MaxRelPath) return null;
                try
                {
                    if (!Directory.Exists(next))
                    {
                        if (File.Exists(next)) return null;                 // a file already has that name - never replace it with a folder
                        Directory.CreateDirectory(next);
                    }
                }
                catch (System.Exception dx) { Diag.Note("Beam", dx); return null; }
                if (!UsableFolder(next)) return null;
                dir = next;
            }
            return dir == inbox ? null : dir;
        }
    }
}
