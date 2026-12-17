// Velora 7.0.0 - tests/core/PeopleInfoTests.cs: PEOPLE INFO (core/PeopleInfo.cs, Library.People.cs, MuseDoor.People.cs) - the owner's own table about the people of a folder.
// Checked in the code itself: every type keeps only what fits, a pasted tab / new line / backslash can never break the file, a person the gallery stops showing is neither
// listed nor sent but comes back with everything when shown again, the Birthday column can be renamed but never removed, a phone can only read, and the file lives only in .velora.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SecureFolder;

namespace VeloraTests
{
    public static class PeopleInfoTests
    {
        private static string Repo { get { return Path.GetFullPath(Path.Combine(Runner.SourceDir, "..", "..")); } }
        private static PeopleColumn Add(PeopleInfo p, string type, string name, string opts)
        {
            List<string[]> defs = new List<string[]>();
            foreach (PeopleColumn c in p.Columns) defs.Add(new string[] { c.Id, c.Type, c.Name, string.Join("|", c.Options.ToArray()) });
            defs.Add(new string[] { "", type, name, opts });
            Runner.True(p.SetColumns(defs), "the column list is accepted");
            return p.Columns[p.Columns.Count - 1];
        }

        public static void Test_PeopleInfo_StartsWithThreePlainColumns_BirthdayFirst()
        {
            PeopleInfo p = PeopleInfo.Defaults();
            Runner.Equal(3, p.Columns.Count, "three columns to start");
            Runner.True(p.Columns[0].Id == "birthday" && p.Columns[0].Type == "date", "Birthday is first and is a date");
            Runner.True(PeopleInfo.Types.Length == 10, "ten types: text, long text, date, number, choice, tags, yes/no, rating, link, colour");
        }

        public static void Test_PeopleInfo_EveryTypeKeepsOnlyWhatFits()
        {
            PeopleInfo p = PeopleInfo.Defaults();
            PeopleColumn num = Add(p, "number", "Height", ""), yn = Add(p, "yesno", "Active", ""), star = Add(p, "rating", "Liked", ""), link = Add(p, "link", "Page", ""), col = Add(p, "colour", "Colour", "");
            Runner.True(p.SetCell("A", "birthday", "2001-02-03") && p.SetCell("A", "birthday", "2001-02") && p.SetCell("A", "birthday", "2001") && p.SetCell("A", "birthday", "12-25") && p.SetCell("A", "birthday", "02-29"), "a date may be a day, a month, only a year, or a birthday without its year");
            foreach (string bad2 in new[] { "13-01", "02-30", "1-5", "00-10" }) Runner.True(!p.SetCell("A", "birthday", bad2), "not a month-day: " + bad2);
            foreach (string bad in new[] { "3/2/2001", "2001-13-01", "2001-02-30", "yesterday", "99-01-01", "2001-2-3" }) Runner.True(!p.SetCell("A", "birthday", bad), "not a date: " + bad);
            Runner.True(p.SetCell("A", "birthday", "2000-02-29") && !p.SetCell("A", "birthday", "2001-02-29"), "a leap day is checked");
            Runner.True(p.SetCell("A", num.Id, "170.5") && !p.SetCell("A", num.Id, "tall") && !p.SetCell("A", num.Id, "1e99") && !p.SetCell("A", num.Id, "NaN"), "numbers: only numbers");
            Runner.Equal("170.5", p.Rows["A"][num.Id], "the number is kept as written");
            Runner.True(p.SetCell("A", yn.Id, "1") && p.SetCell("A", yn.Id, "0") && !p.SetCell("A", yn.Id, "yes"), "yes / no is 1 or 0");
            Runner.True(p.SetCell("A", star.Id, "5") && !p.SetCell("A", star.Id, "6") && !p.SetCell("A", star.Id, "0") && !p.SetCell("A", star.Id, "-1"), "a rating is 1 to 5");
            Runner.True(p.SetCell("A", link.Id, "https://example.org/a") && !p.SetCell("A", link.Id, "javascript:alert(1)") && !p.SetCell("A", link.Id, "www.example.org") && !p.SetCell("A", link.Id, "https://a b"), "a link starts with http(s):// and has no spaces");
            Runner.True(p.SetCell("A", col.Id, "#FFAA00") && p.Rows["A"][col.Id] == "#ffaa00" && !p.SetCell("A", col.Id, "red") && !p.SetCell("A", col.Id, "#ff"), "a colour is #rrggbb");
            Runner.True(!p.SetCell("A", "nothere", "x") && !p.SetCell("", "birthday", "2001") && !p.SetCell(new string('x', 300), "birthday", "2001"), "an unknown column or a bad person is refused");
            Runner.True(p.SetCell("A", num.Id, "") && !p.Rows["A"].ContainsKey(num.Id), "an empty value clears the cell");
        }

