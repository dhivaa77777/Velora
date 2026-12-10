// SecureFolder - Program.cs
// Entry point, called by SecureFolder.ps1 after it compiles these sources in memory.
//   --service   the SYSTEM helper (scheduled task "\SecureFolder\Helper", runs at boot)
//   --agent     the part in your session (scheduled task "\SecureFolder\Agent", runs at sign-in)
//   (no args)   opens Settings (starts the agent first if it is not running)
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SecureFolder
{
    public static class Program
    {
        private static string TestSuffix
        {
            get { string p = Environment.GetEnvironmentVariable("SECUREFOLDER_PIPE"); return string.IsNullOrEmpty(p) ? "" : "." + p; }
        }
        public static string AgentMutexName { get { return @"Local\SecureFolder.Agent.v3" + TestSuffix; } }
        public static string SettingsEventName { get { return @"Local\SecureFolder.ShowSettings.v3" + TestSuffix; } }
        public static string AppRoot = "";

        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();

        public static int Run(string[] args, string launcherPath)
        {
            AppRoot = string.IsNullOrEmpty(launcherPath) ? "" : Path.GetDirectoryName(launcherPath);
            string mode = args != null && args.Length > 0 ? args[0].ToLowerInvariant() : "";
            AppDomain.CurrentDomain.UnhandledException += (s, e) => LogError(e.ExceptionObject as Exception);

            if (mode == "--service") return new HelperService().Run();
            if (mode == "--restore-all") return RestoreAll();

            if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
            {
                int code = 0;
                Thread t = new Thread(() => code = Run(args, launcherPath));
                t.SetApartmentState(ApartmentState.STA);
                t.Start(); t.Join();
                return code;
            }
            try { SetProcessDPIAware(); } catch (System.Exception dx) { Diag.Note("Program", dx); }
            try { Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); } catch (System.Exception dx) { Diag.Note("Program", dx); }
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => LogError(e.Exception);

            bool created;
            using (Mutex m = new Mutex(true, AgentMutexName, out created))
            {
                if (!created)
                {
                    // Already running: opening the app again shows Settings.
                    if (mode != "--agent")
                        try { using (EventWaitHandle ev = EventWaitHandle.OpenExisting(SettingsEventName)) ev.Set(); } catch (System.Exception dx) { Diag.Note("Program", dx); }
                    return 0;
                }
                TaskbarId.ForProcess();                                        // 5.1: Velora on the taskbar, not PowerShell
                Agent a = new Agent();
                if (mode != "--agent") a.OpenSettingsSoon();
                Application.Run(a);
                GC.KeepAlive(m);
            }
            return 0;
        }

        /// <summary>Used by the uninstaller (as administrator): puts every protected folder's items back.</summary>
        private static int RestoreAll()
        {
            // Preferred: the running helper (which owns the vaults) puts everything back itself.
            try
            {
                string[] notRestored = Helper.Call("RESTOREALL");
                foreach (string f in notRestored) Console.WriteLine("  FAILED: " + f);
                Console.WriteLine(notRestored.Length == 0 ? "  all protected folders restored" : "  some folders could not be restored");
                return notRestored.Length == 0 ? 0 : 1;
            }
            catch (HelperError e) { Console.WriteLine("  helper refused: " + e.Message); return 1; }
            catch (HelperUnavailable) { Console.WriteLine("  helper not running - restoring directly"); }
            // Fallback (helper not running): restore directly as administrator.
            Privileges.Enable("SeTakeOwnershipPrivilege", "SeRestorePrivilege", "SeBackupPrivilege");
            Config cfg;
            try { cfg = Config.Load(); } catch (Exception ex) { Console.WriteLine("Settings unreadable: " + ex.Message); return 1; }
            int failed = 0;
            foreach (FolderConfig f in cfg.Folders)
            {
                try
                {
                    if (!Directory.Exists(f.FolderPath)) { Console.WriteLine("  not found: " + f.FolderPath); continue; }
                    TakeVaultBack(Path.Combine(f.FolderPath, Vault.VaultName));
                    new Vault(f.FolderPath).Dissolve();
                    Console.WriteLine("  restored: " + f.FolderPath);
                }
                catch (Exception ex) { failed++; Console.WriteLine("  FAILED: " + f.FolderPath + " - " + ex.Message); }
            }
            return failed == 0 ? 0 : 1;
        }

        /// <summary>The vault is owned by SYSTEM; as administrator, take ownership so it can be opened and removed.</summary>
        private static void TakeVaultBack(string vault)
        {
            if (!Directory.Exists(vault)) return;
            System.Security.AccessControl.DirectorySecurity ds = new System.Security.AccessControl.DirectorySecurity();
            ds.SetOwner(System.Security.Principal.WindowsIdentity.GetCurrent().User);
            Directory.SetAccessControl(vault, ds);
        }

        public static string UserDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SecureFolder"); }
        }

        /// <summary>Diagnostic trace, written only in test mode (SECUREFOLDER_PIPE set).</summary>
        public static void Trace(string msg)
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SECUREFOLDER_PIPE"))) return;
            try { File.AppendAllText(Path.Combine(Config.AppDir, "trace.log"), DateTime.Now.ToString("HH:mm:ss.fff") + "  " + msg + Environment.NewLine); } catch (System.Exception dx) { Diag.Note("Program", dx); }
        }

        private static void LogError(Exception ex)
        {
            if (ex == null) return;
            try
            {
                Directory.CreateDirectory(UserDir);
                File.AppendAllText(Path.Combine(UserDir, "error.log"), DateTime.Now.ToString("s") + "  " + ex + Environment.NewLine);
            }
            catch (System.Exception dx) { Diag.Note("Program", dx); }
        }
    }
}
