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
            new[] { "S10", "Velora has an optional master password of its own, separate from every folder's. A change to Velora itself (unblocking a Wi-Fi network, protecting another folder, the panic key and auto-lock, changing or removing it) needs the master password OR the Open password of any one protected folder. It never opens a folder, and a folder password is never it. Wrong tries here are counted apart and never lock a folder. It is offered once at first start (\"Not now\" is allowed) and typed only in Velora's own windows.", "tested" },
            new[] { "S11", "Every door listens on one named address only - this PC's own loopback for Velora's window, exactly one hotspot address for phones, exactly one marked home address for the home door - never on all addresses; every request is checked for the right Host and, before it can change anything, the same origin and Velora's own header; and no part of Velora opens a connection out to the internet.", "tested" },
            new[] { "P1", "Nothing leaves this PC, except straight to your paired phone over your hotspot.", "tested" },
            new[] { "P2", "Every reply tells the browser: this server only, no embedding, no referrer, never stored.", "checked" },
            new[] { "P3", "The app loads nothing from anywhere else: no outside fonts, icons or scripts.", "tested" },
            new[] { "P4", "Velora's window cannot reach the internet: no background services, no name look-ups, no sign-in.", "checked" },
            new[] { "P5", "A college or office network is never used, under any name.", "tested" },
            new[] { "P6", "Phone page titles are always \"Velora\"; addresses carry codes, never names.", "tested" },
            new[] { "P7", "When Velora leaves the screen every photo is blurred.", "tested" },
            new[] { "P8", "The music is made on the device; songs are sent by number, never by path.", "tested" },
            new[] { "P9", "A network you block in Settings (the Wi-Fi rejector) gets no phone door and nothing is sent on it; only a password typed on this PC unblocks it.", "tested" },
            new[] { "P10", "People info - the table of birthdays, debut dates, born places and other details you write about the people of a folder (Settings > People info) - is kept inside that folder (its hidden .velora folder), never next to Velora's settings and never sent anywhere; only this laptop can change it (a phone can only read it); and a person the gallery does not show (a folder or subfolder you left out) is neither listed nor sent.", "tested" },
            new[] { "P11", "No person's name is kept in the browser's own storage: what a page remembers uses codes, and an old list of birthdays kept there by an earlier Velora is emptied as soon as its birthdays are in the folder's People info.", "tested" },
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
            new[] { "H4", "An iPhone gets the same limited certificate as an Android phone, as a profile with one certificate payload (or the plain file): never a private key, never a VPN, proxy, Wi-Fi or restriction.", "tested" },
            new[] { "H5", "Velora never changes an iPhone's own security settings: the owner installs and trusts the certificate by Apple's own steps, and can remove it at any time.", "owner" },
            new[] { "H6", "One phone engine for every phone: Android, iPhone and any other phone share the same pairing, door, gallery and Beam; only the certificate wrapper and the set-up steps differ, each in one place.", "tested" },
            new[] { "H7", "A phone can hold a device key that never leaves it (not extractable): it then needs the key AND its cookie, so a copied cookie alone opens nothing, and a lost key is replaced only with your Yes on this PC.", "tested" },
            new[] { "H8", "The home-network judge only judges: it reads what Windows knows about a network, never calls a work, school, college, open, sign-in, Public, very big or blocked network home, remembers a home network on this PC only (about a year) after your Yes in a Velora window on this PC, asks again when the router really looks different, and opens nothing and sends nothing.", "tested" },
            new[] { "H9", "The home Wi-Fi way is off until you switch it on, then it opens ONE encrypted door (TLS 1.3 only, its own port) on your marked home network only, never on a blocked, college, work, open or unmarked network, answers nothing at all (not a page, not a word) to anyone who is not a paired phone or holds the open pairing code, is limited in connections and speed of asking, uses a Windows Firewall rule for this program, this port and this home range only while it is open, never touches the router or other devices, sends no broadcast and no UDP, sends nothing when idle, and its Wi-Fi test is started only by you and measured by your own phone.", "tested" },
            new[] { "H10", "The phone's code scanner uses the camera only to read a code: there is no capture button, no picture or video is saved, shown back or sent, the camera light is on only while its box is open and it goes off when a code is read, when you close it, when the page leaves the screen and after one minute, and it opens only a Velora pairing link (https, a private address, Velora's own path) after showing you the address; any other code is ignored with \"This is not a Velora code\".", "tested" },
            new[] { "F1", "Beam is off until you switch it on in Settings > Beam and choose an Inbox; while it is off phones are refused and you are not even asked.", "tested" },
            new[] { "F2", "The receiving device always says yes: the laptop asks you once per batch, in its own window, before it takes anything from a phone, and a phone must tap Accept before the laptop sends it a file.", "tested" },
            new[] { "F3", "Only your paired phones can use Beam; settings and the Inbox can be changed only from the laptop itself.", "tested" },
            new[] { "F4", "Every 8 MB part and the whole file are checked (SHA-256) before a file gets its real name; a damaged part is thrown away and sent again; a file is never overwritten (name (2)).", "tested" },
            new[] { "F5", "A cut hotspot, sleep, restart or power cut continues from the last good byte; cancelling deletes the leftovers.", "tested" },
            new[] { "F6", "The Inbox is never a protected, Windows or network folder, and protected files and folders are never sent.", "tested" },
            new[] { "F7", "Programs and scripts that arrive are held aside until you press Release (twice); names are cleaned (no path tricks, no Windows device names).", "tested" },
            new[] { "F8", "While a transfer runs the phone gallery waits and a Pause transfer button, on the laptop and the phone, frees it at once.", "tested" },
            new[] { "F9", "The activity log keeps counts only, never a file name; the list of names stays on the laptop and can be cleared.", "tested" },
            new[] { "F10", "6.5: files dropped on the Beam page are handed over only by Velora's own window (the real paths of the dropped files, never words from a page) and go through exactly the checks of Choose files: protected folders and folders are refused, and the phone still has to tap Accept.", "tested" },
            new[] { "L1", "Only this PC chooses, adds or takes off a songs folder, in a Velora window; a phone can read what the analyser found, never change a folder or save a result.", "tested" },
            new[] { "L2", "A protected folder, a Windows folder or a network folder is refused as a songs folder, and music never reads inside a protected folder.", "tested" },
            new[] { "L3", "Songs are reached by a private number, never by a path; only audio files of the chosen folders (two levels down, links skipped) are listed.", "tested" },
            new[] { "L4", "Velora only reads your songs: it never copies, changes or deletes one. Taking a folder off only edits the list of folders.", "tested" },
            new[] { "L5", "The song analyser keeps a few plain numbers per song (tempo, beats, key, feel), only for songs on the list, with the size written by the laptop; a song that changes is listened to again and a song that is gone takes its numbers with it.", "tested" },
            new[] { "U1", "Nothing is installed or updated unless you say \"update\".", "owner" },
            new[] { "U2", "Every update makes a checked backup first and puts it back if anything fails.", "tested" },
            new[] { "U3", "The code goes to GitHub only when you say so, for a major version; never photos or keys.", "owner" },
            new[] { "U4", "An update never loses a setting: a settings file written by an older Velora loads unchanged, a settings file with no master password is exactly the older format (so a rollback reads it), and everything new is added beside the old, never instead of it.", "tested" },
            new[] { "T1", "Only the tests for what changed are run.", "owner" },
            new[] { "T2", "Test browsers run muted and are always closed afterwards.", "owner" },
            new[] { "T3", "Anything deleted while building goes to the Recycle Bin, after asking.", "owner" },
            new[] { "T4", "This policy and the code agree (a test checks it).", "tested" } };

        /// <summary>
        /// 7.0.0: THE EXACT NUMBERS. Every figure the promises rest on, read LIVE from the constants the code really uses (so a figure here can never drift from the program):
        /// (area, what, exact value, where in the code). The policy document and the PDF print this table; PolicyTests checks it against the code and the document.
        /// </summary>
        public static List<string[]> Facts()
        {
            string tls = HomeEngine.Tls13Only == (System.Security.Authentication.SslProtocols)12288 ? "TLS 1.3 only" : "TLS (not 1.3 only!)";
            List<string[]> f = new List<string[]>();
            Action<string, string, string, string> a = (area, what, value, where) => f.Add(new[] { area, what, value, where });
            a("Passwords", "How a password is checked", "PBKDF2-HMAC-SHA256, " + Crypto.DefaultIterations.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " rounds, a " + Crypto.SaltSize + "-byte random salt for each password; the password itself is never stored", "core/Crypto.cs");
            a("Passwords", "How a folder's files and keys are sealed", "AES-256-CBC, then HMAC-SHA256 over the result (encrypt-then-MAC), a fresh random 16-byte IV every time; the check is made before anything is decrypted", "core/Crypto.cs");
            a("Passwords", "Where the settings file lives", "the helper's own settings file config.dat in the SecureFolder folder under ProgramData, protected with Windows DPAPI (this machine), readable only by the helper (SYSTEM) and administrators", "core/Config.cs");
            a("Passwords", "A new password", "at least 8 characters with letters and numbers; a folder password is never the master password", "core/Service.Kit.cs");
            a("Wrong passwords", "Wrong tries before a folder locks", FolderConfig.MaxTries + ", then no password works for " + (FolderConfig.Lockout.TotalHours >= 1 ? FolderConfig.Lockout.TotalHours.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " hour" : FolderConfig.Lockout.TotalMinutes + " minutes") + " (and Windows locks, if you left that on)", "core/Config.cs");
            a("Wrong passwords", "Wrong tries at a question about Velora itself (master password or any folder's)", FolderConfig.MaxTries + " in a row refuse Velora's own settings for " + (FolderConfig.Lockout.TotalHours >= 1 ? "1 hour" : FolderConfig.Lockout.TotalMinutes + " minutes") + "; counted apart from every folder and never locking one", "core/Service.Master.cs");
            a("Doors", "Velora's own window", "127.0.0.1 only, port " + Ports.AppDefault + " (changeable in ports.txt); a request must carry the right Host, the same origin and Velora's own header before it can change anything", "core/Server.cs");
            a("Doors", "The phone-hotspot door", "one address of the hotspot only, port " + Ports.PhoneDefault + ", encrypted with Velora's own certificate; at most " + PhoneServer.MaxOpen + " connections at once; only paired phones", "core/PhoneServer.cs");
            a("Doors", "The home Wi-Fi door", "off until you switch it on; one address of your marked home network only, port " + Ports.HomeDefault + ", " + tls + "; at most " + HomeEngine.MaxOpen + " connections, " + HomeEngine.MaxPerAddress + " per address; " + HomeEngine.FirstRequestWindow.TotalSeconds + " s to send a first request; " + HomeEngine.PreAuthHeaderBytes + " bytes of header and " + HomeEngine.PreAuthBodyBytes + " bytes of body before it knows who you are; " + HomeEngine.StrikeLimit + " silent closes pause an address", "core/HomeEngine.cs");
            a("Doors", "Pairing at home", HomeEngine.WrongCodesBeforeLock + " wrong pairing codes lock pairing for " + HomeEngine.PairLock.TotalMinutes + " minutes for every source; a pairing page stays open " + PhoneAccess.PairSessionLife.TotalMinutes + " minutes", "core/HomeEngine.cs");
            a("Doors", "A phone's device key", "if a phone holds one it needs the key AND its cookie; a proof is valid " + PhoneAccess.ProofLife.TotalMinutes + " minutes", "core/Phone.Keys.cs");
            a("Doors", "Which way is open", "Automatic waits " + Conductor.SwitchDelay.TotalSeconds + " s before it switches, and a running Beam batch keeps going up to " + Conductor.BatchGrace.TotalMinutes + " minutes; choosing a way yourself is instant", "core/Conductor.cs");
            a("Doors", "A home network", "trusted about " + HomeJudge.TrustDays + " days without being seen; never a college, work, open or Public network", "core/HomeJudge.cs");
            a("Beam", "Beam transfer", "parts of " + (BeamEngine.ChunkSize / 1048576) + " MB, each part and the whole file checked with SHA-256; at most " + BeamEngine.MaxFiles.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " files in one batch", "core/Beam.cs");
            a("People info", "The table about a folder's people", PeopleInfo.Types.Length + " column types, at most " + PeopleInfo.MaxColumns + " columns and " + PeopleInfo.MaxOptions + " choices in a list; kept inside the folder (.velora\\people.txt), never sent anywhere; only this laptop changes it", "core/PeopleInfo.cs");
            a("Gallery", "Terra, the photo globe", "Grand up to 120 photos, Compact up to 200, random; nothing is sent or kept but the size you chose", "app/js/lib/terramath.js");
            a("Power", "The laptop rests everything but the folders' security", "below " + RestPolicy.Below + " % and not charging; it comes back at " + RestPolicy.WakeAt + " %", "core/BatteryRest.cs");
            return f;
        }

        /// <summary>The numbers as a Markdown table (what docs/VELORA-POLICY.md prints between its two facts markers; tools/make-policy-pdf.ps1 refreshes it).</summary>
        public static string FactsMarkdown()
        {
            StringBuilder sb = new StringBuilder("| Area | What | Exact value | Where in the code |\n|---|---|---|---|\n");
            foreach (string[] f in Facts()) sb.Append("| ").Append(f[0]).Append(" | ").Append(f[1]).Append(" | ").Append(f[2].Replace("|", "/")).Append(" | `").Append(f[3]).Append("` |\n");
            return sb.ToString();
        }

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
            foreach (string[] f in Facts()) sb.Append("f\t").Append(string.Join("\t", f)).Append('\n');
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
            sb.Append("],\"facts\":[");
            List<string[]> facts = Facts();
            for (int i = 0; i < facts.Count; i++) sb.Append(i > 0 ? "," : "").Append("{\"area\":").Append(Http.Json(facts[i][0])).Append(",\"what\":").Append(Http.Json(facts[i][1])).Append(",\"value\":").Append(Http.Json(facts[i][2])).Append(",\"where\":").Append(Http.Json(facts[i][3])).Append('}');
            sb.Append("],\"count\":").Append(all.Count).Append(",\"checked\":").Append(checkedCount).Append(",\"broken\":").Append(broken);
            if (pc) { GpuDecision d = GpuEngine.Current; sb.Append(",\"gpuRule\":").Append(Http.Json(d != null ? d.Rule : "")); }
            sb.Append(",\"at\":").Append(Http.Json(DateTime.Now.ToString("HH:mm")));
            return sb.Append('}').ToString();
        }
    }
}
