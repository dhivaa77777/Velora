// Velora 6.8 - Beam.Queue.cs: ONE TRANSFER AT A TIME. Only one batch moves data at any moment, across ALL phones and BOTH directions
// (phone -> laptop and laptop -> phone share one lane), because a laptop can fail under two heavy transfers. The unit is a WHOLE BATCH.
//
//   * A batch takes its place in line with a TICKET: for phone -> laptop at the moment the owner says Yes (the order of the Yes answers is
//     kept exactly), for laptop -> phone when the phone accepts. A paused / lost / continued batch takes a NEW ticket = the BACK of the line.
//   * ONE method (Pump) gives the lane to the waiting batch with the oldest ticket - and only when nothing is running. It is called after
//     every change (Fire), so when a batch finishes, fails, is cancelled, paused, lost or stalls, the next one starts by itself.
//   * The lane is never stored anywhere: it is worked out from the states each time (a state is "running" or it is not). So a crash, a
//     restart or a bug can never leave a lane locked: after a restart every unfinished batch is "interrupted" and the lane is empty.
//   * The watchdog stops a batch that was given the lane but whose phone never starts (60 s: it loses its turn) and a batch that moves no
//     byte for 2 minutes (it becomes "interrupted"; the phone continues later = back of the line). The owner may also press Run next / Cancel.
//   * When a batch's turn begins, the Inbox and the free space are looked at again (two batches may fit alone but not together).
//   * The switch "One transfer at a time" (Settings > Beam, on by default): off = the old way (everything may move at once).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SecureFolder
{
    internal sealed partial class BeamEngine
    {
        private bool oneAtATime = true;
        private long ticketCounter = 1000000000L;            // far from zero so "Run next" can always go in front
        private volatile bool fastTick;                       // something waits only for a short hold to end: the keeper looks again soon

        /// <summary>A moving transfer with no byte for this long is stopped (it becomes "interrupted").</summary>
        public TimeSpan StallAfter = TimeSpan.FromMinutes(2);
        /// <summary>A batch that was given the lane and whose phone does not start within this time loses its turn.</summary>
        public TimeSpan GrantAfter = TimeSpan.FromSeconds(60);
        /// <summary>When two phones are answered Yes one after the other, the one answered first has this long to take the lane before a later Yes may go first.</summary>
        public TimeSpan YesHold = TimeSpan.FromSeconds(3);

        public bool OneAtATime { get { lock (sync) return oneAtATime; } }

        /// <summary>How many batches are "running" right now, counted under the lock (the tests use it to prove there are never two).</summary>
        internal int RunningCount() { lock (sync) { int n = 0; foreach (BeamBatch b in batches.Values) if (b.State == "running") n++; return n; } }

        /// <summary>The switch. Off = the old way: waiting batches start at once and several may move together.</summary>
        public void SetOneAtATime(bool on)
        {
            lock (sync) { oneAtATime = on; SaveConfig(); }
            Fire();
        }

        // ---------------- taking a place in line ----------------
        /// <summary>The caller holds the lock. The batch waits for the lane; <paramref name="keepTicket"/>: it keeps the ticket the owner's Yes gave it.</summary>
        private void Enter(BeamBatch b, bool keepTicket)
        {
            if (!(keepTicket && b.Ticket > 0)) b.Ticket = ++ticketCounter;
            b.State = "queued"; b.Message = ""; b.Updated = DateTime.UtcNow; b.Granted = DateTime.MinValue; b.Seen = DateTime.UtcNow;
        }

        /// <summary>
        /// Reads every answer the owner has given so far, in the ORDER they were given (not the order the phones asked): each Yes gets the next ticket.
        /// Safe to call again and again from any thread.
        /// </summary>
        internal void ResolveAll()
        {
            List<BeamBatch> answered = new List<BeamBatch>();
            lock (sync) foreach (BeamBatch b in batches.Values) if (b.State == "asking" && b.Prompt != null && b.Prompt.State != "waiting") answered.Add(b);
            if (answered.Count == 0) return;
            answered.Sort((x, y) => x.Prompt.AnswerSeq.CompareTo(y.Prompt.AnswerSeq));
            List<BeamBatch> refused = new List<BeamBatch>();
            lock (sync)
            {
                foreach (BeamBatch b in answered)
                {
                    if (b.State != "asking") continue;
                    string s = b.Prompt.State;
                    if (s == "allowed") { b.State = "ready"; b.Message = ""; b.Ticket = ++ticketCounter; b.YesSeq = b.Prompt.AnswerSeq; b.YesAt = b.Prompt.Answered; }
                    else { b.State = "refused"; b.Message = s == "refused" ? "You said no on the laptop." : "The laptop did not answer."; b.Finished = DateTime.UtcNow; refused.Add(b); }
                    b.Updated = DateTime.UtcNow;
                }
            }
            foreach (BeamBatch b in refused) History(b, null, "refused");
            Fire();
        }

        // ---------------- the one place that gives the lane ----------------
        /// <summary>
        /// Gives the lane to the waiting batch with the oldest ticket when nothing is running. Called after every change; safe to call from any thread
        /// and as often as wanted: it works from the states alone.
        /// </summary>
        internal void Pump()
        {
            List<BeamBatch> changed = new List<BeamBatch>();
            lock (sync)
            {
                fastTick = false;
                if (!enabled) return;
                DateTime now = DateTime.UtcNow;
                if (!oneAtATime)
                {
                    foreach (BeamBatch b in batches.Values) if (b.State == "queued") { Grant(b, now); changed.Add(b); }
                }
                else
                {
                    for (int guard = 0; guard < 100; guard++)
                    {
                        foreach (BeamBatch b in batches.Values) if (b.State == "running") goto done;           // the lane is busy
                        BeamBatch best = null;
                        foreach (BeamBatch b in batches.Values)
                        {
                            if (b.State != "queued") continue;
                            if (!Eligible(b, now)) continue;
                            if (best == null || b.Ticket < best.Ticket) best = b;
                        }
                        if (best == null) goto done;
                        string why = TurnCheck(best);
                        if (why != null) { best.State = "paused"; best.Message = why; best.Updated = now; changed.Add(best); continue; }     // cannot run now: say why, try the next one
                        Grant(best, now); changed.Add(best);
                        goto done;
                    }
                done:;
                }
            }
            foreach (BeamBatch b in changed) Save(b);
            if (changed.Count > 0) UpdateAwake();
        }

        private void Grant(BeamBatch b, DateTime now)
        {
            b.State = "running"; b.Message = ""; b.Granted = now; b.Updated = now;
            if (b.StartedTicks == 0) b.StartedTicks = now.Ticks;
        }

        /// <summary>The caller holds the lock. A waiting batch may take the lane only when its phone is still here and no older Yes is about to start.</summary>
        private bool Eligible(BeamBatch b, DateTime now)
        {
            if (now - b.Seen > GrantAfter) return false;                       // its phone went away while it waited: it keeps its place but is passed by
            foreach (BeamBatch o in batches.Values)
                if (o != b && o.State == "ready" && o.Dir == "up" && o.Ticket > 0 && o.Ticket < b.Ticket && now - o.YesAt < YesHold && now - o.Seen < GrantAfter)
                { fastTick = true; return false; }                              // the owner said Yes to that one first: its phone has a moment to start
            return true;
        }

        /// <summary>The caller holds the lock. Null = go ahead; otherwise a plain sentence (the batch is paused with it). Looks at the Inbox and the free space AGAIN, now that the turn really begins.</summary>
        private string TurnCheck(BeamBatch b)
        {
            if (b.Dir != "up") return null;
            string why = CheckInbox(b.Inbox);
            if (why != null) return "The Inbox is not ready: " + why;
            long need = 0;
            foreach (BeamFile f in b.Files)
                if (f.State != "done" && f.State != "held" && f.State != "skipped" && f.State != "failed" && f.State != "cancelled") need += Math.Max(0, f.Size - f.Have);
            long free = FreeSpace(b.Inbox);
            if (need > 0 && free >= 0 && free < need + SpaceMargin)
                return "The laptop does not have enough free space for this transfer right now (" + Mb(need) + " are still to come). Free some space, then continue.";
            return null;
        }

        // ---------------- the watchdog ----------------
        /// <summary>
        /// Called by the keeper every few seconds (and by the tests). A running batch whose phone never started loses its turn; one that moved no byte
        /// for <see cref="StallAfter"/> is stopped ("interrupted"); a waiting batch whose phone vanished is dropped from the line. Then the lane is looked at.
        /// </summary>
        internal void Watchdog()
        {
            DateTime now = DateTime.UtcNow;
            List<BeamBatch> hit = new List<BeamBatch>();
            lock (sync)
            {
                foreach (BeamBatch b in batches.Values)
                {
                    if (b.State == "running")
                    {
                        bool checking = false;
                        foreach (BeamFile f in b.Files) if (f.State == "verifying") checking = true;       // the laptop is reading a file back: that is work, not a stall
                        if (checking) continue;
                        DateTime last = b.Meter.LastAdd;
                        if (last < b.Granted)
                        {
                            if (now - b.Granted > GrantAfter) { b.State = "interrupted"; b.Message = "It was this transfer's turn but the phone did not start in time, so the next transfer went first. It continues by itself when the phone is back."; b.Updated = now; hit.Add(b); }
                        }
                        else if (now - last > StallAfter) { b.State = "interrupted"; b.Message = "No data arrived for " + Minutes(StallAfter) + ", so the laptop stopped this transfer. It continues by itself when the phone is back."; b.Updated = now; hit.Add(b); }
                    }
                    else if (b.State == "queued" && now - b.Seen > StallAfter)
                    {
                        b.State = "interrupted"; b.Message = "The phone went away while it was waiting. It continues by itself when the phone is back."; b.Updated = now; hit.Add(b);
                    }
                }
            }
            foreach (BeamBatch b in hit) Save(b);
            if (hit.Count > 0) { UpdateAwake(); Fire(); } else Pump();
        }

        private static string Minutes(TimeSpan t) { return t.TotalMinutes >= 1 ? Math.Round(t.TotalMinutes) + (Math.Round(t.TotalMinutes) == 1 ? " minute" : " minutes") : Math.Round(t.TotalSeconds) + " seconds"; }

        // ---------------- the laptop: Run next ----------------
        /// <summary>The owner moves a waiting batch to the front of the line (it does not stop the one that is moving).</summary>
        public BeamResult RunNext(string id)
        {
            lock (sync)
            {
                BeamBatch b;
                if (!batches.TryGetValue(id ?? "", out b)) return BeamResult.Fail(404, "No such transfer.");
                if (b.State != "queued") return BeamResult.Fail(409, "That transfer is not waiting for its turn.");
                long min = long.MaxValue;
                foreach (BeamBatch o in batches.Values) if (o.State == "queued" && o.Ticket < min) min = o.Ticket;
                if (b.Ticket > min) b.Ticket = min - 1;
                b.Seen = DateTime.UtcNow; b.Updated = DateTime.UtcNow;
            }
            Fire();
            return BeamResult.Ok("{\"ok\":true}");
        }

        // ---------------- what the pages are told ----------------
        /// <summary>The caller holds the lock. 0 when the batch is not waiting; otherwise its place (1 = next) and who it waits for ("Pixel (3 files)").</summary>
        private int QueueInfo(BeamBatch b, out string after)
        {
            after = "";
            if (b.State != "queued") return 0;
            BeamBatch ahead = null; int pos = 1;
            foreach (BeamBatch o in batches.Values)
                if (o.State == "queued" && o != b && o.Ticket < b.Ticket) { pos++; if (ahead == null || o.Ticket > ahead.Ticket) ahead = o; }
            if (ahead == null) foreach (BeamBatch o in batches.Values) if (o.State == "running") { ahead = o; break; }
            if (ahead != null)
            {
                int n = 0; foreach (BeamFile f in ahead.Files) if (f.State != "skipped" && f.State != "cancelled") n++;
                after = (ahead.DeviceName.Length > 0 ? ahead.DeviceName : "another transfer") + " (" + n + (n == 1 ? " file)" : " files)");
            }
            return pos;
        }

        /// <summary>The refusal a phone gets when it asks for data before its turn (nothing is wrong: it only waits).</summary>
        private BeamResult NotYourTurn(BeamBatch b)
        {
            string after; int pos; lock (sync) pos = QueueInfo(b, out after);
            BeamResult r = BeamResult.Fail(409, "Waiting for its turn" + (after.Length > 0 ? " - after " + after : "") + ".");
            r.Json = "{\"error\":" + Http.Json(r.Error) + ",\"state\":\"queued\",\"queued\":true,\"pos\":" + pos + ",\"retry\":3}";
            return r;
        }
    }
}
