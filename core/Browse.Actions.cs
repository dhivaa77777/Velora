// SecureFolder - Browse.Actions.cs
// Part of class BrowseForm (split from Browse.cs for readability: the code is unchanged). 
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace SecureFolder
{
    internal sealed partial class BrowseForm
    {
        // ---------------- actions ----------------
        private Entry Selected()
        {
            return list.SelectedItems.Count > 0 ? list.SelectedItems[0].Tag as Entry : null;
        }

        private void FocusFirst()
        {
            if (list.Items.Count == 0 || !(list.Items[0].Tag is Entry)) return;
            list.Focus();
            if (list.SelectedItems.Count == 0) { list.Items[0].Selected = true; list.Items[0].Focused = true; }
            list.SelectedItems[0].EnsureVisible();
        }

        private void UpdateButtons()
        {
            Entry e = Selected();
            bOpen.Enabled = e != null;
            bExplorer.Enabled = true;
            bOpen.BackColor = bOpen.Enabled ? Theme.Accent : Theme.Surface;
            bOpen.ForeColor = bOpen.Enabled ? Theme.AccentText : Theme.SubText;
        }

        private void OpenSelected()
        {
            Entry e = Selected();
            if (e == null) return;
            if (!File.Exists(e.Path) && !Directory.Exists(e.Path)) { status.Text = "\"" + Path.GetFileName(e.Path) + "\" is no longer there."; return; }
            if (e.IsDir) { Navigate(e.Path); return; }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(e.Path);
                psi.UseShellExecute = true;
                psi.WorkingDirectory = Path.GetDirectoryName(e.Path);
                Process.Start(psi);
                status.Text = "Opened \"" + Path.GetFileName(e.Path) + "\".";
            }
            catch (Exception ex) { status.Text = "Could not open \"" + Path.GetFileName(e.Path) + "\": " + ex.Message; }
        }

        /// <summary>Opens File Explorer at the selected item (selected there), or at the current folder.</summary>
        private void ShowInExplorer()
        {
            Entry e = Selected();
            try
            {
                if (e != null && (File.Exists(e.Path) || Directory.Exists(e.Path))) Process.Start("explorer.exe", "/select,\"" + e.Path + "\"");
                else Process.Start("explorer.exe", "\"" + current + "\"");
            }
            catch (System.Exception dx) { Diag.Note("Browse.Actions", dx); }
        }
    }
}
