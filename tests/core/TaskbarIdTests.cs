// Velora - tests/core/TaskbarIdTests.cs: the Velora logo on the taskbar (5.1, core/TaskbarId.cs) - the process and every
// window say "Velora", not PowerShell. Nothing on this PC is changed (no window is shown).
using System;
using System.IO;
using SecureFolder;

namespace VeloraTests
{
    public static class TaskbarIdTests
    {
        static string Root { get { return Path.GetFullPath(Path.Combine(Runner.SourceDir, "..", "..")); } }

        public static void Test_Taskbar_VeloraNotPowerShell()
        {
            Runner.Equal("Velora.App", TaskbarId.Id, "Velora's own taskbar identity");
            string program = File.ReadAllText(Path.Combine(Root, "core", "Program.cs"));
            int id = program.IndexOf("TaskbarId.ForProcess();", StringComparison.Ordinal), agent = program.IndexOf("Agent a = new Agent();", StringComparison.Ordinal);
            Runner.True(id > 0 && id < agent, "the agent says it is Velora before any window opens");
            string ui = File.ReadAllText(Path.Combine(Root, "core", "Ui.cs"));
            Runner.True(ui.Contains("TaskbarId.ForWindow(f);"), "every Velora window (ApplyWindowChrome) gets the identity and the logo");
            Runner.True(File.Exists(Path.Combine(Root, "assets", "brand", "velora.ico")), "the Velora logo file ships with the app");
        }

        public static void Test_Taskbar_PinnedButtonStartsVelora()
        {
            string cmd = TaskbarId.RelaunchCommand;
            Runner.True(cmd.Contains("conhost.exe\" --headless") && cmd.Contains("powershell.exe") && cmd.Contains("-WindowStyle Hidden"), "started hidden, like the Start menu shortcut: " + cmd);
            Runner.True(cmd.EndsWith("Velora.ps1\""), "it starts the installed Velora.ps1");
            Runner.True(!cmd.Contains("--service") && !cmd.Contains("--agent"), "a plain start (opens Velora), never the helper");
        }
    }
}
