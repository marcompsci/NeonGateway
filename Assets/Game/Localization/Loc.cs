using System;
using System.Collections.Generic;
using System.Text;

namespace NeonGateway
{
    /// <summary>
    /// Round 8 (phase 29): a small string-table localization. English is the source language and lives in the code;
    /// the key of a string is its English text ("RESUME", "TEXT from {0}  ·  phone > MESSAGES"), gettext style, so an
    /// untranslated string simply stays English and a missing table can never show a raw key. Other languages are plain
    /// data files (Localization/Resources/NGLoc/&lt;code&gt;.txt, one "English = Translation" per line), read through
    /// `Loader`. `T` looks a string up; `F` formats one; `Toast` also matches templated keys ("{0}") against a finished
    /// English line so the game's toasts can be shown translated without touching the code that writes them.
    /// Long-form text (job briefs, texts from contacts, help topic bodies, news) is deliberately left in English.
    /// No UnityEngine here: LocUi.cs is the Unity side (loading the tables, relabelling built screens).
    /// </summary>
    public static class Loc
    {
        public const string English = "en", Spanish = "es";
        public static readonly string[] Supported = { English, Spanish };

        /// <summary>Reads a table's raw text by language code (null = not there).</summary>
        public static Func<string, string> Loader;

        /// <summary>The language strings come out in ("en" or "es").</summary>
        public static string Code { get; private set; } = English;
        /// <summary>Bumped on every language change: per-frame UI caches its strings against it.</summary>
        public static int Version { get; private set; }

        static readonly Dictionary<string, Dictionary<string, string>> tables = new Dictionary<string, Dictionary<string, string>>();
        static readonly Dictionary<string, List<Template>> templates = new Dictionary<string, List<Template>>();
        static Dictionary<string, string> active;
        static List<Template> activeTemplates;

        sealed class Template
        {
            public string[] Parts;   // literal pieces between the placeholders
            public int[] Slots;      // placeholder number after each piece (Slots.Length == Parts.Length - 1)
            public string Value;
        }

