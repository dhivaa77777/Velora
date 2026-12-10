// SecureFolder - Agent.Approvals.cs
// Part of class Agent (split from Agent.cs for readability: the code is unchanged). 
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
        // ---------------- approval windows (one at a time) ----------------
        private string Verify(FolderInfo f, PwKind k, string pw)
        {
            string r = Helper.Try("VERIFY", f.FolderPath, ((int)k).ToString(), pw);
            if (r != null) Post(RefreshSoon);        // a wrong password: check the "3 in a row" rule straight away
            return r;
        }

        private void ProcessApprovals()
        {
            if (activeDialog != null || approvals.Count == 0 || exiting) return;
            Approval a = approvals[0];
            approvals.RemoveAt(0);
            Guarded g = a.G;
            if (!guarded.Contains(g)) { if (a.Done != null) a.Done(false); ProcessApprovals(); return; }
            if (a.MuseSave != null) AskMuseSave(g, a);
            else if (a.Kind == PwKind.Paste) AskPaste(g, a);
            else if (a.ClipFiles != null) AskClipboard(g, a);
            else AskDragOut(g, a);
            ProcessApprovals();
        }

        private void AskPaste(Guarded g, Approval a)
        {
            List<HeldItem> items = a.Held.FindAll(h => h.Id != null
                ? (File.Exists(g.Paste.Hold.HeldPath(h.Id)) || Directory.Exists(g.Paste.Hold.HeldPath(h.Id)))
                : (File.Exists(h.Original) || Directory.Exists(h.Original)));
            if (items.Count == 0 || g.Paste == null) return;

            // Did any of it come from another protected folder? Then that folder's Copy-out password is needed too.
            Guarded from = null;
            Dictionary<HeldItem, OutItem> origin = new Dictionary<HeldItem, OutItem>();
            foreach (HeldItem h in items)
            {
                Guarded f;
                OutItem o = FindSource(h.Id != null ? g.Paste.Hold.HeldPath(h.Id) : h.Original, Path.GetFileName(h.Original), g, out f);
                if (o != null && (from == null || from == f)) { from = f; origin[h] = o; }
            }

            List<string> shown = items.ConvertAll(h =>
            {
                string rel = h.Original.Length > g.Root.Length ? h.Original.Substring(g.Root.Length).TrimStart('\\') : h.Original;
                string held = h.Id != null ? g.Paste.Hold.HeldPath(h.Id) : h.Original;
                return rel + (Directory.Exists(held) ? "  (folder)" : "") + (h.Replaced ? "  (replaced an existing file)" : "");
            });
            string n = items.Count == 1 ? "1 item" : items.Count + " items";
            FolderInfo fi = g.Info;
            FolderInfo src = from != null ? from.Info : null;

            List<string> labels = new List<string>();
            List<Func<string, string>> checks = new List<Func<string, string>>();
            if (!g.Authorized) { labels.Add("Open password of \"" + fi.Name + "\""); checks.Add(pw => Verify(fi, PwKind.Open, pw)); }
            labels.Add(Kinds.Cap(fi.PwLabel(PwKind.Paste)) + " of \"" + fi.Name + "\""); checks.Add(pw => Verify(fi, PwKind.Paste, pw));
            if (src != null) { labels.Add(Kinds.Cap(src.PwLabel(PwKind.Copy)) + " of \"" + src.Name + "\""); checks.Add(pw => Verify(src, PwKind.Copy, pw)); }
            if (labels.Count > 1) for (int i = 0; i < labels.Count; i++) labels[i] = (i + 1) + ".  " + labels[i];

            string msg = !g.Authorized
                ? "Something was saved, downloaded or pasted into this folder while it was locked. It has been set aside and is not in the folder."
                : "Something was pasted into this protected folder. It has been set aside and is not in the folder yet.";
            if (src != null) msg += " It came from the protected folder \"" + src.Name + "\", so that folder's " + src.PwLabel(PwKind.Copy) + " is needed too.";
            msg += labels.Count > 1 ? " Enter them to let it in." : " Enter the " + fi.PwLabel(PwKind.Paste) + " to let it in.";

            string reject = "If you reject, " + (src != null && origin.Values.Count > 0 && new List<OutItem>(origin.Values).Exists(o => o.Moved)
                ? "items moved from \"" + src.Name + "\" go back there and anything else is deleted permanently."
                : "these items are deleted permanently.");

            bool allowed;
            using (PasswordForm f = new PasswordForm("Velora - New items", g.Authorized ? Glyph.Paste : Glyph.Lock,
                n + (g.Authorized ? " pasted into \"" : " saved into locked \"") + fi.Name + "\"", msg, shown,
                labels.ToArray(), "Allow", "Reject", reject,
                v =>
                {
                    for (int i = 0; i < checks.Count; i++)
                    {
                        string e = checks[i](v[i]);
                        if (e != null) return (labels.Count > 1 ? labels[i].Substring(4) + ": " : "") + e;
                    }
                    return null;
                }, null))
            {
                ShowDialog(f);
                allowed = f.Allowed;
            }

            {
                List<KeyValuePair<string, string>> list = items.ConvertAll(h => new KeyValuePair<string, string>(
                    (h.Original.Length > g.Root.Length ? h.Original.Substring(g.Root.Length).TrimStart('\\') : h.Original) + (h.Replaced ? " [replaced an existing file]" : ""),
                    h.Id != null ? g.Paste.Hold.HeldPath(h.Id) : h.Original));
                string where = !g.Authorized ? " while it was locked (saved, downloaded or pasted)" : "";
                LogEvent(g.Root, allowed ? n + " pasted in" : "Paste rejected (" + n + ")",
                    n + " arrived in \"" + fi.Name + "\"" + where + ".\n"
                    + (allowed ? "Result: ALLOWED - the " + fi.PwLabel(PwKind.Paste) + (!g.Authorized ? " and the Open password were" : " was") + " entered, so they were let in."
                               : "Result: REJECTED - " + (src != null ? "items moved from \"" + src.Name + "\" went back there; anything else was deleted." : "they were deleted."))
                    + (src != null ? "\nThey came from the protected folder \"" + src.Name + "\" (its " + src.PwLabel(PwKind.Copy) + " was required too)." : "")
                    + "\nInto: " + g.Root + "\n\n" + DescribeItems(list));
            }
            if (allowed)
            {
                g.Paste.Allow(items);
                if (from != null) foreach (OutItem o in origin.Values) from.ApproveOut(o.Src);
                if (!g.Authorized) TryLock(g);
                return;
            }
            // Rejected: items moved here from another protected folder go back; everything else is deleted.
            List<HeldItem> delete = new List<HeldItem>();
            foreach (HeldItem h in items)
            {
                OutItem o;
                if (origin.TryGetValue(h, out o) && o.Moved && h.Id != null)
                {
                    if (from.Paste != null) from.Paste.Ignore(o.Src);
                    string id = h.Id;
                    HoldingArea box = g.Paste.Hold;
                    string back = o.Src;
                    ThreadPool.QueueUserWorkItem(_ => { try { box.ReleaseTo(id, back); } catch (System.Exception dx) { Diag.Note("Agent.Approvals", dx); } });
                }
                else delete.Add(h);
            }
            g.Paste.Reject(delete);
        }

        /// <summary>
        /// Called on the Muse Door's thread: queues a Copy-out question like any other and waits for the answer
        /// (gives up if the door closes or after 5 minutes).
        /// </summary>
        private bool MuseAskSave(Guarded g, MuseDoor door, List<string> paths)
        {
            if (!OneLock.CopyPasteGuards)
            {
                // Velora 4.2: the folder is already open with its one password - saving a photo asks nothing more.
                string n = paths.Count == 1 ? "1 photo" : paths.Count + " photos";
                LogEvent(g.Root, n + " saved from the gallery", n + " of \"" + g.Info.Name + "\" saved from the gallery to the browser's downloads (the folder was open).");
                return door != null && !door.Closed;
            }
            bool answer = false;
            using (ManualResetEvent done = new ManualResetEvent(false))
            {
                ManualResetEvent ev = done;
                Approval ap = new Approval();
                ap.G = g; ap.Kind = PwKind.Copy; ap.MuseSave = paths;
                ap.Done = ok => { answer = ok; try { ev.Set(); } catch (System.Exception dx) { Diag.Note("Agent.Approvals", dx); } };
                Post(() => { approvals.Add(ap); ProcessApprovals(); });
                DateTime give = DateTime.UtcNow.AddMinutes(5);
                while (!done.WaitOne(1000))
                    if (door == null || door.Closed || DateTime.UtcNow > give) { ap.Done = null; Post(() => approvals.Remove(ap)); return false; }
                ap.Done = null;
            }
            return answer && door != null && !door.Closed;
        }

        private void AskMuseSave(Guarded g, Approval a)
        {
            List<string> items = a.MuseSave;
            string n = items.Count == 1 ? "1 photo" : items.Count + " photos";
            FolderInfo fi = g.Info;
            List<string> shown = items.ConvertAll(p => p.Length > g.Root.Length ? p.Substring(g.Root.Length).TrimStart('\\') : Path.GetFileName(p));
            bool allowed = false;
            if (museFolder == g)
                using (PasswordForm f = new PasswordForm("Velora - Save from Muse", Glyph.Copy, "Saving " + n + " out of \"" + fi.Name + "\"",
                    "The Muse page wants to save this to your PC (your browser's Downloads folder). Enter this folder's " + fi.PwLabel(PwKind.Copy) + " to allow it.",
                    shown, new string[] { Kinds.Cap(fi.PwLabel(PwKind.Copy)) }, "Allow", "Reject", "If you reject, nothing is saved.",
                    v => Verify(fi, PwKind.Copy, v[0]), null))
                {
                    ShowDialog(f);
                    allowed = f.Allowed && museFolder == g;
                }
            LogEvent(g.Root, allowed ? n + " saved from Muse" : "Muse save rejected (" + n + ")",
                n + " was asked to be saved from the Muse gallery of \"" + fi.Name + "\" to the browser's downloads.\n"
                + (allowed ? "Result: ALLOWED - the " + fi.PwLabel(PwKind.Copy) + " was entered, so the browser was given the photo once."
                           : "Result: REJECTED - nothing was saved.")
                + "\n\n" + DescribeItems(items.ConvertAll(p => new KeyValuePair<string, string>(p.Length > g.Root.Length ? p.Substring(g.Root.Length).TrimStart('\\') : Path.GetFileName(p), p))));
            if (allowed) foreach (string p in items) g.ApproveOut(p);      // the download arriving later is already approved
            Action<bool> done = a.Done;
            if (done != null) done(allowed);
        }

        private void AskClipboard(Guarded g, Approval a)
        {
            List<string> items = a.ClipFiles;
            string n = items.Count == 1 ? "1 item" : items.Count + " items";
            FolderInfo fi = g.Info;
            List<string> shown = items.ConvertAll(p => Path.GetFileName(p) + (Directory.Exists(p) ? "  (folder)" : ""));
            bool allowed;
            using (PasswordForm f = new PasswordForm("Velora - Copy out", Glyph.Copy, (a.ClipCut ? "Cutting " : "Copying ") + n + " out of \"" + fi.Name + "\"",
                "Nothing has been copied yet (the clipboard was emptied). Enter this folder's " + fi.PwLabel(PwKind.Copy) + " to put them on the clipboard.",
                shown, new string[] { Kinds.Cap(fi.PwLabel(PwKind.Copy)) }, "Allow", "Reject", "If you reject, nothing is copied.",
                v => Verify(fi, PwKind.Copy, v[0]), null))
            {
                ShowDialog(f);
                allowed = f.Allowed;
            }
            LogEvent(g.Root, allowed ? n + (a.ClipCut ? " cut out" : " copied out") : (a.ClipCut ? "Cut rejected (" : "Copy-out rejected (") + n + ")",
                n + " " + (a.ClipCut ? "cut (Ctrl+X)" : "copied (Ctrl+C / Copy)") + " from \"" + fi.Name + "\" to the clipboard.\n"
                + (allowed ? "Result: ALLOWED - the " + fi.PwLabel(PwKind.Copy) + " was entered, so they were put on the clipboard to be pasted elsewhere."
                           : "Result: REJECTED - the clipboard was emptied, nothing was copied.")
                + "\nFrom: " + (items.Count > 0 ? Path.GetDirectoryName(items[0]) : g.Root) + "\n\n"
                + DescribeItems(items.ConvertAll(p => new KeyValuePair<string, string>(p.Length > g.Root.Length ? p.Substring(g.Root.Length).TrimStart('\\') : Path.GetFileName(p), p))));
            if (!allowed) return;
            foreach (string p in items) if (PathCanon.IsInside(p, g.Root)) g.ApproveOut(p);
            if (clip != null) clip.Restore(items, a.ClipCut);
        }

        private void AskDragOut(Guarded g, Approval a)
        {
            List<OutItem> items = a.Out.FindAll(o => o.Id != null
                ? (File.Exists(o.Box.HeldPath(o.Id)) || Directory.Exists(o.Box.HeldPath(o.Id)))
                : (File.Exists(o.Dest) || Directory.Exists(o.Dest)));
            if (items.Count == 0) return;
            bool moved = items.Exists(o => o.Moved);
            string n = items.Count == 1 ? "1 item" : items.Count + " items";
            FolderInfo fi = g.Info;
            List<string> shown = items.ConvertAll(o => Path.GetFileName(o.Dest));
            bool allowed;
            using (PasswordForm f = new PasswordForm("Velora - Copy out", Glyph.Copy, n + " taken out of \"" + fi.Name + "\"",
                "They were " + (moved ? "moved" : "copied") + " to " + Path.GetDirectoryName(items[0].Dest) + " and have been set aside until you decide. Enter this folder's " + fi.PwLabel(PwKind.Copy) + " to let them go.",
                shown, new string[] { Kinds.Cap(fi.PwLabel(PwKind.Copy)) }, "Allow", "Reject",
                moved ? "If you reject, they go back into the folder." : "If you reject, the copies are deleted (the originals stay in the folder).",
                v => Verify(fi, PwKind.Copy, v[0]), null))
            {
                ShowDialog(f);
                allowed = f.Allowed;
            }
            {
                string to = Path.GetDirectoryName(items[0].Dest);
                LogEvent(g.Root, allowed ? n + (moved ? " moved to " : " copied to ") + Path.GetFileName(to.TrimEnd('\\')) : (moved ? "Move-out rejected (" : "Copy-out rejected (") + n + ")",
                    n + (moved ? " moved" : " copied") + " out of \"" + fi.Name + "\" by dragging / Send to.\n"
                    + (allowed ? "Result: ALLOWED - the " + fi.PwLabel(PwKind.Copy) + " was entered, so they stayed at the destination."
                               : "Result: REJECTED - " + (moved ? "they were moved back into the folder." : "the copies were deleted (the originals stayed in the folder)."))
                    + "\nFrom: " + Path.GetDirectoryName(items[0].Src) + "\nTo: " + to + "\n\n"
                    + DescribeItems(items.ConvertAll(o => new KeyValuePair<string, string>(Path.GetFileName(o.Dest), o.Id != null ? o.Box.HeldPath(o.Id) : o.Dest))));
            }
            foreach (OutItem o in items)
            {
                OutItem x = o;
                if (allowed)
                {
                    g.ApproveOut(x.Src);
                    if (x.Id != null) { try { x.Box.Release(x.Id); } catch (System.Exception dx) { Diag.Note("Agent.Approvals", dx); } }
                }
                else if (x.Moved)
                {
                    if (g.Paste != null) g.Paste.Ignore(x.Src);
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        try { if (x.Id != null) x.Box.ReleaseTo(x.Id, x.Src); else Mover.MoveBack(x.Dest, x.Src); } catch (System.Exception dx) { Diag.Note("Agent.Approvals", dx); }
                    });
                }
                else
                {
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        try { if (x.Id != null) x.Box.Release(x.Id); } catch (System.Exception dx) { Diag.Note("Agent.Approvals", dx); }      // Velora never deletes (gap 44)
                    });
                }
            }
        }
    }
}
