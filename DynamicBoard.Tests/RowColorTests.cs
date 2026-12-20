using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Colossal.Serialization.Entities;
using DynamicBoard.Components;
using DynamicBoard.Core;
using DynamicBoard.Rendering;
using UnityEngine;

namespace DynamicBoard.Tests
{
    internal static partial class Program
    {
        private static SignStyleData StripedStyle()
        {
            var style = SignStyleData.CreateInfoBoardMinimalistDefault();
            style.AlternateRows = 1;
            style.OddRowColor = new Color32(14, 38, 63, 255);
            style.EvenRowColor = new Color32(36, 69, 96, 255);
            return style;
        }

        private static void TestRowColorPersistence()
        {
            var fields = new Queue<object>();
            var writer = (IWriter)new SignStream(typeof(IWriter), fields).GetTransparentProxy();
            var reader = (IReader)new SignStream(typeof(IReader), fields).GetTransparentProxy();
            var legacy = SignStyleData.CreateInfoBoardMinimalistDefault();
            var style = StripedStyle();
            Assert(!legacy.RowBackground(0).Equals(legacy.RowBackground(1)), "Automatic pair must differ");
            legacy.Serialize(writer);
            style.Serialize(writer);
            var hidden = style;
            hidden.AlternateRows = 0;
            hidden.Serialize(writer);
            legacy.Serialize(writer);
            Assert((int)fields.Peek()==7, "No new data for unchanged boards");
            var read = style;
            read.Deserialize(reader);
            Assert(read.AlternateRows==0 && read.OddRowColor.a==0 && read.EvenRowColor.a==0 && (int)fields.Peek()==8,
                "v7 must clear new fields without consuming the next record");
            read.Deserialize(reader);
            Assert(read.AlternateRows==1 && read.RowBackground(0).Equals(style.OddRowColor) &&
                read.RowBackground(1).Equals(style.EvenRowColor), "v8 custom pair");
            read.Deserialize(reader);
            Assert(read.AlternateRows==0 && read.EvenRowColor.Equals(style.EvenRowColor), "Disabled colors retained");
            read.Deserialize(reader);
            Assert(fields.Count==0 && read.EvenRowColor.a==0, "v7 after v8");
            var preset = SignPresetManager.DeserializeStyle(SignPresetManager.SerializeStyle(style));
            Assert(preset.AlternateRows==1 && preset.OddRowColor.Equals(style.OddRowColor) &&
                preset.EvenRowColor.Equals(style.EvenRowColor), "Preset pair");
            var bad = SignPresetManager.DeserializeStyle("AlternateRows=5\nOddRowColor=#12\nEvenRowColor=******");
            Assert(bad.AlternateRows==0 && bad.OddRowColor.a==0 && bad.EvenRowColor.a==0, "Invalid preset");
            InfoBoardScreenShareKey Key(SignStyleData s) =>
                InfoBoardScreenShareKey.Create(BoardSize.Large,false,0,1,true,"Station","",3,9,in s);
            Assert(Key(hidden).Equals(Key(legacy)) && !Key(hidden).Equals(Key(style)), "Only active colors split caches");
            Assert(StreetSignGlobalVisualKey.FromStyle(in legacy).Equals(StreetSignGlobalVisualKey.FromStyle(in style)),
                "Street cache should ignore row colors");
            var other=style;
            other.OddRowColor.r++;
            Assert(!Key(other).Equals(Key(style)), "Odd swatch must invalidate screen");
            other=style;
            other.EvenRowColor.r++;
            Assert(!Key(other).Equals(Key(style)), "Even swatch must invalidate screen");
        }

