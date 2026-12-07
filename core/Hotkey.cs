// SecureFolder - Hotkey.cs
// The panic key (default Win+Alt+L): a system-wide shortcut that locks every protected folder at once.
// Before a key is used, Windows is asked whether another program already owns it.
using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SecureFolder
{
    internal sealed class PanicKey : NativeWindow, IDisposable
    {
        [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr h, int id);
        private const int Id = 0x5346, WM_HOTKEY = 0x0312, MOD_NOREPEAT = 0x4000;
        private bool registered;

        public event Action Pressed;
        public string Current = "";

        public PanicKey() { CreateHandle(new CreateParams()); }

        /// <summary>Registers "mods:vk". Returns false if another program already uses that combination.</summary>
        public bool Set(string spec)
        {
            int mods, vk;
            if (!Parse(spec, out mods, out vk)) return false;
            if (registered) { UnregisterHotKey(Handle, Id); registered = false; }
            registered = RegisterHotKey(Handle, Id, (uint)(mods | MOD_NOREPEAT), (uint)vk);
            Current = registered ? spec : "";
            return registered;
        }

        /// <summary>True if the combination is free (or is the one we already hold).</summary>
        public bool IsFree(string spec)
        {
            if (spec == Current && registered) return true;
            int mods, vk;
            if (!Parse(spec, out mods, out vk)) return false;
            if (!RegisterHotKey(Handle, Id + 1, (uint)(mods | MOD_NOREPEAT), (uint)vk)) return false;
            UnregisterHotKey(Handle, Id + 1);
            return true;
        }

        public static bool Parse(string spec, out int mods, out int vk)
        {
            mods = 0; vk = 0;
            if (string.IsNullOrEmpty(spec)) return false;
            string[] p = spec.Split(':');
            return p.Length == 2 && int.TryParse(p[0], out mods) && int.TryParse(p[1], out vk) && mods > 0 && vk > 0;
        }

        /// <summary>"Win+Alt+L" style text.</summary>
        public static string Describe(string spec)
        {
            int mods, vk;
            if (!Parse(spec, out mods, out vk)) return "(none)";
            string s = "";
            if ((mods & 8) != 0) s += "Win+";
            if ((mods & 2) != 0) s += "Ctrl+";
            if ((mods & 1) != 0) s += "Alt+";
            if ((mods & 4) != 0) s += "Shift+";
            return s + ((Keys)vk).ToString();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == Id && Pressed != null) Pressed();
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (registered) UnregisterHotKey(Handle, Id);
            DestroyHandle();
        }
    }
}
