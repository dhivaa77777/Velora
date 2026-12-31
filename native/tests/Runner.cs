// Velora (native) - tests\Runner.cs: a tiny test runner for THIS app only (never touches tests\core or tests\ui).
// Every public static void method named Test_* in a class whose name ends in "Tests" is a test.
using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;

namespace VeloraNativeTests
{
    public static class Runner
    {
        public static int Run(string filter)
        {
            int pass = 0, fail = 0;
            Stopwatch all = Stopwatch.StartNew();
            foreach (Type t in typeof(Runner).Assembly.GetTypes().Where(x => x.Name.EndsWith("Tests")).OrderBy(x => x.Name))
                foreach (MethodInfo m in t.GetMethods(BindingFlags.Public | BindingFlags.Static).Where(x => x.Name.StartsWith("Test_")).OrderBy(x => x.MetadataToken))
                {
                    string name = t.Name + "." + m.Name.Substring(5);
                    if (!string.IsNullOrEmpty(filter) && name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    Stopwatch sw = Stopwatch.StartNew();
                    try { m.Invoke(null, null); pass++; Console.WriteLine("  PASS  {0,-50} {1,6} ms", name, sw.ElapsedMilliseconds); }
                    catch (TargetInvocationException ex) { fail++; Console.WriteLine("  FAIL  {0,-50} {1}", name, (ex.InnerException ?? ex).Message); }
                }
            Console.WriteLine("{0} passed, {1} failed ({2:0.0} s)", pass, fail, all.Elapsed.TotalSeconds);
            return fail;
        }
    }

    internal static class Assert
    {
        public static void True(bool condition, string message) { if (!condition) throw new Exception(message); }
        public static void Equal(object expected, object actual, string message)
        {
            if (!Equals(expected, actual)) throw new Exception(message + " (expected " + expected + ", got " + actual + ")");
        }
    }
}
