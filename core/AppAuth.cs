// Velora 7.0.0 - AppAuth.cs: asking for the password of VELORA ITSELF (see Service.Master.cs).
// Changes to Velora itself (unblocking a Wi-Fi network, protecting another folder, the panic key and default auto-lock, the master password) are confirmed with
// the master password OR the Open password of ANY one protected folder - never with "the first folder's" password. Folders keep their own passwords for
// themselves; the master password can never open one. Without a master password and without any protected folder there is nothing to ask.
using System;
using System.Windows.Forms;

namespace SecureFolder
{
    internal static class AppAuth
    {
        /// <summary>True when something is there to check a password against (a master password, or at least one protected folder). master = a master password is set.</summary>
        public static bool Needed(out bool master)
        {
            master = false;
            try
            {
                string[] s = Helper.Call("MASTERSTATE");
                master = s.Length > 0 && s[0] == "1";
                int folders = 0; if (s.Length > 1) int.TryParse(s[1], out folders);
                return master || folders > 0;
            }
            catch (HelperError) { return false; }
            catch (HelperUnavailable) { return false; }
        }

        public static bool Needed() { bool m; return Needed(out m); }

        /// <summary>True the first time only: no master password is set and the offer to set one was never shown (a fresh install, or the first start after an update from before 7.0.0).</summary>
        public static bool ShouldOffer()
        {
            try
            {
                string[] s = Helper.Call("MASTERSTATE");
                return s.Length > 3 && s[0] == "0" && s[3] == "0";
            }
            catch (HelperError) { return false; }          // an older helper does not know the question: nothing is offered
            catch (HelperUnavailable) { return false; }
        }

        public static string Label(bool master) { return master ? "Master password (or any folder's Open password)" : "Open password of any protected folder"; }
    }
}
