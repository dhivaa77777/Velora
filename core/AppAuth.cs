// Velora 7.0.0 - AppAuth.cs: asking for the password of VELORA ITSELF (see Service.Master.cs).
// Changes to Velora itself (unblocking a Wi-Fi network, protecting another folder, the panic key and default auto-lock, the master password) are confirmed with
// the master password OR the Open password of ANY one protected folder - never with "the first folder's" password. Folders keep their own passwords for
// themselves; the master password can never open one. Without a master password and without any protected folder there is nothing to ask.
using System;
using System.Windows.Forms;

namespace SecureFolder
{
    /// <summary>Required = a password must be checked. NotRequired = nothing is protected, so there is nothing to ask.
    /// Error = the helper could not be asked (a transient problem, not an answer) - every caller must treat this as
    /// Required (fail closed), never as NotRequired.</summary>
    internal enum AppAuthState { Required, NotRequired, Error }

    internal static class AppAuth
    {
        /// <summary>Whether something is there to check a password against (a master password, or at least one protected
        /// folder), or the helper could not say. master = a master password is set (only meaningful when the result is Required).</summary>
        public static AppAuthState Check(out bool master)
        {
            master = false;
            try
            {
                string[] s = Helper.Call("MASTERSTATE");
                master = s.Length > 0 && s[0] == "1";
                int folders = 0; if (s.Length > 1) int.TryParse(s[1], out folders);
                return (master || folders > 0) ? AppAuthState.Required : AppAuthState.NotRequired;
            }
            catch (HelperError) { return AppAuthState.Error; }
            catch (HelperUnavailable) { return AppAuthState.Error; }
        }

        public static AppAuthState Check() { bool m; return Check(out m); }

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
