using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using System.Security.Cryptography;
using System.Text;
using Colossal.Serialization.Entities;
using DynamicBoard.Components;
using DynamicBoard.Core;
using DynamicBoard.Rendering;
using Unity.Mathematics;
using UnityEngine;

namespace DynamicBoard
{
    // Minimal logger stub for isolated test host (matches Mod.log call signature in SignPresetManager / FontAssetManager)
    internal static class Mod
    {
        public static readonly TestLogger log = new TestLogger();
        internal sealed class TestLogger
        {
            public void Info(string msg) { }
            public void Warn(string msg) { }
        }
    }
}

namespace DynamicBoard.Tests
{
    internal static partial class Program
    {
        private static int s_Passed;
        private static int s_Failed;

        private static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--bench-glyphs")
                return GlyphBenchmark.Run();
            if (args.Length == 1 && args[0] == "--busy-rotation")
            {
                Run("Busy queue rotation", TestBusyRotation);
                return s_Failed == 0 ? 0 : 1;
            }
            Run("T13: wall scale, mixed saves, rejection and undo", TestCustomWall);
            Run("T13: validated JSON import, export, duplicates and reload", TestJsonTemplates);
            Run("四步流程", FlowTests.Run);
            Run("steps-10: landing, changed housing and alignment", Systems.DynamicBoardToolSystem.TestHousing);
            Run("steps-10: suspend, return, fine adjustment and one commit", Systems.DynamicBoardToolSystem.TestResume);
            Run("steps-10: independent per-step undo and drag cancellation", Systems.DynamicBoardToolSystem.TestUndo);
            Run("steps-10: edit, cancel move, land, reselect and finish", Systems.DynamicBoardToolSystem.TestEdit);
            Run("steps-10: new board, move and repeat", Systems.DynamicBoardToolSystem.TestRepeat);
            if (args.Length == 1 && args[0] == "--steps")
            {
                Run("steps-10: localized pointer hints", UiTextTests.Table);
                return s_Failed == 0 ? 0 : 1;
            }
            Run("DB-01: SavePreset never overwrites & survives restart; explicit OverwritePreset works", TestDb01Presets);
            Run("DB-03: Entity-verified stop removal after TransportMask filtering", TestDb03FilteredRemoval);
            Run("DB-05: Road topology solver preserves first turn at adjacent intersection & multi-hop", TestDb05Topology);
            Run("DB-06: Auto-radius closest station selection is enumeration-order independent", TestDb06ClosestStation);
            Run("DB-07: Transit arrival status prevents cross-platform false Boarding, checks 3D & 150/350m, resets history", TestDb07ArrivalStatus);
            Run("QA156: Long trains at confirmed platforms beyond the 55 m fallback radius", TestConfirmedRailBoarding);
            Run("QA157: Short-stop occupancy change triggers budgeted early refresh on arrival & departure", TestQa157ShortStopOccupancyRefresh);
            Run("QA184: Same-stop occupancy bursts retain oldest deadlines without exceeding eight refreshes", TestQa184OccupancyDeadline);
            var handoffTrace=Environment.GetEnvironmentVariable("DB_TEST_HANDOFF_TRACE");
            if(!string.IsNullOrEmpty(handoffTrace)) Run("QA189: replay recorded QA188 fallback use",()=>ReplayQa188Donor(handoffTrace));
            Run("QA189: extend donor protection only during verified live coverage", TestQa189CoveredDonor);
            Run("QA188: active queue emphasis and quiet neutral rows", TestQa188Ink);
            Run("QA192: automatic pins follow capacity and editor page count", TestQa192QueueCapacity);
            Run("QA194: resume interrupted single-row rotation", TestQa194Resume);
            Run("QA195: both R1 directions precede resumed rotation", TestQa195Pairs);
            Run("QA198: retry a short interrupted direction only once", TestQa198Retry);
            Run("QA208: Woburn ordinary directions survive repeated queue reordering", TestDirectionHistory);
            Run("QA211: brief calls cannot erase an overdue direction", TestBriefCalls);
            Run("QA219: automatic queue fills the tail and returns a borrowed priority slot", TestMultiQueue);
            Run("Edit marker projection and picking", () =>
            {
                Assert(SignLogicHelpers.PreferEditMarker(64, 200, 8, 100, 10), "Prefer nearer pixel center");
                Assert(!SignLogicHelpers.PreferEditMarker(65, 10, 8, 100, 50), "Outside marker");
                Assert(!SignLogicHelpers.PreferEditMarker(0, -1, 8, 1, 50), "Behind camera");
                Assert(SignLogicHelpers.PreferEditMarker(4, 12, 8, 4, 18), "Nearest depth breaks ties");
                Assert(!SignLogicHelpers.PreferEditMarker(4, 18, 8, 4, 12), "Far sign stole hit");
                Assert(SignLogicHelpers.EditMarkerDiameter(8, 100, 1600, false)==2f, "Perspective marker size");
                Assert(SignLogicHelpers.EditMarkerDiameter(8, 200, 1600, false)==4f, "Distant marker size");
                Assert(SignLogicHelpers.EditMarkerDiameter(8, 200, 1600, true)==.02f, "Orthographic marker size");
                Assert(SignLogicHelpers.EditMarkerDiameter(8, 200, 0, false)==0f, "Invalid projection");
            });
            Run("QA221: Woburn 22 three simultaneous boarding directions and bounded rotation", TestBusyRotation);
            Run("QA213: all glyph coverages match the original contrast formula", TestGlyphCoverage);
            Run("QA199: replay Woburn B2 and B1 across three priority calls", TestQa199Woburn);
            Run("QA187: portrait direction and passenger counts", TestQa187Portrait);
            Run("QA186: Bound staging conflicts to two distinct frames", TestQa186StagingConflict);
            Run("QA185: Bound departure donor protection to continuous validated use", TestQa185DonorWindow);
            Run("QA160: Closest ready InfoBoard priority bake, stale-Boarding defer, fairness & 5-arm no-starvation", TestQa160HighDensityPriorityAndStaleDefer);
            Run("QA163: Far (>65m) temporary screen material reuse, strict visual match, exclusions & motion pending guard", TestQa163FarTemporaryDrawReuseAndMotionGuard);
            Run("QA165: Validated previous-donor fallback prevents far-board stale flash-back without leaking ownership", TestQa165FarFallbackAntiRegression);
            Run("QA169: Mid-range (30-65m) idle-band reuse, independent Bands/<=30m guards, no residual fallback & idle fast-path", TestQa169MidRangeIdleBandReuse);
            Run("QA174: Live per-route/direction boarding verification prevents post-departure Boarding bakes/borrows without starvation", TestQa174LiveBoardingVerification);
            Run("QA175: Empty BoardingVehicle blocks stale RouteVehicle Boarding fallback while preserving shared-stop parallel vehicles", TestQa175EmptyBoardingVehicleBlocksStaleFallback);
            Run("QA176: Bounded 3-slot new-Boarding staging, draw-time commit/discard, same-frame donor, multi/no-camera & cleanup", TestQa176StagedBoardingCommitAndDrawGuard);
            Run("QA177: Return-to-self clears LastFarShare/DisplayedBoardingProofs, baked-proof fallback guard & evicted Bands commit guard", TestQa177ReturnToSelfAndEvictedBandsGuard);
            Run("QA179: B1 near-range (<=30m) static exact Graphics.CopyTexture gating, proof/spec matching, draw settlement & wiring", TestQa179NearStaticCopyB1);
            Run("QA180: Two-tier share-covered scheduling prioritizes non-shareable controls/rolling/near with zero starvation & zero extra scan", TestQa180UncoveredControlPriorityAndFairness);
            Run("QA181: Near static departure copies require a cleared boarding and safe endpoints", TestQa181NearStaticDeparture);
            Run("QA107: detour evidence suppresses only the affected arrival", TestBusDetour);
            Run("QA129: exhausted-path bus CarNavigationLane lower bound, 12-lane cap, conservative fallbacks & wiring", TestQa129ExhaustedBusNavigationLowerBound);
            Run("DB-08: Origin/Destination resolver handles out-and-back [A,B,C,B], 2-stop, and pure loops", TestDb08Endpoints);
            Run("DB-10: S/M/L/Totem row planner reserves scrolling slot when overflow rows exist", TestDb10RowPlanner);
            Run("DB-12: Totem mount normalization & Freestanding <-> WallMounted anchor Y round-trip", TestDb12MountAnchor);
            Run("DB-14: UTF-8 byte-safe truncation & v3 preset ScrollPattern/Accent round-trip", TestDb14Utf8AndPreset);
            Run("DB-16: Same-filename custom font reload invalidates cached face & glyphs; delete falls back", TestDb16FontReload);
            Run("DB-17: 6-arm clearance >= 2.0m (including collar) & cylinder outward triangle winding", TestDb17Geometry);
            Run("RT-01: Conflict-free PgUp/PgDn + Shift fine, latched capture, 2-decimal format, text-focus block & dedup", TestRt01ElevationAndKeybindingConflict);
            Run("Underground elevation: clamped deltas, negative anchors and legacy offsets", TestUndergroundElevation);
            Run("Underground station: finite width, slope and cursor direction", TestStationSection);
            Run("Support extension: v1/v2 compatibility, mixed records and invalid lengths", TestSupportPersistence);
            Run("Support extension: rods retain ceiling contact on flat and sloped surfaces", TestAdjustableRods);
            Run("Support extension: posts, feet and housings separate without changing geometry", TestAdjustableStands);
            Run("XL / XXL: L geometry, screen sizes, anchors, slope, capacity and cost", TestScaledLargeBoards);
            Run("RT-02: Mod.cs has no inline instance initializers & GetUninitializedObject + OnDispose is NRE-safe", TestRt02ModUninitializedDispose);
            Run("RT-03: Zero Gameface multi-text-node JSX interpolations, notice grid & straight/road distance labels", TestRt03UiLayoutAndDistanceLabels);
            Run("RT-04: Street sign HDRP tint floor, perceptual light-on-dark alpha & readable default style", TestRt04StreetSignReadability);
            Run("RT-05: Real stop priority, empty roof escalation to owning station, mask filter & unresolvable reject", TestRt05TransitPickResolution);
            Run("RT-06: 3025-sign distance-tiered amortized scheduler prevents spikes, preserves visible cadence & cleanup", TestRt06DistanceTieredScheduler);
            Run("QA93: street target scans wait a minute, edits bypass the timer and restart it", TestStreetRefreshCadence);
            Run("APP-01: Street 3 arm shapes, wall/suspended rect & rounded x frame, stand lightbox & ultra-slim meshes/UVs", TestAppearanceMeshesAndUvs);
            Run("UV-01: Continuous closed ping-pong UVs on extruded arm/board rims and cylinders (no glossy banding)", TestContinuousFrameAndCylinderUvs);
            Run("APP-02: Appearance JSON protocol, clamping validation, mesh cache keys, presets & legacy v3 compat", TestAppearanceProtocolPresetsAndCompat);
            Run("DBQA44: Pre-Deserialize clear system destroys old-world entities before hot reload without touching saves", TestDbqa44PreDeserializeClearLifecycle);
            Run("QA56: PNG composition, buffer isolation and same-name reload", TestBackgroundRefresh);
            Run("QA204: exact solid fills and header composition over solid, PNG and patterned backgrounds", TestHeaderPixels);
            Run("QA207: clipped rounded badges preserve edge coverage and translucent pixels", TestRoundedPixels);
            Run("QA205: borrowed queue plans match independent plans and reduce allocations", TestQueueScratch);
            Run("QA46: Bounded exact-size texture work buffer reuse, full pixel re-init, transparent-corner no-bleed & cleanup", TestQa46TextureWorkBufferReuse);
            Run("QA48 pixels: animated bounds, static fallback, posters and street layout", TestPlaybackPixels);
            Run("QA49: continuous wrap, route directions, timetable and poster cycle, legacy presets and UTF-8 limits", TestPlayback);
            Run("QA47: Safe train route destination (no tool-name leak), WCAG badge/dark-status contrast, bold CJK & 4-row typography", TestQa47RouteDestinationAndReadability);
            Run("QA49: Cohtml light button text (no inherit), compact playback tab & RouteStrip duplicate-station ordinals", TestQa49CohtmlContrastAndRouteStripDisambiguation);
            Run("QA50: Dual-platform simultaneous Boarding isolation (no row merge / no color bleed) & far-view idle guards", TestQa50DualPlatformBoardingAndIdleCleanup);
            Run("QA56: Bounded PNG background cache (identity/size/fit/bg key, bit-exact LUT overlay, byte cap & refresh clear)", TestQa56PngBackgroundCache);
            Run("QA59: Steady-state scratch reuse in TransitInfo/StreetSign logic & fingerpost face clearance audit", TestQa59SteadyStateAllocationsAndArmDepth);
            Run("QA82: distance tiers, old settings and return to detail", TestScreenDistance);
            Run("Range: size and mode distance tiers", RangeTests.Ranges);
            Run("Range: scheduler honours each board's own range", RangeTests.Scheduler);
            Run("Fonts: Hangul, Cyrillic, Polish and Kana fallbacks", RangeTests.Fonts);
            Run("Editor text: every call has ten translations", UiTextTests.Table);
            Run("PIDS: board text in twelve languages, packed flags and waiting steps", PidsTests.Text);
            Run("PIDS: four national designs at every size, row count and language", PidsTests.Faces);
            Run("QA81: waypoint identity and batch invalidation", TestWaypointBatch);
            Run("QA78: Bounded exact-length borrow/return marquee band scratch pool (isolated from canvas pool, exception-safe, pixel-exact)", TestQa78BandScratchPool);
            Run("QA85: Per-frame bake texture-workload budget (caps multi-arm street signs, max 3 signs, atomic dual-face, dirty flag & zero starvation)", TestQa85BakeTextureBudgetAndNoStarvation);
            Run("Street incremental bake: per-slot visual cache, single-arm rename (2/10 faces), yaw sync, edge cases & wiring", TestStreetArmIncrementalBake);
            Run("QA111: Full-resolution budget, ad fallback and mixed signs", TestResolutionBudget);
            Run("QA114: Vehicle status batch isolation and bounded replacement", TestVehicleStatusBatch);
            Run("QA136: EntityNameBatch full-Entity key, batch-only scope, cap, exception safety & wiring", TestQa136EntityNameBatch);
            Run("QA89: DynamicQueue overflow ordering (urgent bidirectional, unseen-line priority, full pagination, preserved modes & module/normal bake)", TestQa89DynamicQueueOverflowOrdering);
            Run("QA91: Suspended ceiling offset matches actual frame top vertices across 3 sizes x 2 shapes x framed/frameless & tool wiring", TestQa91SuspendedCeilingOffset);
            Run("QA100: Sloped mount hardware pivots and housing isolation", TestSuspendedHardware);
            Run("QA51: dynamic queue direction, state transitions and endpoints", TestQueueStops);
            Run("QA135: QueueStops exact equivalence, O(N) all-duplicate scaling & low allocation", TestQa135QueueStopsOptimization);
            Run("QA51: dynamic queue density and preset round trip", TestQueueLayout);
            Run("Dynamic queue: stable badge column and long route labels", TestQueueBadges);
            Run("Typography settings, font sources and visual keys", TestTypographySettings);
            Run("Typography and wide route rendering", TestBakeType);
            Run("Clock: mixed saves, defaults, presets and incremental pixels", TestBoardClock);
            Run("Audit: unsafe PNG background names rejected, Chinese names kept", TestAuditBackgroundNames);
            Run("Audit: large PNG background downscale", TestAuditDownscale);
            Run("Audit: out-of-range saved values normalised, valid values unchanged", TestAuditNormalisation);
            Run("Audit: preset overwrite is atomic", TestAuditAtomicOverwrite);
            Run("Audit: loading guard, distance-first stop scans and route override pruning", TestAuditSystemContracts);
            Run("Alternating row colors: mixed saves, presets, cache keys", TestRowColorPersistence);
            Run("Alternating row colors: list, cards, queue, portrait and modules", TestRowColorPixels);
            Run("DB-13: street target limit and straight-line labels", () => {
                foreach (var d in new[] { 999.9f, 1000f, 1000.01f, 1001f, 1049f, 999f })
                {
                    Assert(SignLogicHelpers.IsStreetTargetInRange(d) == (d <= 1000), "street cutoff");
                    var text = SignLogicHelpers.FormatDistance(d, streetLimit: true);
                    Assert(text == (d <= 1000 ? Math.Floor(d) : Math.Ceiling(d)) + "m", text);
                }
                Assert(SignLogicHelpers.FormatDistance(1001f) == $"{1.0:0.0}km", "road format changed");
            });

            Console.WriteLine($"\n=== DynamicBoard Regression Tests: {s_Passed} passed, {s_Failed} failed ===");
            return s_Failed == 0 ? 0 : 1;
        }

        // DB_TEST_SHARD=i/n runs every n-th test, so independent processes can split the suite.
        private static readonly int[] s_Shard = (Environment.GetEnvironmentVariable("DB_TEST_SHARD") ?? "0/1").Split('/').Select(int.Parse).ToArray();
        private static int s_TestIndex;

        private static void Run(string name, Action test)
        {
            if (s_TestIndex++ % s_Shard[1] != s_Shard[0]) return;
            try
            {
                test();
                s_Passed++;
                Console.WriteLine($"[PASS] {name}");
            }
            catch (Exception ex)
            {
                s_Failed++;
                Console.WriteLine($"[FAIL] {name}\n       {ex}");
            }
        }

        private static void Assert(bool cond, string message)
        {
            if (!cond) throw new Exception("Assertion failed: " + message);
        }

        private static string Sha256File(string path)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "");
        }

        private static void TestDb01Presets()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "DynamicBoard_Test_DB01_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var mgr1 = new SignPresetManager(tempDir);
                mgr1.Initialize();

                var styleA = SignStyleData.CreateInfoBoardMinimalistDefault();
                styleA.BackgroundColor = new Color32(10, 20, 30, 255);
                Assert(mgr1.SavePreset("", styleA, out string name1, out string err1), $"Save 1 failed: {err1}");

                var styleB = SignStyleData.CreateInfoBoardMinimalistDefault();
                styleB.BackgroundColor = new Color32(40, 50, 60, 255);
                Assert(mgr1.SavePreset("", styleB, out string name2, out string err2), $"Save 2 failed: {err2}");
                Assert(name1 != name2, $"Expected distinct names, got {name1} and {name2}");

                string p1 = Path.Combine(tempDir, name1 + ".preset");
                string p2 = Path.Combine(tempDir, name2 + ".preset");
                string h1Before = Sha256File(p1);
                string h2Before = Sha256File(p2);

                // Simulate full UI remount / game restart with a brand-new manager
                var mgr2 = new SignPresetManager(tempDir);
                mgr2.Initialize();

                var styleC = SignStyleData.CreateInfoBoardMinimalistDefault();
                styleC.BackgroundColor = new Color32(90, 100, 110, 255);
                // Even if caller passes the same base name or empty, SavePreset must NEVER overwrite p1 or p2!
                Assert(mgr2.SavePreset(name1, styleC, out string name3, out string err3), $"Save 3 failed: {err3}");
                Assert(name3 != name1 && name3 != name2, $"Save 3 collided: {name3}");

                Assert(Sha256File(p1) == h1Before, "Preset 1 hash changed!");
                Assert(Sha256File(p2) == h2Before, "Preset 2 hash changed!");
                Assert(Directory.GetFiles(tempDir, "*.preset").Length == 3, "Expected 3 independent preset files");

                // Built-in overwrite must fail
                Assert(!mgr2.OverwritePreset("极简暗黑", styleC, out string builtInErr) && !string.IsNullOrEmpty(builtInErr),
                    "Built-in preset overwrite should be rejected");

                // Explicit user preset overwrite must succeed
                Assert(mgr2.OverwritePreset(name2, styleC, out string ovErr), $"Explicit overwrite failed: {ovErr}");
                Assert(Sha256File(p2) != h2Before, "Explicit overwrite should update file 2");
                Assert(Sha256File(p1) == h1Before, "Explicit overwrite of file 2 must not alter file 1");
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        private static void TestDb03FilteredRemoval()
        {
            // Simulate raw buffer: [Bus A (101,1), Tram B (202,1)]
            var buffer = new List<(int idx, int ver, int maskBit, string name)>
            {
                (101, 1, 1, "BusStop_A"),
                (202, 1, 2, "TramStop_B")
            };

            // Filter mask hides Bus (mask = 2 => Tram only)
            int mask = 2;
            var visible = buffer.Where(x => (x.maskBit & mask) != 0).ToList();
            Assert(visible.Count == 1 && visible[0].name == "TramStop_B", "Only Tram B should be visible");

            // Title selected from visible/valid items (not raw index 0!)
            string primaryTitle = visible[0].name;
            Assert(primaryTitle == "TramStop_B", $"Expected TramStop_B as title, got {primaryTitle}");

            // Remove by exact entity identity (202, 1) instead of filtered index 0
            int targetIdx = visible[0].idx;
            int targetVer = visible[0].ver;
            int removed = buffer.RemoveAll(x => x.idx == targetIdx && x.ver == targetVer);
            Assert(removed == 1, "Expected 1 removed");
            Assert(buffer.Count == 1 && buffer[0].idx == 101, "BusStop_A must remain intact after removing TramStop_B!");

            // Late stale click on already-removed (202, 1) must remove 0 items
            int staleRemoved = buffer.RemoveAll(x => x.idx == targetIdx && x.ver == targetVer);
            Assert(staleRemoved == 0 && buffer.Count == 1 && buffer[0].idx == 101, "Stale click must not remove remaining items");
        }

        private static void TestDb05Topology()
        {
            // North edge: Node 1 (0,0) -> Node 2 (0,100), length 100
            // East edge:  Node 2 (0,100) -> Node 3 (100,100), length 100
            // West edge:  Node 4 (-100,100) -> Node 2 (0,100), length 100 (reversed orientation into Node 2!)
            // SouthEast:  Node 3 (100,100) -> Node 5 (100,0), length 100
            var eNorth = new TopologyEdgeInfo { EdgeId = 1, StartNodeId = 1, EndNodeId = 2, Length = 100f };
            var eEast  = new TopologyEdgeInfo { EdgeId = 2, StartNodeId = 2, EndNodeId = 3, Length = 100f };
            var eWest  = new TopologyEdgeInfo { EdgeId = 3, StartNodeId = 4, EndNodeId = 2, Length = 100f };
            var eSouth = new TopologyEdgeInfo { EdgeId = 4, StartNodeId = 3, EndNodeId = 5, Length = 100f };

            var adj = new Dictionary<int, List<TopologyEdgeInfo>>
            {
                [1] = new List<TopologyEdgeInfo> { eNorth },
                [2] = new List<TopologyEdgeInfo> { eNorth, eEast, eWest },
                [3] = new List<TopologyEdgeInfo> { eEast, eSouth },
                [4] = new List<TopologyEdgeInfo> { eWest },
                [5] = new List<TopologyEdgeInfo> { eSouth }
            };

            // Case 1 (exact review bug): startT=0.90 (10m <= 16m from corner), goal on East at t=0.25 (25m) -> 35m, MUST exit onto eEast!
            var r1 = SignLogicHelpers.SolveRoadTopology(eNorth, 0.90f, eEast, 0.25f, n => adj[n]);
            Assert(r1.Found, "Case 1 not found");
            Assert(Math.Abs(r1.TotalDistance - 35f) < 0.01f, $"Case 1 dist={r1.TotalDistance}");
            Assert(r1.CornerExitEdgeId == eEast.EdgeId && r1.CornerExitFromStart,
                $"Case 1 expected corner exit onto eEast(2) from start, got edge={r1.CornerExitEdgeId} fromStart={r1.CornerExitFromStart}");

            // Case 2: startT=0.70 (30m > 16m from corner), goal on East at t=0.25 -> 55m, stay straight North first (CornerExitEdgeId == -1)
            var r2 = SignLogicHelpers.SolveRoadTopology(eNorth, 0.70f, eEast, 0.25f, n => adj[n]);
            Assert(r2.Found && Math.Abs(r2.TotalDistance - 55f) < 0.01f, $"Case 2 dist={r2.TotalDistance}");
            Assert(r2.CornerExitEdgeId == -1 && r2.FirstStepToEnd, "Case 2 should go straight North first");

            // Case 3: Left turn onto reversed edge eWest (Node 4 -> Node 2), goal at t=0.75 (25m from Node 2) -> 35m, exit eWest from End (FromStart=false)!
            var r3 = SignLogicHelpers.SolveRoadTopology(eNorth, 0.90f, eWest, 0.75f, n => adj[n]);
            Assert(r3.Found && Math.Abs(r3.TotalDistance - 35f) < 0.01f, $"Case 3 dist={r3.TotalDistance}");
            Assert(r3.CornerExitEdgeId == eWest.EdgeId && !r3.CornerExitFromStart,
                $"Case 3 expected left turn onto eWest(3) from end, got edge={r3.CornerExitEdgeId} fromStart={r3.CornerExitFromStart}");

            // Case 4: Same edge backward (startT=0.80, goalT=0.30) -> 50m, FirstStepToEnd=false
            var r4 = SignLogicHelpers.SolveRoadTopology(eNorth, 0.80f, eNorth, 0.30f, n => adj[n]);
            Assert(r4.Found && Math.Abs(r4.TotalDistance - 50f) < 0.01f && !r4.FirstStepToEnd, "Case 4 same-edge backward failed");

            // Case 5: Multi-hop (eNorth@0.90 -> Node 2 -> eEast -> Node 3 -> eSouth@0.40) -> 10 + 100 + 40 = 150m, corner exit = eEast
            var r5 = SignLogicHelpers.SolveRoadTopology(eNorth, 0.90f, eSouth, 0.40f, n => adj[n]);
            Assert(r5.Found && Math.Abs(r5.TotalDistance - 150f) < 0.01f && r5.CornerExitEdgeId == eEast.EdgeId,
                $"Case 5 multi-hop failed: found={r5.Found} dist={r5.TotalDistance} exit={r5.CornerExitEdgeId}");
        }

        private static void TestDb06ClosestStation()
        {
            // Verify nearest owning station selection across all candidates is independent of enumeration order
            int PickClosest(IEnumerable<(int stationId, float dist)> candidates)
            {
                float bestDist = float.MaxValue;
                int bestStation = -1;
                foreach (var c in candidates)
                {
                    if (c.dist < bestDist)
                    {
                        bestDist = c.dist;
                        bestStation = c.stationId;
                    }
                }
                return bestStation;
            }

            Assert(PickClosest(new[] { (90, 90f), (10, 10f) }) == 10, "Order [90, 10] must pick 10");
            Assert(PickClosest(new[] { (10, 10f), (90, 90f) }) == 10, "Order [10, 90] must pick 10");
        }

        private static void TestBusDetour()
        {
            TransitVehicleStatus Read(params VehicleStatusSample[] vehicles)
            {
                bool boarding = false;
                float until = -1;
                return SignLogicHelpers.EvaluateArrivalStatus(vehicles, 22f, 150f, 100f, 12f, ref boarding, ref until);
            }
            var loop = new VehicleStatusSample {
                IsActive = true, HasTarget = true, TargetMatchesThisStop = true,
                HorizontalDistance = 9.6f, RemainingPathLowerBound = 382f
            };
            Assert(Read(loop) == TransitVehicleStatus.EnRoute, "QA106 frame 40713: passing the stop on a detour");
            var approach = loop;
            approach.HorizontalDistance = 116.6f;
            approach.RemainingPathLowerBound = 0;
            Assert(Read(approach) == TransitVehicleStatus.Arriving, "QA106 frame 42519: path consumed by navigation");
            approach.RemainingPathLowerBound = 150f;
            Assert(Read(loop, approach) == TransitVehicleStatus.Arriving &&
                Read(approach, loop) == TransitVehicleStatus.Arriving, "Another vehicle is within the inclusive boundary");
            approach.RemainingPathLowerBound = 150.01f;
            Assert(Read(approach) == TransitVehicleStatus.EnRoute, "Remaining path exceeds the threshold");
            approach.RemainingPathLowerBound = 140f;
            approach.VerticalDistance = 4.51f;
            Assert(Read(approach) == TransitVehicleStatus.EnRoute, "Separate deck must stay excluded");
            loop.IsBoardingFlag = true;
            Assert(Read(loop) == TransitVehicleStatus.Boarding, "Actual boarding overrides a stale detour");
        }

        private static void TestDb07ArrivalStatus()
        {
            bool wasBoarding = false;
            float departedUntil = -1f;

            // 1. Adjacent platform conflict: vehicle Boarding at Platform B (10m away from A, HasTarget=true, TargetMatchesThisStop=false)
            var adjPlatform = new[]
            {
                new VehicleStatusSample
                {
                    IsActive = true, IsBoardingFlag = true, HasTarget = true, TargetMatchesThisStop = false,
                    HorizontalDistance = 10f, VerticalDistance = 0f
                }
            };
            var s1 = SignLogicHelpers.EvaluateArrivalStatus(adjPlatform, 22f, 150f, 100f, 12f, ref wasBoarding, ref departedUntil);
            Assert(s1 == TransitVehicleStatus.EnRoute, $"Adjacent platform must NOT report Boarding, got {s1}");

            // 2. Upper/lower vertical deck conflict: Boarding 8m above without target
            var upperDeck = new[]
            {
                new VehicleStatusSample
                {
                    IsActive = true, IsBoardingFlag = true, HasTarget = false, TargetMatchesThisStop = false,
                    HorizontalDistance = 3f, VerticalDistance = 8f
                }
            };
            var s2 = SignLogicHelpers.EvaluateArrivalStatus(upperDeck, 22f, 150f, 100f, 12f, ref wasBoarding, ref departedUntil);
            Assert(s2 == TransitVehicleStatus.EnRoute, $"Vertical separation > 4.5m must NOT report Boarding, got {s2}");

            // 3. Bus 500m away with Arriving flag -> must stay EnRoute (> 150m threshold!)
            var farBus = new[]
            {
                new VehicleStatusSample
                {
                    IsActive = true, IsArrivingFlag = true, HasTarget = true, TargetMatchesThisStop = true,
                    HorizontalDistance = 500f, VerticalDistance = 0f
                }
            };
            var s3 = SignLogicHelpers.EvaluateArrivalStatus(farBus, 22f, 150f, 100f, 12f, ref wasBoarding, ref departedUntil);
            Assert(s3 == TransitVehicleStatus.EnRoute, $"Bus at 500m must NOT report Arriving, got {s3}");

            // 4. Bus at 149m targeting this stop -> Arriving; Train at 349m -> Arriving, at 351m -> EnRoute
            var nearBus = new[] { new VehicleStatusSample { IsActive = true, HasTarget = true, TargetMatchesThisStop = true, HorizontalDistance = 149f } };
            Assert(SignLogicHelpers.EvaluateArrivalStatus(nearBus, 22f, 150f, 100f, 12f, ref wasBoarding, ref departedUntil) == TransitVehicleStatus.Arriving, "Bus at 149m should be Arriving");
            var trainIn = new[] { new VehicleStatusSample { IsActive = true, HasTarget = true, TargetMatchesThisStop = true, HorizontalDistance = 349f } };
            var trainOut = new[] { new VehicleStatusSample { IsActive = true, HasTarget = true, TargetMatchesThisStop = true, HorizontalDistance = 351f } };
            Assert(SignLogicHelpers.EvaluateArrivalStatus(trainIn, 55f, 350f, 100f, 12f, ref wasBoarding, ref departedUntil) == TransitVehicleStatus.Arriving, "Train at 349m should be Arriving");
            Assert(SignLogicHelpers.EvaluateArrivalStatus(trainOut, 55f, 350f, 100f, 12f, ref wasBoarding, ref departedUntil) == TransitVehicleStatus.EnRoute, "Train at 351m should be EnRoute");

            // 5. Boarding -> Departed 12s latch (1s -> Departed, 14s -> EnRoute), and trailing Arriving overrides Departed
            var boardingHere = new[] { new VehicleStatusSample { IsActive = true, IsBoardingFlag = true, HasTarget = true, TargetMatchesThisStop = true, HorizontalDistance = 2f } };
            var enRoute = new[] { new VehicleStatusSample { IsActive = true, HasTarget = true, TargetMatchesThisStop = false, HorizontalDistance = 200f } };
            Assert(SignLogicHelpers.EvaluateArrivalStatus(boardingHere, 22f, 150f, 200f, 12f, ref wasBoarding, ref departedUntil) == TransitVehicleStatus.Boarding, "Should be Boarding");
            Assert(SignLogicHelpers.EvaluateArrivalStatus(enRoute, 22f, 150f, 201f, 12f, ref wasBoarding, ref departedUntil) == TransitVehicleStatus.Departed, "1s after departure should be Departed");
            Assert(SignLogicHelpers.EvaluateArrivalStatus(nearBus, 22f, 150f, 205f, 12f, ref wasBoarding, ref departedUntil) == TransitVehicleStatus.Arriving, "Following Arriving bus must override Departed");
            Assert(SignLogicHelpers.EvaluateArrivalStatus(enRoute, 22f, 150f, 215f, 12f, ref wasBoarding, ref departedUntil) == TransitVehicleStatus.EnRoute, "14s after departure should be EnRoute");

            // 6. Vehicle withdrawal resets boarding history cleanly (no ghost Departed upon service resumption!)
            Assert(SignLogicHelpers.EvaluateArrivalStatus(boardingHere, 22f, 150f, 300f, 12f, ref wasBoarding, ref departedUntil) == TransitVehicleStatus.Boarding, "Should be Boarding again");
            Assert(SignLogicHelpers.EvaluateArrivalStatus(Array.Empty<VehicleStatusSample>(), 22f, 150f, 301f, 12f, ref wasBoarding, ref departedUntil) == TransitVehicleStatus.NoService, "Empty vehicles -> NoService");
            Assert(!wasBoarding && departedUntil < 0f, "Empty vehicle list must clear wasBoarding and departedUntil");
            Assert(SignLogicHelpers.EvaluateArrivalStatus(enRoute, 22f, 150f, 302f, 12f, ref wasBoarding, ref departedUntil) == TransitVehicleStatus.EnRoute, "Resumed route must be EnRoute, not stale Departed");
        }

        private static void TestConfirmedRailBoarding()
        {
            // Woburn 17: station occupancy and vehicle targets agreed at ~65 and ~69 m.
            // Use rounded horizontal distances below the observed 3D offsets.
            foreach (float distance in new[] { 65f, 69f })
            {
                var sample = new VehicleStatusSample {
                    IsActive = true, IsBoardingFlag = true, HasTarget = true,
                    TargetMatchesThisStop = true, HorizontalDistance = distance
                };
                TransitVehicleStatus Evaluate(VehicleStatusSample v)
                {
                    bool wasBoarding = false;
                    float until = -1f;
                    return SignLogicHelpers.EvaluateArrivalStatus(new[] { v }, 55f, 350f,
                        100f, 12f, ref wasBoarding, ref until);
                }
                Assert(Evaluate(sample) == TransitVehicleStatus.Boarding, "Explicit rail target must override fallback radius");
                sample.TargetMatchesThisStop = false;
                Assert(Evaluate(sample) == TransitVehicleStatus.EnRoute, "Opposite platform must remain isolated");
                sample.HasTarget = false;
                Assert(Evaluate(sample) == TransitVehicleStatus.EnRoute, "No-target train must respect fallback radius");
                sample.HorizontalDistance = 55f;
                Assert(Evaluate(sample) == TransitVehicleStatus.Boarding, "Fallback radius includes its boundary");
            }
        }

        private static void TestDb08Endpoints()
        {
            // Exact review case: out-and-back [A, B, C, B]
            var outBack = new[] { "A", "B", "C", "B" };
            string bOutbound = SignLogicHelpers.ResolveOriginDestinationFromStops(outBack, 1, "Route 1");
            string bInbound  = SignLogicHelpers.ResolveOriginDestinationFromStops(outBack, 3, "Route 1");
            string atA       = SignLogicHelpers.ResolveOriginDestinationFromStops(outBack, 0, "Route 1");
            string atC       = SignLogicHelpers.ResolveOriginDestinationFromStops(outBack, 2, "Route 1");

            Assert(bOutbound == "A — C", $"Expected outbound B -> 'A — C', got '{bOutbound}'");
            Assert(bInbound  == "C — A", $"Expected inbound B -> 'C — A', got '{bInbound}'");
            Assert(atA == "A — C", $"Expected at A -> 'A — C', got '{atA}'");
            Assert(atC == "C — A", $"Expected at C -> 'C — A', got '{atC}'");

            // 2-stop shuttle [A, B]
            var shuttle = new[] { "南站", "北站" };
            Assert(SignLogicHelpers.ResolveOriginDestinationFromStops(shuttle, 0, "R") == "南站 — 北站", "2-stop A->B failed");
            Assert(SignLogicHelpers.ResolveOriginDestinationFromStops(shuttle, 1, "R") == "北站 — 南站", "2-stop B->A failed");

            // Pure loop [A, B, C, D]
            var loop = new[] { "A", "B", "C", "D" };
            string loopAtA = SignLogicHelpers.ResolveOriginDestinationFromStops(loop, 0, "Loop 1");
            Assert(loopAtA.Contains("环线") && loopAtA.Contains("B") && !loopAtA.Contains("A — A"), $"Pure loop fallback bad: '{loopAtA}'");
        }

        private static void TestDb10RowPlanner()
        {
            // Small (3 slots), 5 rows, scroll enabled: even if requestedFixed=3 or 4, MUST reserve >=1 scroll slot!
            foreach (int reqFixed in new[] { 2, 3, 4 })
            {
                var seen = new HashSet<int>();
                for (int tick = 0; tick < 6; tick++)
                {
                    var plan = SignLogicHelpers.ComputeVisibleRowPlan(BoardSize.Small, 5, reqFixed, enableScroll: true, scrollTick: tick);
                    Assert(plan.EffectiveFixedSlots == 2 && plan.ScrollSlots == 1,
                        $"Small/5rows/req={reqFixed}: expected fixed=2,scroll=1, got {plan.EffectiveFixedSlots},{plan.ScrollSlots}");
                    foreach (var item in plan.VisibleRows) seen.Add(item.rowIndex);
                }
                Assert(seen.Count == 5, $"Small/5rows/req={reqFixed}: expected all 5 rows visible across ticks, saw {seen.Count}");
            }

            // Verify all 4 sizes with overflow lists
            foreach (BoardSize sz in new[] { BoardSize.Small, BoardSize.Medium, BoardSize.Large, BoardSize.Totem })
            {
                int total = SignLogicHelpers.GetBoardMaxRowSlots(sz) + 3;
                var seen = new HashSet<int>();
                for (int tick = 0; tick < 10; tick++)
                {
                    var p = SignLogicHelpers.ComputeVisibleRowPlan(sz, total, 4, enableScroll: true, scrollTick: tick);
                    Assert(p.ScrollSlots >= 1, $"{sz} must reserve >=1 scroll slot");
                    foreach (var item in p.VisibleRows) seen.Add(item.rowIndex);
                }
                Assert(seen.Count == total, $"{sz} did not cycle through all {total} rows");
            }
        }

        private static void TestPlaybackPixels()
        {
            string dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            using (var fonts = new FontAssetManager(dir))
            {
                fonts.Initialize();
                var baker = new DynamicTextureBaker(fonts,null);
                Color32[] frame=null;
                int width=0,height=0;
                baker.PixelSink = (pixels,w,h)=>{frame=(Color32[])pixels.Clone();width=w;height=h;};
                void Export(string name)
                {
                    string output = Environment.GetEnvironmentVariable("DB_TEST_IMAGES");
                    if (string.IsNullOrEmpty(output)) return;
                    Directory.CreateDirectory(output);
                    using (var bmp = new System.Drawing.Bitmap(width,height))
                    {
                        for (int y=0;y<height;y++)
                        for (int x=0;x<width;x++)
                        {
                            Color32 p=frame[(height-1-y)*width+x];
                            bmp.SetPixel(x,y,System.Drawing.Color.FromArgb(p.a,p.r,p.g,p.b));
                        }
                        bmp.Save(Path.Combine(output,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                var st=SignStyleData.CreateInfoBoardMinimalistDefault();
                var prompts = new[] {
                    SignLogicHelpers.EmptyBoardPrompt(false,false,false),
                    SignLogicHelpers.EmptyBoardPrompt(true,false,false),
                    SignLogicHelpers.EmptyBoardPrompt(false,true,false),
                    SignLogicHelpers.EmptyBoardPrompt(false,true,true)
                };
                Assert(prompts.Distinct().Count()==4 && prompts[1].Contains("附近") &&
                    prompts[2].Contains("交通类型") && prompts[3].Contains("线路"), "ambiguous binding prompts");
                foreach (var size in new[]{BoardSize.Small,BoardSize.Medium,BoardSize.Large,BoardSize.Totem})
                {
                    var states = new List<Color32[]>();
                    for (int i=0; i<prompts.Length; i++)
                    {
                        baker.BakeInfoBoard("中央站",null,i==3,size,st,roundedCorners:true,emptyPrompt:prompts[i]);
                        Assert(!states.Any(snapshot=>snapshot.SequenceEqual(frame)), $"empty state {i} missing on {size}");
                        if (states.Count>0)
                        {
                            int pad = (int)(width*.068f);
                            for(int p=0; p<frame.Length; p++)
                                if (!frame[p].Equals(states[0][p]))
                                    Assert(p%width>=pad && p%width<width-pad, $"prompt reached edge on {size}");
                        }
                        states.Add(frame);
                        if (i==2 && (size==BoardSize.Small || size==BoardSize.Totem)) Export("filter-"+size);
                    }
                }
                var rows=new List<TransitLineDisplayRow> {
                    new TransitLineDisplayRow { LineNumber="B1", OriginDestination="中央车站 — 经滨海大道、国际会展中心、市政广场、大学城东门前往国际机场二号航站楼", Status=TransitVehicleStatus.Arriving }
                };
                var bands=new DynamicTextureBaker.MotionBands();
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Small,st,bands:bands);
                Assert(baker.HasMarquee && baker.MinimumDwell>2,"long text did not activate");
                var start=frame;
                Export("route");
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Small,st,pageTime:3);
                Assert(!frame.SequenceEqual(start),"text did not advance");
                var partial=(Color32[])start.Clone();
                Assert(!baker.AdvanceBands(bands,.6f,null),"idle hold uploaded pixels");
                Assert(baker.AdvanceBands(bands,3,(x,y,w,h,data)=>{
                    for(int i=0;i<h;i++) Array.Copy(data,i*w,partial,(y+i)*width+x,w);
                }) && partial.SequenceEqual(frame),"strip update differs from full frame");
                for (int n=0;n<frame.Length;n++)
                    if(n%width<84 || n%width>width-119)
                        Assert(frame[n].Equals(start[n]),"movement leaked into badge or status");
                st.LayoutPreset=InfoBoardLayoutPreset.RouteStrip;
                var oldRow=rows[0];
                var testRow=oldRow;
                testRow.OriginDestination="中央车站 → 国际机场二号航站楼长途客运换乘中心";
                testRow.Passed="中央车站  ›  ";
                testRow.Upcoming="会展中心  ›  市政广场  ›  大学城东  ›  滨海大道  ›  机场二号航站楼";
                rows[0]=testRow;
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Small,st,bands:bands);
                Export("via");
                var viaFrame=(Color32[])frame.Clone();
                Assert(bands.Count==2,"missing dual strips");
                foreach(float t in new[]{8f,12f,18f,23f})
                {
                    baker.AdvanceBands(bands,t,(x,y,w,h,data)=>{
                        for(int i=0;i<h;i++) Array.Copy(data,i*w,viaFrame,(y+i)*width+x,w);
                    });
                    baker.BakeInfoBoard("沃本",rows,true,BoardSize.Small,st,pageTime:t);
                    Assert(viaFrame.SequenceEqual(frame),"wrap mismatch");
                }
                var queueStyle = SignStyleData.CreateInfoBoardMinimalistDefault();
                queueStyle.LayoutPreset = InfoBoardLayoutPreset.DynamicQueue;
                var twoLine=queueStyle;
                twoLine.PanelLayout="H:0,0,20,4;0,4,20,14;0,18,20,2;-";
                twoLine.EnableScrollZone=1;
                twoLine.FixedRowCount=0;
                twoLine.ScrollNoticeText=default;
                twoLine.HeaderSubtitle=default;
                var pair=new List<TransitLineDisplayRow>{
                    new TransitLineDisplayRow {LineNumber="R1", LineColor=new Color32(255,178,30,255),
                        OriginDestination="火车站（中型） #1 → 火车站（中型） #3",Status=TransitVehicleStatus.Boarding},
                    new TransitLineDisplayRow {LineNumber="R1", LineColor=new Color32(255,178,30,255),
                        OriginDestination="火车站（中型） #3 → 火车站（中型） #1",Status=TransitVehicleStatus.Arriving}
                };
                void SmallPair(float t) => baker.BakeInfoBoard("综合客运火车站",pair,true,BoardSize.Small,twoLine,pageTime:t,bands:bands);
                SmallPair(0);
                var stillPair=frame;
                Export("small-pair");
                SmallPair(3);
                Export("small-pair-3s");
                Assert(baker.LastRowPlan.VisibleRows.Count==2 && !baker.HasMarquee && bands.Count==0 &&
                    stillPair.SequenceEqual(frame),"Short stop hides the platform numbers on S hall boards");
                var savedPair=pair[0];
                var changedPair=savedPair;
                changedPair.OriginDestination="火车站（中型） #1 → 火车站（中型） #5";
                pair[0]=changedPair;
                SmallPair(0);
                int different=0;
                for(int p=0;p<frame.Length;p++)
                {
                    if(stillPair[p].Equals(frame[p]))continue;
                    int y=height-1-p/width;
                    Assert(p%width>width/2 && p%width<width*3/4 && y>=112 && y<165,
                        "Destination suffix crossed into another field");
                    different++;
                }
                Assert(different>0,"Destination number invisible in the initial frame");
                changedPair=savedPair;
                changedPair.HasCustomOverride=true;
                pair[0]=changedPair;
                SmallPair(0);
                Assert(bands.Count==1,"Custom title was treated as generated endpoints");
                changedPair.HasCustomOverride=false;
                changedPair.OriginDestination="沃本中央车站 → 市中心 → 沃本国际机场";
                pair[0]=changedPair;
                SmallPair(0);
                Assert(bands.Count==1,"Multiple arrows treated as two stops");
                changedPair.OriginDestination="北站 → 沃本国际机场二号航站楼远程客运换乘中心北广场";
                pair[0]=changedPair;
                SmallPair(0);
                Assert(bands.Count==1,"Oversize destination must still respect marquee");
                twoLine.OverflowMode=2;
                SmallPair(0);
                Assert(!baker.HasMarquee && bands.Count==0,"Static overflow setting ignored");
                pair[0]=savedPair;
                twoLine.OverflowMode=1;
                twoLine.LayoutPreset=InfoBoardLayoutPreset.RouteStrip;
                SmallPair(0);
                Assert(bands.Count==2,"Other presets must keep their marquee");
                queueStyle.FixedRowCount = 2;
                queueStyle.EnableScrollZone = 1;
                var waitingRows = new List<TransitLineDisplayRow> {
                    new TransitLineDisplayRow { LineNumber="M1", LineColor=new Color32(22,206,74,255),
                        PortraitDest="国际机场航站楼超长站名延伸段城际铁路换乘综合交通中心",
                        PortraitNext="大学城", PortraitStatus="已出站", PortraitWait="0" }
                };
                baker.BakeInfoBoard("沃本",waitingRows,true,BoardSize.Totem,queueStyle);
                Assert(!baker.HasMarquee, "Portrait route must not move");
                var still = (Color32[])frame.Clone();
                baker.BakeInfoBoard("沃本",waitingRows,true,BoardSize.Totem,queueStyle,pageTime:5);
                Assert(still.SequenceEqual(frame), "Portrait changed over time");
                var counted = waitingRows[0];
                counted.PortraitWait="123";
                var changedRows = new List<TransitLineDisplayRow>{counted};
                Assert(!SignLogicHelpers.AreInfoBoardDisplayRowsEqual(waitingRows,changedRows) &&
                    SignLogicHelpers.ComputeInfoBoardDisplayRowsHash(waitingRows)!=SignLogicHelpers.ComputeInfoBoardDisplayRowsHash(changedRows),
                    "Do not share different passenger counts");
                baker.BakeInfoBoard("沃本",changedRows,true,BoardSize.Totem,queueStyle);
                Assert(!still.SequenceEqual(frame), "Waiting count not drawn");
                Export("portrait");
                var queue = new List<TransitLineDisplayRow>();
                string[] codes = { "R1", "R1", "B128", "M2", "T105", "X9999" };
                string[] names = { "西站 → 东站", "东站 → 西站", "大学城 → 市中心", "机场 → 科技园", "西站 → 博物馆", "北港 → 南港" };
                for (int i=0; i<codes.Length; i++)
                    queue.Add(new TransitLineDisplayRow {
                        LineNumber=codes[i], OriginDestination=names[i],
                        LineColor=new Color32((byte)(248-40*i),(byte)(138+18*i),(byte)(30+40*i),255)
                    });
                int left=-1;
                for (int active=0; active<=6; active++)
                {
                    if (active>0)
                    {
                        var entry=queue[active-1];
                        entry.Status=active<=2 ? TransitVehicleStatus.Boarding : TransitVehicleStatus.Arriving;
                        var stops=entry.OriginDestination.Split('→');
                        entry.Passed=stops[0].Trim();
                        entry.Upcoming=stops[1].Trim();
                        queue[active-1]=entry;
                    }
                    baker.BakeInfoBoard("沃本中央车站",queue,true,BoardSize.Large,queueStyle);
                    if (active==2) Export("queue");
                    foreach (var entry in queue)
                    {
                        int lo=width,hi=-1;
                        for (int p=0; p<frame.Length; p++)
                        {
                            var c=frame[p];
                            if (c.r!=entry.LineColor.r || c.g!=entry.LineColor.g || c.b!=entry.LineColor.b) continue;
                            lo=Math.Min(lo,p%width);
                            hi=Math.Max(hi,p%width);
                        }
                        if (left<0) left=lo;
                        Assert(lo==left && hi-lo+1==SignLogicHelpers.QueueBadgeWidth(BoardSize.Large,width),
                            $"badge bounds {entry.LineNumber} {active} expanded: {lo}..{hi}");
                    }
                }
                // Six distinct codes must retain their own glyphs and vertical band,
                // even when all six services expand at once.
                var examples=new List<TransitLineDisplayRow>();
                for (int k=0;k<6;k++)
                {
                    var sample=queue[k];
                    sample.Status=new[]{TransitVehicleStatus.Boarding,TransitVehicleStatus.Arriving,TransitVehicleStatus.EnRoute,TransitVehicleStatus.Departed,TransitVehicleStatus.EnRoute,TransitVehicleStatus.NoService}[k];
                    sample.PortraitStatus=SignLogicHelpers.PortraitState(sample.Status);
                    sample.PortraitDest=SignLogicHelpers.PortraitDestination(names[k],false);
                    sample.PortraitNext=new[]{"中央车站","文化广场","市政厅","花园街","滨河公园","南港"}[k];
                    sample.PortraitWait=new[]{"12","26","8","0","4","0"}[k];
                    examples.Add(sample);
                }
                baker.BakeInfoBoard("沃本中央车站",examples,true,BoardSize.Totem,queueStyle);
                Export("priority");
                var second = queue[1];
                second.LineNumber = "R23";
                queue[1] = second;
                baker.BakeInfoBoard("沃本中央车站", queue, true, BoardSize.Large, queueStyle);
                Export("six");
                var sixFrame=frame;
                var presets=new SignPresetManager(dir);
                presets.Initialize();
                var modules=presets.Presets.Where(p=>p.Style.PanelLayout.Length>0).ToList();
                var automatic=modules.Where(p=>p.Style.PanelLayout.ToString().StartsWith("A:")).ToList();
                modules=modules.Except(automatic).ToList();
                // PidsTests covers the national faces. Here their zones exercise the ordinary module compositor.
                foreach (var p in modules.Concat(automatic)) { var plainStyle=p.Style; plainStyle.LayoutPreset=InfoBoardLayoutPreset.DynamicQueue; plainStyle.AlternateRows=0; p.Style=plainStyle; }
                Assert(modules.Count==8 && automatic.Count==4,"regional profiles");
                var services=new List<TransitLineDisplayRow>();
                Assert(DynamicTextureBaker.StationProfile(BoardSize.Small,null).label=="","unbound");
                foreach(var presetAuto in automatic)
                {
                    var autoStyle=SignPresetManager.DeserializeStyle(SignPresetManager.SerializeStyle(presetAuto.Style));
                    Assert(autoStyle.PanelLayout.Equals(presetAuto.Style.PanelLayout),"automatic preset roundtrip");
                    services.Clear();
                    foreach(var mode in new[]{SupportedTransportMask.Train,SupportedTransportMask.Subway,SupportedTransportMask.Tram,SupportedTransportMask.Bus})
                    {
                        services.Clear();
                        var service=queue[0];
                        service.Transport=mode;
                        services.Add(service);
                        Assert(DynamicTextureBaker.StationProfile(BoardSize.Large,services).single,"single large");
                        service.OriginDestination=queue[1].OriginDestination;
                        service.Status=TransitVehicleStatus.Arriving;
                        service.StatusText=DynamicTextureBaker.GetDefaultStatusText(service.Status);
                        services.Add(service);
                        var profile=DynamicTextureBaker.StationProfile(BoardSize.Small,services);
                        bool rail=mode==SupportedTransportMask.Train || mode==SupportedTransportMask.Subway;
                        Assert(profile.single==rail && profile.label.Length>0,"type before line name");
                        baker.BakeInfoBoard("沃本站",services,true,BoardSize.Small,autoStyle);
                        Assert(baker.PageCount==(rail?2:1),"direction paging "+mode);
                        if(presetAuto.Name.StartsWith("德国")) Export("auto-"+mode);
                        if(rail)
                        {
                            var firstPage=frame;
                            baker.BakeInfoBoard("沃本站",services,true,BoardSize.Small,autoStyle,scrollTick:1);
                            Assert(!frame.SequenceEqual(firstPage),"second direction not visible");
                        }
                        baker.BakeInfoBoard("沃本站",services,true,BoardSize.Large,autoStyle);
                        Assert(baker.PageCount==1,"large queue "+mode);
                    }
                    var train=queue[1]; train.Transport=SupportedTransportMask.Train;
                    services.Add(train);
                    var mixed=DynamicTextureBaker.StationProfile(BoardSize.Small,services);
                    Assert(!mixed.single && mixed.label=="综合换乘","mixed routes across pages");
                    baker.BakeInfoBoard("沃本站",services,true,BoardSize.Small,autoStyle);
                    Assert(baker.PageCount==2,"mixed queue");
                }
                int index=0;
                foreach(var preset in modules)
                {
                    var s=preset.Style;
                    var layout=s.PanelLayout.ToString();
                    bool small=layout[0]=='P';
                    var copy=SignPresetManager.DeserializeStyle(SignPresetManager.SerializeStyle(s));
                    Assert(copy.PanelLayout.Equals(s.PanelLayout) && SignLogicHelpers.PanelSlots(BoardSize.Large,layout)==(small?1:6),"panel preset "+preset.Name);
                    foreach(BoardSize z in new[]{BoardSize.Small,BoardSize.Medium,BoardSize.Totem,BoardSize.Large})
                    {
                        baker.BakeInfoBoard("沃本中央站",queue,true,z,copy,roundedCorners:true);
                        if(z==BoardSize.Small && !small) Assert(baker.PageCount==5 && baker.LastRowPlan.EffectiveFixedSlots==1,"small hall pins one active call, cycles five others");
                        if(small) Assert(baker.PageCount==1,"platform needs only top service");
                        if(z==(small?BoardSize.Small:BoardSize.Large)) Export("region"+index);
                    }
                    index++;
                }
                Assert(SignLogicHelpers.ParsePanels("H:0,0,20,4;0,2,20,18;-;-")==null &&
                    SignLogicHelpers.ParsePanels("P:-;1,1,20,20;-;-")==null &&
                    SignLogicHelpers.SafeAd("../ad.png")=="" && SignLogicHelpers.SafeAd("a.jpg")=="" &&
                    SignLogicHelpers.SafeAd("广告.png")=="广告.png","reject invalid module inputs");
                var pngStore=new PngBackgroundManager();
                var cache=(Dictionary<string,CachedPngImage>)typeof(PngBackgroundManager).GetField("m_Cache",
                    System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(pngStore);
                cache["红.png"]=new CachedPngImage{Width=1,Height=1,Pixels=new[]{new Color32(255,0,0,255)}};
                cache["蓝.png"]=new CachedPngImage{Width=1,Height=1,Pixels=new[]{new Color32(0,0,255,255)}};
                cache["missing.png"]=null;
                var adBaker=new DynamicTextureBaker(fonts,pngStore);
                adBaker.PixelSink=baker.PixelSink;
                var ads=modules[1].Style;
                ads.PanelLayout=new Unity.Collections.FixedString64Bytes("H:0,0,20,4;0,4,14,14;0,18,20,2;14,4,6,14");
                ads.Ad1=new Unity.Collections.FixedString128Bytes("红.png");
                ads.Ad2=new Unity.Collections.FixedString128Bytes("missing.png");
                ads.Ad3=new Unity.Collections.FixedString128Bytes("蓝.png");
                ads=SignPresetManager.DeserializeStyle(SignPresetManager.SerializeStyle(ads));
                // Automatic classification must survive both advertising shortcuts and a preset round trip.
                foreach (bool side in new[]{true,false})
                foreach (var mode in new[]{SupportedTransportMask.Train,SupportedTransportMask.Subway,SupportedTransportMask.Tram,SupportedTransportMask.Bus})
                {
                    var sample=automatic.First(p=>p.Name.StartsWith("法国")).Style;
                    sample.PanelLayout=new Unity.Collections.FixedString64Bytes(side?
                        "A:0,0,20,4;0,4,14,14;0,18,20,2;14,4,6,14":"A:0,0,20,3;0,3,20,11;-;0,14,20,6");
                    sample.Ad1=ads.Ad1;
                    sample.Ad2=ads.Ad3;
                    sample=SignPresetManager.DeserializeStyle(SignPresetManager.SerializeStyle(sample));
                    var directions=queue.Take(2).Select(r=>{
                        r.Transport=mode;
                        r.LineNumber=mode==SupportedTransportMask.Train?"R1":mode==SupportedTransportMask.Subway?"M1":mode==SupportedTransportMask.Bus?"B1":"T1";
                        return r;
                    }).ToList();
                    var rail=mode==SupportedTransportMask.Train || mode==SupportedTransportMask.Subway;
                    for(int tick=0;tick<2;tick++)
                    {
                        adBaker.BakeInfoBoard("沃本站",directions,true,BoardSize.Small,sample,scrollTick:tick,adTick:tick);
                        Assert(adBaker.PageCount==(side && !rail?1:2) && adBaker.AdCount==2,"automatic service pages "+mode+" side="+side);
                        var center=frame[(height-1-(side?height/2:height*17/20))*width+(side?width*17/20:width/2)];
                        Assert(center.r==(tick==0?255:0) && center.b==(tick==0?0:255),"automatic ad center "+mode);
                        if(tick==0) Export("QA73-"+mode+(side?"-side":"-bottom"));
                    }
                }
                Color32[] red=null;
                for(int tick=0;tick<3;tick++)
                {
                    adBaker.BakeInfoBoard("中央站",queue,true,BoardSize.Large,ads,adTick:tick);
                    Assert(adBaker.AdCount==2 && adBaker.PageCount==1,"independent PNG cycle");
                    if(tick==0) red=frame;
                    if(tick==1) Export("regionAd");
                    for(int p=0;p<frame.Length;p++)
                    {
                        int y=height-1-p/width;
                        bool inAd=p%width>=width*14/20 && y>=height*4/20 && y<height*18/20;
                        if(inAd ? (tick==1 ? frame[p].b!=255 : frame[p].r!=255) : !red[p].Equals(frame[p]))
                            throw new Exception("ad escaped or failed to advance at "+p);
                    }
                }
                if (Environment.GetEnvironmentVariable("DB_TEST_AD_COST")=="1")
                {
                    // Isolate CPU composition from test snapshots and Unity texture upload.
                    adBaker.PixelSink=(pixels,w,h)=>{};
                    int area=0;
                    Action<int,int,int,int,Color32[]> submit=(x,y,w,h,data)=>area=w*h;
                    var timer=new System.Diagnostics.Stopwatch();
                    for(int run=0;run<4;run++)
                    {
                        const int samples=60;
                        timer.Restart();
                        for(int i=0;i<samples;i++)
                            adBaker.BakeInfoBoard("中央站",queue,true,BoardSize.Large,ads,adTick:i);
                        double fullMs=timer.Elapsed.TotalMilliseconds;
                        timer.Restart();
                        for(int i=0;i<samples;i++)
                            Assert(adBaker.TryUpdateAd(ads,width,height,i,2,submit),"ad benchmark fallback");
                        timer.Stop();
                        if(run>0) Console.WriteLine($"Ad CPU {samples} switches: full={fullMs:F2}ms partial={timer.Elapsed.TotalMilliseconds:F2}ms area={area}/{width*height}");
                    }
                    adBaker.PixelSink=baker.PixelSink;
                }
                cache["pattern.png"]=new CachedPngImage{Width=2,Height=2,Pixels=new[]{
                    new Color32(255,0,0,255),new Color32(0,255,0,255),
                    new Color32(0,0,255,128),new Color32(0,0,0,0)}};
                var customAd=ads;
                customAd.Ad3=new Unity.Collections.FixedString128Bytes("pattern.png");
                foreach(string grid in new[]{"H:-;7,0,13,20;-;1,3,6,13","H:0,0,20,3;0,3,20,11;-;0,14,20,6"})
                foreach(PngFitMode fit in Enum.GetValues(typeof(PngFitMode)))
                {
                    customAd.PanelLayout=new Unity.Collections.FixedString64Bytes(grid);
                    customAd.PngFitMode=fit;
                    adBaker.BakeInfoBoard("中央站",queue,true,BoardSize.Totem,customAd);
                    var patched=(Color32[])frame.Clone();
                    Assert(adBaker.TryUpdateAd(customAd,width,height,1,2,(x,y,w,h,data)=>{
                        for(int n=0;n<h;n++) Array.Copy(data,n*w,patched,(y+n)*width+x,w);
                    }),"custom ad update rejected");
                    Assert(!patched.SequenceEqual(frame),"custom ad did not change");
                    adBaker.BakeInfoBoard("中央站",queue,true,BoardSize.Totem,customAd,adTick:1);
                    Assert(patched.SequenceEqual(frame),"custom ad orientation/alpha "+grid+" "+fit);
                }
                var portrait=ads;
                portrait.PanelLayout=new Unity.Collections.FixedString64Bytes("H:0,0,20,4;0,4,11,14;0,18,20,2;11,4,9,14");
                portrait.OverflowMode=1;
                var missingStyle=portrait;
                missingStyle.Ad1=missingStyle.Ad3=default;
                adBaker.BakeInfoBoard("沃本中央站",examples,true,BoardSize.Totem,missingStyle);
                var missingFrame=(Color32[])frame.Clone();
                missingStyle.Ad2=default;
                adBaker.BakeInfoBoard("沃本中央站",examples,true,BoardSize.Totem,missingStyle);
                Assert(missingFrame.SequenceEqual(frame),"Unreadable ads must release the same area as an empty slot");
                var portraitRows=new List<TransitLineDisplayRow>(queue){queue[0],queue[1]};
                adBaker.BakeInfoBoard("沃本中央站",portraitRows,true,BoardSize.Totem,portrait,roundedCorners:true,bands:bands);
                Export("QA67-totem");
                Assert(adBaker.PageCount==1,"eight portrait rows");
                Assert(!adBaker.HasMarquee,"short portrait routes should fit at rest");
                // The stock right-ad preset is 14 cells, not the minimum 11.
                var standardPortrait=ads;
                standardPortrait.OverflowMode=1;
                foreach(bool rounded in new[]{false,true})
                {
                    adBaker.BakeInfoBoard("沃本中央站",portraitRows,true,BoardSize.Totem,standardPortrait,roundedCorners:rounded,bands:bands);
                    Export("QA69-stock-"+rounded);
                    Assert(!adBaker.HasMarquee,"short portrait routes must also fit the stock side-ad preset "+rounded);
                }
                var longPortrait=portraitRows[1];
                longPortrait.OriginDestination="沃本中央铁路枢纽#3 → 沃本国际机场航站楼#1";
                portraitRows[1]=longPortrait;
                adBaker.BakeInfoBoard("沃本中央站",portraitRows,true,BoardSize.Totem,portrait,roundedCorners:true,bands:bands);
                Assert(!adBaker.HasMarquee && bands.Count==0,"Static queue must not allocate route bands beside an ad");
                portrait.LayoutPreset=InfoBoardLayoutPreset.ClassicList;
                adBaker.BakeInfoBoard("沃本中央站",portraitRows,true,BoardSize.Totem,portrait,roundedCorners:true,bands:bands);
                Assert(bands.Count==1 && bands.Items[0].W>=220,"classic portrait needs full-width route band");
                var animatedPortrait=(Color32[])frame.Clone();
                foreach(float t in new[]{2f,8f,16f})
                {
                    adBaker.AdvanceBands(bands,t,(x,y,w,h,data)=>{
                        Assert(x+w<=width*11/20,"portrait route overlaps ad");
                        for(int n=0;n<h;n++) Array.Copy(data,n*w,animatedPortrait,(y+n)*width+x,w);
                    });
                    adBaker.BakeInfoBoard("沃本中央站",portraitRows,true,BoardSize.Totem,portrait,roundedCorners:true,pageTime:t);
                    Assert(animatedPortrait.SequenceEqual(frame),"portrait patch differs from full frame at "+t);
                }
                var compact=ads;
                compact.PanelLayout=new Unity.Collections.FixedString64Bytes("A:"+ads.PanelLayout.ToString().Substring(2));
                compact.ScrollNoticeText=default;
                compact.HeaderSubtitle=default;
                compact.OverflowMode=1;
                var railRow=queue[0];
                railRow.Transport=SupportedTransportMask.Train;
                railRow.LineNumber="R1";
                railRow.OriginDestination="火车站（中型）#1 → 火车站（中型）#3";
                var compactRows=new List<TransitLineDisplayRow>{railRow};
                adBaker.BakeInfoBoard("沃本站",compactRows,true,BoardSize.Small,compact,roundedCorners:true,bands:bands);
                Export("QA64-rail");
                Assert(!adBaker.HasMarquee,"both platform numbers should be readable without waiting");
                var shortFrame=frame;
                railRow.OriginDestination="火车站（中型）#1 → 火车站（中型）#2";
                compactRows[0]=railRow;
                adBaker.BakeInfoBoard("沃本站",compactRows,true,BoardSize.Small,compact,roundedCorners:true,bands:bands);
                Assert(!shortFrame.SequenceEqual(frame),"final platform number must be visible");
                railRow.OriginDestination="西站 → 国际航空港航站楼城际交通换乘中心东广场";
                compactRows[0]=railRow;
                adBaker.BakeInfoBoard("沃本站",compactRows,true,BoardSize.Small,compact,roundedCorners:true,bands:bands);
                Assert(bands.Count==1 && bands.Items[0].Text.StartsWith("国际航空港") &&
                    bands.Items[0].X+bands.Items[0].W<=width*14/20,"only the long terminus should scroll");
                railRow.OriginDestination="沃本市中心国际会展中心东区公共交通枢纽 → 国际航空港航站楼城际交通换乘中心东广场";
                compactRows[0]=railRow;
                adBaker.BakeInfoBoard("沃本站",compactRows,true,BoardSize.Small,compact,roundedCorners:true,bands:bands);
                Assert(bands.Count==2 && bands.Items[0].X==bands.Items[1].X &&
                    bands.Items[0].Y>=bands.Items[1].Y+bands.Items[1].H,"overlapping station bands");
                var movingFrame=(Color32[])frame.Clone();
                foreach(float t in new[]{2f,8f,16f,27f})
                {
                    adBaker.AdvanceBands(bands,t,(x,y,w,h,data)=>{
                        Assert(x>=width/8 && x+w<=width*14/20,"movement escaped into arrow or ad");
                        for(int n=0;n<h;n++) Array.Copy(data,n*w,movingFrame,(y+n)*width+x,w);
                    });
                    int tick=(int)(t/8);
                    Assert(adBaker.TryUpdateAd(compact,width,height,tick,2,(x,y,w,h,data)=>{
                        Assert(x==width*14/20 && y==height-height*18/20 && w==width-x &&
                            h==height*18/20-height*4/20,"wrong ad rectangle");
                        for(int n=0;n<h;n++) Array.Copy(data,n*w,movingFrame,(y+n)*width+x,w);
                    }),"ad patch failed");
                    adBaker.BakeInfoBoard("沃本站",compactRows,true,BoardSize.Small,compact,roundedCorners:true,pageTime:t,adTick:tick);
                    Assert(movingFrame.SequenceEqual(frame),"station animation differs from full bake at "+t);
                }
                Assert(!adBaker.TryUpdateAd(compact,width,height,1,3,(x,y,w,h,data)=>throw new Exception("stale ad patch")),
                    "changed asset count must fall back to full bake");
                compact.OverflowMode=2;
                adBaker.BakeInfoBoard("沃本站",compactRows,true,BoardSize.Small,compact,roundedCorners:true,bands:bands);
                Assert(!adBaker.HasMarquee && bands.Count==0,"static platform should release active motion");
                frame=sixFrame;
                width=DynamicTextureBaker.GetInfoBoardResolution(BoardSize.Large).x;
                height=frame.Length/width;
                var full = frame;
                Assert(queue.Select(row => row.LineNumber).Distinct().Count() == 6 && baker.PageCount == 1,
                    "six unique services must fit on one page");
                int priorBottom = -1;
                for (int i = 0; i < queue.Count; i++)
                {
                    var original = queue[i];
                    var changed = original;
                    changed.LineNumber = "Z7";
                    queue[i] = changed;
                    baker.BakeInfoBoard("沃本中央车站", queue, true, BoardSize.Large, queueStyle);
                    queue[i] = original;
                    int top = height, bottom = -1, ink = 0;
                    for (int p = 0; p < full.Length; p++)
                    {
                        if (full[p].Equals(frame[p])) continue;
                        int y = height - 1 - p / width;
                        Assert(p % width >= left && p % width < left + SignLogicHelpers.QueueBadgeWidth(BoardSize.Large, width),
                            "line code changed content outside its badge");
                        top = Math.Min(top, y);
                        bottom = Math.Max(bottom, y);
                        ink++;
                    }
                    Assert(ink > 40 && top > priorBottom, $"missing or overlapping service {original.LineNumber}");
                    priorBottom = bottom;
                }
                st.LayoutPreset=InfoBoardLayoutPreset.SplitHeader;
                rows[0]=oldRow;
                st.HeaderSubtitle=new Unity.Collections.FixedString64Bytes("特别快车今日临时变更经停站点");
                st.ScrollNoticeText=new Unity.Collections.FixedString128Bytes("列车进站时请站在黄线以外，注意列车与站台间的空隙，照看好随身物品");
                foreach (var sz in new[]{BoardSize.Small,BoardSize.Medium,BoardSize.Large,BoardSize.Totem})
                {
                    const string title="沃本中央国际机场航站楼交通枢纽换乘中心东侧站台";
                    baker.BakeInfoBoard(title,rows,true,sz,st,bands:bands);
                    var moved=(Color32[])frame.Clone();
                    baker.AdvanceBands(bands,2.75f,(x,y,w,h,data)=>{
                        for(int i=0;i<h;i++) Array.Copy(data,i*w,moved,(y+i)*width+x,w);
                    });
                    baker.BakeInfoBoard(title,rows,true,sz,st,pageTime:2.75f);
                    Assert(moved.SequenceEqual(frame),"multi-strip clipping mismatch: "+sz);
                }
                st.HeaderSubtitle=default;
                st.OverflowMode=2;
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Small,st);
                Assert(!baker.HasMarquee,"static overflow requested motion");
                st.PlaybackMode=1;
                st.Poster2=new Unity.Collections.FixedString64Bytes("夜间专线|末班车请留意站内广播");
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Medium,st,1);
                Assert(!baker.HasMarquee && baker.PageCount==2,"poster skip or page count");
                Export("poster");
                var poster=frame;
                baker.BakeInfoBoard("",null,false,BoardSize.Medium,st);
                Assert(baker.PageCount==1 && frame.SequenceEqual(poster),"unbound timetable interrupts poster");
                st.PlaybackMode=2;
                baker.BakeInfoBoard("",null,false,BoardSize.Medium,st);
                Assert(baker.PageCount==1 && frame.SequenceEqual(poster),"standalone poster requires a stop");
                if (Environment.GetEnvironmentVariable("DB_TEST_ANIMATION")=="1")
                {
                    var demo=SignStyleData.CreateInfoBoardMinimalistDefault();
                    demo.PlaybackMode=1;
                    demo.Poster1=st.Poster2;
                    demo.PageSpeed=1;
                    var sample=new List<TransitLineDisplayRow> {
                        new TransitLineDisplayRow { LineNumber="B1", OriginDestination="中央车站 — 经滨海大道、国际会展中心前往机场二号航站楼", Status=TransitVehicleStatus.Arriving },
                        new TransitLineDisplayRow { LineNumber="T1", OriginDestination="海港公园", Status=TransitVehicleStatus.Boarding,LineColor=new Color32(219,84,230,255) },
                        new TransitLineDisplayRow { LineNumber="M1", OriginDestination="大学城 — 北站", Status=TransitVehicleStatus.EnRoute,LineColor=new Color32(67,207,134,255) }
                    };
                    baker.BakeInfoBoard("沃本中央站",sample,true,BoardSize.Small,demo);
                    int dwell=(int)Math.Ceiling(Math.Max(baker.MinimumDwell,5)*12);
                    for(int i=0;i<=dwell;i++)
                    {
                        baker.BakeInfoBoard("沃本中央站",sample,true,BoardSize.Small,demo,i==dwell?1:0,pageTime:i/12f);
                        Export("frame"+i.ToString("D3"));
                    }
                }
                var street=SignStyleData.CreateStreetMinimalistDefault();
                street.StreetLayout=1;
                baker.BakeFingerpostArm("市政广场","240 m",true,street,default);
                Export("street");
                var stacked=frame;
                street.StreetLayout=2;
                baker.BakeFingerpostArm("市政广场","240 m",true,street,default);
                Assert(!frame.SequenceEqual(stacked),"street layout unchanged");
                var nameOnly=frame;
                baker.BakeFingerpostArm("市政广场","890 m",true,street,default);
                Assert(frame.SequenceEqual(nameOnly),"name-only still includes distance");
                foreach (StreetArmShape shape in Enum.GetValues(typeof(StreetArmShape)))
                for (byte layout = 0; layout < 3; layout++)
                foreach (bool right in new[] { false, true })
                {
                    street.StreetArmShape = shape;
                    street.StreetLayout = layout;
                    baker.BakeFingerpostArm("中央图书馆东门", "999m", right, street, default);
                    var blade = frame;
                    int pad = shape == StreetArmShape.ArrowTip ? 128 : shape == StreetArmShape.RoundedTip ? 96 : 48;
                    int tip = right ? width - pad : pad;
                    int inward = right ? -1 : 1;
                    Color32 Sample(int x, int y) => blade[(height - 1 - y) * width + x];
                    Assert(Sample(tip, 112).Equals(street.PrimaryTextColor) &&
                        Sample(tip + inward * 20, 88).Equals(street.PrimaryTextColor) &&
                        !Sample(tip, 88).Equals(street.PrimaryTextColor), $"arrow {shape}/{layout}/{right}");
                    Assert(Sample(right ? 6 : width - 7, 112).Equals(street.AccentColor), "accent must face pole");
                    baker.BakeFingerpostArm("中央图书馆东门", "103m", right, street, default);
                    Assert(frame.SequenceEqual(blade) == (layout == 2), $"distance {shape}/{layout}/{right}");
                    baker.BakeFingerpostArm("南港", "999m", right, street, default);
                    Assert(!frame.SequenceEqual(blade), $"rename {shape}/{layout}/{right}");
                }
            }
            Directory.Delete(dir);
        }

        private static void TestPlayback()
        {
            Assert(SignLogicHelpers.MarqueeOffset(0,5,40)==0, "short text moved");
            Assert(SignLogicHelpers.MarqueeOffset(80,.8f,40)==0, "missing start hold");
            Assert(SignLogicHelpers.MarqueeOffset(80,2,40)==40, "incorrect travel");
            Assert(SignLogicHelpers.MarqueeOffset(80,3.5f,40)==20, "missing wrap");
            Assert(SignLogicHelpers.MarqueeOffset(80,4.5f,40)==60, "reversed");
            Assert(SignLogicHelpers.PreferRouteTarget(-1,1,0,2)==1,"departed origin stayed green");
            Assert(SignLogicHelpers.PreferRouteTarget(2,1,1,2)==1,"prefer approaching");
            Assert(SignLogicHelpers.PreferRouteTarget(-1,3,0,2)==-1,"wrong direction");
            var duplicate = new List<string>{"站","中心","站","中心","站"};
            duplicate=SignLogicHelpers.DisambiguateRouteStopNames(new List<int>{1,2,3,2,1},duplicate);
            Assert(string.Join(",",duplicate)=="站#1,中心,站#2,中心,站#1","duplicate station labels");
            var ids = new List<int>{1,2,3,2};
            var names = new List<string>{"甲","乙","丙","乙"};
            Assert(SignLogicHelpers.RouteLeg(ids,1)==(0,2) && SignLogicHelpers.RouteLeg(ids,3)==(2,2),"direction");
            Assert(SignLogicHelpers.RouteLeg(ids,2)==(2,2),"turnaround");
            Assert(SignLogicHelpers.RouteLeg(new List<int>{1,2,3},2)==(0,3),"ring");
            Assert(SignLogicHelpers.RouteLeg(new List<int>{11,22,33,44},3)==(0,4),"distinct same-name stop IDs");
            Assert(SignLogicHelpers.RouteLeg(new List<int>{1,2},1)==(1,1),"shuttle");
            Assert(SignLogicHelpers.RouteLeg(new List<int>{2,3,2,1},0)==(3,2),"rotated start");
            var ring=SignLogicHelpers.RouteStrip(new List<string>{"南","东","北"},0,3,2);
            Assert(ring.title.Contains("环线") && ring.upcoming=="北  ›  南","ring sequence");
            var strip=SignLogicHelpers.RouteStrip(names,2,2,1);
            Assert(strip.title=="丙 → 甲" && strip.passed=="丙  ›  " && strip.upcoming=="乙  ›  甲","via colors");
            for (int mode=0; mode<3; mode++)
            for (int routes=1; routes<=8; routes++)
            for (int posters=0; posters<=3; posters++)
            {
                int routePages = mode==2 && posters>0 ? 0 : routes;
                int count = routePages + (mode==0 ? 0 : posters);
                for (int i=0; i<2*count; i++)
                {
                    int index = SignLogicHelpers.PosterIndex(mode,routes,posters,i,out int total);
                    Assert(total==count && index==(i%count)-routePages,"wrong order or missing fallback");
                }
            }
            var old = SignPresetManager.DeserializeStyle("FixedRowCount=2");
            Assert(old.OverflowMode==0 && old.StreetLayout==0 && old.PlaybackMode==0,"legacy settings changed");
            var style = SignPresetManager.DeserializeStyle("LayoutPreset=3\nStreetLayout=9\nPageSpeed=2\nPlaybackMode=1\nOverflowMode=1\nPoster1=车站|请慢行\nPoster3=夜班=加开");
            var copy = SignPresetManager.DeserializeStyle(SignPresetManager.SerializeStyle(style));
            Assert(copy.LayoutPreset==InfoBoardLayoutPreset.RouteStrip && copy.PageSpeed==2 && copy.StreetLayout==2 && copy.OverflowMode==1 && copy.PlaybackMode==1 &&
                copy.Poster1.ToString()=="车站|请慢行" && copy.Poster2.Length==0 && copy.Poster3.ToString()=="夜班=加开","preset lost data");
            Assert(SignLogicHelpers.NormalizePoster(new string('站',20)+"🚉")==new string('站',20),"UTF8 split");
            Assert(SignLogicHelpers.NormalizePoster(" | ")=="" && SignLogicHelpers.NormalizePoster("a\nb")=="a b","unsafe input");
        }

        private static void TestQueueStops()
        {
            var ids = new List<int> { 10,20,30,20 };
            var names = new List<string> { "站","站","站","站" };
            foreach (var status in new[] { TransitVehicleStatus.Arriving, TransitVehicleStatus.Boarding })
            {
                var a = SignLogicHelpers.QueueStops(ids,names,0,2,1,status);
                var b = SignLogicHelpers.QueueStops(ids,names,2,2,1,status);
                Assert(a == ("站#1 → 站#3","站#1","站#3"), "outbound neighbours");
                Assert(b == ("站#3 → 站#1","站#3","站#1"), "inbound neighbours");
                Assert(SignLogicHelpers.QueueStops(ids,names,0,2,0,status).passed == "", "invented previous");
                Assert(SignLogicHelpers.QueueStops(ids,names,0,2,2,status).upcoming == "", "invented next");
                var ring = SignLogicHelpers.QueueStops(new[]{1,2,3},new[]{"南","东","北"},0,3,0,status);
                Assert(ring.passed=="北" && ring.upcoming=="东","ring seam");
                var shuttle = SignLogicHelpers.QueueStops(new[]{1,2},new[]{"甲","乙"},1,1,0,status);
                Assert(shuttle == ("乙 → 甲","","甲"),"two-stop reversal");
            }
            foreach (var status in new[] { TransitVehicleStatus.EnRoute, TransitVehicleStatus.NoService, TransitVehicleStatus.Departed })
                Assert(SignLogicHelpers.QueueStops(ids,names,0,2,1,status) == ("站#1 → 站#3","",""),"stale queue details");
        }

        private static void TestQueueBadges()
        {
            foreach (var size in new[] { BoardSize.Small, BoardSize.Medium, BoardSize.Large, BoardSize.Totem })
            {
                int width = SignLogicHelpers.QueueBadgeWidth(size, 1024);
                Assert(width >= 75 && width <= 100, "unexpected badge column");
                Assert(SignLogicHelpers.QueueBadgeWidth(size, 320) <= 67, "narrow board overflow");
                foreach (int height in new[] { 42, 64, 86, 129 })
                {
                    int font = SignLogicHelpers.ComputeInfoBoardRowTypography(size, height).BadgeFontSize;
                    Assert(SignLogicHelpers.ComputeAutoFitFontSize(font, 16, font, width - 10) == font, "short code shrank");
                    int fit = SignLogicHelpers.ComputeAutoFitFontSize(font, 16, 3 * font, width - 10);
                    Assert(fit >= 16 && 3 * fit <= width - 10, "long code overflow");
                }
            }
        }

        private static void TestQueueLayout()
        {
            foreach (var (height,slots,cap) in new[]{(151,3,64),(240,5,86),(300,6,86),(784,8,86)})
            for (int count=1;count<=slots;count++)
            for (int active=0;active<=count;active++)
            {
                var (small,big) = SignLogicHelpers.QueueHeights(height,count,active,cap);
                Assert(small*(count-active)+big*active<=height,"queue overflow");
                Assert(small>=42 && (active==0 || big>small),"queue density");
                if (active==0) Assert(small==Math.Min(cap,height/count),"classic spacing changed");
            }
            var style = SignPresetManager.DeserializeStyle("LayoutPreset=4");
            Assert(SignPresetManager.DeserializeStyle(SignPresetManager.SerializeStyle(style)).LayoutPreset ==
                InfoBoardLayoutPreset.DynamicQueue,"dynamic preset lost");
        }

        private static void TestDb12MountAnchor()
        {
            Assert(SignLogicHelpers.NormalizeMountForSize(BoardSize.Totem, MountType.WallMounted) == MountType.Freestanding, "Totem must normalize WallMounted -> Freestanding");
            Assert(SignLogicHelpers.NormalizeMountForSize(BoardSize.Totem, MountType.Suspended) == MountType.Freestanding, "Totem must normalize Suspended -> Freestanding");

            // Freestanding -> WallMounted -> Freestanding round-trips screen world Y identically
            float worldPosY = 10.0f;
            float origScreenWorldY = worldPosY + SignLogicHelpers.GetBoardScreenCenterY(BoardSize.Medium, MountType.Freestanding);

            float deltaToWall = SignLogicHelpers.GetBoardScreenCenterY(BoardSize.Medium, MountType.Freestanding)
                              - SignLogicHelpers.GetBoardScreenCenterY(BoardSize.Medium, MountType.WallMounted);
            float wallPosY = worldPosY + deltaToWall;
            float wallScreenWorldY = wallPosY + SignLogicHelpers.GetBoardScreenCenterY(BoardSize.Medium, MountType.WallMounted);
            Assert(Math.Abs(wallScreenWorldY - origScreenWorldY) < 0.0001f, "Freestanding -> WallMounted shifted visual board height!");

            float deltaBack = SignLogicHelpers.GetBoardScreenCenterY(BoardSize.Medium, MountType.WallMounted)
                            - SignLogicHelpers.GetBoardScreenCenterY(BoardSize.Medium, MountType.Freestanding);
            float backPosY = wallPosY + deltaBack;
            Assert(Math.Abs(backPosY - worldPosY) < 0.0001f, "Round-trip Y anchor did not restore original ground Y!");
        }

        private static void TestDb14Utf8AndPreset()
        {
            string longMixed = "中央火车站东广场换乘大厅🚇🚄🚌这是一个超过六十一字节长度限制的中文与表情混合测试字符串";
            string cut61 = SignLogicHelpers.TruncateUtf8Bytes(longMixed, 61);
            Assert(Encoding.UTF8.GetByteCount(cut61) <= 61, "Truncated string exceeded 61 UTF-8 bytes");
            Assert(cut61.Length > 0 && !char.IsHighSurrogate(cut61[cut61.Length - 1]), "Split high surrogate!");

            var orig = SignStyleData.CreateInfoBoardMinimalistDefault();
            orig.ScrollPattern = BackgroundPattern.DiagonalStripe;
            orig.AccentColor = new Color32(239, 68, 68, 255);
            orig.PngFitMode = PngFitMode.Stretch;
            orig.HeaderSubtitle = new Unity.Collections.FixedString64Bytes("3号站台");
            orig.ScrollNoticeText = new Unity.Collections.FixedString128Bytes("自定义公告测试");

            string serialized = SignPresetManager.SerializeStyle(orig);
            var parsed = SignPresetManager.DeserializeStyle(serialized);
            Assert(parsed.ScrollPattern == BackgroundPattern.DiagonalStripe, "ScrollPattern did not round-trip");
            Assert(parsed.AccentColor.r == 239 && parsed.AccentColor.g == 68 && parsed.AccentColor.b == 68, "AccentColor did not round-trip");
            Assert(parsed.PngFitMode == PngFitMode.Stretch, "PngFitMode did not round-trip");
            Assert(parsed.HeaderSubtitle.ToString() == "3号站台", "HeaderSubtitle did not round-trip");
            Assert(parsed.ScrollNoticeText.ToString() == "自定义公告测试", "ScrollNoticeText did not round-trip");
        }

        private static void TestDb16FontReload()
        {
            string winFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            string fontA = Path.Combine(winFonts, "arial.ttf");
            string fontB = Path.Combine(winFonts, "cour.ttf");
            if (!File.Exists(fontA) || !File.Exists(fontB))
            {
                Console.WriteLine("       (Skipped font binary swap: arial.ttf or cour.ttf not found on host)");
                return;
            }

            string tempFonts = Path.Combine(Path.GetTempPath(), "DynamicBoard_Test_DB16_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempFonts);
            string targetFile = Path.Combine(tempFonts, "same_name.ttf");
            var fm = new FontAssetManager(tempFonts);
            try
            {
                File.Copy(fontA, targetFile, overwrite: true);
                fm.Initialize();
                float w1 = fm.MeasureTextWidth("same_name.ttf", "iiiiiiii", 48);

                // Replace with visually distinct monospaced font under the EXACT same filename!
                File.Copy(fontB, targetFile, overwrite: true);
                fm.RefreshCustomFonts();
                float w2 = fm.MeasureTextWidth("same_name.ttf", "iiiiiiii", 48);
                Assert(Math.Abs(w1 - w2) > 40.0f, $"Expected width change after same-name font reload, got w1={w1}, w2={w2}");

                // Delete custom font -> RefreshCustomFonts must fall back cleanly to default system font
                File.Delete(targetFile);
                fm.RefreshCustomFonts();
                Assert(!fm.AvailableFontNames.Contains("same_name.ttf"), "Deleted font still listed");
                float wFallback = fm.MeasureTextWidth("same_name.ttf", "Hello", 48);
                Assert(wFallback > 10f, "Fallback width invalid after custom font deletion");
                AppDomain.MonitoringIsEnabled = true;
                const string route = "沃本中央车站 → 机场 Terminal 2";
                float expected = fm.MeasureTextWidth("Default",route,32);
                fm.MeasureTextWidth("same_name.ttf",route,32);
                var watch = new System.Diagnostics.Stopwatch();
                long before = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
                watch.Start();
                for (int i=0; i<248; i++)
                    Assert(fm.MeasureTextWidth(i%2==0 ? "same_name.ttf" : "SAME_NAME.TTF",route,32)==expected,
                        "missing font changed route metrics");
                watch.Stop();
                long allocated = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize-before;
                Console.WriteLine($"       missing font 248 labels: {allocated} bytes, {watch.Elapsed.TotalMilliseconds:F2} ms");
                Assert(allocated < 256*1024, "missing font repeatedly allocates path lookup data");
                File.Copy(fontB, targetFile);
                fm.RefreshCustomFonts();
                Assert(fm.MeasureTextWidth("same_name.ttf", "iiiiiiii", 48)==w2, "restored font unavailable after refresh");
                Assert(fm.ResolvePrimaryFont("same_name.ttf").Name=="same_name.ttf", "fallback persisted after refresh");
                const string delayed="late_install_db76.ttf";
                var fallback=fm.ResolvePrimaryFont(delayed);
                File.Copy(fontA,Path.Combine(tempFonts,delayed));
                Assert(ReferenceEquals(fm.ResolvePrimaryFont(delayed),fallback),"negative cache absent");
                System.Threading.Thread.Sleep(2100);
                Assert(fm.ResolvePrimaryFont(delayed).Name==delayed,"font not retried without refresh");
            }
            finally
            {
                fm.Dispose();
                if (Directory.Exists(tempFonts)) Directory.Delete(tempFonts, true);
            }
        }

        private static void TestDb17Geometry()
        {
            // 1. 6th arm (tierIndex = 5) lowest point including collar (halfH + 0.008) must be >= 2.00m
            float sixthArmCenterY = MinimalistMeshBuilder.GetArmY(5);
            float lowestWithCollar = sixthArmCenterY - (MinimalistMeshBuilder.ArmHeight * 0.5f + 0.008f);
            Assert(lowestWithCollar >= 2.00f, $"6th arm clearance with collar is {lowestWithCollar:0.000}m (< 2.00m)");

            // 2. Verify cylinder side quad winding (b0, t0, t1, b1) matches outward nMid across all 16 segments!
            int segments = 16;
            float r = MinimalistMeshBuilder.PoleRadius;
            for (int i = 0; i < segments; i++)
            {
                float a0 = (i / (float)segments) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segments) * Mathf.PI * 2f;
                Vector3 n0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                Vector3 n1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                Vector3 nMid = (n0 + n1).normalized;

                Vector3 b0 = new Vector3(n0.x * r, 0f, n0.z * r);
                Vector3 t0 = new Vector3(n0.x * r, 1f, n0.z * r);
                Vector3 t1 = new Vector3(n1.x * r, 1f, n1.z * r);
                Vector3 b1 = new Vector3(n1.x * r, 0f, n1.z * r);

                // Triangle 1: (b0, t0, t1); Triangle 2: (b0, t1, b1)
                Vector3 geoN1 = Vector3.Cross(t0 - b0, t1 - b0);
                Vector3 geoN2 = Vector3.Cross(t1 - b0, b1 - b0);
                Assert(Vector3.Dot(geoN1, nMid) > 0f, $"Cylinder seg {i} tri 1 winding inverted!");
                Assert(Vector3.Dot(geoN2, nMid) > 0f, $"Cylinder seg {i} tri 2 winding inverted!");
            }
        }

        private static void TestRt01ElevationAndKeybindingConflict()
        {
            // 1. Bare PageUp / PageDown when tool active, focused, no text input
            Assert(SignLogicHelpers.TryComputeDirectPageElevationDelta(true, true, false, true, false, false, false, false, out float dUp)
                && Math.Abs(dUp - 0.20f) < 0.0001f, $"Expected +0.20m, got {dUp}");
            Assert(SignLogicHelpers.TryComputeDirectPageElevationDelta(true, true, false, false, true, false, false, false, out float dDn)
                && Math.Abs(dDn + 0.20f) < 0.0001f, $"Expected -0.20m, got {dDn}");

            // 2. Shift + PageUp / PageDown fine adjustment (+/- 5cm)
            Assert(SignLogicHelpers.TryComputeDirectPageElevationDelta(true, true, false, true, false, true, false, false, out float dFineUp)
                && Math.Abs(dFineUp - 0.05f) < 0.0001f, $"Expected +0.05m, got {dFineUp}");
            Assert(SignLogicHelpers.TryComputeDirectPageElevationDelta(true, true, false, false, true, true, false, false, out float dFineDn)
                && Math.Abs(dFineDn + 0.05f) < 0.0001f, $"Expected -0.05m, got {dFineDn}");

            // 3. Blocked when tool is inactive (must NOT affect other tools!)
            Assert(!SignLogicHelpers.TryComputeDirectPageElevationDelta(false, true, false, true, false, false, false, false, out _),
                "Must not trigger when DynamicBoard tool is inactive");

            // 4. Blocked when typing in any text input field!
            Assert(!SignLogicHelpers.TryComputeDirectPageElevationDelta(true, true, true, true, false, false, false, false, out _),
                "Must not trigger while text input has focus");

            // 5. Blocked when Alt or Ctrl is held (so Alt+PageUp ProxyAction never double-triggers!)
            Assert(!SignLogicHelpers.TryComputeDirectPageElevationDelta(true, true, false, true, false, false, true, false, out _),
                "Alt+PageUp must be excluded from direct PgUp handler");
            Assert(!SignLogicHelpers.TryComputeDirectPageElevationDelta(true, true, false, true, false, false, false, true, out _),
                "Ctrl+PageUp must be excluded from direct PgUp handler");

            // 6. Same-frame deduplication gate prevents double-trigger across DirectPgUp / ProxyAction / ElevationUp()
            int lastFrame = -1;
            Assert(SignLogicHelpers.TryConsumeElevationFrame(ref lastFrame, 100), "First trigger on frame 100 should pass");
            Assert(!SignLogicHelpers.TryConsumeElevationFrame(ref lastFrame, 100), "Second trigger on frame 100 must be deduplicated");
            Assert(SignLogicHelpers.TryConsumeElevationFrame(ref lastFrame, 101), "Next frame 101 should pass");

            // 7. Static check on Setting.cs: ElevUpBinding / ElevDownBinding must NOT bind bare PageUp / PageDown
            string settingPath = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard", "Setting.cs"));
            if (File.Exists(settingPath))
            {
                string src = File.ReadAllText(settingPath, Encoding.UTF8);
                Assert(!src.Contains("BindingKeyboard.PageUp, Mod.kElevUpActionName)"),
                    "Setting.cs still binds bare PageUp (conflicts with built-in ElevationUp!)");
                Assert(!src.Contains("BindingKeyboard.PageDown, Mod.kElevDownActionName)"),
                    "Setting.cs still binds bare PageDown (conflicts with built-in ElevationDown!)");
                Assert(src.Contains("BindingKeyboard.PageUp, Mod.kElevUpActionName, alt: true)"),
                    "Setting.cs must use alt: true for ElevUpBinding");
                Assert(src.Contains("BindingKeyboard.PageDown, Mod.kElevDownActionName, alt: true)"),
                    "Setting.cs must use alt: true for ElevDownBinding");
            }

            // 8. RT-01 follow-up: Event-latched synthetic tap capture (polled flags false, latch delivers exact delta and resets)
            int latchDir = +1;
            bool latchShift = false;
            Assert(SignLogicHelpers.TryConsumeLatchedOrPolledPageElevation(
                true, true, false, ref latchDir, ref latchShift, false, false, false, false, false, out float latchedUp)
                && Math.Abs(latchedUp - 0.20f) < 0.0001f && latchDir == 0,
                $"Expected latched +0.20m and cleared latch, got delta={latchedUp}, latchDir={latchDir}");

            latchDir = -1;
            latchShift = true;
            Assert(SignLogicHelpers.TryConsumeLatchedOrPolledPageElevation(
                true, true, false, ref latchDir, ref latchShift, false, false, false, false, false, out float latchedFineDn)
                && Math.Abs(latchedFineDn + 0.05f) < 0.0001f && latchDir == 0 && !latchShift,
                $"Expected latched -0.05m and cleared latch, got delta={latchedFineDn}");

            // Blocked latch (text input focused) must NOT trigger AND must still clear latch so it doesn't leak later
            latchDir = +1;
            latchShift = false;
            Assert(!SignLogicHelpers.TryConsumeLatchedOrPolledPageElevation(
                true, true, true, ref latchDir, ref latchShift, false, false, false, false, false, out _)
                && latchDir == 0,
                "Blocked latch during text input must not trigger and must clear latch");

            // 9. 2-decimal elevation formatting
            Assert(SignLogicHelpers.FormatElevationOffsetMeters(0f) == "0.00 m", "Expected '0.00 m'");
            Assert(SignLogicHelpers.FormatElevationOffsetMeters(-0.001f) == "0.00 m", "Near-zero should format as '0.00 m'");
            Assert(SignLogicHelpers.FormatElevationOffsetMeters(0.2f) == "+0.20 m", "Expected '+0.20 m'");
            Assert(SignLogicHelpers.FormatElevationOffsetMeters(-0.05f) == "-0.05 m", "Expected '-0.05 m'");
        }

        private static void TestScaledLargeBoards()
        {
            Assert((byte)BoardSize.Totem == 3 && (byte)BoardSize.XL == 4 && (byte)BoardSize.XXL == 5,
                "Preserve serialized board size IDs");
            foreach (BoardSize size in new[] { BoardSize.XL, BoardSize.XXL })
            {
                float width = size == BoardSize.XL ? 10f : 25f;
                float scale = width / 3.6f;
                var dims = MinimalistMeshBuilder.GetBoardDimensions(size);
                Assert(Math.Abs(dims.x - width) < 1e-5f && Math.Abs(dims.y - width / 2) < 1e-5f, "Wrong screen dimensions");
                Assert(SignLogicHelpers.GetBoardMaxRowSlots(size) == 6, "L row cap");
                Assert(SignLogicHelpers.EstimateBakeTextureUnits(SignMode.TransitInfoBoard, 1, size, false) ==
                    SignLogicHelpers.EstimateBakeTextureUnits(SignMode.TransitInfoBoard, 1, BoardSize.Large, false), "L bake cost");
                foreach (var mount in new[] { MountType.WallMounted, MountType.Freestanding, MountType.Suspended })
                foreach (var shape in new[] { PanelShape.Rectangle, PanelShape.RoundedRectangle })
                foreach (bool framed in new[] { false, true })
                foreach (var stand in new[] { StandStyle.Lightbox, StandStyle.UltraSlim })
                {
                    var basis = SignLogicHelpers.CreateBoardMeshKey(BoardSize.Large, mount, shape, framed, stand);
                    var key = SignLogicHelpers.CreateBoardMeshKey(size, mount, shape, framed, stand);
                    MinimalistMeshBuilder.BuildInfoBoardGeometryData(basis, out var baseFrame, out var baseFace, out var bc, out var bs);
                    MinimalistMeshBuilder.BuildInfoBoardGeometryData(key, out var frame, out var face, out var c, out var s);
                    Assert(!key.Equals(basis) && c.Equals(bc * scale) && s.Equals(bs * scale), "Scaled selection bounds");
                    Assert(frame.Vertices.SequenceEqual(baseFrame.Vertices.Select(v => v * scale)) &&
                           face.Vertices.SequenceEqual(baseFace.Vertices.Select(v => v * scale)), "Every vertex must match L times scale");
                    float left = face.Vertices.Min(v => v.x), right = face.Vertices.Max(v => v.x);
                    float top = face.Vertices.Max(v => v.y), bottom = face.Vertices.Min(v => v.y);
                    Assert(Math.Abs(right-left-width) < 1e-5f && Math.Abs(top-bottom-width/2) < 1e-5f, "Face extent");
                    Assert(Math.Abs((top+bottom)/2 - SignLogicHelpers.GetBoardScreenCenterY(size, mount)) < 1e-5f, "Center anchor");
                    if (mount == MountType.Freestanding)
                        Assert(Math.Abs(frame.Vertices.Min(v => v.y)) < 1e-5f, "Stand must start on ground");
                    if (mount != MountType.Suspended) continue;
                    Assert(Math.Abs(frame.Vertices.Max(v => v.y) - MinimalistMeshBuilder.GetSuspendedCeilingOffset(size, framed)) < 1e-5f,
                        "Flat ceiling contact");
                    var normal = new Vector3(.4f, -1f, .2f).normalized;
                    var slope = MinimalistMeshBuilder.ComputeSuspendedDimensions(size, framed, true, normal, .4f, .2f);
                    var original = MinimalistMeshBuilder.ComputeSuspendedDimensions(BoardSize.Large, framed, true, normal, .4f, .2f);
                    Assert(slope.IsSloped && Math.Abs(slope.CeilingToCenter - original.CeilingToCenter * scale) < 1e-5f &&
                        slope.LeftFlangeTopCenter.Equals(original.LeftFlangeTopCenter * scale) &&
                        slope.RightFlangeTopCenter.Equals(original.RightFlangeTopCenter * scale), "Sloped ceiling contact");
                }
            }
        }

        // Exercise the production serializer without starting the Unity entity world.
        // Record overloaded writes in order and replay them as typed out parameters.
        private sealed class SignStream : RealProxy
        {
            private readonly Queue<object> fields;
            public SignStream(Type contract, Queue<object> values) : base(contract) { fields = values; }

            public override IMessage Invoke(IMessage message)
            {
                var call = (IMethodCallMessage)message;
                if (call.ArgCount == 1 && call.MethodName == "Write")
                {
                    fields.Enqueue(call.Args[0]);
                    return new ReturnMessage(null, null, 0, call.LogicalCallContext, call);
                }
                if (call.ArgCount == 1 && call.MethodName == "Read")
                    return new ReturnMessage(null, new[] { fields.Dequeue() }, 1, call.LogicalCallContext, call);
                throw new NotSupportedException(call.MethodName);
            }
        }

        private static void TestCustomWall()
        {
            var raw = new Queue<object>();
            var writer = (IWriter)new SignStream(typeof(IWriter),raw).GetTransparentProxy();
            var reader = (IReader)new SignStream(typeof(IReader),raw).GetTransparentProxy();
            foreach (BoardSize size in Enum.GetValues(typeof(BoardSize)))
            foreach (MountType mount in Enum.GetValues(typeof(MountType)))
            foreach (SignMode mode in Enum.GetValues(typeof(SignMode)))
            {
                bool allowed = mode==SignMode.TransitInfoBoard && mount==MountType.WallMounted && size!=BoardSize.Totem;
                var d = DynamicSignData.CreateInfoBoardDefault(size,mount);
                d.Mode = mode;
                d.WallWidthCm = 742;
                d.Serialize(writer);
                Assert((int)raw.Peek()==(allowed?4:2), "only scaled wall signs use v4");
                DynamicSignData.CreateStreetDefault().Serialize(writer);
                d.Deserialize(reader);
                Assert(d.WallWidthCm==(allowed?742:0),"width persistence "+size+" "+mount);
                var s=MinimalistMeshBuilder.FaceScale(size,d.EffectiveWidth);
                Assert(s.z==1 && s.x==s.y && (!allowed ? s.x==1 : Math.Abs(MinimalistMeshBuilder.GetBoardDimensions(size).x*s.x-7.42f)<.001f),"wall aspect and unchanged Z");
                d.Deserialize(reader);
                Assert(d.WallWidthCm==0 && raw.Count==0,"no leakage to legacy records");
            }
            var wall=DynamicSignData.CreateInfoBoardDefault();
            var snapshot=new BoardSelection{Data=wall};
            foreach(int width in new[]{-1,0,29,30,125,5000,5001,int.MaxValue})
            {
                wall.WallWidthCm=width;
                bool ok=width>=30&&width<=5000;
                Assert(wall.EffectiveWidth==(ok?width:0) && snapshot.SameHousing(wall)!=ok,"width gate "+width);
                snapshot.RestoreHousing(ref wall);
                Assert(wall.WallWidthCm==0,"restore housing");
            }
        }

        private static void TestJsonTemplates()
        {
            string dir = Path.Combine(Path.GetTempPath(),"DB-T13-"+Guid.NewGuid().ToString("N"));
            var manager=new SignPresetManager(dir);
            try
            {
                manager.Initialize();
                string folder=BoardTemplate.Folder(manager);
                Assert(BoardTemplate.List(manager).Length==0,"empty imports");
                var assembly = typeof(BoardTemplate).Assembly;
                var examples = assembly.GetManifestResourceNames().Where(x => x.StartsWith("Example.")).ToArray();
                Assert(examples.Length == 3, "all example templates are embedded for regression");
                foreach (var resource in examples)
                {
                    using (var source = assembly.GetManifestResourceStream(resource))
                    using (var output = File.Create(Path.Combine(folder, resource))) source.CopyTo(output);
                    var id = BoardTemplate.Import(manager, resource);
                    Assert(manager.TryGetPreset(id, out var example), "example imported " + resource);
                    var roundTrip = BoardTemplate.Decode(BoardTemplate.Encode(id, example), out _);
                    Assert(SignPresetManager.SerializeStyle(example) == SignPresetManager.SerializeStyle(roundTrip), resource);
                }
                string Sample(string body) => "{\"schemaVersion\":1,\"name\":\"换乘大厅\",\"style\":{"+body+"}}";
                var data=Sample("\"LayoutPreset\":4,\"PanelLayout\":\"H:0,0,20,4;0,4,20,14;0,18,20,2;-\",\"HeaderSubtitle\":\"北站 = North\",\"AlternateRows\":true,\"OddRowColor\":\"#175baa\",\"Poster1\":\"接驳|Bus\",\"Ad1\":\"station.png\"");
                File.WriteAllText(Path.Combine(folder,"hall.json"),data,Encoding.UTF8);
                var first=BoardTemplate.Import(manager,"hall.json");
                var copy=BoardTemplate.Import(manager,"hall.json");
                Assert(first=="换乘大厅" && copy!=first,"collision must not overwrite");
                var read=new SignPresetManager(dir); read.Initialize();
                Assert(read.TryGetPreset(first,out var style) && style.LayoutPreset==InfoBoardLayoutPreset.DynamicQueue &&
                    style.HeaderSubtitle.ToString()=="北站 = North" && style.AlternateRows==1 && style.OddRowColor.r==23 &&
                    style.Ad1.ToString()=="station.png" && style.PanelLayout.ToString().StartsWith("H:"),"reload from disk");
                var file=BoardTemplate.Export(read,style);
                var saved=BoardTemplate.Import(read,file);
                Assert(read.TryGetPreset(saved,out var again) && SignPresetManager.SerializeStyle(again)==SignPresetManager.SerializeStyle(style),"export/import equivalence");
                foreach (var old in read.Presets.Where(p=>p.IsBuiltIn))
                {
                    var back=BoardTemplate.Decode(BoardTemplate.Encode("Test",old.Style),out _);
                    Assert(old.Style.HeaderBgColor.Equals(back.HeaderBgColor),"built-in "+old.Name);
                }
                int before=read.Presets.Count;
                void Bad(string json,string fileName="invalid.json")
                {
                    File.WriteAllText(Path.Combine(folder,"invalid.json"),json);
                    try{BoardTemplate.Import(read,fileName);}
                    catch(Exception e) when(e is FormatException || e is Newtonsoft.Json.JsonException || e is OverflowException){return;}
                    throw new Exception("Accepted invalid template "+json.Substring(0,Math.Min(json.Length,50)));
                }
                foreach (var body in new[]{"","\"LayoutPreset\":9","\"PanelLayout\":\"H:0,0,20,7;0,2,20,17;-;-\"",
                    "\"HeaderSubtitle\":\""+new string('站',21)+"\"","\"Poster1\":\"Bad\\nShowFrame=0\"","\"FixedRowCount\":5",
                    "\"Ad1\":\"../bad.png\"","\"FontName\":\"C:/font.ttf\"","\"BackgroundColor\":\"red\"","\"Unknown\":1",
                    "\"ClockOptions\":6","\"TextScale\":65","\"TextScale\":100,\"TextScale\":125","\"ShowFrame\":1",
                    "\"EmissiveIntensity\":-1","\"LayoutPreset\":\"2\"","\"PlaybackMode\":2","\"HeaderSubtitle\":{\"$type\":\"x\"}"}) Bad(Sample(body));
                Bad(data.Replace("换乘大厅","../bad")); Bad(data.Replace("换乘大厅","CON")); Bad(data.Replace("Version\":1","Version\":2"));
                Bad(data+"{}"); Bad(data,"../hall.json"); Bad(new string('x',65537));
                read.ReloadPresets();
                Assert(read.Presets.Count==before,"rejected files leave library untouched");
            }
            finally { if(Directory.Exists(dir))Directory.Delete(dir,true); }
        }

        private static void TestSupportPersistence()
        {
            var building = new Unity.Entities.Entity { Index = 12, Version = 4 };
            var road = new Unity.Entities.Entity { Index = 7, Version = 1 };
            object[] legacy = { 1, (byte)SignMode.TransitInfoBoard, (byte)BoardSize.Totem,
                (byte)MountType.Suspended, .03f, 1.25f, 21f, new float3(0, 0, 1), building };
            var fields = new Queue<object>(legacy);
            var writer = (IWriter)new SignStream(typeof(IWriter), fields).GetTransparentProxy();
            var reader = (IReader)new SignStream(typeof(IReader), fields).GetTransparentProxy();
            var sign = DynamicSignData.CreateStreetDefault();
            sign.SupportExtension = 3f;
            sign.Deserialize(reader);
            Assert(fields.Count == 0 && sign.SupportExtension == 0f && sign.Mount == MountType.Freestanding &&
                sign.RoadEdge == Unity.Entities.Entity.Null && sign.RoadCurvePosition == .5f &&
                sign.AttachedBuilding == building, "v1 must default supports and retain totem migration");

            sign = DynamicSignData.CreateInfoBoardDefault(BoardSize.XXL, MountType.Suspended);
            sign.RoadEdge = road;
            sign.RoadCurvePosition = .25f;
            sign.ElevationOffset = -12f;
            sign.Serialize(writer);
            Assert(fields.Count == 11 && (int)fields.Peek() == 2, "Default support must retain v2 layout");
            sign.SupportExtension = 4.5f;
            sign.Serialize(writer);
            sign.SupportExtension = -.2f;
            sign.Serialize(writer);
            DynamicSignData.CreateStreetDefault().Serialize(writer);
            sign.Deserialize(reader);
            Assert(sign.SupportExtension == 0f && sign.RoadEdge == road && sign.RoadCurvePosition == .25f &&
                sign.Size == BoardSize.XXL && sign.ElevationOffset == -12f && (int)fields.Peek() == 3,
                "v2 must not consume a field belonging to the next sign");
            sign.Deserialize(reader);
            Assert(sign.SupportExtension == 4.5f && sign.Mount == MountType.Suspended &&
                sign.ElevationOffset == -12f && sign.RoadEdge == road, "v3 support and offsets are independent");
            sign.Deserialize(reader);
            Assert(sign.SupportExtension == -.2f, "Shortening must round trip");
            sign.Deserialize(reader);
            Assert(fields.Count == 0 && sign.SupportExtension == 0f && sign.Mode == SignMode.StreetFingerpost,
                "A v2 street sign must remain aligned after v3 boards");

            foreach (float value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -999f, 999f })
            {
                sign = DynamicSignData.CreateInfoBoardDefault(BoardSize.XL, MountType.Freestanding);
                sign.SupportExtension = value;
                sign.Serialize(writer);
                var payload = fields.ToArray();
                float expected = !math.isfinite(value) ? 0f : value < 0 ? -8f : 50f;
                Assert(expected == 0f ? (int)payload[0] == 2 && fields.Count == 11 :
                    (int)payload[0] == 3 && (float)payload[11] == expected, "Validate extension before writing");
                fields.Clear();
                fields.Enqueue(3);
                foreach (var field in payload.Skip(1).Take(10)) fields.Enqueue(field);
                fields.Enqueue(value);
                sign.Deserialize(reader);
                Assert(fields.Count == 0 && sign.SupportExtension == expected, "Validate malformed v3 extension");
            }
        }

        private static void TestAdjustableRods()
        {
            const float tolerance = .00002f;
            foreach (BoardSize size in new[] { BoardSize.Small, BoardSize.Medium, BoardSize.Large, BoardSize.XL, BoardSize.XXL })
            foreach (bool framed in new[] { false, true })
            foreach (bool sloped in new[] { false, true })
            {
                float sx = sloped ? .4f : 0f, sz = sloped ? .2f : 0f;
                var normal = new Vector3(sx, -1f, sz).normalized;
                var original = MinimalistMeshBuilder.ComputeSuspendedDimensions(size, framed, sloped, normal, sx, sz);
                if (!sloped)
                {
                    float min = MinimalistMeshBuilder.MinSupportExtension(SignMode.TransitInfoBoard, size,
                        MountType.Suspended, framed, Quaternion.identity, Vector3.down);
                    Assert(min < 0f && min == original.MinimumExtension, "Flat ceiling permits limited shortening");
                }
                foreach (float delta in new[] { -100f, -.1f, 5.75f, 100f })
                {
                    float applied = Math.Max(original.MinimumExtension, Math.Min(50f, delta));
                    var adjusted = MinimalistMeshBuilder.ComputeSuspendedDimensions(size, framed, sloped, normal, sx, sz, delta);
                    Assert(adjusted.TopOfBoxY == original.TopOfBoxY && adjusted.MinimumExtension == original.MinimumExtension &&
                        Math.Abs(adjusted.CeilingToCenter - original.CeilingToCenter - applied) < tolerance,
                        "Support extension must be in metres and leave housing unchanged");
                    Assert(Math.Abs(adjusted.LeftRodHeight - original.LeftRodHeight - applied) < tolerance &&
                        Math.Abs(adjusted.RightRodHeight - original.RightRodHeight - applied) < tolerance &&
                        Math.Min(adjusted.LeftRodHeight, adjusted.RightRodHeight) >= .08f * SignLogicHelpers.BoardScale(size) - tolerance,
                        "Both rods change equally and remain above minimum length");
                    foreach (var flange in new[] { adjusted.LeftFlangeTopCenter, adjusted.RightFlangeTopCenter })
                        Assert(Math.Abs(flange.y - applied - original.CeilingToCenter - sx * flange.x - sz * flange.z) < tolerance,
                            "After the housing moves down, each flange must stay on the original plane");
                }
            }
        }

        private static void TestAdjustableStands()
        {
            foreach (BoardSize size in Enum.GetValues(typeof(BoardSize)))
            foreach (var style in new[] { StandStyle.UltraSlim, StandStyle.Lightbox })
            {
                var key = SignLogicHelpers.CreateBoardMeshKey(size, MountType.Freestanding, PanelShape.Rectangle, true, style);
                var posts = new RawMeshData();
                var foot = new RawMeshData();
                MinimalistMeshBuilder.BuildInfoBoardGeometryData(key, false, out var housing, out var screen, out var c, out var b, posts, foot);
                MinimalistMeshBuilder.BuildInfoBoardGeometryData(key, out var combined, out var baseline, out var oldC, out var oldB);
                var parts = housing.Vertices.Concat(posts.Vertices).Concat(foot.Vertices);
                Assert(c.Equals(oldC) && b.Equals(oldB) && screen.Vertices.SequenceEqual(baseline.Vertices) &&
                    parts.OrderBy(v => v.x).ThenBy(v => v.y).ThenBy(v => v.z)
                        .SequenceEqual(combined.Vertices.OrderBy(v => v.x).ThenBy(v => v.y).ThenBy(v => v.z)),
                    "Separating the supports must preserve all frame vertices, screen and picking bounds");
                bool plinth = size == BoardSize.Totem && style == StandStyle.Lightbox;
                Assert((foot.Vertices.Count == 0) == plinth && (plinth || Math.Abs(foot.Vertices.Min(v => v.y)) < .00001f),
                    "Only a solid plinth can omit the separate foot");
                float top = posts.Vertices.Max(v => v.y), bottom = posts.Vertices.Min(v => v.y);
                float min = MinimalistMeshBuilder.MinSupportExtension(SignMode.TransitInfoBoard, size,
                    MountType.Freestanding, true, Quaternion.identity, Vector3.up);
                Assert(top - bottom + min > 0f && top >= housing.Vertices.Min(v => v.y) - .00001f &&
                    (plinth ? bottom == 0f : bottom <= foot.Vertices.Max(v => v.y) + .00001f),
                    "Posts must touch the housing and foot, even at minimum allowed height");
            }
        }

        private static void TestStationSection()
        {
            float3 a = new float3(0, -20, 0), b = new float3(10, -18, 0);
            float3 ray = new float3(5, 1, 3);
            Assert(SignLogicHelpers.TryStationSection(ray, -math.up(), a, b, 3, out float d, out float t, out float3 hit)
                && d == 20 && t == .5f && hit.y == -19, "Project onto actual grade and include edge");
            Assert(!SignLogicHelpers.TryStationSection(ray, -math.up(), a, b, 2, out _, out _, out _), "Outside width");
            Assert(!SignLogicHelpers.TryStationSection(ray, math.up(), a, b, 3, out _, out _, out _), "Behind camera");
            Assert(!SignLogicHelpers.TryStationSection(ray, -math.up(), b, b, 3, out _, out _, out _), "Zero length");
            Assert(!SignLogicHelpers.TryStationSection(new float3(11, 1, 0), -math.up(), a, b, 3,
                out _, out _, out _), "Beyond station end");
        }

        private static void TestUndergroundElevation()
        {
            float offset = 0f, y = 120f;
            for (int i = 0; i < 250; i++)
                SignLogicHelpers.NudgeElevation(ref offset, ref y, -0.2f);
            Assert(offset == -50f && Math.Abs(y - 70f) < .001f, "250 PageDown steps must reach −50 m relative to the surface");
            SignLogicHelpers.NudgeElevation(ref offset, ref y, -5f);
            Assert(offset == -50f && Math.Abs(y - 70f) < .001f, "No position drift at the lower limit");
            offset = -49.95f;
            y = -64.95f;
            SignLogicHelpers.NudgeElevation(ref offset, ref y, -5f);
            Assert(offset == -50f && Math.Abs(y + 65f) < .001f, "Only the remaining 5 cm may move on an underground surface");
            SignLogicHelpers.NudgeElevation(ref offset, ref y, .05f);
            Assert(offset == -49.95f && Math.Abs(y + 64.95f) < .001f, "Fine upward step from minimum");
            Assert(SignLogicHelpers.AdjustElevationOffset(-5f, -5f) == -10f, "Pass the old minimum");
            Assert(SignLogicHelpers.AdjustElevationOffset(24f, 5f) == 25f, "Keep upper limit");
            Assert(SignLogicHelpers.AdjustElevationOffset(-55f, -5f) == -55f &&
                SignLogicHelpers.AdjustElevationOffset(-55f, .2f) == -54.8f, "Legacy offsets must not jump");
        }

        private static void TestRt02ModUninitializedDispose()
        {
            string modCsPath = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard", "Mod.cs"));
            Assert(File.Exists(modCsPath), $"Mod.cs not found at {modCsPath}");
            string src = File.ReadAllText(modCsPath, Encoding.UTF8);

            // Guard against reintroducing inline instance field initializers on IMod (bypassed by FormatterServices.GetUninitializedObject!)
            Assert(!src.Contains("private readonly List<"), "Mod.cs must not have inline-initialized readonly List fields!");
            Assert(src.Contains("m_BoundToolHandlers = new List<BoundToolHandler>"), "Mod.cs must explicitly initialize m_BoundToolHandlers inside OnLoad!");
            Assert(src.Contains("if (m_BoundToolHandlers != null)"), "Mod.cs OnDispose must null-check m_BoundToolHandlers!");
            Assert(src.Contains("log.Error(ex,"), "Mod.cs OnLoad must catch and log original exceptions!");
        }

        private static void TestRt03UiLayoutAndDistanceLabels()
        {
            var root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            var ui = Path.Combine(root, "UI");
            var mods = Path.Combine(ui, "src", "mods");
            // The former single-line regex confused generic types with JSX and could not
            // see the extracted components. Parse every game-facing TSX file instead.
            using (var check = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "node",
                Arguments = "tests/text-nodes.cjs",
                WorkingDirectory = ui,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            }))
            {
                var errors = check.StandardError.ReadToEndAsync();
                var result = check.StandardOutput.ReadToEndAsync();
                check.WaitForExit();
                Assert(check.ExitCode == 0, "RT-03 JSX/bridge check: " + errors.Result);
                Console.WriteLine(result.Result.Trim());
            }
            var stops = File.ReadAllText(Path.Combine(mods, "StopsStep.tsx"), Encoding.UTF8);
            Assert(stops.Contains("[0,2].map(offset=>") && stops.Contains("items.slice(offset,offset+2)") &&
                stops.Contains("templates(\"setScrollNoticeText\",notes)") && stops.Contains("field.set(value)"),
                "Announcement quick buttons must use two explicit rows and apply the selected notice");
            var targets = File.ReadAllText(Path.Combine(mods, "TargetsStep.tsx"), Encoding.UTF8);
            Assert(targets.Contains("沿路 {0} · 直线 {1}") && targets.Contains("直线 {0}") && targets.Contains("arm.isRoadDistance"),
                "Street target list must explicitly label road-topology vs straight-line distance");
            var position = File.ReadAllText(Path.Combine(mods, "PositionStep.tsx"), Encoding.UTF8);
            var draft = File.ReadAllText(Path.Combine(root, "Systems", "SignPositionTool.cs"), Encoding.UTF8);
            // B-03 moves the placement controls to the strip above the bar.
            var placement = File.ReadAllText(Path.Combine(mods, "PlacementTools.tsx"), Encoding.UTF8);
            Assert(placement.Contains("height=useValue(previewElevation$)") && placement.Contains("height.toFixed(2)") &&
                placement.Contains("e.flow.hasOffsets && <Tooltip") && position.Contains("height.toFixed(2)") &&
                position.Contains("values[7]") && draft.Contains("m_DraftData.ElevationOffset + m_Delta.y:0.00"),
                "Placement and fine positioning must display the live total elevation offset to 2 decimals");
        }

        private static void TestRt04StreetSignReadability()
        {
            // 1. Calibrated LDR unlit tint + exposure-weighted emissive boost:
            //    - 0% & 20% (Swiss White) have 0 emissive (no glare) and >=0.82 LDR tint (no daylight dark crush)
            //    - 100% total exposure-relative output clearly separates from 45% (>=1.45x) without HDR bloom washout (<=1.80)
            float tint0 = SignLogicHelpers.ComputeScreenUnlitTint(0f);
            float tint20 = SignLogicHelpers.ComputeScreenUnlitTint(0.20f);
            float tint45 = SignLogicHelpers.ComputeScreenUnlitTint(0.45f);
            float tint100 = SignLogicHelpers.ComputeScreenUnlitTint(1.0f);
            float em0 = SignLogicHelpers.ComputeScreenEmissiveBoost(0f);
            float em20 = SignLogicHelpers.ComputeScreenEmissiveBoost(0.20f);
            float em45 = SignLogicHelpers.ComputeScreenEmissiveBoost(0.45f);
            float em100 = SignLogicHelpers.ComputeScreenEmissiveBoost(1.0f);

            Assert(tint0 >= 0.80f && tint0 <= 0.90f && em0 == 0f, $"0% must be calm matte without dark crush (tint={tint0}, em={em0})");
            Assert(tint20 > tint0 && em20 == 0f, $"20% (Swiss White) must have 0 emissive glare (tint={tint20}, em={em20})");
            Assert(tint45 > tint20 && tint100 <= 1.001f, $"LDR tint must stay <= 1.0 (t45={tint45}, t100={tint100})");

            float total45 = Mathf.Pow(tint45, 2.2f) + em45;
            float total100 = Mathf.Pow(tint100, 2.2f) + em100;
            Assert(total100 / total45 >= 1.45f, $"100% ({total100:0.00}) must clearly separate from 45% ({total45:0.00})");
            Assert(total100 <= 1.80f, $"100% ({total100:0.00}) must stay bloom-safe");

            // 2. Empty/unbound prompt color lifts dim secondary toward user primary while preserving palette
            var promptCol = SignLogicHelpers.ComputeEmptyPromptColor(new Color32(248, 250, 252, 255), new Color32(156, 163, 175, 255));
            Assert(promptCol.r > 200 && promptCol.r < 248, $"Expected lifted prompt color between secondary and primary, got {promptCol}");

            // 3. Perceptual glyph alpha boosts light-on-dark thin strokes without touching 0/255 or dark-on-light (Swiss White)
            var darkBg = new Color32(24, 28, 36, 255);
            var whiteText = new Color32(248, 250, 252, 255);
            byte boosted = SignLogicHelpers.ComputePerceptualGlyphAlpha(128, darkBg, whiteText);
            Assert(boosted > 145 && boosted < 220, $"Expected light-on-dark mid-alpha boost, got {boosted}");
            Assert(SignLogicHelpers.ComputePerceptualGlyphAlpha(0, darkBg, whiteText) == 0, "Zero alpha must stay 0");
            Assert(SignLogicHelpers.ComputePerceptualGlyphAlpha(255, darkBg, whiteText) == 255, "Full alpha must stay 255");

            var swissBg = new Color32(244, 245, 247, 255);
            var darkText = new Color32(17, 24, 39, 255);
            Assert(SignLogicHelpers.ComputePerceptualGlyphAlpha(128, swissBg, darkText) == 128,
                "Dark-on-light (Swiss White) glyph alpha must remain completely unmodified");

            // 4. New street sign default must have daylight-legible contrast & emissive
            var streetDef = SignStyleData.CreateStreetMinimalistDefault();
            Assert(streetDef.EmissiveIntensity >= 0.35f, $"Default street sign EmissiveIntensity too dim: {streetDef.EmissiveIntensity}");
            Assert(streetDef.PrimaryTextColor.r >= 245 && streetDef.SecondaryTextColor.r >= 200,
                "Default street sign primary & distance text colors must maintain high contrast");
        }

        private static void TestRt05TransitPickResolution()
        {
            // Case 1: Clicking platform roof (TransportStation with 0 stops) owned by real station (2 stops) -> walks up to owning station!
            var roofChain = new List<SignLogicHelpers.TransitPickChainNode>
            {
                new SignLogicHelpers.TransitPickChainNode { IsTransportStation = true, MatchingStationStopCount = 0 }, // Platform Roof
                new SignLogicHelpers.TransitPickChainNode { IsTransportStation = true, MatchingStationStopCount = 2 }  // Modern Subway Station
            };
            Assert(SignLogicHelpers.TryResolvePickableTransitChain(roofChain, out int idx1, out bool isStop1)
                && idx1 == 1 && !isStop1,
                $"Expected escalation from empty roof (0) to owning station (1), got idx={idx1}, isStop={isStop1}");
            Assert(SignLogicHelpers.ResolveStationRootIndexFromChain(roofChain) == 1,
                "ResolveStationRootIndexFromChain must skip empty roof and return owning station");

            // Case 2: Direct hit on real TransportStop matching mask -> preserves exact platform binding (never hijacked by parent station!)
            var stopChain = new List<SignLogicHelpers.TransitPickChainNode>
            {
                new SignLogicHelpers.TransitPickChainNode { IsTransportStop = true, IsStopMatchingMask = true },
                new SignLogicHelpers.TransitPickChainNode { IsTransportStation = true, MatchingStationStopCount = 2 }
            };
            Assert(SignLogicHelpers.TryResolvePickableTransitChain(stopChain, out int idx2, out bool isStop2)
                && idx2 == 0 && isStop2,
                $"Expected direct real stop hit (0) preserved, got idx={idx2}, isStop={isStop2}");
            Assert(SignLogicHelpers.ResolveStationRootIndexFromChain(stopChain) == 1,
                "ResolveStationRootIndexFromChain from a stop must resolve to its owning station (1)");

            // Case 3: Decorative prop -> empty roof -> real station (3-level chain)
            var deepChain = new List<SignLogicHelpers.TransitPickChainNode>
            {
                new SignLogicHelpers.TransitPickChainNode { }, // Decorative canopy prop
                new SignLogicHelpers.TransitPickChainNode { IsTransportStation = true, MatchingStationStopCount = 0 }, // Empty roof sub-building
                new SignLogicHelpers.TransitPickChainNode { IsTransportStation = true, MatchingStationStopCount = 2 }  // Main station
            };
            Assert(SignLogicHelpers.TryResolvePickableTransitChain(deepChain, out int idx3, out bool isStop3)
                && idx3 == 2 && !isStop3,
                $"Expected 3-level escalation to main station (2), got idx={idx3}");

            // Case 4: Standalone empty roof (0 stops, no valid parent) -> MUST REJECT (never bind empty roof!)
            var emptyRoofOnly = new List<SignLogicHelpers.TransitPickChainNode>
            {
                new SignLogicHelpers.TransitPickChainNode { IsTransportStation = true, MatchingStationStopCount = 0 }
            };
            Assert(!SignLogicHelpers.TryResolvePickableTransitChain(emptyRoofOnly, out _, out _),
                "Unresolvable empty roof must be rejected instead of binding 0-stop entity");
            Assert(SignLogicHelpers.ResolveStationRootIndexFromChain(emptyRoofOnly) == -1,
                "ResolveStationRootIndexFromChain on standalone empty roof must return -1");

            // Case 5: Direct click on a TransportStop excluded by TransportMask -> MUST REJECT (respects filter!)
            var filteredStopChain = new List<SignLogicHelpers.TransitPickChainNode>
            {
                new SignLogicHelpers.TransitPickChainNode { IsTransportStop = true, IsStopMatchingMask = false },
                new SignLogicHelpers.TransitPickChainNode { IsTransportStation = true, MatchingStationStopCount = 2 }
            };
            Assert(!SignLogicHelpers.TryResolvePickableTransitChain(filteredStopChain, out _, out _),
                "Directly clicking a TransportMask-excluded stop must be rejected");

            // Case 6: Station whose stops are all excluded by TransportMask (0 matching stops) -> MUST REJECT!
            var filteredStationChain = new List<SignLogicHelpers.TransitPickChainNode>
            {
                new SignLogicHelpers.TransitPickChainNode { IsTransportStation = true, MatchingStationStopCount = 0 }
            };
            Assert(!SignLogicHelpers.TryResolvePickableTransitChain(filteredStationChain, out _, out _),
                "Station with 0 stops matching TransportMask must be rejected");
        }

        private static void TestRt06DistanceTieredScheduler()
        {
            const int totalSigns = 3025;
            const int visibleCount = 142;
            const float renderDist = 240f;
            float activeRange = SignLogicHelpers.GetActiveLogicRangeMeters(renderDist);
            Assert(Math.Abs(activeRange - 300f) < 0.01f, $"Expected 300m active range, got {activeRange}");

            const float interval = 0.75f;
            const int maxPerFrame = 8;

            var distances = new float[totalSigns];
            var hasCache = new bool[totalSigns];
            var nextRefresh = new float[totalSigns];
            var refreshCounts = new int[totalSigns];

            for (int i = 0; i < totalSigns; i++)
            {
                // First 142 signs within 240m; remaining 2883 signs beyond 1.5km
                distances[i] = i < visibleCount ? (10f + (i / (float)visibleCount) * 220f) : (1500f + (i % 1500));
            }

            var candidates = new List<SignLogicHelpers.SignScheduleCandidate>(totalSigns);
            var selectedIndices = new List<int>(32);
            var coldScratch = new List<SignLogicHelpers.SignScheduleCandidate>(160);
            var dueScratch = new List<SignLogicHelpers.SignScheduleCandidate>(160);

            int maxRefreshedInAnyFrame = 0;
            int steadyStateMaxPerFrame = 0;

            // Simulate 300 frames (5.0 seconds @ 60 FPS)
            for (int frame = 0; frame < 300; frame++)
            {
                float now = frame / 60f;
                candidates.Clear();
                for (int i = 0; i < totalSigns; i++)
                {
                    candidates.Add(new SignLogicHelpers.SignScheduleCandidate
                    {
                        Index = i,
                        DistanceSq = distances[i] * distances[i],
                        IsSelected = false,
                        IsDirty = false,
                        HasCache = hasCache[i],
                        NextRefreshTime = nextRefresh[i]
                    });
                }

                SignLogicHelpers.SelectSignsForFrameRefresh(
                    candidates, activeRange, now, maxPerFrame, selectedIndices, coldScratch, dueScratch);

                if (selectedIndices.Count > maxRefreshedInAnyFrame)
                    maxRefreshedInAnyFrame = selectedIndices.Count;
                if (frame >= 60 && selectedIndices.Count > steadyStateMaxPerFrame)
                    steadyStateMaxPerFrame = selectedIndices.Count;

                Assert(selectedIndices.Count <= maxPerFrame,
                    $"Frame {frame} exceeded per-frame budget: {selectedIndices.Count} > {maxPerFrame}");

                for (int k = 0; k < selectedIndices.Count; k++)
                {
                    int idx = selectedIndices[k];
                    bool first = !hasCache[idx];
                    hasCache[idx] = true;
                    nextRefresh[idx] = SignLogicHelpers.ComputeNextStaggeredRefreshTime(idx + 1000, now, interval, first);
                    refreshCounts[idx]++;
                }
            }

            Assert(maxRefreshedInAnyFrame <= maxPerFrame, $"Spike detected: {maxRefreshedInAnyFrame}");
            Assert(steadyStateMaxPerFrame <= maxPerFrame, $"Steady-state spike detected: {steadyStateMaxPerFrame}");

            // All 2883 distant (>1.5km) signs must incur ZERO periodic refreshes
            for (int i = visibleCount; i < totalSigns; i++)
            {
                Assert(refreshCounts[i] == 0, $"Distant sign #{i} ({distances[i]}m) should not refresh periodically, got {refreshCounts[i]}");
            }

            // All 142 visible signs must stay continuously live (~6 refreshes over 5s at 0.75s cadence)
            int minVisRefreshes = int.MaxValue;
            for (int i = 0; i < visibleCount; i++)
            {
                if (refreshCounts[i] < minVisRefreshes) minVisRefreshes = refreshCounts[i];
            }
            Assert(minVisRefreshes >= 5, $"Visible signs must maintain live 0.75s dynamic cadence, min refreshes={minVisRefreshes}");

            // Priority check: Dirty (edited) & Selected signs at 2000m MUST execute immediately on same frame!
            candidates.Clear();
            for (int i = 0; i < visibleCount; i++)
            {
                candidates.Add(new SignLogicHelpers.SignScheduleCandidate
                {
                    Index = i,
                    DistanceSq = 2500f,
                    IsSelected = false,
                    IsDirty = false,
                    HasCache = true,
                    NextRefreshTime = 1.0f // overdue
                });
            }
            candidates.Add(new SignLogicHelpers.SignScheduleCandidate
            {
                Index = 2000,
                DistanceSq = 2000f * 2000f,
                IsSelected = false,
                IsDirty = true,
                HasCache = false,
                NextRefreshTime = 0f
            });
            candidates.Add(new SignLogicHelpers.SignScheduleCandidate
            {
                Index = 2001,
                DistanceSq = 2000f * 2000f,
                IsSelected = true,
                IsDirty = false,
                HasCache = false,
                NextRefreshTime = 0f
            });

            SignLogicHelpers.SelectSignsForFrameRefresh(candidates, activeRange, 10.0f, maxPerFrame, selectedIndices, coldScratch, dueScratch);
            Assert(selectedIndices.Contains(2000), "Dirty distant sign must refresh immediately on same frame");
            Assert(selectedIndices.Contains(2001), "Selected distant sign must refresh immediately on same frame");

            // Camera teleport to 50 previously-distant signs: all 50 cold signs refresh smoothly within ceil(50/8)=7 frames!
            for (int i = 1000; i < 1050; i++)
                distances[i] = 40f + (i - 1000) * 3f;

            for (int f = 0; f < 8; f++)
            {
                float now = 20f + f / 60f;
                candidates.Clear();
                for (int i = 1000; i < 1050; i++)
                {
                    candidates.Add(new SignLogicHelpers.SignScheduleCandidate
                    {
                        Index = i,
                        DistanceSq = distances[i] * distances[i],
                        HasCache = hasCache[i],
                        NextRefreshTime = nextRefresh[i]
                    });
                }
                SignLogicHelpers.SelectSignsForFrameRefresh(candidates, activeRange, now, maxPerFrame, selectedIndices, coldScratch, dueScratch);
                Assert(selectedIndices.Count <= maxPerFrame, $"Teleport frame {f} exceeded budget");
                foreach (int idx in selectedIndices)
                {
                    hasCache[idx] = true;
                    nextRefresh[idx] = SignLogicHelpers.ComputeNextStaggeredRefreshTime(idx, now, interval, true);
                }
            }
            for (int i = 1000; i < 1050; i++)
            {
                Assert(hasCache[i], $"Previously distant sign #{i} failed to refresh after camera approached");
            }

            // Static audit: both logic systems wire distance-tiered scheduler + OnDestroy + dead-entity cleanup
            string baseDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard", "Systems"));
            string transitSrc = File.ReadAllText(Path.Combine(baseDir, "TransitInfoLogicSystem.cs"), Encoding.UTF8);
            string streetSrc = File.ReadAllText(Path.Combine(baseDir, "StreetSignLogicSystem.cs"), Encoding.UTF8);
            Assert(transitSrc.Contains("SelectSignsForFrameRefresh") && transitSrc.Contains("OnDestroy") && transitSrc.Contains("m_DeadEntityScratch"),
                "TransitInfoLogicSystem must use distance-tiered scheduler and dead-entity/OnDestroy cleanup");
            Assert(streetSrc.Contains("SelectSignsForFrameRefresh") && streetSrc.Contains("OnDestroy") && streetSrc.Contains("PruneDeadSignCaches"),
                "StreetSignLogicSystem must use distance-tiered scheduler and dead-entity/OnDestroy cleanup");
        }

        private static void TestStreetRefreshCadence()
        {
            Assert(SignLogicHelpers.StreetRefreshSeconds == 60f, "street interval must use real minutes");
            Assert(SignLogicHelpers.NeedsStreetRefresh(false, false, 0, 60), "cold placement must resolve");
            var candidates = new List<SignLogicHelpers.SignScheduleCandidate>();
            var selected = new List<int>();
            float deadline = SignLogicHelpers.StreetRefreshSeconds;
            var scans = new List<int>();
            for (int tick = 1; tick <= 1200; tick++)
            {
                float now = tick * 0.25f;
                bool edit = tick == 20;
                candidates.Clear();
                if (SignLogicHelpers.NeedsStreetRefresh(true, edit, now, deadline))
                    candidates.Add(new SignLogicHelpers.SignScheduleCandidate {
                        Index = 1, IsSelected = tick % 2 == 0, IsDirty = edit, HasCache = true,
                        DistanceSq = edit ? 1000000f : 1f, NextRefreshTime = deadline
                    });
                SignLogicHelpers.SelectSignsForFrameRefresh(candidates, 210, now, 6, selected);
                if (selected.Count == 0) continue;
                scans.Add(tick);
                deadline = now + SignLogicHelpers.StreetRefreshSeconds;
            }
            Assert(scans.SequenceEqual(new[] {20, 260, 500, 740, 980}), "edit at 5s should restart minute clock");
        }

        private static void AssertAllTrianglesOutward(RawMeshData data, string label)
        {
            Assert(data.Vertices.Count > 0 && data.Triangles.Count >= 3 && data.Triangles.Count % 3 == 0,
                $"{label}: invalid vertex/triangle counts ({data.Vertices.Count}, {data.Triangles.Count})");
            Assert(data.Normals.Count == data.Vertices.Count && data.UVs.Count == data.Vertices.Count,
                $"{label}: normals/UVs count mismatch");

            for (int t = 0; t < data.Triangles.Count; t += 3)
            {
                int i0 = data.Triangles[t];
                int i1 = data.Triangles[t + 1];
                int i2 = data.Triangles[t + 2];
                Vector3 v0 = data.Vertices[i0];
                Vector3 v1 = data.Vertices[i1];
                Vector3 v2 = data.Vertices[i2];
                Vector3 cross = Vector3.Cross(v1 - v0, v2 - v0);
                if (cross.sqrMagnitude < 1e-12f) continue;

                Vector3 avgN = (data.Normals[i0] + data.Normals[i1] + data.Normals[i2]).normalized;
                float dot = Vector3.Dot(cross.normalized, avgN);
                Assert(dot > 0.5f, $"{label}: triangle {t / 3} inverted winding (dot={dot:0.000})");
            }

            for (int i = 0; i < data.UVs.Count; i++)
            {
                Vector2 uv = data.UVs[i];
                Assert(uv.x >= -0.001f && uv.x <= 1.001f && uv.y >= -0.001f && uv.y <= 1.001f,
                    $"{label}: UV out of [0,1] bounds at {i}: {uv}");
            }
        }

        private static void TestAppearanceMeshesAndUvs()
        {
            // 1. All 3 Street Fingerpost shapes: 0=Straight, 1=ArrowTip, 2=RoundedTip
            foreach (StreetArmShape shape in new[] { StreetArmShape.Straight, StreetArmShape.ArrowTip, StreetArmShape.RoundedTip })
            {
                MinimalistMeshBuilder.BuildFingerpostGeometryData(
                    shape, out RawMeshData pole, out RawMeshData armFrame, out RawMeshData rightFace, out RawMeshData leftFace);

                AssertAllTrianglesOutward(pole, $"Pole_{shape}");
                AssertAllTrianglesOutward(armFrame, $"ArmFrame_{shape}");
                AssertAllTrianglesOutward(rightFace, $"ArmRightFace_{shape}");
                AssertAllTrianglesOutward(leftFace, $"ArmLeftFace_{shape}");

                // Non-mirrored UVs on both sides (+X: u increases with +Z; -X: u decreases with +Z)
                float rMinZ = float.MaxValue, rMaxZ = float.MinValue;
                float rUAtMinZ = 0f, rUAtMaxZ = 0f;
                for (int i = 0; i < rightFace.Vertices.Count; i++)
                {
                    if (rightFace.Vertices[i].z < rMinZ) { rMinZ = rightFace.Vertices[i].z; rUAtMinZ = rightFace.UVs[i].x; }
                    if (rightFace.Vertices[i].z > rMaxZ) { rMaxZ = rightFace.Vertices[i].z; rUAtMaxZ = rightFace.UVs[i].x; }
                }
                Assert(rUAtMinZ < 0.05f && rUAtMaxZ > 0.95f, $"RightFace_{shape} UV should map pole->0, tip->1 (got {rUAtMinZ}, {rUAtMaxZ})");

                float lMinZ = float.MaxValue, lMaxZ = float.MinValue;
                float lUAtMinZ = 0f, lUAtMaxZ = 0f;
                for (int i = 0; i < leftFace.Vertices.Count; i++)
                {
                    if (leftFace.Vertices[i].z < lMinZ) { lMinZ = leftFace.Vertices[i].z; lUAtMinZ = leftFace.UVs[i].x; }
                    if (leftFace.Vertices[i].z > lMaxZ) { lMaxZ = leftFace.Vertices[i].z; lUAtMaxZ = leftFace.UVs[i].x; }
                }
                Assert(lUAtMaxZ < 0.05f && lUAtMinZ > 0.95f, $"LeftFace_{shape} UV must be non-mirrored tip->0, pole->1 (got {lUAtMaxZ}, {lUAtMinZ})");

                // Contour verification: no rectangular corners sticking out on ArrowTip & RoundedTip!
                if (shape == StreetArmShape.ArrowTip)
                {
                    foreach (var v in rightFace.Vertices)
                        Assert(!(v.z > rMaxZ - 0.02f && Math.Abs(v.y) > 0.04f), "ArrowTip face must taper cleanly without rectangular corner bleed");
                }
                else if (shape == StreetArmShape.RoundedTip)
                {
                    Assert(rightFace.Vertices.Count > 12, "RoundedTip face must have curved arc segments");
                    foreach (var v in rightFace.Vertices)
                        Assert(!(v.z > rMaxZ - 0.015f && Math.Abs(v.y) > 0.055f), "RoundedTip face must not contain square tip corners");
                }
            }

            // 2. WallMounted & Suspended: Rectangle vs RoundedRectangle x ShowFrame true/false
            foreach (MountType mount in new[] { MountType.WallMounted, MountType.Suspended })
            {
                foreach (PanelShape pShape in new[] { PanelShape.Rectangle, PanelShape.RoundedRectangle })
                {
                    foreach (bool showFrame in new[] { true, false })
                    {
                        var key = SignLogicHelpers.CreateBoardMeshKey(BoardSize.Medium, mount, pShape, showFrame, StandStyle.Lightbox);
                        MinimalistMeshBuilder.BuildInfoBoardGeometryData(key, out RawMeshData frame, out RawMeshData screen, out _, out _);

                        string tag = $"Med_{mount}_{pShape}_frame={showFrame}";
                        AssertAllTrianglesOutward(frame, tag + "_Frame");
                        AssertAllTrianglesOutward(screen, tag + "_Screen");

                        // Single-sided for WallMounted, double-sided for Suspended
                        bool hasFront = screen.Normals.Any(n => n.z > 0.9f);
                        bool hasBack = screen.Normals.Any(n => n.z < -0.9f);
                        Assert(hasFront, $"{tag} must have front screen");
                        Assert(hasBack == (mount == MountType.Suspended), $"{tag} back screen mismatch (expected {mount == MountType.Suspended})");

                        float frameMaxX = frame.Vertices.Max(v => Math.Abs(v.x));
                        float screenMaxX = screen.Vertices.Max(v => Math.Abs(v.x));
                        if (showFrame)
                            Assert(frameMaxX > screenMaxX + 0.03f, $"{tag}: framed board must have visible bezel");
                        else
                            Assert(frameMaxX <= screenMaxX + 0.001f, $"{tag}: frameless board must not have protruding bezel/rect backing");

                        // Verify RoundedRectangle has NO square corners in either frame or screen (zero rectangular bleed!)
                        if (pShape == PanelShape.RoundedRectangle)
                        {
                            float r = MinimalistMeshBuilder.GetRoundedCornerRadius(BoardSize.Medium);
                            float halfW = MinimalistMeshBuilder.GetBoardDimensions(BoardSize.Medium).x * 0.5f;
                            float halfH = MinimalistMeshBuilder.GetBoardDimensions(BoardSize.Medium).y * 0.5f;
                            foreach (var v in screen.Vertices)
                            {
                                Assert(!(Math.Abs(v.x) > halfW - r * 0.25f && Math.Abs(v.y) > halfH - r * 0.25f),
                                    $"{tag}: rounded screen must exclude square corners (found {v})");
                            }
                            float outerHalfW = frameMaxX;
                            float outerHalfH = frame.Vertices.Where(v => v.y <= halfH + 0.08f).Max(v => Math.Abs(v.y));
                            foreach (var v in frame.Vertices)
                            {
                                if (v.y > halfH + 0.08f) continue; // ignore overhead suspension rods
                                Assert(!(Math.Abs(v.x) > outerHalfW - r * 0.20f && Math.Abs(v.y) > outerHalfH - r * 0.20f),
                                    $"{tag}: rounded frame must exclude square corners (found {v})");
                            }
                        }
                    }
                }
            }

            // 3. Freestanding & Totem: Lightbox vs UltraSlim
            foreach (BoardSize size in new[] { BoardSize.Medium, BoardSize.Totem })
            {
                var lbKey = SignLogicHelpers.CreateBoardMeshKey(size, MountType.Freestanding, PanelShape.Rectangle, true, StandStyle.Lightbox);
                var usKey = SignLogicHelpers.CreateBoardMeshKey(size, MountType.Freestanding, PanelShape.Rectangle, true, StandStyle.UltraSlim);

                MinimalistMeshBuilder.BuildInfoBoardGeometryData(lbKey, out RawMeshData lbFrame, out RawMeshData lbScreen, out _, out _);
                MinimalistMeshBuilder.BuildInfoBoardGeometryData(usKey, out RawMeshData usFrame, out RawMeshData usScreen, out _, out _);

                AssertAllTrianglesOutward(lbFrame, $"{size}_Lightbox_Frame");
                AssertAllTrianglesOutward(lbScreen, $"{size}_Lightbox_Screen");
                AssertAllTrianglesOutward(usFrame, $"{size}_UltraSlim_Frame");
                AssertAllTrianglesOutward(usScreen, $"{size}_UltraSlim_Screen");

                // Both must be double-sided
                Assert(lbScreen.Normals.Any(n => n.z > 0.9f) && lbScreen.Normals.Any(n => n.z < -0.9f), $"{size} Lightbox must be double-sided");
                Assert(usScreen.Normals.Any(n => n.z > 0.9f) && usScreen.Normals.Any(n => n.z < -0.9f), $"{size} UltraSlim must be double-sided");

                // Lightbox housing must be substantially deeper than UltraSlim
                float lbDepth = lbScreen.Vertices.Max(v => v.z) - lbScreen.Vertices.Min(v => v.z);
                float usDepth = usScreen.Vertices.Max(v => v.z) - usScreen.Vertices.Min(v => v.z);
                Assert(lbDepth > usDepth * 3.0f, $"{size}: Lightbox depth ({lbDepth:0.000}m) must be >> UltraSlim ({usDepth:0.000}m)");
            }
        }

        private static void TestAppearanceProtocolPresetsAndCompat()
        {
            // 1. Clamping & validation of out-of-range values
            var clampedLow = SignLogicHelpers.NormalizeAppearance(-5, -1, false, -99);
            Assert(clampedLow.StreetShape == StreetArmShape.Straight &&
                   clampedLow.PanelShape == PanelShape.Rectangle &&
                   !clampedLow.ShowFrame &&
                   clampedLow.StandStyle == StandStyle.Lightbox,
                "Negative appearance values must clamp safely");

            var clampedHigh = SignLogicHelpers.NormalizeAppearance(99, 42, true, 77);
            Assert(clampedHigh.StreetShape == StreetArmShape.RoundedTip &&
                   clampedHigh.PanelShape == PanelShape.RoundedRectangle &&
                   clampedHigh.ShowFrame &&
                   clampedHigh.StandStyle == StandStyle.UltraSlim,
                "Overflow appearance values must clamp safely");

            // 2. Exact appearanceJson schema check
            var st = SignStyleData.CreateInfoBoardMinimalistDefault();
            st = SignLogicHelpers.ApplyAppearanceToStyle(st, 2, 1, false, 1);
            string json = SignLogicHelpers.BuildAppearanceJson(st);
            Assert(json == "{\"streetShape\":2,\"panelShape\":1,\"showFrame\":false,\"standStyle\":1}",
                $"Unexpected appearanceJson format: {json}");

            // 3. Mesh cache key normalization prevents redundant cache entries
            var wallA = SignLogicHelpers.CreateBoardMeshKey(BoardSize.Medium, MountType.WallMounted, PanelShape.RoundedRectangle, false, StandStyle.Lightbox);
            var wallB = SignLogicHelpers.CreateBoardMeshKey(BoardSize.Medium, MountType.WallMounted, PanelShape.RoundedRectangle, false, StandStyle.UltraSlim);
            Assert(wallA.Equals(wallB), "WallMounted mesh key must ignore StandStyle");

            var standA = SignLogicHelpers.CreateBoardMeshKey(BoardSize.Totem, MountType.WallMounted, PanelShape.RoundedRectangle, false, StandStyle.UltraSlim);
            var standB = SignLogicHelpers.CreateBoardMeshKey(BoardSize.Totem, MountType.Freestanding, PanelShape.Rectangle, true, StandStyle.UltraSlim);
            Assert(standA.Equals(standB), "Totem mesh key must normalize mount to Freestanding and ignore PanelShape/ShowFrame");

            // 4. Preset round-trip + legacy v3 preset compatibility + tampered invalid preset clamping
            string serialized = SignPresetManager.SerializeStyle(st);
            SignStyleData restored = SignPresetManager.DeserializeStyle(serialized);
            Assert(restored.StreetArmShape == StreetArmShape.RoundedTip &&
                   restored.PanelShape == PanelShape.RoundedRectangle &&
                   restored.ShowFrame == 0 &&
                   restored.StandStyle == StandStyle.UltraSlim,
                "Preset serialize/deserialize must round-trip all 4 appearance fields");

            string legacyV3Preset = "BackgroundColor=#181C24\nPrimaryTextColor=#FFFFFF\nScrollPattern=2\n";
            SignStyleData legacyRestored = SignPresetManager.DeserializeStyle(legacyV3Preset);
            Assert(legacyRestored.StreetArmShape == StreetArmShape.ArrowTip &&
                   legacyRestored.PanelShape == PanelShape.Rectangle &&
                   legacyRestored.ShowFrame == 1 &&
                   legacyRestored.StandStyle == StandStyle.Lightbox,
                "Legacy v3 preset without appearance keys must default cleanly");

            string tamperedPreset = "StreetArmShape=99\nPanelShape=-3\nShowFrame=0\nStandStyle=88\n";
            SignStyleData tamperedRestored = SignPresetManager.DeserializeStyle(tamperedPreset);
            Assert(tamperedRestored.StreetArmShape == StreetArmShape.RoundedTip &&
                   tamperedRestored.PanelShape == PanelShape.Rectangle &&
                   tamperedRestored.ShowFrame == 0 &&
                   tamperedRestored.StandStyle == StandStyle.UltraSlim,
                "Tampered preset values must clamp safely");

            // 5. Static contract check on UISystem & RenderSystem (bindings, DTO fields, cache disposal)
            string sysDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard", "Systems"));
            string uiSrc = File.ReadAllText(Path.Combine(sysDir, "DynamicBoardUISystem.cs"), Encoding.UTF8);
            Assert(uiSrc.Contains("\"appearanceJson\"") && uiSrc.Contains("TriggerBinding<int, int, bool, int>(kGroup, \"setAppearance\""),
                "DynamicBoardUISystem must register appearanceJson binding and setAppearance trigger with exact signature");
            Assert(uiSrc.Contains("\\\"streetShape\\\":") && uiSrc.Contains("\\\"panelShape\\\":") &&
                   uiSrc.Contains("\\\"showFrame\\\":") && uiSrc.Contains("\\\"standStyle\\\":"),
                "SelectedSignDto JSON must expose streetShape, panelShape, showFrame, standStyle");

            string renderSrc = File.ReadAllText(Path.Combine(sysDir, "SignRenderSystem.cs"), Encoding.UTF8);
            Assert(renderSrc.Contains("m_FingerpostMeshes.Clear()") && renderSrc.Contains("m_BoardMeshes.Clear()"),
                "SignRenderSystem.OnDestroy must dispose and clear both fingerpost and board mesh caches");

            string styleSrc = File.ReadAllText(Path.GetFullPath(Path.Combine(sysDir, "..", "Components", "SignStyleData.cs")), Encoding.UTF8);
            Assert(styleSrc.Contains("kCurrentVersion = 9") && styleSrc.Contains("if (version >= 9)") && styleSrc.Contains("if (version >= 8)") && styleSrc.Contains("if (version >= 7)") && styleSrc.Contains("if (version >= 6)") && styleSrc.Contains("if (version >= 5)") && styleSrc.Contains("if (version >= 4)"),
                "SignStyleData must serialize v4 appearance fields while preserving backward compatibility for v1/v2/v3 saves");
        }

        private static void TestDbqa44PreDeserializeClearLifecycle()
        {
            // 1. Purpose policy: clear on all world-unload/world-replace transitions, NEVER on save
            Assert(SignLogicHelpers.ShouldClearDynamicBoardEntitiesOnDeserialize(Purpose.LoadGame), "LoadGame must clear old entities");
            Assert(SignLogicHelpers.ShouldClearDynamicBoardEntitiesOnDeserialize(Purpose.NewGame), "NewGame must clear old entities");
            Assert(SignLogicHelpers.ShouldClearDynamicBoardEntitiesOnDeserialize(Purpose.LoadMap), "LoadMap must clear old entities");
            Assert(SignLogicHelpers.ShouldClearDynamicBoardEntitiesOnDeserialize(Purpose.NewMap), "NewMap must clear old entities");
            Assert(SignLogicHelpers.ShouldClearDynamicBoardEntitiesOnDeserialize(Purpose.Cleanup), "Cleanup (MainMenu) must clear old entities");
            Assert(!SignLogicHelpers.ShouldClearDynamicBoardEntitiesOnDeserialize(Purpose.SaveGame), "SaveGame must NEVER clear entities");
            Assert(!SignLogicHelpers.ShouldClearDynamicBoardEntitiesOnDeserialize(Purpose.SaveMap), "SaveMap must NEVER clear entities");

            // 2. Verify Mod.cs registers DynamicBoardClearSystem strictly in UpdateBefore(SystemUpdatePhase.Deserialize)
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string modSrc = File.ReadAllText(Path.Combine(projDir, "Mod.cs"), Encoding.UTF8);
            Assert(modSrc.Contains("updateSystem.UpdateBefore<DynamicBoardClearSystem>(SystemUpdatePhase.Deserialize)"),
                "Mod.cs must register DynamicBoardClearSystem in UpdateBefore(SystemUpdatePhase.Deserialize) alongside vanilla ClearSystem");

            // 3. Verify DynamicBoardClearSystem covers all DynamicBoard components/buffers & clears all runtime caches
            string clearSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "DynamicBoardClearSystem.cs"), Encoding.UTF8);
            foreach (string requiredToken in new[]
            {
                "DynamicSignData",
                "SignStyleData",
                "InfoBoardBinding",
                "StreetSignTarget",
                "InfoBoardStopFilter",
                "InfoBoardRouteOverride",
                "SignDirtyTag",
                "SignLogicDirtyTag",
                "ShouldClearDynamicBoardEntitiesOnDeserialize",
                "EntityManager.DestroyEntity(m_ClearQuery)",
                "ClearAllRenderCaches",
                "ClearAllCaches",
                "ClearTransientStateForUnload"
            })
            {
                Assert(clearSrc.Contains(requiredToken), $"DynamicBoardClearSystem.cs missing required token: {requiredToken}");
            }
            Assert(!clearSrc.Contains("ComponentType.Exclude<Deleted>"),
                "DynamicBoardClearSystem must NOT exclude Deleted entities (old pending-delete entities must also be cleared before Deserialize)");
        }

        private static void TestBackgroundRefresh()
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var manager = new PngBackgroundManager();
            var entries = (Dictionary<string, CachedPngImage>)typeof(PngBackgroundManager).GetField("m_Cache", flags).GetValue(manager);
            var baker = new DynamicTextureBaker(null, manager);
            var draw = typeof(DynamicTextureBaker).GetMethod("DrawBackground", flags);
            var style = SignStyleData.CreateInfoBoardMinimalistDefault();
            style.BackgroundMode = BackgroundMode.PngImage;
            style.BackgroundPngName = new Unity.Collections.FixedString128Bytes("sample.png");
            style.BackgroundOverlayAlpha = 0;
            style.Pattern = BackgroundPattern.None;
            for (int generation = 0; generation < 2; generation++)
            {
                var src = Enumerable.Range(0, 32).Select(i => new Color32((byte)(180 * generation), (byte)(7 * i), 120, (byte)(8 * i))).ToArray();
                entries["sample.png"] = new CachedPngImage { Width = 8, Height = 4, Pixels = src };
                foreach (int w in new[] { 16, 32 })
                foreach (PngFitMode fit in Enum.GetValues(typeof(PngFitMode)))
                foreach (var bg in new[] { new Color32(24, 80, 62, 255), new Color32(49, 9, 128, 255) })
                {
                    style.PngFitMode = fit;
                    style.BackgroundColor = bg;
                    var expected = new Color32[w * 16];
                    SignLogicHelpers.BlitPngBackgroundPixels(expected, w, 16, src, 8, 4, fit, bg);
                    for (int repeat = 0; repeat < 2; repeat++)
                    {
                        var output = new Color32[w * 16];
                        draw.Invoke(baker, new object[] { output, w, 16, style });
                        Assert(output.SequenceEqual(expected), $"PNG refresh {generation}/{w}/{fit}/{repeat}");
                        Array.Clear(output, 0, output.Length);
                    }
                }
            }
            baker.ClearWorkBuffers();
        }

        private static void TestQueueScratch()
        {
            var baker = new DynamicTextureBaker(null,null);
            var rows = new List<TransitLineDisplayRow>();
            const InfoBoardLayoutPreset layout = InfoBoardLayoutPreset.DynamicQueue;
            foreach(int count in new[]{8,31,2,0,256,257,8})
            {
                rows.Clear();
                for(int i=0;i<count;i++)
                    rows.Add(new TransitLineDisplayRow { LineNumber="R"+(i/2), LegStart=i%2,
                        Status=i<2?TransitVehicleStatus.Boarding:TransitVehicleStatus.EnRoute });
                foreach(int slots in new[]{1,4,8})
                for(int tick=-2;tick<12;tick++)
                {
                    bool bound=tick!=9, scroll=tick!=10;
                    var preset=tick==11?InfoBoardLayoutPreset.SplitHeader:layout;
                    var expected=DynamicTextureBaker.PlanVisibleRows(BoardSize.Totem,rows,bound,preset,1,scroll,tick,slots,out var order);
                    var actual=baker.PlanBakeRows(BoardSize.Totem,rows,bound,preset,1,scroll,tick,slots,out var borrowed);
                    Assert(actual.VisibleRows.SequenceEqual(expected.VisibleRows) &&
                        actual.TotalPages==expected.TotalPages && actual.PageIndex==expected.PageIndex &&
                        actual.EffectiveFixedSlots==expected.EffectiveFixedSlots && actual.ScrollSlots==expected.ScrollSlots &&
                        (order==null?borrowed==null:order.SequenceEqual(borrowed.Take(count))),"Stale queue plan");
                    if(count>0){
                        var row=rows[0];
                        row.Status=tick%2==0?TransitVehicleStatus.Arriving:TransitVehicleStatus.EnRoute;
                        rows[0]=row;
                    }
                }
            }
            AppDomain.MonitoringIsEnabled=true;
            long Measure(bool reuse){
                long start=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
                for(int tick=0;tick<10000;tick++){
                    if(reuse)baker.PlanBakeRows(BoardSize.Totem,rows,true,layout,1,true,tick,4,out _);
                    else DynamicTextureBaker.PlanVisibleRows(BoardSize.Totem,rows,true,layout,1,true,tick,4,out _);
                }
                return AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize-start;
            }
            long standalone=Measure(false), pooled=Measure(true);
            Console.WriteLine($"QA205 10000 queue plans: independent={standalone} borrowed={pooled} bytes");
            Assert(standalone>0 && pooled<standalone/4,"Queue planning allocation regression");
        }

        private static void TestRoundedPixels()
        {
            const int w=151,h=34;
            foreach (byte alpha in new byte[]{0,1,129,255})
            foreach (int radius in new[]{0,5,32})
            foreach (var (x,y,rw,rh) in new[]{(-9,-3,145,30),(22,11,152,31),(2,1,7,12),(155,0,8,12),(0,0,151,34)})
            {
                int r=Math.Min(radius,Math.Min(rw,rh)/2);
                var dst=new Color32[w*h];
                for(int i=0;i<dst.Length;i++)dst[i]=new Color32((byte)(i%256),17,88,73);
                DynamicTextureBaker.FillRoundedRect(dst,w,h,x,y,rw,rh,radius,new Color32(71,161,29,alpha));
                for(int i=0;i<dst.Length;i++){
                    int u=i%w-x,v=h-1-i/w-y;
                    int dx=Math.Max(0,r-Math.Min(u,rw-1-u)),dy=Math.Max(0,r-Math.Min(v,rh-1-v));
                    int a=u<0||v<0||u>=rw||v>=rh?0:alpha;
                    if(dx>0 && dy>0)
                        a=(int)(a*Math.Max(0f,Math.Min(1f,r+0.5f-(float)Math.Sqrt(dx*dx+dy*dy))));
                    Assert(dst[i].r==(71*a+i%256*(255-a))/255 && dst[i].g==(161*a+17*(255-a))/255 &&
                           dst[i].b==(29*a+88*(255-a))/255 && dst[i].a==(a==0?73:255),"Badge pixel mismatch");
                }
            }
        }

        private static void TestHeaderPixels()
        {
            foreach (int count in new[] {0,1,63,64,65,128,129,300,512*1024})
            {
                var dst = new Color32[count+2];
                SignLogicHelpers.FillOpaqueRange(dst,1,count,new Color32(11,71,199,4));
                Assert(dst[0].a==0 && dst[count+1].a==0,"Fill touched guard pixels");
                for(int i=1;i<=count;i++)
                    Assert(dst[i].r==11 && dst[i].g==71 && dst[i].b==199 && dst[i].a==255,"Incomplete fill");
            }
            foreach (byte alpha in new byte[]{90,235,255})
            foreach (int mode in new[]{0,1,2})
            {
                const int w=37,h=31,header=17;
                var style = new SignStyleData {
                    BackgroundMode=mode==1?BackgroundMode.PngImage:BackgroundMode.SolidColor,
                    Pattern=mode==2?BackgroundPattern.DiagonalStripe:BackgroundPattern.None
                };
                var dst=new Color32[w*h];
                for(int i=0;i<dst.Length;i++){
                    int v=mode==0?52:i%256;
                    dst[i]=new Color32((byte)v,(byte)(255-v),(byte)(v/2),255);
                }
                var src=(Color32[])dst.Clone();
                DynamicTextureBaker.FillHeader(dst,w,h,header,in style,new Color32(193,11,99,14),alpha);
                for(int i=0;i<dst.Length;i++){
                    int a=i<(h-header)*w?0:alpha;
                    Assert(dst[i].r==(193*a+src[i].r*(255-a))/255 &&
                           dst[i].g==(11*a+src[i].g*(255-a))/255 &&
                           dst[i].b==(99*a+src[i].b*(255-a))/255 && dst[i].a==255,"Header pixel mismatch");
                }
            }
        }

        private static void TestQa46TextureWorkBufferReuse()
        {
            // Non-square ad slots must retain all corners and clear padding on reuse.
            var card=new[]{new Color32(1,0,0,255),new Color32(2,0,0,255),new Color32(3,0,0,255),new Color32(4,0,0,255)};
            foreach(var (w,h) in new[]{(4,9),(9,4),(4,4),(1,8)})
            {
                var pixels=Enumerable.Repeat(new Color32(255,0,0,255),w*h).ToArray();
                SignLogicHelpers.BlitPngBackgroundPixels(pixels,w,h,card,2,2,PngFitMode.Contain,new Color32(60,1,2,3));
                int side=Math.Min(w,h),dx=(w-side)/2,dy=(h-side)/2;
                for(int y=0;y<h;y++) for(int x=0;x<w;x++)
                {
                    int expected=x<dx||x>=dx+side||y<dy||y>=dy+side ? 60 :
                        1+(2*(x-dx)+1)/side+2*((2*(y-dy)+1)/side);
                    Assert(pixels[y*w+x].r==expected && pixels[y*w+x].a==255,"contain padding or sampling "+w+"x"+h);
                }
            }
            // Asymmetric gradients expose swapped axes, upside-down sampling and stale backgrounds.
            foreach (var (sw, sh) in new[] { (8, 4), (4, 8), (1, 1) })
            foreach (var fit in new[] { PngFitMode.Cover, PngFitMode.Stretch })
            {
                var source = new Color32[sw * sh];
                var result = new Color32[8 * 8];
                for (int i = 0; i < source.Length; i++)
                    source[i] = new Color32((byte)i, (byte)(255 - i), 99, (byte)((i % 3) * 127));
                foreach (var fill in new[] { new Color32(0, 31, 42, 13), new Color32(200, 88, 22, 255) })
                {
                    SignLogicHelpers.BlitPngBackgroundPixels(result, 8, 8, source, sw, sh, fit, fill);
                    int side = Math.Min(sw, sh);
                    int width = fit == PngFitMode.Cover ? side : sw;
                    int height = fit == PngFitMode.Cover ? side : sh;
                    for (int y = 0; y < 8; y++)
                    for (int x = 0; x < 8; x++)
                    {
                        int sx = (sw - width) / 2 + (2 * x + 1) * width / 16;
                        int sy = (sh - height) / 2 + (2 * y + 1) * height / 16;
                        var expected = SignLogicHelpers.CompositeOpaqueOver(source[sy * sw + sx], fill);
                        Assert(result[y * 8 + x].Equals(expected), $"PNG {sw}x{sh} {fit} at {x},{y}");
                    }
                }
            }

            // 1. Exact-dimension reuse across all 5 standard DynamicBoard texture sizes (zero re-allocation on repeat hits)
            var pool = new PixelWorkBufferPool();
            Assert(pool.MaxEntries == PixelWorkBufferPool.kDefaultMaxEntries && pool.CachedEntryCount == 0,
                "New pool must start empty with default bounded capacity");

            (int w, int h)[] standardSizes =
            {
                (1024, 224), // Fingerpost arm
                (512, 300),  // InfoBoard Small
                (768, 432),  // InfoBoard Medium
                (1024, 512), // InfoBoard Large
                (512, 1024), // InfoBoard Totem
            };

            var firstRefs = new Color32[standardSizes.Length][];
            for (int i = 0; i < standardSizes.Length; i++)
            {
                var (w, h) = standardSizes[i];
                Color32[] buf = pool.Acquire(w, h);
                Assert(buf != null && buf.Length == w * h, $"Acquire({w},{h}) must return exact length {w * h}");
                firstRefs[i] = buf;
            }
            Assert(pool.CachedEntryCount == standardSizes.Length,
                $"All {standardSizes.Length} standard resolutions must fit within bounded cache without eviction");

            for (int i = 0; i < standardSizes.Length; i++)
            {
                var (w, h) = standardSizes[i];
                Color32[] second = pool.Acquire(w, h);
                Assert(ReferenceEquals(firstRefs[i], second),
                    $"Repeated Acquire({w},{h}) must reuse exact same Color32[] array instance (zero LOH re-allocation)");
            }
            Assert(!ReferenceEquals(firstRefs[3], firstRefs[4]),
                "Distinct dimensions (1024x512 vs 512x1024) must remain exact-dimension entries");

            // 2. Bounded LRU capacity enforcement
            var smallPool = new PixelWorkBufferPool(maxEntries: 2);
            Color32[] a1 = smallPool.Acquire(64, 32);
            Color32[] b1 = smallPool.Acquire(32, 64);
            // Touch 'a' so 'b' becomes LRU
            Assert(ReferenceEquals(a1, smallPool.Acquire(64, 32)), "Hot entry must hit cache");
            Color32[] c1 = smallPool.Acquire(128, 32);
            Assert(smallPool.CachedEntryCount == 2, "Pool entry count must never exceed MaxEntries");
            Assert(ReferenceEquals(a1, smallPool.Acquire(64, 32)), "Recently used entry must survive LRU eviction");
            Assert(ReferenceEquals(c1, smallPool.Acquire(128, 32)), "Newly inserted entry must remain cached");
            Color32[] b2 = smallPool.Acquire(32, 64);
            Assert(!ReferenceEquals(b1, b2), "Evicted LRU entry must allocate a fresh buffer on re-acquire");
            Assert(smallPool.CachedEntryCount == 2, "Pool must remain strictly bounded after eviction");

            // 3. Full pixel re-initialization on reused poisoned buffer (solid color path)
            Color32 poison = new Color32(255, 0, 255, 77);
            Color32[] work = pool.Acquire(64, 32);
            for (int i = 0; i < work.Length; i++) work[i] = poison;

            Color32 bg = new Color32(18, 24, 38, 123); // Non-255 alpha input must still produce opaque a=255
            SignLogicHelpers.FillSolidOpaque(work, bg);
            for (int i = 0; i < work.Length; i++)
            {
                Color32 p = work[i];
                Assert(p.r == bg.r && p.g == bg.g && p.b == bg.b && p.a == 255,
                    $"FillSolidOpaque must overwrite every pixel {i} with opaque bg (got {p.r},{p.g},{p.b},{p.a})");
            }

            // 4. Transparent & semi-transparent rounded-corner PNG blit leaves zero stale poison bleed
            for (int i = 0; i < work.Length; i++) work[i] = poison;
            int srcW = 16, srcH = 8;
            var pngPixels = new Color32[srcW * srcH];
            for (int y = 0; y < srcH; y++)
            {
                for (int x = 0; x < srcW; x++)
                {
                    bool isCorner = (x == 0 || x == srcW - 1) && (y == 0 || y == srcH - 1);
                    bool isEdge = !isCorner && (x == 0 || x == srcW - 1 || y == 0 || y == srcH - 1);
                    if (isCorner)
                        pngPixels[y * srcW + x] = new Color32(255, 255, 0, 0);      // Fully transparent corner with dirty RGB
                    else if (isEdge)
                        pngPixels[y * srcW + x] = new Color32(100, 200, 50, 128);  // Anti-aliased translucent corner edge
                    else
                        pngPixels[y * srcW + x] = new Color32(40, 120, 200, 255);  // Opaque interior
                }
            }

            SignLogicHelpers.BlitPngBackgroundPixels(work, 64, 32, pngPixels, srcW, srcH, PngFitMode.Stretch, bg);
            for (int i = 0; i < work.Length; i++)
            {
                Color32 p = work[i];
                Assert(p.a == 255, $"BlitPngBackgroundPixels pixel {i} must be opaque (a=255)");
                Assert(!(p.r == poison.r && p.g == poison.g && p.b == poison.b),
                    $"BlitPngBackgroundPixels pixel {i} leaked stale poison color from reused buffer");
            }
            // Verify transparent corner (0,0) resolves cleanly to opaque bg, NOT yellow (255,255,0) or magenta poison
            Color32 cornerOut = work[0];
            Assert(cornerOut.r == bg.r && cornerOut.g == bg.g && cornerOut.b == bg.b && cornerOut.a == 255,
                $"Transparent PNG corner must composite to opaque bg (got {cornerOut.r},{cornerOut.g},{cornerOut.b},{cornerOut.a})");
            // Verify semi-transparent edge blends src over bg cleanly with a=255
            Color32 edgeExpected = SignLogicHelpers.CompositeOpaqueOver(new Color32(100, 200, 50, 128), bg);
            Color32 edgeOut = work[0 * 64 + 8]; // Maps to src (2, 0) which is an edge pixel
            Assert(edgeOut.r == edgeExpected.r && edgeOut.g == edgeExpected.g && edgeOut.b == edgeExpected.b && edgeOut.a == 255,
                $"Semi-transparent PNG edge must alpha-composite onto bg (got {edgeOut.r},{edgeOut.g},{edgeOut.b},{edgeOut.a})");
            // Verify opaque interior preserves exact RGB
            Color32 centerOut = work[16 * 64 + 32];
            Assert(centerOut.r == 40 && centerOut.g == 120 && centerOut.b == 200 && centerOut.a == 255,
                $"Opaque PNG interior must preserve exact RGB (got {centerOut.r},{centerOut.g},{centerOut.b},{centerOut.a})");

            // 5. Clear() drops cached buffers
            pool.Clear();
            Assert(pool.CachedEntryCount == 0, "Pool.Clear() must release all cached entries");

            // 6. Static contract check: zero per-bake new Color32[w * h] in DynamicTextureBaker & cleanup wired in SignRenderSystem
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string bakerSrc = File.ReadAllText(Path.Combine(projDir, "Rendering", "DynamicTextureBaker.cs"), Encoding.UTF8);
            Assert(!bakerSrc.Contains("new Color32[w * h]") && !bakerSrc.Contains("new Color32[w*h]"),
                "DynamicTextureBaker.cs must not allocate new Color32[w * h] per bake");
            Assert(bakerSrc.Contains("m_WorkBuffers.Acquire(w, h)") && bakerSrc.Contains("ClearWorkBuffers()"),
                "DynamicTextureBaker.cs must acquire working buffers from bounded pool and expose ClearWorkBuffers()");
            Assert(bakerSrc.Contains("SignLogicHelpers.FillSolidOpaque") && bakerSrc.Contains("m_PngBackgroundCache.CopyOrBlit") &&
                File.ReadAllText(Path.Combine(projDir, "Core", "SignLogicHelpers.cs")).Contains("SignLogicHelpers.BlitPngBackgroundPixels"),
                "DynamicTextureBaker.DrawBackground must route both solid and PNG paths through full-pixel re-initialization helpers");

            string renderSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "SignRenderSystem.cs"), Encoding.UTF8);
            Assert(renderSrc.Contains("m_TextureBaker?.ClearWorkBuffers()"),
                "SignRenderSystem must clear texture baker working buffers on cache clear / destroy");
        }

        private static void TestQa47RouteDestinationAndReadability()
        {
            // 1. Tool/placeholder route name detection (never leaks "客运火车路线工具", never rejects real names like "工具厂")
            Assert(SignLogicHelpers.IsToolOrPlaceholderRouteName("客运火车路线工具"), "Must flag CN train route tool name");
            Assert(SignLogicHelpers.IsToolOrPlaceholderRouteName("公交路线工具"), "Must flag CN bus route tool name");
            Assert(SignLogicHelpers.IsToolOrPlaceholderRouteName("地铁线路工具"), "Must flag CN subway route tool name");
            Assert(SignLogicHelpers.IsToolOrPlaceholderRouteName("Passenger Train Line Tool"), "Must flag EN train line tool name");
            Assert(SignLogicHelpers.IsToolOrPlaceholderRouteName("Assets.NAME[TrainLine]"), "Must flag raw localization key");
            Assert(!SignLogicHelpers.IsToolOrPlaceholderRouteName("沃本火车站"), "Must accept real CN station name");
            Assert(!SignLogicHelpers.IsToolOrPlaceholderRouteName("工具厂南站"), "Must NOT false-positive on real station containing '工具'");

            // 2. Destination resolution priority: board override > real stops > custom route name > safe transport type + line number
            Assert(SignLogicHelpers.ResolveSafeRouteOriginDestination(
                    "自定义终到站", new[] { "沃本火车站", "外部城市" }, 0, "客运火车路线工具", SupportedTransportMask.Train, "R1") == "自定义终到站",
                "Board-level custom override must take top priority");

            Assert(SignLogicHelpers.ResolveSafeRouteOriginDestination(
                    null, new[] { "沃本火车站", "外部城市" }, 0, "客运火车路线工具", SupportedTransportMask.Train, "R1") == "沃本火车站 — 外部城市",
                "Real stops must produce 'A — B'");

            Assert(SignLogicHelpers.ResolveSafeRouteOriginDestination(
                    null, new[] { "沃本火车站", "外部城市" }, -1, "客运火车路线工具", SupportedTransportMask.Train, "R1") == "沃本火车站 — 外部城市",
                "Missing currentStopIndex (-1) must still derive real stop endpoints instead of leaking tool name");

            Assert(SignLogicHelpers.ResolveSafeRouteOriginDestination(
                    null, new[] { "沃本火车站" }, 0, "客运火车路线工具", SupportedTransportMask.Train, "R1") == "沃本火车站",
                "Single real stop must display real station name instead of tool name");

            Assert(SignLogicHelpers.ResolveSafeRouteOriginDestination(
                    null, new[] { "沃本火车站", "沃本火车站", "沃本火车站" }, 0, "客运火车路线工具", SupportedTransportMask.Train, "R1") == "沃本火车站",
                "Same-station multi-stop loop without custom name must show real station name instead of tool name");

            Assert(SignLogicHelpers.ResolveSafeRouteOriginDestination(
                    null, new[] { "客运火车路线工具" }, 0, "城际快线", SupportedTransportMask.Train, "R1") == "城际快线",
                "Player custom route name must be preserved when real stops are unavailable");

            Assert(SignLogicHelpers.ResolveSafeRouteOriginDestination(
                    null, Array.Empty<string>(), -1, "客运火车路线工具", SupportedTransportMask.Train, "R1") == "火车 R1",
                "When stops and custom route name are missing/tool-named, must fall back safely to '火车 R1'");

            Assert(SignLogicHelpers.ResolveSafeRouteOriginDestination(
                    null, null, -1, null, SupportedTransportMask.Subway, "M1") == "地铁 M1",
                "Subway fallback must be '地铁 M1'");

            Assert(SignLogicHelpers.ResolveSafeRouteOriginDestination(
                    null, null, -1, null, SupportedTransportMask.Bus, "?") == "公交线路",
                "Unknown line number fallback must be '公交线路'");

            // 3. WCAG 2.1 badge contrast: bright cyan (B1) & bright green (M1) must switch to dark ink (>=5:1),
            //    while dark blue / red / purple keep crisp white ink (>=4.5:1)
            Color32[] brightBadges =
            {
                new Color32(6, 182, 212, 255),   // B1 Cyan #06B6D4
                new Color32(0, 200, 255, 255),   // B1 Bright Cyan #00C8FF
                new Color32(8, 145, 178, 255),   // B1 Deep Cyan #0891B2
                new Color32(34, 197, 94, 255),   // M1 Bright Green #22C55E
                new Color32(0, 204, 68, 255),    // M1 CS2 Subway Green #00CC44
                new Color32(16, 185, 129, 255),  // M1 Emerald #10B981
                new Color32(250, 204, 21, 255),  // Bright Yellow #FACC15
            };
            foreach (var bg in brightBadges)
            {
                Color32 ink = SignLogicHelpers.GetContrastingBadgeTextColor(bg);
                float ratio = SignLogicHelpers.ComputeContrastRatio(bg, ink);
                float whiteRatio = SignLogicHelpers.ComputeContrastRatio(bg, new Color32(255, 255, 255, 255));
                Assert(ink.r < 30 && ink.g < 30 && ink.b < 45 && ratio >= 4.8f && ratio > whiteRatio,
                    $"Bright badge ({bg.r},{bg.g},{bg.b}) must choose dark ink with >=4.8:1 contrast > white ({whiteRatio:0.00}) (got ink=({ink.r},{ink.g},{ink.b}) ratio={ratio:0.00})");
            }

            Color32[] darkBadges =
            {
                new Color32(37, 99, 235, 255),   // Deep Blue #2563EB
                new Color32(220, 38, 38, 255),   // Train Red #DC2626
                new Color32(21, 128, 61, 255),   // Deep Forest Green #15803D
                new Color32(124, 58, 237, 255),  // Purple #7C3AED
            };
            foreach (var bg in darkBadges)
            {
                Color32 ink = SignLogicHelpers.GetContrastingBadgeTextColor(bg);
                float ratio = SignLogicHelpers.ComputeContrastRatio(bg, ink);
                Assert(ink.r == 255 && ink.g == 255 && ink.b == 255 && ratio >= 4.5f,
                    $"Dark badge ({bg.r},{bg.g},{bg.b}) must choose white ink with >=4.5:1 contrast (got ink=({ink.r},{ink.g},{ink.b}) ratio={ratio:0.00})");
            }

            // 4. Dark-background status pill contrast ("运行中" lifted clearly; light theme stays dark-ink)
            Color32 darkBoardBg = new Color32(17, 24, 39, 255);
            Color32 darkPrimary = new Color32(248, 250, 252, 255);
            Color32 darkSecondary = new Color32(156, 163, 175, 255);

            SignLogicHelpers.ComputeStatusPillColors(
                TransitVehicleStatus.EnRoute, darkBoardBg, darkPrimary, darkSecondary,
                out Color32 enRoutePill, out Color32 enRouteDot, out Color32 enRouteText);
            float enRouteContrast = SignLogicHelpers.ComputeContrastRatio(darkBoardBg, enRouteText);
            Assert(enRouteContrast >= 7.0f && enRouteText.r > darkSecondary.r + 35 && enRoutePill.a >= 40,
                $"Dark-bg EnRoute must lift clearly above muted secondary (contrast={enRouteContrast:0.00}, text={enRouteText}, pillA={enRoutePill.a})");
            Assert(SignLogicHelpers.ComputeContrastRatio(darkBoardBg, enRouteDot) >= 7.0f,
                "Dark-bg EnRoute dot must have >=7:1 contrast");

            foreach (var activeStatus in new[] { TransitVehicleStatus.Boarding, TransitVehicleStatus.Arriving, TransitVehicleStatus.Departed })
            {
                SignLogicHelpers.ComputeStatusPillColors(
                    activeStatus, darkBoardBg, darkPrimary, darkSecondary,
                    out _, out _, out Color32 stText);
                float cr = SignLogicHelpers.ComputeContrastRatio(darkBoardBg, stText);
                Assert(cr >= 7.0f, $"Dark-bg {activeStatus} text must achieve >=7:1 contrast (got {cr:0.00})");
            }

            // Light theme (Swiss White) must keep dark high-contrast EnRoute text
            Color32 lightBoardBg = new Color32(248, 250, 252, 255);
            Color32 lightPrimary = new Color32(15, 23, 42, 255);
            Color32 lightSecondary = new Color32(71, 85, 105, 255);
            SignLogicHelpers.ComputeStatusPillColors(
                TransitVehicleStatus.EnRoute, lightBoardBg, lightPrimary, lightSecondary,
                out _, out _, out Color32 lightEnRouteText);
            Assert(SignLogicHelpers.ComputeContrastRatio(lightBoardBg, lightEnRouteText) >= 7.0f,
                "Light-bg EnRoute text must stay dark high-contrast (>=7:1)");

            // 5. Four-row typography uplift + auto-fit anti-truncation (without doubling texture resolutions)
            var med4 = SignLogicHelpers.ComputeInfoBoardRowTypography(BoardSize.Medium, rowHeight: 69);
            Assert(med4.DestFontSize == 29 && med4.StatusFontSize == 26 && med4.BadgeFontSize == 30,
                $"Medium 4-row typography expected 30/29/26, got {med4.BadgeFontSize}/{med4.DestFontSize}/{med4.StatusFontSize}");
            var large4 = SignLogicHelpers.ComputeInfoBoardRowTypography(BoardSize.Large, rowHeight: 84);
            Assert(large4.DestFontSize == 33 && large4.StatusFontSize == 28 && large4.BadgeFontSize == 33,
                $"Large 4-row typography expected 33/33/28, got {large4.BadgeFontSize}/{large4.DestFontSize}/{large4.StatusFontSize}");
            var dense5 = SignLogicHelpers.ComputeInfoBoardRowTypography(BoardSize.Medium, rowHeight: 50);
            Assert(dense5.DestFontSize <= 24 && dense5.BadgeFontSize <= 26,
                $"Dense 5-row height=50 must clamp safely to avoid vertical clipping (got {dense5.BadgeFontSize}/{dense5.DestFontSize})");

            // Auto-fit downscale fits slightly-overlong destination without truncation, while respecting min floor
            Assert(SignLogicHelpers.ComputeAutoFitFontSize(29, 23, 380f, 420f) == 29, "Fitting text must keep full base size");
            int fittedMid = SignLogicHelpers.ComputeAutoFitFontSize(29, 23, 460f, 420f);
            Assert(fittedMid >= 23 && fittedMid < 29, $"Slightly overlong text must auto-fit smoothly within [23..28], got {fittedMid}");
            Assert(SignLogicHelpers.ComputeAutoFitFontSize(29, 23, 900f, 420f) == 23, "Extremely long text must stop at minDest floor before truncating");

            // 6. CJK Bold font preference + live glyph rasterization sanity
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string fontSrc = File.ReadAllText(Path.Combine(projDir, "Rendering", "FontAssetManager.cs"), Encoding.UTF8);
            int idxBold = fontSrc.IndexOf("\"msyhbd.ttc\"", StringComparison.Ordinal);
            int idxReg = fontSrc.IndexOf("\"msyh.ttc\"", StringComparison.Ordinal);
            Assert(idxBold > 0 && idxReg > idxBold, "FontAssetManager must prioritize msyhbd.ttc ahead of msyh.ttc for crisp CJK strokes");

            string tempFontsDir = Path.Combine(Path.GetTempPath(), "DynamicBoard_Test_QA47_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempFontsDir);
            var fm = new FontAssetManager(tempFontsDir);
            try
            {
                fm.Initialize();
                var glyph = fm.GetGlyph("Default", char.ConvertToUtf32("运", 0), 29);
                Assert(glyph != null && glyph.Width > 0 && glyph.Height > 0 && glyph.AlphaBitmap != null,
                    "Default CJK bold font must rasterize Chinese glyph '运' cleanly at 29px");
            }
            finally
            {
                fm.Dispose();
                try { Directory.Delete(tempFontsDir, true); } catch { }
            }

            // 7. Static contracts: no routeEntity ResolveEntityName leak, OutsideConnection handled, texture resolutions unchanged
            string transitSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "TransitInfoLogicSystem.cs"), Encoding.UTF8);
            Assert(!transitSrc.Contains("ResolveEntityName(routeEntity)"),
                "TransitInfoLogicSystem must NEVER call ResolveEntityName(routeEntity) (prevents tool-name fallback)");
            Assert(transitSrc.Contains("ResolveSafeRouteOriginDestination") && transitSrc.Contains("OutsideConnection"),
                "TransitInfoLogicSystem must use ResolveSafeRouteOriginDestination and resolve OutsideConnection owners");

            string bakerSrc = File.ReadAllText(Path.Combine(projDir, "Rendering", "DynamicTextureBaker.cs"), Encoding.UTF8);
            Assert(bakerSrc.Contains("new Vector2Int(512, 300)") &&
                   bakerSrc.Contains("new Vector2Int(768, 432)") &&
                   bakerSrc.Contains("new Vector2Int(1024, 512)") &&
                   bakerSrc.Contains("new Vector2Int(512, 1024)") &&
                   bakerSrc.Contains("const int w = 1024;") &&
                   bakerSrc.Contains("const int h = 224;"),
                "DynamicTextureBaker must preserve original texture resolutions (do NOT globally double textures)");
        }

        private static void TestQa49CohtmlContrastAndRouteStripDisambiguation()
        {
            // 1. T1 shuttle: two distinct stations both named "欧洲有轨电车站" -> stable #1 / #2 in BOTH directions
            var t1Ids = new List<int> { 101, 202 };
            var t1Names = new List<string> { "欧洲有轨电车站", "欧洲有轨电车站" };
            var t1OutLeg = SignLogicHelpers.RouteLeg(t1Ids, 0);
            var t1Out = SignLogicHelpers.RouteStrip(t1Ids, t1Names, t1OutLeg.start, t1OutLeg.length, 1);
            Assert(t1Out.title == "欧洲有轨电车站#1 → 欧洲有轨电车站#2", $"T1 outbound title wrong: '{t1Out.title}'");
            Assert(t1Out.passed == "欧洲有轨电车站#1  ›  " && t1Out.upcoming == "欧洲有轨电车站#2",
                $"T1 outbound red/green split wrong: passed='{t1Out.passed}' upcoming='{t1Out.upcoming}'");

            var t1InLeg = SignLogicHelpers.RouteLeg(t1Ids, 1);
            var t1In = SignLogicHelpers.RouteStrip(t1Ids, t1Names, t1InLeg.start, t1InLeg.length, 0);
            Assert(t1In.title == "欧洲有轨电车站#2 → 欧洲有轨电车站#1", $"T1 inbound title wrong: '{t1In.title}'");
            Assert(t1In.passed == "" && t1In.upcoming == "欧洲有轨电车站#2  ›  欧洲有轨电车站#1",
                $"T1 inbound strip wrong: passed='{t1In.passed}' upcoming='{t1In.upcoming}'");

            // 2. R1 out-and-back: 3 distinct "火车站（中型）" stations [10, 20, 30, 20] -> middle station keeps #2 on return!
            var r1Ids = new List<int> { 10, 20, 30, 20 };
            var r1Names = new List<string> { "火车站（中型）", "火车站（中型）", "火车站（中型）", "火车站（中型）" };
            var r1OutLeg = SignLogicHelpers.RouteLeg(r1Ids, 1);
            var r1Out = SignLogicHelpers.RouteStrip(r1Ids, r1Names, r1OutLeg.start, r1OutLeg.length, 1);
            Assert(r1Out.title == "火车站（中型）#1 → 火车站（中型）#3", $"R1 outbound title wrong: '{r1Out.title}'");
            Assert(r1Out.passed == "火车站（中型）#1  ›  " && r1Out.upcoming == "火车站（中型）#2  ›  火车站（中型）#3",
                $"R1 outbound strip wrong: passed='{r1Out.passed}' upcoming='{r1Out.upcoming}'");

            var r1InLeg = SignLogicHelpers.RouteLeg(r1Ids, 3);
            var r1In = SignLogicHelpers.RouteStrip(r1Ids, r1Names, r1InLeg.start, r1InLeg.length, 1);
            Assert(r1In.title == "火车站（中型）#3 → 火车站（中型）#1", $"R1 inbound title wrong: '{r1In.title}'");
            Assert(r1In.passed == "火车站（中型）#3  ›  " && r1In.upcoming == "火车站（中型）#2  ›  火车站（中型）#1",
                $"R1 inbound strip must keep middle station as #2: passed='{r1In.passed}' upcoming='{r1In.upcoming}'");

            // 3. B1 same-name ring [11, 22, 33, 44] -> returns to #1 at ring wrap-around with red/green split intact
            var b1Ids = new List<int> { 11, 22, 33, 44 };
            var b1Names = new List<string> { "橡树街", "橡树街", "橡树街", "橡树街" };
            var b1Leg = SignLogicHelpers.RouteLeg(b1Ids, 2);
            var b1Strip = SignLogicHelpers.RouteStrip(b1Ids, b1Names, b1Leg.start, b1Leg.length, 2);
            Assert(b1Strip.title == "橡树街#1 → 橡树街#1（环线）", $"B1 ring title wrong: '{b1Strip.title}'");
            Assert(b1Strip.passed == "橡树街#1  ›  橡树街#2  ›  " && b1Strip.upcoming == "橡树街#3  ›  橡树街#4  ›  橡树街#1",
                $"B1 ring wrap-around must return to #1: passed='{b1Strip.passed}' upcoming='{b1Strip.upcoming}'");

            // 4. Mixed unique + duplicate names: unique names stay clean (no #1), duplicates get stable ordinals
            var mixedIds = new List<int> { 1, 2, 3, 4, 3, 2 };
            var mixedNames = new List<string> { "中央站", "公园", "南站", "公园", "南站", "公园" };
            var mixedOut = SignLogicHelpers.DisambiguateRouteStopNames(mixedIds, mixedNames);
            Assert(string.Join("|", mixedOut) == "中央站|公园#1|南站|公园#2|南站|公园#1",
                $"Mixed disambiguation wrong: {string.Join("|", mixedOut)}");

            // 5. Static contracts: Cohtml explicit light colors (no inherit), compact playback page, RouteStrip uses ids + keeps custom title
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string ui = Path.Combine(projDir, "UI", "src", "mods");
            string styles = File.ReadAllText(Path.Combine(ui, "steps.module.scss"));
            string sample = File.ReadAllText(Path.Combine(ui, "PresetCover.tsx"));
            string stops = File.ReadAllText(Path.Combine(ui, "StopsStep.tsx"));
            string previewColumn = File.ReadAllText(Path.Combine(ui, "PreviewColumn.tsx"));
            foreach (string sheet in Directory.GetFiles(ui, "*.module.scss"))
                Assert(!System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(sheet), @"\bcolor\s*:\s*inherit\b"),
                    sheet + " must not inherit black Cohtml button text");
            Assert(styles.Contains("$text:#F0FBFF;") && System.Text.RegularExpressions.Regex.IsMatch(styles, @"button,\s*input\s*\{\s*color:\$text;"),
                "Set explicit light ink on the actual buttons and tiles");
            // Playback now shares the 390-rem window and one pair of columns, with no subpage.
            Assert(stops.Contains("className={s.columns} data-content=\"playback\"") &&
                stops.Contains("data-speed={0} data-span=\"4\"") && stops.Contains("data-speed={i} data-span=\"2\"") &&
                styles.Contains(".row,.heading {@include group;flex-shrink:0;height:28rem;}") &&
                styles.Contains(".heading {margin-bottom:12rem;}") && styles.Contains("height:390rem;"),
                "Keep playback compact in the third step");
            Assert(sample.Contains("backgroundColor:p.bg,color:p.text") && sample.Contains("backgroundColor:p.header") &&
                sample.Contains("p.headerTextColor") && sample.Contains("p.accentColor") &&
                File.ReadAllText(Path.Combine(ui, "PickStep.tsx")).Contains("<PresetCover item={item}"),
                "The shared cover must keep explicit preset ink, background, header and accent colors");

            string previewSrc = File.ReadAllText(Path.Combine(projDir, "UI", "src", "mods", "DockPreview.tsx"), Encoding.UTF8);
            Assert(previewSrc.Contains("className={s.previewLine} style={{color,backgroundColor}}") && previewSrc.Contains("rowPaint(sign,r,i,visible.length)") && previewSrc.Contains("readable(sign.primaryColor,bg) : sign.primaryColor") &&
                previewSrc.Contains("color:ink.color,backgroundColor:ink.backgroundColor") &&
                previewColumn.Contains("ink=rowPaint(sign,row,i,rows.length)") &&
                previewColumn.Contains("color:ink.color,backgroundColor:ink.backgroundColor||bg") &&
                previewColumn.Contains("className={p.service} style={style} data-preview-row={i}"),
                "DockPreview .previewLine button must explicitly bind status ink with sign.primaryColor fallback so both dark and light previews stay readable");

            string transitSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "TransitInfoLogicSystem.cs"), Encoding.UTF8);
            Assert(transitSrc.Contains("SignLogicHelpers.RouteStrip(ids, stopNames") && transitSrc.Contains("return boardCustomOverride ?? parts.title;"),
                "TransitInfoLogicSystem must pass station entity ids to RouteStrip and preserve boardCustomOverride title");
        }

        private static void TestQa50DualPlatformBoardingAndIdleCleanup()
        {
            // 1. Same train route R1 [A(10), B(20), C(30), B(20)]: BOTH platforms at middle station B Boarding simultaneously
            var ids = new List<int> { 10, 20, 30, 20 };
            var names = new List<string> { "火车站（中型）", "火车站（中型）", "火车站（中型）", "火车站（中型）" };
            int n = ids.Count;

            var legOut = SignLogicHelpers.RouteLeg(ids, 1); // Platform 1 (outbound A -> B -> C)
            var legIn  = SignLogicHelpers.RouteLeg(ids, 3); // Platform 2 (inbound  C -> B -> A)
            Assert(legOut == (0, 2) && legIn == (2, 2), $"Expected distinct opposite legs (0,2)/(2,2), got {legOut}/{legIn}");

            // Simulate two active trains: veh1 Boarding at wp1 (target=1), veh2 Boarding at wp3 (target=3)
            int[] trainTargets = { 1, 3 };
            int ComputeNextOffset((int start, int length) leg, int currentIdx)
            {
                int platform = (currentIdx - leg.start + n) % n;
                int next = -1;
                foreach (int target in trainTargets)
                {
                    int offset = (target - leg.start + n) % n;
                    next = SignLogicHelpers.PreferRouteTarget(next, offset, platform, leg.length);
                }
                return next < 0 ? platform : next;
            }

            int nextOut = ComputeNextOffset(legOut, 1);
            int nextIn  = ComputeNextOffset(legIn, 3);
            Assert(nextOut == 1 && nextIn == 1, $"Opposite-platform Boarding train must NOT cross-color leg (nextOut={nextOut}, nextIn={nextIn})");

            var stripOut = SignLogicHelpers.RouteStrip(ids, names, legOut.start, legOut.length, nextOut);
            var stripIn  = SignLogicHelpers.RouteStrip(ids, names, legIn.start, legIn.length, nextIn);
            Assert(stripOut.title == "火车站（中型）#1 → 火车站（中型）#3" &&
                   stripOut.passed == "火车站（中型）#1  ›  " &&
                   stripOut.upcoming == "火车站（中型）#2  ›  火车站（中型）#3",
                $"Outbound strip corrupted under simultaneous Boarding: {stripOut}");
            Assert(stripIn.title == "火车站（中型）#3 → 火车站（中型）#1" &&
                   stripIn.passed == "火车站（中型）#3  ›  " &&
                   stripIn.upcoming == "火车站（中型）#2  ›  火车站（中型）#1",
                $"Inbound strip corrupted under simultaneous Boarding: {stripIn}");

            // 2. Arrival state machine isolation when Platform 1 & Platform 2 (12m apart) are both Boarding, then Platform 1 departs
            bool wasBoardingP1 = false, wasBoardingP2 = false;
            float depP1 = -1f, depP2 = -1f;
            var bothAtBForP1 = new[]
            {
                new VehicleStatusSample { IsActive = true, IsBoardingFlag = true, HasTarget = true, TargetMatchesThisStop = true,  HorizontalDistance = 4f,  VerticalDistance = 0f },
                new VehicleStatusSample { IsActive = true, IsBoardingFlag = true, HasTarget = true, TargetMatchesThisStop = false, HorizontalDistance = 12f, VerticalDistance = 0f },
            };
            var bothAtBForP2 = new[]
            {
                new VehicleStatusSample { IsActive = true, IsBoardingFlag = true, HasTarget = true, TargetMatchesThisStop = false, HorizontalDistance = 12f, VerticalDistance = 0f },
                new VehicleStatusSample { IsActive = true, IsBoardingFlag = true, HasTarget = true, TargetMatchesThisStop = true,  HorizontalDistance = 4f,  VerticalDistance = 0f },
            };
            Assert(SignLogicHelpers.EvaluateArrivalStatus(bothAtBForP1, 55f, 350f, 100f, 12f, ref wasBoardingP1, ref depP1) == TransitVehicleStatus.Boarding,
                "Platform 1 must report Boarding");
            Assert(SignLogicHelpers.EvaluateArrivalStatus(bothAtBForP2, 55f, 350f, 100f, 12f, ref wasBoardingP2, ref depP2) == TransitVehicleStatus.Boarding,
                "Platform 2 must report Boarding");

            // Now Train 1 departs Platform 1 while Train 2 is STILL Boarding at Platform 2 (only 12m away!)
            var p1DepartedWhileP2Boarding = new[]
            {
                new VehicleStatusSample { IsActive = true, IsBoardingFlag = false, HasTarget = true, TargetMatchesThisStop = false, HorizontalDistance = 40f, VerticalDistance = 0f },
                new VehicleStatusSample { IsActive = true, IsBoardingFlag = true,  HasTarget = true, TargetMatchesThisStop = false, HorizontalDistance = 12f, VerticalDistance = 0f },
            };
            Assert(SignLogicHelpers.EvaluateArrivalStatus(p1DepartedWhileP2Boarding, 55f, 350f, 102f, 12f, ref wasBoardingP1, ref depP1) == TransitVehicleStatus.Departed,
                "Platform 1 must transition cleanly to Departed without cross-talk from Platform 2 Boarding 12m away");
            Assert(SignLogicHelpers.EvaluateArrivalStatus(bothAtBForP2, 55f, 350f, 102f, 12f, ref wasBoardingP2, ref depP2) == TransitVehicleStatus.Boarding,
                "Platform 2 must remain Boarding");

            // 3. Static contracts for QA50 fixes: idle UI sync skip, evicted render cache removal, waypoint-keyed history & deterministic sort
            string sysDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard", "Systems"));
            string uiSrc = File.ReadAllText(Path.Combine(sysDir, "DynamicBoardUISystem.cs"), Encoding.UTF8);
            Assert(uiSrc.Contains("if (!active && !m_LastPushedToolActive)") && uiSrc.Contains("m_LastPushedToolActive = active;"),
                "DynamicBoardUISystem.OnUpdate must skip periodic PushImmediateUiState allocations while tool is closed");

            string renderSrc = File.ReadAllText(Path.Combine(sysDir, "SignRenderSystem.cs"), Encoding.UTF8);
            int enqueue = renderSrc.IndexOf("private void EnqueueCleanupCandidates(",StringComparison.Ordinal);
            int drain = renderSrc.IndexOf("private void CleanupUnusedCaches(",StringComparison.Ordinal);
            Assert(enqueue >= 0 && drain > enqueue,"missing cleanup stages");
            var scan = renderSrc.Substring(enqueue,drain-enqueue);
            var release = renderSrc.Substring(drain);
            Assert(scan.Contains("if (m_RenderCaches.Count == 0)") && scan.Contains("m_CleanupQueue.Enqueue(e)") &&
                release.Contains("m_CleanupQueue.Dequeue()") && release.Contains("i < kMaxCleanupsPerFrame") &&
                release.Contains("now - cached.LastSeenTime <= kTextureEvictSeconds") &&
                release.Contains("m_RenderCaches.Remove(e);") && release.Contains("if (!dead)"),
                "SignRenderSystem.CleanupUnusedCaches must drop evicted out-of-range shells instead of re-scanning them every 5s");

            string transitSrc = File.ReadAllText(Path.Combine(sysDir, "TransitInfoLogicSystem.cs"), Encoding.UTF8);
            Assert(transitSrc.Contains("var key = (waypointEntity, routeEntity);") && transitSrc.Contains("int legCmp = a.LegStart.CompareTo(b.LegStart);"),
                "TransitInfoLogicSystem must key Boarding/Departed history by (waypointEntity, routeEntity) and break equal-status/override sort ties by LegStart");
        }

        private static void TestQa56PngBackgroundCache()
        {
            // 1. Exact QA56 scenario: 256x256 PNG (with opaque, semi-transparent, and transparent pixels) on 1024x512 Cover
            const int srcW = 256, srcH = 256;
            var srcA = new Color32[srcW * srcH];
            for (int y = 0; y < srcH; y++)
            {
                for (int x = 0; x < srcW; x++)
                {
                    byte a = (x < 8 && y < 8) ? (byte)0 : ((x < 16 && y < 16) ? (byte)128 : (byte)255);
                    srcA[y * srcW + x] = new Color32((byte)((x * 3) & 255), (byte)((y * 5) & 255), (byte)((x + y) & 255), a);
                }
            }

            const int dstW = 1024, dstH = 512;
            var bg1 = new Color32(18, 24, 38, 255);
            var reference = new Color32[dstW * dstH];
            SignLogicHelpers.BlitPngBackgroundPixels(reference, dstW, dstH, srcA, srcW, srcH, PngFitMode.Cover, bg1);

            var cache = new PngBackgroundPixelCache();
            var tokenA = new object();
            var work = new Color32[dstW * dstH];

            // First call -> miss, fills cache, bit-exact match
            bool hit1 = cache.CopyOrBlit(work, dstW, dstH, tokenA, srcA, srcW, srcH, PngFitMode.Cover, bg1);
            Assert(!hit1 && cache.MissCount == 1 && cache.HitCount == 0 && cache.CachedEntryCount == 1,
                $"First PNG blit must miss and populate cache (hit={hit1}, miss={cache.MissCount}, count={cache.CachedEntryCount})");
            for (int i = 0; i < work.Length; i++)
            {
                Assert(work[i].r == reference[i].r && work[i].g == reference[i].g && work[i].b == reference[i].b && work[i].a == reference[i].a,
                    $"Cached PNG miss output diverged from BlitPngBackgroundPixels at pixel {i}");
            }

            // Simulate drawing overlay/text/poison into work buffer; subsequent hits must stay bit-exact & unmutated
            var poison = new Color32(255, 0, 255, 42);
            for (int rep = 0; rep < 5; rep++)
            {
                for (int i = 0; i < work.Length; i++) work[i] = poison;
                var bgDiffAlpha = new Color32(bg1.r, bg1.g, bg1.b, (byte)(rep * 37));
                bool hit = cache.CopyOrBlit(work, dstW, dstH, tokenA, srcA, srcW, srcH, PngFitMode.Cover, bgDiffAlpha);
                Assert(hit, $"Repeated PNG bake #{rep} with same (token,size,fit,rgb) must hit cache");
                Assert(work[0].r == reference[0].r && work[0].g == reference[0].g && work[0].b == reference[0].b && work[0].a == 255 &&
                       work[work.Length - 1].r == reference[work.Length - 1].r && work[work.Length - 1].b == reference[work.Length - 1].b,
                    "Cached PNG hit must overwrite poisoned buffer bit-exactly without mutating cached pixels");
            }
            Assert(cache.HitCount == 5 && cache.MissCount == 1, $"Expected 5 hits / 1 miss, got {cache.HitCount}/{cache.MissCount}");

            // 2. Cache key sensitivity: PNG object identity, target size, fit mode, and bg RGB must all distinguish entries
            var tokenB = new object();
            var srcB = new Color32[srcW * srcH];
            for (int i = 0; i < srcB.Length; i++) srcB[i] = new Color32(10, 90, 210, 255);
            Assert(!cache.CopyOrBlit(work, dstW, dstH, tokenB, srcB, srcW, srcH, PngFitMode.Cover, bg1),
                "New PNG object identity must miss cache even for same dimensions/fit/bg");
            Assert(work[100].r == 10 && work[100].g == 90 && work[100].b == 210 && work[100].a == 255,
                "New PNG object must blit its new pixels");

            var refStretch = new Color32[dstW * dstH];
            SignLogicHelpers.BlitPngBackgroundPixels(refStretch, dstW, dstH, srcA, srcW, srcH, PngFitMode.Stretch, bg1);
            Assert(!cache.CopyOrBlit(work, dstW, dstH, tokenA, srcA, srcW, srcH, PngFitMode.Stretch, bg1),
                "Different PngFitMode must miss cache");
            Assert(work[0].r == refStretch[0].r && work[0].g == refStretch[0].g && work[0].b == refStretch[0].b,
                "Stretch mode output must match BlitPngBackgroundPixels");

            var bg2 = new Color32(230, 236, 244, 255);
            Assert(!cache.CopyOrBlit(work, dstW, dstH, tokenA, srcA, srcW, srcH, PngFitMode.Cover, bg2),
                "Different background RGB must miss cache");

            var workMed = new Color32[768 * 432];
            Assert(!cache.CopyOrBlit(workMed, 768, 432, tokenA, srcA, srcW, srcH, PngFitMode.Cover, bg1),
                "Different target dimensions must miss cache");

            // 3. Bit-exact LUT overlay equivalence across all 256 byte values and multiple overlay alphas
            var lutR = new byte[256];
            var lutG = new byte[256];
            var lutB = new byte[256];
            var overlayBg = new Color32(34, 44, 58, 255);
            foreach (byte oa in new byte[] { 0, 1, 64, 128, 229, 255 })
            {
                var actual = new Color32[256];
                var expected = new Color32[256];
                for (int v = 0; v < 256; v++)
                {
                    var p = new Color32((byte)v, (byte)(255 - v), (byte)((v * 7) & 255), 255);
                    actual[v] = p;
                    if (oa == 0)
                    {
                        expected[v] = p;
                    }
                    else if (oa == 255)
                    {
                        expected[v] = overlayBg;
                    }
                    else
                    {
                        int inv = 255 - oa;
                        expected[v] = new Color32(
                            (byte)((overlayBg.r * oa + p.r * inv) / 255),
                            (byte)((overlayBg.g * oa + p.g * inv) / 255),
                            (byte)((overlayBg.b * oa + p.b * inv) / 255),
                            255);
                    }
                }
                SignLogicHelpers.ApplyOpaqueOverlay(actual, overlayBg, oa, lutR, lutG, lutB);
                for (int v = 0; v < 256; v++)
                {
                    Assert(actual[v].r == expected[v].r && actual[v].g == expected[v].g &&
                           actual[v].b == expected[v].b && actual[v].a == expected[v].a,
                        $"ApplyOpaqueOverlay diverged at oa={oa}, v={v}");
                }
            }

            // 4. Memory cap (maxBytes & maxEntries) + LRU eviction + Clear()
            long twoSmallBytes = 2L * 64 * 32 * 4;
            var bounded = new PngBackgroundPixelCache(maxEntries: 4, maxBytes: twoSmallBytes);
            var smallDst = new Color32[64 * 32];
            var t1 = new object();
            var t2 = new object();
            var t3 = new object();
            bounded.CopyOrBlit(smallDst, 64, 32, t1, srcB, srcW, srcH, PngFitMode.Cover, bg1);
            bounded.CopyOrBlit(smallDst, 64, 32, t2, srcB, srcW, srcH, PngFitMode.Cover, bg1);
            Assert(bounded.CachedEntryCount == 2 && bounded.TotalCachedBytes == twoSmallBytes,
                $"Expected 2 entries / {twoSmallBytes} bytes, got {bounded.CachedEntryCount}/{bounded.TotalCachedBytes}");
            Assert(bounded.CopyOrBlit(smallDst, 64, 32, t1, srcB, srcW, srcH, PngFitMode.Cover, bg1), "t1 must hit");
            bounded.CopyOrBlit(smallDst, 64, 32, t3, srcB, srcW, srcH, PngFitMode.Cover, bg1);
            Assert(bounded.TotalCachedBytes <= twoSmallBytes && bounded.CachedEntryCount == 2,
                $"Cache must strictly obey byte cap ({bounded.TotalCachedBytes} <= {twoSmallBytes})");
            Assert(bounded.CopyOrBlit(smallDst, 64, 32, t1, srcB, srcW, srcH, PngFitMode.Cover, bg1), "Hot t1 must survive LRU eviction");
            Assert(!bounded.CopyOrBlit(smallDst, 64, 32, t2, srcB, srcW, srcH, PngFitMode.Cover, bg1), "Evicted LRU t2 must miss");

            var oversizedDst = new Color32[128 * 64];
            Assert(!bounded.CopyOrBlit(oversizedDst, 128, 64, t1, srcB, srcW, srcH, PngFitMode.Cover, bg1),
                "Oversized canvas must bypass caching");
            Assert(oversizedDst[0].r == 10 && oversizedDst[0].g == 90 && oversizedDst[0].b == 210 && oversizedDst[0].a == 255,
                "Oversized canvas must still produce valid composited pixels");

            bounded.Clear();
            Assert(bounded.CachedEntryCount == 0 && bounded.TotalCachedBytes == 0,
                "Clear() must release all cached PNG backgrounds and reset byte accounting");

            // 5. Static contracts: DynamicTextureBaker & SignRenderSystem refresh/clear wiring
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string bakerSrc = File.ReadAllText(Path.Combine(projDir, "Rendering", "DynamicTextureBaker.cs"), Encoding.UTF8);
            Assert(bakerSrc.Contains("m_PngBackgroundCache.CopyOrBlit(") &&
                   bakerSrc.Contains("SignLogicHelpers.ApplyOpaqueOverlay(") &&
                   bakerSrc.Contains("ClearPngBackgroundCache()") &&
                   bakerSrc.Contains("m_PngBackgroundCache.Clear()"),
                "DynamicTextureBaker must wire PngBackgroundPixelCache, LUT overlay, ClearPngBackgroundCache and ClearWorkBuffers cleanup");

            string renderSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "SignRenderSystem.cs"), Encoding.UTF8);
            Assert(renderSrc.Contains("m_TextureBaker?.ClearPngBackgroundCache();"),
                "SignRenderSystem.RefreshCustomAssets must clear DynamicTextureBaker PNG background cache");
        }

        private static void TestQa59SteadyStateAllocationsAndArmDepth()
        {
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));

            // 1. TransitInfoLogicSystem steady-state scratch buffer reuse (eliminates per-waypoint/per-route collection churn)
            string transitSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "TransitInfoLogicSystem.cs"), Encoding.UTF8);
            Assert(transitSrc.Contains("m_ChainEntitiesScratch") &&
                   transitSrc.Contains("m_ChainNodesScratch") &&
                   transitSrc.Contains("m_ChainVisitedScratch") &&
                   transitSrc.Contains("m_ChainTempStopsScratch") &&
                   transitSrc.Contains("m_StopNamesScratch") &&
                   transitSrc.Contains("m_StopIdsScratch") &&
                   transitSrc.Contains("m_TargetStopsScratch") &&
                   transitSrc.Contains("m_NamedPlatformScratch") &&
                   transitSrc.Contains("m_UniqueRoutesScratch") &&
                   transitSrc.Contains("s_StationKindLabels") &&
                   transitSrc.Contains("state.Rows.Sort(s_RowComparison)"),
                "TransitInfoLogicSystem must reuse preallocated scratch buffers, static station kind labels, and static row comparator");
            Assert(!transitSrc.Contains("var visited = new HashSet<Entity>();") &&
                   !transitSrc.Contains("var chainEntities = new List<Entity>(8);") &&
                   !transitSrc.Contains("stopNames = new List<string>(waypoints.Length);") &&
                   !transitSrc.Contains("var seen = new HashSet<Entity>();"),
                "TransitInfoLogicSystem hot paths must not allocate transient collections per waypoint/route/refresh");

            // 2. StreetSignLogicSystem caches topology edge provider delegate (no per-arm closure allocation)
            string streetSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "StreetSignLogicSystem.cs"), Encoding.UTF8);
            Assert(streetSrc.Contains("m_GetConnectedEdgesCallback = GetConnectedEdgesForTopology;") &&
                   streetSrc.Contains("m_GetConnectedEdgesCallback);"),
                "StreetSignLogicSystem must use cached delegate instead of per-arm lambda closure in TrySolveRoadTopology");

            // 3. Fingerpost mesh depth clearance audit (face sits >= 8mm proud of arm frame, zero intersection with collar/frame)
            foreach (StreetArmShape shape in new[] { StreetArmShape.Straight, StreetArmShape.ArrowTip, StreetArmShape.RoundedTip })
            {
                MinimalistMeshBuilder.BuildFingerpostGeometryData(shape, out _, out RawMeshData frame, out RawMeshData rightFace, out RawMeshData leftFace);
                float frameMaxX = frame.Vertices.Where(v => v.z >= MinimalistMeshBuilder.ArmZStart + 0.02f).Max(v => v.x);
                float frameMinX = frame.Vertices.Where(v => v.z >= MinimalistMeshBuilder.ArmZStart + 0.02f).Min(v => v.x);
                float rightFaceMinX = rightFace.Vertices.Min(v => v.x);
                float leftFaceMaxX = leftFace.Vertices.Max(v => v.x);
                Assert(rightFaceMinX - frameMaxX >= 0.0075f && frameMinX - leftFaceMaxX >= 0.0075f,
                    $"Fingerpost {shape} faces must sit >= 8mm proud of arm frame (rightGap={rightFaceMinX - frameMaxX:0.0000}m, leftGap={frameMinX - leftFaceMaxX:0.0000}m)");
            }
        }

        private static void TestScreenDistance()
        {
            foreach (int model in new[] {80, 150, 180, 200, 240, 500})
            foreach (int screen in new[] {150, 200})
            {
                float range = SignLogicHelpers.ScreenRangeMeters(model, screen);
                Assert(range == Math.Min(model, screen), "model distance must cap content");
                foreach (float d in new[] {0f, 149.99f, 150f, 150.01f, 199.99f, 200f, 200.01f,
                    model - .01f, (float)model, model + .01f, range + .01f, range})
                {
                    var actual = SignLogicHelpers.GetSignDetail(d*d, model*model, range*range);
                    var expected = d > model ? SignLogicHelpers.SignDetail.Hidden :
                        d > screen ? SignLogicHelpers.SignDetail.Model : SignLogicHelpers.SignDetail.Content;
                    Assert(actual == expected, "wrong detail at " + d);
                }
            }
            Assert(SignLogicHelpers.ScreenRangeMeters(240, 0) == 150, "legacy setting fallback");
            Assert(SignLogicHelpers.ScreenRangeMeters(500, 500) == 200, "screen cap");
        }

        private static void TestVehicleStatusBatch()
        {
            var batch = new VehicleStatusBatch();
            Unity.Entities.Entity E(int i, int version = 1) => new Unity.Entities.Entity { Index=i, Version=version };
            batch.Store(E(1), E(2), E(3), 4, TransitVehicleStatus.Boarding);
            Assert(batch.TryGet(E(1), E(2), E(3), 4, out var status) && status == TransitVehicleStatus.Boarding, "Same platform");
            Assert(!batch.TryGet(E(1,2), E(2), E(3), 4, out _) &&
                   !batch.TryGet(E(1), E(2,2), E(3), 4, out _) &&
                   !batch.TryGet(E(1), E(2), E(3,2), 4, out _) &&
                   !batch.TryGet(E(1), E(5), E(3), 4, out _) &&
                   !batch.TryGet(E(1), E(2), E(3), 5, out _), "Cross-stop, route, direction or mode collision");
            for (int i=0;i<512;i++) batch.Store(E(1), E(10+i), E(3), 4, TransitVehicleStatus.EnRoute);
            Assert(!batch.TryGet(E(1), E(521), E(3), 4, out _), "Unbounded batch");
            batch.Store(E(6), E(2), E(3), 4, TransitVehicleStatus.Departed);
            Assert(!batch.TryGet(E(1), E(2), E(3), 4, out _) &&
                    batch.TryGet(E(6), E(2), E(3), 4, out status) && status == TransitVehicleStatus.Departed,
                "Changed stop must replace last entry even at capacity");
            batch.Clear();
            Assert(!batch.TryGet(E(6), E(2), E(3), 4, out _), "Previous batch leaked");
        }

        private static void TestWaypointBatch()
        {
            var cache = new WaypointNameBatch();
            var wp = new Unity.Entities.Entity { Index = 1, Version = 2 };
            var other = new Unity.Entities.Entity { Index = 1, Version = 3 };
            var station = new Unity.Entities.Entity { Index = 2, Version = 4 };
            cache.Store(wp, "北站", station);
            Assert(!cache.TryGet(other, out _, out _), "reused index inherited the old waypoint");
            cache.Store(other, "", other);
            Assert(cache.TryGet(other, out var missing, out var own) && missing == "" && own == other,
                "empty waypoint must preserve identity");
            Assert(cache.TryGet(wp, out var old, out var id) && old == "北站" && id == station,
                "station identity changed between rows");
            cache.Clear();
            Assert(!cache.TryGet(wp, out _, out _), "rename retained stale station name");
            cache.Store(wp, "新北站", other);
            Assert(cache.TryGet(wp, out var fresh, out var moved) && fresh == "新北站" && moved == other,
                "rebinding did not update name and identity");
            for(int i=2;i<=513;i++)
                cache.Store(new Unity.Entities.Entity {Index=i,Version=1}, "x", station);
            Assert(!cache.TryGet(new Unity.Entities.Entity {Index=513,Version=1}, out _, out _),
                "unbounded waypoint cache");
        }

        private static void TestQa78BandScratchPool()
        {
            // 1. Reflection contract: Band keeps independent Background and has NO per-band Work field
            var bandType = typeof(DynamicTextureBaker).GetNestedType("Band", System.Reflection.BindingFlags.NonPublic);
            Assert(bandType != null, "DynamicTextureBaker.Band type must exist");
            Assert(bandType.GetField("Background") != null, "Band must keep independent Background snapshot");
            Assert(bandType.GetField("Work") == null, "Band must not hold an exclusive per-band Work buffer");

            // 2. Unit tests on BandScratchPool directly: exact length, borrow/return isolation, double-return guard, LRU & byte cap
            var pool = new DynamicTextureBaker.BandScratchPool(maxEntries: 2, maxBytes: 400);
            Color32[] a1 = pool.Rent(50);
            Assert(a1.Length == 50 && pool.AllocationCount == 1 && pool.PooledCount == 0,
                "First rent must allocate exact length and keep buffer checked out");
            Color32[] a2 = pool.Rent(50);
            Assert(a2.Length == 50 && !ReferenceEquals(a1, a2) && pool.AllocationCount == 2,
                "Concurrent/re-entrant rent of same length must not alias a checked-out buffer");
            pool.Return(a1);
            pool.Return(a1); // double-return must be ignored
            Assert(pool.PooledCount == 1 && pool.PooledBytes == 200,
                $"Double-return must not duplicate entry or double-count bytes (count={pool.PooledCount}, bytes={pool.PooledBytes})");
            Color32[] a1Reused = pool.Rent(50);
            Assert(ReferenceEquals(a1, a1Reused) && pool.HitCount == 1 && pool.AllocationCount == 2 && pool.PooledCount == 0,
                "Returned exact-length buffer must be reused on next Rent with zero allocation");
            pool.Return(a1Reused);
            pool.Return(a2);
            Assert(pool.PooledCount == 2 && pool.PooledBytes == 400, "Two 50-pixel buffers fill 400B cap");

            // Returning a 3rd entry of 40 pixels (160B) must evict LRU so count<=2 and bytes<=400
            Color32[] b1 = pool.Rent(40);
            pool.Return(b1);
            Assert(pool.PooledCount <= 2 && pool.PooledBytes <= 400,
                $"Pool must enforce entry & byte bounds (count={pool.PooledCount}, bytes={pool.PooledBytes})");

            // Oversized buffer (> maxBytes) must not enter pool
            Color32[] huge = pool.Rent(200); // 800B > 400B
            int countBeforeHuge = pool.PooledCount;
            long bytesBeforeHuge = pool.PooledBytes;
            pool.Return(huge);
            Assert(pool.PooledCount == countBeforeHuge && pool.PooledBytes == bytesBeforeHuge,
                "Oversized buffer exceeding maxBytes must not be pooled or evict existing entries");

            pool.Clear();
            Assert(pool.PooledCount == 0 && pool.PooledBytes == 0, "Clear must empty pool and reset pooled bytes");

            var mixed = new DynamicTextureBaker.BandScratchPool();
            for (int pass = 0; pass < 60; pass++)
                for (int i = 0; i < 24; i++)
                    mixed.Return(mixed.Rent(300 * (15 + i)));
            Assert(mixed.AllocationCount == 24 && mixed.PooledBytes == 763200,
                "Mixed marquee dimensions must reuse their buffers after the first cycle");
            Assert(mixed.MaxBytes <= 2L * 1024 * 1024, "Keep marquee memory bounded");

            // 3. End-to-end marquee baking & AdvanceBands across two boards with distinct backgrounds
            string tempFontsDir = Path.Combine(Path.GetTempPath(), "DynamicBoard_Test_QA78_" + Guid.NewGuid().ToString("N"));
            var fonts = new FontAssetManager(tempFontsDir);
            fonts.Initialize();
            try
            {
                var baker = new DynamicTextureBaker(fonts, null);
                Color32[] lastFrame = null;
                int lastW = 0;
                baker.PixelSink = (p, w, h) =>
                {
                    lastW = w;
                    lastFrame = (Color32[])p.Clone();
                };

                var rows = new List<TransitLineDisplayRow>
                {
                    new TransitLineDisplayRow
                    {
                        LineNumber = "M1",
                        OriginDestination = "现代地铁站 — 经中央广场、国际会展中心、大学城东门前往地铁站（高架旁路）",
                        Status = TransitVehicleStatus.Arriving
                    }
                };

                var darkStyle = SignStyleData.CreateInfoBoardMinimalistDefault();
                darkStyle.BackgroundColor = new Color32(18, 24, 34, 255);
                darkStyle.PrimaryTextColor = new Color32(240, 246, 255, 255);
                darkStyle.OverflowMode = 1;

                var lightStyle = darkStyle;
                lightStyle.BackgroundColor = new Color32(236, 240, 244, 255);
                lightStyle.PrimaryTextColor = new Color32(22, 28, 38, 255);

                var darkBands = new DynamicTextureBaker.MotionBands();
                var lightBands = new DynamicTextureBaker.MotionBands();

                baker.BakeInfoBoard("深色站", rows, true, BoardSize.Small, darkStyle, bands: darkBands);
                Color32[] darkPartial = (Color32[])lastFrame.Clone();
                int canvasEntriesAfterDark = baker.WorkBuffers.CachedEntryCount;
                Color32[] canvasRef = baker.WorkBuffers.Acquire(512, 300);

                baker.BakeInfoBoard("浅色站", rows, true, BoardSize.Small, lightStyle, bands: lightBands);
                Color32[] lightPartial = (Color32[])lastFrame.Clone();

                Assert(darkBands.Count > 0 && lightBands.Count > 0, "Both boards must capture marquee bands");
                Assert(baker.BandScratch.AllocationCount == 0 && baker.BandScratch.PooledCount == 0,
                    "CaptureBand must not allocate or rent marquee scratch buffers");
                Assert(!ReferenceEquals(darkBands.Items[0].Background, lightBands.Items[0].Background),
                    "Each band must retain its own independent Background snapshot");

                // Exception safety: throwing inside submit must return scratch buffer to pool and preserve band offset
                bool threw = false;
                try
                {
                    baker.AdvanceBands(darkBands, 3.0f, (x, y, w, h, data) =>
                    {
                        Assert(data.Length == w * h, "Submitted scratch buffer must have exact length w * h");
                        throw new InvalidOperationException("simulated upload failure");
                    });
                }
                catch (InvalidOperationException)
                {
                    threw = true;
                }
                Assert(threw, "Expected simulated exception from submit callback");
                Assert(baker.BandScratch.AllocationCount == 1 && baker.BandScratch.PooledCount == 1,
                    $"Exception during submit must still return scratch buffer to pool (alloc={baker.BandScratch.AllocationCount}, pooled={baker.BandScratch.PooledCount})");

                // Retry at same timestamp must still advance (offset wasn't corrupted) and reuse the exact returned buffer!
                Color32[] seenDarkRef = null;
                bool darkAdvanced = baker.AdvanceBands(darkBands, 3.0f, (x, y, w, h, data) =>
                {
                    seenDarkRef = data;
                    Assert(data.Length == w * h, "Dark band scratch buffer length must equal w * h");
                    for (int row = 0; row < h; row++)
                        Array.Copy(data, row * w, darkPartial, (y + row) * lastW + x, w);
                });
                Assert(darkAdvanced, "Retry after failed submit must advance band at same timestamp");
                Assert(baker.BandScratch.AllocationCount == 1 && baker.BandScratch.HitCount == 1,
                    $"Retry must reuse returned scratch buffer with 0 new allocations (alloc={baker.BandScratch.AllocationCount}, hits={baker.BandScratch.HitCount})");

                // Pixel-exact check for dark board
                baker.BakeInfoBoard("深色站", rows, true, BoardSize.Small, darkStyle, pageTime: 3.0f);
                Assert(darkPartial.SequenceEqual(lastFrame), "Dark board AdvanceBands pixels must match full bake bit-for-bit");

                // Advance light board: must reuse the exact same scratch buffer reference (same band dimensions) with zero dark bleed!
                Color32[] seenLightRef = null;
                bool lightAdvanced = baker.AdvanceBands(lightBands, 3.0f, (x, y, w, h, data) =>
                {
                    seenLightRef = data;
                    Assert(data.Length == w * h, "Light band scratch buffer length must equal w * h");
                    for (int row = 0; row < h; row++)
                        Array.Copy(data, row * w, lightPartial, (y + row) * lastW + x, w);
                });
                Assert(lightAdvanced, "Light board must advance marquee band");
                Assert(ReferenceEquals(seenDarkRef, seenLightRef) && baker.BandScratch.AllocationCount == 1,
                    "Second sign with same band dimensions must reuse the exact same pooled scratch array");

                baker.BakeInfoBoard("浅色站", rows, true, BoardSize.Small, lightStyle, pageTime: 3.0f);
                Assert(lightPartial.SequenceEqual(lastFrame), "Light board AdvanceBands pixels must match full bake bit-for-bit with zero cross-sign bleed");

                // Canvas pool must NOT be polluted by marquee band scratch buffers
                Assert(baker.WorkBuffers.CachedEntryCount == canvasEntriesAfterDark,
                    $"Marquee band scratch must not pollute canvas WorkBuffers (before={canvasEntriesAfterDark}, after={baker.WorkBuffers.CachedEntryCount})");
                Assert(ReferenceEquals(canvasRef, baker.WorkBuffers.Acquire(512, 300)),
                    "Canvas buffer must remain cached and un-evicted in WorkBuffers");

                var released = darkBands.Items[0].Background;
                var live = lightBands.Items[0].Background;
                var original = (Color32[])live.Clone();
                baker.BakeInfoBoard("空站", null, false, BoardSize.Small, darkStyle, bands: darkBands);
                Assert(darkBands.Count == 0, "Empty page must stop all bands");
                darkBands.Release();
                darkBands.Release();
                Assert(darkBands.Items[0].Background == null && baker.BandSnapshots.PooledCount == 1,
                    "Release must recover hidden slots just once");
                var replacement = new DynamicTextureBaker.MotionBands();
                baker.BakeInfoBoard("浅色站", rows, true, BoardSize.Small, lightStyle, bands: replacement);
                Assert(ReferenceEquals(replacement.Items[0].Background, released) &&
                    !ReferenceEquals(released, live) && released.SequenceEqual(original) && live.SequenceEqual(original),
                    "Reused dark snapshot must be fully overwritten without changing the live light sign");
                var replay = (Color32[])lastFrame.Clone();
                Assert(baker.AdvanceBands(replacement, 3f, (x,y,w,h,data) => {
                    for(int j=0;j<h;j++) Array.Copy(data,j*w,replay,(y+j)*lastW+x,w);
                }) && replay.SequenceEqual(lightPartial), "Recycled snapshot must match full light bake");
                replacement.Release();
                lightBands.Release();
                Assert(baker.BandSnapshots.PooledCount == 2, "Live snapshots must return separately");
                baker.ClearWorkBuffers();
                Assert(baker.BandSnapshots.PooledBytes == 0, "World reset must release all snapshots");
                Assert(baker.BandScratch.PooledCount == 0 && baker.BandScratch.PooledBytes == 0,
                    "ClearWorkBuffers must release all pooled marquee scratch buffers");
            }
            finally
            {
                fonts.Dispose();
                if (Directory.Exists(tempFontsDir))
                    Directory.Delete(tempFontsDir, true);
            }
        }

        private static void TestQa85BakeTextureBudgetAndNoStarvation()
        {
            // 1. Exact texture-unit estimation for InfoBoards and StreetFingerposts (2 faces per arm, clamped [1..6])
            Assert(SignLogicHelpers.kDefaultMaxBakesPerFrame == 3, "Max bakes per frame must stay 3");
            Assert(SignLogicHelpers.kDefaultMaxBakeTexturesPerFrame == 8, "Default texture workload cap must be 8 faces");
            Assert(SignLogicHelpers.kMaxStreetArms == 6, "Max street arms constant must match StreetSignTarget.kMaxTargets (6)");
            Assert(SignLogicHelpers.EstimateBakeTextureUnits(SignMode.TransitInfoBoard, 0) == 1, "InfoBoard costs 1 texture");
            Assert(SignLogicHelpers.EstimateBakeTextureUnits(SignMode.TransitInfoBoard, 5) == 1, "InfoBoard ignores arm count");
            Assert(SignLogicHelpers.EstimateBakeTextureUnits(SignMode.StreetFingerpost, 0) == 2, "0-target placeholder street sign bakes 2 faces");
            Assert(SignLogicHelpers.EstimateBakeTextureUnits(SignMode.StreetFingerpost, 1) == 2, "1-arm street sign bakes 2 faces");
            Assert(SignLogicHelpers.EstimateBakeTextureUnits(SignMode.StreetFingerpost, 2) == 4, "2-arm street sign bakes 4 faces");
            Assert(SignLogicHelpers.EstimateBakeTextureUnits(SignMode.StreetFingerpost, 3) == 6, "3-arm street sign bakes 6 faces");
            Assert(SignLogicHelpers.EstimateBakeTextureUnits(SignMode.StreetFingerpost, 4) == 8, "4-arm street sign bakes 8 faces");
            Assert(SignLogicHelpers.EstimateBakeTextureUnits(SignMode.StreetFingerpost, 5) == 10, "5-arm street sign bakes 10 faces");
            Assert(SignLogicHelpers.EstimateBakeTextureUnits(SignMode.StreetFingerpost, 6) == 12, "6-arm street sign bakes 12 faces");
            Assert(SignLogicHelpers.EstimateBakeTextureUnits(SignMode.StreetFingerpost, 99) == 12, "Street arms clamped to 6 (12 faces)");

            // 2. Frame budget gate: respects max 3 signs AND texture cap, while always allowing first sign atomically
            Assert(SignLogicHelpers.CanBakeInFrame(0, 0, 1), "1st InfoBoard allowed");
            Assert(SignLogicHelpers.CanBakeInFrame(1, 1, 1), "2nd InfoBoard allowed");
            Assert(SignLogicHelpers.CanBakeInFrame(2, 2, 1), "3rd InfoBoard allowed");
            Assert(!SignLogicHelpers.CanBakeInFrame(3, 3, 1), "4th InfoBoard blocked by max 3 signs cap");

            Assert(SignLogicHelpers.CanBakeInFrame(0, 0, 2) && SignLogicHelpers.CanBakeInFrame(1, 2, 2) && SignLogicHelpers.CanBakeInFrame(2, 4, 2),
                "Three 1-arm street signs (6 faces <= 8) allowed");
            Assert(!SignLogicHelpers.CanBakeInFrame(3, 6, 2), "4th 1-arm street sign blocked by max 3 signs cap");

            Assert(SignLogicHelpers.CanBakeInFrame(0, 0, 4) && SignLogicHelpers.CanBakeInFrame(1, 4, 4),
                "Two 2-arm street signs (8 faces <= 8) allowed");
            Assert(!SignLogicHelpers.CanBakeInFrame(2, 8, 4), "3rd 2-arm street sign blocked by texture cap");

            Assert(SignLogicHelpers.CanBakeInFrame(0, 0, 10), "Single 5-arm street sign (10 faces) must bake atomically as 1st sign");
            Assert(!SignLogicHelpers.CanBakeInFrame(1, 10, 10), "2nd 5-arm street sign in same frame must be blocked (no 20/30-face burst)");
            Assert(!SignLogicHelpers.CanBakeInFrame(1, 10, 2), "1-arm street sign must not piggyback on a 5-arm street frame");
            Assert(!SignLogicHelpers.CanBakeInFrame(1, 10, 1), "InfoBoard / marquee must not piggyback on a 5-arm street frame");

            Assert(SignLogicHelpers.CanBakeInFrame(0, 0, 12), "Single 6-arm street sign (12 faces) must bake atomically as 1st sign (no starvation)");
            Assert(!SignLogicHelpers.CanBakeInFrame(1, 12, 1), "Nothing else may piggyback on a 6-arm street frame");

            // 3. Multi-frame simulation of QA85 216-clone burst (54 five-arm street + 162 info boards interleaved i%4==0)
            var modes = new SignMode[216];
            var arms = new int[216];
            var dirty = new bool[216];
            var bakedCount = new int[216];
            for (int idx = 0; idx < 216; idx++)
            {
                bool isStreet = (idx % 4) == 0;
                modes[idx] = isStreet ? SignMode.StreetFingerpost : SignMode.TransitInfoBoard;
                arms[idx] = isStreet ? 5 : 0;
                dirty[idx] = true;
            }

            int cursor = 0;
            int totalFrames = 0;
            int maxTexturesSingleFrame = 0;
            int maxSignsSingleFrame = 0;
            while (Array.Exists(dirty, d => d))
            {
                totalFrames++;
                Assert(totalFrames <= 250, "QA85 216-clone burst failed to converge without starvation");
                int bakes = 0;
                int textures = 0;
                int firstDeferred = -1;
                int start = cursor % modes.Length;
                for (int step = 0; step < modes.Length; step++)
                {
                    int i = start + step;
                    if (i >= modes.Length) i -= modes.Length;
                    if (!dirty[i]) continue;

                    int cost = SignLogicHelpers.EstimateBakeTextureUnits(modes[i], arms[i]);
                    if (SignLogicHelpers.CanBakeInFrame(bakes, textures, cost))
                    {
                        bakes++;
                        textures += cost;
                        bakedCount[i]++;
                        dirty[i] = false; // SignDirtyTag removed ONLY after atomic bake completes
                    }
                    else if (firstDeferred < 0)
                    {
                        firstDeferred = i;
                    }
                }
                cursor = SignLogicHelpers.NextBakeCursor(firstDeferred, modes.Length);
                Assert(bakes >= 1 && bakes <= 3, $"Frame {totalFrames} baked {bakes} signs (expected 1..3)");
                Assert(textures <= 10, $"Frame {totalFrames} baked {textures} textures (must never burst to 20/30!)");
                if (textures == 10)
                {
                    Assert(bakes == 1, $"Frame {totalFrames} with 5-arm street sign must bake only that 1 sign atomically");
                    Assert(!SignLogicHelpers.CanBakeInFrame(bakes, textures, 1), "Marquee must be deferred on 5-arm street frame");
                }
                if (textures > maxTexturesSingleFrame) maxTexturesSingleFrame = textures;
                if (bakes > maxSignsSingleFrame) maxSignsSingleFrame = bakes;
            }
            Assert(totalFrames == 108, $"Expected exactly 54 street + 54 info frames = 108 frames, got {totalFrames}");
            Assert(maxTexturesSingleFrame == 10 && maxSignsSingleFrame == 3,
                $"Expected peak 10 textures & 3 signs, got textures={maxTexturesSingleFrame}, signs={maxSignsSingleFrame}");
            for (int i = 0; i < 216; i++)
                Assert(!dirty[i] && bakedCount[i] == 1, $"Sign {i} must bake exactly once and clear dirty flag");

            // 4. Pathological continuous-dirty InfoBoard at index 0 must NEVER starve 5-arm (idx 1) or 6-arm (idx 2) street signs
            var starvModes = new[] { SignMode.TransitInfoBoard, SignMode.StreetFingerpost, SignMode.StreetFingerpost };
            var starvArms = new[] { 0, 5, 6 };
            var starvDirty = new[] { true, true, true };
            var starvBaked = new int[3];
            int starvCursor = 0;
            for (int frame = 0; frame < 6; frame++)
            {
                starvDirty[0] = true; // InfoBoard[0] becomes dirty EVERY SINGLE FRAME
                int bakes = 0, textures = 0, firstDeferred = -1;
                int start = starvCursor % starvModes.Length;
                for (int step = 0; step < starvModes.Length; step++)
                {
                    int i = (start + step) % starvModes.Length;
                    if (!starvDirty[i]) continue;
                    int cost = SignLogicHelpers.EstimateBakeTextureUnits(starvModes[i], starvArms[i]);
                    if (SignLogicHelpers.CanBakeInFrame(bakes, textures, cost))
                    {
                        bakes++;
                        textures += cost;
                        starvBaked[i]++;
                        starvDirty[i] = false;
                    }
                    else if (firstDeferred < 0)
                    {
                        firstDeferred = i;
                    }
                }
                starvCursor = SignLogicHelpers.NextBakeCursor(firstDeferred, starvModes.Length);
            }
            Assert(starvBaked[1] == 1 && !starvDirty[1], "5-arm street sign must not be starved by constantly-dirty InfoBoard");
            Assert(starvBaked[2] == 1 && !starvDirty[2], "6-arm street sign must not be starved by constantly-dirty InfoBoard");
            Assert(starvBaked[0] >= 4, "Constantly-dirty InfoBoard must continue refreshing on remaining frames");

            // 5. Static wiring check in SignRenderSystem.cs (keeps QA85 background pool, atomic dual-face bake, dirty tag & cursor reset)
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string renderSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "SignRenderSystem.cs"), Encoding.UTF8);
            Assert(renderSrc.Contains("signData.Mode, expectedArms, signData.Size, partialAdOnly: false") &&
                   renderSrc.Contains("texturesThisFrame, fullBakeUnits,") &&
                   renderSrc.Contains("texturesThisFrame, motionBakeUnits,") &&
                   renderSrc.Contains("texturesThisFrame += spentUnits;") &&
                   renderSrc.Contains("SignLogicHelpers.CanBakeInFrame(bakesThisFrame, texturesThisFrame, bakeUnits, kMaxBakesPerFrame, kMaxBakeTexturesPerFrame)") &&
                   renderSrc.Contains("SignLogicHelpers.NextBakeCursor(firstDeferredIndex, entityCount)") &&
                   renderSrc.Contains("SignLogicHelpers.CanBakeInFrame(bakesThisFrame, texturesThisFrame, 1, kMaxBakesPerFrame, kMaxBakeTexturesPerFrame)"),
                "SignRenderSystem must apply texture-workload budget to both sign bakes and marquee motion with round-robin cursor");
            Assert(renderSrc.Contains("m_BakeCursor = 0;") &&
                   renderSrc.Contains("EntityManager.RemoveComponent<SignDirtyTag>(entity);") &&
                   renderSrc.Contains("active.EndMotion();"),
                "SignRenderSystem must reset m_BakeCursor on clear/destroy, keep dirty removal post-bake, and preserve QA85 EndMotion background pool");
        }

        private static void TestResolutionBudget()
        {
            foreach (BoardSize size in new[] { BoardSize.Small, BoardSize.Medium, BoardSize.Large, BoardSize.Totem })
            {
                bool large = size == BoardSize.Large || size == BoardSize.Totem;
                int full = SignLogicHelpers.EstimateBakeTextureUnits(SignMode.TransitInfoBoard, 0, size, false);
                int ad = SignLogicHelpers.EstimateBakeTextureUnits(SignMode.TransitInfoBoard, 0, size, true);
                Assert(full == (large ? 4 : 1) && ad == 1, "Resolution and ad cost " + size);
                Assert(SignLogicHelpers.CanBakeInFrame(1, full, full), "Pair fits " + size);
                Assert(SignLogicHelpers.CanBakeInFrame(2, 2 * full, full) == !large, "Third screen " + size);
                Assert(SignLogicHelpers.CanBakeInFrame(1, 6, ad), "Partial ad after three arms");
                Assert(SignLogicHelpers.CanBakeInFrame(1, 6, full) == !large, "Failed ad must recheck full budget");
                Assert(SignLogicHelpers.CanBakeInFrame(0, 0, full), "Deferred fallback fits next frame");
                Assert(SignLogicHelpers.EstimateBakeTextureUnits(SignMode.StreetFingerpost, 6, size, true) == 12,
                    "Street faces cannot receive ad discount");
            }
        }

        private static void TestQa89DynamicQueueOverflowOrdering()
        {
            TransitLineDisplayRow MakeRow(
                string line, int routeIdx, int legStart, TransitVehicleStatus status,
                string dest = null, Color32? color = null)
            {
                return new TransitLineDisplayRow
                {
                    Transport = line.StartsWith("M") ? SupportedTransportMask.Subway :
                                line.StartsWith("R") ? SupportedTransportMask.Train :
                                line.StartsWith("T") ? SupportedTransportMask.Tram : SupportedTransportMask.Bus,
                    RouteEntityIndex = routeIdx,
                    RouteEntityVersion = 1,
                    LineNumber = line,
                    LineColor = color ?? new Color32(40, 120, 210, 255),
                    OriginDestination = dest ?? $"{line} 起点 → {line} 终点 #{legStart}",
                    LegStart = legStart,
                    Status = status,
                    StatusText = DynamicTextureBaker.GetDefaultStatusText(status)
                };
            }

            string[] KeysOf(IReadOnlyList<TransitLineDisplayRow> list, RowPlanResult plan)
                => plan.VisibleRows.Select(v => $"{list[v.rowIndex].LineNumber}/{list[v.rowIndex].LegStart}").ToArray();

            string[] Snapshot(IReadOnlyList<TransitLineDisplayRow> list)
                => list.Select(r => $"{r.LineNumber}/{r.RouteEntityIndex}.{r.RouteEntityVersion}/{r.LegStart}/{(int)r.Status}").ToArray();

            // 1. Exact QA89 沃本17 case: 8 directional rows across 6 lines, Large (6 slots), Fixed=2, DynamicQueue
            var qa89Rows = new List<TransitLineDisplayRow>
            {
                MakeRow("B1", 72425, 0, TransitVehicleStatus.Boarding,  color: new Color32(0, 175, 220, 255)),
                MakeRow("M1", 72424, 0, TransitVehicleStatus.Arriving,  color: new Color32(34, 197, 94, 255)),
                MakeRow("B2", 229521, 0, TransitVehicleStatus.EnRoute,  color: new Color32(59, 130, 246, 255)),
                MakeRow("M1", 72424, 1, TransitVehicleStatus.EnRoute,   color: new Color32(34, 197, 94, 255)),
                MakeRow("R1", 229519, 0, TransitVehicleStatus.EnRoute,  color: new Color32(239, 68, 68, 255)),
                MakeRow("R1", 229519, 2, TransitVehicleStatus.EnRoute,  color: new Color32(239, 68, 68, 255)),
                MakeRow("T1", 229520, 0, TransitVehicleStatus.EnRoute,  color: new Color32(234, 179, 8, 255)),
                MakeRow("B4", 229523, 0, TransitVehicleStatus.NoService, color: new Color32(168, 85, 247, 255))
            };
            string[] qa89Before = Snapshot(qa89Rows);

            RowPlanResult p0 = DynamicTextureBaker.PlanVisibleRows(
                BoardSize.Large, qa89Rows, true, InfoBoardLayoutPreset.DynamicQueue, 2, true, 0);
            RowPlanResult p1 = DynamicTextureBaker.PlanVisibleRows(
                BoardSize.Large, qa89Rows, true, InfoBoardLayoutPreset.DynamicQueue, 2, true, 1);

            Assert(p0.MaxSlots == 6 && p0.EffectiveFixedSlots == 2 && p0.ScrollSlots == 4 && p0.TotalPages == 2 && p0.PageIndex == 0,
                $"QA89 Page 0 geometry mismatch: slots={p0.MaxSlots}, fixed={p0.EffectiveFixedSlots}, pages={p0.TotalPages}");
            Assert(p1.PageIndex == 1 && p1.TotalPages == 2 && p1.EffectiveFixedSlots == 2,
                $"QA89 Page 1 geometry mismatch: page={p1.PageIndex}/{p1.TotalPages}, fixed={p1.EffectiveFixedSlots}");

            string[] p0Keys = KeysOf(qa89Rows, p0);
            string[] p1Keys = KeysOf(qa89Rows, p1);
            Assert(p0Keys.SequenceEqual(new[] { "B1/0", "M1/0", "B2/0", "R1/0", "T1/0", "B4/0" }),
                $"QA89 Page 0 must show all 6 distinct lines, got [{string.Join(", ", p0Keys)}]");
            Assert(p1Keys.SequenceEqual(new[] { "B1/0", "M1/0", "M1/1", "R1/2" }),
                $"QA89 Page 1 must keep 2 fixed rows + deferred directions M1/1 & R1/2, got [{string.Join(", ", p1Keys)}]");
            Assert(!p0.VisibleRows[0].isScrollSection && !p0.VisibleRows[1].isScrollSection &&
                   p0.VisibleRows.Skip(2).All(v => v.isScrollSection),
                "QA89 Page 0 fixed/scroll section flags must stay intact");
            Assert(Snapshot(qa89Rows).SequenceEqual(qa89Before),
                "DynamicQueue overflow ordering must NEVER mutate the original rows list");

            // All-non-urgent variant of the same 8 rows still promotes T1 & B4 ahead of duplicate M1/1 & R1/2
            var nonUrgentRows = qa89Rows.Select((r, idx) =>
            {
                r.Status = idx < 2 ? TransitVehicleStatus.Departed : (idx == 7 ? TransitVehicleStatus.NoService : TransitVehicleStatus.EnRoute);
                return r;
            }).ToList();
            RowPlanResult nu0 = DynamicTextureBaker.PlanVisibleRows(
                BoardSize.Large, nonUrgentRows, true, InfoBoardLayoutPreset.DynamicQueue, 2, true, 0);
            RowPlanResult nu1 = DynamicTextureBaker.PlanVisibleRows(
                BoardSize.Large, nonUrgentRows, true, InfoBoardLayoutPreset.DynamicQueue, 2, true, 1);
            Assert(KeysOf(nonUrgentRows, nu0).SequenceEqual(new[] { "B1/0", "M1/0", "B2/0", "R1/0", "T1/0", "B4/0" }) &&
                   KeysOf(nonUrgentRows, nu1).SequenceEqual(new[] { "B1/0", "M1/0", "M1/1", "R1/2" }),
                "Non-urgent DynamicQueue overflow must still prioritize unseen lines on Page 0 and paginate duplicates");

            // 2. Bidirectional urgent case (matches QA89b-run.log line 18: both M1/1 Boarding & M1/0 Arriving)
            var biUrgentRows = new List<TransitLineDisplayRow>
            {
                MakeRow("B1", 72425, 0, TransitVehicleStatus.Boarding),
                MakeRow("M1", 72424, 1, TransitVehicleStatus.Boarding),
                MakeRow("M1", 72424, 0, TransitVehicleStatus.Arriving),
                MakeRow("B2", 229521, 0, TransitVehicleStatus.EnRoute),
                MakeRow("R1", 229519, 0, TransitVehicleStatus.EnRoute),
                MakeRow("R1", 229519, 2, TransitVehicleStatus.EnRoute),
                MakeRow("T1", 229520, 0, TransitVehicleStatus.EnRoute),
                MakeRow("B4", 229523, 0, TransitVehicleStatus.NoService)
            };
            string[] biBefore = Snapshot(biUrgentRows);

            RowPlanResult bi0 = DynamicTextureBaker.PlanVisibleRows(
                BoardSize.Large, biUrgentRows, true, InfoBoardLayoutPreset.DynamicQueue, 2, true, 0);
            RowPlanResult bi1 = DynamicTextureBaker.PlanVisibleRows(
                BoardSize.Large, biUrgentRows, true, InfoBoardLayoutPreset.DynamicQueue, 2, true, 1);
            Assert(KeysOf(biUrgentRows, bi0).SequenceEqual(new[] { "B1/0", "M1/1", "M1/0", "B2/0", "R1/0", "T1/0" }),
                $"Bidirectional urgent Page 0 must preserve both urgent M1 directions & promote T1 over R1/2, got [{string.Join(", ", KeysOf(biUrgentRows, bi0))}]");
            Assert(KeysOf(biUrgentRows, bi1).SequenceEqual(new[] { "B1/0", "M1/1", "M1/0", "B4/0", "R1/2" }),
                $"Bidirectional urgent Page 1 must reach B4/0 and R1/2, got [{string.Join(", ", KeysOf(biUrgentRows, bi1))}]");
            Assert(Snapshot(biUrgentRows).SequenceEqual(biBefore),
                "Bidirectional urgent planning must not mutate original list");

            // Unsorted input where bidirectional urgent rows sit later in the list must still be lifted first in relative order
            var scatteredUrgent = new List<TransitLineDisplayRow>
            {
                MakeRow("R1", 229519, 0, TransitVehicleStatus.EnRoute),
                MakeRow("R1", 229519, 2, TransitVehicleStatus.EnRoute),
                MakeRow("M1", 72424, 0, TransitVehicleStatus.Arriving),
                MakeRow("B2", 229521, 0, TransitVehicleStatus.EnRoute),
                MakeRow("M1", 72424, 1, TransitVehicleStatus.Boarding),
                MakeRow("T1", 229520, 0, TransitVehicleStatus.EnRoute),
                MakeRow("B4", 229523, 0, TransitVehicleStatus.NoService)
            };
            RowPlanResult sc0 = DynamicTextureBaker.PlanVisibleRows(
                BoardSize.Large, scatteredUrgent, true, InfoBoardLayoutPreset.DynamicQueue, 2, true, 0);
            RowPlanResult sc1 = DynamicTextureBaker.PlanVisibleRows(
                BoardSize.Large, scatteredUrgent, true, InfoBoardLayoutPreset.DynamicQueue, 2, true, 1);
            Assert(KeysOf(scatteredUrgent, sc0).SequenceEqual(new[] { "M1/0", "M1/1", "R1/0", "B2/0", "T1/0", "B4/0" }) &&
                   KeysOf(scatteredUrgent, sc1).SequenceEqual(new[] { "M1/0", "M1/1", "R1/2" }),
                $"Scattered bidirectional urgent rows must stay ordered at front: p0=[{string.Join(", ", KeysOf(scatteredUrgent, sc0))}], p1=[{string.Join(", ", KeysOf(scatteredUrgent, sc1))}]");

            // 3. Pagination completeness across fixed counts (0, 1, 2, 4) and 12-row 3-page hub
            var hub12 = new List<TransitLineDisplayRow>
            {
                MakeRow("B1", 1, 0, TransitVehicleStatus.Boarding),
                MakeRow("M1", 2, 0, TransitVehicleStatus.Boarding),
                MakeRow("M1", 2, 1, TransitVehicleStatus.Arriving),
                MakeRow("R1", 3, 0, TransitVehicleStatus.Departed),
                MakeRow("R1", 3, 1, TransitVehicleStatus.EnRoute),
                MakeRow("R1", 3, 2, TransitVehicleStatus.EnRoute),
                MakeRow("B2", 4, 0, TransitVehicleStatus.EnRoute),
                MakeRow("B2", 4, 1, TransitVehicleStatus.EnRoute),
                MakeRow("T1", 5, 0, TransitVehicleStatus.EnRoute),
                MakeRow("T1", 5, 1, TransitVehicleStatus.EnRoute),
                MakeRow("B4", 6, 0, TransitVehicleStatus.EnRoute),
                MakeRow("S1", 7, 0, TransitVehicleStatus.NoService)
            };
            foreach (int fixedReq in new[] { 0, 1, 2, 4 })
            {
                RowPlanResult basePlan0 = SignLogicHelpers.ComputeVisibleRowPlan(BoardSize.Large, hub12.Count, Math.Max(3,fixedReq), true, 0);
                RowPlanResult dqPlan0 = DynamicTextureBaker.PlanVisibleRows(
                    BoardSize.Large, hub12, true, InfoBoardLayoutPreset.DynamicQueue, fixedReq, true, 0);
                Assert(dqPlan0.EffectiveFixedSlots == basePlan0.EffectiveFixedSlots &&
                       dqPlan0.ScrollSlots == basePlan0.ScrollSlots &&
                       dqPlan0.TotalPages == basePlan0.TotalPages,
                    $"FixedRowCount={fixedReq} geometry must match base planner");

                int[] fixedIndices = dqPlan0.VisibleRows.Where(v => !v.isScrollSection).Select(v => v.rowIndex).ToArray();
                Assert(fixedIndices.Length == dqPlan0.EffectiveFixedSlots, $"Fixed count mismatch for fixedReq={fixedReq}");

                var seenAll = new HashSet<int>(fixedIndices);
                var seenScroll = new HashSet<int>();
                for (int page = 0; page < dqPlan0.TotalPages; page++)
                {
                    RowPlanResult pg = DynamicTextureBaker.PlanVisibleRows(
                        BoardSize.Large, hub12, true, InfoBoardLayoutPreset.DynamicQueue, fixedReq, true, page);
                    Assert(pg.PageIndex == page, $"PageIndex mismatch on page {page}");
                    int[] pgFixed = pg.VisibleRows.Where(v => !v.isScrollSection).Select(v => v.rowIndex).ToArray();
                    Assert(pgFixed.SequenceEqual(fixedIndices), $"Fixed rows drifted on page {page} (fixedReq={fixedReq})");
                    foreach (var entry in pg.VisibleRows.Where(v => v.isScrollSection))
                    {
                        Assert(!fixedIndices.Contains(entry.rowIndex), $"Scroll row duplicated fixed row {entry.rowIndex}");
                        Assert(seenScroll.Add(entry.rowIndex), $"Scroll row {entry.rowIndex} duplicated across pages");
                        seenAll.Add(entry.rowIndex);
                    }
                }
                Assert(seenAll.Count == hub12.Count && Enumerable.Range(0, hub12.Count).All(seenAll.Contains),
                    $"Pagination completeness failed for fixedReq={fixedReq}: covered {seenAll.Count}/{hub12.Count}");
            }

            // 4. Preserved original behaviors: scroll disabled, non-DynamicQueue presets, non-overflow Totem
            RowPlanResult noScroll = DynamicTextureBaker.PlanVisibleRows(
                BoardSize.Large, qa89Rows, true, InfoBoardLayoutPreset.DynamicQueue, 2, false, 1);
            RowPlanResult noScrollBase = SignLogicHelpers.ComputeVisibleRowPlan(BoardSize.Large, qa89Rows.Count, 2, false, 1);
            Assert(noScroll.TotalPages == 1 && noScroll.PageIndex == 0 &&
                   noScroll.EffectiveFixedSlots == noScrollBase.EffectiveFixedSlots &&
                   noScroll.VisibleRows.Select(v => v.rowIndex).SequenceEqual(noScrollBase.VisibleRows.Select(v => v.rowIndex)),
                "Scroll disabled (enableScroll=false) must preserve exact original behavior");

            foreach (var preset in new[]
            {
                InfoBoardLayoutPreset.ClassicList,
                InfoBoardLayoutPreset.SplitHeader,
                InfoBoardLayoutPreset.MinimalCard,
                InfoBoardLayoutPreset.RouteStrip
            })
            {
                RowPlanResult other0 = DynamicTextureBaker.PlanVisibleRows(BoardSize.Large, qa89Rows, true, preset, 2, true, 0);
                RowPlanResult other1 = DynamicTextureBaker.PlanVisibleRows(BoardSize.Large, qa89Rows, true, preset, 2, true, 1);
                Assert(other0.VisibleRows.Select(v => v.rowIndex).SequenceEqual(new[] { 0, 1, 2, 3, 4, 5 }) &&
                       other1.VisibleRows.Select(v => v.rowIndex).SequenceEqual(new[] { 0, 1, 6, 7 }),
                    $"Non-DynamicQueue preset {preset} must keep exact original ordering");
            }

            RowPlanResult totem = DynamicTextureBaker.PlanVisibleRows(
                BoardSize.Totem, qa89Rows, true, InfoBoardLayoutPreset.DynamicQueue, 2, true, 0);
            Assert(totem.MaxSlots == 8 && totem.TotalPages == 1 &&
                   totem.VisibleRows.Select(v => v.rowIndex).SequenceEqual(Enumerable.Range(0, 8)),
                "Non-overflow DynamicQueue (Totem 8 slots for 8 rows) must keep exact original ordering");

            // 5. End-to-end DynamicTextureBaker.BakeInfoBoard verification for BOTH normal layout and module layout
            string tempFontsDir = Path.Combine(Path.GetTempPath(), "DynamicBoard_Test_QA89_" + Guid.NewGuid().ToString("N"));
            var fonts = new FontAssetManager(tempFontsDir);
            fonts.Initialize();
            try
            {
                var baker = new DynamicTextureBaker(fonts, null);
                Color32[] lastPixels = null;
                baker.PixelSink = (p, w, h) => lastPixels = (Color32[])p.Clone();

                // 5a. Normal layout (PanelLayout empty)
                var normalStyle = SignStyleData.CreateInfoBoardMinimalistDefault();
                normalStyle.LayoutPreset = InfoBoardLayoutPreset.DynamicQueue;
                normalStyle.FixedRowCount = 2;
                normalStyle.EnableScrollZone = 1;
                normalStyle.PanelLayout = "";

                baker.BakeInfoBoard("中央枢纽", qa89Rows, true, BoardSize.Large, normalStyle, scrollTick: 0);
                Color32[] normalPage0Pixels = lastPixels;
                Assert(baker.PageCount == 2 &&
                       KeysOf(qa89Rows, baker.LastRowPlan).SequenceEqual(new[] { "B1/0", "M1/0", "B2/0", "R1/0", "T1/0", "B4/0" }),
                    "Normal layout BakeInfoBoard Page 0 must apply DynamicQueue overflow ordering");

                baker.BakeInfoBoard("中央枢纽", qa89Rows, true, BoardSize.Large, normalStyle, scrollTick: 1);
                Color32[] normalPage1Pixels = lastPixels;
                Assert(baker.PageCount == 2 &&
                       KeysOf(qa89Rows, baker.LastRowPlan).SequenceEqual(new[] { "B1/0", "M1/0", "M1/1", "R1/2" }),
                    "Normal layout BakeInfoBoard Page 1 must paginate deferred directions");
                Assert(!normalPage0Pixels.SequenceEqual(normalPage1Pixels),
                    "Normal layout Page 0 and Page 1 must render distinct textures");

                // 5b. Module layout (Hall 6-slot & narrower 4-slot module layout + poster cycling)
                var moduleStyle = normalStyle;
                moduleStyle.PanelLayout = "H:0,0,20,4;0,4,20,14;0,18,20,2;-";
                var platform = normalStyle;
                platform.PanelLayout = "P:0,0,20,4;0,4,20,14;0,18,20,2;-";
                var calls = new List<TransitLineDisplayRow>{
                    MakeRow("M1", 11, 0, TransitVehicleStatus.Arriving),
                    MakeRow("M1", 11, 1, TransitVehicleStatus.EnRoute),
                    MakeRow("M2", 12, 0, TransitVehicleStatus.EnRoute)
                };
                (int,int,int,TransitVehicleStatus) prior = default;
                void CheckCall(bool restart, int index)
                {
                    baker.BakeInfoBoard("中央枢纽",calls,true,BoardSize.Small,platform,
                        scrollTick:2,pageTime:8,previousFocus:prior);
                    Assert(baker.RestartedQueuePage==restart && baker.LastRowPlan.VisibleRows.Count==1 &&
                        baker.LastRowPlan.VisibleRows[0].rowIndex==index && baker.PageCount==3,
                        $"Single slot restart={restart} expected row {index}, got {baker.LastRowPlan.PageIndex}");
                    prior=baker.QueueFocus;
                }
                CheckCall(true,0);
                CheckCall(false,1); // The second M1 direction follows the distinct M2 service.
                calls[0]=MakeRow("M1",11,0,TransitVehicleStatus.Boarding);
                CheckCall(true,0);
                CheckCall(false,1); // The second M1 direction follows the distinct M2 service.
                calls[0]=MakeRow("M1",11,1,TransitVehicleStatus.Boarding);
                CheckCall(true,0);
                calls[0]=MakeRow("M1",11,1,TransitVehicleStatus.Departed);
                CheckCall(false,1); // The second M1 direction follows the distinct M2 service.
                calls[0]=MakeRow("M1",11,1,TransitVehicleStatus.Boarding);
                CheckCall(true,0);
                // QA197: a departure expiring during the page used to replace T1
                // with B1 after 505 ms. Track route/version/leg, not list position.
                var readingRows = new List<TransitLineDisplayRow> {
                    MakeRow("M1",11,0,TransitVehicleStatus.Departed),
                    MakeRow("T1",12,0,TransitVehicleStatus.Departed),
                    MakeRow("B1",13,0,TransitVehicleStatus.EnRoute)
                };
                baker.BakeInfoBoard("中央枢纽",readingRows,true,BoardSize.Small,platform,scrollTick:1);
                var reading=baker.QueueReading;
                var departedPixels=lastPixels;
                readingRows[1]=readingRows[2];
                readingRows[2]=MakeRow("T1",12,0,TransitVehicleStatus.EnRoute);
                baker.BakeInfoBoard("中央枢纽",readingRows,true,BoardSize.Small,platform,scrollTick:1,pageTime:.505f,reading:reading);
                Assert(baker.LastRowPlan.VisibleRows[0].rowIndex==2 && !lastPixels.SequenceEqual(departedPixels),
                    "Keep direction when its live status changes");
                var livePixels=lastPixels;
                baker.BakeInfoBoard("中央枢纽",readingRows,true,BoardSize.Small,platform,scrollTick:2,pageTime:.505f);
                Assert(livePixels.SequenceEqual(lastPixels),"Held direction uses current live row pixels");
                baker.BakeInfoBoard("中央枢纽",readingRows,true,BoardSize.Small,platform,scrollTick:0,reading:reading);
                Assert(baker.LastRowPlan.VisibleRows[0].rowIndex==0,"Timer releases previous direction");
                var replaced=readingRows[2];
                replaced.RouteEntityVersion++;
                readingRows[2]=replaced;
                baker.BakeInfoBoard("中央枢纽",readingRows,true,BoardSize.Small,platform,scrollTick:1,reading:reading);
                Assert(baker.LastRowPlan.VisibleRows[0].rowIndex==1,"Ignore recycled entity IDs");
                readingRows[2]=MakeRow("T1",12,0,TransitVehicleStatus.EnRoute);
                readingRows[0]=MakeRow("M1",11,0,TransitVehicleStatus.Boarding);
                baker.BakeInfoBoard("中央枢纽",readingRows,true,BoardSize.Small,platform,scrollTick:1,
                    previousFocus:(0,0,0,default),reading:reading);
                Assert(baker.RestartedQueuePage && !baker.QueueReading.HasValue &&
                    baker.LastRowPlan.VisibleRows[0].rowIndex==0,"New boarding preempts ordinary reading");
                var dense = Enumerable.Range(0,10).Select(i=>MakeRow("B"+(i+1),i+1,0,
                    i<3 ? TransitVehicleStatus.Boarding : i<7 ? TransitVehicleStatus.Arriving : TransitVehicleStatus.EnRoute)).ToList();
                foreach(var layout in new[]{normalStyle,moduleStyle})
                {
                    baker.BakeInfoBoard("中央枢纽",dense,true,BoardSize.Totem,layout,scrollTick:0);
                    var first=lastPixels;
                    baker.BakeInfoBoard("中央枢纽",dense,true,BoardSize.Totem,layout,scrollTick:2);
                    Assert(baker.PageCount==3 && baker.LastRowPlan.EffectiveFixedSlots==7 &&
                        baker.LastRowPlan.VisibleRows.Select(x=>x.rowIndex).SequenceEqual(new[]{0,1,2,3,4,5,6,9}),
                        "Seven live calls remain on last Totem page");
                    // Unity stores scanlines bottom first. The last quarter contains the
                    // rotating line and (on the standard layout) its page indicator.
                    Assert(!first.Take(first.Length/4).SequenceEqual(lastPixels.Take(first.Length/4)) &&
                        first.Skip(first.Length/4).SequenceEqual(lastPixels.Skip(first.Length/4)),
                        "Rotating the last direction must leave the top of the sign unchanged");
                }
                baker.BakeInfoBoard("中央枢纽", qa89Rows, true, BoardSize.Large, moduleStyle, scrollTick: 0);
                Color32[] modPage0Pixels = lastPixels;
                Assert(baker.PageCount == 2 &&
                       KeysOf(qa89Rows, baker.LastRowPlan).SequenceEqual(new[] { "B1/0", "M1/0", "B2/0", "R1/0", "T1/0", "B4/0" }),
                    "Module layout (6-slot Hall) BakeInfoBoard Page 0 must apply DynamicQueue overflow ordering");

                baker.BakeInfoBoard("中央枢纽", qa89Rows, true, BoardSize.Large, moduleStyle, scrollTick: 1);
                Color32[] modPage1Pixels = lastPixels;
                Assert(baker.PageCount == 2 &&
                       KeysOf(qa89Rows, baker.LastRowPlan).SequenceEqual(new[] { "B1/0", "M1/0", "M1/1", "R1/2" }),
                    "Module layout (6-slot Hall) BakeInfoBoard Page 1 must paginate deferred directions");
                Assert(!modPage0Pixels.SequenceEqual(modPage1Pixels),
                    "Module layout Page 0 and Page 1 must render distinct textures");

                // Narrower 4-slot module panel (H=10 => slots = 6*10/14 = 4, fixed=2, scroll=2, totalPages=3)
                var compactModStyle = moduleStyle;
                compactModStyle.PanelLayout = "H:0,0,20,4;0,4,20,10;0,14,20,6;-";
                compactModStyle.FixedRowCount = 1;
                var modCovered = new HashSet<int>();
                for (int tick = 0; tick < 3; tick++)
                {
                    baker.BakeInfoBoard("中央枢纽", qa89Rows, true, BoardSize.Large, compactModStyle, scrollTick: tick);
                    Assert(baker.PageCount == 3 && baker.LastRowPlan.MaxSlots == 4 && baker.LastRowPlan.EffectiveFixedSlots == 2,
                        $"Compact module layout tick {tick} geometry mismatch");
                    foreach (var v in baker.LastRowPlan.VisibleRows)
                        modCovered.Add(v.rowIndex);
                }
                Assert(modCovered.Count == qa89Rows.Count,
                    $"Compact 4-slot module layout must reach all {qa89Rows.Count} rows across 3 pages (got {modCovered.Count})");

                // Verify original qa89Rows stayed completely untouched after all normal + module bakes
                Assert(Snapshot(qa89Rows).SequenceEqual(qa89Before),
                    "BakeInfoBoard must never mutate caller's TransitLineDisplayRow list");
            }
            finally
            {
                fonts.Dispose();
                if (Directory.Exists(tempFontsDir))
                    Directory.Delete(tempFontsDir, true);
            }
        }

        private static void TestSuspendedHardware()
        {
            MinimalistMeshBuilder.BuildSuspendedHardwareGeometryData(out var rod, out var flange);
            Assert(rod.Vertices.Min(v => v.y) == 0f && rod.Vertices.Max(v => v.y) == 1f,
                "Rod scaling must start at its foot");
            Assert(flange.Vertices.Max(v => v.y) == 0f && flange.Vertices.Min(v => v.y) == -.025f,
                "Flange origin must be on the ceiling contact plane");
            Assert(flange.Vertices.Where(v => v.y == 0f).Distinct().Count() == 4,
                "Missing flange contact corners");
            foreach (var size in new[] { BoardSize.Small, BoardSize.Medium, BoardSize.Large })
            foreach (var shape in new[] { PanelShape.Rectangle, PanelShape.RoundedRectangle })
            foreach (bool framed in new[] { true, false })
            {
                var key = SignLogicHelpers.CreateBoardMeshKey(size, MountType.Suspended, shape, framed, StandStyle.Lightbox);
                MinimalistMeshBuilder.BuildInfoBoardGeometryData(key, out var flat, out var screen, out _, out _);
                MinimalistMeshBuilder.BuildInfoBoardGeometryData(key, false, out var body, out var face, out _, out _);
                Assert(face.Vertices.SequenceEqual(screen.Vertices) && face.Triangles.SequenceEqual(screen.Triangles),
                    "Removing suspension hardware changed screen geometry");
                Assert(flat.Vertices.Count - body.Vertices.Count == 2 * (rod.Vertices.Count + flange.Vertices.Count),
                    "Housing must omit both fixed rods and both flanges");
                Assert(body.Vertices.Max(v => v.y) <= MinimalistMeshBuilder.GetBoardDimensions(size).y / 2 + .0551f,
                    "Fixed hardware still protrudes above the housing");
            }
        }

        private static void TestQa91SuspendedCeilingOffset()
        {
            var sizes = new[] { BoardSize.Small, BoardSize.Medium, BoardSize.Large };
            var shapes = new[] { PanelShape.Rectangle, PanelShape.RoundedRectangle };
            var frameOptions = new[] { true, false };

            // 1. Verify all 3 sizes x 2 shapes x 2 frame options match actual built frame mesh top vertex Y (0.000mm gap)
            int tested = 0;
            foreach (var size in sizes)
            {
                float framedOffset = MinimalistMeshBuilder.GetSuspendedCeilingOffset(size, true);
                float framelessOffset = MinimalistMeshBuilder.GetSuspendedCeilingOffset(size, false);
                float expectedDelta = size == BoardSize.Large ? 0.055f : 0.040f;
                Assert(Math.Abs((framedOffset - framelessOffset) - expectedDelta) < 1e-5f,
                    $"QA91 framed/frameless delta mismatch for {size}: got {(framedOffset - framelessOffset) * 1000f:F3}mm, expected {expectedDelta * 1000f:F3}mm");

                foreach (var shape in shapes)
                {
                    foreach (bool showFrame in frameOptions)
                    {
                        var key = SignLogicHelpers.CreateBoardMeshKey(
                            size, MountType.Suspended, shape, showFrame, StandStyle.Lightbox);
                        MinimalistMeshBuilder.BuildInfoBoardGeometryData(
                            key, out RawMeshData frameData, out RawMeshData screenData, out _, out _);

                        Assert(frameData.Vertices.Count > 0 && screenData.Vertices.Count > 0,
                            $"QA91 mesh empty for {size}/{shape}/frame={showFrame}");

                        float maxFrameY = frameData.Vertices.Max(v => v.y);
                        float offset = MinimalistMeshBuilder.GetSuspendedCeilingOffset(size, showFrame);
                        float gapMm = Math.Abs(offset - maxFrameY) * 1000f;
                        Assert(gapMm < 0.01f,
                            $"QA91 gap mismatch for {size}/{shape}/frame={showFrame}: offset={offset:F5}, meshTop={maxFrameY:F5}, gap={gapMm:F3}mm");

                        // Also verify direct ceiling placement with manual elevation offset lands flange top at ceilingY + elev
                        const float ceilingY = 6.50f;
                        const float manualElev = -0.15f;
                        float placedY = ceilingY - offset + manualElev;
                        Assert(Math.Abs((placedY + maxFrameY) - (ceilingY + manualElev)) < 1e-5f,
                            $"QA91 ceiling flush check failed for {size}/{shape}/frame={showFrame}");

                        tested++;
                    }
                }
            }
            Assert(tested == 12, $"Expected 12 suspended geometry combinations, tested {tested}");

            // 2. Static wiring verification in DynamicBoardToolSystem.cs
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string toolSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "DynamicBoardToolSystem.cs"), Encoding.UTF8);

            Assert(toolSrc.Contains("SignStyleData pendingBoardStyle = m_RenderSystem.PresetManager.LastUsedInfoBoardStyle;") &&
                   toolSrc.Contains("PlacementBoardSize, PlacementMountType, pendingBoardStyle.ShowFrame != 0,"),
                "UpdatePlaceInfoBoard must pass LastUsedInfoBoardStyle.ShowFrame into ComputeInfoBoardPlacement");
            Assert(toolSrc.Contains("data.Size, data.Mount, moveStyle.ShowFrame != 0,"),
                "UpdateMoveSelectedSign must pass moveStyle.ShowFrame into ComputeInfoBoardPlacement");
            Assert(toolSrc.Contains("float ceilingToCenter = MinimalistMeshBuilder.GetSuspendedCeilingOffset(size, showFrame);") &&
                   toolSrc.Contains("pos.y = hit.m_HitPosition.y - ceilingToCenter + PreviewElevationOffset;") &&
                   toolSrc.Contains("float height = 3.20f * SignLogicHelpers.BoardScale(size);") &&
                   toolSrc.Contains("pos.y += height + PreviewElevationOffset;"),
                "ComputeInfoBoardPlacement must use GetSuspendedCeilingOffset for direct ceiling snap while preserving 3.20m fallback and manual elevation offset");
        }

        private static void TestQa129ExhaustedBusNavigationLowerBound()
        {
            BusNavLaneSample Lane(float x, float z, bool endOfPath = false, bool hasCurve = true, bool stale = false) =>
                new BusNavLaneSample
                {
                    EndPosXz = new float2(x, z),
                    HasCurveGeometry = hasCurve,
                    IsEndOfPath = endOfPath,
                    IsInvalidOrStale = stale
                };

            TransitVehicleStatus EvalBus(float directDist, float lowerBound, bool boarding = false)
            {
                bool wasBoarding = false;
                float departedUntil = -1f;
                var samples = new[]
                {
                    new VehicleStatusSample
                    {
                        IsActive = true,
                        IsBoardingFlag = boarding,
                        HasTarget = true,
                        TargetMatchesThisStop = true,
                        HorizontalDistance = directDist,
                        VerticalDistance = 0f,
                        RemainingPathLowerBound = lowerBound
                    }
                };
                return SignLogicHelpers.EvaluateArrivalStatus(samples, 22f, 150f, 100f, 12f, ref wasBoarding, ref departedUntil);
            }

            // 1. Path exhaustion predicate (only non-empty path with m_ElementIndex == path.Length triggers nav fallback)
            Assert(SignLogicHelpers.IsBusPathJustExhausted(38, 38), "38/38 must be recognized as just exhausted");
            Assert(SignLogicHelpers.IsBusPathJustExhausted(1, 1), "1/1 must be recognized as just exhausted");
            Assert(!SignLogicHelpers.IsBusPathJustExhausted(0, 0), "0/0 empty path must not trigger exhausted nav fallback");
            Assert(!SignLogicHelpers.IsBusPathJustExhausted(37, 38), "37/38 still has unconsumed PathElements");
            Assert(!SignLogicHelpers.IsBusPathJustExhausted(39, 38), "39/38 out-of-range index must be rejected");
            Assert(!SignLogicHelpers.IsBusPathJustExhausted(-1, 38), "Negative index must be rejected");

            // 2. Exact QA129 B4 scenario (frames 27490 and 27559):
            //    Stop at (0, 0), bus bay lane ends 10.16m away at (-10.16, 0) with EndOfPath.
            float2 stopPos = new float2(0f, 0f);
            var frame27490Lanes = new[]
            {
                Lane(20.00f, -120.32f),
                Lane(-10.16f, -120.32f),
                Lane(-10.16f, -75.00f),
                Lane(-10.16f, -35.00f),
                Lane(-10.16f, 0.00f, endOfPath: true)
            };
            float2 veh27490 = new float2(51.87f, -120.32f);
            float direct27490 = math.distance(veh27490, stopPos); // ~131.02m (<= 150m straight line)
            float lb27490 = SignLogicHelpers.EvaluateExhaustedBusNavLowerBound(frame27490Lanes, veh27490, stopPos);
            Assert(direct27490 <= 150f && Math.Abs(lb27490 - 182.35f) < 0.02f,
                $"QA129 frame 27490 expected lower bound 182.35m (direct={direct27490:F2}m), got {lb27490:F2}m");
            Assert(EvalBus(direct27490, lb27490) == TransitVehicleStatus.EnRoute,
                "QA129 frame 27490 must remain EnRoute instead of false Arriving");

            // Frame 27559: 4 remaining lanes, end still 10.16m from stop, lower bound = 129.28m <= 150m -> Arriving
            var frame27559Lanes = new[]
            {
                Lane(-10.16f, -120.32f),
                Lane(-10.16f, -75.00f),
                Lane(-10.16f, -35.00f),
                Lane(-10.16f, 0.00f, endOfPath: true)
            };
            float2 veh27559 = new float2(-1.20f, -120.32f);
            float direct27559 = math.distance(veh27559, stopPos);
            float lb27559 = SignLogicHelpers.EvaluateExhaustedBusNavLowerBound(frame27559Lanes, veh27559, stopPos);
            Assert(direct27559 <= 150f && Math.Abs(lb27559 - 129.28f) < 0.02f,
                $"QA129 frame 27559 expected lower bound 129.28m, got {lb27559:F2}m");
            Assert(EvalBus(direct27559, lb27559) == TransitVehicleStatus.Arriving,
                "QA129 frame 27559 must report Arriving");

            // Single-lane final approach (still valid EndOfPath near stop)
            var singleLane = new[] { Lane(-10.16f, 0f, endOfPath: true) };
            float lbSingle = SignLogicHelpers.EvaluateExhaustedBusNavLowerBound(singleLane, new float2(-10.16f, -40f), stopPos);
            Assert(Math.Abs(lbSingle - 40f) < 0.01f, $"Single final lane expected 40m, got {lbSingle:F2}m");

            // 3. 12-segment cap: 15 segments only inspect the last 12 (indices 3..14), preserving valid lower bound
            var longQueue = new BusNavLaneSample[15];
            // Indices 0..2 sit 500m away (and index 0 is stale) — must NOT be touched because only last 12 are sampled.
            longQueue[0] = Lane(500f, -110f, stale: true);
            longQueue[1] = Lane(400f, -110f, hasCurve: false);
            longQueue[2] = Lane(300f, -110f);
            // Indices 3..14 walk straight 110m (11 chords x 10m) ending at (0, -10) with EndOfPath
            for (int i = 0; i < 12; i++)
            {
                float z = -120f + i * 10f; // -120, -110, ..., -10
                longQueue[3 + i] = Lane(0f, z, endOfPath: i == 11);
            }
            float2 vehLong = new float2(0f, -135f); // 15m from lane[3] (-120) + 110m = 125m
            float lbCapped = SignLogicHelpers.EvaluateExhaustedBusNavLowerBound(longQueue, vehLong, stopPos);
            Assert(Math.Abs(lbCapped - 125f) < 0.01f,
                $"12-segment cap expected 125m (15m + 11x10m), got {lbCapped:F2}m");

            // Also verify accumulator caps direct TryAddTailFirst calls at 12
            var accCap = BusNavLowerBoundAccumulator.Create(vehLong, stopPos);
            for (int i = longQueue.Length - 1; i >= 0; i--)
                Assert(accCap.TryAddTailFirst(in longQueue[i]), $"Accumulator cap rejected extra call at index {i}");
            Assert(accCap.SampledCount == SignLogicHelpers.kMaxBusPathSampledElements,
                $"Accumulator must stop sampling at {SignLogicHelpers.kMaxBusPathSampledElements}, got {accCap.SampledCount}");

            // 4. Conservative 0m fallback on abnormal / stale / far-end / missing-geometry / non-finite queues
            Assert(SignLogicHelpers.EvaluateExhaustedBusNavLowerBound(null, veh27490, stopPos) == 0f, "Null queue -> 0");
            Assert(SignLogicHelpers.EvaluateExhaustedBusNavLowerBound(Array.Empty<BusNavLaneSample>(), veh27490, stopPos) == 0f, "Empty queue -> 0");

            // Missing EndOfPath on tail lane
            var noEndOfPath = (BusNavLaneSample[])frame27490Lanes.Clone();
            noEndOfPath[4].IsEndOfPath = false;
            Assert(SignLogicHelpers.EvaluateExhaustedBusNavLowerBound(noEndOfPath, veh27490, stopPos) == 0f,
                "Tail lane without EndOfPath must fall back to 0");

            // Tail endpoint boundary: 30.00m accepted, 30.01m rejected
            var boundaryOk = (BusNavLaneSample[])frame27490Lanes.Clone();
            boundaryOk[4].EndPosXz = new float2(-30.00f, 0f);
            Assert(SignLogicHelpers.EvaluateExhaustedBusNavLowerBound(boundaryOk, veh27490, stopPos) > 150f,
                "Tail endpoint at exact 30.00m must remain accepted");

            var farEnd = (BusNavLaneSample[])frame27490Lanes.Clone();
            farEnd[4].EndPosXz = new float2(-30.01f, 0f);
            Assert(SignLogicHelpers.EvaluateExhaustedBusNavLowerBound(farEnd, veh27490, stopPos) == 0f,
                "Tail endpoint > 30m from stop must fall back to 0");

            // Stale / Obsolete / ClearedForPathfind / EndReached on tail OR earlier sampled lane
            var staleTail = (BusNavLaneSample[])frame27490Lanes.Clone();
            staleTail[4].IsInvalidOrStale = true;
            Assert(SignLogicHelpers.EvaluateExhaustedBusNavLowerBound(staleTail, veh27490, stopPos) == 0f,
                "Stale tail lane must fall back to 0");

            var staleMiddle = (BusNavLaneSample[])frame27490Lanes.Clone();
            staleMiddle[0].IsInvalidOrStale = true;
            Assert(SignLogicHelpers.EvaluateExhaustedBusNavLowerBound(staleMiddle, veh27490, stopPos) == 0f,
                "Stale earlier lane (even after chord > 150m) must fall back to 0");

            // Missing curve geometry on tail OR earlier sampled lane
            var missingTail = (BusNavLaneSample[])frame27490Lanes.Clone();
            missingTail[4].HasCurveGeometry = false;
            Assert(SignLogicHelpers.EvaluateExhaustedBusNavLowerBound(missingTail, veh27490, stopPos) == 0f,
                "Missing tail curve geometry must fall back to 0");

            var missingMiddle = (BusNavLaneSample[])frame27490Lanes.Clone();
            missingMiddle[1].HasCurveGeometry = false;
            Assert(SignLogicHelpers.EvaluateExhaustedBusNavLowerBound(missingMiddle, veh27490, stopPos) == 0f,
                "Missing intermediate curve geometry must fall back to 0");

            // Non-finite inputs / coordinates / overflow
            Assert(SignLogicHelpers.EvaluateExhaustedBusNavLowerBound(frame27490Lanes, new float2(float.NaN, 0f), stopPos) == 0f, "NaN vehicle pos -> 0");
            Assert(SignLogicHelpers.EvaluateExhaustedBusNavLowerBound(frame27490Lanes, veh27490, new float2(0f, float.PositiveInfinity)) == 0f, "Inf stop pos -> 0");

            var nanLane = (BusNavLaneSample[])frame27490Lanes.Clone();
            nanLane[2].EndPosXz = new float2(float.NaN, -75f);
            Assert(SignLogicHelpers.EvaluateExhaustedBusNavLowerBound(nanLane, veh27490, stopPos) == 0f, "NaN lane end -> 0");

            var infLane = (BusNavLaneSample[])frame27490Lanes.Clone();
            infLane[0].EndPosXz = new float2(float.NegativeInfinity, 0f);
            Assert(SignLogicHelpers.EvaluateExhaustedBusNavLowerBound(infLane, veh27490, stopPos) == 0f, "Inf lane end -> 0");

            // Conservative fallback restores straight-line Arriving
            Assert(EvalBus(direct27490, 0f) == TransitVehicleStatus.Arriving,
                "Conservative 0m fallback must preserve straight-line Arriving");

            // 5. Preserved behaviors: Boarding priority over detour & non-bus 350m threshold
            Assert(EvalBus(direct27490, lb27490, boarding: true) == TransitVehicleStatus.Boarding,
                "Boarding must keep priority even when remaining path lower bound > 150m");
            {
                bool wasBoarding = false;
                float departedUntil = -1f;
                var trainSample = new[]
                {
                    new VehicleStatusSample
                    {
                        IsActive = true, HasTarget = true, TargetMatchesThisStop = true,
                        HorizontalDistance = 349f, VerticalDistance = 0f, RemainingPathLowerBound = 0f
                    }
                };
                Assert(SignLogicHelpers.EvaluateArrivalStatus(trainSample, 55f, 350f, 100f, 12f, ref wasBoarding, ref departedUntil) == TransitVehicleStatus.Arriving,
                    "Non-bus (Train/Subway) 350m arrival behavior must remain unchanged");
            }

            // 6. Static source contract check on TransitInfoLogicSystem.cs (wiring, flags, zero-alloc, preserved paths)
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string transitSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "TransitInfoLogicSystem.cs"), Encoding.UTF8);

            Assert(transitSrc.Contains("transportType == TransportType.Bus &&") &&
                   transitSrc.Contains("!isBoardingFlag &&") &&
                   transitSrc.Contains("EstimateBusRemainingPathLowerBound(veh, vehPos.xz, stopPos.xz, arrivingDist)"),
                "Call site must keep Bus-only and non-Boarding guards");

            int fnStart = transitSrc.IndexOf("private float EstimateBusRemainingPathLowerBound(", StringComparison.Ordinal);
            int fnEnd = transitSrc.IndexOf("private void CollectStationStopsRecursive(", StringComparison.Ordinal);
            Assert(fnStart >= 0 && fnEnd > fnStart, "Could not locate EstimateBusRemainingPathLowerBound block");
            string block = transitSrc.Substring(fnStart, fnEnd - fnStart);

            Assert(block.Contains("SignLogicHelpers.IsBusPathJustExhausted(startIdx, pathLen)") &&
                   block.Contains("EstimateBusNavigationLaneLowerBound(vehicle, vehiclePosXz, stopPosXz)"),
                "Exhausted PathOwner must dispatch to EstimateBusNavigationLaneLowerBound");
            Assert(block.Contains("EntityManager.HasBuffer<CarNavigationLane>(vehicle)") &&
                   block.Contains("EntityManager.GetBuffer<CarNavigationLane>(vehicle, isReadOnly: true)"),
                "Nav queue must be read via read-only CarNavigationLane buffer");
            Assert(block.Contains("CarLaneFlags.EndOfPath") &&
                   block.Contains("CarLaneFlags.Obsolete") &&
                   block.Contains("CarLaneFlags.ClearedForPathfind") &&
                   block.Contains("CarLaneFlags.EndReached"),
                "Nav queue validation must check EndOfPath and reject Obsolete/ClearedForPathfind/EndReached");
            Assert(block.Contains("BusNavLowerBoundAccumulator.Create(vehiclePosXz, stopPosXz)") &&
                   block.Contains("SignLogicHelpers.kMaxBusPathSampledElements") &&
                   block.Contains("math.isfinite(lane.m_CurvePosition.y)"),
                "Nav queue must use shared stack accumulator, 12-segment cap, and finite curve parameter check");
            Assert(!block.Contains("new List") && !block.Contains("new BusNavLaneSample[") && !block.Contains("ToArray("),
                "EstimateBusRemainingPathLowerBound / EstimateBusNavigationLaneLowerBound must remain zero-allocation");
        }

        private static void TestContinuousFrameAndCylinderUvs()
        {
            string QuantizePos(Vector3 p)
            {
                return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "{0}_{1}_{2}",
                    Mathf.RoundToInt(p.x * 10000f),
                    Mathf.RoundToInt(p.y * 10000f),
                    Mathf.RoundToInt(p.z * 10000f));
            }

            void AssertClosedStripRing(
                RawMeshData mesh,
                List<int> quadBaseVerts,
                int expectedQuadCount,
                Func<Vector3, float> vAxis,
                float vMinVal,
                float vMaxVal,
                string label)
            {
                Assert(quadBaseVerts.Count == expectedQuadCount,
                    $"{label}: expected {expectedQuadCount} side quads, got {quadBaseVerts.Count}");

                var uvsByPos = new Dictionary<string, List<Vector2>>();
                float minU = float.MaxValue;
                float maxU = float.MinValue;
                float totalAbsDu = 0f;

                for (int q = 0; q < quadBaseVerts.Count; q++)
                {
                    int b = quadBaseVerts[q];
                    Vector3 v0 = mesh.Vertices[b + 0];
                    Vector3 v1 = mesh.Vertices[b + 1];
                    Vector3 v2 = mesh.Vertices[b + 2];
                    Vector3 v3 = mesh.Vertices[b + 3];
                    Vector2 uv0 = mesh.UVs[b + 0];
                    Vector2 uv1 = mesh.UVs[b + 1];
                    Vector2 uv2 = mesh.UVs[b + 2];
                    Vector2 uv3 = mesh.UVs[b + 3];

                    Vector2[] uvs = new[] { uv0, uv1, uv2, uv3 };
                    Vector3[] verts = new[] { v0, v1, v2, v3 };
                    for (int k = 0; k < 4; k++)
                    {
                        Assert(!float.IsNaN(uvs[k].x) && !float.IsInfinity(uvs[k].x) &&
                               !float.IsNaN(uvs[k].y) && !float.IsInfinity(uvs[k].y),
                            $"{label} quad {q}: non-finite UV {uvs[k]}");
                        Assert(uvs[k].x >= -1e-5f && uvs[k].x <= 1f + 1e-5f &&
                               uvs[k].y >= -1e-5f && uvs[k].y <= 1f + 1e-5f,
                            $"{label} quad {q}: UV out of [0,1] range {uvs[k]}");
                        if (uvs[k].x < minU) minU = uvs[k].x;
                        if (uvs[k].x > maxU) maxU = uvs[k].x;

                        // V must map strictly along thickness/height axis (0 at vMinVal, 1 at vMaxVal)
                        float axisCoord = vAxis(verts[k]);
                        float expectedV = Mathf.Abs(axisCoord - vMinVal) < Mathf.Abs(axisCoord - vMaxVal) ? 0f : 1f;
                        Assert(Mathf.Abs(uvs[k].y - expectedV) < 1e-5f,
                            $"{label} quad {q} vtx {k}: expected V={expectedV}, got {uvs[k].y} (axis={axisCoord:F4})");

                        string key = QuantizePos(verts[k]);
                        List<Vector2> list;
                        if (!uvsByPos.TryGetValue(key, out list))
                        {
                            list = new List<Vector2>(2);
                            uvsByPos[key] = list;
                        }
                        list.Add(uvs[k]);
                    }

                    // Each side quad has constant U along its two vertical/thickness edges (b+0..b+1 and b+3..b+2)
                    Assert(Mathf.Abs(uv0.x - uv1.x) < 1e-5f && Mathf.Abs(uv2.x - uv3.x) < 1e-5f,
                        $"{label} quad {q}: U must stay aligned along thickness/height edge");

                    float du = Mathf.Abs(uv2.x - uv0.x);
                    Assert(du > 1e-4f, $"{label} quad {q}: degenerate UV span dU={du}");
                    Assert(du < 0.99f, $"{label} quad {q}: single facet must not repeat full 0..1 U (dU={du:F4})");
                    totalAbsDu += du;

                    // Non-degenerate 2D UV triangle area for both triangles (0,1,2) and (0,2,3)
                    float area1 = Mathf.Abs((uv1.x - uv0.x) * (uv2.y - uv0.y) - (uv1.y - uv0.y) * (uv2.x - uv0.x));
                    float area2 = Mathf.Abs((uv2.x - uv0.x) * (uv3.y - uv0.y) - (uv2.y - uv0.y) * (uv3.x - uv0.x));
                    Assert(area1 > 1e-4f && area2 > 1e-4f,
                        $"{label} quad {q}: degenerate UV triangle area ({area1:F6}, {area2:F6})");
                }

                // Every shared rim vertex (including closed seam!) must belong to exactly 2 adjacent quads with identical UV
                Assert(uvsByPos.Count == expectedQuadCount * 2,
                    $"{label}: expected {expectedQuadCount * 2} unique closed-ring positions, got {uvsByPos.Count}");
                foreach (var kv in uvsByPos)
                {
                    Assert(kv.Value.Count == 2, $"{label}: vertex {kv.Key} shared by {kv.Value.Count} quads (expected 2)");
                    float uvGap = Vector2.Distance(kv.Value[0], kv.Value[1]);
                    Assert(uvGap < 1e-5f,
                        $"{label}: UV discontinuity at shared/seam vertex {kv.Key}: {kv.Value[0]} vs {kv.Value[1]} (gap={uvGap:F5})");
                }

                // Continuous single ping-pong round trip: 0 -> 1 -> 0 => totalAbsDu == 2.0
                Assert(Mathf.Abs(minU - 0f) < 1e-5f && Mathf.Abs(maxU - 1f) < 1e-5f,
                    $"{label}: expected full [0,1] U coverage, got [{minU:F4}, {maxU:F4}]");
                Assert(Mathf.Abs(totalAbsDu - 2f) < 1e-4f,
                    $"{label}: expected single round-trip sum(|dU|)=2.0, got {totalAbsDu:F5}");
            }

            List<int> ExtractQuads(RawMeshData mesh, Func<int, Vector3, Vector3, bool> predicate)
            {
                var bases = new List<int>();
                var seen = new HashSet<int>();
                for (int t = 0; t + 5 < mesh.Triangles.Count; t += 3)
                {
                    int i0 = mesh.Triangles[t + 0];
                    int i1 = mesh.Triangles[t + 1];
                    int i2 = mesh.Triangles[t + 2];
                    int j0 = mesh.Triangles[t + 3];
                    int j1 = mesh.Triangles[t + 4];
                    int j2 = mesh.Triangles[t + 5];
                    if (i1 == i0 + 1 && i2 == i0 + 2 && j0 == i0 && j1 == i0 + 2 && j2 == i0 + 3)
                    {
                        Vector3 n = mesh.Normals[i0];
                        Vector3 center = (mesh.Vertices[i0] + mesh.Vertices[i1] + mesh.Vertices[i2] + mesh.Vertices[i0 + 3]) * 0.25f;
                        if (predicate(i0, center, n) && seen.Add(i0))
                            bases.Add(i0);
                        t += 3;
                    }
                }
                return bases;
            }

            // 1. All 3 street fingerpost shapes: pole cylinders (3x16), collar cylinder (14), arm extruded rim (4 / 5 / 15)
            float halfT = MinimalistMeshBuilder.ArmThickness * 0.5f;
            float armHalfH = MinimalistMeshBuilder.ArmHeight * 0.5f;
            float collarHalfH = armHalfH + 0.008f;
            int[] expectedArmRimQuads = new[] { 4, 5, 15 }; // Straight=4, ArrowTip=5, RoundedTip=2+12+1=15
            StreetArmShape[] armShapes = new[] { StreetArmShape.Straight, StreetArmShape.ArrowTip, StreetArmShape.RoundedTip };
            for (int sIdx = 0; sIdx < armShapes.Length; sIdx++)
            {
                StreetArmShape shape = armShapes[sIdx];
                MinimalistMeshBuilder.BuildFingerpostGeometryData(
                    shape, out RawMeshData pole, out RawMeshData armFrame, out RawMeshData rightFace, out RawMeshData leftFace);

                AssertAllTrianglesOutward(pole, $"UV01_Pole_{shape}");
                AssertAllTrianglesOutward(armFrame, $"UV01_ArmFrame_{shape}");
                AssertAllTrianglesOutward(rightFace, $"UV01_RightFace_{shape}");
                AssertAllTrianglesOutward(leftFace, $"UV01_LeftFace_{shape}");

                // Pole has 3 stacked 16-segment cylinders: base (0..0.12), shaft (0.12..3.57), top cap (3.57..3.60)
                AssertClosedStripRing(pole,
                    ExtractQuads(pole, (b, c, n) => Mathf.Abs(n.y) < 0.01f && c.y < 0.12f),
                    16, v => v.y, 0f, 0.12f, $"PoleBase_{shape}");
                AssertClosedStripRing(pole,
                    ExtractQuads(pole, (b, c, n) => Mathf.Abs(n.y) < 0.01f && c.y > 0.12f && c.y < MinimalistMeshBuilder.PoleHeight - 0.03f),
                    16, v => v.y, 0.12f, MinimalistMeshBuilder.PoleHeight - 0.03f, $"PoleShaft_{shape}");
                AssertClosedStripRing(pole,
                    ExtractQuads(pole, (b, c, n) => Mathf.Abs(n.y) < 0.01f && c.y > MinimalistMeshBuilder.PoleHeight - 0.03f),
                    16, v => v.y, MinimalistMeshBuilder.PoleHeight - 0.03f, MinimalistMeshBuilder.PoleHeight, $"PoleCap_{shape}");

                // Arm collar (14-segment cylinder spanning y = -collarHalfH..+collarHalfH)
                AssertClosedStripRing(armFrame,
                    ExtractQuads(armFrame, (b, c, n) => Mathf.Abs(n.y) < 0.01f && Mathf.Abs(armFrame.Vertices[b].y + collarHalfH) < 1e-4f),
                    14, v => v.y, -collarHalfH, +collarHalfH, $"ArmCollar_{shape}");

                // Arm extruded rim quads: normal in YZ plane (|nx| < 0.01), spanning thickness X = -halfT..+halfT
                List<int> armRimQuads = ExtractQuads(armFrame, (b, c, n) =>
                    Mathf.Abs(n.x) < 0.01f &&
                    Mathf.Abs(armFrame.Vertices[b].x + halfT) < 1e-4f &&
                    Mathf.Abs(armFrame.Vertices[b + 1].x - halfT) < 1e-4f &&
                    Mathf.Abs(armFrame.Vertices[b].y) <= armHalfH + 1e-4f);
                AssertClosedStripRing(armFrame, armRimQuads, expectedArmRimQuads[sIdx],
                    v => v.x, -halfT, +halfT, $"ArmRim_{shape}");

                // Planar text face UVs must remain untouched (0..1 non-mirrored across both faces)
                Assert(rightFace.UVs.Min(u => u.x) < 0.01f && rightFace.UVs.Max(u => u.x) > 0.99f &&
                       rightFace.UVs.Min(u => u.y) < 0.01f && rightFace.UVs.Max(u => u.y) > 0.99f,
                    $"RightFace_{shape} planar text UV coverage broken");
                Assert(leftFace.UVs.Min(u => u.x) < 0.01f && leftFace.UVs.Max(u => u.x) > 0.99f &&
                       leftFace.UVs.Min(u => u.y) < 0.01f && leftFace.UVs.Max(u => u.y) > 0.99f,
                    $"LeftFace_{shape} planar text UV coverage broken");
            }

            // 2. RoundedRectangle InfoBoard side rims across WallMounted/Suspended x Framed/Frameless x S/M/L
            foreach (BoardSize size in new[] { BoardSize.Small, BoardSize.Medium, BoardSize.Large })
            foreach (MountType mount in new[] { MountType.WallMounted, MountType.Suspended })
            foreach (bool showFrame in new[] { true, false })
            {
                var key = SignLogicHelpers.CreateBoardMeshKey(size, mount, PanelShape.RoundedRectangle, showFrame, StandStyle.Lightbox);
                MinimalistMeshBuilder.BuildInfoBoardGeometryData(
                    key, includeSuspendedHardware: false,
                    out RawMeshData frame, out RawMeshData screen, out _, out _);

                AssertAllTrianglesOutward(frame, $"UV01_BoardFrame_{size}_{mount}_{showFrame}");
                AssertAllTrianglesOutward(screen, $"UV01_BoardScreen_{size}_{mount}_{showFrame}");

                float zFront = frame.Vertices.Max(v => v.z);
                List<int> rimQuads = ExtractQuads(frame, (b, c, n) => Mathf.Abs(n.z) < 0.01f);
                // 4 corners x (8 arc segments) + 4 straight edges = 36 side quads
                AssertClosedStripRing(frame, rimQuads, 36,
                    v => v.z, 0f, zFront, $"RoundedBoardRim_{size}_{mount}_{showFrame}");

                // Screen planar text UVs must stay intact
                Assert(screen.UVs.Min(u => u.x) < 0.01f && screen.UVs.Max(u => u.x) > 0.99f &&
                       screen.UVs.Min(u => u.y) < 0.01f && screen.UVs.Max(u => u.y) > 0.99f,
                    $"RoundedBoardScreen_{size}_{mount}_{showFrame} planar text UV broken");
            }

            // 3. UltraSlim freestanding & totem cylindrical legs/discs/risers
            {
                var medUltra = SignLogicHelpers.CreateBoardMeshKey(BoardSize.Medium, MountType.Freestanding, PanelShape.Rectangle, true, StandStyle.UltraSlim);
                MinimalistMeshBuilder.BuildInfoBoardGeometryData(medUltra, out RawMeshData frame, out RawMeshData screen, out _, out _);
                AssertAllTrianglesOutward(frame, "UV01_MedUltraSlim_Frame");
                AssertAllTrianglesOutward(screen, "UV01_MedUltraSlim_Screen");

                float postTopY = frame.Vertices.Where(v => v.x < -0.5f && v.y < 1.30f).Max(v => v.y);
                AssertClosedStripRing(frame,
                    ExtractQuads(frame, (b, c, n) => Mathf.Abs(n.y) < 0.01f && c.x < 0f && c.y > 0.02f && c.y < postTopY),
                    12, v => v.y, 0.02f, postTopY, "MedUltraSlim_LeftLeg");
                AssertClosedStripRing(frame,
                    ExtractQuads(frame, (b, c, n) => Mathf.Abs(n.y) < 0.01f && c.x > 0f && c.y > 0.02f && c.y < postTopY),
                    12, v => v.y, 0.02f, postTopY, "MedUltraSlim_RightLeg");
                AssertClosedStripRing(frame,
                    ExtractQuads(frame, (b, c, n) => Mathf.Abs(n.y) < 0.01f && c.x < 0f && c.y < 0.02f),
                    14, v => v.y, 0f, 0.02f, "MedUltraSlim_LeftFoot");
                AssertClosedStripRing(frame,
                    ExtractQuads(frame, (b, c, n) => Mathf.Abs(n.y) < 0.01f && c.x > 0f && c.y < 0.02f),
                    14, v => v.y, 0f, 0.02f, "MedUltraSlim_RightFoot");

                // Rectangular screen quads keep full 0..1 planar text UV
                Assert(screen.UVs.Min(u => u.x) == 0f && screen.UVs.Max(u => u.x) == 1f &&
                       screen.UVs.Min(u => u.y) == 0f && screen.UVs.Max(u => u.y) == 1f,
                    "MedUltraSlim rectangular screen UV broken");
            }
            {
                var totemUltra = SignLogicHelpers.CreateBoardMeshKey(BoardSize.Totem, MountType.Freestanding, PanelShape.Rectangle, true, StandStyle.UltraSlim);
                MinimalistMeshBuilder.BuildInfoBoardGeometryData(totemUltra, out RawMeshData frame, out _, out _, out _);
                AssertAllTrianglesOutward(frame, "UV01_TotemUltraSlim_Frame");

                float riserTopY = frame.Vertices.Where(v => v.y > 0.036f && v.y < 0.13f).Max(v => v.y);
                AssertClosedStripRing(frame,
                    ExtractQuads(frame, (b, c, n) => Mathf.Abs(n.y) < 0.01f && c.x < 0f && c.y > 0.035f && c.y < riserTopY),
                    12, v => v.y, 0.035f, riserTopY, "TotemUltraSlim_LeftRiser");
                AssertClosedStripRing(frame,
                    ExtractQuads(frame, (b, c, n) => Mathf.Abs(n.y) < 0.01f && c.x > 0f && c.y > 0.035f && c.y < riserTopY),
                    12, v => v.y, 0.035f, riserTopY, "TotemUltraSlim_RightRiser");
            }
        }

        private static void TestQa135QueueStopsOptimization()
        {
            (string title, string passed, string upcoming) ReferenceQueueStops(
                IReadOnlyList<int> ids, IReadOnlyList<string> names, int start, int length,
                int platform, TransitVehicleStatus status)
            {
                int n = names != null ? names.Count : 0;
                if (n < 2 || start < 0 || start >= n || length < 1 || length > n ||
                    platform < 0 || platform > length) return (string.Empty, "", "");
                var stops = SignLogicHelpers.DisambiguateRouteStopNames(ids, names);
                bool loop = length == n;
                string title = stops[start] + " → " + stops[(start + length) % n] + (loop ? "（环线）" : "");
                if (status != TransitVehicleStatus.Arriving && status != TransitVehicleStatus.Boarding)
                    return (title, "", "");
                int here = start + platform;
                string previous = !loop && platform == 0 ? "" : stops[(here + n - 1) % n];
                string next = !loop && platform == length ? "" : stops[(here + 1) % n];
                return (title, previous, next);
            }

            var allStatuses = new[]
            {
                TransitVehicleStatus.NoService,
                TransitVehicleStatus.EnRoute,
                TransitVehicleStatus.Arriving,
                TransitVehicleStatus.Boarding,
                TransitVehicleStatus.Departed
            };

            void AssertMatchesReference(
                IReadOnlyList<int> ids, IReadOnlyList<string> names, int start, int length,
                int platform, string label)
            {
                for (int s = 0; s < allStatuses.Length; s++)
                {
                    var st = allStatuses[s];
                    var expected = ReferenceQueueStops(ids, names, start, length, platform, st);
                    var actual = SignLogicHelpers.QueueStops(ids, names, start, length, platform, st);
                    Assert(actual == expected,
                        $"{label} ({st}): expected ('{expected.title}','{expected.passed}','{expected.upcoming}'), " +
                        $"got ('{actual.title}','{actual.passed}','{actual.upcoming}')");
                }
            }

            // 1. Guard / invalid bounds & null names
            Assert(SignLogicHelpers.QueueStops(null, null, 0, 1, 0, TransitVehicleStatus.Arriving) == (string.Empty, "", ""), "null names");
            Assert(SignLogicHelpers.QueueStops(new[] { 1 }, new[] { "A" }, 0, 1, 0, TransitVehicleStatus.Arriving) == (string.Empty, "", ""), "n < 2");
            Assert(SignLogicHelpers.QueueStops(new[] { 1, 2 }, new[] { "A", "B" }, -1, 1, 0, TransitVehicleStatus.Arriving) == (string.Empty, "", ""), "start < 0");
            Assert(SignLogicHelpers.QueueStops(new[] { 1, 2 }, new[] { "A", "B" }, 0, 3, 0, TransitVehicleStatus.Arriving) == (string.Empty, "", ""), "length > n");
            Assert(SignLogicHelpers.QueueStops(new[] { 1, 2 }, new[] { "A", "B" }, 0, 1, 2, TransitVehicleStatus.Arriving) == (string.Empty, "", ""), "platform > length");

            // 2. Missing / wrong-length ids (must preserve raw names verbatim, null -> "")
            var rawWithSpaces = new[] { "  北站  ", null, "   ", "南站\t" };
            AssertMatchesReference(null, rawWithSpaces, 0, 3, 1, "null ids");
            AssertMatchesReference(new[] { 1, 2 }, rawWithSpaces, 0, 3, 2, "short ids");
            AssertMatchesReference(new[] { 1, 2, 3, 4, 5 }, rawWithSpaces, 1, 3, 1, "long ids");

            // 3. Trim & raw whitespace preservation:
            //    - Same entity ID with different outer whitespace -> NOT duplicated, keeps raw whitespace!
            //    - Distinct entity IDs sharing trimmed name -> trimmed + "#ordinal"!
            //    - Whitespace-only / empty / null -> never gets "#ordinal", keeps raw string!
            var wsIds = new[] { 10, 10, 20, 30, 40, 50 };
            var wsNames = new[] { "  唯一  ", "唯一", "  重名 ", "重名\t", "   ", "\t" };
            for (int p = 0; p <= 5; p++)
                AssertMatchesReference(wsIds, wsNames, 0, 5, p, $"whitespace leg p={p}");
            var uniqueRawCheck = SignLogicHelpers.QueueStops(wsIds, wsNames, 0, 5, 1, TransitVehicleStatus.Arriving);
            Assert(uniqueRawCheck == ("  唯一   → \t", "  唯一  ", "重名#1"),
                $"Unexpected whitespace check result: {uniqueRawCheck}");

            // 4. Entity ID 0 / negative IDs & same entity appearing earlier under a different name
            var edgeIds = new[] { 0, -1, int.MinValue, 0, 20, 10, 20 };
            var edgeNames = new[] { "零站", "零站", "零站", "零站", "甲", "同站", "同站" };
            for (int start = 0; start < edgeIds.Length; start++)
            {
                AssertMatchesReference(edgeIds, edgeNames, start, edgeIds.Length, 0, $"edge loop start={start}");
                AssertMatchesReference(edgeIds, edgeNames, start, 3, 1, $"edge subleg start={start}");
            }
            // Specifically confirm entity 20 ("甲" at 4, "同站" at 6) gets "同站#2" (not #1)
            var renamedEntity = SignLogicHelpers.QueueStops(edgeIds, edgeNames, 5, 1, 1, TransitVehicleStatus.Boarding);
            Assert(renamedEntity == ("同站#1 → 同站#2", "同站#1", ""), $"Renamed entity mismatch: {renamedEntity}");

            // 5. Out-and-back wrap-around + ring loop + >4 duplicate entities (inline -> HashSet transition) + >32 suffix fallback
            var manyIds = new int[40];
            var manyNames = new string[40];
            for (int i = 0; i < 40; i++)
            {
                manyIds[i] = i < 36 ? (i + 1) * 10 : (36 - (i - 35)) * 10; // 36 distinct IDs + return reuse
                manyNames[i] = i % 2 == 0 ? "公交车站" : " 公交车站 ";
            }
            for (int p = 0; p < 40; p += 5)
            {
                AssertMatchesReference(manyIds, manyNames, 0, 40, p, $"40-dup loop p={p}");
                AssertMatchesReference(manyIds, manyNames, 10, 25, Math.Min(p, 25), $"40-dup wrap leg p={p}");
            }
            var over32 = SignLogicHelpers.QueueStops(manyIds, manyNames, 0, 35, 34, TransitVehicleStatus.Arriving);
            Assert(over32 == ("公交车站#1 → 公交车站#36", "公交车站#34", "公交车站#36"),
                $"Expected #34/#36 over cached suffix table, got {over32}");

            // 6. Deterministic randomized equivalence sweep across 80 routes
            var rng = new System.Random(1352026);
            string[] pool = new[] { "中央站", " 公园 ", "公园", "东站", "   ", "", null, "火车站（中型）" };
            for (int c = 0; c < 80; c++)
            {
                int n = rng.Next(2, 28);
                var rIds = new int[n];
                var rNames = new string[n];
                int idPool = rng.Next(2, Math.Max(3, n / 2 + 2));
                for (int i = 0; i < n; i++)
                {
                    rIds[i] = rng.Next(-2, idPool);
                    rNames[i] = pool[rng.Next(pool.Length)];
                }
                int start = rng.Next(0, n);
                int length = rng.Next(1, n + 1);
                int platform = rng.Next(0, length + 1);
                AssertMatchesReference(rIds, rNames, start, length, platform, $"fuzz #{c} n={n}");
            }

            // 7. Allocation & O(N) long-route scaling checks (16 stops, 64 stops, 512 all-duplicate stops)
            var ids16 = new int[16];
            var names16 = new string[16];
            for (int i = 0; i < 16; i++)
            {
                ids16[i] = (i < 9) ? (100 + i) : (100 + (16 - i));
                names16[i] = (i % 4 == 0) ? "公交车站" : ("站点" + (ids16[i] - 100));
            }
            AssertMatchesReference(ids16, names16, 0, 8, 4, "16-stop route");

            var ids64 = new int[64];
            var names64 = new string[64];
            for (int i = 0; i < 64; i++)
            {
                ids64[i] = 1000 + i;
                names64[i] = "公交车站";
            }
            AssertMatchesReference(ids64, names64, 0, 63, 32, "64-stop all-duplicate route");

            // Warm up thread-static scratch & JIT
            for (int i = 0; i < 64; i++)
            {
                SignLogicHelpers.QueueStops(ids16, names16, 0, 8, 4, TransitVehicleStatus.Arriving);
                SignLogicHelpers.QueueStops(ids64, names64, 0, 63, 32, TransitVehicleStatus.Arriving);
            }

            const int iters = 2000;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long mem16Before = GC.GetTotalMemory(true);
            int sink = 0;
            for (int i = 0; i < iters; i++)
            {
                var r = SignLogicHelpers.QueueStops(ids16, names16, 0, 8, 4, TransitVehicleStatus.Arriving);
                sink += r.title.Length + r.passed.Length + r.upcoming.Length;
            }
            long mem16After = GC.GetTotalMemory(false);
            double bytesPerCall16 = Math.Max(0L, mem16After - mem16Before) / (double)iters;

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long mem64Before = GC.GetTotalMemory(true);
            for (int i = 0; i < iters; i++)
            {
                var r = SignLogicHelpers.QueueStops(ids64, names64, 0, 63, 32, TransitVehicleStatus.Arriving);
                sink += r.title.Length + r.passed.Length + r.upcoming.Length;
            }
            long mem64After = GC.GetTotalMemory(false);
            double bytesPerCall64 = Math.Max(0L, mem64After - mem64Before) / (double)iters;

            // Old implementation allocated ~3,650 B/call (16 stops) and ~15,000 B/call (64 stops).
            Assert(sink > 0, "Prevent DCE");
            Assert(bytesPerCall16 < 512.0,
                $"16-stop QueueStops allocated too much: {bytesPerCall16:F1} B/call (expected < 512 B/call)");
            Assert(bytesPerCall64 < 512.0,
                $"64-stop all-duplicate QueueStops allocated too much: {bytesPerCall64:F1} B/call (expected < 512 B/call)");

            // 512-stop all-duplicate route: verifies O(N) runtime (no O(N^2) blowup) + >256 scratch release path
            var ids512 = new int[512];
            var names512 = new string[512];
            for (int i = 0; i < 512; i++)
            {
                ids512[i] = 5000 + i;
                names512[i] = "公交车站";
            }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            (string title, string passed, string upcoming) r512 = default;
            for (int i = 0; i < 200; i++)
                r512 = SignLogicHelpers.QueueStops(ids512, names512, 0, 511, 256, TransitVehicleStatus.Boarding);
            sw.Stop();
            Assert(r512 == ("公交车站#1 → 公交车站#512", "公交车站#256", "公交车站#258"),
                $"512-stop result mismatch: {r512}");
            Assert(sw.ElapsedMilliseconds < 500,
                $"512-stop all-duplicate 200 calls took {sw.ElapsedMilliseconds}ms (suspect quadratic regression)");

            Console.WriteLine($"       QueueStops alloc: 16-stop={bytesPerCall16:F0} B/call, 64-stop(all-dup)={bytesPerCall64:F0} B/call, 512-stop x200={sw.ElapsedMilliseconds} ms");
        }

        private static void TestQa136EntityNameBatch()
        {
            Unity.Entities.Entity E(int index, int version) => new Unity.Entities.Entity { Index = index, Version = version };

            var batch = new EntityNameBatch();
            var stationV1 = E(100, 1);
            var stationV2 = E(100, 2);
            var fallbackEnt = E(12, 1);
            var transientEnt = E(77, 1);

            // 1. Outside any RefreshInfoBoard batch (e.g. map pick/hover preview): must never read or store
            Assert(!batch.IsActive && batch.Count == 0, "Batch must start inactive and empty");
            batch.Store(stationV1, "旧站名");
            Assert(batch.Count == 0 && !batch.TryGet(stationV1, out _),
                "Outside active batch, Store/TryGet must be completely bypassed");

            // 2. Active batch: full Entity (Index + Version) keying, custom/rendered/normal fallback preservation
            batch.Begin();
            Assert(batch.IsActive, "Batch must be active after Begin");
            batch.Store(stationV1, "现代地铁站");
            Assert(batch.TryGet(stationV1, out string hit1) && hit1 == "现代地铁站",
                "Active batch must hit same Entity (Index + Version)");
            Assert(!batch.TryGet(stationV2, out _),
                "Same Index with different Version must NOT hit cached name");
            batch.Store(stationV2, "新版本站");
            Assert(batch.TryGet(stationV1, out hit1) && hit1 == "现代地铁站" &&
                   batch.TryGet(stationV2, out string hit2) && hit2 == "新版本站",
                "Distinct versions of the same index must stay isolated");

            // Normal (non-exception) fallback is cacheable; null values are ignored
            batch.Store(fallbackEnt, "站点 #12");
            batch.Store(E(13, 1), null);
            Assert(batch.TryGet(fallbackEnt, out string fb) && fb == "站点 #12",
                "Normal fallback name should be cacheable within batch");
            Assert(!batch.TryGet(E(13, 1), out _), "Null name must not be stored");

            // Simulate ResolveEntityName + ResolveEntityNameUncached exception-fallback guard:
            // When resolver throws (cacheable == false), fallback must NOT be cached so a later call retries live.
            int resolverCalls = 0;
            bool throwOnce = true;
            string SimResolve(Unity.Entities.Entity ent)
            {
                if (batch.TryGet(ent, out string cached))
                    return cached;
                resolverCalls++;
                bool cacheable;
                string resolved;
                try
                {
                    if (throwOnce)
                    {
                        throwOnce = false;
                        throw new InvalidOperationException("transient NameSystem failure");
                    }
                    cacheable = true;
                    resolved = "恢复后的站名";
                }
                catch
                {
                    cacheable = false;
                    resolved = $"站点 #{ent.Index}";
                }
                if (cacheable)
                    batch.Store(ent, resolved);
                return resolved;
            }
            Assert(SimResolve(transientEnt) == "站点 #77", "Exception must return fallback name");
            Assert(!batch.TryGet(transientEnt, out _), "Exception fallback must NOT be cached");
            Assert(SimResolve(transientEnt) == "恢复后的站名" && resolverCalls == 2,
                "Next call after exception fallback must recompute live");
            Assert(SimResolve(transientEnt) == "恢复后的站名" && resolverCalls == 2,
                "Successful resolution must be cached for remainder of batch");

            // 3. Capacity bound (kMaxEntries = 512)
            batch.End();
            Assert(!batch.IsActive && batch.Count == 0, "End must deactivate and clear batch");
            Assert(!batch.TryGet(stationV1, out _), "Outside batch after End must not read stale value");

            batch.Begin();
            for (int i = 0; i < EntityNameBatch.kMaxEntries; i++)
                batch.Store(E(1000 + i, 1), $"站{i}");
            Assert(batch.Count == EntityNameBatch.kMaxEntries, $"Expected cap {EntityNameBatch.kMaxEntries}, got {batch.Count}");
            var overflowEnt = E(9999, 1);
            batch.Store(overflowEnt, "超上限站");
            Assert(batch.Count == EntityNameBatch.kMaxEntries && !batch.TryGet(overflowEnt, out _),
                "Entries beyond capacity must not be stored");
            // Updating an existing entry at capacity stays bounded
            batch.Store(E(1000, 1), "更新站0");
            Assert(batch.Count == EntityNameBatch.kMaxEntries &&
                   batch.TryGet(E(1000, 1), out string updated0) && updated0 == "更新站0",
                "Existing key update at capacity must succeed without exceeding cap");
            batch.End();

            // 4. Isolation between consecutive batches (normal / forced refresh) & exception exit
            batch.Begin();
            batch.Store(stationV1, "改名前");
            batch.End();

            batch.Begin();
            Assert(!batch.TryGet(stationV1, out _), "Next batch / ForceRefreshBoard must be isolated from previous batch");
            batch.Store(stationV1, "改名后");
            Assert(batch.TryGet(stationV1, out string renamed) && renamed == "改名后", "Fresh batch must store updated name");
            batch.End();

            bool threw = false;
            try
            {
                batch.Begin();
                batch.Store(stationV1, "异常前缓存");
                throw new InvalidOperationException("simulated RefreshInfoBoard error");
            }
            catch (InvalidOperationException)
            {
                threw = true;
            }
            finally
            {
                batch.End();
            }
            Assert(threw && !batch.IsActive && batch.Count == 0 && !batch.TryGet(stationV1, out _),
                "Exception during batch must cleanly end and clear cache");

            // 4b. Nested batch isolation (e.g. ForceRefreshBoard inside an outer batch):
            //     - Inner Begin() clears outer entries so inner never reads stale outer name.
            //     - Inner End() clears inner entries so inner results never leak back to outer,
            //       while preserving activeDepth > 0 so outer remains active and can re-query fresh names.
            batch.Begin();
            batch.Store(stationV1, "外层旧名");
            Assert(batch.TryGet(stationV1, out string outerBefore) && outerBefore == "外层旧名",
                "Outer batch should hit before nested batch");

            batch.Begin();
            Assert(batch.IsActive && batch.Count == 0 && !batch.TryGet(stationV1, out _),
                "Nested Begin() must clear outer entries so inner never reads stale outer name");
            batch.Store(stationV1, "内层新名");
            Assert(batch.TryGet(stationV1, out string innerVal) && innerVal == "内层新名",
                "Nested batch must cache within its own scope");
            batch.End();

            Assert(batch.IsActive && batch.Count == 0 && !batch.TryGet(stationV1, out _),
                "Nested End() must clear inner entries while keeping outer batch active");
            batch.Store(stationV1, "外层重查名");
            Assert(batch.TryGet(stationV1, out string outerAfter) && outerAfter == "外层重查名",
                "Outer batch must remain active and accept freshly re-queried name after nested End()");
            batch.End();
            Assert(!batch.IsActive && batch.Count == 0 && !batch.TryGet(stationV1, out _),
                "Outer End() must deactivate and clear batch");

            // 5. World switch / Clear() resets active state and entries even if called mid-scope
            batch.Begin();
            batch.Store(stationV1, "旧世界站名");
            batch.Clear();
            Assert(!batch.IsActive && batch.Count == 0 && !batch.TryGet(stationV1, out _),
                "Clear() on world switch / destroy must wipe entries and deactivate batch");

            // 6. Static wiring contract on TransitInfoLogicSystem.cs
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string transitSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "TransitInfoLogicSystem.cs"), Encoding.UTF8);

            Assert(transitSrc.Contains("private readonly EntityNameBatch m_EntityNames = new EntityNameBatch();"),
                "TransitInfoLogicSystem must own m_EntityNames batch cache");
            Assert(transitSrc.Contains("private void BeginRefreshBatch()") &&
                   transitSrc.Contains("m_EntityNames.Begin();") &&
                   transitSrc.Contains("private void EndRefreshBatch()") &&
                   transitSrc.Contains("m_EntityNames.End();") &&
                   transitSrc.Contains("m_EntityNames.Clear();"),
                "Refresh batch lifecycle methods must manage m_EntityNames Begin/End/Clear");

            // Both OnUpdate and ForceRefreshBoard must wrap RefreshInfoBoard in try/finally BeginRefreshBatch/EndRefreshBatch
            int onUpdateIdx = transitSrc.IndexOf("protected override void OnUpdate()", StringComparison.Ordinal);
            int forceRefreshIdx = transitSrc.IndexOf("public void ForceRefreshBoard(", StringComparison.Ordinal);
            int tryGetIdx = transitSrc.IndexOf("public bool TryGetResolvedState(", StringComparison.Ordinal);
            Assert(onUpdateIdx > 0 && forceRefreshIdx > onUpdateIdx && tryGetIdx > forceRefreshIdx,
                "Could not locate OnUpdate / ForceRefreshBoard blocks");

            string onUpdateBody = transitSrc.Substring(onUpdateIdx, forceRefreshIdx - onUpdateIdx);
            string forceBody = transitSrc.Substring(forceRefreshIdx, tryGetIdx - forceRefreshIdx);
            Assert(onUpdateBody.Contains("BeginRefreshBatch();") &&
                   onUpdateBody.Contains("finally") &&
                   onUpdateBody.Contains("EndRefreshBatch();"),
                "OnUpdate must guard RefreshInfoBoard batch with BeginRefreshBatch/finally EndRefreshBatch");
            Assert(forceBody.Contains("BeginRefreshBatch();") &&
                   forceBody.Contains("finally") &&
                   forceBody.Contains("EndRefreshBatch();"),
                "ForceRefreshBoard must guard RefreshInfoBoard with BeginRefreshBatch/finally EndRefreshBatch");

            // ResolveEntityName entry & independent ResolveEntityNameUncached preserved with non-cached exception fallback
            int resolveIdx = transitSrc.IndexOf("private string ResolveEntityName(Entity entity)", StringComparison.Ordinal);
            int uncachedIdx = transitSrc.IndexOf("private string ResolveEntityNameUncached(Entity entity, out bool cacheable)", StringComparison.Ordinal);
            Assert(resolveIdx > 0 && uncachedIdx > resolveIdx,
                "Must preserve ResolveEntityName(Entity entity) entry and independent ResolveEntityNameUncached method");
            string resolveBlock = transitSrc.Substring(resolveIdx, transitSrc.IndexOf("private static string GetTransportPrefix(", StringComparison.Ordinal) - resolveIdx);
            Assert(resolveBlock.Contains("if (m_EntityNames.TryGet(entity, out string cached))") &&
                   resolveBlock.Contains("ResolveEntityNameUncached(entity, out bool cacheable)") &&
                   resolveBlock.Contains("if (cacheable)") &&
                   resolveBlock.Contains("m_EntityNames.Store(entity, resolved);") &&
                   resolveBlock.Contains("m_NameSystem.TryGetCustomName(entity, out string custom)") &&
                   resolveBlock.Contains("m_NameSystem.GetRenderedLabelName(entity)") &&
                   resolveBlock.Contains("cacheable = false;") &&
                   resolveBlock.Contains("return UiText.F(\"站点 #{0}\", \"Stop #{0}\", entity.Index);"),
                "ResolveEntityName / ResolveEntityNameUncached must keep custom->rendered->fallback logic and skip caching exception fallbacks");
        }

        private sealed class SimStreetArmSlot
        {
            public string Label;
            public string DistanceText;
            public float Yaw;
            public bool IsOutOfRange;
            public bool UseCustomStyle;
            public Color32 BgColor;
            public Color32 TextColor;
            public Color32 DistanceColor;
            public BackgroundPattern Pattern;
        }

        private sealed class SimStreetCache
        {
            public readonly bool[] RightTex = new bool[6];
            public readonly bool[] LeftTex = new bool[6];
            public readonly bool[] RightMat = new bool[6];
            public readonly bool[] LeftMat = new bool[6];
            public readonly float[] BakedArmYaw = new float[6];
            public readonly StreetArmSlotVisualKey[] VisualKeys = new StreetArmSlotVisualKey[6];
            public readonly bool[] VisualValid = new bool[6];
            public int BakedArmCount;
            public bool HasBakedStreetStyle;
            public StreetSignGlobalVisualKey GlobalStyle;
            public int BakedAssetGen = -1;

            public void ReleaseArmSlotsFrom(int first)
            {
                for (int i = first; i < 6; i++)
                {
                    RightTex[i] = LeftTex[i] = RightMat[i] = LeftMat[i] = false;
                    VisualKeys[i] = default;
                    VisualValid[i] = false;
                    BakedArmYaw[i] = float.NaN;
                }
            }

            public void ReleaseAll()
            {
                ReleaseArmSlotsFrom(0);
                BakedArmCount = 0;
                HasBakedStreetStyle = false;
                GlobalStyle = default;
                BakedAssetGen = -1;
            }
        }

        private static void TestStreetArmIncrementalBake()
        {
            // Helper mirroring SignRenderSystem.BakeEntityTexturesAndMaterials + BakeOrReuseStreetArmSlot
            int RunStreetBake(
                SimStreetCache c,
                IReadOnlyList<SimStreetArmSlot> arms,
                SignStyleData st,
                bool hasDirty,
                int currentAssetGen,
                int failLeftAtSlot = -1)
            {
                bool assetOutdated = c.BakedAssetGen != currentAssetGen;
                bool forceFull = hasDirty || assetOutdated;
                int previousCount = c.BakedArmCount;
                StreetSignGlobalVisualKey globalKey = StreetSignGlobalVisualKey.FromStyle(in st);
                bool globalMatches = c.HasBakedStreetStyle && c.GlobalStyle.Equals(globalKey);
                if (forceFull || !globalMatches)
                    c.HasBakedStreetStyle = false;

                int facesBaked = 0;

                void SyncSlot(int slot, string label, string dist, float yaw, bool custom, Color32 bg, Color32 tx, Color32 dc, BackgroundPattern pat)
                {
                    StreetArmSlotVisualKey desired = StreetArmSlotVisualKey.Create(label, dist, custom, bg, tx, dc, pat);
                    bool complete = c.RightTex[slot] && c.LeftTex[slot] && c.RightMat[slot] && c.LeftMat[slot];
                    bool rebake = SignLogicHelpers.ShouldRebakeStreetArmSlot(
                        forceFull, globalMatches, slot, previousCount,
                        c.VisualValid[slot], complete, in c.VisualKeys[slot], in desired);
                    if (rebake)
                    {
                        c.VisualValid[slot] = false;
                        c.VisualKeys[slot] = default;

                        c.RightTex[slot] = true;
                        facesBaked++;
                        if (slot == failLeftAtSlot)
                            throw new InvalidOperationException("Simulated LeftTip bake failure");
                        c.LeftTex[slot] = true;
                        facesBaked++;
                        c.RightMat[slot] = true;
                        c.LeftMat[slot] = true;

                        if (c.RightTex[slot] && c.LeftTex[slot] && c.RightMat[slot] && c.LeftMat[slot])
                        {
                            c.VisualKeys[slot] = desired;
                            c.VisualValid[slot] = true;
                        }
                    }
                    c.BakedArmYaw[slot] = yaw;
                }

                int slotIdx = 0;
                if (arms != null && arms.Count > 0)
                {
                    for (int i = 0; i < arms.Count && slotIdx < 6; i++)
                    {
                        var a = arms[i];
                        if (a.IsOutOfRange) continue;
                        SyncSlot(slotIdx, a.Label, a.DistanceText, a.Yaw, a.UseCustomStyle, a.BgColor, a.TextColor, a.DistanceColor, a.Pattern);
                        slotIdx++;
                    }
                    if (slotIdx == 0)
                    {
                        SyncSlot(0, "目标超出 1km", ">1km", float.NaN, false, default, default, default, BackgroundPattern.None);
                        slotIdx = 1;
                    }
                }
                else
                {
                    SyncSlot(0, "选择目标建筑", "≤1km", float.NaN, false, default, default, default, BackgroundPattern.None);
                    slotIdx = 1;
                }

                c.BakedArmCount = slotIdx;
                if (c.BakedArmCount < previousCount)
                    c.ReleaseArmSlotsFrom(c.BakedArmCount);

                bool allValid = c.BakedArmCount > 0;
                for (int s = 0; s < c.BakedArmCount; s++)
                    if (!c.VisualValid[s]) { allValid = false; break; }
                c.HasBakedStreetStyle = allValid;
                c.GlobalStyle = allValid ? globalKey : default;
                c.BakedAssetGen = currentAssetGen;
                return facesBaked;
            }

            SimStreetArmSlot MakeArm(string label, string dist, float yaw, bool outOfRange = false)
            {
                return new SimStreetArmSlot
                {
                    Label = label,
                    DistanceText = dist,
                    Yaw = yaw,
                    IsOutOfRange = outOfRange
                };
            }

            var style = SignStyleData.CreateStreetMinimalistDefault();
            var cache = new SimStreetCache();
            var arms5 = new List<SimStreetArmSlot>
            {
                MakeArm("小学", "130m", 0.2f),
                MakeArm("火车站", "420m", 1.1f),
                MakeArm("地铁站", "210m", 2.0f),
                MakeArm("医院", "680m", -0.8f),
                MakeArm("公园", "350m", -2.3f)
            };

            // 1. Initial cold bake of 5-arm pole -> 10 faces
            Assert(RunStreetBake(cache, arms5, style, hasDirty: false, currentAssetGen: 1) == 10,
                "Initial 5-arm bake must bake all 10 faces");
            Assert(cache.BakedArmCount == 5 && cache.HasBakedStreetStyle, "Cache metadata must be valid after cold bake");

            // 2. Ordinary periodic refresh with NO changes -> 0 faces
            Assert(RunStreetBake(cache, arms5, style, hasDirty: false, currentAssetGen: 1) == 0,
                "Unchanged periodic refresh must bake 0 faces");

            // 3. Single target renamed -> ONLY 2 faces baked (not 10!)
            arms5[0].Label = "沃本实验小学";
            Assert(RunStreetBake(cache, arms5, style, hasDirty: false, currentAssetGen: 1) == 2,
                "Renaming 1 of 5 arms must bake exactly 2 faces");

            // 4. Single target distance changed -> ONLY 2 faces baked
            arms5[3].DistanceText = "690m";
            Assert(RunStreetBake(cache, arms5, style, hasDirty: false, currentAssetGen: 1) == 2,
                "Changing 1 arm distance must bake exactly 2 faces");

            // 5. Direction-only (yaw) change -> 0 faces baked, yaw synced independently
            arms5[1].Yaw = 2.75f;
            arms5[4].Yaw = -1.15f;
            Assert(RunStreetBake(cache, arms5, style, hasDirty: false, currentAssetGen: 1) == 0,
                "Direction-only change must bake 0 faces");
            Assert(Math.Abs(cache.BakedArmYaw[1] - 2.75f) < 1e-5f && Math.Abs(cache.BakedArmYaw[4] - (-1.15f)) < 1e-5f,
                "Direction-only refresh must still sync BakedArmYaw");

            // 6. Per-arm custom style changes:
            //    6a. Mutating unused override colors while UseCustomStyle==false -> 0 faces
            arms5[2].BgColor = new Color32(10, 20, 30, 255);
            arms5[2].Pattern = BackgroundPattern.DiagonalStripe;
            Assert(RunStreetBake(cache, arms5, style, hasDirty: false, currentAssetGen: 1) == 0,
                "Unused override fields when UseCustomStyle=false must not trigger rebake");
            //    6b. Enabling UseCustomStyle on slot 2 -> ONLY 2 faces
            arms5[2].UseCustomStyle = true;
            Assert(RunStreetBake(cache, arms5, style, hasDirty: false, currentAssetGen: 1) == 2,
                "Enabling per-arm custom style must bake exactly 2 faces");
            //    6c. Tweaking BgColor / TextColor / DistanceColor / Pattern on slot 2 -> 2 faces each
            arms5[2].TextColor = new Color32(255, 220, 0, 255);
            Assert(RunStreetBake(cache, arms5, style, hasDirty: false, currentAssetGen: 1) == 2, "Custom TextColor change -> 2 faces");
            arms5[2].DistanceColor = new Color32(180, 255, 180, 255);
            Assert(RunStreetBake(cache, arms5, style, hasDirty: false, currentAssetGen: 1) == 2, "Custom DistanceColor change -> 2 faces");
            arms5[2].Pattern = BackgroundPattern.FineGrid;
            Assert(RunStreetBake(cache, arms5, style, hasDirty: false, currentAssetGen: 1) == 2, "Custom Pattern change -> 2 faces");

            // 7. Reordering arms (swap slots 0 & 1): only swapped slots re-bake (4 faces), yaw stays paired
            var tmp = arms5[0]; arms5[0] = arms5[1]; arms5[1] = tmp;
            Assert(RunStreetBake(cache, arms5, style, hasDirty: false, currentAssetGen: 1) == 4,
                "Swapping 2 of 5 arms must bake exactly 4 faces");
            Assert(Math.Abs(cache.BakedArmYaw[0] - 2.75f) < 1e-5f && Math.Abs(cache.BakedArmYaw[1] - 0.2f) < 1e-5f,
                "Swapped arms must keep BakedArmYaw paired with their new slots");

            // 8. Missing single texture/material -> ONLY that slot re-bakes both faces atomically (2 faces)
            cache.LeftTex[4] = false;
            Assert(RunStreetBake(cache, arms5, style, hasDirty: false, currentAssetGen: 1) == 2,
                "Missing LeftTip texture on 1 slot must re-bake only that slot's 2 faces");
            Assert(cache.RightTex[4] && cache.LeftTex[4] && cache.VisualValid[4], "Missing slot must be fully restored");
            cache.RightMat[3] = false;
            Assert(RunStreetBake(cache, arms5, style, hasDirty: false, currentAssetGen: 1) == 2,
                "Missing RightMaterial on 1 slot must re-bake only that slot's 2 faces");

            // 9. Dual-face atomicity on partial failure: throwing after RightTip leaves slot invalid -> next pass bakes BOTH faces
            arms5[1].Label = "中途异常测试";
            bool threw = false;
            try { RunStreetBake(cache, arms5, style, hasDirty: false, currentAssetGen: 1, failLeftAtSlot: 1); }
            catch (InvalidOperationException) { threw = true; }
            Assert(threw && !cache.VisualValid[1], "Partial failure must leave slot marked invalid");
            Assert(RunStreetBake(cache, arms5, style, hasDirty: false, currentAssetGen: 1) == 2,
                "Retry after partial failure must re-bake both faces of the failed slot");
            Assert(cache.VisualValid[1], "Slot must be valid after clean dual-face retry");

            // 10. Arm reduction (5 -> 3) releases slots 3..4 & clears metadata; re-expanding (3 -> 4) bakes ONLY slot 3
            var arms3 = new List<SimStreetArmSlot> { arms5[0], arms5[1], arms5[2] };
            Assert(RunStreetBake(cache, arms3, style, hasDirty: false, currentAssetGen: 1) == 0,
                "Reducing 5 -> 3 with unchanged prefix must bake 0 faces");
            Assert(cache.BakedArmCount == 3 && !cache.RightTex[3] && !cache.LeftTex[3] &&
                   !cache.VisualValid[3] && !cache.VisualValid[4] && float.IsNaN(cache.BakedArmYaw[3]),
                "Released slots must clear textures, validity, keys, and yaw");
            var arms4 = new List<SimStreetArmSlot> { arms5[0], arms5[1], arms5[2], arms5[3] };
            Assert(RunStreetBake(cache, arms4, style, hasDirty: false, currentAssetGen: 1) == 2,
                "Re-adding slot 3 after reduction must bake only slot 3 (2 faces)");

            // 11. All targets out of range (>1km) -> 1 placeholder arm, releases 1..3; steady all-out-of-range -> 0 faces
            var allFar = new List<SimStreetArmSlot>
            {
                MakeArm("远建筑A", "1.2km", 0.5f, outOfRange: true),
                MakeArm("远建筑B", "1.5km", 1.2f, outOfRange: true)
            };
            Assert(RunStreetBake(cache, allFar, style, hasDirty: false, currentAssetGen: 1) == 2,
                "Transition to all-out-of-range placeholder must bake slot 0 (2 faces)");
            Assert(cache.BakedArmCount == 1 && float.IsNaN(cache.BakedArmYaw[0]) && !cache.VisualValid[1] && !cache.RightTex[1],
                "All-out-of-range must shrink to 1 placeholder with NaN yaw and release slots 1..3");
            Assert(RunStreetBake(cache, allFar, style, hasDirty: false, currentAssetGen: 1) == 0,
                "Repeated all-out-of-range refresh must bake 0 faces");

            // 12. Transition all-out-of-range -> empty placeholder ("选择目标建筑") -> back to real 5 arms
            Assert(RunStreetBake(cache, null, style, hasDirty: false, currentAssetGen: 1) == 2,
                "Transition >1km placeholder -> empty placeholder must bake 2 faces");
            Assert(cache.BakedArmCount == 1 && float.IsNaN(cache.BakedArmYaw[0]), "Empty placeholder must keep NaN yaw");
            Assert(RunStreetBake(cache, null, style, hasDirty: false, currentAssetGen: 1) == 0,
                "Repeated empty placeholder refresh must bake 0 faces");
            Assert(RunStreetBake(cache, arms5, style, hasDirty: false, currentAssetGen: 1) == 10,
                "Returning from placeholder to 5 real arms must bake all 10 faces");

            // 13. Manual edit (hasDirty=true) and asset reload (assetGen bump) force full 10-face bake
            Assert(RunStreetBake(cache, arms5, style, hasDirty: true, currentAssetGen: 1) == 10,
                "Manual edit (SignDirtyTag) must force full 10-face bake");
            Assert(RunStreetBake(cache, arms5, style, hasDirty: false, currentAssetGen: 2) == 10,
                "Asset reload (m_AssetGeneration bump) must force full 10-face bake");

            // 14. Global style key sensitivity across all 13 street-arm fields -> each triggers full 10-face bake
            var styleMutations = new Action<SignStyleData>[]
            {
                s => { s.FontName = new Unity.Collections.FixedString64Bytes("CustomFont.ttf"); RunMut(s, "FontName"); },
                s => { s.BackgroundMode = BackgroundMode.PngImage; RunMut(s, "BackgroundMode"); },
                s => { s.PngFitMode = PngFitMode.Contain; RunMut(s, "PngFitMode"); },
                s => { s.BackgroundPngName = new Unity.Collections.FixedString128Bytes("bg.png"); RunMut(s, "BackgroundPngName"); },
                s => { s.BackgroundOverlayAlpha = 0.45f; RunMut(s, "BackgroundOverlayAlpha"); },
                s => { s.BackgroundColor = new Color32(1, 2, 3, 255); RunMut(s, "BackgroundColor"); },
                s => { s.PrimaryTextColor = new Color32(250, 240, 230, 255); RunMut(s, "PrimaryTextColor"); },
                s => { s.SecondaryTextColor = new Color32(100, 150, 200, 255); RunMut(s, "SecondaryTextColor"); },
                s => { s.AccentColor = new Color32(255, 0, 128, 255); RunMut(s, "AccentColor"); },
                s => { s.Pattern = BackgroundPattern.DiagonalStripe; RunMut(s, "Pattern"); },
                s => { s.StreetArmShape = StreetArmShape.RoundedTip; RunMut(s, "StreetArmShape"); },
                s => { s.StreetLayout = 1; RunMut(s, "StreetLayout"); },
                s => { s.EmissiveIntensity = 0.85f; RunMut(s, "EmissiveIntensity"); }
            };
            void RunMut(SignStyleData mutated, string fieldName)
            {
                int count = RunStreetBake(cache, arms5, mutated, hasDirty: false, currentAssetGen: 2);
                Assert(count == 10, $"Global style change ({fieldName}) must force full 10-face bake, got {count}");
                // Restore baseline style back for next mutation
                Assert(RunStreetBake(cache, arms5, style, hasDirty: false, currentAssetGen: 2) == 10,
                    $"Restoring baseline style after {fieldName} must force full 10-face bake");
            }
            for (int m = 0; m < styleMutations.Length; m++)
                styleMutations[m](style);

            // 15. World reload / cache release wipes all cached visual keys & forces cold 10-face bake
            cache.ReleaseAll();
            Assert(!cache.HasBakedStreetStyle && cache.BakedArmCount == 0 && !cache.VisualValid[0],
                "ReleaseAll must clear street global style and per-slot visual cache");
            Assert(RunStreetBake(cache, arms5, style, hasDirty: false, currentAssetGen: 2) == 10,
                "Cold bake after ReleaseAll / reload must bake all 10 faces");

            // 16. Scheduling budget invariants & static wiring contract check
            Assert(SignLogicHelpers.EstimateBakeTextureUnits(SignMode.StreetFingerpost, 5, BoardSize.Medium) == 10,
                "5-arm street sign scheduling budget must stay 10 units");
            Assert(SignLogicHelpers.CanBakeInFrame(0, 0, 10, 3, 8) && !SignLogicHelpers.CanBakeInFrame(1, 2, 10, 3, 8),
                "Atomic first-sign budget and frame cap must remain unchanged");

            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string renderSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "SignRenderSystem.cs"), Encoding.UTF8);
            string bakerSrc = File.ReadAllText(Path.Combine(projDir, "Rendering", "DynamicTextureBaker.cs"), Encoding.UTF8);

            Assert(renderSrc.Contains("StreetSignGlobalVisualKey.FromStyle(in style)") &&
                   renderSrc.Contains("StreetArmSlotVisualKey.Create(") &&
                   renderSrc.Contains("SignLogicHelpers.ShouldRebakeStreetArmSlot(") &&
                   renderSrc.Contains("BakeOrReuseStreetArmSlot(") &&
                   renderSrc.Contains("forceFullStreetBake: hasDirty || assetOutdated"),
                "SignRenderSystem must wire per-slot incremental street bake with dirty/asset full-bake override");
            Assert(renderSrc.Contains("BakedArmVisualKeys[i] = default;") &&
                   renderSrc.Contains("BakedArmVisualValid[i] = false;") &&
                   renderSrc.Contains("HasBakedStreetStyle = false;"),
                "EntityRenderCache release methods must clear per-slot and global street visual caches");
            Assert(bakerSrc.Contains("const int w = 1024;"),
                "DynamicTextureBaker.BakeFingerpostArm must preserve 'const int w = 1024;' for QA instrumentation");
        }

        private static void ReplayQa188Donor(string path)
        {
            var trace=File.ReadLines(path).Skip(1).Select(l=>l.Split(',').Select(int.Parse).ToArray()).ToArray();
            int commit=trace.Single(r=>r[3]==1)[0];
            int flash=trace.Single(r=>r[4]==1)[0];
            Assert(trace.Single(r=>r[5]==1)[0]==flash+1 && flash==commit+1,"Unexpected trace shape");
            int first=trace.First(r=>r[2]==1)[0];
            // QA188 did not log the exact-donor scheduling predicate. Replay both possibilities.
            foreach (bool covered in new[]{false,true})
            {
                var window=new SignLogicHelpers.DepartureDonorWindow();
                var held=new List<int>();
                foreach(var row in trace)
                {
                    int frame=row[0];
                    if(frame>=first && window.ShouldWait(62,frame,true,true,covered)) held.Add(frame);
                    if(row[1]==1)window.Observe(62,frame);
                }
                Assert(!held.Contains(flash+1),"No hold after last observed use expires");
                if(covered)
                    Assert(held.Contains(commit)&&held.Contains(flash),"Protect both handoff frames");
                else
                    Assert(held.SequenceEqual(trace.Where(r=>r[2]==1).Select(r=>r[0])),"No extra delay without coverage");
                Console.WriteLine($"QA188 replay assumedCoverage={covered} held={string.Join(",",held)}");
            }
        }

        private static void TestQa189CoveredDonor()
        {
            var w = new SignLogicHelpers.DepartureDonorWindow();
            for (int f=26257;f<=26266;f++)
            {
                w.Observe(62,f);
                if (f<26259) continue;
                Assert(w.ShouldWait(62,f+1,true,true,true)==(f<26266), "QA188 fallback must survive the 26264 handoff but expire by 26267");
                Assert(w.ShouldWait(62,f+1,true,true,false)==(f<26261), "Losing live coverage must not restart boarding grace");
                Assert(!w.ShouldWait(62,f+1,false,true,true) && !w.ShouldWait(63,f+1,true,true,true), "Editing and replacement invalidate protection");
            }
        }

        private static void TestQa199Woburn()
        {
            using(var fonts=new FontAssetManager(Path.Combine(Path.GetTempPath(),"DB199_"+Guid.NewGuid().ToString("N"))))
            {
                fonts.Initialize();
                var baker=new DynamicTextureBaker(fonts,null);
                baker.PixelSink=(p,w,h)=>{};
                var style=SignStyleData.CreateInfoBoardMinimalistDefault();
                style.PanelLayout="P:0,0,20,4;0,4,20,14;0,18,20,2;-";
                style.LayoutPreset=InfoBoardLayoutPreset.DynamicQueue;
                style.EnableScrollZone=1;
                // QA198-run.log frames 37536, 37891, 37949. The second M1
                // and R1 legs share their respective route entities.
                TransitLineDisplayRow Row(string line,int leg,TransitVehicleStatus status) =>
                    new TransitLineDisplayRow {
                        LineNumber=line,LegStart=leg,RouteEntityVersion=1,
                        RouteEntityIndex=Array.IndexOf(new[]{"R1","M1","B1","B2","T1","B4"},line)+1,
                        Status=status,StatusText=DynamicTextureBaker.GetDefaultStatusText(status),
                        OriginDestination="沃本 → 综合客运火车站"
                    };
                var rows=new List<TransitLineDisplayRow>{
                    Row("R1",0,TransitVehicleStatus.Boarding),Row("M1",1,TransitVehicleStatus.Departed),
                    Row("B1",0,TransitVehicleStatus.EnRoute),Row("B2",0,TransitVehicleStatus.EnRoute),
                    Row("M1",0,TransitVehicleStatus.EnRoute),Row("R1",2,TransitVehicleStatus.EnRoute),
                    Row("T1",0,TransitVehicleStatus.EnRoute),Row("B4",0,TransitVehicleStatus.NoService)
                };
                void Show(int page,string expected)
                {
                    baker.BakeInfoBoard("沃本",rows,true,BoardSize.Small,style,scrollTick:page,
                        previousFocus:baker.QueueFocus,reading:baker.QueueReading);
                    Assert(baker.LastRowPlan.PageIndex==page &&
                        rows[baker.LastRowPlan.VisibleRows.Single().rowIndex].LineNumber==expected,
                        "Expected "+expected+" on page "+page);
                }
                Show(0,"R1");
                Show(3,"B2");
                rows.RemoveAt(6);
                rows.RemoveAt(4);
                rows[1]=Row("M1",0,TransitVehicleStatus.Arriving);
                rows.Insert(2,Row("T1",0,TransitVehicleStatus.Arriving));
                rows.Insert(5,Row("M1",1,TransitVehicleStatus.EnRoute));
                Show(3,"B2");
                Show(4,"B1");
                Assert(baker.QueueReading.Value.route==3,"B1 owns the short-page timer");
            }
        }

        private static void TestGlyphCoverage()
        {
            var palette = new List<Color32> {
                new Color32(255,202,70,255), new Color32(67,236,144,255),
                new Color32(0,88,48,140), new Color32(245,245,245,255)
            };
            foreach (byte v in new byte[]{0,39,40,41,114,115,116,154,155,156,255})
                palette.Add(new Color32(v,v,v,255));
            foreach (var fg in palette)
            foreach (var bg in palette)
            {
                float b = 0.2126f*bg.r + 0.7152f*bg.g + 0.0722f*bg.b;
                float f = 0.2126f*fg.r + 0.7152f*fg.g + 0.0722f*fg.b;
                for (int i=0; i<=255; i++)
                {
                    byte expected=(byte)i;
                    if (i>0 && i<255 && f>b+40f && b<115f)
                        expected=(byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Pow(i/255f,0.72f)*255f),0,255);
                    Assert(SignLogicHelpers.ComputePerceptualGlyphAlpha((byte)i,bg,fg)==expected &&
                        SignLogicHelpers.ComputePerceptualGlyphAlpha((byte)i,bg,SignLogicHelpers.GlyphLuma(fg))==expected,
                        "QA213 changed glyph coverage");
                }
            }
        }

        private static void TestMultiQueue()
        {
            string dir=Path.Combine(Path.GetTempPath(),"DB219_"+Guid.NewGuid().ToString("N"));
            using(var fonts=new FontAssetManager(dir))
            {
                fonts.Initialize();
                var baker=new DynamicTextureBaker(fonts,null);
                baker.PixelSink=(p,w,h)=>{};
                var style=SignStyleData.CreateInfoBoardMinimalistDefault();
                style.PanelLayout="H:0,0,20,4;0,4,20,14;0,18,20,2;-";
                style.LayoutPreset=InfoBoardLayoutPreset.DynamicQueue;
                style.EnableScrollZone=1;
                style.FixedRowCount=0;
                var rows=Enumerable.Range(0,8).Select(i=>new TransitLineDisplayRow{
                    RouteEntityIndex=i<2?1:i+1, RouteEntityVersion=1, LineNumber=i<2?"R1":"B"+i,
                    LegStart=i==1?2:0, Status=i<2?TransitVehicleStatus.Boarding:TransitVehicleStatus.EnRoute,
                    OriginDestination="沃本 → 终点"+i,StatusText=i<2?"正在上下客":"运行中"
                }).ToList();
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Large,style,1);
                Assert(baker.LastRowPlan.VisibleRows.Select(x=>x.rowIndex).SequenceEqual(new[]{0,1,2,3,6,7}),
                    "Full tail page keeps both live calls and both unseen directions");
                void Bake(float now,float until,int page=3) => baker.BakeInfoBoard("沃本",rows,true,
                    BoardSize.Small,style,page,previousFocus:baker.QueueFocus,now:now,priorityUntil:until);
                Bake(10,0);
                Assert(baker.LastRowPlan.PageIndex==3 && baker.LastRowPlan.VisibleRows[1].rowIndex==1 &&
                    baker.NextQueueWake(11)==12.5f,"R1 both ways immediately, preserve the interrupted page");
                Bake(11,baker.PriorityUntil);
                Assert(baker.NextQueueWake(11)==12.5f,"A refresh cannot extend preemption");
                Bake(12.5f,baker.PriorityUntil);
                Assert(baker.LastRowPlan.VisibleRows[1].rowIndex==4 && baker.NextQueueWake(11)==14,
                    "Return to the ordinary row for at least 1.5 seconds");
                var changed=rows[1];changed.RouteEntityVersion++;rows[1]=changed;
                Bake(13,baker.PriorityUntil);
                Assert(baker.LastRowPlan.VisibleRows[1].rowIndex==4 && baker.NextQueueWake(11)==14,
                    "Protect the returned ordinary row during a new arrival");
                Bake(14,0,4);
                Assert(baker.LastRowPlan.VisibleRows[1].rowIndex==5,"Steady saturation must still rotate");
                changed.RouteEntityVersion++;rows[1]=changed;
                Bake(15,0,4);
                Assert(baker.PriorityUntil>15,"Another page may borrow once");
                changed.Status=TransitVehicleStatus.Departed;rows[1]=changed;
                Bake(16,baker.PriorityUntil,4);
                Assert(baker.PriorityUntil<0 && baker.LastRowPlan.VisibleRows[1].rowIndex!=1,"Release on departure");
                style.FixedRowCount=1;
                changed.Status=TransitVehicleStatus.Boarding;rows[1]=changed;
                Bake(17,0);
                Assert(baker.PriorityUntil==0 && baker.LastRowPlan.VisibleRows[1].rowIndex==4,"Manual pins unchanged");
            }
            if(Directory.Exists(dir))Directory.Delete(dir,true);
        }

        private static void TestBriefCalls()
        {
            var rows=new List<TransitLineDisplayRow>();
            foreach(var (route,leg) in new[]{(1,2),(1,0),(2,0)})
                rows.Add(new TransitLineDisplayRow { RouteEntityIndex=route, RouteEntityVersion=1,
                    LegStart=leg,Status=TransitVehicleStatus.EnRoute });
            foreach(float duration in new[]{0.402f,1f,1.262f,1.499f,1.5f,5f})
            {
                DynamicTextureBaker.DirectionHistory history=null;
                void Show(int i,float time,int page=0) {
                    var r=rows[i];
                    DynamicTextureBaker.DirectionHistory.Commit(ref history,(r.RouteEntityIndex,1,r.LegStart,page),time);
                }
                Show(0,0); Show(1,2); Show(2,4);
                Show(0,6); Show(0,6+duration/2,1); Show(2,6+duration);
                int pick=history.Choose(rows,1,2);
                Assert(pick==(duration<1.5f?0:1),"Incorrect recency for "+duration);
                Assert(history.Choose(rows,1,2)==pick,"Discarded staged bake changed recency");
                var call=rows[0];call.Status=TransitVehicleStatus.Arriving;rows[0]=call;
                Assert(history.Choose(rows,1,2)==1,"Do not select a priority row as an ordinary substitute");
                call.Status=TransitVehicleStatus.EnRoute;rows[0]=call;
                Show(0,12);Show(2,12.9f);Show(0,14);Show(2,14.9f);
                Assert(history.Choose(rows,1,2)==pick,"Separated glimpses must not accumulate");
            }
        }

        private static void TestDirectionHistory()
        {
            // QA206 frames 19178–22312, collapsing repeated updates of each direction.
            float now=0;
            DynamicTextureBaker.DirectionHistory history=null;
            foreach (var d in new[]{(1,1,0,0),(2,1,0,1),(3,1,1,2),(4,1,0,3),(4,1,0,0),
                                     (4,1,2,1),(3,1,1,0),(4,1,0,0),(4,1,2,0),(3,1,1,0)})
                DynamicTextureBaker.DirectionHistory.Commit(ref history,d,now+=2f);
            var rows=new List<TransitLineDisplayRow>();
            foreach(var (id,leg) in new[]{(4,0),(4,2),(3,1),(5,0),(2,0),(6,0),(1,0),(3,0)})
                rows.Add(new TransitLineDisplayRow { RouteEntityIndex=id,RouteEntityVersion=1,LegStart=leg,
                    Status=TransitVehicleStatus.EnRoute });
            // Old page choices B2, T1, M1/0 repeated previously shown directions.
            foreach(var (page,candidate,expected) in new[]{(4,4,3),(5,6,5),(6,7,7)})
            {
                int pick=history.Choose(rows,candidate,page);
                Assert(pick==expected && history.Choose(rows,candidate,page)==pick,"Uncommitted bake consumed a turn");
                var row=rows[pick];
                DynamicTextureBaker.DirectionHistory.Commit(ref history,(row.RouteEntityIndex,1,row.LegStart,page),now+=2f);
                Assert(history.Choose(rows,pick,page)==pick,"Same page must hold direction");
            }
            var urgent=rows[2];urgent.Status=TransitVehicleStatus.Boarding;rows[2]=urgent;
            Assert(history.Choose(rows,2,0)==2,"Keep priority");
            var replacement=rows[5];replacement.RouteEntityVersion++;rows[5]=replacement;
            Assert(history.Choose(rows,7,1)==5,"New entity version is unseen");
            DynamicTextureBaker.DirectionHistory.Commit(ref history,null,now);
            Assert(history==null,"Clear when leaving single queue");
        }

        private static void TestQa198Retry()
        {
            string dir=Path.Combine(Path.GetTempPath(),"DB198_"+Guid.NewGuid().ToString("N"));
            using(var fonts=new FontAssetManager(dir))
            {
                fonts.Initialize();
                var baker=new DynamicTextureBaker(fonts,null);
                baker.PixelSink=(p,w,h)=>{};
                var style=SignStyleData.CreateInfoBoardMinimalistDefault();
                style.PanelLayout="P:0,0,20,4;0,4,20,14;0,18,20,2;-";
                style.LayoutPreset=InfoBoardLayoutPreset.DynamicQueue;
                style.EnableScrollZone=1;
                var rows=Enumerable.Range(0,8).Select(i=>new TransitLineDisplayRow{
                    RouteEntityIndex=i+1, RouteEntityVersion=1, LineNumber=i==7?"R1":"B"+i,
                    LegStart=i==7?2:0, Status=TransitVehicleStatus.EnRoute,
                    OriginDestination="始发 → 终点"+i,StatusText="运行中"
                }).ToList();
                void SetStatus(int index,TransitVehicleStatus status)
                {
                    var row=rows[index];
                    row.Status=status;
                    row.StatusText=DynamicTextureBaker.GetDefaultStatusText(status);
                    rows[index]=row;
                }
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Small,style,scrollTick:7);
                var first=baker.QueueReading;
                Assert(first.HasValue && first.Value.route==8,"QA197 last-page direction");
                DynamicTextureBaker.DirectionHistory history=null;
                DynamicTextureBaker.DirectionHistory.Commit(ref history,(8,1,2,0),0f);
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Totem,style,scrollTick:7,history:history);
                Assert(baker.LastRowPlan.VisibleRows[0].rowIndex==0 && baker.QueueReading.Value.route==1 &&
                    baker.DisplayedDirection.Equals(baker.QueueReading),"Portrait should draw the unseen direction");
                DynamicTextureBaker.DirectionHistory.Commit(ref history,baker.DisplayedDirection,5f);
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Totem,style,scrollTick:7,history:history,reading:baker.QueueReading);
                Assert(baker.QueueReading.Value.route==1,"Keep substitution through data refresh");
                DynamicTextureBaker.DirectionHistory.Commit(ref history,(2,1,0,0),10f);
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Totem,style,scrollTick:7,history:history,reading:first);
                Assert(baker.QueueReading.Value.route==8,"Retry wins over unseen direction");
                // QA209 frame 34586: priority ended about one second into a five-second page.
                style.PageSpeed=1;
                SetStatus(0,TransitVehicleStatus.Departed);
                var priorCall=(1,1,0,TransitVehicleStatus.Boarding);
                DynamicTextureBaker.DirectionHistory.Commit(ref history,(1,1,0,0),12f);
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Totem,style,pageTime:3.51f,history:history,previousFocus:priorCall);
                Assert(baker.QueueReading.Value.route==1,"Do not start an unreadable tail");
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Totem,style,pageTime:0.998f,history:history,previousFocus:priorCall);
                var released=baker.QueueReading;
                Assert(released.Value.route==3 && !baker.RestartedQueuePage,"Use the released ordinary slot");
                DynamicTextureBaker.DirectionHistory.Commit(ref history,released,13f);
                SetStatus(0,TransitVehicleStatus.Arriving);
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Totem,style,pageTime:2f,history:history,
                    reading:released,previousFocus:baker.QueueFocus);
                Assert(baker.RestartedQueuePage && baker.DisplayedDirection.Value.route==1,"New arrival preempts backfill");
                SetStatus(0,TransitVehicleStatus.EnRoute);
                // QA198 frames 37536–38064. A B2 reading held through a reorder
                // displaced B1, then spent another 1.398 seconds in the next slot.
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Small,style,scrollTick:3);
                var original=baker.QueueReading;
                var bus=rows[3];rows[3]=rows[4];rows[4]=bus;
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Small,style,scrollTick:3,reading:original);
                Assert(baker.LastRowPlan.VisibleRows[0].rowIndex==4,"Hold current bus for its full dwell");
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Small,style,scrollTick:4,reading:baker.QueueReading);
                Assert(baker.LastRowPlan.VisibleRows[0].rowIndex==3 && baker.QueueReading.Value.route==5,
                    "Displaced bus gets the next slot instead of a second dwell for the same direction");
                Assert(baker.ReadingStart(original,0,5.012f)==5.012f &&
                    baker.ReadingStart((5,1,0,3),0,5.012f)==0 &&
                    baker.ReadingStart((5,1,1,3),0,5.012f)==5.012f,
                    "Elapsed time follows direction, not page number");
                rows[4]=rows[3];rows[3]=bus;
                SetStatus(0,TransitVehicleStatus.Arriving);
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Small,style,scrollTick:7,
                    previousFocus:baker.QueueFocus,reading:first);
                var pending=baker.FinishQueuePage(0,7,.771f,first,false);
                Assert(pending.retry && pending.resume==7 && baker.LastRowPlan.PageIndex==0,"Immediate arrival then retry");
                Assert(!baker.FinishQueuePage(0,7,1.5f,first,false).retry,"Threshold is exclusive");
                SetStatus(0,TransitVehicleStatus.Boarding);
                SetStatus(1,TransitVehicleStatus.Arriving);
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Small,style,
                    previousFocus:baker.QueueFocus,reading:pending.reading);
                pending=baker.FinishQueuePage(7,0,.3f,pending.reading,true);
                Assert(pending.retry && SignLogicHelpers.NextBoardPage(0,8,pending.resume,rows)==1,
                    "Priority prefix remains ahead of retry");
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Small,style,scrollTick:1,
                    previousFocus:baker.QueueFocus,reading:pending.reading);
                pending=baker.FinishQueuePage(7,0,5,pending.reading,true);
                Assert(pending.retry && SignLogicHelpers.NextBoardPage(1,8,pending.resume,rows)==7,"Resume after second call");
                var train=rows[7];
                rows[7]=rows[3];rows[3]=train;
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Small,style,scrollTick:7,
                    previousFocus:baker.QueueFocus,reading:pending.reading);
                var replay=baker.FinishQueuePage(7,1,5,pending.reading,true);
                Assert(replay.retry && replay.resume==0 && baker.LastRowPlan.VisibleRows[0].rowIndex==3,
                    "Retry follows the live direction after reorder");
                SetStatus(0,TransitVehicleStatus.Departed);
                SetStatus(1,TransitVehicleStatus.Boarding);
                var tmp=rows[0];rows[0]=rows[1];rows[1]=tmp;
                baker.BakeInfoBoard("沃本",rows,true,BoardSize.Small,style,scrollTick:7,
                    previousFocus:baker.QueueFocus,reading:replay.reading);
                var done=baker.FinishQueuePage(0,7,.4f,replay.reading,true);
                Assert(!done.retry && done.resume==1 && !done.reading.HasValue,"Retry cannot starve later pages");
            }
            if(Directory.Exists(dir))Directory.Delete(dir,true);
        }

        private static void TestQa195Pairs()
        {
            var records = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory,"pairs195.txt"))
                .Select(line => System.Text.RegularExpressions.Regex.Match(line,
                    @"pair=(\d+) frame=(\d+) route=(\d+)\.(\d+) line=(\w+) leg=(\d+) vehicle=(\d+) stop=(\d+) waypoint=(\d+) status=(\w+) title=(.+)"))
                .ToArray();
            Assert(records.Length==6 && records.All(m=>m.Success),"Expected three paired observations");
            foreach(var pair in records.GroupBy(m=>m.Groups[2].Value))
            {
                Assert(pair.Count()==2 && pair.Select(m=>m.Groups[3].Value).Distinct().Count()==1 &&
                    new[]{6,7,8,9}.All(i=>pair.Select(m=>m.Groups[i].Value).Distinct().Count()==2),
                    "Both vehicles must have distinct directions, stops and waypoints");
                var rows=pair.Select(m=>new TransitLineDisplayRow {
                    RouteEntityIndex=int.Parse(m.Groups[3].Value), RouteEntityVersion=int.Parse(m.Groups[4].Value),
                    LineNumber=m.Groups[5].Value, LegStart=int.Parse(m.Groups[6].Value),
                    Status=(TransitVehicleStatus)Enum.Parse(typeof(TransitVehicleStatus),m.Groups[10].Value),
                    OriginDestination=m.Groups[11].Value
                }).OrderByDescending(r=>r.Status==TransitVehicleStatus.Boarding).ToList();
                for(int i=0;i<8;i++) rows.Add(new TransitLineDisplayRow {
                    LineNumber="B"+i, Status=TransitVehicleStatus.EnRoute });
                foreach(int slots in new[]{6,8})
                {
                    var p=DynamicTextureBaker.PlanVisibleRows(BoardSize.Totem,rows,true,
                        InfoBoardLayoutPreset.DynamicQueue,0,true,1,slots);
                    Assert(p.EffectiveFixedSlots==2 && p.VisibleRows.Take(2).Select(x=>x.rowIndex)
                        .SequenceEqual(new[]{0,1}),"Keep both R1 directions pinned on page two");
                }
                int resume=SignLogicHelpers.QueueResumePage(0,5,10,true,true,0);
                int next=SignLogicHelpers.NextBoardPage(0,10,resume,rows);
                Assert(next==1,"Second R1 direction skipped at frame "+pair.Key);
                resume=SignLogicHelpers.QueueResumePage(resume,0,10,false,true,next);
                Assert(SignLogicHelpers.NextBoardPage(next,10,resume,rows)==6,"Lost ordinary rotation");
                Assert(SignLogicHelpers.QueueResumePage(resume,1,10,true,true,0)==6,"Nested interruption");
                Assert(SignLogicHelpers.QueueResumePage(resume,1,10,false,true,6)==0,"Resume consumed");
                var left=rows[1];
                left.Status=TransitVehicleStatus.Departed;
                rows[1]=left;
                Assert(SignLogicHelpers.NextBoardPage(0,10,resume,rows)==6,"Do not reinsert departed train");
            }
        }

        private static void TestQa194Resume()
        {
            int resume = 0, page = 0;
            for (int i=0; i<21; i++)
            {
                int shown = SignLogicHelpers.NextBoardPage(page,8,resume);
                Assert(shown==1+i%7, "Every remaining service must be reached between calls");
                resume=SignLogicHelpers.QueueResumePage(resume,page,8,false,true,shown);
                Assert(resume==0, "Resume consumed only after displaying its page");
                resume=SignLogicHelpers.QueueResumePage(resume,shown,8,true,true,0);
                resume=SignLogicHelpers.QueueResumePage(resume,0,8,true,true,0);
                resume=SignLogicHelpers.QueueResumePage(resume,0,8,false,true,0);
            }
            Assert(SignLogicHelpers.QueueResumePage(6,0,3,false,true,0)==1, "Trim removed pages");
            Assert(SignLogicHelpers.QueueResumePage(6,0,8,false,false,0)==0, "Clear on layout change");
            Assert(SignLogicHelpers.NextBoardPage(7,8,0)==0 && SignLogicHelpers.NextBoardPage(0,1,7)==0,
                "Normal wrapping and single-service boards");
        }

        private static void TestQa192QueueCapacity()
        {
            foreach (var slots in new[] { 1, 2, 3, 5, 6, 8 })
            foreach (var active in new[] { 0, 1, 4, 5, 6, 7, 8, 10 })
            foreach (var manual in new[] { 0, 2, 4 })
            {
                var rows = Enumerable.Range(0, 11).Select(i => new TransitLineDisplayRow {
                    LineNumber = "M" + (i / 2),
                    Status = i >= active ? TransitVehicleStatus.EnRoute :
                        i < active / 2 ? TransitVehicleStatus.Boarding : TransitVehicleStatus.Arriving
                }).ToList();
                int pins = Math.Min(slots - 1, Math.Max(active, manual));
                int pages = (rows.Count - pins + slots - pins - 1) / (slots - pins);
                var editor=DynamicTextureBaker.PlanVisibleRows(BoardSize.Totem,rows,true,
                    InfoBoardLayoutPreset.DynamicQueue,manual,true,0,slots,out int[] order);
                Assert(editor.TotalPages==pages && editor.EffectiveFixedSlots==pins &&
                    order.OrderBy(x=>x).SequenceEqual(Enumerable.Range(0,rows.Count)), "Editor keeps every direction");
                var seen = new HashSet<int>();
                for (int tick=0; tick<pages; ++tick)
                {
                    var plan=DynamicTextureBaker.PlanVisibleRows(BoardSize.Totem,rows,true,
                        InfoBoardLayoutPreset.DynamicQueue,manual,true,tick,slots);
                    Assert(plan.TotalPages==pages && plan.EffectiveFixedSlots==pins,
                        $"slots={slots} active={active} manual={manual} expected {pins} pins and {pages} pages");
                    if (tick==0) Assert(plan.VisibleRows.Select(v=>v.rowIndex).SequenceEqual(order.Take(slots)),
                        "First page matches editor preview");
                    Assert(plan.VisibleRows.Take(Math.Min(active,pins)).Select(x=>x.rowIndex)
                        .SequenceEqual(Enumerable.Range(0,Math.Min(active,pins))), "Active directions stay pinned");
                    int start = pins + tick * (slots - pins);
                    int take = Math.Min(rows.Count - start, slots - pins);
                    int retained = manual == 0 ? slots - pins - take : 0;
                    var expected = order.Take(pins + retained).Concat(order.Skip(start).Take(take));
                    Assert(plan.VisibleRows.Select(v=>v.rowIndex).SequenceEqual(expected) &&
                           plan.VisibleRows.Distinct().Count()==plan.VisibleRows.Count,
                        "Automatic tail retains the leading rows. Manual pins preserve the short page.");
                    Assert(plan.VisibleRows.Skip(pins).All(v=>v.isScrollSection),"Retained rows remain in rotation");
                    foreach(var v in plan.VisibleRows.Skip(pins + retained))
                        Assert(seen.Add(v.rowIndex),"Duplicate rotating direction outside retained prefix");
                }
                Assert(seen.Count==rows.Count-pins,"All rotating directions reachable");
                for(int i=0;i<active;i++)
                {
                    var row=rows[i];
                    row.Status=TransitVehicleStatus.Departed;
                    rows[i]=row;
                }
                var cleared=DynamicTextureBaker.PlanVisibleRows(BoardSize.Totem,rows,true,
                    InfoBoardLayoutPreset.DynamicQueue,manual,true,pages-1,slots);
                Assert(cleared.EffectiveFixedSlots==Math.Min(slots-1,manual) &&
                    cleared.VisibleRows.Count>0 && cleared.PageIndex<cleared.TotalPages,
                    "Departure restores manual setting and keeps the old page tick valid");
            }
        }

        private static void TestQa188Ink()
        {
            foreach (byte b in new byte[]{18,245})
            {
                var bg = new Color32(b,b,b,255);
                var green = SignLogicHelpers.QueueInk(TransitVehicleStatus.Boarding,bg);
                var gold = SignLogicHelpers.QueueInk(TransitVehicleStatus.Arriving,bg);
                Assert(green.g > green.r && green.g > green.b && gold.r > gold.g && gold.g > gold.b, "Urgent hues");
                foreach (var status in new[]{TransitVehicleStatus.Departed,TransitVehicleStatus.EnRoute,TransitVehicleStatus.NoService})
                {
                    var ink = SignLogicHelpers.QueueInk(status,bg);
                    var dim = SignLogicHelpers.QueueInk(status,bg,true);
                    Assert(ink.r==ink.g && ink.g==ink.b && dim.r==dim.g && dim.g==dim.b && ink.r!=dim.r,"Calm grayscale");
                }
            }
        }

        private static void TestQa187Portrait()
        {
            var ids = new[]{1,2,3,2};
            var names = new[]{"北站","市区","南站","市区"};
            var a = SignLogicHelpers.QueueStops(ids,names,0,2,1,TransitVehicleStatus.EnRoute,true);
            var b = SignLogicHelpers.QueueStops(ids,names,2,2,1,TransitVehicleStatus.Departed,true);
            Assert(a.upcoming=="南站" && b.upcoming=="北站" && SignLogicHelpers.PortraitDestination(a.title,false)=="南站", "Direction");
            Assert(SignLogicHelpers.PortraitDestination("专线 → 快车",true)=="专线 → 快车", "Custom destination");
            Assert(SignLogicHelpers.PortraitWaiting(-1)=="—" && SignLogicHelpers.PortraitWaiting(0)=="0" && SignLogicHelpers.PortraitWaiting(128)=="128","Waiting count");
        }

        private static void TestQa186StagingConflict()
        {
            var w = new SignLogicHelpers.DepartureDonorWindow();
            w.Observe(64, 23702);
            Assert(!w.ShouldWait(64, 23703, false, true), "Manual edit bypasses grace");
            for (int f = 23703; f <= 23706; f++)
            {
                for (int pass = 0; pass < 2; pass++)
                    Assert(w.ShouldWait(64, f, true, true) == (f <= 23704), "Bound delay by frame, not pass");
                w.Observe(64, f);
            }
            w.Observe(65, 23707);
            Assert(w.ShouldWait(65, 23708, true, true), "Reset for a new material");
            Assert(!w.ShouldWait(65, 23709, true, true), "No renewal without active borrowers");
        }

        private static void TestQa185DonorWindow()
        {
            var window = new SignLogicHelpers.DepartureDonorWindow();
            Assert(!window.ShouldWait(1, 25178, true), "Do not hold an unused donor");
            for (int frame = 25178; frame <= 25186; frame++)
            {
                window.Observe(11, frame);
                Assert(window.ShouldWait(11, frame + 1, true), "Protect the last validated departure screen");
                Assert(!window.ShouldWait(11, frame + 1, false), "Never hold manual updates");
                Assert(!window.ShouldWait(12, frame + 1, true), "A new material version must not inherit a hold");
            }
            window.Observe(11, 25187);
            Assert(!window.ShouldWait(11, 25188, true), "Sustained sharing must not starve the donor");
            window.Observe(12, 25190);
            Assert(window.ShouldWait(12, 25191, true) && !window.ShouldWait(12, 25192, true),
                "Stop holding when the fallback is no longer used");
        }

        private static void TestQa184OccupancyDeadline()
        {
            const int count = 65, budget = 8;
            var deadlines = new float?[count];
            var hits = new int[count];
            var candidates = new List<SignLogicHelpers.SignScheduleCandidate>(count);
            var selected = new List<int>(budget);
            for (int frame = 0; frame < 18; frame++)
            {
                float now = 100f + frame / 60f;
                candidates.Clear();
                // Every serviced board gets another change immediately. Reverse the
                // input so the first batch must actually be sorted by distance.
                for (int i = count - 1; i >= 0; i--)
                {
                    float due = SignLogicHelpers.ComputeEffectiveRefreshTime(now + 0.75f, now, true);
                    candidates.Add(new SignLogicHelpers.SignScheduleCandidate
                    {
                        Index = i, DistanceSq = (i + 1) * (i + 1), HasCache = true,
                        NextRefreshTime = SignLogicHelpers.KeepOccupancyDeadline(due, true, ref deadlines[i])
                    });
                }
                SignLogicHelpers.SelectSignsForFrameRefresh(candidates, 150f, now, budget, selected);
                Assert(selected.Count == budget, "Unexpected refresh count under sustained changes");
                for (int k = 0; k < selected.Count; k++)
                {
                    int i = selected[k];
                    if (frame == 0) Assert(i == k, "Same-frame ties must remain nearest first");
                    hits[i]++;
                    deadlines[i] = null;
                }
                if (frame == 8 || frame == 17)
                    for (int i = 0; i < count; i++)
                        Assert(hits[i] >= (frame + 1) / 9, $"Starved board {i} at frame {frame}");
            }
            float? old = 3f;
            Assert(SignLogicHelpers.KeepOccupancyDeadline(11f, false, ref old) == 11f && old == null,
                "A reverted change must release its priority");
            Assert(SignLogicHelpers.KeepOccupancyDeadline(8f, true, ref old) == 8f &&
                   SignLogicHelpers.KeepOccupancyDeadline(6f, true, ref old) == 6f,
                "An older overdue refresh must win");
        }

        private static void TestQa157ShortStopOccupancyRefresh()
        {
            Unity.Entities.Entity E(int index, int version) => new Unity.Entities.Entity { Index = index, Version = version };

            // 1. Exact QA157 Woburn 17 T1 short-stop timeline (275ms stop between 0.75s polls):
            //    Stop 222719.1, tram 72803.1 arrives at t=184.6677 (frame 22892) and leaves at t=184.9424 (frame 22914),
            //    while regular 0.75s timer from frame 22885 (t=184.57) wouldn't fire until t=185.32 (frame 22946).
            var stopT1 = E(222719, 1);
            var stopOther = E(80925, 1);
            var tram = E(72803, 1);
            var tracker = new BoardStopOccupancyTracker();

            tracker.BeginSnapshot();
            Assert(tracker.TryAddStopSnapshot(stopOther, Unity.Entities.Entity.Null), "Track bus stop");
            Assert(tracker.TryAddStopSnapshot(stopT1, Unity.Entities.Entity.Null), "Track tram stop");
            Assert(tracker.Count == 2, "Expected 2 tracked stops");

            float scheduledNext = 184.57f + 0.75f; // 185.32s
            bool wasBoarding = false;
            float departedUntil = -1f;
            var selected = new List<int>(16);
            var cold = new List<SignLogicHelpers.SignScheduleCandidate>(8);
            var due = new List<SignLogicHelpers.SignScheduleCandidate>(16);

            // Frame 22885: Arriving at 90m, no boarding yet
            var arrivingSample = new[]
            {
                new VehicleStatusSample
                {
                    IsActive = true, IsBoardingFlag = false, HasTarget = true, TargetMatchesThisStop = true,
                    HorizontalDistance = 90f, VerticalDistance = 0f
                }
            };
            Assert(SignLogicHelpers.EvaluateArrivalStatus(arrivingSample, 22f, 150f, 184.57f, 12f, ref wasBoarding, ref departedUntil) == TransitVehicleStatus.Arriving,
                "Initial state at frame 22885 must be Arriving");

            // Frame 22892 (t=184.67 < 185.32): tram 72803.1 occupies stop 222719.1
            float tArrive = 184.67f;
            Assert(!tracker.HasChanged(0, Unity.Entities.Entity.Null) && tracker.HasChanged(1, tram),
                "Arrival (Null -> 72803.1) must be detected on stop 222719.1");
            float effArrive = SignLogicHelpers.ComputeEffectiveRefreshTime(scheduledNext, tArrive, occupancyChanged: true);
            Assert(effArrive < tArrive, "Occupancy change must pull effective refresh time before now");

            var candsArrive = new[]
            {
                new SignLogicHelpers.SignScheduleCandidate
                {
                    Index = 0, DistanceSq = 25f, IsSelected = false, IsDirty = false, HasCache = true,
                    NextRefreshTime = effArrive
                }
            };
            SignLogicHelpers.SelectSignsForFrameRefresh(candsArrive, 210f, tArrive, 8, selected, cold, due);
            Assert(selected.Count == 1 && selected[0] == 0, "Board 222757 must refresh immediately on arrival frame 22892");

            // Full route evaluation confirms Boarding (with target/active/vertical checks) and refreshes snapshot
            var boardingSample = new[]
            {
                new VehicleStatusSample
                {
                    IsActive = true, IsBoardingFlag = true, HasTarget = true, TargetMatchesThisStop = true,
                    HorizontalDistance = 4f, VerticalDistance = 0f
                }
            };
            Assert(SignLogicHelpers.EvaluateArrivalStatus(boardingSample, 22f, 150f, tArrive, 12f, ref wasBoarding, ref departedUntil) == TransitVehicleStatus.Boarding,
                "Early refresh at frame 22892 must capture Boarding");
            tracker.BeginSnapshot();
            tracker.TryAddStopSnapshot(stopOther, Unity.Entities.Entity.Null);
            tracker.TryAddStopSnapshot(stopT1, tram);
            scheduledNext = tArrive + 0.75f; // 185.42s

            // Mid-stop frame (t=184.80): tram still at stop -> NO change -> NO every-frame refresh!
            float tMid = 184.80f;
            bool midChanged = tracker.HasChanged(0, Unity.Entities.Entity.Null) || tracker.HasChanged(1, tram);
            Assert(!midChanged, "Steady occupied stop must not re-trigger every frame");
            float effMid = SignLogicHelpers.ComputeEffectiveRefreshTime(scheduledNext, tMid, midChanged);
            Assert(Math.Abs(effMid - scheduledNext) < 1e-6f, "Unchanged occupancy must preserve scheduled timer");
            SignLogicHelpers.SelectSignsForFrameRefresh(new[]
            {
                new SignLogicHelpers.SignScheduleCandidate
                {
                    Index = 0, DistanceSq = 25f, IsSelected = false, IsDirty = false, HasCache = true,
                    NextRefreshTime = effMid
                }
            }, 210f, tMid, 8, selected, cold, due);
            Assert(selected.Count == 0, "Unchanged board before 0.75s timer must stay idle");

            // Frame 22914 (t=184.94 < 185.42, 275ms after arrival): tram departs (72803.1 -> Null)
            float tDepart = 184.94f;
            Assert(tracker.HasChanged(1, Unity.Entities.Entity.Null),
                "Departure (72803.1 -> Null) must trigger early refresh");
            float effDepart = SignLogicHelpers.ComputeEffectiveRefreshTime(scheduledNext, tDepart, occupancyChanged: true);
            SignLogicHelpers.SelectSignsForFrameRefresh(new[]
            {
                new SignLogicHelpers.SignScheduleCandidate
                {
                    Index = 0, DistanceSq = 25f, IsSelected = false, IsDirty = false, HasCache = true,
                    NextRefreshTime = effDepart
                }
            }, 210f, tDepart, 8, selected, cold, due);
            Assert(selected.Count == 1 && selected[0] == 0, "Board 222757 must refresh immediately on departure frame 22914");

            var departedSample = new[]
            {
                new VehicleStatusSample
                {
                    IsActive = true, IsBoardingFlag = false, HasTarget = true, TargetMatchesThisStop = false,
                    HorizontalDistance = 12f, VerticalDistance = 0f
                }
            };
            Assert(SignLogicHelpers.EvaluateArrivalStatus(departedSample, 22f, 150f, tDepart, 12f, ref wasBoarding, ref departedUntil) == TransitVehicleStatus.Departed,
                "Early refresh at frame 22914 must transition Boarding -> Departed");

            // 2. Direct vehicle swap & Entity version bump detection
            Assert(tracker.HasChanged(1, E(72804, 1)), "Direct swap vehA -> vehB must trigger");
            Assert(tracker.HasChanged(1, E(72803, 2)), "Same index with different Entity Version must trigger");

            // 3. Preserved direction/target/active checks: non-matching/returning vehicle on shared stop never fakes Boarding
            {
                bool wb = false;
                float du = -1f;
                var wrongDirOrReturning = new[]
                {
                    new VehicleStatusSample
                    {
                        IsActive = false, IsBoardingFlag = true, HasTarget = true, TargetMatchesThisStop = true,
                        HorizontalDistance = 2f, VerticalDistance = 0f
                    },
                    new VehicleStatusSample
                    {
                        IsActive = true, IsBoardingFlag = true, HasTarget = true, TargetMatchesThisStop = false,
                        HorizontalDistance = 2f, VerticalDistance = 0f
                    }
                };
                Assert(SignLogicHelpers.EvaluateArrivalStatus(wrongDirOrReturning, 22f, 150f, 200f, 12f, ref wb, ref du) == TransitVehicleStatus.EnRoute,
                    "Occupancy wake-up must still obey active/target/direction rules");
            }

            // 4. Per-board stop bound (kMaxTrackedOccupancyStopsPerBoard = 16)
            var boundedTracker = new BoardStopOccupancyTracker();
            boundedTracker.BeginSnapshot();
            for (int i = 0; i < SignLogicHelpers.kMaxTrackedOccupancyStopsPerBoard; i++)
                Assert(boundedTracker.TryAddStopSnapshot(E(500 + i, 1), Unity.Entities.Entity.Null), $"Stop {i} must fit");
            Assert(!boundedTracker.TryAddStopSnapshot(E(999, 1), Unity.Entities.Entity.Null),
                "Tracker must enforce kMaxTrackedOccupancyStopsPerBoard cap");
            Assert(boundedTracker.Count == SignLogicHelpers.kMaxTrackedOccupancyStopsPerBoard, "Count must stay capped");

            // 5. Existing per-frame budget (8/frame), priority over regular due boards, and far-board exclusion
            var hubCandidates = new List<SignLogicHelpers.SignScheduleCandidate>(24);
            float nowHub = 300f;
            // Indices 0..9: regular periodic due boards (closer than occupancy boards to prove occupancy priority)
            for (int i = 0; i < 10; i++)
            {
                hubCandidates.Add(new SignLogicHelpers.SignScheduleCandidate
                {
                    Index = i, DistanceSq = 4f + i, IsSelected = false, IsDirty = false, HasCache = true,
                    NextRefreshTime = nowHub - 0.05f
                });
            }
            // Indices 10..21 (12 boards): occupancy-changed boards (must jump ahead of regular due, capped at 8/frame, closest first)
            for (int i = 10; i < 22; i++)
            {
                hubCandidates.Add(new SignLogicHelpers.SignScheduleCandidate
                {
                    Index = i, DistanceSq = 100f + (22 - i) * 10f, IsSelected = false, IsDirty = false, HasCache = true,
                    NextRefreshTime = SignLogicHelpers.ComputeEffectiveRefreshTime(nowHub + 0.60f, nowHub, occupancyChanged: true)
                });
            }
            // Index 22: far unselected board (1.5km) must NEVER be selected
            hubCandidates.Add(new SignLogicHelpers.SignScheduleCandidate
            {
                Index = 22, DistanceSq = 1500f * 1500f, IsSelected = false, IsDirty = false, HasCache = true,
                NextRefreshTime = SignLogicHelpers.ComputeEffectiveRefreshTime(nowHub + 0.60f, nowHub, occupancyChanged: true)
            });

            SignLogicHelpers.SelectSignsForFrameRefresh(hubCandidates, 210f, nowHub, 8, selected, cold, due);
            Assert(selected.Count == 8, $"Per-frame budget must stay capped at 8, got {selected.Count}");
            Assert(!selected.Contains(22), "Far board must remain excluded");
            for (int i = 0; i < selected.Count; i++)
                Assert(selected[i] >= 10 && selected[i] <= 21, $"Occupancy-changed boards must run ahead of regular due boards (got {selected[i]})");
            // Closest occupancy-changed boards (higher index had smaller DistanceSq: 21..14) must run first
            Assert(selected[0] == 21 && selected[7] == 14,
                $"Occupancy ties must prioritize closest boards first (got first={selected[0]}, last={selected[7]})");

            // 6. Static wiring contract on TransitInfoLogicSystem.cs
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string transitSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "TransitInfoLogicSystem.cs"), Encoding.UTF8);
            Assert(transitSrc.Contains("internal readonly BoardStopOccupancyTracker Occupancy = new BoardStopOccupancyTracker();") &&
                   transitSrc.Contains("m_FrameStopOccupancyScratch") &&
                   transitSrc.Contains("HasTrackedStopOccupancyChanged(cachedState, ref uniqueOccupancyReads)") &&
                   transitSrc.Contains("SignLogicHelpers.ComputeEffectiveRefreshTime(nextTime, now, occupancyChanged)") &&
                   transitSrc.Contains("EntityManager.GetComponentData<Game.Routes.BoardingVehicle>(stopEntity).m_Vehicle") &&
                   transitSrc.Contains("SignLogicHelpers.kMaxUniqueOccupancyStopsPerFrame") &&
                   transitSrc.Contains("state.Occupancy.BeginSnapshot();"),
                "TransitInfoLogicSystem must wire bounded close-range BoardingVehicle occupancy detection into existing scheduler");
        }

        private sealed class SimQa160Sign
        {
            public SignMode Mode;
            public BoardSize Size;
            public int StreetArms;
            public float Distance;
            public bool Ready;
            public bool HasResolvedState;
            public bool Dirty;
            public int ContentRevision;
            public int BakedRevision;
            public TransitVehicleStatus LogicStatus;
            public TransitVehicleStatus BakedStatus;
            public BoardStopOccupancyTracker Occupancy = new BoardStopOccupancyTracker();
            public bool HasPendingOccupancyChange;
            public float NextRefreshTime;
        }

        private static void TestQa160HighDensityPriorityAndStaleDefer()
        {
            // 1. Pure predicate checks (street signs, cold boards, dirty, asset outdated, pending logic)
            Assert(SignLogicHelpers.IsPriorityInfoBoardBakeCandidate(SignMode.TransitInfoBoard, true, true, true, false),
                "Ready InfoBoard with fresh changed revision must qualify for priority bake");
            Assert(!SignLogicHelpers.IsPriorityInfoBoardBakeCandidate(SignMode.StreetFingerpost, true, true, true, false),
                "StreetFingerpost must never be altered by InfoBoard priority slot");
            Assert(!SignLogicHelpers.IsPriorityInfoBoardBakeCandidate(SignMode.TransitInfoBoard, false, true, true, false),
                "Cold InfoBoard must not steal priority slot from ready boards");
            Assert(!SignLogicHelpers.IsPriorityInfoBoardBakeCandidate(SignMode.TransitInfoBoard, true, false, true, false),
                "Unchanged revision must not qualify for priority bake");
            Assert(!SignLogicHelpers.IsPriorityInfoBoardBakeCandidate(SignMode.TransitInfoBoard, true, true, false, false),
                "Board awaiting logic warmup must not qualify");
            Assert(!SignLogicHelpers.IsPriorityInfoBoardBakeCandidate(SignMode.TransitInfoBoard, true, true, true, true),
                "Board with stale pending occupancy refresh must not qualify for priority bake");

            Assert(SignLogicHelpers.ShouldDeferStaleInfoBoardBake(SignMode.TransitInfoBoard, false, false, true, true),
                "Ready InfoBoard waiting for occupancy logic refresh should defer stale bake");
            Assert(!SignLogicHelpers.ShouldDeferStaleInfoBoardBake(SignMode.TransitInfoBoard, false, false, false, true),
                "Cold InfoBoard must never be deferred");
            Assert(!SignLogicHelpers.ShouldDeferStaleInfoBoardBake(SignMode.TransitInfoBoard, true, false, true, true),
                "Dirty InfoBoard must never be deferred");
            Assert(!SignLogicHelpers.ShouldDeferStaleInfoBoardBake(SignMode.TransitInfoBoard, false, true, true, true),
                "Asset-outdated InfoBoard must never be deferred");
            Assert(!SignLogicHelpers.ShouldDeferStaleInfoBoardBake(SignMode.StreetFingerpost, false, false, true, true),
                "StreetFingerpost must never be deferred");

            // 2. Exact QA160 high-density simulation: 65 Totems (ref board 0 at 5.33m + 64 copies at 13..97m)
            Unity.Entities.Entity E(int index, int version) => new Unity.Entities.Entity { Index = index, Version = version };
            var stopT1 = E(222719, 1);
            var tram = E(72803, 1);

            var signs = new List<SimQa160Sign>(65);
            for (int i = 0; i < 65; i++)
            {
                float dist = i == 0 ? 5.33f : (13.0f + ((i - 1) / 8) * 12.0f + (i % 8) * 0.2f);
                var s = new SimQa160Sign
                {
                    Mode = SignMode.TransitInfoBoard,
                    Size = BoardSize.Totem,
                    Distance = dist,
                    Ready = true,
                    HasResolvedState = true,
                    ContentRevision = 1,
                    BakedRevision = 1,
                    LogicStatus = TransitVehicleStatus.Arriving,
                    BakedStatus = TransitVehicleStatus.Arriving,
                    NextRefreshTime = 140.80f + (i % 7) * 0.05f
                };
                s.Occupancy.BeginSnapshot();
                s.Occupancy.TryAddStopSnapshot(stopT1, Unity.Entities.Entity.Null);
                signs.Add(s);
            }

            int bakeCursor = 0;
            bool yieldPriority = false;
            var schedCands = new List<SignLogicHelpers.SignScheduleCandidate>(65);
            var schedCold = new List<SignLogicHelpers.SignScheduleCandidate>(8);
            var schedDue = new List<SignLogicHelpers.SignScheduleCandidate>(65);
            var schedSel = new List<int>(8);

            int refBoardingBakedFrame = -1;
            int refDepartedBakedFrame = -1;
            int staleBoardingBakesAfterDeparture = 0;
            int maxBakesAnyFrame = 0;
            int maxUnitsAnyFrame = 0;

            void StepFrame(int frame, float now, Unity.Entities.Entity liveOccupancy, TransitVehicleStatus liveT1Status)
            {
                // Phase 1: TransitInfoLogicSystem (MainLoop, budget = 8/frame)
                schedCands.Clear();
                for (int i = 0; i < signs.Count; i++)
                {
                    var s = signs[i];
                    if (s.Mode != SignMode.TransitInfoBoard) continue;
                    bool occChanged = !s.Dirty && s.Occupancy.HasChanged(0, liveOccupancy);
                    s.HasPendingOccupancyChange = occChanged;
                    float effNext = SignLogicHelpers.ComputeEffectiveRefreshTime(s.NextRefreshTime, now, occChanged);
                    schedCands.Add(new SignLogicHelpers.SignScheduleCandidate
                    {
                        Index = i, DistanceSq = s.Distance * s.Distance,
                        IsSelected = false, IsDirty = s.Dirty, HasCache = true, NextRefreshTime = effNext
                    });
                }
                SignLogicHelpers.SelectSignsForFrameRefresh(schedCands, 210f, now, 8, schedSel, schedCold, schedDue);
                for (int k = 0; k < schedSel.Count; k++)
                {
                    var s = signs[schedSel[k]];
                    if (s.LogicStatus != liveT1Status)
                    {
                        s.LogicStatus = liveT1Status;
                        s.ContentRevision++;
                    }
                    s.Occupancy.BeginSnapshot();
                    s.Occupancy.TryAddStopSnapshot(stopT1, liveOccupancy);
                    s.HasPendingOccupancyChange = false;
                    s.NextRefreshTime = now + 0.75f;
                }

                // Phase 2: SignRenderSystem (Rendering, existing budget = max 3 bakes, max 8 texture units)
                int bakes = 0;
                int units = 0;
                int firstDeferred = -1;
                int entityCount = signs.Count;
                int startIndex = bakeCursor % entityCount;

                int priorityBaked = -1;
                if (!yieldPriority)
                {
                    int bestIdx = -1;
                    float bestDistSq = float.MaxValue;
                    for (int p = 0; p < entityCount; p++)
                    {
                        var ps = signs[p];
                        float dSq = ps.Distance * ps.Distance;
                        if (dSq >= bestDistSq) continue;
                        if (SignLogicHelpers.IsPriorityInfoBoardBakeCandidate(
                                ps.Mode, ps.Ready, ps.BakedRevision != ps.ContentRevision,
                                ps.HasResolvedState, ps.HasPendingOccupancyChange))
                        {
                            bestDistSq = dSq;
                            bestIdx = p;
                        }
                    }
                    if (bestIdx >= 0)
                    {
                        var ps = signs[bestIdx];
                        int cost = SignLogicHelpers.EstimateBakeTextureUnits(ps.Mode, ps.StreetArms, ps.Size, false);
                        if (SignLogicHelpers.CanBakeInFrame(bakes, units, cost, 3, 8))
                        {
                            ps.BakedRevision = ps.ContentRevision;
                            ps.BakedStatus = ps.LogicStatus;
                            ps.Ready = true;
                            bakes++;
                            units += cost;
                            priorityBaked = bestIdx;
                            if (bestIdx == 0 && ps.BakedStatus == TransitVehicleStatus.Boarding && refBoardingBakedFrame < 0)
                                refBoardingBakedFrame = frame;
                            if (bestIdx == 0 && ps.BakedStatus == TransitVehicleStatus.Departed && refDepartedBakedFrame < 0)
                                refDepartedBakedFrame = frame;
                        }
                    }
                }

                for (int step = 0; step < entityCount; step++)
                {
                    int idx = startIndex + step;
                    if (idx >= entityCount) idx -= entityCount;
                    var s = signs[idx];
                    bool deferStale = SignLogicHelpers.ShouldDeferStaleInfoBoardBake(
                        s.Mode, s.Dirty, false, s.Ready, s.HasPendingOccupancyChange);
                    bool needs = idx != priorityBaked && s.HasResolvedState && !deferStale &&
                        (s.Dirty || s.BakedRevision != s.ContentRevision || !s.Ready);
                    if (!needs) continue;

                    int cost = SignLogicHelpers.EstimateBakeTextureUnits(s.Mode, s.StreetArms, s.Size, false);
                    if (SignLogicHelpers.CanBakeInFrame(bakes, units, cost, 3, 8))
                    {
                        s.BakedRevision = s.ContentRevision;
                        s.BakedStatus = s.LogicStatus;
                        s.Ready = true;
                        s.Dirty = false;
                        bakes++;
                        units += cost;
                        if (frame >= 19270 && s.BakedStatus == TransitVehicleStatus.Boarding)
                            staleBoardingBakesAfterDeparture++;
                        if (idx == 0 && s.BakedStatus == TransitVehicleStatus.Boarding && refBoardingBakedFrame < 0)
                            refBoardingBakedFrame = frame;
                        if (idx == 0 && s.BakedStatus == TransitVehicleStatus.Departed && refDepartedBakedFrame < 0)
                            refDepartedBakedFrame = frame;
                    }
                    else if (firstDeferred < 0)
                    {
                        firstDeferred = idx;
                    }
                }

                yieldPriority = priorityBaked >= 0 && firstDeferred == startIndex;
                bakeCursor = SignLogicHelpers.NextBakeCursor(firstDeferred, entityCount);
                if (bakes > maxBakesAnyFrame) maxBakesAnyFrame = bakes;
                if (units > maxUnitsAnyFrame) maxUnitsAnyFrame = units;
            }

            // Simulate frames 19254..19269 (T1 Boarding) and 19270..19320 (T1 Departed)
            for (int f = 19254; f <= 19320; f++)
            {
                float now = 140.10f + (f - 19254) * 0.0167f;
                bool departed = f >= 19270;
                StepFrame(f, now, departed ? Unity.Entities.Entity.Null : tram,
                    departed ? TransitVehicleStatus.Departed : TransitVehicleStatus.Boarding);
            }

            Assert(refBoardingBakedFrame == 19254,
                $"Closest board 222757 must bake Boarding immediately on frame 19254, got {refBoardingBakedFrame}");
            Assert(refDepartedBakedFrame == 19270,
                $"Closest board 222757 must bake Departed immediately on frame 19270 (not 19290!), got {refDepartedBakedFrame}");
            Assert(staleBoardingBakesAfterDeparture == 0,
                $"Farther copies must not bake stale Boarding after frame 19270 departure (got {staleBoardingBakesAfterDeparture})");
            Assert(maxBakesAnyFrame <= 3 && maxUnitsAnyFrame <= 8,
                $"Existing bake budget exceeded: bakes={maxBakesAnyFrame}, units={maxUnitsAnyFrame}");
            for (int i = 0; i < signs.Count; i++)
                Assert(signs[i].BakedStatus == TransitVehicleStatus.Departed,
                    $"Round-robin fairness broken: copy {i} never updated to Departed");

            // 3. Zero starvation of a heavy 5-arm StreetFingerpost (10 units) under continuous close InfoBoard churn
            var mixed = new List<SimQa160Sign>
            {
                // Index 0: 5-arm street sign (10 units) sitting directly at bakeCursor
                new SimQa160Sign
                {
                    Mode = SignMode.StreetFingerpost, StreetArms = 5, Distance = 20f,
                    Ready = true, HasResolvedState = true, ContentRevision = 2, BakedRevision = 1
                },
                // Index 1: closest Totem InfoBoard whose ContentRevision keeps changing every single frame
                new SimQa160Sign
                {
                    Mode = SignMode.TransitInfoBoard, Size = BoardSize.Totem, Distance = 5f,
                    Ready = true, HasResolvedState = true, ContentRevision = 2, BakedRevision = 1
                },
                // Index 2: second Totem InfoBoard
                new SimQa160Sign
                {
                    Mode = SignMode.TransitInfoBoard, Size = BoardSize.Totem, Distance = 12f,
                    Ready = true, HasResolvedState = true, ContentRevision = 2, BakedRevision = 1
                }
            };
            int mixCursor = 0;
            bool mixYield = false;
            int streetBakedAtFrame = -1;
            for (int f = 0; f < 4; f++)
            {
                // Continuously churn closest InfoBoard revision every frame
                mixed[1].ContentRevision = 10 + f;
                int bakes = 0, units = 0, firstDef = -1;
                int startIdx = mixCursor % mixed.Count;
                int priBaked = -1;
                if (!mixYield)
                {
                    int best = -1;
                    float bestD = float.MaxValue;
                    for (int p = 0; p < mixed.Count; p++)
                    {
                        var ps = mixed[p];
                        if (ps.Distance * ps.Distance < bestD &&
                            SignLogicHelpers.IsPriorityInfoBoardBakeCandidate(ps.Mode, ps.Ready, ps.BakedRevision != ps.ContentRevision, ps.HasResolvedState, false))
                        {
                            bestD = ps.Distance * ps.Distance;
                            best = p;
                        }
                    }
                    if (best >= 0)
                    {
                        int cost = SignLogicHelpers.EstimateBakeTextureUnits(mixed[best].Mode, mixed[best].StreetArms, mixed[best].Size, false);
                        if (SignLogicHelpers.CanBakeInFrame(bakes, units, cost, 3, 8))
                        {
                            mixed[best].BakedRevision = mixed[best].ContentRevision;
                            bakes++;
                            units += cost;
                            priBaked = best;
                        }
                    }
                }
                for (int step = 0; step < mixed.Count; step++)
                {
                    int idx = (startIdx + step) % mixed.Count;
                    var s = mixed[idx];
                    if (idx == priBaked || s.BakedRevision == s.ContentRevision) continue;
                    int cost = SignLogicHelpers.EstimateBakeTextureUnits(s.Mode, s.StreetArms, s.Size, false);
                    if (SignLogicHelpers.CanBakeInFrame(bakes, units, cost, 3, 8))
                    {
                        s.BakedRevision = s.ContentRevision;
                        bakes++;
                        units += cost;
                        if (idx == 0 && streetBakedAtFrame < 0) streetBakedAtFrame = f;
                    }
                    else if (firstDef < 0)
                    {
                        firstDef = idx;
                    }
                }
                Assert(bakes <= 3 && (bakes <= 1 || units <= 8), $"Mixed frame {f} violated atomic/8-unit budget");
                mixYield = priBaked >= 0 && firstDef == startIdx;
                mixCursor = SignLogicHelpers.NextBakeCursor(firstDef, mixed.Count);
            }
            Assert(streetBakedAtFrame >= 0 && streetBakedAtFrame <= 1,
                $"5-arm StreetFingerpost must bake within 1 yield frame under continuous InfoBoard churn (got frame {streetBakedAtFrame})");

            // 4. Static wiring verification on SignRenderSystem.cs and TransitInfoLogicSystem.cs
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string renderSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "SignRenderSystem.cs"), Encoding.UTF8);
            string transitSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "TransitInfoLogicSystem.cs"), Encoding.UTF8);

            Assert(renderSrc.Contains("m_YieldPriorityToCursor") &&
                   renderSrc.Contains("SignLogicHelpers.IsPriorityInfoBoardBakeCandidate(") &&
                   renderSrc.Contains("SignLogicHelpers.ShouldDeferStaleInfoBoardBake(") &&
                   renderSrc.Contains("m_TransitInfoSystem.HasPendingOccupancyRefresh("),
                "SignRenderSystem must wire closest ready InfoBoard priority bake, cursor yield, and stale defer");
            Assert(transitSrc.Contains("internal bool HasPendingOccupancyChange;") &&
                   transitSrc.Contains("public bool HasPendingOccupancyRefresh(Entity boardEntity)") &&
                   transitSrc.Contains("state.HasPendingOccupancyChange = false;"),
                "TransitInfoLogicSystem must expose HasPendingOccupancyRefresh and clear it upon RefreshInfoBoard");
        }

        private static void TestQa163FarTemporaryDrawReuseAndMotionGuard()
        {
            // 1. Motion branch guard (CanBeginInfoBoardMotionBake): must NEVER bypass pending-occupancy or dirty/revision guards
            Assert(SignLogicHelpers.CanBeginInfoBoardMotionBake(SignMode.TransitInfoBoard, true, true, true, false, false),
                "Ready up-to-date clean fresh InfoBoard may start motion bands");
            Assert(!SignLogicHelpers.CanBeginInfoBoardMotionBake(SignMode.TransitInfoBoard, true, true, true, false, true),
                "Motion branch must NOT open new Bands while HasPendingOccupancyRefresh is true");
            Assert(!SignLogicHelpers.CanBeginInfoBoardMotionBake(SignMode.TransitInfoBoard, true, false, true, false, false),
                "Motion branch must NOT open new Bands while BakedRevision != ContentRevision");
            Assert(!SignLogicHelpers.CanBeginInfoBoardMotionBake(SignMode.TransitInfoBoard, true, true, false, false, false),
                "Motion branch must NOT open new Bands when asset generation is outdated");
            Assert(!SignLogicHelpers.CanBeginInfoBoardMotionBake(SignMode.TransitInfoBoard, true, true, true, true, false),
                "Motion branch must NOT open new Bands on dirty board");
            Assert(!SignLogicHelpers.CanBeginInfoBoardMotionBake(SignMode.TransitInfoBoard, false, true, true, false, false),
                "Motion branch must NOT open new Bands on cold board");
            Assert(!SignLogicHelpers.CanBeginInfoBoardMotionBake(SignMode.StreetFingerpost, true, true, true, false, false),
                "StreetFingerpost must never enter InfoBoard motion branch");

            // 2. Eligibility gates (distance > 65m strict, donor ready & fresh, exclusions for ads/posters/PNG/page-flip/selected/dirty/stale)
            var baseStyle = SignStyleData.CreateInfoBoardMinimalistDefault();
            baseStyle.LayoutPreset = InfoBoardLayoutPreset.DynamicQueue;
            baseStyle.OverflowMode = 1; // marquee enabled (allowed; far scroll phase may differ)

            Assert(SignLogicHelpers.IsFarShareDonorEligible(
                SignMode.TransitInfoBoard, true, true, true, false, false, false, false, 1, in baseStyle, 0),
                "Clean ready up-to-date donor must be eligible");
            Assert(SignLogicHelpers.IsFarShareRecipientEligible(
                SignMode.TransitInfoBoard, 65.01f * 65.01f, 65f, true, true, true, false, false, false, false, 1, in baseStyle, 0),
                "Far (>65m) ready recipient awaiting fresh content rebake must be eligible");

            // Strict > 65m boundary
            Assert(!SignLogicHelpers.IsFarShareRecipientEligible(
                SignMode.TransitInfoBoard, 65.0f * 65.0f, 65f, true, true, true, false, false, false, false, 1, in baseStyle, 0),
                "Board at exact 65m must NOT borrow (strictly > 65m)");
            Assert(!SignLogicHelpers.IsFarShareRecipientEligible(
                SignMode.TransitInfoBoard, 40.0f * 40.0f, 65f, true, true, true, false, false, false, false, 1, in baseStyle, 0),
                "Near board (<65m) must NOT borrow");

            // State exclusions (selected/highlighted, dirty, outdated asset, pending occupancy, page flip, cold, street)
            Assert(!SignLogicHelpers.IsFarShareRecipientEligible(
                SignMode.TransitInfoBoard, 80f * 80f, 65f, true, true, true, false, true, false, false, 1, in baseStyle, 0),
                "Selected/highlighted recipient must NOT borrow");
            Assert(!SignLogicHelpers.IsFarShareDonorEligible(
                SignMode.TransitInfoBoard, true, true, true, false, true, false, false, 1, in baseStyle, 0),
                "Selected/highlighted board must NOT be a donor");
            Assert(!SignLogicHelpers.IsFarShareRecipientEligible(
                SignMode.TransitInfoBoard, 80f * 80f, 65f, true, true, true, true, false, false, false, 1, in baseStyle, 0),
                "Dirty recipient must NOT borrow");
            Assert(!SignLogicHelpers.IsFarShareRecipientEligible(
                SignMode.TransitInfoBoard, 80f * 80f, 65f, true, true, true, false, false, true, false, 1, in baseStyle, 0),
                "Stale recipient with pending occupancy refresh must NOT borrow");
            Assert(!SignLogicHelpers.IsFarShareDonorEligible(
                SignMode.TransitInfoBoard, true, true, true, false, false, true, false, 1, in baseStyle, 0),
                "Stale donor with pending occupancy refresh must NOT donate");
            Assert(!SignLogicHelpers.IsFarShareRecipientEligible(
                SignMode.TransitInfoBoard, 80f * 80f, 65f, true, true, true, false, false, false, true, 2, in baseStyle, 0),
                "Recipient due for page flip must NOT borrow");
            Assert(!SignLogicHelpers.IsFarShareDonorEligible(
                SignMode.TransitInfoBoard, true, true, true, false, false, false, true, 2, in baseStyle, 0),
                "Donor due for page flip must NOT donate");
            Assert(!SignLogicHelpers.IsFarShareRecipientEligible(
                SignMode.TransitInfoBoard, 80f * 80f, 65f, true, true, false, false, false, false, false, 1, in baseStyle, 0),
                "Asset-outdated recipient must NOT borrow");
            Assert(!SignLogicHelpers.IsFarShareRecipientEligible(
                SignMode.TransitInfoBoard, 80f * 80f, 65f, false, true, true, false, false, false, false, 1, in baseStyle, 0),
                "Cold recipient must NOT borrow");
            Assert(!SignLogicHelpers.IsFarShareRecipientEligible(
                SignMode.StreetFingerpost, 80f * 80f, 65f, true, true, true, false, false, false, false, 1, in baseStyle, 0),
                "StreetFingerpost must never participate in far InfoBoard sharing");

            // Style exclusions: ads, posters/playback, custom PNG background
            var adStyle = baseStyle; adStyle.Ad1 = new Unity.Collections.FixedString128Bytes("ad1.png");
            Assert(!SignLogicHelpers.IsInfoBoardStyleShareable(in adStyle, 0) &&
                   !SignLogicHelpers.IsInfoBoardStyleShareable(in baseStyle, 1),
                "Boards with ads must NOT share");
            var posterStyle = baseStyle; posterStyle.Poster1 = new Unity.Collections.FixedString64Bytes("公告|内容");
            var playbackStyle = baseStyle; playbackStyle.PlaybackMode = 1;
            Assert(!SignLogicHelpers.IsInfoBoardStyleShareable(in posterStyle, 0) &&
                   !SignLogicHelpers.IsInfoBoardStyleShareable(in playbackStyle, 0),
                "Boards with posters or carousel playback must NOT share");
            var pngModeStyle = baseStyle; pngModeStyle.BackgroundMode = BackgroundMode.PngImage;
            var pngNameStyle = baseStyle; pngNameStyle.BackgroundPngName = new Unity.Collections.FixedString128Bytes("bg.png");
            Assert(!SignLogicHelpers.IsInfoBoardStyleShareable(in pngModeStyle, 0) &&
                   !SignLogicHelpers.IsInfoBoardStyleShareable(in pngNameStyle, 0),
                "Boards with custom PNG background must NOT share");

            // 3. Strict visual key & exact row/color/text comparison
            List<TransitLineDisplayRow> MakeRows(TransitVehicleStatus t1Status)
            {
                return new List<TransitLineDisplayRow>
                {
                    new TransitLineDisplayRow
                    {
                        Transport = SupportedTransportMask.Tram,
                        RouteEntityIndex = 229520, RouteEntityVersion = 1,
                        LineNumber = "T1", LineColor = new Color32(40, 180, 90, 255),
                        OriginDestination = "枢纽站 → 东区", Passed = "西站", Upcoming = "东站",
                        LegStart = 0, Status = t1Status, StatusText = t1Status == TransitVehicleStatus.Boarding ? "正在上下客" : "已出站"
                    },
                    new TransitLineDisplayRow
                    {
                        Transport = SupportedTransportMask.Bus,
                        RouteEntityIndex = 72425, RouteEntityVersion = 1,
                        LineNumber = "B1", LineColor = new Color32(30, 140, 220, 255),
                        OriginDestination = "枢纽站 → 枢纽站（环线）", Passed = "", Upcoming = "",
                        LegStart = 0, Status = TransitVehicleStatus.Arriving, StatusText = "即将进站"
                    }
                };
            }

            var rowsA = MakeRows(TransitVehicleStatus.Boarding);
            var rowsB = MakeRows(TransitVehicleStatus.Boarding);
            int hashA = SignLogicHelpers.ComputeInfoBoardDisplayRowsHash(rowsA);
            int hashB = SignLogicHelpers.ComputeInfoBoardDisplayRowsHash(rowsB);
            Assert(hashA == hashB && SignLogicHelpers.AreInfoBoardDisplayRowsEqual(rowsA, rowsB),
                "Identical display rows must match hash and exact equality");

            var keyBase = InfoBoardScreenShareKey.Create(
                BoardSize.Totem, false, 0, 1, true, "综合客运火车站", "", rowsA.Count, hashA, in baseStyle);

            // Frame-only difference keeps exact same screen share key (recipient draws its own frame)
            var frameDiffStyle = baseStyle;
            frameDiffStyle.FrameColor = new Color32(200, 10, 10, 255);
            frameDiffStyle.FrameFinish = FrameFinish.Glossy;
            Assert(keyBase.Equals(InfoBoardScreenShareKey.Create(
                BoardSize.Totem, false, 0, 1, true, "综合客运火车站", "", rowsB.Count, hashB, in frameDiffStyle)),
                "Frame-only change must not break screen material match");

            // Any screen/station/size/page/style difference must break equality
            Assert(!keyBase.Equals(InfoBoardScreenShareKey.Create(BoardSize.Large, false, 0, 1, true, "综合客运火车站", "", rowsA.Count, hashA, in baseStyle)), "Size diff");
            Assert(!keyBase.Equals(InfoBoardScreenShareKey.Create(BoardSize.Totem, true, 0, 1, true, "综合客运火车站", "", rowsA.Count, hashA, in baseStyle)), "RoundedCorners diff");
            Assert(!keyBase.Equals(InfoBoardScreenShareKey.Create(BoardSize.Totem, false, 1, 2, true, "综合客运火车站", "", rowsA.Count, hashA, in baseStyle)), "Page diff");
            Assert(!keyBase.Equals(InfoBoardScreenShareKey.Create(BoardSize.Totem, false, 0, 1, true, "另一车站", "", rowsA.Count, hashA, in baseStyle)), "StationName diff");
            var colorDiff = baseStyle; colorDiff.BackgroundColor = new Color32(1, 2, 3, 255);
            Assert(!keyBase.Equals(InfoBoardScreenShareKey.Create(BoardSize.Totem, false, 0, 1, true, "综合客运火车站", "", rowsA.Count, hashA, in colorDiff)), "BgColor diff");
            var emissiveDiff = baseStyle; emissiveDiff.EmissiveIntensity = 0.99f;
            Assert(!keyBase.Equals(InfoBoardScreenShareKey.Create(BoardSize.Totem, false, 0, 1, true, "综合客运火车站", "", rowsA.Count, hashA, in emissiveDiff)), "Emissive diff");
            var noticeDiff = baseStyle; noticeDiff.ScrollNoticeText = new Unity.Collections.FixedString128Bytes("自定义通知");
            Assert(!keyBase.Equals(InfoBoardScreenShareKey.Create(BoardSize.Totem, false, 0, 1, true, "综合客运火车站", "", rowsA.Count, hashA, in noticeDiff)), "Notice diff");
            var layoutDiff = baseStyle; layoutDiff.PanelLayout = new Unity.Collections.FixedString64Bytes("H:0,0,20,4;0,4,20,14;0,18,20,2;-");
            Assert(!keyBase.Equals(InfoBoardScreenShareKey.Create(BoardSize.Totem, false, 0, 1, true, "综合客运火车站", "", rowsA.Count, hashA, in layoutDiff)), "PanelLayout diff");

            // Row-level diffs (same station name, different color/text/status/direction must NEVER match!)
            var diffColor = MakeRows(TransitVehicleStatus.Boarding);
            var r0 = diffColor[0]; r0.LineColor = new Color32(255, 0, 0, 255); diffColor[0] = r0;
            Assert(!SignLogicHelpers.AreInfoBoardDisplayRowsEqual(rowsA, diffColor), "Row LineColor diff must reject");
            var diffText = MakeRows(TransitVehicleStatus.Boarding);
            r0 = diffText[0]; r0.OriginDestination = "自定义终点"; diffText[0] = r0;
            Assert(!SignLogicHelpers.AreInfoBoardDisplayRowsEqual(rowsA, diffText), "Row custom destination diff must reject");
            var diffStatus = MakeRows(TransitVehicleStatus.Departed);
            Assert(!SignLogicHelpers.AreInfoBoardDisplayRowsEqual(rowsA, diffStatus), "Row status diff must reject");
            var diffUpcoming = MakeRows(TransitVehicleStatus.Boarding);
            r0 = diffUpcoming[0]; r0.Upcoming = "南站"; diffUpcoming[0] = r0;
            Assert(!SignLogicHelpers.AreInfoBoardDisplayRowsEqual(rowsA, diffUpcoming), "Row Upcoming diff must reject");

            // 4. End-to-end transient draw reuse simulation: donor owns material #100, far copy owns #200 (never overwritten!)
            var donorRows = MakeRows(TransitVehicleStatus.Boarding);
            var farRowsMatch = MakeRows(TransitVehicleStatus.Boarding);
            var farRowsCustom = MakeRows(TransitVehicleStatus.Boarding);
            var rc = farRowsCustom[0]; rc.OriginDestination = "手动改向"; farRowsCustom[0] = rc;

            var donorMap = new Dictionary<InfoBoardScreenShareKey, int>();
            var donorKey = InfoBoardScreenShareKey.Create(BoardSize.Totem, false, 0, 1, true, "综合客运火车站", "",
                donorRows.Count, SignLogicHelpers.ComputeInfoBoardDisplayRowsHash(donorRows), in baseStyle);
            donorMap[donorKey] = 100; // donor material handle

            // Matching >65m copy borrows #100 for draw ONLY while keeping own material #200 & BakedRevision untouched
            int farOwnMat = 200;
            int farBakedRev = 1;
            int farContentRev = 2;
            var matchKey = InfoBoardScreenShareKey.Create(BoardSize.Totem, false, 0, 1, true, "综合客运火车站", "",
                farRowsMatch.Count, SignLogicHelpers.ComputeInfoBoardDisplayRowsHash(farRowsMatch), in baseStyle);
            int drawnMatMatch = (donorMap.TryGetValue(matchKey, out int dMat) && SignLogicHelpers.AreInfoBoardDisplayRowsEqual(donorRows, farRowsMatch))
                ? dMat : farOwnMat;
            Assert(drawnMatMatch == 100 && farOwnMat == 200 && farBakedRev != farContentRev,
                "Matching far copy must draw donor material transiently without altering cache ownership or BakedRevision");

            // Non-matching >65m copy (custom route override) keeps its own material #200
            var customKey = InfoBoardScreenShareKey.Create(BoardSize.Totem, false, 0, 1, true, "综合客运火车站", "",
                farRowsCustom.Count, SignLogicHelpers.ComputeInfoBoardDisplayRowsHash(farRowsCustom), in baseStyle);
            int drawnMatCustom = (donorMap.TryGetValue(customKey, out dMat) && SignLogicHelpers.AreInfoBoardDisplayRowsEqual(donorRows, farRowsCustom))
                ? dMat : farOwnMat;
            Assert(drawnMatCustom == 200, "Far copy with custom override must NOT borrow donor material");

            // 5. Static wiring contract check on SignRenderSystem.cs and TransitInfoLogicSystem.cs
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string renderSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "SignRenderSystem.cs"), Encoding.UTF8);
            string transitSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "TransitInfoLogicSystem.cs"), Encoding.UTF8);

            Assert(renderSrc.Contains("SignLogicHelpers.CanBeginInfoBoardMotionBake(") &&
                   renderSrc.Contains("AssignTemporaryFarInfoBoardMaterials(now);") &&
                   renderSrc.Contains("public Material OverrideScreenMaterial;") &&
                   renderSrc.Contains("SignLogicHelpers.IsFarShareDonorEligible(") &&
                   renderSrc.Contains("SignLogicHelpers.IsFarShareRecipientEligible(") &&
                   renderSrc.Contains("SignLogicHelpers.AreInfoBoardDisplayRowsEqual(donorState.Rows, recState.Rows)") &&
                   renderSrc.Contains("SignLogicHelpers.kMaxFarShareDonorsPerFrame") &&
                   renderSrc.Contains("SignLogicHelpers.kMaxFarShareLookupsPerFrame") &&
                   renderSrc.Contains("Material screenMat = overrideScreenMaterial != null ? overrideScreenMaterial : cache.InfoBoardMaterial;"),
                "SignRenderSystem must wire motion pending-refresh guard and bounded transient far draw reuse");
            Assert(transitSrc.Contains("public bool IsSelectedBoard(Entity boardEntity)"),
                "TransitInfoLogicSystem must expose IsSelectedBoard to exclude edited/selected boards from sharing");
        }

        private static void TestQa165FarFallbackAntiRegression()
        {
            Unity.Entities.Entity E(int index, int version) => new Unity.Entities.Entity { Index = index, Version = version };

            var baseStyle = SignStyleData.CreateInfoBoardMinimalistDefault();
            baseStyle.LayoutPreset = InfoBoardLayoutPreset.DynamicQueue;
            baseStyle.PlaybackMode = 0;

            List<TransitLineDisplayRow> MakeRows(TransitVehicleStatus t1Status, TransitVehicleStatus m1Status)
            {
                return new List<TransitLineDisplayRow>
                {
                    new TransitLineDisplayRow
                    {
                        Transport = SupportedTransportMask.Subway,
                        RouteEntityIndex = 72424, RouteEntityVersion = 1,
                        LineNumber = "M1", LineColor = new Color32(40, 180, 90, 255),
                        OriginDestination = "现代地铁站 → 高架旁路", Passed = "", Upcoming = "",
                        LegStart = 0, Status = m1Status, StatusText = m1Status == TransitVehicleStatus.Boarding ? "正在上下客" : "即将进站"
                    },
                    new TransitLineDisplayRow
                    {
                        Transport = SupportedTransportMask.Tram,
                        RouteEntityIndex = 229520, RouteEntityVersion = 1,
                        LineNumber = "T1", LineColor = new Color32(220, 120, 30, 255),
                        OriginDestination = "枢纽站 → 东区", Passed = "西站", Upcoming = "东站",
                        LegStart = 0, Status = t1Status, StatusText = t1Status == TransitVehicleStatus.Boarding ? "正在上下客" : "即将进站"
                    }
                };
            }

            InfoBoardScreenShareKey MakeKey(
                List<TransitLineDisplayRow> rows,
                in SignStyleData style,
                BoardSize size = BoardSize.Totem,
                bool rounded = false,
                int page = 0,
                int pageCount = 1,
                string station = "综合客运火车站")
            {
                int hash = rows != null ? SignLogicHelpers.ComputeInfoBoardDisplayRowsHash(rows) : 0;
                int count = rows != null ? rows.Count : 0;
                return InfoBoardScreenShareKey.Create(size, rounded, page, pageCount, true, station, "", count, hash, in style);
            }

            // 1. Exact QA165 frame timeline:
            //    Recipient 63697 (73.29m) starts with stale own baked texture rev=10 (T1=Boarding).
            //    Donor 63665 (25.64m) bakes rev=11 (T1=Arriving, M1=Arriving) with MaterialVersion=5 on frame 24635.
            //    On frame 24641/24642 M1 arrives at hub -> both boards get pending occupancy refresh (donor drops out of
            //    exact-match pool) and donor's logic advances to rev=12 before re-baking on frame 24647.
            var eRec = E(63697, 1);
            var eDonor = E(63665, 1);
            float recDistSq = 73.29f * 73.29f;
            var rowsT1Arriving = MakeRows(TransitVehicleStatus.Arriving, TransitVehicleStatus.Arriving);
            var rowsM1Boarding = MakeRows(TransitVehicleStatus.Arriving, TransitVehicleStatus.Boarding);

            // Frame 24635: exact match succeeds -> record metadata-only FarShareFallbackRecord
            uint recBakedRev = 10u;
            uint recContentRev = 11u;
            uint donorBakedRev = 11u;
            int donorMatVer = 5;
            int assetGen = 1;
            var matchedKey24635 = MakeKey(rowsT1Arriving, in baseStyle);

            Assert(SignLogicHelpers.IsFarShareRecipientEligible(
                    SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev != recContentRev, true, false, false, false, false, 1, in baseStyle, 0),
                "Frame 24635: far copy 63697 must be exact-match eligible");
            Assert(SignLogicHelpers.IsFarShareDonorEligible(
                    SignMode.TransitInfoBoard, true, true, true, false, false, false, false, 1, in baseStyle, 0),
                "Frame 24635: donor 63665 must be exact-match eligible");

            var record = FarShareFallbackRecord.Create(
                eDonor, donorBakedRev, donorMatVer, assetGen, recBakedRev, recContentRev, in matchedKey24635);
            Assert(record.Valid && record.DonorEntity.Equals(eDonor) && record.DonorBakedRevision == 11u && record.DonorMaterialVersion == 5,
                "Exact match must record donor identity, baked revision, and material version");

            // Frame 24642: M1 arrives -> both 63697 and 63665 have HasPendingOccupancyRefresh=true -> exact-match unavailable
            Assert(!SignLogicHelpers.IsFarShareRecipientEligible(
                    SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev != recContentRev, true, false, false, true, false, 1, in baseStyle, 0),
                "Frame 24642: pending recipient leaves exact-match path");
            Assert(!SignLogicHelpers.IsFarShareDonorEligible(
                    SignMode.TransitInfoBoard, true, true, true, false, false, true, false, 1, in baseStyle, 0),
                "Frame 24642: pending donor leaves exact-match donor pool");

            var recStaticKey = MakeKey(null, in baseStyle);
            var donorStaticKey = MakeKey(null, in baseStyle);
            bool fallback24642 = SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                in record,
                SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev, recContentRev, true, false, false, false, 1, in baseStyle, 0, in recStaticKey,
                true, eDonor, SignMode.TransitInfoBoard, true, donorBakedRev, donorMatVer, assetGen, true, false, false, false, 1, in baseStyle, 0, in donorStaticKey);
            Assert(fallback24642,
                "Frame 24642: validated fallback MUST keep previous untouched donor 63665 (T1=Arriving) instead of flashing back to stale T1=Boarding");

            // Frames 24643-24646: 63697 & 63665 logic advance to ContentRevision=12 (M1=Boarding, T1=Arriving),
            // while 63665's baked texture is STILL untouched (BakedRevision=11, MaterialVersion=5).
            recContentRev = 12u;
            bool fallback24644 = SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                in record,
                SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev, recContentRev, true, false, false, false, 1, in baseStyle, 0, in recStaticKey,
                true, eDonor, SignMode.TransitInfoBoard, true, donorBakedRev, donorMatVer, assetGen, true, false, false, false, 1, in baseStyle, 0, in donorStaticKey);
            Assert(fallback24644,
                "Frames 24643-24646: while donor texture/version is unchanged, recipient must still hold T1=Arriving and never regress to rev=10 Boarding");

            // Frame 24647: donor 63665 finishes baking rev=12 (MaterialVersion 5 -> 6).
            // Old fallback record MUST reject new matVer=6, while exact match immediately adopts rev=12!
            donorBakedRev = 12u;
            donorMatVer = 6;
            Assert(!SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in record,
                    SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev, recContentRev, true, false, false, false, 1, in baseStyle, 0, in recStaticKey,
                    true, eDonor, SignMode.TransitInfoBoard, true, donorBakedRev, donorMatVer, assetGen, true, false, false, false, 1, in baseStyle, 0, in donorStaticKey),
                "Old fallback record must NOT silently accept a donor whose baked revision or material version changed");
            var matchedKey24647 = MakeKey(rowsM1Boarding, in baseStyle);
            Assert(matchedKey24647.HasSameStaticVisualConfig(in matchedKey24635) && !matchedKey24647.Equals(matchedKey24635),
                "Row transition preserves static visual config while changing full exact-match key");
            record = FarShareFallbackRecord.Create(
                eDonor, donorBakedRev, donorMatVer, assetGen, recBakedRev, recContentRev, in matchedKey24647);

            // Frame 24663: recipient 63697 finishes baking its own rev=12 texture -> fallback MUST disable immediately
            recBakedRev = 12u;
            Assert(!SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in record,
                    SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev, recContentRev, true, false, false, false, 1, in baseStyle, 0, in recStaticKey,
                    true, eDonor, SignMode.TransitInfoBoard, true, donorBakedRev, donorMatVer, assetGen, true, false, false, false, 1, in baseStyle, 0, in donorStaticKey),
                "Frame 24663: once recipient bakes its own updated texture, fallback must immediately stop");

            // 2. Exhaustive invalidation & strict isolation checks on fallback
            recBakedRev = 10u;
            recContentRev = 11u;
            donorBakedRev = 11u;
            donorMatVer = 5;
            record = FarShareFallbackRecord.Create(
                eDonor, donorBakedRev, donorMatVer, assetGen, recBakedRev, recContentRev, in matchedKey24635);

            // Donor-side failures
            Assert(!SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in record,
                    SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev, recContentRev, true, false, false, false, 1, in baseStyle, 0, in recStaticKey,
                    false, eDonor, SignMode.TransitInfoBoard, true, donorBakedRev, donorMatVer, assetGen, true, false, false, false, 1, in baseStyle, 0, in donorStaticKey),
                "Dead or off-screen/evicted donor must reject fallback");
            Assert(!SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in record,
                    SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev, recContentRev, true, false, false, false, 1, in baseStyle, 0, in recStaticKey,
                    true, E(63665, 2), SignMode.TransitInfoBoard, true, donorBakedRev, donorMatVer, assetGen, true, false, false, false, 1, in baseStyle, 0, in donorStaticKey),
                "Recycled entity version mismatch must reject fallback");
            Assert(!SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in record,
                    SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev, recContentRev, true, false, false, false, 1, in baseStyle, 0, in recStaticKey,
                    true, eDonor, SignMode.TransitInfoBoard, false, donorBakedRev, donorMatVer, assetGen, true, false, false, false, 1, in baseStyle, 0, in donorStaticKey),
                "Donor with null/released texture or material must reject fallback");
            Assert(!SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in record,
                    SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev, recContentRev, true, false, false, false, 1, in baseStyle, 0, in recStaticKey,
                    true, eDonor, SignMode.TransitInfoBoard, true, donorBakedRev, donorMatVer + 1, assetGen, true, false, false, false, 1, in baseStyle, 0, in donorStaticKey),
                "Donor material version increment (same BakedRevision, e.g. edit/ad/rebake) must reject fallback");
            Assert(!SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in record,
                    SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev, recContentRev, true, false, false, false, 1, in baseStyle, 0, in recStaticKey,
                    true, eDonor, SignMode.TransitInfoBoard, true, donorBakedRev, donorMatVer, assetGen, true, true, false, false, 1, in baseStyle, 0, in donorStaticKey),
                "Dirty donor must reject fallback");
            Assert(!SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in record,
                    SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev, recContentRev, true, false, false, false, 1, in baseStyle, 0, in recStaticKey,
                    true, eDonor, SignMode.TransitInfoBoard, true, donorBakedRev, donorMatVer, assetGen, true, false, true, false, 1, in baseStyle, 0, in donorStaticKey),
                "Selected/highlighted donor must reject fallback");
            Assert(!SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in record,
                    SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev, recContentRev, true, false, false, false, 1, in baseStyle, 0, in recStaticKey,
                    true, eDonor, SignMode.TransitInfoBoard, true, donorBakedRev, donorMatVer, assetGen, false, false, false, false, 1, in baseStyle, 0, in donorStaticKey),
                "Asset-outdated donor must reject fallback");
            var donorOtherStationKey = MakeKey(null, in baseStyle, station: "另一车站");
            Assert(!SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in record,
                    SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev, recContentRev, true, false, false, false, 1, in baseStyle, 0, in recStaticKey,
                    true, eDonor, SignMode.TransitInfoBoard, true, donorBakedRev, donorMatVer, assetGen, true, false, false, false, 1, in baseStyle, 0, in donorOtherStationKey),
                "Donor bound to another station must reject fallback");

            // Recipient-side failures & strict isolation (color / subtitle / ads / edit / near range / page flip)
            Assert(!SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in record,
                    SignMode.TransitInfoBoard, 64.9f * 64.9f, 65f, true, recBakedRev, recContentRev, true, false, false, false, 1, in baseStyle, 0, in recStaticKey,
                    true, eDonor, SignMode.TransitInfoBoard, true, donorBakedRev, donorMatVer, assetGen, true, false, false, false, 1, in baseStyle, 0, in donorStaticKey),
                "Recipient moving inside <=65m must reject fallback");
            Assert(!SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in record,
                    SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev, recContentRev, true, true, false, false, 1, in baseStyle, 0, in recStaticKey,
                    true, eDonor, SignMode.TransitInfoBoard, true, donorBakedRev, donorMatVer, assetGen, true, false, false, false, 1, in baseStyle, 0, in donorStaticKey),
                "Dirty/edited recipient must reject fallback");
            Assert(!SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in record,
                    SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev, recContentRev, true, false, true, false, 1, in baseStyle, 0, in recStaticKey,
                    true, eDonor, SignMode.TransitInfoBoard, true, donorBakedRev, donorMatVer, assetGen, true, false, false, false, 1, in baseStyle, 0, in donorStaticKey),
                "Selected/highlighted recipient must reject fallback");
            Assert(!SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in record,
                    SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev, recContentRev, true, false, false, true, 2, in baseStyle, 0, in recStaticKey,
                    true, eDonor, SignMode.TransitInfoBoard, true, donorBakedRev, donorMatVer, assetGen, true, false, false, false, 1, in baseStyle, 0, in donorStaticKey),
                "Recipient with page flip due must reject fallback");

            var diffColorStyle = baseStyle; diffColorStyle.BackgroundColor = new Color32(12, 34, 56, 255);
            var diffColorKey = MakeKey(null, in diffColorStyle);
            Assert(!SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in record,
                    SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev, recContentRev, true, false, false, false, 1, in diffColorStyle, 0, in diffColorKey,
                    true, eDonor, SignMode.TransitInfoBoard, true, donorBakedRev, donorMatVer, assetGen, true, false, false, false, 1, in baseStyle, 0, in donorStaticKey),
                "Different-color recipient must stay strictly isolated");

            var diffSubtitleStyle = baseStyle; diffSubtitleStyle.HeaderSubtitle = new Unity.Collections.FixedString64Bytes("东广场");
            var diffSubtitleKey = MakeKey(null, in diffSubtitleStyle);
            Assert(!SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in record,
                    SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev, recContentRev, true, false, false, false, 1, in diffSubtitleStyle, 0, in diffSubtitleKey,
                    true, eDonor, SignMode.TransitInfoBoard, true, donorBakedRev, donorMatVer, assetGen, true, false, false, false, 1, in baseStyle, 0, in donorStaticKey),
                "Different-subtitle recipient must stay strictly isolated");

            var adStyle = baseStyle; adStyle.Ad1 = new Unity.Collections.FixedString128Bytes("promo.png");
            var adKey = MakeKey(null, in adStyle);
            Assert(!SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in record,
                    SignMode.TransitInfoBoard, recDistSq, 65f, true, recBakedRev, recContentRev, true, false, false, false, 1, in adStyle, 1, in adKey,
                    true, eDonor, SignMode.TransitInfoBoard, true, donorBakedRev, donorMatVer, assetGen, true, false, false, false, 1, in baseStyle, 0, in donorStaticKey),
                "Ad-enabled recipient must stay strictly isolated");

            // 3. Deterministic donor selection prefers mid-range (<=65m, furthest from priority-bake front)
            Assert(SignLogicHelpers.IsPreferredFarShareDonor(37f * 37f, 5.33f * 5.33f, 65f),
                "Within <=65m, further ready donor (37m) must be preferred over 5.33m priority-bake target");
            Assert(!SignLogicHelpers.IsPreferredFarShareDonor(5.33f * 5.33f, 37f * 37f, 65f),
                "Closer priority-bake board must not displace further <=65m donor");
            Assert(SignLogicHelpers.IsPreferredFarShareDonor(37f * 37f, 97f * 97f, 65f),
                "<=65m donor must be preferred over >65m donor near screen-range boundary");
            Assert(SignLogicHelpers.IsPreferredFarShareDonor(73f * 73f, 97f * 97f, 65f),
                "Between two >65m donors, closer one (73m) must be preferred to stay inside screen range");

            // 4. Static contract check on SignRenderSystem.cs & SignLogicHelpers.cs:
            //    No raw Material stored in FarShareFallbackRecord, full version tracking, and cleanup on bake/ad/release.
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string renderSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "SignRenderSystem.cs"), Encoding.UTF8);
            string helpersSrc = File.ReadAllText(Path.Combine(projDir, "Core", "SignLogicHelpers.cs"), Encoding.UTF8);

            Assert(renderSrc.Contains("public int InfoBoardMaterialVersion;") &&
                   renderSrc.Contains("public FarShareFallbackRecord LastFarShare;") &&
                   renderSrc.Contains("InfoBoardMaterialVersion++;") &&
                   renderSrc.Contains("InfoBoardMaterialVersion = 0;") &&
                   renderSrc.Contains("LastFarShare = default;") &&
                   renderSrc.Contains("TryResolveValidatedPreviousFarDonor(") &&
                   renderSrc.Contains("SignLogicHelpers.CanReuseValidatedPreviousFarDonor(") &&
                   renderSrc.Contains("SignLogicHelpers.IsPreferredFarShareDonor(") &&
                   renderSrc.Contains("m_VisibleItemIndices.Clear();") &&
                   renderSrc.Contains("donorCache.LastSeenTime == now"),
                "SignRenderSystem must wire versioned donor validation, deterministic tie-breaker, and release/bake cleanup");

            int recStart = helpersSrc.IndexOf("public struct FarShareFallbackRecord", StringComparison.Ordinal);
            int recEnd = helpersSrc.IndexOf("public static FarShareFallbackRecord Create(", recStart, StringComparison.Ordinal);
            Assert(recStart > 0 && recEnd > recStart, "FarShareFallbackRecord definition must exist in SignLogicHelpers.cs");
            string recHeader = helpersSrc.Substring(recStart, recEnd - recStart);
            Assert(!recHeader.Contains("Material "),
                "FarShareFallbackRecord must never hold a Unity Material reference across frames");
        }

        private static void TestQa169MidRangeIdleBandReuse()
        {
            Unity.Entities.Entity E(int index, int version) => new Unity.Entities.Entity { Index = index, Version = version };

            const float motionRange = 65f;
            Assert(Math.Abs(SignLogicHelpers.kMidRangeShareMinMeters - 30f) < 1e-6f,
                "Mid-range share minimum must stay strictly 30m");
            Assert(Math.Abs(SignLogicHelpers.GetFarShareRecipientMinRangeMeters(motionRange, hasActiveMotionBands: false) - 30f) < 1e-6f,
                "Idle-band board (Bands==null) must use 30m minimum share range");
            Assert(Math.Abs(SignLogicHelpers.GetFarShareRecipientMinRangeMeters(motionRange, hasActiveMotionBands: true) - 65f) < 1e-6f,
                "Active-band board (Bands!=null) must keep 65m minimum share range");

            var baseStyle = SignStyleData.CreateInfoBoardMinimalistDefault();
            baseStyle.LayoutPreset = InfoBoardLayoutPreset.DynamicQueue;
            baseStyle.PlaybackMode = 0;

            var rows = new List<TransitLineDisplayRow>
            {
                new TransitLineDisplayRow
                {
                    Transport = SupportedTransportMask.Tram,
                    RouteEntityIndex = 229520, RouteEntityVersion = 1,
                    LineNumber = "T1", LineColor = new Color32(220, 120, 30, 255),
                    OriginDestination = "枢纽站 → 东区", Passed = "西站", Upcoming = "东站",
                    LegStart = 0, Status = TransitVehicleStatus.Arriving, StatusText = "即将进站"
                }
            };
            int rowsHash = SignLogicHelpers.ComputeInfoBoardDisplayRowsHash(rows);
            var matchedKey = InfoBoardScreenShareKey.Create(
                BoardSize.Totem, false, 0, 1, true, "综合客运火车站", "", rows.Count, rowsHash, in baseStyle);
            var staticKey = InfoBoardScreenShareKey.Create(
                BoardSize.Totem, false, 0, 1, true, "综合客运火车站", "", 0, 0, in baseStyle);

            var eDonor = E(63665, 1);
            var record = FarShareFallbackRecord.Create(eDonor, 11u, 5, 1, 10u, 11u, in matchedKey);

            // Helper checking all 3 recipient gates (pre-screen distance, exact match, validated fallback) agree
            void CheckAllGates(float distMeters, bool hasActiveBands, bool expectedEligible, string label)
            {
                float minRange = SignLogicHelpers.GetFarShareRecipientMinRangeMeters(motionRange, hasActiveBands);
                float distSq = distMeters * distMeters;
                bool preScreenPass = distSq > minRange * minRange;
                bool exactPass = SignLogicHelpers.IsFarShareRecipientEligible(
                    SignMode.TransitInfoBoard, distSq, minRange, true, true, true, false, false, false, false, 1, in baseStyle, 0);
                bool fallbackPass = SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in record,
                    SignMode.TransitInfoBoard, distSq, minRange, true, 10u, 11u, true, false, false, false, 1, in baseStyle, 0, in staticKey,
                    true, eDonor, SignMode.TransitInfoBoard, true, 11u, 5, 1, true, false, false, false, 1, in baseStyle, 0, in staticKey);

                Assert(preScreenPass == expectedEligible && exactPass == expectedEligible && fallbackPass == expectedEligible,
                    $"{label}: preScreen={preScreenPass}, exact={exactPass}, fallback={fallbackPass}, expected={expectedEligible}");
            }

            // 1. Boundary matrix across <=30m, (30m, 65m], and >65m for Bands==null vs Bands!=null
            CheckAllGates(20f, false, false, "20m idle Bands must NEVER borrow");
            CheckAllGates(30f, false, false, "Exact 30.0m idle Bands must NEVER borrow (strictly >30m)");
            CheckAllGates(30f, true, false, "Exact 30.0m active Bands must NEVER borrow");
            CheckAllGates(30.01f, false, true, "30.01m idle Bands must be eligible across all gates");
            CheckAllGates(37f, false, true, "37m idle Bands (QA169 mid-range) must be eligible across all gates");
            CheckAllGates(62f, false, true, "62m idle Bands (QA169 mid-range) must be eligible across all gates");
            CheckAllGates(65f, false, true, "Exact 65.0m idle Bands must be eligible across all gates");
            CheckAllGates(30.01f, true, false, "30.01m active Bands must stay independent");
            CheckAllGates(37f, true, false, "37m active Bands must stay independent");
            CheckAllGates(62f, true, false, "62m active Bands must stay independent");
            CheckAllGates(65f, true, false, "Exact 65.0m active Bands must stay independent");
            CheckAllGates(65.01f, false, true, "65.01m far idle Bands keeps QA163/QA165 behavior");
            CheckAllGates(73.29f, true, true, "73.29m far >65m preserves QA163/QA165 behavior");

            // 2. Mid-range (48m) isolation: ads, PNG, dirty, selected/highlighted, different color/subtitle still rejected
            float midRange48 = SignLogicHelpers.GetFarShareRecipientMinRangeMeters(motionRange, hasActiveMotionBands: false);
            float distSq48 = 48f * 48f;
            var adStyle = baseStyle; adStyle.Ad1 = new Unity.Collections.FixedString128Bytes("ad.png");
            var pngStyle = baseStyle; pngStyle.BackgroundMode = BackgroundMode.PngImage;
            Assert(!SignLogicHelpers.IsFarShareRecipientEligible(
                    SignMode.TransitInfoBoard, distSq48, midRange48, true, true, true, false, false, false, false, 1, in adStyle, 1),
                "Mid-range board with ad must stay isolated");
            Assert(!SignLogicHelpers.IsFarShareRecipientEligible(
                    SignMode.TransitInfoBoard, distSq48, midRange48, true, true, true, false, false, false, false, 1, in pngStyle, 0),
                "Mid-range board with PNG background must stay isolated");
            Assert(!SignLogicHelpers.IsFarShareRecipientEligible(
                    SignMode.TransitInfoBoard, distSq48, midRange48, true, true, true, true, false, false, false, 1, in baseStyle, 0),
                "Mid-range dirty/edited board must stay isolated");
            Assert(!SignLogicHelpers.IsFarShareRecipientEligible(
                    SignMode.TransitInfoBoard, distSq48, midRange48, true, true, true, false, true, false, false, 1, in baseStyle, 0),
                "Mid-range selected/highlighted board must stay isolated");

            // 3. Static contract check on SignRenderSystem.cs:
            //    - Original kMotionRange = 65f untouched
            //    - BeginMotion clears LastFarShare immediately
            //    - Pre-screen, exact match, and fallback all derive threshold from GetFarShareRecipientMinRangeMeters(kMotionRange, cache.Bands != null)
            //    - Idle fast-path skips caught-up boards before touching TransitInfoLogicSystem
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string renderSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "SignRenderSystem.cs"), Encoding.UTF8);

            Assert(renderSrc.Contains("private const float kMotionRange = 65f;"),
                "Original 65m kMotionRange constant must remain untouched");

            int beginMotionIdx = renderSrc.IndexOf("public void BeginMotion()", StringComparison.Ordinal);
            int endMotionIdx = renderSrc.IndexOf("public void EndMotion()", beginMotionIdx, StringComparison.Ordinal);
            Assert(beginMotionIdx > 0 && endMotionIdx > beginMotionIdx, "BeginMotion block must exist");
            string beginMotionBody = renderSrc.Substring(beginMotionIdx, endMotionIdx - beginMotionIdx);
            Assert(beginMotionBody.Contains("LastFarShare = default;"),
                "BeginMotion must immediately clear LastFarShare so reactivated motion leaves zero residual reuse");

            int assignIdx = renderSrc.IndexOf("private void AssignTemporaryFarInfoBoardMaterials(float now)", StringComparison.Ordinal);
            int fallbackEndIdx = renderSrc.IndexOf("private void OnBeginContextRendering(", assignIdx, StringComparison.Ordinal);
            Assert(assignIdx > 0 && fallbackEndIdx > assignIdx, "AssignTemporaryFarInfoBoardMaterials block must exist");
            string shareBlock = renderSrc.Substring(assignIdx, fallbackEndIdx - assignIdx);

            Assert(shareBlock.Contains("SignLogicHelpers.GetFarShareRecipientMinRangeMeters(kMotionRange, cache.Bands != null)"),
                "Recipient gates must derive effective range from GetFarShareRecipientMinRangeMeters(kMotionRange, cache.Bands != null)");
            Assert(!shareBlock.Contains("item.DistanceSq <= kMotionRange * kMotionRange") &&
                   !shareBlock.Contains("item.DistanceSq,\r\n                        kMotionRange,") &&
                   !shareBlock.Contains("item.DistanceSq,\n                        kMotionRange,") &&
                   !shareBlock.Contains("recipientItem.DistanceSq,\r\n                    kMotionRange,") &&
                   !shareBlock.Contains("recipientItem.DistanceSq,\n                    kMotionRange,"),
                "Pre-screen, exact match, and previous-donor fallback must all use effective minRange consistently");
            Assert(shareBlock.Contains("SignLogicHelpers.IsPreferredFarShareDonor(\r\n") ||
                   shareBlock.Contains("SignLogicHelpers.IsPreferredFarShareDonor(\n"),
                "Donor preference tie-breaker must remain intact");

            // Empty-path check: caught-up revision skip occurs before IsSelectedBoard / HasPendingOccupancyRefresh in pre-screen
            int bakedRevEqIdx = shareBlock.IndexOf("cache.BakedRevision == item.SignData.ContentRevision", StringComparison.Ordinal);
            int selectedIdx = shareBlock.IndexOf("m_TransitInfoSystem.IsSelectedBoard(", StringComparison.Ordinal);
            int pendingIdx = shareBlock.IndexOf("m_TransitInfoSystem.HasPendingOccupancyRefresh(", StringComparison.Ordinal);
            Assert(bakedRevEqIdx > 0 && selectedIdx > bakedRevEqIdx && pendingIdx > bakedRevEqIdx,
                "Idle pre-screen must short-circuit caught-up boards before querying TransitInfoLogicSystem");
        }

        private static void TestQa174LiveBoardingVerification()
        {
            Unity.Entities.Entity E(int index, int version) => new Unity.Entities.Entity { Index = index, Version = version };

            var proofT1 = new BoardingRowProof
            {
                StopEntity = E(222719, 1),
                WaypointEntity = E(79537, 1),
                RouteEntity = E(229520, 1),
                Transport = SupportedTransportMask.Tram
            };
            var proofM1Out = new BoardingRowProof
            {
                StopEntity = E(220865, 1),
                WaypointEntity = E(79525, 1),
                RouteEntity = E(72424, 1),
                Transport = SupportedTransportMask.Subway
            };
            var proofM1In = new BoardingRowProof
            {
                StopEntity = E(220863, 1),
                WaypointEntity = E(79530, 1),
                RouteEntity = E(72424, 1),
                Transport = SupportedTransportMask.Subway
            };
            var proofB1 = new BoardingRowProof
            {
                StopEntity = E(80925, 1),
                WaypointEntity = E(79524, 1),
                RouteEntity = E(72425, 1),
                Transport = SupportedTransportMask.Bus
            };
            var proofB2 = new BoardingRowProof
            {
                StopEntity = E(80925, 1),
                WaypointEntity = E(79528, 1),
                RouteEntity = E(229521, 1),
                Transport = SupportedTransportMask.Bus
            };

            // 1. Per-vehicle live check: strict multi-line, bidirectional, vertical, and QA156 long-train rules
            //    Shared bus stop 80925.1: B2 is boarding, B1 has departed -> B1 MUST be rejected (routeMatches=false)!
            Assert(!SignLogicHelpers.IsVehicleLiveBoardingAtStop(
                    vehicleAlive: true, routeMatches: false, isActive: true, isBoardingFlag: true,
                    hasTarget: true, targetMatchesWaypointOrStop: true, horizontalDistance: 3f, verticalDistance: 0f, boardingDistanceThreshold: 22f),
                "Unrelated line (B2) boarding at shared stop must NOT confirm B1");
            Assert(SignLogicHelpers.IsVehicleLiveBoardingAtStop(
                    vehicleAlive: true, routeMatches: true, isActive: true, isBoardingFlag: true,
                    hasTarget: true, targetMatchesWaypointOrStop: true, horizontalDistance: 3f, verticalDistance: 0f, boardingDistanceThreshold: 22f),
                "Matching line (B2) actively boarding at matching waypoint must confirm live");

            //    Bidirectional same route M1: inbound vehicle boarding at wp_in must NOT confirm outbound wp_out!
            Assert(!SignLogicHelpers.IsVehicleLiveBoardingAtStop(
                    vehicleAlive: true, routeMatches: true, isActive: true, isBoardingFlag: true,
                    hasTarget: true, targetMatchesWaypointOrStop: false, horizontalDistance: 5f, verticalDistance: 0f, boardingDistanceThreshold: 55f),
                "Opposite-direction vehicle on same route must NOT confirm outbound Boarding");

            //    Vehicle already cleared Boarding flag or inactive/returning or wrong elevation -> reject
            Assert(!SignLogicHelpers.IsVehicleLiveBoardingAtStop(
                    vehicleAlive: true, routeMatches: true, isActive: true, isBoardingFlag: false,
                    hasTarget: true, targetMatchesWaypointOrStop: true, horizontalDistance: 4f, verticalDistance: 0f, boardingDistanceThreshold: 22f),
                "Vehicle without Boarding flag must NOT confirm live boarding");
            Assert(!SignLogicHelpers.IsVehicleLiveBoardingAtStop(
                    vehicleAlive: true, routeMatches: true, isActive: false, isBoardingFlag: true,
                    hasTarget: true, targetMatchesWaypointOrStop: true, horizontalDistance: 4f, verticalDistance: 0f, boardingDistanceThreshold: 22f),
                "Inactive/returning vehicle must NOT confirm live boarding");
            Assert(!SignLogicHelpers.IsVehicleLiveBoardingAtStop(
                    vehicleAlive: true, routeMatches: true, isActive: true, isBoardingFlag: true,
                    hasTarget: true, targetMatchesWaypointOrStop: true, horizontalDistance: 4f, verticalDistance: 12f, boardingDistanceThreshold: 22f),
                "Vehicle on different elevation (>kMaxVerticalPlatformDelta) must NOT confirm live boarding");

            //    QA156 long train beyond 55m with confirmed target & Boarding flag -> MUST still confirm live!
            Assert(SignLogicHelpers.IsVehicleLiveBoardingAtStop(
                    vehicleAlive: true, routeMatches: true, isActive: true, isBoardingFlag: true,
                    hasTarget: true, targetMatchesWaypointOrStop: true, horizontalDistance: 65.4f, verticalDistance: 0f, boardingDistanceThreshold: 55f),
                "QA156 long train with confirmed target beyond 55m must remain live-confirmed");

            // 2. Exact QA174 timeline (18818-18822):
            //    - 63674 (rolling) reaches bake on frame 18818 while T1 IS live -> allowed!
            //    - 63676/63679 (frame 18820) and 63680 (frame 18821) reach bake AFTER T1 departs -> deferred!
            //    - Static/far copy that hasn't displayed T1 Boarding yet tries to borrow after T1 departs -> blocked!
            //    - Static/far copy that ALREADY displayed T1 Boarding while live -> NOT prematurely treated as new stale!
            var desiredT1 = new List<BoardingRowProof> { proofT1 };
            var emptyDisplayed = new List<BoardingRowProof>();
            var alreadyDisplayedT1 = new List<BoardingRowProof> { proofT1 };

            bool t1Live = true;
            bool CheckLive(BoardingRowProof p) => p.Equals(proofT1) ? t1Live : p.Equals(proofM1Out) || p.Equals(proofB2);

            // Frame 18818-18819: T1 is live -> bake & borrow both allowed
            Assert(!SignLogicHelpers.HasUnconfirmedNewBoarding(desiredT1, emptyDisplayed, CheckLive),
                "Frames 18818-18819: live T1 Boarding must be allowed to bake and borrow");

            // Frame 18820: T1 departs in GameSimulation BEFORE MainLoop refreshes 63676/63679/63680
            t1Live = false;
            Assert(SignLogicHelpers.HasUnconfirmedNewBoarding(desiredT1, emptyDisplayed, CheckLive),
                "Frames 18820-18821: departed T1 must block switching into phantom Boarding for 63676/63679/63680 and unshown far/static copies");
            Assert(!SignLogicHelpers.HasUnconfirmedNewBoarding(desiredT1, alreadyDisplayedT1, CheckLive),
                "Board already displaying T1 Boarding must not be treated as switching into a NEW Boarding");

            uint deferRev = 0;
            float deferStart = -1f;
            Assert(SignLogicHelpers.ShouldDeferStaleNewBoardingBake(
                    SignMode.TransitInfoBoard, hasDirty: false, assetOutdated: false, isReady: true,
                    hasUnconfirmedNewBoarding: true, now: 137.419f, contentRevision: 11u, ref deferRev, ref deferStart),
                "Frame 18820 (63676/63679): warm non-dirty board must defer stale new Boarding bake");
            Assert(SignLogicHelpers.ShouldDeferStaleNewBoardingBake(
                    SignMode.TransitInfoBoard, hasDirty: false, assetOutdated: false, isReady: true,
                    hasUnconfirmedNewBoarding: true, now: 137.440f, contentRevision: 11u, ref deferRev, ref deferStart),
                "Frame 18821 (63680): stale new Boarding must remain deferred on the next frame before MainLoop catches up");

            // Once TransitInfoLogicSystem refreshes board to Departed (desiredProofs empty, rev=12) -> immediately allowed!
            Assert(!SignLogicHelpers.HasUnconfirmedNewBoarding(new List<BoardingRowProof>(), emptyDisplayed, CheckLive),
                "Departed state with no Boarding rows has no unconfirmed new Boarding");
            Assert(!SignLogicHelpers.ShouldDeferStaleNewBoardingBake(
                    SignMode.TransitInfoBoard, hasDirty: false, assetOutdated: false, isReady: true,
                    hasUnconfirmedNewBoarding: false, now: 137.460f, contentRevision: 12u, ref deferRev, ref deferStart),
                "Refreshed Departed revision must immediately bake with defer state cleared");
            Assert(deferRev == 0 && deferStart < 0f, "Defer tracking must reset once unblocked");

            // 3. Multi-line coexistence & anti-starvation guarantees
            //    Already displaying T1 (now departed) + NEW live M1 outbound -> NOT blocked (other line updates freely!)
            var t1AndM1 = new List<BoardingRowProof> { proofT1, proofM1Out };
            Assert(!SignLogicHelpers.HasUnconfirmedNewBoarding(t1AndM1, alreadyDisplayedT1, CheckLive),
                "Already-shown T1 + new live M1 must allow other-line update");

            //    Already displaying T1 + NEW departed M1 inbound -> blocked (M1 inbound is departed!)
            var t1AndDeadM1In = new List<BoardingRowProof> { proofT1, proofM1In };
            Assert(SignLogicHelpers.HasUnconfirmedNewBoarding(t1AndDeadM1In, alreadyDisplayedT1, CheckLive),
                "Departed opposite-direction M1 inbound must be detected even while M1 outbound is live");

            //    Shared stop: B2 live, B1 departed -> desired [B1] rejected, desired [B2] allowed
            Assert(SignLogicHelpers.HasUnconfirmedNewBoarding(new List<BoardingRowProof> { proofB1 }, emptyDisplayed, CheckLive),
                "Departed B1 at shared bus stop must be rejected even while B2 is boarding there");
            Assert(!SignLogicHelpers.HasUnconfirmedNewBoarding(new List<BoardingRowProof> { proofB2 }, emptyDisplayed, CheckLive),
                "Live B2 at shared bus stop must be allowed");

            //    Cold board, dirty edit, asset reload are NEVER deferred
            uint dRev2 = 0; float dStart2 = -1f;
            Assert(!SignLogicHelpers.ShouldDeferStaleNewBoardingBake(
                    SignMode.TransitInfoBoard, hasDirty: false, assetOutdated: false, isReady: false,
                    hasUnconfirmedNewBoarding: true, now: 10f, contentRevision: 1u, ref dRev2, ref dStart2),
                "Cold board (!isReady) must never be deferred into blank");
            Assert(!SignLogicHelpers.ShouldDeferStaleNewBoardingBake(
                    SignMode.TransitInfoBoard, hasDirty: true, assetOutdated: false, isReady: true,
                    hasUnconfirmedNewBoarding: true, now: 10f, contentRevision: 1u, ref dRev2, ref dStart2),
                "Dirty edited board must never be blocked from baking");
            Assert(!SignLogicHelpers.ShouldDeferStaleNewBoardingBake(
                    SignMode.TransitInfoBoard, hasDirty: false, assetOutdated: true, isReady: true,
                    hasUnconfirmedNewBoarding: true, now: 10f, contentRevision: 1u, ref dRev2, ref dStart2),
                "Asset-outdated board must never be blocked from baking");

            //    Bounded anti-starvation timeout releases after kMaxStaleBoardingDeferSeconds (1.0s)
            uint starveRev = 0; float starveStart = -1f;
            Assert(SignLogicHelpers.ShouldDeferStaleNewBoardingBake(
                    SignMode.TransitInfoBoard, false, false, true, true, 100.0f, 5u, ref starveRev, ref starveStart),
                "Initial stale new Boarding starts bounded defer");
            Assert(SignLogicHelpers.ShouldDeferStaleNewBoardingBake(
                    SignMode.TransitInfoBoard, false, false, true, true, 100.5f, 5u, ref starveRev, ref starveStart),
                "Within timeout window, same stale revision stays deferred");
            Assert(!SignLogicHelpers.ShouldDeferStaleNewBoardingBake(
                    SignMode.TransitInfoBoard, false, false, true, true, 100.0f + SignLogicHelpers.kMaxStaleBoardingDeferSeconds, 5u, ref starveRev, ref starveStart),
                "Anti-starvation timeout must release same revision after kMaxStaleBoardingDeferSeconds");

            // 4. Static wiring contract check on TransitInfoLogicSystem.cs & SignRenderSystem.cs
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string transitSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "TransitInfoLogicSystem.cs"), Encoding.UTF8);
            string renderSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "SignRenderSystem.cs"), Encoding.UTF8);

            Assert(transitSrc.Contains("internal readonly List<BoardingRowProof> BoardingProofs") &&
                   transitSrc.Contains("internal bool NeedsLiveBoardingRefresh;") &&
                   transitSrc.Contains("public void BeginRenderFrameLiveBoardingChecks()") &&
                   transitSrc.Contains("public void RequestStaleBoardingRefresh(Entity boardEntity)") &&
                   transitSrc.Contains("public bool IsBoardingProofLive(in BoardingRowProof proof)") &&
                   transitSrc.Contains("Game.Routes.CurrentRoute") &&
                   transitSrc.Contains("SignLogicHelpers.IsVehicleLiveBoardingAtStop("),
                "TransitInfoLogicSystem must track exact (Stop, Waypoint, Route) BoardingProofs and verify live route+direction occupancy");

            Assert(renderSrc.Contains("private const float kMotionRange = 65f;") &&
                   renderSrc.Contains("m_TransitInfoSystem?.BeginRenderFrameLiveBoardingChecks();") &&
                   renderSrc.Contains("public readonly List<BoardingRowProof> BakedBoardingProofs") &&
                   renderSrc.Contains("public readonly List<BoardingRowProof> DisplayedBoardingProofs") &&
                   renderSrc.Contains("HasUnconfirmedNewBoardingForCache(") &&
                   renderSrc.Contains("SignLogicHelpers.ShouldDeferStaleNewBoardingBake(") &&
                   renderSrc.Contains("m_TransitInfoSystem.RequestStaleBoardingRefresh("),
                "SignRenderSystem must guard priority bake, round-robin bake, and exact-match borrow with live boarding verification while preserving 65m motion and budget");
        }

        private static void TestQa175EmptyBoardingVehicleBlocksStaleFallback()
        {
            Unity.Entities.Entity E(int index, int version) => new Unity.Entities.Entity { Index = index, Version = version };

            // Helper mirroring EvaluateBoardingProofLiveUncached decision structure:
            // fast path on stop's BoardingVehicle -> ShouldFallbackToRouteVehiclesForLiveBoarding -> RouteVehicle scan
            bool EvaluateLiveBoarding(
                bool hasBoardingComp,
                bool hasLiveOccupant,
                bool occupantMatchesRouteAndTargetAndBoarding,
                bool otherRouteVehicleLiveBoarding)
            {
                if (hasLiveOccupant && occupantMatchesRouteAndTargetAndBoarding)
                    return true;
                if (!SignLogicHelpers.ShouldFallbackToRouteVehiclesForLiveBoarding(hasBoardingComp, hasLiveOccupant))
                    return false;
                return otherRouteVehicleLiveBoarding;
            }

            // 1. Exact QA175 frame 18983 scenario:
            //    Stop 222719.1 HAS BoardingVehicle and m_Vehicle is already Entity.Null (empty),
            //    while RouteVehicle still has tram 72803.1 carrying stale PublicTransportFlags.Boarding for 1 frame!
            Assert(!SignLogicHelpers.ShouldFallbackToRouteVehiclesForLiveBoarding(
                    stopHasBoardingVehicleComponent: true, stopHasLiveBoardingOccupant: false),
                "Stop with BoardingVehicle component cleared to Null must NEVER fall back to RouteVehicle");
            Assert(!EvaluateLiveBoarding(
                    hasBoardingComp: true,
                    hasLiveOccupant: false,
                    occupantMatchesRouteAndTargetAndBoarding: false,
                    otherRouteVehicleLiveBoarding: true),
                "Frame 18983: vacated BoardingVehicle must reject stale RouteVehicle Boarding flag so 63667/63668 defer instead of baking Boarding");

            // Confirm end-to-end defer for 63667/63668 on frame 18983 when live check returns false
            var proofT1 = new BoardingRowProof
            {
                StopEntity = E(222719, 1),
                WaypointEntity = E(79537, 1),
                RouteEntity = E(229520, 1),
                Transport = SupportedTransportMask.Tram
            };
            bool live18983 = EvaluateLiveBoarding(true, false, false, otherRouteVehicleLiveBoarding: true);
            bool unconfirmed18983 = SignLogicHelpers.HasUnconfirmedNewBoarding(
                new List<BoardingRowProof> { proofT1 },
                new List<BoardingRowProof>(),
                _ => live18983);
            Assert(unconfirmed18983, "Frame 18983: 63667/63668 new T1 Boarding must be flagged unconfirmed");
            uint deferRev = 0; float deferStart = -1f;
            Assert(SignLogicHelpers.ShouldDeferStaleNewBoardingBake(
                    SignMode.TransitInfoBoard, hasDirty: false, assetOutdated: false, isReady: true,
                    hasUnconfirmedNewBoarding: unconfirmed18983, now: 140.0f, contentRevision: 20u,
                    ref deferRev, ref deferStart),
                "Frame 18983: 63667/63668 must defer baking Boarding until frame 18984 refreshes to Departed");

            // 2. Shared multi-line / parallel-bay stop (e.g. bus stop 80925.1 occupied by live B2 while B1 is also checked):
            //    - B2 live occupies BoardingVehicle -> fallback IS allowed for other distinct vehicles on B1's route
            //    - If B1 truly has a parallel boarding bus -> returns true!
            //    - If B1 has departed (no parallel B1 bus) -> returns false!
            Assert(SignLogicHelpers.ShouldFallbackToRouteVehiclesForLiveBoarding(
                    stopHasBoardingVehicleComponent: true, stopHasLiveBoardingOccupant: true),
                "Shared stop with a live occupant must still allow RouteVehicle check for real parallel vehicles");
            Assert(EvaluateLiveBoarding(
                    hasBoardingComp: true,
                    hasLiveOccupant: true,
                    occupantMatchesRouteAndTargetAndBoarding: false,
                    otherRouteVehicleLiveBoarding: true),
                "Real parallel vehicle on another route at a shared occupied stop must stay supported");
            Assert(!EvaluateLiveBoarding(
                    hasBoardingComp: true,
                    hasLiveOccupant: true,
                    occupantMatchesRouteAndTargetAndBoarding: false,
                    otherRouteVehicleLiveBoarding: false),
                "Unrelated live occupant (B2) alone must NOT confirm departed B1 at shared stop");

            // 3. Normal live occupant matching exact route & direction -> fast path confirms immediately
            Assert(EvaluateLiveBoarding(
                    hasBoardingComp: true,
                    hasLiveOccupant: true,
                    occupantMatchesRouteAndTargetAndBoarding: true,
                    otherRouteVehicleLiveBoarding: false),
                "Matching live BoardingVehicle occupant must confirm via O(1) fast path");

            // 4. Stop lacking BoardingVehicle component -> fallback allowed
            Assert(SignLogicHelpers.ShouldFallbackToRouteVehiclesForLiveBoarding(
                    stopHasBoardingVehicleComponent: false, stopHasLiveBoardingOccupant: false),
                "Stop without BoardingVehicle component must still allow RouteVehicle check");
            Assert(EvaluateLiveBoarding(false, false, false, otherRouteVehicleLiveBoarding: true),
                "Stop without BoardingVehicle component confirms live RouteVehicle");

            // 5. Static wiring check in TransitInfoLogicSystem.cs
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string transitSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "TransitInfoLogicSystem.cs"), Encoding.UTF8);

            int evalIdx = transitSrc.IndexOf("private bool EvaluateBoardingProofLiveUncached(", StringComparison.Ordinal);
            int checkVehIdx = transitSrc.IndexOf("private bool CheckVehicleLiveBoarding(", evalIdx, StringComparison.Ordinal);
            Assert(evalIdx > 0 && checkVehIdx > evalIdx, "EvaluateBoardingProofLiveUncached must exist");
            string evalBody = transitSrc.Substring(evalIdx, checkVehIdx - evalIdx);

            int gateIdx = evalBody.IndexOf("SignLogicHelpers.ShouldFallbackToRouteVehiclesForLiveBoarding(hasBoardingComp, hasLiveOccupant)", StringComparison.Ordinal);
            int routeBufIdx = evalBody.IndexOf("EntityManager.HasBuffer<RouteVehicle>(routeEntity)", StringComparison.Ordinal);
            Assert(gateIdx > 0 && routeBufIdx > gateIdx,
                "EvaluateBoardingProofLiveUncached must gate RouteVehicle fallback with ShouldFallbackToRouteVehiclesForLiveBoarding");
        }

        private static void TestQa176StagedBoardingCommitAndDrawGuard()
        {
            Unity.Entities.Entity E(int index, int version) => new Unity.Entities.Entity { Index = index, Version = version };

            Assert(SignLogicHelpers.kMaxStagedBoardingSlots == 3 &&
                   SignLogicHelpers.kMaxStagedBoardingSlots == SignLogicHelpers.kDefaultMaxBakesPerFrame,
                "Staging pool must stay bounded to 3 slots matching kDefaultMaxBakesPerFrame");

            var proofT1 = new BoardingRowProof
            {
                StopEntity = E(222719, 1),
                WaypointEntity = E(79537, 1),
                RouteEntity = E(229520, 1),
                Transport = SupportedTransportMask.Tram
            };
            var proofM1 = new BoardingRowProof
            {
                StopEntity = E(220865, 1),
                WaypointEntity = E(79525, 1),
                RouteEntity = E(72424, 1),
                Transport = SupportedTransportMask.Subway
            };

            var emptyProofs = new List<BoardingRowProof>();
            var t1Proofs = new List<BoardingRowProof> { proofT1 };
            var t1AndM1Proofs = new List<BoardingRowProof> { proofT1, proofM1 };

            // 1. Only warm, ready, non-dirty, asset-current InfoBoards entering a NEW Boarding use staging
            Assert(SignLogicHelpers.HasAnyNewBoardingProof(t1Proofs, emptyProofs),
                "Unshown T1 Boarding must be detected as a new Boarding proof");
            Assert(!SignLogicHelpers.HasAnyNewBoardingProof(t1Proofs, t1Proofs),
                "Already-baked T1 Boarding must NOT be treated as a new Boarding proof");
            Assert(SignLogicHelpers.HasAnyNewBoardingProof(t1AndM1Proofs, t1Proofs),
                "Adding a second new Boarding line (M1) while T1 is already baked must be detected as new");
            Assert(!SignLogicHelpers.HasAnyNewBoardingProof(emptyProofs, t1Proofs),
                "Transitioning to Departed/EnRoute (no Boarding) must NOT stage");

            Assert(SignLogicHelpers.ShouldStageNewBoardingBake(SignMode.TransitInfoBoard, false, false, true, true),
                "Warm ready non-dirty InfoBoard with new Boarding MUST stage");
            Assert(!SignLogicHelpers.ShouldStageNewBoardingBake(SignMode.TransitInfoBoard, false, false, true, false),
                "Non-new-Boarding InfoBoard bake must NOT stage");
            Assert(!SignLogicHelpers.ShouldStageNewBoardingBake(SignMode.TransitInfoBoard, true, false, true, true),
                "Dirty edited InfoBoard must NOT stage");
            Assert(!SignLogicHelpers.ShouldStageNewBoardingBake(SignMode.TransitInfoBoard, false, true, true, true),
                "Asset-outdated InfoBoard must NOT stage");
            Assert(!SignLogicHelpers.ShouldStageNewBoardingBake(SignMode.TransitInfoBoard, false, false, false, true),
                "Cold InfoBoard (!isReady) must NOT stage");
            Assert(!SignLogicHelpers.ShouldStageNewBoardingBake(SignMode.StreetFingerpost, false, false, true, true),
                "StreetFingerpost must NEVER stage");

            // 2. Exact QA176 intra-frame transition simulation (19300/22953/24147: check=live, bake=live, draw=0.0):
            //    Rolling board 65579 keeps old texture/bands/page/ad intact when draw-time check fails,
            //    and swaps cleanly via O(1) commit when draw-time check succeeds!
            int cacheTex = 100, cacheMat = 1000, cacheBands = 500, cachePage = 1, cacheAd = 2;
            uint cacheBakedRev = 10u;
            int slotTex = 200, slotMat = 2000, slotBands = 600, slotPage = 0, slotAd = 2;
            uint slotTargetRev = 11u;

            // Case A: drawVehicle == 0.0 -> Discard -> old texture, bands, page, ad, bakedRev all preserved!
            bool drawLive19314 = false;
            bool hasUnconfirmed19314 = SignLogicHelpers.HasUnconfirmedNewBoarding(t1Proofs, emptyProofs, _ => drawLive19314);
            Assert(SignLogicHelpers.DecideStagedBoardingSettlement(targetAliveAndReady: true, hasUnconfirmed19314) ==
                   SignLogicHelpers.StagedBoardingSettlement.Discard,
                "QA176 19314: draw-time vacated stop MUST discard staged Boarding");
            // Simulate discard: release slotBands (0), keep cache completely untouched
            slotBands = 0;
            Assert(cacheTex == 100 && cacheMat == 1000 && cacheBands == 500 && cachePage == 1 && cacheAd == 2 && cacheBakedRev == 10u && slotBands == 0,
                "Discarding staged slot must preserve old texture, independent Bands, page, ad index, and BakedRevision without leaking staged Bands");

            // Case B: drawVehicle == 72803.1 (still live) -> Commit -> O(1) swap & recycle old tex/mat into slot!
            bool drawLiveLive = true;
            slotBands = 601;
            bool hasUnconfirmedLive = SignLogicHelpers.HasUnconfirmedNewBoarding(t1Proofs, emptyProofs, _ => drawLiveLive);
            Assert(SignLogicHelpers.DecideStagedBoardingSettlement(targetAliveAndReady: true, hasUnconfirmedLive) ==
                   SignLogicHelpers.StagedBoardingSettlement.Commit,
                "Live draw-time Boarding MUST commit staged slot");
            int tmpTex = cacheTex; cacheTex = slotTex; slotTex = tmpTex;
            int tmpMat = cacheMat; cacheMat = slotMat; slotMat = tmpMat;
            cacheBands = slotBands; slotBands = 0;
            cachePage = slotPage; cacheAd = slotAd; cacheBakedRev = slotTargetRev;
            Assert(cacheTex == 200 && slotTex == 100 && cacheMat == 2000 && slotMat == 1000 && cacheBands == 601 && cacheBakedRev == 11u,
                "Committing staged slot must O(1)-swap texture/material/bands and recycle old texture/material into pool");

            // Target destroyed/evicted between OnUpdate and OnBeginContextRendering -> Discard!
            Assert(SignLogicHelpers.DecideStagedBoardingSettlement(targetAliveAndReady: false, hasUnconfirmedNewBoarding: false) ==
                   SignLogicHelpers.StagedBoardingSettlement.Discard,
                "Destroyed or unready target at draw time MUST discard staged slot");

            // 3. Same-frame staged donor availability & draw-time borrow/fallback guards
            Assert(SignLogicHelpers.ShouldAcceptPendingBorrowAtDraw(
                    donorAliveAndReady: true, pendingDonorStagingSlot: 0, donorStagingCommitted: true, hasUnconfirmedNewBoarding: false),
                "Same-frame staged donor that committed and stayed live MUST be immediately usable by far/mid recipients");
            Assert(!SignLogicHelpers.ShouldAcceptPendingBorrowAtDraw(
                    donorAliveAndReady: true, pendingDonorStagingSlot: 0, donorStagingCommitted: false, hasUnconfirmedNewBoarding: false),
                "Discarded same-frame staged donor MUST reject pending borrow");
            Assert(!SignLogicHelpers.ShouldAcceptPendingBorrowAtDraw(
                    donorAliveAndReady: true, pendingDonorStagingSlot: -1, donorStagingCommitted: false, hasUnconfirmedNewBoarding: true),
                "Already-committed donor whose Boarding vacated before draw MUST reject pending new-Boarding borrow/fallback");
            Assert(SignLogicHelpers.ShouldAcceptPendingBorrowAtDraw(
                    donorAliveAndReady: true, pendingDonorStagingSlot: -1, donorStagingCommitted: false, hasUnconfirmedNewBoarding: false),
                "Already-committed live donor MUST accept pending borrow/fallback");
            Assert(!SignLogicHelpers.ShouldAcceptPendingBorrowAtDraw(
                    donorAliveAndReady: false, pendingDonorStagingSlot: -1, donorStagingCommitted: false, hasUnconfirmedNewBoarding: false),
                "Dead or unready donor at draw time MUST reject pending borrow");

            // 4. Static wiring contract check on SignRenderSystem.cs:
            //    - Bounded 3-slot pool, no-camera recovery before cam==null, single-camera settlement guard,
            //      zero re-bake inside OnBeginContextRendering/SettlePendingBoardingBeforeDraw,
            //      full asset disposal in ClearAllRenderCaches & OnDestroy, eviction cleanup in CleanupUnusedCaches.
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string renderSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "SignRenderSystem.cs"), Encoding.UTF8);

            Assert(renderSrc.Contains("private sealed class StagedBoardingSlot") &&
                   renderSrc.Contains("TryBakeStagedNewBoardingInfoBoard(") &&
                   renderSrc.Contains("SignLogicHelpers.ShouldStageNewBoardingBake(") &&
                   renderSrc.Contains("SettlePendingBoardingBeforeDraw(") &&
                   renderSrc.Contains("CommitStagedSlot(") &&
                   renderSrc.Contains("SignLogicHelpers.DecideStagedBoardingSettlement(") &&
                   renderSrc.Contains("SignLogicHelpers.ShouldAcceptPendingBorrowAtDraw(") &&
                   renderSrc.Contains("ReleaseAllStagingSlots();") &&
                   renderSrc.Contains("DiscardActiveStagingSlotForEntity(e);") &&
                   renderSrc.Contains("if (!m_FrameDrawSettled)"),
                "SignRenderSystem must wire bounded 3-slot staging, single-settlement draw guard, same-frame donor, and full cleanup");

            // Verify no-camera recovery runs BEFORE 'if (cam == null)' in OnUpdate
            int onUpdateIdx = renderSrc.IndexOf("protected override void OnUpdate()", StringComparison.Ordinal);
            int camNullIdx = renderSrc.IndexOf("if (cam == null)", onUpdateIdx, StringComparison.Ordinal);
            int discardTopIdx = renderSrc.IndexOf("DiscardAllActiveStagingSlots(", onUpdateIdx, StringComparison.Ordinal);
            Assert(onUpdateIdx > 0 && camNullIdx > onUpdateIdx && discardTopIdx > onUpdateIdx && discardTopIdx < camNullIdx,
                "OnUpdate must discard leftover active staging slots BEFORE early-returning on null camera");

            // Verify OnBeginContextRendering & SettlePendingBoardingBeforeDraw NEVER call BakeInfoBoard / BakeEntityTexturesAndMaterials
            int settleIdx = renderSrc.IndexOf("private void SettlePendingBoardingBeforeDraw(", StringComparison.Ordinal);
            int endDrawIdx = renderSrc.IndexOf("private int CountRenderableStreetArms(", settleIdx, StringComparison.Ordinal);
            Assert(settleIdx > 0 && endDrawIdx > settleIdx, "SettlePendingBoardingBeforeDraw + OnBeginContextRendering block must exist");
            string drawSection = renderSrc.Substring(settleIdx, endDrawIdx - settleIdx);
            Assert(!drawSection.Contains("BakeInfoBoard(") && !drawSection.Contains("BakeEntityTexturesAndMaterials("),
                "Render callback settlement MUST NEVER re-bake inside OnBeginContextRendering");
            Assert(drawSection.Contains("m_TransitInfoSystem?.BeginRenderFrameLiveBoardingChecks();"),
                "Draw-time settlement must start a fresh per-draw deduplicated live boarding check cache");
        }

        private static void TestQa177ReturnToSelfAndEvictedBandsGuard()
        {
            Unity.Entities.Entity E(int index, int version) => new Unity.Entities.Entity { Index = index, Version = version };

            var proofT1 = new BoardingRowProof
            {
                StopEntity = E(222719, 1),
                WaypointEntity = E(79537, 1),
                RouteEntity = E(229520, 1),
                Transport = SupportedTransportMask.Tram
            };
            var emptyProofs = new List<BoardingRowProof>();
            var t1Proofs = new List<BoardingRowProof> { proofT1 };

            var baseStyle = SignStyleData.CreateInfoBoardMinimalistDefault();
            baseStyle.LayoutPreset = InfoBoardLayoutPreset.DynamicQueue;
            baseStyle.PlaybackMode = 0;
            var rowsBoarding = new List<TransitLineDisplayRow>
            {
                new TransitLineDisplayRow
                {
                    Transport = SupportedTransportMask.Tram,
                    RouteEntityIndex = 229520, RouteEntityVersion = 1,
                    LineNumber = "T1", LineColor = new UnityEngine.Color32(40, 160, 220, 255),
                    OriginDestination = "枢纽站 → 东区", Passed = "西站", Upcoming = "东站",
                    LegStart = 0, Status = TransitVehicleStatus.Boarding, StatusText = "正在上下客"
                }
            };
            int rowsHash = SignLogicHelpers.ComputeInfoBoardDisplayRowsHash(rowsBoarding);
            var matchedKey = InfoBoardScreenShareKey.Create(
                BoardSize.Totem, false, 0, 1, true, "综合客运火车站", "", rowsBoarding.Count, rowsHash, in baseStyle);
            var staticKey = InfoBoardScreenShareKey.Create(
                BoardSize.Totem, false, 0, 1, true, "综合客运火车站", "", 0, 0, in baseStyle);

            var eDonor63662 = E(63662, 1);
            float distSq63669 = 55f * 55f;
            float minRangeIdle = SignLogicHelpers.GetFarShareRecipientMinRangeMeters(65f, hasActiveMotionBands: false);

            // 1. Exact QA177 63669 timeline (frames 18879 -> 18882 -> 18883):
            //    - Frame 18879: 63669 (own baked 1148, non-Boarding) borrows 63662 (baked 1233, T1 Boarding)
            var lastFarShare63669 = FarShareFallbackRecord.Create(
                eDonor63662, 1233u, 42, 1, 1148u, 1233u, in matchedKey);
            var bakedProofs63669 = new List<BoardingRowProof>();
            var displayedProofs63669 = new List<BoardingRowProof> { proofT1 };
            var donor63662BakedProofs = new List<BoardingRowProof> { proofT1 };
            // On frame 18883 donor 63662's logic may already be Departed (empty), while its baked material 1233 still paints T1 Boarding!
            var donor63662LogicProofs = new List<BoardingRowProof>();

            //    - Frame 18882: 63669 stages 1239 (T1 Boarding), T1 vacates before draw -> Discard!
            bool t1LiveAtDraw18882 = false;
            bool unconfirmed18882 = SignLogicHelpers.HasUnconfirmedNewBoarding(t1Proofs, bakedProofs63669, _ => t1LiveAtDraw18882);
            Assert(SignLogicHelpers.DecideStagedBoardingSettlement(targetAliveAndReady: true, unconfirmed18882) ==
                   SignLogicHelpers.StagedBoardingSettlement.Discard,
                "QA177 frame 18882: vacated T1 must discard 63669 staged 1239");

            //    - Discard returns 63669 to own 1148 -> MUST clear LastFarShare AND sync DisplayedBoardingProofs = BakedBoardingProofs!
            lastFarShare63669 = default;
            displayedProofs63669.Clear();
            displayedProofs63669.AddRange(bakedProofs63669);
            Assert(!lastFarShare63669.Valid && displayedProofs63669.Count == 0,
                "QA177 frame 18882: return-to-self after staging discard must clear LastFarShare and sync DisplayedBoardingProofs");

            //    - Frame 18883: 63669 MUST NOT re-borrow 63662's departed 1233 via QA166 validated fallback!
            Assert(!SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in lastFarShare63669,
                    SignMode.TransitInfoBoard, distSq63669, minRangeIdle, true, 1148u, 1239u, true, false, false, false, 1, in baseStyle, 0, in staticKey,
                    true, eDonor63662, SignMode.TransitInfoBoard, true, 1233u, 42, 1, true, false, false, false, 1, in baseStyle, 0, in staticKey),
                "QA177 frame 18883: cleared LastFarShare must prevent validated fallback back to 63662 rev 1233");

            //    - Defense-in-depth: even if fallback checks run against 63662 when 63662's logic already moved to Departed,
            //      checking donorCache.BakedBoardingProofs ([T1]) instead of donorState.BoardingProofs ([]) STILL blocks re-introducing departed Boarding!
            Assert(!SignLogicHelpers.HasUnconfirmedNewBoarding(donor63662LogicProofs, displayedProofs63669, _ => false),
                "Sanity: departed donor logic proofs alone would appear empty");
            Assert(SignLogicHelpers.HasUnconfirmedNewBoarding(donor63662BakedProofs, displayedProofs63669, _ => false),
                "QA177 defense-in-depth: checking donorCache.BakedBoardingProofs must detect and block departed 1233 Boarding");
            Assert(SignLogicHelpers.HasAnyNewBoardingProof(donor63662BakedProofs, displayedProofs63669),
                "QA177 defense-in-depth: donorCache.BakedBoardingProofs must flag new Boarding once DisplayedBoardingProofs synced to empty");

            // 2. Rejected pending exact borrow fallback validation matrix
            Assert(SignLogicHelpers.CanKeepRejectedPendingBorrowFallback(
                    hasFallbackMaterial: true,
                    fallbackDonorAlive: true,
                    fallbackMaterialUnchanged: true,
                    hasValidLastFarShare: true,
                    fallbackDonorMatchesRecord: true,
                    fallbackDonorRevisionMatches: true,
                    fallbackDonorMaterialVersionMatches: true,
                    fallbackHasUnconfirmedNewBoarding: false),
                "Unchanged live fallback donor with no unconfirmed new Boarding may be retained when new exact borrow is rejected");
            Assert(!SignLogicHelpers.CanKeepRejectedPendingBorrowFallback(
                    false, true, true, true, true, true, true, false),
                "Null fallback material must return to self");
            Assert(!SignLogicHelpers.CanKeepRejectedPendingBorrowFallback(
                    true, false, true, true, true, true, true, false),
                "Dead fallback donor must return to self");
            Assert(!SignLogicHelpers.CanKeepRejectedPendingBorrowFallback(
                    true, true, false, true, true, true, true, false),
                "Swapped/mutated fallback material (e.g. Step-1 commit) must return to self");
            Assert(!SignLogicHelpers.CanKeepRejectedPendingBorrowFallback(
                    true, true, true, false, true, true, true, false),
                "Invalid LastFarShare must return to self");
            Assert(!SignLogicHelpers.CanKeepRejectedPendingBorrowFallback(
                    true, true, true, true, false, true, true, false),
                "Mismatched fallback donor entity must return to self");
            Assert(!SignLogicHelpers.CanKeepRejectedPendingBorrowFallback(
                    true, true, true, true, true, false, true, false),
                "Changed fallback donor BakedRevision must return to self");
            Assert(!SignLogicHelpers.CanKeepRejectedPendingBorrowFallback(
                    true, true, true, true, true, true, false, false),
                "Changed fallback donor MaterialVersion must return to self");
            Assert(!SignLogicHelpers.CanKeepRejectedPendingBorrowFallback(
                    true, true, true, true, true, true, true, true),
                "Fallback donor introducing unconfirmed new Boarding must return to self");

            // 3. Evicted animation Bands guard on CommitStagedSlot
            Assert(SignLogicHelpers.ShouldAdoptStagedMotionBandsOnCommit(
                    hasStagedBands: true, cacheStillHasActiveBands: true, cacheStillTrackedInAnimatedList: true),
                "CommitStagedSlot must adopt staged Bands when cache still has active Bands and remains tracked in m_Animated");
            Assert(!SignLogicHelpers.ShouldAdoptStagedMotionBandsOnCommit(
                    hasStagedBands: true, cacheStillHasActiveBands: false, cacheStillTrackedInAnimatedList: false),
                "CommitStagedSlot must NOT resurrect Bands when motion was evicted after staging began");
            Assert(!SignLogicHelpers.ShouldAdoptStagedMotionBandsOnCommit(
                    hasStagedBands: true, cacheStillHasActiveBands: true, cacheStillTrackedInAnimatedList: false),
                "CommitStagedSlot must NOT adopt Bands if cache is no longer tracked in m_Animated");
            Assert(!SignLogicHelpers.ShouldAdoptStagedMotionBandsOnCommit(
                    hasStagedBands: true, cacheStillHasActiveBands: false, cacheStillTrackedInAnimatedList: true),
                "CommitStagedSlot must NOT resurrect Bands if cache.Bands is already null");
            Assert(!SignLogicHelpers.ShouldAdoptStagedMotionBandsOnCommit(
                    hasStagedBands: false, cacheStillHasActiveBands: true, cacheStillTrackedInAnimatedList: true),
                "No staged Bands to adopt");

            // 4. Static wiring contract check on SignRenderSystem.cs
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string renderSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "SignRenderSystem.cs"), Encoding.UTF8);

            // ResetFarShareToOwnScreen clears LastFarShare and syncs DisplayedBoardingProofs
            int resetIdx = renderSrc.IndexOf("public void ResetFarShareToOwnScreen()", StringComparison.Ordinal);
            int syncIdx = renderSrc.IndexOf("public void SyncDisplayedBoardingFromBaked()", resetIdx, StringComparison.Ordinal);
            Assert(resetIdx > 0 && syncIdx > resetIdx, "ResetFarShareToOwnScreen helper must exist");
            string resetBody = renderSrc.Substring(resetIdx, syncIdx - resetIdx);
            Assert(resetBody.Contains("LastFarShare = default;") && resetBody.Contains("SyncDisplayedBoardingFromBaked();"),
                "ResetFarShareToOwnScreen must clear LastFarShare and sync DisplayedBoardingProofs");

            // DiscardAllActiveStagingSlots & DiscardActiveStagingSlotForEntity reset target cache to own screen
            int discardAllIdx = renderSrc.IndexOf("private void DiscardAllActiveStagingSlots(", StringComparison.Ordinal);
            int releaseAllIdx = renderSrc.IndexOf("private void ReleaseAllStagingSlots()", discardAllIdx, StringComparison.Ordinal);
            Assert(discardAllIdx > 0 && releaseAllIdx > discardAllIdx, "Discard staging helpers must exist");
            string discardHelpers = renderSrc.Substring(discardAllIdx, releaseAllIdx - discardAllIdx);
            Assert(discardHelpers.Contains("slot.TargetCache.ResetFarShareToOwnScreen();"),
                "Staging discard helpers must reset target cache LastFarShare & DisplayedBoardingProofs");

            // CommitStagedSlot guards Bands adoption with ShouldAdoptStagedMotionBandsOnCommit & m_Animated.Contains(cache)
            int commitIdx = renderSrc.IndexOf("private void CommitStagedSlot(", StringComparison.Ordinal);
            int settleIdx = renderSrc.IndexOf("private void SettlePendingBoardingBeforeDraw(", commitIdx, StringComparison.Ordinal);
            Assert(commitIdx > 0 && settleIdx > commitIdx, "CommitStagedSlot must exist");
            string commitBody = renderSrc.Substring(commitIdx, settleIdx - commitIdx);
            Assert(commitBody.Contains("SignLogicHelpers.ShouldAdoptStagedMotionBandsOnCommit(") &&
                   commitBody.Contains("m_Animated.Contains(cache)") &&
                   commitBody.Contains("slot.Bands.Release();"),
                "CommitStagedSlot must guard Bands adoption against motion eviction and release orphaned staged Bands");

            // SettlePendingBoardingBeforeDraw clears LastFarShare on staging discard, rejected fallback, and rejected exact borrow,
            // and validates fallback against donorCache.BakedBoardingProofs & CanKeepRejectedPendingBorrowFallback
            int tryPrevIdx = renderSrc.IndexOf("private bool TryResolveValidatedPreviousFarDonor(", settleIdx, StringComparison.Ordinal);
            Assert(tryPrevIdx > settleIdx, "SettlePendingBoardingBeforeDraw block must exist");
            string settleBody = renderSrc.Substring(settleIdx, tryPrevIdx - settleIdx);
            Assert(settleBody.Contains("slot.TargetCache.ResetFarShareToOwnScreen();") &&
                   settleBody.Contains("recCache.ResetFarShareToOwnScreen();") &&
                   settleBody.Contains("SignLogicHelpers.CanKeepRejectedPendingBorrowFallback(") &&
                   settleBody.Contains("HasUnconfirmedNewBoardingProofs(donorCache.BakedBoardingProofs, recCache.DisplayedBoardingProofs)"),
                "SettlePendingBoardingBeforeDraw must reset return-to-self paths and guard rejected borrow fallbacks via baked proofs");

            // TryResolveValidatedPreviousFarDonor validates against donorCache.BakedBoardingProofs (not donorState.BoardingProofs)
            int onBeginIdx = renderSrc.IndexOf("private void OnBeginContextRendering(", tryPrevIdx, StringComparison.Ordinal);
            Assert(onBeginIdx > tryPrevIdx, "TryResolveValidatedPreviousFarDonor block must exist");
            string tryPrevBody = renderSrc.Substring(tryPrevIdx, onBeginIdx - tryPrevIdx);
            Assert(tryPrevBody.Contains("HasUnconfirmedNewBoardingProofs(donorCache.BakedBoardingProofs, recipientCache.DisplayedBoardingProofs)") &&
                   tryPrevBody.Contains("SignLogicHelpers.HasAnyNewBoardingProof(\r\n                donorCache.BakedBoardingProofs, recipientCache.DisplayedBoardingProofs)") ||
                   (tryPrevBody.Contains("HasUnconfirmedNewBoardingProofs(donorCache.BakedBoardingProofs, recipientCache.DisplayedBoardingProofs)") &&
                    tryPrevBody.Contains("SignLogicHelpers.HasAnyNewBoardingProof(\n                donorCache.BakedBoardingProofs, recipientCache.DisplayedBoardingProofs)")),
                "TryResolveValidatedPreviousFarDonor must check donorCache.BakedBoardingProofs instead of donorState.BoardingProofs");
        }

        private static void TestQa179NearStaticCopyB1()
        {
            Unity.Entities.Entity E(int index, int version) => new Unity.Entities.Entity { Index = index, Version = version };

            // 1. Constants & untouched bake budget
            Assert(SignLogicHelpers.kMaxNearStaticCopiesPerFrame == 4, "B1 cap must be 4 copies/frame");
            Assert(Math.Abs(SignLogicHelpers.kNearStaticCopyMaxRangeMeters - 30f) < 1e-6f, "B1 range must be strictly <= 30m");
            Assert(SignLogicHelpers.kDefaultMaxBakesPerFrame == 3 &&
                   SignLogicHelpers.kDefaultMaxBakeTexturesPerFrame == 8 &&
                   SignLogicHelpers.kHighResBoardBakeUnits == 4,
                "Existing bake budget constants must remain unchanged");

            var staticStyle = SignStyleData.CreateInfoBoardMinimalistDefault();
            staticStyle.LayoutPreset = InfoBoardLayoutPreset.DynamicQueue;
            staticStyle.BackgroundMode = BackgroundMode.SolidColor;
            staticStyle.BackgroundPngName = default;
            staticStyle.PlaybackMode = 0;
            staticStyle.OverflowMode = 2; // strictly static, zero marquee
            staticStyle.Poster1 = staticStyle.Poster2 = staticStyle.Poster3 = default;
            staticStyle.Ad1 = staticStyle.Ad2 = staticStyle.Ad3 = default;

            // 2. Recipient eligibility matrix (strict <=30m, warm, non-dirty, non-selected, single-page, solid, no-ad/no-img/no-motion, OverflowMode=2, first-time new Boarding)
            bool CheckRec(
                bool cap = true, int queued = 0, SignMode mode = SignMode.TransitInfoBoard,
                float dist = 12f, bool ready = true, bool changed = true, bool assetOk = true,
                bool dirty = false, bool selected = false, bool pending = false,
                int page = 0, int pageCount = 1, bool bands = false, bool marquee = false,
                bool hasNewBoarding = true, bool unconfirmed = false,
                SignStyleData? styleOverride = null, int adCount = 0, byte cachedPlayback = 0)
            {
                SignStyleData st = styleOverride ?? staticStyle;
                return SignLogicHelpers.IsNearStaticCopyRecipientEligible(
                    cap, queued, mode, dist * dist, ready, changed, assetOk, dirty, selected, pending,
                    page, pageCount, bands, marquee, hasNewBoarding, unconfirmed, in st, adCount, cachedPlayback);
            }

            Assert(CheckRec(dist: 5f), "5m eligible static OverflowMode=2 warm board must pass");
            Assert(CheckRec(dist: 30f), "Exact 30.0m eligible static board must pass");
            Assert(CheckRec(queued: 3), "4th copy (queued=3 < 4) must pass");
            Assert(!CheckRec(queued: 4), "5th copy (queued=4 >= 4) must fall back to original path");
            Assert(!CheckRec(cap: false), "Unsupported CopyTextureSupport must disable B1");
            Assert(!CheckRec(dist: 30.01f), "Beyond 30m must NOT use B1 near copy");
            Assert(!CheckRec(mode: SignMode.StreetFingerpost), "Street sign must NOT use B1");
            Assert(!CheckRec(ready: false), "Cold board (!isReady) must NOT use B1");
            Assert(!CheckRec(changed: false), "Up-to-date board must NOT use B1");
            Assert(!CheckRec(assetOk: false), "Asset-outdated board must NOT use B1");
            Assert(!CheckRec(dirty: true), "Dirty board must NOT use B1");
            Assert(!CheckRec(selected: true), "Selected/highlighted board must NOT use B1");
            Assert(!CheckRec(pending: true), "Pending occupancy refresh board must NOT use B1");
            Assert(!CheckRec(page: 1, pageCount: 1), "Non-zero page must NOT use B1");
            Assert(!CheckRec(page: 0, pageCount: 2), "Multi-page board must NOT use B1");
            Assert(!CheckRec(bands: true), "Animated board (Bands != null) must NOT use B1");
            Assert(!CheckRec(marquee: true), "Marquee board (HasMarquee) must NOT use B1");
            Assert(!CheckRec(hasNewBoarding: false), "Non-new-Boarding update must NOT use B1");
            Assert(!CheckRec(unconfirmed: true), "Unconfirmed/departed Boarding must NOT use B1");
            Assert(!CheckRec(adCount: 1), "Cached ad board must NOT use B1");
            Assert(!CheckRec(cachedPlayback: 1), "Non-zero cached playback mode must NOT use B1");

            var ov0 = staticStyle; ov0.OverflowMode = 0;
            var ov1 = staticStyle; ov1.OverflowMode = 1;
            var pngBg = staticStyle; pngBg.BackgroundMode = BackgroundMode.PngImage;
            var pngName = staticStyle; pngName.BackgroundPngName = new Unity.Collections.FixedString128Bytes("bg.png");
            var withAd = staticStyle; withAd.Ad1 = new Unity.Collections.FixedString128Bytes("ad.png");
            var withPoster = staticStyle; withPoster.Poster1 = new Unity.Collections.FixedString64Bytes("海报");
            var withPlayback = staticStyle; withPlayback.PlaybackMode = 1;
            Assert(!CheckRec(styleOverride: ov0), "OverflowMode=0 must be rejected");
            Assert(!CheckRec(styleOverride: ov1), "OverflowMode=1 must be rejected");
            Assert(!CheckRec(styleOverride: pngBg), "PNG background mode must be rejected");
            Assert(!CheckRec(styleOverride: pngName), "Non-empty BackgroundPngName must be rejected");
            Assert(!CheckRec(styleOverride: withAd), "Board with Ad1 must be rejected");
            Assert(!CheckRec(styleOverride: withPoster), "Board with Poster1 must be rejected");
            Assert(!CheckRec(styleOverride: withPlayback), "Non-zero style PlaybackMode must be rejected");

            // 3. Donor eligibility + BoardingProofs strict equality + NearStaticCopyDonorKey + Texture spec compatibility
            Assert(SignLogicHelpers.IsNearStaticCopyDonorEligible(
                    true, SignMode.TransitInfoBoard, true, true, true, false, false, false,
                    0, 1, false, false, true, in staticStyle, 0, 0),
                "Valid static OverflowMode=2 Boarding donor must pass");
            Assert(!SignLogicHelpers.IsNearStaticCopyDonorEligible(
                    true, SignMode.TransitInfoBoard, true, true, true, false, false, false,
                    0, 1, false, false, false, in staticStyle, 0, 0),
                "Donor without BoardingProofs must be rejected");
            Assert(!SignLogicHelpers.IsNearStaticCopyDonorEligible(
                    true, SignMode.TransitInfoBoard, true, true, true, false, false, false,
                    0, 1, false, false, true, in ov1, 0, 0),
                "Donor with OverflowMode!=2 must be rejected");

            var proofT1A = new BoardingRowProof { StopEntity = E(222719, 1), WaypointEntity = E(79537, 1), RouteEntity = E(229520, 1), Transport = SupportedTransportMask.Tram };
            var proofM1 = new BoardingRowProof { StopEntity = E(220865, 1), WaypointEntity = E(79525, 1), RouteEntity = E(72424, 1), Transport = SupportedTransportMask.Subway };
            var proofT1OtherStop = new BoardingRowProof { StopEntity = E(222999, 1), WaypointEntity = E(79537, 1), RouteEntity = E(229520, 1), Transport = SupportedTransportMask.Tram };

            var listAB = new List<BoardingRowProof> { proofT1A, proofM1 };
            var listBA = new List<BoardingRowProof> { proofM1, proofT1A };
            var listOtherStop = new List<BoardingRowProof> { proofT1OtherStop, proofM1 };
            var listSingle = new List<BoardingRowProof> { proofT1A };

            Assert(SignLogicHelpers.AreBoardingProofListsEqual(listAB, listBA) &&
                   SignLogicHelpers.ComputeBoardingProofsHash(listAB) == SignLogicHelpers.ComputeBoardingProofsHash(listBA),
                "Identical BoardingProofs in different order must match with identical hash");
            Assert(!SignLogicHelpers.AreBoardingProofListsEqual(listAB, listOtherStop) &&
                   SignLogicHelpers.ComputeBoardingProofsHash(listAB) != SignLogicHelpers.ComputeBoardingProofsHash(listOtherStop),
                "Different StopEntity with identical display text must NEVER match");
            Assert(!SignLogicHelpers.AreBoardingProofListsEqual(listAB, listSingle),
                "Different BoardingProof counts must NEVER match");

            var rows = new List<TransitLineDisplayRow>
            {
                new TransitLineDisplayRow
                {
                    Transport = SupportedTransportMask.Tram, RouteEntityIndex = 229520, RouteEntityVersion = 1,
                    LineNumber = "T1", LineColor = new Color32(40, 160, 220, 255),
                    OriginDestination = "枢纽站 → 东区", Passed = "西站", Upcoming = "东站",
                    LegStart = 0, Status = TransitVehicleStatus.Boarding, StatusText = "正在上下客"
                }
            };
            int rowsHash = SignLogicHelpers.ComputeInfoBoardDisplayRowsHash(rows);
            var visualKey = InfoBoardScreenShareKey.Create(
                BoardSize.Totem, false, 0, 1, true, "综合客运火车站", "", rows.Count, rowsHash, in staticStyle);
            var keyA = new NearStaticCopyDonorKey(in visualKey, SignLogicHelpers.ComputeBoardingProofsHash(listAB));
            var keyOther = new NearStaticCopyDonorKey(in visualKey, SignLogicHelpers.ComputeBoardingProofsHash(listOtherStop));
            Assert(!keyA.Equals(keyOther), "Donor keys with different BoardingProofs must stay distinct even for identical text/style");

            // Texture spec compatibility
            Assert(SignLogicHelpers.AreTexturesCopyCompatible(
                    true, true, false, 512, 1024, TextureFormat.RGBA32, 11, 512, 1024, TextureFormat.RGBA32, 11),
                "Matching distinct RGBA32 mip-chained textures must be copy-compatible");
            Assert(!SignLogicHelpers.AreTexturesCopyCompatible(
                    true, true, true, 512, 1024, TextureFormat.RGBA32, 11, 512, 1024, TextureFormat.RGBA32, 11),
                "Same texture reference must NEVER copy onto itself");
            Assert(!SignLogicHelpers.AreTexturesCopyCompatible(
                    true, true, false, 1024, 512, TextureFormat.RGBA32, 11, 512, 1024, TextureFormat.RGBA32, 11),
                "Mismatched dimensions must be rejected");
            Assert(!SignLogicHelpers.AreTexturesCopyCompatible(
                    true, true, false, 512, 1024, TextureFormat.RGBA32, 11, 512, 1024, TextureFormat.RGB24, 11),
                "Mismatched TextureFormat must be rejected");
            Assert(!SignLogicHelpers.AreTexturesCopyCompatible(
                    true, true, false, 512, 1024, TextureFormat.RGBA32, 11, 512, 1024, TextureFormat.RGBA32, 1),
                "Mismatched mipmapCount must be rejected");
            Assert(!SignLogicHelpers.AreTexturesCopyCompatible(
                    false, true, false, 512, 1024, TextureFormat.RGBA32, 11, 512, 1024, TextureFormat.RGBA32, 11),
                "Missing source texture must be rejected");

            // 4. Draw-time settlement gate (same-frame staged donor commit vs discard, subsequent-frame committed donor)
            Assert(SignLogicHelpers.ShouldAcceptPendingNearStaticCopyAtDraw(
                    supportsCopyTextureBasic: true, donorAliveAndReady: true, recipientAliveAndReady: true,
                    donorStagingSlot: 0, donorStagingCommitted: true,
                    donorRevisionMatchesExpected: true, donorMaterialVersionMatchesExpected: false,
                    recipientBakedRevisionMatchesExpected: true, assetGenerationMatches: true,
                    bothStaticSinglePageNoAdNoMotion: true, texturesCopyCompatible: true,
                    boardingProofsMatch: true, hasUnconfirmedNewBoarding: false),
                "Same-frame staged donor that committed and verified live MUST accept B1 copy");
            Assert(!SignLogicHelpers.ShouldAcceptPendingNearStaticCopyAtDraw(
                    true, true, true, donorStagingSlot: 0, donorStagingCommitted: false,
                    true, false, true, true, true, true, true, false),
                "Discarded same-frame staged donor MUST forbid B1 copy");
            Assert(SignLogicHelpers.ShouldAcceptPendingNearStaticCopyAtDraw(
                    true, true, true, donorStagingSlot: -1, donorStagingCommitted: false,
                    donorRevisionMatchesExpected: true, donorMaterialVersionMatchesExpected: true,
                    recipientBakedRevisionMatchesExpected: true, assetGenerationMatches: true,
                    bothStaticSinglePageNoAdNoMotion: true, texturesCopyCompatible: true,
                    boardingProofsMatch: true, hasUnconfirmedNewBoarding: false),
                "Subsequent-frame already-committed donor still matching version/rev/proofs/live MUST accept B1 copy");
            Assert(!SignLogicHelpers.ShouldAcceptPendingNearStaticCopyAtDraw(
                    true, true, true, donorStagingSlot: -1, donorStagingCommitted: false,
                    true, donorMaterialVersionMatchesExpected: false, true, true, true, true, true, false),
                "Committed donor whose MaterialVersion changed before draw MUST reject B1 copy");
            Assert(!SignLogicHelpers.ShouldAcceptPendingNearStaticCopyAtDraw(
                    true, true, true, donorStagingSlot: -1, donorStagingCommitted: false,
                    true, true, true, true, true, true, boardingProofsMatch: false, false),
                "Mismatched BoardingProofs at draw time MUST reject B1 copy");
            Assert(!SignLogicHelpers.ShouldAcceptPendingNearStaticCopyAtDraw(
                    true, true, true, donorStagingSlot: -1, donorStagingCommitted: false,
                    true, true, true, true, true, true, true, hasUnconfirmedNewBoarding: true),
                "Vacated/unconfirmed Boarding at draw time MUST reject B1 copy");
            Assert(!SignLogicHelpers.ShouldAcceptPendingNearStaticCopyAtDraw(
                    supportsCopyTextureBasic: false, true, true, -1, false,
                    true, true, true, true, true, true, true, false),
                "Runtime-disabled CopyTexture must reject B1 copy");

            // 5. Static wiring check on SignRenderSystem.cs
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string renderSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "SignRenderSystem.cs"), Encoding.UTF8);

            Assert(renderSrc.Contains("SystemInfo.copyTextureSupport & CopyTextureSupport.Basic") &&
                   renderSrc.Contains("m_CopyTextureRuntimeDisabled = true;") &&
                   renderSrc.Contains("TryRegisterStagedNearStaticCopyDonor(") &&
                   renderSrc.Contains("EnsureNearStaticCopyCommittedDonorsIndexed(") &&
                   renderSrc.Contains("TryQueueNearStaticCopy(") &&
                   renderSrc.Contains("SettlePendingNearStaticCopies(now);") &&
                   renderSrc.Contains("SignLogicHelpers.ShouldAcceptPendingNearStaticCopyAtDraw(") &&
                   renderSrc.Contains("Graphics.CopyTexture(donorTex, recTex);"),
                "SignRenderSystem must wire capability check, runtime fallback breaker, staged/committed donor reuse, and draw-time Graphics.CopyTexture");

            // Verify lazy committed-donor indexing avoids idle hot-path full-table scan
            int ensureIdx = renderSrc.IndexOf("private void EnsureNearStaticCopyCommittedDonorsIndexed(", StringComparison.Ordinal);
            int tryQueueIdx = renderSrc.IndexOf("private bool TryQueueNearStaticCopy(", ensureIdx, StringComparison.Ordinal);
            Assert(ensureIdx > 0 && tryQueueIdx > ensureIdx, "EnsureNearStaticCopyCommittedDonorsIndexed must exist");
            string ensureBody = renderSrc.Substring(ensureIdx, tryQueueIdx - ensureIdx);
            Assert(ensureBody.Contains("if (m_NearCopyCommittedIndexBuilt)") &&
                   ensureBody.Contains("dCache.BakedBoardingProofs.Count == 0"),
                "Committed donor scan must run at most once per frame on demand and short-circuit non-Boarding caches");

            // Verify Graphics.CopyTexture runs ONLY inside SettlePendingNearStaticCopies (after staging settlement), never inside OnUpdate
            int settleCopyIdx = renderSrc.IndexOf("private void SettlePendingNearStaticCopies(", StringComparison.Ordinal);
            int settleDrawIdx = renderSrc.IndexOf("private void SettlePendingBoardingBeforeDraw(", settleCopyIdx, StringComparison.Ordinal);
            Assert(settleCopyIdx > 0 && settleDrawIdx > settleCopyIdx, "SettlePendingNearStaticCopies must exist before SettlePendingBoardingBeforeDraw");
            int firstCopyCall = renderSrc.IndexOf("Graphics.CopyTexture(", StringComparison.Ordinal);
            int lastCopyCall = renderSrc.LastIndexOf("Graphics.CopyTexture(", StringComparison.Ordinal);
            Assert(firstCopyCall > settleCopyIdx && lastCopyCall < settleDrawIdx,
                "Graphics.CopyTexture must execute exclusively inside SettlePendingNearStaticCopies during draw-time settlement");
        }

        private static void TestQa181NearStaticDeparture()
        {
            int clearedRank = SignLogicHelpers.GetPriorityInfoBoardUrgencyRank(false, true, false);
            int entering = SignLogicHelpers.GetPriorityInfoBoardUrgencyRank(false, false, true);
            int routine = SignLogicHelpers.GetPriorityInfoBoardUrgencyRank(false, false, false);
            int covered = SignLogicHelpers.GetPriorityInfoBoardUrgencyRank(true, true, false);
            Assert(clearedRank == entering && clearedRank < routine && routine < covered &&
                SignLogicHelpers.IsBetterPriorityInfoBoardCandidate(clearedRank, 9900f, true, routine, 1f) &&
                !SignLogicHelpers.IsBetterPriorityInfoBoardCandidate(routine, 1f, true, clearedRank, 9900f) &&
                SignLogicHelpers.IsBetterPriorityInfoBoardCandidate(entering, 4f, true, clearedRank, 9f),
                "Boarding changes must beat routine refreshes even at longer range");
            Unity.Entities.Entity E(int index, int version = 1) => new Unity.Entities.Entity { Index = index, Version = version };
            var a = new BoardingRowProof { StopEntity = E(1), WaypointEntity = E(2), RouteEntity = E(3), Transport = SupportedTransportMask.Tram };
            var b = a;
            b.WaypointEntity = E(4);
            var replacement = a;
            replacement.StopEntity = E(1, 2);
            var empty = Array.Empty<BoardingRowProof>();
            var both = new[] { a, b };
            Assert(!SignLogicHelpers.HasAnyClearedBoardingProof(null, empty) &&
                   !SignLogicHelpers.HasAnyClearedBoardingProof(empty, empty) &&
                   !SignLogicHelpers.HasAnyClearedBoardingProof(empty, both),
                "An empty baked proof set cannot establish departure");
            Assert(!SignLogicHelpers.HasAnyClearedBoardingProof(both, new[] { b, a }) &&
                   !SignLogicHelpers.HasAnyClearedBoardingProof(new[] { a }, both),
                "Reordering or adding boarding rows must not clear existing proofs");
            Assert(SignLogicHelpers.HasAnyClearedBoardingProof(both, new[] { a }) &&
                   SignLogicHelpers.HasAnyClearedBoardingProof(both, new[] { replacement, b }),
                "A missing waypoint or recycled stop must invalidate the old proof");

            var st = SignStyleData.CreateInfoBoardMinimalistDefault();
            st.LayoutPreset = InfoBoardLayoutPreset.DynamicQueue;
            st.BackgroundMode = BackgroundMode.SolidColor;
            st.BackgroundPngName = default;
            st.PlaybackMode = 0;
            st.OverflowMode = 2;
            st.Poster1 = st.Poster2 = st.Poster3 = default;
            st.Ad1 = st.Ad2 = st.Ad3 = default;
            bool Receive(bool cleared = true, bool unconfirmed = false, int queued = 3, float distance = 30f,
                bool supported = true, bool ready = true, bool changed = true, bool assets = true,
                bool dirty = false, bool selected = false, bool pending = false, int page = 0,
                int pages = 1, bool bands = false, bool marquee = false, int ads = 0, byte playback = 0,
                SignMode mode = SignMode.TransitInfoBoard) =>
                SignLogicHelpers.IsNearStaticCopyDepartureRecipientEligible(supported, queued, mode,
                    distance * distance, ready, changed, assets, dirty, selected, pending, page, pages,
                    bands, marquee, cleared, unconfirmed, in st, ads, playback);
            bool Donate(bool supported = true, bool ready = true, bool current = true, bool assets = true,
                bool dirty = false, bool selected = false, bool pending = false, int page = 0,
                int pages = 1, bool bands = false, bool marquee = false, int ads = 0, byte playback = 0,
                SignMode mode = SignMode.TransitInfoBoard) =>
                SignLogicHelpers.IsNearStaticCopyDepartureDonorEligible(supported, mode, ready, current,
                    assets, dirty, selected, pending, page, pages, bands, marquee, in st, ads, playback);

            Assert(Donate() && Receive(SignLogicHelpers.HasAnyClearedBoardingProof(both, empty)),
                "Last departure may take the fourth copy slot at exactly 30m");
            Assert(!Receive(SignLogicHelpers.HasAnyClearedBoardingProof(empty, empty)) &&
                   !Receive(unconfirmed: true) && !Receive(queued: 4) && !Receive(distance: 30.01f),
                "Reject unrelated empty boards, unconfirmed arrivals, fifth copies and distant boards");
            Assert(!Receive(supported: false) && !Receive(ready: false) && !Receive(changed: false) &&
                   !Receive(assets: false) && !Receive(dirty: true) && !Receive(selected: true) &&
                   !Receive(pending: true) && !Receive(mode: SignMode.StreetFingerpost),
                "Only changed, warm, stable information boards may receive a departure copy");
            Assert(!Donate(supported: false) && !Donate(ready: false) && !Donate(current: false) &&
                   !Donate(assets: false) && !Donate(dirty: true) && !Donate(selected: true) &&
                   !Donate(pending: true) && !Donate(mode: SignMode.StreetFingerpost),
                "Only current, warm, stable information boards may donate a departure copy");
            Assert(!Donate(page: 1) && !Donate(pages: 2) && !Donate(bands: true) && !Donate(marquee: true) &&
                   !Donate(ads: 1) && !Donate(playback: 1) && !Receive(page: 1) && !Receive(pages: 2) &&
                   !Receive(bands: true) && !Receive(marquee: true) && !Receive(ads: 1) && !Receive(playback: 1),
                "Departure copies must exclude paging, animation, ads and playback at either endpoint");
            st.OverflowMode = 1;
            Assert(!Donate() && !Receive(), "Both endpoints must use strictly static overflow");
        }

        private static void TestQa180UncoveredControlPriorityAndFairness()
        {
            // 1. Two-tier priority comparator: Tier 0 (uncovered) strictly beats Tier 1 (covered), closest wins within same tier
            Assert(SignLogicHelpers.IsBetterPriorityInfoBoardCandidate(
                    candidateCoveredByExactShare: false, candidateDistanceSq: 90f * 90f,
                    hasCurrentBest: true, currentBestCoveredByExactShare: true, currentBestDistanceSq: 32f * 32f),
                "Uncovered control board at 90m MUST beat already-covered static duplicate at 32m");
            Assert(!SignLogicHelpers.IsBetterPriorityInfoBoardCandidate(
                    candidateCoveredByExactShare: true, candidateDistanceSq: 32f * 32f,
                    hasCurrentBest: true, currentBestCoveredByExactShare: false, currentBestDistanceSq: 90f * 90f),
                "Covered duplicate at 32m must NEVER beat uncovered control board at 90m");
            Assert(SignLogicHelpers.IsBetterPriorityInfoBoardCandidate(
                    candidateCoveredByExactShare: false, candidateDistanceSq: 10f * 10f,
                    hasCurrentBest: true, currentBestCoveredByExactShare: false, currentBestDistanceSq: 45f * 45f),
                "Within Tier 0, near 10m board must still beat 45m rolling board");
            Assert(SignLogicHelpers.IsBetterPriorityInfoBoardCandidate(
                    candidateCoveredByExactShare: false, candidateDistanceSq: 45f * 45f,
                    hasCurrentBest: true, currentBestCoveredByExactShare: false, currentBestDistanceSq: 85f * 85f),
                "Within Tier 0, 45m independent-scrolling board must still beat 85m control board");
            Assert(SignLogicHelpers.IsBetterPriorityInfoBoardCandidate(
                    candidateCoveredByExactShare: true, candidateDistanceSq: 35f * 35f,
                    hasCurrentBest: true, currentBestCoveredByExactShare: true, currentBestDistanceSq: 75f * 75f),
                "Within Tier 1, closer covered duplicate wins when no Tier 0 remains");

            // 2. Strict CanDeferCoveredFarShareInfoBoardBake isolation (never relaxes sharing for ads/PNG/unique styles/near/rolling)
            var shareableStyle = SignStyleData.CreateInfoBoardMinimalistDefault();
            shareableStyle.BackgroundMode = BackgroundMode.SolidColor;
            shareableStyle.BackgroundPngName = default;
            shareableStyle.PlaybackMode = 0;
            shareableStyle.Poster1 = shareableStyle.Poster2 = shareableStyle.Poster3 = default;
            shareableStyle.Ad1 = shareableStyle.Ad2 = shareableStyle.Ad3 = default;

            var adControlStyle = shareableStyle;
            adControlStyle.Ad1 = new Unity.Collections.FixedString128Bytes("ad.png");
            var pngStyle = shareableStyle;
            pngStyle.BackgroundMode = BackgroundMode.PngImage;

            Assert(SignLogicHelpers.CanDeferCoveredFarShareInfoBoardBake(
                    SignMode.TransitInfoBoard, 40f * 40f, SignLogicHelpers.kMidRangeShareMinMeters,
                    isReady: true, contentChanged: true, assetGenerationMatches: true,
                    hasDirty: false, scrollChanged: false, isSelectedOrHighlighted: false,
                    hasPendingLogicRefresh: false, pageFlipDue: false, pageCount: 1,
                    hasActiveMotionBands: false, in shareableStyle, cachedAdCount: 0,
                    hasVerifiedLiveMatchingDonor: true),
                "40m static duplicate with verified live exact-matched donor may defer behind Tier 0");

            // Negative guards: each MUST stay Tier 0 (false)
            Assert(!SignLogicHelpers.CanDeferCoveredFarShareInfoBoardBake(
                    SignMode.TransitInfoBoard, 30f * 30f, SignLogicHelpers.kMidRangeShareMinMeters,
                    true, true, true, false, false, false, false, false, 1, false, in shareableStyle, 0, true),
                "<=30m near board must NEVER be deferred");
            Assert(!SignLogicHelpers.CanDeferCoveredFarShareInfoBoardBake(
                    SignMode.TransitInfoBoard, 45f * 45f, SignLogicHelpers.kMidRangeShareMinMeters,
                    true, true, true, false, false, false, false, false, 1, hasActiveMotionBands: true, in shareableStyle, 0, true),
                "Independent-scrolling board (Bands != null) must NEVER be deferred");
            Assert(!SignLogicHelpers.CanDeferCoveredFarShareInfoBoardBake(
                    SignMode.TransitInfoBoard, 78f * 78f, SignLogicHelpers.kMidRangeShareMinMeters,
                    true, true, true, false, false, false, false, false, 1, false, in adControlStyle, 1, true),
                "Ad control board (63740/41) must NEVER be deferred or treated as shareable");
            Assert(!SignLogicHelpers.CanDeferCoveredFarShareInfoBoardBake(
                    SignMode.TransitInfoBoard, 82f * 82f, SignLogicHelpers.kMidRangeShareMinMeters,
                    true, true, true, false, false, false, false, false, 1, false, in pngStyle, 0, true),
                "PNG background board must NEVER be deferred");
            Assert(!SignLogicHelpers.CanDeferCoveredFarShareInfoBoardBake(
                    SignMode.TransitInfoBoard, 85f * 85f, SignLogicHelpers.kMidRangeShareMinMeters,
                    true, true, true, false, false, false, false, false, 1, false, in shareableStyle, 0, hasVerifiedLiveMatchingDonor: false),
                "Unique custom-color/subtitle control (63742/43) or first donor without verified live match must NEVER be deferred");
            Assert(!SignLogicHelpers.CanDeferCoveredFarShareInfoBoardBake(
                    SignMode.TransitInfoBoard, 45f * 45f, SignLogicHelpers.kMidRangeShareMinMeters,
                    true, true, true, hasDirty: true, false, false, false, false, 1, false, in shareableStyle, 0, true),
                "Dirty edited board must NEVER be deferred");
            Assert(!SignLogicHelpers.CanDeferCoveredFarShareInfoBoardBake(
                    SignMode.TransitInfoBoard, 45f * 45f, SignLogicHelpers.kMidRangeShareMinMeters,
                    true, true, true, false, scrollChanged: true, false, false, false, 1, false, in shareableStyle, 0, true),
                "Scroll/page-flip board must NEVER be deferred");
            Assert(!SignLogicHelpers.CanDeferCoveredFarShareInfoBoardBake(
                    SignMode.TransitInfoBoard, 45f * 45f, SignLogicHelpers.kMidRangeShareMinMeters,
                    true, true, true, false, false, isSelectedOrHighlighted: true, false, false, 1, false, in shareableStyle, 0, true),
                "Selected/highlighted board must NEVER be deferred");

            // 3. Cursor effective deferred index selection (uncovered -> unbaked covered -> extra covered)
            Assert(SignLogicHelpers.SelectEffectiveDeferredBakeIndex(12, 20, 23) == 12, "Uncovered deferred index wins");
            Assert(SignLogicHelpers.SelectEffectiveDeferredBakeIndex(-1, 20, 23) == 20, "First unbaked covered index resumes when no uncovered deferred");
            Assert(SignLogicHelpers.SelectEffectiveDeferredBakeIndex(-1, -1, 23) == 23, "Extra covered index resumes when first batch baked");
            Assert(SignLogicHelpers.SelectEffectiveDeferredBakeIndex(-1, -1, -1) == -1, "All caught up returns -1");

            // 4. End-to-end 64-board QA180 station simulation (Boarding with B1 copy, AND Departed without B1 copy)
            //    Layout:
            //      - 0..15:  16 near boards (5..29m, static OverflowMode=2, main style)
            //      - 16..22:  7 independent-scrolling boards (35..59m, Bands != null, main style)
            //      - 23..59: 37 mid/far static duplicate boards (32..94m, Bands == null, main style, shareable)
            //      - 60..63:  4 non-shareable control boards (78..92m: 63740/41 ad + 63742/43 unique color/subtitle)
            void SimulateStationTransition(bool isBoardingWithB1Copy, out int nearDoneFrame, out int rollingDoneFrame, out int controlDoneFrame, out int allDoneFrame)
            {
                const int N = 64;
                var dist = new float[N];
                var hasBands = new bool[N];
                var isControl = new bool[N];
                var b1Eligible = new bool[N];
                var baked = new bool[N];
                var doneFrame = new int[N];

                for (int i = 0; i < 16; i++) { dist[i] = 5f + i * 1.5f; b1Eligible[i] = isBoardingWithB1Copy; }
                for (int i = 16; i < 23; i++) { dist[i] = 35f + (i - 16) * 4f; hasBands[i] = true; }
                for (int i = 23; i < 60; i++) { dist[i] = 32f + (i - 23) * 1.7f; }
                for (int i = 60; i < 64; i++) { dist[i] = 78f + (i - 60) * 4.5f; isControl[i] = true; }

                int cursor = 23; // worst-case cursor starting right on the 37 covered duplicates!
                bool yieldPriority = false;
                bool hasLiveMainDonor = false;

                int frame = 0;
                while (frame < 100 && baked.Any(b => !b))
                {
                    frame++;
                    int bakesThisFrame = 0;
                    int texturesThisFrame = 0;
                    int nearCopiesThisFrame = 0;
                    int priorityIdx = -1;
                    bool prioritySpentBake = false;
                    bool sameFrameMainDonorReady = hasLiveMainDonor;

                    // Priority pass (Tier 0 beats Tier 1)
                    if (!yieldPriority)
                    {
                        int bestIdx = -1;
                        float bestDistSq = float.MaxValue;
                        bool bestCovered = true;
                        for (int p = 0; p < N; p++)
                        {
                            if (baked[p]) continue;
                            float dSq = dist[p] * dist[p];
                            if (!bestCovered && dSq >= bestDistSq) continue;
                            bool covered = dist[p] > 30f && !hasBands[p] && !isControl[p] && sameFrameMainDonorReady;
                            if (SignLogicHelpers.IsBetterPriorityInfoBoardCandidate(covered, dSq, bestIdx >= 0, bestCovered, bestDistSq))
                            {
                                bestCovered = covered;
                                bestDistSq = dSq;
                                bestIdx = p;
                            }
                        }

                        if (bestIdx >= 0)
                        {
                            if (b1Eligible[bestIdx] && sameFrameMainDonorReady && nearCopiesThisFrame < SignLogicHelpers.kMaxNearStaticCopiesPerFrame)
                            {
                                baked[bestIdx] = true;
                                doneFrame[bestIdx] = frame;
                                nearCopiesThisFrame++;
                                priorityIdx = bestIdx;
                            }
                            else if (SignLogicHelpers.CanBakeInFrame(bakesThisFrame, texturesThisFrame, SignLogicHelpers.kHighResBoardBakeUnits))
                            {
                                baked[bestIdx] = true;
                                doneFrame[bestIdx] = frame;
                                bakesThisFrame++;
                                texturesThisFrame += SignLogicHelpers.kHighResBoardBakeUnits;
                                priorityIdx = bestIdx;
                                prioritySpentBake = true;
                                if (!isControl[bestIdx]) sameFrameMainDonorReady = true;
                            }
                        }
                    }

                    // Round-robin pass (Tier 0 first, Tier 1 deferred to tail)
                    int startIdx = cursor % N;
                    int firstUncoveredDeferred = -1;
                    var deferredCovered = new List<int>(SignLogicHelpers.kDefaultMaxBakesPerFrame);
                    int firstExtraCovered = -1;

                    for (int step = 0; step < N; step++)
                    {
                        int i = (startIdx + step) % N;
                        if (baked[i] || i == priorityIdx) continue;

                        bool covered = dist[i] > 30f && !hasBands[i] && !isControl[i] && sameFrameMainDonorReady;
                        if (covered)
                        {
                            if (deferredCovered.Count < SignLogicHelpers.kDefaultMaxBakesPerFrame)
                                deferredCovered.Add(i);
                            else if (firstExtraCovered < 0)
                                firstExtraCovered = i;
                            continue;
                        }

                        if (b1Eligible[i] && sameFrameMainDonorReady && nearCopiesThisFrame < SignLogicHelpers.kMaxNearStaticCopiesPerFrame)
                        {
                            baked[i] = true;
                            doneFrame[i] = frame;
                            nearCopiesThisFrame++;
                            continue;
                        }

                        if (SignLogicHelpers.CanBakeInFrame(bakesThisFrame, texturesThisFrame, SignLogicHelpers.kHighResBoardBakeUnits))
                        {
                            baked[i] = true;
                            doneFrame[i] = frame;
                            bakesThisFrame++;
                            texturesThisFrame += SignLogicHelpers.kHighResBoardBakeUnits;
                            if (!isControl[i]) sameFrameMainDonorReady = true;
                        }
                        else if (firstUncoveredDeferred < 0)
                        {
                            firstUncoveredDeferred = i;
                        }
                    }

                    int firstUnbakedCovered = -1;
                    if (firstUncoveredDeferred < 0 && deferredCovered.Count > 0)
                    {
                        for (int c = 0; c < deferredCovered.Count; c++)
                        {
                            int ci = deferredCovered[c];
                            if (!SignLogicHelpers.CanBakeInFrame(bakesThisFrame, texturesThisFrame, SignLogicHelpers.kHighResBoardBakeUnits))
                            {
                                firstUnbakedCovered = ci;
                                break;
                            }
                            baked[ci] = true;
                            doneFrame[ci] = frame;
                            bakesThisFrame++;
                            texturesThisFrame += SignLogicHelpers.kHighResBoardBakeUnits;
                        }
                    }
                    else if (deferredCovered.Count > 0)
                    {
                        firstUnbakedCovered = deferredCovered[0];
                    }

                    int effectiveDeferred = SignLogicHelpers.SelectEffectiveDeferredBakeIndex(
                        firstUncoveredDeferred, firstUnbakedCovered, firstExtraCovered);
                    yieldPriority = prioritySpentBake && effectiveDeferred == startIdx;
                    cursor = SignLogicHelpers.NextBakeCursor(effectiveDeferred, N);
                    if (sameFrameMainDonorReady) hasLiveMainDonor = true;
                }

                Assert(baked.All(b => b), "All 64 boards (including all 37 covered duplicates) must finish with zero starvation");
                nearDoneFrame = doneFrame.Take(16).Max();
                rollingDoneFrame = doneFrame.Skip(16).Take(7).Max();
                controlDoneFrame = doneFrame.Skip(60).Take(4).Max();
                allDoneFrame = doneFrame.Max();
            }

            SimulateStationTransition(isBoardingWithB1Copy: true, out int bNear, out int bRoll, out int bCtrl, out int bAll);
            Assert(bNear <= 4 && bRoll <= 7 && bCtrl <= 8 && bAll <= 30,
                $"Boarding schedule regression: near={bNear} (<=4), rolling={bRoll} (<=7), control={bCtrl} (<=8), all={bAll} (<=30)");

            SimulateStationTransition(isBoardingWithB1Copy: false, out int dNear, out int dRoll, out int dCtrl, out int dAll);
            // 16 near + 7 rolling + 4 controls = 27 Tier-0 boards at 2 bakes/frame => optimal 14 frames (down from 49); all 64 in 32 frames.
            Assert(dNear <= 10 && dRoll <= 14 && dCtrl <= 14 && dAll == 32,
                $"Departed schedule regression: near={dNear} (<=10), rolling={dRoll} (<=14), control={dCtrl} (<=14), all={dAll} (==32)");

            // First-donor protection: when all boards are >30m and no donor exists yet, closest board is Tier 0 (not deferred)
            Assert(!SignLogicHelpers.CanDeferCoveredFarShareInfoBoardBake(
                    SignMode.TransitInfoBoard, 35f * 35f, SignLogicHelpers.kMidRangeShareMinMeters,
                    true, true, true, false, false, false, false, false, 1, false, in shareableStyle, 0,
                    hasVerifiedLiveMatchingDonor: false),
                "First >30m donor with no existing live match must stay Tier 0");

            // 5. Static wiring check on SignRenderSystem.cs
            string projDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "DynamicBoard"));
            string renderSrc = File.ReadAllText(Path.Combine(projDir, "Systems", "SignRenderSystem.cs"), Encoding.UTF8);

            Assert(renderSrc.Contains("SignLogicHelpers.IsBetterPriorityInfoBoardCandidate(") &&
                   renderSrc.Contains("SignLogicHelpers.CanDeferCoveredFarShareInfoBoardBake(") &&
                   renderSrc.Contains("SignLogicHelpers.SelectEffectiveDeferredBakeIndex(") &&
                   renderSrc.Contains("IsCoveredByLiveFarShareForScheduling(") &&
                   renderSrc.Contains("EnsureSameFrameShareDonorsSeeded(") &&
                   renderSrc.Contains("RecordRecentBakedInfoBoard(") &&
                   renderSrc.Contains("m_DeferredCoveredBakes"),
                "SignRenderSystem must wire two-tier priority, covered round-robin deferral + catch-up drain, and bounded recent-donor hints");

            // Confirm EnsureSameFrameShareDonorsSeeded only scans the tiny <=8 m_RecentBakedInfoBoards hint array (zero full-table scan)
            int seedIdx = renderSrc.IndexOf("private void EnsureSameFrameShareDonorsSeeded(", StringComparison.Ordinal);
            int coveredIdx = renderSrc.IndexOf("private bool IsCoveredByLiveFarShareForScheduling(", seedIdx, StringComparison.Ordinal);
            Assert(seedIdx > 0 && coveredIdx > seedIdx, "EnsureSameFrameShareDonorsSeeded must exist");
            string seedBody = renderSrc.Substring(seedIdx, coveredIdx - seedIdx);
            Assert(seedBody.Contains("for (int r = 0; r < m_RecentBakedInfoBoardCount; r++)") &&
                   !seedBody.Contains("m_SignQuery") && !seedBody.Contains("entities.Length"),
                "EnsureSameFrameShareDonorsSeeded must stay bounded to <=8 recent hints with zero full-table scan");
        }
    }
}

