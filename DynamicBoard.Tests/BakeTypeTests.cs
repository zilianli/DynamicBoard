using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DynamicBoard.Components;
using DynamicBoard.Rendering;
using UnityEngine;

namespace DynamicBoard.Tests
{
    internal static partial class Program
    {
        private static void TestBakeType()
        {
            string dir = Path.Combine(Path.GetTempPath(), "DBType_" + Guid.NewGuid().ToString("N"));
            using (var fonts = new FontAssetManager(dir))
            {
                fonts.Initialize();
                var baker = new DynamicTextureBaker(fonts, null);
                Color32[] frame = null;
                int width = 0;
                baker.PixelSink = (p, w, h) => { frame = (Color32[])p.Clone(); width = w; };
                var style = SignStyleData.CreateInfoBoardMinimalistDefault();
                style.LayoutPreset = InfoBoardLayoutPreset.DynamicQueue;
                style.PanelLayout = "H:0,0,20,4;0,4,20,14;0,18,20,2;-";
                style.ScrollNoticeText = default;
                style.HeaderSubtitle = default;
                var rows = new List<TransitLineDisplayRow> {
                    new TransitLineDisplayRow { LineNumber = "M1", OriginDestination = "西站 → 东站",
                        PortraitNext = "人民公园", Status = TransitVehicleStatus.Arriving, Passed = "西站" }
                };
                Color32[] Bake(BoardSize size = BoardSize.Large)
                {
                    baker.BakeInfoBoard("中央站", rows, true, size, style);
                    return frame;
                }
                var normal = Bake();
                foreach (var size in new[] { BoardSize.XL, BoardSize.XXL })
                    Assert(normal.SequenceEqual(Bake(size)) && width == 1024 && frame.Length == 1024 * 512,
                        $"{size} must reproduce L pixels without a larger texture");
                style.TextScale = 100;
                Assert(normal.SequenceEqual(Bake()), "Default scale is not 100%");
                style.TextFlags = 1;
                var bold = Bake();
                style.TextFlags = 2;
                var italic = Bake();
                Assert(!normal.SequenceEqual(bold) && !normal.SequenceEqual(italic) && !bold.SequenceEqual(italic),
                    "Bold and italic must change baked glyphs independently");
                style.TextFlags = 0;
                Assert(normal.SequenceEqual(Bake()), "Shared font cache retained styled glyphs");
                style.TextScale = 70;
                var small = Bake();
                style.TextScale = 150;
                Assert(!small.SequenceEqual(Bake()), "Font scale ignored");
                style.TextScale = 100;
                style.TextAlign = 1;
                var left = Bake();
                style.TextAlign = 2;
                var center = Bake();
                style.TextAlign = 3;
                var right = Bake();
                Assert(!left.SequenceEqual(center) && !right.SequenceEqual(center) && !left.SequenceEqual(right),
                    "Alignment did not reposition text");

                var source = rows[0];
                source.HasCustomOverride = true;
                source.OriginDestination = "机场直达";
                foreach (string layout in new[] { style.PanelLayout.ToString(), "P:0,0,20,4;0,4,20,14;0,18,20,2;-", "" })
                {
                    style.PanelLayout = layout;
                    foreach (var boardSize in new[] { BoardSize.Small, BoardSize.Medium, BoardSize.Large })
                    {
                        rows[0] = source;
                        var original = Bake(boardSize);
                        var other = source;
                        other.PortraitNext = "图书馆";
                        rows[0] = other;
                        Assert(original.SequenceEqual(Bake(boardSize)) == (boardSize == BoardSize.Small),
                            "Next stop width rule failed for " + boardSize + " / " + layout);
                        other.OriginDestination = "机场快线";
                        var prior = frame;
                        rows[0] = other;
                        Assert(!prior.SequenceEqual(Bake(boardSize)), "Custom title lost on " + boardSize + " / " + layout);
                    }
                }
                style.TextAlign = 1;
                baker.BakeFingerpostArm("Park", "75 m", true, style, default);
                var streetLeft = frame;
                style.TextAlign = 3;
                baker.BakeFingerpostArm("Park", "75 m", true, style, default);
                Assert(!streetLeft.SequenceEqual(frame), "Street alignment ignored");

                source.OriginDestination = new string('W', 80);
                rows[0] = source;
                var bands = new DynamicTextureBaker.MotionBands();
                style.TextFlags = 3;
                style.OverflowMode = 1;
                baker.BakeInfoBoard("中央站", rows, true, BoardSize.Medium, style, bands: bands);
                var partial = frame;
                int stride = width;
                Assert(bands.Count > 0, "Expected an overflowing styled row");
                // Rendering another board before the next animation frame must not change its font.
                baker.BakeFingerpostArm("Park", "75 m", true, SignStyleData.CreateInfoBoardMinimalistDefault(), default);
                Assert(baker.AdvanceBands(bands, 4, (x, y, w, h, data) =>
                {
                    for (int i = 0; i < h; i++) Array.Copy(data, i*w, partial, (y+i)*stride+x, w);
                }), "Styled ticker did not move");
                baker.BakeInfoBoard("中央站", rows, true, BoardSize.Medium, style, pageTime: 4);
                Assert(frame.SequenceEqual(partial), "Partial redraw lost the ticker's typography");
                style.OverflowMode = 2;
                baker.BakeInfoBoard("中央站", rows, true, BoardSize.Medium, style, bands: bands);
                Assert(!baker.HasMarquee && bands.Count == 0, "Static overflow created a scrolling band");
                bands.Release();
            }
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
