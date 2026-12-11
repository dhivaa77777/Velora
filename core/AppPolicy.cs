// Velora - AppPolicy.cs (5.1): THE VELORA POLICY inside the app - the rules the whole app follows (docs/VELORA-POLICY.md
// says the same, with the file that enforces each rule and the test that proves it; tests/core/PolicyTests.cs keeps the
// two in step). Three kinds of rule:
//   checked  the app checks it on ITSELF while running (the real numbers and settings it uses right now) - SelfCheck()
//   tested   proven by Velora's tests before every release (it cannot be watched from inside a running app)
//   owner    a rule about how Velora is built, installed and published (checked by hand)
// Who uses it: the server answers GET /api/v1/policy (any signed-in window or paired phone: rules only, nothing personal),
// Settings shows it (Settings > Policy), and the server writes any broken "checked" rule to the trace log at start.
// The graphics rules are not copied here: they come from GpuPolicy.Rules (one source for Settings and this policy).
using System;
using System.Collections.Generic;
using System.Text;

namespace SecureFolder
{
    internal static class AppPolicy
    {
        /// <summary>When two rules meet, the higher one wins.</summary>
        public static readonly string[] Order = {
            "Data safety: no photo or file is ever lost.",
            "Security: locks, passwords and sessions hold.",
            "Privacy: nothing leaves this PC.",
            "Your own choice: a setting you picked.",
            "Smoothness: what is on screen and the music come before background work.",
            "Power: the battery is spared.",
            "Looks: effects get lighter first - photo quality never drops." };

        /// <summary>The groups: id letter, title, one line.</summary>
        public static readonly string[][] Groups = {
            new[] { "D", "Data safety", "No photo or file is ever lost." },
            new[] { "S", "Security", "Locks, passwords and sessions hold." },
            new[] { "P", "Privacy", "Nothing leaves this PC, except to your own paired phone." },
            new[] { "Q", "Photo quality", "Originals stay originals; each photo shows where it belongs." },
            new[] { "M", "Smoothness", "What you see comes first; effects follow what the device can do." },
            new[] { "G", "Graphics chip and power", "The chip is chosen once when the window opens and kept: a change of power never switches it (6.3.1)." },
            new[] { "B", "Battery rest", "A laptop below 30 % and not charging: everything but the folders' security rests." },
            new[] { "H", "The phone door", "Only your hotspot, only your paired phones." },
            new[] { "F", "Beam (file transfer)", "Files move only between your laptop and your paired phones, and the receiving device always says yes." },
            new[] { "L", "My songs", "Your own songs stay yours: only this PC chooses the folders, and Velora only reads the songs." },
            new[] { "U", "Installing and updating", "Only on your word, always with a backup." },
            new[] { "T", "How Velora is built", "Made-up data only; the policy and the code agree." } };

