using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DynamicBoard.Components;
using DynamicBoard.Core;
using DynamicBoard.Rendering;

namespace DynamicBoard
{
    internal static class RangeTests
    {
        private const SignMode Info = SignMode.TransitInfoBoard;

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }

        public static void Ranges()
        {
            var sizes = new[] { BoardSize.Small, BoardSize.Medium, BoardSize.Large, BoardSize.Totem, BoardSize.XL, BoardSize.XXL };
            float[] content = { .8f, 1f, 1.3f, 1.2f, 2.7f, 5.3f };
            float[] model = { 1f, 1f, 1.25f, 1.2f, 3f, 6f };
            foreach (float distance in new[] { 80f, 150f, 240f, 500f })
            foreach (int setting in new[] { 0, 150, 200 })
            {
                var ranges = new SignLogicHelpers.SignRanges(distance, setting);
                float screen = setting >= 200 ? 200f : 150f;
                for (int i = 0; i < sizes.Length; i++)
                {
                    float far = distance * model[i], near = Math.Min(screen * content[i], far);
                    string what = sizes[i] + " " + distance + "/" + setting;
                    Boundary(ranges, Info, sizes[i], near, far, what);
                    Boundary(ranges, SignMode.StreetFingerpost, sizes[i], Math.Min(screen, distance), distance, "street " + what);
                    Check(ranges.ModelSq(Info, sizes[i]) <= ranges.MaxModelSq, "max model " + what);
                    Check(ranges.ContentSq(Info, sizes[i]) <= ranges.MaxContentSq, "max content " + what);
                    float logic = SignLogicHelpers.GetActiveLogicRangeMeters(near);
                    float logicSq = ranges.LogicRangeSq(Info, sizes[i]);
                    Check(Math.Abs(Math.Sqrt(logicSq) - logic) < .01, "logic range " + what);
                    Check(logicSq >= ranges.MinLogicSq && logicSq <= ranges.MaxLogicSq, "logic bounds " + what);
                }

                float medium = SignLogicHelpers.ScreenRangeMeters(distance, setting);
                for (float d = 0; d <= 520; d += .5f)
                    Check(ranges.Detail(d * d, Info, BoardSize.Medium) ==
                          SignLogicHelpers.GetSignDetail(d * d, distance * distance, medium * medium), "medium changed at " + d);
            }
        }

        private static void Boundary(in SignLogicHelpers.SignRanges ranges, SignMode mode, BoardSize size,
            float near, float far, string what)
        {
            Check(At(ranges, near - .1f, mode, size) == SignLogicHelpers.SignDetail.Content, "content inside " + what);
            if (far - near > .2f)
                Check(At(ranges, near + .1f, mode, size) == SignLogicHelpers.SignDetail.Model, "model past content " + what);
            Check(At(ranges, far - .1f, mode, size) != SignLogicHelpers.SignDetail.Hidden, "visible inside " + what);
            Check(At(ranges, far + .1f, mode, size) == SignLogicHelpers.SignDetail.Hidden, "hidden past model " + what);
        }

        private static SignLogicHelpers.SignDetail At(in SignLogicHelpers.SignRanges ranges, float d, SignMode mode, BoardSize size)
            => ranges.Detail(d * d, mode, size);

        public static void Scheduler()
        {
            var ranges = new SignLogicHelpers.SignRanges(240f, 150);
            float global = SignLogicHelpers.GetActiveLogicRangeMeters(SignLogicHelpers.ScreenRangeMeters(240f, 150));
            SignLogicHelpers.SignScheduleCandidate Board(int index, float metres, BoardSize size, bool cached = false, float due = 0f)
                => new SignLogicHelpers.SignScheduleCandidate
                {
                    Index = index, DistanceSq = metres * metres, HasCache = cached, NextRefreshTime = due,
                    RangeSq = ranges.LogicRangeSq(Info, size)
                };
            var selected = new List<int>();
            void Select(int budget, params SignLogicHelpers.SignScheduleCandidate[] boards)
                => SignLogicHelpers.SelectSignsForFrameRefresh(boards, global, 10f, budget, selected);

            Select(8, Board(0, 700, BoardSize.XXL), Board(1, 250, BoardSize.Small));
            Check(selected.SequenceEqual(new[] { 0 }), "XXL at 700 m refreshes, small at 250 m does not");
            Select(8, Board(0, 700, BoardSize.XXL, true, 1f), Board(1, 250, BoardSize.Small, true, 1f));
            Check(selected.SequenceEqual(new[] { 0 }), "due boards use their own range");

            Select(2, Board(0, 700, BoardSize.XXL), Board(1, 100, BoardSize.Medium), Board(2, 150, BoardSize.Small));
            Check(selected.SequenceEqual(new[] { 1, 2 }), "cold boards nearest first within the budget");
            Select(2, Board(0, 700, BoardSize.XXL, true, 1f), Board(1, 100, BoardSize.Medium, true, 1f),
                Board(2, 150, BoardSize.Small, true, 2f));
            Check(selected.SequenceEqual(new[] { 1, 0 }), "most overdue then nearest");

            // A candidate without its own range keeps the caller's range.
            var plain = Board(0, global - 1f, BoardSize.Medium);
            plain.RangeSq = 0f;
            var outside = Board(1, global + 1f, BoardSize.Medium);
            outside.RangeSq = 0f;
            Select(8, plain, outside);
            Check(selected.SequenceEqual(new[] { 0 }), "global range fallback");
        }

        public static void Fonts()
        {
            string system = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            bool Has(params string[] files) => files.Any(f => File.Exists(Path.Combine(system, f)));
            string dir = Path.Combine(Path.GetTempPath(), "DBRange_" + Guid.NewGuid().ToString("N"));
            try
            {
                using (var fonts = new FontAssetManager(dir))
                {
                    fonts.Initialize();
                    const int missing = 0x10FFFD;
                    var notdef = fonts.GetGlyph("Default", missing, 32);
                    int attempts = fonts.FallbackLoadAttempts;
                    for (int i = 0; i < 20; i++)
                    {
                        fonts.GetGlyph("Default", missing, 32 + i % 3);
                        fonts.GetGlyph("Default", missing - 1, 32);
                    }
                    fonts.RefreshCustomFonts();
                    fonts.GetGlyph("Default", missing, 40);
                    Check(fonts.FallbackLoadAttempts == attempts, "missing codepoint reopened fonts");

                    void Draws(int codepoint, string name)
                    {
                        var glyph = fonts.GetGlyph("Default", codepoint, 32);
                        Check(glyph?.AlphaBitmap != null, name + " has no bitmap");
                        Check(notdef?.AlphaBitmap == null || !glyph.AlphaBitmap.SequenceEqual(notdef.AlphaBitmap),
                            name + " drew the missing-glyph box");
                    }
                    if (Has("malgunbd.ttf", "malgun.ttf")) Draws(0xD55C, "Hangul");
                    if (Has("segoeuib.ttf", "arial.ttf"))
                    {
                        Draws(0x0416, "Cyrillic");
                        Draws(0x0142, "Polish");
                    }
                    if (Has("msyhbd.ttc", "msyh.ttc", "YuGothB.ttc", "meiryob.ttc", "msgothic.ttc"))
                        Draws(0x3042, "Kana");
                    Check(fonts.FallbackLoadAttempts == attempts, "script glyphs reopened fonts");
                }
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
