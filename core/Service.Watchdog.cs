// SecureFolder - Service.Watchdog.cs
// Part of class HelperService (split from Service.cs for readability: the code is unchanged). 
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
        // ---------------- watchdog + tamper check ----------------
        private void Watchdog()
        {
            while (true)
            {
                Thread.Sleep(2000);
                try
                {
                    DateTime now = DateTime.UtcNow;
                    bool agentGone = now - lastPing > TimeSpan.FromSeconds(8);
                    List<KeyValuePair<FolderConfig, Vault>> snapshot;
                    lock (sync)
                    {
                        if (agentGone && unlocked.Count > 0)
                        {
                            if (!goneLogged) { Log("agent stopped responding - locking all folders"); Activity(null, "All locked: app stopped", "The Velora app in your session stopped answering (closed, crashed or ended in Task Manager). The protected helper locked every open folder within seconds and restarted the app."); goneLogged = true; }
                            foreach (FolderConfig f in new List<FolderConfig>(unlocked)) { try { LockOne(f); } catch (System.Exception dx) { Diag.Note("Service.Watchdog", dx); } }
                        }
                        if (!agentGone) goneLogged = false;
                        snapshot = new List<KeyValuePair<FolderConfig, Vault>>(vaults);
                    }
                    // Velora 4.5.2: each folder is checked WITHOUT the helper's main lock. Checking used to wait, with that lock
                    // held, for a folder that was busy opening - and every other request (LIST, a second folder, the log) queued
                    // behind it for the whole opening. A busy folder is skipped (it sets its protection itself when it ends).
                    foreach (KeyValuePair<FolderConfig, Vault> kv in snapshot)
                    {
                        if (!Directory.Exists(kv.Key.FolderPath)) continue;
                        bool ok = kv.Value.VerifyIfIdle();
                        lock (sync)
                        {
                            if (!vaults.ContainsKey(kv.Key)) continue;                // removed meanwhile
                            if (!ok)
                            {
                                tampered[kv.Key] = now.Ticks;
                                if (kv.Value.SafetyStop != null)
                                {
                                    if (stopped.Add(kv.Key))
                                    {
                                        Log(kv.Value.SafetyStop + " - nothing was touched");
                                        Activity(kv.Key, "SAFETY STOP: folder replaced", kv.Value.SafetyStop + "\nThe protected folder (or its hidden vault) was moved, replaced or linked elsewhere. Velora touched nothing and refuses to open it until it is back.");
                                    }
                                }
                                else
                                {
                                    Log("TAMPERING detected on the vault of " + kv.Key.FolderPath + " - protection restored");
                                    Activity(kv.Key, "TAMPER attempt blocked", "Someone changed the owner or the access rule of the hidden vault of \"" + kv.Key.Name + "\". The protected helper restored it within seconds.\nFolder: " + kv.Key.FolderPath);
                                }
                            }
                            else stopped.Remove(kv.Key);
                        }
                    }
                    if (agentGone && !TestMode && now - lastRestart > TimeSpan.FromSeconds(20))
                    {
                        lastRestart = now;
                        try
                        {
                            ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe", "/run /tn \"\\SecureFolder\\Agent\"");
                            psi.UseShellExecute = false; psi.CreateNoWindow = true;
                            Process.Start(psi);
                        }
                        catch (System.Exception dx) { Diag.Note("Service.Watchdog", dx); }
                    }
                }
                catch (Exception ex) { Log("watchdog: " + ex.Message); }
            }
        }

        private static void Log(string msg)
        {
            try
            {
                string p = Path.Combine(Config.AppDir, "helper.log");
                if (File.Exists(p) && new FileInfo(p).Length > 1024 * 1024) File.Delete(p);
                File.AppendAllText(p, DateTime.Now.ToString("s") + "  " + msg + Environment.NewLine);
            }
            catch (System.Exception dx) { Diag.Note("Service.Watchdog", dx); }
        }
    }
}
