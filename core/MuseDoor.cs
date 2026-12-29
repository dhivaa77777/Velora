// SecureFolder - MuseDoor.cs
// The Muse Door: a tiny web server on 127.0.0.1 that shows ONE unlocked protected folder as the Muse gallery
// (each top-level sub-folder = one muse) in your browser.
//  * listens on the loopback address only - nothing outside this PC can reach it
//  * every request needs this session's random 256-bit key (given once in the address, then kept as an
//    HttpOnly, SameSite=Strict cookie); the Host header must be 127.0.0.1/localhost (stops DNS-rebinding pages)
//  * photos are served by number, never by path, and only from inside the folder; nothing is written to disk:
//    the small/medium copies are made on demand and kept in memory only (cleared when the door closes)
//  * every reply says "no-store", so the browser keeps no copy of a photo after the door closes
//  * the page pings every few seconds; the agent closes the door when the pings stop, the folder locks,
//    auto-lock / Win+L / the panic key fire, or another folder's door is opened
// Saving (Copy-out) and adding photos (Paste-in): MuseDoor.SaveAdd.cs. The installed app (PWA) and the always-on
// gate at 127.0.0.1:8765: MuseDoor.Gate.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SecureFolder
{
    internal sealed partial class MuseDoor : IDisposable
    {
        public static int FirstPort { get { return Ports.App; } }
        private const string CookieName = "sfmuse";
        private const int SmallPx = 480, GridPx = 1000, MediumPx = 1800, LargePx = 2560;   // t: small tiles, g: big tiles, m: hero/spotlight, l: fallback for /o/
        // /o/ = the ORIGINAL file itself (viewer, reel, zoom, "save with look") whenever the browser can show it
        private static readonly long CacheCap = TotalCache();     // memory for small + medium copies: 1/16 of the RAM, 64-256 MB (5.1, Machine.cs)
        private static long TotalCache() { long total, free; Machine.Memory(out total, out free); return Machine.CacheBytes(total); }

        internal static readonly string[] Exts = { ".jpg", ".jpeg", ".jfif", ".png", ".bmp", ".gif", ".webp", ".tif", ".tiff", ".heic", ".heif" };

        private sealed class Photo
        {
            public string Path, Muse, Rel, Key;   // Key: stable 12-hex code of its place (LibraryStore.KeyOf)
            public int W, H, Rotate;   // Rotate: EXIF orientation value (1 = none)
            public long Size, Mtime, Taken;       // Taken: ms since 1970 (EXIF date taken, else the file date)
            public string Color = "";
            public ulong Hash; public bool HasHash;
            public bool Gone;          // removed from the folder since Muse opened (its number is never reused)
        }

        private readonly string root, folderName, appDir;
        /// <summary>Asks the agent for this folder's Copy-out password (shows the usual window); true = allowed. Null = saving is off.</summary>
        private readonly Func<List<string>, bool> askSave;
        private int saveBusy;                                            // one Copy-out question at a time
        private sealed class Ticket { public string Path, Name; public DateTime Until; public bool Shown; }
        private readonly Dictionary<string, Ticket> tickets = new Dictionary<string, Ticket>();   // one-use download keys
        private sealed class Arrival { public string Path, Muse, Name; public DateTime At, Changed; public string State = "sent"; public int Id = -1; }
        // states: sent (written) -> waiting (the paste guard set it aside: the Paste-in question is open) -> in (allowed: back in the folder)
        //         or rejected (it never came back). Checked twice a second by a timer.
        private Timer arrivalTimer;
        private readonly List<Arrival> arrivals = new List<Arrival>();   // photos added from the page, waiting for the Paste-in password
        private const int MaxUpload = 80 * 1024 * 1024;
        private readonly string key;
        private TcpListener listener;
        private Thread acceptThread;
        private volatile bool closed;
        private long lastSeenTicks = DateTime.UtcNow.Ticks;

        private readonly object scanLock = new object();
        private List<Photo> photos = new List<Photo>();
        private volatile int scanned;
        private string libraryJson;
        private int libVersion;                                          // goes up whenever the gallery changes; the page checks it with every ping
        // live folder watching: photos pasted in (after the Paste-in password), deleted, renamed or moved show up on the page by themselves
        private readonly Dictionary<string, int> byPath = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> byKey = new Dictionary<string, int>(StringComparer.Ordinal);
        private LibraryStore store;                                     // .velora inside the folder (Library.cs)
        private int warmDone, warmTotal;                                 // 5.1: several warm-up workers count with Interlocked (not volatile: CS0420)
        private long lastActiveTicks;
        /// <summary>When someone last really used a gallery page (laptop or phone: touched, scrolled, typed, while it was on screen).</summary>
        /// <summary>Counts as activity now (a gallery that has just been opened: see Agent.StartMuse).</summary>
        public void MarkActiveNow() { Interlocked.Exchange(ref lastActiveTicks, DateTime.UtcNow.Ticks); }

        public DateTime LastActive { get { long t = Interlocked.Read(ref lastActiveTicks); return t == 0 ? DateTime.MinValue : new DateTime(t, DateTimeKind.Utc); } }
        private readonly Dictionary<string, DateTime> touched = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly object touchLock = new object();
        private FileSystemWatcher watcher;

        private readonly object cacheLock = new object();
        private readonly Dictionary<string, byte[]> cache = new Dictionary<string, byte[]>();
        private readonly LinkedList<string> cacheOrder = new LinkedList<string>();
        private long cacheBytes;
        private readonly Semaphore encoders = new Semaphore(Math.Max(2, Environment.ProcessorCount - 1), Math.Max(2, Environment.ProcessorCount - 1));

        public int Port { get; private set; }
        public string Root { get { return root; } }
        /// <summary>The address that opens this door in the browser (contains the key once).</summary>
        public string OpenUrl { get { return "http://127.0.0.1:" + Port + "/open?k=" + key; } }
        /// <summary>How long since the page last talked to the door.</summary>
        public TimeSpan Quiet { get { return DateTime.UtcNow - new DateTime(Interlocked.Read(ref lastSeenTicks), DateTimeKind.Utc); } }
        private long phoneSeenTicks;      // 7.2.0: when a paired phone last asked for something (0 = never)
        private long phoneLeftTicks;      // 7.2.0: when a phone said Velora is being closed on it
        private static readonly TimeSpan GoodbyeWait = TimeSpan.FromSeconds(8);       // a page on the PC asks every 5 s
        /// <summary>A phone said Velora is being closed on it: the gallery counts as left in a few seconds, unless someone else is looking.</summary>
        public void PhoneLeft()
        {
            Interlocked.Exchange(ref phoneSeenTicks, 0);
            Interlocked.Exchange(ref phoneLeftTicks, DateTime.UtcNow.Ticks);
        }
        /// <summary>Has everyone stopped looking? A page on the laptop is gone after "page" without a word. A phone says nothing while another
        /// app is in front (Android and iOS pause it), so a phone that was looking gets "phone" before it counts as gone.</summary>
        public bool Abandoned(TimeSpan page, TimeSpan phone)
        {
            long left = Interlocked.Read(ref phoneLeftTicks);
            if (left != 0 && Interlocked.Read(ref lastSeenTicks) <= left) return DateTime.UtcNow - new DateTime(left, DateTimeKind.Utc) > GoodbyeWait;
            long t = Interlocked.Read(ref phoneSeenTicks);
            return Quiet > page && (t == 0 || DateTime.UtcNow - new DateTime(t, DateTimeKind.Utc) > phone);
        }
        public bool Closed { get { return closed; } }

        /// <param name="appDir">The folder holding the Muse page files (index.html, muse.css, muse.js).</param>
        public MuseDoor(string folderRoot, string name, string appDir) : this(folderRoot, name, appDir, null) { }

        public MuseDoor(string folderRoot, string name, string appDir, Func<List<string>, bool> askSave)
        {
            this.askSave = askSave;
            root = Path.GetFullPath(folderRoot).TrimEnd('\\');
            folderName = name;
            this.appDir = appDir;
            byte[] k = new byte[32];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(k);
            key = Hex(k);
        }

        public void Start()
        {
            // the gate must be exactly at the app port (an installed app always starts there); a door prefers it too
            for (int p = FirstPort; p < FirstPort + (gate ? 1 : 20) && listener == null; p++)
            {
                try
                {
                    TcpListener l = new TcpListener(IPAddress.Loopback, p);
                    l.ExclusiveAddressUse = true;
                    l.Start(64);
                    listener = l; Port = p;
                }
                catch (SocketException) { }
            }
            if (listener == null) throw new InvalidOperationException(gate ? "Port " + FirstPort + " is in use by another program, so the Muse app cannot start." : "No free local port for the Muse Door (tried " + FirstPort + "-" + (FirstPort + 19) + ").");
            acceptThread = new Thread(AcceptLoop);
            acceptThread.IsBackground = true;
            acceptThread.Name = "MuseDoor";
            acceptThread.Start();
            if (gate) return;                                            // no folder: nothing to watch or read
            LoadChoice();
            store = new LibraryStore(root);
            StartWatcher();                                              // before the scan, so nothing that arrives meanwhile is missed
            arrivalTimer = new Timer(Tick, null, 1000, 700);
            Thread scan = new Thread(Scan);
            scan.IsBackground = true;
            scan.Name = "MuseScan";
            scan.Priority = ThreadPriority.BelowNormal;
            scan.Start();
        }

        // ---------- Velora: mounted into the always-on server (no listener of its own) ----------
        private bool mounted;
        public bool Mounted { get { return mounted; } }

        /// <summary>Starts reading + watching the folder without opening a port: the Velora server forwards gallery requests here.</summary>
        public void StartMounted(int serverPort)
        {
            if (gate) throw new InvalidOperationException("A gate cannot be mounted.");
            mounted = true;
            Port = serverPort;
            LoadChoice();                                                // 5.1.1: subfolders left out in Settings > Gallery folders
            store = new LibraryStore(root);
            StartWatcher();
            arrivalTimer = new Timer(Tick, null, 1000, 700);
            Thread scan = new Thread(Scan);
            scan.IsBackground = true;
            scan.Name = "GalleryScan";
            scan.Priority = ThreadPriority.BelowNormal;
            scan.Start();
        }

        /// <summary>One request the server already let in (its session was checked there).</summary>
        public void ServeMounted(HttpReq r, Stream s, bool keep) { Handle(r, s, keep); }

        public void Dispose()
        {
            if (closed) return;
            closed = true;
            try { if (listener != null) listener.Stop(); } catch (System.Exception dx) { Diag.Note("MuseDoor", dx); }
            try { if (arrivalTimer != null) arrivalTimer.Dispose(); } catch (System.Exception dx) { Diag.Note("MuseDoor", dx); }
            try { if (watcher != null) { watcher.EnableRaisingEvents = false; watcher.Dispose(); } } catch (System.Exception dx) { Diag.Note("MuseDoor", dx); }
            lock (cacheLock) { cache.Clear(); cacheOrder.Clear(); cacheBytes = 0; }
            lock (scanLock) { photos = new List<Photo>(); libraryJson = null; tickets.Clear(); arrivals.Clear(); byPath.Clear(); byKey.Clear(); DropAtelier(); }
            try { if (store != null) { store.Flush(); store.Close(); } } catch (System.Exception dx) { Diag.Note("MuseDoor", dx); }
            lock (touchLock) touched.Clear();
        }

    }
}
