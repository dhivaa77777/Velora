// SecureFolder - Service.cs
// The helper. Installed as a scheduled task that runs at boot as SYSTEM, so your everyday account
// cannot end it, read its settings, or change the vaults it owns. It:
//  * holds all passwords (as salted verifiers) and checks every password, with a persisted slowdown
//  * is the only thing that can open (unlock) a vault, and only with the folder's Open password
//  * watchdog: if the agent in your session stops answering (killed, crashed, you signed out), it locks
//    every folder within seconds and starts the agent again
//  * tamper check: every few seconds it verifies each vault's owner and "deny everyone" rule and repairs them
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    internal sealed partial class HelperService
    {
        private readonly object sync = new object();
        private Config cfg;
        private readonly Dictionary<FolderConfig, Vault> vaults = new Dictionary<FolderConfig, Vault>();
        private readonly HashSet<FolderConfig> unlocked = new HashSet<FolderConfig>();
        private readonly Dictionary<FolderConfig, long> tampered = new Dictionary<FolderConfig, long>();
        private DateTime lastPing = DateTime.MinValue, lastRestart = DateTime.MinValue;
        private string pingOwner;                    // 6.0: the account that last opened a folder (only its pings count)
        private bool broken, goneLogged;                     // broken = settings unreadable: safe mode, change nothing
        private readonly HashSet<FolderConfig> stopped = new HashSet<FolderConfig>();   // safety stop already logged
        private readonly Dictionary<FolderConfig, byte[]> deks = new Dictionary<FolderConfig, byte[]>();   // encryption keys of folders opened since start
        private static readonly bool TestMode = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SECUREFOLDER_PIPE")) && Config.TestOverridesAllowed;

        public int Run()
        {
            Privileges.Enable("SeTakeOwnershipPrivilege", "SeRestorePrivilege", "SeBackupPrivilege");
            Directory.CreateDirectory(Config.AppDir);
            try { cfg = Config.Load(); }
            catch (Exception ex)
            {
                // Never overwrite settings we cannot read: keep a copy and refuse all changes until fixed.
                broken = true;
                Log("SETTINGS UNREADABLE - safe mode, nothing will be changed: " + ex.Message);
                try { File.Copy(Config.ConfigPath, Config.ConfigPath + ".unreadable-" + DateTime.Now.ToString("yyyyMMddHHmmss"), true); } catch (System.Exception dx) { Diag.Note("Service", dx); }
                cfg = new Config();
            }
            if (!broken) MoveToVelora();
            foreach (FolderConfig f in cfg.Folders) Attach(f);
            Log("helper started (" + WindowsIdentity.GetCurrent().Name + "), " + cfg.Folders.Count + " folder(s)");

            // Velora 4.5.2: opening a big folder keeps several pool threads busy (items are restored in parallel); room is made
            // for the helper's other answers (PING, LIST...) so they never queue behind it for the pool's half-second growth steps.
            int minWorkers, minIo; ThreadPool.GetMinThreads(out minWorkers, out minIo);
            ThreadPool.SetMinThreads(Math.Max(minWorkers, 32), Math.Max(minIo, 16));

            Thread wd = new Thread(Watchdog); wd.IsBackground = true; wd.Start();

            while (true)
            {
                NamedPipeServerStream server = null;
                try
                {
                    server = new NamedPipeServerStream(Protocol.PipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte, PipeOptions.None, 8192, 8192, PipeSecurityFor());
                    server.WaitForConnection();
                    NamedPipeServerStream s = server;
                    server = null;
                    ThreadPool.QueueUserWorkItem(_ => Serve(s));
                }
                catch (Exception ex)
                {
                    Log("pipe error: " + ex.Message);
                    if (server != null) server.Dispose();
                    Thread.Sleep(500);
                }
            }
        }

        private static PipeSecurity PipeSecurityFor()
        {
            PipeSecurity ps = new PipeSecurity();
            ps.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
            // Ordinary accounts may talk to the helper but NOT create pipe instances, so nothing can pose as the helper.
            ps.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), ClientRights, AccessControlType.Allow));
            ps.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
            return ps;
        }

        /// <summary>Rights an ordinary account gets on the pipe (no CreateNewInstance).</summary>
        public const PipeAccessRights ClientRights = PipeAccessRights.ReadData | PipeAccessRights.WriteData | PipeAccessRights.ReadAttributes
            | PipeAccessRights.WriteAttributes | PipeAccessRights.ReadExtendedAttributes | PipeAccessRights.ReadPermissions | PipeAccessRights.Synchronize;

        private void Attach(FolderConfig f)
        {
            Vault v = new Vault(f.FolderPath);
            vaults[f] = v;
            if (!Directory.Exists(f.FolderPath)) return;
            if (string.IsNullOrEmpty(f.RootId))
            {
                // Settings from an older version: record the folder's identity now.
                try { f.RootId = v.CurrentId(); if (!broken) cfg.Save(); Log("recorded identity of " + f.FolderPath); }
                catch (Exception ex) { Log("could not record identity of " + f.FolderPath + ": " + ex.Message); }
            }
            v.ExpectedId = f.RootId;
            if (f.IndexKey == null) { f.IndexKey = Crypto.RandomBytes(32); if (!broken) cfg.Save(); }
            v.IndexKey = f.IndexKey;
            try { AfterLock(f, v, v.Lock()); } catch (Exception ex) { Log("initial lock failed for " + f.FolderPath + ": " + ex.Message); }
        }

        /// <summary>After every lock: hide the folder (if chosen) and start securing its contents in the background.</summary>
        private void AfterLock(FolderConfig f, Vault v, LockResult r)
        {
            if (f.HideLocked && r.Complete && !f.HiddenByUs)
            {
                try { v.SetHidden(true); f.HiddenByUs = true; if (!broken) cfg.Save(); } catch (System.Exception dx) { Diag.Note("Service", dx); }
            }
            byte[] dek = null;
            if (f.Encrypted) deks.TryGetValue(f, out dek);
            if (f.Hardened || dek != null) v.StartSecuring(f.Hardened, dek);
        }

    }

    /// <summary>Enables token privileges SYSTEM holds but does not switch on by default.</summary>
    internal static class Privileges
    {
        [StructLayout(LayoutKind.Sequential)] private struct LUID { public uint Low; public int High; }
        [StructLayout(LayoutKind.Sequential)] private struct TOKEN_PRIVILEGES { public int Count; public LUID Luid; public int Attributes; }
        [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr h, int access, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool LookupPrivilegeValue(string sys, string name, out LUID luid);
        [DllImport("advapi32.dll", SetLastError = true)] private static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TOKEN_PRIVILEGES p, int len, IntPtr prev, IntPtr retLen);
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);

        public static void Enable(params string[] names)
        {
            IntPtr token;
            if (!OpenProcessToken(GetCurrentProcess(), 0x0020 | 0x0008, out token)) return;   // ADJUST_PRIVILEGES | QUERY
            try
            {
                foreach (string n in names)
                {
                    TOKEN_PRIVILEGES tp = new TOKEN_PRIVILEGES();
                    tp.Count = 1; tp.Attributes = 2;   // SE_PRIVILEGE_ENABLED
                    if (LookupPrivilegeValue(null, n, out tp.Luid)) AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
                }
            }
            finally { CloseHandle(token); }
        }
    }
}
