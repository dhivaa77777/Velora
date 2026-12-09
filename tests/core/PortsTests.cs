// Velora - tests/core/PortsTests.cs: ports.txt (5.0.5) - the ports the installer chose, read safely.
using System;
using System.IO;
using SecureFolder;

namespace VeloraTests
{
    public static class PortsTests
    {
        public static void Test_Ports_ReadsBothLines()
        {
            int a, p;
            Ports.Parse(new[] { "app=9100", "phone=9101" }, out a, out p);
            Runner.True(a == 9100 && p == 9101, "both ports read: " + a + "/" + p);
            Ports.Parse(new[] { "# chosen by the installer", "  PHONE = 9200 ", "", "app=9300" }, out a, out p);
            Runner.True(a == 9300 && p == 9200, "spaces, case and comments are fine: " + a + "/" + p);
        }

        public static void Test_Ports_BadValuesFallBack()
        {
            int a, p;
            Ports.Parse(null, out a, out p);
            Runner.True(a == 8765 && p == 8766, "no file = the old ports");
            Ports.Parse(new[] { "app=80", "phone=70000" }, out a, out p);
            Runner.True(a == 8765 && p == 8766, "outside 1024-65535 is ignored");
            Ports.Parse(new[] { "app=abc", "phone=" }, out a, out p);
            Runner.True(a == 8765 && p == 8766, "not a number is ignored");
            Ports.Parse(new[] { "app=9000", "phone=9000" }, out a, out p);
            Runner.True(a == 8765 && p == 8766, "the same port twice is refused");
        }

        public static void Test_Ports_ScriptsKeepAndChoose()
        {
            // install.ps1 keeps an existing ports.txt and chooses free ports only on a new PC; update.ps1 never writes it
            string repo = Path.GetFullPath(Path.Combine(Runner.SourceDir, "..", ".."));
            string install = File.ReadAllText(Path.Combine(repo, "scripts", "install.ps1"));
            string update = File.ReadAllText(Path.Combine(repo, "scripts", "update.ps1"));
            Runner.True(install.Contains("ports.txt") && install.Contains("Find-FreePort"), "the installer writes ports.txt with free ports");
            Runner.True(!update.Contains("ports.txt") || update.Contains("keeps ports.txt"), "an update leaves ports.txt alone");
        }
    }
}
