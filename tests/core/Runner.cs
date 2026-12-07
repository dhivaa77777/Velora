// Velora - tests/core/Runner.cs
// A tiny test runner (no downloads): every public static void method named Test_* in a class whose name ends in
// "Tests" is a test. Run with tools\test-core.ps1. Each test gets its own empty folder under the test root.
//
// SAFETY: the runner refuses to start unless the test root is inside the scratch / temp area, and every test folder
// is checked again before use. Nothing ever runs against a real protected folder.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;

namespace VeloraTests
{
    public static class Runner
    {
        public static string Root;
        public static string SourceDir = "";   // tests\core folder (set by tools\test-core.ps1)

        public static int Run(string root, string filter)
        {
            Root = Path.GetFullPath(root).TrimEnd('\\');
            Guard(Root);
            Directory.CreateDirectory(Root);
            int pass = 0, fail = 0;
            Stopwatch all = Stopwatch.StartNew();
            foreach (Type t in typeof(Runner).Assembly.GetTypes().Where(x => x.Name.EndsWith("Tests") && (x.Name != "HelperTests" || HelperTests.Enabled) && (x.Name != "BenchTests" || BenchTests.Enabled) && (x.Name != "StressTests" || StressTests.Enabled)).OrderBy(x => x.Name))
                foreach (MethodInfo m in t.GetMethods(BindingFlags.Public | BindingFlags.Static).Where(x => x.Name.StartsWith("Test_")).OrderBy(x => x.MetadataToken))
                {
                    string name = t.Name + "." + m.Name.Substring(5);
                    if (!string.IsNullOrEmpty(filter) && name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    Stopwatch sw = Stopwatch.StartNew();
                    try { m.Invoke(null, null); pass++; Console.WriteLine("  PASS  {0,-58} {1,6} ms", name, sw.ElapsedMilliseconds); }
                    catch (TargetInvocationException ex) { fail++; Console.WriteLine("  FAIL  {0,-58} {1}", name, (ex.InnerException ?? ex).Message); }
                }
            Console.WriteLine("{0} passed, {1} failed ({2:0.0} s)", pass, fail, all.Elapsed.TotalSeconds);
            return fail;
        }

        /// <summary>Removes the test root (only ever the guarded test folder under %TEMP%).</summary>
        public static void Cleanup(string root)
        {
            string p = Path.GetFullPath(root);
            Guard(p);
            if (!Path.GetFileName(p).Equals("velora-tests", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("SAFETY: unexpected test root " + p);
            if (!Directory.Exists(p)) return;
            foreach (string test in Directory.GetDirectories(p))          // a test that failed half-way may leave a locked vault
                if (Directory.Exists(Path.Combine(test, ".sfvault")))
                {
                    Guard(test);
                    SecureFolder.Vault v = new SecureFolder.Vault(test);
                    try { v.Dissolve(); }
                    catch
                    {
                        // throwaway test data whose random key is gone: just open the vault so it can be deleted
                        try { typeof(SecureFolder.Vault).GetMethod("OpenVault", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(v, null); } catch { }
                        try { new DirectoryInfo(Path.Combine(test, ".sfvault")).Attributes = FileAttributes.Directory; } catch { }
                    }
                }
            try { Directory.Delete(p, true); } catch (Exception ex) { Console.WriteLine("  (cleanup: " + ex.Message + ")"); }
        }

        /// <summary>Stops everything if a path is not a test path (the user's real folders are never touched).</summary>
        public static void Guard(string path)
        {
            string p = Path.GetFullPath(path);
            if (p.IndexOf("Personal_renamed_v3", StringComparison.OrdinalIgnoreCase) >= 0) throw new InvalidOperationException("SAFETY: refusing to touch " + p);
            string temp = Path.GetFullPath(Path.GetTempPath());
            if (!p.StartsWith(temp, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("SAFETY: tests only run under " + temp + " (got " + p + ")");
        }

        /// <summary>A fresh, empty folder for one test.</summary>
        public static string NewFolder(string name)
        {
            string p = Path.Combine(Root, name + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Guard(p);
            Directory.CreateDirectory(p);
            return p;
        }

        // ---------- assertions ----------
        public static void True(bool ok, string what) { if (!ok) throw new Exception(what); }
        public static void Equal<T>(T expected, T actual, string what) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception(what + ": expected " + expected + ", got " + actual); }
        public static void Throws(Action a, string what) { try { a(); } catch { return; } throw new Exception(what + ": no exception"); }

        // ---------- file fingerprints (the "nothing was lost or changed" check) ----------
        /// <summary>Relative path -> SHA-256 of every file below a folder (skipping Velora/SecureFolder's own hidden folders).</summary>
        public static SortedDictionary<string, string> Fingerprint(string folder)
        {
            SortedDictionary<string, string> map = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // walk folder by folder and never enter the vault / holding area / Velora's own folder (they deny access on purpose)
            Stack<string> todo = new Stack<string>(); todo.Push(folder);
            while (todo.Count > 0)
            {
                string d = todo.Pop();
                foreach (string f in Directory.GetFiles(d))
                    using (SHA256 h = SHA256.Create()) using (FileStream s = File.OpenRead(f)) map[f.Substring(folder.Length + 1)] = BitConverter.ToString(h.ComputeHash(s));
                foreach (string sub in Directory.GetDirectories(d))
                {
                    string n = Path.GetFileName(sub);
                    if (d == folder && (n.Equals(".sfvault", StringComparison.OrdinalIgnoreCase) || n.Equals(".sfpending", StringComparison.OrdinalIgnoreCase) || n.Equals(".velora", StringComparison.OrdinalIgnoreCase))) continue;
                    todo.Push(sub);
                }
                if (d != folder && Directory.GetFiles(d).Length == 0 && Directory.GetDirectories(d).Length == 0) map[d.Substring(folder.Length + 1) + "\\"] = "(empty folder)";
            }
            return map;
        }

        public static void SameFiles(SortedDictionary<string, string> before, SortedDictionary<string, string> after, string what)
        {
            List<string> problems = new List<string>();
            foreach (var kv in before) { string h; if (!after.TryGetValue(kv.Key, out h)) problems.Add("missing " + kv.Key); else if (h != kv.Value) problems.Add("changed " + kv.Key); }
            foreach (var kv in after) if (!before.ContainsKey(kv.Key)) problems.Add("extra " + kv.Key);
            if (problems.Count > 0) throw new Exception(what + ": " + problems.Count + " differences, e.g. " + string.Join("; ", problems.Take(4)));
        }

        /// <summary>A small but awkward set of files: nested folders, empty folder, unicode / long names, big and empty files.</summary>
        public static void MakeSample(string folder)
        {
            Random rnd = new Random(42);
            Directory.CreateDirectory(Path.Combine(folder, "Aespa", "stage 2026"));
            Directory.CreateDirectory(Path.Combine(folder, "Empty folder"));
            Directory.CreateDirectory(Path.Combine(folder, "日本語 ♥ ünïcödé"));
            File.WriteAllBytes(Path.Combine(folder, "top.txt"), System.Text.Encoding.UTF8.GetBytes("hello velora"));
            File.WriteAllBytes(Path.Combine(folder, "empty.bin"), new byte[0]);
            byte[] big = new byte[3 * 1024 * 1024 + 17]; rnd.NextBytes(big);
            File.WriteAllBytes(Path.Combine(folder, "Aespa", "big photo.jpg"), big);
            for (int i = 0; i < 25; i++) { byte[] b = new byte[rnd.Next(1, 50000)]; rnd.NextBytes(b); File.WriteAllBytes(Path.Combine(folder, "Aespa", "stage 2026", "p" + i + ".jpg"), b); }
            File.WriteAllBytes(Path.Combine(folder, "日本語 ♥ ünïcödé", "名前 photo (1).png"), new byte[] { 137, 80, 78, 71, 1, 2, 3 });
            File.WriteAllBytes(Path.Combine(folder, "Aespa", new string('L', 120) + ".jpg"), new byte[] { 1, 2, 3, 4 });
        }

        public static bool Contains(byte[] hay, byte[] needle)
        {
            for (int i = 0; i + needle.Length <= hay.Length; i++)
            {
                int j = 0; while (j < needle.Length && hay[i + j] == needle[j]) j++;
                if (j == needle.Length) return true;
            }
            return false;
        }
    }
}
