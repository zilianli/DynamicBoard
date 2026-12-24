using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DynamicBoard.Components;
using DynamicBoard.Core;
using DynamicBoard.Rendering;
using UnityEngine;

namespace DynamicBoard
{
    internal static class PidsTests
    {
        private static void Assert(bool ok, string message) { if (!ok) throw new Exception(message); }

        internal static List<TransitLineDisplayRow> Rows(int count)
        {
            TransitLineDisplayRow Row(int id, string line, int rgb, string from, string to, string prev, string next, int wait,
                TransitVehicleStatus s, SupportedTransportMask t = SupportedTransportMask.Subway) => new TransitLineDisplayRow
            {
                Transport = t, RouteEntityIndex = id, RouteEntityVersion = 1, LineNumber = line, LegStart = 0,
                LineColor = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255),
                OriginDestination = from + " → " + to, PortraitDest = to, Passed = prev, Origin = from, Upcoming = next, PortraitNext = next,
                PortraitWait = wait.ToString(), Status = s, StatusText = DynamicTextureBaker.GetDefaultStatusText(s)
            };
            return new List<TransitLineDisplayRow>
            {
                Row(1, "M2", 0x0066CC, "Riverside", "Airport", "Old Town", "Science Park", 35, TransitVehicleStatus.Boarding),
                Row(2, "R14", 0xE4002B, "Central Station", "Marseille St-Charles", "Lyon", "Valence", 8, TransitVehicleStatus.Arriving, SupportedTransportMask.Train),
                Row(3, "M2", 0x0066CC, "Airport", "Riverside", "Science Park", "Old Town", 120, TransitVehicleStatus.EnRoute),
                Row(4, "T3", 0xF48120, "Harbour", "University（环线）", "Museum", "City Hall", 0, TransitVehicleStatus.EnRoute, SupportedTransportMask.Tram),
                Row(5, "B21", 0x16A34A, "West End", "浦东国际机场", "上海科技馆", "世纪公园", 15, TransitVehicleStatus.Departed, SupportedTransportMask.Bus),
                Row(6, "M4", 0x7C3AED, "North Gate", "Industrial Estate Terminal East", "Quay", "Bridge", 60, TransitVehicleStatus.NoService),
            }.Take(count).ToList();
        }

