// SecureFolder - Agent.cs
// Runs in your Windows session (started at sign-in, restarted by the helper if it is ever killed).
// It watches Explorer, Save/Open boxes, the clipboard and the file system, shows the password windows,
// and asks the SYSTEM helper to check passwords and to lock/unlock vaults. For every protected folder:
//  * entering it while locked (Explorer tab or Save/Open box) -> Open password
//  * leaving it / being idle too long / Win+L / sign-out         -> locks
//  * anything new arriving inside   -> HELD first, then Paste-in password (Open + Paste-in if it was locked)
//  * anything copied/cut out        -> clipboard emptied first, then Copy-out password
//  * anything dragged/sent out      -> verified as really coming from the folder, HELD first, then Copy-out password
//  * a copy from protected folder A into protected folder B needs A's Copy-out AND B's Paste-in password
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SecureFolder
{
    internal sealed partial class Agent : ApplicationContext, IFolderHost
    {
        private sealed class Guarded
        {
            public FolderInfo Info;
            public Vault Vault;
            public PasteGuard Paste;
            public ArrivalLog Arrivals;                          // 7.1.1: listens while the folder is open, for Activity
            private bool authorized;
            public DateTime AuthorizedAt;                        // when it was last opened by you (stale status replies are ignored)
            public bool Authorized
            {
                get { return authorized; }
                set { if (value && !authorized) AuthorizedAt = DateTime.UtcNow; authorized = value; }
            }
            public bool LockPending, Missing;
            /// <summary>The dashboard's "Browse &amp; search" window is open on this folder (or its password is being asked).</summary>
            public bool BrowseWanted, BrowserOpen;
            public volatile Form BrowserForm;
            /// <summary>The Muse Door (localhost gallery) is open on this folder (or its password is being asked).</summary>
            public bool MuseWanted, MuseOpen;
            public bool InUseByApp { get { return BrowseWanted || BrowserOpen || MuseWanted || MuseOpen; } }
            public long SeenTamper;
            public int SeenAlerts;
            public int SeenFailures;
            public DateTime LastInside, PromptAfter, NextLockRetry, LastBusyNotice;
            public List<string> Tabs = new List<string>();
            public List<IntPtr> Dialogs = new List<IntPtr>();
            public readonly HashSet<IntPtr> Declined = new HashSet<IntPtr>();
            /// <summary>Exact (real) source paths whose Copy-out was approved, and until when.</summary>
            public readonly Dictionary<string, DateTime> ApprovedOut = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

            public string Root { get { return Info.FolderPath; } }

            public bool IsApprovedOut(string path)
            {
                DateTime exp;
                return (ApprovedOut.TryGetValue(path, out exp) && exp > DateTime.UtcNow)
                    || (ApprovedOut.TryGetValue(PathCanon.Real(path), out exp) && exp > DateTime.UtcNow);
            }

            public void ApproveOut(string path)
            {
                DateTime exp = DateTime.UtcNow.AddMinutes(10);
                ApprovedOut[path] = exp;
                ApprovedOut[PathCanon.Real(path)] = exp;
            }

            /// <summary>Folders an item could have been dragged from: the root and every folder a tab shows inside it.</summary>
            public List<string> Sources()
            {
                List<string> s = new List<string>(Tabs);
                if (!s.Contains(Root)) s.Add(Root);
                return s;
            }

            /// <summary>
            /// Every place inside the folder an item with this name exists (searched only while unlocked - a locked
            /// folder has nothing to copy). Time-limited so huge folders never freeze anything.
            /// </summary>
            public List<string> FindByName(string name)
            {
                List<string> r = new List<string>();
                foreach (string t in Sources()) { string p = Path.Combine(t, name); if (File.Exists(p) || Directory.Exists(p)) r.Add(p); }
                if (!Authorized || name.IndexOfAny(new char[] { '*', '?' }) >= 0) return r;
                // Walk folder by folder: the vault and the holding area deny listing on purpose, so a single
                // recursive search would stop at the first "access denied".
                Stopwatch sw = Stopwatch.StartNew();
                Queue<string> dirs = new Queue<string>();
                dirs.Enqueue(Root);
                while (dirs.Count > 0 && sw.ElapsedMilliseconds < 800 && r.Count < 50)
                {
                    string d = dirs.Dequeue();
                    try
                    {
                        string p = Path.Combine(d, name);
                        if ((File.Exists(p) || Directory.Exists(p)) && !r.Contains(p)) r.Add(p);
                        foreach (string sub in Directory.EnumerateDirectories(d))
                        {
                            string n = Path.GetFileName(sub);
                            if (d == Root && (n.Equals(Vault.VaultName, StringComparison.OrdinalIgnoreCase) || n.Equals(PasteGuard.PendingName, StringComparison.OrdinalIgnoreCase) || n.Equals(LibraryStore.DirName, StringComparison.OrdinalIgnoreCase))) continue;
                            dirs.Enqueue(sub);
                        }
                    }
                    catch (System.Exception dx) { Diag.Note("Agent", dx); }
                }
                return r;
            }
        }

        /// <summary>An item that appeared outside a protected folder and came from it.</summary>
        private sealed class OutItem
        {
            public string Dest, Src;
            public bool Moved;
            public HoldingArea Box;
            public string Id;
        }

        private sealed class Approval
        {
            public Guarded G;
            public PwKind Kind;
            public List<HeldItem> Held = new List<HeldItem>();     // Paste-in
            public List<OutItem> Out = new List<OutItem>();        // dragged out
            public List<string> ClipFiles;                         // copied/cut to the clipboard
            public bool ClipCut;
            public List<string> MuseSave;                          // a photo the Muse page wants to save (Copy-out)
            public Action<bool> Done;                              // the Muse Door waits for this answer
        }

        private sealed class Candidate
        {
            public string Path;
            public DateTime First, StableSince;
            public long Sig = -1;
        }

        private readonly List<Guarded> guarded = new List<Guarded>();
        private readonly ExplorerMonitor monitor;
        private readonly ClipboardGuard clip;
        private readonly ClipboardGuard copyWatch;                // 7.3.0: only reads, so Activity can say what was copied out of an open folder
        private readonly DropGuard drops;
        private readonly NotifyIcon tray;
        private readonly Control ui;
        private readonly System.Windows.Forms.Timer heartbeat, settle;
        private readonly System.Drawing.Icon lockedIcon = Theme.AppIcon(false), openIcon = Theme.AppIcon(true);
        private int idleMinutes = 5, tick;
        private readonly PanicKey panic;
        private string hotkeySpec = "";
        private bool hotkeyWarned;
        private bool helperDown, firstRun = true;
        private bool exiting = false;

        private Form activeDialog;
        private PasswordForm entryPrompt;
        private Guarded entryFolder;
        private readonly List<Approval> approvals = new List<Approval>();

        private readonly Dictionary<string, Candidate> candidates = new Dictionary<string, Candidate>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> ownOut = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, HoldingArea> outboxes = new Dictionary<string, HoldingArea>(StringComparer.OrdinalIgnoreCase);

        private static readonly TimeSpan LeaveGrace = TimeSpan.FromSeconds(1.2);

        // The Muse Door: at most one folder at a time is shown as the Muse gallery on http://127.0.0.1.
        private MuseDoor muse;
        private Guarded museFolder;
        /// <summary>The Muse page pings every 5 s; when it has been quiet this long (tab closed, browser closed) the door closes.</summary>
        private static readonly TimeSpan MuseQuiet = TimeSpan.FromSeconds(40);

        public Agent()
        {
            ui = new Control();
            ui.CreateControl();
            IntPtr force = ui.Handle;   // create the handle on the UI thread

            monitor = new ExplorerMonitor();
            // Velora 4.5.2 (guards brought up to Velora): the clipboard listener and the drop watchers belong to the
            // copy-out / paste-in machinery that 4.2 switched off. They were still being created and fed - the drop watcher
            // kept recursive file watchers on Desktop, Documents, Pictures, Videos, Music, Downloads, every USB drive and every
            // Explorer tab (including a tab inside the open protected folder: thousands of events while it opened) and the
            // clipboard listener woke the agent on every copy anywhere in Windows - for guards that report to nobody.
            // Now they exist only if the old machinery is ever switched back on (OneLock.CopyPasteGuards).
            if (OneLock.CopyPasteGuards) { clip = new ClipboardGuard(); drops = new DropGuard(); }
            else copyWatch = new ClipboardGuard();
            panic = new PanicKey();
            panic.Pressed += () => Post(PanicLock);

            tray = new NotifyIcon();
            tray.ContextMenuStrip = new ContextMenuStrip();
            tray.ContextMenuStrip.Opening += (s, e) => BuildMenu();
            tray.DoubleClick += (s, e) => ShowSettings();
            tray.Icon = lockedIcon;
            tray.Text = "Velora";
            tray.Visible = true;

            monitor.Polled += (tabs, dialogs) => Post(() => OnPoll(tabs, dialogs));
            // Velora 4.2 (gap 44, owner 1 Dec 2026): ONE password only. There is no Copy-out / Paste-in / approval PIN any
            // more: the clipboard, drag-out and paste-in guards are not connected, so nothing is ever held, questioned
            // or deleted. (A rejected paste used to be DELETED - that is how the owner's folder was lost.)
            if (OneLock.CopyPasteGuards) { clip.Changed += OnClipboard; drops.Arrived += path => Post(() => OnArrived(path)); }
            else copyWatch.Changed += NoteCopy;          // reads names only; nothing is ever held, asked about or cleared

            heartbeat = new System.Windows.Forms.Timer();
            heartbeat.Interval = 2000;
            heartbeat.Tick += (s, e) => Heartbeat();
            heartbeat.Start();

            settle = new System.Windows.Forms.Timer();
            settle.Interval = 500;
            settle.Tick += (s, e) => SettleCandidates();
            if (OneLock.CopyPasteGuards) settle.Start();

            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.SessionEnding += (s, e) => LockAll(false);
            // Sleep / lid closed: lock everything (even if Windows is set not to ask for a sign-in on wake).
            SystemEvents.PowerModeChanged += (s, e) => { if (e.Mode == PowerModes.Suspend && ProtectOptions.On("lockscreen")) Post(() => LockAll(false)); };
            StartSettingsListener();
            Heartbeat();
            RecoverOutboxes();
            monitor.Start();
        }

    }
}
