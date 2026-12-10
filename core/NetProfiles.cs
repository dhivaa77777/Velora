// Velora - NetProfiles.cs (4.5.3): Windows' network profiles (Public / Private), and the one change Velora may ask for: "this network is
// Private". The phone door only opens on Private networks, and Windows marks every new hotspot connection Public until someone says
// otherwise - so the laptop's Devices page offers "Make it Private", and a hotspot the owner trusts is marked Private by itself.
// Only the helper (SYSTEM) may change a profile; the agent asks it (command NETPRIVATE). The helper refuses anything that is not a
// connected, Public, private-address network, and never a college network (NetGuard's built-in names), whoever asks.
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace SecureFolder
{
    internal static class NetProfiles
    {
        internal sealed class Profile { public int Index; public string Name = ""; public int Category; }   // Category: 0 public, 1 private, 2 domain

        /// <summary>The connected networks as Windows lists them (Settings > Network).</summary>
        internal static List<Profile> ListReal()
        {
            List<Profile> r = new List<Profile>();
            using (System.Management.ManagementObjectSearcher q = new System.Management.ManagementObjectSearcher(@"root\StandardCimv2", "SELECT InterfaceIndex, NetworkCategory, Name FROM MSFT_NetConnectionProfile"))
                foreach (System.Management.ManagementObject mo in q.Get())
                    r.Add(new Profile { Index = Convert.ToInt32(mo["InterfaceIndex"]), Category = Convert.ToInt32(mo["NetworkCategory"]), Name = Convert.ToString(mo["Name"]) });
            return r;
        }

        /// <summary>Marks one connection Private (needs administrator rights: the helper has them).</summary>
        internal static void SetPrivateReal(int interfaceIndex)
        {
            bool found = false; string first = null;
            try
            {
                using (System.Management.ManagementObjectSearcher q = new System.Management.ManagementObjectSearcher(@"root\StandardCimv2", "SELECT * FROM MSFT_NetConnectionProfile WHERE InterfaceIndex = " + interfaceIndex))
                    foreach (System.Management.ManagementObject mo in q.Get())
                    {
                        found = true;
                        mo["NetworkCategory"] = (uint)1;
                        mo.Put();
                        break;
                    }
            }
            catch (Exception ex) { first = ex.Message; }
            if (!found && first == null) throw new InvalidOperationException("That network is not connected any more.");
            if (!IsPrivateNow(interfaceIndex))
            {
                // the same change through Windows' own command (what Settings does), in case the direct write was not accepted
                try
                {
                    using (System.Diagnostics.Process pr = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe",
                        "-NoProfile -NonInteractive -Command \"Set-NetConnectionProfile -InterfaceIndex " + interfaceIndex + " -NetworkCategory Private\"") { CreateNoWindow = true, UseShellExecute = false }))
                        pr.WaitForExit(20000);
                }
                catch (Exception ex) { if (first == null) first = ex.Message; }
                if (!IsPrivateNow(interfaceIndex)) throw new InvalidOperationException(first ?? "Windows kept it Public.");
            }
        }

        private static bool IsPrivateNow(int interfaceIndex)
        {
            try { foreach (Profile p in ListReal()) if (p.Index == interfaceIndex) return p.Category == 1; } catch (System.Exception dx) { Diag.Note("NetProfiles", dx); }
            return false;
        }

        /// <summary>Why this connection must not be opened up (null = fine): it has to be up, have a private IPv4 address, and not be a college network.</summary>
        internal static string CheckInterfaceReal(int interfaceIndex, string profileName)
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                IPv4InterfaceProperties v4 = null;
                try { v4 = ni.GetIPProperties().GetIPv4Properties(); } catch (System.Exception dx) { Diag.Note("NetProfiles", dx); }
                if (v4 == null || v4.Index != interfaceIndex) continue;
                if (NetGuard.IsBlocked(ni, profileName, NetGuard.Extra())) return "Velora never opens the phone door on that network.";
                foreach (UnicastIPAddressInformation ip in ni.GetIPProperties().UnicastAddresses)
                    if (ip.Address.AddressFamily == AddressFamily.InterNetwork && IsPrivateV4(ip.Address.GetAddressBytes())) return null;
                return "That network has no private address, so the phone door cannot be used on it.";
            }
            return "That network is not connected any more.";
        }

        internal static bool IsPrivateV4(byte[] b) { return b.Length == 4 && (b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168)); }

        /// <summary>
        /// The helper's decision, with every outside fact passed in (so it is tested without touching Windows). Returns null after the
        /// network was marked Private, otherwise why it was refused.
        /// </summary>
        internal static string MakePrivate(int index, string name, Func<List<Profile>> list, Func<int, string, string> check, Action<int> set)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Bad request.";
            Profile p = null;
            foreach (Profile x in list()) if (x.Index == index && string.Equals(x.Name, name, StringComparison.Ordinal)) p = x;
            if (p == null) return "That network is not connected any more.";
            if (p.Category == 1) return null;                                                   // already Private: nothing to do
            if (p.Category != 0) return "Only a Public network can be changed here.";           // a work / domain network is never touched
            if (NetGuard.NameIsBlocked(name, null)) return "Velora never opens the phone door on that network.";
            string why = check(index, name);
            if (why != null) return why;
            set(index);
            return null;
        }
    }
}