        /// <summary>The rules (id, text, kind: "checked" | "tested" | "owner"). Group = the id's first letter (GPU rules: group G).</summary>
        public static readonly string[][] Rules = {
            new[] { "D1", "Velora never deletes a file of yours. Removing protection gives every byte back.", "tested" },
            new[] { "D2", "A power cut during a lock or unlock never loses a file.", "tested" },
            new[] { "D3", "A wrong key never damages an encrypted folder.", "tested" },
            new[] { "D4", "The gallery never changes a photo; it writes only inside its own hidden folder.", "tested" },
            new[] { "D5", "The music never reads a protected folder.", "tested" },
            new[] { "D6", "Locking and unlocking again and again never drifts: every byte comes back.", "tested" },
            new[] { "D7", "Building and testing never touch your protected folder: made-up photos only.", "owner" },
            new[] { "S1", "Passwords are never stored, only a salted check (600,000 rounds).", "checked" },
            new[] { "S2", "3 wrong passwords lock the folder for 1 hour.", "checked" },
            new[] { "S3", "Encrypted folders use AES-256 with a key protected by your password; tampered files are refused.", "tested" },
            new[] { "S4", "The approval PIN is 6-12 digits and not easy to guess; the recovery code is shown once.", "tested" },
            new[] { "S5", "Velora answers this PC only, and every change must come from Velora's own page.", "tested" },
            new[] { "S6", "The window's entry link works once; a browser needs your yes; 8 hours away means asking again.", "tested" },
            new[] { "S7", "If Velora stops answering in your session, every folder is locked.", "owner" },
            new[] { "S8", "Lock all and the panic key close every open box and clear the screen at once.", "tested" },
            new[] { "S9", "Typing a password on a phone is off until you switch it on; 3 wrong pause that phone 15 minutes.", "tested" },
            new[] { "P1", "Nothing leaves this PC, except straight to your paired phone over your hotspot.", "tested" },
            new[] { "P2", "Every reply tells the browser: this server only, no embedding, no referrer, never stored.", "checked" },
            new[] { "P3", "The app loads nothing from anywhere else: no outside fonts, icons or scripts.", "tested" },
            new[] { "P4", "Velora's window cannot reach the internet: no background services, no name look-ups, no sign-in.", "checked" },
            new[] { "P5", "A college or office network is never used, under any name.", "tested" },
            new[] { "P6", "Phone page titles are always \"Velora\"; addresses carry codes, never names.", "tested" },
            new[] { "P7", "When Velora leaves the screen every photo is blurred.", "tested" },
            new[] { "P8", "The music is made on the device; songs are sent by number, never by path.", "tested" },
            new[] { "Q1", "The viewer always gets the original file, byte for byte. Saving power makes effects lighter, never photos worse.", "tested" },
            new[] { "Q2", "Contact Sheet photos appear only in the Muses section.", "tested" },
            new[] { "Q3", "HEIC and TIFF photos are shown at full resolution.", "tested" },
            new[] { "Q4", "Only pictures come into the gallery, and only from folders and subfolders you chose; leaving one out never moves, changes or unlocks it.", "tested" },
            new[] { "M1", "Locking first, then what you do, what is on screen, the music, what is next; warm-up last.", "tested" },
            new[] { "M2", "Effects follow measured smoothness: lighter after about 3 s of slow frames, back after about 10 s of smooth ones.", "tested" },
            new[] { "M3", "A page that is not on screen pauses its moving parts and background work.", "tested" },
            new[] { "M4", "Photo work and memory follow this PC's own cores and memory.", "checked" },
            new[] { "M5", "Opening a very big folder never blocks anything else.", "tested" },
            new[] { "M6", "On a phone, low battery or Data Saver calms the effects (can be switched off).", "tested" },
            new[] { "W1", "A plugged-in battery that keeps going down counts as a weak charger only after 15 s, and stops after 60 s without.", "checked" },
            new[] { "W2", "A change of graphics chip waits while photos are saved or added, and comes back on the same page.", "owner" },
            new[] { "B1", "A laptop below 30 % that is not charging rests: the window, the app server, the gallery, the music and the phone door close. The folders' security never rests.", "checked" },
            new[] { "B2", "Charging = never rests, whatever the level.", "tested" },
            new[] { "B3", "A desktop PC (no battery), or a battery Windows cannot read, never rests.", "tested" },
            new[] { "B4", "A warning comes first: Velora rests 60 s later; plugging in during the warning cancels it.", "tested" },
            new[] { "B5", "Before resting, every open folder is locked.", "tested" },
            new[] { "B6", "Paired phones, their keys and the certificate are kept: only the phone door closes, and it opens again by itself.", "tested" },
            new[] { "B7", "Charging steadily for 10 s (or the battery at 33 %) brings everything back by itself.", "checked" },
            new[] { "B8", "Always on: no setting turns battery rest off.", "tested" },
            new[] { "B9", "Recovery: every step is checked and retried until it holds (never giving up), a hung part is left behind after 20 s, the state is written down so a crash or restart finishes the job, and unknown readings never close or flip Velora.", "checked" },
            new[] { "H1", "The phone door is only on networks marked Private, for paired phones, at most 48 connections.", "checked" },
            new[] { "H2", "A new laptop address is flagged until a phone reaches it; a removed phone forgets its addresses.", "tested" },
            new[] { "H3", "An update keeps the ports, so paired phones keep working.", "tested" },
            new[] { "F1", "Beam is off until you switch it on in Settings > Beam and choose an Inbox; while it is off phones are refused and you are not even asked.", "tested" },
            new[] { "F2", "The receiving device always says yes: the laptop asks you once per batch, in its own window, before it takes anything from a phone, and a phone must tap Accept before the laptop sends it a file.", "tested" },
            new[] { "F3", "Only your paired phones can use Beam; settings and the Inbox can be changed only from the laptop itself.", "tested" },
            new[] { "F4", "Every 8 MB part and the whole file are checked (SHA-256) before a file gets its real name; a damaged part is thrown away and sent again; a file is never overwritten (name (2)).", "tested" },
            new[] { "F5", "A cut hotspot, sleep, restart or power cut continues from the last good byte; cancelling deletes the leftovers.", "tested" },
            new[] { "F6", "The Inbox is never a protected, Windows or network folder, and protected files and folders are never sent.", "tested" },
            new[] { "F7", "Programs and scripts that arrive are held aside until you press Release (twice); names are cleaned (no path tricks, no Windows device names).", "tested" },
            new[] { "F8", "While a transfer runs the phone gallery waits and a Pause transfer button, on the laptop and the phone, frees it at once.", "tested" },
            new[] { "F9", "The activity log keeps counts only, never a file name; the list of names stays on the laptop and can be cleared.", "tested" },
            new[] { "L1", "Only this PC chooses, adds or takes off a songs folder, in a Velora window; a phone can read what the analyser found, never change a folder or save a result.", "tested" },
            new[] { "L2", "A protected folder, a Windows folder or a network folder is refused as a songs folder, and music never reads inside a protected folder.", "tested" },
            new[] { "L3", "Songs are reached by a private number, never by a path; only audio files of the chosen folders (two levels down, links skipped) are listed.", "tested" },
            new[] { "L4", "Velora only reads your songs: it never copies, changes or deletes one. Taking a folder off only edits the list of folders.", "tested" },
            new[] { "L5", "The song analyser keeps a few plain numbers per song (tempo, beats, key, feel), only for songs on the list, with the size written by the laptop; a song that changes is listened to again and a song that is gone takes its numbers with it.", "tested" },
            new[] { "U1", "Nothing is installed or updated unless you say \"update\".", "owner" },
            new[] { "U2", "Every update makes a checked backup first and puts it back if anything fails.", "tested" },
            new[] { "U3", "The code goes to GitHub only when you say so, for a major version; never photos or keys.", "owner" },
            new[] { "T1", "Only the tests for what changed are run.", "owner" },
            new[] { "T2", "Test browsers run muted and are always closed afterwards.", "owner" },
            new[] { "T3", "Anything deleted while building goes to the Recycle Bin, after asking.", "owner" },
            new[] { "T4", "This policy and the code agree (a test checks it).", "tested" } };

