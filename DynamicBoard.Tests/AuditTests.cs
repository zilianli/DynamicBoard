using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Colossal.Serialization.Entities;
using DynamicBoard.Components;
using DynamicBoard.Core;
using DynamicBoard.Rendering;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using Entity = Unity.Entities.Entity;

namespace DynamicBoard.Tests
{
    internal static partial class Program
    {
        private static T AuditLoad<T>(T value) where T : struct, ISerializable
        {
            var fields = new Queue<object>();
            value.Serialize((IWriter)new SignStream(typeof(IWriter), fields).GetTransparentProxy());
            var copy = default(T);
            copy.Deserialize((IReader)new SignStream(typeof(IReader), fields).GetTransparentProxy());
            Assert(fields.Count == 0, "Stream alignment " + typeof(T).Name);
            return copy;
        }

        private static void TestAuditBackgroundNames()
        {
            var store = new PngBackgroundManager();
            var cache = (Dictionary<string, CachedPngImage>)typeof(PngBackgroundManager).GetField("m_Cache",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(store);
            foreach (string bad in new[] { "..\\..\\x.png", "../x.png", "C:\\x.png", "C:x.png", "\\\\host\\share\\x.png",
                "//host/share/x.png", "a\u0001.png", "a\n.png", "a*.png", "a?.png", "a|.png", "a<.png", "a>.png", "a\".png", "x.jpg" })
            {
                Assert(SignLogicHelpers.SafeAd(bad) == "" && SignLogicHelpers.SafeBackgroundName(bad) == "", "reject " + bad);
                var style = SignStyleData.CreateInfoBoardMinimalistDefault();
                style.BackgroundPngName = new FixedString128Bytes(bad);
                Assert(AuditLoad(style).BackgroundPngName.Length == 0, "save " + bad);
                if (bad.IndexOf('\n') < 0)
                    Assert(SignPresetManager.DeserializeStyle("BackgroundPngName=" + bad).BackgroundPngName.Length == 0, "preset " + bad);
                // Rejected before the cache and therefore before any disk access.
                cache[bad] = new CachedPngImage();
                Assert(store.GetOrLoad(bad) == null, "load " + bad);
            }
            const string good = "站台 广告.PNG";
            var kept = SignStyleData.CreateInfoBoardMinimalistDefault();
            kept.BackgroundPngName = new FixedString128Bytes(good);
            Assert(AuditLoad(kept).BackgroundPngName.ToString() == good, "save keeps name");
            Assert(SignPresetManager.DeserializeStyle("BackgroundPngName=" + good).BackgroundPngName.ToString() == good, "preset keeps name");
            cache[good] = new CachedPngImage();
            Assert(store.GetOrLoad(good) == cache[good], "cache keeps name");
            Assert(SignLogicHelpers.SafeBackgroundName("") == "" && SignLogicHelpers.SafeBackgroundName(null) == "", "empty");
        }

        private static void TestAuditDownscale()
        {
            int w = 2047, h = 3000;
            var small = new Color32[w * h];
            Assert(ReferenceEquals(SignLogicHelpers.DownscaleBackground(small, ref w, ref h), small) && w == 2047 && h == 3000,
                "below threshold untouched");

            w = 2049; h = 2051;
            var src = new Color32[w * h];
            // First block: one opaque red and three transparent green pixels.
            src[0] = new Color32(255, 0, 0, 255);
            src[1] = src[w] = src[w + 1] = new Color32(0, 255, 0, 0);
            // Second block: alpha-weighted colour.
            src[2] = new Color32(200, 0, 0, 255);
            src[3] = new Color32(0, 0, 200, 85);
            src[w + 2] = src[w + 3] = default;
            var result = SignLogicHelpers.DownscaleBackground(src, ref w, ref h);
            Assert(w == 1024 && h == 1025 && result.Length == w * h, "dimensions");
            Assert(result[0].Equals(new Color32(255, 0, 0, 64)), "no transparent bleed " + result[0]);
            Assert(result[1].Equals(new Color32(150, 0, 50, 85)), "alpha weighting " + result[1]);
        }

        private static void TestAuditNormalisation()
        {
            var sign = DynamicSignData.CreateInfoBoardDefault(BoardSize.XXL, MountType.Suspended);
            sign.NormalOffset = 1.5f; sign.ElevationOffset = -12f; sign.ManualYaw = 400f;
            sign.SurfaceNormal = new float3(1, 0, 0); sign.RoadCurvePosition = .25f;
            var copy = AuditLoad(sign);
            Assert(copy.Mode == sign.Mode && copy.Size == sign.Size && copy.Mount == sign.Mount &&
                copy.NormalOffset == 1.5f && copy.ElevationOffset == -12f && copy.ManualYaw == 400f &&
                copy.SurfaceNormal.Equals(sign.SurfaceNormal) && copy.RoadCurvePosition == .25f, "valid sign");
            sign.Mode = (SignMode)9; sign.Size = (BoardSize)9; sign.Mount = (MountType)9;
            sign.NormalOffset = float.NaN; sign.ElevationOffset = float.PositiveInfinity; sign.ManualYaw = float.NegativeInfinity;
            sign.SurfaceNormal = new float3(0, float.NaN, 0); sign.RoadCurvePosition = float.NaN;
            copy = AuditLoad(sign);
            Assert(copy.Mode == SignMode.TransitInfoBoard && copy.Size == BoardSize.Medium && copy.Mount == MountType.Freestanding &&
                copy.NormalOffset == 0 && copy.ElevationOffset == 0 && copy.ManualYaw == 0 &&
                copy.SurfaceNormal.Equals(new float3(0, 0, 1)) && copy.RoadCurvePosition == .5f, "invalid sign");
            sign.RoadCurvePosition = 3f;
            Assert(AuditLoad(sign).RoadCurvePosition == 1f, "curve clamp");

            var style = SignStyleData.CreateInfoBoardMinimalistDefault();
            style.BackgroundMode = BackgroundMode.PngImage; style.PngFitMode = PngFitMode.Contain;
            style.FrameFinish = FrameFinish.Glossy; style.Pattern = BackgroundPattern.DotMatrix;
            style.LayoutPreset = InfoBoardLayoutPreset.DynamicQueue; style.FixedRowCount = 4; style.EnableScrollZone = 1;
            style.BackgroundOverlayAlpha = 3f; style.EmissiveIntensity = -1f;
            var loaded = AuditLoad(style);
            Assert(loaded.BackgroundMode == style.BackgroundMode && loaded.PngFitMode == style.PngFitMode &&
                loaded.FrameFinish == style.FrameFinish && loaded.Pattern == style.Pattern && loaded.LayoutPreset == style.LayoutPreset &&
                loaded.FixedRowCount == 4 && loaded.EnableScrollZone == 1 &&
                loaded.BackgroundOverlayAlpha == 3f && loaded.EmissiveIntensity == -1f, "valid style");
            style.BackgroundMode = (BackgroundMode)200; style.PngFitMode = (PngFitMode)200; style.FrameFinish = (FrameFinish)200;
            style.Pattern = (BackgroundPattern)200; style.LayoutPreset = (InfoBoardLayoutPreset)200;
            style.FixedRowCount = 200; style.EnableScrollZone = 200;
            style.BackgroundOverlayAlpha = float.NaN; style.EmissiveIntensity = float.PositiveInfinity;
            loaded = AuditLoad(style);
            Assert(loaded.BackgroundMode == BackgroundMode.PngImage && loaded.PngFitMode == PngFitMode.Contain &&
                loaded.FrameFinish == FrameFinish.Glossy && loaded.Pattern == BackgroundPattern.DotMatrix &&
                loaded.LayoutPreset == InfoBoardLayoutPreset.PidsItaly && loaded.FixedRowCount == 4 && loaded.EnableScrollZone == 1 &&
                loaded.BackgroundOverlayAlpha == .25f && loaded.EmissiveIntensity == .45f, "invalid style");

            var preset = SignPresetManager.DeserializeStyle(
                "BackgroundMode=257\nPngFitMode=-1\nFrameFinish=9\nBackgroundOverlayAlpha=NaN\nEmissiveIntensity=NaN");
            var fallback = SignStyleData.CreateInfoBoardMinimalistDefault();
            Assert(preset.BackgroundMode == BackgroundMode.PngImage && preset.PngFitMode == PngFitMode.Cover &&
                preset.FrameFinish == FrameFinish.Glossy && preset.BackgroundOverlayAlpha == fallback.BackgroundOverlayAlpha &&
                preset.EmissiveIntensity == fallback.EmissiveIntensity, "preset ranges");

            var binding = InfoBoardBinding.CreateDefault();
            binding.DisplayAllStops = 1; binding.SearchRadius = 500f; binding.TransportMask = SupportedTransportMask.Tram;
            var boundCopy = AuditLoad(binding);
            Assert(boundCopy.DisplayAllStops == 1 && boundCopy.SearchRadius == 500f &&
                boundCopy.TransportMask == SupportedTransportMask.Tram, "valid binding");
            binding.DisplayAllStops = 7; binding.SearchRadius = float.NaN; binding.TransportMask = (SupportedTransportMask)0xF2;
            boundCopy = AuditLoad(binding);
            Assert(boundCopy.DisplayAllStops == 1 && boundCopy.SearchRadius == 120f &&
                boundCopy.TransportMask == SupportedTransportMask.Tram, "invalid binding");

            var target = new StreetSignTarget { DirectionMode = ArmDirectionMode.TurnRight, UseCustomStyle = 1,
                ArmPattern = BackgroundPattern.DotMatrix };
            var targetCopy = AuditLoad(target);
            Assert(targetCopy.DirectionMode == target.DirectionMode && targetCopy.UseCustomStyle == 1 &&
                targetCopy.ArmPattern == target.ArmPattern, "valid target");
            target.DirectionMode = (ArmDirectionMode)9; target.UseCustomStyle = 9; target.ArmPattern = (BackgroundPattern)9;
            targetCopy = AuditLoad(target);
            Assert(targetCopy.DirectionMode == ArmDirectionMode.AutoRoadParallel && targetCopy.UseCustomStyle == 1 &&
                targetCopy.ArmPattern == BackgroundPattern.DotMatrix, "invalid target");
        }

        private static void TestAuditAtomicOverwrite()
        {
            string dir = Path.Combine(Path.GetTempPath(), "DynamicBoard_Test_Audit_" + Guid.NewGuid().ToString("N"));
            try
            {
                var manager = new SignPresetManager(dir);
                manager.Initialize();
                var style = SignStyleData.CreateInfoBoardMinimalistDefault();
                Assert(manager.SavePreset("atomic", style, out string name, out string error), error);
                string path = Path.Combine(dir, name + ".preset");
                style.FixedRowCount = 3;
                Assert(manager.OverwritePreset(name, style, out error), error);
                Assert(Directory.GetFiles(dir).Single() == path &&
                    SignPresetManager.DeserializeStyle(File.ReadAllText(path)).FixedRowCount == 3, "overwrite without temp file");

                string before = File.ReadAllText(path);
                style.FixedRowCount = 1;
                using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                    Assert(!manager.OverwritePreset(name, style, out error) && error != null, "locked target must fail");
                Assert(Directory.GetFiles(dir).Single() == path && File.ReadAllText(path) == before, "original intact");
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        private static void TestAuditSystemContracts()
        {
            string src = File.ReadAllText(Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                "..", "..", "..", "..", "DynamicBoard", "Systems", "TransitInfoLogicSystem.cs")), Encoding.UTF8);
            int update = src.IndexOf("protected override void OnUpdate()", StringComparison.Ordinal);
            int guard = src.IndexOf("isGameLoading == true", update, StringComparison.Ordinal);
            Assert(update >= 0 && guard > update && guard < src.IndexOf("m_NextHistoryPruneTime", update, StringComparison.Ordinal),
                "OnUpdate must skip loading before any work");

            string Block(string from, string to)
            {
                int start = src.IndexOf(from, StringComparison.Ordinal);
                return src.Substring(start, src.IndexOf(to, start, StringComparison.Ordinal) - start);
            }
            string nearby = Block("public bool FindNearbyStops(", "public Entity ResolveStationRoot(");
            Assert(nearby.Contains("ToComponentDataArray<Game.Objects.Transform>") &&
                nearby.IndexOf("dSq > radiusSq", StringComparison.Ordinal) < nearby.IndexOf("!IsAliveEntity(stop)", StringComparison.Ordinal),
                "FindNearbyStops rejects by distance first");
            string candidates = Block("private void PopulateNearbyCandidates(", "private TransitLineDisplayRow BuildRouteRow(");
            Assert(candidates.IndexOf("dSq > radiusSq", StringComparison.Ordinal) < candidates.IndexOf("!IsAliveEntity(st)", StringComparison.Ordinal) &&
                candidates.LastIndexOf("dSq > radiusSq", StringComparison.Ordinal) < candidates.IndexOf("!IsAliveEntity(stop)", StringComparison.Ordinal),
                "candidate scans reject by distance first");
            string refresh = Block("private void RefreshInfoBoard(", "private void PopulateNearbyCandidates(");
            Assert(refresh.Contains("!IsAliveEntity(overrideBuf[i].RouteEntity)") && refresh.Contains("overrideBuf.RemoveAt(i)"),
                "dead route overrides are pruned");
        }
    }
}