        public static void Test_PeopleInfo_ChoiceAndTags_LearnTheirOptions_AndNeverDuplicate()
        {
            PeopleInfo p = PeopleInfo.Defaults();
            PeopleColumn grp = Add(p, "choice", "Group", "IVE|aespa"), tag = Add(p, "tags", "Roles", "");
            Runner.True(p.SetCell("A", grp.Id, "ive") && p.Rows["A"][grp.Id] == "IVE" && p.Col(grp.Id).Options.Count == 2, "a choice matches an existing option whatever the case");
            Runner.True(p.SetCell("B", grp.Id, "NewJeans") && p.Col(grp.Id).Options.Contains("NewJeans"), "a new choice is learned");
            Runner.True(p.SetCell("A", tag.Id, "Singer| dancer |singer||Leader") && p.Rows["A"][tag.Id] == "Singer|dancer|Leader", "tags: trimmed, no repeats: " + p.Rows["A"][tag.Id]);
            Runner.True(p.Col(tag.Id).Options.Count == 3, "each tag is added to the list once");
            for (int i = 0; i < 400; i++) p.SetCell("P" + i, grp.Id, "G" + i);
            Runner.True(p.Col(grp.Id).Options.Count <= PeopleInfo.MaxOptions, "the list of options stops at " + PeopleInfo.MaxOptions + " (" + p.Col(grp.Id).Options.Count + ")");
            Runner.True(!p.SetCell("Z", tag.Id, string.Join("|", Enumerable.Range(0, 30).Select(i => "t" + i).ToArray())), "too many tags in one cell are refused");
        }

        public static void Test_PeopleInfo_TheFileNeverBreaks_TabsNewLinesAndBackslashes()
        {
            PeopleInfo p = PeopleInfo.Defaults();
            PeopleColumn notes = p.Columns[2];
            string nasty = "line one\nline\ttwo\\three \\n end";
            Runner.True(p.SetCell("Weird\tName\nX", notes.Id, nasty), "a long note takes new lines, tabs and backslashes");
            PeopleColumn name = Add(p, "text", "Na\tme\nof it", "");
            Runner.True(!name.Name.Contains("\t") && !name.Name.Contains("\n"), "a column name has no tab or new line");
            Runner.True(p.SetCell("A", name.Id, "a\tb\nc") && p.Rows["A"][name.Id] == "a b c", "a short text turns tabs and new lines into spaces");
            PeopleInfo back = PeopleInfo.Parse(p.Serialize());
            Runner.Equal(nasty, back.Rows["Weird\tName\nX"][notes.Id], "the note comes back exactly");
            Runner.Equal(p.Serialize(), back.Serialize(), "write, read, write: the same file");
            foreach (string line in p.Serialize().Split('\n')) if (line.Length > 0) Runner.True(line.Split('\t').Length >= 2 && (line[0] == 'V' || line[0] == 'C' || line[0] == 'R'), "every line is one record: " + line);
        }

