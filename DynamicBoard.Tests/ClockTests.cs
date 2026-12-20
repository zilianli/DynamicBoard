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
        private static void TestBoardClock()
        {
            var fields = new Queue<object>();
            var writer = (IWriter)new SignStream(typeof(IWriter), fields).GetTransparentProxy();
            var reader = (IReader)new SignStream(typeof(IReader), fields).GetTransparentProxy();
            var style = StripedStyle();
            var old = style;
            style.SetClock(1 | 32<<3 | 2<<9 | 100<<11);
            style.ClockColor = new Color32(250,194,2,255);
            style.Serialize(writer);
            old.Serialize(writer);
            Assert((int)fields.Peek()==9, "Clock version");
            var copy = old;
            copy.Deserialize(reader);
            Assert(style.ClockOptions!=0 && copy.ClockOptions==style.ClockOptions &&
                copy.ClockColor.Equals(style.ClockColor) && copy.AlternateRows==1,"Clock with stripes");
            copy.Deserialize(reader);
            Assert(fields.Count==0 && copy.ClockOptions==0 && copy.ClockColor.a==0,"Legacy board reset");
            copy=SignPresetManager.DeserializeStyle(SignPresetManager.SerializeStyle(style));
            Assert(copy.ClockOptions==style.ClockOptions && copy.ClockColor.Equals(style.ClockColor),"Clock preset");
            copy.SetClock(-1);
            Assert(copy.ClockMode==0,"Invalid clock");
            var time=new DateTime(2026,3,1,23,59,1);
            Assert(DynamicTextureBaker.ClockText(time,2)=="23:59" &&
                DynamicTextureBaker.ClockText(time,3)=="2026-03","Time and date format");
            Assert(DynamicTextureBaker.BoardDate(new DateTime(2026,1,3,19,59,0),2.83f/12f)==new DateTime(2026,3,1,19,59,0),
                "12-day game year must match the HUD month");
            var daily=new DynamicTextureBaker.ClockTile {Mode=3};
            Assert(daily.Key(time)==daily.Key(time.AddMinutes(-1)) && daily.Key(time)!=daily.Key(time.AddMinutes(1)), "Date-only invalidation");
            using (var fonts=new FontAssetManager(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"))))
            {
                fonts.Initialize();
                var baker=new DynamicTextureBaker(fonts,null);
                var rows=new List<TransitLineDisplayRow>();
                Color32[] frame=null;
                int width=0;
                baker.PixelSink=(pixels,w,h)=>{frame=(Color32[])pixels.Clone();width=w;};
                foreach (var size in new[]{BoardSize.Large,BoardSize.Totem})
                foreach (var layout in new[]{"","H:0,0,20,4;0,4,20,14;0,18,20,2;-"})
                foreach (int y in new[]{0,101})
                {
                    style.PanelLayout=layout;
                    style.SetClock((style.ClockOptions & ((1<<18)-1)) | y<<18);
                    baker.GameTime=time;
                    baker.BakeInfoBoard("Central",rows,true,size,style);
                    var tile=baker.LastClock;
                    Assert(tile.Mode==(size==BoardSize.Totem?2:4) && tile.Stamp==tile.Key(time.AddSeconds(30)), "Auto mode and minute stamp "+size+layout);
                    var initial=(Color32[])frame.Clone();
                    baker.GameTime=time.AddMinutes(1);
                    baker.PaintClock(ref tile,style,frame,width);
                    var partial=frame;
                    Assert(!initial.SequenceEqual(partial),"Clock changed at midnight");
                    baker.BakeInfoBoard("Central",rows,true,size,style);
                    Assert(partial.SequenceEqual(frame),"Partial and full clock match");
                }
            }
        }
    }
}
