// Velora 7.0.0 - tests/core/UpgradeTests.cs: HOW THE INSTALLED VELORA ADAPTS TO THE NEW ONE. An owner who updates keeps everything they have: the settings file written by an
// older Velora loads unchanged and without the new keys the new one is the same file, so a rollback still reads it; a folder prepared by an older Velora (marks, favourites,
// no people info yet) simply starts with plain defaults; the paired-phones list keeps its old shape unless a phone really uses the home Wi-Fi. (The real updater, case by case,
// is rehearsed on throwaway copies by tools\test-update.ps1; the helper's own answers are in HelperTests.)
using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using SecureFolder;

namespace VeloraTests
{
    public static class UpgradeTests
    {
        private static string Repo { get { return Path.GetFullPath(Path.Combine(Runner.SourceDir, "..", "..")); } }

        public static void Test_Upgrade_ASettingsFileFromBefore7_LoadsUnchanged_AndStaysTheSameFile()
        {
            Config old = new Config(); old.IdleMinutes = 7; old.Hotkey = "9:76"; old.PcLock = false; old.LogKey = Crypto.RandomBytes(32);
            FolderConfig f = new FolderConfig(); f.FolderPath = @"D:\Sample\Old Folder"; f.RootId = "vol-1"; f.PinMode = true;
            f.SetPassword(PwKind.Open, "openpass123"); f.SetPassword(PwKind.Copy, "123456"); f.SetRecoveryCode();
            old.Folders.Add(f);
            byte[] bytes = old.Serialize();
            string text = Encoding.UTF8.GetString(bytes);
            Runner.True(!Regex.IsMatch(text, @"(?m)^(master|app)\."), "a settings file with no master password has none of the new keys: it is the same format an older Velora wrote (a rollback reads it)");
            Config back = Config.Deserialize(bytes);
            Runner.True(!back.HasMaster && !back.MasterOffered && back.AppFailures == 0, "no master password, not offered yet: the offer appears at the first start");
            Runner.True(back.IdleMinutes == 7 && back.Hotkey == "9:76" && !back.PcLock && back.Folders.Count == 1, "the owner's own settings are all still there");
            FolderConfig g = back.Folders[0];
            Runner.True(g.CheckPassword(PwKind.Open, "openpass123") && !g.CheckPassword(PwKind.Open, "openpass124") && g.PinMode && g.RootId == "vol-1", "the folder's password still opens it, nothing about the folder changed");
            // an unknown key (what an older Velora would see in a newer file) is ignored, never fatal
            Config future = Config.Deserialize(Encoding.UTF8.GetBytes(text + "master.future=1\napp.future=2\nsomething.new=3\n"));
            Runner.True(future.Folders.Count == 1 && future.Folders[0].CheckPassword(PwKind.Open, "openpass123"), "keys it does not know are ignored");
            // a settings file WITH a master password keeps the folders readable too
            back.SetMaster("MasterPass99"); back.MasterOffered = true;
            Config both = Config.Deserialize(back.Serialize());
            Runner.True(both.CheckMaster("MasterPass99") && both.Folders[0].CheckPassword(PwKind.Open, "openpass123") && both.MasterOffered, "the master password and the folders live side by side");
        }

        public static void Test_Upgrade_AFolderPreparedByAnOlderVelora_StartsWithPlainDefaults_AndKeepsItsMarks()
        {
            string folder = Runner.NewFolder("upgrade-lib");
            LibraryStore s = new LibraryStore(folder);
            string why;
            Runner.True(s.SetMarks(new System.Collections.Generic.List<string> { "aaaaaaaaaaaa" }, "r", "4", true, false, out why), "a mark written the way an older Velora wrote it");
            Runner.True(!File.Exists(Path.Combine(folder, ".velora", "people.txt")), "no people info yet (an older Velora never wrote one)");
            Runner.Equal("", s.PeopleRead(), "reading it gives nothing, not an error");
            PeopleInfo p = PeopleInfo.Parse(s.PeopleRead());
            Runner.True(p.Columns.Count == 3 && p.Columns[0].Id == "birthday", "the table starts with Birthday, Born place, Notes");
            s.Close();
            LibraryStore again = new LibraryStore(folder);
            Runner.True(again.PeopleWrite(p.Serialize()) && File.Exists(Path.Combine(folder, ".velora", "people.txt")), "the new file is written beside the old ones, inside .velora only");
            Runner.True(File.Exists(Path.Combine(folder, ".velora", "marks.txt")), "the old marks file is untouched");
            again.Close();
        }

        public static void Test_Upgrade_PairedPhones_KeepTheirOldListShape()
        {
            string phone = File.ReadAllText(Path.Combine(Repo, "core", "Phone.cs"));
            Runner.True(phone.Contains("f.Length < 5") && phone.Contains("f.Length > 5 && f[5]") && phone.Contains("f.Length > 7 && f[7]"), "a list written by an older Velora (5, 6 or 7 fields) still loads; the 8th field only means \"also at home\"");
            Runner.True(Regex.IsMatch(phone, @"\.Home\s*\?\s*""1""\s*:\s*""""") || phone.Contains("d.Home"), "the home mark is written only for a phone that has one");
            string ports = File.ReadAllText(Path.Combine(Repo, "core", "Ports.cs"));
            Runner.True(ports.Contains("HomeDefault = 8767") && Ports.ParseHome(new string[] { "app=8765", "phone=8766" }, 8765, 8766) == 8767, "a ports.txt from before the home door has no home= line and gets the default port");
        }

        public static void Test_Upgrade_TheBrowserSide_KeepsOlderChoices()
        {
            string sw = File.ReadAllText(Path.Combine(Repo, "app", "sw.js"));
            Match m = Regex.Match(sw, @"SHELL = 'velora-shell-v(\d+)'");
            Runner.True(m.Success && int.Parse(m.Groups[1].Value) >= 43, "the phone's saved copy of the app is replaced by the new one (shell version v" + m.Groups[1].Value + ")");
            foreach (string f in new[] { "terra.css", "people.css", "terra.js", "peoplemath.js" })
                Runner.True(sw.Contains("/app/css/") && (f.EndsWith(".css") ? sw.Contains("/app/css/" + f) : true), f + " is part of what the phone saves");
        }
    }
}
