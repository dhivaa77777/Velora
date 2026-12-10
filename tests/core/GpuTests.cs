// Velora - tests/core/GpuTests.cs: gpu.txt (5.1) - what the installer found about the graphics chip, read safely.
using System;
using System.IO;
using SecureFolder;

namespace VeloraTests
{
    public static class GpuTests
    {
        public static void Test_Gpu_ReadsTheFile()
        {
            string s, n;
            GpuEngine.ParseInstall(new[] { "# written by gpu-check.ps1", "gpu=yes", "name=NVIDIA GeForce RTX 2050" }, out s, out n);
            Runner.True(s == "yes" && n == "NVIDIA GeForce RTX 2050", "yes and the name: " + s + "/" + n);
            GpuEngine.ParseInstall(new[] { "  GPU = No  " }, out s, out n);
            Runner.True(s == "no", "spaces and case are fine: " + s);
        }

        // 6.3.1: after a blue screen (nvlddmkm.sys) when the power dropped, the engine never switches chips on power changes.
        public static void Test_Gpu_NoSwitchingOnPowerChanges()
        {
            Runner.True(!GpuEngine.PowerSwitching, "power switching is off");
            GpuEngine.ResetForTests();
            GpuDecision a = GpuEngine.Current;
            Runner.True(a != null && a.Rule != "R7" && a.Rule != "G4", "no power rule decides: " + a.Rule);
            bool told = false; Action<GpuDecision> l = d => { told = true; };
            GpuEngine.Changed += l;
            System.Threading.Thread.Sleep(2500);               // the old 1 s watcher would have looked at the power by now
            GpuEngine.Changed -= l;
            Runner.True(!told, "nothing changed on its own");
            Runner.True(GpuEngine.Current.Arguments == a.Arguments, "the same chip as before");
        }

        public static void Test_Gpu_BadValuesAreUnknown()
        {
            string s, n;
            GpuEngine.ParseInstall(null, out s, out n);
            Runner.True(s == "unknown" && n == "", "no file = unknown");
            GpuEngine.ParseInstall(new[] { "gpu=maybe" }, out s, out n);
            Runner.True(s == "unknown", "only yes or no count");
            GpuEngine.ParseInstall(new[] { "name=<script>x</script>" + new string('a', 300) }, out s, out n);
            Runner.True(n.IndexOf('<') < 0 && n.Length <= 120, "the name is plain text, at most 120 characters");
        }

        public static void Test_Machine_WorkersFollowCoresAndMemory()
        {
            Runner.True(Machine.Workers(12, 16000) == 6, "12 cores, 16 GB free: 6 at once");
            Runner.True(Machine.Workers(8, 16000) == 4, "8 cores: half = 4");
            Runner.True(Machine.Workers(32, 64000) == 6, "never more than 6");
            Runner.True(Machine.Workers(12, 2500) == 2, "only 2.5 GB free: 2 at once");
            Runner.True(Machine.Workers(12, 600) == 1, "under 1 GB free: still 1");
            Runner.True(Machine.Workers(2, 8000) == 1, "2 cores: 1");
            Runner.True(Machine.Workers(12, 0) == 6, "memory unknown: cores decide");
            long total, free; Machine.Memory(out total, out free);
            Runner.True(total > 0 && free > 0 && free <= total, "Windows reports this PC's memory: " + total + " MB, " + free + " MB free");
        }

        public static void Test_Machine_CacheFollowsMemory()
        {
            const long MB = 1024 * 1024;
            Runner.True(Machine.CacheBytes(16000) == 256 * MB, "16 GB: 256 MB (as before)");
            Runner.True(Machine.CacheBytes(4096) == 256 * MB, "4 GB: 256 MB");
            Runner.True(Machine.CacheBytes(2048) == 128 * MB, "2 GB: 128 MB");
            Runner.True(Machine.CacheBytes(512) == 64 * MB, "very little memory: 64 MB");
            Runner.True(Machine.CacheBytes(0) == 256 * MB, "unknown: 256 MB");
        }

        public static void Test_Gpu_ScriptsWriteIt()
        {
            string repo = Path.GetFullPath(Path.Combine(Runner.SourceDir, "..", ".."));
            Runner.True(File.Exists(Path.Combine(repo, "scripts", "gpu-check.ps1")), "gpu-check.ps1 is in the repo");
            Runner.True(File.ReadAllText(Path.Combine(repo, "scripts", "install.ps1")).Contains("Write-VeloraGpu"), "the installer checks the chip");
            Runner.True(File.ReadAllText(Path.Combine(repo, "scripts", "update.ps1")).Contains("Write-VeloraGpu"), "an update checks the chip again");
        }
    }
}
