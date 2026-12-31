// Velora - Agent.Rejector.cs (6.8.6): the native window behind "Unblock" in Settings > Network > Wi-Fi rejector.
// A page can start the question but cannot answer it: the owner types an Open password of a protected folder here, on the PC, in a Velora
// window (checked by the helper like every password). Without any protected folder there is no password to ask, so the owner is asked to confirm.
// A guest who sits down at an unlocked Velora window therefore cannot unblock a network by clicking.
using System;
using System.Windows.Forms;

namespace SecureFolder
{
    internal sealed partial class Agent
    {
        /// <summary>Runs on the window thread (posted by IVeloraHost.Ask). p.Info = the id of the owner's entry.</summary>
        private void RejectorAsk(VeloraPrompt p)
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
                        bool yes;
                        if (helperDown)
                        {
                            NoteForm.Tell(owner, "Velora", Glyph.Shield, "Helper unavailable",
                                "The Velora helper is not running, so this cannot be unblocked safely right now. Try again in a moment.");
                            p.Finish("error", "The Velora helper is not running."); return;
                        }
                        AppAuthState state = AppAuth.Check();
                        if (state == AppAuthState.Error)
                        {
                            NoteForm.Tell(owner, "Velora", Glyph.Shield, "Cannot check right now",
                                "Velora's helper could not be reached, so this cannot be confirmed safely. Nothing was changed - try again in a moment.");
                            p.Finish("error", "The helper could not be reached."); return;
                        }
                        if (state == AppAuthState.Required)
                            yes = PasswordForm.AskApp(owner, "Unblock this network", "Enter the master password, or the Open password of any folder you protect, to let Velora use this network again.") != null;
                        else
                            yes = NoteForm.Ask(owner, "Velora - Unblock a network?", Glyph.Shield, "Unblock this network?",
                                "Velora will use this network again (phone door, Beam, the gallery on your phone).\n\nChoose Yes only if YOU want that.", "Yes, unblock it", "No");
                        if (!yes) { p.Finish("refused", "You did not unblock it."); return; }
                        bool removed = Rejector.Remove(p.Info ?? "");
                        if (!removed) { p.Finish("error", "That entry is not on the list any more."); return; }
                        LogEvent(null, "Wi-Fi rejector: a network was unblocked", "An entry was taken off the Wi-Fi rejector list in Settings, after the owner confirmed on this PC.");
                        try { PhoneServer door = phoneServer; if (door != null) System.Threading.ThreadPool.QueueUserWorkItem(_ => { try { door.Refresh(); } catch (Exception dx) { Diag.Note("Agent.Rejector", dx); } }); } catch (Exception dx) { Diag.Note("Agent.Rejector", dx); }
                        p.Finish("allowed", "");
                    }
                    finally { activeDialog = null; }
                }
            }
            catch (Exception ex) { Diag.Note("Agent.Rejector", ex); p.Finish("error", "The question could not be shown."); }
        }
    }
}
