// Velora - tests/core/PolicyTests.cs (5.1): the Velora policy (docs/VELORA-POLICY.md) and the app (core/AppPolicy.cs,
// core/GpuPolicy.cs) agree, every file and test the policy names exists, and every live check holds on this build.
// Reads only Velora's own source files.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using SecureFolder;

namespace VeloraTests
{
    public static class PolicyTests
    {
        static string Root { get { return Path.GetFullPath(Path.Combine(Runner.SourceDir, "..", "..")); } }

        /// <summary>The rows of the policy's tables: id -> { rule, enforced, proven }.</summary>
        static Dictionary<string, string[]> DocRows(List<string> twice)
        {
            Dictionary<string, string[]> rows = new Dictionary<string, string[]>();
            foreach (string line in File.ReadAllLines(Path.Combine(Root, "docs", "VELORA-POLICY.md")))
            {
                Match m = Regex.Match(line, @"^\|\s*([A-Z]\d+)\s*\|(.*)\|(.*)\|(.*)\|\s*$");
                if (!m.Success) continue;
                string id = m.Groups[1].Value;
                if (rows.ContainsKey(id)) twice.Add(id);
                rows[id] = new[] { m.Groups[2].Value.Trim(), m.Groups[3].Value.Trim(), m.Groups[4].Value.Trim() };
            }
            return rows;
        }

        static List<string> Ticked(string cell)
        {
            List<string> l = new List<string>();
            foreach (Match m in Regex.Matches(cell, "`([^`]+)`")) l.Add(m.Groups[1].Value);
            return l;
        }

        public static void Test_Policy_MatchesTheCode()
        {
            List<string> twice = new List<string>();
            Dictionary<string, string[]> rows = DocRows(twice);
            Runner.True(rows.Count >= 50, "the policy has its rules: " + rows.Count);
            Runner.True(twice.Count == 0, "no id is used twice: " + string.Join(",", twice.ToArray()));
            string tests = "";
            foreach (string f in Directory.GetFiles(Path.Combine(Root, "tests", "core"), "*.cs")) tests += File.ReadAllText(f);
            List<string> missing = new List<string>();
            foreach (KeyValuePair<string, string[]> r in rows)
            {
                foreach (string path in Ticked(r.Value[1]))
                    if (!File.Exists(Path.Combine(Root, path.Replace('/', '\\')))) missing.Add(r.Key + " enforced in " + path);
                foreach (string proof in Ticked(r.Value[2]))
                {
                    bool ok = proof.StartsWith("ui:") ? File.Exists(Path.Combine(Root, "tests", "ui", proof.Substring(3)))
                        : proof.StartsWith("tool:") ? File.Exists(Path.Combine(Root, "tools", proof.Substring(5)))
                        : Regex.IsMatch(tests, @"void Test_" + Regex.Escape(proof) + @"\(");
                    if (!ok) missing.Add(r.Key + " proven by " + proof);
                }
                if (Ticked(r.Value[1]).Count == 0) missing.Add(r.Key + " names no file that enforces it");
                if (r.Value[2] != "-" && Ticked(r.Value[2]).Count == 0) missing.Add(r.Key + " has no proof and no -");
            }
            Runner.True(missing.Count == 0, "every file and test the policy names exists: " + string.Join("; ", missing.ToArray()));
        }

        public static void Test_Policy_AppAndDocumentAgree()
        {
            Dictionary<string, string[]> rows = DocRows(new List<string>());
            List<string[]> app = AppPolicy.All();
            HashSet<string> appIds = new HashSet<string>();
            List<string> wrong = new List<string>();
            foreach (string[] r in app)
            {
                if (!appIds.Add(r[1])) wrong.Add(r[1] + " twice in the app");
                string[] doc;
                if (!rows.TryGetValue(r[1], out doc)) { wrong.Add(r[1] + " is in the app but not in the policy page"); continue; }
                bool tested = doc[2] != "-";
                if (r[3] == "tested" && !tested) wrong.Add(r[1] + " says tested but the page names no test");
                if (r[3] == "owner" && tested) wrong.Add(r[1] + " is a house rule in the app but tested on the page");
            }
            foreach (string id in rows.Keys) if (!appIds.Contains(id)) wrong.Add(id + " is on the page but not in the app");
            foreach (string[] g in GpuPolicy.Rules) if (!rows.ContainsKey(g[0])) wrong.Add("GPU rule " + g[0] + " missing from the page");
            HashSet<string> groups = new HashSet<string>();
            foreach (string[] g in AppPolicy.Groups) groups.Add(g[0]);
            foreach (string[] r in app) if (!groups.Contains(r[0])) wrong.Add(r[1] + " has no group");
            Runner.True(wrong.Count == 0, "the app's policy and the policy page agree: " + string.Join("; ", wrong.ToArray()));
            Runner.True(AppPolicy.Order.Length == 7, "the order when rules meet has 7 steps");
        }

        public static void Test_Policy_LiveChecksHold()
        {
            int n = 0;
            foreach (string[] r in AppPolicy.All())
                if (r[3] == "checked") { n++; string w = AppPolicy.Check(r[1]); Runner.True(w == null, r[1] + " holds on this build" + (w != null ? ": " + w : "")); }
            Runner.True(n >= 10, "the app checks " + n + " rules on itself");
            Runner.True(AppPolicy.SelfCheck().Count == 0, "the self-check at start finds nothing broken");
            Runner.True(AppPolicy.Check("D1").StartsWith("no live check"), "a rule without a live check says so (never a false tick)");
        }

        /// <summary>5.1.1: the policy PDF (Settings > Policy > Download PDF) was made from the rules as they are now.</summary>
        public static void Test_Policy_PdfIsUpToDate()
        {
            string pdf = Path.Combine(Root, "app", "docs", "velora-policy.pdf"), sum = Path.Combine(Root, "app", "docs", "velora-policy.sum");
            Runner.True(File.Exists(pdf) && new FileInfo(pdf).Length > 10000, "the policy PDF is in the app");
            byte[] head = new byte[5]; using (FileStream f = File.OpenRead(pdf)) f.Read(head, 0, 5);
            Runner.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(head), "it is a real PDF");
            Runner.True(File.Exists(sum) && File.ReadAllText(sum).Trim() == AppPolicy.Fingerprint(),
                "the PDF matches the rules as they are now (a rule changed? run tools\\make-policy-pdf.ps1)");
        }

        public static void Test_Policy_SettingsGetsItWithoutPersonalData()
        {
            string phone = AppPolicy.Json(false);
            Runner.True(phone.StartsWith("{\"order\":[") && phone.Contains("\"groups\":[") && phone.Contains("\"broken\":0"), "Settings gets the rules and nothing is broken");
            Runner.True(phone.Contains("\"count\":" + AppPolicy.All().Count), "every rule is sent");
            Runner.True(!phone.Contains("gpuRule"), "a phone is not told about the laptop's graphics chip");
            Runner.True(phone.IndexOf(":\\\\", StringComparison.Ordinal) < 0 && phone.IndexOf("Personal", StringComparison.OrdinalIgnoreCase) < 0, "no folder path or personal name in it");
        }
    }
}
