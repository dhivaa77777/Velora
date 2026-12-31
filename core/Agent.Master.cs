// Velora 7.0.0 - Agent.Master.cs: the native windows behind the Velora master password.
//   * Settings > Security & backup > Velora master password: set / change / remove (a page can start the question but cannot answer it: the passwords are typed here,
//     in a Velora window on this PC, and checked by the helper - Service.Master.cs).
//   * The ONE-TIME OFFER: the first time Velora starts after the master password was added - a fresh install (right after installing, before the first folder is
//     protected) or the first start after an update of an older Velora - this window asks whether to set one now. "Not now" is a complete answer: the helper
//     records that it was offered (MASTEROFFERED) so it never nags; Settings stays the place to set it later.
// The master password is for changes to Velora itself and never opens a folder. To set, change or remove it you type the current master password or the Open
// password of ANY protected folder (so a forgotten master password is replaced with a folder's password); on a fresh install, with no folder yet, nothing is needed.
using System;
using System.Windows.Forms;

namespace SecureFolder
{
    internal sealed partial class Agent
    {
        /// <summary>The set / change window. offer = the one-time offer (explains itself, "Not now"). True when the master password was set.</summary>
        private bool MasterSetWindow(Form owner, bool offer)
        {
            bool master;
            AppAuthState state = AppAuth.Check(out master);
            if (state == AppAuthState.Error)
            {
                NoteForm.Tell(owner, "Velora", Glyph.Lock, "Cannot check right now",
                    "Velora's helper could not be reached, so this cannot be confirmed safely. Nothing was changed - try again in a moment.");
                return false;
            }
            bool needed = state == AppAuthState.Required;
            string[] labels = needed ? new string[] { AppAuth.Label(master), "New master password", "New master password again" } : new string[] { "New master password", "New master password again" };
            int o = needed ? 1 : 0;
            string title = offer ? "Protect Velora itself with a master password" : master ? "Change the master password" : "Set a master password";
            string message = offer
                ? "Velora now has a password of its own: the master password. Each folder you protect keeps its own password, the only key to that folder's files. The master password is separate: it confirms changes to Velora itself (unblocking a Wi-Fi network, protecting another folder, the panic key). It never opens a folder.\n\nChoose one now, different from your folders' passwords (8+ characters, letters and numbers)" + (needed ? ", and type the Open password of any folder you protect to show it is you" : "") + ". You can also do this later in Settings > Security & backup."
                : "The master password is for Velora itself (unblocking a Wi-Fi network, protecting another folder, the panic key). It never opens a folder: each folder keeps its own password, and the master password must be different from all of them (8+ characters, letters and numbers).";
            using (PasswordForm f = new PasswordForm("Velora", Glyph.Lock, title, message, null, labels,
                offer ? "Set master password" : master ? "Change it" : "Set it", offer ? "Not now" : "Cancel", null,
                v => v[o] != v[o + 1] ? "The two new passwords are not the same." : Helper.Try("MASTERSET", v[o], needed ? v[0] : ""), null))
                return f.ShowDialog(owner) == DialogResult.OK;
        }

        /// <summary>Runs on the window thread (posted by IVeloraHost.Ask). p.Info = "set" (also used to change) or "clear".</summary>
        private void MasterAsk(VeloraPrompt p)
        {
            try
            {
                using (Form owner = new Form())
                {
                    owner.TopMost = true; owner.ShowInTaskbar = false; owner.StartPosition = FormStartPosition.CenterScreen; owner.Size = new System.Drawing.Size(1, 1);
                    owner.Show(); owner.Activate();
                    activeDialog = owner;
                    try
                    {
                        if (helperDown) { p.Finish("error", "The Velora helper is not running, so passwords cannot be checked."); return; }
                        bool master;
                        AppAuthState state = AppAuth.Check(out master);
                        if (state == AppAuthState.Error) { p.Finish("error", "Velora's helper could not be reached, so this cannot be checked right now."); return; }
                        bool done;
                        if (p.Info == "clear")
                        {
                            if (!master) { p.Finish("error", "There is no master password to remove."); return; }
                            using (PasswordForm f = new PasswordForm("Velora", Glyph.Lock, "Remove the master password",
                                "After this, changes to Velora itself are confirmed with the Open password of any folder you protect. Folders keep their own passwords.", null,
                                new string[] { AppAuth.Label(true) }, "Remove it", "Cancel", null, v => Helper.Try("MASTERCLEAR", v[0]), null))
                                done = f.ShowDialog(owner) == DialogResult.OK;
                        }
                        else done = MasterSetWindow(owner, false);
                        if (!done) { p.Finish("cancelled", "Nothing was changed."); return; }
                        p.Finish("allowed", "");
                    }
                    finally { activeDialog = null; }
                }
            }
            catch (Exception ex) { Diag.Note("Agent.Master", ex); p.Finish("error", "The question could not be shown."); }
        }

        /// <summary>Runs once, on the window thread, when Velora first reaches its helper after start (before the first-folder window of a fresh install).</summary>
        private void OfferMaster()
        {
            try
            {
                if (exiting || helperDown || activeDialog != null || !AppAuth.ShouldOffer()) return;
                using (Form owner = new Form())
                {
                    owner.TopMost = true; owner.ShowInTaskbar = false; owner.StartPosition = FormStartPosition.CenterScreen; owner.Size = new System.Drawing.Size(1, 1);
                    owner.Show(); owner.Activate();
                    activeDialog = owner;
                    try { if (!MasterSetWindow(owner, true)) Helper.Try("MASTEROFFERED"); }          // set, or "Not now": either way it is not asked again by itself
                    finally { activeDialog = null; }
                }
            }
            catch (Exception ex) { Diag.Note("Agent.Master", ex); }
        }
    }
}
