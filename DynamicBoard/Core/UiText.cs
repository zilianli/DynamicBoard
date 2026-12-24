using System.Collections.Generic;

namespace DynamicBoard.Core
{
    /// <summary>Editor text produced in C# (tool hints, errors). English is the lookup key for every other language.</summary>
    public static partial class UiText
    {
        /// <summary>Panel language. Auto follows the game.</summary>
        public static BoardLanguage Language { get; set; } = BoardLanguage.Auto;
        public static BoardLanguage Effective => Language == BoardLanguage.Auto ? BoardText.GameLanguage : Language;

        public static string T(string zh, string en)
        {
            var language = Effective;
            if (language == BoardLanguage.ChineseSimplified) return zh;
            if (language == BoardLanguage.English) return en;
            return s_Table.TryGetValue(en, out var row) && row[Column(language)] != null ? row[Column(language)] : en;
        }

        /// <summary>For templates with {0}-style placeholders.</summary>
        public static string F(string zh, string en, params object[] args) =>
            string.Format(System.Globalization.CultureInfo.InvariantCulture, T(zh, en), args);

        // zh-HANT, de, fr, it, es, pt, ja, ko, pl, ru
        private static int Column(BoardLanguage language) =>
            language == BoardLanguage.ChineseTraditional ? 0 : (int)language - 3;

        internal static IReadOnlyDictionary<string, string[]> Entries => s_Table;
    }
}
