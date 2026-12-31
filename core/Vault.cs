// SecureFolder - Vault.cs
// Locking works by moving every top-level item of the secure folder into a hidden, access-denied
// sub-folder (".sfvault") under random 128-bit names. A move on the same drive is just a rename,
// so locking and unlocking are instant no matter how many gigabytes the folder holds.
// The real names live in a DPAPI-encrypted index inside the vault.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace SecureFolder
{
    internal sealed class LockResult
    {
        public List<string> Failed = new List<string>();   // items that could not be moved (open in a program)
        public bool Complete { get { return Failed.Count == 0; } }
    }

    internal sealed partial class Vault
    {
        public const string VaultName = ".sfvault";
        private const string IndexName = ".index";
        private readonly string root;
        private readonly string vault;
        private readonly object sync = new object();

        /// <summary>Files that could not be decrypted during the last unlock (renamed "*.damaged"). Used by Vault.Crypto.cs.</summary>
        public readonly List<string> Damaged = new List<string>();

        /// <summary>Files that stayed encrypted during the last unlock because of a disk/file error (locked, in use, a
        /// permission problem) rather than being damaged or tampered with - kept as they were, not renamed. Used by Vault.Crypto.cs.</summary>
        public readonly List<string> Stuck = new List<string>();

        /// <summary>Called with every path the vault is about to create/remove, so the paste guard ignores our own moves.</summary>
        public Action<string> Touching = null;

        /// <summary>Identity (volume serial + NTFS file id) the protected folder must still have; null = not checked.</summary>
        public string ExpectedId;

        public Vault(string folder)
        {
            root = Path.GetFullPath(folder).TrimEnd('\\');
            vault = Path.Combine(root, VaultName);
        }

        // ---------- swap protection ----------
        // The SYSTEM helper must never be tricked into working on a different place than the one you protected
        // (e.g. the folder or its vault replaced by a junction to C:\Windows). Before every operation the folder
        // and the vault are opened without "share delete" - so they cannot be renamed or replaced while we work -
        // and checked: not a link, still at the expected path, and (for the folder) still the same NTFS object.
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr template);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, out FileInfoByHandle info);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, StringBuilder buf, uint len, uint flags);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct FileInfoByHandle
        {
            public uint Attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
            public uint VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }

        private sealed class Pin : IDisposable
        {
            public Microsoft.Win32.SafeHandles.SafeFileHandle Handle;
            public string Id;
            public void Dispose() { if (Handle != null) Handle.Dispose(); }
        }

        /// <summary>Opens a folder so it cannot be renamed/replaced, and checks it is a real folder at exactly this path.</summary>
        private static Pin PinDir(string path)
        {
            // FILE_READ_ATTRIBUTES, share read+write (NOT delete), OPEN_EXISTING, BACKUP_SEMANTICS | OPEN_REPARSE_POINT
            Microsoft.Win32.SafeHandles.SafeFileHandle h = CreateFile(path, 0x80, 3, IntPtr.Zero, 3, 0x02000000 | 0x00200000, IntPtr.Zero);
            if (h.IsInvalid) throw new IOException("Cannot open " + path + " (error " + System.Runtime.InteropServices.Marshal.GetLastWin32Error() + ").");
            Pin p = new Pin(); p.Handle = h;
            try
            {
                FileInfoByHandle fi;
                if (!GetFileInformationByHandle(h, out fi)) throw new IOException("Cannot inspect " + path + ".");
                if ((fi.Attributes & 0x400) != 0) throw new InvalidOperationException("SAFETY STOP: " + path + " has been replaced by a link.");
                if ((fi.Attributes & 0x10) == 0) throw new InvalidOperationException("SAFETY STOP: " + path + " is not a folder.");
                StringBuilder sb = new StringBuilder(1024);
                uint n = GetFinalPathNameByHandle(h, sb, (uint)sb.Capacity, 0);
                string real = n > 0 && n < sb.Capacity ? sb.ToString() : "";
                if (real.StartsWith(@"\\?\UNC\")) real = @"\\" + real.Substring(8); else if (real.StartsWith(@"\\?\")) real = real.Substring(4);
                if (!real.TrimEnd('\\').Equals(path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("SAFETY STOP: " + path + " now leads to " + real + ".");
                p.Id = fi.VolumeSerial.ToString("X8") + ":" + fi.IndexHigh.ToString("X8") + fi.IndexLow.ToString("X8");
                return p;
            }
            catch { p.Dispose(); throw; }
        }

        /// <summary>The folder's current identity (for recording when protection is added).</summary>
        public string CurrentId()
        {
            using (Pin p = PinDir(root)) return p.Id;
        }

        private IDisposable Guard() { return Guard(false); }

        /// <summary>
        /// Pins the folder (checked FIRST - nothing is read or written before this) and then the vault, for the
        /// duration of an operation. With <paramref name="createVault"/> the vault is created only after the folder
        /// has been verified.
        /// </summary>
        private IDisposable Guard(bool createVault)
        {
            Pin r = PinDir(root);
            if (ExpectedId != null && !ExpectedId.Equals(r.Id, StringComparison.OrdinalIgnoreCase))
            {
                r.Dispose();
                throw new InvalidOperationException("SAFETY STOP: " + root + " is not the folder that was protected (it was replaced).");
            }
            Pin v = null;
            try
            {
                if (createVault && !Directory.Exists(vault) && !File.Exists(vault)) Directory.CreateDirectory(vault);
                if (Directory.Exists(vault) || File.Exists(vault)) v = PinDir(vault);
            }
            catch { r.Dispose(); throw; }
            return new Pins(r, v);
        }

        private sealed class Pins : IDisposable
        {
            private readonly Pin a, b;
            public Pins(Pin a, Pin b) { this.a = a; this.b = b; }
            public void Dispose() { if (b != null) b.Dispose(); if (a != null) a.Dispose(); }
        }

        public string Root { get { return root; } }
        public string VaultPath { get { return vault; } }

        public bool IsVaultPath(string path)
        {
            return path.Equals(vault, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(vault + "\\", StringComparison.OrdinalIgnoreCase);
        }

        private static FileSystemAccessRule DenyRule()
        {
            FileSystemRights r = FileSystemRights.ListDirectory | FileSystemRights.Traverse
                | FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories
                | FileSystemRights.ReadExtendedAttributes | FileSystemRights.WriteExtendedAttributes
                | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.Delete
                | FileSystemRights.WriteAttributes;
            return new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), r,
                InheritanceFlags.None, PropagationFlags.None, AccessControlType.Deny);
        }

        private static readonly SecurityIdentifier SystemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        private static readonly bool RunningAsSystem = WindowsIdentity.GetCurrent().IsSystem;

        /// <summary>
        /// When the helper runs as SYSTEM the vault is owned by SYSTEM, so your normal account (even an admin account
        /// without approving an admin prompt) cannot change its permissions.
        /// </summary>
        private static void ClaimOwnership(DirectorySecurity ds)
        {
            if (RunningAsSystem) ds.SetOwner(SystemSid);
        }

        private void OpenVault()
        {
            if (!Directory.Exists(vault))
            {
                Directory.CreateDirectory(vault);
                return;
            }
            DirectorySecurity ds = Directory.GetAccessControl(vault);
            ClaimOwnership(ds);
            ds.RemoveAccessRuleAll(DenyRule());
            Directory.SetAccessControl(vault, ds);
        }

        private void CloseVault()
        {
            try
            {
                DirectoryInfo di = new DirectoryInfo(vault);
                di.Attributes = FileAttributes.Directory | FileAttributes.Hidden | FileAttributes.System | FileAttributes.NotContentIndexed;
            }
            catch (System.Exception dx) { Diag.Note("Vault", dx); }
            DirectorySecurity ds = Directory.GetAccessControl(vault);
            ClaimOwnership(ds);
            ds.RemoveAccessRuleAll(DenyRule());
            ds.AddAccessRule(DenyRule());
            Directory.SetAccessControl(vault, ds);
        }

        /// <summary>
        /// Tamper check: returns false (after repairing it) if the vault's owner or its "deny everyone" rule was changed.
        /// </summary>
        /// <summary>
        /// Velora 4.5.2: the watchdog's check. A folder that is in the middle of opening or locking is busy with its own
        /// work (which sets the protection itself when it ends), so it is checked next time instead of making the caller
        /// wait for the whole operation - opening a big folder takes seconds, and the helper must keep answering meanwhile.
        /// </summary>
        public bool VerifyIfIdle()
        {
            if (!System.Threading.Monitor.TryEnter(sync)) return true;
            try { return Verify(); }
            finally { System.Threading.Monitor.Exit(sync); }
        }

        public bool Verify()
        {
            lock (sync)
            {
                if (!Directory.Exists(root)) return true;
                IDisposable pins;
                try { pins = Guard(); SafetyStop = null; }
                catch (InvalidOperationException ex) { SafetyStop = ex.Message; return false; }   // swapped: touch nothing
                catch { return true; }
                using (pins)
                {
                if (!Directory.Exists(vault)) return true;
                bool ok = false;
                try
                {
                    DirectorySecurity ds = Directory.GetAccessControl(vault);
                    FileSystemRights need = DenyRule().FileSystemRights;
                    foreach (FileSystemAccessRule r in ds.GetAccessRules(true, false, typeof(SecurityIdentifier)))
                        if (r.AccessControlType == AccessControlType.Deny && r.IdentityReference.Value == DenyRule().IdentityReference.Value
                            && (r.FileSystemRights & need) == need) { ok = true; break; }
                    if (ok && RunningAsSystem && !SystemSid.Equals(ds.GetOwner(typeof(SecurityIdentifier)))) ok = false;
                }
                catch { ok = false; }
                if (!ok) { try { CloseVault(); } catch (System.Exception dx) { Diag.Note("Vault", dx); } }
                return ok;
                }
            }
        }

        /// <summary>Set when the last check found the folder or vault swapped for something else (nothing was touched).</summary>
        public string SafetyStop;

    }
}
