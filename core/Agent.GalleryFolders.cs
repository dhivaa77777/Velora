// Velora - Agent.GalleryFolders.cs (5.1.1): the agent's side of Settings > Gallery folders (the choices: GalleryChoice.cs).
// The server asks for the folders and tells the agent when a choice changed; the gallery follows at once.
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace SecureFolder
{
    internal sealed partial class Agent : IGalleryFolders
    {
        List<string[]> IGalleryFolders.GalleryFolders()
        {
            return OnUi(() =>
            {
                List<string[]> list = new List<string[]>();
                foreach (Guarded g in guarded)
                {
                    bool missing = g.Missing || g.Info.Missing, open = !missing && g.Authorized;
                    list.Add(new[] { Http.FolderId(g.Root), g.Info.Name, missing ? "missing" : open ? "open" : "locked", open ? g.Root : null });
                }
                return list;
            });
        }

        void IGalleryFolders.GalleryChoiceChanged(string folderId)
        {
            Post(() =>
            {
                Guarded g = ById(folderId);
                if (g != null && museFolder == g && muse != null)
                {
                    if (!GalleryChoice.Shows(folderId)) CloseMuse("Its pictures were taken out of the gallery in Settings > Gallery folders.");
                    else muse.ReloadChoice();
                }
                Changed();
            });
        }

        /// <summary>5.1.1: a folder whose pictures are not in the gallery never opens there (it opens and locks as usual).</summary>
        private bool GalleryRefused(Guarded g)
        {
            if (GalleryChoice.Shows(Http.FolderId(g.Root))) return false;
            Notify("\"" + g.Info.Name + "\" is protected as usual, but its pictures are not shown in the gallery. Change this in Velora > Settings > Gallery folders.", ToolTipIcon.Info);
            return true;
        }
    }
}
