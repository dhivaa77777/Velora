// Velora - Machine.cs (5.1): how much memory (RAM) this PC has, so the engine sizes its work to the PC.
//
// Used for:
//     MuseDoor.WarmWorkers   photo copies made at once while a big folder opens: at most one per GB of FREE memory
//                            (and at most half the cores, at most 6), so a PC with little RAM is never pushed into the page file
//     MuseDoor.CacheCap      memory kept for ready photo copies: 1/16 of the PC's memory, between 64 MB and 256 MB
//                            (2 GB -> 128 MB, 4 GB or more -> 256 MB, as before)
// Windows says how much memory there is (GlobalMemoryStatusEx); nothing is stored or sent. If Windows cannot say, the
// old values are used (256 MB, half the cores).
using System;
using System.Runtime.InteropServices;

namespace SecureFolder
{
    internal static class Machine
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatus
        {
            public uint Length, Load;
            public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
        }
        [DllImport("kernel32", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatus m);

        /// <summary>Total and free memory in MB right now (0, 0 when Windows cannot say).</summary>
        public static void Memory(out long totalMb, out long freeMb)
        {
            totalMb = 0; freeMb = 0;
            try
            {
                MemoryStatus m = new MemoryStatus();
                m.Length = (uint)Marshal.SizeOf(typeof(MemoryStatus));
                if (!GlobalMemoryStatusEx(ref m)) return;
                totalMb = (long)(m.TotalPhys / (1024UL * 1024UL));
                freeMb = (long)(m.AvailPhys / (1024UL * 1024UL));
            }
            catch { totalMb = 0; freeMb = 0; }
        }

        /// <summary>Photo copies at once: half the cores, at most 6, at most one per GB free, at least 1 (used by the tests too).</summary>
        public static int Workers(int cores, long freeMb)
        {
            int n = Math.Min(6, cores / 2);
            if (freeMb > 0) n = (int)Math.Min(n, freeMb / 1024);
            return Math.Max(1, n);
        }

        /// <summary>Memory for ready copies in bytes: total / 16, between 64 MB and 256 MB; 256 MB when unknown.</summary>
        public static long CacheBytes(long totalMb)
        {
            long mb = totalMb > 0 ? totalMb / 16 : 256;
            return Math.Max(64L, Math.Min(256L, mb)) * 1024 * 1024;
        }
    }
}
