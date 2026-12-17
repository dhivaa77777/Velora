// Velora 7.0.0 - Server.Master.cs: GET /api/v1/master - is a Velora master password set (for Settings > Security & backup)? Says only yes / no, how many folders are
// protected and whether Velora's own settings are locked out after wrong passwords - never a password or a check of one. The laptop's own window only.
using System;
using System.IO;

namespace SecureFolder
{
    internal sealed partial class VeloraServer
    {
        private void MasterStatus(HttpReq r, Stream s, bool keep, string kind)
        {
            if (r.Remote || kind == "phone") { Http.JsonReply(s, r, 403, "{\"error\":\"Do this on the laptop.\"}", keep); return; }
            string set = "false", folders = "0", locked = "false", helper = "true";
            try { string[] st = Helper.Call("MASTERSTATE"); set = st[0] == "1" ? "true" : "false"; folders = st.Length > 1 ? st[1] : "0"; locked = st.Length > 2 && st[2] == "1" ? "true" : "false"; }
            catch (HelperError) { helper = "false"; }
            catch (HelperUnavailable) { helper = "false"; }
            Http.JsonReply(s, r, 200, "{\"set\":" + set + ",\"folders\":" + folders + ",\"locked\":" + locked + ",\"helper\":" + helper + "}", keep);
        }
    }
}