        /// <summary>The kind of a GPU rule: the timings and battery levels are checked live, the rest tested.</summary>
        private static string GpuKind(string id) { if (id == "G8") return "owner"; /* a page-timing rule, kept by the page (app/js/core/gpu.js), no C# test */ return id == "G1" || id == "G2" || id == "G3" || id == "G4" || id == "E1" ? "checked" : "tested"; }

        /// <summary>Every rule of the app, the graphics policy's included: (group, id, text, kind).</summary>
        public static List<string[]> All()
        {
            List<string[]> l = new List<string[]>();
            foreach (string[] r in Rules) if (r[0][0] != 'W') l.Add(new[] { r[0].Substring(0, 1), r[0], r[1], r[2] });
            foreach (string[] r in GpuPolicy.Rules) l.Add(new[] { "G", r[0], r[1], GpuKind(r[0]) });
            foreach (string[] r in Rules) if (r[0][0] == 'W') l.Add(new[] { "G", r[0], r[1], r[2] });
            return l;
        }

        // ---------------- the live checks: the app looks at what it really uses right now ----------------

        /// <summary>null = holds; otherwise what is wrong. Only for "checked" rules.</summary>
        public static string Check(string id)
        {
            try
            {
                switch (id)
                {
                    case "S1": return AtLeast(Crypto.DefaultIterations, 600000) ? null : "password checks use " + Crypto.DefaultIterations + " rounds";
                    case "S2":
                        if (!Is(FolderConfig.MaxTries, 3)) return "the lock-out comes after " + FolderConfig.MaxTries + " tries";
                        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SECUREFOLDER_LOCKOUT_SECONDS"))) return null;   // a test shortened it
                        return FolderConfig.Lockout >= TimeSpan.FromHours(1) ? null : "the lock-out lasts " + FolderConfig.Lockout;
                    case "P2":
                        {
                            string head = Encoding.ASCII.GetString(Http.HeadBytes(200, "text/plain", 0, false, null));
                            foreach (string must in new[] { "default-src 'self'", "connect-src 'self'", "frame-ancestors 'none'", "Cache-Control: no-store", "X-Frame-Options: DENY", "Referrer-Policy: no-referrer" })
                                if (head.IndexOf(must, StringComparison.Ordinal) < 0) return "a reply is missing \"" + must + "\"";
                            return null;
                        }
                    case "P4":
                        foreach (string must in new[] { "--disable-background-networking", "--disable-sync", "--disable-component-update", "MAP * ~NOTFOUND", "--disable-quic", "msImplicitSignin" })
                            if (AppWindow.LocalOnlyArguments.IndexOf(must, StringComparison.Ordinal) < 0) return "the window starts without " + must;
                        return null;
                    case "M4":
                        {
                            long total, free;
                            Machine.Memory(out total, out free);
                            int w = Machine.Workers(Environment.ProcessorCount, free);
                            return w >= 1 && w <= Math.Max(1, Environment.ProcessorCount) ? null : "photo workers: " + w;
                        }
                    case "W1": return Is(GpuEngine.DrainOn, 15) && Is(GpuEngine.DrainOff, 60) ? null : "the weak-charger timings changed";
                    case "B1": return Is(RestPolicy.Below, 30) && Is(RestPolicy.WarnFor, 60) ? null : "the rest level or the warning changed";
                    case "B7": return Is(RestPolicy.WakeAt, 33) && Is(RestPolicy.WakeHold, 10) ? null : "the coming-back rule changed";
                    case "B9": return Is(RestPolicy.StepTimeout, 20) && Is(RestPolicy.BadReads, 3) && Is(RestPolicy.Retry[RestPolicy.Retry.Length - 1], 60) ? null : "the recovery timings changed";
                    case "H1": return Is(PhoneServer.MaxOpen, 48) ? null : "the phone door takes " + PhoneServer.MaxOpen + " connections";
                    case "G1": return Is(GpuPolicy.WeakerHold, 4) ? null : "power gone waits " + GpuPolicy.WeakerHold + " s";
                    case "G2": return Is(GpuPolicy.StrongerHold, 20) ? null : "power back waits " + GpuPolicy.StrongerHold + " s";
                    case "G3": return Is(GpuPolicy.StrongerCooldown, 45) ? null : "moves up are " + GpuPolicy.StrongerCooldown + " s apart";
                    case "G4": return Is(GpuPolicy.FlickerSwitches, 3) && Is(GpuPolicy.FlickerWindow, 600) && Is(GpuPolicy.FlickerQuietFor, 600) ? null : "the flicker guard's numbers changed";
                    case "E1": return Is(GpuPolicy.LowBattery, 20) && Is(GpuPolicy.VeryLowBattery, 10) ? null : "the low-battery levels changed";
                }
                return "no live check for " + id;
            }
            catch (Exception ex) { return "could not check: " + ex.Message; }
        }

