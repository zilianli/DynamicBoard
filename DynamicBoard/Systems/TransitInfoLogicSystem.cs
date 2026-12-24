using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Colossal.Serialization.Entities;
using DynamicBoard.Components;
using DynamicBoard.Core;
using DynamicBoard.Rendering;
using Game;
using Game.Buildings;
using Game.Common;
using Game.Objects;
using Game.Pathfind;
using Game.Prefabs;
using Game.Rendering;
using Game.Routes;
using Game.UI;
using Game.Vehicles;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace DynamicBoard.Systems
{
    public struct TransitTargetItemInfo
    {
        public Entity Entity;
        public int OriginalFilterIndex;
        public string Name;
        public string KindLabel;
        public string DistanceText;
        public int RouteCount;
        public bool IsBound;
        public bool NoMatchingPlatform;
    }

    public sealed class ResolvedInfoBoardState
    {
        public bool HasBoundStop;
        public bool IsAutoMode;
        public string EmptyPrompt => SignLogicHelpers.EmptyBoardPrompt(IsAutoMode, BoundTargets.Count > 0, HasBoundStop);
        public string StationName;
        public int CandidateSnapshotVersion;
        public float LastCandidatesRefreshTime;
        public readonly List<Entity> CandidateStops = new List<Entity>();
        public readonly List<TransitTargetItemInfo> BoundTargets = new List<TransitTargetItemInfo>();
        public readonly List<TransitTargetItemInfo> NearbyCandidates = new List<TransitTargetItemInfo>();
        public readonly List<TransitLineDisplayRow> Rows = new List<TransitLineDisplayRow>();
        internal readonly List<BoardingRowProof> BoardingProofs = new List<BoardingRowProof>(2);
        internal readonly BoardStopOccupancyTracker Occupancy = new BoardStopOccupancyTracker();
        internal bool HasPendingOccupancyChange;
        internal float? PendingOccupancyDeadline;
        internal bool NeedsLiveBoardingRefresh;
    }

    /// <summary>
    /// Binds Transit Info Boards to manually selected Bus/Tram/Train/Subway stations or stops,
    /// with optional auto-radius mode decoupled from manual bindings (DB-03, DB-04, DB-06, DB-07, DB-08, DB-18).
    /// </summary>
    public partial class TransitInfoLogicSystem : GameSystemBase
    {
        private EntityQuery m_InfoBoardQuery;
        private EntityQuery m_DirtyInfoBoardQuery;
        private EntityQuery m_TransportStopQuery;
        private EntityQuery m_TransportStationQuery;
        private NameSystem m_NameSystem;
        private CameraUpdateSystem m_CameraUpdateSystem;

        private readonly Dictionary<Entity, ResolvedInfoBoardState> m_BoardCache
            = new Dictionary<Entity, ResolvedInfoBoardState>();
        private readonly Dictionary<Entity, int> m_ContentHashes = new Dictionary<Entity, int>();
        private readonly Dictionary<Entity, float> m_NextRefreshTime = new Dictionary<Entity, float>();

        private readonly Dictionary<(Entity waypoint, Entity route), bool> m_WasBoarding
            = new Dictionary<(Entity, Entity), bool>();
        private readonly Dictionary<(Entity waypoint, Entity route), float> m_DepartedUntilTime
            = new Dictionary<(Entity, Entity), float>();

        private readonly List<(Entity waypoint, Entity route)> m_StaleKeyScratch = new List<(Entity, Entity)>();
        private readonly List<Entity> m_DeadEntityScratch = new List<Entity>();
        private readonly List<VehicleStatusSample> m_VehicleSampleScratch = new List<VehicleStatusSample>(16);
        private readonly List<SignLogicHelpers.SignScheduleCandidate> m_ScheduleScratch = new List<SignLogicHelpers.SignScheduleCandidate>(128);
        private readonly List<SignLogicHelpers.SignScheduleCandidate> m_ColdScratch = new List<SignLogicHelpers.SignScheduleCandidate>(32);
        private readonly List<SignLogicHelpers.SignScheduleCandidate> m_DueScratch = new List<SignLogicHelpers.SignScheduleCandidate>(64);
        private readonly List<int> m_SelectedIndicesScratch = new List<int>(16);
        private readonly List<Entity> m_ActiveStopsScratch = new List<Entity>(16);
        private readonly List<Entity> m_ExpandedStopsScratch = new List<Entity>(16);
        private readonly HashSet<Entity> m_BoundSetScratch = new HashSet<Entity>();
        private readonly Dictionary<(Entity route, string dest, int leg), TransitLineDisplayRow> m_MergedRouteScratch
            = new Dictionary<(Entity route, string dest, int leg), TransitLineDisplayRow>();
        private readonly HashSet<(Entity stop, Entity wp)> m_SeenWaypointScratch = new HashSet<(Entity stop, Entity wp)>();
        // QA59: Preallocated scratch buffers to eliminate per-refresh/per-waypoint managed collection allocations in close-up steady state
        private readonly List<Entity> m_ChainEntitiesScratch = new List<Entity>(8);
        private readonly List<SignLogicHelpers.TransitPickChainNode> m_ChainNodesScratch = new List<SignLogicHelpers.TransitPickChainNode>(8);
        private readonly HashSet<Entity> m_ChainVisitedScratch = new HashSet<Entity>();
        private readonly List<Entity> m_ChainTempStopsScratch = new List<Entity>(8);
        private readonly List<Entity> m_PickStationStopsScratch = new List<Entity>(8);
        private readonly WaypointNameBatch m_WaypointNames = new WaypointNameBatch();
        private readonly VehicleStatusBatch m_VehicleStatuses = new VehicleStatusBatch();
        private readonly EntityNameBatch m_EntityNames = new EntityNameBatch();
        private readonly Dictionary<Entity, Entity> m_FrameStopOccupancyScratch = new Dictionary<Entity, Entity>(32);
        private readonly Dictionary<BoardingRowProof, bool> m_FrameLiveBoardingScratch = new Dictionary<BoardingRowProof, bool>(8);
        private readonly List<string> m_StopNamesScratch = new List<string>(16);
        private readonly List<int> m_StopIdsScratch = new List<int>(16);
        private readonly Dictionary<Entity, int> m_TargetStopsScratch = new Dictionary<Entity, int>(16);
        private readonly List<(string name, Entity entity)> m_NamedPlatformScratch = new List<(string, Entity)>(16);
        private readonly HashSet<Entity> m_UniqueRoutesScratch = new HashSet<Entity>();

        private static readonly Comparison<TransitLineDisplayRow> s_RowComparison = CompareDisplayRows;
        private static readonly string[] s_StationKindLabels =
        {
            "交通站", "公交站", "电车站", "电车/公交站",
            "地铁站", "地铁/公交站", "地铁/电车站", "地铁/电车/公交站",
            "火车站", "火车/公交站", "火车/电车站", "火车/电车/公交站",
            "火车/地铁站", "火车/地铁/公交站", "火车/地铁/电车站", "火车/地铁/电车/公交站"
        };
        private static readonly string[] s_StationKindLabelsEn =
        {
            "Transit station", "Bus station", "Tram station", "Tram / bus station",
            "Metro station", "Metro / bus station", "Metro / tram station", "Metro / tram / bus station",
            "Train station", "Train / bus station", "Train / tram station", "Train / tram / bus station",
            "Train / metro station", "Train / metro / bus station", "Train / metro / tram station", "Train / metro / tram / bus station"
        };

        private Entity m_SelectedBoardEntity = Entity.Null;
        private float m_NextHistoryPruneTime;
        private const float kUpdateIntervalSeconds = 0.75f;
        private const int kMaxVisibleRefreshesPerFrame = 8;
        private const float kCandidatesRefreshInterval = 1.5f;
        private const float kHistoryPruneInterval = 15.0f;
        private const float kDepartedDisplayDuration = 12.0f;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_NameSystem = World.GetOrCreateSystemManaged<NameSystem>();
            m_CameraUpdateSystem = World.GetOrCreateSystemManaged<CameraUpdateSystem>();

            m_InfoBoardQuery = GetEntityQuery(
                ComponentType.ReadWrite<DynamicSignData>(),
                ComponentType.ReadOnly<Game.Objects.Transform>(),
                ComponentType.ReadWrite<InfoBoardBinding>(),
                ComponentType.Exclude<Deleted>());

            m_DirtyInfoBoardQuery = GetEntityQuery(
                ComponentType.ReadOnly<DynamicSignData>(),
                ComponentType.ReadOnly<InfoBoardBinding>(),
                ComponentType.ReadOnly<SignLogicDirtyTag>(),
                ComponentType.Exclude<Deleted>());

            m_TransportStopQuery = GetEntityQuery(
                ComponentType.ReadOnly<Game.Routes.TransportStop>(),
                ComponentType.ReadOnly<Game.Objects.Transform>(),
                ComponentType.ReadOnly<PrefabRef>(),
                ComponentType.Exclude<Deleted>());

            m_TransportStationQuery = GetEntityQuery(
                ComponentType.ReadOnly<Game.Buildings.TransportStation>(),
                ComponentType.ReadOnly<Game.Objects.Transform>(),
                ComponentType.Exclude<Deleted>());
        }

        protected override void OnDestroy()
        {
            ClearAllCaches();
            base.OnDestroy();
        }

        protected override void OnGameLoadingComplete(Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            ClearAllCaches();
        }

        public void ClearAllCaches()
        {
            m_BoardCache.Clear();
            m_ContentHashes.Clear();
            m_NextRefreshTime.Clear();
            m_WasBoarding.Clear();
            m_DepartedUntilTime.Clear();
            m_ScheduleScratch.Clear();
            m_ColdScratch.Clear();
            m_DueScratch.Clear();
            m_SelectedIndicesScratch.Clear();
            m_DeadEntityScratch.Clear();
            m_StaleKeyScratch.Clear();
            m_ChainEntitiesScratch.Clear();
            m_ChainNodesScratch.Clear();
            m_ChainVisitedScratch.Clear();
            m_ChainTempStopsScratch.Clear();
            m_PickStationStopsScratch.Clear();
            ClearRefreshBatch();
            m_FrameStopOccupancyScratch.Clear();
            m_FrameLiveBoardingScratch.Clear();
            m_StopNamesScratch.Clear();
            m_StopIdsScratch.Clear();
            m_TargetStopsScratch.Clear();
            m_NamedPlatformScratch.Clear();
            m_UniqueRoutesScratch.Clear();
            m_SelectedBoardEntity = Entity.Null;
            m_NextHistoryPruneTime = 0f;
        }

        /// <summary>
        /// DB-04: Tracks which Info Board is currently inspected in UI so nearby candidate scanning
        /// runs ONLY for the inspected board instead of scanning city-wide stops for all 200+ boards!
        /// </summary>
        public void SetSelectedBoard(Entity boardEntity)
        {
            if (m_SelectedBoardEntity == boardEntity)
                return;

            m_SelectedBoardEntity = boardEntity;
            if (boardEntity != Entity.Null && EntityManager.Exists(boardEntity) &&
                EntityManager.HasComponent<InfoBoardBinding>(boardEntity))
            {
                if (m_BoardCache.TryGetValue(boardEntity, out ResolvedInfoBoardState st))
                {
                    st.LastCandidatesRefreshTime = -999f;
                }
                ForceRefreshBoard(boardEntity, refreshCandidatesNow: true);
            }
        }

        protected override void OnUpdate()
        {
            if (Game.SceneFlow.GameManager.instance?.isGameLoading == true)
                return;

            float now = UnityEngine.Time.unscaledTime;

            if (now >= m_NextHistoryPruneTime)
            {
                m_NextHistoryPruneTime = now + kHistoryPruneInterval;
                PruneStaleStateHistories();
            }

            if (m_InfoBoardQuery.IsEmptyIgnoreFilter)
                return;

            Camera cam = m_CameraUpdateSystem != null ? m_CameraUpdateSystem.activeCamera : Camera.main;
            bool hasCam = cam != null;
            float3 camPos = hasCam ? (float3)cam.transform.position : float3.zero;
            float renderDist = Mod.InstanceSetting != null ? Mod.InstanceSetting.RenderDistance : 240f;
            int screenDist = Mod.InstanceSetting?.ScreenDistance ?? 150;
            // Medium-board range; boards of other sizes carry their own range into the scheduler.
            float activeRange = SignLogicHelpers.GetActiveLogicRangeMeters(SignLogicHelpers.ScreenRangeMeters(renderDist, screenDist));
            var ranges = new SignLogicHelpers.SignRanges(renderDist, screenDist);

            bool anyDirty = !m_DirtyInfoBoardQuery.IsEmptyIgnoreFilter;
            m_ScheduleScratch.Clear();
            m_FrameStopOccupancyScratch.Clear();
            m_FrameLiveBoardingScratch.Clear();
            int uniqueOccupancyReads = 0;

            using (var entities = m_InfoBoardQuery.ToEntityArray(Allocator.Temp))
            using (var transforms = m_InfoBoardQuery.ToComponentDataArray<Game.Objects.Transform>(Allocator.Temp))
            {
                // RT-06: Ultra-fast distance pre-filter skips out-of-range signs (1.5km+) in microseconds,
                // keeping Selected & Dirty signs immediate and amortizing visible signs across frames!
                for (int i = 0; i < entities.Length; i++)
                {
                    Entity boardEntity = entities[i];
                    float distSq = hasCam ? math.distancesq(camPos, transforms[i].m_Position) : float.MaxValue;
                    bool isSelected = boardEntity == m_SelectedBoardEntity;
                    bool isDirty = anyDirty && EntityManager.HasComponent<SignLogicDirtyTag>(boardEntity);

                    float rangeSq = 0f;
                    if (!isSelected && !isDirty)
                    {
                        if (distSq > ranges.MaxLogicSq)
                            continue;
                        // Only boards past the smallest range need their size read.
                        if (distSq > ranges.MinLogicSq)
                        {
                            var size = EntityManager.GetComponentData<DynamicSignData>(boardEntity).Size;
                            rangeSq = ranges.LogicRangeSq(SignMode.TransitInfoBoard, size);
                            if (distSq > rangeSq)
                                continue;
                        }
                    }

                    bool hasCache = m_BoardCache.TryGetValue(boardEntity, out ResolvedInfoBoardState cachedState);
                    float nextTime = m_NextRefreshTime.TryGetValue(boardEntity, out float t) ? t : 0f;

                    // QA157 / QA160 / QA174: Lightweight bounded occupancy change detection on close-range resolved stops
                    // triggers an early refresh through the existing budgeted scheduler for both arrivals and departures,
                    // and honors live-boarding stale flags raised during render-phase verification.
                    bool occupancyChanged = hasCache && !isDirty &&
                        (cachedState.NeedsLiveBoardingRefresh ||
                         HasTrackedStopOccupancyChanged(cachedState, ref uniqueOccupancyReads));
                    if (hasCache)
                        cachedState.HasPendingOccupancyChange = occupancyChanged;
                    float effectiveNextTime = SignLogicHelpers.ComputeEffectiveRefreshTime(nextTime, now, occupancyChanged);
                    if (hasCache)
                        effectiveNextTime = SignLogicHelpers.KeepOccupancyDeadline(
                            effectiveNextTime, occupancyChanged, ref cachedState.PendingOccupancyDeadline);

                    m_ScheduleScratch.Add(new SignLogicHelpers.SignScheduleCandidate
                    {
                        Index = i,
                        DistanceSq = distSq,
                        IsSelected = isSelected,
                        IsDirty = isDirty,
                        HasCache = hasCache,
                        NextRefreshTime = effectiveNextTime,
                        RangeSq = rangeSq
                    });
                }

                if (m_ScheduleScratch.Count == 0)
                    return;

                SignLogicHelpers.SelectSignsForFrameRefresh(
                    m_ScheduleScratch,
                    activeRange,
                    now,
                    kMaxVisibleRefreshesPerFrame,
                    m_SelectedIndicesScratch,
                    m_ColdScratch,
                    m_DueScratch);

                // Only share results within this synchronous set of board refreshes.
                BeginRefreshBatch();
                try
                {
                    for (int k = 0; k < m_SelectedIndicesScratch.Count; k++)
                    {
                        Entity boardEntity = entities[m_SelectedIndicesScratch[k]];
                        var signData = EntityManager.GetComponentData<DynamicSignData>(boardEntity);
                        if (signData.Mode != SignMode.TransitInfoBoard)
                            continue;

                        if (anyDirty && EntityManager.HasComponent<SignLogicDirtyTag>(boardEntity))
                            EntityManager.RemoveComponent<SignLogicDirtyTag>(boardEntity);

                        bool isFirstSchedule = !m_NextRefreshTime.ContainsKey(boardEntity);
                        bool shouldRefreshCandidates = boardEntity == m_SelectedBoardEntity;
                        RefreshInfoBoard(boardEntity, ref signData, now, shouldRefreshCandidates);
                        m_NextRefreshTime[boardEntity] = SignLogicHelpers.ComputeNextStaggeredRefreshTime(
                            boardEntity.Index, now, kUpdateIntervalSeconds, isFirstSchedule);
                    }
                }
                finally
                {
                    EndRefreshBatch();
                }
            }
        }

        private Entity ReadStopBoardingVehicleLive(Entity stopEntity)
        {
            if (!IsAliveEntity(stopEntity) || !EntityManager.HasComponent<Game.Routes.BoardingVehicle>(stopEntity))
                return Entity.Null;
            return EntityManager.GetComponentData<Game.Routes.BoardingVehicle>(stopEntity).m_Vehicle;
        }

        private bool HasTrackedStopOccupancyChanged(ResolvedInfoBoardState state, ref int uniqueReadCount)
        {
            if (state == null || state.Occupancy.Count == 0)
                return false;

            int count = state.Occupancy.Count;
            for (int i = 0; i < count; i++)
            {
                Entity stop = state.Occupancy.GetStop(i);
                if (!m_FrameStopOccupancyScratch.TryGetValue(stop, out Entity currentVehicle))
                {
                    if (uniqueReadCount >= SignLogicHelpers.kMaxUniqueOccupancyStopsPerFrame)
                        return false;
                    uniqueReadCount++;
                    currentVehicle = ReadStopBoardingVehicleLive(stop);
                    m_FrameStopOccupancyScratch[stop] = currentVehicle;
                }

                if (state.Occupancy.HasChanged(i, currentVehicle))
                    return true;
            }

            return false;
        }

        private void BeginRefreshBatch()
        {
            m_WaypointNames.Clear();
            m_VehicleStatuses.Clear();
            m_EntityNames.Begin();
        }

        private void EndRefreshBatch()
        {
            m_WaypointNames.Clear();
            m_VehicleStatuses.Clear();
            m_EntityNames.End();
        }

        private void ClearRefreshBatch()
        {
            m_WaypointNames.Clear();
            m_VehicleStatuses.Clear();
            m_EntityNames.Clear();
        }

        public void ForceRefreshBoard(Entity boardEntity, bool refreshCandidatesNow = true)
        {
            if (!EntityManager.Exists(boardEntity) || !EntityManager.HasComponent<InfoBoardBinding>(boardEntity))
                return;

            if (EntityManager.HasComponent<SignLogicDirtyTag>(boardEntity))
                EntityManager.RemoveComponent<SignLogicDirtyTag>(boardEntity);

            if (refreshCandidatesNow && m_BoardCache.TryGetValue(boardEntity, out ResolvedInfoBoardState st))
                st.LastCandidatesRefreshTime = -999f;

            float now = UnityEngine.Time.unscaledTime;
            var signData = EntityManager.GetComponentData<DynamicSignData>(boardEntity);
            BeginRefreshBatch();
            try
            {
                RefreshInfoBoard(boardEntity, ref signData, now, refreshCandidatesNow);
            }
            finally
            {
                EndRefreshBatch();
            }
            m_NextRefreshTime[boardEntity] = SignLogicHelpers.ComputeNextStaggeredRefreshTime(
                boardEntity.Index, now, kUpdateIntervalSeconds, isFirstSchedule: false);
            if (!EntityManager.HasComponent<SignDirtyTag>(boardEntity))
            {
                EntityManager.AddComponent<SignDirtyTag>(boardEntity);
            }
        }

        public bool TryGetResolvedState(Entity boardEntity, out ResolvedInfoBoardState state)
        {
            return m_BoardCache.TryGetValue(boardEntity, out state);
        }

        public bool HasPendingOccupancyRefresh(Entity boardEntity)
        {
            return m_BoardCache.TryGetValue(boardEntity, out ResolvedInfoBoardState state) &&
                   state.HasPendingOccupancyChange;
        }

        /// <summary>
        /// QA174: Clears per-render-frame cached live boarding verification results (zero-alloc when empty).
        /// </summary>
        public void BeginRenderFrameLiveBoardingChecks()
        {
            if (m_FrameLiveBoardingScratch.Count > 0)
                m_FrameLiveBoardingScratch.Clear();
        }

        /// <summary>
        /// QA174: Requests an early refresh for a board whose pending Boarding row failed live verification,
        /// ensuring it updates promptly to Departed/EnRoute without starving unrelated lines.
        /// </summary>
        public void RequestStaleBoardingRefresh(Entity boardEntity)
        {
            if (m_BoardCache.TryGetValue(boardEntity, out ResolvedInfoBoardState state))
            {
                state.NeedsLiveBoardingRefresh = true;
                state.HasPendingOccupancyChange = true;
            }
        }

        /// <summary>
        /// QA174: Verifies in real time whether a specific (Stop, Waypoint, Route) still has an active
        /// Boarding vehicle matching both the route and direction/stop. Results are cached per render frame
        /// so multiple boards at the same hub incur only one ECS check per (Stop, Waypoint, Route).
        /// </summary>
        public bool IsBoardingProofLive(in BoardingRowProof proof)
        {
            if (m_FrameLiveBoardingScratch.TryGetValue(proof, out bool cached))
                return cached;

            bool live = EvaluateBoardingProofLiveUncached(in proof);
            m_FrameLiveBoardingScratch[proof] = live;
            return live;
        }

        private bool EvaluateBoardingProofLiveUncached(in BoardingRowProof proof)
        {
            Entity stopEntity = proof.StopEntity;
            Entity waypointEntity = proof.WaypointEntity;
            Entity routeEntity = proof.RouteEntity;
            if (!IsAliveEntity(stopEntity) || !IsAliveEntity(routeEntity) ||
                !EntityManager.HasComponent<Game.Objects.Transform>(stopEntity))
            {
                return false;
            }

            float3 stopPos = EntityManager.GetComponentData<Game.Objects.Transform>(stopEntity).m_Position;
            float boardingDist = (proof.Transport == SupportedTransportMask.Train || proof.Transport == SupportedTransportMask.Subway)
                ? 55f : 22f;

            bool hasBoardingComp = EntityManager.HasComponent<Game.Routes.BoardingVehicle>(stopEntity);
            Entity stopVeh = hasBoardingComp
                ? EntityManager.GetComponentData<Game.Routes.BoardingVehicle>(stopEntity).m_Vehicle
                : Entity.Null;
            bool hasLiveOccupant = stopVeh != Entity.Null && IsAliveEntity(stopVeh);

            // O(1) fast path: check BoardingVehicle on the exact stop, verifying both CurrentRoute and Target/Waypoint.
            if (hasLiveOccupant &&
                CheckVehicleLiveBoarding(stopVeh, stopEntity, stopPos, waypointEntity, routeEntity, boardingDist, requireCurrentRouteMatch: true))
            {
                return true;
            }

            // QA175: When the stop has a BoardingVehicle component and m_Vehicle is already empty (Null/dead),
            // do NOT fall back to RouteVehicle — a just-departed vehicle may retain PublicTransportFlags.Boarding
            // for one frame after BoardingVehicle is cleared! Keep fallback ONLY when the stop lacks BoardingVehicle
            // or another live vehicle currently occupies a shared/parallel stop.
            if (!SignLogicHelpers.ShouldFallbackToRouteVehiclesForLiveBoarding(hasBoardingComp, hasLiveOccupant))
                return false;

            // Shared multi-bay stop fallback: check active vehicles belonging to this exact routeEntity.
            if (!EntityManager.HasBuffer<RouteVehicle>(routeEntity))
                return false;

            var vehicles = EntityManager.GetBuffer<RouteVehicle>(routeEntity, isReadOnly: true);
            for (int i = 0; i < vehicles.Length; i++)
            {
                Entity veh = vehicles[i].m_Vehicle;
                if (veh == stopVeh)
                    continue;
                if (CheckVehicleLiveBoarding(veh, stopEntity, stopPos, waypointEntity, routeEntity, boardingDist, requireCurrentRouteMatch: false))
                    return true;
            }

            return false;
        }

        private bool CheckVehicleLiveBoarding(
            Entity veh,
            Entity stopEntity,
            float3 stopPos,
            Entity waypointEntity,
            Entity routeEntity,
            float boardingDist,
            bool requireCurrentRouteMatch)
        {
            if (!IsAliveEntity(veh) ||
                !EntityManager.HasComponent<Game.Vehicles.PublicTransport>(veh) ||
                !EntityManager.HasComponent<Game.Objects.Transform>(veh))
            {
                return false;
            }

            bool routeMatches;
            if (EntityManager.HasComponent<Game.Routes.CurrentRoute>(veh))
                routeMatches = EntityManager.GetComponentData<Game.Routes.CurrentRoute>(veh).m_Route == routeEntity;
            else
                routeMatches = !requireCurrentRouteMatch;

            var pt = EntityManager.GetComponentData<Game.Vehicles.PublicTransport>(veh);
            bool active = (pt.m_State & (PublicTransportFlags.Returning | PublicTransportFlags.Disabled | PublicTransportFlags.AbandonRoute)) == 0;
            bool isBoardingFlag = (pt.m_State & PublicTransportFlags.Boarding) != 0;

            Entity vehTarget = EntityManager.HasComponent<Target>(veh)
                ? EntityManager.GetComponentData<Target>(veh).m_Target
                : Entity.Null;
            bool hasTarget = vehTarget != Entity.Null;
            bool targetMatches = vehTarget == waypointEntity || vehTarget == stopEntity;

            float3 vehPos = EntityManager.GetComponentData<Game.Objects.Transform>(veh).m_Position;
            float horizontalDist = math.distance(vehPos.xz, stopPos.xz);
            float verticalDist = math.abs(vehPos.y - stopPos.y);

            return SignLogicHelpers.IsVehicleLiveBoardingAtStop(
                vehicleAlive: true,
                routeMatches: routeMatches,
                isActive: active,
                isBoardingFlag: isBoardingFlag,
                hasTarget: hasTarget,
                targetMatchesWaypointOrStop: targetMatches,
                horizontalDistance: horizontalDist,
                verticalDistance: verticalDist,
                boardingDistanceThreshold: boardingDist);
        }

        public bool IsSelectedBoard(Entity boardEntity)
        {
            return boardEntity != Entity.Null && boardEntity == m_SelectedBoardEntity;
        }

        public void RemoveFromCache(Entity boardEntity)
        {
            m_BoardCache.Remove(boardEntity);
            m_ContentHashes.Remove(boardEntity);
            m_NextRefreshTime.Remove(boardEntity);
            if (m_SelectedBoardEntity == boardEntity)
                m_SelectedBoardEntity = Entity.Null;
        }

        private void PruneStaleStateHistories()
        {
            // RT-06: Prune deleted board entities from all per-board caches (including distant deleted boards!)
            if (m_SelectedBoardEntity != Entity.Null && !IsAliveEntity(m_SelectedBoardEntity))
                m_SelectedBoardEntity = Entity.Null;

            m_DeadEntityScratch.Clear();
            foreach (var kv in m_BoardCache)
            {
                if (!IsAliveEntity(kv.Key))
                    m_DeadEntityScratch.Add(kv.Key);
            }
            for (int i = 0; i < m_DeadEntityScratch.Count; i++)
            {
                Entity dead = m_DeadEntityScratch[i];
                m_BoardCache.Remove(dead);
                m_ContentHashes.Remove(dead);
                m_NextRefreshTime.Remove(dead);
            }

            m_DeadEntityScratch.Clear();
            foreach (var kv in m_NextRefreshTime)
            {
                if (!IsAliveEntity(kv.Key))
                    m_DeadEntityScratch.Add(kv.Key);
            }
            for (int i = 0; i < m_DeadEntityScratch.Count; i++)
            {
                Entity dead = m_DeadEntityScratch[i];
                m_NextRefreshTime.Remove(dead);
                m_ContentHashes.Remove(dead);
            }

            m_StaleKeyScratch.Clear();
            foreach (var kv in m_WasBoarding)
            {
                if (!IsAliveEntity(kv.Key.waypoint) || !IsAliveEntity(kv.Key.route))
                    m_StaleKeyScratch.Add(kv.Key);
            }
            for (int i = 0; i < m_StaleKeyScratch.Count; i++)
                m_WasBoarding.Remove(m_StaleKeyScratch[i]);

            m_StaleKeyScratch.Clear();
            foreach (var kv in m_DepartedUntilTime)
            {
                if (!IsAliveEntity(kv.Key.waypoint) || !IsAliveEntity(kv.Key.route))
                    m_StaleKeyScratch.Add(kv.Key);
            }
            for (int i = 0; i < m_StaleKeyScratch.Count; i++)
                m_DepartedUntilTime.Remove(m_StaleKeyScratch[i]);
        }

        private bool IsAliveEntity(Entity e)
        {
            return e != Entity.Null && EntityManager.Exists(e) && !EntityManager.HasComponent<Deleted>(e);
        }

        public static bool IsSupportedTransportType(TransportType type, SupportedTransportMask mask)
        {
            switch (type)
            {
                case TransportType.Bus:    return (mask & SupportedTransportMask.Bus) != 0;
                case TransportType.Tram:   return (mask & SupportedTransportMask.Tram) != 0;
                case TransportType.Train:  return (mask & SupportedTransportMask.Train) != 0;
                case TransportType.Subway: return (mask & SupportedTransportMask.Subway) != 0;
                default:                   return false;
            }
        }

        private void BuildTransitPickChain(
            Entity startEntity,
            SupportedTransportMask mask,
            List<Entity> outEntities,
            List<SignLogicHelpers.TransitPickChainNode> outNodes)
        {
            outEntities.Clear();
            outNodes.Clear();

            var visited = m_ChainVisitedScratch;
            visited.Clear();
            var tempStops = m_ChainTempStopsScratch;
            Entity cur = startEntity;
            int guard = 0;

            while (IsAliveEntity(cur) && guard++ < 12 && visited.Add(cur))
            {
                bool isStop = EntityManager.HasComponent<Game.Routes.TransportStop>(cur);
                bool stopMatches = isStop && IsStopSupported(cur, mask);
                bool isStation = EntityManager.HasComponent<Game.Buildings.TransportStation>(cur);
                int stationStops = 0;

                if (isStation)
                {
                    tempStops.Clear();
                    CollectStationStopsRecursive(cur, mask, tempStops, 0);
                    stationStops = tempStops.Count;
                }

                outEntities.Add(cur);
                outNodes.Add(new SignLogicHelpers.TransitPickChainNode
                {
                    IsTransportStop = isStop,
                    IsStopMatchingMask = stopMatches,
                    IsTransportStation = isStation,
                    MatchingStationStopCount = stationStops
                });

                Entity next = Entity.Null;
                if (EntityManager.HasComponent<Owner>(cur))
                    next = EntityManager.GetComponentData<Owner>(cur).m_Owner;
                if (!IsAliveEntity(next) && EntityManager.HasComponent<Attached>(cur))
                    next = EntityManager.GetComponentData<Attached>(cur).m_Parent;

                cur = next;
            }
        }

        public bool TryResolvePickableTransitEntity(
            Entity hitEntity,
            SupportedTransportMask mask,
            out Entity resolvedTarget,
            out string displayName,
            out string kindLabel,
            out int routeCount)
        {
            resolvedTarget = Entity.Null;
            displayName = string.Empty;
            kindLabel = string.Empty;
            routeCount = 0;

            if (!IsAliveEntity(hitEntity))
                return false;

            // RT-05: Walk Owner/Attached chain via pure SignLogicHelpers.TryResolvePickableTransitChain:
            // - Real TransportStop matching TransportMask wins immediately.
            // - Decorative/upgrade sub-entities with TransportStation but 0 matching stops (e.g. platform roofs)
            //   are skipped so resolution climbs to the owning real TransportStation.
            // - Unresolvable or mask-filtered hits return false instead of binding an empty roof.
            var chainEntities = m_ChainEntitiesScratch;
            var chainNodes = m_ChainNodesScratch;
            BuildTransitPickChain(hitEntity, mask, chainEntities, chainNodes);

            if (!SignLogicHelpers.TryResolvePickableTransitChain(chainNodes, out int chosenIdx, out bool isStopSelection) ||
                chosenIdx < 0 || chosenIdx >= chainEntities.Count)
            {
                return false;
            }

            Entity chosen = chainEntities[chosenIdx];
            if (isStopSelection)
            {
                resolvedTarget = chosen;
                displayName = ResolveEntityName(chosen);
                kindLabel = GetStopKindLabel(chosen);
                routeCount = CountStopRoutes(chosen, mask);
                return true;
            }

            var stationStops = m_PickStationStopsScratch;
            stationStops.Clear();
            CollectStationStopsRecursive(chosen, mask, stationStops, 0);
            if (stationStops.Count == 0)
                return false;

            resolvedTarget = chosen;
            displayName = ResolveEntityName(chosen);
            kindLabel = GetStationKindLabel(stationStops);
            routeCount = CountStopsUniqueRoutes(stationStops, mask);
            return true;
        }

        public bool TryAddManualTransitTarget(Entity boardEntity, Entity targetEntity, out string error)
        {
            error = null;
            if (!IsAliveEntity(boardEntity) || !EntityManager.HasBuffer<InfoBoardStopFilter>(boardEntity))
            {
                error = UiText.T("未选中有效的信息板", "No valid info board selected");
                return false;
            }

            if (!IsAliveEntity(targetEntity))
            {
                error = UiText.T("目标车站/站台无效", "Invalid target station or platform");
                return false;
            }

            var buf = EntityManager.GetBuffer<InfoBoardStopFilter>(boardEntity);
            for (int i = 0; i < buf.Length; i++)
            {
                if (buf[i].StopEntity == targetEntity)
                {
                    error = UiText.T("该车站/站台已绑定", "This station or platform is already linked");
                    return false;
                }
            }

            buf.Add(new InfoBoardStopFilter { StopEntity = targetEntity });
            // A rejected duplicate must not silently switch an automatic board to manual.
            var binding = EntityManager.GetComponentData<InfoBoardBinding>(boardEntity);
            binding.DisplayAllStops = 0;
            EntityManager.SetComponentData(boardEntity, binding);
            ForceRefreshBoard(boardEntity, refreshCandidatesNow: true);
            return true;
        }

        /// <summary>
        /// DB-03: Removes a manual binding by exact Entity (Index + Version) so filtering or stale UI clicks
        /// can NEVER delete the wrong station/stop!
        /// </summary>
        public bool RemoveManualTransitTarget(Entity boardEntity, int entityIndex, int entityVersion)
        {
            if (!IsAliveEntity(boardEntity) || !EntityManager.HasBuffer<InfoBoardStopFilter>(boardEntity))
                return false;

            var buf = EntityManager.GetBuffer<InfoBoardStopFilter>(boardEntity);
            for (int i = 0; i < buf.Length; i++)
            {
                Entity t = buf[i].StopEntity;
                if (t.Index == entityIndex && (entityVersion < 0 || t.Version == entityVersion))
                {
                    buf.RemoveAt(i);
                    ForceRefreshBoard(boardEntity, refreshCandidatesNow: true);
                    return true;
                }
            }
            return false;
        }

        public void ClearManualTransitTargets(Entity boardEntity)
        {
            if (!IsAliveEntity(boardEntity) || !EntityManager.HasBuffer<InfoBoardStopFilter>(boardEntity))
                return;

            EntityManager.GetBuffer<InfoBoardStopFilter>(boardEntity).Clear();
            var binding = EntityManager.GetComponentData<InfoBoardBinding>(boardEntity);
            binding.StationEntity = Entity.Null;
            binding.DisplayAllStops = 0;
            EntityManager.SetComponentData(boardEntity, binding);
            ForceRefreshBoard(boardEntity, refreshCandidatesNow: true);
        }

        public void SetAutoRadiusMode(Entity boardEntity, bool autoMode)
        {
            if (!IsAliveEntity(boardEntity) || !EntityManager.HasComponent<InfoBoardBinding>(boardEntity))
                return;

            var binding = EntityManager.GetComponentData<InfoBoardBinding>(boardEntity);
            binding.DisplayAllStops = autoMode ? (byte)1 : (byte)0;
            EntityManager.SetComponentData(boardEntity, binding);
            ForceRefreshBoard(boardEntity, refreshCandidatesNow: true);
        }

        /// <summary>
        /// DB-03: Adds a nearby candidate validated by exact Entity (Index + Version) and snapshot version.
        /// </summary>
        public bool TryAddNearbyCandidate(Entity boardEntity, int entityIndex, int entityVersion, int snapshotVersion, out string error)
        {
            error = null;
            if (!m_BoardCache.TryGetValue(boardEntity, out ResolvedInfoBoardState state))
            {
                error = UiText.T("候选站点列表尚未就绪", "The nearby stop list is not ready yet");
                return false;
            }

            if (snapshotVersion > 0 && state.CandidateSnapshotVersion != snapshotVersion)
            {
                error = UiText.T("附近站点列表已更新，请重新点击绑定", "The nearby list changed. Click link again");
                return false;
            }

            for (int i = 0; i < state.NearbyCandidates.Count; i++)
            {
                Entity cand = state.NearbyCandidates[i].Entity;
                if (cand.Index == entityIndex && (entityVersion < 0 || cand.Version == entityVersion))
                {
                    return TryAddManualTransitTarget(boardEntity, cand, out error);
                }
            }

            error = UiText.T("该候选站点已不在附近列表", "That stop is no longer in the nearby list");
            return false;
        }

        /// <summary>
        /// DB-08: Writes or clears a user-defined Origin — Destination override for a specific route on this board.
        /// </summary>
        public bool SetRouteOverride(Entity boardEntity, int routeIndex, int routeVersion, string customDest)
        {
            if (!IsAliveEntity(boardEntity) || !EntityManager.HasBuffer<InfoBoardRouteOverride>(boardEntity))
                return false;

            Entity targetRoute = new Entity { Index = routeIndex, Version = routeVersion };
            var buf = EntityManager.GetBuffer<InfoBoardRouteOverride>(boardEntity);
            string trimmed = SignLogicHelpers.TruncateUtf8Bytes(customDest?.Trim() ?? string.Empty, 61);

            for (int i = 0; i < buf.Length; i++)
            {
                if (buf[i].RouteEntity.Index == routeIndex && (routeVersion < 0 || buf[i].RouteEntity.Version == routeVersion))
                {
                    if (string.IsNullOrEmpty(trimmed))
                    {
                        buf.RemoveAt(i);
                    }
                    else
                    {
                        var item = buf[i];
                        item.CustomOriginDestination = new FixedString64Bytes(trimmed);
                        buf[i] = item;
                    }
                    ForceRefreshBoard(boardEntity, refreshCandidatesNow: false);
                    return true;
                }
            }

            if (!string.IsNullOrEmpty(trimmed) && IsAliveEntity(targetRoute))
            {
                buf.Add(new InfoBoardRouteOverride
                {
                    RouteEntity = targetRoute,
                    CustomOriginDestination = new FixedString64Bytes(trimmed)
                });
                ForceRefreshBoard(boardEntity, refreshCandidatesNow: false);
                return true;
            }

            return false;
        }

        /// <summary>
        /// DB-06: Finds all supported stops within searchRadius, always picking the closest owning station
        /// across ALL in-radius stops regardless of enumeration order when no attached station exists.
        /// </summary>
        public bool FindNearbyStops(
            float3 worldPos,
            Entity attachedBuilding,
            float searchRadius,
            SupportedTransportMask mask,
            List<Entity> outStops,
            out Entity resolvedStation)
        {
            outStops.Clear();
            resolvedStation = Entity.Null;

            Entity attachedStation = Entity.Null;
            if (IsAliveEntity(attachedBuilding))
            {
                Entity cand = ResolveStationRoot(attachedBuilding);
                if (IsAliveEntity(cand) && EntityManager.HasComponent<Game.Objects.Transform>(cand))
                {
                    float3 stPos = EntityManager.GetComponentData<Game.Objects.Transform>(cand).m_Position;
                    // Guard against stale anchor after moving a board far away
                    if (math.distance(worldPos.xz, stPos.xz) <= searchRadius + 50f)
                    {
                        attachedStation = cand;
                        resolvedStation = cand;
                        CollectStationStopsRecursive(cand, mask, outStops, depth: 0);
                    }
                }
            }

            if (!m_TransportStopQuery.IsEmptyIgnoreFilter)
            {
                float radiusSq = searchRadius * searchRadius;
                float bestStationDistSq = float.MaxValue;
                Entity nearestOwnerStation = Entity.Null;

                using (var stops = m_TransportStopQuery.ToEntityArray(Allocator.Temp))
                using (var stopTransforms = m_TransportStopQuery.ToComponentDataArray<Game.Objects.Transform>(Allocator.Temp))
                {
                    for (int i = 0; i < stops.Length; i++)
                    {
                        // Cheap distance rejection first; entity lookups only for stops in range.
                        float dSq = math.distancesq(worldPos, stopTransforms[i].m_Position);
                        if (dSq > radiusSq)
                            continue;

                        Entity stop = stops[i];
                        if (!IsAliveEntity(stop) || !IsStopSupported(stop, mask))
                            continue;

                        if (!outStops.Contains(stop))
                            outStops.Add(stop);

                        // DB-06: Compare ALL in-radius stops for closest owning station (never stop at first match!)
                        if (attachedStation == Entity.Null && dSq < bestStationDistSq)
                        {
                            Entity ownerStation = ResolveStationRoot(stop);
                            if (IsAliveEntity(ownerStation))
                            {
                                bestStationDistSq = dSq;
                                nearestOwnerStation = ownerStation;
                            }
                        }
                    }
                }

                if (attachedStation == Entity.Null && nearestOwnerStation != Entity.Null)
                {
                    resolvedStation = nearestOwnerStation;
                }
            }

            if (resolvedStation != Entity.Null)
            {
                CollectStationStopsRecursive(resolvedStation, mask, outStops, depth: 0);
            }

            return outStops.Count > 0;
        }

        public Entity ResolveStationRoot(Entity entity, SupportedTransportMask mask = SupportedTransportMask.All)
        {
            if (!IsAliveEntity(entity))
                return Entity.Null;

            var chainEntities = m_ChainEntitiesScratch;
            var chainNodes = m_ChainNodesScratch;
            BuildTransitPickChain(entity, mask, chainEntities, chainNodes);

            int bestIdx = SignLogicHelpers.ResolveStationRootIndexFromChain(chainNodes);
            return bestIdx >= 0 && bestIdx < chainEntities.Count ? chainEntities[bestIdx] : Entity.Null;
        }

        private void RefreshInfoBoard(Entity boardEntity, ref DynamicSignData signData, float now, bool refreshCandidates)
        {
            var binding = EntityManager.GetComponentData<InfoBoardBinding>(boardEntity);
            var transform = EntityManager.GetComponentData<Game.Objects.Transform>(boardEntity);
            float searchRadius = math.max(20f, binding.SearchRadius);

            if (!m_BoardCache.TryGetValue(boardEntity, out ResolvedInfoBoardState state))
            {
                state = new ResolvedInfoBoardState { LastCandidatesRefreshTime = -999f };
                m_BoardCache[boardEntity] = state;
            }

            state.IsAutoMode = binding.DisplayAllStops != 0;
            state.BoundTargets.Clear();
            state.Rows.Clear();
            state.BoardingProofs.Clear();

            var activeStops = m_ActiveStopsScratch;
            activeStops.Clear();
            var boundSet = m_BoundSetScratch;
            boundSet.Clear();
            Entity primaryNameEntity = Entity.Null;

            // Drop overrides of removed routes so they do not accumulate in saves.
            if (EntityManager.HasBuffer<InfoBoardRouteOverride>(boardEntity))
            {
                var overrideBuf = EntityManager.GetBuffer<InfoBoardRouteOverride>(boardEntity);
                for (int i = overrideBuf.Length - 1; i >= 0; i--)
                {
                    if (!IsAliveEntity(overrideBuf[i].RouteEntity))
                        overrideBuf.RemoveAt(i);
                }
            }

            if (!state.IsAutoMode && EntityManager.HasBuffer<InfoBoardStopFilter>(boardEntity))
            {
                var filterBuf = EntityManager.GetBuffer<InfoBoardStopFilter>(boardEntity);
                for (int i = filterBuf.Length - 1; i >= 0; i--)
                {
                    Entity t = filterBuf[i].StopEntity;
                    if (!IsAliveEntity(t))
                    {
                        filterBuf.RemoveAt(i);
                    }
                }

                for (int i = 0; i < filterBuf.Length; i++)
                {
                    Entity target = filterBuf[i].StopEntity;
                    boundSet.Add(target);

                    var expanded = m_ExpandedStopsScratch;
                    expanded.Clear();
                    if (EntityManager.HasComponent<Game.Buildings.TransportStation>(target))
                    {
                        CollectStationStopsRecursive(target, binding.TransportMask, expanded, 0);
                        // DB-03: Only select primary station name from targets that actually have matching stops under TransportMask
                        if (primaryNameEntity == Entity.Null && expanded.Count > 0)
                            primaryNameEntity = target;

                        state.BoundTargets.Add(new TransitTargetItemInfo
                        {
                            Entity = target,
                            OriginalFilterIndex = i,
                            Name = ResolveEntityName(target),
                            KindLabel = GetStationKindLabel(expanded),
                            DistanceText = FormatDistToBoard(transform.m_Position, target),
                            RouteCount = CountStopsUniqueRoutes(expanded, binding.TransportMask),
                            NoMatchingPlatform = expanded.Count == 0,
                            IsBound = true
                        });
                    }
                    else if (EntityManager.HasComponent<Game.Routes.TransportStop>(target))
                    {
                        // Keep inactive selections removable without contributing rows or the title.
                        bool matches = IsStopSupported(target, binding.TransportMask);
                        if (matches) expanded.Add(target);
                        if (matches && primaryNameEntity == Entity.Null)
                            primaryNameEntity = target;

                        state.BoundTargets.Add(new TransitTargetItemInfo
                        {
                            Entity = target,
                            OriginalFilterIndex = i,
                            Name = ResolveEntityName(target),
                            KindLabel = GetStopKindLabel(target),
                            DistanceText = FormatDistToBoard(transform.m_Position, target),
                            RouteCount = matches ? CountStopRoutes(target, binding.TransportMask) : 0,
                            NoMatchingPlatform = !matches,
                            IsBound = true
                        });
                    }

                    for (int k = 0; k < expanded.Count; k++)
                    {
                        if (!activeStops.Contains(expanded[k]))
                            activeStops.Add(expanded[k]);
                    }
                }
            }
            else
            {
                // DB-06: Auto-Radius Mode uses ONLY the board's current AttachedBuilding + searchRadius (never stale manual StationEntity!)
                Entity autoAnchor = IsAliveEntity(signData.AttachedBuilding) ? signData.AttachedBuilding : Entity.Null;
                FindNearbyStops(transform.m_Position, autoAnchor, searchRadius, binding.TransportMask, activeStops, out Entity resolvedStation);
                primaryNameEntity = resolvedStation != Entity.Null ? resolvedStation : (activeStops.Count > 0 ? activeStops[0] : Entity.Null);
            }

            // DB-04: Only scan city-wide NearbyCandidates when this board is actively selected in UI & rate-limited!
            if (refreshCandidates && (now - state.LastCandidatesRefreshTime >= kCandidatesRefreshInterval))
            {
                state.NearbyCandidates.Clear();
                PopulateNearbyCandidates(transform.m_Position, searchRadius, binding.TransportMask, boundSet, state.NearbyCandidates);
                state.CandidateSnapshotVersion++;
                state.LastCandidatesRefreshTime = now;
            }

            state.CandidateStops.Clear();
            state.CandidateStops.AddRange(activeStops);
            state.HasBoundStop = activeStops.Count > 0;

            state.Occupancy.BeginSnapshot();
            for (int s = 0; s < activeStops.Count; s++)
            {
                Entity stopEntity = activeStops[s];
                if (!state.Occupancy.TryAddStopSnapshot(stopEntity, ReadStopBoardingVehicleLive(stopEntity)))
                    break;
            }
            state.HasPendingOccupancyChange = false;
            state.PendingOccupancyDeadline = null;
            state.NeedsLiveBoardingRefresh = false;

            string customName = binding.CustomStationName.ToString();
            if (!string.IsNullOrWhiteSpace(customName))
            {
                state.StationName = customName;
            }
            else if (primaryNameEntity != Entity.Null)
            {
                state.StationName = ResolveEntityName(primaryNameEntity);
            }
            else
            {
                state.StationName = state.IsAutoMode ? "附近站点" :
                    state.BoundTargets.Count > 0 ? "已选站点" : "待绑定站点";
            }

            if (activeStops.Count > 0)
            {
                // DB-07: Evaluate status per (stop, waypoint, route) FIRST, then merge only identical (route, originDest)
                // keeping the highest-priority status — preserving both directions of bidirectional lines at hubs!
                var mergedByRouteDir = m_MergedRouteScratch;
                mergedByRouteDir.Clear();
                var seenStopWaypoints = m_SeenWaypointScratch;
                seenStopWaypoints.Clear();

                for (int s = 0; s < activeStops.Count; s++)
                {
                    Entity stopEntity = activeStops[s];
                    if (!EntityManager.HasBuffer<ConnectedRoute>(stopEntity))
                        continue;

                    var connectedRoutes = EntityManager.GetBuffer<ConnectedRoute>(stopEntity);
                    for (int r = 0; r < connectedRoutes.Length; r++)
                    {
                        Entity waypointEntity = connectedRoutes[r].m_Waypoint;
                        if (!IsAliveEntity(waypointEntity) || !EntityManager.HasComponent<Owner>(waypointEntity))
                            continue;
                        if (!seenStopWaypoints.Add((stopEntity, waypointEntity)))
                            continue;

                        Entity routeEntity = EntityManager.GetComponentData<Owner>(waypointEntity).m_Owner;
                        if (!IsAliveEntity(routeEntity))
                            continue;

                        if (!TryGetRouteTransportType(routeEntity, out TransportType transportType))
                            continue;
                        if (!IsSupportedTransportType(transportType, binding.TransportMask))
                            continue;

                        var row = BuildRouteRow(boardEntity, stopEntity, waypointEntity, routeEntity, transportType, now);
                        var dirKey = (routeEntity, row.OriginDestination ?? string.Empty, row.LegStart);

                        if (!mergedByRouteDir.TryGetValue(dirKey, out TransitLineDisplayRow existing) ||
                            GetStatusPriority(row.Status) < GetStatusPriority(existing.Status))
                        {
                            mergedByRouteDir[dirKey] = row;
                            if (row.Status == TransitVehicleStatus.Boarding)
                            {
                                var proof = new BoardingRowProof
                                {
                                    StopEntity = stopEntity,
                                    WaypointEntity = waypointEntity,
                                    RouteEntity = routeEntity,
                                    Transport = row.Transport
                                };
                                if (!SignLogicHelpers.ContainsBoardingProof(state.BoardingProofs, in proof))
                                    state.BoardingProofs.Add(proof);
                            }
                        }
                    }
                }

                foreach (var kv in mergedByRouteDir)
                    state.Rows.Add(kv.Value);

                state.Rows.Sort(s_RowComparison);
            }

            int hash = ComputeStateHash(state);
            if (!m_ContentHashes.TryGetValue(boardEntity, out int prevHash) || prevHash != hash)
            {
                m_ContentHashes[boardEntity] = hash;
                signData.ContentRevision++;
                EntityManager.SetComponentData(boardEntity, signData);
                // DB-04: ContentRevision bump tells SignRenderSystem to re-bake lazily when visible;
                // do NOT stamp SignDirtyTag on out-of-range boards!
            }
        }

        private void PopulateNearbyCandidates(
            float3 boardPos,
            float radius,
            SupportedTransportMask mask,
            HashSet<Entity> boundSet,
            List<TransitTargetItemInfo> outCandidates)
        {
            var rawList = new List<(float dist, TransitTargetItemInfo info)>();
            var addedEntities = new HashSet<Entity>();
            float radiusSq = radius * radius;

            if (!m_TransportStationQuery.IsEmptyIgnoreFilter)
            {
                using (var stations = m_TransportStationQuery.ToEntityArray(Allocator.Temp))
                using (var stationTransforms = m_TransportStationQuery.ToComponentDataArray<Game.Objects.Transform>(Allocator.Temp))
                {
                    for (int i = 0; i < stations.Length; i++)
                    {
                        float dSq = math.distancesq(boardPos.xz, stationTransforms[i].m_Position.xz);
                        if (dSq > radiusSq) continue;
                        Entity st = stations[i];
                        if (!IsAliveEntity(st)) continue;

                        var stStops = new List<Entity>();
                        CollectStationStopsRecursive(st, mask, stStops, 0);
                        if (stStops.Count == 0) continue;

                        if (addedEntities.Add(st))
                        {
                            float d = math.sqrt(dSq);
                            rawList.Add((d, new TransitTargetItemInfo
                            {
                                Entity = st,
                                OriginalFilterIndex = -1,
                                Name = ResolveEntityName(st),
                                KindLabel = GetStationKindLabel(stStops),
                                DistanceText = StreetSignLogicSystem.FormatDistance(d),
                                RouteCount = CountStopsUniqueRoutes(stStops, mask),
                                IsBound = boundSet.Contains(st)
                            }));
                        }
                    }
                }
            }

            if (!m_TransportStopQuery.IsEmptyIgnoreFilter)
            {
                using (var stops = m_TransportStopQuery.ToEntityArray(Allocator.Temp))
                using (var stopTransforms = m_TransportStopQuery.ToComponentDataArray<Game.Objects.Transform>(Allocator.Temp))
                {
                    for (int i = 0; i < stops.Length; i++)
                    {
                        float dSq = math.distancesq(boardPos.xz, stopTransforms[i].m_Position.xz);
                        if (dSq > radiusSq) continue;
                        Entity stop = stops[i];
                        if (!IsAliveEntity(stop) || !IsStopSupported(stop, mask)) continue;

                        if (addedEntities.Add(stop))
                        {
                            float d = math.sqrt(dSq);
                            int rc = CountStopRoutes(stop, mask);
                            Entity ownerStation = ResolveStationRoot(stop);
                            string label = ownerStation != Entity.Null
                                ? UiText.F("{0} · 站台#{1}", "{0} · Platform #{1}", ResolveEntityName(ownerStation), stop.Index)
                                : ResolveEntityName(stop);

                            rawList.Add((d, new TransitTargetItemInfo
                            {
                                Entity = stop,
                                OriginalFilterIndex = -1,
                                Name = label,
                                KindLabel = GetStopKindLabel(stop),
                                DistanceText = StreetSignLogicSystem.FormatDistance(d),
                                RouteCount = rc,
                                IsBound = boundSet.Contains(stop)
                            }));
                        }
                    }
                }
            }

            rawList.Sort((a, b) => a.dist.CompareTo(b.dist));
            int limit = Math.Min(rawList.Count, 12);
            for (int i = 0; i < limit; i++)
            {
                outCandidates.Add(rawList[i].info);
            }
        }

        private TransitLineDisplayRow BuildRouteRow(
            Entity boardEntity,
            Entity stopEntity,
            Entity waypointEntity,
            Entity routeEntity,
            TransportType transportType,
            float now)
        {
            string lineNumber = "?";
            if (EntityManager.HasComponent<RouteNumber>(routeEntity))
            {
                int num = EntityManager.GetComponentData<RouteNumber>(routeEntity).m_Number;
                lineNumber = $"{GetTransportPrefix(transportType)}{num}";
            }

            Color32 lineColor = new Color32(59, 130, 246, 255);
            if (EntityManager.HasComponent<Game.Routes.Color>(routeEntity))
            {
                lineColor = EntityManager.GetComponentData<Game.Routes.Color>(routeEntity).m_Color;
            }

            TransitVehicleStatus status = EvaluateRouteVehicleStatus(stopEntity, waypointEntity, routeEntity, transportType, now);
            var size = EntityManager.GetComponentData<DynamicSignData>(boardEntity).Size;
            bool wide = size == BoardSize.Medium || SignLogicHelpers.BoardLayoutSize(size) == BoardSize.Large;
            var preset = EntityManager.HasComponent<SignStyleData>(boardEntity)
                ? EntityManager.GetComponentData<SignStyleData>(boardEntity).LayoutPreset : InfoBoardLayoutPreset.ClassicList;
            bool pids = SignLogicHelpers.IsPids(preset);
            bool portrait = size == BoardSize.Totem && preset == InfoBoardLayoutPreset.DynamicQueue;
            string originDest = ResolveOriginDestination(boardEntity, routeEntity, waypointEntity, transportType, lineNumber, status, portrait, wide, out bool hasCustomOverride, out var strip, out string nextStop);
            // Match the game's LinesSection: the route waypoint identifies the direction.
            int waiting = (portrait || pids) && EntityManager.HasComponent<WaitingPassengers>(waypointEntity)
                ? EntityManager.GetComponentData<WaitingPassengers>(waypointEntity).m_Count : -1;

            return new TransitLineDisplayRow
            {
                Transport = ToTransportMask(transportType),
                RouteEntityIndex = routeEntity.Index,
                RouteEntityVersion = routeEntity.Version,
                HasCustomOverride = hasCustomOverride,
                LineNumber = lineNumber,
                LineColor = lineColor,
                OriginDestination = originDest,
                Passed = portrait ? null : strip.passed, Upcoming = portrait ? null : strip.upcoming, LegStart = strip.start, Origin = strip.origin,
                PortraitDest = portrait || pids ? SignLogicHelpers.PortraitDestination(originDest, hasCustomOverride) : null,
                PortraitNext = nextStop,
                PortraitStatus = portrait ? SignLogicHelpers.PortraitState(status) : null,
                PortraitWait = portrait ? SignLogicHelpers.PortraitWaiting(waiting) :
                    pids ? SignLogicHelpers.PortraitWaiting(SignLogicHelpers.WaitingStep(waiting)) : null,
                Status = status,
                StatusText = DynamicTextureBaker.GetDefaultStatusText(status)
            };
        }

        private string ResolveOriginDestination(
            Entity boardEntity,
            Entity routeEntity,
            Entity currentWaypoint,
            TransportType transportType,
            string lineNumber,
            TransitVehicleStatus status, bool portrait, bool wide, out bool hasCustomOverride, out (int start,string passed,string upcoming,string origin) strip, out string nextStop)
        {
            nextStop = null;
            strip = default;
            var layout = EntityManager.HasComponent<SignStyleData>(boardEntity)
                ? EntityManager.GetComponentData<SignStyleData>(boardEntity).LayoutPreset : InfoBoardLayoutPreset.ClassicList;
            bool queue = SignLogicHelpers.IsQueueLayout(layout);
            bool pids = SignLogicHelpers.IsPids(layout);
            bool routeStrip = layout == InfoBoardLayoutPreset.RouteStrip;
            bool detailed = routeStrip || queue || wide;
            hasCustomOverride = false;
            string boardCustomOverride = null;
            if (EntityManager.HasBuffer<InfoBoardRouteOverride>(boardEntity))
            {
                var overrides = EntityManager.GetBuffer<InfoBoardRouteOverride>(boardEntity);
                for (int i = 0; i < overrides.Length; i++)
                {
                    if (overrides[i].RouteEntity == routeEntity)
                    {
                        string custom = overrides[i].CustomOriginDestination.ToString();
                        if (!string.IsNullOrWhiteSpace(custom))
                        {
                            hasCustomOverride = true;
                            boardCustomOverride = custom;
                            break;
                        }
                    }
                }
            }

            // DB-08 / QA47: Collect ONLY real stop-connected waypoints (skipping pass-through geometry waypoints & tool names)
            List<string> stopNames = null;
            int currentStopIdx = -1;
            if ((detailed || string.IsNullOrWhiteSpace(boardCustomOverride)) && EntityManager.HasBuffer<RouteWaypoint>(routeEntity))
            {
                var waypoints = EntityManager.GetBuffer<RouteWaypoint>(routeEntity);
                stopNames = m_StopNamesScratch;
                stopNames.Clear();
                var ids = m_StopIdsScratch;
                ids.Clear();
                var targetStops = m_TargetStopsScratch;
                if (routeStrip) targetStops.Clear();
                var namedPlatforms = m_NamedPlatformScratch;
                if (detailed) namedPlatforms.Clear();

                for (int i = 0; i < waypoints.Length; i++)
                {
                    Entity wp = waypoints[i].m_Waypoint;
                    if (!m_WaypointNames.TryGet(wp, out string wpName, out var identity))
                    {
                        wpName = ResolveWaypointStopName(wp, out identity);
                        m_WaypointNames.Store(wp, wpName, identity);
                    }
                    if (SignLogicHelpers.IsToolOrPlaceholderRouteName(wpName))
                        continue;

                    if (detailed)
                    {
                        // Opposite curb street stops often have distinct entities but the same local name.
                        // Track all distinct street stops per name so 2nd/3rd opposite-curb stops also pair up,
                        // while never falsely merging two separate TransportStation buildings.
                        if (!EntityManager.HasComponent<Game.Buildings.TransportStation>(identity))
                        {
                            bool matchedExisting = false;
                            bool hasIdPos = EntityManager.HasComponent<Game.Objects.Transform>(identity);
                            float2 idPos = hasIdPos ? EntityManager.GetComponentData<Game.Objects.Transform>(identity).m_Position.xz : float2.zero;

                            for (int c = 0; c < namedPlatforms.Count; c++)
                            {
                                var entry = namedPlatforms[c];
                                if (!string.Equals(entry.name, wpName, StringComparison.Ordinal))
                                    continue;

                                Entity other = entry.entity;
                                if (other == identity)
                                {
                                    matchedExisting = true;
                                    break;
                                }
                                if (hasIdPos && EntityManager.HasComponent<Game.Objects.Transform>(other) &&
                                    math.distancesq(EntityManager.GetComponentData<Game.Objects.Transform>(other).m_Position.xz, idPos) < 80f * 80f)
                                {
                                    identity = other;
                                    matchedExisting = true;
                                    break;
                                }
                            }
                            if (!matchedExisting)
                                namedPlatforms.Add((wpName, identity));
                        }

                        if (ids.Count == 0 || ids[ids.Count-1] != identity.Index)
                        {
                            ids.Add(identity.Index);
                            stopNames.Add(wpName);
                        }
                        if (routeStrip) targetStops[wp] = ids.Count-1;
                    }
                    else stopNames.Add(wpName);
                    if (wp == currentWaypoint) currentStopIdx = stopNames.Count-1;
                }
                if (detailed && currentStopIdx >= 0 && ids.Count >= 2)
                {
                    // Some routes explicitly repeat their first station at the seam.
                    if (ids.Count>2 && ids[ids.Count-1]==ids[0])
                    {
                        ids.RemoveAt(ids.Count-1);
                        stopNames.RemoveAt(stopNames.Count-1);
                        currentStopIdx %= ids.Count;
                    }
                    int n = ids.Count;
                    var leg = SignLogicHelpers.RouteLeg(ids,currentStopIdx);
                    int platform = (currentStopIdx-leg.start+n)%n;
                    if (!routeStrip)
                    {
                        var adjacent = SignLogicHelpers.QueueStops(ids, stopNames, leg.start, leg.length, platform, status, portrait || wide || pids);
                        if (portrait || wide || pids) nextStop = adjacent.upcoming;
                        // A permanent next-stop label must not expand an idle dynamic queue.
                        bool expanded = pids || queue && (status == TransitVehicleStatus.Arriving || status == TransitVehicleStatus.Boarding);
                        int arrow = adjacent.title.IndexOf(" → ", StringComparison.Ordinal);
                        strip = (leg.start, expanded ? adjacent.passed : "", expanded ? adjacent.upcoming : "",
                            expanded && platform > 0 && arrow > 0 ? adjacent.title.Substring(0, arrow) : "");
                        return boardCustomOverride ?? adjacent.title;
                    }
                    int next = -1;
                    // At the departure terminus, track the outgoing vehicle after it leaves.
                    if (EntityManager.HasBuffer<RouteVehicle>(routeEntity))
                    {
                        var vehicles = EntityManager.GetBuffer<RouteVehicle>(routeEntity);
                        for (int i=0;i<vehicles.Length;i++)
                        {
                            var v = vehicles[i].m_Vehicle;
                            if (!IsAliveEntity(v) || !EntityManager.HasComponent<Target>(v) ||
                                !EntityManager.HasComponent<Game.Vehicles.PublicTransport>(v)) continue;
                            var flags = EntityManager.GetComponentData<Game.Vehicles.PublicTransport>(v).m_State;
                            if ((flags & (PublicTransportFlags.Returning|PublicTransportFlags.Disabled|PublicTransportFlags.AbandonRoute))!=0) continue;
                            if (!targetStops.TryGetValue(EntityManager.GetComponentData<Target>(v).m_Target,out int target)) continue;
                            int offset = (target-leg.start+n)%n;
                            if (offset==0 && (flags & PublicTransportFlags.Boarding)==0)
                            {
                                if (leg.length<n) continue; // inbound from the opposite direction
                                offset=n; // final approach back to the loop origin
                            }
                            next = SignLogicHelpers.PreferRouteTarget(next,offset,platform,leg.length);
                        }
                    }
                    var parts = SignLogicHelpers.RouteStrip(ids, stopNames, leg.start, leg.length, next < 0 ? platform : next);
                    strip = (leg.start, parts.passed, parts.upcoming, "");
                    return boardCustomOverride ?? parts.title;
                }
            }

            // QA47: Preserve player custom route name ONLY via TryGetCustomName — NEVER fall back to GetRenderedLabelName(routeEntity),
            // which returns localized prefab tool names like "客运火车路线工具" for unnamed CS2 routes!
            string customRouteName = TryGetCustomEntityName(routeEntity);
            return SignLogicHelpers.ResolveSafeRouteOriginDestination(
                boardCustomOverride,
                stopNames,
                currentStopIdx,
                customRouteName,
                ToTransportMask(transportType),
                lineNumber);
        }

        private TransitVehicleStatus EvaluateRouteVehicleStatus(
            Entity stopEntity,
            Entity waypointEntity,
            Entity routeEntity,
            TransportType transportType,
            float now)
        {
            if (m_VehicleStatuses.TryGet(stopEntity, waypointEntity, routeEntity, (int)transportType, out var cached))
                return cached;

            // QA50: Key arrival state history by (waypointEntity, routeEntity) so dual-direction stops
            // (including shared single-platform stations) never cross-contaminate Boarding/Departed state.
            var key = (waypointEntity, routeEntity);

            float boardingDist = (transportType == TransportType.Train || transportType == TransportType.Subway) ? 55f : 22f;
            float arrivingDist = (transportType == TransportType.Train || transportType == TransportType.Subway) ? 350f : 150f;

            m_VehicleSampleScratch.Clear();
            if (EntityManager.HasBuffer<RouteVehicle>(routeEntity))
            {
                var vehicles = EntityManager.GetBuffer<RouteVehicle>(routeEntity);
                float3 stopPos = EntityManager.GetComponentData<Game.Objects.Transform>(stopEntity).m_Position;

                for (int i = 0; i < vehicles.Length; i++)
                {
                    Entity veh = vehicles[i].m_Vehicle;
                    if (!IsAliveEntity(veh))
                        continue;
                    if (!EntityManager.HasComponent<Game.Vehicles.PublicTransport>(veh) ||
                        !EntityManager.HasComponent<Game.Objects.Transform>(veh))
                        continue;

                    var pt = EntityManager.GetComponentData<Game.Vehicles.PublicTransport>(veh);
                    bool active = (pt.m_State & (PublicTransportFlags.Returning | PublicTransportFlags.Disabled | PublicTransportFlags.AbandonRoute)) == 0;
                    bool isBoardingFlag = (pt.m_State & PublicTransportFlags.Boarding) != 0;

                    Entity vehTarget = EntityManager.HasComponent<Target>(veh)
                        ? EntityManager.GetComponentData<Target>(veh).m_Target
                        : Entity.Null;
                    bool targetMatches = vehTarget == waypointEntity || vehTarget == stopEntity;

                    float3 vehPos = EntityManager.GetComponentData<Game.Objects.Transform>(veh).m_Position;
                    float horizontalDist = math.distance(vehPos.xz, stopPos.xz);
                    float verticalDist = math.abs(vehPos.y - stopPos.y);

                    float remainingPathLowerBound = 0f;
                    if (transportType == TransportType.Bus &&
                        active &&
                        !isBoardingFlag &&
                        targetMatches &&
                        horizontalDist <= arrivingDist &&
                        verticalDist <= SignLogicHelpers.kMaxVerticalPlatformDelta)
                    {
                        remainingPathLowerBound = EstimateBusRemainingPathLowerBound(veh, vehPos.xz, stopPos.xz, arrivingDist);
                    }

                    m_VehicleSampleScratch.Add(new VehicleStatusSample
                    {
                        IsActive = active,
                        IsBoardingFlag = isBoardingFlag,
                        IsArrivingFlag = (pt.m_State & PublicTransportFlags.Arriving) != 0,
                        HasTarget = vehTarget != Entity.Null,
                        TargetMatchesThisStop = targetMatches,
                        HorizontalDistance = horizontalDist,
                        VerticalDistance = verticalDist,
                        RemainingPathLowerBound = remainingPathLowerBound
                    });
                }
            }

            m_WasBoarding.TryGetValue(key, out bool wasBoarding);
            float departedUntil = m_DepartedUntilTime.TryGetValue(key, out float du) ? du : -1f;

            TransitVehicleStatus result = SignLogicHelpers.EvaluateArrivalStatus(
                m_VehicleSampleScratch,
                boardingDist,
                arrivingDist,
                now,
                kDepartedDisplayDuration,
                ref wasBoarding,
                ref departedUntil);

            if (wasBoarding)
                m_WasBoarding[key] = true;
            else
                m_WasBoarding.Remove(key);

            if (departedUntil > 0f)
                m_DepartedUntilTime[key] = departedUntil;
            else
                m_DepartedUntilTime.Remove(key);

            m_VehicleStatuses.Store(stopEntity, waypointEntity, routeEntity, (int)transportType, result);
            return result;
        }

        /// <summary>
        /// QA106 / QA129: Zero-allocation lower bound on remaining travel distance for an approaching bus.
        /// Validates PathOwner state and:
        /// - When unconsumed PathElements remain, validates that the final PathElement curve end is within 30m of the stop
        ///   and walks backward across up to 12 unconsumed Curve endpoints summing horizontal chords plus
        ///   vehicle-to-earliest-endpoint straight distance (excluding final-end-to-stop lateral offset).
        /// - When PathOwner has just exhausted a non-empty PathElement buffer (m_ElementIndex == path.Length),
        ///   validates up to 12 trailing CarNavigationLane segments (requiring tail EndOfPath within 30m of the stop
        ///   and conservatively falling back to 0 on stale/invalid flags, missing curve geometry, or non-finite values).
        /// Returns 0 on invalid/far-end/empty paths to fall back cleanly to straight-line distance.
        /// </summary>
        private float EstimateBusRemainingPathLowerBound(Entity vehicle, float2 vehiclePosXz, float2 stopPosXz, float maxNeededDistance)
        {
            if (!math.all(math.isfinite(vehiclePosXz)) || !math.all(math.isfinite(stopPosXz)))
                return 0f;

            if (!EntityManager.HasComponent<PathOwner>(vehicle) || !EntityManager.HasBuffer<PathElement>(vehicle))
                return 0f;

            var owner = EntityManager.GetComponentData<PathOwner>(vehicle);
            const PathFlags invalidFlags =
                PathFlags.Pending | PathFlags.Failed | PathFlags.Obsolete |
                PathFlags.Scheduled | PathFlags.Stuck | PathFlags.DivertObsolete | PathFlags.CachedObsolete;
            if ((owner.m_State & invalidFlags) != 0)
                return 0f;

            var path = EntityManager.GetBuffer<PathElement>(vehicle, isReadOnly: true);
            int startIdx = owner.m_ElementIndex;
            int pathLen = path.Length;
            if (startIdx < 0 || startIdx > pathLen)
                return 0f;

            if (SignLogicHelpers.IsBusPathJustExhausted(startIdx, pathLen))
                return EstimateBusNavigationLaneLowerBound(vehicle, vehiclePosXz, stopPosXz);

            int lastIdx = pathLen - 1;
            if (startIdx > lastIdx)
                return 0f;

            var lastElem = path[lastIdx];
            if (!math.isfinite(lastElem.m_TargetDelta.y) ||
                !IsAliveEntity(lastElem.m_Target) || !EntityManager.HasComponent<Game.Net.Curve>(lastElem.m_Target))
                return 0f;

            var lastCurve = EntityManager.GetComponentData<Game.Net.Curve>(lastElem.m_Target);
            float2 prevEnd = MathUtils.Position(lastCurve.m_Bezier, lastElem.m_TargetDelta.y).xz;
            if (!math.all(math.isfinite(prevEnd)) || math.distance(prevEnd, stopPosXz) > SignLogicHelpers.kMaxBusPathEndToStopDistance)
                return 0f;

            float chordSum = 0f;
            // Missing lane geometry also consumes a lookup from the per-vehicle budget.
            int first = math.max(startIdx, lastIdx - SignLogicHelpers.kMaxBusPathSampledElements + 1);
            for (int i = lastIdx - 1; i >= first; i--)
            {
                var elem = path[i];
                if (!math.isfinite(elem.m_TargetDelta.y) ||
                    !IsAliveEntity(elem.m_Target) || !EntityManager.HasComponent<Game.Net.Curve>(elem.m_Target))
                    continue;

                var curve = EntityManager.GetComponentData<Game.Net.Curve>(elem.m_Target);
                float2 curEnd = MathUtils.Position(curve.m_Bezier, elem.m_TargetDelta.y).xz;
                if (!math.all(math.isfinite(curEnd)))
                    continue;

                chordSum += math.distance(curEnd, prevEnd);
                prevEnd = curEnd;

                if (chordSum > maxNeededDistance)
                    return math.isfinite(chordSum) ? chordSum : 0f;
            }

            float total = chordSum + math.distance(vehiclePosXz, prevEnd);
            return math.isfinite(total) ? total : 0f;
        }

        private float EstimateBusNavigationLaneLowerBound(Entity vehicle, float2 vehiclePosXz, float2 stopPosXz)
        {
            if (!EntityManager.HasBuffer<CarNavigationLane>(vehicle))
                return 0f;

            var navLanes = EntityManager.GetBuffer<CarNavigationLane>(vehicle, isReadOnly: true);
            int count = navLanes.Length;
            if (count <= 0)
                return 0f;

            var acc = BusNavLowerBoundAccumulator.Create(vehiclePosXz, stopPosXz);
            if (!acc.IsValid)
                return 0f;

            const CarLaneFlags invalidNavFlags =
                CarLaneFlags.Obsolete | CarLaneFlags.ClearedForPathfind | CarLaneFlags.EndReached;

            int lastIdx = count - 1;
            int first = math.max(0, lastIdx - SignLogicHelpers.kMaxBusPathSampledElements + 1);
            for (int i = lastIdx; i >= first; i--)
            {
                var lane = navLanes[i];
                bool isInvalidOrStale = (lane.m_Flags & invalidNavFlags) != 0;
                bool isEndOfPath = (lane.m_Flags & CarLaneFlags.EndOfPath) != 0;
                bool hasCurve = !isInvalidOrStale &&
                    math.isfinite(lane.m_CurvePosition.y) &&
                    IsAliveEntity(lane.m_Lane) &&
                    EntityManager.HasComponent<Game.Net.Curve>(lane.m_Lane);

                float2 endPosXz = float2.zero;
                if (hasCurve)
                {
                    var curve = EntityManager.GetComponentData<Game.Net.Curve>(lane.m_Lane);
                    endPosXz = MathUtils.Position(curve.m_Bezier, lane.m_CurvePosition.y).xz;
                }

                var sample = new BusNavLaneSample
                {
                    EndPosXz = endPosXz,
                    HasCurveGeometry = hasCurve,
                    IsEndOfPath = isEndOfPath,
                    IsInvalidOrStale = isInvalidOrStale
                };

                if (!acc.TryAddTailFirst(in sample))
                    return 0f;
            }

            return acc.Finish();
        }

        private void CollectStationStopsRecursive(Entity root, SupportedTransportMask mask, List<Entity> outStops, int depth)
        {
            if (depth > 5 || !IsAliveEntity(root))
                return;

            if (EntityManager.HasComponent<Game.Routes.TransportStop>(root) && IsStopSupported(root, mask))
            {
                if (!outStops.Contains(root))
                    outStops.Add(root);
            }

            if (EntityManager.HasBuffer<Game.Objects.SubObject>(root))
            {
                var subObjects = EntityManager.GetBuffer<Game.Objects.SubObject>(root);
                for (int i = 0; i < subObjects.Length; i++)
                    CollectStationStopsRecursive(subObjects[i].m_SubObject, mask, outStops, depth + 1);
            }

            if (EntityManager.HasBuffer<Game.Buildings.InstalledUpgrade>(root))
            {
                var upgrades = EntityManager.GetBuffer<Game.Buildings.InstalledUpgrade>(root);
                for (int i = 0; i < upgrades.Length; i++)
                    CollectStationStopsRecursive(upgrades[i].m_Upgrade, mask, outStops, depth + 1);
            }

            if (EntityManager.HasBuffer<Game.Net.SubNet>(root))
            {
                var subNets = EntityManager.GetBuffer<Game.Net.SubNet>(root);
                for (int i = 0; i < subNets.Length; i++)
                    CollectStationStopsRecursive(subNets[i].m_SubNet, mask, outStops, depth + 1);
            }
        }

        private bool IsStopSupported(Entity stopEntity, SupportedTransportMask mask)
        {
            if (EntityManager.HasComponent<Game.Routes.BusStop>(stopEntity))
                return (mask & SupportedTransportMask.Bus) != 0;
            if (EntityManager.HasComponent<Game.Routes.TramStop>(stopEntity))
                return (mask & SupportedTransportMask.Tram) != 0;
            if (EntityManager.HasComponent<Game.Routes.TrainStop>(stopEntity))
                return (mask & SupportedTransportMask.Train) != 0;
            if (EntityManager.HasComponent<Game.Routes.SubwayStop>(stopEntity))
                return (mask & SupportedTransportMask.Subway) != 0;

            if (!EntityManager.HasComponent<PrefabRef>(stopEntity))
                return false;

            Entity prefab = EntityManager.GetComponentData<PrefabRef>(stopEntity).m_Prefab;
            if (!EntityManager.Exists(prefab) || !EntityManager.HasComponent<TransportStopData>(prefab))
                return false;

            var data = EntityManager.GetComponentData<TransportStopData>(prefab);
            return data.m_PassengerTransport && IsSupportedTransportType(data.m_TransportType, mask);
        }

        private string GetStopKindLabel(Entity stopEntity)
        {
            if (EntityManager.HasComponent<Game.Routes.BusStop>(stopEntity)) return UiText.T("公交", "Bus");
            if (EntityManager.HasComponent<Game.Routes.TramStop>(stopEntity)) return UiText.T("电车", "Tram");
            if (EntityManager.HasComponent<Game.Routes.TrainStop>(stopEntity)) return UiText.T("火车", "Train");
            if (EntityManager.HasComponent<Game.Routes.SubwayStop>(stopEntity)) return UiText.T("地铁", "Metro");
            return UiText.T("站点", "Stop");
        }

        private string GetStationKindLabel(List<Entity> stops)
        {
            int bits = 0;
            for (int i = 0; i < stops.Count; i++)
            {
                if (EntityManager.HasComponent<Game.Routes.BusStop>(stops[i])) bits |= 1;
                if (EntityManager.HasComponent<Game.Routes.TramStop>(stops[i])) bits |= 2;
                if (EntityManager.HasComponent<Game.Routes.SubwayStop>(stops[i])) bits |= 4;
                if (EntityManager.HasComponent<Game.Routes.TrainStop>(stops[i])) bits |= 8;
            }
            return UiText.T(s_StationKindLabels[bits], s_StationKindLabelsEn[bits]);
        }

        private int CountStopRoutes(Entity stopEntity, SupportedTransportMask mask)
        {
            if (!EntityManager.HasBuffer<ConnectedRoute>(stopEntity))
                return 0;

            int count = 0;
            var routes = EntityManager.GetBuffer<ConnectedRoute>(stopEntity);
            for (int i = 0; i < routes.Length; i++)
            {
                Entity wp = routes[i].m_Waypoint;
                if (IsAliveEntity(wp) && EntityManager.HasComponent<Owner>(wp))
                {
                    Entity r = EntityManager.GetComponentData<Owner>(wp).m_Owner;
                    if (IsAliveEntity(r) && TryGetRouteTransportType(r, out TransportType t) && IsSupportedTransportType(t, mask))
                        count++;
                }
            }
            return count;
        }

        private int CountStopsUniqueRoutes(List<Entity> stops, SupportedTransportMask mask)
        {
            var seen = m_UniqueRoutesScratch;
            seen.Clear();
            for (int s = 0; s < stops.Count; s++)
            {
                if (!EntityManager.HasBuffer<ConnectedRoute>(stops[s])) continue;
                var routes = EntityManager.GetBuffer<ConnectedRoute>(stops[s]);
                for (int i = 0; i < routes.Length; i++)
                {
                    Entity wp = routes[i].m_Waypoint;
                    if (IsAliveEntity(wp) && EntityManager.HasComponent<Owner>(wp))
                    {
                        Entity r = EntityManager.GetComponentData<Owner>(wp).m_Owner;
                        if (IsAliveEntity(r) && TryGetRouteTransportType(r, out TransportType t) && IsSupportedTransportType(t, mask))
                            seen.Add(r);
                    }
                }
            }
            return seen.Count;
        }

        private string FormatDistToBoard(float3 boardPos, Entity target)
        {
            if (!EntityManager.HasComponent<Game.Objects.Transform>(target))
                return "";
            float3 pos = EntityManager.GetComponentData<Game.Objects.Transform>(target).m_Position;
            return StreetSignLogicSystem.FormatDistance(math.distance(boardPos.xz, pos.xz));
        }

        private bool TryGetRouteTransportType(Entity routeEntity, out TransportType type)
        {
            type = TransportType.None;
            if (!EntityManager.HasComponent<PrefabRef>(routeEntity))
                return false;

            Entity prefab = EntityManager.GetComponentData<PrefabRef>(routeEntity).m_Prefab;
            if (!EntityManager.Exists(prefab) || !EntityManager.HasComponent<TransportLineData>(prefab))
                return false;

            var lineData = EntityManager.GetComponentData<TransportLineData>(prefab);
            if (!lineData.m_PassengerTransport)
                return false;

            type = lineData.m_TransportType;
            return true;
        }

        private string ResolveWaypointStopName(Entity waypointEntity, out Entity identity)
        {
            identity = waypointEntity;
            if (!IsAliveEntity(waypointEntity))
                return string.Empty;

            if (EntityManager.HasComponent<Connected>(waypointEntity))
            {
                Entity connectedStop = EntityManager.GetComponentData<Connected>(waypointEntity).m_Connected;
                if (IsAliveEntity(connectedStop))
                {
                    Entity station = ResolveStationRoot(connectedStop);
                    identity = station == Entity.Null ? connectedStop : station;
                    if (station != Entity.Null)
                    {
                        string stationName = ResolveEntityName(station);
                        if (!SignLogicHelpers.IsToolOrPlaceholderRouteName(stationName))
                            return stationName;
                    }

                    // QA47: Train/intercity routes often connect to OutsideConnection or Building owners that lack TransportStation
                    Entity namedOwner = ResolveOutsideConnectionOrBuildingOwner(connectedStop);
                    if (namedOwner != Entity.Null) identity = namedOwner;
                    if (namedOwner != Entity.Null)
                    {
                        string ownerName = ResolveEntityName(namedOwner);
                        if (!SignLogicHelpers.IsToolOrPlaceholderRouteName(ownerName))
                            return ownerName;
                    }

                    string stopName = ResolveEntityName(connectedStop);
                    if (!SignLogicHelpers.IsToolOrPlaceholderRouteName(stopName))
                        return stopName;
                }
            }

            return string.Empty;
        }

        private Entity ResolveOutsideConnectionOrBuildingOwner(Entity startEntity)
        {
            Entity cur = startEntity;
            int guard = 0;
            Entity firstBuilding = Entity.Null;

            while (IsAliveEntity(cur) && guard++ < 6)
            {
                if (EntityManager.HasComponent<Game.Objects.OutsideConnection>(cur))
                    return cur;

                if (firstBuilding == Entity.Null && EntityManager.HasComponent<Game.Buildings.Building>(cur))
                    firstBuilding = cur;

                Entity next = Entity.Null;
                if (EntityManager.HasComponent<Owner>(cur))
                    next = EntityManager.GetComponentData<Owner>(cur).m_Owner;
                if (!IsAliveEntity(next) && EntityManager.HasComponent<Attached>(cur))
                    next = EntityManager.GetComponentData<Attached>(cur).m_Parent;

                if (next == cur)
                    break;
                cur = next;
            }

            return firstBuilding;
        }

        private string TryGetCustomEntityName(Entity entity)
        {
            try
            {
                if (IsAliveEntity(entity) && m_NameSystem.TryGetCustomName(entity, out string custom) && !string.IsNullOrWhiteSpace(custom))
                    return custom.Trim();
            }
            catch
            {
            }

            return string.Empty;
        }

        private static SupportedTransportMask ToTransportMask(TransportType type)
        {
            switch (type)
            {
                case TransportType.Bus:    return SupportedTransportMask.Bus;
                case TransportType.Tram:   return SupportedTransportMask.Tram;
                case TransportType.Train:  return SupportedTransportMask.Train;
                case TransportType.Subway: return SupportedTransportMask.Subway;
                default:                   return SupportedTransportMask.None;
            }
        }

        private string ResolveEntityName(Entity entity)
        {
            if (m_EntityNames.TryGet(entity, out string cached))
                return cached;

            string resolved = ResolveEntityNameUncached(entity, out bool cacheable);
            if (cacheable)
                m_EntityNames.Store(entity, resolved);
            return resolved;
        }

        private string ResolveEntityNameUncached(Entity entity, out bool cacheable)
        {
            try
            {
                if (m_NameSystem.TryGetCustomName(entity, out string custom) && !string.IsNullOrWhiteSpace(custom))
                {
                    cacheable = true;
                    return custom;
                }

                string rendered = m_NameSystem.GetRenderedLabelName(entity);
                if (!string.IsNullOrWhiteSpace(rendered))
                {
                    cacheable = true;
                    return rendered;
                }

                cacheable = true;
            }
            catch
            {
                cacheable = false;
            }

            return UiText.F("站点 #{0}", "Stop #{0}", entity.Index);
        }

        private static string GetTransportPrefix(TransportType type)
        {
            switch (type)
            {
                case TransportType.Bus:    return "B";
                case TransportType.Tram:   return "T";
                case TransportType.Train:  return "R";
                case TransportType.Subway: return "M";
                default:                   return "";
            }
        }

        private static int CompareDisplayRows(TransitLineDisplayRow a, TransitLineDisplayRow b)
        {
            int pa = GetStatusPriority(a.Status);
            int pb = GetStatusPriority(b.Status);
            if (pa != pb) return pa.CompareTo(pb);
            int cmp = string.Compare(a.LineNumber, b.LineNumber, StringComparison.OrdinalIgnoreCase);
            if (cmp != 0) return cmp;
            int destCmp = string.Compare(a.OriginDestination, b.OriginDestination, StringComparison.Ordinal);
            if (destCmp != 0) return destCmp;
            int legCmp = a.LegStart.CompareTo(b.LegStart);
            if (legCmp != 0) return legCmp;
            return string.Compare(a.Upcoming, b.Upcoming, StringComparison.Ordinal);
        }

        private static int GetStatusPriority(TransitVehicleStatus status)
        {
            switch (status)
            {
                case TransitVehicleStatus.Boarding:  return 0;
                case TransitVehicleStatus.Arriving:  return 1;
                case TransitVehicleStatus.Departed:  return 2;
                case TransitVehicleStatus.EnRoute:   return 3;
                default:                             return 4;
            }
        }

        private static int ComputeStateHash(ResolvedInfoBoardState state)
        {
            unchecked
            {
                int h = 23;
                h = h * 31 + (state.HasBoundStop ? 1 : 0);
                h = h * 31 + (state.IsAutoMode ? 1 : 0);
                if (!state.HasBoundStop) h = h * 31 + (state.BoundTargets.Count > 0 ? 1 : 0);
                h = h * 31 + (state.StationName?.GetHashCode() ?? 0);
                for (int i = 0; i < state.Rows.Count; i++)
                {
                    var r = state.Rows[i];
                    h = h * 31 + r.RouteEntityIndex;
                    h = h * 31 + (int)r.Transport;
                    h = h * 31 + (r.LineNumber?.GetHashCode() ?? 0);
                    h = h * 31 + (r.OriginDestination?.GetHashCode() ?? 0);
                    h = h * 31 + (r.PortraitDest?.GetHashCode() ?? 0);
                    h = h * 31 + (r.PortraitNext?.GetHashCode() ?? 0);
                    h = h * 31 + (r.PortraitStatus?.GetHashCode() ?? 0);
                    h = h * 31 + (r.PortraitWait?.GetHashCode() ?? 0);
                    h = h * 31 + (r.Passed?.GetHashCode() ?? 0);
                    h = h * 31 + (r.Origin?.GetHashCode() ?? 0);
                    h = h * 31 + (r.Upcoming?.GetHashCode() ?? 0);
                    h = h * 31 + (int)r.Status;
                    h = h * 31 + r.LineColor.r + (r.LineColor.g << 8) + (r.LineColor.b << 16);
                }
                return h;
            }
        }
    }
}
