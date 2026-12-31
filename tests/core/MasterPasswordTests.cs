// Velora 7.0.0 - tests/core/MasterPasswordTests.cs: the Velora MASTER PASSWORD (core/Service.Master.cs, Config.cs, AppAuth.cs) - the parts that need no helper:
// how it is kept (a salted, stretched check, never the password), that it survives a save and load, that a kit never carries it, and that every place that used to
// ask "the first folder's" password now asks for the master password or ANY folder's (never a folder picked for the user). The helper's real answers (either password
// works, neither opens a folder, wrong tries counted alone) are in HelperTests (tools\test-helper.ps1).
using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using SecureFolder;

namespace VeloraTests
{
    public static class MasterPasswordTests
    {
        private static string Repo { get { return Path.GetFullPath(Path.Combine(Runner.SourceDir, "..", "..")); } }
        private static string Src(string rel) { return File.ReadAllText(Path.Combine(Repo, rel.Replace('/', Path.DirectorySeparatorChar))); }

        public static void Test_MasterPassword_IsKeptAsACheckOnly_AndSurvivesSaveAndLoad()
        {
            Config c = new Config();
            Runner.True(!c.HasMaster && !c.CheckMaster("anything1"), "a new config has no master password");
            c.SetMaster("MasterPass99");
            Runner.True(c.HasMaster && c.CheckMaster("MasterPass99") && !c.CheckMaster("MasterPass98") && !c.CheckMaster(""), "it is checked, a near miss and an empty one are not");
            string text = Encoding.UTF8.GetString(c.Serialize());
            Runner.True(!text.Contains("MasterPass99"), "the password is not in what is saved");
            Config back = Config.Deserialize(c.Serialize());
            Runner.True(back.HasMaster && back.CheckMaster("MasterPass99") && !back.CheckMaster("nope12345"), "after saving and loading it still checks");
            Runner.Equal(Crypto.DefaultIterations, back.Master.Iter, "stretched with the same number of rounds as a folder password");
            c.ClearMaster();
            Runner.True(!c.HasMaster && !Config.Deserialize(c.Serialize()).HasMaster && !Encoding.UTF8.GetString(c.Serialize()).Contains("master."), "removed means gone");
            Runner.True(!Config.Deserialize(Encoding.UTF8.GetBytes("v=3\nidle=5\n")).HasMaster, "a settings file from before 7.0.0 has no master password and loads fine");
        }

        public static void Test_MasterPassword_OfferedOnceAtFirstStart_FreshInstallOrUpdate_AndNeverNags()
        {
            Config c = new Config();
            Runner.True(!c.MasterOffered && !c.HasMaster, "a new config has been offered nothing");
            c.MasterOffered = true;
            Runner.True(Config.Deserialize(c.Serialize()).MasterOffered && !Config.Deserialize(c.Serialize()).HasMaster, "\"Not now\" is remembered across a restart, with no master password set");
            Runner.True(!Config.Deserialize(Encoding.UTF8.GetBytes("v=3\nidle=5\n")).MasterOffered, "a settings file from before 7.0.0 (an updated install) has not been offered yet");
            string helper = Src("core/Agent.Helper.cs"), master = Src("core/Agent.Master.cs"), auth = Src("core/AppAuth.cs"), svc = Src("core/Service.Master.cs");
            Runner.True(Regex.IsMatch(helper, @"OfferMaster\(\);\s*if \(guarded\.Count == 0\) FirstFolder\(\);"), "at the first start the offer comes first, then (a fresh install) the first-folder window");
            Runner.True(master.Contains("AppAuth.ShouldOffer()") && master.Contains("\"Not now\"") && master.Contains("Helper.Try(\"MASTEROFFERED\")"), "the window offers it, \"Not now\" is a complete answer and is recorded");
            Runner.True(auth.Contains("s[0] == \"0\" && s[3] == \"0\""), "it is offered only when no master password is set and it was never offered");
            Runner.True(svc.Contains("cfg.MasterOffered = true;") && Regex.IsMatch(svc, @"cfg\.SetMaster\(a\[0\]\);\s*cfg\.MasterOffered = true;"), "setting one counts as answered too");
            Runner.True(master.Contains("needed ? \"Set master password\"") || master.Contains("offer ? \"Set master password\""), "the offer's button says what it does");
        }

        public static void Test_MasterPassword_AppLevelWrongTries_AreSeparate()
        {
            Config c = new Config();
            Runner.True(c.AppGate() == null, "a fresh config allows a guess");
            for (int i = 1; i < FolderConfig.MaxTries; i++) { string m = c.AppFail(); Runner.True(m.Contains("attempt"), "a wrong try says how many are left: " + m); Runner.True(c.AppGate() == null, "still allowed"); }
            string last = c.AppFail();
            Runner.True(c.AppGate() != null && last.Contains("folders' own passwords are not affected"), "the third wrong one locks Velora's own settings and says folders are not touched");
            Config back = Config.Deserialize(c.Serialize());
            Runner.True(back.AppGate() != null && back.AppFailures >= FolderConfig.MaxTries, "restarting does not clear the lockout");
            c.AppSuccess();
            Runner.True(c.AppGate() == null && c.AppFailures == 0, "a right password clears the count");
        }

