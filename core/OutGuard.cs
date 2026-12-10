// SecureFolder - OutGuard.cs
// Catches items leaving a protected folder:
//  * ClipboardGuard - Copy / Cut / Ctrl+C / Ctrl+X on items inside a protected folder. The clipboard is
//    emptied immediately (so nothing can be pasted yet) and only restored after the Copy-out password.
//  * DropGuard      - drag-and-drop to another Explorer window/tab or to the Desktop. Every folder that an
//    Explorer tab is showing (plus the Desktop) is watched; a new arrival that came from a protected folder
//    needs the Copy-out password, otherwise it is deleted (copy) or moved back (move).
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SecureFolder
{
    internal sealed class ClipboardGuard : NativeWindow, IDisposable
    {
        [DllImport("user32.dll")] private static extern bool AddClipboardFormatListener(IntPtr h);
        [DllImport("user32.dll")] private static extern bool RemoveClipboardFormatListener(IntPtr h);
        private const int WM_CLIPBOARDUPDATE = 0x031D;

        /// <summary>Raised on the UI thread whenever the clipboard changes.</summary>
        public event Action Changed;
        private List<string> restored;
        private DateTime restoredAt;

        /// <summary>True if the clipboard holds exactly what SecureFolder itself just put back (after a correct password).</summary>
        public bool IsOwnRestore(List<string> files)
        {
            if (restored == null || DateTime.UtcNow - restoredAt > TimeSpan.FromSeconds(5) || files.Count != restored.Count) return false;
            for (int i = 0; i < files.Count; i++)
                if (!string.Equals(files[i], restored[i], StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        public ClipboardGuard()
        {
            CreateHandle(new CreateParams());
            AddClipboardFormatListener(Handle);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_CLIPBOARDUPDATE && Changed != null) Changed();
            base.WndProc(ref m);
        }

        /// <summary>Reads the file list on the clipboard. Returns null if there is none.</summary>
        public static List<string> ReadFiles(out bool cut)
        {
            cut = false;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    IDataObject d = Clipboard.GetDataObject();
                    if (d == null || !d.GetDataPresent(DataFormats.FileDrop)) return null;
                    string[] files = d.GetData(DataFormats.FileDrop) as string[];
                    MemoryStream effect = d.GetData("Preferred DropEffect") as MemoryStream;
                    if (effect != null && effect.Length >= 4)
                    {
                        byte[] b = new byte[4]; effect.Position = 0; effect.Read(b, 0, 4);
                        cut = (BitConverter.ToInt32(b, 0) & 2) != 0;
                    }
                    return files == null ? null : new List<string>(files);
                }
                catch (ExternalException) { Thread.Sleep(60); }   // another program has the clipboard open
            }
            return null;
        }

        public void Clear()
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try { Clipboard.Clear(); return; }
                catch (ExternalException) { Thread.Sleep(60); }
            }
        }

        public void Restore(List<string> files, bool cut)
        {
            DataObject d = new DataObject();
            StringCollection sc = new StringCollection();
            sc.AddRange(files.ToArray());
            d.SetFileDropList(sc);
            d.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(cut ? 2 : 5)));
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    restored = new List<string>(files); restoredAt = DateTime.UtcNow;
                    Clipboard.SetDataObject(d, true);
                    return;
                }
                catch (ExternalException) { Thread.Sleep(60); }
            }
        }

        public void Dispose()
        {
            try { RemoveClipboardFormatListener(Handle); } catch (System.Exception dx) { Diag.Note("OutGuard", dx); }
            DestroyHandle();
        }
    }


    internal static class Mover
    {
        /// <summary>Moves a file or folder back, across drives if needed.</summary>
        public static void MoveBack(string from, string to)
        {
            for (int i = 0; i < 60; i++)
            {
                try
                {
                    if (File.Exists(from)) { File.Move(from, to); return; }
                    if (Directory.Exists(from))
                    {
                        if (string.Equals(Path.GetPathRoot(from), Path.GetPathRoot(to), StringComparison.OrdinalIgnoreCase))
                            Directory.Move(from, to);
                        else { CopyDir(from, to); Remover.DeleteWithRetry(from, 30); }
                        return;
                    }
                    return;
                }
                catch { Thread.Sleep(1000); }   // still being written by Explorer
            }
        }

        private static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
        }
    }
}