        /// <summary>Parses "English = Translation" lines. '#' starts a comment line; "\n" in either side is a line break.
        /// The first " = " splits the line, so an English key can't contain " = ".</summary>
        public static Dictionary<string, string> Parse(string raw)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(raw)) return d;
            foreach (var line0 in raw.Split('\n'))
            {
                var line = line0.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#') continue;
                int eq = line.IndexOf(" = ", StringComparison.Ordinal);
                if (eq <= 0) continue;
                var key = Unescape(line.Substring(0, eq));
                var val = Unescape(line.Substring(eq + 3));
                if (key.Length == 0 || val.Length == 0) continue;
                d[key] = val;
            }
            return d;
        }

        static string Unescape(string s) => s.IndexOf('\\') < 0 ? s : s.Replace("\\n", "\n");

        /// <summary>Puts a table in directly (tests, or a loader that already has the text).</summary>
        public static void Load(string code, string raw)
        {
            var t = Parse(raw);
            tables[code] = t;
            templates[code] = BuildTemplates(t);
            if (code == Code) { active = code == English ? null : t; activeTemplates = code == English ? null : templates[code]; Version++; }
        }

        static Dictionary<string, string> Table(string code)
        {
            if (code == English) return null;
            if (tables.TryGetValue(code, out var t)) return t.Count > 0 ? t : null;
            if (Loader == null) return null;   // not loadable yet: try again once there's a loader
            string raw = null;
            try { raw = Loader(code); } catch { raw = null; }
            Load(code, raw ?? "");   // a missing table is remembered as empty (English), not looked for on every label
            return tables[code].Count > 0 ? tables[code] : null;
        }

        /// <summary>Entries in a language's table (0 = missing or English).</summary>
        public static int Count(string code) => code == English ? 0 : Table(code)?.Count ?? 0;

        /// <summary>Switches language. Unknown codes and missing tables fall back to English. True if it changed.</summary>
        public static bool Set(string code)
        {
            if (code != Spanish) code = English;
            var t = Table(code);
            if (code != English && t == null) code = English;
            if (code == Code && (code == English || ReferenceEquals(active, t))) return false;
            Code = code;
            active = code == English ? null : t;
            activeTemplates = code == English ? null : templates[code];
            Version++;
            return true;
        }

        /// <summary>The string in the current language (its English text when there's no translation).</summary>
        public static string T(string key)
        {
            if (key == null) return "";
            return active != null && active.TryGetValue(key, out var v) ? v : key;
        }

        /// <summary>A translation exists for `key` in the current language.</summary>
        public static bool Has(string key) => key != null && active != null && active.ContainsKey(key);

        /// <summary>Any non-English table has `key` (so a label built from it should follow language changes).</summary>
        public static bool Known(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            for (int i = 0; i < Supported.Length; i++)
            {
                if (Supported[i] == English) continue;
                var t = Table(Supported[i]);
                if (t != null && t.ContainsKey(key)) return true;
            }
            return false;
        }

        public static string F(string key, params object[] args)
        {
            var fmt = T(key);
            try { return string.Format(fmt, args); }
            catch (FormatException) { return string.Format(key, args); }
        }

        /// <summary>A finished English line (e.g. a toast) in the current language: an exact entry, or a templated entry
        /// whose literal pieces match ("TROPHY: {0}  ·  claim +{1} on your phone"). Otherwise the line itself.</summary>
        public static string Toast(string line)
        {
            if (string.IsNullOrEmpty(line) || active == null) return line ?? "";
            if (active.TryGetValue(line, out var exact)) return exact;
            if (activeTemplates == null) return line;
            for (int i = 0; i < activeTemplates.Count; i++)
            {
                var tp = activeTemplates[i];
                if (TryMatch(tp, line, out var args)) return Fill(tp.Value, args);
            }
            return line;
        }

        static List<Template> BuildTemplates(Dictionary<string, string> t)
        {
            var list = new List<Template>();
            foreach (var kv in t)
            {
                if (kv.Key.IndexOf('{') < 0) continue;
                var parts = new List<string>();
                var slots = new List<int>();
                var sb = new StringBuilder();
                var k = kv.Key;
                bool ok = true;
                for (int i = 0; i < k.Length; i++)
                {
                    if (k[i] == '{')
                    {
                        int close = k.IndexOf('}', i);
                        if (close < 0 || !int.TryParse(k.Substring(i + 1, close - i - 1), out int n)) { ok = false; break; }
                        parts.Add(sb.ToString()); sb.Clear();
                        slots.Add(n);
                        i = close;
                    }
                    else sb.Append(k[i]);
                }
                if (!ok || slots.Count == 0) continue;
                parts.Add(sb.ToString());
                // Two placeholders side by side can't be told apart.
                for (int i = 1; i < parts.Count - 1; i++) if (parts[i].Length == 0) ok = false;
                if (ok) list.Add(new Template { Parts = parts.ToArray(), Slots = slots.ToArray(), Value = kv.Value });
            }
            // Longest literal text first, so a specific template wins over a general one.
            list.Sort((a, b) => Literal(b).CompareTo(Literal(a)));
            return list;
        }

        static int Literal(Template t) { int n = 0; foreach (var p in t.Parts) n += p.Length; return n; }

        static bool TryMatch(Template tp, string line, out string[] args)
        {
            args = null;
            var parts = tp.Parts;
            if (!line.StartsWith(parts[0], StringComparison.Ordinal)) return false;
            var last = parts[parts.Length - 1];
            if (!line.EndsWith(last, StringComparison.Ordinal)) return false;
            int max = 0;
            foreach (var s in tp.Slots) max = Math.Max(max, s);
            var found = new string[max + 1];
            int at = parts[0].Length;
            int end = line.Length - last.Length;
            if (end < at) return false;
            for (int i = 0; i < tp.Slots.Length; i++)
            {
                int next;
                if (i + 1 < parts.Length - 1)
                {
                    next = line.IndexOf(parts[i + 1], at, StringComparison.Ordinal);
                    if (next < 0 || next > end) return false;
                }
                else next = end;
                if (next < at) return false;
                found[tp.Slots[i]] = line.Substring(at, next - at);
                at = next + parts[i + 1].Length;
            }
            args = found;
            return true;
        }

        static string Fill(string value, string[] args)
        {
            var sb = new StringBuilder(value.Length + 16);
            for (int i = 0; i < value.Length; i++)
            {
                if (value[i] == '{')
                {
                    int close = value.IndexOf('}', i);
                    if (close > i && int.TryParse(value.Substring(i + 1, close - i - 1), out int n) && n >= 0 && n < args.Length)
                    {
                        sb.Append(T(args[n]));   // a name the tables know (an app's name) is translated too
                        i = close;
                        continue;
                    }
                }
                sb.Append(value[i]);
            }
            return sb.ToString();
        }

        /// <summary>The placeholders a string uses ("{0}{1}"), for the table checks.</summary>
        public static string Placeholders(string s)
        {
            var found = new SortedSet<int>();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] != '{') continue;
                int close = s.IndexOf('}', i);
                if (close > i && int.TryParse(s.Substring(i + 1, close - i - 1), out int n)) found.Add(n);
            }
            var sb = new StringBuilder();
            foreach (var n in found) sb.Append('{').Append(n).Append('}');
            return sb.ToString();
        }

        /// <summary>The language a settings choice resolves to ("system" follows the phone's language).</summary>
        public static string Resolve(string pref, bool systemIsSpanish) =>
            pref == Spanish ? Spanish : pref == English ? English : systemIsSpanish ? Spanish : English;
    }
}
