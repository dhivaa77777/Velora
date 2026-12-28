// Velora 7.3.0 - tests/core/AgentsTests.cs: the agents' board (on / off, notices, buttons) and each job on made-up files under a scratch folder.
using System;
using System.Collections.Generic;
using System.IO;
using SecureFolder;

namespace VeloraTests
{
    public static class AgentsTests
    {
        private static string Scratch()
        {
            string d = Path.Combine(Path.GetTempPath(), "velora-agents-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(d);
            return d;
        }

        private static void Put(string root, string rel, string text)
        {
            string p = Path.Combine(root, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllText(p, text);
        }

        private static readonly Func<bool> Open = () => true;

        public static void Test_Agents_BoardOnOffNoticesAndButtons()
        {
            string dir = Scratch();
            try
            {
                AgentBoard.FileOverride = Path.Combine(dir, "agents.txt"); AgentBoard.Reset();
                Runner.Equal(9, AgentBoard.All.Length, "nine agents");
                Runner.True(AgentBoard.On("backup") && AgentBoard.On("birthday") && !AgentBoard.On("nothing"), "all on to begin with; an unknown one never");

                string pressed = "";
                AgentNotice n = new AgentNotice { Agent = "beam", Text = "2 photos arrived.", Folder = @"D:\A", Run = b => { pressed = b; return "Moved."; } }.Button("move0", "Move");
                Runner.True(AgentBoard.Post(n), "taken");
                Runner.True(AgentBoard.Json().Contains("2 photos arrived.") && AgentBoard.Json().Contains("\"move0\""), "the window can read it");
                Runner.True(AgentBoard.Press("beam", n.Id, "other") == null && AgentBoard.Press("beam", n.Id + 1, "move0") == null, "only its own buttons, only this notice");
                Runner.Equal("Moved.", AgentBoard.Press("beam", n.Id, "move0"), "the button does its job");
                Runner.Equal("move0", pressed, "with the button's id");
                Runner.True(AgentBoard.Press("beam", n.Id, "move0") == null, "and only once");

                AgentBoard.ClearFolder(@"d:\a");
                Runner.True(AgentBoard.Get("beam") == null, "a folder that locks takes its notice with it");

                AgentBoard.Post(new AgentNotice { Agent = "phone", Text = "x" }.Button("dismiss", "OK"));
                Runner.Equal("", AgentBoard.Press("phone", AgentBoard.Get("phone").Id, "dismiss"), "dismiss");
                Runner.True(AgentBoard.Get("phone") == null, "gone");

                AgentBoard.Post(new AgentNotice { Agent = "health", Text = "x" });
                AgentBoard.Set("health", false);
                Runner.True(!AgentBoard.On("health") && AgentBoard.Get("health") == null && !AgentBoard.Post(new AgentNotice { Agent = "health", Text = "y" }), "off: nothing said");
                AgentBoard.Set("health", true);
                Runner.True(AgentBoard.On("health"), "and on again");

                DateTime day = new DateTime(2026, 3, 1);
                Runner.True(AgentBoard.Due("health", day, 7), "never done: due");
                Runner.True(!AgentBoard.Due("health", day.AddDays(6), 7), "not yet a week");
                Runner.True(AgentBoard.Due("health", day.AddDays(7), 7), "a week later");
                Runner.True(!AgentBoard.On("nothing"), "the file of dates does not invent agents");
            }
            finally { AgentBoard.FileOverride = null; AgentBoard.Reset(); Directory.Delete(dir, true); }
        }

        public static void Test_Agents_BackupCopiesOnlyWhatIsNewAndStopsWhenTheFolderLocks()
        {
            string dir = Scratch();
            try
            {
                string root = Path.Combine(dir, "Folder"), drive = Path.Combine(dir, "drive");
                Put(root, "a.jpg", "one"); Put(root, @"Trip\b.jpg", "two two"); Put(root, @".velora\people.txt", "V\t1"); Put(root, @".velora\cache.pack", "big"); Put(root, "desktop.ini", "x");
                string dest = AgentJobs.BackupFolder(drive, "My: photos.");
                Runner.True(dest.EndsWith(@"Velora backup\My_ photos", StringComparison.Ordinal), "a safe name on the drive: " + dest);
                long bytes; int failed;
                List<string> list = AgentJobs.NotYetCopied(root, dest, out bytes);
                Runner.Equal(3, list.Count, "photos and people info, not the picture cache or desktop.ini");
                Runner.Equal(0, AgentJobs.Copy(root, dest, list, () => false, out failed), "locked: nothing is copied");
                int asked = 0;
                Runner.Equal(0, AgentJobs.Copy(root, dest, list, () => asked++ == 0, out failed), "locked while copying: the half copy is not kept");
                Runner.Equal(0, Directory.GetFiles(drive, "*", SearchOption.AllDirectories).Length, "nothing half-made on the drive");
                Runner.Equal(3, AgentJobs.Copy(root, dest, list, Open, out failed), "copied");
                Runner.Equal(0, AgentJobs.NotYetCopied(root, dest, out bytes).Count, "nothing left");
                Put(root, "a.jpg", "one, changed");
                Runner.Equal(1, AgentJobs.NotYetCopied(root, dest, out bytes).Count, "a changed file is offered again");
            }
            finally { Directory.Delete(dir, true); }
        }

        public static void Test_Agents_DuplicatesAreExactCopiesOnly()
        {
            string dir = Scratch();
            try
            {
                Put(dir, @"old\a.jpg", "same picture"); Put(dir, "b.jpg", "other");
                Put(dir, "new1.jpg", "same picture"); Put(dir, "new2.jpg", "same length!"); Put(dir, @"Added\c.jpg", "brand new one"); Put(dir, @"Added\d.jpg", "brand new one");
                List<string> added = new List<string> { Path.Combine(dir, "new1.jpg"), Path.Combine(dir, "new2.jpg"), Path.Combine(dir, "Added") };
                List<string> found = AgentJobs.AlreadyThere(dir, added, Open);
                Runner.Equal(2, found.Count, "the copy of an old file, and the second of two alike in one paste: " + string.Join(", ", found.ToArray()));
                Runner.True(found.Contains("new1.jpg") && found.Exists(x => x.StartsWith("Added", StringComparison.Ordinal)), "which ones");
                Runner.True(File.Exists(Path.Combine(dir, "new1.jpg")), "nothing is deleted");
                Runner.Equal(0, AgentJobs.AlreadyThere(dir, added, () => false).Count, "locked: says nothing");
            }
            finally { Directory.Delete(dir, true); }
        }

        public static void Test_Agents_BeamMoveNeverOverwrites()
        {
            string dir = Scratch();
            try
            {
                string inbox = Path.Combine(dir, "Beam"), root = Path.Combine(dir, "Folder");
                Put(inbox, "p.jpg", "new"); Put(inbox, "v.mp4", "film"); Put(inbox, "n.pdf", "doc"); Put(root, @"From Beam\p.jpg", "old");
                Runner.True(AgentJobs.IsPhotoOrVideo("x.HEIC") && AgentJobs.IsPhotoOrVideo("x.mkv") && !AgentJobs.IsPhotoOrVideo("x.pdf") && !AgentJobs.IsPhotoOrVideo("x"), "photos and videos only");
                List<string> files = new List<string> { Path.Combine(inbox, "p.jpg"), Path.Combine(inbox, "v.mp4"), Path.Combine(inbox, "gone.jpg") };
                Runner.Equal(0, AgentJobs.MoveInto(files, root, () => false), "locked: nothing moves");
                Runner.Equal(2, AgentJobs.MoveInto(files, root, Open), "moved");
                Runner.Equal("old", File.ReadAllText(Path.Combine(root, @"From Beam\p.jpg")), "the one already there is untouched");
                Runner.Equal("new", File.ReadAllText(Path.Combine(root, @"From Beam\p (2).jpg")), "the new one beside it");
                Runner.True(File.Exists(Path.Combine(inbox, "n.pdf")) && !File.Exists(Path.Combine(inbox, "v.mp4")), "only what was asked, and moved not copied");
            }
            finally { Directory.Delete(dir, true); }
        }

        public static void Test_Agents_BirthdaysHealthAndPhone()
        {
            PeopleInfo p = PeopleInfo.Defaults();
            Runner.True(p.SetCell("Asha", PeopleInfo.BirthdayId, "2000-05-09") && p.SetCell("Ben", PeopleInfo.BirthdayId, "05-09") && p.SetCell("Cat", PeopleInfo.BirthdayId, "1999-02-29") == false, "cells set");
            p.SetCell("Dee", PeopleInfo.BirthdayId, "02-29");
            string text = p.Serialize();
            Runner.Equal(2, AgentJobs.BirthdaysOn(text, new DateTime(2026, 5, 9)), "with and without a year");
            Runner.Equal(0, AgentJobs.BirthdaysOn(text, new DateTime(2026, 5, 10)), "another day");
            Runner.Equal(1, AgentJobs.BirthdaysOn(text, new DateTime(2026, 2, 28)), "29 February is kept on the 28th in other years");
            Runner.Equal(0, AgentJobs.BirthdaysOn("", new DateTime(2026, 5, 9)), "no table");

            string doctor = "{\"at\":\"x\",\"facts\":[{\"s\":\"ok\",\"t\":\"fine\"},{\"s\":\"warn\",\"t\":\"The error log holds 2 lines.\"},{\"s\":\"warn\",\"t\":\"3 of 5 extra protections are on.\"},"
                + "{\"s\":\"warn\",\"t\":\"1 protected folder is on a drive with less than 2 GB free.\"},{\"s\":\"bad\",\"t\":\"The helper did not answer: \\\"no\\\".\"}]}";
            List<string> problems = AgentJobs.Problems(doctor);
            Runner.Equal(2, problems.Count, "only what is worth interrupting for");
            Runner.True(problems[1].Contains("\"no\""), "read properly");

            Runner.True(AgentJobs.PhoneTrouble(true, 1, "Public network") == "Public network", "trouble");
            Runner.True(AgentJobs.PhoneTrouble(false, 1, "x") == null && AgentJobs.PhoneTrouble(true, 0, "x") == null && AgentJobs.PhoneTrouble(true, 1, "") == null
                && AgentJobs.PhoneTrouble(true, 1, "The phone-hotspot way is resting: another way of connecting is in charge now.") == null, "otherwise quiet");
        }
    }
}