        private static void TestRowColorPixels()
        {
            using (var fonts = new FontAssetManager(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))))
            {
                fonts.Initialize();
                var baker = new DynamicTextureBaker(fonts,null);
                var rows = new List<TransitLineDisplayRow> {
                    new TransitLineDisplayRow {LineNumber="R2", LineColor=new Color32(255,178,30,255), OriginDestination="西站 → 机场", Status=TransitVehicleStatus.Boarding},
                    new TransitLineDisplayRow {LineNumber="B5", LineColor=new Color32(49,203,241,255), OriginDestination="南门 → 滨海公园", Status=TransitVehicleStatus.Arriving},
                    new TransitLineDisplayRow {LineNumber="M1", LineColor=new Color32(61,212,139,255), OriginDestination="大学城 → 北站", Status=TransitVehicleStatus.EnRoute},
                    new TransitLineDisplayRow {LineNumber="T3", LineColor=new Color32(212,135,255,255), OriginDestination="市中心 → 图书馆", Status=TransitVehicleStatus.EnRoute}
                };
                Color32[] frame=null;
                int width=0,height=0;
                baker.PixelSink=(pixels,w,h)=>{frame=(Color32[])pixels.Clone();width=w;height=h;};
                var style=StripedStyle();
                style.HeaderSubtitle=default;
                style.ScrollNoticeText="请依次排队候车";
                style.FixedRowCount=1;
                style.EnableScrollZone=1;
                const string hall="H:0,0,20,4;0,4,20,14;0,18,20,2;-";
                foreach (var layout in new[]{"",hall})
                foreach (var size in new[]{BoardSize.Large,BoardSize.Totem})
                foreach (var preset in new[]{InfoBoardLayoutPreset.SplitHeader,InfoBoardLayoutPreset.MinimalCard,
                    InfoBoardLayoutPreset.DynamicQueue,InfoBoardLayoutPreset.RouteStrip})
                {
                    style.PanelLayout=layout;
                    style.LayoutPreset=preset;
                    baker.BakeInfoBoard("中央站",rows,true,size,style);
                    int count=baker.LastRowPlan.VisibleRows.Count;
                    var bands=new List<int>();
                    // Count contiguous bands of exact swatch pixels, ignoring text, gutters and separators.
                    for(int y=0;y<height;y++)
                    {
                        int odd=0,even=0;
                        for(int x=0;x<width;x+=8)
                        {
                            var pixel=frame[(height-1-y)*width+x];
                            if (pixel.Equals(style.OddRowColor)) odd++;
                            if (pixel.Equals(style.EvenRowColor)) even++;
                        }
                        int band=odd>width/32 ? 1 : even>width/32 ? 2 : 0;
                        if (band>0 && (bands.Count==0 || bands.Last()!=band)) bands.Add(band);
                    }
                    Assert(count>=2 && bands.SequenceEqual(Enumerable.Range(0,count).Select(i=>1+i%2)),
                        $"Visible stripes {size}/{preset}/{layout}: {string.Join(",",bands)} for {count} rows");
                    if (size==BoardSize.Large && layout==hall && preset==InfoBoardLayoutPreset.DynamicQueue)
                    {
                        string output=Environment.GetEnvironmentVariable("DB_TEST_ROW_IMAGES");
                        if (!string.IsNullOrEmpty(output))
                        using (var bmp=new System.Drawing.Bitmap(width,height))
                        {
                            for(int y=0;y<height;y++)
                            for(int x=0;x<width;x++)
                            {
                                var c=frame[(height-1-y)*width+x];
                                bmp.SetPixel(x,y,System.Drawing.Color.FromArgb(c.a,c.r,c.g,c.b));
                            }
                            bmp.Save(Path.Combine(output,"rows.png"),System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                }
                style.LayoutPreset=InfoBoardLayoutPreset.DynamicQueue;
                style.EvenRowColor=new Color32(249,251,254,255);
                baker.BakeInfoBoard("中央站",rows,true,BoardSize.Large,style);
                Assert(frame.Contains(SignLogicHelpers.QueueInk(TransitVehicleStatus.Arriving,style.EvenRowColor)) &&
                    frame.Contains(SignLogicHelpers.QueueInk(TransitVehicleStatus.Boarding,style.OddRowColor)),
                    "Dark and light backgrounds require separate queue inks");
                foreach (int n in new[]{0,1})
                {
                    var subset=rows.Take(n).ToList();
                    style.AlternateRows=0;
                    baker.BakeInfoBoard("中央站",subset,true,BoardSize.Large,style);
                    var before=frame;
                    style.AlternateRows=1;
                    baker.BakeInfoBoard("中央站",subset,true,BoardSize.Large,style);
                    Assert(before.SequenceEqual(frame),"No alternating background for empty and single service boards");
                }
            }
        }
    }
}