        public static void Test_MasterPassword_NoPlaceAsksForTheFirstFoldersPassword_Any_More()
        {
            string rej = Src("core/Agent.Rejector.cs"), forms = Src("core/Forms.cs"), acts = Src("core/VaultActions.cs"), glob = Src("core/Settings.Global.cs");
            Runner.True(rej.Contains("PasswordForm.AskApp") && !rej.Contains("guarded[0]") && !rej.Contains("AskOpen"), "unblocking a Wi-Fi network asks for the master password or any folder's, not the first folder's");
            Runner.True(Regex.IsMatch(forms, @"AskApp\(this, ""Protect another folder""") && forms.Contains("new AddFolderForm(host.Folders, \"*\", pw)"), "protecting another folder (window): master or any folder");
            Runner.True(Regex.IsMatch(acts, @"AskApp\(owner, ""Protect another folder""") && acts.Contains("new AddFolderForm(list, \"*\", pw)"), "protecting another folder (page): master or any folder");
            Runner.True(acts.Contains("new GlobalForm(host, \"*\", pw)") && forms.Contains("new GlobalForm(host, \"*\", pw)") && glob.Contains("authPath"), "the panic key and default auto-lock: master or any folder");
            string svc = Src("core/Service.Requests.cs") + Src("core/Service.Kit.cs");
            Runner.True(svc.Contains("AppAuthorize(a[9])") && svc.Contains("AppAuthorize(a[1])"), "the helper accepts the master password (\"*\") for adding a folder and for the global settings");
            string master = Src("core/Service.Master.cs");
            Runner.True(!master.Contains(".Fail()") && !master.Contains("Failures++") && master.Contains("cfg.AppFail()"), "wrong app-level tries are counted on their own, never against a folder");
            Runner.True(master.Contains("CheckPassword(PwKind.Open, a[0])") && master.Contains("must be different"), "a master password equal to a folder's is refused");
            Runner.True(!Regex.IsMatch(master, @"Dek|Unlock\(|LockOne|Vault"), "the master password code never touches a folder's key or files");
            Runner.True(Regex.Matches(master, "OnlyVeloraAccount\\(\\)").Count >= 4, "with nothing protected yet, only the Windows account that runs Velora may set, clear or mark the offer");
        }

        public static void Test_MasterPassword_AHelperErrorNeverOpensTheAppGate()
        {
            string auth = Src("core/AppAuth.cs"), forms = Src("core/Forms.cs"), master = Src("core/Agent.Master.cs"), rej = Src("core/Agent.Rejector.cs");
            Runner.True(Regex.IsMatch(auth, @"enum AppAuthState \{ Required, NotRequired, Error \}"), "the gate has a third state for 'could not check', not just a bool");
            Runner.True(auth.Contains("catch (HelperError) { return AppAuthState.Error; }") && auth.Contains("catch (HelperUnavailable) { return AppAuthState.Error; }"), "a helper problem is its own state, not folded into NotRequired");
            Runner.True(Regex.IsMatch(forms, @"if \(state == AppAuthState\.Error\)\s*\{[^}]*return null;"), "Forms.AskApp refuses (returns null) on Error, never '' (which every caller treats as allowed)");
            Runner.True(Regex.IsMatch(master, @"MasterSetWindow[\s\S]{0,400}if \(state == AppAuthState\.Error\)\s*\{[^}]*return false;"), "setting/changing the master password refuses on Error instead of hiding the current-password field");
            Runner.True(Regex.IsMatch(master, @"if \(state == AppAuthState\.Error\) \{ p\.Finish\(""error"""), "removing the master password reports a real error on Error, not 'There is no master password to remove'");
            Runner.True(Regex.IsMatch(rej, @"if \(state == AppAuthState\.Error\)\s*\{[\s\S]{0,300}p\.Finish\(""error"""), "unblocking a network on a helper error neither skips the password check nor shows a plain Yes/No - it refuses");
            Runner.True(!rej.Contains("AppAuth.Needed()"), "the old bare-bool check is gone from the rejector");
        }

        public static void Test_MasterPassword_PagePasswordsAreTypedOnlyInVeloraWindows()
        {
            string js = Src("app/js/views/settings/master.js"), prompts = Src("core/Server.Prompts.cs"), api = Src("core/Server.Master.cs");
            Runner.True(!Regex.IsMatch(js, @"type\s*:\s*['""]password['""]|<input|\.password") && js.Contains("nativeAsk('master'"), "the page asks Velora to open its own window; no password field exists on the page");
            Runner.True(prompts.Contains("\"master\"") && api.Contains("r.Remote"), "a phone cannot start it and cannot read its status");
            Runner.True(!api.Contains("Verifier") && !api.Contains("Salt"), "the status says yes or no, nothing about the check itself");
        }
    }
}
