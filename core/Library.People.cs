// Velora 7.0.0 - Library.People.cs: the people-info table of a folder (PeopleInfo.cs) is one small text file inside the folder's .velora,
// written the same crash-safe way as favs.txt and marks.txt: a temporary file, then one swap. Only inside .velora, never next to an original.
using System;
using System.IO;
using System.Text;

namespace SecureFolder
{
    internal sealed partial class LibraryStore
    {
        /// <summary>The text of .velora\people.txt ("" when there is none yet or it cannot be read).</summary>
        public string PeopleRead()
        {
            lock (sync)
            {
                if (!usable) return "";
                try
                {
                    string p = Path.Combine(dir, "people.txt");
                    return File.Exists(p) ? File.ReadAllText(p, Encoding.UTF8) : "";
                }
                catch (Exception ex) { Program.Trace("people read: " + ex.Message); return ""; }
            }
        }

        /// <summary>Saves the table. False when .velora cannot be used (the page then says so).</summary>
        public bool PeopleWrite(string text)
        {
            lock (sync)
            {
                if (!usable) return false;
                try { WriteAtomic(Path.Combine(dir, "people.txt"), new UTF8Encoding(false).GetBytes(text ?? "")); return true; }
                catch (Exception ex) { Program.Trace("people write: " + ex.Message); return false; }
            }
        }
    }
}
