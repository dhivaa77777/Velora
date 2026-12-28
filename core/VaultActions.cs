// Velora - VaultActions.cs: every vault action that needs a password, in one place (taken from SecureFolder's
// dashboard, unchanged in what it does). Velora's pages ask for these through the prompt broker; each one opens the
// same native windows as before, so passwords are only ever typed into Velora's own windows.
// Every action returns an ActionResult: done / cancelled / error, plus optional JSON for the page (the activity log).
using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Forms;

namespace SecureFolder
{
    internal sealed class ActionResult
    {
        public string State = "allowed", Message = "", Data;
        public static ActionResult Done() { return new ActionResult(); }
        public static ActionResult Cancelled() { return new ActionResult { State = "cancelled", Message = "Nothing was changed." }; }
        public static ActionResult Error(string m) { return new ActionResult { State = "error", Message = m }; }
    }

    internal static class VaultActions
    {
        private static string Auth(IWin32Window owner, FolderInfo f, string why)
        {
            return PasswordForm.AskOpen(owner, f, "\"" + f.Name + "\"", why);
        }

        private static ActionResult With(IWin32Window owner, IFolderHost host, FolderInfo f, string why, Action<string> action)
        {
            string pw = Auth(owner, f, why);
            if (pw == null) return ActionResult.Cancelled();
            action(pw);
            host.Refresh();
            return ActionResult.Done();
        }

        public static ActionResult ChangePassword(IWin32Window owner, IFolderHost host, FolderInfo f)
        {
            return With(owner, host, f, "Enter the Open password to change a password.", pw => { using (ChangePasswordForm d = new ChangePasswordForm(f, pw)) d.ShowDialog(owner); });
        }

        public static ActionResult ChangeRecovery(IWin32Window owner, IFolderHost host, FolderInfo f)
        {
            return With(owner, host, f, "Enter the Open password to change recovery.", pw => { using (ChangeRecoveryForm d = new ChangeRecoveryForm(f, pw)) d.ShowDialog(owner); });
        }

        public static ActionResult Options(IWin32Window owner, IFolderHost host, FolderInfo f)
        {
            return With(owner, host, f, "Enter the Open password to change options.", pw => { using (FolderOptionsForm d = new FolderOptionsForm(f, pw)) d.ShowDialog(owner); });
        }

        public static ActionResult Settings(IWin32Window owner, IFolderHost host, FolderInfo f)
        {
            string pw = PasswordForm.AskApp(owner, "Panic key & auto-lock", "These settings belong to Velora itself. Enter the master password, or the Open password of any folder you protect.");
            if (pw == null) return ActionResult.Cancelled();
            using (GlobalForm d = new GlobalForm(host, "*", pw)) d.ShowDialog(owner);
            host.Refresh();
            return ActionResult.Done();
        }

        public static ActionResult Kit(IWin32Window owner, IFolderHost host, FolderInfo f)
        {
            if (f == null)
            {
                using (KitForm d = new KitForm(host, null, null)) d.ShowDialog(owner);
                host.Refresh();
                return ActionResult.Done();
            }
            return With(owner, host, f, "Enter the Open password for the backup kit.", pw => { using (KitForm d = new KitForm(host, f, pw)) d.ShowDialog(owner); });
        }

        /// <summary>Reads a folder's activity (after its Open password) and hands it to the page as JSON.</summary>
        public static ActionResult Activity(IWin32Window owner, FolderInfo f)
        {
            string pw = Auth(owner, f, "Enter the Open password to see this folder's activity.");
            if (pw == null) return ActionResult.Cancelled();
            string[] lines;
            try { lines = Helper.Call("GETLOG", f.FolderPath, pw); }
            catch (Exception ex) { return ActionResult.Error(ex.Message); }
            ActionResult r = ActionResult.Done();
            r.Data = ActivityWatch.Start(lines, DateTime.UtcNow);
            return r;
        }

        /// <summary>6.0 WP-04: "Check vault" - after the Open password, the vault of this locked folder is verified (nothing is changed). Data: {"lines":[{"s":"ok|warn|bad","t":text}]}.</summary>
        public static ActionResult Check(IWin32Window owner, FolderInfo f)
        {
            string pw = Auth(owner, f, "Enter the Open password to check this folder's vault. Nothing will be changed.");
            if (pw == null) return ActionResult.Cancelled();
            string[] lines;
            try { lines = Helper.Call("CHECKVAULT", f.FolderPath, pw); }
            catch (Exception ex) { return ActionResult.Error(ex.Message); }
            StringBuilder sb = new StringBuilder("{\"lines\":[");
            for (int i = 0; i < lines.Length; i++)
            {
                int bar = lines[i].IndexOf('|');
                string s = bar > 0 ? lines[i].Substring(0, bar) : "ok", t = bar > 0 ? lines[i].Substring(bar + 1) : lines[i];
                if (i > 0) sb.Append(',');
                sb.Append("{\"s\":").Append(Http.Json(s)).Append(",\"t\":").Append(Http.Json(t)).Append('}');
            }
            ActionResult r = ActionResult.Done();
            r.Data = sb.Append("]}").ToString();
            return r;
        }

