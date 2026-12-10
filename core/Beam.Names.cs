// Velora 6.3 - Beam.Names.cs: what a file may be CALLED when it arrives by Beam.
// The name always comes from the other device, so it is never trusted: it is cleaned here, on the laptop, whatever the page did.
//   * only the last part counts: "..\..\x.txt", "C:\x.txt", "/etc/passwd" -> "x.txt", "passwd"
//   * characters Windows forbids (< > : " / \ | ? * and control characters) become "_" ("a.txt:evil" can never name a hidden data stream)
//   * look-alike tricks are removed: the right-to-left override (invoice[RLO]fdp.exe shows as invoiceexe.pdf), zero-width and other format characters
//   * trailing dots and spaces go (Windows would drop them silently and "a.exe." would still run as a.exe)
//   * Windows device names (CON, PRN, AUX, NUL, COM1-9, LPT1-9, with or without an extension) get a leading "_"
//   * at most 120 characters, the extension kept; an empty result becomes "file"
//   * a name that never overwrites: "photo.jpg" -> "photo (2).jpg"
//   * program files (.exe .bat .ps1 ...) are HELD ASIDE: they are put in "Held by Velora" and need an extra OK on the laptop
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SecureFolder
{
    internal static class BeamNames
    {
        public const string HeldFolder = "Held by Velora";
        public const string PartFolder = ".beam-incoming";

        private static readonly HashSet<string> Reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM\u00b9", "COM\u00b2", "COM\u00b3",
            "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT\u00b9", "LPT\u00b2", "LPT\u00b3"
        };

        // files that Windows (or a script host) can RUN, or that run something when opened. Held, not refused: the owner may really want one.
        private static readonly HashSet<string> Programs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".exe", ".com", ".scr", ".pif", ".msi", ".msp", ".msix", ".msixbundle", ".appx", ".appxbundle", ".bat", ".cmd", ".ps1", ".psm1", ".psd1", ".ps1xml", ".psc1",
            ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".hta", ".jar", ".lnk", ".url", ".scf", ".reg", ".inf", ".cpl", ".msc", ".dll", ".sys", ".ocx", ".drv",
            ".gadget", ".application", ".appref-ms", ".chm", ".iso", ".img", ".vhd", ".vhdx", ".diagcab", ".settingcontent-ms", ".library-ms", ".searchconnector-ms", ".theme", ".themepack",
            ".docm", ".xlsm", ".pptm", ".dotm", ".xlam", ".ppam", ".sldm", ".xll", ".wll", ".rdp", ".sh", ".py", ".pyw"
        };

        /// <summary>True when the (cleaned) name is a program or script, so Beam holds it aside until the owner says OK on the laptop.</summary>
        public static bool IsProgram(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string ext = Path.GetExtension(name);
            if (ext.Length > 0 && Programs.Contains(ext)) return true;
            // "report.pdf.exe": the LAST extension decides (above); a double extension whose first part looks harmless is no reason to relax anything.
            return false;
        }

        /// <summary>A safe file name from whatever the other side sent. Never empty, never a path, never a Windows device name.</summary>
        public static string Clean(string raw)
        {
            if (raw == null) raw = "";
            // only the last part of anything that looks like a path (both kinds of slash)
            int cut = Math.Max(raw.LastIndexOf('/'), raw.LastIndexOf('\\'));
            if (cut >= 0) raw = raw.Substring(cut + 1);
            try { raw = raw.Normalize(NormalizationForm.FormC); } catch (ArgumentException) { /* broken surrogates: handled below */ }
            StringBuilder sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 < raw.Length && char.IsLowSurrogate(raw[i + 1])) { sb.Append(c).Append(raw[i + 1]); i++; }
                    else sb.Append('_');                                   // a lone surrogate is not a valid file name character
                    continue;
                }
                if (char.IsLowSurrogate(c)) { sb.Append('_'); continue; }
                if (c < 32 || c == 127 || "<>:\"/\\|?*".IndexOf(c) >= 0) { sb.Append('_'); continue; }
                UnicodeCategory cat = char.GetUnicodeCategory(c);
                if (cat == UnicodeCategory.Format || cat == UnicodeCategory.Control || cat == UnicodeCategory.LineSeparator || cat == UnicodeCategory.ParagraphSeparator) continue;   // RLO, zero-width, BOM...
                sb.Append(c);
            }
            string name = sb.ToString().Trim().TrimEnd('.', ' ');
            name = name.TrimStart(' ');
            if (name == "." || name == "..") name = "";
            string ext = Path.GetExtension(name);
            string stem = ext.Length > 0 ? name.Substring(0, name.Length - ext.Length) : name;
            stem = stem.TrimEnd('.', ' ');
            // a Windows device name, with or without an extension ("nul.txt" is still the NUL device for old programs)
            string probe = stem;
            int dot = probe.IndexOf('.');
            if (dot > 0) probe = probe.Substring(0, dot);
            if (Reserved.Contains(probe.TrimEnd(' '))) stem = "_" + stem;
            // long names: keep the start and the extension
            const int Max = 120;
            if (stem.Length + ext.Length > Max)
            {
                if (ext.Length > 20) ext = ext.Substring(0, 20);
                int keep = Math.Max(8, Max - ext.Length);
                stem = stem.Substring(0, Math.Min(stem.Length, keep));
                if (stem.Length > 0 && char.IsHighSurrogate(stem[stem.Length - 1])) stem = stem.Substring(0, stem.Length - 1);
                stem = stem.TrimEnd('.', ' ');
            }
            name = stem + ext;
            if (name.Length == 0) name = "file";
            return name;
        }

        /// <summary>The full path for <paramref name="name"/> in <paramref name="dir"/> that does not exist yet: "a.jpg", "a (2).jpg", "a (3).jpg" ...</summary>
        public static string Unique(string dir, string name)
        {
            string path = Path.Combine(dir, name);
            if (!File.Exists(path) && !Directory.Exists(path)) return path;
            string ext = Path.GetExtension(name), stem = ext.Length > 0 ? name.Substring(0, name.Length - ext.Length) : name;
            for (int n = 2; n < 100000; n++)
            {
                path = Path.Combine(dir, stem + " (" + n + ")" + ext);
                if (!File.Exists(path) && !Directory.Exists(path)) return path;
            }
            throw new IOException("Too many files with that name.");
        }

        /// <summary>The next name after a clash, used when two files race for the same one: "a.jpg" + 2 -> "a (2).jpg".</summary>
        public static string Numbered(string name, int n)
        {
            string ext = Path.GetExtension(name), stem = ext.Length > 0 ? name.Substring(0, name.Length - ext.Length) : name;
            return stem + " (" + n + ")" + ext;
        }
    }
}
