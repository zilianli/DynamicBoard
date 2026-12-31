using System;
using System.Collections.Generic;
using Colossal.Mathematics;
using Colossal.Serialization.Entities;
using DynamicBoard.Components;
using DynamicBoard.Core;
using Game;
using Game.Buildings;
using Game.Common;
using Game.Net;
using Game.Objects;
using Game.Rendering;
using Game.UI;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace DynamicBoard.Systems
{
    public struct ResolvedFingerpostArm
    {
        public Entity TargetEntity;
        public int TierIndex;
        public ArmDirectionMode DirectionMode;
        public string DirectionLabel;
        public string DisplayName;
        public string CustomLabel;
        public string DistanceText;
        public float DistanceMeters;
        public string StraightDistanceText;
        public float StraightDistanceMeters;
        public bool IsRoadDistance;
        public float WorldYawRadians;
        public bool IsOutOfRange;

        public bool UseCustomStyle;
        public Color32 BgColor;
        public Color32 TextColor;
        public Color32 DistanceColor;
        public BackgroundPattern Pattern;
    }

    /// <summary>
    /// Synchronizes Street Fingerpost target building names, strict <=1km straight-line validity,
    /// automatic re-projection when moved (including via Move It), and true road-network topology
    /// wayfinding directions via SignLogicHelpers.SolveRoadTopology (DB-04, DB-05, DB-13, DB-18).
    /// </summary>
    public partial class StreetSignLogicSystem : GameSystemBase
    {
        private EntityQuery m_StreetSignQuery;
        private EntityQuery m_DirtyStreetSignQuery;
        private EntityQuery m_RoadEdgeQuery;
        private NameSystem m_NameSystem;
        private CameraUpdateSystem m_CameraUpdateSystem;

        private BoardLanguage m_CachedLanguage;
        private readonly Dictionary<Entity, List<ResolvedFingerpostArm>> m_ResolvedCache
            = new Dictionary<Entity, List<ResolvedFingerpostArm>>();
        private readonly Dictionary<Entity, int> m_ContentHashes = new Dictionary<Entity, int>();
        private readonly Dictionary<Entity, float3> m_LastSignPositions = new Dictionary<Entity, float3>();
        private readonly Dictionary<Entity, float> m_NextRefreshTime = new Dictionary<Entity, float>();

        private readonly Dictionary<int, Entity> m_EdgeById = new Dictionary<int, Entity>(256);
        private readonly Dictionary<int, Entity> m_NodeById = new Dictionary<int, Entity>(256);
        private readonly List<TopologyEdgeInfo> m_ConnectedEdgeScratch = new List<TopologyEdgeInfo>(8);
        private Func<int, IReadOnlyList<TopologyEdgeInfo>> m_GetConnectedEdgesCallback;
        private Entity m_CurrentTopologyStartEdge;
        private readonly List<SignLogicHelpers.SignScheduleCandidate> m_ScheduleScratch = new List<SignLogicHelpers.SignScheduleCandidate>(128);
        private readonly List<SignLogicHelpers.SignScheduleCandidate> m_ColdScratch = new List<SignLogicHelpers.SignScheduleCandidate>(32);
        private readonly List<SignLogicHelpers.SignScheduleCandidate> m_DueScratch = new List<SignLogicHelpers.SignScheduleCandidate>(64);
        private readonly List<int> m_SelectedIndicesScratch = new List<int>(16);
        private readonly List<Entity> m_DeadEntityScratch = new List<Entity>();

        private Entity m_SelectedSignEntity = Entity.Null;
        private float m_NextCachePruneTime;
        private float m_NextScheduleCheck;
        // Only check visibility and external moves here. Resolving targets has a separate minute timer.
        private const float kScheduleCheckSeconds = 0.25f;
        private const int kMaxVisibleRefreshesPerFrame = 6;
        private const float kCachePruneInterval = 15.0f;
        private const float kMoveReprojectThresholdSq = 1.0f; // Re-project road edge whenever sign moves > 1m

        protected override void OnCreate()
        {
            base.OnCreate();
            m_NameSystem = World.GetOrCreateSystemManaged<NameSystem>();
            m_CameraUpdateSystem = World.GetOrCreateSystemManaged<CameraUpdateSystem>();
            m_GetConnectedEdgesCallback = GetConnectedEdgesForTopology;

            m_StreetSignQuery = GetEntityQuery(
                ComponentType.ReadWrite<DynamicSignData>(),
                ComponentType.ReadOnly<Game.Objects.Transform>(),
                ComponentType.ReadWrite<StreetSignTarget>(),
                ComponentType.Exclude<Deleted>());

            m_DirtyStreetSignQuery = GetEntityQuery(
                ComponentType.ReadOnly<DynamicSignData>(),
                ComponentType.ReadOnly<StreetSignTarget>(),
                ComponentType.ReadOnly<SignLogicDirtyTag>(),
                ComponentType.Exclude<Deleted>());

            m_RoadEdgeQuery = GetEntityQuery(
                ComponentType.ReadOnly<Game.Net.Edge>(),
                ComponentType.ReadOnly<Game.Net.Curve>(),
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
            m_ResolvedCache.Clear();
            m_ContentHashes.Clear();
            m_LastSignPositions.Clear();
            m_NextRefreshTime.Clear();
            m_EdgeById.Clear();
            m_NodeById.Clear();
            m_ScheduleScratch.Clear();
            m_ColdScratch.Clear();
            m_DueScratch.Clear();
            m_SelectedIndicesScratch.Clear();
            m_DeadEntityScratch.Clear();
            m_SelectedSignEntity = Entity.Null;
            m_NextCachePruneTime = 0f;
            m_NextScheduleCheck = 0f;
        }

        public void SetSelectedSign(Entity signEntity)
        {
            if (m_SelectedSignEntity == signEntity)
                return;

            m_SelectedSignEntity = signEntity;
            if (signEntity != Entity.Null && EntityManager.Exists(signEntity) &&
                EntityManager.HasBuffer<StreetSignTarget>(signEntity) &&
                SignLogicHelpers.NeedsStreetRefresh(m_ResolvedCache.ContainsKey(signEntity),
                    EntityManager.HasComponent<SignLogicDirtyTag>(signEntity), UnityEngine.Time.unscaledTime,
                    m_NextRefreshTime.TryGetValue(signEntity, out float next) ? next : 0f))
            {
                ForceRefreshSign(signEntity);
            }
        }

        protected override void OnUpdate()
        {
            if (Game.SceneFlow.GameManager.instance?.isGameLoading == true)
                return;

            float now = UnityEngine.Time.unscaledTime;

            // Cached arm labels are localized: refresh them all after a panel language change.
            if (m_CachedLanguage != UiText.Effective)
            {
                m_CachedLanguage = UiText.Effective;
                m_NextRefreshTime.Clear();
                m_NextScheduleCheck = 0f;
            }

            if (now >= m_NextCachePruneTime)
            {
                m_NextCachePruneTime = now + kCachePruneInterval;
                PruneDeadSignCaches();
            }

            if (m_StreetSignQuery.IsEmptyIgnoreFilter)
                return;

            bool anyDirty = !m_DirtyStreetSignQuery.IsEmptyIgnoreFilter;
            if (!anyDirty && now < m_NextScheduleCheck)
                return;
            m_NextScheduleCheck = now + kScheduleCheckSeconds;

            Camera cam = m_CameraUpdateSystem != null ? m_CameraUpdateSystem.activeCamera : Camera.main;
            bool hasCam = cam != null;
            float3 camPos = hasCam ? (float3)cam.transform.position : float3.zero;
            float renderDist = Mod.InstanceSetting != null ? Mod.InstanceSetting.RenderDistance : 240f;
            float activeRange = SignLogicHelpers.GetActiveLogicRangeMeters(renderDist);
            float activeRangeSq = activeRange * activeRange;

            m_ScheduleScratch.Clear();

            using (var entities = m_StreetSignQuery.ToEntityArray(Allocator.Temp))
            using (var transforms = m_StreetSignQuery.ToComponentDataArray<Game.Objects.Transform>(Allocator.Temp))
            {
                // RT-06: Ultra-fast distance pre-filter skips distant signs (1.5km+) in microseconds,
                // keeping Selected & Dirty signs immediate and amortizing visible signs across frames!
                for (int i = 0; i < entities.Length; i++)
                {
                    Entity signEntity = entities[i];
                    float distSq = hasCam ? math.distancesq(camPos, transforms[i].m_Position) : float.MaxValue;
                    bool isSelected = signEntity == m_SelectedSignEntity;
                    bool isDirty = anyDirty && EntityManager.HasComponent<SignLogicDirtyTag>(signEntity);

                    if (!isSelected && !isDirty && distSq > activeRangeSq)
                        continue;

                    bool hasCache = m_ResolvedCache.ContainsKey(signEntity);
                    float nextTime = m_NextRefreshTime.TryGetValue(signEntity, out float t) ? t : 0f;
                    // External tools can move the pole without invoking ForceRefreshSign.
                    if (hasCache && m_LastSignPositions.TryGetValue(signEntity, out float3 previous) &&
                        math.distancesq(previous, transforms[i].m_Position) > kMoveReprojectThresholdSq)
                        nextTime = 0f;
                    if (!SignLogicHelpers.NeedsStreetRefresh(hasCache, isDirty, now, nextTime))
                        continue;

                    m_ScheduleScratch.Add(new SignLogicHelpers.SignScheduleCandidate
                    {
                        Index = i,
                        DistanceSq = distSq,
                        IsSelected = isSelected,
                        IsDirty = isDirty,
                        HasCache = hasCache,
                        NextRefreshTime = nextTime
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

                // Drain cold/overdue batches on consecutive frames, still respecting the frame budget.
                if (m_SelectedIndicesScratch.Count < m_ScheduleScratch.Count)
                    m_NextScheduleCheck = now;

                for (int k = 0; k < m_SelectedIndicesScratch.Count; k++)
                {
                    Entity signEntity = entities[m_SelectedIndicesScratch[k]];
                    var signData = EntityManager.GetComponentData<DynamicSignData>(signEntity);
                    if (signData.Mode != SignMode.StreetFingerpost)
                        continue;

                    if (anyDirty && EntityManager.HasComponent<SignLogicDirtyTag>(signEntity))
                        EntityManager.RemoveComponent<SignLogicDirtyTag>(signEntity);

                    RefreshSign(signEntity, ref signData);
                    m_NextRefreshTime[signEntity] = now + SignLogicHelpers.StreetRefreshSeconds;
                }
            }
        }

        public void ForceRefreshSign(Entity signEntity)
        {
            if (!EntityManager.Exists(signEntity) || !EntityManager.HasComponent<DynamicSignData>(signEntity))
                return;

            var signData = EntityManager.GetComponentData<DynamicSignData>(signEntity);
            if (signData.Mode != SignMode.StreetFingerpost)
                return;

            if (EntityManager.HasComponent<SignLogicDirtyTag>(signEntity))
                EntityManager.RemoveComponent<SignLogicDirtyTag>(signEntity);

            float now = UnityEngine.Time.unscaledTime;
            RefreshSign(signEntity, ref signData);
            m_NextRefreshTime[signEntity] = now + SignLogicHelpers.StreetRefreshSeconds;
            if (!EntityManager.HasComponent<SignDirtyTag>(signEntity))
            {
                EntityManager.AddComponent<SignDirtyTag>(signEntity);
            }
        }

        public bool TryGetResolvedArms(Entity signEntity, out List<ResolvedFingerpostArm> arms)
        {
            return m_ResolvedCache.TryGetValue(signEntity, out arms);
        }

        public void RemoveFromCache(Entity signEntity)
        {
            m_ResolvedCache.Remove(signEntity);
            m_ContentHashes.Remove(signEntity);
            m_LastSignPositions.Remove(signEntity);
            m_NextRefreshTime.Remove(signEntity);
            if (m_SelectedSignEntity == signEntity)
                m_SelectedSignEntity = Entity.Null;
        }

        private bool IsAliveEntity(Entity e)
        {
            return e != Entity.Null && EntityManager.Exists(e) && !EntityManager.HasComponent<Deleted>(e);
        }

        private void PruneDeadSignCaches()
        {
            if (m_SelectedSignEntity != Entity.Null && !IsAliveEntity(m_SelectedSignEntity))
                m_SelectedSignEntity = Entity.Null;

            m_DeadEntityScratch.Clear();
            foreach (var kv in m_ResolvedCache)
            {
                if (!IsAliveEntity(kv.Key))
                    m_DeadEntityScratch.Add(kv.Key);
            }
            for (int i = 0; i < m_DeadEntityScratch.Count; i++)
            {
                Entity dead = m_DeadEntityScratch[i];
                m_ResolvedCache.Remove(dead);
                m_ContentHashes.Remove(dead);
                m_LastSignPositions.Remove(dead);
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
                m_LastSignPositions.Remove(dead);
            }
        }

        public bool TryAddTargetBuilding(Entity signEntity, Entity buildingEntity, out string error)
        {
            error = null;
            if (!EntityManager.Exists(signEntity) || !EntityManager.HasBuffer<StreetSignTarget>(signEntity))
            {
                error = UiText.T("未选中有效的街牌实体", "No valid street sign selected");
                return false;
            }

            if (!EntityManager.Exists(buildingEntity) ||
                EntityManager.HasComponent<Deleted>(buildingEntity) ||
                !EntityManager.HasComponent<Game.Objects.Transform>(buildingEntity))
            {
                error = UiText.T("目标建筑无效", "Invalid target building");
                return false;
            }

            var signTransform = EntityManager.GetComponentData<Game.Objects.Transform>(signEntity);
            var targetTransform = EntityManager.GetComponentData<Game.Objects.Transform>(buildingEntity);
            float dist = math.distance(signTransform.m_Position.xz, targetTransform.m_Position.xz);
            if (!SignLogicHelpers.IsStreetTargetInRange(dist))
            {
                error = UiText.F("目标直线距离 {0} 超出最大 1km 限制", "Target is {0} away, over the 1 km maximum", SignLogicHelpers.FormatDistance(dist, streetLimit: true));
                return false;
            }

            var buffer = EntityManager.GetBuffer<StreetSignTarget>(signEntity);
            if (buffer.Length >= StreetSignTarget.kMaxTargets)
            {
                error = UiText.F("单根街牌最多支持 {0} 个目标建筑", "A street sign supports at most {0} target buildings", StreetSignTarget.kMaxTargets);
                return false;
            }

            for (int i = 0; i < buffer.Length; i++)
            {
                if (buffer[i].TargetEntity == buildingEntity)
                {
                    error = UiText.T("该建筑已在当前街牌列表中", "This building is already on the sign");
                    return false;
                }
            }

            buffer.Add(new StreetSignTarget
            {
                TargetEntity = buildingEntity,
                TierIndex = (byte)buffer.Length,
                DirectionMode = ArmDirectionMode.AutoRoadParallel,
                CustomLabel = default,
                UseCustomStyle = 0,
                ArmBgColor = new Color32(24, 28, 36, 255),
                ArmTextColor = new Color32(248, 250, 252, 255),
                ArmDistanceColor = new Color32(148, 163, 184, 255),
                ArmPattern = BackgroundPattern.None,
                CachedDistanceMeters = dist,
                CachedWorldYawRadians = GetPoleRoadYaw(signTransform.m_Rotation),
                IsValid = 1
            });

            ForceRefreshSign(signEntity);
            return true;
        }

        public void RemoveTargetAt(Entity signEntity, int index)
        {
            if (!EntityManager.Exists(signEntity) || !EntityManager.HasBuffer<StreetSignTarget>(signEntity))
                return;

            var buffer = EntityManager.GetBuffer<StreetSignTarget>(signEntity);
            if (index < 0 || index >= buffer.Length)
                return;

            buffer.RemoveAt(index);
            for (int i = 0; i < buffer.Length; i++)
            {
                var item = buffer[i];
                item.TierIndex = (byte)i;
                buffer[i] = item;
            }

            ForceRefreshSign(signEntity);
        }

        public void MoveTargetTier(Entity signEntity, int index, int delta)
        {
            if (!EntityManager.Exists(signEntity) || !EntityManager.HasBuffer<StreetSignTarget>(signEntity))
                return;

            var buffer = EntityManager.GetBuffer<StreetSignTarget>(signEntity);
            int targetIdx = index + delta;
            if (index < 0 || index >= buffer.Length || targetIdx < 0 || targetIdx >= buffer.Length)
                return;

            var a = buffer[index];
            var b = buffer[targetIdx];
            a.TierIndex = (byte)targetIdx;
            b.TierIndex = (byte)index;
            buffer[index] = b;
            buffer[targetIdx] = a;

            ForceRefreshSign(signEntity);
        }

        public void CycleTargetDirectionMode(Entity signEntity, int index)
        {
            if (!EntityManager.Exists(signEntity) || !EntityManager.HasBuffer<StreetSignTarget>(signEntity))
                return;

            var buffer = EntityManager.GetBuffer<StreetSignTarget>(signEntity);
            if (index < 0 || index >= buffer.Length)
                return;

            var item = buffer[index];
            int next = ((int)item.DirectionMode + 1) % 6;
            item.DirectionMode = (ArmDirectionMode)next;
            buffer[index] = item;

            ForceRefreshSign(signEntity);
        }

        public bool SetTargetDirectionMode(Entity signEntity, int index, int mode)
        {
            if (!EntityManager.Exists(signEntity) || !EntityManager.HasBuffer<StreetSignTarget>(signEntity))
                return false;

            var buffer = EntityManager.GetBuffer<StreetSignTarget>(signEntity);
            if (index < 0 || index >= buffer.Length) return false;
            var item = buffer[index];
            if (!BoardInput.TrySetDirection(ref item, mode)) return false;
            buffer[index] = item;
            ForceRefreshSign(signEntity);
            return true;
        }

        public void SetTargetCustomLabel(Entity signEntity, int index, string customLabel)
        {
            if (!EntityManager.Exists(signEntity) || !EntityManager.HasBuffer<StreetSignTarget>(signEntity))
                return;

            var buffer = EntityManager.GetBuffer<StreetSignTarget>(signEntity);
            if (index < 0 || index >= buffer.Length)
                return;

            var item = buffer[index];
            // DB-14: UTF-8 byte-safe truncation for FixedString64Bytes (61 bytes payload)
            string safe = SignLogicHelpers.TruncateUtf8Bytes(customLabel?.Trim() ?? string.Empty, 61);
            item.CustomLabel = new FixedString64Bytes(safe);
            buffer[index] = item;

            ForceRefreshSign(signEntity);
        }

        public void SetTargetArmCustomStyle(
            Entity signEntity,
            int index,
            bool? useCustom = null,
            Color32? bgColor = null,
            Color32? textColor = null,
            Color32? distColor = null,
            BackgroundPattern? pattern = null)
        {
            if (!EntityManager.Exists(signEntity) || !EntityManager.HasBuffer<StreetSignTarget>(signEntity))
                return;

            var buffer = EntityManager.GetBuffer<StreetSignTarget>(signEntity);
            if (index < 0 || index >= buffer.Length)
                return;

            var item = buffer[index];
            if (useCustom.HasValue) item.UseCustomStyle = useCustom.Value ? (byte)1 : (byte)0;
            if (bgColor.HasValue) { item.ArmBgColor = bgColor.Value; item.UseCustomStyle = 1; }
            if (textColor.HasValue) { item.ArmTextColor = textColor.Value; item.UseCustomStyle = 1; }
            if (distColor.HasValue) { item.ArmDistanceColor = distColor.Value; item.UseCustomStyle = 1; }
            if (pattern.HasValue) { item.ArmPattern = pattern.Value; item.UseCustomStyle = 1; }
            buffer[index] = item;

            ForceRefreshSign(signEntity);
        }

        private void RefreshSign(Entity signEntity, ref DynamicSignData signData)
        {
            var signTransform = EntityManager.GetComponentData<Game.Objects.Transform>(signEntity);
            float poleYaw = GetPoleRoadYaw(signTransform.m_Rotation);
            var buffer = EntityManager.GetBuffer<StreetSignTarget>(signEntity);

            // DB-13 + RT-06: Detect actual sign movement (via UI nudge, Move tool, or Move It) without triggering
            // a redundant full-city road scan on cold load when the persisted RoadEdge is already valid!
            bool hasLastPos = m_LastSignPositions.TryGetValue(signEntity, out float3 lastPos);
            bool signMoved = hasLastPos && math.distancesq(lastPos, signTransform.m_Position) > kMoveReprojectThresholdSq;
            m_LastSignPositions[signEntity] = signTransform.m_Position;

            Entity startEdge = signData.RoadEdge;
            float startT = signData.RoadCurvePosition;
            bool edgeInvalid = !IsValidTraversableEdge(startEdge);

            if (edgeInvalid || signMoved)
            {
                if (TryFindNearestRoadEdge(signTransform.m_Position, 35f, out Entity nearestEdge, out float nearestT))
                {
                    startEdge = nearestEdge;
                    startT = nearestT;
                    if (signData.RoadEdge != startEdge || math.abs(signData.RoadCurvePosition - startT) > 0.005f)
                    {
                        signData.RoadEdge = startEdge;
                        signData.RoadCurvePosition = startT;
                        EntityManager.SetComponentData(signEntity, signData);
                    }
                }
                else
                {
                    startEdge = Entity.Null;
                    startT = 0.5f;
                    if (signData.RoadEdge != Entity.Null || math.abs(signData.RoadCurvePosition - 0.5f) > 0.005f)
                    {
                        signData.RoadEdge = Entity.Null;
                        signData.RoadCurvePosition = 0.5f;
                        EntityManager.SetComponentData(signEntity, signData);
                    }
                }
            }

            if (!m_ResolvedCache.TryGetValue(signEntity, out List<ResolvedFingerpostArm> list))
            {
                list = new List<ResolvedFingerpostArm>(StreetSignTarget.kMaxTargets);
                m_ResolvedCache[signEntity] = list;
            }
            list.Clear();

            bool bufferChanged = false;
            int hash = 17;

            for (int i = buffer.Length - 1; i >= 0; i--)
            {
                var entry = buffer[i];
                if (entry.TargetEntity == Entity.Null ||
                    !EntityManager.Exists(entry.TargetEntity) ||
                    EntityManager.HasComponent<Deleted>(entry.TargetEntity) ||
                    !EntityManager.HasComponent<Game.Objects.Transform>(entry.TargetEntity))
                {
                    buffer.RemoveAt(i);
                    bufferChanged = true;
                }
            }

            for (int i = 0; i < buffer.Length; i++)
            {
                var entry = buffer[i];
                if (entry.TierIndex != i)
                {
                    entry.TierIndex = (byte)i;
                    bufferChanged = true;
                }

                var targetPos = EntityManager.GetComponentData<Game.Objects.Transform>(entry.TargetEntity).m_Position;
                float2 delta = targetPos.xz - signTransform.m_Position.xz;
                float straightDist = math.length(delta);
                float targetBearing = straightDist > 0.01f ? math.atan2(delta.x, delta.y) : poleYaw;

                // DB-13: Strict 1000m straight-line validity (non-destructive: moving back within 1km restores automatically!)
                bool inRange = SignLogicHelpers.IsStreetTargetInRange(straightDist);

                float displayDist = straightDist;
                bool isRoadDist = false;
                float resolvedYaw;

                if (inRange &&
                    entry.DirectionMode == ArmDirectionMode.AutoRoadParallel &&
                    IsValidTraversableEdge(startEdge) &&
                    TrySolveRoadTopology(startEdge, startT, entry.TargetEntity, targetPos, out float topoYaw, out float topoDist))
                {
                    resolvedYaw = topoYaw;
                    displayDist = topoDist;
                    isRoadDist = true;
                }
                else
                {
                    resolvedYaw = ComputeRoadAlignedYaw(poleYaw, targetBearing, entry.DirectionMode);
                }

                entry.IsValid = inRange ? (byte)1 : (byte)0;
                entry.CachedDistanceMeters = displayDist;
                entry.CachedWorldYawRadians = resolvedYaw;
                buffer[i] = entry;

                string custom = entry.CustomLabel.ToString();
                string displayName = !string.IsNullOrWhiteSpace(custom)
                    ? custom
                    : ResolveBuildingDisplayName(entry.TargetEntity);

                string straightDistText = SignLogicHelpers.FormatDistance(straightDist, streetLimit: true);
                string distText = !inRange ? UiText.F("超距({0})", "Too far ({0})", straightDistText)
                    : isRoadDist ? FormatDistance(displayDist) : straightDistText;

                list.Add(new ResolvedFingerpostArm
                {
                    TargetEntity = entry.TargetEntity,
                    TierIndex = i,
                    DirectionMode = entry.DirectionMode,
                    DirectionLabel = GetDirectionModeLabel(entry.DirectionMode),
                    DisplayName = displayName,
                    CustomLabel = custom,
                    DistanceText = distText,
                    DistanceMeters = displayDist,
                    StraightDistanceText = straightDistText,
                    StraightDistanceMeters = straightDist,
                    IsRoadDistance = isRoadDist,
                    WorldYawRadians = resolvedYaw,
                    IsOutOfRange = !inRange,
                    UseCustomStyle = entry.UseCustomStyle != 0,
                    BgColor = entry.ArmBgColor,
                    TextColor = entry.ArmTextColor,
                    DistanceColor = entry.ArmDistanceColor,
                    Pattern = entry.ArmPattern
                });

                unchecked
                {
                    hash = hash * 31 + i;
                    hash = hash * 31 + (inRange ? 1 : 0);
                    hash = hash * 31 + (int)entry.DirectionMode;
                    hash = hash * 31 + (displayName?.GetHashCode() ?? 0);
                    hash = hash * 31 + distText.GetHashCode();
                    hash = hash * 31 + Mathf.RoundToInt(resolvedYaw * 100f);
                    hash = hash * 31 + entry.UseCustomStyle;
                    hash = hash * 31 + entry.ArmBgColor.r + (entry.ArmBgColor.g << 8) + (entry.ArmBgColor.b << 16);
                    hash = hash * 31 + entry.ArmTextColor.r + (entry.ArmTextColor.g << 8) + (entry.ArmTextColor.b << 16);
                    hash = hash * 31 + entry.ArmDistanceColor.r + (entry.ArmDistanceColor.g << 8) + (entry.ArmDistanceColor.b << 16);
                    hash = hash * 31 + (int)entry.ArmPattern;
                }
            }

            if (bufferChanged || !m_ContentHashes.TryGetValue(signEntity, out int oldHash) || oldHash != hash)
            {
                m_ContentHashes[signEntity] = hash;
                signData.ContentRevision++;
                EntityManager.SetComponentData(signEntity, signData);
                // DB-04: ContentRevision bump is sufficient for SignRenderSystem when within view range;
                // never force SignDirtyTag onto out-of-range signs!
            }
        }

        /// <summary>
        /// DB-05: Solves road-network topology using SignLogicHelpers.SolveRoadTopology (pure, unit-tested solver).
        /// </summary>
        private bool TrySolveRoadTopology(
            Entity startEdge,
            float startT,
            Entity targetBuilding,
            float3 targetPos,
            out float outYawRadians,
            out float outRoadDistance)
        {
            outYawRadians = 0f;
            outRoadDistance = 0f;

            Entity goalEdge = Entity.Null;
            float goalT = 0.5f;

            if (EntityManager.HasComponent<Building>(targetBuilding))
            {
                var bldg = EntityManager.GetComponentData<Building>(targetBuilding);
                if (IsValidTraversableEdge(bldg.m_RoadEdge))
                {
                    goalEdge = bldg.m_RoadEdge;
                    goalT = math.clamp(bldg.m_CurvePosition, 0f, 1f);
                }
            }

            if (goalEdge == Entity.Null)
            {
                if (!TryFindNearestRoadEdge(targetPos, 45f, out goalEdge, out goalT))
                    return false;
            }

            m_EdgeById.Clear();
            m_NodeById.Clear();

            TopologyEdgeInfo startInfo = RegisterEdge(startEdge);
            TopologyEdgeInfo goalInfo = RegisterEdge(goalEdge);

            m_CurrentTopologyStartEdge = startEdge;
            TopologySolveResult res = SignLogicHelpers.SolveRoadTopology(
                startInfo,
                startT,
                goalInfo,
                goalT,
                m_GetConnectedEdgesCallback);

            if (!res.Found)
                return false;

            outRoadDistance = res.TotalDistance;

            if (res.CornerExitEdgeId >= 0 &&
                m_EdgeById.TryGetValue(res.CornerExitEdgeId, out Entity exitEdge) &&
                EntityManager.HasComponent<Game.Net.Curve>(exitEdge))
            {
                var exitCurve = EntityManager.GetComponentData<Game.Net.Curve>(exitEdge);
                float sampleT = res.CornerExitFromStart ? 0.05f : 0.95f;
                outYawRadians = GetEdgeTangentYaw(exitCurve, sampleT, res.CornerExitFromStart);
            }
            else
            {
                var startCurve = EntityManager.GetComponentData<Game.Net.Curve>(startEdge);
                outYawRadians = GetEdgeTangentYaw(startCurve, startT, res.FirstStepToEnd);
            }

            return true;
        }

        private IReadOnlyList<TopologyEdgeInfo> GetConnectedEdgesForTopology(int nodeId)
        {
            var scratchConnected = m_ConnectedEdgeScratch;
            scratchConnected.Clear();
            if (!m_NodeById.TryGetValue(nodeId, out Entity nodeEntity) ||
                nodeEntity == Entity.Null || !EntityManager.Exists(nodeEntity) ||
                !EntityManager.HasBuffer<ConnectedEdge>(nodeEntity))
            {
                return scratchConnected;
            }

            var connected = EntityManager.GetBuffer<ConnectedEdge>(nodeEntity);
            Entity startEdge = m_CurrentTopologyStartEdge;
            for (int i = 0; i < connected.Length; i++)
            {
                Entity e = connected[i].m_Edge;
                if (e == startEdge || !IsValidTraversableEdge(e))
                    continue;
                scratchConnected.Add(RegisterEdge(e));
            }
            return scratchConnected;
        }

        private TopologyEdgeInfo RegisterEdge(Entity edge)
        {
            var edgeData = EntityManager.GetComponentData<Game.Net.Edge>(edge);
            var curve = EntityManager.GetComponentData<Game.Net.Curve>(edge);
            m_EdgeById[edge.Index] = edge;
            if (edgeData.m_Start != Entity.Null) m_NodeById[edgeData.m_Start.Index] = edgeData.m_Start;
            if (edgeData.m_End != Entity.Null) m_NodeById[edgeData.m_End.Index] = edgeData.m_End;

            // DB-13: Slightly prefer pedestrian-accessible streets/pathways over vehicle-only highways
            float effectiveLen = math.max(1f, curve.m_Length);
            if (!HasPedestrianAccess(edge))
                effectiveLen *= 2.5f;

            return new TopologyEdgeInfo
            {
                EdgeId = edge.Index,
                StartNodeId = edgeData.m_Start != Entity.Null ? edgeData.m_Start.Index : -1,
                EndNodeId = edgeData.m_End != Entity.Null ? edgeData.m_End.Index : -1,
                Length = effectiveLen
            };
        }

        private bool HasPedestrianAccess(Entity edge)
        {
            if (EntityManager.HasBuffer<SubLane>(edge))
            {
                var lanes = EntityManager.GetBuffer<SubLane>(edge);
                for (int i = 0; i < lanes.Length; i++)
                {
                    Entity lane = lanes[i].m_SubLane;
                    if (EntityManager.Exists(lane) && EntityManager.HasComponent<PedestrianLane>(lane))
                        return true;
                }
            }
            return false;
        }

        private bool IsValidTraversableEdge(Entity edge)
        {
            if (edge == Entity.Null || !EntityManager.Exists(edge) || EntityManager.HasComponent<Deleted>(edge))
                return false;
            if (!EntityManager.HasComponent<Game.Net.Edge>(edge) || !EntityManager.HasComponent<Game.Net.Curve>(edge))
                return false;

            if (HasPedestrianAccess(edge))
                return true;

            if (EntityManager.HasComponent<Road>(edge))
                return true;

            return false;
        }

        private bool TryFindNearestRoadEdge(float3 worldPos, float maxRadius, out Entity bestEdge, out float bestT)
        {
            bestEdge = Entity.Null;
            bestT = 0.5f;
            if (m_RoadEdgeQuery.IsEmptyIgnoreFilter)
                return false;

            float bestDist = maxRadius;
            using (var edges = m_RoadEdgeQuery.ToEntityArray(Allocator.Temp))
            using (var curves = m_RoadEdgeQuery.ToComponentDataArray<Game.Net.Curve>(Allocator.Temp))
            {
                for (int i = 0; i < edges.Length; i++)
                {
                    var curve = curves[i];
                    float3 mid = MathUtils.Position(curve.m_Bezier, 0.5f);
                    float maxBound = curve.m_Length * 0.55f + bestDist;
                    if (math.distancesq(worldPos.xz, mid.xz) > maxBound * maxBound)
                        continue;

                    Entity e = edges[i];
                    if (!IsValidTraversableEdge(e))
                        continue;

                    float d = MathUtils.Distance(curve.m_Bezier.xz, worldPos.xz, out float t);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestEdge = e;
                        bestT = math.clamp(t, 0f, 1f);
                    }
                }
            }

            return bestEdge != Entity.Null;
        }

        private static float GetEdgeTangentYaw(Game.Net.Curve curve, float t, bool forwardAlongCurve)
        {
            float3 tangent = MathUtils.Tangent(curve.m_Bezier, math.clamp(t, 0.01f, 0.99f));
            float2 dir = math.normalizesafe(tangent.xz, new float2(0f, 1f));
            if (!forwardAlongCurve) dir = -dir;
            return math.atan2(dir.x, dir.y);
        }

        public static float ComputeRoadAlignedYaw(float poleYaw, float targetWorldYaw, ArmDirectionMode mode)
        {
            float rel = WrapAngleRadians(targetWorldYaw - poleYaw);

            switch (mode)
            {
                case ArmDirectionMode.RoadForward:
                    return poleYaw;

                case ArmDirectionMode.RoadBackward:
                    return poleYaw + math.PI;

                case ArmDirectionMode.TurnLeft:
                    return poleYaw - math.PI * 0.5f;

                case ArmDirectionMode.TurnRight:
                    return poleYaw + math.PI * 0.5f;

                case ArmDirectionMode.AutoRoadOrthogonal:
                {
                    float snappedQuarter = math.round(rel / (math.PI * 0.5f)) * (math.PI * 0.5f);
                    return poleYaw + snappedQuarter;
                }

                case ArmDirectionMode.AutoRoadParallel:
                default:
                    return math.cos(rel) >= 0f ? poleYaw : (poleYaw + math.PI);
            }
        }

        public static string GetDirectionModeLabel(ArmDirectionMode mode)
        {
            switch (mode)
            {
                case ArmDirectionMode.AutoRoadParallel:   return UiText.T("拓扑", "Route");
                case ArmDirectionMode.AutoRoadOrthogonal: return UiText.T("四向", "4-way");
                case ArmDirectionMode.RoadForward:        return UiText.T("前向", "Ahead");
                case ArmDirectionMode.RoadBackward:       return UiText.T("后向", "Back");
                case ArmDirectionMode.TurnLeft:           return UiText.T("左转", "Turn left");
                case ArmDirectionMode.TurnRight:          return UiText.T("右转", "Turn right");
                default:                                  return UiText.T("拓扑", "Route");
            }
        }

        private static float GetPoleRoadYaw(quaternion q)
        {
            float3 fwd = math.mul(q, new float3(0f, 0f, 1f));
            return math.atan2(fwd.x, fwd.z);
        }

        private static float WrapAngleRadians(float angle)
        {
            while (angle > math.PI) angle -= math.PI * 2f;
            while (angle < -math.PI) angle += math.PI * 2f;
            return angle;
        }

        public string ResolveBuildingDisplayName(Entity entity)
        {
            try
            {
                if (m_NameSystem.TryGetCustomName(entity, out string custom) && !string.IsNullOrWhiteSpace(custom))
                    return custom;

                string rendered = m_NameSystem.GetRenderedLabelName(entity);
                if (!string.IsNullOrWhiteSpace(rendered))
                    return rendered;
            }
            catch
            {
            }

            return UiText.F("建筑 #{0}", "Building #{0}", entity.Index);
        }

        public static string FormatDistance(float meters)
            => SignLogicHelpers.FormatDistance(meters);
    }
}