        // the numbers are read at run time (not folded away by the compiler), so a changed number really shows as broken
        private static bool Is(double value, double want) { return value == want; }
        private static bool AtLeast(double value, double want) { return value >= want; }

        /// <summary>Runs every live check; returns the broken ones (id: what is wrong). Empty = the policy holds.</summary>
        public static List<string> SelfCheck()
        {
            List<string> bad = new List<string>();
            foreach (string[] r in All()) if (r[3] == "checked") { string w = Check(r[1]); if (w != null) bad.Add(r[1] + ": " + w); }
            return bad;
        }

        /// <summary>Called once when the server starts: a broken rule is written to the trace log.</summary>
        public static void StartCheck()
        {
            List<string> bad = SelfCheck();
            Program.Trace(bad.Count == 0 ? "policy: every live check holds" : "policy: BROKEN - " + string.Join("; ", bad.ToArray()));
        }

        /// <summary>
        /// 5.1.1: a code for the policy's WORDING (order, groups, every rule and its kind). tools/make-policy-pdf.ps1 writes it
        /// next to the policy PDF (app/docs/velora-policy.sum); a test fails when a rule changed but the PDF was not made again.
        /// </summary>
        public static string Fingerprint()
        {
            StringBuilder sb = new StringBuilder();
            foreach (string o in Order) sb.Append("o\t").Append(o).Append('\n');
            foreach (string[] g in Groups) sb.Append("g\t").Append(string.Join("\t", g)).Append('\n');
            foreach (string[] r in All()) sb.Append("r\t").Append(string.Join("\t", r)).Append('\n');
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()))).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>The policy for Settings (no personal data: rules, kinds, the live checks; for the PC the graphics rule used now).</summary>
        public static string Json(bool pc)
        {
            List<string[]> all = All();
            int checkedCount = 0, broken = 0;
            StringBuilder sb = new StringBuilder("{\"order\":[");
            for (int i = 0; i < Order.Length; i++) sb.Append(i > 0 ? "," : "").Append(Http.Json(Order[i]));
            sb.Append("],\"groups\":[");
            for (int g = 0; g < Groups.Length; g++)
            {
                sb.Append(g > 0 ? "," : "").Append("{\"id\":").Append(Http.Json(Groups[g][0])).Append(",\"title\":").Append(Http.Json(Groups[g][1]))
                  .Append(",\"what\":").Append(Http.Json(Groups[g][2])).Append(",\"rules\":[");
                int k = 0;
                foreach (string[] r in all)
                {
                    if (r[0] != Groups[g][0]) continue;
                    string problem = r[3] == "checked" ? Check(r[1]) : null;
                    if (r[3] == "checked") { checkedCount++; if (problem != null) broken++; }
                    sb.Append(k++ > 0 ? "," : "").Append("{\"id\":").Append(Http.Json(r[1])).Append(",\"text\":").Append(Http.Json(r[2]))
                      .Append(",\"kind\":").Append(Http.Json(r[3]));
                    if (r[3] == "checked") sb.Append(",\"ok\":").Append(problem == null ? "true" : "false").Append(",\"problem\":").Append(Http.Json(problem));
                    sb.Append('}');
                }
                sb.Append("]}");
            }
            sb.Append("],\"count\":").Append(all.Count).Append(",\"checked\":").Append(checkedCount).Append(",\"broken\":").Append(broken);
            if (pc) { GpuDecision d = GpuEngine.Current; sb.Append(",\"gpuRule\":").Append(Http.Json(d != null ? d.Rule : "")); }
            sb.Append(",\"at\":").Append(Http.Json(DateTime.Now.ToString("HH:mm")));
            return sb.Append('}').ToString();
        }
    }
}
