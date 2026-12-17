// Velora 6.8.11 - core/HomeFirewall.cs: the Windows Firewall rule of the HOME Wi-Fi door (step F of docs/HOME-WIFI-PLAN.md, layer L4).
// ONE rule, made only while the home door is awake, removed when it rests, is switched off or Velora ends:
//     this PROGRAM (the one that listens) + this PORT (the home door's own) + THIS SUBNET only (the marked home network's range) + Private profile only.
// Windows only lets an administrator make a firewall rule, and the app itself must never need administrator rights (and must never make Windows
// show an "Allow access?" window). So the app asks the same helper that already runs as SYSTEM (the way "Make it Private" works): commands FWHOME
// and FWHOMEOFF. The helper does not trust what it is asked: the port must be the home door's own port from ports.txt, the range must be a
// private range of home size, the program must be Windows PowerShell (the program Velora runs in) or a program inside Velora's own folder.
// Everything here that builds or checks text is pure and tested; only Run() starts netsh (in the helper, as SYSTEM).
// Local only: a firewall rule is a setting of this PC; nothing is sent anywhere.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;

namespace SecureFolder
{
    internal static class HomeFirewall
    {
        public const string RuleName = "Velora Home Wi-Fi (this network only)";

        /// <summary>"192.168.1.0/24" from the range and size the judge read; "" when they are not a usable home range.</summary>
        internal static string Cidr(string subnet, int prefix)
        {
            string c = (subnet ?? "").Contains("/") ? subnet : (subnet ?? "") + "/" + prefix;                          // the judge writes a range as "192.168.1.0/24"
            return Check(Ports.Home, c, ProgramOk) == null ? c : "";
        }

        private static string ProgramOk { get { return Environment.ExpandEnvironmentVariables(@"%WINDIR%\System32\WindowsPowerShell\v1.0\powershell.exe"); } }

        /// <summary>The program that listens (this process). The helper only accepts Windows PowerShell or a program inside Velora's own folder.</summary>
        internal static string ThisProgram()
        {
            try { return Process.GetCurrentProcess().MainModule.FileName; } catch (Exception ex) { Diag.Note("HomeFirewall", ex); return ProgramOk; }
        }

        /// <summary>Why this rule must not be made (null = fine). Used by the helper before it runs anything, and by the tests.</summary>
        internal static string Check(int port, string cidr, string program)
        {
            if (port != Ports.Home || port < 1024 || port > 65535) return "That is not the home door's own port.";
            string[] parts = (cidr ?? "").Split('/');
            IPAddress ip; int prefix;
            if (parts.Length != 2 || !IPAddress.TryParse(parts[0], out ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || !int.TryParse(parts[1], out prefix)) return "That is not a network range.";
            if (parts[0] != ip.ToString() || parts[1] != prefix.ToString()) return "That is not a network range.";
            if (prefix < 22 || prefix > 30) return "A home range is between /22 and /30.";
            byte[] b = ip.GetAddressBytes();
            if (!NetProfiles.IsPrivateV4(b)) return "Only a private range can be opened.";
            uint v = ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
            uint host = prefix == 32 ? 0 : (uint)(0xFFFFFFFFu >> prefix);
            if ((v & host) != 0) return "That is not the start of a network range.";
            if (string.IsNullOrEmpty(program) || program.IndexOf('"') >= 0 || program.IndexOf('\r') >= 0 || program.IndexOf('\n') >= 0 || !System.IO.Path.IsPathRooted(program)) return "That program is not accepted.";
            string full;
            try { full = System.IO.Path.GetFullPath(program); } catch (Exception) { return "That program is not accepted."; }
            bool powershell = string.Equals(full, ProgramOk, StringComparison.OrdinalIgnoreCase);
            string own = Environment.ExpandEnvironmentVariables(@"%ProgramFiles%\SecureFolder\");
            bool inside = full.StartsWith(own, StringComparison.OrdinalIgnoreCase) && full.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
            if (!powershell && !inside) return "That program is not accepted.";
            return null;
        }

        /// <summary>The exact netsh arguments that make the rule (shown in the tests and in docs). Pure.</summary>
        internal static string AddText(int port, string cidr, string program)
        {
            return "advfirewall firewall add rule name=\"" + RuleName + "\" dir=in action=allow program=\"" + program + "\" protocol=TCP localport=" + port + " remoteip=" + cidr + " profile=private enable=yes";
        }

        internal static string RemoveText() { return "advfirewall firewall delete rule name=\"" + RuleName + "\""; }

        /// <summary>The helper's side: checks the request, then runs the netsh arguments through <paramref name="run"/> (exit code). Returns null = done, otherwise the reason.</summary>
        internal static string Make(string[] a, Func<string, int> run)
        {
            int port;
            if (a == null || a.Length < 3 || !int.TryParse(a[0], out port)) return "Bad request.";
            string why = Check(port, a[1], a[2]);
            if (why != null) return why;
            run(RemoveText());                                                    // an old copy of the rule (another range) goes first; "nothing to delete" is fine
            int code = run(AddText(port, a[1], a[2]));
            return code == 0 ? null : "Windows Firewall did not accept the rule (netsh code " + code + ").";
        }

        internal static string Remove(Func<string, int> run)
        {
            run(RemoveText());                                                    // no rule = nothing to do
            return null;
        }

        /// <summary>The helper runs netsh from Windows' own folder, with nothing in between (no shell, no search path).</summary>
        internal static int RunNetsh(string args)
        {
            string exe = Environment.ExpandEnvironmentVariables(@"%WINDIR%\System32\netsh.exe");
            using (Process p = Process.Start(new ProcessStartInfo(exe, args) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true }))
            {
                p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
                if (!p.WaitForExit(20000)) { try { p.Kill(); } catch (Exception ex) { Diag.Note("HomeFirewall", ex); } return -1; }
                return p.ExitCode;
            }
        }

        // ---- the app's side: it only ASKS the helper (no administrator rights, no pop-up) ----
        internal static string Ask(string cidr, int port) { return Helper.Try("FWHOME", port.ToString(), cidr, ThisProgram()); }
        internal static string AskOff() { return Helper.Try("FWHOMEOFF"); }
    }
}
