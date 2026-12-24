using System;
using System.Collections.Generic;
using System.Text;
using Colossal.Serialization.Entities;
using DynamicBoard.Components;
using Unity.Mathematics;
using UnityEngine;
using Entity = Unity.Entities.Entity;

namespace DynamicBoard.Core
{
    // One synchronous refresh batch. Keep only the last stop per history key:
    // if the stop changes, the shared departure history must be evaluated again.
    internal sealed class VehicleStatusBatch
    {
        private readonly Dictionary<(Entity waypoint, Entity route), (Entity stop, int mode, TransitVehicleStatus status)>
            entries = new Dictionary<(Entity, Entity), (Entity, int, TransitVehicleStatus)>(32);

        public void Clear() => entries.Clear();

        public bool TryGet(Entity stop, Entity waypoint, Entity route, int mode, out TransitVehicleStatus status)
        {
            if (entries.TryGetValue((waypoint, route), out var value) && value.stop == stop && value.mode == mode)
            {
                status = value.status;
                return true;
            }
            status = default;
            return false;
        }

        public void Store(Entity stop, Entity waypoint, Entity route, int mode, TransitVehicleStatus status)
        {
            var key = (waypoint, route);
            if (entries.Count < 512 || entries.ContainsKey(key))
                entries[key] = (stop, mode, status);
        }
    }

    // Raw names only. Route-specific platform pairing and display names stay local to each row.
    internal sealed class WaypointNameBatch
    {
        private readonly Dictionary<Unity.Entities.Entity, (string name, Unity.Entities.Entity identity)> entries
            = new Dictionary<Unity.Entities.Entity, (string, Unity.Entities.Entity)>(64);

        public void Clear() => entries.Clear();

        public bool TryGet(Unity.Entities.Entity waypoint, out string name, out Unity.Entities.Entity identity)
        {
            bool found = entries.TryGetValue(waypoint, out var value);
            name = value.name;
            identity = value.identity;
            return found;
        }

        public void Store(Unity.Entities.Entity waypoint, string name, Unity.Entities.Entity identity)
        {
            if (entries.Count < 512)
                entries[waypoint] = (name, identity);
        }
    }

    // QA136: Bounded, synchronous-batch-only entity display name cache keyed by full Entity (Index + Version).
    // Active only while a RefreshInfoBoard batch is open via Begin()/End() in try/finally;
    // calls outside an active batch (e.g. map pick/hover preview) never read or store entries.
    internal sealed class EntityNameBatch
    {
        public const int kMaxEntries = 512;

        private readonly Dictionary<Entity, string> entries = new Dictionary<Entity, string>(64);
        private int activeDepth;

        public bool IsActive => activeDepth > 0;
        public int Count => entries.Count;

        public void Begin()
        {
            entries.Clear();
            activeDepth++;
        }

        public void End()
        {
            entries.Clear();
            if (activeDepth > 0)
                activeDepth--;
        }

        public void Clear()
        {
            activeDepth = 0;
            entries.Clear();
        }

        public bool TryGet(Entity entity, out string name)
        {
            if (activeDepth <= 0)
            {
                name = null;
                return false;
            }
            return entries.TryGetValue(entity, out name);
        }

        public void Store(Entity entity, string name)
        {
            if (activeDepth <= 0 || name == null)
                return;
            if (entries.Count < kMaxEntries || entries.ContainsKey(entity))
                entries[entity] = name;
        }
    }

    /// <summary>
    /// QA157: Lightweight bounded per-board snapshot of active stop boarding occupancy
    /// (stop Entity -> BoardingVehicle.m_Vehicle). Reuses internal lists with zero steady-state allocations
    /// and detects both arrival (Null -> veh / vehA -> vehB) and departure (veh -> Null) transitions.
    /// </summary>
    internal sealed class BoardStopOccupancyTracker
    {
        private readonly List<Entity> m_Stops = new List<Entity>(8);
        private readonly List<Entity> m_Vehicles = new List<Entity>(8);

        public int Count => m_Stops.Count;
        public Entity GetStop(int index) => m_Stops[index];
        public Entity GetVehicle(int index) => m_Vehicles[index];

        public void Clear()
        {
            m_Stops.Clear();
            m_Vehicles.Clear();
        }

        public void BeginSnapshot()
        {
            m_Stops.Clear();
            m_Vehicles.Clear();
        }

        public bool TryAddStopSnapshot(Entity stop, Entity boardingVehicle)
        {
            if (m_Stops.Count >= SignLogicHelpers.kMaxTrackedOccupancyStopsPerBoard)
                return false;
            m_Stops.Add(stop);
            m_Vehicles.Add(boardingVehicle);
            return true;
        }

        public bool HasChanged(int index, Entity currentVehicle)
        {
            return index >= 0 && index < m_Vehicles.Count && m_Vehicles[index] != currentVehicle;
        }
    }

    /// <summary>
    /// Snapshot of all global SignStyleData fields that affect rendered street fingerpost arm
    /// face textures or screen materials. Value-type, zero-allocation comparison.
    /// </summary>
    public struct StreetSignGlobalVisualKey : IEquatable<StreetSignGlobalVisualKey>
    {
        public Unity.Collections.FixedString64Bytes FontName;
        public int Typography;
        public BackgroundMode BackgroundMode;
        public PngFitMode PngFitMode;
        public Unity.Collections.FixedString128Bytes BackgroundPngName;
        public int BackgroundOverlayAlphaBits;
        public uint BackgroundColorRgba;
        public uint PrimaryTextColorRgba;
        public uint SecondaryTextColorRgba;
        public uint AccentColorRgba;
        public BackgroundPattern Pattern;
        public StreetArmShape StreetArmShape;
        public byte StreetLayout;
        public int EmissiveIntensityBits;

        public static StreetSignGlobalVisualKey FromStyle(in SignStyleData style)
        {
            return new StreetSignGlobalVisualKey
            {
                FontName = style.FontName,
                Typography = style.TypographyKey,
                BackgroundMode = style.BackgroundMode,
                PngFitMode = style.PngFitMode,
                BackgroundPngName = style.BackgroundPngName,
                BackgroundOverlayAlphaBits = NormalizeFloatBits(style.BackgroundOverlayAlpha),
                BackgroundColorRgba = PackRgba(style.BackgroundColor),
                PrimaryTextColorRgba = PackRgba(style.PrimaryTextColor),
                SecondaryTextColorRgba = PackRgba(style.SecondaryTextColor),
                AccentColorRgba = PackRgba(style.AccentColor),
                Pattern = style.Pattern,
                StreetArmShape = SignLogicHelpers.NormalizeStreetArmShape((int)style.StreetArmShape),
                StreetLayout = style.StreetLayout,
                EmissiveIntensityBits = NormalizeFloatBits(style.EmissiveIntensity)
            };
        }

        private static int NormalizeFloatBits(float value)
        {
            if (float.IsNaN(value))
                return 0x7FC00000;
            return value == 0f ? 0 : math.asint(value);
        }

        internal static uint PackRgba(Color32 c)
        {
            return (uint)c.r | ((uint)c.g << 8) | ((uint)c.b << 16) | ((uint)c.a << 24);
        }

        public bool Equals(StreetSignGlobalVisualKey other)
        {
            return BackgroundMode == other.BackgroundMode &&
                   PngFitMode == other.PngFitMode &&
                   BackgroundOverlayAlphaBits == other.BackgroundOverlayAlphaBits &&
                   BackgroundColorRgba == other.BackgroundColorRgba &&
                   PrimaryTextColorRgba == other.PrimaryTextColorRgba &&
                   SecondaryTextColorRgba == other.SecondaryTextColorRgba &&
                   AccentColorRgba == other.AccentColorRgba &&
                   Pattern == other.Pattern &&
                   StreetArmShape == other.StreetArmShape &&
                   StreetLayout == other.StreetLayout &&
                   EmissiveIntensityBits == other.EmissiveIntensityBits &&
                   FontName.Equals(other.FontName) &&
                   Typography == other.Typography &&
                   BackgroundPngName.Equals(other.BackgroundPngName);
        }

        public override bool Equals(object obj) => obj is StreetSignGlobalVisualKey other && Equals(other);

        internal static int HashFixedString64(in Unity.Collections.FixedString64Bytes fs)
        {
            unchecked
            {
                int len = fs.Length;
                int h = 17 * 31 + len;
                for (int i = 0; i < len; i++)
                    h = h * 31 + fs[i];
                return h;
            }
        }

