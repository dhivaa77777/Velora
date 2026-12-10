// SecureFolder - Agent.CopyPaste.cs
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
        // ---------------- where did an item come from? ----------------
        private static bool SameContent(string a, string b)
        {
            try
            {
                if (File.Exists(a) && File.Exists(b))
                {
                    FileInfo x = new FileInfo(a), y = new FileInfo(b);
                    return x.Length == y.Length && Math.Abs((x.LastWriteTimeUtc - y.LastWriteTimeUtc).TotalSeconds) < 2.5;
                }
                if (Directory.Exists(a) && Directory.Exists(b))
                {
                    HashSet<string> src = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (string e in Directory.EnumerateFileSystemEntries(b)) src.Add(Path.GetFileName(e));
                    int n = 0;
                    foreach (string e in Directory.EnumerateFileSystemEntries(a)) { n++; if (!src.Contains(Path.GetFileName(e))) return false; }
                    return n > 0 || src.Count == 0;
                }
            }
            catch (System.Exception dx) { Diag.Note("Agent.CopyPaste", dx); }
            return false;
        }

        /// <summary>
        /// Finds the protected folder an item (now at <paramref name="current"/>, originally named <paramref name="name"/>) came from.
        /// Returns null if it did not come from one, or its Copy-out was already approved.
        /// </summary>
        private OutItem FindSource(string current, string name, Guarded exclude, out Guarded from)
        {
            from = null;
            foreach (Guarded g in guarded)
            {
                if (g == exclude || g.Missing) continue;
                if (PathCanon.IsInside(current, g.Root)) continue;
                foreach (string src in g.FindByName(name))
                {
                    if (g.Vault.IsVaultPath(src)) continue;
                    if (!SameContent(current, src)) continue;
                    if (g.IsApprovedOut(src)) return null;
                    from = g; OutItem o = new OutItem(); o.Src = src; return o;
                }
                string removed = g.Paste != null ? g.Paste.RecentlyRemoved(name, TimeSpan.FromSeconds(30)) : null;
                if (removed != null && !g.Vault.IsVaultPath(removed) && PathCanon.IsInside(removed, g.Root) && !g.IsApprovedOut(removed))
                {
                    from = g; OutItem o = new OutItem(); o.Src = removed; o.Moved = true; return o;
                }
            }
            return null;
        }

        // ---------------- paste-in ----------------
        private void OnNewItems(Guarded g, List<HeldItem> items)
        {
            Program.Trace("new items in " + g.Info.Name + ": " + string.Join(" | ", items.ConvertAll(i => i.Original + (i.Id != null ? " [held]" : " [not held]")).ToArray()));
            Approval a = approvals.Find(x => x.G == g && x.Kind == PwKind.Paste);
            if (a == null) { a = new Approval(); a.G = g; a.Kind = PwKind.Paste; approvals.Add(a); }
            a.Held.AddRange(items);
            ProcessApprovals();
        }

        // ---------------- copy-out: clipboard ----------------
        private void OnClipboard()
        {
            if (exiting) return;
            bool cut;
            List<string> files = ClipboardGuard.ReadFiles(out cut);
            if (files == null || files.Count == 0 || clip.IsOwnRestore(files)) return;
            foreach (Guarded g in guarded)
            {
                if (g.Missing) continue;
                List<string> mine = files.FindAll(p => PathCanon.IsInside(p, g.Root) && !g.Vault.IsVaultPath(p) && !IsHoldingPath(p));
                if (mine.Count == 0) continue;
                clip.Clear();                                   // nothing can be pasted until the password is given
                Program.Trace("clipboard " + (cut ? "cut" : "copy") + " from " + g.Info.Name + ": " + string.Join(" | ", files.ToArray()));
                Approval a = new Approval();
                a.G = g; a.Kind = PwKind.Copy; a.ClipFiles = files; a.ClipCut = cut;
                approvals.RemoveAll(x => x.ClipFiles != null);
                approvals.Add(a);
                ProcessApprovals();
                return;
            }
        }

        // ---------------- copy-out: drag and drop / Send to ----------------
        private void OnArrived(string path)
        {
            if (exiting) return;
            DateTime exp;
            if (ownOut.TryGetValue(path, out exp) && exp > DateTime.UtcNow) return;
            if (IsHoldingPath(path)) return;
            string name = Path.GetFileName(path);
            if (string.IsNullOrEmpty(name)) return;
            // Arrivals INSIDE a protected folder are the paste-in guard's job (it also checks cross-folder copies).
            foreach (Guarded g in guarded) if (PathCanon.IsInside(path, g.Root)) return;
            // Quick filter: only items whose name exists in (or just left) a protected folder are interesting.
            bool possible = false;
            foreach (Guarded g in guarded)
            {
                if (g.Missing) continue;
                if (g.FindByName(name).Count > 0) possible = true;
                if (!possible && g.Paste != null && g.Paste.RecentlyRemoved(name, TimeSpan.FromSeconds(30)) != null) possible = true;
                if (possible) break;
            }
            if (!possible) return;
            if (!candidates.ContainsKey(path))
            {
                Candidate c = new Candidate();
                c.Path = path; c.First = c.StableSince = DateTime.UtcNow;
                candidates[path] = c;
            }
        }

        private static long Signature(string path)
        {
            try
            {
                if (File.Exists(path)) return new FileInfo(path).Length;
                if (!Directory.Exists(path)) return -2;
                long sig = 0; int n = 0;
                foreach (FileInfo f in new DirectoryInfo(path).EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    sig += f.Length + 1;
                    if (++n > 20000) break;
                }
                return sig;
            }
            catch { return -3; }
        }

        private static bool BeingWritten(string path)
        {
            if (!File.Exists(path)) return false;
            try { using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) return false; }
            catch (IOException) { return true; }
            catch { return false; }
        }

        /// <summary>Waits until a dropped item has finished copying, then checks where it came from.</summary>
        private void SettleCandidates()
        {
            if (exiting || candidates.Count == 0) return;
            DateTime now = DateTime.UtcNow;
            foreach (Candidate c in new List<Candidate>(candidates.Values))
            {
                bool exists = File.Exists(c.Path) || Directory.Exists(c.Path);
                if (!exists || now - c.First > TimeSpan.FromMinutes(30)) { candidates.Remove(c.Path); continue; }
                long sig = Signature(c.Path);
                if (sig != c.Sig || BeingWritten(c.Path)) { c.Sig = sig; c.StableSince = now; continue; }
                if (now - c.StableSince < TimeSpan.FromSeconds(1.5)) continue;
                candidates.Remove(c.Path);
                Guarded from;
                OutItem o = FindSource(c.Path, Path.GetFileName(c.Path), null, out from);
                if (o == null) continue;
                o.Dest = c.Path;
                o.Box = OutboxFor(c.Path);
                if (o.Box != null) o.Id = o.Box.Put(c.Path, o.Src + "|" + (o.Moved ? "1" : "0") + "|" + from.Root);   // hold it first
                Program.Trace("left " + from.Info.Name + ": " + c.Path + (o.Moved ? " (moved)" : " (copied)") + (o.Id != null ? " [held]" : " [not held]"));
                Approval a = approvals.Find(x => x.G == from && x.Kind == PwKind.Copy && x.ClipFiles == null);
                if (a == null) { a = new Approval(); a.G = from; a.Kind = PwKind.Copy; approvals.Add(a); }
                a.Out.Add(o);
            }
            ProcessApprovals();
        }

        /// <summary>A holding area on the same drive as <paramref name="path"/> (so holding is an instant move).</summary>
        private HoldingArea OutboxFor(string path)
        {
            string vol;
            try { vol = Path.GetPathRoot(Path.GetFullPath(path)); } catch { return null; }
            HoldingArea h;
            if (outboxes.TryGetValue(vol, out h)) return h;
            h = null;
            try
            {
                string dir = HoldingArea.SameVolume(Program.UserDir, path)
                    ? Path.Combine(Program.UserDir, "outbox")
                    : Path.Combine(vol, ".sfoutbox");
                h = new HoldingArea(dir);
                h.Touching = p => ownOut[p] = DateTime.UtcNow.AddSeconds(10);
            }
            catch { h = null; }
            outboxes[vol] = h;
            return h;
        }

        /// <summary>Items held in an outbox when SecureFolder was stopped mid-question go back to where they came from.</summary>
        private void RecoverOutboxes()
        {
            List<string> places = new List<string> { Path.Combine(Program.UserDir, "outbox") };
            try { foreach (DriveInfo d in DriveInfo.GetDrives()) if (d.IsReady) places.Add(Path.Combine(d.RootDirectory.FullName, ".sfoutbox")); } catch (System.Exception dx) { Diag.Note("Agent.CopyPaste", dx); }
            foreach (string dir in places)
            {
                if (!Directory.Exists(dir)) continue;
                HoldingArea h = new HoldingArea(dir);
                foreach (KeyValuePair<string, string> kv in h.Snapshot())
                {
                    string[] t = h.Tag(kv.Key).Split('|');
                    try
                    {
                        if (t.Length >= 2 && t[1] == "1" && t[0].Length > 0) h.ReleaseTo(kv.Key, t[0]);   // moved out: put it back
                        else h.Release(kv.Key);                                                        // copy: let it go where it was put (Velora never deletes)
                    }
                    catch (System.Exception dx) { Diag.Note("Agent.CopyPaste", dx); }
                }
            }
        }
    }
}
