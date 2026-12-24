using System;
using System.IO;
using System.Linq;
using DynamicBoard.Components;
using DynamicBoard.Core;
using DynamicBoard.Rendering;
using Unity.Collections;

namespace DynamicBoard.Tests
{
    internal static partial class Program
    {
        private static void TestTypographySettings()
        {
            var legacy = SignPresetManager.DeserializeStyle("FontName=Custom Font.ttf");
            Assert(legacy.FontName.ToString() == "Custom Font.ttf" && legacy.EffectiveTextScale == 100 &&
                legacy.TextAlign == 0 && legacy.TextFlags == 0, "Legacy font and typography defaults");
            var style = legacy;
            style.SetTypography(100, 0, 0);
            Assert(legacy.TypographyKey == style.TypographyKey, "Explicit and implicit defaults should share");
            var street = StreetSignGlobalVisualKey.FromStyle(in legacy);
            var board = InfoBoardScreenShareKey.Create(BoardSize.Large, false, 0, 1, true, "Station", "", 1, 1, in legacy);
            foreach (var change in new[] { (125, 0, 0), (100, 2, 0), (100, 0, 1), (100, 0, 2) })
            {
                style.SetTypography(change.Item1, change.Item2, change.Item3);
                Assert(!street.Equals(StreetSignGlobalVisualKey.FromStyle(in style)), "Street text must invalidate cached texture");
                Assert(!board.Equals(InfoBoardScreenShareKey.Create(BoardSize.Large, false, 0, 1, true, "Station", "", 1, 1, in style)),
                    "Board text must invalidate cached texture");
            }

            style.FontName = new FixedString64Bytes("win:msyh.ttc");
            style.SetTypography(125, 3, 3);
            var copy = SignPresetManager.DeserializeStyle(SignPresetManager.SerializeStyle(style));
            Assert(copy.FontName.Equals(style.FontName) && copy.TextScale == 125 && copy.TextAlign == 3 && copy.TextFlags == 3,
                "Windows font and typography preset roundtrip");
            var invalid = SignPresetManager.DeserializeStyle("FontName=../foo.ttf\nTextScale=1024\nTextAlign=-4\nTextFlags=6");
            Assert(invalid.FontName.Length == 0 && invalid.TextScale == 150 && invalid.TextAlign == 0 && invalid.TextFlags == 6,
                "Out of range preset values");
            invalid.SetTypography(5, 9, 0x7F);
            Assert(invalid.TextScale == 70 && invalid.TextAlign == 3 && invalid.TextFlags == 3, "Typography clamping");
            foreach (string bad in new[] { @"C:\font.ttf", @"..\font.ttf", "win:fake.ttf", "win:../msyh.ttc",
                "file.png", "name:stream.ttf", "odd\nfont.otf", new string('汉', 20) + ".ttf" })
                Assert(SignLogicHelpers.SafeFontName(bad).Length == 0, "Unsafe font accepted " + bad);

            // A missing custom folder should still list installed system fonts.
            using (var fonts = new FontAssetManager(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))))
            {
                fonts.RefreshCustomFonts();
                var system = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
                foreach (string name in SignLogicHelpers.WindowsFonts)
                {
                    string key = "win:" + name;
                    bool installed = system.Length > 0 && File.Exists(Path.Combine(system, name));
                    Assert(fonts.AvailableFontNames.Contains(key) == installed, "Unexpected Windows font availability " + key);
                }
                if (fonts.AvailableFontNames.Contains("win:msyh.ttc"))
                {
                    var glyph = fonts.GetGlyph("win:msyh.ttc", '站', 24);
                    Assert(glyph != null && glyph.Width > 0, "Explicit Windows TTC selection must resolve a CJK glyph");
                }
            }
        }
    }
}