        /// <summary>The helper's log lines -> {"integrity":"OK"|"BROKEN"|..., "why":..., "entries":[{t, when, folder, text, detail, kind}]} (newest first).</summary>
        public static string ActivityJson(string[] lines)
        {
            string status = lines.Length > 0 ? lines[0] : "";
            string[] st = status.Split('|');
            StringBuilder sb = new StringBuilder("{\"integrity\":").Append(Http.Json(st[0])).Append(",\"why\":").Append(Http.Json(st.Length > 1 ? st[1] : "")).Append(",\"entries\":[");
            bool first = true;
            for (int i = lines.Length - 1; i >= 1; i--)
            {
                string[] q = lines[i].Split('\t');
                if (q.Length < 3) continue;
                DateTime t; long ms = 0;
                if (DateTime.TryParse(q[0], out t)) ms = (t.ToUniversalTime().Ticks - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks) / TimeSpan.TicksPerMillisecond;
                string detail = "";
                if (q.Length > 3 && q[3].Length > 0) { try { detail = Encoding.UTF8.GetString(Convert.FromBase64String(q[3])); } catch (System.Exception dx) { Diag.Note("VaultActions", dx); } }
                if (!first) sb.Append(','); first = false;
                sb.Append("{\"t\":").Append(ms).Append(",\"when\":").Append(Http.Json(q[0]))
                  .Append(",\"folder\":").Append(Http.Json(q[1] == "-" ? "" : q[1]))
                  .Append(",\"text\":").Append(Http.Json(q[2]))
                  .Append(",\"detail\":").Append(Http.Json(detail))
                  .Append(",\"kind\":").Append(Http.Json(Classify(q[2]))).Append('}');
            }
            return sb.Append("]}").ToString();
        }

        /// <summary>The same groups as the old activity window.</summary>
        public static string Classify(string s)
        {
            string u = s.ToUpperInvariant();
            if (u.StartsWith("WRONG") || u.Contains("WINDOWS LOCKED") || u.Contains("TAMPER") || u.Contains("SAFETY") || u.Contains("DAMAGED") || u.Contains("APP STOPPED") || u.Contains("REFUSED")) return "security";
            if (u.StartsWith("BEAM")) return "beam";
            if (u.Contains("PASTED IN") || u.StartsWith("PASTE REJECTED") || u.EndsWith(" ITEM ADDED") || u.EndsWith(" ITEMS ADDED")) return "in";
            if (u.EndsWith(" ITEM COPIED") || u.EndsWith(" ITEMS COPIED") || u.EndsWith(" ITEM CUT") || u.EndsWith(" ITEMS CUT")) return "out";
            if (u.Contains("COPIED OUT") || u.Contains("CUT OUT") || u.Contains(" MOVED TO ") || u.Contains(" COPIED TO ") || u.Contains("COPY-OUT REJECTED") || u.Contains("MOVE-OUT REJECTED") || u.Contains("CUT REJECTED") || u.Contains("SAVED")) return "out";
            if (u.StartsWith("OPENED") || u.StartsWith("AUTO-LOCKED") || u.StartsWith("PANIC") || u.StartsWith("LOCKED ALL") || u.Contains("CLOSED")) return "access";
            return "settings";
        }

        public static ActionResult Remove(IWin32Window owner, IFolderHost host, FolderInfo f)
        {
            string pw = Auth(owner, f, "Enter the Open password to remove protection.");
            if (pw == null) return ActionResult.Cancelled();
            bool last = host.Folders.Count == 1;
            if (MessageBox.Show(owner, "Remove protection from \"" + f.Name + "\"?\n\nIts files are put back as a normal folder. Nothing inside is deleted.", "Velora",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return ActionResult.Cancelled();
            string r = host.RemoveFolder(f, pw);
            if (r != null) return ActionResult.Error(r);
            LibraryStore.Wipe(f.FolderPath);                               // Velora's cache + favourites for it (never anything else)
            if (last && MessageBox.Show(owner, "No folders are protected any more.\n\nUninstall Velora from this PC? (Windows will ask for administrator approval.)",
                    "Velora", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                host.RunUninstaller();
            host.Refresh();
            return ActionResult.Done();
        }

        /// <summary>Protect a folder (the guided window). With folders already protected, one of their Open passwords is asked first.</summary>
        public static ActionResult Protect(IWin32Window owner, IFolderHost host, FolderInfo auth)
        {
            List<FolderInfo> list = host.Folders;
            if (list.Count > 0)
            {
                string pw = PasswordForm.AskApp(owner, "Protect another folder",
                    "To protect another folder, first enter the master password, or the Open password of any folder you already protect.");
                if (pw == null) return ActionResult.Cancelled();
                using (AddFolderForm a = new AddFolderForm(list, "*", pw)) if (a.ShowDialog(owner) != DialogResult.OK) return ActionResult.Cancelled();
            }
            else
            {
                using (AddFolderForm a = new AddFolderForm(list)) if (a.ShowDialog(owner) != DialogResult.OK) return ActionResult.Cancelled();
            }
            host.Refresh();
            return ActionResult.Done();
        }
    }
}
