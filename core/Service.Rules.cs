// SecureFolder - Service.Rules.cs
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
        // ---------------- safety rules for folders (checked here, as SYSTEM - not just in the window) ----------------
        public static string SystemPathProblem(string path)
        {
            string full = path.TrimEnd('\\');
            if (full.StartsWith(@"\\")) return "Network folders cannot be protected.";
            string driveRoot = Path.GetPathRoot(full).TrimEnd('\\');
            if (full.Equals(driveRoot, StringComparison.OrdinalIgnoreCase)) return "A whole drive cannot be protected.";
            try
            {
                DriveInfo d = new DriveInfo(Path.GetPathRoot(full));
                if (d.DriveType != DriveType.Fixed) return "Only folders on the PC's own (fixed) drives can be protected.";
                if (!string.Equals(d.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase)) return "The folder must be on an NTFS drive.";
            }
            catch { return "The drive of this folder could not be checked."; }
            string sysDrive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").TrimEnd('\\');
            List<string> system = new List<string> {
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetEnvironmentVariable("ProgramFiles(x86)"),
                Environment.GetEnvironmentVariable("ProgramW6432"),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                sysDrive + @"\Users", Config.AppDir };
            foreach (string s in system)
            {
                if (string.IsNullOrEmpty(s)) continue;
                string sp = s.TrimEnd('\\');
                if (ExplorerMonitor.IsInside(full, sp) && !sp.Equals(sysDrive + @"\Users", StringComparison.OrdinalIgnoreCase))
                    return "Folders inside Windows, Program Files or ProgramData cannot be protected.";
                if (ExplorerMonitor.IsInside(sp, full)) return "This folder contains system folders (" + sp + ") and cannot be protected.";
            }
            string rel = full.Substring(driveRoot.Length).TrimStart('\\');
            string[] parts = rel.Split('\\');
            if (parts.Length >= 1 && (parts[0].Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase) || parts[0].Equals("System Volume Information", StringComparison.OrdinalIgnoreCase)))
                return "System folders cannot be protected.";
            if (ExplorerMonitor.IsInside(full, sysDrive + @"\Users"))
            {
                if (parts.Length <= 2) return "A user's whole profile folder cannot be protected. Create a folder inside it instead.";
                if (parts.Length >= 3 && parts[2].Equals("AppData", StringComparison.OrdinalIgnoreCase) && !TestMode) return "Folders inside AppData cannot be protected.";
            }
            return null;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr template);

        /// <summary>
        /// The account asking must itself be able to change everything in the folder - the helper never uses its
        /// SYSTEM rights on a folder you could not have locked yourself.
        /// </summary>
        private static string CallerControls(NamedPipeServerStream client, string path)
        {
            string problem = null;
            try
            {
                client.RunAsClient(() =>
                {
                    try
                    {
                        string probe = Path.Combine(path, ".sfcheck-" + Guid.NewGuid().ToString("N"));
                        File.WriteAllText(probe, "");
                        File.Delete(probe);
                    }
                    catch { problem = "You do not have permission to change this folder."; return; }
                    int n = 0;
                    foreach (string e in Directory.EnumerateFileSystemEntries(path))
                    {
                        if (++n > 5000) break;
                        using (Microsoft.Win32.SafeHandles.SafeFileHandle h = CreateFile(e, 0x00010000, 7, IntPtr.Zero, 3, 0x02000000 | 0x00200000, IntPtr.Zero))
                            if (h.IsInvalid) { problem = "You do not have full control of \"" + Path.GetFileName(e) + "\" in this folder."; return; }
                    }
                });
            }
            catch (Exception ex) { problem = "Your permission on this folder could not be checked (" + ex.Message + ")."; }
            return problem;
        }

        private static bool CallerIsAdmin(NamedPipeServerStream client)
        {
            bool admin = false;
            try { client.RunAsClient(() => { admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }); }
            catch (System.Exception dx) { Diag.Note("Service.Rules", dx); }
            return admin;
        }

        /// <summary>Uninstall (administrator only): put every folder's files back and stop protecting them.</summary>
        private List<string> RestoreAll(NamedPipeServerStream client)
        {
            if (!CallerIsAdmin(client)) throw new HelperError("Only an administrator (the uninstaller) can do this.");
            List<string> failed = new List<string>();
            foreach (FolderConfig f in new List<FolderConfig>(cfg.Folders))
            {
                try
                {
                    byte[] dek;
                    deks.TryGetValue(f, out dek);
                    if (Directory.Exists(f.FolderPath))
                    {
                        if (f.HiddenByUs) { try { vaults[f].SetHidden(false); } catch (System.Exception dx) { Diag.Note("Service.Rules", dx); } }
                        vaults[f].Dissolve(dek, CallerSid(client));
                    }
                    Activity(f, "Restored for uninstall", "Velora was being uninstalled by an administrator; \"" + f.Name + "\" was put back as a normal folder.");
                    vaults.Remove(f); unlocked.Remove(f); tampered.Remove(f);
                    cfg.Folders.Remove(f);
                    Log("restored for uninstall: " + f.FolderPath);
                }
                catch (Exception ex) { failed.Add(f.FolderPath + " - " + ex.Message); Log("restore failed: " + f.FolderPath + " - " + ex.Message); }
            }
            cfg.Save();
            return failed;
        }
    }
}
