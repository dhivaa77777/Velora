// Velora - TaskbarId.cs (5.1): Velora's own place on the taskbar. Owner, 8 Dec 2026: "whenever this app is running in the
// taskbar it shows the icon powershell - why is it not showing the Velora logo?"
// Why it happened: Velora runs inside powershell.exe (compiled in memory, no .exe of its own). Windows groups taskbar
// buttons by an "AppUserModelID"; a program that sets none is grouped as powershell.exe and shown with PowerShell's icon,
// even though every Velora window already carried the Velora logo (Theme.WindowIcon).
// The fix (Windows' documented way, no file written, no setting changed):
//   1. the agent process says "I am Velora" (SetCurrentProcessExplicitAppUserModelID) before any window opens;
//   2. every Velora window carries the same id plus the Velora logo, the name "Velora" and how to start it again
//      (System.AppUserModel.Relaunch*), so the taskbar button, its jump menu and a pinned button all show Velora.
// Security: only the taskbar's look changes. Nothing is sent anywhere; the relaunch command is the same one the Start menu
// shortcut uses (the installed Velora.ps1, started hidden). Never throws: if Windows refuses, the window simply opens as before.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SecureFolder
{
    internal static class TaskbarId
    {
        /// <summary>Velora's taskbar identity (the same on every Velora window).</summary>
        public const string Id = "Velora.App";

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);
        [DllImport("shell32.dll")] private static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
        [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant pv);

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct PropKey { public Guid Fmt; public int Pid; public PropKey(Guid f, int p) { Fmt = f; Pid = p; } }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropVariant { public ushort Vt; public ushort R1, R2, R3; public IntPtr P; public IntPtr P2; }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int GetAt(uint index, out PropKey key);
            [PreserveSig] int GetValue(ref PropKey key, out PropVariant pv);
            [PreserveSig] int SetValue(ref PropKey key, ref PropVariant pv);
            [PreserveSig] int Commit();
        }

        private static readonly Guid AppUserModel = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");
        private static PropKey Key(int pid) { return new PropKey(AppUserModel, pid); }   // 2 RelaunchCommand, 3 RelaunchIconResource, 4 RelaunchDisplayNameResource, 5 ID

        /// <summary>Called once in the agent, before any window: the whole process is Velora on the taskbar.</summary>
        public static void ForProcess()
        {
            try { SetCurrentProcessExplicitAppUserModelID(Id); }
            catch (Exception ex) { Program.Trace("taskbar: no own identity (" + ex.Message + ")"); }
        }

        /// <summary>The Velora logo file (the installed brand icon), or null in a copy without it.</summary>
        public static string IconFile
        {
            get { string p = Path.Combine(Path.Combine(Program.AppRoot, "brand"), "velora.ico"); return File.Exists(p) ? p : null; }
        }

        /// <summary>How Windows starts Velora again from a pinned button (the Start menu shortcut's command).</summary>
        public static string RelaunchCommand
        {
            get
            {
                string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                return "\"" + Path.Combine(win, @"System32\conhost.exe") + "\" --headless \"" + Path.Combine(win, @"System32\WindowsPowerShell\v1.0\powershell.exe")
                    + "\" -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + Path.Combine(Program.AppRoot, "Velora.ps1") + "\"";
            }
        }

        /// <summary>Gives one window Velora's taskbar identity and logo. Never throws.</summary>
        public static void ForWindow(Form f)
        {
            if (f == null) return;
            try
            {
                Guid iid = typeof(IPropertyStore).GUID;
                IPropertyStore store;
                if (SHGetPropertyStoreForWindow(f.Handle, ref iid, out store) != 0 || store == null) return;
                try
                {
                    string icon = IconFile;
                    if (icon != null)
                    {
                        Set(store, 2, RelaunchCommand);
                        Set(store, 3, icon + ",0");
                        Set(store, 4, "Velora");
                    }
                    Set(store, 5, Id);
                    store.Commit();
                }
                finally { Marshal.ReleaseComObject(store); }
            }
            catch (Exception ex) { Program.Trace("taskbar: window identity not set (" + ex.Message + ")"); }
        }

        private static void Set(IPropertyStore store, int pid, string value)
        {
            PropKey k = Key(pid);
            PropVariant pv = new PropVariant { Vt = 31, P = Marshal.StringToCoTaskMemUni(value) };   // VT_LPWSTR
            try { store.SetValue(ref k, ref pv); }
            finally { PropVariantClear(ref pv); }
        }
    }
}
