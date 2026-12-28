// Velora - part of class Agent (7.3.0): the agents inside the tray program (AgentBoard.cs says what they are, AgentJobs.cs does the work).
// They are woken by the heartbeat Velora already has (every 2 s) and by Beam and new files; most ticks do nothing. While Velora rests
// (battery rest) they are not woken at all. Disk work runs on a worker thread and stops the moment its folder is no longer open.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace SecureFolder
{
    internal sealed partial class Agent
    {
        private int agentTick;
        private volatile bool backupBusy;
        private string backupKey = "";
        private readonly List<string> beamWaiting = new List<string>();
        private string beamOffered = "";
        private readonly HashSet<string> birthdaySeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private string phoneTold;
        private int phoneBad;

        private static bool IsOpen(Guarded g) { return g.Authorized && !g.Missing && !g.LockPending; }

        private void AgentsTick()
        {
            if (exiting) return;
            agentTick++;
            foreach (Guarded g in guarded) if (!IsOpen(g)) AgentBoard.ClearFolder(g.Root);
            try
            {
                if (agentTick % 5 == 0) { AgentBackup(); AgentBirthdays(); AgentBeamOffer(); }      // every 10 s
                if (agentTick % 15 == 0) AgentPhone();                                              // every 30 s
                if (agentTick % 1800 == 30) AgentHealth();                                          // a minute after the start, then hourly
            }
            catch (System.Exception dx) { Diag.Note("Agent.Watchers", dx); }
        }

        /// <summary>Puts a notice on the board (nothing happens when that agent is off) and says it once by the clock.</summary>
        private void Tell(AgentNotice n)
        {
            if (AgentBoard.Post(n)) Post(() => Notify(n.Text, ToolTipIcon.Info, "#/home"));
        }

        private static string Count(int n, string one, string many) { return n == 1 ? "1 " + one : n + " " + many; }

        // ------------------------------------------------------------- backup: a USB drive is in
        private void AgentBackup()
        {
            if (!AgentBoard.On("backup")) { backupKey = ""; return; }
            if (backupBusy) return;
            List<Guarded> open = guarded.FindAll(IsOpen);
            List<string> protectedRoots = guarded.ConvertAll(g => g.Root);
            backupBusy = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { LookForDrive(open, protectedRoots); }
                catch (System.Exception dx) { Diag.Note("Agent.Watchers", dx); }
                finally { backupBusy = false; }
            });
        }

        private void LookForDrive(List<Guarded> open, List<string> protectedRoots)
        {
            string drive = null;
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                if (d.DriveType != DriveType.Removable || !d.IsReady) continue;
                if (protectedRoots.Exists(r => r.StartsWith(d.Name, StringComparison.OrdinalIgnoreCase))) continue;   // a folder that lives on this stick
                drive = d.Name; break;
            }
            if (drive == null) { if (backupKey.Length > 0) AgentBoard.Clear("backup"); backupKey = ""; return; }
            string key = drive + "|" + string.Join("|", open.ConvertAll(g => g.Root).ToArray());
            if (key == backupKey) return;
            backupKey = key;

            if (open.Count == 0)
            {
                // only for a drive Velora has backed up to before: any other stick is none of its business while everything is locked
                if (Directory.Exists(Path.Combine(drive, "Velora backup")))
                    Tell(new AgentNotice { Agent = "backup", Text = "Your backup drive " + drive + " is in.", Detail = "Open a protected folder and Velora offers to copy what is new." }.Button("dismiss", "OK"));
                return;
            }

            List<Guarded> from = new List<Guarded>(); List<string> dests = new List<string>(); List<List<string>> files = new List<List<string>>();
            int count = 0; long bytes = 0; StringBuilder names = new StringBuilder();
            foreach (Guarded g in open)
            {
                long b; string dest = AgentJobs.BackupFolder(drive, g.Info.Name);
                List<string> list = AgentJobs.NotYetCopied(g.Root, dest, out b);
                if (list.Count == 0) continue;
                from.Add(g); dests.Add(dest); files.Add(list); count += list.Count; bytes += b;
                names.Append(names.Length > 0 ? ", " : "").Append('"').Append(g.Info.Name).Append('"');
            }
            if (count == 0) { AgentBoard.Clear("backup"); return; }
            AgentNotice n = new AgentNotice
            {
                Agent = "backup", Folder = from.Count == 1 ? from[0].Root : "",
                Text = Count(count, "file is", "files are") + " not on drive " + drive + " yet.",
                Detail = "From " + names + " (" + (bytes / 1048576 + 1) + " MB). The copies on the drive are NOT protected: anyone holding the drive can open them."
            };
            n.Button("copy", "Copy to " + drive).Button("dismiss", "Not now");
            string target = drive; long need = bytes; int total = count;
            n.Run = what =>
            {
                long free = new DriveInfo(target).AvailableFreeSpace;
                if (free < need + 1048576) return "Drive " + target + " does not have room: " + (need / 1048576 + 1) + " MB needed, " + free / 1048576 + " MB free.";
                backupBusy = true;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    int done = 0, failed = 0;
                    try
                    {
                        for (int i = 0; i < from.Count; i++)
                        {
                            Guarded g = from[i]; int f;
                            done += AgentJobs.Copy(g.Root, dests[i], files[i], () => IsOpen(g) && !exiting, out f);
                            failed += f;
                        }
                    }
                    catch (System.Exception dx) { Diag.Note("Agent.Watchers", dx); }
                    finally { backupBusy = false; }
                    Tell(new AgentNotice { Agent = "backup", Text = done == total ? "Backup finished: " + Count(done, "file", "files") + " copied to " + target
                        : "Backup stopped: " + done + " of " + total + " files copied to " + target + (failed > 0 ? " (" + failed + " could not be copied)." : " (the folder locked).") }.Button("dismiss", "OK"));
                    foreach (Guarded g in from) if (IsOpen(g)) LogEvent(g.Root, "Backup to " + target, Count(done, "file", "files") + " copied to the drive " + target + " by the Backup agent.");
                });
                return "Copying " + Count(total, "file", "files") + " to " + target + " - keep the drive in and the folder open.";
            };
            Tell(n);
        }

        // ------------------------------------------------------------- Beam mover
        private void AgentBeam(List<string> received)
        {
            if (!AgentBoard.On("beam")) return;
            lock (beamWaiting) foreach (string f in received) if (AgentJobs.IsPhotoOrVideo(f) && !beamWaiting.Contains(f)) beamWaiting.Add(f);
            AgentBeamOffer();
        }

        private void AgentBeamOffer()
        {
            List<string> files;
            lock (beamWaiting)
            {
                if (!AgentBoard.On("beam")) { beamWaiting.Clear(); beamOffered = ""; return; }
                beamWaiting.RemoveAll(f => !File.Exists(f));
                files = new List<string>(beamWaiting);
            }
            if (files.Count == 0) return;
            List<Guarded> open = guarded.FindAll(IsOpen);
            string key = files.Count + "|" + files[files.Count - 1] + "|" + string.Join("|", open.ConvertAll(g => g.Root).ToArray());
            if (key == beamOffered) return;
            beamOffered = key;
            AgentNotice n = new AgentNotice { Agent = "beam", Text = Count(files.Count, "photo or video", "photos and videos") + " arrived by Beam." };
            if (open.Count == 0) n.Detail = "They are in your Beam folder, which is not protected. Open a protected folder and Velora offers to move them into it.";
            else
            {
                n.Detail = "Your Beam folder is not protected. Move them into a protected folder?";
                for (int i = 0; i < open.Count && i < 3; i++) n.Button("move" + i, "Move into " + open[i].Info.Name);
                n.Run = what =>
                {
                    int at = what[what.Length - 1] - '0';
                    if (at < 0 || at >= open.Count || !IsOpen(open[at])) return "That folder is locked now. Open it and the offer comes back.";
                    Guarded g = open[at];
                    int moved = AgentJobs.MoveInto(files, g.Root, () => IsOpen(g));
                    lock (beamWaiting) beamWaiting.RemoveAll(f => !File.Exists(f));
                    return "Moved " + Count(moved, "file", "files") + " into \"" + g.Info.Name + "\", in its folder \"From Beam\".";
                };
            }
            n.Button("dismiss", "Not now");
            Tell(n);
        }

        // ------------------------------------------------------------- duplicates
        private void AgentDuplicates(Guarded g, List<string> added)
        {
            if (added.Count == 0 || !AgentBoard.On("duplicates")) return;
            string root = g.Root, name = g.Info.Name;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    List<string> twins = AgentJobs.AlreadyThere(root, added, () => IsOpen(g));
                    if (twins.Count == 0 || !IsOpen(g)) return;
                    string sample = string.Join(", ", twins.GetRange(0, Math.Min(5, twins.Count)).ToArray());
                    Tell(new AgentNotice
                    {
                        Agent = "duplicates", Folder = root,
                        Text = Count(twins.Count, "file you added is", "files you added are") + " already in that folder.",
                        Detail = "In \"" + name + "\": " + sample + (twins.Count > 5 ? " and " + (twins.Count - 5) + " more" : "") + ". Nothing was deleted."
                    }.Button("dismiss", "OK"));
                }
                catch (System.Exception dx) { Diag.Note("Agent.Watchers", dx); }
            });
        }

        // ------------------------------------------------------------- birthdays
        private void AgentBirthdays()
        {
            if (!AgentBoard.On("birthday")) { birthdaySeen.Clear(); return; }
            DateTime today = DateTime.Now.Date;
            foreach (Guarded g in guarded)
            {
                if (!IsOpen(g)) continue;
                string key = g.Root + "|" + today.ToString("yyyy-MM-dd");
                if (birthdaySeen.Contains(key)) continue;
                string file = Path.Combine(Path.Combine(g.Root, ".velora"), "people.txt");
                if (!File.Exists(file)) continue;
                int n;
                try { n = AgentJobs.BirthdaysOn(File.ReadAllText(file, Encoding.UTF8), today); }
                catch (System.Exception dx) { Diag.Note("Agent.Watchers", dx); continue; }
                birthdaySeen.Add(key);
                if (n > 0)
                    Tell(new AgentNotice { Agent = "birthday", Folder = g.Root, Text = n == 1 ? "Someone in your gallery has a birthday today." : n + " people in your gallery have a birthday today." }
                        .Button("#/gallery", "Open the gallery").Button("dismiss", "OK"));
            }
        }

        // ------------------------------------------------------------- phone connection
        private void AgentPhone()
        {
            string trouble = null;
            if (AgentBoard.On("phone") && phone != null)
                trouble = AgentJobs.PhoneTrouble(phone.Enabled, phone.Devices.Count, phone.Why != null ? phone.Why() : "");
            else phoneTold = null;
            if (trouble == null) { phoneBad = 0; if (phoneTold != null) AgentBoard.Clear("phone"); phoneTold = null; return; }
            if (++phoneBad < 2 || trouble == phoneTold) return;                  // a network that is only changing over is not trouble
            phoneTold = trouble;
            Tell(new AgentNotice { Agent = "phone", Text = "Your phone cannot reach this PC right now.", Detail = trouble }
                .Button("#/settings/network", "Network settings").Button("dismiss", "OK"));
        }

        // ------------------------------------------------------------- weekly health check
        private void AgentHealth()
        {
            VeloraServer s = server;
            if (s == null || !AgentBoard.On("health") || !AgentBoard.Due("health", DateTime.Now, 7)) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    List<string> problems = AgentJobs.Problems(s.DoctorJson());
                    if (problems.Count == 0) { AgentBoard.Clear("health"); return; }
                    Tell(new AgentNotice { Agent = "health", Text = "Velora's weekly check found " + Count(problems.Count, "thing", "things") + " to look at.", Detail = string.Join(" ", problems.ToArray()) }
                        .Button("#/settings/about", "Check this PC").Button("dismiss", "OK"));
                }
                catch (System.Exception dx) { Diag.Note("Agent.Watchers", dx); }
            });
        }
    }
}
