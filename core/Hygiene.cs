// SecureFolder - Hygiene.cs
//  * Idle detection for auto-lock (time since the last mouse/keyboard input).
//  * Removes the traces Windows keeps in "Recent files" / Quick Access for items inside a protected folder,
//    each time it locks.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace SecureFolder
{
    internal static class Idle
    {
        [StructLayout(LayoutKind.Sequential)] private struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LASTINPUTINFO p);

        public static TimeSpan Time
        {
            get
            {
                LASTINPUTINFO li = new LASTINPUTINFO();
                li.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
                if (!GetLastInputInfo(ref li)) return TimeSpan.Zero;
                return TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - li.dwTime));
            }
        }
    }

    /// <summary>Locks the Windows session - exactly what Win+L does.</summary>
    internal static class WindowsLock
    {
        [DllImport("user32.dll", SetLastError = true)] private static extern bool LockWorkStation();

        public static void Now(string reason)
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SECUREFOLDER_PIPE")))
            {
                Program.Trace("WOULD LOCK WINDOWS NOW (test mode): " + reason);   // never lock the PC during tests
                return;
            }
            LockWorkStation();
        }
    }

    internal static class RecentCleaner
    {
        /// <summary>Deletes Recent-items shortcuts that point inside <paramref name="root"/> (runs in the background).</summary>
        public static void CleanAsync(string root)
        {
            Thread t = new Thread(() =>
            {
                try
                {
                    string recent = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
                    if (string.IsNullOrEmpty(recent) || !Directory.Exists(recent)) return;
                    dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                    foreach (string lnk in Directory.GetFiles(recent, "*.lnk"))
                    {
                        try
                        {
                            string target = shell.CreateShortcut(lnk).TargetPath;
                            if (ExplorerMonitor.IsInside(target, root)) File.Delete(lnk);
                        }
                        catch (System.Exception dx) { Diag.Note("Hygiene", dx); }
                    }
                }
                catch (System.Exception dx) { Diag.Note("Hygiene", dx); }
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }
    }
}