        public static void Test_PeopleInfo_Columns_AddRename_Remove_ChangeType_BirthdayStays()
        {
            PeopleInfo p = PeopleInfo.Defaults();
            PeopleColumn a = Add(p, "text", "Born place", ""), b = Add(p, "number", "Height", "");
            Runner.True(a.Id != b.Id && a.Id != "c1" && a.Id != "c2" && b.Id != a.Id, "new columns get their own ids: " + a.Id + ", " + b.Id);
            p.SetCell("X", "birthday", "2002-05-06"); p.SetCell("X", "c1", "Seoul"); p.SetCell("X", b.Id, "160");
            // rename the Birthday column (a group's "Debut date") and drop everything else: the Birthday column and its cells stay, the others go with their cells
            Runner.True(p.SetColumns(new List<string[]> { new string[] { "birthday", "date", "Debut date", "" } }), "the list is accepted");
            Runner.True(p.Columns.Count == 1 && p.Columns[0].Id == "birthday" && p.Columns[0].Name == "Debut date", "renamed, the rest removed");
            Runner.True(p.Rows["X"].Count == 1 && p.Rows["X"]["birthday"] == "2002-05-06", "the date stayed, the removed columns' cells are gone");
            // the Birthday column cannot be removed or made another type
            Runner.True(p.SetColumns(new List<string[]> { new string[] { "", "text", "Only this", "" } }) && p.Col("birthday") != null && p.Col("birthday").Type == "date" && p.Columns[0].Id == "birthday", "the Birthday column is always there, always a date");
            Runner.True(p.SetColumns(new List<string[]> { new string[] { "birthday", "text", "Birthday", "" } }) && p.Col("birthday").Type == "date", "it cannot be made text");
            // a changed type keeps only the cells that still fit
            PeopleColumn t = Add(p, "text", "Code", "");
            p.SetCell("X", t.Id, "123"); p.SetCell("Y", t.Id, "abc");
            List<string[]> defs = new List<string[]>(); foreach (PeopleColumn c in p.Columns) defs.Add(new string[] { c.Id, c.Id == t.Id ? "number" : c.Type, c.Name, "" });
            p.SetColumns(defs);
            Runner.True(p.Rows["X"][t.Id] == "123" && (!p.Rows.ContainsKey("Y") || !p.Rows["Y"].ContainsKey(t.Id)), "text to number keeps 123 and drops abc");
            Runner.True(!p.SetColumns(new List<string[]> { new string[] { "", "banana", "x", "" } }), "an unknown type is refused");
            List<string[]> many = new List<string[]>(); for (int i = 0; i < PeopleInfo.MaxColumns + 5; i++) many.Add(new string[] { "", "text", "c" + i, "" });
            Runner.True(!p.SetColumns(many), "more than " + PeopleInfo.MaxColumns + " columns are refused");
        }

        public static void Test_PeopleInfo_APersonTheGalleryStopsShowing_IsNotListedNorSent_ButComesBack()
        {
            PeopleInfo p = PeopleInfo.Defaults();
            p.SetCell("Shown", "birthday", "2001-01-01"); p.SetCell("Hidden", "birthday", "1999-09-09"); p.SetCell("Hidden", "c1", "Busan");
            string both = p.ToJson(new List<string> { "Shown", "Hidden" }, true, "Folder"), one = p.ToJson(new List<string> { "Shown" }, false, "Folder");
            Runner.True(both.Contains("Busan") && both.Contains("1999-09-09"), "shown people are sent");
            Runner.True(!one.Contains("Hidden") && !one.Contains("Busan") && !one.Contains("1999-09-09"), "a person left out of the gallery: not listed, nothing about them sent");
            Runner.True(one.Contains("\"canEdit\":false") && both.Contains("\"canEdit\":true"), "a phone is told it can only read");
            PeopleInfo again = PeopleInfo.Parse(p.Serialize());
            Runner.True(again.ToJson(new List<string> { "Hidden" }, true, "F").Contains("Busan"), "ticked again: everything written for her is still there");
            // the row switch (off = no card on her page) is kept and comes back as a tick
            Runner.True(p.SetCell("Shown", "_on", "0") && p.Rows["Shown"]["_on"] == "0", "a row can be switched off");
            Runner.True(PeopleInfo.Parse(p.Serialize()).Rows["Shown"]["_on"] == "0", "and it is kept");
            Runner.True(p.SetCell("Shown", "_on", "1") && !p.Rows["Shown"].ContainsKey("_on") && !p.SetCell("Shown", "_on", "maybe"), "switched on again: nothing to store");
        }

