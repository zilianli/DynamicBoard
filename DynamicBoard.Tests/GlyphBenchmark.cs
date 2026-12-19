using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using DynamicBoard.Components;
using DynamicBoard.Rendering;
using UnityEngine;

namespace DynamicBoard.Tests
{
    // CPU-only measurements. Keep the hash and sample collection outside timed loops.
    internal static class GlyphBenchmark
    {
        internal static int Run()
        {
            string path = Path.Combine(Path.GetTempPath(), "DB213_" + Guid.NewGuid().ToString("N"));
            using (var fonts = new FontAssetManager(path))
            {
                fonts.Initialize();
                var baker = new DynamicTextureBaker(fonts, null);
                Color32[] image = null;
                baker.PixelSink = (p, w, h) => image = p;
                var style = SignStyleData.CreateInfoBoardMinimalistDefault();
                style.LayoutPreset = InfoBoardLayoutPreset.DynamicQueue;
                style.EnableScrollZone = 1;
                var rows = new List<TransitLineDisplayRow>();
                string[] ids = { "R1", "R1", "M1", "B2", "T1", "B4", "B1", "M1" };
                for (int i = 0; i < ids.Length; i++)
                {
                    var status = i < 2 ? TransitVehicleStatus.Boarding :
                        i < 4 ? TransitVehicleStatus.Arriving : TransitVehicleStatus.EnRoute;
                    rows.Add(new TransitLineDisplayRow {
                        LineNumber = ids[i], RouteEntityIndex = i+1, RouteEntityVersion = 1,
                        LineColor = new Color32((byte)(30*i), 152, 210, 255), Status = status,
                        StatusText = DynamicTextureBaker.GetDefaultStatusText(status),
                        OriginDestination = "综合客运火车站 → 沃本中央站 #" + (i+1),
                        Passed = "北广场", Upcoming = "新城大道",
                        PortraitStatus = Core.SignLogicHelpers.PortraitState(status),
                        PortraitDest = "沃本中央站 #" + (i+1), PortraitNext = "新城大道",
                        PortraitWait = (i*13).ToString()
                    });
                }
                if (fonts.GetGlyph("Default", '站', 30)?.AlphaBitmap == null)
                    throw new InvalidOperationException("Benchmark needs a CJK font");
                foreach (BoardSize size in Enum.GetValues(typeof(BoardSize)))
                {
                    void Bake() => baker.BakeInfoBoard("综合客运火车站", rows, true, size, style);
                    for (int i=0; i<10; i++) Bake();
                    var bytes = new byte[image.Length*4];
                    for (int i=0; i<image.Length; i++)
                    {
                        var p = image[i];
                        bytes[4*i]=p.r; bytes[4*i+1]=p.g; bytes[4*i+2]=p.b; bytes[4*i+3]=p.a;
                    }
                    string hash;
                    using (var sha = SHA256.Create())
                        hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
                    double[] samples = new double[15];
                    var sw = new Stopwatch();
                    for (int j=0; j<samples.Length; j++)
                    {
                        sw.Restart();
                        for (int i=0; i<12; i++) Bake();
                        sw.Stop();
                        samples[j] = sw.Elapsed.TotalMilliseconds / 12;
                    }
                    Array.Sort(samples);
                    Console.WriteLine(FormattableString.Invariant($"{size},{hash},{samples[7]:F5},{samples[14]:F5}"));
                }
            }
            if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
                Directory.Delete(path);
            return 0;
        }
    }
}
