// SecureFolder - Forms.cs
// The windows the user sees. None of them checks a password itself: every check is sent to the SYSTEM helper.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace SecureFolder
{
    /// <summary>
    /// One window for every password question: opening a folder, approving a paste/copy (one or two passwords),
    /// and confirming settings changes. <c>submit</c> receives the typed passwords and returns null or an error.
    /// </summary>
    internal sealed class PasswordForm : DialogBase
    {
        private readonly TextBox[] boxes;
        private readonly Label err;
        private readonly BusyBar busyBar;     // 5.2.1: a Veil shimmer while the password is checked
        private readonly Func<string[], string> submit;
        public string[] Entered;
        public bool Allowed;

        public PasswordForm(string caption, string glyph, string title, string message, List<string> items,
            string[] labels, string okText, string cancelText, string rejectNote, Func<string[], string> submit, Action forgot)
            : base(caption)
        {
            this.submit = submit;
            ContentWidth = 380;                                        // 5.2.1: a little wider, room for the eye button
            AddHeader(glyph, title);
            AddText(message, true);
            if (items != null && items.Count > 0)
            {
                List<string> lines = new List<string>();
                for (int i = 0; i < items.Count && i < 6; i++) lines.Add("• " + items[i]);
                if (items.Count > 6) lines.Add("• ... and " + (items.Count - 6) + " more");
                AddText(string.Join(Environment.NewLine, lines.ToArray()), false);
            }
            // 5.2.1: each password in a rounded field with its own eye button (show / hide) and a Caps Lock warning
            boxes = new TextBox[labels.Length];
            for (int i = 0; i < labels.Length; i++) boxes[i] = AddPasswordField(labels[i], ContentWidth).Box;
            busyBar = new BusyBar(ContentWidth); busyBar.Margin = new Padding(0, 6, 0, 0);
            Stack.Controls.Add(busyBar);
            err = AddError();
            if (forgot != null) AddLink("Forgot password?").LinkClicked += (s, e) => { TopMost = false; forgot(); TopMost = true; boxes[0].Focus(); };
            if (rejectNote != null) AddText(rejectNote, true).ForeColor = Theme.Error;
            Button[] b = AddButtons(okText, cancelText);
            buttons = b;
            b[0].Click += (s, e) => Submit();
            b[1].Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            AcceptButton = b[0]; CancelButton = b[1];
        }

        private readonly Button[] buttons;
        private bool busy, closeWhileBusy;

        /// <summary>True when the window was asked to close (left the folder, Win+L...) while a correct password was being processed.</summary>
        public bool AbortRequested;

        protected override void OnShown(EventArgs e) { base.OnShown(e); boxes[0].Focus(); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // A check (or an opening) that is under way always finishes first, so the app and the helper agree on
            // whether the folder is open.
            if (busy) { e.Cancel = true; closeWhileBusy = true; return; }
            base.OnFormClosing(e);
        }

        private void Submit()
        {
            if (busy) return;
            string[] v = new string[boxes.Length];
            for (int i = 0; i < boxes.Length; i++) v[i] = boxes[i].Text;
            // The check runs on a worker thread: this window (and every other SecureFolder window) keeps responding.
            busy = true; closeWhileBusy = false;
            Cursor = Cursors.WaitCursor;
            foreach (TextBox t in boxes) t.ReadOnly = true;
            foreach (Button bt in buttons) bt.Enabled = false;
            err.ForeColor = Theme.SubText; err.Text = "Checking...";
            busyBar.Running = true;
            string msg = null; Exception fail = null;
            System.Threading.Thread worker = new System.Threading.Thread(() => { try { msg = submit(v); } catch (Exception ex) { fail = ex; } });
            worker.IsBackground = true;
            worker.Start();
            while (!worker.Join(25)) Application.DoEvents();
            busy = false;
            if (IsDisposed) return;
            busyBar.Running = false;
            Cursor = Cursors.Default;
            foreach (TextBox t in boxes) t.ReadOnly = false;
            foreach (Button bt in buttons) bt.Enabled = true;
            err.ForeColor = Theme.Error; err.Text = "";
            if (fail != null) msg = fail.Message;
            if (msg == null) { Entered = v; Allowed = true; AbortRequested = closeWhileBusy; DialogResult = DialogResult.OK; Close(); return; }
            if (closeWhileBusy) { DialogResult = DialogResult.Abort; Close(); return; }
            err.Text = msg;
            boxes[boxes.Length - 1].SelectAll(); boxes[boxes.Length - 1].Focus();
        }

        // ---------- common uses ----------
        /// <summary>7.0.0: the password of Velora itself - the master password, or the Open password of ANY protected folder. Null = cancelled. Returns "" when there is nothing to check against yet.</summary>
        public static string AskApp(IWin32Window owner, string title, string message)
        {
            bool master;
            AppAuthState state = AppAuth.Check(out master);
            if (state == AppAuthState.NotRequired) return "";
            if (state == AppAuthState.Error)
            {
                NoteForm.Tell(owner, "Velora", Glyph.Lock, "Cannot check right now",
                    "Velora's helper could not be reached, so this cannot be confirmed safely. Nothing was changed - try again in a moment.");
                return null;
            }
            using (PasswordForm p = new PasswordForm("Velora", Glyph.Lock, title, message, null,
                new string[] { AppAuth.Label(master) }, "OK", "Cancel", null,
                v => Helper.Try("APPVERIFY", v[0]), null))
            {
                return (owner == null ? p.ShowDialog() : p.ShowDialog(owner)) == DialogResult.OK ? p.Entered[0] : null;
            }
        }

        public static string AskOpen(IWin32Window owner, FolderInfo f, string title, string message)
        {
            using (PasswordForm p = new PasswordForm("Velora", Glyph.Lock, title, message, null,
                new string[] { "Open password" }, "OK", "Cancel", null,
                v => Helper.Try("VERIFY", f.FolderPath, ((int)PwKind.Open).ToString(), v[0]),
                f.RecoveryEnabled ? (Action)(() => RecoveryForm.Run(owner, f, PwKind.Open)) : null))
            {
                return (owner == null ? p.ShowDialog() : p.ShowDialog(owner)) == DialogResult.OK ? p.Entered[0] : null;
            }
        }
    }

    internal static class FolderRules
    {
        /// <summary>Runs in your account (so "Desktop", "Documents" etc. are yours).</summary>
        public static string Check(string f, List<FolderInfo> existing)
        {
            if (f.Length == 0) return "Please choose a folder.";
            string full;
            try { full = Path.GetFullPath(f).TrimEnd('\\'); } catch { return "That is not a valid folder path."; }
            if (!Directory.Exists(full)) return "That folder does not exist.";
            if (Path.GetPathRoot(full).TrimEnd('\\').Equals(full, StringComparison.OrdinalIgnoreCase)) return "A whole drive cannot be protected. Choose a folder.";
            string sys = HelperService.SystemPathProblem(full);      // same rules the helper enforces (incl. folders that CONTAIN system folders)
            if (sys != null) return sys;
            if (full.StartsWith(@"\\")) return "Network folders are not supported.";
            try
            {
                DriveInfo d = new DriveInfo(Path.GetPathRoot(full));
                if (!string.Equals(d.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
                    return "The folder must be on an NTFS drive (this drive is " + d.DriveFormat + ").";
            }
            catch (System.Exception dx) { Diag.Note("Forms", dx); }
            Environment.SpecialFolder[] forbidden = {
                Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.Desktop, Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolder.CommonApplicationData };
            foreach (Environment.SpecialFolder sf in forbidden)
            {
                string p = Environment.GetFolderPath(sf).TrimEnd('\\');
                if (p.Length == 0) continue;
                if (full.Equals(p, StringComparison.OrdinalIgnoreCase)) return "This system folder cannot be protected. Create a folder inside it instead.";
                if ((sf == Environment.SpecialFolder.Windows || sf.ToString().StartsWith("ProgramFiles") || sf == Environment.SpecialFolder.CommonApplicationData)
                    && full.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase)) return "Folders inside Windows, Program Files or ProgramData cannot be protected.";
            }
            if (full.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Folders inside OneDrive are not supported (sync would upload the hidden vault). Choose a local folder.";
            string cloud = ProtectOptions.On("cloudwarn") ? ProtectOptions.CloudName(full) : null;      // 6.0: the same for the other sync services (a Settings switch)
            if (cloud != null)
                return "This folder is inside " + cloud + ". Sync could upload or damage the hidden vault. Choose a local folder (or switch off \"Warn about cloud-synced folders\" in Settings > Security & backup).";
            if (existing != null)
                foreach (FolderInfo o in existing)
                {
                    if (o.FolderPath.Equals(full, StringComparison.OrdinalIgnoreCase)) return "This folder is already protected.";
                    if (ExplorerMonitor.IsInside(full, o.FolderPath)) return "This folder is inside \"" + o.Name + "\", which is already protected.";
                    if (ExplorerMonitor.IsInside(o.FolderPath, full)) return "This folder contains \"" + o.Name + "\", which is already protected.";
                }
            return null;
        }
    }

    /// <summary>What the folder manager needs from the background agent.</summary>
    internal interface IFolderHost
    {
        List<FolderInfo> Folders { get; }
        int IdleMinutes { get; }
        void Refresh();
        string RemoveFolder(FolderInfo f, string openPw);
        void RunUninstaller();
        string Hotkey { get; }
        bool HotkeyFree(string spec);
        void OpenFolder(FolderInfo f);
        void LockFolder(FolderInfo f);
        void LockEverything();
        /// <summary>Opens "Browse &amp; search" for the folder (asks its Open password first if it is locked).</summary>
        void Browse(FolderInfo f);
        /// <summary>Opens the folder as the Muse gallery on http://127.0.0.1 (asks its Open password first if it is locked).</summary>
        void OpenMuse(FolderInfo f);
        /// <summary>True while the Muse Door is open on this folder.</summary>
        bool MuseOpen(FolderInfo f);
    }

    /// <summary>Settings: the protected folders and what you can do with each.</summary>
    internal sealed class ManagerForm : DialogBase
    {
        private readonly IFolderHost host;
        private readonly ListBox list;

        public ManagerForm(IFolderHost host) : base("Velora - Settings")
        {
            this.host = host;
            AddHeader(Glyph.Settings, "Protected folders");
            AddText("Each folder has one password: it opens the folder. Changing a folder needs that password.", true);
            list = new ListBox();
            list.Width = ContentWidth; list.Height = 110; list.IntegralHeight = false;
            list.BackColor = Theme.Surface; list.ForeColor = Theme.Text; list.BorderStyle = BorderStyle.FixedSingle;
            list.Font = Theme.Body; list.Margin = new Padding(0, 4, 0, 6);
            Stack.Controls.Add(list);

            AddLink("+  Protect another folder...").LinkClicked += (s, e) => AddNew();
            AddLink("Change the password or PIN of the selected folder...").LinkClicked += (s, e) =>
                WithSelected((f, pw) => { using (ChangePasswordForm d = new ChangePasswordForm(f, pw)) d.ShowDialog(this); });
            AddLink("Recovery code of the selected folder...").LinkClicked += (s, e) =>
                WithSelected((f, pw) => { using (ChangeRecoveryForm d = new ChangeRecoveryForm(f, pw)) d.ShowDialog(this); });
            AddLink("Folder options (hardened lock, encryption, hide, auto-lock)...").LinkClicked += (s, e) =>
                WithSelected((f, pw) => { using (FolderOptionsForm d = new FolderOptionsForm(f, pw)) d.ShowDialog(this); });
            AddLink("Activity log...").LinkClicked += (s, e) => WithSelected((f, pw) =>
            {
                string[] lines;
                try { lines = Helper.Call("GETLOG", f.FolderPath, pw); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Velora"); return; }
                using (LogForm d = new LogForm(lines)) d.ShowDialog(this);
            });
            AddLink("Backup / recovery kit (export or import)...").LinkClicked += (s, e) =>
            {
                if (host.Folders.Count == 0) { using (KitForm d = new KitForm(host, null, null)) d.ShowDialog(this); Fill(); return; }
                WithSelected((f, pw) => { using (KitForm d = new KitForm(host, f, pw)) d.ShowDialog(this); });
            };
            AddLink("Panic key (" + PanicKey.Describe(host.Hotkey) + ") and default auto-lock...").LinkClicked += (s, e) =>
            {
                string pw = PasswordForm.AskApp(this, "Panic key & auto-lock", "These settings belong to Velora itself. Enter the master password, or the Open password of any folder you protect.");
                if (pw == null) return;
                using (GlobalForm d = new GlobalForm(host, "*", pw)) d.ShowDialog(this);
            };
            LinkLabel remove = AddLink("Remove protection from the selected folder...");
            remove.LinkColor = Theme.Error;
            remove.LinkClicked += (s, e) => RemoveSelected();

            Button[] b = AddButtons("Close");
            b[0].Click += (s, e) => Close();
            CancelButton = b[0];
            Fill();
        }

        private void Fill()
        {
            list.Items.Clear();
            foreach (FolderInfo f in host.Folders)
                list.Items.Add(f.Name + (f.Missing ? "  [not found]" : (f.Unlocked ? "  [unlocked]" : "  [locked]"))
                    + (f.Encrypted ? " [encrypted]" : "") + (f.Hardened ? "" : " [basic lock]") + "   " + f.FolderPath);
            if (list.Items.Count > 0) list.SelectedIndex = 0;
        }

        private void WithSelected(Action<FolderInfo, string> action)
        {
            if (list.SelectedIndex < 0 || list.SelectedIndex >= host.Folders.Count)
            { MessageBox.Show(this, "Select a folder first.", "Velora"); return; }
            FolderInfo f = host.Folders[list.SelectedIndex];
            string pw = PasswordForm.AskOpen(this, f, "\"" + f.Name + "\"", "Enter this folder's Open password to continue.");
            if (pw == null) return;
            action(f, pw);
            host.Refresh();
            Fill();
        }

        private void RemoveSelected()
        {
            WithSelected((f, pw) =>
            {
                bool last = host.Folders.Count == 1;
                if (MessageBox.Show(this, "Remove protection from \"" + f.Name + "\"?\n\nIts files are put back as a normal folder.", "Velora",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                string r = host.RemoveFolder(f, pw);
                if (r != null) { MessageBox.Show(this, r, "Velora", MessageBoxButtons.OK, MessageBoxIcon.Error); return; }
                if (last && MessageBox.Show(this, "No folders are protected any more.\n\nUninstall Velora from this PC? (Windows will ask for administrator approval.)",
                        "Velora", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    host.RunUninstaller();
            });
        }

        private void AddNew()
        {
            // Protecting another folder needs the master password, or the Open password of ANY folder you already protect (7.0.0).
            if (host.Folders.Count > 0)
            {
                string pw = PasswordForm.AskApp(this, "Protect another folder",
                    "To protect another folder, first enter the master password, or the Open password of any folder you already protect.");
                if (pw == null) return;
                using (AddFolderForm a = new AddFolderForm(host.Folders, "*", pw))
                    if (a.ShowDialog(this) != DialogResult.OK) return;
            }
            else
            {
                using (AddFolderForm a = new AddFolderForm(host.Folders))
                    if (a.ShowDialog(this) != DialogResult.OK) return;
            }
            host.Refresh();
            Fill();
            list.SelectedIndex = list.Items.Count - 1;
        }
    }
}
