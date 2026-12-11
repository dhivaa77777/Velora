// Velora 6.4 - Agent.Music.cs: the laptop's native window for "My songs" (the page can only ASK for it; the folder chosen never passes through the page):
//   music-add   choose a folder with songs (MusicLibrary.AddFolder decides: never a protected, Windows or network folder)
using System;
using System.IO;
using System.Windows.Forms;

namespace SecureFolder
{
    internal sealed partial class Agent
    {
        /// <summary>Runs on the window thread (posted by IVeloraHost.Ask).</summary>
        private void MusicAsk(VeloraPrompt p)
        {
            VeloraServer srv = server;
            if (srv == null) { p.Finish("error", "Velora is not ready."); return; }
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
                            d.Description = "Choose a folder with your songs (mp3, m4a, wav, flac ...). Velora only plays them and listens to them to find the beat - nothing is copied or changed. A protected folder is refused.";
                            d.ShowNewFolderButton = false;
                            d.SelectedPath = Directory.Exists(@"D:\Songs") ? @"D:\Songs" : Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
                            if (d.ShowDialog(owner) != DialogResult.OK) p.Finish("cancelled", "No folder was chosen.");
                            else
                            {
                                string why = srv.Music.AddFolder(d.SelectedPath);
                                if (why == null) { p.Finish("allowed", ""); LogEvent(null, "Songs: folder added", "A songs folder was added in Settings on this PC."); }
                                else p.Finish("error", why);
                            }
                        }
                    }
                    finally { activeDialog = null; }
                }
            }
            catch (Exception ex) { Program.Trace("songs question failed: " + ex.Message); p.Finish("error", ex.Message); }
            Changed();
        }
    }
}
