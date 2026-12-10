// Velora 6.0 - Server.V6.cs: the small endpoints 6.0 adds to the laptop's own window (never to a phone):
//   GET  /api/v1/protect-options        {"cloudwarn":true,...}   the "More protection" switches (ProtectOptions.cs)
//   POST /api/v1/protect-options?id=&on=1|0                      change one (the window's own origin + header, as every change)
//   GET  /api/v1/doctor                 "Check this PC" / Velora Doctor: facts about Velora and this PC. NO file names, NO folder
//                                       names, no paths - counts and yes / no only; it can be copied to a person helping you.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SecureFolder
{
    internal sealed partial class VeloraServer
    {
        private bool V6Api(HttpReq r, Stream s, bool keep, string kind, string p)
        {
            if (p == "/protect-options")
            {
                if (kind == "phone") { Http.JsonReply(s, r, 403, "{\"error\":\"Only on the laptop.\"}", keep); return true; }
                if (r.Method == "POST")
                {
                    string id = Http.Arg(r, "id"); bool on = Http.Arg(r, "on") == "1";
                    if (!ProtectOptions.Set(id, on)) { Http.JsonReply(s, r, 400, "{\"error\":\"That protection setting could not be saved.\"}", keep); return true; }
                    try { host.Note("Protection setting changed", id + (on ? " on" : " off")); } catch (System.Exception dx) { Diag.Note("Server.V6", dx); }
                    Changed();
                }
                Http.JsonReply(s, r, 200, ProtectOptions.Json(), keep);
                return true;
            }
            if (p == "/doctor" && r.Method != "POST")
            {
                if (kind == "phone") { Http.JsonReply(s, r, 403, "{\"error\":\"Only on the laptop.\"}", keep); return true; }
                Http.JsonReply(s, r, 200, DoctorJson(), keep);
                return true;
            }
            return false;
        }

        private static void Fact(StringBuilder sb, ref bool first, string s, string t)
        {
            if (!first) sb.Append(','); first = false;
            sb.Append("{\"s\":").Append(Http.Json(s)).Append(",\"t\":").Append(Http.Json(t)).Append('}');
        }

        /// <summary>The Doctor's facts as {"at":..., "facts":[{"s":"ok|warn|bad","t":text}]}.</summary>
        internal string DoctorJson()
        {
            StringBuilder sb = new StringBuilder("{\"at\":").Append(Http.Json(DateTime.Now.ToString("yyyy-MM-dd HH:mm"))).Append(",\"facts\":[");
            bool first = true;
            Fact(sb, ref first, "ok", "Velora " + version + " on Windows " + Environment.OSVersion.Version.Major + "." + Environment.OSVersion.Version.Minor + "." + Environment.OSVersion.Version.Build + (Environment.Is64BitOperatingSystem ? " (64-bit)" : " (32-bit)") + ".");
            int folders = 0, open = 0, cloud = 0, lowDisk = 0, inTemp = 0;
            try
            {
                string[] f = Helper.Call("LIST");
                int n = int.Parse(f[1]), per = (f.Length - 4) / Math.Max(1, n);
                folders = n;
                for (int i = 0; i < n; i++)
                {
                    int b = 4 + i * per;
                    if (f[b + 3] == "1") open++;
                    if (ProtectOptions.CloudName(f[b]) != null) cloud++;
                    try
                    {
                        DriveInfo d = new DriveInfo(Path.GetPathRoot(f[b]));
                        if (d.AvailableFreeSpace < 2L * 1024 * 1024 * 1024) lowDisk++;
                    }
                    catch (System.Exception dx) { Diag.Note("Server.V6", dx); }
                    if (f[b].IndexOf("\\Temp\\", StringComparison.OrdinalIgnoreCase) >= 0) inTemp++;
                }
                Fact(sb, ref first, "ok", "The helper (the part that guards the folders) is running and answered. " + folders + " protected folder" + (folders == 1 ? "" : "s") + ", " + open + " open.");
            }
            catch (Exception ex) { Fact(sb, ref first, "bad", "The helper did not answer: " + ex.Message); }
            if (cloud > 0) Fact(sb, ref first, "warn", cloud + " protected folder" + (cloud == 1 ? " sits" : "s sit") + " inside a cloud-sync folder. Sync can upload or damage the hidden vault.");
            if (lowDisk > 0) Fact(sb, ref first, "warn", lowDisk + " protected folder" + (lowDisk == 1 ? " is" : "s are") + " on a drive with less than 2 GB free.");
            if (inTemp > 0) Fact(sb, ref first, "warn", inTemp + " protected folder" + (inTemp == 1 ? " is" : "s are") + " inside a Temp folder, which Windows may clean.");
            bool wv2 = false;
            try
            {
                foreach (string key in new string[] { @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}", @"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" })
                    using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(key))
                        if (k != null && k.GetValue("pv") != null) wv2 = true;
            }
            catch (System.Exception dx) { Diag.Note("Server.V6", dx); }
            Fact(sb, ref first, wv2 ? "ok" : "warn", wv2 ? "The Microsoft Edge WebView2 runtime (the window's engine) is installed." : "The WebView2 runtime was not found; Velora's window may open in the browser instead.");
            try
            {
                int changed;
                string v = Safety.VerifyInstall(Program.AppRoot, out changed);
                if (v == null) Fact(sb, ref first, "ok", "Installed files: no checksum list yet (it is written by the next update).");
                else Fact(sb, ref first, changed == 0 ? "ok" : "bad", "Installed files: " + v + ".");
            }
            catch (System.Exception dx) { Diag.Note("Server.V6", dx); }
            try
            {
                string log = Path.Combine(Program.UserDir, "error.log");
                int lines = File.Exists(log) ? File.ReadAllLines(log).Length : 0;
                Fact(sb, ref first, lines == 0 ? "ok" : "warn", lines == 0 ? "The error log is empty." : "The error log holds " + lines + " line" + (lines == 1 ? "" : "s") + " (the text itself is not shown here).");
            }
            catch (System.Exception dx) { Diag.Note("Server.V6", dx); }
            try
            {
                // 6.1 (WP-56): the one logger - counts only, never the lines (they hold no file names, but they are for support, not for the screen)
                string dl = Diag.FilePath;
                int dn = File.Exists(dl) ? File.ReadAllLines(dl).Length : 0;
                Fact(sb, ref first, dn == 0 ? "ok" : "warn", dn == 0 ? "No small problems were noted by Velora." : "Velora noted " + dn + " small problem" + (dn == 1 ? "" : "s") + " it recovered from (kinds only, no names; the file is diag.log in Velora's folder).");
            }
            catch (System.Exception dx) { Diag.Note("Server.V6", dx); }
            int on = 0; foreach (string id in ProtectOptions.Ids) if (ProtectOptions.On(id)) on++;
            Fact(sb, ref first, on == ProtectOptions.Ids.Length ? "ok" : "warn", on + " of " + ProtectOptions.Ids.Length + " extra protections are on (Settings > Security & backup > More protection).");
            Fact(sb, ref first, "ok", "Ports: the window uses " + Ports.App + ", the phone door " + Ports.Phone + ".");
            return sb.Append("]}").ToString();
        }
    }
}