        public static void Faces()
        {
            string output = Environment.GetEnvironmentVariable("DB_TEST_IMAGES");
            string dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            var presets = new SignPresetManager(dir);
            presets.Initialize();
            using (var fonts = new FontAssetManager(dir))
            {
                fonts.Initialize();
                var baker = new DynamicTextureBaker(fonts, null) { GameTime = new DateTime(2026, 12, 1, 14, 28, 0) };
                Color32[] frame = null; int width = 0, height = 0;
                baker.PixelSink = (p, w, h) => { frame = (Color32[])p.Clone(); width = w; height = h; };
                void Export(string name)
                {
                    if (string.IsNullOrEmpty(output)) return;
                    Directory.CreateDirectory(output);
                    using (var bmp = new System.Drawing.Bitmap(width, height))
                    {
                        for (int y = 0; y < height; y++)
                            for (int x = 0; x < width; x++)
                            { var c = frame[(height - 1 - y) * width + x]; bmp.SetPixel(x, y, System.Drawing.Color.FromArgb(c.r, c.g, c.b)); }
                        bmp.Save(Path.Combine(output, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                var national = presets.Presets.Where(p => p.IsBuiltIn && SignLogicHelpers.IsPids(p.Style.LayoutPreset)).ToList();
                Assert(national.Count == 12, "four national designs in three variants");
                var ids = new Dictionary<string, string> { ["国铁"] = "cn", ["德国"] = "de", ["法国"] = "fr", ["意大利"] = "it" };
                foreach (var preset in national)
                    foreach (var size in new[] { BoardSize.Small, BoardSize.Medium, BoardSize.Large, BoardSize.Totem })
                        foreach (int count in new[] { 0, 1, 2, 6 })
                        {
                            var style = SignPresetManager.DeserializeStyle(SignPresetManager.SerializeStyle(preset.Style));
                            Assert(style.LayoutPreset == preset.Style.LayoutPreset && style.TextFlags == preset.Style.TextFlags, "preset round trip");
                            string id = "pids-" + ids[preset.Name.Substring(0, preset.Name.IndexOf(' '))] +
                                (preset.Name.EndsWith("站台") ? "-platform" : preset.Name.EndsWith("自动") ? "-auto" : "-hall") + "-" + size + "-" + count;
                            baker.BakeInfoBoard("Century Avenue", Rows(count), true, size, style);
                            var first = frame;
                            Assert(first.All(c => c.a == 255), "opaque face " + id);
                            Assert(first.Distinct().Count() > 20, "blank face " + id);
                            baker.BakeInfoBoard("Century Avenue", Rows(count), true, size, style);
                            Assert(first.SequenceEqual(frame), "stable face " + id);
                            if (!id.Contains("auto")) Export(id);
                        }

                // Every language, both faces. Text must change with the language and never throw.
                foreach (var preset in national.Where(p => !p.Name.EndsWith("自动")))
                {
                    var seen = new HashSet<string>();
                    for (int lang = 1; lang <= BoardText.LanguageCount; lang++)
                    {
                        var style = preset.Style;
                        style.TextFlags = BoardText.PackFlags(0, lang);
                        baker.BakeInfoBoard("Century Avenue", Rows(6), true, BoardSize.Large, style);
                        long hash = 17; foreach (var c in frame) hash = hash * 31 + (c.r << 16 | c.g << 8 | c.b);
                        seen.Add(hash.ToString());
                        if (preset.Name.StartsWith("国铁")) Export("lang-" + (preset.Name.EndsWith("站台") ? "platform-" : "hall-") + (BoardLanguage)lang);
                    }
                    Assert(seen.Count == BoardText.LanguageCount, "each language draws its own text: " + preset.Name + " " + seen.Count);
                }

                // Layout fallback, side ads without a picture and rounded corners.
                var bare = national[0].Style;
                bare.PanelLayout = default;
                baker.BakeInfoBoard("Century Avenue", Rows(3), true, BoardSize.Medium, bare, roundedCorners: true);
                Assert(baker.PageCount == 1, "default zones");
                var watch = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 40; i++) baker.BakeInfoBoard("Century Avenue", Rows(6), true, BoardSize.Large, national[1].Style);
                double pids = watch.Elapsed.TotalMilliseconds / 40;
                var plain = national[1].Style; plain.LayoutPreset = InfoBoardLayoutPreset.DynamicQueue;
                baker.BakeInfoBoard("Century Avenue", Rows(6), true, BoardSize.Large, plain);
                watch.Restart();
                for (int i = 0; i < 40; i++) baker.BakeInfoBoard("Century Avenue", Rows(6), true, BoardSize.Large, plain);
                Console.WriteLine($"  bake 1024x512: pids {pids:0.00} ms, live queue {watch.Elapsed.TotalMilliseconds / 40:0.00} ms");
            }
        }

        public static void Text()
        {
            foreach (var entry in BoardText.Entries)
            {
                Assert(entry.Value.Length == BoardText.LanguageCount - 1 && entry.Value.All(v => !string.IsNullOrWhiteSpace(v)), "columns " + entry.Key);
                Assert(entry.Value.All(v => (v.IndexOf('|') >= 0) == (entry.Key.IndexOf('|') >= 0)), "poster separator " + entry.Key);
            }
            foreach (TransitVehicleStatus s in Enum.GetValues(typeof(TransitVehicleStatus)))
                foreach (string key in new[] { DynamicTextureBaker.GetDefaultStatusText(s), SignLogicHelpers.PortraitState(s) })
                    Assert(BoardText.Get(key, BoardLanguage.German) != key, "untranslated " + key);
            Assert(BoardText.Get("My stop", BoardLanguage.German) == "My stop", "player text stays");
            Assert(BoardText.Route("A → B（环线）", BoardLanguage.French) == "A → B (boucle)" &&
                BoardText.Route("开往 B", BoardLanguage.English) == "To B" &&
                BoardText.Route("环线 · 经 A 往 B", BoardLanguage.English) == "loop · via A → B" &&
                BoardText.Route("公交线路", BoardLanguage.English) == "Bus Line" &&
                BoardText.Route("公交 B1", BoardLanguage.Russian) == "Автобус B1" &&
                BoardText.Route("开往 B", BoardLanguage.ChineseSimplified) == "开往 B", "route words");
            foreach (var pair in new Dictionary<string, BoardLanguage> { ["zh-HANS"] = BoardLanguage.ChineseSimplified,
                ["zh-HANT"] = BoardLanguage.ChineseTraditional, ["pt-BR"] = BoardLanguage.Portuguese, ["en-US"] = BoardLanguage.English,
                ["ko-KR"] = BoardLanguage.Korean, ["xx"] = BoardLanguage.English })
                Assert(BoardText.FromLocale(pair.Key) == pair.Value, "locale " + pair.Key);

            // Language shares the typography byte: old values are unchanged and bad ones follow the game.
            for (int flags = 0; flags < 4; flags++)
            {
                Assert(BoardText.NormalizeFlags(flags) == flags && BoardText.Resolve(flags) == BoardText.GameLanguage, "old flags");
                for (int lang = 0; lang <= 15; lang++)
                {
                    byte packed = BoardText.NormalizeFlags(flags | lang << 2);
                    Assert((packed & 3) == flags && packed >> 2 == (lang > 12 ? 0 : lang), "packed flags");
                }
            }
            Assert(SignLogicHelpers.WaitingStep(9) == 9 && SignLogicHelpers.WaitingStep(37) == 35 &&
                SignLogicHelpers.WaitingStep(128) == 120 && SignLogicHelpers.WaitingStep(-1) == -1, "waiting steps");
        }
    }
}
