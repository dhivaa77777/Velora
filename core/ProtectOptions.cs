// Velora 6.0 - ProtectOptions.cs (WP-07): the "More protection" switches. Each one is a small guard around the edges of the real
// protection (which never depends on them). They are kept in %LOCALAPPDATA%\Velora\protect.txt (one "id=1|0" per line) on this PC
// only, read by the agent and the native windows, and changed from Settings (Security & backup > More protection).
//   cloudwarn   a folder inside Dropbox, Google Drive, iCloud, OneDrive ... is refused with a plain reason (OneDrive always was)
//   hideshot    the recovery-code window is blanked in screenshots and screen sharing (SetWindowDisplayAffinity)
//   clipclear   a recovery code copied to the clipboard is kept out of Windows clipboard history and cleared after 30 s
//   reask       turning a folder's protection DOWN asks for the Open password once more
//   lockscreen  every folder locks when Windows locks or sleeps (the default, as before)
//   pwsuggest   the Protect wizard can suggest a strong random password
// Every default is ON (as 5.2.3 behaved or stricter), so with no file nothing is weaker than before.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace SecureFolder
{
    internal static class ProtectOptions
    {
        public static readonly string[] Ids = { "cloudwarn", "hideshot", "clipclear", "reask", "lockscreen", "pwsuggest" };
        private static readonly object sync = new object();
        private static Dictionary<string, bool> cache;
        private static DateTime stamp = DateTime.MinValue;

        public static string FilePath
        {
            get
            {
                string over = Environment.GetEnvironmentVariable("VELORA_PROTECT_FILE");        // tests only
                if (!string.IsNullOrEmpty(over)) return over;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Velora", "protect.txt");
            }
        }

        private static Dictionary<string, bool> Load()
        {
            lock (sync)
            {
                string p = FilePath;
                DateTime t = File.Exists(p) ? File.GetLastWriteTimeUtc(p) : DateTime.MinValue;
                if (cache != null && t == stamp) return cache;
                Dictionary<string, bool> d = new Dictionary<string, bool>(StringComparer.Ordinal);
                foreach (string id in Ids) d[id] = true;
                try
                {
                    if (File.Exists(p))
                        foreach (string line in File.ReadAllLines(p))
                        {
                            int eq = line.IndexOf('=');
                            if (eq <= 0) continue;
                            string id = line.Substring(0, eq).Trim();
                            if (d.ContainsKey(id)) d[id] = line.Substring(eq + 1).Trim() != "0";
                        }
                }
                catch (System.Exception dx) { Diag.Note("ProtectOptions", dx); }
                stamp = t; cache = d;
                return d;
            }
        }

        public static bool On(string id) { Dictionary<string, bool> d = Load(); bool v; return !d.TryGetValue(id, out v) || v; }

        /// <summary>Saves one switch (crash-safe). Returns false for an unknown id.</summary>
        public static bool Set(string id, bool on)
        {
            if (Array.IndexOf(Ids, id) < 0) return false;
            lock (sync)
            {
                Dictionary<string, bool> d = Load();
                d[id] = on;
                StringBuilder sb = new StringBuilder();
                foreach (string k in Ids) sb.Append(k).Append('=').Append(d[k] ? '1' : '0').Append('\n');
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    Safety.WriteAtomic(FilePath, Encoding.ASCII.GetBytes(sb.ToString()));
                    cache = null;
                }
                catch (Exception ex) { Program.Trace("protect.txt: " + ex.Message); return false; }
                return true;
            }
        }

        /// <summary>{"cloudwarn":true,...} for the Settings page.</summary>
        public static string Json()
        {
            Dictionary<string, bool> d = Load();
            StringBuilder sb = new StringBuilder("{");
            for (int i = 0; i < Ids.Length; i++) { if (i > 0) sb.Append(','); sb.Append('"').Append(Ids[i]).Append("\":").Append(d[Ids[i]] ? "true" : "false"); }
            return sb.Append('}').ToString();
        }

        // ---------------- cloud-synced folders ----------------
        private static readonly string[] Clouds = { "OneDrive", "Dropbox", "Google Drive", "GoogleDrive", "iCloudDrive", "iCloud Drive", "pCloud", "MEGA", "Box Sync", "Box", "Sync.com", "Nextcloud", "ownCloud", "Tresorit" };

        /// <summary>The name of the cloud-sync service a path sits inside (by a folder name in the path), or null.</summary>
        public static string CloudName(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath)) return null;
            string[] parts = fullPath.Split('\\');
            foreach (string part in parts)
            {
                if (part.Length == 0) continue;
                foreach (string c in Clouds)
                    if (part.Equals(c, StringComparison.OrdinalIgnoreCase) || (part.StartsWith(c + " ", StringComparison.OrdinalIgnoreCase) && c != "Box" && c != "MEGA")
                        || (part.StartsWith(c + "-", StringComparison.OrdinalIgnoreCase) && c != "Box" && c != "MEGA")) return c;
            }
            return null;
        }

        // ---------------- the recovery-code window ----------------
        [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);

        /// <summary>Keeps a window out of screenshots and screen sharing (Windows 10 2004 and later; older Windows: ignored).</summary>
        public static void GuardWindow(Form f)
        {
            if (!On("hideshot")) return;
            EventHandler apply = (s, e) => { try { SetWindowDisplayAffinity(f.Handle, 0x11); } catch (System.Exception dx) { Diag.Note("ProtectOptions", dx); } };   // WDA_EXCLUDEFROMCAPTURE
            if (f.IsHandleCreated) apply(f, EventArgs.Empty); else f.HandleCreated += apply;
        }

        /// <summary>Copies a recovery code: out of clipboard history and cloud sync, and cleared after 30 seconds if still there.</summary>
        public static void CopyCode(string code)
        {
            if (!On("clipclear")) { Clipboard.SetText(code); return; }
            DataObject d = new DataObject();
            d.SetText(code);
            d.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[] { 1, 0, 0, 0 }));
            d.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[] { 0, 0, 0, 0 }));
            d.SetData("CanUploadToCloudClipboard", new MemoryStream(new byte[] { 0, 0, 0, 0 }));
            Clipboard.SetDataObject(d, false);
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 30000;
            t.Tick += (s, e) =>
            {
                t.Stop(); t.Dispose();
                try { if (Clipboard.ContainsText() && Clipboard.GetText() == code) Clipboard.Clear(); } catch (System.Exception dx) { Diag.Note("ProtectOptions", dx); }
            };
            t.Start();
        }

        // ---------------- a suggested password ----------------
        private static readonly string[] Words = (
            "amber anchor apple arrow aspen atlas autumn badge baker banjo basil beach berry bison blaze bloom bluff boat bold brave breeze bridge brook cabin cactus candle canyon cedar chalk charm cherry cliff cloud clover coast cobalt comet coral cotton crane creek crisp crown daisy dawn delta dune eagle ember fable falcon fern field finch flame flint forest fox frost garden gentle glade glow grain grove harbor hazel heron hill honey iris island ivory jade jolly juniper kettle kite lagoon lantern lark laurel lemon light lily linen lotus lunar maple marble meadow melon mint moon moss nectar noble oak ocean olive opal orchid otter paper peach pearl pebble pine plum polar pond poppy quartz quill rain raven reed ridge river robin rose sage sail sand sea shell silver sky slate snow solar spring spruce star stone storm stream summer sun swan tea thistle thyme tide timber topaz tulip valley velvet violet walnut wave willow wind winter wren yarrow zephyr " +
            "acorn almond apricot arbor bamboo barley beacon birch blossom bonfire bramble bronze buttercup canary caravan cascade chestnut cinder citrus clearing copper cove crystal cypress dahlia dewdrop dolphin dragonfly driftwood echo elm evergreen feather fjord firefly foxglove gable galaxy ginger glacier granite hawthorn horizon hummingbird indigo jasmine kingfisher lavender lighthouse lilac magnolia mango marigold mistral monsoon mulberry nutmeg oasis orchard paprika pasture peony pinecone plateau prairie pumpkin raspberry rosemary saffron sapphire savanna seashell sequoia skylark sparrow sunrise sunflower tangerine tundra twilight vanilla vineyard waterfall wildflower windmill").Split(' ');

        /// <summary>A random password of six words and a two-digit number, e.g. "amber-cedar-brook-lily-otter-moss-47" (about 53 bits). Made from the system's secure random numbers; shown to the person only.</summary>
        public static string Suggest()
        {
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
            {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < 6; i++)
                {
                    if (i > 0) sb.Append('-');
                    sb.Append(Words[(int)(Pick(rng, (uint)Words.Length))]);
                }
                sb.Append('-').Append(Pick(rng, 90) + 10);
                return sb.ToString();
            }
        }
        private static uint Pick(RandomNumberGenerator rng, uint n)
        {
            byte[] b = new byte[4];
            uint limit = uint.MaxValue - (uint.MaxValue % n);
            for (;;) { rng.GetBytes(b); uint v = BitConverter.ToUInt32(b, 0); if (v < limit) return v % n; }   // no modulo bias
        }
    }
}
