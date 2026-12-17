// Velora - Agent.Home.cs (6.8.10, step E): the laptop's side of the home-network judge (core/HomeJudge.cs).
// "This is my home network" in Settings > Network can only START the question; the answer is a native Velora window on this PC (Yes / No),
// like Unblock and the new-key question. A page, a phone or a guest clicking cannot mark a network. Nothing here opens a door.
using System;
using System.Windows.Forms;

namespace SecureFolder
{
    internal sealed partial class Agent
    {
        /// <summary>Gives the judge the activity log (no network names or hardware addresses are ever passed to it) and the one notice it may show.</summary>
        private void BindHomeJudge()
        {
            HomeJudge.Log = (title, text) => LogEvent(null, title, text);
            HomeJudge.OnRouterDifferent = () => Notify("Looks like your home network but the router is different. Click here to say whether it is still your home.", ToolTipIcon.Info, "#/settings/network");
        }

        /// <summary>Runs on the window thread (posted by IVeloraHost.Ask). p.Info = the name of the connected network the owner chose.</summary>
        private void HomeAsk(VeloraPrompt p)
        {
            try
            {
                HomeNet n = HomeJudge.Find(p.Info ?? "");
                if (n == null) { p.Finish("error", "That network is not connected any more."); return; }
                if (!n.Verdict.CanMark) { p.Finish("refused", n.Verdict.Text); return; }          // refusals never even reach a question
                string print = HomeJudge.Print(n.Facts);
                string[] t = HomeJudge.AskText(n);
                using (Form owner = new Form())
                {
                    owner.TopMost = true; owner.ShowInTaskbar = false; owner.StartPosition = FormStartPosition.CenterScreen; owner.Size = new System.Drawing.Size(1, 1);
                    owner.Show(); owner.Activate();
                    activeDialog = owner;
                    try
                    {
                        bool yes = NoteForm.Ask(owner, t[0], Glyph.Shield, t[1], t[2], t[3], t[4]);
                        if (!yes) { p.Finish("refused", "You did not mark it."); return; }
                        string err = HomeJudge.MarkNow(p.Info ?? "", print);                       // checks everything again after the Yes (the network may have changed)
                        if (err != null) { p.Finish("error", err); return; }
                        p.Finish("allowed", "");
                    }
                    finally { activeDialog = null; }
                }
            }
            catch (Exception ex) { Diag.Note("Agent.Home", ex); p.Finish("error", "The question could not be shown."); }
        }
    }
}
