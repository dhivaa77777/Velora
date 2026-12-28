// Velora - Agent.Atelier.cs (7.5.0, owner): the native window Atelier needs.
//   atelier-folder   "Browse" when saving a video: choose the folder. Only the path goes back to the page that asked.
using System;
using System.Windows.Forms;

namespace SecureFolder
{
    internal sealed partial class Agent
    {
        private void AtelierAsk(VeloraPrompt p)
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
                        using (FolderBrowserDialog d = new FolderBrowserDialog())
                        {
                            d.Description = "Choose the folder for your Atelier video. A video saved outside a protected folder is not protected.";
                            d.ShowNewFolderButton = true;
                            d.SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                            if (d.ShowDialog(owner) != DialogResult.OK) p.Finish("cancelled", "No folder was chosen.");
                            else
                            {
                                string why = AtelierEngine.CheckOutside(d.SelectedPath);
                                if (why == null) p.Finish("allowed", "", "{\"path\":" + Http.Json(d.SelectedPath) + "}");
                                else p.Finish("error", why);
                            }
                        }
                    }
                    finally { activeDialog = null; }
                }
            }
            catch (Exception ex) { Program.Trace("atelier folder question failed: " + ex.Message); p.Finish("error", ex.Message); }
        }
    }
}
