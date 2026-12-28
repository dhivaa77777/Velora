// Part of class PhoneAccess (7.2.0): WHICH PAIRED PHONES USE THE VELORA ANDROID APP. The app says so in its browser name ("VeloraApp/1.0"). The
// laptop notes it so Devices can show it, and so it stops offering a Reconnect code to phones that find the laptop by themselves. Kept beside the
// paired list, in its own small file; only the phone's short id is written.
using System;
using System.Collections.Generic;
using System.IO;

namespace SecureFolder
{
    internal sealed partial class PhoneAccess
    {
        private readonly object appSync = new object();
        private HashSet<string> appIds;
        private string AppFile { get { return Path.Combine(dir, "app-phones.txt"); } }

        private HashSet<string> Apps()
        {
            if (appIds != null) return appIds;
            appIds = new HashSet<string>(StringComparer.Ordinal);
            try { if (File.Exists(AppFile)) foreach (string l in File.ReadAllLines(AppFile)) if (l.Trim().Length > 0) appIds.Add(l.Trim()); }
            catch (Exception ex) { Diag.Note("Phone.App", ex); }
            return appIds;
        }

        /// <summary>A paired phone made a request: remember whether it was the app or a browser (only written when that changes).</summary>
        internal void NoteClient(string id, string userAgent)
        {
            if (string.IsNullOrEmpty(id)) return;
            bool app = userAgent != null && userAgent.IndexOf(" VeloraApp/", StringComparison.Ordinal) >= 0;
            lock (appSync)
            {
                HashSet<string> set = Apps();
                if (app ? !set.Add(id) : !set.Remove(id)) return;
                try { Directory.CreateDirectory(dir); File.WriteAllLines(AppFile, new List<string>(set).ToArray()); }
                catch (Exception ex) { Diag.Note("Phone.App", ex); }
            }
        }

        internal bool UsesApp(string id) { lock (appSync) return !string.IsNullOrEmpty(id) && Apps().Contains(id); }
    }
}
