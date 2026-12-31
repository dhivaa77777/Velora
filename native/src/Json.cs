// Velora (native) - Json.cs: a small, hand-written JSON reader for the few shapes Velora's server sends back
// (objects, arrays, strings, numbers, true/false/null). No outside package: this stays as dependency-free as the
// rest of Velora. Only reading is needed - this app never builds JSON to send (every call is a plain query string,
// same as the web page's own api.js).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace VeloraNative
{
    /// <summary>Parses a JSON object into a Dictionary&lt;string, object&gt;, an array into a List&lt;object&gt;, and
    /// leaves numbers as double, strings as string, true/false as bool, null as null - enough to read Velora's replies.</summary>
    internal static class Json
    {
        public static object Parse(string text)
        {
            int i = 0;
            object v = ParseValue(text, ref i);
            return v;
        }

        public static Dictionary<string, object> ParseObject(string text) { return (Dictionary<string, object>)Parse(text); }

        private static void SkipWs(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        private static object ParseValue(string s, ref int i)
        {
            SkipWs(s, ref i);
            char c = s[i];
            if (c == '{') return ParseObjectInner(s, ref i);
            if (c == '[') return ParseArrayInner(s, ref i);
            if (c == '"') return ParseString(s, ref i);
            if (c == 't') { i += 4; return true; }
            if (c == 'f') { i += 5; return false; }
            if (c == 'n') { i += 4; return null; }
            return ParseNumber(s, ref i);
        }

        private static Dictionary<string, object> ParseObjectInner(string s, ref int i)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            i++;    // {
            SkipWs(s, ref i);
            if (s[i] == '}') { i++; return d; }
            while (true)
            {
                SkipWs(s, ref i);
                string key = ParseString(s, ref i);
                SkipWs(s, ref i);
                i++;    // :
                object val = ParseValue(s, ref i);
                d[key] = val;
                SkipWs(s, ref i);
                if (s[i] == ',') { i++; continue; }
                i++;    // }
                break;
            }
            return d;
        }

        private static List<object> ParseArrayInner(string s, ref int i)
        {
            List<object> l = new List<object>();
            i++;    // [
            SkipWs(s, ref i);
            if (s[i] == ']') { i++; return l; }
            while (true)
            {
                object val = ParseValue(s, ref i);
                l.Add(val);
                SkipWs(s, ref i);
                if (s[i] == ',') { i++; continue; }
                i++;    // ]
                break;
            }
            return l;
        }

        private static string ParseString(string s, ref int i)
        {
            i++;    // opening quote
            StringBuilder sb = new StringBuilder();
            while (s[i] != '"')
            {
                char c = s[i];
                if (c == '\\')
                {
                    i++;
                    char e = s[i];
                    if (e == 'n') sb.Append('\n');
                    else if (e == 'r') sb.Append('\r');
                    else if (e == 't') sb.Append('\t');
                    else if (e == 'u') { string hex = s.Substring(i + 1, 4); sb.Append((char)Convert.ToInt32(hex, 16)); i += 4; }
                    else sb.Append(e);
                }
                else sb.Append(c);
                i++;
            }
            i++;    // closing quote
            return sb.ToString();
        }

        private static object ParseNumber(string s, ref int i)
        {
            int start = i;
            while (i < s.Length && ("-+.eE0123456789".IndexOf(s[i]) >= 0)) i++;
            double d;
            double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out d);
            return d;
        }

        // ---- small readers for the shapes above, so callers do not sprinkle casts everywhere ----

        public static string Str(Dictionary<string, object> o, string key, string fallback)
        {
            object v;
            return o != null && o.TryGetValue(key, out v) && v is string ? (string)v : fallback;
        }

        public static bool Bool(Dictionary<string, object> o, string key, bool fallback)
        {
            object v;
            return o != null && o.TryGetValue(key, out v) && v is bool ? (bool)v : fallback;
        }

        public static List<object> Arr(Dictionary<string, object> o, string key)
        {
            object v;
            return o != null && o.TryGetValue(key, out v) && v is List<object> ? (List<object>)v : new List<object>();
        }

        public static Dictionary<string, object> Obj(object v) { return v as Dictionary<string, object>; }

        public static double Num(Dictionary<string, object> o, string key, double fallback)
        {
            object v;
            return o != null && o.TryGetValue(key, out v) && v is double ? (double)v : fallback;
        }
    }
}
