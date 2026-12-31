// Velora 6.3 - Agent.Beam.cs: the laptop's native windows for Beam (the page can only ASK for them; what is chosen in them never passes through the page):
//   beam-allow   "Allow these files?" - one question for a whole batch a paired phone wants to send
//   beam-inbox   choose the Inbox folder (never a protected or system folder: BeamEngine.CheckInbox decides)
//   beam-pick    choose files to send to the phone (BeamEngine.Offer turns the chosen paths into an offer)
//   beam-open    show the Inbox in Windows Explorer
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace SecureFolder
{
    internal sealed partial class Agent
    {
        /// <summary>6.5: files dropped on the Beam page become an offer to the phone, with exactly the checks of "Choose files" (protected folders refused; the phone still has to accept).</summary>
        private string[] BeamDropped(List<string> paths)
        {
            VeloraServer srv = server;
            if (srv == null) return new string[] { "error", "Velora is not ready." };
            BeamBatch made;
            BeamResult res = srv.Beam.Offer(paths, out made);
            if (res.Code == 200) return new string[] { "allowed", made != null ? made.Message : "" };
            return new string[] { "error", res.Error };
        }

        /// <summary>Runs on the window thread (posted by IVeloraHost.Ask).</summary>
        private void BeamAsk(VeloraPrompt p)
        {
            VeloraServer srv = server;
            if (srv == null) { p.Finish("error", "Velora is not ready."); return; }
            BeamEngine beam = srv.Beam;
            try
            {
                using (Form owner = new Form())
                {
                    owner.TopMost = true; owner.ShowInTaskbar = false; owner.StartPosition = FormStartPosition.CenterScreen; owner.Size = new System.Drawing.Size(1, 1);
                    owner.Show(); owner.Activate();
                    activeDialog = owner;
                    try
                    {
                        if (p.Kind == "beam-allow")
                        {
                            bool yes = NoteForm.Ask(owner, "Velora - Allow these files?", Glyph.Shield, "Allow these files?",
                                (p.Info ?? "A phone wants to send files.") + "\n\nChoose Yes only if YOU are sending them from YOUR phone just now.", "Yes, receive them", "No", beam.ThumbsFor(p));
                            p.Finish(yes ? "allowed" : "refused", yes ? "" : "You said no.");
                            LogEvent(null, yes ? "Beam: files allowed" : "Beam: files refused", "A paired phone asked to send files with Beam. Result: " + (yes ? "ALLOWED." : "REFUSED."));
                        }
                        else if (p.Kind == "beam-inbox")
                        {
                            using (FolderBrowserDialog d = new FolderBrowserDialog())
                            {
                                d.Description = "Choose the Beam Inbox: the folder where files from your phone are saved. Pick an ordinary folder (a protected folder is refused).";
                                d.ShowNewFolderButton = true;
                                string cur = beam.Inbox;
                                d.SelectedPath = cur.Length > 0 && Directory.Exists(cur) ? cur : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                                if (d.ShowDialog(owner) != DialogResult.OK) { p.Finish("cancelled", "No folder was chosen."); }
                                else
                                {
                                    string why = beam.SetInbox(d.SelectedPath);
                                    if (why == null) { p.Finish("allowed", ""); LogEvent(null, "Beam: Inbox chosen", "The Beam Inbox folder was chosen on this PC."); }
                                    else p.Finish("error", why);
                                }
                            }
                        }
                        else if (p.Kind == "beam-pick")
                        {
                            using (OpenFileDialog d = new OpenFileDialog())
                            {
                                d.Title = "Choose the files to send to your phone"; d.Multiselect = true; d.CheckFileExists = true; d.RestoreDirectory = true;
                                if (d.ShowDialog(owner) != DialogResult.OK || d.FileNames.Length == 0) p.Finish("cancelled", "No files were chosen.");
                                else
                                {
                                    BeamBatch made;
                                    BeamResult res = beam.Offer(new List<string>(d.FileNames), out made);
                                    if (res.Code == 200) p.Finish("allowed", made != null ? made.Message : "");
                                    else p.Finish("error", res.Error);
                                }
                            }
                        }
                        else if (p.Kind == "beam-open")
                        {
                            string inb = beam.Inbox;
                            if (inb.Length == 0 || !Directory.Exists(inb)) p.Finish("error", "The Inbox folder is not there.");
                            else
                            {
                                // 7.6.3: "open the folder it arrived in" - p.Info is a page's own say-so, so it is trusted only once it is shown to be a
                                // real subfolder of the Inbox itself, however many levels deep (Preserve Subfolders can nest it), never ".." or an
                                // absolute path smuggled past Path.Combine - GetFullPath resolves those first, so the prefix check below cannot be fooled.
                                string target = inb;
                                string sub = p.Info;
                                if (!string.IsNullOrEmpty(sub))
                                {
                                    string full = null;
                                    try { full = Path.GetFullPath(Path.Combine(inb, sub)); } catch { }
                                    string inbFull = Path.GetFullPath(inb).TrimEnd('\\');
                                    bool inside = full != null && (string.Equals(full, inbFull, StringComparison.OrdinalIgnoreCase) || full.StartsWith(inbFull + "\\", StringComparison.OrdinalIgnoreCase));
                                    if (inside && Directory.Exists(full)) target = full;
                                }
                                Process.Start("explorer.exe", "\"" + target + "\""); p.Finish("allowed", "");
                            }
                        }
                        else p.Finish("error", "Unknown question.");
                    }
                    finally { activeDialog = null; }
                }
            }
            catch (Exception ex) { Program.Trace("beam question failed: " + ex.Message); p.Finish("error", ex.Message); }
            Changed();
        }
    }
}