        public static void Test_PeopleInfo_AHostileOrDamagedFile_NeverCrashes()
        {
            string junk = "R\tA\n\tC\t\t\nC\tx\tbanana\tName\nC\tbirthday\ttext\tBorn\nC\tc9\tchoice\tG\tA|B|A\nR\tA\tc9\ta\nR\tA\tc9\tzzz\nR\tA\tnope\tv\nR\t\tbirthday\t2001\nR\tA\tbirthday\tnot a date\nGARBAGE\n\0\0\n";
            PeopleInfo p = PeopleInfo.Parse(junk);
            Runner.True(p.Col("birthday") != null && p.Col("birthday").Type == "date", "the Birthday column is a date whatever the file said");
            Runner.True(p.Col("x") == null && p.Col("c9") != null && p.Col("c9").Options.Count >= 1, "a column with an unknown type is skipped, a good one kept");
            Runner.True(p.Rows["A"].ContainsKey("c9") && !p.Rows["A"].ContainsKey("birthday") && !p.Rows.ContainsKey(""), "bad cells are dropped, good ones kept");
            Runner.True(PeopleInfo.Parse("").Columns.Count == 3 && PeopleInfo.Parse(null).Columns.Count == 3 && PeopleInfo.Parse("\n\n\n").Columns.Count == 3, "an empty or missing file is the three default columns");
            Runner.True(PeopleInfo.Parse(new string('x', 200000)).Columns.Count == 3, "a huge single line is no problem");
        }

        public static void Test_PeopleInfo_LivesOnlyInTheFoldersVeloraFolder_AndASecondCopyOnDiskIsTheSame()
        {
            string f = Runner.NewFolder("people");
            LibraryStore s = new LibraryStore(f);
            PeopleInfo p = PeopleInfo.Defaults(); p.SetCell("Ann", "birthday", "2003-03-03");
            Runner.True(s.PeopleWrite(p.Serialize()), "the table is saved");
            Runner.True(File.Exists(Path.Combine(f, ".velora", "people.txt")), "in the folder's .velora, as people.txt");
            Runner.True(Directory.GetFiles(f, "*", SearchOption.TopDirectoryOnly).Length == 0, "nothing next to the original files");
            s.Close();
            LibraryStore s2 = new LibraryStore(f);
            PeopleInfo q = PeopleInfo.Parse(s2.PeopleRead());
            Runner.Equal("2003-03-03", q.Rows["Ann"]["birthday"], "after closing and opening the folder again it is still there");
            s2.Close();
            Runner.True(!File.Exists(Path.Combine(f, ".velora", "people.txt.tmp")), "no half-written file is left");
        }

        public static void Test_PeopleInfo_AllLaptopOnly_NothingIsSent_AndNoNameIsHardCoded()
        {
            string door = File.ReadAllText(Path.Combine(Repo, "core", "MuseDoor.People.cs")), http = File.ReadAllText(Path.Combine(Repo, "core", "MuseDoor.Http.cs"));
            Runner.True(Regex.IsMatch(door, @"private void PeopleChange[\s\S]{0,400}if \(r\.Remote\)[\s\S]{0,200}403"), "a change that came over a phone door is refused (403)");
            Runner.True(http.Contains("/api/people/columns") && http.Contains("/api/people/cells") && http.Contains("PeopleChange"), "the two change addresses are POST only (inside the checked block)");
            int post = http.IndexOf("if (r.Method == \"POST\")"), change = http.IndexOf("PeopleChange(s, r, keep)"), get = http.IndexOf("PeopleReply(s, r, keep)");
            Runner.True(post > 0 && change > post && get > change, "PeopleChange sits inside the POST block that checks the origin and the header; the read is a GET");
            foreach (string f in new[] { "PeopleInfo.cs", "MuseDoor.People.cs", "Library.People.cs" })
            {
                string c = File.ReadAllText(Path.Combine(Repo, "core", f));
                Runner.True(!Regex.IsMatch(c, @"new\s+(Socket|TcpClient|UdpClient|WebClient|HttpClient)\b|WebRequest|AuthenticateAsClient|Dns\.") , f + " makes no outgoing connection");
                Runner.True(!Regex.IsMatch(c, @"(?i)contact\s*sheet|SheetName"), f + " names no folder: what is left out is chosen with the tick boxes, nothing is hard-coded");
            }
        }
    }
}