        internal static int HashFixedString128(in Unity.Collections.FixedString128Bytes fs)
        {
            unchecked
            {
                int len = fs.Length;
                int h = 17 * 31 + len;
                for (int i = 0; i < len; i++)
                    h = h * 31 + fs[i];
                return h;
            }
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + HashFixedString64(in FontName);
                h = h * 31 + Typography;
                h = h * 31 + (int)BackgroundMode;
                h = h * 31 + (int)PngFitMode;
                h = h * 31 + HashFixedString128(in BackgroundPngName);
                h = h * 31 + BackgroundOverlayAlphaBits;
                h = h * 31 + (int)BackgroundColorRgba;
                h = h * 31 + (int)PrimaryTextColorRgba;
                h = h * 31 + (int)SecondaryTextColorRgba;
                h = h * 31 + (int)AccentColorRgba;
                h = h * 31 + (int)Pattern;
                h = h * 31 + (int)StreetArmShape;
                h = h * 31 + StreetLayout;
                h = h * 31 + EmissiveIntensityBits;
                return h;
            }
        }
    }

    /// <summary>
    /// Snapshot of per-slot visual inputs for a street fingerpost arm (both face textures).
    /// Excludes WorldYawRadians so direction-only updates sync without re-baking textures.
    /// </summary>
    public struct StreetArmSlotVisualKey : IEquatable<StreetArmSlotVisualKey>
    {
        public string Label;
        public string DistanceText;
        public bool UseCustomStyle;
        public uint BgColorRgba;
        public uint TextColorRgba;
        public uint DistanceColorRgba;
        public BackgroundPattern Pattern;

        public static StreetArmSlotVisualKey Create(
            string label,
            string distanceText,
            bool useCustomStyle,
            Color32 bgColor,
            Color32 textColor,
            Color32 distanceColor,
            BackgroundPattern pattern)
        {
            return new StreetArmSlotVisualKey
            {
                Label = label ?? string.Empty,
                DistanceText = distanceText ?? string.Empty,
                UseCustomStyle = useCustomStyle,
                BgColorRgba = useCustomStyle ? StreetSignGlobalVisualKey.PackRgba(bgColor) : 0u,
                TextColorRgba = useCustomStyle ? StreetSignGlobalVisualKey.PackRgba(textColor) : 0u,
                DistanceColorRgba = useCustomStyle ? StreetSignGlobalVisualKey.PackRgba(distanceColor) : 0u,
                Pattern = useCustomStyle ? pattern : BackgroundPattern.None
            };
        }

        public bool Equals(StreetArmSlotVisualKey other)
        {
            return UseCustomStyle == other.UseCustomStyle &&
                   BgColorRgba == other.BgColorRgba &&
                   TextColorRgba == other.TextColorRgba &&
                   DistanceColorRgba == other.DistanceColorRgba &&
                   Pattern == other.Pattern &&
                   string.Equals(Label, other.Label, StringComparison.Ordinal) &&
                   string.Equals(DistanceText, other.DistanceText, StringComparison.Ordinal);
        }

        public override bool Equals(object obj) => obj is StreetArmSlotVisualKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + (Label != null ? StringComparer.Ordinal.GetHashCode(Label) : 0);
                h = h * 31 + (DistanceText != null ? StringComparer.Ordinal.GetHashCode(DistanceText) : 0);
                h = h * 31 + (UseCustomStyle ? 1 : 0);
                h = h * 31 + (int)BgColorRgba;
                h = h * 31 + (int)TextColorRgba;
                h = h * 31 + (int)DistanceColorRgba;
                h = h * 31 + (int)Pattern;
                return h;
            }
        }
    }

    /// <summary>
    /// QA163: Strict visual-equivalence lookup key for temporary far-distance (>65m) InfoBoard screen
    /// material reuse during a single frame. Covers size, rounded-corner mask, page, station/prompt text,
    /// row count/hash, and every InfoBoard-affecting SignStyleData field. Always paired with exact
    /// row-by-row equality check before accepting a donor.
    /// </summary>
    public struct InfoBoardScreenShareKey : IEquatable<InfoBoardScreenShareKey>
    {
        public BoardSize Size;
        public bool RoundedCorners;
        public int Page;
        public int PageCount;
        public bool HasBoundStop;
        public string StationName;
        public string EmptyPrompt;
        public int RowCount;
        public int RowsHash;

        public Unity.Collections.FixedString64Bytes FontName;
        public int Typography;
        public uint BackgroundColorRgba;
        public uint PrimaryTextColorRgba;
        public uint SecondaryTextColorRgba;
        public int EmissiveIntensityBits;
        public BackgroundPattern Pattern;
        public InfoBoardLayoutPreset LayoutPreset;
        public uint HeaderBgColorRgba;
        public uint HeaderTextColorRgba;
        public uint AccentColorRgba;
        public uint ScrollBgColorRgba;
        public uint ScrollTextColorRgba;
        public uint OddRowRgba, EvenRowRgba, ClockRgba;
        public int ClockOptions;
        public byte FixedRowCount;
        public byte EnableScrollZone;
        public Unity.Collections.FixedString64Bytes HeaderSubtitle;
        public Unity.Collections.FixedString128Bytes ScrollNoticeText;
        public BackgroundPattern ScrollPattern;
        public byte OverflowMode;
        public byte PageSpeed;
        public Unity.Collections.FixedString64Bytes PanelLayout;

        public static InfoBoardScreenShareKey Create(
            BoardSize size,
            bool roundedCorners,
            int page,
            int pageCount,
            bool hasBoundStop,
            string stationName,
            string emptyPrompt,
            int rowCount,
            int rowsHash,
            in SignStyleData style)
        {
            return new InfoBoardScreenShareKey
            {
                Size = SignLogicHelpers.BoardLayoutSize(size),
                RoundedCorners = roundedCorners,
                Page = page,
                PageCount = pageCount,
                HasBoundStop = hasBoundStop,
                StationName = stationName ?? string.Empty,
                EmptyPrompt = hasBoundStop ? string.Empty : (emptyPrompt ?? string.Empty),
                RowCount = rowCount,
                RowsHash = rowsHash,
                FontName = style.FontName,
                Typography = style.TypographyKey,
                BackgroundColorRgba = StreetSignGlobalVisualKey.PackRgba(style.BackgroundColor),
                PrimaryTextColorRgba = StreetSignGlobalVisualKey.PackRgba(style.PrimaryTextColor),
                SecondaryTextColorRgba = StreetSignGlobalVisualKey.PackRgba(style.SecondaryTextColor),
                EmissiveIntensityBits = NormalizeFloatBits(style.EmissiveIntensity),
                Pattern = style.Pattern,
                LayoutPreset = style.LayoutPreset,
                HeaderBgColorRgba = StreetSignGlobalVisualKey.PackRgba(style.HeaderBgColor),
                HeaderTextColorRgba = StreetSignGlobalVisualKey.PackRgba(style.HeaderTextColor),
                AccentColorRgba = StreetSignGlobalVisualKey.PackRgba(style.AccentColor),
                ScrollBgColorRgba = StreetSignGlobalVisualKey.PackRgba(style.ScrollBgColor),
                ScrollTextColorRgba = StreetSignGlobalVisualKey.PackRgba(style.ScrollTextColor),
                ClockOptions = style.ClockOptions,
                ClockRgba = style.ClockMode == 0 ? 0 : StreetSignGlobalVisualKey.PackRgba(style.ClockColor),
                OddRowRgba = style.AlternateRows == 1 ? StreetSignGlobalVisualKey.PackRgba(style.RowBackground(0)) : 0,
                EvenRowRgba = style.AlternateRows == 1 ? StreetSignGlobalVisualKey.PackRgba(style.RowBackground(1)) : 0,
                FixedRowCount = style.FixedRowCount,
                EnableScrollZone = style.EnableScrollZone,
                HeaderSubtitle = style.HeaderSubtitle,
                ScrollNoticeText = style.ScrollNoticeText,
                ScrollPattern = style.ScrollPattern,
                OverflowMode = style.OverflowMode,
                PageSpeed = style.PageSpeed,
                PanelLayout = style.PanelLayout
            };
        }

        private static int NormalizeFloatBits(float value)
        {
            if (float.IsNaN(value))
                return 0x7FC00000;
            return value == 0f ? 0 : math.asint(value);
        }

        public bool HasSameStaticVisualConfig(in InfoBoardScreenShareKey other)
        {
            return Size == other.Size &&
                   RoundedCorners == other.RoundedCorners &&
                   Page == other.Page &&
                   PageCount == other.PageCount &&
                   HasBoundStop == other.HasBoundStop &&
                   BackgroundColorRgba == other.BackgroundColorRgba &&
                   PrimaryTextColorRgba == other.PrimaryTextColorRgba &&
                   SecondaryTextColorRgba == other.SecondaryTextColorRgba &&
                   EmissiveIntensityBits == other.EmissiveIntensityBits &&
                   Pattern == other.Pattern &&
                   LayoutPreset == other.LayoutPreset &&
                   HeaderBgColorRgba == other.HeaderBgColorRgba &&
                   HeaderTextColorRgba == other.HeaderTextColorRgba &&
                   AccentColorRgba == other.AccentColorRgba &&
                   ScrollBgColorRgba == other.ScrollBgColorRgba &&
                   ScrollTextColorRgba == other.ScrollTextColorRgba &&
                   ClockOptions == other.ClockOptions && ClockRgba == other.ClockRgba &&
                   OddRowRgba == other.OddRowRgba && EvenRowRgba == other.EvenRowRgba &&
                   FixedRowCount == other.FixedRowCount &&
                   EnableScrollZone == other.EnableScrollZone &&
                   ScrollPattern == other.ScrollPattern &&
                   OverflowMode == other.OverflowMode &&
                   PageSpeed == other.PageSpeed &&
                   string.Equals(StationName, other.StationName, StringComparison.Ordinal) &&
                   string.Equals(EmptyPrompt, other.EmptyPrompt, StringComparison.Ordinal) &&
                   FontName.Equals(other.FontName) &&
                   Typography == other.Typography &&
                   HeaderSubtitle.Equals(other.HeaderSubtitle) &&
                   ScrollNoticeText.Equals(other.ScrollNoticeText) &&
                   PanelLayout.Equals(other.PanelLayout);
        }

        public bool Equals(InfoBoardScreenShareKey other)
        {
            return RowCount == other.RowCount &&
                   RowsHash == other.RowsHash &&
                   HasSameStaticVisualConfig(in other);
        }

        public override bool Equals(object obj) => obj is InfoBoardScreenShareKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + (int)Size;
                h = h * 31 + (RoundedCorners ? 1 : 0);
                h = h * 31 + Page;
                h = h * 31 + PageCount;
                h = h * 31 + (HasBoundStop ? 1 : 0);
                h = h * 31 + RowCount;
                h = h * 31 + RowsHash;
                h = h * 31 + (StationName != null ? StringComparer.Ordinal.GetHashCode(StationName) : 0);
                h = h * 31 + (EmptyPrompt != null ? StringComparer.Ordinal.GetHashCode(EmptyPrompt) : 0);
                h = h * 31 + StreetSignGlobalVisualKey.HashFixedString64(in FontName);
                h = h * 31 + Typography;
                h = h * 31 + (int)BackgroundColorRgba;
                h = h * 31 + (int)PrimaryTextColorRgba;
                h = h * 31 + (int)SecondaryTextColorRgba;
                h = h * 31 + EmissiveIntensityBits;
                h = h * 31 + (int)Pattern;
                h = h * 31 + (int)LayoutPreset;
                h = h * 31 + (int)HeaderBgColorRgba;
                h = h * 31 + (int)HeaderTextColorRgba;
                h = h * 31 + (int)AccentColorRgba;
                h = h * 31 + (int)ScrollBgColorRgba;
                h = h * 31 + (int)ScrollTextColorRgba;
                h = h * 31 + ClockOptions;
                h = h * 31 + (int)ClockRgba;
                h = h * 31 + (int)OddRowRgba;
                h = h * 31 + (int)EvenRowRgba;
                h = h * 31 + FixedRowCount;
                h = h * 31 + EnableScrollZone;
                h = h * 31 + StreetSignGlobalVisualKey.HashFixedString64(in HeaderSubtitle);
                h = h * 31 + StreetSignGlobalVisualKey.HashFixedString128(in ScrollNoticeText);
                h = h * 31 + (int)ScrollPattern;
                h = h * 31 + OverflowMode;
                h = h * 31 + PageSpeed;
                h = h * 31 + StreetSignGlobalVisualKey.HashFixedString64(in PanelLayout);
                return h;
            }
        }
    }

    /// <summary>
    /// QA165: Metadata-only snapshot of a recipient InfoBoard's last validated far-share match.
    /// Never holds a Unity Material reference across frames; used only to verify that the previous
    /// donor is still alive, visible, and holds the exact same baked content/material version when
    /// no same-frame exact match is temporarily available (preventing flash-back to stale textures).
    /// </summary>
    public struct FarShareFallbackRecord
    {
        public bool Valid;
        public Entity DonorEntity;
        public uint DonorBakedRevision;
        public int DonorMaterialVersion;
        public int DonorAssetGeneration;
        public uint RecipientBakedRevisionAtMatch;
        public uint RecipientMatchedContentRevision;
        public InfoBoardScreenShareKey MatchedKey;

        public static FarShareFallbackRecord Create(
            Entity donorEntity,
            uint donorBakedRevision,
            int donorMaterialVersion,
            int donorAssetGeneration,
            uint recipientBakedRevisionAtMatch,
            uint recipientMatchedContentRevision,
            in InfoBoardScreenShareKey matchedKey)
        {
            return new FarShareFallbackRecord
            {
                Valid = donorEntity != Entity.Null && donorMaterialVersion > 0,
                DonorEntity = donorEntity,
                DonorBakedRevision = donorBakedRevision,
                DonorMaterialVersion = donorMaterialVersion,
                DonorAssetGeneration = donorAssetGeneration,
                RecipientBakedRevisionAtMatch = recipientBakedRevisionAtMatch,
                RecipientMatchedContentRevision = recipientMatchedContentRevision,
                MatchedKey = matchedKey
            };
        }
    }

    /// <summary>
    /// QA179: Lookup key for same-frame near-range (&lt;=30m) static exact texture copy donors.
    /// Pairs InfoBoardScreenShareKey with an order-independent hash of BoardingProofs so boards
    /// displaying identical text for different stops/platforms never collide, always followed by
    /// exact AreInfoBoardDisplayRowsEqual and AreBoardingProofListsEqual checks.
    /// </summary>
    public struct NearStaticCopyDonorKey : IEquatable<NearStaticCopyDonorKey>
    {
        public InfoBoardScreenShareKey VisualKey;
        public int BoardingProofsHash;

        public NearStaticCopyDonorKey(in InfoBoardScreenShareKey visualKey, int boardingProofsHash)
        {
            VisualKey = visualKey;
            BoardingProofsHash = boardingProofsHash;
        }

        public bool Equals(NearStaticCopyDonorKey other)
        {
            return BoardingProofsHash == other.BoardingProofsHash &&
                   VisualKey.Equals(other.VisualKey);
        }

        public override bool Equals(object obj) => obj is NearStaticCopyDonorKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return (VisualKey.GetHashCode() * 397) ^ BoardingProofsHash;
            }
        }
    }

    /// <summary>
    /// QA174: Exact (Stop, Waypoint, Route) provenance for a resolved Boarding row.
    /// Uniquely identifies both transit line (Route) and travel direction/platform (Stop + Waypoint)
    /// so shared multi-line stops and bidirectional hubs verify live occupancy accurately.
    /// </summary>
    public struct BoardingRowProof : IEquatable<BoardingRowProof>
    {
        public Entity StopEntity;
        public Entity WaypointEntity;
        public Entity RouteEntity;
        public SupportedTransportMask Transport;

        public bool Equals(BoardingRowProof other)
        {
            return StopEntity.Equals(other.StopEntity) &&
                   WaypointEntity.Equals(other.WaypointEntity) &&
                   RouteEntity.Equals(other.RouteEntity);
        }

        public override bool Equals(object obj) => obj is BoardingRowProof other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + StopEntity.GetHashCode();
                h = h * 31 + WaypointEntity.GetHashCode();
                h = h * 31 + RouteEntity.GetHashCode();
                return h;
            }
        }
    }

    public struct TopologyEdgeInfo
    {
        public int EdgeId;
        public int StartNodeId;
        public int EndNodeId;
        public float Length;
    }

    public struct TopologySolveResult
    {
        public bool Found;
        public float TotalDistance;
        public bool FirstStepToEnd;
        public int CornerExitEdgeId; // -1 if none (stay on start edge)
        public bool CornerExitFromStart;
    }

    public struct VehicleStatusSample
    {
        public bool IsActive;
        public bool IsBoardingFlag;
        public bool IsArrivingFlag;
        public bool HasTarget;
        public bool TargetMatchesThisStop;
        public float HorizontalDistance;
        public float VerticalDistance;
        public float RemainingPathLowerBound;
    }

    /// <summary>
    /// QA129: Single CarNavigationLane sample projected into ECS-independent values for zero-allocation lower-bound validation.
    /// </summary>
    public struct BusNavLaneSample
    {
        public float2 EndPosXz;
        public bool HasCurveGeometry;
        public bool IsEndOfPath;
        public bool IsInvalidOrStale;
    }

    /// <summary>
    /// QA129: Stack-only, zero-allocation backward-walk accumulator for exhausted-path bus navigation lanes.
    /// Enforces finite inputs, at most 12 sampled segments, tail EndOfPath within 30m of the stop,
    /// and conservative 0m fallback whenever any sampled lane is stale/invalid, missing curve geometry, or non-finite.
    /// </summary>
    public struct BusNavLowerBoundAccumulator
    {
        private float2 m_VehiclePosXz;
        private float2 m_StopPosXz;
        private float2 m_PrevEndXz;
        private float m_ChordSum;
        private int m_SampledCount;
        private bool m_Valid;

        public bool IsValid => m_Valid;
        public int SampledCount => m_SampledCount;

        public static BusNavLowerBoundAccumulator Create(float2 vehiclePosXz, float2 stopPosXz)
        {
            bool ok = math.all(math.isfinite(vehiclePosXz)) && math.all(math.isfinite(stopPosXz));
            return new BusNavLowerBoundAccumulator
            {
                m_VehiclePosXz = vehiclePosXz,
                m_StopPosXz = stopPosXz,
                m_Valid = ok
            };
        }

        public bool TryAddTailFirst(in BusNavLaneSample sample)
        {
            if (!m_Valid)
                return false;

            if (m_SampledCount >= SignLogicHelpers.kMaxBusPathSampledElements)
                return true;

            if (sample.IsInvalidOrStale || !sample.HasCurveGeometry || !math.all(math.isfinite(sample.EndPosXz)))
            {
                m_Valid = false;
                return false;
            }

            if (m_SampledCount == 0)
            {
                if (!sample.IsEndOfPath)
                {
                    m_Valid = false;
                    return false;
                }

                float endToStop = math.distance(sample.EndPosXz, m_StopPosXz);
                if (!math.isfinite(endToStop) || endToStop > SignLogicHelpers.kMaxBusPathEndToStopDistance)
                {
                    m_Valid = false;
                    return false;
                }

                m_PrevEndXz = sample.EndPosXz;
                m_SampledCount = 1;
                return true;
            }

            float chord = math.distance(sample.EndPosXz, m_PrevEndXz);
            if (!math.isfinite(chord))
            {
                m_Valid = false;
                return false;
            }

            m_ChordSum += chord;
            if (!math.isfinite(m_ChordSum))
            {
                m_Valid = false;
                return false;
            }

            m_PrevEndXz = sample.EndPosXz;
            m_SampledCount++;
            return true;
        }

        public float Finish()
        {
            if (!m_Valid || m_SampledCount <= 0)
                return 0f;

            float total = m_ChordSum + math.distance(m_VehiclePosXz, m_PrevEndXz);
            if (!math.isfinite(total) || total <= 0f)
                return 0f;

            return total;
        }
    }

    public struct RowPlanResult
    {
        public int MaxSlots;
        public int EffectiveFixedSlots;
        public int ScrollSlots;
        public int PageIndex;
        public int TotalPages;
        public List<(int rowIndex, bool isScrollSection)> VisibleRows;
    }

    /// <summary>
    /// Pure, ECS-independent algorithms shared directly between CS2 systems and automated regression tests.
    /// </summary>
    public static class SignLogicHelpers
    {
        internal const string WindowsFontPrefix = "win:";
        internal static readonly string[] WindowsFonts = {
            "msyh.ttc", "Deng.ttf", "simhei.ttf", "simsun.ttc", "simkai.ttf", "simfang.ttf",
            "segoeui.ttf", "arial.ttf", "georgia.ttf", "consola.ttf", "times.ttf"
        };

        // Saves and presets may contain untrusted filenames. Keep only a leaf name
        // fitting FixedString64Bytes or one of our known Windows font identifiers.
        public static string SafeFontName(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > 61) return string.Empty;
            if (value.StartsWith(WindowsFontPrefix, StringComparison.Ordinal))
                return Array.IndexOf(WindowsFonts, value.Substring(WindowsFontPrefix.Length)) >= 0 ? value : string.Empty;
            if (Encoding.UTF8.GetByteCount(value) > 61 || value.Trim() != value) return string.Empty;
            foreach (char c in value)
                if (char.IsControl(c) || "\\/:*?\"<>|".IndexOf(c) >= 0) return string.Empty;
            return value.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) ||
                   value.EndsWith(".otf", StringComparison.OrdinalIgnoreCase) ||
                   value.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase) ? value : string.Empty;
        }

        // Use the same projected radius for drawing and picking. A cluster
        // should resolve to its closest marker in pixels, then by depth.
        internal static bool PreferEditMarker(float pixelsSq, float depth, float radius,
            float bestPixelsSq, float bestDepth)
            => depth > 0f && pixelsSq <= radius * radius &&
               (pixelsSq < bestPixelsSq || (pixelsSq == bestPixelsSq && depth < bestDepth));

        internal static float EditMarkerDiameter(float radius, float depth, float projectionHeight,
            bool orthographic)
            => projectionHeight > 0f && depth > 0f
                ? 4f * radius * (orthographic ? 1f : depth) / projectionHeight : 0f;

        public static string EmptyBoardPrompt(bool automatic, bool hasTargets, bool hasStop)
        {
            if (hasStop) return "本站暂无停靠线路";
            if (automatic) return "附近无匹配站点，请检查交通类型";
            return hasTargets ? "已选站点无匹配站台，请检查交通类型" : "请选择车站或站台";
        }

        public const float kCornerExitThresholdMeters = 16f;
        public const float kMaxVerticalPlatformDelta = 4.5f;
        public const float kMaxStreetTargetDistanceMeters = 1000f;
        public const int kMaxBusPathSampledElements = 12;
        public const float kMaxBusPathEndToStopDistance = 30f;

        /// <summary>
        /// QA129: True only when PathOwner has just finished consuming a non-empty PathElement buffer
        /// (e.g. m_ElementIndex == pathLength == 38), where remaining lanes still live in CarNavigationLane.
        /// </summary>
        public static bool IsBusPathJustExhausted(int elementIndex, int pathLength)
            => pathLength > 0 && elementIndex == pathLength;

        /// <summary>
        /// QA129: Pure evaluation wrapper over BusNavLowerBoundAccumulator matching the exact backward-walk
        /// validation performed by TransitInfoLogicSystem on CarNavigationLane.
        /// </summary>
        public static float EvaluateExhaustedBusNavLowerBound(
            IReadOnlyList<BusNavLaneSample> navLanes,
            float2 vehiclePosXz,
            float2 stopPosXz)
        {
            if (navLanes == null || navLanes.Count <= 0)
                return 0f;

            var acc = BusNavLowerBoundAccumulator.Create(vehiclePosXz, stopPosXz);
            if (!acc.IsValid)
                return 0f;

            int lastIdx = navLanes.Count - 1;
            int first = math.max(0, lastIdx - kMaxBusPathSampledElements + 1);
            for (int i = lastIdx; i >= first; i--)
            {
                BusNavLaneSample sample = navLanes[i];
                if (!acc.TryAddTailFirst(in sample))
                    return 0f;
            }

            return acc.Finish();
        }

        public static bool IsStreetTargetInRange(float meters)
            => meters >= 0 && meters <= kMaxStreetTargetDistanceMeters;

        public static string FormatDistance(float meters, bool streetLimit = false)
        {
            if (meters < 10f)
                return $"{Mathf.Max(1, Mathf.RoundToInt(meters))}m";
            if (meters < 100f)
                return $"{Mathf.RoundToInt(meters / 5f) * 5}m";
            if (meters < 950f)
                return $"{Mathf.RoundToInt(meters / 10f) * 10}m";
            // Keep the displayed straight-line distance on the correct side of the cutoff.
            if (streetLimit && meters <= 1050f)
                return (IsStreetTargetInRange(meters) ? Math.Floor(meters) : Math.Ceiling(meters)) + "m";
            return $"{(meters / 1000f):0.0}km";
        }

        /// <summary>
        /// Safely truncates a UTF-8 string to fit within a FixedString byte budget without splitting surrogate pairs or multi-byte codepoints.
        /// </summary>
        public static string TruncateUtf8Bytes(string input, int maxBytes)
        {
            if (string.IsNullOrEmpty(input) || maxBytes <= 0)
                return string.Empty;

            if (Encoding.UTF8.GetByteCount(input) <= maxBytes)
                return input;

            var sb = new StringBuilder(input.Length);
            char[] pairBuf = new char[2];
            int used = 0;
            for (int i = 0; i < input.Length; i++)
            {
                int step = char.IsHighSurrogate(input[i]) && i + 1 < input.Length && char.IsLowSurrogate(input[i + 1]) ? 2 : 1;
                pairBuf[0] = input[i];
                if (step == 2) pairBuf[1] = input[i + 1];
                int bytes = Encoding.UTF8.GetByteCount(pairBuf, 0, step);
                if (used + bytes > maxBytes)
                    break;
                sb.Append(input, i, step);
                used += bytes;
                if (step == 2) i++;
            }
            return sb.ToString();
        }

        /// <summary>
        /// DB-01: Generates a guaranteed-unique preset name that never collides with built-in names or existing files.
        /// </summary>
        public static string GenerateUniquePresetName(string requestedBase, ICollection<string> existingNames)
        {
            string baseName = string.IsNullOrWhiteSpace(requestedBase) ? "自定义风格" : requestedBase.Trim();
            var used = new HashSet<string>(existingNames ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);

            // If user provided an explicit custom name that doesn't collide, use it directly
            if (!string.IsNullOrWhiteSpace(requestedBase) && !used.Contains(baseName))
                return baseName;

            for (int n = 1; n < 100000; n++)
            {
                string candidate = $"{baseName}_{n}";
                if (!used.Contains(candidate))
                    return candidate;
            }

            return $"{baseName}_{DateTime.UtcNow.Ticks}";
        }

        // Four non-overlapping rectangles on a 20 x 20 grid, top-left origin.
        public struct PanelRect
        {
            public int X,Y,W,H;
            public bool Intersects(PanelRect b) => W>0 && b.W>0 && X<b.X+b.W && b.X<X+W && Y<b.Y+b.H && b.Y<Y+H;
        }

        public static PanelRect[] ParsePanels(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length>60) return null;
            if (value.Length<3 || (value[0]!='P' && value[0]!='H' && value[0]!='A') || value[1]!=':') return null;
            var parts=value.Substring(2).Split(';');
            if (parts.Length!=4) return null;
            var result=new PanelRect[4];
            for (int i=0;i<4;i++)
            {
                if (parts[i]=="-" && i!=1) continue;
                var n=parts[i].Split(',');
                if (n.Length!=4) return null;
                foreach (string token in n)
                    if (token.Length<1 || token.Length>2 || token[0]<'0' || token[0]>'9' ||
                        token.Length==2 && (token[1]<'0' || token[1]>'9')) return null;
                var r=new PanelRect{X=int.Parse(n[0]),Y=int.Parse(n[1]),W=int.Parse(n[2]),H=int.Parse(n[3])};
                if (r.X+r.W>20 || r.Y+r.H>20 || r.W<(i==1?11:4) || r.H<(i==1?10:2)) return null;
                for(int j=0;j<i;j++) if (r.Intersects(result[j])) return null;
                result[i]=r;
            }
            return result;
        }

        public static bool IsPids(InfoBoardLayoutPreset layout) => layout >= InfoBoardLayoutPreset.PidsChina;
        // Layouts that put live calls first and rotate the remaining directions.
        public static bool IsQueueLayout(InfoBoardLayoutPreset layout) => layout >= InfoBoardLayoutPreset.DynamicQueue;

        public const string kPidsDefaultPanels = "A:0,0,20,3;0,3,20,15;0,18,20,2;-";
        // PIDS faces always need zones, even if the player cleared them.
        public static string EffectivePanelLayout(InfoBoardLayoutPreset preset, string layout) =>
            string.IsNullOrEmpty(layout) && IsPids(preset) ? kPidsDefaultPanels : layout;

        // Small counts are exact. Larger ones move in steps, so a busy stop does not rebake
        // every nearby board whenever one more passenger arrives.
        public static int WaitingStep(int passengers) =>
            passengers < 10 ? passengers : passengers < 100 ? passengers / 5 * 5 : passengers / 10 * 10;

        public static int PanelSlots(BoardSize size, string layout)
        {
            return PanelSlots(size,ParsePanels(layout),layout);
        }

        public static int PanelSlots(BoardSize size,PanelRect[] panels,string layout)
        {
            if (panels==null) return GetBoardMaxRowSlots(size);
            if (layout[0]=='P') return 1;
            int cap=size==BoardSize.Small ? 2 : GetBoardMaxRowSlots(size);
            return Math.Min(cap,Math.Max(1,cap*panels[1].H/14));
        }

        public static string SafePanelLayout(string value) => ParsePanels(value)==null ? "" : value;
        private static readonly char[] s_InvalidFileNameChars = System.IO.Path.GetInvalidFileNameChars();
        public static string SafeAd(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || !value.EndsWith(".png",StringComparison.OrdinalIgnoreCase)
                || value.IndexOfAny(s_InvalidFileNameChars)>=0 ||
                System.Text.Encoding.UTF8.GetByteCount(value)>125) return "";
            // Explicit: GetInvalidFileNameChars is platform dependent.
            foreach (char c in value)
                if (char.IsControl(c) || "\\/:*?\"<>|".IndexOf(c) >= 0) return "";
            return value;
        }

        // Background names come from saves and presets too: leaf PNG names only.
        public static string SafeBackgroundName(string value) => SafeAd(value);

        public static byte ClampByte(int raw, int max) => (byte)(raw < 0 ? 0 : raw > max ? max : raw);
        public static float FiniteOr(float value, float fallback) =>
            float.IsNaN(value) || float.IsInfinity(value) ? fallback : value;

        // The board texture is at most 1024x512, so keep only a box-filtered copy of large images.
        // Colour is alpha weighted so transparent pixels do not bleed; remainder edge pixels are dropped.
        public static Color32[] DownscaleBackground(Color32[] pixels, ref int width, ref int height)
        {
            int k = Math.Min(width, height) / 1024;
            if (k < 2) return pixels;
            int outW = width / k, outH = height / k;
            long n = k * k;
            var result = new Color32[outW * outH];
            for (int y = 0; y < outH; y++)
            for (int x = 0; x < outW; x++)
            {
                long r = 0, g = 0, b = 0, a = 0;
                for (int dy = 0; dy < k; dy++)
                {
                    int row = (y * k + dy) * width + x * k;
                    for (int dx = 0; dx < k; dx++)
                    {
                        Color32 p = pixels[row + dx];
                        r += p.r * p.a; g += p.g * p.a; b += p.b * p.a; a += p.a;
                    }
                }
                if (a != 0)
                    result[y * outW + x] = new Color32((byte)((r + a / 2) / a), (byte)((g + a / 2) / a),
                        (byte)((b + a / 2) / a), (byte)((a + n / 2) / n));
            }
            width = outW;
            height = outH;
            return result;
        }

        public static string NormalizePoster(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "";
            var clean = new StringBuilder();
            foreach (char ch in text)
                clean.Append(char.IsControl(ch) ? ' ' : ch);
            string result = TruncateUtf8Bytes(clean.ToString().Trim(), 61).Trim();
            return result.Trim('|', ' ').Length == 0 ? "" : result;
        }

        // A negative index represents a timetable page. Visit each one before the posters.
        public static int PosterIndex(int mode, int routePages, int posterCount, int tick, out int pageCount)
        {
            int timetables = mode == 2 && posterCount > 0 ? 0 : Math.Max(1, routePages);
            pageCount = timetables + (mode == 0 ? 0 : posterCount);
            return Math.Max(0, tick) % pageCount - timetables;
        }

        // Zero means normal pagination. A temporary return to the first service must
        // not force a busy platform to replay the second service after every call.
        internal static int NextBoardPage(int page, int pages, int resume,
            IReadOnlyList<DynamicBoard.Rendering.TransitLineDisplayRow> rows = null)
        {
            if (pages <= 1) return 0;
            if (resume > page && resume < pages)
            {
                // Active directions form a contiguous prefix in the sorted queue.
                // Finish that prefix before returning to the interrupted rotation.
                if (page + 1 < resume && rows != null && page + 1 < rows.Count)
                {
                    var status = rows[page + 1].Status;
                    if (status == TransitVehicleStatus.Boarding || status == TransitVehicleStatus.Arriving)
                        return page + 1;
                }
                return resume;
            }
            return (page + 1) % pages;
        }

        internal static int QueueResumePage(int previous, int previousPage, int pages, bool interrupted,
            bool singleQueue, int displayedPage)
        {
            if (!singleQueue || pages <= 1) return 0;
            if (previous > displayedPage && previous < pages) return previous;
            if (displayedPage != 0) return 0;
            if (interrupted && previousPage > 0)
                return previousPage >= pages - 1 ? 1 : previousPage + 1;
            return previous < pages ? previous : 1;
        }

        public static float PageSeconds(int speed, bool classic)
            => speed == 1 ? 5f : speed == 2 ? 12f : classic ? 3.5f : 8f;

        // Only the first reveal rests. The next copy enters before the old one leaves.
        public static float MarqueeOffset(float period, float seconds, float pixelsPerSecond)
        {
            if (period <= 0 || seconds <= 1 || pixelsPerSecond <= 0) return 0;
            return ((seconds - 1f) * pixelsPerSecond) % period;
        }

        // Route waypoints are cyclic. At a terminus display the departing leg.
        public static (int start, int length) RouteLeg(List<int> ids, int current)
        {
            int n = ids.Count;
            if (n < 2 || current < 0 || current >= n) return (0,0);
            if (n == 2) return (current,1);
            int first = -1, second = -1;
            for (int i=0; i<n; i++)
            {
                int prev = ids[(i+n-1)%n];
                if (ids[i] == prev || prev != ids[(i+1)%n]) continue;
                if (first < 0) first = i;
                else if (second < 0) second = i;
                else return (0,n); // ambiguous branches: keep the actual circuit
            }
            if (second < 0) return (0,n);
            return current >= first && current < second
                ? (first, second-first) : (second, n-second+first);
        }

        // Prefer the nearest approaching service, then the most recently departed one.
        public static int PreferRouteTarget(int previous,int offset,int platform,int length)
        {
            if (offset < 0 || offset > length) return previous;
            if (previous < 0) return offset;
            if (offset <= platform) return previous > platform ? offset : Math.Max(previous,offset);
            return Math.Min(previous,offset);
        }

        /// <summary>
        /// QA49: Assigns stable short ordinals ("#1", "#2", ...) in route appearance order to distinct station entities
        /// sharing the same stop name (e.g. default CS2 names like "欧洲有轨电车站" or "火车站（中型）").
        /// - Unique stop names (only 1 distinct entity ID on the route) are kept unchanged.
        /// - The same station entity receives the exact same ordinal across outbound/return legs and ring wrap-around.
        /// </summary>
        public static List<string> DisambiguateRouteStopNames(IReadOnlyList<int> ids, IReadOnlyList<string> names)
        {
            int n = names != null ? names.Count : 0;
            var result = new List<string>(n);
            if (n == 0)
                return result;

            if (ids == null || ids.Count != n)
            {
                for (int i = 0; i < n; i++)
                    result.Add(names[i] ?? string.Empty);
                return result;
            }

            var distinctIdsByName = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            var ordinalByNameAndId = new Dictionary<(string name, int id), int>();

            for (int i = 0; i < n; i++)
            {
                string trimmed = (names[i] ?? string.Empty).Trim();
                if (trimmed.Length == 0)
                    continue;

                if (!distinctIdsByName.TryGetValue(trimmed, out List<int> seenIds))
                {
                    seenIds = new List<int>(2);
                    distinctIdsByName[trimmed] = seenIds;
                }

                int id = ids[i];
                if (!ordinalByNameAndId.ContainsKey((trimmed, id)))
                {
                    seenIds.Add(id);
                    ordinalByNameAndId[(trimmed, id)] = seenIds.Count;
                }
            }

            for (int i = 0; i < n; i++)
            {
                string raw = names[i] ?? string.Empty;
                string trimmed = raw.Trim();
                if (trimmed.Length > 0 &&
                    distinctIdsByName.TryGetValue(trimmed, out List<int> seenIds) &&
                    seenIds.Count > 1 &&
                    ordinalByNameAndId.TryGetValue((trimmed, ids[i]), out int ordinal))
                {
                    result.Add($"{trimmed}#{ordinal}");
                }
                else
                {
                    result.Add(raw);
                }
            }

            return result;
        }

        public static (string title, string passed, string upcoming) RouteStrip(
            IReadOnlyList<int> ids, IReadOnlyList<string> names, int start, int length, int next)
        {
            List<string> displayNames = DisambiguateRouteStopNames(ids, names);
            return RouteStrip(displayNames, start, length, next);
        }

        public static (string title, string passed, string upcoming) RouteStrip(
            List<string> names, int start, int length, int next)
        {
            int n = names.Count;
            string title = names[start] + " → " + names[(start+length)%n] + (length==n ? "（环线）" : "");
            var passed = new StringBuilder();
            var upcoming = new StringBuilder();
            for (int i=0;i<=length;i++)
            {
                var part = i<next ? passed : upcoming;
                part.Append(names[(start+i)%n]);
                if (i<length) part.Append("  ›  ");
            }
            return (title, passed.ToString(), upcoming.ToString());
        }

        [ThreadStatic]
        private static HashSet<int> s_QueueStopSeenIds;

        private static readonly string[] s_OrdinalSuffixes =
        {
            "#0", "#1", "#2", "#3", "#4", "#5", "#6", "#7", "#8", "#9",
            "#10", "#11", "#12", "#13", "#14", "#15", "#16", "#17", "#18", "#19",
            "#20", "#21", "#22", "#23", "#24", "#25", "#26", "#27", "#28", "#29",
            "#30", "#31", "#32"
        };

        private static bool TrimmedEquals(string raw, string trimmedTarget)
        {
            if (object.ReferenceEquals(raw, trimmedTarget))
                return true;
            if (string.IsNullOrEmpty(raw))
                return trimmedTarget.Length == 0;
            int start = 0;
            int end = raw.Length - 1;
            while (start <= end && char.IsWhiteSpace(raw[start])) start++;
            while (end >= start && char.IsWhiteSpace(raw[end])) end--;
            int len = end - start + 1;
            if (len != trimmedTarget.Length)
                return false;
            return string.CompareOrdinal(raw, start, trimmedTarget, 0, len) == 0;
        }

        /// <summary>
        /// QA135: Resolves a single stop's disambiguated display name with exact equivalence to
        /// DisambiguateRouteStopNames(ids, names)[targetIdx], without allocating full-route
        /// dictionaries or lists, and in O(N) worst-case time even when all stops share one name.
        /// </summary>
        private static string ResolveSingleDisambiguatedStopName(
            IReadOnlyList<int> ids, IReadOnlyList<string> names, int targetIdx)
        {
            int n = names.Count;
            string raw = names[targetIdx] ?? string.Empty;
            if (ids == null || ids.Count != n)
                return raw;

            string trimmed = raw.Trim();
            if (trimmed.Length == 0)
                return raw;

            int targetId = ids[targetIdx];
            int seen0 = 0, seen1 = 0, seen2 = 0, seen3 = 0;
            int distinctBefore = 0;
            HashSet<int> seenSet = null;
            bool foundTarget = false;
            bool hasOtherId = false;

            for (int i = 0; i < n; i++)
            {
                int id = ids[i];
                if (foundTarget)
                {
                    if (id != targetId && TrimmedEquals(names[i], trimmed))
                    {
                        hasOtherId = true;
                        break;
                    }
                    continue;
                }

                if (!TrimmedEquals(names[i], trimmed))
                    continue;

                if (id == targetId)
                {
                    foundTarget = true;
                    if (distinctBefore > 0)
                    {
                        hasOtherId = true;
                        break;
                    }
                    continue;
                }

                if (seenSet != null)
                {
                    if (seenSet.Add(id))
                        distinctBefore++;
                }
                else
                {
                    if ((distinctBefore > 0 && id == seen0) ||
                        (distinctBefore > 1 && id == seen1) ||
                        (distinctBefore > 2 && id == seen2) ||
                        (distinctBefore > 3 && id == seen3))
                    {
                        continue;
                    }

                    if (distinctBefore == 0) { seen0 = id; distinctBefore = 1; }
                    else if (distinctBefore == 1) { seen1 = id; distinctBefore = 2; }
                    else if (distinctBefore == 2) { seen2 = id; distinctBefore = 3; }
                    else if (distinctBefore == 3) { seen3 = id; distinctBefore = 4; }
                    else
                    {
                        seenSet = s_QueueStopSeenIds;
                        if (seenSet == null)
                        {
                            seenSet = new HashSet<int>();
                            s_QueueStopSeenIds = seenSet;
                        }
                        else
                        {
                            seenSet.Clear();
                        }
                        seenSet.Add(seen0);
                        seenSet.Add(seen1);
                        seenSet.Add(seen2);
                        seenSet.Add(seen3);
                        if (seenSet.Add(id))
                            distinctBefore++;
                    }
                }
            }

            if (seenSet != null)
            {
                if (seenSet.Count > 256)
                    s_QueueStopSeenIds = null;
                else
                    seenSet.Clear();
            }

            if (!hasOtherId)
                return raw;

            int ordinal = distinctBefore + 1;
            if (ordinal >= 1 && ordinal < s_OrdinalSuffixes.Length)
                return string.Concat(trimmed, s_OrdinalSuffixes[ordinal]);
            return string.Concat(trimmed, "#", ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        // Neighbours belong to the selected platform's direction, not the next vehicle target.
        public static string PortraitDestination(string title, bool custom)
        {
            if (string.IsNullOrWhiteSpace(title)) return "—";
            int arrow = custom ? -1 : title.IndexOf(" → ", StringComparison.Ordinal);
            return arrow < 0 ? title : title.Substring(arrow + 3);
        }

        public static string PortraitWaiting(int passengers) =>
            passengers < 0 ? "—" : passengers.ToString(System.Globalization.CultureInfo.InvariantCulture);

        public static string PortraitState(TransitVehicleStatus status)
        {
            switch (status)
            {
                case TransitVehicleStatus.Boarding: return "上下客";
                case TransitVehicleStatus.Arriving: return "将进站";
                case TransitVehicleStatus.Departed: return "已出站";
                case TransitVehicleStatus.EnRoute: return "运行中";
                default: return "无班次";
            }
        }

        public static (string title, string passed, string upcoming) QueueStops(
            IReadOnlyList<int> ids, IReadOnlyList<string> names, int start, int length,
            int platform, TransitVehicleStatus status, bool alwaysNext = false)
        {
            int n = names != null ? names.Count : 0;
            if (n < 2 || start < 0 || start >= n || length < 1 || length > n ||
                platform < 0 || platform > length) return (string.Empty, "", "");

            bool loop = length == n;
            int endIdx = (start + length) % n;
            string startName = ResolveSingleDisambiguatedStopName(ids, names, start);
            string endName = endIdx == start ? startName : ResolveSingleDisambiguatedStopName(ids, names, endIdx);
            string title = loop
                ? string.Concat(startName, " → ", endName, "（环线）")
                : string.Concat(startName, " → ", endName);
            if (!alwaysNext && status != TransitVehicleStatus.Arriving && status != TransitVehicleStatus.Boarding)
                return (title, "", "");

            int here = start + platform;
            int prevIdx = !loop && platform == 0 ? -1 : (here + n - 1) % n;
            int nextIdx = !loop && platform == length ? -1 : (here + 1) % n;

            string previous;
            if (prevIdx < 0)
                previous = "";
            else if (prevIdx == start)
                previous = startName;
            else if (prevIdx == endIdx)
                previous = endName;
            else
                previous = ResolveSingleDisambiguatedStopName(ids, names, prevIdx);

            string next;
            if (nextIdx < 0)
                next = "";
            else if (nextIdx == start)
                next = startName;
            else if (nextIdx == endIdx)
                next = endName;
            else if (nextIdx == prevIdx)
                next = previous;
            else
                next = ResolveSingleDisambiguatedStopName(ids, names, nextIdx);

            return (title, previous, next);
        }

        // Reserve the same column through arrivals, departures and page changes.
        public static int QueueBadgeWidth(BoardSize size, int textureWidth)
        {
            int baseFont = ComputeInfoBoardRowTypography(size, 86).BadgeFontSize;
            return Math.Min(baseFont * 3, (int)(textureWidth * 0.21f));
        }

        public static (int compact, int expanded) QueueHeights(int available, int count, int active, int cap)
        {
            // Share a common base height, reserving extra space only for two-line rows.
            int normal = available / Math.Max(1, count);
            if (active == 0) return (Math.Min(cap, normal), 0);
            int compact = Math.Min(cap, Math.Max(Math.Min(42, normal),
                available * 3 / (3 * count + 2 * active)));
            return (compact, Math.Min(cap * 3 / 2, (available - compact * (count - active)) / active));
        }

        // Project a downward cursor ray onto a finite, level station track section.
        // Never extend the platform past the endpoints or up to the terrain surface.
        public static bool TryStationSection(float3 origin, float3 direction, float3 a, float3 b,
            float halfWidth, out float distance, out float fraction, out float3 point)
        {
            distance = fraction = 0f;
            point = default;
            float2 axis = b.xz - a.xz;
            float len2 = math.lengthsq(axis);
            if (len2 < .01f || direction.y >= -.001f || halfWidth <= 0f) return false;
            float slope = (b.y - a.y) / len2;
            float denominator = direction.y - slope * math.dot(direction.xz, axis);
            if (denominator >= -.001f) return false;
            distance = (a.y - origin.y + slope * math.dot(origin.xz - a.xz, axis)) / denominator;
            if (distance <= 0f) return false;
            point = origin + direction * distance;
            fraction = math.dot(point.xz - a.xz, axis) / len2;
            return fraction >= 0f && fraction <= 1f &&
                math.distancesq(point.xz, a.xz + fraction * axis) <= halfWidth * halfWidth;
        }

        // XL and XXL are physical enlargements only. They share L's pixel layout and bake budget.
        public const float LargeBoardWidth = 3.60f;
        public static BoardSize BoardLayoutSize(BoardSize size) =>
            size == BoardSize.XL || size == BoardSize.XXL ? BoardSize.Large : size;

        public static float BoardScale(BoardSize size) =>
            size == BoardSize.XL ? 10f / LargeBoardWidth :
            size == BoardSize.XXL ? 25f / LargeBoardWidth : 1f;

        public static int GetBoardMaxRowSlots(BoardSize size)
        {
            switch (BoardLayoutSize(size))
            {
                case BoardSize.Small:  return 3;
                case BoardSize.Medium: return 5;
                case BoardSize.Large:  return 6;
                case BoardSize.Totem:  return 8;
                default:               return 5;
            }
        }

        public static int GetMaxAllowedFixedRows(BoardSize size, int totalRows, bool enableScroll, int limit = 0)
        {
            int maxSlots = limit>0 ? limit : GetBoardMaxRowSlots(size);
            if (enableScroll && totalRows > maxSlots)
            {
                return Math.Max(0, maxSlots - 1);
            }
            return Math.Min(4, maxSlots);
        }

        public static RowPlanResult ComputeVisibleRowPlan(
            BoardSize size,
            int totalRows,
            int requestedFixedRows,
            bool enableScroll,
            int scrollTick, int limit = 0, int activeRows = 0)
            => PlanRows(size,totalRows,requestedFixedRows,enableScroll,scrollTick,limit,activeRows,null);

        // Borrowed only during synchronous baking. Editor callers still own independent results.
        internal sealed class RowPlanScratch
        {
            internal readonly List<(int rowIndex, bool isScrollSection)> Visible = new List<(int,bool)>(8);
            internal readonly HashSet<string> Seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            internal readonly List<int> Deferred = new List<int>(16);
            internal int[] Order = new int[16];
            internal bool[] Urgent = new bool[16];
        }

        private static RowPlanResult PlanRows(BoardSize size, int totalRows, int requestedFixedRows,
            bool enableScroll, int scrollTick, int limit, int activeRows, RowPlanScratch scratch)
        {
            int maxSlots = limit>0 ? limit : GetBoardMaxRowSlots(size);
            int clampedReq = Math.Max(0, Math.Min(4, requestedFixedRows));

            int effectiveFixed;
            if (enableScroll && totalRows > maxSlots)
            {
                // Reserve at least 1 slot for the scrolling zone so overflow rows are never permanently hidden!
                // Only the saved manual request is limited to four. A larger board may
                // keep more live calls visible until they depart.
                effectiveFixed = Math.Min(Math.Max(clampedReq, activeRows), Math.Max(0, maxSlots - 1));
            }
            else
            {
                effectiveFixed = Math.Min(clampedReq, Math.Min(maxSlots, totalRows));
            }

            int scrollSlots = Math.Max(0, maxSlots - effectiveFixed);
            var visible = scratch?.Visible ?? new List<(int rowIndex, bool isScrollSection)>(maxSlots);
            visible.Clear();

            for (int i = 0; i < effectiveFixed && i < totalRows; i++)
                visible.Add((i, false));

            int remaining = Math.Max(0, totalRows - effectiveFixed);
            int totalPages = 1;
            int pageIdx = 0;

            if (remaining > 0 && scrollSlots > 0)
            {
                totalPages = enableScroll ? Math.Max(1, (remaining + scrollSlots - 1) / scrollSlots) : 1;
                pageIdx = enableScroll ? (((scrollTick % totalPages) + totalPages) % totalPages) : 0;
                int start = effectiveFixed + pageIdx * scrollSlots;
                int take = Math.Min(scrollSlots, totalRows - start);
                for (int i = 0; i < take; i++)
                    visible.Add((start + i, true));
            }

            return new RowPlanResult
            {
                MaxSlots = maxSlots,
                EffectiveFixedSlots = effectiveFixed,
                ScrollSlots = scrollSlots,
                PageIndex = pageIdx,
                TotalPages = totalPages,
                VisibleRows = visible
            };
        }

        /// <summary>
        /// Dynamic queues temporarily pin active calls above the rotating section. Preserve
        /// disabled scrolling, non-DynamicQueue layouts, and non-overflowing boards, while reordering
        /// overflowing DynamicQueue rows so all Boarding/Arriving directions (including bidirectional
        /// pairs) come first, followed by unseen line numbers in original order, with deferred
        /// non-urgent directions remaining reachable via normal pagination.
        /// </summary>
        public static RowPlanResult ComputeVisibleRowPlan(
            BoardSize size,
            int totalRows,
            int requestedFixedRows,
            bool enableScroll,
            int scrollTick,
            int limit,
            bool prioritizeDynamicQueue,
            Func<int, TransitVehicleStatus> getStatus,
            Func<int, string> getLineKey)
            => ComputeVisibleRowPlan(size, totalRows, requestedFixedRows, enableScroll, scrollTick,
                limit, prioritizeDynamicQueue, getStatus, getLineKey, out _);

        internal static RowPlanResult ComputeVisibleRowPlan(
            BoardSize size, int totalRows, int requestedFixedRows, bool enableScroll,
            int scrollTick, int limit, bool prioritizeDynamicQueue,
            Func<int, TransitVehicleStatus> getStatus, Func<int, string> getLineKey, out int[] ordered,
            RowPlanScratch scratch = null)
        {
            ordered = null;
            if (!prioritizeDynamicQueue || !enableScroll || getStatus == null || getLineKey == null ||
                totalRows <= (limit > 0 ? limit : GetBoardMaxRowSlots(size)))
            {
                return PlanRows(size, totalRows, requestedFixedRows, enableScroll, scrollTick, limit, 0, scratch);
            }

            ordered = BuildDynamicQueueOverflowOrder(totalRows, getStatus, getLineKey, out int urgent, scratch);
            RowPlanResult plan = PlanRows(size, totalRows, requestedFixedRows, enableScroll, scrollTick, limit, urgent, scratch);
            // Keep the automatic queue's last page at the same scale. Retain the
            // highest ranked rotating rows above the tail without changing pins,
            // page timing, or the set of directions reached during a cycle.
            int spare = plan.MaxSlots - plan.VisibleRows.Count;
            if (requestedFixedRows == 0 && spare > 0 && plan.PageIndex > 0)
            {
                for (int i = 0; i < spare; i++)
                    plan.VisibleRows.Add((0, true));
                for (int i = plan.EffectiveFixedSlots; i < plan.MaxSlots; i++)
                    plan.VisibleRows[i] = (i < plan.EffectiveFixedSlots + spare ? i : totalRows - plan.MaxSlots + i, true);
            }
            for (int i = 0; i < plan.VisibleRows.Count; i++)
            {
                var entry = plan.VisibleRows[i];
                plan.VisibleRows[i] = (ordered[entry.rowIndex], entry.isScrollSection);
            }
            return plan;
        }

        internal static int[] BuildDynamicQueueOverflowOrder(
            int totalRows,
            Func<int, TransitVehicleStatus> getStatus,
            Func<int, string> getLineKey, out int urgent, RowPlanScratch scratch = null)
        {
            if (scratch != null && totalRows > scratch.Order.Length)
            {
                scratch.Order = new int[totalRows];
                scratch.Urgent = new bool[totalRows];
            }
            var ordered = scratch?.Order ?? new int[totalRows];
            var isUrgent = scratch?.Urgent ?? new bool[totalRows];
            var seenLines = scratch?.Seen ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var deferred = scratch?.Deferred ?? new List<int>(totalRows);
            deferred.Clear();
            seenLines.Clear();
            int write = 0;

            for (int i = 0; i < totalRows; i++)
            {
                TransitVehicleStatus status = getStatus(i);
                isUrgent[i] = status == TransitVehicleStatus.Boarding || status == TransitVehicleStatus.Arriving;
                if (isUrgent[i])
                {
                    ordered[write++] = i;
                    seenLines.Add(NormalizeDynamicQueueLineKey(getLineKey(i), i));
                }
            }

            urgent = write;
            for (int i = 0; i < totalRows; i++)
            {
                if (isUrgent[i]) continue;
                string key = NormalizeDynamicQueueLineKey(getLineKey(i), i);
                if (seenLines.Add(key))
                    ordered[write++] = i;
                else
                    deferred.Add(i);
            }

            for (int i = 0; i < deferred.Count; i++)
                ordered[write++] = deferred[i];

            return ordered;
        }

        private static string NormalizeDynamicQueueLineKey(string lineKey, int fallbackIndex)
        {
            string trimmed = lineKey?.Trim();
            return string.IsNullOrEmpty(trimmed) ? $"__row_{fallbackIndex}" : trimmed;
        }

        /// <summary>
        /// DB-12: Normalizes (BoardSize, MountType) into a legal combination and computes the Y-anchor offset
        /// from transform origin to screen center so switching mount types preserves visual world height.
        /// </summary>
        public static MountType NormalizeMountForSize(BoardSize size, MountType requestedMount)
        {
            if (size == BoardSize.Totem)
                return MountType.Freestanding;
            if (requestedMount == MountType.WallMounted || requestedMount == MountType.Suspended || requestedMount == MountType.Freestanding)
                return requestedMount;
            return MountType.Freestanding;
        }

        public static float GetBoardScreenCenterY(BoardSize size, MountType mount)
        {
            MountType actual = NormalizeMountForSize(size, mount);
            if (actual != MountType.Freestanding)
                return 0f;

            float h;
            switch (BoardLayoutSize(size))
            {
                case BoardSize.Small:  h = 0.70f; break;
                case BoardSize.Medium: h = 1.12f; break;
                case BoardSize.Large:  h = 1.80f; break;
                case BoardSize.Totem:  h = 2.00f; break;
                default:               h = 1.12f; break;
            }
            return size == BoardSize.Totem ? (h * 0.5f + 0.14f) : (h * 0.5f + 1.25f) * BoardScale(size);
        }

        /// <summary>
        /// DB-05: Bounded Dijkstra road topology solver that evaluates partial arrival onto goalEdge
        /// WITH corner-exit tracking BEFORE full-edge pruning, fixing first-turn loss at adjacent intersections.
        /// </summary>
        public static TopologySolveResult SolveRoadTopology(
            TopologyEdgeInfo startEdge,
            float startT,
            TopologyEdgeInfo goalEdge,
            float goalT,
            Func<int, IReadOnlyList<TopologyEdgeInfo>> getConnectedEdges,
            float maxPathMeters = 2200f,
            int maxExpandedNodes = 600,
            float cornerThresholdMeters = kCornerExitThresholdMeters)
        {
            startT = Math.Max(0f, Math.Min(1f, startT));
            goalT = Math.Max(0f, Math.Min(1f, goalT));

            if (startEdge.EdgeId == goalEdge.EdgeId)
            {
                return new TopologySolveResult
                {
                    Found = true,
                    TotalDistance = Math.Abs(goalT - startT) * startEdge.Length,
                    FirstStepToEnd = goalT >= startT,
                    CornerExitEdgeId = -1,
                    CornerExitFromStart = false
                };
            }

            var visited = new Dictionary<int, (float dist, bool firstToEnd, bool nearCorner, int cornerEdge, bool cornerFromStart)>(256);
            var heap = new List<(int node, float dist)>(256);

            void Enqueue(int node, float dist, bool firstToEnd, bool nearCorner, int cornerEdge, bool cornerFromStart)
            {
                if (node < 0) return;
                visited[node] = (dist, firstToEnd, nearCorner, cornerEdge, cornerFromStart);
                heap.Add((node, dist));
                int idx = heap.Count - 1;
                while (idx > 0)
                {
                    int parent = (idx - 1) >> 1;
                    if (heap[parent].dist <= heap[idx].dist) break;
                    var tmp = heap[parent];
                    heap[parent] = heap[idx];
                    heap[idx] = tmp;
                    idx = parent;
                }
            }

            (int node, float dist) PopMin()
            {
                var root = heap[0];
                int last = heap.Count - 1;
                heap[0] = heap[last];
                heap.RemoveAt(last);
                int idx = 0;
                int count = heap.Count;
                while (true)
                {
                    int left = (idx << 1) + 1;
                    int right = left + 1;
                    int smallest = idx;
                    if (left < count && heap[left].dist < heap[smallest].dist) smallest = left;
                    if (right < count && heap[right].dist < heap[smallest].dist) smallest = right;
                    if (smallest == idx) break;
                    var tmp = heap[idx];
                    heap[idx] = heap[smallest];
                    heap[smallest] = tmp;
                    idx = smallest;
                }
                return root;
            }

            float distToEnd = Math.Max(0.1f, (1f - startT) * startEdge.Length);
            float distToStart = Math.Max(0.1f, startT * startEdge.Length);

            Enqueue(startEdge.EndNodeId, distToEnd, true, distToEnd <= cornerThresholdMeters, -1, false);
            if (startEdge.StartNodeId != startEdge.EndNodeId || distToStart < distToEnd)
            {
                if (!visited.TryGetValue(startEdge.StartNodeId, out var prev) || distToStart < prev.dist)
                    Enqueue(startEdge.StartNodeId, distToStart, false, distToStart <= cornerThresholdMeters, -1, false);
            }

            bool found = false;
            float bestTotalDist = maxPathMeters;
            bool bestFirstToEnd = true;
            int bestCornerEdge = -1;
            bool bestCornerFromStart = false;

            int expanded = 0;
            while (heap.Count > 0 && expanded < maxExpandedNodes)
            {
                var cur = PopMin();
                if (!visited.TryGetValue(cur.node, out var curState))
                    continue;
                if (cur.dist > curState.dist + 0.01f)
                    continue;
                if (cur.dist >= bestTotalDist)
                    break;

                expanded++;

                var connected = getConnectedEdges(cur.node);
                if (connected == null)
                    continue;

                for (int i = 0; i < connected.Count; i++)
                {
                    var nextEdge = connected[i];
                    if (nextEdge.EdgeId == startEdge.EdgeId)
                        continue;

                    bool leavingFromStart = nextEdge.StartNodeId == cur.node;
                    if (!leavingFromStart && nextEdge.EndNodeId != cur.node)
                        continue;

                    int nextNode = leavingFromStart ? nextEdge.EndNodeId : nextEdge.StartNodeId;

                    // Compute first outgoing corner edge BEFORE partial-goal arrival check!
                    int cornerEdge = curState.cornerEdge;
                    bool cornerFromStart = curState.cornerFromStart;
                    if (cornerEdge < 0 && curState.nearCorner)
                    {
                        cornerEdge = nextEdge.EdgeId;
                        cornerFromStart = leavingFromStart;
                    }

                    // Evaluate partial arrival onto goalEdge BEFORE full-edge pruning!
                    if (nextEdge.EdgeId == goalEdge.EdgeId)
                    {
                        float finalSeg = leavingFromStart
                            ? (goalT * goalEdge.Length)
                            : ((1f - goalT) * goalEdge.Length);
                        float total = cur.dist + finalSeg;
                        if (total < bestTotalDist)
                        {
                            bestTotalDist = total;
                            bestFirstToEnd = curState.firstToEnd;
                            bestCornerEdge = cornerEdge;
                            bestCornerFromStart = cornerFromStart;
                            found = true;
                        }
                        continue;
                    }

                    float nextDist = cur.dist + Math.Max(1f, nextEdge.Length);
                    if (nextDist >= bestTotalDist)
                        continue;

                    if (!visited.TryGetValue(nextNode, out var prev) || nextDist < prev.dist)
                    {
                        Enqueue(nextNode, nextDist, curState.firstToEnd, false, cornerEdge, cornerFromStart);
                    }
                }
            }

            return new TopologySolveResult
            {
                Found = found,
                TotalDistance = found ? bestTotalDist : 0f,
                FirstStepToEnd = bestFirstToEnd,
                CornerExitEdgeId = bestCornerEdge,
                CornerExitFromStart = bestCornerFromStart
            };
        }

        /// <summary>
        /// DB-07: Pure arrival state machine.
        /// - Forbids distance-only Boarding when a vehicle explicitly targets another stop (prevents cross-platform false positives).
        /// - Enforces vertical separation (prevents upper/lower deck cross-talk).
        /// - Enforces design arriving distance thresholds (150m Bus/Tram, 350m Train/Subway).
        /// - Resets boarding history when vehicle list is empty or no active vehicles exist.
        /// </summary>
        public static TransitVehicleStatus EvaluateArrivalStatus(
            IReadOnlyList<VehicleStatusSample> vehicles,
            float boardingDist,
            float arrivingDist,
            float now,
            float departedDurationSeconds,
            ref bool wasBoarding,
            ref float departedUntilTime)
        {
            if (vehicles == null || vehicles.Count == 0)
            {
                wasBoarding = false;
                departedUntilTime = -1f;
                return TransitVehicleStatus.NoService;
            }

            bool anyActive = false;
            bool isBoardingHere = false;
            bool isArrivingHere = false;

            for (int i = 0; i < vehicles.Count; i++)
            {
                var v = vehicles[i];
                if (!v.IsActive)
                    continue;

                anyActive = true;
                bool verticalOk = v.VerticalDistance <= kMaxVerticalPlatformDelta;

                // Strictly forbid distance-only Boarding when vehicle has a known conflicting target!
                bool matchesStopForBoarding = v.TargetMatchesThisStop ||
                    (!v.HasTarget && verticalOk && v.HorizontalDistance <= boardingDist);

                if (v.IsBoardingFlag && matchesStopForBoarding && verticalOk)
                {
                    isBoardingHere = true;
                    break;
                }

                // Arriving requires targeting this stop AND being within the design threshold (150m / 350m),
                // excluding vehicles whose remaining path lower bound already proves a detour beyond the threshold.
                if (v.TargetMatchesThisStop && v.HorizontalDistance <= arrivingDist && verticalOk &&
                    !(v.RemainingPathLowerBound > arrivingDist))
                {
                    isArrivingHere = true;
                }
            }

            if (!anyActive)
            {
                wasBoarding = false;
                departedUntilTime = -1f;
                return TransitVehicleStatus.NoService;
            }

            if (isBoardingHere)
            {
                wasBoarding = true;
                departedUntilTime = -1f;
                return TransitVehicleStatus.Boarding;
            }

            if (wasBoarding)
            {
                wasBoarding = false;
                departedUntilTime = now + departedDurationSeconds;
            }

            if (isArrivingHere)
            {
                return TransitVehicleStatus.Arriving;
            }

            if (departedUntilTime > 0f)
            {
                if (now <= departedUntilTime)
                    return TransitVehicleStatus.Departed;
                departedUntilTime = -1f;
            }

            return TransitVehicleStatus.EnRoute;
        }

        /// <summary>
        /// DB-08: Derives accurate Origin — Destination along the actual travel direction of a route.
        /// Handles 2-stop shuttles, out-and-back routes (e.g. A -> B -> C -> B), and pure loop routes cleanly.
        /// </summary>
        public static string ResolveOriginDestinationFromStops(
            IReadOnlyList<string> stopNames,
            int currentStopIndex,
            string fallbackRouteName)
        {
            if (stopNames == null || stopNames.Count == 0)
                return fallbackRouteName ?? string.Empty;

            if (stopNames.Count == 1)
                return !string.IsNullOrWhiteSpace(stopNames[0]) ? stopNames[0] : (fallbackRouteName ?? string.Empty);

            int n = stopNames.Count;
            int k = ((currentStopIndex % n) + n) % n;
            string curName = stopNames[k] ?? string.Empty;

            // 2-stop shuttle [A, B]
            if (n == 2)
            {
                string other = stopNames[(k + 1) % 2] ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(curName) && !string.IsNullOrWhiteSpace(other) &&
                    !string.Equals(curName, other, StringComparison.Ordinal))
                {
                    return $"{curName} — {other}";
                }
                return !string.IsNullOrWhiteSpace(other) ? $"开往 {other}" : (fallbackRouteName ?? string.Empty);
            }

            // Detect turnaround termini on out-and-back routes:
            // A stop i is a turnaround terminus if its predecessor and successor share the same stop name (e.g. A in [A, B, C, B] has prev=B, next=B).
            var termini = new List<int>();
            for (int i = 0; i < n; i++)
            {
                string prevName = stopNames[(i - 1 + n) % n];
                string nextName = stopNames[(i + 1) % n];
                if (!string.IsNullOrWhiteSpace(prevName) &&
                    string.Equals(prevName, nextName, StringComparison.Ordinal) &&
                    !string.Equals(prevName, stopNames[i], StringComparison.Ordinal))
                {
                    termini.Add(i);
                }
            }

            if (termini.Count >= 2)
            {
                // Walk forward from k to find the next turnaround terminus (destination)
                int destIdx = -1;
                for (int step = 1; step <= n; step++)
                {
                    int idx = (k + step) % n;
                    if (termini.Contains(idx))
                    {
                        destIdx = idx;
                        break;
                    }
                }

                // Walk backward from k (including k itself if k is a terminus) to find the origin terminus
                int origIdx = -1;
                for (int step = 0; step < n; step++)
                {
                    int idx = (k - step + n) % n;
                    if (termini.Contains(idx))
                    {
                        origIdx = idx;
                        break;
                    }
                }

                if (destIdx >= 0)
                {
                    string destName = stopNames[destIdx];
                    string origName = origIdx >= 0 ? stopNames[origIdx] : string.Empty;
                    if (!string.IsNullOrWhiteSpace(origName) && !string.IsNullOrWhiteSpace(destName) &&
                        !string.Equals(origName, destName, StringComparison.Ordinal))
                    {
                        return $"{origName} — {destName}";
                    }
                    if (!string.IsNullOrWhiteSpace(destName))
                    {
                        return $"开往 {destName}";
                    }
                }
            }

            // Fallback for pure loop routes (no repeated turnaround stops):
            // Pick the next distinct stop along travel direction (never self-referential "A — A")
            string nextStop = string.Empty;
            for (int step = 1; step < n; step++)
            {
                string candidate = stopNames[(k + step) % n];
                if (!string.IsNullOrWhiteSpace(candidate) &&
                    !string.Equals(candidate, curName, StringComparison.Ordinal))
                {
                    nextStop = candidate;
                    break;
                }
            }

            // Also find farthest distinct stop along the loop for clear loop indication
            string farStop = string.Empty;
            int halfIdx = (k + n / 2) % n;
            if (!string.IsNullOrWhiteSpace(stopNames[halfIdx]) &&
                !string.Equals(stopNames[halfIdx], curName, StringComparison.Ordinal))
            {
                farStop = stopNames[halfIdx];
            }

            if (!string.IsNullOrWhiteSpace(farStop) && !string.IsNullOrWhiteSpace(nextStop) &&
                !string.Equals(farStop, nextStop, StringComparison.Ordinal))
            {
                return $"环线 · 经 {nextStop} 往 {farStop}";
            }
            if (!string.IsNullOrWhiteSpace(nextStop))
            {
                return $"环线 · 经 {nextStop}";
            }

            return fallbackRouteName ?? string.Empty;
        }

        /// <summary>
        /// QA47: Detects CS2 localized route-tool / prefab placeholder names (e.g. "客运火车路线工具", "Passenger Train Line Tool")
        /// so they can never leak onto Info Boards as route destinations.
        /// </summary>
        public static bool IsToolOrPlaceholderRouteName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return true;

            string trimmed = name.Trim();
            if (trimmed.IndexOf("路线工具", StringComparison.Ordinal) >= 0 ||
                trimmed.IndexOf("线路工具", StringComparison.Ordinal) >= 0 ||
                trimmed.IndexOf("Line Tool", StringComparison.OrdinalIgnoreCase) >= 0 ||
                trimmed.IndexOf("Route Tool", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }

            if (trimmed.StartsWith("Tool.", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("Assets.NAME[", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("SubServices.NAME[", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// QA47: Safe, human-readable fallback when neither real stop endpoints nor a custom route name exist.
        /// </summary>
        public static string FormatSafeRouteFallback(SupportedTransportMask transportKind, string lineNumber)
        {
            string kindLabel;
            switch (transportKind)
            {
                case SupportedTransportMask.Train:  kindLabel = "火车"; break;
                case SupportedTransportMask.Subway: kindLabel = "地铁"; break;
                case SupportedTransportMask.Tram:   kindLabel = "电车"; break;
                case SupportedTransportMask.Bus:    kindLabel = "公交"; break;
                default:                            kindLabel = "交通"; break;
            }

            string cleanNum = string.IsNullOrWhiteSpace(lineNumber) ? string.Empty : lineNumber.Trim();
            if (cleanNum.Length > 0 && cleanNum != "?")
                return $"{kindLabel} {cleanNum}";

            return $"{kindLabel}线路";
        }

        /// <summary>
        /// QA47: Resolves a route's Origin — Destination with strict priority:
        /// 1. Board-level custom override (InfoBoardRouteOverride)
        /// 2. Real stop names along the route (filtering out empty or tool/placeholder names)
        /// 3. Player-defined custom route name (ignoring tool/placeholder defaults)
        /// 4. Safe transport type + line number (e.g. "火车 R1")
        /// </summary>
        public static string ResolveSafeRouteOriginDestination(
            string customBoardOverride,
            IReadOnlyList<string> rawStopNames,
            int currentStopIndex,
            string customRouteName,
            SupportedTransportMask transportKind,
            string lineNumber)
        {
            if (!string.IsNullOrWhiteSpace(customBoardOverride))
                return customBoardOverride.Trim();

            string safeCustomRoute = (!string.IsNullOrWhiteSpace(customRouteName) && !IsToolOrPlaceholderRouteName(customRouteName))
                ? customRouteName.Trim()
                : string.Empty;

            string safeFallback = !string.IsNullOrEmpty(safeCustomRoute)
                ? safeCustomRoute
                : FormatSafeRouteFallback(transportKind, lineNumber);

            var validStops = new List<string>(rawStopNames != null ? rawStopNames.Count : 0);
            int mappedCurrentIdx = -1;

            if (rawStopNames != null)
            {
                for (int i = 0; i < rawStopNames.Count; i++)
                {
                    string s = rawStopNames[i];
                    if (IsToolOrPlaceholderRouteName(s))
                        continue;

                    if (i == currentStopIndex)
                        mappedCurrentIdx = validStops.Count;

                    validStops.Add(s.Trim());
                }
            }

            if (validStops.Count >= 2)
            {
                int idx = mappedCurrentIdx >= 0 ? mappedCurrentIdx : 0;
                // Check if all valid stops share the exact same name (e.g. single-station loop)
                bool hasDistinct = false;
                for (int i = 1; i < validStops.Count; i++)
                {
                    if (!string.Equals(validStops[i], validStops[0], StringComparison.Ordinal))
                    {
                        hasDistinct = true;
                        break;
                    }
                }

                if (hasDistinct)
                {
                    string resolved = ResolveOriginDestinationFromStops(validStops, idx, safeFallback);
                    if (!IsToolOrPlaceholderRouteName(resolved))
                        return resolved;
                }
                else
                {
                    return !string.IsNullOrEmpty(safeCustomRoute) ? safeCustomRoute : validStops[0];
                }
            }
            else if (validStops.Count == 1)
            {
                return !string.IsNullOrEmpty(safeCustomRoute) ? safeCustomRoute : validStops[0];
            }

            return safeFallback;
        }

        /// <summary>
        /// Reserve colour emphasis for live calls on the dynamic queue.
        /// </summary>
        public static Color32 QueueInk(TransitVehicleStatus status, Color32 bg, bool secondary = false)
        {
            bool dark = ComputeRelativeLuminance(bg) < .18f;
            if (status == TransitVehicleStatus.Boarding)
                return dark ? new Color32(67,236,144,255) : new Color32(0,88,48,255);
            if (status == TransitVehicleStatus.Arriving)
                return dark ? new Color32(255,202,70,255) : new Color32(124,66,0,255);
            byte level = dark ? (byte)(secondary ? 191 : 245) : (byte)(secondary ? 65 : 28);
            return new Color32(level,level,level,255);
        }

        public static float ComputeRelativeLuminance(Color32 color)
        {
            float r = SrgbChannelToLinear(color.r / 255f);
            float g = SrgbChannelToLinear(color.g / 255f);
            float b = SrgbChannelToLinear(color.b / 255f);
            return 0.2126f * r + 0.7152f * g + 0.0722f * b;
        }

        private static float SrgbChannelToLinear(float c)
        {
            return c <= 0.04045f ? (c / 12.92f) : Mathf.Pow((c + 0.055f) / 1.055f, 2.4f);
        }

        /// <summary>
        /// QA47: WCAG 2.1 contrast ratio [1 .. 21] between two opaque colors.
        /// </summary>
        public static float ComputeContrastRatio(Color32 a, Color32 b)
        {
            float la = ComputeRelativeLuminance(a);
            float lb = ComputeRelativeLuminance(b);
            float hi = Math.Max(la, lb);
            float lo = Math.Min(la, lb);
            return (hi + 0.05f) / (lo + 0.05f);
        }

        /// <summary>
        /// QA47: Selects high-contrast dark ink (#0F172A) or pure white (#FFFFFF) for line badges using exact WCAG contrast ratio,
        /// fixing low-contrast white text on bright cyan (B1), bright green (M1), yellow, and orange badges.
        /// </summary>
        public static Color32 GetContrastingBadgeTextColor(Color32 badgeBg)
        {
            var darkInk = new Color32(10, 15, 28, 255);
            var whiteInk = new Color32(255, 255, 255, 255);
            float darkRatio = ComputeContrastRatio(badgeBg, darkInk);
            float whiteRatio = ComputeContrastRatio(badgeBg, whiteInk);
            return darkRatio >= whiteRatio ? darkInk : whiteInk;
        }

        /// <summary>
        /// QA47: Computes background-aware status pill background, indicator dot, and label text colors.
        /// Lifts EnRoute ("运行中") and other statuses on dark nighttime panels without washing out light themes.
        /// </summary>
        public static void ComputeStatusPillColors(
            TransitVehicleStatus status,
            Color32 boardBg,
            Color32 primary,
            Color32 secondary,
            out Color32 pillBg,
            out Color32 dotColor,
            out Color32 textColor)
        {
            bool isDarkBg = ComputeRelativeLuminance(boardBg) < 0.18f;

            switch (status)
            {
                case TransitVehicleStatus.Boarding:
                    dotColor = isDarkBg ? new Color32(52, 211, 153, 255) : new Color32(5, 150, 105, 255);
                    textColor = dotColor;
                    pillBg = new Color32(dotColor.r, dotColor.g, dotColor.b, isDarkBg ? (byte)64 : (byte)38);
                    break;

                case TransitVehicleStatus.Arriving:
                    dotColor = isDarkBg ? new Color32(251, 191, 36, 255) : new Color32(180, 83, 9, 255);
                    textColor = dotColor;
                    pillBg = new Color32(dotColor.r, dotColor.g, dotColor.b, isDarkBg ? (byte)64 : (byte)38);
                    break;

                case TransitVehicleStatus.Departed:
                    dotColor = isDarkBg ? new Color32(125, 211, 252, 255) : new Color32(37, 99, 235, 255);
                    textColor = isDarkBg ? Color32.Lerp(dotColor, primary, 0.25f) : dotColor;
                    pillBg = new Color32(dotColor.r, dotColor.g, dotColor.b, isDarkBg ? (byte)48 : (byte)32);
                    break;

                case TransitVehicleStatus.EnRoute:
                    if (isDarkBg)
                    {
                        textColor = Color32.Lerp(secondary, primary, 0.72f);
                        if (ComputeContrastRatio(textColor, boardBg) < 7.0f)
                        {
                            textColor = Color32.Lerp(textColor, new Color32(226, 232, 240, 255), 0.75f);
                        }
                        textColor.a = 255;
                        dotColor = Color32.Lerp(new Color32(147, 197, 253, 255), textColor, 0.40f);
                        dotColor.a = 255;
                        pillBg = new Color32(textColor.r, textColor.g, textColor.b, 44);
                    }
                    else
                    {
                        textColor = Color32.Lerp(secondary, primary, 0.50f);
                        textColor.a = 255;
                        dotColor = new Color32(secondary.r, secondary.g, secondary.b, 255);
                        pillBg = new Color32(secondary.r, secondary.g, secondary.b, 30);
                    }
                    break;

                default: // NoService
                    if (isDarkBg)
                    {
                        textColor = Color32.Lerp(secondary, primary, 0.40f);
                        textColor.a = 255;
                        dotColor = new Color32(148, 163, 184, 255);
                        pillBg = new Color32(148, 163, 184, 30);
                    }
                    else
                    {
                        textColor = new Color32(secondary.r, secondary.g, secondary.b, 255);
                        dotColor = new Color32(100, 116, 139, 255);
                        pillBg = new Color32(100, 116, 139, 22);
                    }
                    break;
            }
        }

        public struct InfoBoardRowTypography
        {
            public int BadgeFontSize;
            public int DestFontSize;
            public int MinDestFontSize;
            public int StatusFontSize;
        }

        /// <summary>
        /// QA47: Computes balanced row typography for S/M/L/Totem boards (upgrading 4-row readability without doubling textures)
        /// and clamps safely against available rowHeight so dense 5-8 row layouts never clip vertically.
        /// </summary>
        public static InfoBoardRowTypography ComputeInfoBoardRowTypography(BoardSize size, int rowHeight)
        {
            int baseBadge, baseDest, baseStatus;
            switch (BoardLayoutSize(size))
            {
                case BoardSize.Small:
                    baseBadge = 25;
                    baseDest = 23;
                    baseStatus = 21;
                    break;
                case BoardSize.Large:
                    baseBadge = 33;
                    baseDest = 33;
                    baseStatus = 28;
                    break;
                case BoardSize.Totem:
                    baseBadge = 27;
                    baseDest = 26;
                    baseStatus = 22;
                    break;
                default: // Medium
                    baseBadge = 30;
                    baseDest = 29;
                    baseStatus = 26;
                    break;
            }

            int safeRowH = Math.Max(36, rowHeight);
            int badge = Math.Min(baseBadge, Math.Max(18, (int)(safeRowH * 0.52f)));
            int dest = Math.Min(baseDest, Math.Max(18, (int)(safeRowH * 0.48f)));
            int status = Math.Min(baseStatus, Math.Max(17, (int)(safeRowH * 0.42f)));
            int minDest = Math.Max(18, (int)Math.Round(dest * 0.80f));

            return new InfoBoardRowTypography
            {
                BadgeFontSize = badge,
                DestFontSize = dest,
                MinDestFontSize = Math.Min(minDest, dest),
                StatusFontSize = status
            };
        }

        /// <summary>
        /// QA47: Gently scales down slightly-overflowing destination text (within [minSize .. baseSize])
        /// to avoid unnecessary ellipsis truncation on 4-row boards.
        /// </summary>
        public static int ComputeAutoFitFontSize(int baseSize, int minSize, float measuredWidthAtBase, float maxWidth)
        {
            int clampedMin = Math.Max(12, Math.Min(minSize, baseSize));
            if (measuredWidthAtBase <= 0f || maxWidth <= 0f || measuredWidthAtBase <= maxWidth)
                return baseSize;

            float scale = maxWidth / measuredWidthAtBase;
            int fitted = (int)Math.Floor(baseSize * scale);
            return Math.Max(clampedMin, Math.Min(baseSize, fitted));
        }

        /// <summary>
        /// RT-01: Evaluates tool-local PageUp / PageDown (with Shift 5cm fine scaling) while strictly blocking
        /// inactive tool states, text input focus, and Alt/Ctrl combinations (reserved for customizable ProxyActions).
        /// </summary>
        public static bool TryComputeDirectPageElevationDelta(
            bool isToolActive,
            bool hasAppFocus,
            bool hasTextInputFocus,
            bool pageUpPressed,
            bool pageDownPressed,
            bool shiftHeld,
            bool altHeld,
            bool ctrlHeld,
            out float deltaMeters)
        {
            deltaMeters = 0f;
            if (!isToolActive || !hasAppFocus || hasTextInputFocus)
                return false;

            // Alt/Ctrl modifiers are excluded so Alt+PageUp/PageDown (ProxyAction) never double-triggers
            if (altHeld || ctrlHeld)
                return false;

            if (pageUpPressed == pageDownPressed)
                return false;

            float magnitude = shiftHeld ? 0.05f : 0.20f;
            deltaMeters = pageUpPressed ? magnitude : -magnitude;
            return true;
        }

        /// <summary>
        /// RT-01: Per-frame deduplication gate ensuring Direct PgUp/PgDn, ProxyAction, and ToolBaseSystem.ElevationUp/Down
        /// can never trigger twice on the same frame.
        /// </summary>
        public static bool TryConsumeElevationFrame(ref int lastHandledFrame, int currentFrame)
        {
            if (lastHandledFrame == currentFrame)
                return false;
            lastHandledFrame = currentFrame;
            return true;
        }

        public const float MinElevationOffset = -50f;
        public const float MaxElevationOffset = 25f;

        public static float AdjustElevationOffset(float current, float delta)
        {
            if (float.IsNaN(delta) || float.IsInfinity(delta) || delta == 0f)
                return current;
            // Older saves allowed unbounded nudges. Let them move back gradually without a jump.
            float lower = Math.Min(current, MinElevationOffset);
            float upper = Math.Max(current, MaxElevationOffset);
            float next = (float)Math.Round((double)current + delta, 4);
            return Math.Max(lower, Math.Min(upper, next));
        }

        public static void NudgeElevation(ref float offset, ref float worldY, float delta)
        {
            float next = AdjustElevationOffset(offset, delta);
            if (next == offset) return;
            worldY = (worldY - offset) + next;
            offset = next;
        }

        /// <summary>
        /// RT-01: Formats a vertical elevation offset in meters to exactly 2 decimal places (e.g. "+0.20 m", "-0.05 m", "0.00 m").
        /// </summary>
        public static string FormatElevationOffsetMeters(float meters)
        {
            if (float.IsNaN(meters) || float.IsInfinity(meters) || Math.Abs(meters) < 0.005f)
                return "0.00 m";
            return meters > 0f
                ? $"+{meters.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} m"
                : $"{meters.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} m";
        }

        /// <summary>
        /// RT-01: Combines event-latched PageUp/PageDown (captures fast synthetic/SendInput taps) with frame polling.
        /// Consumes and clears the latch regardless of outcome so stale presses never leak across mode or focus changes.
        /// </summary>
        public static bool TryConsumeLatchedOrPolledPageElevation(
            bool isToolActive,
            bool hasAppFocus,
            bool hasTextInputFocus,
            ref int latchedDirection,
            ref bool latchedShift,
            bool polledPageUp,
            bool polledPageDown,
            bool polledShift,
            bool altHeld,
            bool ctrlHeld,
            out float deltaMeters)
        {
            int latchDir = latchedDirection;
            bool latchShift = latchedShift;
            latchedDirection = 0;
            latchedShift = false;

            bool pgUp = latchDir > 0 || (latchDir == 0 && polledPageUp);
            bool pgDn = latchDir < 0 || (latchDir == 0 && polledPageDown);
            bool shift = latchDir != 0 ? (latchShift || polledShift) : polledShift;

            return TryComputeDirectPageElevationDelta(
                isToolActive,
                hasAppFocus,
                hasTextInputFocus,
                pgUp,
                pgDn,
                shift,
                altHeld,
                ctrlHeld,
                out deltaMeters);
        }

        /// <summary>
        /// RT-04 / Night-curve: Calibrated LDR _UnlitColor multiplier [0.82 .. 1.00] preserving authored user colors
        /// without crushing 0%-emissive dark street signs in daylight or exceeding LDR bounds.
        /// </summary>
        public static float ComputeScreenUnlitTint(float emissiveIntensity)
        {
            float t = Mathf.Clamp01(emissiveIntensity);
            // Smoothly reach full 1.00 LDR unlit color by 0.70, while higher settings separate via exposure-weighted emissive
            float norm = Mathf.Clamp01(t / 0.70f);
            return Mathf.Lerp(0.82f, 1.00f, norm);
        }

        /// <summary>
        /// Night-curve: Strictly exposure-weighted (_EmissiveExposureWeight = 1.0) self-illumination boost for HDRP/Unlit.
        /// Stays 0.00 up to 25% (so 0% street & 20% Swiss White have zero emissive glare),
        /// rises cleanly from 45% (0.12) to 100% (0.65) so 45% vs 100% has a clear ~1.6x (+0.7 EV) separation without bloom washout.
        /// </summary>
        public static float ComputeScreenEmissiveBoost(float emissiveIntensity)
        {
            float t = Mathf.Clamp01(emissiveIntensity);
            if (t <= 0.25f)
                return 0f;

            float norm = (t - 0.25f) / 0.75f; // 0 at 25%, 0.267 at 45%, 0.80 at 85%, 1.0 at 100%
            // Mild power curve keeps 45% calm (~0.12) and gives 85% (~0.48) / 100% (~0.65) distinct backlit clarity
            return Mathf.Pow(norm, 1.30f) * 0.65f;
        }

        /// <summary>
        /// Lifts center empty/unbound board prompts from muted secondary toward the user's own primary text color
        /// so single-line status prompts stay legible at night without changing user palette or art style.
        /// </summary>
        public static Color32 ComputeEmptyPromptColor(Color32 primary, Color32 secondary)
        {
            return Color32.Lerp(secondary, primary, 0.55f);
        }

        /// <summary>
        /// RT-04: Gamma-compensated glyph coverage boost for light text rendered onto dark surfaces.
        /// Preserves exact user RGB colors while preventing thin anti-aliased CJK/digit strokes from vanishing on dark signs.
        /// </summary>
        public static byte ComputePerceptualGlyphAlpha(byte rawAlpha, Color32 bg, Color32 fg)
            => ComputePerceptualGlyphAlpha(rawAlpha, bg, GlyphLuma(fg));

        internal static float GlyphLuma(Color32 color)
            => 0.2126f * color.r + 0.7152f * color.g + 0.0722f * color.b;

        internal static byte ComputePerceptualGlyphAlpha(byte rawAlpha, Color32 bg, float fgLuma)
        {
            if (rawAlpha == 0 || rawAlpha == 255 || fgLuma <= 40f)
                return rawAlpha;

            float bgLuma = GlyphLuma(bg);
            return fgLuma > bgLuma + 40f && bgLuma < 115f ? GlyphCoverage.Boost[rawAlpha] : rawAlpha;
        }

        // Only the decision to boost depends on the underlying pixel.
        private static class GlyphCoverage
        {
            internal static readonly byte[] Boost = Build();

            private static byte[] Build()
            {
                var values = new byte[256];
                for (int i = 0; i < values.Length; i++)
                {
                    float boosted = Mathf.Pow(i / 255f, 0.72f);
                    values[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(boosted * 255f), 0, 255);
                }
                return values;
            }
        }

        /// <summary>
        /// RT-05: Node snapshot along an entity's Owner/Attached hierarchy chain for deterministic transit target resolution.
        /// </summary>
        public struct TransitPickChainNode
        {
            public bool IsTransportStop;
            public bool IsStopMatchingMask;
            public bool IsTransportStation;
            public int MatchingStationStopCount;
        }

        /// <summary>
        /// RT-05: Resolves a clicked entity's ownership chain cleanly:
        /// 1. Direct/ancestor real TransportStop matching TransportMask wins immediately (preserves platform-level binding).
        /// 2. Directly clicking a filtered-out TransportStop is rejected (respects TransportMask).
        /// 3. Decorative/upgrade sub-entities with TransportStation but 0 matching stops (e.g. platform roof) are skipped
        ///    so traversal walks up to the owning real TransportStation with >=1 matching stop.
        /// 4. If no valid stop or station with matching stops exists in the chain, returns false (never binds empty roof).
        /// </summary>
        public static bool TryResolvePickableTransitChain(
            IReadOnlyList<TransitPickChainNode> chain,
            out int chosenIndex,
            out bool isStopSelection)
        {
            chosenIndex = -1;
            isStopSelection = false;
            if (chain == null || chain.Count == 0)
                return false;

            for (int i = 0; i < chain.Count; i++)
            {
                var node = chain[i];
                if (node.IsTransportStop)
                {
                    if (node.IsStopMatchingMask)
                    {
                        chosenIndex = i;
                        isStopSelection = true;
                        return true;
                    }
                    // Directly clicking a stop excluded by TransportMask must respect the filter and reject
                    if (i == 0)
                        return false;
                }

                if (node.IsTransportStation && node.MatchingStationStopCount > 0)
                {
                    chosenIndex = i;
                    isStopSelection = false;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// RT-05: Resolves the outermost owning TransportStation in an entity's Owner/Attached chain that actually owns
        /// matching stops (skipping empty decorative/upgrade sub-buildings such as platform roofs).
        /// </summary>
        public static int ResolveStationRootIndexFromChain(IReadOnlyList<TransitPickChainNode> chain)
        {
            if (chain == null || chain.Count == 0)
                return -1;

            int bestIndex = -1;
            for (int i = 0; i < chain.Count; i++)
            {
                if (chain[i].IsTransportStation && chain[i].MatchingStationStopCount > 0)
                {
                    bestIndex = i;
                }
            }
            return bestIndex;
        }

        // A verified departure fallback may be the only screen hiding a recipient's
        // stale Boarding texture. Renew for one frame at a time, bounded per material.
        public struct DepartureDonorWindow
        {
            private int version, first, last, boardingStart;
            private bool boardingDelayed;

            public void Observe(int materialVersion, int frame)
            {
                if (version != materialVersion)
                {
                    version = materialVersion;
                    boardingDelayed = false;
                    first = frame;
                }
                last = frame;
            }

            public bool ShouldWait(int materialVersion, int frame, bool routineUpdate, bool newBoarding = false, bool covered = false)
            {
                if (!routineUpdate || version <= 0 || version != materialVersion ||
                    unchecked((uint)(frame - last)) != 1 || unchecked((uint)(frame - first)) > 9)
                    return false;
                if (!newBoarding) return true;
                // Both bake passes may ask in one frame. Never restart this grace period
                // while the same cleared material is in use, even if another borrower arrives.
                if (!boardingDelayed)
                {
                    boardingDelayed = true;
                    boardingStart = frame;
                }
                // An exact live replacement lets this donor show its new call without
                // overwriting the old pixels still used by a pending recipient.
                return covered || unchecked((uint)(frame - boardingStart)) < 2;
            }
        }

        /// <summary>
        /// RT-06: Candidate entry for distance-tiered, budget-amortized logic scheduling.
        /// </summary>
        public struct SignScheduleCandidate
        {
            public int Index;
            public float DistanceSq;
            public bool IsSelected;
            public bool IsDirty;
            public bool HasCache;
            public float NextRefreshTime;
            public float RangeSq; // this board's own logic range; 0 uses the caller's range
        }

        public static float ScreenRangeMeters(float modelDistance, int screenDistance)
            => Math.Min(modelDistance, screenDistance >= 200 ? 200f : 150f);

        internal enum SignDetail { Hidden, Model, Content }

        internal static SignDetail GetSignDetail(float distanceSq, float modelSq, float screenSq)
            => distanceSq > modelSq ? SignDetail.Hidden :
                distanceSq > screenSq ? SignDetail.Model : SignDetail.Content;

        /// <summary>
        /// Draw ranges by board size, built once per frame from the two distance settings, which are the
        /// values for a Medium sign. Street fingerposts ignore Size and always use the Medium ranges.
        /// </summary>
        internal readonly struct SignRanges
        {
            private readonly float m_ModelMediumSq, m_ModelLargeSq, m_ModelTotemSq, m_ModelXlSq, m_ModelXxlSq;
            private readonly float m_ContentSmallSq, m_ContentMediumSq, m_ContentLargeSq, m_ContentTotemSq,
                m_ContentXlSq, m_ContentXxlSq;
            /// <summary>Nothing is drawn beyond this: skip the sign before reading any component.</summary>
            public readonly float MaxModelSq;
            public readonly float MaxContentSq;
            /// <summary>Every info board inside this needs logic, whatever its size.</summary>
            public readonly float MinLogicSq;
            public readonly float MaxLogicSq;

            public SignRanges(float modelDistance, int screenDistance)
            {
                float screen = screenDistance >= 200 ? 200f : 150f;
                float large = modelDistance * 1.25f, totem = modelDistance * 1.2f,
                    xl = modelDistance * 3f, xxl = modelDistance * 6f;
                m_ModelMediumSq = modelDistance * modelDistance;
                m_ModelLargeSq = large * large;
                m_ModelTotemSq = totem * totem;
                m_ModelXlSq = xl * xl;
                m_ModelXxlSq = xxl * xxl;
                // Content never reaches beyond the same sign's model.
                m_ContentSmallSq = Square(Math.Min(screen * .8f, modelDistance));
                m_ContentMediumSq = Square(Math.Min(screen, modelDistance));
                m_ContentLargeSq = Square(Math.Min(screen * 1.3f, large));
                m_ContentTotemSq = Square(Math.Min(screen * 1.2f, totem));
                m_ContentXlSq = Square(Math.Min(screen * 2.7f, xl));
                m_ContentXxlSq = Square(Math.Min(screen * 5.3f, xxl));
                MaxModelSq = m_ModelXxlSq;
                MaxContentSq = m_ContentXxlSq;
                MinLogicSq = LogicSq(m_ContentSmallSq);
                MaxLogicSq = LogicSq(m_ContentXxlSq);
            }

            private static float Square(float value) => value * value;
            private static float LogicSq(float contentSq) => Square(GetActiveLogicRangeMeters((float)Math.Sqrt(contentSq)));

            public float ModelSq(SignMode mode, BoardSize size)
            {
                if (mode == SignMode.StreetFingerpost) return m_ModelMediumSq;
                switch (size)
                {
                    case BoardSize.Large: return m_ModelLargeSq;
                    case BoardSize.Totem: return m_ModelTotemSq;
                    case BoardSize.XL: return m_ModelXlSq;
                    case BoardSize.XXL: return m_ModelXxlSq;
                    default: return m_ModelMediumSq;
                }
            }

            public float ContentSq(SignMode mode, BoardSize size)
            {
                if (mode == SignMode.StreetFingerpost) return m_ContentMediumSq;
                switch (size)
                {
                    case BoardSize.Small: return m_ContentSmallSq;
                    case BoardSize.Large: return m_ContentLargeSq;
                    case BoardSize.Totem: return m_ContentTotemSq;
                    case BoardSize.XL: return m_ContentXlSq;
                    case BoardSize.XXL: return m_ContentXxlSq;
                    default: return m_ContentMediumSq;
                }
            }

            /// <summary>Data refresh range: the board's content range plus the pre-warm buffer.</summary>
            public float LogicRangeSq(SignMode mode, BoardSize size) => LogicSq(ContentSq(mode, size));

            public SignDetail Detail(float distanceSq, in SignMode mode, BoardSize size) =>
                GetSignDetail(distanceSq, ModelSq(mode, size), ContentSq(mode, size));
        }

        public const float kLogicRangeBufferMeters = 60f;
        public const int kMaxTrackedOccupancyStopsPerBoard = 16;
        public const int kMaxUniqueOccupancyStopsPerFrame = 128;
        public const float kOccupancyPriorityLeadSeconds = 10f;

        /// <summary>
        /// QA157: Moves a board's effective schedule time ahead of regular periodic boards when
        /// one of its tracked stops changes boarding occupancy (arrival or departure), so it refreshes
        /// immediately within the existing per-frame budget (closest boards first on ties).
        /// </summary>
        public static float ComputeEffectiveRefreshTime(float scheduledNextRefreshTime, float now, bool occupancyChanged)
        {
            if (!occupancyChanged)
                return scheduledNextRefreshTime;
            float urgentTime = now - kOccupancyPriorityLeadSeconds;
            return scheduledNextRefreshTime < urgentTime ? scheduledNextRefreshTime : urgentTime;
        }

        // Preserve the first due time across frames. Otherwise a second vehicle change
        // on already serviced near boards can repeatedly displace the far end of a hub.
        public static float KeepOccupancyDeadline(float dueTime, bool changed, ref float? pendingDeadline)
        {
            if (!changed)
            {
                pendingDeadline = null;
                return dueTime;
            }
            if (!pendingDeadline.HasValue || dueTime < pendingDeadline.Value)
                pendingDeadline = dueTime;
            return pendingDeadline.Value;
        }

        /// <summary>
        /// RT-06: Active logic refresh range extends slightly beyond RenderDistance (+60m pre-warm ring)
        /// so signs approaching camera view are already fresh before entering visible render distance.
        /// </summary>
        public static float GetActiveLogicRangeMeters(float renderDistanceMeters)
        {
            return Math.Max(80f, renderDistanceMeters) + kLogicRangeBufferMeters;
        }

        /// <summary>
        /// RT-06: Computes the next periodic refresh timestamp. On first schedule, spreads signs smoothly
        /// across [0.65x .. 1.35x] of baseInterval using a deterministic hash of entityId to prevent phase-locked spikes.
        /// Subsequent cycles maintain the exact baseInterval cadence.
        /// </summary>
        public static float ComputeNextStaggeredRefreshTime(int entityId, float now, float baseIntervalSeconds, bool isFirstSchedule)
        {
            if (baseIntervalSeconds <= 0f)
                return now;

            if (!isFirstSchedule)
                return now + baseIntervalSeconds;

            uint h = unchecked((uint)entityId * 2654435761u);
            float frac = (h & 0xFFFFu) / 65536f;
            return now + baseIntervalSeconds * (0.65f + 0.70f * frac);
        }

        /// <summary>
        /// RT-06: Distance-tiered and per-frame budget-amortized refresh selector:
        /// - Priority 0 (immediate): Dirty signs (edits/moves/spawns) and due/cold Selected sign regardless of distance.
        /// - Priority 1 (budgeted, nearest first): In-range signs missing cache (cold load or newly approached from far away).
        /// - Priority 2 (budgeted, most overdue then nearest): In-range signs whose NextRefreshTime has elapsed.
        /// - Out-of-range signs (DistanceSq > their RangeSq, else activeRangeSq) incur zero periodic work.
        /// </summary>
        public static void SelectSignsForFrameRefresh(
            IReadOnlyList<SignScheduleCandidate> candidates,
            float activeRangeMeters,
            float now,
            int maxBudgetedPerFrame,
            List<int> outSelectedIndices,
            List<SignScheduleCandidate> scratchCold = null,
            List<SignScheduleCandidate> scratchDue = null)
        {
            outSelectedIndices.Clear();
            if (candidates == null || candidates.Count == 0)
                return;

            float activeRangeSq = activeRangeMeters * activeRangeMeters;
            var coldList = scratchCold ?? new List<SignScheduleCandidate>(16);
            var dueList = scratchDue ?? new List<SignScheduleCandidate>(32);
            coldList.Clear();
            dueList.Clear();

            for (int i = 0; i < candidates.Count; i++)
            {
                var c = candidates[i];
                if (c.IsDirty)
                {
                    outSelectedIndices.Add(c.Index);
                    continue;
                }

                if (c.IsSelected)
                {
                    if (!c.HasCache || now >= c.NextRefreshTime)
                        outSelectedIndices.Add(c.Index);
                    continue;
                }

                if (c.DistanceSq > (c.RangeSq > 0f ? c.RangeSq : activeRangeSq))
                    continue;

                if (!c.HasCache)
                {
                    coldList.Add(c);
                }
                else if (now >= c.NextRefreshTime)
                {
                    dueList.Add(c);
                }
            }

            int budget = Math.Max(0, maxBudgetedPerFrame);
            if (budget == 0)
                return;

            if (coldList.Count > 1)
            {
                coldList.Sort((a, b) => a.DistanceSq.CompareTo(b.DistanceSq));
            }
            for (int i = 0; i < coldList.Count && budget > 0; i++)
            {
                outSelectedIndices.Add(coldList[i].Index);
                budget--;
            }

            if (budget <= 0 || dueList.Count == 0)
                return;

            if (dueList.Count > 1)
            {
                dueList.Sort((a, b) =>
                {
                    int tCmp = a.NextRefreshTime.CompareTo(b.NextRefreshTime);
                    return tCmp != 0 ? tCmp : a.DistanceSq.CompareTo(b.DistanceSq);
                });
            }
            for (int i = 0; i < dueList.Count && budget > 0; i++)
            {
                outSelectedIndices.Add(dueList[i].Index);
                budget--;
            }
        }

        // Street destinations change infrequently. Transit ETAs use their own faster clock.
        public const float StreetRefreshSeconds = 60f;

        public static bool NeedsStreetRefresh(bool hasCache, bool dirty, float now, float nextRefresh)
        {
            return dirty || !hasCache || now >= nextRefresh;
        }

        public const int kDefaultMaxBakesPerFrame = 3;
        public const int kDefaultMaxBakeTexturesPerFrame = 8;
        public const int kMaxStreetArms = 6;
        public const int kHighResBoardBakeUnits = 4;

        /// <summary>
        /// QA85: Estimates the number of textures baked and uploaded for a single sign update:
        /// - StreetFingerpost: 2 faces (right + left tip) per renderable arm (clamped to [1..kMaxStreetArms]).
        /// - TransitInfoBoard: 1 screen texture (default/Small/Medium or partial ad tick).
        /// </summary>
        public static int EstimateBakeTextureUnits(SignMode mode, int renderableStreetArms)
        {
            return EstimateBakeTextureUnits(mode, renderableStreetArms, BoardSize.Medium, partialAdOnly: false);
        }

        /// <summary>
        /// QA110: Resolution-aware bake workload estimate:
        /// - StreetFingerpost: 2 units per renderable arm (clamped [1..kMaxStreetArms]).
        /// - TransitInfoBoard partial ad-only refresh: 1 unit.
        /// - TransitInfoBoard full bake: 4 units for high-resolution Large (1024x512) / Totem (512x1024)
        ///   so at most 2 full high-res bakes run within the 8-unit frame budget; Small / Medium remain 1 unit.
        /// </summary>
        public static int EstimateBakeTextureUnits(
            SignMode mode,
            int renderableStreetArms,
            BoardSize boardSize,
            bool partialAdOnly = false)
        {
            if (mode == SignMode.StreetFingerpost)
            {
                int arms = Math.Max(1, Math.Min(kMaxStreetArms, renderableStreetArms));
                return arms * 2;
            }

            if (partialAdOnly)
                return 1;

            return (BoardLayoutSize(boardSize) == BoardSize.Large || boardSize == BoardSize.Totem)
                ? kHighResBoardBakeUnits
                : 1;
        }

        /// <summary>
        /// QA85: Frame bake budget combining sign count cap (max 3) and texture-face workload cap (default 8).
        /// Always allows the first sign of a frame (bakesThisFrame == 0) atomically so 5-arm (10 faces)
        /// or 6-arm (12 faces) street signs are never split or starved.
        /// </summary>
        public static bool CanBakeInFrame(
            int bakesThisFrame,
            int texturesThisFrame,
            int signTextureUnits,
            int maxBakesPerFrame = kDefaultMaxBakesPerFrame,
            int maxTexturesPerFrame = kDefaultMaxBakeTexturesPerFrame)
        {
            if (maxBakesPerFrame <= 0 || bakesThisFrame >= maxBakesPerFrame)
                return false;
            if (bakesThisFrame == 0)
                return true;
            int cost = Math.Max(1, signTextureUnits);
            return texturesThisFrame + cost <= maxTexturesPerFrame;
        }

        /// <summary>
        /// QA85: Advances the round-robin bake cursor to the earliest deferred sign in this frame's
        /// cyclic scan so heavy multi-arm signs are visited first on the next frame (zero starvation).
        /// </summary>
        public static int NextBakeCursor(int firstDeferredIndex, int totalCount)
        {
            if (totalCount <= 0 || firstDeferredIndex < 0)
                return 0;
            return firstDeferredIndex % totalCount;
        }

        /// <summary>
        /// QA160: Identifies whether an InfoBoard qualifies for the single-per-frame closest-camera
        /// priority bake slot inside the existing render bake budget.
        /// Restricted to already-ready InfoBoards with fresh resolved state and a ContentRevision change;
        /// never alters street signs or cold boards.
        /// </summary>
        public static bool IsPriorityInfoBoardBakeCandidate(
            SignMode mode,
            bool isReady,
            bool contentChanged,
            bool hasResolvedState,
            bool hasPendingLogicRefresh)
        {
            return mode == SignMode.TransitInfoBoard &&
                   isReady &&
                   contentChanged &&
                   hasResolvedState &&
                   !hasPendingLogicRefresh;
        }

        public const float kMaxStaleBoardingDeferSeconds = 1.0f;
        public const int kMaxStagedBoardingSlots = kDefaultMaxBakesPerFrame;

        public enum StagedBoardingSettlement : byte
        {
            None = 0,
            Commit = 1,
            Discard = 2
        }

        /// <summary>
        /// QA176: Returns true if desiredProofs contains at least one Boarding (Stop, Waypoint, Route)
        /// not already present in alreadyRecordedProofs.
        /// </summary>
        public static bool HasAnyNewBoardingProof(
            IReadOnlyList<BoardingRowProof> desiredProofs,
            IReadOnlyList<BoardingRowProof> alreadyRecordedProofs)
        {
            if (desiredProofs == null || desiredProofs.Count == 0)
                return false;
            for (int i = 0; i < desiredProofs.Count; i++)
            {
                BoardingRowProof proof = desiredProofs[i];
                if (!ContainsBoardingProof(alreadyRecordedProofs, in proof))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// QA181: Returns true if bakedProofs contains at least one Boarding (Stop, Waypoint, Route)
        /// that is no longer present in desiredProofs (a cleared/departed Boarding transition).
        /// </summary>
        public static bool HasAnyClearedBoardingProof(
            IReadOnlyList<BoardingRowProof> bakedProofs,
            IReadOnlyList<BoardingRowProof> desiredProofs)
        {
            if (bakedProofs == null || bakedProofs.Count == 0)
                return false;
            for (int i = 0; i < bakedProofs.Count; i++)
            {
                BoardingRowProof proof = bakedProofs[i];
                if (!ContainsBoardingProof(desiredProofs, in proof))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// QA176: Only warm, non-dirty, asset-current InfoBoards transitioning into a NEW Boarding state
        /// bake into a bounded 3-slot staging buffer so OnBeginContextRendering can commit or discard
        /// without overwriting the old texture/bands or re-baking inside the render callback.
        /// </summary>
        public static bool ShouldStageNewBoardingBake(
            SignMode mode,
            bool hasDirty,
            bool assetOutdated,
            bool isReady,
            bool hasNewBoardingProof)
        {
            return mode == SignMode.TransitInfoBoard &&
                   !hasDirty &&
                   !assetOutdated &&
                   isReady &&
                   hasNewBoardingProof;
        }

        public static StagedBoardingSettlement DecideStagedBoardingSettlement(
            bool targetAliveAndReady,
            bool hasUnconfirmedNewBoarding)
        {
            return (targetAliveAndReady && !hasUnconfirmedNewBoarding)
                ? StagedBoardingSettlement.Commit
                : StagedBoardingSettlement.Discard;
        }

        public static bool ShouldAcceptPendingBorrowAtDraw(
            bool donorAliveAndReady,
            int pendingDonorStagingSlot,
            bool donorStagingCommitted,
            bool hasUnconfirmedNewBoarding)
        {
            if (!donorAliveAndReady || hasUnconfirmedNewBoarding)
                return false;
            if (pendingDonorStagingSlot >= 0 && !donorStagingCommitted)
                return false;
            return true;
        }

        /// <summary>
        /// QA177: Only adopt staged MotionBands during CommitStagedSlot when the target board
        /// STILL holds active motion bands and remains tracked in m_Animated. If motion was
        /// evicted between staging and commit, release staged bands instead of resurrecting an
        /// untracked orphan outside m_Animated.
        /// </summary>
        public static bool ShouldAdoptStagedMotionBandsOnCommit(
            bool hasStagedBands,
            bool cacheStillHasActiveBands,
            bool cacheStillTrackedInAnimatedList)
        {
            return hasStagedBands && cacheStillHasActiveBands && cacheStillTrackedInAnimatedList;
        }

        /// <summary>
        /// QA177: When a queued exact-match borrow is rejected at draw time, only keep the
        /// pre-resolved previous donor fallback if that donor is still alive, holds the exact
        /// unchanged material/revision/version recorded in LastFarShare, and introduces no
        /// unconfirmed new Boarding proof relative to DisplayedBoardingProofs. Otherwise return
        /// to self and clear LastFarShare + sync DisplayedBoardingProofs.
        /// </summary>
        public static bool CanKeepRejectedPendingBorrowFallback(
            bool hasFallbackMaterial,
            bool fallbackDonorAlive,
            bool fallbackMaterialUnchanged,
            bool hasValidLastFarShare,
            bool fallbackDonorMatchesRecord,
            bool fallbackDonorRevisionMatches,
            bool fallbackDonorMaterialVersionMatches,
            bool fallbackHasUnconfirmedNewBoarding)
        {
            return hasFallbackMaterial &&
                   fallbackDonorAlive &&
                   fallbackMaterialUnchanged &&
                   hasValidLastFarShare &&
                   fallbackDonorMatchesRecord &&
                   fallbackDonorRevisionMatches &&
                   fallbackDonorMaterialVersionMatches &&
                   !fallbackHasUnconfirmedNewBoarding;
        }

        public const int kMaxNearStaticCopiesPerFrame = 4;
        public const int kMaxNearStaticCopyDonorsPerFrame = 16;
        public const float kNearStaticCopyMaxRangeMeters = kMidRangeShareMinMeters;

        /// <summary>
        /// QA179: Order-independent zero-allocation hash of BoardingProofs for same-frame B1 donor lookup.
        /// Always paired with exact AreBoardingProofListsEqual verification on hit.
        /// </summary>
        public static int ComputeBoardingProofsHash(IReadOnlyList<BoardingRowProof> proofs)
        {
            if (proofs == null || proofs.Count == 0)
                return 0;

            unchecked
            {
                int xorHash = 0;
                int sumHash = 0;
                for (int i = 0; i < proofs.Count; i++)
                {
                    int h = proofs[i].GetHashCode();
                    xorHash ^= h;
                    sumHash += h * 31 + 17;
                }
                return ((proofs.Count * 397) ^ xorHash) * 397 ^ sumHash;
            }
        }

        /// <summary>
        /// QA179: Strict order-independent equality check for two BoardingRowProof lists (zero allocations).
        /// Ensures two boards with identical rendered text from different stops/platforms never cross-copy.
        /// </summary>
        public static bool AreBoardingProofListsEqual(
            IReadOnlyList<BoardingRowProof> a,
            IReadOnlyList<BoardingRowProof> b)
        {
            int countA = a != null ? a.Count : 0;
            int countB = b != null ? b.Count : 0;
            if (countA != countB)
                return false;
            for (int i = 0; i < countA; i++)
            {
                BoardingRowProof p = a[i];
                if (!ContainsBoardingProof(b, in p))
                    return false;
            }
            for (int i = 0; i < countB; i++)
            {
                BoardingRowProof p = b[i];
                if (!ContainsBoardingProof(a, in p))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// QA179: B1 near-range static GPU texture copy requires strictly solid-color, single-page,
        /// no-ad, no-image, no-poster, OverflowMode=2 (static, no marquee) InfoBoard style.
        /// </summary>
        public static bool IsNearStaticCopyStyleEligible(
            in SignStyleData style,
            int cachedAdCount,
            byte cachedPlaybackMode)
        {
            return cachedPlaybackMode == 0 &&
                   style.OverflowMode == 2 &&
                   IsInfoBoardStyleShareable(in style, cachedAdCount);
        }

        /// <summary>
        /// QA179: Verifies two existing Texture2D instances are distinct and match exact GPU copy specs
        /// (width, height, TextureFormat, mipmapCount) required for Graphics.CopyTexture.
        /// </summary>
        public static bool AreTexturesCopyCompatible(
            bool sourceExists,
            bool destExists,
            bool sameObjectReference,
            int srcWidth,
            int srcHeight,
            TextureFormat srcFormat,
            int srcMipCount,
            int dstWidth,
            int dstHeight,
            TextureFormat dstFormat,
            int dstMipCount)
        {
            return sourceExists &&
                   destExists &&
                   !sameObjectReference &&
                   srcWidth > 0 &&
                   srcHeight > 0 &&
                   srcWidth == dstWidth &&
                   srcHeight == dstHeight &&
                   srcFormat == dstFormat &&
                   srcMipCount > 0 &&
                   srcMipCount == dstMipCount;
        }

        /// <summary>
        /// QA179: Eligibility gate for a same-frame staged or already-committed B1 near-static copy donor.
        /// </summary>
        public static bool IsNearStaticCopyDonorEligible(
            bool supportsCopyTextureBasic,
            SignMode mode,
            bool isReady,
            bool revisionUpToDate,
            bool assetGenerationMatches,
            bool hasDirty,
            bool isSelectedOrHighlighted,
            bool hasPendingLogicRefresh,
            int page,
            int pageCount,
            bool hasActiveMotionBands,
            bool hasMarquee,
            bool hasBoardingProofs,
            in SignStyleData style,
            int cachedAdCount,
            byte cachedPlaybackMode)
        {
            return supportsCopyTextureBasic &&
                   mode == SignMode.TransitInfoBoard &&
                   isReady &&
                   revisionUpToDate &&
                   assetGenerationMatches &&
                   !hasDirty &&
                   !isSelectedOrHighlighted &&
                   !hasPendingLogicRefresh &&
                   page == 0 &&
                   pageCount == 1 &&
                   !hasActiveMotionBands &&
                   !hasMarquee &&
                   hasBoardingProofs &&
                   IsNearStaticCopyStyleEligible(in style, cachedAdCount, cachedPlaybackMode);
        }

        /// <summary>
        /// QA179: Eligibility gate for a warm, non-dirty, within-30m, static OverflowMode=2 InfoBoard
        /// entering a first-time new Boarding state to queue a same-frame Graphics.CopyTexture copy.
        /// </summary>
        public static bool IsNearStaticCopyRecipientEligible(
            bool supportsCopyTextureBasic,
            int copiesQueuedThisFrame,
            SignMode mode,
            float distanceSq,
            bool isReady,
            bool contentChanged,
            bool assetGenerationMatches,
            bool hasDirty,
            bool isSelectedOrHighlighted,
            bool hasPendingLogicRefresh,
            int page,
            int pageCount,
            bool hasActiveMotionBands,
            bool hasMarquee,
            bool hasNewBoardingProof,
            bool hasUnconfirmedNewBoarding,
            in SignStyleData style,
            int cachedAdCount,
            byte cachedPlaybackMode,
            int maxCopiesPerFrame = kMaxNearStaticCopiesPerFrame,
            float maxRangeMeters = kNearStaticCopyMaxRangeMeters)
        {
            float maxRangeSq = maxRangeMeters * maxRangeMeters;
            return supportsCopyTextureBasic &&
                   copiesQueuedThisFrame < maxCopiesPerFrame &&
                   mode == SignMode.TransitInfoBoard &&
                   distanceSq <= maxRangeSq &&
                   isReady &&
                   contentChanged &&
                   assetGenerationMatches &&
                   !hasDirty &&
                   !isSelectedOrHighlighted &&
                   !hasPendingLogicRefresh &&
                   page == 0 &&
                   pageCount == 1 &&
                   !hasActiveMotionBands &&
                   !hasMarquee &&
                   hasNewBoardingProof &&
                   !hasUnconfirmedNewBoarding &&
                   IsNearStaticCopyStyleEligible(in style, cachedAdCount, cachedPlaybackMode);
        }

        /// <summary>
        /// QA179: Final draw-time gate in SettlePendingBoardingBeforeDraw before executing Graphics.CopyTexture.
        /// Rejects immediately if a same-frame staged donor was discarded, either entity/cache changed,
        /// texture specs diverged, Boarding proofs diverged, or live Boarding verification failed.
        /// </summary>
        public static bool ShouldAcceptPendingNearStaticCopyAtDraw(
            bool supportsCopyTextureBasic,
            bool donorAliveAndReady,
            bool recipientAliveAndReady,
            int donorStagingSlot,
            bool donorStagingCommitted,
            bool donorRevisionMatchesExpected,
            bool donorMaterialVersionMatchesExpected,
            bool recipientBakedRevisionMatchesExpected,
            bool assetGenerationMatches,
            bool bothStaticSinglePageNoAdNoMotion,
            bool texturesCopyCompatible,
            bool boardingProofsMatch,
            bool hasUnconfirmedNewBoarding)
        {
            if (!supportsCopyTextureBasic ||
                !donorAliveAndReady ||
                !recipientAliveAndReady ||
                !donorRevisionMatchesExpected ||
                !recipientBakedRevisionMatchesExpected ||
                !assetGenerationMatches ||
                !bothStaticSinglePageNoAdNoMotion ||
                !texturesCopyCompatible ||
                !boardingProofsMatch ||
                hasUnconfirmedNewBoarding)
            {
                return false;
            }

            if (donorStagingSlot >= 0)
                return donorStagingCommitted;

            return donorMaterialVersionMatchesExpected;
        }

        /// <summary>
        /// QA181: Eligibility gate for a B1 near-static copy donor serving a Boarding-cleared (departure)
        /// transition (e.g. Boarding -> Departed/NoService where desired BoardingProofs may be empty).
        /// Keeps all strict solid-color, single-page, no-ad/no-image/no-motion, OverflowMode=2 gates.
        /// </summary>
        public static bool IsNearStaticCopyDepartureDonorEligible(
            bool supportsCopyTextureBasic,
            SignMode mode,
            bool isReady,
            bool revisionUpToDate,
            bool assetGenerationMatches,
            bool hasDirty,
            bool isSelectedOrHighlighted,
            bool hasPendingLogicRefresh,
            int page,
            int pageCount,
            bool hasActiveMotionBands,
            bool hasMarquee,
            in SignStyleData style,
            int cachedAdCount,
            byte cachedPlaybackMode)
        {
            return supportsCopyTextureBasic &&
                   mode == SignMode.TransitInfoBoard &&
                   isReady &&
                   revisionUpToDate &&
                   assetGenerationMatches &&
                   !hasDirty &&
                   !isSelectedOrHighlighted &&
                   !hasPendingLogicRefresh &&
                   page == 0 &&
                   pageCount == 1 &&
                   !hasActiveMotionBands &&
                   !hasMarquee &&
                   IsNearStaticCopyStyleEligible(in style, cachedAdCount, cachedPlaybackMode);
        }

        /// <summary>
        /// QA181: Eligibility gate for a warm, non-dirty, within-30m, static OverflowMode=2 InfoBoard
        /// clearing a stale/departed Boarding proof via same-frame Graphics.CopyTexture (within the
        /// existing 4/frame cap and 0 bake budget).
        /// </summary>
        public static bool IsNearStaticCopyDepartureRecipientEligible(
            bool supportsCopyTextureBasic,
            int copiesQueuedThisFrame,
            SignMode mode,
            float distanceSq,
            bool isReady,
            bool contentChanged,
            bool assetGenerationMatches,
            bool hasDirty,
            bool isSelectedOrHighlighted,
            bool hasPendingLogicRefresh,
            int page,
            int pageCount,
            bool hasActiveMotionBands,
            bool hasMarquee,
            bool hasClearedBoardingProof,
            bool hasUnconfirmedNewBoarding,
            in SignStyleData style,
            int cachedAdCount,
            byte cachedPlaybackMode,
            int maxCopiesPerFrame = kMaxNearStaticCopiesPerFrame,
            float maxRangeMeters = kNearStaticCopyMaxRangeMeters)
        {
            float maxRangeSq = maxRangeMeters * maxRangeMeters;
            return supportsCopyTextureBasic &&
                   copiesQueuedThisFrame < maxCopiesPerFrame &&
                   mode == SignMode.TransitInfoBoard &&
                   distanceSq <= maxRangeSq &&
                   isReady &&
                   contentChanged &&
                   assetGenerationMatches &&
                   !hasDirty &&
                   !isSelectedOrHighlighted &&
                   !hasPendingLogicRefresh &&
                   page == 0 &&
                   pageCount == 1 &&
                   !hasActiveMotionBands &&
                   !hasMarquee &&
                   hasClearedBoardingProof &&
                   !hasUnconfirmedNewBoarding &&
                   IsNearStaticCopyStyleEligible(in style, cachedAdCount, cachedPlaybackMode);
        }

        public const int kMaxRecentBakedShareDonorHints = 8;

        /// <summary>
        /// QA181: Three-tier urgency rank for the single-per-frame priority InfoBoard bake slot (lower wins):
        /// - 0: Uncovered board with an active Boarding transition (clearing departed Boarding or entering live new Boarding).
        /// - 1: Uncovered board with a routine non-Boarding content update (e.g. EnRoute &lt;-&gt; Arriving, Departed -&gt; NoService).
        /// - 2: Duplicate &gt;30m static board already covered on screen by a verified live exact-matched share donor.
        /// </summary>
        public static int GetPriorityInfoBoardUrgencyRank(
            bool isCoveredByExactShare,
            bool hasClearedBoardingProof,
            bool hasNewBoardingProof)
        {
            if (isCoveredByExactShare)
                return 2;
            return (hasClearedBoardingProof || hasNewBoardingProof) ? 0 : 1;
        }

        /// <summary>
        /// QA181: Three-tier priority comparator. Strictly prefers lower urgency rank (0 &gt; 1 &gt; 2),
        /// and within the same rank prefers closest distance (preserving near &gt; rolling &gt; far controls).
        /// </summary>
        public static bool IsBetterPriorityInfoBoardCandidate(
            int candidateRank,
            float candidateDistanceSq,
            bool hasCurrentBest,
            int currentBestRank,
            float currentBestDistanceSq)
        {
            if (!hasCurrentBest)
                return true;
            if (candidateRank != currentBestRank)
                return candidateRank < currentBestRank;
            return candidateDistanceSq < currentBestDistanceSq;
        }

        /// <summary>
        /// QA180: Two-tier comparator for the single-per-frame priority InfoBoard bake slot.
        /// Tier 0 (uncovered: &lt;=30m near boards, active Bands rolling boards, non-shareable ad/custom-style
        /// control boards, first donors, or any board without a verified live exact match) ALWAYS beats
        /// Tier 1 (already covered by a verified live exact-matched far/mid share donor).
        /// Within the same tier, strictly closest distance wins.
        /// </summary>
        public static bool IsBetterPriorityInfoBoardCandidate(
            bool candidateCoveredByExactShare,
            float candidateDistanceSq,
            bool hasCurrentBest,
            bool currentBestCoveredByExactShare,
            float currentBestDistanceSq)
        {
            if (!hasCurrentBest)
                return true;
            if (candidateCoveredByExactShare != currentBestCoveredByExactShare)
                return !candidateCoveredByExactShare;
            return candidateDistanceSq < currentBestDistanceSq;
        }

        /// <summary>
        /// QA180: Decides whether a &gt;30m static duplicate InfoBoard's own routine content rebake may be
        /// deferred behind uncovered boards (Tier 0) because a verified live exact-matched share donor
        /// already covers its exact current ContentRevision on screen.
        /// Never defers &lt;=30m near boards, active Bands rolling boards, dirty/edited/selected/cold/asset-outdated
        /// boards, page/ad ticks, non-shareable ad/PNG/poster boards, or any board without a verified live match.
        /// </summary>
        public static bool CanDeferCoveredFarShareInfoBoardBake(
            SignMode mode,
            float distanceSq,
            float midRangeShareMinMeters,
            bool isReady,
            bool contentChanged,
            bool assetGenerationMatches,
            bool hasDirty,
            bool scrollChanged,
            bool isSelectedOrHighlighted,
            bool hasPendingLogicRefresh,
            bool pageFlipDue,
            int pageCount,
            bool hasActiveMotionBands,
            in SignStyleData style,
            int cachedAdCount,
            bool hasVerifiedLiveMatchingDonor)
        {
            float minRangeSq = midRangeShareMinMeters * midRangeShareMinMeters;
            return mode == SignMode.TransitInfoBoard &&
                   distanceSq > minRangeSq &&
                   isReady &&
                   contentChanged &&
                   assetGenerationMatches &&
                   !hasDirty &&
                   !scrollChanged &&
                   !isSelectedOrHighlighted &&
                   !hasPendingLogicRefresh &&
                   !pageFlipDue &&
                   pageCount > 0 &&
                   !hasActiveMotionBands &&
                   IsInfoBoardStyleShareable(in style, cachedAdCount) &&
                   hasVerifiedLiveMatchingDonor;
        }

        /// <summary>
        /// QA180: Selects the next round-robin cursor target so uncovered Tier 0 boards always resume first,
        /// while deferred Tier 1 covered boards still advance fairly through the cursor with zero starvation
        /// once all Tier 0 boards are satisfied.
        /// </summary>
        public static int SelectEffectiveDeferredBakeIndex(
            int firstUncoveredDeferredIndex,
            int firstUnbakedCoveredIndex,
            int firstExtraCoveredIndex)
        {
            if (firstUncoveredDeferredIndex >= 0)
                return firstUncoveredDeferredIndex;
            if (firstUnbakedCoveredIndex >= 0)
                return firstUnbakedCoveredIndex;
            return firstExtraCoveredIndex;
        }

        /// <summary>
        /// QA175: Decides whether live boarding verification may inspect the route's RouteVehicle
        /// buffer after the stop's BoardingVehicle fast path did not confirm the proof.
        /// - If the stop has a BoardingVehicle component and its m_Vehicle is already empty (Null/dead),
        ///   the stop is definitively vacated -> NEVER fall through to stale RouteVehicle Boarding flags!
        /// - If the stop has a live non-null BoardingVehicle occupant (e.g., another line or parallel
        ///   vehicle occupying a shared stop), fallback may still check other distinct vehicles on this route.
        /// - If the stop lacks a BoardingVehicle component altogether, fallback is allowed.
        /// </summary>
        public static bool ShouldFallbackToRouteVehiclesForLiveBoarding(
            bool stopHasBoardingVehicleComponent,
            bool stopHasLiveBoardingOccupant)
        {
            if (!stopHasBoardingVehicleComponent)
                return true;
            return stopHasLiveBoardingOccupant;
        }

        /// <summary>
        /// QA174: Per-vehicle live boarding verification for a specific (Stop, Waypoint, Route).
        /// Matches EvaluateArrivalStatus rules: requires active PublicTransport with Boarding flag,
        /// matching Route (blocking unrelated lines at shared stops), matching Waypoint/Stop target
        /// (blocking opposite-direction vehicles at bidirectional hubs), and vertical clearance.
        /// Preserves QA156 confirmed-target long-train boarding beyond 55m.
        /// </summary>
        public static bool IsVehicleLiveBoardingAtStop(
            bool vehicleAlive,
            bool routeMatches,
            bool isActive,
            bool isBoardingFlag,
            bool hasTarget,
            bool targetMatchesWaypointOrStop,
            float horizontalDistance,
            float verticalDistance,
            float boardingDistanceThreshold)
        {
            if (!vehicleAlive || !routeMatches || !isActive || !isBoardingFlag)
                return false;
            if (verticalDistance > kMaxVerticalPlatformDelta)
                return false;
            return targetMatchesWaypointOrStop || (!hasTarget && horizontalDistance <= boardingDistanceThreshold);
        }

        public static bool ContainsBoardingProof(IReadOnlyList<BoardingRowProof> proofs, in BoardingRowProof target)
        {
            if (proofs == null || proofs.Count == 0)
                return false;
            for (int i = 0; i < proofs.Count; i++)
            {
                if (proofs[i].Equals(target))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// QA174: Returns true if desiredProofs introduces at least one NEW Boarding (Stop, Waypoint, Route)
        /// not already present in alreadyDisplayedProofs whose live occupancy is no longer Boarding.
        /// Already-displayed Boarding rows are ignored so other-line updates are not blocked and already-live
        /// displays do not suffer premature early-off flicker before Departed is ready.
        /// </summary>
        public static bool HasUnconfirmedNewBoarding(
            IReadOnlyList<BoardingRowProof> desiredProofs,
            IReadOnlyList<BoardingRowProof> alreadyDisplayedProofs,
            Func<BoardingRowProof, bool> isLiveConfirmed)
        {
            if (desiredProofs == null || desiredProofs.Count == 0 || isLiveConfirmed == null)
                return false;
            for (int i = 0; i < desiredProofs.Count; i++)
            {
                BoardingRowProof proof = desiredProofs[i];
                if (ContainsBoardingProof(alreadyDisplayedProofs, in proof))
                    continue;
                if (!isLiveConfirmed(proof))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// QA174: Defers baking a warm, non-dirty InfoBoard that would newly switch into an already-departed
        /// Boarding state, with a bounded anti-starvation timeout (kMaxStaleBoardingDeferSeconds) so no board
        /// or unrelated line can ever be blocked indefinitely.
        /// Never defers cold boards, dirty edits, or asset reloads.
        /// </summary>
        public static bool ShouldDeferStaleNewBoardingBake(
            SignMode mode,
            bool hasDirty,
            bool assetOutdated,
            bool isReady,
            bool hasUnconfirmedNewBoarding,
            float now,
            uint contentRevision,
            ref uint deferredRevision,
            ref float deferStartTime)
        {
            if (mode != SignMode.TransitInfoBoard ||
                hasDirty ||
                assetOutdated ||
                !isReady ||
                !hasUnconfirmedNewBoarding)
            {
                deferredRevision = 0;
                deferStartTime = -1f;
                return false;
            }

            if (deferredRevision != contentRevision || deferStartTime < 0f)
            {
                deferredRevision = contentRevision;
                deferStartTime = now;
                return true;
            }

            if (now - deferStartTime >= kMaxStaleBoardingDeferSeconds)
                return false;

            return true;
        }

        /// <summary>
        /// QA160: Defers baking an already-ready InfoBoard whose stop occupancy has already changed
        /// and is waiting in TransitInfoLogicSystem's bounded refresh queue, preventing farther copies
        /// from wasting render budget baking an already-departed Boarding state.
        /// Never defers cold boards, dirty edits, or asset reloads.
        /// </summary>
        public static bool ShouldDeferStaleInfoBoardBake(
            SignMode mode,
            bool hasDirty,
            bool assetOutdated,
            bool isReady,
            bool hasPendingLogicRefresh)
        {
            return mode == SignMode.TransitInfoBoard &&
                   !hasDirty &&
                   !assetOutdated &&
                   isReady &&
                   hasPendingLogicRefresh;
        }

        public const int kMaxFarShareDonorsPerFrame = 32;
        public const int kMaxFarShareLookupsPerFrame = 128;
        public const float kMidRangeShareMinMeters = 30f;

        /// <summary>
        /// QA169: Effective minimum distance for temporary screen-material reuse on a recipient InfoBoard.
        /// - Strictly beyond motionRangeMeters (65m): eligible under QA163/QA165.
        /// - Strictly beyond midRangeShareMinMeters (30m) up to 65m: eligible ONLY when the board does not
        ///   hold independent active marquee motion bands (!hasActiveMotionBands, i.e., cache.Bands == null).
        /// - At or within 30m: never eligible.
        /// </summary>
        public static float GetFarShareRecipientMinRangeMeters(
            float motionRangeMeters,
            bool hasActiveMotionBands,
            float midRangeShareMinMeters = kMidRangeShareMinMeters)
        {
            return hasActiveMotionBands ? motionRangeMeters : midRangeShareMinMeters;
        }

        /// <summary>
        /// QA163: Guards starting new marquee motion bands so the motion branch can never bypass
        /// pending occupancy defer, content revision queue, dirty edits, or asset reload checks.
        /// </summary>
        public static bool CanBeginInfoBoardMotionBake(
            SignMode mode,
            bool isReady,
            bool revisionMatches,
            bool assetGenerationMatches,
            bool hasDirty,
            bool hasPendingLogicRefresh)
        {
            return mode == SignMode.TransitInfoBoard &&
                   isReady &&
                   revisionMatches &&
                   assetGenerationMatches &&
                   !hasDirty &&
                   !hasPendingLogicRefresh;
        }

        /// <summary>
        /// QA163: Excludes custom PNG backgrounds, posters/carousel playback, and ad slots from
        /// temporary far-board screen material sharing.
        /// </summary>
        public static bool IsInfoBoardStyleShareable(in SignStyleData style, int cachedAdCount)
        {
            return cachedAdCount <= 0 &&
                   style.BackgroundMode == BackgroundMode.SolidColor &&
                   style.BackgroundPngName.Length == 0 &&
                   style.PlaybackMode == 0 &&
                   style.Poster1.Length == 0 &&
                   style.Poster2.Length == 0 &&
                   style.Poster3.Length == 0 &&
                   style.Ad1.Length == 0 &&
                   style.Ad2.Length == 0 &&
                   style.Ad3.Length == 0;
        }

        public static bool IsFarShareDonorEligible(
            SignMode mode,
            bool isReady,
            bool revisionUpToDate,
            bool assetGenerationMatches,
            bool hasDirty,
            bool isSelectedOrHighlighted,
            bool hasPendingLogicRefresh,
            bool pageFlipDue,
            int pageCount,
            in SignStyleData style,
            int cachedAdCount)
        {
            return mode == SignMode.TransitInfoBoard &&
                   isReady &&
                   revisionUpToDate &&
                   assetGenerationMatches &&
                   !hasDirty &&
                   !isSelectedOrHighlighted &&
                   !hasPendingLogicRefresh &&
                   !pageFlipDue &&
                   pageCount > 0 &&
                   IsInfoBoardStyleShareable(in style, cachedAdCount);
        }

        public static bool IsFarShareRecipientEligible(
            SignMode mode,
            float distanceSq,
            float motionRangeMeters,
            bool isReady,
            bool contentChanged,
            bool assetGenerationMatches,
            bool hasDirty,
            bool isSelectedOrHighlighted,
            bool hasPendingLogicRefresh,
            bool pageFlipDue,
            int pageCount,
            in SignStyleData style,
            int cachedAdCount)
        {
            float motionRangeSq = motionRangeMeters * motionRangeMeters;
            return mode == SignMode.TransitInfoBoard &&
                   distanceSq > motionRangeSq &&
                   isReady &&
                   contentChanged &&
                   assetGenerationMatches &&
                   !hasDirty &&
                   !isSelectedOrHighlighted &&
                   !hasPendingLogicRefresh &&
                   !pageFlipDue &&
                   pageCount > 0 &&
                   IsInfoBoardStyleShareable(in style, cachedAdCount);
        }

        public static int ComputeInfoBoardDisplayRowsHash(IReadOnlyList<DynamicBoard.Rendering.TransitLineDisplayRow> rows)
        {
            if (rows == null || rows.Count == 0)
                return 0;
            unchecked
            {
                int h = 23;
                for (int i = 0; i < rows.Count; i++)
                {
                    var r = rows[i];
                    h = h * 31 + (int)r.Transport;
                    h = h * 31 + r.RouteEntityIndex;
                    h = h * 31 + r.RouteEntityVersion;
                    h = h * 31 + (r.LineNumber != null ? StringComparer.Ordinal.GetHashCode(r.LineNumber) : 0);
                    h = h * 31 + (int)StreetSignGlobalVisualKey.PackRgba(r.LineColor);
                    h = h * 31 + (r.OriginDestination != null ? StringComparer.Ordinal.GetHashCode(r.OriginDestination) : 0);
                    h = h * 31 + (r.Passed != null ? StringComparer.Ordinal.GetHashCode(r.Passed) : 0);
                    h = h * 31 + (r.Origin != null ? StringComparer.Ordinal.GetHashCode(r.Origin) : 0);
                    h = h * 31 + (r.Upcoming != null ? StringComparer.Ordinal.GetHashCode(r.Upcoming) : 0);
                    h = h * 31 + r.LegStart;
                    h = h * 31 + (int)r.Status;
                    h = h * 31 + (r.PortraitDest?.GetHashCode() ?? 0);
                    h = h * 31 + (r.PortraitNext?.GetHashCode() ?? 0);
                    h = h * 31 + (r.PortraitStatus?.GetHashCode() ?? 0);
                    h = h * 31 + (r.PortraitWait?.GetHashCode() ?? 0);
                    h = h * 31 + (r.StatusText != null ? StringComparer.Ordinal.GetHashCode(r.StatusText) : 0);
                }
                return h;
            }
        }

        /// <summary>
        /// QA165: Deterministic tie-breaker when multiple identical ready donors exist for the same key.
        /// Prefers a donor inside motionRange (65m) that is furthest from the camera so it stays well
        /// inside screen-content distance while avoiding the closest-first priority-bake front and
        /// eliminating frame-to-frame donor churn as the bake cursor rotates.
        /// </summary>
        public static bool IsPreferredFarShareDonor(
            float candidateDistanceSq,
            float existingDistanceSq,
            float motionRangeMeters)
        {
            float motionRangeSq = motionRangeMeters * motionRangeMeters;
            bool candInNearZone = candidateDistanceSq <= motionRangeSq;
            bool existInNearZone = existingDistanceSq <= motionRangeSq;
            if (candInNearZone != existInNearZone)
                return candInNearZone;
            return candInNearZone
                ? candidateDistanceSq > existingDistanceSq
                : candidateDistanceSq < existingDistanceSq;
        }

        public static bool AreInfoBoardDisplayRowsEqual(
            IReadOnlyList<DynamicBoard.Rendering.TransitLineDisplayRow> a,
            IReadOnlyList<DynamicBoard.Rendering.TransitLineDisplayRow> b)
        {
            int countA = a != null ? a.Count : 0;
            int countB = b != null ? b.Count : 0;
            if (countA != countB)
                return false;
            for (int i = 0; i < countA; i++)
            {
                var ra = a[i];
                var rb = b[i];
                if (ra.Transport != rb.Transport ||
                    ra.RouteEntityIndex != rb.RouteEntityIndex ||
                    ra.RouteEntityVersion != rb.RouteEntityVersion ||
                    ra.LegStart != rb.LegStart ||
                    ra.Status != rb.Status ||
                    StreetSignGlobalVisualKey.PackRgba(ra.LineColor) != StreetSignGlobalVisualKey.PackRgba(rb.LineColor) ||
                    !string.Equals(ra.LineNumber ?? string.Empty, rb.LineNumber ?? string.Empty, StringComparison.Ordinal) ||
                    !string.Equals(ra.OriginDestination ?? string.Empty, rb.OriginDestination ?? string.Empty, StringComparison.Ordinal) ||
                    !string.Equals(ra.Passed ?? string.Empty, rb.Passed ?? string.Empty, StringComparison.Ordinal) ||
                    !string.Equals(ra.Origin ?? string.Empty, rb.Origin ?? string.Empty, StringComparison.Ordinal) ||
                    !string.Equals(ra.Upcoming ?? string.Empty, rb.Upcoming ?? string.Empty, StringComparison.Ordinal) ||
                    ra.PortraitDest != rb.PortraitDest ||
                    ra.PortraitNext != rb.PortraitNext ||
                    ra.PortraitStatus != rb.PortraitStatus ||
                    ra.PortraitWait != rb.PortraitWait ||
                    !string.Equals(ra.StatusText ?? string.Empty, rb.StatusText ?? string.Empty, StringComparison.Ordinal))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// QA165: Validates whether a far (>65m) InfoBoard that already displayed a newer validated
        /// donor texture may briefly keep borrowing that exact previous donor when no same-frame exact
        /// donor is available (e.g., when a hub occupancy change temporarily pulls donor/recipient out
        /// of exact-match eligibility), preventing visual flash-back to the recipient's older stale bake.
        /// Rejects immediately if donor was evicted/destroyed/re-baked/edited/selected or if either
        /// board's static visual configuration, page, asset generation, or shareability changed.
        /// </summary>
        public static bool CanReuseValidatedPreviousFarDonor(
            in FarShareFallbackRecord record,
            SignMode recipientMode,
            float recipientDistanceSq,
            float motionRangeMeters,
            bool recipientReady,
            uint recipientBakedRevision,
            uint recipientContentRevision,
            bool recipientAssetGenerationMatches,
            bool recipientHasDirty,
            bool recipientSelectedOrHighlighted,
            bool recipientPageFlipDue,
            int recipientPageCount,
            in SignStyleData recipientStyle,
            int recipientCachedAdCount,
            in InfoBoardScreenShareKey recipientStaticKey,
            bool donorAliveAndVisibleThisFrame,
            Entity donorEntity,
            SignMode donorMode,
            bool donorReady,
            uint donorBakedRevision,
            int donorMaterialVersion,
            int donorAssetGeneration,
            bool donorAssetGenerationMatches,
            bool donorHasDirty,
            bool donorSelectedOrHighlighted,
            bool donorPageFlipDue,
            int donorPageCount,
            in SignStyleData donorStyle,
            int donorCachedAdCount,
            in InfoBoardScreenShareKey donorStaticKey)
        {
            if (!record.Valid || record.DonorEntity == Entity.Null || record.DonorMaterialVersion <= 0)
                return false;

            float motionRangeSq = motionRangeMeters * motionRangeMeters;
            if (recipientMode != SignMode.TransitInfoBoard ||
                recipientDistanceSq <= motionRangeSq ||
                !recipientReady ||
                recipientBakedRevision != record.RecipientBakedRevisionAtMatch ||
                recipientBakedRevision == recipientContentRevision ||
                !recipientAssetGenerationMatches ||
                recipientHasDirty ||
                recipientSelectedOrHighlighted ||
                recipientPageFlipDue ||
                recipientPageCount <= 0 ||
                !IsInfoBoardStyleShareable(in recipientStyle, recipientCachedAdCount) ||
                !recipientStaticKey.HasSameStaticVisualConfig(in record.MatchedKey))
            {
                return false;
            }

            if (!donorAliveAndVisibleThisFrame ||
                !donorEntity.Equals(record.DonorEntity) ||
                donorMode != SignMode.TransitInfoBoard ||
                !donorReady ||
                donorBakedRevision != record.DonorBakedRevision ||
                donorMaterialVersion != record.DonorMaterialVersion ||
                donorAssetGeneration != record.DonorAssetGeneration ||
                !donorAssetGenerationMatches ||
                donorHasDirty ||
                donorSelectedOrHighlighted ||
                donorPageFlipDue ||
                donorPageCount <= 0 ||
                !IsInfoBoardStyleShareable(in donorStyle, donorCachedAdCount) ||
                !donorStaticKey.HasSameStaticVisualConfig(in record.MatchedKey))
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Decides whether a single street fingerpost arm slot must re-bake both face textures.
        /// Only skips baking during an ordinary periodic refresh (!forceFullBake, matching global style,
        /// valid cached slot within previousBakedCount, complete right/left textures &amp; materials, and
        /// equal per-slot visual key). Direction/yaw is synced separately and excluded from visual equality.
        /// </summary>
        public static bool ShouldRebakeStreetArmSlot(
            bool forceFullBake,
            bool globalStyleMatches,
            int slotIndex,
            int previousBakedCount,
            bool slotCacheValid,
            bool slotAssetsComplete,
            in StreetArmSlotVisualKey cachedKey,
            in StreetArmSlotVisualKey desiredKey)
        {
            if (forceFullBake || !globalStyleMatches)
                return true;
            if (slotIndex < 0 || slotIndex >= previousBakedCount)
                return true;
            if (!slotCacheValid || !slotAssetsComplete)
                return true;
            return !cachedKey.Equals(desiredKey);
        }

        /// <summary>
        /// Validated appearance settings shared across UI protocol, presets, ECS serialization, and 3D mesh caching.
        /// </summary>
        public struct SignAppearanceData
        {
            public StreetArmShape StreetShape;
            public PanelShape PanelShape;
            public bool ShowFrame;
            public StandStyle StandStyle;
        }

        /// <summary>
        /// Normalized cache key for InfoBoard 3D meshes so irrelevant style fields never fragment the mesh cache:
        /// - WallMounted / Suspended: keyed by (Size, Mount, PanelShape, ShowFrame), StandStyle normalized to Lightbox.
        /// - Freestanding / Totem: keyed by (Size, Freestanding, StandStyle), PanelShape normalized to Rectangle & ShowFrame = true.
        /// </summary>
        public readonly struct BoardMeshKey : IEquatable<BoardMeshKey>
        {
            public readonly BoardSize Size;
            public readonly MountType Mount;
            public readonly PanelShape PanelShape;
            public readonly bool ShowFrame;
            public readonly StandStyle StandStyle;

            public BoardMeshKey(BoardSize size, MountType mount, PanelShape panelShape, bool showFrame, StandStyle standStyle)
            {
                Size = size;
                Mount = mount;
                PanelShape = panelShape;
                ShowFrame = showFrame;
                StandStyle = standStyle;
            }

            public bool Equals(BoardMeshKey other)
            {
                return Size == other.Size &&
                       Mount == other.Mount &&
                       PanelShape == other.PanelShape &&
                       ShowFrame == other.ShowFrame &&
                       StandStyle == other.StandStyle;
            }

            public override bool Equals(object obj) => obj is BoardMeshKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = (int)Size;
                    h = (h * 397) ^ (int)Mount;
                    h = (h * 397) ^ (int)PanelShape;
                    h = (h * 397) ^ (ShowFrame ? 1 : 0);
                    h = (h * 397) ^ (int)StandStyle;
                    return h;
                }
            }
        }

        public static StreetArmShape NormalizeStreetArmShape(int raw)
        {
            if (raw < 0) return StreetArmShape.Straight;
            if (raw > 2) return StreetArmShape.RoundedTip;
            return (StreetArmShape)raw;
        }

        public static PanelShape NormalizePanelShape(int raw)
        {
            if (raw <= 0) return PanelShape.Rectangle;
            return PanelShape.RoundedRectangle;
        }

        public static StandStyle NormalizeStandStyle(int raw)
        {
            if (raw <= 0) return StandStyle.Lightbox;
            return StandStyle.UltraSlim;
        }

        public static SignAppearanceData NormalizeAppearance(int streetShape, int panelShape, bool showFrame, int standStyle)
        {
            return new SignAppearanceData
            {
                StreetShape = NormalizeStreetArmShape(streetShape),
                PanelShape = NormalizePanelShape(panelShape),
                ShowFrame = showFrame,
                StandStyle = NormalizeStandStyle(standStyle)
            };
        }

        public static SignAppearanceData ExtractNormalizedAppearance(SignStyleData style)
        {
            return NormalizeAppearance(
                (int)style.StreetArmShape,
                (int)style.PanelShape,
                style.ShowFrame != 0,
                (int)style.StandStyle);
        }

        public static SignStyleData ApplyAppearanceToStyle(SignStyleData style, int streetShape, int panelShape, bool showFrame, int standStyle)
        {
            SignAppearanceData norm = NormalizeAppearance(streetShape, panelShape, showFrame, standStyle);
            style.StreetArmShape = norm.StreetShape;
            style.PanelShape = norm.PanelShape;
            style.ShowFrame = norm.ShowFrame ? (byte)1 : (byte)0;
            style.StandStyle = norm.StandStyle;
            return style;
        }

        public static string BuildAppearanceJson(SignStyleData style)
        {
            SignAppearanceData a = ExtractNormalizedAppearance(style);
            return $"{{\"streetShape\":{(int)a.StreetShape},\"panelShape\":{(int)a.PanelShape},\"showFrame\":{(a.ShowFrame ? "true" : "false")},\"standStyle\":{(int)a.StandStyle}}}";
        }

        public static BoardMeshKey CreateBoardMeshKey(
            BoardSize size,
            MountType requestedMount,
            PanelShape panelShape,
            bool showFrame,
            StandStyle standStyle)
        {
            MountType normMount = NormalizeMountForSize(size, requestedMount);
            if (normMount == MountType.WallMounted || normMount == MountType.Suspended)
            {
                return new BoardMeshKey(
                    size,
                    normMount,
                    NormalizePanelShape((int)panelShape),
                    showFrame,
                    StandStyle.Lightbox);
            }

            // Freestanding & Totem: only StandStyle (0=Lightbox, 1=UltraSlim) applies
            return new BoardMeshKey(
                size,
                MountType.Freestanding,
                PanelShape.Rectangle,
                showFrame: true,
                NormalizeStandStyle((int)standStyle));
        }

        public static bool UsesRoundedPanelCorners(BoardSize size, MountType mount, PanelShape panelShape)
        {
            MountType normMount = NormalizeMountForSize(size, mount);
            return (normMount == MountType.WallMounted || normMount == MountType.Suspended) &&
                   NormalizePanelShape((int)panelShape) == PanelShape.RoundedRectangle;
        }

        /// <summary>
        /// DBQA44: Returns true for all world-unload / world-replace deserialization purposes where old-world
        /// custom DynamicBoard entities must be destroyed before SerializerSystem/ReadSystem loads the next world.
        /// Strictly returns false for SaveGame/SaveMap so saving can never touch live entities.
        /// </summary>
        public static bool ShouldClearDynamicBoardEntitiesOnDeserialize(Purpose purpose)
        {
            switch (purpose)
            {
                case Purpose.NewGame:
                case Purpose.LoadGame:
                case Purpose.NewMap:
                case Purpose.LoadMap:
                case Purpose.Cleanup:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// QA46: Composites a source pixel over an opaque background color and always returns an opaque (a=255) pixel.
        /// Prevents stale reused-buffer color bleed on transparent or anti-aliased rounded PNG corners.
        /// </summary>
        public static Color32 CompositeOpaqueOver(Color32 src, Color32 bg)
        {
            byte a = src.a;
            if (a == 255)
                return src;
            if (a == 0)
                return new Color32(bg.r, bg.g, bg.b, 255);

            int inv = 255 - a;
            return new Color32(
                (byte)((src.r * a + bg.r * inv) / 255),
                (byte)((src.g * a + bg.g * inv) / 255),
                (byte)((src.b * a + bg.b * inv) / 255),
                255);
        }

        /// <summary>
        /// QA46: Unconditionally overwrites every pixel in the working buffer with an opaque background color.
        /// </summary>
        public static void FillSolidOpaque(Color32[] dst, Color32 bg)
        {
            if (dst == null)
                throw new ArgumentNullException(nameof(dst));

            FillOpaqueRange(dst, 0, dst.Length, bg);
        }

        internal static void FillOpaqueRange(Color32[] dst, int offset, int count, Color32 color)
        {
            // A small seed keeps tiny fills cheap. Copy only initialized pixels, including the tail.
            color.a = 255;
            int filled = Math.Min(count, 64);
            for (int i = 0; i < filled; i++) dst[offset + i] = color;
            while (filled < count)
            {
                int copy = Math.Min(filled, count - filled);
                Array.Copy(dst, offset, dst, offset + filled, copy);
                filled += copy;
            }
        }

        /// <summary>
        /// QA46: Nearest-neighbor cover/stretch/contain PNG background blit that unconditionally overwrites every pixel
        /// in [0 .. dstW * dstH - 1] and alpha-composites semi-transparent/transparent pixels onto opaque bg.
        /// </summary>
        public static void BlitPngBackgroundPixels(
            Color32[] dst,
            int dstW,
            int dstH,
            Color32[] srcPixels,
            int srcW,
            int srcH,
            PngFitMode fitMode,
            Color32 bg)
        {
            if (dst == null)
                throw new ArgumentNullException(nameof(dst));
            if (dstW <= 0)
                throw new ArgumentOutOfRangeException(nameof(dstW));
            if (dstH <= 0)
                throw new ArgumentOutOfRangeException(nameof(dstH));
            if (dst.Length != checked(dstW * dstH))
                throw new ArgumentException("Destination pixel buffer length must match dstW * dstH.", nameof(dst));

            Color32 opaqueBg = new Color32(bg.r, bg.g, bg.b, 255);
            if (srcPixels == null || srcW <= 0 || srcH <= 0 || srcPixels.Length < checked(srcW * srcH))
            {
                FillSolidOpaque(dst, opaqueBg);
                return;
            }

            float srcAspect = (float)srcW / srcH;
            float dstAspect = (float)dstW / dstH;

            float uMin = 0f, uMax = 1f, vMin = 0f, vMax = 1f;
            if (fitMode == PngFitMode.Cover)
            {
                if (srcAspect > dstAspect)
                {
                    float keep = dstAspect / srcAspect;
                    uMin = (1f - keep) * 0.5f;
                    uMax = 1f - uMin;
                }
                else
                {
                    float keep = srcAspect / dstAspect;
                    vMin = (1f - keep) * 0.5f;
                    vMax = 1f - vMin;
                }
            }

            int drawW=dstW, drawH=dstH, offsetX=0, offsetY=0;
            if (fitMode == PngFitMode.Contain)
            {
                if (srcAspect > dstAspect)
                    drawH = Math.Max(1, (int)(((long)dstW * srcH + srcW / 2) / srcW));
                else
                    drawW = Math.Max(1, (int)(((long)dstH * srcW + srcH / 2) / srcH));
                offsetX=(dstW-drawW)/2;
                offsetY=(dstH-drawH)/2;
                if(drawW!=dstW || drawH!=dstH) FillSolidOpaque(dst,opaqueBg);
            }
            for (int y = 0; y < drawH; y++)
            {
                float tv = Mathf.Lerp(vMin, vMax, (y + 0.5f) / drawH);
                int sy = Mathf.Clamp((int)(tv * srcH), 0, srcH - 1);
                int srcRow = sy * srcW;
                int dstRow = (offsetY + y) * dstW + offsetX;

                for (int x = 0; x < drawW; x++)
                {
                    float tu = Mathf.Lerp(uMin, uMax, (x + 0.5f) / drawW);
                    int sx = Mathf.Clamp((int)(tu * srcW), 0, srcW - 1);
                    dst[dstRow + x] = CompositeOpaqueOver(srcPixels[srcRow + sx], opaqueBg);
                }
            }
        }

        /// <summary>
        /// QA56: Bit-exact full-canvas opaque overlay blend equivalent to FillRect(0, 0, w, h, (bg.r, bg.g, bg.b, oa)),
        /// using 256-entry channel LUTs to eliminate 3x per-pixel integer divisions across 524K pixels.
        /// </summary>
        public static void ApplyOpaqueOverlay(Color32[] pixels, Color32 bg, byte overlayAlpha, byte[] lutR, byte[] lutG, byte[] lutB)
        {
            if (pixels == null || overlayAlpha == 0)
                return;

            if (overlayAlpha == 255)
            {
                FillSolidOpaque(pixels, bg);
                return;
            }

            if (lutR == null || lutR.Length < 256) lutR = new byte[256];
            if (lutG == null || lutG.Length < 256) lutG = new byte[256];
            if (lutB == null || lutB.Length < 256) lutB = new byte[256];

            int a = overlayAlpha;
            int inv = 255 - a;
            int br = bg.r * a;
            int bgc = bg.g * a;
            int bb = bg.b * a;

            for (int v = 0; v < 256; v++)
            {
                int vi = v * inv;
                lutR[v] = (byte)((br + vi) / 255);
                lutG[v] = (byte)((bgc + vi) / 255);
                lutB[v] = (byte)((bb + vi) / 255);
            }

            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 p = pixels[i];
                pixels[i] = new Color32(lutR[p.r], lutG[p.g], lutB[p.b], 255);
            }
        }
    }

    /// <summary>
    /// QA56: Main-thread bounded LRU cache of pre-composited PNG backgrounds keyed by
    /// (PNG object identity, target width, target height, fit mode, opaque background RGB).
    /// Eliminates redundant 524K-pixel nearest-neighbor scaling + alpha compositing when many boards
    /// share the same PNG background, while strictly bounding cache memory and preserving bit-exact pixels.
    /// </summary>
    public sealed class PngBackgroundPixelCache
    {
        public const int kDefaultMaxEntries = 8;
        public const long kDefaultMaxBytes = 16L * 1024 * 1024; // 16 MB cap (~8 full 1024x512 canvases)

        private struct Entry
        {
            public object SourceToken;
            public int DstW;
            public int DstH;
            public PngFitMode FitMode;
            public byte BgR;
            public byte BgG;
            public byte BgB;
            public Color32[] Pixels;
            public long LastUsedStamp;
        }

        private readonly int m_MaxEntries;
        private readonly long m_MaxBytes;
        private readonly List<Entry> m_Entries;
        private long m_TotalBytes;
        private long m_UseStamp;

        public PngBackgroundPixelCache(int maxEntries = kDefaultMaxEntries, long maxBytes = kDefaultMaxBytes)
        {
            m_MaxEntries = Math.Max(1, maxEntries);
            m_MaxBytes = Math.Max(4L, maxBytes);
            m_Entries = new List<Entry>(m_MaxEntries);
        }

        public int MaxEntries => m_MaxEntries;
        public long MaxBytes => m_MaxBytes;
        public int CachedEntryCount => m_Entries.Count;
        public long TotalCachedBytes => m_TotalBytes;
        public long HitCount { get; private set; }
        public long MissCount { get; private set; }

        public bool CopyOrBlit(
            Color32[] dst,
            int dstW,
            int dstH,
            object sourceToken,
            Color32[] srcPixels,
            int srcW,
            int srcH,
            PngFitMode fitMode,
            Color32 bg)
        {
            if (dst == null)
                throw new ArgumentNullException(nameof(dst));
            if (dstW <= 0)
                throw new ArgumentOutOfRangeException(nameof(dstW));
            if (dstH <= 0)
                throw new ArgumentOutOfRangeException(nameof(dstH));

            int pixelCount = checked(dstW * dstH);
            if (dst.Length != pixelCount)
                throw new ArgumentException("Destination pixel buffer length must match dstW * dstH.", nameof(dst));

            Color32 opaqueBg = new Color32(bg.r, bg.g, bg.b, 255);
            if (sourceToken == null || srcPixels == null || srcW <= 0 || srcH <= 0 || srcPixels.Length < checked(srcW * srcH))
            {
                SignLogicHelpers.FillSolidOpaque(dst, opaqueBg);
                return false;
            }

            m_UseStamp++;

            for (int i = 0; i < m_Entries.Count; i++)
            {
                Entry e = m_Entries[i];
                if (ReferenceEquals(e.SourceToken, sourceToken) &&
                    e.DstW == dstW &&
                    e.DstH == dstH &&
                    e.FitMode == fitMode &&
                    e.BgR == opaqueBg.r &&
                    e.BgG == opaqueBg.g &&
                    e.BgB == opaqueBg.b &&
                    e.Pixels != null &&
                    e.Pixels.Length == pixelCount)
                {
                    e.LastUsedStamp = m_UseStamp;
                    m_Entries[i] = e;
                    HitCount++;
                    Array.Copy(e.Pixels, 0, dst, 0, pixelCount);
                    return true;
                }
            }

            MissCount++;
            long entryBytes = pixelCount * 4L;
            if (entryBytes > m_MaxBytes)
            {
                // Single canvas exceeds configured byte cap -> blit directly without caching
                SignLogicHelpers.BlitPngBackgroundPixels(dst, dstW, dstH, srcPixels, srcW, srcH, fitMode, opaqueBg);
                return false;
            }

            Color32[] reusableBuffer = null;
            while (m_Entries.Count >= m_MaxEntries || m_TotalBytes + entryBytes > m_MaxBytes)
            {
                if (m_Entries.Count == 0)
                    break;

                int lruIndex = 0;
                long oldestStamp = m_Entries[0].LastUsedStamp;
                for (int i = 1; i < m_Entries.Count; i++)
                {
                    if (m_Entries[i].LastUsedStamp < oldestStamp)
                    {
                        oldestStamp = m_Entries[i].LastUsedStamp;
                        lruIndex = i;
                    }
                }

                Entry evicted = m_Entries[lruIndex];
                if (evicted.Pixels != null)
                {
                    m_TotalBytes -= evicted.Pixels.Length * 4L;
                    if (reusableBuffer == null && evicted.Pixels.Length == pixelCount)
                        reusableBuffer = evicted.Pixels;
                }
                m_Entries.RemoveAt(lruIndex);
            }

            Color32[] cachedPixels = reusableBuffer ?? new Color32[pixelCount];
            SignLogicHelpers.BlitPngBackgroundPixels(cachedPixels, dstW, dstH, srcPixels, srcW, srcH, fitMode, opaqueBg);

            m_Entries.Add(new Entry
            {
                SourceToken = sourceToken,
                DstW = dstW,
                DstH = dstH,
                FitMode = fitMode,
                BgR = opaqueBg.r,
                BgG = opaqueBg.g,
                BgB = opaqueBg.b,
                Pixels = cachedPixels,
                LastUsedStamp = m_UseStamp
            });
            m_TotalBytes += entryBytes;

            Array.Copy(cachedPixels, 0, dst, 0, pixelCount);
            return false;
        }

        public void Clear()
        {
            m_Entries.Clear();
            m_TotalBytes = 0;
            m_UseStamp = 0;
        }
    }

    /// <summary>
    /// QA46: Main-thread bounded exact-dimension Color32[] working buffer pool for DynamicTextureBaker.
    /// Eliminates per-bake LOH allocations (614 KB - 2.0 MB each) while guaranteeing exact width*height
    /// array lengths for Texture2D.SetPixels32 and bounded memory via LRU eviction.
    /// </summary>
    public sealed class PixelWorkBufferPool
    {
        public const int kDefaultMaxEntries = 8;

        private struct Entry
        {
            public int Width;
            public int Height;
            public Color32[] Buffer;
            public long LastUsedStamp;
        }

        private readonly int m_MaxEntries;
        private readonly List<Entry> m_Entries;
        private long m_UseStamp;

        public PixelWorkBufferPool(int maxEntries = kDefaultMaxEntries)
        {
            m_MaxEntries = Math.Max(1, maxEntries);
            m_Entries = new List<Entry>(m_MaxEntries);
        }

        public int MaxEntries => m_MaxEntries;
        public int CachedEntryCount => m_Entries.Count;

        public Color32[] Acquire(int width, int height)
        {
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));

            int pixelCount = checked(width * height);
            m_UseStamp++;

            for (int i = 0; i < m_Entries.Count; i++)
            {
                Entry e = m_Entries[i];
                if (e.Width == width && e.Height == height && e.Buffer != null && e.Buffer.Length == pixelCount)
                {
                    e.LastUsedStamp = m_UseStamp;
                    m_Entries[i] = e;
                    return e.Buffer;
                }
            }

            var created = new Color32[pixelCount];
            var newEntry = new Entry
            {
                Width = width,
                Height = height,
                Buffer = created,
                LastUsedStamp = m_UseStamp
            };

            if (m_Entries.Count < m_MaxEntries)
            {
                m_Entries.Add(newEntry);
            }
            else
            {
                int lruIndex = 0;
                long oldestStamp = m_Entries[0].LastUsedStamp;
                for (int i = 1; i < m_Entries.Count; i++)
                {
                    if (m_Entries[i].LastUsedStamp < oldestStamp)
                    {
                        oldestStamp = m_Entries[i].LastUsedStamp;
                        lruIndex = i;
                    }
                }
                m_Entries[lruIndex] = newEntry;
            }

            return created;
        }

        public void Clear()
        {
            m_Entries.Clear();
            m_UseStamp = 0;
        }
    }
}
