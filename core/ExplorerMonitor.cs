// SecureFolder - ExplorerMonitor.cs
// Polls every File Explorer window and tab (Shell.Application.Windows enumerates Windows 11 tabs
// individually) and reports the folder each one shows. Runs on its own STA thread so a slow/hung
// Explorer can never freeze the password windows.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace SecureFolder
{
    internal sealed class ExplorerMonitor : IDisposable
    {
        private readonly Thread thread;
        private volatile bool stop;
        private readonly ConcurrentQueue<string> ejects = new ConcurrentQueue<string>();
        private readonly ConcurrentQueue<string> refreshes = new ConcurrentQueue<string>();

        /// <summary>
        /// Raised on the monitor thread with the folder of every open Explorer tab, and the folder shown by every
        /// open Save As / Open / Browse box of any program (keyed by its window handle).
        /// </summary>
        public event Action<List<string>, Dictionary<IntPtr, string>> Polled;

        // ---------- Save As / Open boxes (common file dialogs) ----------
        private delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, StringBuilder l, int flags, int timeout, out IntPtr result);

        private static string ClassOf(IntPtr h)
        {
            StringBuilder sb = new StringBuilder(64);
            GetClassName(h, sb, 64);
            return sb.ToString();
        }

        private static string TextOf(IntPtr h)
        {
            StringBuilder sb = new StringBuilder(1024);
            IntPtr r;
            // WM_GETTEXT with a timeout so a hung program can never stall the monitor.
            if (SendMessageTimeout(h, 0x000D, (IntPtr)sb.Capacity, sb, 0x0002, 200, out r) == IntPtr.Zero) return "";
            return sb.ToString();
        }

        /// <summary>
        /// Finds every visible file dialog and the folder it shows. Its address bar (a ToolbarWindow32) has the text
        /// "Address: C:\path"; the label word is localised, so we take whatever follows the first ": ".
        /// </summary>
        private static Dictionary<IntPtr, string> FindFileDialogs()
        {
            Dictionary<IntPtr, string> found = new Dictionary<IntPtr, string>();
            EnumWindows((top, l) =>
            {
                if (!IsWindowVisible(top) || ClassOf(top) != "#32770") return true;
                string path = null;
                EnumChildWindows(top, (child, l2) =>
                {
                    if (ClassOf(child) != "ToolbarWindow32") return true;
                    string t = TextOf(child);
                    int i = t.IndexOf(": ", StringComparison.Ordinal);
                    if (i > 0)
                    {
                        string p = t.Substring(i + 2).Trim();
                        if (p.Length > 2 && (p[1] == ':' || p.StartsWith(@"\\"))) { path = p; return false; }
                    }
                    return true;
                }, IntPtr.Zero);
                if (path != null) found[top] = path;
                return true;
            }, IntPtr.Zero);
            return found;
        }

        public ExplorerMonitor()
        {
            thread = new Thread(Run);
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Name = "ExplorerMonitor";
        }

        public void Start() { thread.Start(); }

        /// <summary>Sends every tab inside <paramref name="root"/> back to its parent folder.</summary>
        public void Eject(string root) { ejects.Enqueue(root); }

        /// <summary>Refreshes tabs inside <paramref name="root"/> (after unlocking).</summary>
        public void Refresh(string root) { refreshes.Enqueue(root); }

        public static bool IsInside(string path, string root)
        {
            if (string.IsNullOrEmpty(path)) return false;
            path = path.TrimEnd('\\'); root = root.TrimEnd('\\');
            return path.Equals(root, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase);
        }

        // ---------- search results tabs ----------
        // A tab showing "Search Results in X" reports no folder path, only its display name. Its real address
        // (search-ms:...&crumb=location:<folder>) is read from the tab's shell view, so a search INSIDE a protected
        // folder counts as being inside it (and a search started in a locked one asks for the password).
        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IServiceProvider { [PreserveSig] int QueryService(ref Guid sid, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o); }

        [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellBrowser
        {
            void GetWindow(out IntPtr h); void ContextSensitiveHelp(bool b);
            void InsertMenusSB(IntPtr a, IntPtr b); void SetMenuSB(IntPtr a, IntPtr b, IntPtr c); void RemoveMenusSB(IntPtr a);
            void SetStatusTextSB(IntPtr a); void EnableModelessSB(bool b); void TranslateAcceleratorSB(IntPtr a, short b);
            void BrowseObject(IntPtr a, uint b); void GetViewStateStream(uint a, out IntPtr b); void GetControlWindow(uint a, out IntPtr b);
            void SendControlMsg(uint a, uint b, IntPtr c, IntPtr d, out IntPtr e);
            [PreserveSig] int QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object view);
        }

        [ComImport, Guid("cde725b0-ccc9-4519-917e-325d72fab4ce"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFolderView
        {
            void GetCurrentViewMode(out uint m); void SetCurrentViewMode(uint m);
            [PreserveSig] int GetFolder(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object folder);
        }

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr a, ref Guid b, ref Guid c, out IntPtr d); void GetParent(out IShellItem p);
            [PreserveSig] int GetDisplayName(uint sigdn, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }

        private static bool IsFileSystemPath(string p)
        {
            return p != null && p.Length > 2 && ((p[1] == ':' && p[2] == '\\') || p.StartsWith(@"\\"));
        }

        /// <summary>The folders a search-results tab is searching in (empty if it is not a search).</summary>
        private static List<string> SearchLocations(object tab)
        {
            List<string> r = new List<string>();
            try
            {
                Guid sidTop = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"), iidBrowser = typeof(IShellBrowser).GUID, iidItem = typeof(IShellItem).GUID;
                object b, v, it; string address;
                if (((IServiceProvider)tab).QueryService(ref sidTop, ref iidBrowser, out b) != 0 || b == null) return r;
                if (((IShellBrowser)b).QueryActiveShellView(out v) != 0 || v == null) return r;
                if (((IFolderView)v).GetFolder(ref iidItem, out it) != 0 || it == null) return r;
                if (((IShellItem)it).GetDisplayName(0x8004C000 /* SIGDN_DESKTOPABSOLUTEEDITING */, out address) != 0 || address == null) return r;
                if (!address.StartsWith("search-ms:", StringComparison.OrdinalIgnoreCase)) return r;
                foreach (string part in address.Substring(10).Split('&'))
                {
                    if (!part.StartsWith("crumb=location:", StringComparison.OrdinalIgnoreCase)) continue;
                    string loc = Uri.UnescapeDataString(part.Substring(15)).TrimEnd('\\');
                    if (IsFileSystemPath(loc + "\\")) r.Add(loc.Length == 2 ? loc + "\\" : loc);
                }
            }
            catch (System.Exception dx) { Diag.Note("ExplorerMonitor", dx); }
            return r;
        }

        private static List<string> Drain(ConcurrentQueue<string> q)
        {
            List<string> r = new List<string>();
            string s;
            while (q.TryDequeue(out s)) r.Add(s);
            return r;
        }

        private void Run()
        {
            dynamic shell = null;
            while (!stop)
            {
                List<string> tabs = new List<string>();
                try
                {
                    if (shell == null) shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                    List<string> eject = Drain(ejects), refresh = Drain(refreshes);
                    dynamic windows = shell.Windows();
                    int count = windows.Count;
                    for (int i = 0; i < count; i++)
                    {
                        try
                        {
                            dynamic w = windows.Item(i);
                            if (w == null) continue;
                            string exe = w.FullName;
                            if (exe == null || !exe.EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase)) continue;
                            string path = w.Document.Folder.Self.Path;
                            // A normal folder tab shows one place; a search tab shows the folders it searches in.
                            List<string> places = IsFileSystemPath(path) ? new List<string> { path } : SearchLocations((object)w);
                            if (places.Count == 0) continue;
                            bool ejected = false;
                            foreach (string root in eject)
                            {
                                if (!places.Exists(p => IsInside(p, root))) continue;
                                string parent = System.IO.Path.GetDirectoryName(root.TrimEnd('\\'));
                                w.Navigate2(string.IsNullOrEmpty(parent) ? "shell:MyComputerFolder" : parent);
                                ejected = true;
                                break;
                            }
                            if (ejected) continue;
                            foreach (string root in refresh)
                                if (places.Exists(p => IsInside(p, root))) { try { w.Refresh(); } catch (System.Exception dx) { Diag.Note("ExplorerMonitor", dx); } break; }
                            tabs.AddRange(places);
                        }
                        catch { /* tab closing, Home page, etc. */ }
                    }
                }
                catch
                {
                    shell = null;   // Explorer restarted - reconnect next round
                }
                Dictionary<IntPtr, string> dialogs;
                try { dialogs = FindFileDialogs(); } catch { dialogs = new Dictionary<IntPtr, string>(); }
                Action<List<string>, Dictionary<IntPtr, string>> h = Polled;
                if (h != null) { try { h(tabs, dialogs); } catch (System.Exception dx) { Diag.Note("ExplorerMonitor", dx); } }
                Thread.Sleep(300);
            }
        }

        public void Dispose() { stop = true; }
    }
}
