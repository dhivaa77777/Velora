// SecureFolder - Agent.Muse.cs
// Part of class Agent: plugging an open folder's gallery into the Velora server and closing it (server: Agent.Velora.cs).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SecureFolder
{
    internal sealed partial class Agent
    {
        // ---------------- Muse Door ----------------
        /// <summary>Dashboard / tray "Open Muse": asks the Open password if it is locked, then opens the Muse Door in the browser.</summary>
        public void OpenMuse(FolderInfo f)
        {
            if (RefusedWhileResting()) return;                               // 5.1 battery rest
            Guarded g = guarded.Find(x => x.Root.Equals(f.FolderPath, StringComparison.OrdinalIgnoreCase));
            if (g == null || g.Missing) return;
            if (g.Authorized) { StartMuse(g); return; }
            if (g.MuseWanted) return;                                    // its password is already being asked
            if (activeDialog != null)
            {
                try { Theme.ForceForeground(activeDialog); } catch (System.Exception dx) { Diag.Note("Agent.Muse", dx); }
                Notify("Answer the Velora window that is already open first.", ToolTipIcon.Info);
                return;
            }
            g.MuseWanted = true;
            try { AskToEnter(g, false, true); }
            finally { g.MuseWanted = false; }
        }

        /// <summary>Plugs an unlocked folder's gallery into the Velora server (or shows it again). While it is open the folder counts as in use.</summary>
        private void StartMuse(Guarded g)
        {
            if (GalleryRefused(g)) return;                               // 5.1.1: its pictures are not in the gallery (GalleryChoice)
            EnsureServer();
            VeloraServer srv = server;
            if (srv == null) { Notify("Velora's app could not start, so the gallery cannot open.", ToolTipIcon.Error); return; }
            if (muse != null && museFolder == g && !muse.Closed)
            {
                if (pendingPrompt == null && !quietOpen) OpenVeloraWindow();   // asked from the tray / dashboard: show it
                return;
            }
            CloseMuse(muse != null ? "The gallery was opened for another folder." : null);   // one gallery at a time
            MuseDoor d = null;
            d = new MuseDoor(g.Root, g.Info.Name, Path.GetTempPath(), paths => MuseAskSave(g, d, paths));
            d.ChoiceId = Http.FolderId(g.Root);
            d.Phone = phone;
            d.OpenFolder = id => OnUi(() => { Guarded x = ById(id); return x != null && x.Authorized && !x.Missing && !x.Info.Missing ? x.Root : null; });   // 7.5.0: saving an Atelier video into another open folder
            d.Note = (title, detail) => LogEvent(g.Root, title, detail);
            d.MarkActiveNow();                 // the idle clock starts now: a folder opened from a phone while the PC has been idle for hours
                                                // must not be auto-locked at the next heartbeat (the PC's keyboard and mouse say "idle")
            try { d.StartMounted(srv.Port); }
            catch (Exception ex) { d.Dispose(); Notify("The gallery could not start: " + ex.Message, ToolTipIcon.Error); return; }
            muse = d; museFolder = g;
            srv.Mount(d, Http.FolderId(g.Root));
            g.MuseOpen = true;
            g.LastInside = DateTime.UtcNow;
            if (pendingPrompt == null && !quietOpen) OpenVeloraWindow();     // a page that asked is already open (or a phone: no window)
            UpdateTray();
            LogEvent(g.Root, "Opened in the gallery", "\"" + g.Info.Name + "\" was opened in Velora's gallery (this PC only, and paired phones).\nFolder: " + g.Root
                + "\nThe folder stays open while the gallery is open; it locks as usual when it closes.");
        }

        /// <summary>Closes the Muse Door (if open): the key stops working, the memory copies are dropped, and the page shows "locked".</summary>
        private void CloseMuse(string why)
        {
            MuseDoor d = muse;
            if (d == null) return;
            Guarded g = museFolder;
            muse = null; museFolder = null;
            VeloraServer srv = server;
            if (srv != null) srv.Unmount(); else try { d.Dispose(); } catch (System.Exception dx) { Diag.Note("Agent.Muse", dx); }
            if (g != null)
            {
                g.MuseOpen = false;
                g.LastInside = DateTime.UtcNow;       // leaving Muse locks the folder as usual (unless Explorer is still inside)
                if (why != null) LogEvent(g.Root, "Muse closed", "The gallery for \"" + g.Info.Name + "\" was closed.\n" + why);
            }
            UpdateTray();
        }
    }
}
