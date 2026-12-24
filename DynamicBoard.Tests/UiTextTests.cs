using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DynamicBoard.Core;

namespace DynamicBoard
{
    internal static class UiTextTests
    {
        private static readonly string[] s_Sources =
        {
            "Setting.cs", "Mod.cs",
            "Systems/DynamicBoardToolSystem.cs", "Systems/DynamicBoardUISystem.cs", "Systems/SignPositionTool.cs",
            "Systems/StreetSignLogicSystem.cs", "Systems/EditorPreview.cs", "Systems/TransitInfoLogicSystem.cs",
            "Rendering/SignPresetManager.cs"
        };

        // T("zh", "en") / F("zh", "en", ...), with or without the UiText. prefix
        private static readonly Regex s_Call = new Regex(
            "\\b[TF]\\(\\s*\"(?:[^\"\\\\\\r\\n]|\\\\.)*\",\\s*\"(?<en>(?:[^\"\\\\\\r\\n]|\\\\.)*)\"", RegexOptions.Compiled);
        private static readonly Regex s_Han = new Regex("[\\u3400-\\u9fff]", RegexOptions.Compiled);
        private static readonly Regex s_Placeholder = new Regex("\\{\\d+[^}]*\\}", RegexOptions.Compiled);

        public static void Table()
        {
            var entries = UiText.Entries.ToDictionary(e => e.Key, e => e.Value, StringComparer.Ordinal);
            Check(entries.Count > 0, "UiText table is empty");

            foreach (var entry in entries)
            {
                string[] row = entry.Value;
                Check(row.Length == 10 && row.All(c => !string.IsNullOrWhiteSpace(c)), "Row needs 10 non-empty columns: " + entry.Key);
                string expected = Placeholders(entry.Key);
                for (int i = 0; i < row.Length; i++)
                {
                    Check(Placeholders(row[i]) == expected, "Placeholder mismatch in column " + i + ": " + entry.Key);
                    // Column 0 is zh-HANT and column 6 is Japanese.
                    Check(i == 0 || i == 6 || !s_Han.IsMatch(row[i]), "Chinese characters in column " + i + ": " + entry.Key);
                }
            }

            string project = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            foreach (string file in s_Sources)
            {
                string source = File.ReadAllText(Path.Combine(project, file), Encoding.UTF8);
                foreach (Match call in s_Call.Matches(source))
                {
                    string key = Regex.Unescape(call.Groups["en"].Value);
                    Check(entries.ContainsKey(key), file + ": no translation row for \"" + key + "\"");
                }

                string stripped = s_Call.Replace(source, "T(");
                foreach (Match hint in Regex.Matches(stripped, "(?:\\bStatusHint\\s*=(?!=)|\\bSetStatusHint\\()[^;]*;"))
                    Check(!s_Han.IsMatch(hint.Value), file + ": untranslated status hint: " + hint.Value);
            }

            // Station kind labels are translated at read time from two parallel arrays.
            string transit = File.ReadAllText(Path.Combine(project, "Systems", "TransitInfoLogicSystem.cs"), Encoding.UTF8);
            string[] zh = ArrayLiterals(transit, "s_StationKindLabels =");
            string[] en = ArrayLiterals(transit, "s_StationKindLabelsEn =");
            Check(zh.Length == 16 && en.Length == 16, "Station kind label arrays must both have 16 entries");
            foreach (string key in en)
                Check(entries.ContainsKey(key), "No translation row for station kind \"" + key + "\"");
        }

        private static string Placeholders(string value) =>
            string.Join(",", s_Placeholder.Matches(value).Cast<Match>().Select(m => m.Value).OrderBy(v => v, StringComparer.Ordinal));

        private static string[] ArrayLiterals(string source, string declaration)
        {
            int start = source.IndexOf(declaration, StringComparison.Ordinal);
            Check(start >= 0, "Missing array " + declaration);
            int end = source.IndexOf("};", start, StringComparison.Ordinal);
            return Regex.Matches(source.Substring(start, end - start), "\"([^\"]*)\"")
                .Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }
    }
}
