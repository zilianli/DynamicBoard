using System;
using System.Collections.Generic;
using Colossal.Serialization.Entities;
using DynamicBoard.Components;
using DynamicBoard.Core;
using DynamicBoard.Rendering;
using Game;
using Game.Common;
using Game.Objects;
using Game.Rendering;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace DynamicBoard.Systems
{
    public struct PlacementPreviewState
    {
        public bool Active;
        public SignMode Mode;
        public BoardSize Size;
        public int WallWidthCm;
        public MountType Mount;
        public StreetArmShape StreetArmShape;
        public PanelShape PanelShape;
        public bool ShowFrame;
        public StandStyle StandStyle;
        public float3 Position;
        public quaternion Rotation;
        public float3 SurfaceNormal;
        public float SupportExtension;
        public bool IsValid;
    }

    /// <summary>
    /// Renders all DynamicBoard signs and placement previews directly into CS2's HDRP pipeline
    /// via Graphics.RenderMesh with renderingLayerMask = 1u (Light Layer 0 ONLY, zero Decal Layers!)
    /// and per-sign Material instances (100% SRP-Batcher safe, zero MPB texture collisions).
    /// </summary>
    public partial class SignRenderSystem : GameSystemBase
    {
        private sealed class EntityRenderCache
        {
            public SignMode Mode;
            public uint BakedRevision;
            public DynamicTextureBaker.ClockTile Clock;
            public int InfoBoardMaterialVersion;
            public SignLogicHelpers.DepartureDonorWindow DepartureWindow;
            public FarShareFallbackRecord LastFarShare;
            public readonly List<BoardingRowProof> BakedBoardingProofs = new List<BoardingRowProof>(2);
            public readonly List<BoardingRowProof> DisplayedBoardingProofs = new List<BoardingRowProof>(2);
            public uint StaleBoardingDeferRevision;
            public float StaleBoardingDeferStartTime = -1f;
            public int Page, PageCount, AdIndex, AdCount;
            public DynamicTextureBaker.DirectionHistory History;
            public DynamicTextureBaker.QueueRotation Rotation;
            public (int route,int version,int leg,TransitVehicleStatus status) QueueFocus;
            public int QueueResume;
            public bool QueueRetry;
            public float ReadingSince;
            public (int route,int version,int leg,int page)? QueueReading;
            public float NextAd, AdPeriod;
            public float PageStart, NextPage, NextMotion;
            public float PriorityUntil;
            public bool HasMarquee;
            public DynamicTextureBaker.MotionBands Bands;
            public float MotionDistance, LastMotion;
            public Action<int,int,int,int,Color32[]> SubmitBand;
            private void Submit(int x,int y,int width,int height,Color32[] pixels)
                => InfoBoardTexture.SetPixels32(x,y,width,height,pixels);
            public bool AdvanceAd(DynamicTextureBaker baker,SignStyleData style,float now)
            {
                if (SubmitBand==null) SubmitBand=Submit;
                int next=(AdIndex+1)%AdCount;
                if (!baker.TryUpdateAd(style,InfoBoardTexture.width,InfoBoardTexture.height,next,AdCount,SubmitBand))
                    return false;
                InfoBoardTexture.Apply(updateMipmaps:true,makeNoLongerReadable:false);
                InfoBoardMaterialVersion++;
                ResetFarShareToOwnScreen();
                AdIndex=next;
                NextAd=now+AdPeriod;
                return true;
            }

            public void EnsureSubmit() { if (SubmitBand == null) SubmitBand = Submit; }
            public void BeginMotion()
            {
                if (SubmitBand == null) SubmitBand=Submit;
                Bands=new DynamicTextureBaker.MotionBands();
                LastFarShare = default;
                SyncDisplayedBoardingFromBaked();
            }
            public void ResetFarShareToOwnScreen()
            {
                LastFarShare = default;
                SyncDisplayedBoardingFromBaked();
            }
            public void SyncDisplayedBoardingFromBaked()
            {
                DisplayedBoardingProofs.Clear();
                for (int i = 0; i < BakedBoardingProofs.Count; i++)
                    DisplayedBoardingProofs.Add(BakedBoardingProofs[i]);
            }
            public void EndMotion()
            {
                Bands?.Release();
                Bands = null;
            }
            public byte PlaybackMode;
            public int BakedAssetGeneration;
            public float LastSeenTime;

            public Material FrameMaterial;
            public Texture2D InfoBoardTexture;
            public Material InfoBoardMaterial;

            public readonly Texture2D[] ArmRightTipTextures = new Texture2D[StreetSignTarget.kMaxTargets];
            public readonly Texture2D[] ArmLeftTipTextures = new Texture2D[StreetSignTarget.kMaxTargets];
            public readonly Material[] ArmRightMaterials = new Material[StreetSignTarget.kMaxTargets];
            public readonly Material[] ArmLeftMaterials = new Material[StreetSignTarget.kMaxTargets];
            public int BakedArmCount;
            // A rebake can be deferred by the frame budget. Keep the direction paired
            // with the label that is actually on the two textures, even after reordering.
            public float[] BakedArmYaw;
            public bool HasBakedStreetStyle;
            public StreetSignGlobalVisualKey BakedStreetGlobalStyle;
            public readonly StreetArmSlotVisualKey[] BakedArmVisualKeys = new StreetArmSlotVisualKey[StreetSignTarget.kMaxTargets];
            public readonly bool[] BakedArmVisualValid = new bool[StreetSignTarget.kMaxTargets];

            public void ReleaseTexturesAndMaterials()
            {
                if (FrameMaterial != null) { UnityEngine.Object.Destroy(FrameMaterial); FrameMaterial = null; }
                if (InfoBoardTexture != null) { UnityEngine.Object.Destroy(InfoBoardTexture); InfoBoardTexture = null; }
                if (InfoBoardMaterial != null) { UnityEngine.Object.Destroy(InfoBoardMaterial); InfoBoardMaterial = null; }

                ReleaseArmSlotsFrom(0);
                BakedArmCount = 0;
                BakedRevision = 0;
                InfoBoardMaterialVersion = 0;
                DepartureWindow = default;
                LastFarShare = default;
                BakedBoardingProofs.Clear();
                DisplayedBoardingProofs.Clear();
                StaleBoardingDeferRevision = 0;
                StaleBoardingDeferStartTime = -1f;
                HasBakedStreetStyle = false;
                BakedStreetGlobalStyle = default;
                Page = PageCount = AdIndex = AdCount = 0;
                QueueFocus = default;
                PriorityUntil = 0f;
                History = null;
                Rotation = null;
                QueueResume = 0;
                QueueRetry = false;
                ReadingSince = 0;
                QueueReading = null;
                HasMarquee = false;
                EndMotion();
                BakedAssetGeneration = -1;
            }

            public void ReleaseArmSlotsFrom(int first)
            {
                for (int i = first; i < StreetSignTarget.kMaxTargets; i++)
                {
                    if (ArmRightTipTextures[i] != null) { UnityEngine.Object.Destroy(ArmRightTipTextures[i]); ArmRightTipTextures[i] = null; }
                    if (ArmLeftTipTextures[i] != null) { UnityEngine.Object.Destroy(ArmLeftTipTextures[i]); ArmLeftTipTextures[i] = null; }
                    if (ArmRightMaterials[i] != null) { UnityEngine.Object.Destroy(ArmRightMaterials[i]); ArmRightMaterials[i] = null; }
                    if (ArmLeftMaterials[i] != null) { UnityEngine.Object.Destroy(ArmLeftMaterials[i]); ArmLeftMaterials[i] = null; }
                    BakedArmVisualKeys[i] = default;
                    BakedArmVisualValid[i] = false;
                    if (BakedArmYaw != null && i < BakedArmYaw.Length)
                        BakedArmYaw[i] = float.NaN;
                }

            }
        }

        private sealed class StagedBoardingSlot
        {
            public readonly List<(int,int,int)> RotationKeys = new List<(int,int,int)>(8);
            public DynamicTextureBaker.SecondRowStop RotationStop;
            public DynamicTextureBaker.BoardingGroup BoardingGroup;
            public (int route,int version,int leg,int page)? DisplayedDirection;
            public bool InUse;
            public Entity TargetEntity;
            public EntityRenderCache TargetCache;
            public uint TargetRevision;
            public DynamicTextureBaker.ClockTile Clock;
            public int TargetAssetGeneration;

            public Texture2D Texture;
            public Material Material;
            public DynamicTextureBaker.MotionBands Bands;

            public int Page, PageCount, AdIndex, AdCount;
            public (int route,int version,int leg,TransitVehicleStatus status) QueueFocus;
            public int QueueResume;
            public bool QueueRetry;
            public float ReadingSince;
            public (int route,int version,int leg,int page)? QueueReading;
            public byte PlaybackMode;
            public float PageStart, NextPage, AdPeriod, NextAd, NextMotion;
            public float PriorityUntil;
            public bool HasMarquee;
            public readonly List<BoardingRowProof> BoardingProofs = new List<BoardingRowProof>(2);

            public void ClearActiveState()
            {
                if (Bands != null)
                {
                    Bands.Release();
                    Bands = null;
                }
                InUse = false;
                TargetEntity = Entity.Null;
                TargetCache = null;
                TargetRevision = 0;
                TargetAssetGeneration = -1;
                QueueFocus = default;
                PriorityUntil = 0f;
                QueueResume = 0;
                QueueRetry = false;
                ReadingSince = 0;
                QueueReading = null;
                BoardingProofs.Clear();
            }

            public void DisposeAssets()
            {
                ClearActiveState();
                if (Texture != null) { UnityEngine.Object.Destroy(Texture); Texture = null; }
                if (Material != null) { UnityEngine.Object.Destroy(Material); Material = null; }
            }
        }

        private struct PendingBorrowSettlement
        {
            public int RecipientDrawIndex;
            public int DonorDrawIndex;
            public int DonorStagingSlot;
            public bool IsFallback;
            public Material FallbackMaterial;
            public int FallbackDonorDrawIndex;
            public InfoBoardScreenShareKey ShareKey;
        }

        private struct NearStaticCopyDonor
        {
            public Entity Entity;
            public EntityRenderCache Cache;
            public int StagingSlot;
            public uint ExpectedRevision;
            public int ExpectedMaterialVersion;
        }

        private struct PendingNearStaticCopy
        {
            public Entity RecipientEntity;
            public EntityRenderCache RecipientCache;
            public uint RecipientBakedRevision;
            public uint TargetRevision;
            public Entity DonorEntity;
            public EntityRenderCache DonorCache;
            public int DonorStagingSlot;
            public uint ExpectedDonorRevision;
            public int ExpectedDonorMaterialVersion;
        }

        private struct SameFrameShareDonorHint
        {
            public Entity Entity;
            public EntityRenderCache Cache;
            public int StagingSlot;
        }

        private struct DeferredCoveredBakeCandidate
        {
            public int EntityIndex;
            public Entity Entity;
            public DynamicSignData SignData;
            public SignStyleData Style;
            public EntityRenderCache Cache;
            public ResolvedInfoBoardState ResolvedState;
        }

        private struct VisibleSignDrawItem
        {
            public Entity Entity;
            public DynamicSignData SignData;
            public Game.Objects.Transform Transform;
            public SignStyleData Style;
            public EntityRenderCache Cache;
            public bool Highlighted;
            public float DistanceSq;
            public bool HasDirty;
            public Material OverrideScreenMaterial;
            public bool UndergroundOverlay;
        }

        // All 8 HDRP Light Layers ON (bits 0..7 = 0xFF) so sunlight & station interior lights illuminate signs,
        // while all 8 HDRP Decal Layers (bits 8..15) stay 0 -> immune to CS2 surface/lot decals!
        private const uint kLightLayerOnlyNoDecals = 0x000000FFu;

        private Game.Simulation.TimeSystem m_TimeSystem;
        private EntityQuery m_SignQuery;
        private StreetSignLogicSystem m_StreetSignSystem;
        private TransitInfoLogicSystem m_TransitInfoSystem;
        private CameraUpdateSystem m_CameraUpdateSystem;

        private FontAssetManager m_FontManager;
        private PngBackgroundManager m_PngManager;
        private SignPresetManager m_PresetManager;
        private DynamicTextureBaker m_TextureBaker;
        private HdrpMaterialManager m_MaterialManager;

        private readonly struct SlopedFrameCacheKey : IEquatable<SlopedFrameCacheKey>
        {
            public readonly Mesh HousingMesh;
            public readonly int SlopeXBits;
            public readonly int SlopeZBits;

            public SlopedFrameCacheKey(Mesh housingMesh, float slopeX, float slopeZ)
            {
                HousingMesh = housingMesh;
                SlopeXBits = slopeX == 0f ? 0 : math.asint(slopeX);
                SlopeZBits = slopeZ == 0f ? 0 : math.asint(slopeZ);
            }

            public bool Equals(SlopedFrameCacheKey other)
            {
                return ReferenceEquals(HousingMesh, other.HousingMesh) &&
                       SlopeXBits == other.SlopeXBits &&
                       SlopeZBits == other.SlopeZBits;
            }

            public override bool Equals(object obj) => obj is SlopedFrameCacheKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = HousingMesh != null ? HousingMesh.GetHashCode() : 0;
                    h = (h * 397) ^ SlopeXBits;
                    h = (h * 397) ^ SlopeZBits;
                    return h;
                }
            }
        }

        private readonly Dictionary<StreetArmShape, FingerpostMeshSet> m_FingerpostMeshes
            = new Dictionary<StreetArmShape, FingerpostMeshSet>();
        private readonly Dictionary<SignLogicHelpers.BoardMeshKey, BoardMeshSet> m_BoardMeshes
            = new Dictionary<SignLogicHelpers.BoardMeshKey, BoardMeshSet>();
        private SuspendedHardwareMeshSet m_SuspendedHardwareMeshes;
        private readonly Dictionary<SlopedFrameCacheKey, Mesh> m_SlopedFrameMeshes
            = new Dictionary<SlopedFrameCacheKey, Mesh>(16);
        private readonly CombineInstance[] m_SlopedCombineScratch = new CombineInstance[5];
        private int m_SlopedFrameBuildFrame = -1;
        private int m_SlopedFrameBuildsThisFrame;
        private const int kMaxSlopedFrameCacheEntries = 64;
        private const int kMaxSlopedFrameBuildsPerFrame = 1;

        private readonly Dictionary<Entity, EntityRenderCache> m_RenderCaches
            = new Dictionary<Entity, EntityRenderCache>();
        private readonly List<VisibleSignDrawItem> m_VisibleDrawItems = new List<VisibleSignDrawItem>();
        private readonly Dictionary<InfoBoardScreenShareKey, int> m_FarShareDonors = new Dictionary<InfoBoardScreenShareKey, int>(32);
        private readonly Dictionary<Entity, int> m_VisibleItemIndices = new Dictionary<Entity, int>(64);
        private readonly Queue<Entity> m_CleanupQueue = new Queue<Entity>();
        private readonly StagedBoardingSlot[] m_StagingSlots =
        {
            new StagedBoardingSlot(),
            new StagedBoardingSlot(),
            new StagedBoardingSlot()
        };
        private readonly bool[] m_StagingSlotCommitted = new bool[SignLogicHelpers.kMaxStagedBoardingSlots];
        private readonly List<PendingBorrowSettlement> m_PendingBorrows = new List<PendingBorrowSettlement>(32);
        private readonly Dictionary<NearStaticCopyDonorKey, NearStaticCopyDonor> m_NearCopyDonors
            = new Dictionary<NearStaticCopyDonorKey, NearStaticCopyDonor>(SignLogicHelpers.kMaxNearStaticCopyDonorsPerFrame);
        private readonly List<PendingNearStaticCopy> m_PendingNearCopies
            = new List<PendingNearStaticCopy>(SignLogicHelpers.kMaxNearStaticCopiesPerFrame);
        private bool m_NearCopyCommittedIndexBuilt;
        private bool m_CopyTextureSupportChecked;
        private bool m_SupportsCopyTextureBasic;
        private bool m_CopyTextureRuntimeDisabled;
        private readonly Entity[] m_RecentBakedInfoBoards = new Entity[SignLogicHelpers.kMaxRecentBakedShareDonorHints];
        private int m_RecentBakedInfoBoardCount;
        private readonly Dictionary<InfoBoardScreenShareKey, SameFrameShareDonorHint> m_SameFrameShareDonors
            = new Dictionary<InfoBoardScreenShareKey, SameFrameShareDonorHint>(16);
        private bool m_SameFrameShareDonorsSeeded;
        private readonly List<DeferredCoveredBakeCandidate> m_DeferredCoveredBakes
            = new List<DeferredCoveredBakeCandidate>(kMaxBakesPerFrame);
        private bool m_HasPendingDrawSettlement;
        private bool m_FrameDrawSettled = true;
        private float m_LastUpdateTime;

        private PlacementPreviewState m_Preview;
        internal bool UndergroundEditing { get; set; }
        private Game.Simulation.TerrainSystem m_UndergroundTerrain;
        private Entity m_HighlightedEntity;

        private float m_NextCleanupTime;
        private int m_BakeCursor;
        private bool m_YieldPriorityToCursor;
        private int m_MotionCursor;
        private readonly List<EntityRenderCache> m_Animated = new List<EntityRenderCache>(8);
        private int m_AssetGeneration = 1;
        private int m_BoardTextGeneration = BoardText.Generation;
        private const int kMaxBakesPerFrame = SignLogicHelpers.kDefaultMaxBakesPerFrame;
        private const int kMaxBakeTexturesPerFrame = SignLogicHelpers.kDefaultMaxBakeTexturesPerFrame;
        private const int kMaxCleanupsPerFrame = 8;
        private const float kCleanupIntervalSeconds = 5.0f;
        private const float kTextureEvictSeconds = 30f;
        private const float kMotionRange = 65f;
        private const float kMotionInterval = 1f / 12f;

        public FontAssetManager FontManager => m_FontManager;
        public PngBackgroundManager PngManager => m_PngManager;
        public SignPresetManager PresetManager => m_PresetManager;

        public void SetPreviewState(PlacementPreviewState state) => m_Preview = state;
        public void SetHighlightedEntity(Entity entity) => m_HighlightedEntity = entity;

        public void RefreshCustomAssets()
        {
            m_FontManager?.RefreshCustomFonts();
            m_PngManager?.ClearCache();
            m_TextureBaker?.ClearPngBackgroundCache();
            m_PresetManager?.ReloadPresets();
            MarkAllSignsDirty();
        }

        /// <summary>
        /// DB-04: Bumps global asset generation counter instead of stamping SignDirtyTag onto every distant entity.
        /// Visible signs re-bake lazily when inside render distance; out-of-range signs incur zero ECS or logic cost!
        /// </summary>
        public void MarkAllSignsDirty()
        {
            m_AssetGeneration++;
        }

        protected override void OnGameLoadingComplete(Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            ClearAllRenderCaches();
        }

        public void ClearAllRenderCaches()
        {
            ReleaseAllStagingSlots();
            m_PendingBorrows.Clear();
            m_NearCopyDonors.Clear();
            m_PendingNearCopies.Clear();
            m_NearCopyCommittedIndexBuilt = false;
            Array.Clear(m_RecentBakedInfoBoards, 0, m_RecentBakedInfoBoards.Length);
            m_RecentBakedInfoBoardCount = 0;
            m_SameFrameShareDonors.Clear();
            m_SameFrameShareDonorsSeeded = false;
            m_DeferredCoveredBakes.Clear();
            m_HasPendingDrawSettlement = false;
            m_FrameDrawSettled = true;
            m_VisibleDrawItems.Clear();
            m_FarShareDonors.Clear();
            m_VisibleItemIndices.Clear();
            m_CleanupQueue.Clear();
            m_BakeCursor = 0;
            m_YieldPriorityToCursor = false;
            m_MotionCursor = 0;
            foreach (var kv in m_RenderCaches)
                kv.Value.ReleaseTexturesAndMaterials();
            m_RenderCaches.Clear();
            m_Animated.Clear();
            ClearSlopedFrameCache();
            m_TextureBaker?.ClearWorkBuffers();
            m_HighlightedEntity = Entity.Null;
            m_Preview = default;
        }

        private void ClearSlopedFrameCache()
        {
            foreach (var kv in m_SlopedFrameMeshes)
            {
                if (kv.Value != null)
                    UnityEngine.Object.Destroy(kv.Value);
            }
            m_SlopedFrameMeshes.Clear();
            Array.Clear(m_SlopedCombineScratch, 0, m_SlopedCombineScratch.Length);
            m_SlopedFrameBuildFrame = -1;
            m_SlopedFrameBuildsThisFrame = 0;
        }

        protected override void OnCreate()
        {
            base.OnCreate();
            m_UndergroundTerrain = World.GetOrCreateSystemManaged<Game.Simulation.TerrainSystem>();

            m_StreetSignSystem = World.GetOrCreateSystemManaged<StreetSignLogicSystem>();
            m_TransitInfoSystem = World.GetOrCreateSystemManaged<TransitInfoLogicSystem>();
            m_TimeSystem = World.GetOrCreateSystemManaged<Game.Simulation.TimeSystem>();
            m_CameraUpdateSystem = World.GetOrCreateSystemManaged<CameraUpdateSystem>();

            m_SignQuery = GetEntityQuery(
                ComponentType.ReadOnly<DynamicSignData>(),
                ComponentType.ReadOnly<SignStyleData>(),
                ComponentType.ReadOnly<Game.Objects.Transform>(),
                ComponentType.Exclude<Deleted>());

            m_FontManager = new FontAssetManager();
            m_FontManager.Initialize();

            m_PngManager = new PngBackgroundManager();
            m_PngManager.Initialize();

            m_PresetManager = new SignPresetManager();
            m_PresetManager.Initialize();

            m_TextureBaker = new DynamicTextureBaker(m_FontManager, m_PngManager);
            m_MaterialManager = new HdrpMaterialManager();
            GetOrCreateFingerpostMeshes(StreetArmShape.ArrowTip);

            RenderPipelineManager.beginContextRendering += OnBeginContextRendering;
        }

        protected override void OnDestroy()
        {
            RenderPipelineManager.beginContextRendering -= OnBeginContextRendering;

            ReleaseAllStagingSlots();
            m_PendingBorrows.Clear();
            m_NearCopyDonors.Clear();
            m_PendingNearCopies.Clear();
            m_NearCopyCommittedIndexBuilt = false;
            Array.Clear(m_RecentBakedInfoBoards, 0, m_RecentBakedInfoBoards.Length);
            m_RecentBakedInfoBoardCount = 0;
            m_SameFrameShareDonors.Clear();
            m_SameFrameShareDonorsSeeded = false;
            m_DeferredCoveredBakes.Clear();
            m_HasPendingDrawSettlement = false;
            m_FrameDrawSettled = true;
            m_VisibleDrawItems.Clear();
            m_FarShareDonors.Clear();
            m_VisibleItemIndices.Clear();
            m_CleanupQueue.Clear();
            m_BakeCursor = 0;
            m_YieldPriorityToCursor = false;
            m_MotionCursor = 0;
            foreach (var kv in m_RenderCaches)
                kv.Value.ReleaseTexturesAndMaterials();
            m_RenderCaches.Clear();
            m_Animated.Clear();

            ClearSlopedFrameCache();
            foreach (var kv in m_FingerpostMeshes)
                kv.Value.Dispose();
            m_FingerpostMeshes.Clear();
            foreach (var kv in m_BoardMeshes)
                kv.Value.Dispose();
            m_BoardMeshes.Clear();
            m_SuspendedHardwareMeshes?.Dispose();
            m_SuspendedHardwareMeshes = null;

            m_TextureBaker?.ClearWorkBuffers();
            m_MaterialManager?.Dispose();
            m_FontManager?.Dispose();
            base.OnDestroy();
        }

        protected override void OnUpdate()
        {
            // QA176/QA177: If a previous frame skipped OnBeginContextRendering (e.g., minimized / no Game camera),
            // cleanly return any active staging slots and unsettled borrows to own-screen state without leaking bands.
            DiscardAllActiveStagingSlots(requestStaleRefresh: false, now: 0f);
            for (int p = 0; p < m_PendingBorrows.Count; p++)
            {
                int idx = m_PendingBorrows[p].RecipientDrawIndex;
                if (idx >= 0 && idx < m_VisibleDrawItems.Count)
                    m_VisibleDrawItems[idx].Cache?.ResetFarShareToOwnScreen();
            }
            m_PendingBorrows.Clear();
            m_NearCopyDonors.Clear();
            m_PendingNearCopies.Clear();
            m_NearCopyCommittedIndexBuilt = false;
            m_SameFrameShareDonors.Clear();
            m_SameFrameShareDonorsSeeded = false;
            m_DeferredCoveredBakes.Clear();
            m_HasPendingDrawSettlement = false;
            m_FrameDrawSettled = true;

            if (!m_MaterialManager.EnsureInitialized())
                return;

            // Boards that follow the game language are baked again after it changes.
            if (m_BoardTextGeneration != BoardText.Generation)
            {
                m_BoardTextGeneration = BoardText.Generation;
                m_AssetGeneration++;
            }

            Camera cam = m_CameraUpdateSystem != null ? m_CameraUpdateSystem.activeCamera : Camera.main;
            if (cam == null)
                return;

            if (!m_SignQuery.IsEmptyIgnoreFilter)
            {
                // GetCurrentDateTime packs simulation days into January on a 12-day year.
                var t = m_TimeSystem.GetCurrentDateTime();
                m_TextureBaker.GameTime = DynamicTextureBaker.BoardDate(t, m_TimeSystem.normalizedDate);
            }
            float3 camPos = cam.transform.position;
            float maxRenderDist = Mod.InstanceSetting != null ? Mod.InstanceSetting.RenderDistance : 240f;
            var ranges = new SignLogicHelpers.SignRanges(maxRenderDist, Mod.InstanceSetting?.ScreenDistance ?? 150);
            float now = UnityEngine.Time.unscaledTime;
            m_LastUpdateTime = now;
            var terrain = UndergroundEditing ? m_UndergroundTerrain.GetHeightData(waitForPending: false) : default;

            m_VisibleDrawItems.Clear();
            m_FarShareDonors.Clear();
            m_VisibleItemIndices.Clear();
            m_TransitInfoSystem?.BeginRenderFrameLiveBoardingChecks();
            int bakesThisFrame = 0;
            int texturesThisFrame = 0;
            int firstDeferredIndex = -1;

            if (!m_SignQuery.IsEmptyIgnoreFilter)
            {
                using (var entities = m_SignQuery.ToEntityArray(Allocator.Temp))
                using (var transforms = m_SignQuery.ToComponentDataArray<Game.Objects.Transform>(Allocator.Temp))
                {
                    int entityCount = entities.Length;
                    int startIndex = entityCount > 0 && m_BakeCursor >= 0 ? (m_BakeCursor % entityCount) : 0;

                    // QA160 / QA180: Within the existing frame bake budget (no extra texture quota, street signs untouched),
                    // prioritize at most ONE closest ready InfoBoard whose ContentRevision changed and whose logic is fresh.
                    // Prefer uncovered boarding changes, then routine updates, then exact-covered duplicates,
                    // while yielding for 1 frame if the round-robin cursor head was blocked by priority (zero starvation).
                    int priorityBakedIndex = -1;
                    bool prioritySpentBakeBudget = false;
                    if (!m_YieldPriorityToCursor && entityCount > 0)
                    {
                        int bestPriorityIndex = -1;
                        float bestPriorityDistSq = float.MaxValue;
                        // Split uncovered boards into urgent boarding transitions (0) and routine updates (1).
                        // Exact-share duplicates rank last (2). Only rank 0 permits distance pruning.
                        int bestPriorityRank = int.MaxValue;
                        for (int p = 0; p < entityCount; p++)
                        {
                            float pDistSq = math.distancesq(camPos, transforms[p].m_Position);
                            if ((bestPriorityRank == 0 && pDistSq >= bestPriorityDistSq) ||
                                pDistSq > ranges.MaxContentSq)
                            {
                                continue;
                            }

                            Entity pEntity = entities[p];
                            if (!m_RenderCaches.TryGetValue(pEntity, out EntityRenderCache pCache) ||
                                pCache.Mode != SignMode.TransitInfoBoard)
                            {
                                continue;
                            }

                            var pSignData = EntityManager.GetComponentData<DynamicSignData>(pEntity);
                            if (ranges.Detail(pDistSq, pSignData.Mode, pSignData.Size) != SignLogicHelpers.SignDetail.Content)
                                continue;
                            bool pReady = pCache.InfoBoardTexture != null && pCache.InfoBoardMaterial != null;
                            bool pContentChanged = pCache.BakedRevision != pSignData.ContentRevision;
                            bool pHasState = m_TransitInfoSystem.TryGetResolvedState(pEntity, out ResolvedInfoBoardState pState);
                            bool pPendingLogic = m_TransitInfoSystem.HasPendingOccupancyRefresh(pEntity);

                            if (SignLogicHelpers.IsPriorityInfoBoardBakeCandidate(
                                    pSignData.Mode, pReady, pContentChanged, pHasState, pPendingLogic))
                            {
                                bool pDirtyCheck = EntityManager.HasComponent<SignDirtyTag>(pEntity);
                                bool pAssetOutdatedCheck = pCache.BakedAssetGeneration != m_AssetGeneration;
                                bool pHasUnconfirmedBoarding = HasUnconfirmedNewBoardingForCache(pState, pCache.BakedBoardingProofs);
                                if (SignLogicHelpers.ShouldDeferStaleNewBoardingBake(
                                        pSignData.Mode,
                                        pDirtyCheck,
                                        pAssetOutdatedCheck,
                                        pReady,
                                        pHasUnconfirmedBoarding,
                                        now,
                                        pSignData.ContentRevision,
                                        ref pCache.StaleBoardingDeferRevision,
                                        ref pCache.StaleBoardingDeferStartTime))
                                {
                                    m_TransitInfoSystem.RequestStaleBoardingRefresh(pEntity);
                                    continue;
                                }

                                bool pIsCovered = false;
                                if (!pDirtyCheck &&
                                    !pAssetOutdatedCheck &&
                                    pCache.Bands == null &&
                                    pDistSq > SignLogicHelpers.kMidRangeShareMinMeters * SignLogicHelpers.kMidRangeShareMinMeters)
                                {
                                    var pStyleCheck = EntityManager.GetComponentData<SignStyleData>(pEntity);
                                    bool pScrollDue = (pCache.PageCount > 1 && now >= pCache.NextPage) ||
                                                      (pCache.AdCount > 1 && now >= pCache.NextAd);
                                    pIsCovered = IsCoveredByLiveFarShareForScheduling(
                                        pEntity, in pSignData, in pStyleCheck, pCache, pState, pDistSq,
                                        pDirtyCheck, pAssetOutdatedCheck, pScrollDue, pEntity == m_HighlightedEntity,
                                        now, camPos, in ranges);
                                }

                                if (ProtectDepartureDonor(pEntity, pCache, pState, pDirtyCheck, pAssetOutdatedCheck, now, pIsCovered))
                                    continue;

                                int pRank = SignLogicHelpers.GetPriorityInfoBoardUrgencyRank(
                                    pIsCovered,
                                    !pIsCovered && SignLogicHelpers.HasAnyClearedBoardingProof(pCache.BakedBoardingProofs, pState.BoardingProofs),
                                    !pIsCovered && SignLogicHelpers.HasAnyNewBoardingProof(pState.BoardingProofs, pCache.BakedBoardingProofs));
                                if (SignLogicHelpers.IsBetterPriorityInfoBoardCandidate(
                                        pRank, pDistSq, bestPriorityIndex >= 0, bestPriorityRank, bestPriorityDistSq))
                                {
                                    bestPriorityRank = pRank;
                                    bestPriorityDistSq = pDistSq;
                                    bestPriorityIndex = p;
                                }
                            }
                        }

                        if (bestPriorityIndex >= 0)
                        {
                            Entity pEntity = entities[bestPriorityIndex];
                            var pSignData = EntityManager.GetComponentData<DynamicSignData>(pEntity);
                            var pStyle = EntityManager.GetComponentData<SignStyleData>(pEntity);
                            var pCache = m_RenderCaches[pEntity];
                            bool pDirty = EntityManager.HasComponent<SignDirtyTag>(pEntity);
                            bool pAssetOutdated = pCache.BakedAssetGeneration != m_AssetGeneration;
                            bool pHighlighted = pEntity == m_HighlightedEntity;
                            bool pHasStateForStage = m_TransitInfoSystem.TryGetResolvedState(pEntity, out ResolvedInfoBoardState pStageState);

                            if (pHasStateForStage &&
                                TryQueueNearStaticCopy(
                                    pEntity, pSignData, pStyle, pCache, pStageState, bestPriorityDistSq,
                                    pDirty, pAssetOutdated, pHighlighted,
                                    entities, transforms, camPos, in ranges))
                            {
                                priorityBakedIndex = bestPriorityIndex;
                            }
                            else
                            {
                                int pFullUnits = SignLogicHelpers.EstimateBakeTextureUnits(
                                    pSignData.Mode, 1, pSignData.Size, partialAdOnly: false);

                                if (SignLogicHelpers.CanBakeInFrame(bakesThisFrame, texturesThisFrame, pFullUnits, kMaxBakesPerFrame, kMaxBakeTexturesPerFrame))
                                {
                                    bool pStageNewBoarding = pHasStateForStage && SignLogicHelpers.ShouldStageNewBoardingBake(
                                        pSignData.Mode,
                                        pDirty,
                                        pAssetOutdated,
                                        pCache.InfoBoardTexture != null && pCache.InfoBoardMaterial != null,
                                        SignLogicHelpers.HasAnyNewBoardingProof(pStageState.BoardingProofs, pCache.BakedBoardingProofs));

                                    if (pStageNewBoarding && TryBakeStagedNewBoardingInfoBoard(pEntity, pSignData, pStyle, pCache, pStageState, now, out int pStagedSlot))
                                    {
                                        bakesThisFrame++;
                                        texturesThisFrame += pFullUnits;
                                        m_HasPendingDrawSettlement = true;
                                        priorityBakedIndex = bestPriorityIndex;
                                        prioritySpentBakeBudget = true;
                                        TryRegisterStagedNearStaticCopyDonor(pEntity, pSignData, pStyle, pCache, pStageState, pStagedSlot, pDirty, pHighlighted);
                                        TryRegisterSameFrameShareDonor(pEntity, in pSignData, in pStyle, pCache, pStageState, pStagedSlot, pDirty, pHighlighted, now);
                                    }
                                    else
                                    {
                                        bool clearing = !pDirty && !pAssetOutdated && IsClearingNearBoard(pCache, pStageState, bestPriorityDistSq);
                                        BakeEntityTexturesAndMaterials(pEntity, pSignData, pStyle, pCache, forceFullStreetBake: pDirty || pAssetOutdated);
                                        pCache.BakedRevision = pSignData.ContentRevision;
                                        pCache.BakedAssetGeneration = m_AssetGeneration;
                                        if (clearing)
                                            RegisterClearedNearBoard(pEntity, in pSignData, in pStyle, pCache, pStageState, pHighlighted);
                                        bakesThisFrame++;
                                        texturesThisFrame += pFullUnits;
                                        if (pDirty)
                                            EntityManager.RemoveComponent<SignDirtyTag>(pEntity);
                                        priorityBakedIndex = bestPriorityIndex;
                                        prioritySpentBakeBudget = true;
                                        RecordRecentBakedInfoBoard(pEntity);
                                        if (pHasStateForStage)
                                            TryRegisterSameFrameShareDonor(pEntity, in pSignData, in pStyle, pCache, pStageState, -1, false, pHighlighted, now);
                                    }
                                }
                            }
                        }
                    }

                    int firstExtraCoveredIndex = -1;

                    for (int step = 0; step < entityCount; step++)
                    {
                        int i = startIndex + step;
                        if (i >= entityCount) i -= entityCount;

                        var transform = transforms[i];
                        float distSq = math.distancesq(camPos, transform.m_Position);
                        if (distSq > ranges.MaxModelSq)
                            continue;

                        Entity entity = entities[i];
                        var signData = EntityManager.GetComponentData<DynamicSignData>(entity);
                        var detail = ranges.Detail(distSq, signData.Mode, signData.Size);
                        if (detail == SignLogicHelpers.SignDetail.Hidden)
                            continue;
                        var style = EntityManager.GetComponentData<SignStyleData>(entity);
                        bool undergroundOverlay = UndergroundEditing && signData.Mode == SignMode.TransitInfoBoard &&
                            transform.m_Position.y < Game.Simulation.TerrainUtils.SampleHeight(ref terrain, transform.m_Position) - .3f;

                        // A model-only item never owns a render cache. Existing textures age out normally.
                        if (detail == SignLogicHelpers.SignDetail.Model)
                        {
                            m_VisibleDrawItems.Add(new VisibleSignDrawItem
                            {
                                Entity = entity, SignData = signData, Transform = transform, Style = style,
                                Highlighted = entity == m_HighlightedEntity, Cache = null, UndergroundOverlay = undergroundOverlay
                            });
                            continue;
                        }

                        if (!m_RenderCaches.TryGetValue(entity, out EntityRenderCache cache))
                        {
                            cache = new EntityRenderCache { Mode = signData.Mode };
                            m_RenderCaches[entity] = cache;
                        }
                        cache.LastSeenTime = now;

                        if (cache.FrameMaterial == null)
                            cache.FrameMaterial = m_MaterialManager.CreateFrameMaterialInstance();

                        bool hasDirty = EntityManager.HasComponent<SignDirtyTag>(entity);
                        bool assetOutdated = cache.BakedAssetGeneration != m_AssetGeneration;
                        bool clockDue = signData.Mode == SignMode.TransitInfoBoard && style.ClockMode != 0 &&
                            cache.Clock.Mode != 0 && cache.Clock.Stamp != cache.Clock.Key(m_TextureBaker.GameTime);
                        bool scrollChanged = signData.Mode == SignMode.TransitInfoBoard &&
                            (clockDue || (cache.PageCount > 1 && now >= cache.NextPage) ||
                             (cache.AdCount > 1 && now >= cache.NextAd));

                        int expectedArms = 1;
                        bool missingStreetArm = false;
                        bool streetStyleOutdated = false;
                        if (signData.Mode == SignMode.StreetFingerpost)
                        {
                            expectedArms = CountRenderableStreetArms(entity);
                            if (cache.BakedArmCount != expectedArms)
                            {
                                missingStreetArm = true;
                            }
                            else
                            {
                                for (int a = 0; a < expectedArms; a++)
                                {
                                    if (cache.ArmRightTipTextures[a] == null || cache.ArmLeftTipTextures[a] == null ||
                                        cache.ArmRightMaterials[a] == null || cache.ArmLeftMaterials[a] == null ||
                                        !cache.BakedArmVisualValid[a])
                                    {
                                        missingStreetArm = true;
                                        break;
                                    }
                                }
                            }

                            if (cache.BakedArmCount > 0)
                            {
                                StreetSignGlobalVisualKey curStreetStyle = StreetSignGlobalVisualKey.FromStyle(in style);
                                streetStyleOutdated = !cache.HasBakedStreetStyle || !cache.BakedStreetGlobalStyle.Equals(curStreetStyle);
                            }
                        }

                        bool waitingForLogicWarmup = false;
                        ResolvedInfoBoardState resolvedInfoState = null;
                        if (signData.Mode == SignMode.StreetFingerpost)
                        {
                            if (!m_StreetSignSystem.TryGetResolvedArms(entity, out _) &&
                                EntityManager.HasBuffer<StreetSignTarget>(entity) &&
                                EntityManager.GetBuffer<StreetSignTarget>(entity).Length > 0)
                            {
                                waitingForLogicWarmup = true;
                            }
                        }
                        else if (!m_TransitInfoSystem.TryGetResolvedState(entity, out resolvedInfoState))
                        {
                            waitingForLogicWarmup = true;
                        }

                        bool infoBoardReady = signData.Mode == SignMode.TransitInfoBoard &&
                            cache.InfoBoardTexture != null && cache.InfoBoardMaterial != null;
                        bool deferStaleInfoBoard = SignLogicHelpers.ShouldDeferStaleInfoBoardBake(
                            signData.Mode,
                            hasDirty,
                            assetOutdated,
                            infoBoardReady,
                            signData.Mode == SignMode.TransitInfoBoard && m_TransitInfoSystem.HasPendingOccupancyRefresh(entity));

                        if (!deferStaleInfoBoard &&
                            i != priorityBakedIndex &&
                            !waitingForLogicWarmup &&
                            signData.Mode == SignMode.TransitInfoBoard &&
                            infoBoardReady &&
                            !hasDirty &&
                            !assetOutdated &&
                            cache.BakedRevision != signData.ContentRevision)
                        {
                            bool hasUnconfirmedBoarding = HasUnconfirmedNewBoardingForCache(resolvedInfoState, cache.BakedBoardingProofs);
                            if (SignLogicHelpers.ShouldDeferStaleNewBoardingBake(
                                    signData.Mode,
                                    hasDirty,
                                    assetOutdated,
                                    infoBoardReady,
                                    hasUnconfirmedBoarding,
                                    now,
                                    signData.ContentRevision,
                                    ref cache.StaleBoardingDeferRevision,
                                    ref cache.StaleBoardingDeferStartTime))
                            {
                                deferStaleInfoBoard = true;
                                m_TransitInfoSystem.RequestStaleBoardingRefresh(entity);
                            }
                        }

                        bool needsBake = i != priorityBakedIndex && !waitingForLogicWarmup && !deferStaleInfoBoard &&
                            (hasDirty || assetOutdated || scrollChanged || missingStreetArm || streetStyleOutdated || cache.BakedRevision != signData.ContentRevision ||
                            (signData.Mode == SignMode.TransitInfoBoard && !infoBoardReady));

                        bool highlighted = entity == m_HighlightedEntity;

                        if (needsBake)
                        {
                            bool deferAsCoveredShare =
                                signData.Mode == SignMode.TransitInfoBoard &&
                                infoBoardReady &&
                                !hasDirty &&
                                !assetOutdated &&
                                !scrollChanged &&
                                cache.Bands == null &&
                                distSq > SignLogicHelpers.kMidRangeShareMinMeters * SignLogicHelpers.kMidRangeShareMinMeters &&
                                IsCoveredByLiveFarShareForScheduling(
                                    entity, in signData, in style, cache, resolvedInfoState, distSq,
                                    hasDirty, assetOutdated, scrollChanged, highlighted,
                                    now, camPos, in ranges);

                            // Keep drawing protected donors, but exclude them from spare-budget bakes too.
                            bool holdDeparture = infoBoardReady && !scrollChanged &&
                                ProtectDepartureDonor(entity, cache, resolvedInfoState, hasDirty, assetOutdated, now, deferAsCoveredShare);

                            if (!holdDeparture && deferAsCoveredShare)
                            {
                                if (m_DeferredCoveredBakes.Count < kMaxBakesPerFrame)
                                {
                                    m_DeferredCoveredBakes.Add(new DeferredCoveredBakeCandidate
                                    {
                                        EntityIndex = i,
                                        Entity = entity,
                                        SignData = signData,
                                        Style = style,
                                        Cache = cache,
                                        ResolvedState = resolvedInfoState
                                    });
                                }
                                else if (firstExtraCoveredIndex < 0)
                                {
                                    firstExtraCoveredIndex = i;
                                }
                            }
                            else if (!holdDeparture)
                            {
                                bool queuedNearCopy = style.ClockMode == 0 && !scrollChanged &&
                                    TryQueueNearStaticCopy(
                                        entity, signData, style, cache, resolvedInfoState, distSq,
                                        hasDirty, assetOutdated, highlighted,
                                        entities, transforms, camPos, in ranges);

                                if (!queuedNearCopy)
                                {
                                    // Keep partial ad-only ticks at 1 unit while ensuring full bakes (and ad fallbacks)
                                    // never exceed the resolution-aware frame budget.
                                    bool clockOnly = clockDue && infoBoardReady && !hasDirty && !assetOutdated &&
                                        cache.BakedRevision == signData.ContentRevision &&
                                        (cache.PageCount <= 1 || now < cache.NextPage) && (cache.AdCount <= 1 || now < cache.NextAd);
                                    bool adOnly = !clockDue && !style.ClockFloating && signData.Mode == SignMode.TransitInfoBoard &&
                                        scrollChanged && cache.AdCount > 1 && now >= cache.NextAd &&
                                        (cache.PageCount <= 1 || now < cache.NextPage) && !hasDirty && !assetOutdated &&
                                        cache.BakedRevision == signData.ContentRevision &&
                                        infoBoardReady;

                                    int fullBakeUnits = SignLogicHelpers.EstimateBakeTextureUnits(
                                        signData.Mode, expectedArms, signData.Size, partialAdOnly: false);
                                    int bakeUnits = clockOnly || adOnly
                                        ? SignLogicHelpers.EstimateBakeTextureUnits(
                                            signData.Mode, expectedArms, signData.Size, partialAdOnly: true)
                                        : fullBakeUnits;

                                    if (SignLogicHelpers.CanBakeInFrame(bakesThisFrame, texturesThisFrame, bakeUnits, kMaxBakesPerFrame, kMaxBakeTexturesPerFrame))
                                    {
                                        bool baked = false;
                                        bool staged = false;
                                        bool clearing = false;
                                        int spentUnits = bakeUnits;
                                        if (clockOnly)
                                        {
                                            cache.EnsureSubmit();
                                            m_TextureBaker.PaintClock(ref cache.Clock,style,null,0,cache.SubmitBand);
                                            cache.InfoBoardTexture.Apply(true,false);
                                            cache.InfoBoardMaterialVersion++;
                                            cache.ResetFarShareToOwnScreen();
                                            baked = true;
                                        }
                                        else if (adOnly && cache.AdvanceAd(m_TextureBaker, style, now))
                                        {
                                            baked = true;
                                        }
                                        else if (!adOnly || SignLogicHelpers.CanBakeInFrame(bakesThisFrame, texturesThisFrame, fullBakeUnits, kMaxBakesPerFrame, kMaxBakeTexturesPerFrame))
                                        {
                                            bool stageNewBoarding = resolvedInfoState != null && SignLogicHelpers.ShouldStageNewBoardingBake(
                                                signData.Mode,
                                                hasDirty,
                                                assetOutdated,
                                                infoBoardReady,
                                                SignLogicHelpers.HasAnyNewBoardingProof(resolvedInfoState.BoardingProofs, cache.BakedBoardingProofs));

                                            if (stageNewBoarding && TryBakeStagedNewBoardingInfoBoard(entity, signData, style, cache, resolvedInfoState, now, out int stagedSlot))
                                            {
                                                spentUnits = fullBakeUnits;
                                                staged = true;
                                                baked = true;
                                                m_HasPendingDrawSettlement = true;
                                                TryRegisterStagedNearStaticCopyDonor(entity, signData, style, cache, resolvedInfoState, stagedSlot, hasDirty, highlighted);
                                                TryRegisterSameFrameShareDonor(entity, in signData, in style, cache, resolvedInfoState, stagedSlot, hasDirty, highlighted, now);
                                            }
                                            else
                                            {
                                                clearing = !hasDirty && !assetOutdated && !scrollChanged && IsClearingNearBoard(cache, resolvedInfoState, distSq);
                                                BakeEntityTexturesAndMaterials(entity, signData, style, cache, forceFullStreetBake: hasDirty || assetOutdated);
                                                spentUnits = fullBakeUnits;
                                                baked = true;
                                            }
                                        }

                                        if (baked)
                                        {
                                            if (!staged)
                                            {
                                                cache.BakedRevision = signData.ContentRevision;
                                                cache.BakedAssetGeneration = m_AssetGeneration;
                                                if (clearing)
                                                    RegisterClearedNearBoard(entity, in signData, in style, cache, resolvedInfoState, highlighted);
                                                if (hasDirty)
                                                    EntityManager.RemoveComponent<SignDirtyTag>(entity);
                                                if (signData.Mode == SignMode.TransitInfoBoard)
                                                {
                                                    RecordRecentBakedInfoBoard(entity);
                                                    if (resolvedInfoState != null)
                                                        TryRegisterSameFrameShareDonor(entity, in signData, in style, cache, resolvedInfoState, -1, false, highlighted, now);
                                                }
                                            }
                                            bakesThisFrame++;
                                            texturesThisFrame += spentUnits;
                                        }
                                        else if (firstDeferredIndex < 0)
                                        {
                                            firstDeferredIndex = i;
                                        }
                                    }
                                    else if (firstDeferredIndex < 0)
                                    {
                                        firstDeferredIndex = i;
                                    }
                                }
                            }
                        }

                        UnityEngine.Color frameCol = highlighted
                            ? new UnityEngine.Color(0.25f, 0.78f, 1.0f, 1.0f)
                            : (UnityEngine.Color)style.FrameColor;
                        m_MaterialManager.ApplyFrameStyle(cache.FrameMaterial, frameCol, style.FrameFinish);

                        bool remainingDirty = hasDirty && EntityManager.HasComponent<SignDirtyTag>(entity);
                        m_VisibleDrawItems.Add(new VisibleSignDrawItem
                        {
                            Entity = entity,
                            SignData = signData,
                            Transform = transform,
                            Style = style,
                            Cache = cache,
                            Highlighted = highlighted,
                            DistanceSq = distSq,
                            HasDirty = remainingDirty,
                            UndergroundOverlay = undergroundOverlay,
                            OverrideScreenMaterial = null
                        });
                    }
                    int firstUnbakedCoveredIndex = -1;
                    if (firstDeferredIndex < 0 && m_DeferredCoveredBakes.Count > 0)
                    {
                        for (int c = 0; c < m_DeferredCoveredBakes.Count; c++)
                        {
                            var cand = m_DeferredCoveredBakes[c];
                            int candUnits = SignLogicHelpers.EstimateBakeTextureUnits(
                                cand.SignData.Mode, 1, cand.SignData.Size, partialAdOnly: false);
                            if (!SignLogicHelpers.CanBakeInFrame(bakesThisFrame, texturesThisFrame, candUnits, kMaxBakesPerFrame, kMaxBakeTexturesPerFrame))
                            {
                                if (firstUnbakedCoveredIndex < 0)
                                    firstUnbakedCoveredIndex = cand.EntityIndex;
                                break;
                            }

                            bool stageCovered = cand.ResolvedState != null && SignLogicHelpers.ShouldStageNewBoardingBake(
                                cand.SignData.Mode,
                                hasDirty: false,
                                assetOutdated: false,
                                isReady: cand.Cache.InfoBoardTexture != null && cand.Cache.InfoBoardMaterial != null,
                                hasNewBoardingProof: SignLogicHelpers.HasAnyNewBoardingProof(cand.ResolvedState.BoardingProofs, cand.Cache.BakedBoardingProofs));

                            if (stageCovered && TryBakeStagedNewBoardingInfoBoard(cand.Entity, cand.SignData, cand.Style, cand.Cache, cand.ResolvedState, now, out int _))
                            {
                                bakesThisFrame++;
                                texturesThisFrame += candUnits;
                                m_HasPendingDrawSettlement = true;
                            }
                            else
                            {
                                BakeEntityTexturesAndMaterials(cand.Entity, cand.SignData, cand.Style, cand.Cache, forceFullStreetBake: false);
                                cand.Cache.BakedRevision = cand.SignData.ContentRevision;
                                cand.Cache.BakedAssetGeneration = m_AssetGeneration;
                                bakesThisFrame++;
                                texturesThisFrame += candUnits;
                                RecordRecentBakedInfoBoard(cand.Entity);
                            }
                        }
                    }
                    else if (m_DeferredCoveredBakes.Count > 0)
                    {
                        firstUnbakedCoveredIndex = m_DeferredCoveredBakes[0].EntityIndex;
                    }

                    firstDeferredIndex = SignLogicHelpers.SelectEffectiveDeferredBakeIndex(
                        firstDeferredIndex, firstUnbakedCoveredIndex, firstExtraCoveredIndex);
                    m_YieldPriorityToCursor = prioritySpentBakeBudget && firstDeferredIndex == startIndex;
                    m_BakeCursor = SignLogicHelpers.NextBakeCursor(firstDeferredIndex, entityCount);
                }
            }
            else
            {
                m_BakeCursor = 0;
                m_YieldPriorityToCursor = false;
            }
            m_NearCopyDonors.Clear();
            m_NearCopyCommittedIndexBuilt = false;
            m_SameFrameShareDonors.Clear();
            m_SameFrameShareDonorsSeeded = false;
            m_DeferredCoveredBakes.Clear();

            for (int i=m_Animated.Count-1;i>=0;i--)
            {
                var active=m_Animated[i];
                if (active.Bands!=null && active.HasMarquee && now-active.LastMotion<2f) continue;
                active.EndMotion();
                m_Animated.RemoveAt(i);
            }
            // Content and page updates take priority. Share the remaining budget fairly
            // between near, on-screen marquees. Never spend more than one bake on motion.
            if (SignLogicHelpers.CanBakeInFrame(bakesThisFrame, texturesThisFrame, 1, kMaxBakesPerFrame, kMaxBakeTexturesPerFrame))
            {
                for (int i = 0; i < m_VisibleDrawItems.Count; i++)
                {
                    if (m_MotionCursor >= m_VisibleDrawItems.Count) m_MotionCursor = 0;
                    var item = m_VisibleDrawItems[m_MotionCursor++];
                    if (item.Cache == null || !item.Cache.HasMarquee || now < item.Cache.NextMotion ||
                        item.DistanceSq > kMotionRange*kMotionRange) continue;
                    Vector3 screen = cam.WorldToViewportPoint(item.Transform.m_Position);
                    if (screen.z <= 0 || screen.x < -.15f || screen.x > 1.15f ||
                        screen.y < -.15f || screen.y > 1.15f) continue;
                    var animated = item.Cache;
                    float distance = item.DistanceSq;
                    if (animated.Bands == null)
                    {
                        bool canBeginMotion = SignLogicHelpers.CanBeginInfoBoardMotionBake(
                            item.SignData.Mode,
                            animated.InfoBoardTexture != null && animated.InfoBoardMaterial != null,
                            animated.BakedRevision == item.SignData.ContentRevision,
                            animated.BakedAssetGeneration == m_AssetGeneration,
                            item.HasDirty,
                            m_TransitInfoSystem.HasPendingOccupancyRefresh(item.Entity));
                        if (!canBeginMotion)
                            continue;
                        int motionBakeUnits = SignLogicHelpers.EstimateBakeTextureUnits(
                            item.SignData.Mode, 1, item.SignData.Size, partialAdOnly: false);
                        if (!SignLogicHelpers.CanBakeInFrame(bakesThisFrame, texturesThisFrame, motionBakeUnits, kMaxBakesPerFrame, kMaxBakeTexturesPerFrame))
                            continue;
                        if (m_Animated.Count >= 8)
                        {
                            int far=0;
                            for(int j=1;j<m_Animated.Count;j++)
                                if (m_Animated[j].MotionDistance > m_Animated[far].MotionDistance) far=j;
                            if (distance >= m_Animated[far].MotionDistance*.8f) continue;
                            m_Animated[far].EndMotion();
                            m_Animated.RemoveAt(far);
                        }
                        animated.BeginMotion();
                        m_Animated.Add(animated);
                        BakeEntityTexturesAndMaterials(item.Entity, item.SignData, item.Style, animated);
                    }
                    else if (m_TextureBaker.AdvanceBands(animated.Bands,now-animated.PageStart,animated.SubmitBand))
                    {
                        animated.InfoBoardTexture.Apply(updateMipmaps:true,makeNoLongerReadable:false);
                    }
                    animated.LastMotion=now;
                    animated.MotionDistance=distance;
                    animated.NextMotion=now+kMotionInterval;
                    break;
                }
            }

            AssignTemporaryFarInfoBoardMaterials(now);
            m_FrameDrawSettled = false;

            if (m_CleanupQueue.Count == 0 && now >= m_NextCleanupTime)
            {
                m_NextCleanupTime = now + kCleanupIntervalSeconds;
                EnqueueCleanupCandidates(now);
            }

            if (m_CleanupQueue.Count > 0)
            {
                CleanupUnusedCaches(now);
            }
        }

        /// <summary>
        /// QA163 / QA165 / QA169: For visible InfoBoards waiting for a ContentRevision rebake — either
        /// strictly beyond kMotionRange (65m), or strictly beyond 30m up to 65m when holding no active
        /// marquee motion bands (cache.Bands == null) — temporarily draws an eligible same-frame ready
        /// donor's screen material (never mutating cache ownership, BakedRevision, or bake budget).
        /// When no same-frame exact match is temporarily available, QA165 validates that the recipient's
        /// previous donor is still alive, visible this frame, and holds the exact unchanged baked
        /// content/material version and static visual configuration as a brief anti-regression fallback.
        /// </summary>
        private void AssignTemporaryFarInfoBoardMaterials(float now)
        {
            int count = m_VisibleDrawItems.Count;
            if (count < 2)
            {
                if (count == 1 && m_VisibleDrawItems[0].Cache != null)
                    m_VisibleDrawItems[0].Cache.ResetFarShareToOwnScreen();
                return;
            }

            bool anyEligibleRecipient = false;
            bool anyFallbackCandidate = false;
            for (int i = 0; i < count; i++)
            {
                var item = m_VisibleDrawItems[i];
                var cache = item.Cache;
                if (cache == null)
                    continue;

                if (item.SignData.Mode != SignMode.TransitInfoBoard ||
                    cache.BakedRevision == item.SignData.ContentRevision ||
                    item.HasDirty ||
                    cache.BakedAssetGeneration != m_AssetGeneration ||
                    cache.InfoBoardTexture == null ||
                    cache.InfoBoardMaterial == null ||
                    cache.PageCount <= 0 ||
                    cache.AdCount > 0)
                {
                    if (cache.LastFarShare.Valid)
                        cache.ResetFarShareToOwnScreen();
                    continue;
                }

                float minRange = SignLogicHelpers.GetFarShareRecipientMinRangeMeters(kMotionRange, cache.Bands != null);
                if (item.DistanceSq <= minRange * minRange)
                {
                    if (cache.LastFarShare.Valid)
                        cache.ResetFarShareToOwnScreen();
                    continue;
                }

                if (FindActiveStagingSlot(item.Entity) >= 0)
                    continue;

                if (cache.LastFarShare.Valid)
                    anyFallbackCandidate = true;

                if (!anyEligibleRecipient)
                {
                    bool isSelectedOrHighlighted = item.Highlighted || m_TransitInfoSystem.IsSelectedBoard(item.Entity);
                    bool pageFlipDue = cache.PageCount > 1 && now >= cache.NextPage;
                    if (SignLogicHelpers.IsFarShareRecipientEligible(
                            item.SignData.Mode,
                            item.DistanceSq,
                            minRange,
                            true,
                            true,
                            true,
                            false,
                            isSelectedOrHighlighted,
                            m_TransitInfoSystem.HasPendingOccupancyRefresh(item.Entity),
                            pageFlipDue,
                            cache.PageCount,
                            in item.Style,
                            cache.AdCount))
                    {
                        anyEligibleRecipient = true;
                    }
                }
            }

            if (!anyEligibleRecipient && !anyFallbackCandidate)
                return;

            if (anyFallbackCandidate)
            {
                m_VisibleItemIndices.Clear();
                for (int i = 0; i < count; i++)
                {
                    var item = m_VisibleDrawItems[i];
                    if (item.Cache != null)
                        m_VisibleItemIndices[item.Entity] = i;
                }
            }

            m_FarShareDonors.Clear();
            if (anyEligibleRecipient)
            {
                for (int i = 0; i < count; i++)
                {
                    if (m_FarShareDonors.Count >= SignLogicHelpers.kMaxFarShareDonorsPerFrame)
                        break;

                    var item = m_VisibleDrawItems[i];
                    var cache = item.Cache;
                    if (cache == null ||
                        item.SignData.Mode != SignMode.TransitInfoBoard ||
                        item.HasDirty)
                    {
                        continue;
                    }

                    int donorStagingSlot = FindActiveStagingSlot(item.Entity);
                    bool donorReady;
                    bool donorRevUpToDate;
                    bool donorAssetMatches;
                    int donorPage;
                    int donorPageCount;
                    int donorAdCount;
                    float donorNextPage;
                    if (donorStagingSlot >= 0)
                    {
                        StagedBoardingSlot slot = m_StagingSlots[donorStagingSlot];
                        donorReady = slot.Texture != null && slot.Material != null;
                        donorRevUpToDate = slot.TargetRevision == item.SignData.ContentRevision;
                        donorAssetMatches = slot.TargetAssetGeneration == m_AssetGeneration;
                        donorPage = slot.Page;
                        donorPageCount = slot.PageCount;
                        donorAdCount = slot.AdCount;
                        donorNextPage = slot.NextPage;
                    }
                    else
                    {
                        donorReady = cache.InfoBoardTexture != null && cache.InfoBoardMaterial != null;
                        donorRevUpToDate = cache.BakedRevision == item.SignData.ContentRevision;
                        donorAssetMatches = cache.BakedAssetGeneration == m_AssetGeneration;
                        donorPage = cache.Page;
                        donorPageCount = cache.PageCount;
                        donorAdCount = cache.AdCount;
                        donorNextPage = cache.NextPage;
                    }

                    if (!donorReady || !donorRevUpToDate || !donorAssetMatches || donorPageCount <= 0 || donorAdCount > 0)
                    {
                        continue;
                    }

                    bool isSelectedOrHighlighted = item.Highlighted || m_TransitInfoSystem.IsSelectedBoard(item.Entity);
                    bool pageFlipDue = donorPageCount > 1 && now >= donorNextPage;
                    if (!SignLogicHelpers.IsFarShareDonorEligible(
                            item.SignData.Mode,
                            true,
                            true,
                            true,
                            false,
                            isSelectedOrHighlighted,
                            m_TransitInfoSystem.HasPendingOccupancyRefresh(item.Entity),
                            pageFlipDue,
                            donorPageCount,
                            in item.Style,
                            donorAdCount))
                    {
                        continue;
                    }

                    if (!m_TransitInfoSystem.TryGetResolvedState(item.Entity, out ResolvedInfoBoardState donorState))
                        continue;

                    bool rounded = SignLogicHelpers.UsesRoundedPanelCorners(item.SignData.Size, item.SignData.Mount, item.Style.PanelShape);
                    int rowsHash = SignLogicHelpers.ComputeInfoBoardDisplayRowsHash(donorState.Rows);
                    InfoBoardScreenShareKey key = InfoBoardScreenShareKey.Create(
                        item.SignData.Size,
                        rounded,
                        donorPage,
                        donorPageCount,
                        donorState.HasBoundStop,
                        donorState.StationName,
                        donorState.EmptyPrompt,
                        donorState.Rows.Count,
                        rowsHash,
                        in item.Style);

                    if (!m_FarShareDonors.TryGetValue(key, out int existingIdx))
                    {
                        m_FarShareDonors[key] = i;
                    }
                    else
                    {
                        int existingStagingSlot = FindActiveStagingSlot(m_VisibleDrawItems[existingIdx].Entity);
                        bool preferCandidate = (donorStagingSlot < 0 && existingStagingSlot >= 0) ||
                            ((donorStagingSlot < 0) == (existingStagingSlot < 0) &&
                             SignLogicHelpers.IsPreferredFarShareDonor(
                                 item.DistanceSq,
                                 m_VisibleDrawItems[existingIdx].DistanceSq,
                                 kMotionRange));
                        if (preferCandidate)
                            m_FarShareDonors[key] = i;
                    }
                }
            }

            if (m_FarShareDonors.Count == 0 && !anyFallbackCandidate)
                return;

            int lookups = 0;
            int recipientIndex = 0;
            for (; recipientIndex < count && lookups < SignLogicHelpers.kMaxFarShareLookupsPerFrame; recipientIndex++)
            {
                var item = m_VisibleDrawItems[recipientIndex];
                var cache = item.Cache;
                if (cache == null ||
                    item.SignData.Mode != SignMode.TransitInfoBoard ||
                    cache.BakedRevision == item.SignData.ContentRevision ||
                    item.HasDirty ||
                    cache.BakedAssetGeneration != m_AssetGeneration ||
                    cache.InfoBoardTexture == null ||
                    cache.InfoBoardMaterial == null ||
                    cache.PageCount <= 0 ||
                    cache.AdCount > 0 ||
                    FindActiveStagingSlot(item.Entity) >= 0)
                {
                    continue;
                }

                float minRange = SignLogicHelpers.GetFarShareRecipientMinRangeMeters(kMotionRange, cache.Bands != null);
                if (item.DistanceSq <= minRange * minRange)
                    continue;

                bool isSelectedOrHighlighted = item.Highlighted || m_TransitInfoSystem.IsSelectedBoard(item.Entity);
                bool pageFlipDue = cache.PageCount > 1 && now >= cache.NextPage;
                bool exactEligible = SignLogicHelpers.IsFarShareRecipientEligible(
                    item.SignData.Mode,
                    item.DistanceSq,
                    minRange,
                    true,
                    true,
                    true,
                    false,
                    isSelectedOrHighlighted,
                    m_TransitInfoSystem.HasPendingOccupancyRefresh(item.Entity),
                    pageFlipDue,
                    cache.PageCount,
                    in item.Style,
                    cache.AdCount);

                bool hasFallback = cache.LastFarShare.Valid;
                if (!exactEligible && !hasFallback)
                    continue;

                if (!m_TransitInfoSystem.TryGetResolvedState(item.Entity, out ResolvedInfoBoardState recState))
                {
                    if (hasFallback)
                        cache.ResetFarShareToOwnScreen();
                    continue;
                }

                lookups++;
                bool rounded = SignLogicHelpers.UsesRoundedPanelCorners(item.SignData.Size, item.SignData.Mount, item.Style.PanelShape);
                bool matchedExact = false;
                if (exactEligible && m_FarShareDonors.Count > 0)
                {
                    int rowsHash = SignLogicHelpers.ComputeInfoBoardDisplayRowsHash(recState.Rows);
                    InfoBoardScreenShareKey key = InfoBoardScreenShareKey.Create(
                        item.SignData.Size,
                        rounded,
                        cache.Page,
                        cache.PageCount,
                        recState.HasBoundStop,
                        recState.StationName,
                        recState.EmptyPrompt,
                        recState.Rows.Count,
                        rowsHash,
                        in item.Style);

                    if (m_FarShareDonors.TryGetValue(key, out int donorIdx) && donorIdx != recipientIndex)
                    {
                        var donorItem = m_VisibleDrawItems[donorIdx];
                        var donorCache = donorItem.Cache;
                        int donorStagingSlot = FindActiveStagingSlot(donorItem.Entity);
                        bool donorMatAvailable = donorStagingSlot >= 0
                            ? m_StagingSlots[donorStagingSlot].Material != null
                            : (donorCache != null && donorCache.InfoBoardMaterial != null);
                        if (donorCache != null &&
                            donorMatAvailable &&
                            m_TransitInfoSystem.TryGetResolvedState(donorItem.Entity, out ResolvedInfoBoardState donorState) &&
                            SignLogicHelpers.AreInfoBoardDisplayRowsEqual(donorState.Rows, recState.Rows))
                        {
                            List<BoardingRowProof> donorMaterialProofs = donorStagingSlot >= 0
                                ? m_StagingSlots[donorStagingSlot].BoardingProofs
                                : donorCache.BakedBoardingProofs;

                            if (HasUnconfirmedNewBoardingForCache(recState, cache.DisplayedBoardingProofs) ||
                                HasUnconfirmedNewBoardingProofs(donorMaterialProofs, cache.DisplayedBoardingProofs))
                            {
                                m_TransitInfoSystem.RequestStaleBoardingRefresh(item.Entity);
                                m_TransitInfoSystem.RequestStaleBoardingRefresh(donorItem.Entity);
                            }
                            else
                            {
                                bool needsDrawSettlement =
                                    donorStagingSlot >= 0 ||
                                    SignLogicHelpers.HasAnyNewBoardingProof(recState.BoardingProofs, cache.DisplayedBoardingProofs) ||
                                    SignLogicHelpers.HasAnyNewBoardingProof(donorMaterialProofs, cache.DisplayedBoardingProofs);

                                if (needsDrawSettlement)
                                {
                                    Material fallbackIfRejected = null;
                                    int fallbackDonorIdxForReject = -1;
                                    if (hasFallback && TryResolveValidatedPreviousFarDonor(
                                            recipientIndex,
                                            in item,
                                            cache,
                                            recState,
                                            rounded,
                                            minRange,
                                            isSelectedOrHighlighted,
                                            pageFlipDue,
                                            now,
                                            out Material fbMat,
                                            out int fbIdx,
                                            out bool fbHasNewBoarding) &&
                                        !fbHasNewBoarding)
                                    {
                                        fallbackIfRejected = fbMat;
                                        fallbackDonorIdxForReject = fbIdx;
                                    }

                                    m_PendingBorrows.Add(new PendingBorrowSettlement
                                    {
                                        RecipientDrawIndex = recipientIndex,
                                        DonorDrawIndex = donorIdx,
                                        DonorStagingSlot = donorStagingSlot,
                                        IsFallback = false,
                                        FallbackMaterial = fallbackIfRejected,
                                        FallbackDonorDrawIndex = fallbackDonorIdxForReject,
                                        ShareKey = key
                                    });
                                    m_HasPendingDrawSettlement = true;
                                    matchedExact = true;
                                }
                                else
                                {
                                    item.OverrideScreenMaterial = donorCache.InfoBoardMaterial;
                                    m_VisibleDrawItems[recipientIndex] = item;
                                    CopyBoardingProofs(donorMaterialProofs, cache.DisplayedBoardingProofs);
                                    cache.LastFarShare = FarShareFallbackRecord.Create(
                                        donorItem.Entity,
                                        donorCache.BakedRevision,
                                        donorCache.InfoBoardMaterialVersion,
                                        donorCache.BakedAssetGeneration,
                                        cache.BakedRevision,
                                        item.SignData.ContentRevision,
                                        in key);
                                    matchedExact = true;
                                }
                            }
                        }
                    }
                }

                if (matchedExact || !hasFallback)
                    continue;

                if (TryResolveValidatedPreviousFarDonor(
                        recipientIndex,
                        in item,
                        cache,
                        recState,
                        rounded,
                        minRange,
                        isSelectedOrHighlighted,
                        pageFlipDue,
                        now,
                        out Material validatedMaterial,
                        out int fallbackDonorIdx,
                        out bool fallbackHasNewBoarding))
                {
                    item.OverrideScreenMaterial = validatedMaterial;
                    m_VisibleDrawItems[recipientIndex] = item;
                    if (fallbackHasNewBoarding)
                    {
                        m_PendingBorrows.Add(new PendingBorrowSettlement
                        {
                            RecipientDrawIndex = recipientIndex,
                            DonorDrawIndex = fallbackDonorIdx,
                            DonorStagingSlot = -1,
                            IsFallback = true,
                            FallbackMaterial = null,
                            FallbackDonorDrawIndex = -1,
                            ShareKey = default
                        });
                        m_HasPendingDrawSettlement = true;
                    }
                    else if (fallbackDonorIdx >= 0 && m_VisibleDrawItems[fallbackDonorIdx].Cache != null)
                    {
                        var fallbackCache = m_VisibleDrawItems[fallbackDonorIdx].Cache;
                        if (cache.BakedBoardingProofs.Count > 0 && fallbackCache.BakedBoardingProofs.Count == 0 &&
                            m_TransitInfoSystem.HasPendingOccupancyRefresh(item.Entity))
                            fallbackCache.DepartureWindow.Observe(fallbackCache.InfoBoardMaterialVersion, UnityEngine.Time.frameCount);
                        CopyBoardingProofs(fallbackCache.BakedBoardingProofs, cache.DisplayedBoardingProofs);
                    }
                }
                else
                {
                    cache.ResetFarShareToOwnScreen();
                }
            }

            // QA177: If the per-frame lookup cap stopped Pass 2 early, any remaining non-staged boards
            // will draw their own screen this frame — clear stale LastFarShare and sync DisplayedBoardingProofs.
            for (; recipientIndex < count; recipientIndex++)
            {
                var skippedItem = m_VisibleDrawItems[recipientIndex];
                var skippedCache = skippedItem.Cache;
                if (skippedCache != null && skippedCache.LastFarShare.Valid && FindActiveStagingSlot(skippedItem.Entity) < 0)
                    skippedCache.ResetFarShareToOwnScreen();
            }
        }

        private bool ProtectDepartureDonor(Entity entity, EntityRenderCache cache, ResolvedInfoBoardState state,
            bool dirty, bool outdated, float now, bool covered)
        {
            if (dirty || outdated || state == null || cache.BakedBoardingProofs.Count != 0 ||
                entity == m_HighlightedEntity ||
                (cache.PageCount > 1 && now >= cache.NextPage) || (cache.AdCount > 1 && now >= cache.NextAd))
                return false;
            return cache.DepartureWindow.ShouldWait(cache.InfoBoardMaterialVersion, UnityEngine.Time.frameCount,
                !m_TransitInfoSystem.IsSelectedBoard(entity), state.BoardingProofs.Count != 0, covered);
        }

        private bool HasUnconfirmedNewBoardingForCache(
            ResolvedInfoBoardState desiredState,
            List<BoardingRowProof> alreadyDisplayedProofs)
        {
            if (desiredState == null)
                return false;
            return HasUnconfirmedNewBoardingProofs(desiredState.BoardingProofs, alreadyDisplayedProofs);
        }

        private bool HasUnconfirmedNewBoardingProofs(
            List<BoardingRowProof> desiredProofs,
            List<BoardingRowProof> alreadyDisplayedProofs)
        {
            if (desiredProofs == null || desiredProofs.Count == 0)
                return false;

            for (int i = 0; i < desiredProofs.Count; i++)
            {
                BoardingRowProof proof = desiredProofs[i];
                if (SignLogicHelpers.ContainsBoardingProof(alreadyDisplayedProofs, in proof))
                    continue;
                if (!m_TransitInfoSystem.IsBoardingProofLive(in proof))
                    return true;
            }
            return false;
        }

        private static void CopyBoardingProofs(List<BoardingRowProof> source, List<BoardingRowProof> destination)
        {
            destination.Clear();
            if (source == null || source.Count == 0)
                return;
            for (int i = 0; i < source.Count; i++)
                destination.Add(source[i]);
        }

        private int FindActiveStagingSlot(Entity entity)
        {
            for (int s = 0; s < m_StagingSlots.Length; s++)
            {
                if (m_StagingSlots[s].InUse && m_StagingSlots[s].TargetEntity == entity)
                    return s;
            }
            return -1;
        }

        private StagedBoardingSlot AcquireStagingSlot(int desiredW, int desiredH, out int slotIndex)
        {
            int emptyFallbackIdx = -1;
            int anyFallbackIdx = -1;
            for (int s = 0; s < m_StagingSlots.Length; s++)
            {
                var slot = m_StagingSlots[s];
                if (slot.InUse)
                    continue;
                if (slot.Texture != null && slot.Texture.width == desiredW && slot.Texture.height == desiredH)
                {
                    slotIndex = s;
                    return slot;
                }
                if (slot.Texture == null && emptyFallbackIdx < 0)
                    emptyFallbackIdx = s;
                if (anyFallbackIdx < 0)
                    anyFallbackIdx = s;
            }
            slotIndex = emptyFallbackIdx >= 0 ? emptyFallbackIdx : anyFallbackIdx;
            return slotIndex >= 0 ? m_StagingSlots[slotIndex] : null;
        }

        private void DiscardAllActiveStagingSlots(bool requestStaleRefresh, float now)
        {
            for (int s = 0; s < m_StagingSlots.Length; s++)
            {
                var slot = m_StagingSlots[s];
                if (!slot.InUse)
                    continue;
                if (slot.TargetCache != null)
                    slot.TargetCache.ResetFarShareToOwnScreen();
                if (requestStaleRefresh && slot.TargetCache != null && slot.TargetEntity != Entity.Null)
                {
                    SignLogicHelpers.ShouldDeferStaleNewBoardingBake(
                        SignMode.TransitInfoBoard,
                        hasDirty: false,
                        assetOutdated: false,
                        isReady: slot.TargetCache.InfoBoardTexture != null && slot.TargetCache.InfoBoardMaterial != null,
                        hasUnconfirmedNewBoarding: true,
                        now: now,
                        contentRevision: slot.TargetRevision,
                        ref slot.TargetCache.StaleBoardingDeferRevision,
                        ref slot.TargetCache.StaleBoardingDeferStartTime);
                    m_TransitInfoSystem?.RequestStaleBoardingRefresh(slot.TargetEntity);
                }
                slot.ClearActiveState();
            }
        }

        private void DiscardActiveStagingSlotForEntity(Entity entity)
        {
            int idx = FindActiveStagingSlot(entity);
            if (idx >= 0)
            {
                var slot = m_StagingSlots[idx];
                if (slot.TargetCache != null)
                    slot.TargetCache.ResetFarShareToOwnScreen();
                slot.ClearActiveState();
            }
        }

        private void ReleaseAllStagingSlots()
        {
            for (int s = 0; s < m_StagingSlots.Length; s++)
                m_StagingSlots[s].DisposeAssets();
        }

        /// <summary>
        /// QA176: Bakes a newly-entering Boarding screen into a bounded 3-slot staging buffer without
        /// overwriting cache.InfoBoardTexture, cache.InfoBoardMaterial, cache.Bands, Page, or Ad state.
        /// Settlement happens once before Game-camera rendering in OnBeginContextRendering (zero re-bake).
        /// </summary>
        private bool TryBakeStagedNewBoardingInfoBoard(
            Entity entity,
            DynamicSignData signData,
            SignStyleData style,
            EntityRenderCache cache,
            ResolvedInfoBoardState state,
            float now,
            out int stagedSlotIndex)
        {
            Vector2Int res = DynamicTextureBaker.GetInfoBoardResolution(signData.Size);
            StagedBoardingSlot slot = AcquireStagingSlot(res.x, res.y, out stagedSlotIndex);
            if (slot == null)
                return false;

            int stagedPage = cache.Page;
            float stagedPageStart = cache.PageStart;
            float priorityUntil = cache.PriorityUntil;
            byte stagedPlaybackMode = cache.PlaybackMode;
            if (cache.PageCount == 0 || stagedPlaybackMode != style.PlaybackMode)
            {
                stagedPage = 0;
                priorityUntil = 0f;
                stagedPageStart = now;
                stagedPlaybackMode = style.PlaybackMode;
            }
            else if (cache.PageCount > 1 && now >= cache.NextPage && priorityUntil <= 0f)
            {
                priorityUntil = 0f;
                stagedPage = SignLogicHelpers.NextBoardPage(stagedPage, cache.PageCount, cache.QueueResume, state.Rows);
                stagedPageStart = now;
            }

            int stagedAdIndex = cache.AdIndex;
            float stagedAdPeriod = SignLogicHelpers.PageSeconds(style.PageSpeed, false);
            float stagedNextAd = cache.NextAd;
            if (cache.AdCount < 2 || cache.AdPeriod != stagedAdPeriod)
            {
                stagedAdIndex = 0;
                stagedNextAd = now + stagedAdPeriod;
            }
            else if (now >= cache.NextAd)
            {
                stagedAdIndex = (stagedAdIndex + 1) % cache.AdCount;
                stagedNextAd = now + stagedAdPeriod;
            }

            DynamicTextureBaker.MotionBands stagedBands = cache.Bands != null
                ? new DynamicTextureBaker.MotionBands()
                : null;

            bool roundedCorners = SignLogicHelpers.UsesRoundedPanelCorners(signData.Size, signData.Mount, style.PanelShape);
            slot.Texture = m_TextureBaker.BakeInfoBoard(
                state.StationName,
                state.Rows,
                state.HasBoundStop,
                signData.Size,
                style,
                stagedPage,
                slot.Texture,
                roundedCorners,
                now - stagedPageStart,
                stagedBands,
                state.EmptyPrompt,
                stagedAdIndex, cache.QueueFocus, cache.QueueReading, cache.History, now, priorityUntil, cache.Rotation);

            if (slot.Texture == null)
            {
                stagedBands?.Release();
                return false;
            }

            m_MaterialManager.ApplyScreenTextureAndEmissive(ref slot.Material, slot.Texture, style.EmissiveIntensity);
            if (slot.Material == null)
            {
                stagedBands?.Release();
                return false;
            }

            int stagedPageCount = m_TextureBaker.PageCount;
            slot.QueueFocus = m_TextureBaker.QueueFocus;
            slot.PriorityUntil = m_TextureBaker.PriorityUntil;
            slot.DisplayedDirection = m_TextureBaker.DisplayedDirection;
            slot.RotationKeys.Clear();
            slot.RotationKeys.AddRange(m_TextureBaker.RotationKeys);
            slot.RotationStop=m_TextureBaker.RotationStop;
            slot.BoardingGroup=m_TextureBaker.CurrentBoardingGroup;
            if (m_TextureBaker.RestartedQueuePage)
            {
                stagedPage = 0;
                stagedPageStart = now;
            }
            slot.InUse = true;
            slot.TargetEntity = entity;
            slot.TargetCache = cache;
            slot.Clock = m_TextureBaker.LastClock;
            slot.TargetRevision = signData.ContentRevision;
            slot.TargetAssetGeneration = m_AssetGeneration;
            slot.Bands = stagedBands;
            slot.AdCount = m_TextureBaker.AdCount;
            slot.PageCount = stagedPageCount;
            slot.Page = stagedPage % stagedPageCount;
            slot.ReadingSince = m_TextureBaker.ReadingStart(cache.QueueReading,cache.ReadingSince,now);
            (slot.QueueResume,slot.QueueReading,slot.QueueRetry) = m_TextureBaker.FinishQueuePage(
                cache.QueueResume,cache.Page,now-cache.ReadingSince,cache.QueueReading,cache.QueueRetry);
            slot.PageStart = stagedPageStart;
            slot.PlaybackMode = stagedPlaybackMode;
            slot.AdIndex = stagedAdIndex;
            slot.AdPeriod = stagedAdPeriod;
            slot.NextAd = stagedNextAd;
            slot.HasMarquee = m_TextureBaker.HasMarquee;
            slot.NextMotion = now + kMotionInterval;
            float dwell = SignLogicHelpers.PageSeconds(style.PageSpeed, style.PlaybackMode == 0 && style.OverflowMode == 0);
            slot.NextPage = m_TextureBaker.NextQueueWake(stagedPageStart + Math.Max(dwell, m_TextureBaker.MinimumDwell));
            CopyBoardingProofs(state.BoardingProofs, slot.BoardingProofs);
            return true;
        }

        private void CommitStagedSlot(StagedBoardingSlot slot)
        {
            EntityRenderCache cache = slot.TargetCache;

            Texture2D oldTex = cache.InfoBoardTexture;
            cache.InfoBoardTexture = slot.Texture;
            slot.Texture = oldTex;

            Material oldMat = cache.InfoBoardMaterial;
            cache.InfoBoardMaterial = slot.Material;
            slot.Material = oldMat;

            if (slot.Bands != null)
            {
                if (SignLogicHelpers.ShouldAdoptStagedMotionBandsOnCommit(
                        hasStagedBands: true,
                        cacheStillHasActiveBands: cache.Bands != null,
                        cacheStillTrackedInAnimatedList: m_Animated.Contains(cache)))
                {
                    cache.Bands.Release();
                    cache.Bands = slot.Bands;
                    slot.Bands = null;
                }
                else
                {
                    slot.Bands.Release();
                    slot.Bands = null;
                }
            }

            cache.Page = slot.Page;
            cache.QueueFocus = slot.QueueFocus;
            cache.PriorityUntil = slot.PriorityUntil;
            DynamicTextureBaker.QueueRotation.Commit(ref cache.Rotation,slot.RotationKeys,slot.Page,UnityEngine.Time.unscaledTime,slot.RotationStop,slot.BoardingGroup);
            DynamicTextureBaker.DirectionHistory.Commit(ref cache.History,slot.DisplayedDirection,UnityEngine.Time.unscaledTime);
            cache.QueueReading = slot.QueueReading;
            cache.QueueRetry = slot.QueueRetry;
            cache.ReadingSince = slot.ReadingSince;
            cache.QueueResume = slot.QueueResume;
            cache.PageCount = slot.PageCount;
            cache.PageStart = slot.PageStart;
            cache.NextPage = slot.NextPage;
            cache.PlaybackMode = slot.PlaybackMode;
            cache.AdIndex = slot.AdIndex;
            cache.AdCount = slot.AdCount;
            cache.AdPeriod = slot.AdPeriod;
            cache.NextAd = slot.NextAd;
            cache.HasMarquee = slot.HasMarquee;
            cache.NextMotion = slot.NextMotion;

            cache.Clock = slot.Clock;
            cache.BakedRevision = slot.TargetRevision;
            cache.BakedAssetGeneration = slot.TargetAssetGeneration;
            cache.InfoBoardMaterialVersion++;
            cache.LastFarShare = default;
            CopyBoardingProofs(slot.BoardingProofs, cache.BakedBoardingProofs);
            CopyBoardingProofs(slot.BoardingProofs, cache.DisplayedBoardingProofs);
            cache.StaleBoardingDeferRevision = 0;
            cache.StaleBoardingDeferStartTime = -1f;
            Entity committedEntity = slot.TargetEntity;

            slot.ClearActiveState();
            RecordRecentBakedInfoBoard(committedEntity);
        }

        private void RecordRecentBakedInfoBoard(Entity entity)
        {
            if (entity == Entity.Null)
                return;

            int existingIdx = -1;
            for (int i = 0; i < m_RecentBakedInfoBoardCount; i++)
            {
                if (m_RecentBakedInfoBoards[i] == entity)
                {
                    existingIdx = i;
                    break;
                }
            }

            if (existingIdx == 0)
                return;

            int shiftLimit = existingIdx > 0
                ? existingIdx
                : Math.Min(m_RecentBakedInfoBoardCount, m_RecentBakedInfoBoards.Length - 1);
            for (int i = shiftLimit; i > 0; i--)
                m_RecentBakedInfoBoards[i] = m_RecentBakedInfoBoards[i - 1];
            m_RecentBakedInfoBoards[0] = entity;
            if (existingIdx < 0 && m_RecentBakedInfoBoardCount < m_RecentBakedInfoBoards.Length)
                m_RecentBakedInfoBoardCount++;
        }

        private void TryRegisterSameFrameShareDonor(
            Entity entity,
            in DynamicSignData signData,
            in SignStyleData style,
            EntityRenderCache cache,
            ResolvedInfoBoardState state,
            int stagedSlotIndex,
            bool hasDirty,
            bool highlighted,
            float now)
        {
            if (cache == null || state == null || signData.Mode != SignMode.TransitInfoBoard)
                return;

            bool donorReady;
            bool donorRevUpToDate;
            bool donorAssetMatches;
            int donorPage;
            int donorPageCount;
            int donorAdCount;
            float donorNextPage;
            if (stagedSlotIndex >= 0)
            {
                if (stagedSlotIndex >= m_StagingSlots.Length)
                    return;
                StagedBoardingSlot slot = m_StagingSlots[stagedSlotIndex];
                if (!slot.InUse || slot.TargetEntity != entity)
                    return;
                donorReady = slot.Texture != null && slot.Material != null;
                donorRevUpToDate = slot.TargetRevision == signData.ContentRevision;
                donorAssetMatches = slot.TargetAssetGeneration == m_AssetGeneration;
                donorPage = slot.Page;
                donorPageCount = slot.PageCount;
                donorAdCount = slot.AdCount;
                donorNextPage = slot.NextPage;
            }
            else
            {
                donorReady = cache.InfoBoardTexture != null && cache.InfoBoardMaterial != null;
                donorRevUpToDate = cache.BakedRevision == signData.ContentRevision;
                donorAssetMatches = cache.BakedAssetGeneration == m_AssetGeneration;
                donorPage = cache.Page;
                donorPageCount = cache.PageCount;
                donorAdCount = cache.AdCount;
                donorNextPage = cache.NextPage;
            }

            bool isSelectedOrHighlighted = highlighted || m_TransitInfoSystem.IsSelectedBoard(entity);
            bool pageFlipDue = donorPageCount > 1 && now >= donorNextPage;
            if (!SignLogicHelpers.IsFarShareDonorEligible(
                    signData.Mode,
                    donorReady,
                    donorRevUpToDate,
                    donorAssetMatches,
                    hasDirty,
                    isSelectedOrHighlighted,
                    m_TransitInfoSystem.HasPendingOccupancyRefresh(entity),
                    pageFlipDue,
                    donorPageCount,
                    in style,
                    donorAdCount))
            {
                return;
            }

            bool rounded = SignLogicHelpers.UsesRoundedPanelCorners(signData.Size, signData.Mount, style.PanelShape);
            int rowsHash = SignLogicHelpers.ComputeInfoBoardDisplayRowsHash(state.Rows);
            InfoBoardScreenShareKey key = InfoBoardScreenShareKey.Create(
                signData.Size,
                rounded,
                donorPage,
                donorPageCount,
                state.HasBoundStop,
                state.StationName,
                state.EmptyPrompt,
                state.Rows.Count,
                rowsHash,
                in style);

            if (m_SameFrameShareDonors.TryGetValue(key, out SameFrameShareDonorHint existing))
            {
                if (existing.StagingSlot < 0 && stagedSlotIndex >= 0)
                    return;
            }
            else if (m_SameFrameShareDonors.Count >= 16)
            {
                return;
            }

            m_SameFrameShareDonors[key] = new SameFrameShareDonorHint
            {
                Entity = entity,
                Cache = cache,
                StagingSlot = stagedSlotIndex
            };
        }

        private void EnsureSameFrameShareDonorsSeeded(
            float now,
            float3 camPos,
            in SignLogicHelpers.SignRanges ranges)
        {
            if (m_SameFrameShareDonorsSeeded)
                return;
            m_SameFrameShareDonorsSeeded = true;

            for (int r = 0; r < m_RecentBakedInfoBoardCount; r++)
            {
                Entity dEntity = m_RecentBakedInfoBoards[r];
                if (dEntity == Entity.Null ||
                    !EntityManager.Exists(dEntity) ||
                    EntityManager.HasComponent<Deleted>(dEntity) ||
                    EntityManager.HasComponent<SignDirtyTag>(dEntity) ||
                    !EntityManager.HasComponent<Game.Objects.Transform>(dEntity) ||
                    !EntityManager.HasComponent<DynamicSignData>(dEntity) ||
                    !EntityManager.HasComponent<SignStyleData>(dEntity) ||
                    !m_RenderCaches.TryGetValue(dEntity, out EntityRenderCache dCache))
                {
                    continue;
                }

                float3 dPos = EntityManager.GetComponentData<Game.Objects.Transform>(dEntity).m_Position;
                float dDistSq = math.distancesq(camPos, dPos);
                if (dDistSq > ranges.MaxContentSq)
                    continue;

                var dSignData = EntityManager.GetComponentData<DynamicSignData>(dEntity);
                if (ranges.Detail(dDistSq, dSignData.Mode, dSignData.Size) != SignLogicHelpers.SignDetail.Content ||
                    dSignData.Mode != SignMode.TransitInfoBoard ||
                    dCache.BakedRevision != dSignData.ContentRevision ||
                    dCache.BakedAssetGeneration != m_AssetGeneration ||
                    dCache.InfoBoardTexture == null ||
                    dCache.InfoBoardMaterial == null)
                {
                    continue;
                }

                if (!m_TransitInfoSystem.TryGetResolvedState(dEntity, out ResolvedInfoBoardState dState))
                    continue;

                var dStyle = EntityManager.GetComponentData<SignStyleData>(dEntity);
                TryRegisterSameFrameShareDonor(
                    dEntity, in dSignData, in dStyle, dCache, dState,
                    stagedSlotIndex: -1, hasDirty: false, highlighted: dEntity == m_HighlightedEntity, now: now);
            }
        }

        private bool IsCoveredByLiveFarShareForScheduling(
            Entity entity,
            in DynamicSignData signData,
            in SignStyleData style,
            EntityRenderCache cache,
            ResolvedInfoBoardState recState,
            float distanceSq,
            bool hasDirty,
            bool assetOutdated,
            bool scrollChanged,
            bool highlighted,
            float now,
            float3 camPos,
            in SignLogicHelpers.SignRanges ranges)
        {
            if (cache == null || recState == null)
                return false;

            bool isSelectedOrHighlighted = highlighted || m_TransitInfoSystem.IsSelectedBoard(entity);
            bool hasPendingLogic = m_TransitInfoSystem.HasPendingOccupancyRefresh(entity);
            bool pageFlipDue = cache.PageCount > 1 && now >= cache.NextPage;

            if (!SignLogicHelpers.CanDeferCoveredFarShareInfoBoardBake(
                    signData.Mode,
                    distanceSq,
                    SignLogicHelpers.kMidRangeShareMinMeters,
                    isReady: cache.InfoBoardTexture != null && cache.InfoBoardMaterial != null,
                    contentChanged: cache.BakedRevision != signData.ContentRevision,
                    assetGenerationMatches: !assetOutdated,
                    hasDirty: hasDirty,
                    scrollChanged: scrollChanged,
                    isSelectedOrHighlighted: isSelectedOrHighlighted,
                    hasPendingLogicRefresh: hasPendingLogic,
                    pageFlipDue: pageFlipDue,
                    pageCount: cache.PageCount,
                    hasActiveMotionBands: cache.Bands != null,
                    in style,
                    cachedAdCount: cache.AdCount,
                    hasVerifiedLiveMatchingDonor: true))
            {
                return false;
            }

            // O(1) Check A: Already displaying an exact-matched live donor for this exact ContentRevision.
            FarShareFallbackRecord prev = cache.LastFarShare;
            if (prev.Valid &&
                prev.DonorEntity != Entity.Null &&
                prev.DonorEntity != entity &&
                prev.RecipientMatchedContentRevision == signData.ContentRevision &&
                prev.RecipientBakedRevisionAtMatch == cache.BakedRevision &&
                prev.DonorAssetGeneration == m_AssetGeneration &&
                EntityManager.Exists(prev.DonorEntity) &&
                !EntityManager.HasComponent<Deleted>(prev.DonorEntity) &&
                !EntityManager.HasComponent<SignDirtyTag>(prev.DonorEntity) &&
                EntityManager.HasComponent<Game.Objects.Transform>(prev.DonorEntity) &&
                EntityManager.HasComponent<DynamicSignData>(prev.DonorEntity) &&
                EntityManager.HasComponent<SignStyleData>(prev.DonorEntity) &&
                m_RenderCaches.TryGetValue(prev.DonorEntity, out EntityRenderCache prevDonorCache) &&
                prevDonorCache.InfoBoardTexture != null &&
                prevDonorCache.InfoBoardMaterial != null &&
                prevDonorCache.BakedRevision == prev.DonorBakedRevision &&
                prevDonorCache.BakedRevision == EntityManager.GetComponentData<DynamicSignData>(prev.DonorEntity).ContentRevision &&
                prevDonorCache.InfoBoardMaterialVersion == prev.DonorMaterialVersion &&
                prevDonorCache.BakedAssetGeneration == m_AssetGeneration &&
                prevDonorCache.PageCount > 0 &&
                !(prevDonorCache.PageCount > 1 && now >= prevDonorCache.NextPage) &&
                prev.DonorEntity != m_HighlightedEntity &&
                !m_TransitInfoSystem.IsSelectedBoard(prev.DonorEntity) &&
                !m_TransitInfoSystem.HasPendingOccupancyRefresh(prev.DonorEntity))
            {
                float3 pdPos = EntityManager.GetComponentData<Game.Objects.Transform>(prev.DonorEntity).m_Position;
                float pdDistSq = math.distancesq(camPos, pdPos);
                var pdSignData = EntityManager.GetComponentData<DynamicSignData>(prev.DonorEntity);
                if (ranges.Detail(pdDistSq, pdSignData.Mode, pdSignData.Size) == SignLogicHelpers.SignDetail.Content)
                {
                    var pdStyle = EntityManager.GetComponentData<SignStyleData>(prev.DonorEntity);
                    if (SignLogicHelpers.IsInfoBoardStyleShareable(in pdStyle, prevDonorCache.AdCount) &&
                        !HasUnconfirmedNewBoardingProofs(prevDonorCache.BakedBoardingProofs, cache.DisplayedBoardingProofs))
                    {
                        return true;
                    }
                }
            }

            // O(1) Check B: Same-frame baked/staged or recently-committed (<=8 hints, zero full-table scan) exact donor.
            EnsureSameFrameShareDonorsSeeded(now, camPos, in ranges);
            if (m_SameFrameShareDonors.Count == 0)
                return false;

            bool rounded = SignLogicHelpers.UsesRoundedPanelCorners(signData.Size, signData.Mount, style.PanelShape);
            int rowsHash = SignLogicHelpers.ComputeInfoBoardDisplayRowsHash(recState.Rows);
            InfoBoardScreenShareKey recKey = InfoBoardScreenShareKey.Create(
                signData.Size,
                rounded,
                cache.Page,
                cache.PageCount,
                recState.HasBoundStop,
                recState.StationName,
                recState.EmptyPrompt,
                recState.Rows.Count,
                rowsHash,
                in style);

            if (!m_SameFrameShareDonors.TryGetValue(recKey, out SameFrameShareDonorHint hint) ||
                hint.Entity == Entity.Null ||
                hint.Entity == entity ||
                hint.Cache == null ||
                !EntityManager.Exists(hint.Entity) ||
                EntityManager.HasComponent<Deleted>(hint.Entity) ||
                !m_TransitInfoSystem.TryGetResolvedState(hint.Entity, out ResolvedInfoBoardState donorState) ||
                !SignLogicHelpers.AreInfoBoardDisplayRowsEqual(donorState.Rows, recState.Rows))
            {
                return false;
            }

            List<BoardingRowProof> donorProofs = hint.StagingSlot >= 0
                ? m_StagingSlots[hint.StagingSlot].BoardingProofs
                : hint.Cache.BakedBoardingProofs;
            if (HasUnconfirmedNewBoardingForCache(recState, cache.DisplayedBoardingProofs) ||
                HasUnconfirmedNewBoardingProofs(donorProofs, cache.DisplayedBoardingProofs))
            {
                return false;
            }

            return true;
        }

        private bool IsNearStaticCopyAvailable()
        {
            if (m_CopyTextureRuntimeDisabled)
                return false;
            if (!m_CopyTextureSupportChecked)
            {
                m_CopyTextureSupportChecked = true;
                m_SupportsCopyTextureBasic = (SystemInfo.copyTextureSupport & CopyTextureSupport.Basic) != 0;
            }
            return m_SupportsCopyTextureBasic;
        }

        // Only index fresh departure bakes. Empty proof lists alone are not a reason
        // to scan or index every idle board in the city.
        private static bool IsClearingNearBoard(EntityRenderCache cache, ResolvedInfoBoardState state, float distanceSq)
        {
            return state != null && distanceSq <= SignLogicHelpers.kNearStaticCopyMaxRangeMeters * SignLogicHelpers.kNearStaticCopyMaxRangeMeters &&
                cache.BakedBoardingProofs.Count != 0 && state.BoardingProofs.Count == 0;
        }

        private void RegisterClearedNearBoard(Entity entity, in DynamicSignData data, in SignStyleData style,
            EntityRenderCache cache, ResolvedInfoBoardState state, bool highlighted)
        {
            if (m_NearCopyDonors.Count >= SignLogicHelpers.kMaxNearStaticCopyDonorsPerFrame ||
                cache.BakedBoardingProofs.Count != 0 ||
                !SignLogicHelpers.IsNearStaticCopyDepartureDonorEligible(IsNearStaticCopyAvailable(), data.Mode,
                    cache.InfoBoardTexture != null && cache.InfoBoardMaterial != null,
                    revisionUpToDate: cache.BakedRevision == data.ContentRevision, assetGenerationMatches: cache.BakedAssetGeneration == m_AssetGeneration,
                    hasDirty: false, highlighted || m_TransitInfoSystem.IsSelectedBoard(entity),
                    m_TransitInfoSystem.HasPendingOccupancyRefresh(entity), cache.Page, cache.PageCount,
                    cache.Bands != null, cache.HasMarquee, in style, cache.AdCount, cache.PlaybackMode))
                return;
            var visual = InfoBoardScreenShareKey.Create(data.Size,
                SignLogicHelpers.UsesRoundedPanelCorners(data.Size, data.Mount, style.PanelShape),
                cache.Page, cache.PageCount, state.HasBoundStop, state.StationName, state.EmptyPrompt,
                state.Rows.Count, SignLogicHelpers.ComputeInfoBoardDisplayRowsHash(state.Rows), in style);
            var key = new NearStaticCopyDonorKey(in visual, SignLogicHelpers.ComputeBoardingProofsHash(state.BoardingProofs));
            m_NearCopyDonors[key] = new NearStaticCopyDonor
            {
                Entity = entity, Cache = cache, StagingSlot = -1, ExpectedRevision = data.ContentRevision,
                ExpectedMaterialVersion = cache.InfoBoardMaterialVersion
            };
        }

        private void TryRegisterStagedNearStaticCopyDonor(
            Entity entity,
            in DynamicSignData signData,
            in SignStyleData style,
            EntityRenderCache cache,
            ResolvedInfoBoardState state,
            int stagedSlotIndex,
            bool hasDirty,
            bool highlighted)
        {
            if (!IsNearStaticCopyAvailable() ||
                stagedSlotIndex < 0 ||
                stagedSlotIndex >= m_StagingSlots.Length ||
                m_NearCopyDonors.Count >= SignLogicHelpers.kMaxNearStaticCopyDonorsPerFrame ||
                cache == null ||
                state == null)
            {
                return;
            }

            StagedBoardingSlot slot = m_StagingSlots[stagedSlotIndex];
            if (!slot.InUse || slot.TargetEntity != entity)
                return;

            bool isSelectedOrHighlighted = highlighted || m_TransitInfoSystem.IsSelectedBoard(entity);
            bool hasPendingLogic = m_TransitInfoSystem.HasPendingOccupancyRefresh(entity);
            if (!SignLogicHelpers.IsNearStaticCopyDonorEligible(
                    supportsCopyTextureBasic: true,
                    signData.Mode,
                    isReady: slot.Texture != null && slot.Material != null,
                    revisionUpToDate: slot.TargetRevision == signData.ContentRevision,
                    assetGenerationMatches: slot.TargetAssetGeneration == m_AssetGeneration,
                    hasDirty: hasDirty,
                    isSelectedOrHighlighted: isSelectedOrHighlighted,
                    hasPendingLogicRefresh: hasPendingLogic,
                    page: slot.Page,
                    pageCount: slot.PageCount,
                    hasActiveMotionBands: slot.Bands != null,
                    hasMarquee: slot.HasMarquee,
                    hasBoardingProofs: slot.BoardingProofs.Count > 0,
                    in style,
                    cachedAdCount: slot.AdCount,
                    cachedPlaybackMode: slot.PlaybackMode))
            {
                return;
            }

            bool rounded = SignLogicHelpers.UsesRoundedPanelCorners(signData.Size, signData.Mount, style.PanelShape);
            int rowsHash = SignLogicHelpers.ComputeInfoBoardDisplayRowsHash(state.Rows);
            InfoBoardScreenShareKey visualKey = InfoBoardScreenShareKey.Create(
                signData.Size,
                rounded,
                slot.Page,
                slot.PageCount,
                state.HasBoundStop,
                state.StationName,
                state.EmptyPrompt,
                state.Rows.Count,
                rowsHash,
                in style);
            var donorKey = new NearStaticCopyDonorKey(in visualKey, SignLogicHelpers.ComputeBoardingProofsHash(slot.BoardingProofs));
            if (!m_NearCopyDonors.ContainsKey(donorKey))
            {
                m_NearCopyDonors[donorKey] = new NearStaticCopyDonor
                {
                    Entity = entity,
                    Cache = cache,
                    StagingSlot = stagedSlotIndex,
                    ExpectedRevision = slot.TargetRevision,
                    ExpectedMaterialVersion = 0
                };
            }
        }

        private void EnsureNearStaticCopyCommittedDonorsIndexed(
            in NativeArray<Entity> entities,
            in NativeArray<Game.Objects.Transform> transforms,
            float3 camPos,
            in SignLogicHelpers.SignRanges ranges)
        {
            if (m_NearCopyCommittedIndexBuilt)
                return;
            m_NearCopyCommittedIndexBuilt = true;

            int count = entities.Length;
            for (int d = 0; d < count; d++)
            {
                if (m_NearCopyDonors.Count >= SignLogicHelpers.kMaxNearStaticCopyDonorsPerFrame)
                    break;

                Entity dEntity = entities[d];
                if (!m_RenderCaches.TryGetValue(dEntity, out EntityRenderCache dCache) ||
                    dCache.Mode != SignMode.TransitInfoBoard ||
                    dCache.BakedBoardingProofs.Count == 0 ||
                    dCache.InfoBoardTexture == null ||
                    dCache.InfoBoardMaterial == null ||
                    dCache.BakedAssetGeneration != m_AssetGeneration ||
                    dCache.Bands != null ||
                    dCache.HasMarquee ||
                    dCache.Page != 0 ||
                    dCache.PageCount != 1 ||
                    dCache.AdCount != 0 ||
                    dCache.PlaybackMode != 0)
                {
                    continue;
                }

                float dDistSq = math.distancesq(camPos, transforms[d].m_Position);
                if (dDistSq > ranges.MaxContentSq)
                    continue;

                if (FindActiveStagingSlot(dEntity) >= 0)
                    continue;

                var dSignData = EntityManager.GetComponentData<DynamicSignData>(dEntity);
                if (ranges.Detail(dDistSq, dSignData.Mode, dSignData.Size) != SignLogicHelpers.SignDetail.Content ||
                    dCache.BakedRevision != dSignData.ContentRevision)
                    continue;

                var dStyle = EntityManager.GetComponentData<SignStyleData>(dEntity);
                bool dDirty = EntityManager.HasComponent<SignDirtyTag>(dEntity);
                bool dSelectedOrHighlighted = dEntity == m_HighlightedEntity || m_TransitInfoSystem.IsSelectedBoard(dEntity);
                bool dPendingLogic = m_TransitInfoSystem.HasPendingOccupancyRefresh(dEntity);
                if (!SignLogicHelpers.IsNearStaticCopyDonorEligible(
                        supportsCopyTextureBasic: true,
                        dSignData.Mode,
                        isReady: true,
                        revisionUpToDate: true,
                        assetGenerationMatches: true,
                        hasDirty: dDirty,
                        isSelectedOrHighlighted: dSelectedOrHighlighted,
                        hasPendingLogicRefresh: dPendingLogic,
                        page: dCache.Page,
                        pageCount: dCache.PageCount,
                        hasActiveMotionBands: false,
                        hasMarquee: false,
                        hasBoardingProofs: true,
                        in dStyle,
                        cachedAdCount: dCache.AdCount,
                        cachedPlaybackMode: dCache.PlaybackMode))
                {
                    continue;
                }

                if (!m_TransitInfoSystem.TryGetResolvedState(dEntity, out ResolvedInfoBoardState dState) ||
                    !SignLogicHelpers.AreBoardingProofListsEqual(dCache.BakedBoardingProofs, dState.BoardingProofs))
                {
                    continue;
                }

                bool dRounded = SignLogicHelpers.UsesRoundedPanelCorners(dSignData.Size, dSignData.Mount, dStyle.PanelShape);
                int dRowsHash = SignLogicHelpers.ComputeInfoBoardDisplayRowsHash(dState.Rows);
                InfoBoardScreenShareKey dVisualKey = InfoBoardScreenShareKey.Create(
                    dSignData.Size,
                    dRounded,
                    dCache.Page,
                    dCache.PageCount,
                    dState.HasBoundStop,
                    dState.StationName,
                    dState.EmptyPrompt,
                    dState.Rows.Count,
                    dRowsHash,
                    in dStyle);
                var dKey = new NearStaticCopyDonorKey(in dVisualKey, SignLogicHelpers.ComputeBoardingProofsHash(dCache.BakedBoardingProofs));
                if (!m_NearCopyDonors.TryGetValue(dKey, out NearStaticCopyDonor existing) || existing.StagingSlot >= 0)
                {
                    m_NearCopyDonors[dKey] = new NearStaticCopyDonor
                    {
                        Entity = dEntity,
                        Cache = dCache,
                        StagingSlot = -1,
                        ExpectedRevision = dCache.BakedRevision,
                        ExpectedMaterialVersion = dCache.InfoBoardMaterialVersion
                    };
                }
            }
        }

        private bool TryQueueNearStaticCopy(
            Entity entity,
            in DynamicSignData signData,
            in SignStyleData style,
            EntityRenderCache cache,
            ResolvedInfoBoardState recState,
            float distanceSq,
            bool hasDirty,
            bool assetOutdated,
            bool highlighted,
            in NativeArray<Entity> entities,
            in NativeArray<Game.Objects.Transform> transforms,
            float3 camPos,
            in SignLogicHelpers.SignRanges ranges)
        {
            if (cache == null ||
                recState == null ||
                !IsNearStaticCopyAvailable() ||
                m_PendingNearCopies.Count >= SignLogicHelpers.kMaxNearStaticCopiesPerFrame ||
                distanceSq > SignLogicHelpers.kNearStaticCopyMaxRangeMeters * SignLogicHelpers.kNearStaticCopyMaxRangeMeters)
                return false;

            bool isSelectedOrHighlighted = highlighted || m_TransitInfoSystem.IsSelectedBoard(entity);
            bool hasPendingLogic = m_TransitInfoSystem.HasPendingOccupancyRefresh(entity);
            bool hasNewBoarding = SignLogicHelpers.HasAnyNewBoardingProof(recState.BoardingProofs, cache.BakedBoardingProofs);
            bool clearing = !hasNewBoarding && IsClearingNearBoard(cache, recState, distanceSq);
            if (!hasNewBoarding && !clearing)
                return false;

            bool hasUnconfirmed = HasUnconfirmedNewBoardingForCache(recState, cache.BakedBoardingProofs);
            if (clearing)
            {
                if (!SignLogicHelpers.IsNearStaticCopyDepartureRecipientEligible(true, m_PendingNearCopies.Count,
                    signData.Mode, distanceSq, cache.InfoBoardTexture != null && cache.InfoBoardMaterial != null,
                    cache.BakedRevision != signData.ContentRevision, !assetOutdated, hasDirty, isSelectedOrHighlighted,
                    hasPendingLogic, cache.Page, cache.PageCount, cache.Bands != null, cache.HasMarquee,
                    clearing, hasUnconfirmed, in style, cache.AdCount, cache.PlaybackMode))
                    return false;
            }
            else if (!SignLogicHelpers.IsNearStaticCopyRecipientEligible(
                    supportsCopyTextureBasic: true,
                    copiesQueuedThisFrame: m_PendingNearCopies.Count,
                    mode: signData.Mode,
                    distanceSq: distanceSq,
                    isReady: cache.InfoBoardTexture != null && cache.InfoBoardMaterial != null,
                    contentChanged: cache.BakedRevision != signData.ContentRevision,
                    assetGenerationMatches: !assetOutdated,
                    hasDirty: hasDirty,
                    isSelectedOrHighlighted: isSelectedOrHighlighted,
                    hasPendingLogicRefresh: hasPendingLogic,
                    page: cache.Page,
                    pageCount: cache.PageCount,
                    hasActiveMotionBands: cache.Bands != null,
                    hasMarquee: cache.HasMarquee,
                    hasNewBoardingProof: true,
                    hasUnconfirmedNewBoarding: hasUnconfirmed,
                    in style,
                    cachedAdCount: cache.AdCount,
                    cachedPlaybackMode: cache.PlaybackMode))
            {
                return false;
            }

            bool rounded = SignLogicHelpers.UsesRoundedPanelCorners(signData.Size, signData.Mount, style.PanelShape);
            int rowsHash = SignLogicHelpers.ComputeInfoBoardDisplayRowsHash(recState.Rows);
            InfoBoardScreenShareKey visualKey = InfoBoardScreenShareKey.Create(
                signData.Size,
                rounded,
                cache.Page,
                cache.PageCount,
                recState.HasBoundStop,
                recState.StationName,
                recState.EmptyPrompt,
                recState.Rows.Count,
                rowsHash,
                in style);
            var recKey = new NearStaticCopyDonorKey(in visualKey, SignLogicHelpers.ComputeBoardingProofsHash(recState.BoardingProofs));

            if (!m_NearCopyDonors.TryGetValue(recKey, out NearStaticCopyDonor donor))
            {
                if (!clearing && !m_NearCopyCommittedIndexBuilt)
                {
                    EnsureNearStaticCopyCommittedDonorsIndexed(
                        in entities, in transforms, camPos, in ranges);
                    m_NearCopyDonors.TryGetValue(recKey, out donor);
                }
            }

            if (donor.Entity == Entity.Null || donor.Entity == entity || donor.Cache == null)
                return false;

            Texture2D donorTex;
            List<BoardingRowProof> donorProofs;
            if (donor.StagingSlot >= 0)
            {
                if (donor.StagingSlot >= m_StagingSlots.Length)
                    return false;
                StagedBoardingSlot slot = m_StagingSlots[donor.StagingSlot];
                if (!slot.InUse || slot.TargetEntity != donor.Entity)
                    return false;
                donorTex = slot.Texture;
                donorProofs = slot.BoardingProofs;
            }
            else
            {
                donorTex = donor.Cache.InfoBoardTexture;
                donorProofs = donor.Cache.BakedBoardingProofs;
            }

            Texture2D recTex = cache.InfoBoardTexture;
            bool texCompatible = SignLogicHelpers.AreTexturesCopyCompatible(
                sourceExists: donorTex != null,
                destExists: recTex != null,
                sameObjectReference: ReferenceEquals(donorTex, recTex),
                srcWidth: donorTex != null ? donorTex.width : 0,
                srcHeight: donorTex != null ? donorTex.height : 0,
                srcFormat: donorTex != null ? donorTex.format : TextureFormat.RGBA32,
                srcMipCount: donorTex != null ? donorTex.mipmapCount : 0,
                dstWidth: recTex != null ? recTex.width : 0,
                dstHeight: recTex != null ? recTex.height : 0,
                dstFormat: recTex != null ? recTex.format : TextureFormat.RGBA32,
                dstMipCount: recTex != null ? recTex.mipmapCount : 0);
            if (!texCompatible)
                return false;

            if (!m_TransitInfoSystem.TryGetResolvedState(donor.Entity, out ResolvedInfoBoardState donorState) ||
                !SignLogicHelpers.AreInfoBoardDisplayRowsEqual(donorState.Rows, recState.Rows) ||
                !SignLogicHelpers.AreBoardingProofListsEqual(donorProofs, recState.BoardingProofs))
            {
                return false;
            }

            m_PendingNearCopies.Add(new PendingNearStaticCopy
            {
                RecipientEntity = entity,
                RecipientCache = cache,
                RecipientBakedRevision = cache.BakedRevision,
                TargetRevision = signData.ContentRevision,
                DonorEntity = donor.Entity,
                DonorCache = donor.Cache,
                DonorStagingSlot = donor.StagingSlot,
                ExpectedDonorRevision = donor.ExpectedRevision,
                ExpectedDonorMaterialVersion = donor.ExpectedMaterialVersion
            });
            m_HasPendingDrawSettlement = true;
            return true;
        }

        private void SettlePendingNearStaticCopies(float now)
        {
            if (m_PendingNearCopies.Count == 0)
                return;

            int copiesExecuted = 0;
            for (int c = 0; c < m_PendingNearCopies.Count; c++)
            {
                PendingNearStaticCopy pending = m_PendingNearCopies[c];
                EntityRenderCache recCache = null;
                EntityRenderCache donorCache = null;
                bool recAlive = pending.RecipientEntity != Entity.Null &&
                    EntityManager.Exists(pending.RecipientEntity) &&
                    !EntityManager.HasComponent<Deleted>(pending.RecipientEntity) &&
                    !EntityManager.HasComponent<SignDirtyTag>(pending.RecipientEntity) &&
                    m_RenderCaches.TryGetValue(pending.RecipientEntity, out recCache) &&
                    ReferenceEquals(recCache, pending.RecipientCache) &&
                    recCache.InfoBoardTexture != null &&
                    recCache.InfoBoardMaterial != null;

                bool donorAlive = pending.DonorEntity != Entity.Null &&
                    EntityManager.Exists(pending.DonorEntity) &&
                    !EntityManager.HasComponent<Deleted>(pending.DonorEntity) &&
                    !EntityManager.HasComponent<SignDirtyTag>(pending.DonorEntity) &&
                    m_RenderCaches.TryGetValue(pending.DonorEntity, out donorCache) &&
                    ReferenceEquals(donorCache, pending.DonorCache) &&
                    donorCache.InfoBoardTexture != null &&
                    donorCache.InfoBoardMaterial != null;

                bool donorSlotCommitted = pending.DonorStagingSlot >= 0 &&
                    pending.DonorStagingSlot < m_StagingSlotCommitted.Length &&
                    m_StagingSlotCommitted[pending.DonorStagingSlot];

                Texture2D donorTex = donorAlive ? donorCache.InfoBoardTexture : null;
                Texture2D recTex = recAlive ? recCache.InfoBoardTexture : null;
                bool texturesCompatible = SignLogicHelpers.AreTexturesCopyCompatible(
                    sourceExists: donorTex != null,
                    destExists: recTex != null,
                    sameObjectReference: ReferenceEquals(donorTex, recTex),
                    srcWidth: donorTex != null ? donorTex.width : 0,
                    srcHeight: donorTex != null ? donorTex.height : 0,
                    srcFormat: donorTex != null ? donorTex.format : TextureFormat.RGBA32,
                    srcMipCount: donorTex != null ? donorTex.mipmapCount : 0,
                    dstWidth: recTex != null ? recTex.width : 0,
                    dstHeight: recTex != null ? recTex.height : 0,
                    dstFormat: recTex != null ? recTex.format : TextureFormat.RGBA32,
                    dstMipCount: recTex != null ? recTex.mipmapCount : 0);

                bool bothStaticSinglePage = donorAlive && recAlive &&
                    donorCache.Bands == null && !donorCache.HasMarquee &&
                    donorCache.Page == 0 && donorCache.PageCount == 1 &&
                    donorCache.AdCount == 0 && donorCache.PlaybackMode == 0 &&
                    recCache.Bands == null && !recCache.HasMarquee &&
                    recCache.Page == 0 && recCache.PageCount == 1 &&
                    recCache.AdCount == 0 && recCache.PlaybackMode == 0;

                bool donorRevMatches = donorAlive && donorCache.BakedRevision == pending.ExpectedDonorRevision;
                bool donorMatVerMatches = donorAlive && donorCache.InfoBoardMaterialVersion == pending.ExpectedDonorMaterialVersion;
                bool recBakedRevMatches = recAlive && recCache.BakedRevision == pending.RecipientBakedRevision;
                bool assetGenMatches = donorAlive && recAlive &&
                    donorCache.BakedAssetGeneration == m_AssetGeneration &&
                    recCache.BakedAssetGeneration == m_AssetGeneration;

                ResolvedInfoBoardState recState = null;
                bool proofsMatch = donorAlive && recAlive &&
                    EntityManager.HasComponent<DynamicSignData>(pending.RecipientEntity) &&
                    EntityManager.HasComponent<DynamicSignData>(pending.DonorEntity) &&
                    EntityManager.GetComponentData<DynamicSignData>(pending.RecipientEntity).ContentRevision == pending.TargetRevision &&
                    EntityManager.GetComponentData<DynamicSignData>(pending.DonorEntity).ContentRevision == pending.ExpectedDonorRevision &&
                    m_TransitInfoSystem.TryGetResolvedState(pending.RecipientEntity, out recState) &&
                    (donorCache.BakedBoardingProofs.Count > 0 ||
                        (pending.DonorStagingSlot < 0 && recCache.BakedBoardingProofs.Count > 0 &&
                         m_TransitInfoSystem.TryGetResolvedState(pending.DonorEntity, out var sourceState) &&
                         sourceState.BoardingProofs.Count == 0 &&
                         SignLogicHelpers.AreInfoBoardDisplayRowsEqual(sourceState.Rows, recState.Rows))) &&
                    SignLogicHelpers.AreBoardingProofListsEqual(donorCache.BakedBoardingProofs, recState.BoardingProofs);

                bool hasUnconfirmed = !donorAlive || !recAlive || !proofsMatch ||
                    HasUnconfirmedNewBoardingProofs(donorCache.BakedBoardingProofs, recCache.BakedBoardingProofs);

                bool accept = copiesExecuted < SignLogicHelpers.kMaxNearStaticCopiesPerFrame &&
                    SignLogicHelpers.ShouldAcceptPendingNearStaticCopyAtDraw(
                        supportsCopyTextureBasic: IsNearStaticCopyAvailable(),
                        donorAliveAndReady: donorAlive,
                        recipientAliveAndReady: recAlive,
                        donorStagingSlot: pending.DonorStagingSlot,
                        donorStagingCommitted: donorSlotCommitted,
                        donorRevisionMatchesExpected: donorRevMatches,
                        donorMaterialVersionMatchesExpected: donorMatVerMatches,
                        recipientBakedRevisionMatchesExpected: recBakedRevMatches,
                        assetGenerationMatches: assetGenMatches,
                        bothStaticSinglePageNoAdNoMotion: bothStaticSinglePage,
                        texturesCopyCompatible: texturesCompatible,
                        boardingProofsMatch: proofsMatch,
                        hasUnconfirmedNewBoarding: hasUnconfirmed);

                if (accept)
                {
                    try
                    {
                        Graphics.CopyTexture(donorTex, recTex);
                        recCache.BakedRevision = pending.TargetRevision;
                        recCache.BakedAssetGeneration = m_AssetGeneration;
                        recCache.InfoBoardMaterialVersion++;
                        recCache.LastFarShare = default;
                        CopyBoardingProofs(donorCache.BakedBoardingProofs, recCache.BakedBoardingProofs);
                        CopyBoardingProofs(donorCache.BakedBoardingProofs, recCache.DisplayedBoardingProofs);
                        recCache.StaleBoardingDeferRevision = 0;
                        recCache.StaleBoardingDeferStartTime = -1f;
                        copiesExecuted++;
                    }
                    catch (Exception ex)
                    {
                        m_CopyTextureRuntimeDisabled = true;
                        Mod.log.Warn($"[DynamicBoard] Near static Graphics.CopyTexture failed; reverting to normal bake path: {ex.Message}");
                    }
                }
                else if (recAlive && (hasUnconfirmed || (pending.DonorStagingSlot >= 0 && !donorSlotCommitted)))
                {
                    SignLogicHelpers.ShouldDeferStaleNewBoardingBake(
                        SignMode.TransitInfoBoard,
                        hasDirty: false,
                        assetOutdated: false,
                        isReady: true,
                        hasUnconfirmedNewBoarding: true,
                        now: now,
                        contentRevision: pending.TargetRevision,
                        ref recCache.StaleBoardingDeferRevision,
                        ref recCache.StaleBoardingDeferStartTime);
                    m_TransitInfoSystem.RequestStaleBoardingRefresh(pending.RecipientEntity);
                }
            }

            m_PendingNearCopies.Clear();
        }

        /// <summary>
        /// QA176: Runs at most once per frame on the first Game camera in OnBeginContextRendering (zero re-bake).
        /// Re-verifies deduplicated live (Stop, Waypoint, Route) occupancy right before submitting draws:
        /// - Commits staged new-Boarding slots via O(1) pointer swap if still live; discards and keeps intact old
        ///   texture/bands/page/ad state if already vacated.
        /// - Settles pending new-Boarding exact borrows (including same-frame staged donors) and fallback guards.
        /// </summary>
        private void SettlePendingBoardingBeforeDraw(float now)
        {
            m_HasPendingDrawSettlement = false;
            m_TransitInfoSystem?.BeginRenderFrameLiveBoardingChecks();

            for (int s = 0; s < m_StagingSlots.Length; s++)
            {
                m_StagingSlotCommitted[s] = false;
                StagedBoardingSlot slot = m_StagingSlots[s];
                if (!slot.InUse)
                    continue;

                bool targetAliveAndReady =
                    slot.TargetCache != null &&
                    slot.TargetEntity != Entity.Null &&
                    EntityManager.Exists(slot.TargetEntity) &&
                    !EntityManager.HasComponent<Deleted>(slot.TargetEntity) &&
                    slot.TargetCache.InfoBoardTexture != null &&
                    slot.TargetCache.InfoBoardMaterial != null;

                bool hasUnconfirmed = !targetAliveAndReady ||
                    HasUnconfirmedNewBoardingProofs(slot.BoardingProofs, slot.TargetCache.BakedBoardingProofs);

                if (SignLogicHelpers.DecideStagedBoardingSettlement(targetAliveAndReady, hasUnconfirmed) ==
                    SignLogicHelpers.StagedBoardingSettlement.Commit)
                {
                    CommitStagedSlot(slot);
                    m_StagingSlotCommitted[s] = true;
                }
                else
                {
                    if (slot.TargetCache != null)
                        slot.TargetCache.ResetFarShareToOwnScreen();
                    if (targetAliveAndReady)
                    {
                        SignLogicHelpers.ShouldDeferStaleNewBoardingBake(
                            SignMode.TransitInfoBoard,
                            hasDirty: false,
                            assetOutdated: false,
                            isReady: true,
                            hasUnconfirmedNewBoarding: true,
                            now: now,
                            contentRevision: slot.TargetRevision,
                            ref slot.TargetCache.StaleBoardingDeferRevision,
                            ref slot.TargetCache.StaleBoardingDeferStartTime);
                        m_TransitInfoSystem.RequestStaleBoardingRefresh(slot.TargetEntity);
                    }
                    slot.ClearActiveState();
                }
            }

            SettlePendingNearStaticCopies(now);

            for (int p = 0; p < m_PendingBorrows.Count; p++)
            {
                PendingBorrowSettlement pending = m_PendingBorrows[p];
                if (pending.RecipientDrawIndex < 0 || pending.RecipientDrawIndex >= m_VisibleDrawItems.Count)
                    continue;

                VisibleSignDrawItem recItem = m_VisibleDrawItems[pending.RecipientDrawIndex];
                EntityRenderCache recCache = recItem.Cache;
                if (recCache == null)
                    continue;

                if (pending.DonorDrawIndex < 0 || pending.DonorDrawIndex >= m_VisibleDrawItems.Count)
                {
                    recItem.OverrideScreenMaterial = null;
                    m_VisibleDrawItems[pending.RecipientDrawIndex] = recItem;
                    recCache.ResetFarShareToOwnScreen();
                    continue;
                }

                VisibleSignDrawItem donorItem = m_VisibleDrawItems[pending.DonorDrawIndex];
                EntityRenderCache donorCache = donorItem.Cache;
                if (donorCache == null)
                {
                    recItem.OverrideScreenMaterial = null;
                    m_VisibleDrawItems[pending.RecipientDrawIndex] = recItem;
                    recCache.ResetFarShareToOwnScreen();
                    continue;
                }

                ResolvedInfoBoardState donorState = null;
                ResolvedInfoBoardState recState = null;
                bool donorAliveAndReady =
                    EntityManager.Exists(donorItem.Entity) &&
                    !EntityManager.HasComponent<Deleted>(donorItem.Entity) &&
                    donorCache.InfoBoardTexture != null &&
                    donorCache.InfoBoardMaterial != null &&
                    m_TransitInfoSystem.TryGetResolvedState(donorItem.Entity, out donorState) &&
                    m_TransitInfoSystem.TryGetResolvedState(recItem.Entity, out recState);

                bool hasUnconfirmed = !donorAliveAndReady ||
                    (pending.IsFallback
                        ? HasUnconfirmedNewBoardingProofs(donorCache.BakedBoardingProofs, recCache.DisplayedBoardingProofs)
                        : (HasUnconfirmedNewBoardingForCache(recState, recCache.DisplayedBoardingProofs) ||
                           HasUnconfirmedNewBoardingProofs(donorCache.BakedBoardingProofs, recCache.DisplayedBoardingProofs)));

                bool donorSlotCommitted = pending.DonorStagingSlot >= 0 &&
                    pending.DonorStagingSlot < m_StagingSlotCommitted.Length &&
                    m_StagingSlotCommitted[pending.DonorStagingSlot];

                bool accept = SignLogicHelpers.ShouldAcceptPendingBorrowAtDraw(
                    donorAliveAndReady,
                    pending.DonorStagingSlot,
                    donorSlotCommitted,
                    hasUnconfirmed);

                if (pending.IsFallback)
                {
                    if (accept)
                    {
                        CopyBoardingProofs(donorCache.BakedBoardingProofs, recCache.DisplayedBoardingProofs);
                    }
                    else
                    {
                        recItem.OverrideScreenMaterial = null;
                        m_VisibleDrawItems[pending.RecipientDrawIndex] = recItem;
                        recCache.ResetFarShareToOwnScreen();
                        m_TransitInfoSystem.RequestStaleBoardingRefresh(recItem.Entity);
                        m_TransitInfoSystem.RequestStaleBoardingRefresh(donorItem.Entity);
                    }
                    continue;
                }

                if (accept)
                {
                    recItem.OverrideScreenMaterial = donorCache.InfoBoardMaterial;
                    m_VisibleDrawItems[pending.RecipientDrawIndex] = recItem;
                    CopyBoardingProofs(donorCache.BakedBoardingProofs, recCache.DisplayedBoardingProofs);
                    recCache.LastFarShare = FarShareFallbackRecord.Create(
                        donorItem.Entity,
                        donorCache.BakedRevision,
                        donorCache.InfoBoardMaterialVersion,
                        donorCache.BakedAssetGeneration,
                        recCache.BakedRevision,
                        recItem.SignData.ContentRevision,
                        in pending.ShareKey);
                }
                else
                {
                    bool keepFallback = false;
                    EntityRenderCache fbCache = null;
                    if (pending.FallbackMaterial != null &&
                        pending.FallbackDonorDrawIndex >= 0 &&
                        pending.FallbackDonorDrawIndex < m_VisibleDrawItems.Count)
                    {
                        VisibleSignDrawItem fbItem = m_VisibleDrawItems[pending.FallbackDonorDrawIndex];
                        fbCache = fbItem.Cache;
                        bool fbAlive = fbCache != null &&
                            EntityManager.Exists(fbItem.Entity) &&
                            !EntityManager.HasComponent<Deleted>(fbItem.Entity);
                        bool fbMatUnchanged = fbAlive && fbCache.InfoBoardMaterial == pending.FallbackMaterial;
                        bool fbValidRecord = recCache.LastFarShare.Valid;
                        bool fbDonorMatches = fbAlive && fbValidRecord && fbItem.Entity == recCache.LastFarShare.DonorEntity;
                        bool fbRevMatches = fbAlive && fbValidRecord && fbCache.BakedRevision == recCache.LastFarShare.DonorBakedRevision;
                        bool fbVerMatches = fbAlive && fbValidRecord && fbCache.InfoBoardMaterialVersion == recCache.LastFarShare.DonorMaterialVersion;
                        bool fbUnconfirmed = !fbAlive || HasUnconfirmedNewBoardingProofs(fbCache.BakedBoardingProofs, recCache.DisplayedBoardingProofs);
                        keepFallback = SignLogicHelpers.CanKeepRejectedPendingBorrowFallback(
                            hasFallbackMaterial: true,
                            fallbackDonorAlive: fbAlive,
                            fallbackMaterialUnchanged: fbMatUnchanged,
                            hasValidLastFarShare: fbValidRecord,
                            fallbackDonorMatchesRecord: fbDonorMatches,
                            fallbackDonorRevisionMatches: fbRevMatches,
                            fallbackDonorMaterialVersionMatches: fbVerMatches,
                            fallbackHasUnconfirmedNewBoarding: fbUnconfirmed);
                    }

                    if (keepFallback)
                    {
                        recItem.OverrideScreenMaterial = pending.FallbackMaterial;
                        m_VisibleDrawItems[pending.RecipientDrawIndex] = recItem;
                        CopyBoardingProofs(fbCache.BakedBoardingProofs, recCache.DisplayedBoardingProofs);
                    }
                    else
                    {
                        recItem.OverrideScreenMaterial = null;
                        m_VisibleDrawItems[pending.RecipientDrawIndex] = recItem;
                        recCache.ResetFarShareToOwnScreen();
                    }
                    m_TransitInfoSystem.RequestStaleBoardingRefresh(recItem.Entity);
                    m_TransitInfoSystem.RequestStaleBoardingRefresh(donorItem.Entity);
                }
            }

            m_PendingBorrows.Clear();
        }

        private bool TryResolveValidatedPreviousFarDonor(
            int recipientIndex,
            in VisibleSignDrawItem recipientItem,
            EntityRenderCache recipientCache,
            ResolvedInfoBoardState recipientState,
            bool recipientRounded,
            float recipientMinRange,
            bool recipientSelectedOrHighlighted,
            bool recipientPageFlipDue,
            float now,
            out Material donorMaterial,
            out int resolvedDonorIndex,
            out bool donorIntroducesNewBoarding)
        {
            donorMaterial = null;
            resolvedDonorIndex = -1;
            donorIntroducesNewBoarding = false;
            FarShareFallbackRecord record = recipientCache.LastFarShare;
            if (!record.Valid || !m_VisibleItemIndices.TryGetValue(record.DonorEntity, out int donorIdx) || donorIdx == recipientIndex)
                return false;

            var donorItem = m_VisibleDrawItems[donorIdx];
            var donorCache = donorItem.Cache;
            if (donorCache == null || donorCache.InfoBoardTexture == null || donorCache.InfoBoardMaterial == null)
                return false;

            bool donorAliveAndVisible =
                EntityManager.Exists(donorItem.Entity) &&
                !EntityManager.HasComponent<Deleted>(donorItem.Entity) &&
                donorCache.LastSeenTime == now;
            if (!donorAliveAndVisible)
                return false;

            if (!m_TransitInfoSystem.TryGetResolvedState(donorItem.Entity, out ResolvedInfoBoardState donorState))
                return false;

            // QA177: Validate against donorCache.BakedBoardingProofs (the actual pixels on donorCache.InfoBoardMaterial),
            // NOT donorState.BoardingProofs which may already have moved on to Departed before the donor rebaked!
            if (HasUnconfirmedNewBoardingProofs(donorCache.BakedBoardingProofs, recipientCache.DisplayedBoardingProofs))
                return false;

            InfoBoardScreenShareKey recipientStaticKey = InfoBoardScreenShareKey.Create(
                recipientItem.SignData.Size,
                recipientRounded,
                recipientCache.Page,
                recipientCache.PageCount,
                recipientState.HasBoundStop,
                recipientState.StationName,
                recipientState.EmptyPrompt,
                0,
                0,
                in recipientItem.Style);

            bool donorRounded = SignLogicHelpers.UsesRoundedPanelCorners(
                donorItem.SignData.Size, donorItem.SignData.Mount, donorItem.Style.PanelShape);
            InfoBoardScreenShareKey donorStaticKey = InfoBoardScreenShareKey.Create(
                donorItem.SignData.Size,
                donorRounded,
                donorCache.Page,
                donorCache.PageCount,
                donorState.HasBoundStop,
                donorState.StationName,
                donorState.EmptyPrompt,
                0,
                0,
                in donorItem.Style);

            bool donorSelectedOrHighlighted = donorItem.Highlighted || m_TransitInfoSystem.IsSelectedBoard(donorItem.Entity);
            bool donorPageFlipDue = donorCache.PageCount > 1 && now >= donorCache.NextPage;

            if (!SignLogicHelpers.CanReuseValidatedPreviousFarDonor(
                    in record,
                    recipientItem.SignData.Mode,
                    recipientItem.DistanceSq,
                    recipientMinRange,
                    recipientCache.InfoBoardTexture != null && recipientCache.InfoBoardMaterial != null,
                    recipientCache.BakedRevision,
                    recipientItem.SignData.ContentRevision,
                    recipientCache.BakedAssetGeneration == m_AssetGeneration,
                    recipientItem.HasDirty,
                    recipientSelectedOrHighlighted,
                    recipientPageFlipDue,
                    recipientCache.PageCount,
                    in recipientItem.Style,
                    recipientCache.AdCount,
                    in recipientStaticKey,
                    donorAliveAndVisible,
                    donorItem.Entity,
                    donorItem.SignData.Mode,
                    donorCache.InfoBoardTexture != null && donorCache.InfoBoardMaterial != null,
                    donorCache.BakedRevision,
                    donorCache.InfoBoardMaterialVersion,
                    donorCache.BakedAssetGeneration,
                    donorCache.BakedAssetGeneration == m_AssetGeneration,
                    donorItem.HasDirty,
                    donorSelectedOrHighlighted,
                    donorPageFlipDue,
                    donorCache.PageCount,
                    in donorItem.Style,
                    donorCache.AdCount,
                    in donorStaticKey))
            {
                return false;
            }

            donorMaterial = donorCache.InfoBoardMaterial;
            resolvedDonorIndex = donorIdx;
            donorIntroducesNewBoarding = SignLogicHelpers.HasAnyNewBoardingProof(
                donorCache.BakedBoardingProofs, recipientCache.DisplayedBoardingProofs);
            return true;
        }

        private void OnBeginContextRendering(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (!m_MaterialManager.IsReady || cameras == null || cameras.Count == 0)
                return;

            if (m_VisibleDrawItems.Count == 0 && !m_Preview.Active)
                return;

            for (int c = 0; c < cameras.Count; c++)
            {
                Camera cam = cameras[c];
                if (cam == null || cam.cameraType != CameraType.Game)
                    continue;

                if (!m_FrameDrawSettled)
                {
                    m_FrameDrawSettled = true;
                    if (m_HasPendingDrawSettlement)
                        SettlePendingBoardingBeforeDraw(m_LastUpdateTime);
                }

                for (int i = 0; i < m_VisibleDrawItems.Count; i++)
                {
                    var item = m_VisibleDrawItems[i];
                    if (item.Cache == null)
                    {
                        DrawSolidModel(cam, in item);
                        continue;
                    }
                    if (item.SignData.Mode == SignMode.StreetFingerpost)
                        DrawStreetFingerpost(cam, item.Entity, item.Transform, item.Style, item.Cache, item.SignData.SupportExtension);
                    else
                        DrawTransitInfoBoard(cam, item.SignData, item.Transform, item.Style, item.Cache, item.OverrideScreenMaterial, item.UndergroundOverlay);
                }

                if (m_Preview.Active)
                {
                    DrawPlacementPreview(cam, m_Preview);
                }
            }
        }

        private int CountRenderableStreetArms(Entity entity)
        {
            if (m_StreetSignSystem.TryGetResolvedArms(entity, out List<ResolvedFingerpostArm> arms) && arms.Count > 0)
            {
                int inRange = 0;
                for (int i = 0; i < arms.Count && inRange < StreetSignTarget.kMaxTargets; i++)
                {
                    if (!arms[i].IsOutOfRange)
                        inRange++;
                }
                return Math.Max(1, inRange);
            }
            return 1;
        }

        private void BakeOrReuseStreetArmSlot(
            EntityRenderCache cache,
            int slot,
            int previousCount,
            bool forceFullStreetBake,
            bool globalStyleMatches,
            string label,
            string distanceText,
            float worldYawRadians,
            SignStyleData style,
            ArmVisualOverride armOverride,
            in StreetArmSlotVisualKey desiredKey)
        {
            bool slotAssetsComplete =
                cache.ArmRightTipTextures[slot] != null &&
                cache.ArmLeftTipTextures[slot] != null &&
                cache.ArmRightMaterials[slot] != null &&
                cache.ArmLeftMaterials[slot] != null;

            bool shouldRebake = SignLogicHelpers.ShouldRebakeStreetArmSlot(
                forceFullStreetBake,
                globalStyleMatches,
                slot,
                previousCount,
                cache.BakedArmVisualValid[slot],
                slotAssetsComplete,
                in cache.BakedArmVisualKeys[slot],
                in desiredKey);

            if (shouldRebake)
            {
                // Clear slot validity first so a partial failure never leaves half-baked faces marked valid.
                cache.BakedArmVisualValid[slot] = false;
                cache.BakedArmVisualKeys[slot] = default;

                Texture2D rightTex = m_TextureBaker.BakeFingerpostArm(
                    label, distanceText, tipOnRight: true, style, armOverride, cache.ArmRightTipTextures[slot]);
                cache.ArmRightTipTextures[slot] = rightTex;

                Texture2D leftTex = m_TextureBaker.BakeFingerpostArm(
                    label, distanceText, tipOnRight: false, style, armOverride, cache.ArmLeftTipTextures[slot]);
                cache.ArmLeftTipTextures[slot] = leftTex;

                m_MaterialManager.ApplyScreenTextureAndEmissive(ref cache.ArmRightMaterials[slot], rightTex, style.EmissiveIntensity);
                m_MaterialManager.ApplyScreenTextureAndEmissive(ref cache.ArmLeftMaterials[slot], leftTex, style.EmissiveIntensity);

                bool dualFaceReady =
                    cache.ArmRightTipTextures[slot] != null &&
                    cache.ArmLeftTipTextures[slot] != null &&
                    cache.ArmRightMaterials[slot] != null &&
                    cache.ArmLeftMaterials[slot] != null;

                if (dualFaceReady)
                {
                    cache.BakedArmVisualKeys[slot] = desiredKey;
                    cache.BakedArmVisualValid[slot] = true;
                }
            }

            // Direction always syncs independently even when both face textures are reused.
            cache.BakedArmYaw[slot] = worldYawRadians;
        }

        private void BakeEntityTexturesAndMaterials(
            Entity entity,
            DynamicSignData signData,
            SignStyleData style,
            EntityRenderCache cache,
            bool forceFullStreetBake = true)
        {
            if (signData.Mode == SignMode.StreetFingerpost)
            {
                int previousCount = cache.BakedArmCount;
                if (cache.BakedArmYaw == null)
                    cache.BakedArmYaw = new float[StreetSignTarget.kMaxTargets];

                StreetSignGlobalVisualKey globalKey = StreetSignGlobalVisualKey.FromStyle(in style);
                bool globalStyleMatches = cache.HasBakedStreetStyle && cache.BakedStreetGlobalStyle.Equals(globalKey);
                if (forceFullStreetBake || !globalStyleMatches)
                    cache.HasBakedStreetStyle = false;

                int slot = 0;
                if (m_StreetSignSystem.TryGetResolvedArms(entity, out List<ResolvedFingerpostArm> arms) && arms.Count > 0)
                {
                    for (int i = 0; i < arms.Count && slot < StreetSignTarget.kMaxTargets; i++)
                    {
                        var arm = arms[i];
                        if (arm.IsOutOfRange)
                            continue;

                        var armOverride = new ArmVisualOverride
                        {
                            UseCustomStyle = arm.UseCustomStyle,
                            BgColor = arm.BgColor,
                            TextColor = arm.TextColor,
                            DistanceColor = arm.DistanceColor,
                            Pattern = arm.Pattern
                        };
                        StreetArmSlotVisualKey desiredKey = StreetArmSlotVisualKey.Create(
                            arm.DisplayName,
                            arm.DistanceText,
                            arm.UseCustomStyle,
                            arm.BgColor,
                            arm.TextColor,
                            arm.DistanceColor,
                            arm.Pattern);

                        BakeOrReuseStreetArmSlot(
                            cache, slot, previousCount, forceFullStreetBake, globalStyleMatches,
                            arm.DisplayName, arm.DistanceText, arm.WorldYawRadians, style, armOverride, in desiredKey);
                        slot++;
                    }

                    if (slot == 0)
                    {
                        // All targets out of range (>1km): single placeholder arm follows pole yaw.
                        string outOfRange = BoardText.Get("目标超出 1km", BoardText.Resolve(style.TextFlags));
                        StreetArmSlotVisualKey desiredKey = StreetArmSlotVisualKey.Create(
                            outOfRange, ">1km", false, default, default, default, BackgroundPattern.None);
                        BakeOrReuseStreetArmSlot(
                            cache, 0, previousCount, forceFullStreetBake, globalStyleMatches,
                            outOfRange, ">1km", float.NaN, style, default, in desiredKey);
                        slot = 1;
                    }
                }
                else
                {
                    // Empty placeholder arm follows pole yaw.
                    string pickTarget = BoardText.Get("选择目标建筑", BoardText.Resolve(style.TextFlags));
                    StreetArmSlotVisualKey desiredKey = StreetArmSlotVisualKey.Create(
                        pickTarget, "≤1km", false, default, default, default, BackgroundPattern.None);
                    BakeOrReuseStreetArmSlot(
                        cache, 0, previousCount, forceFullStreetBake, globalStyleMatches,
                        pickTarget, "≤1km", float.NaN, style, default, in desiredKey);
                    slot = 1;
                }

                cache.BakedArmCount = slot;
                if (cache.BakedArmCount < previousCount)
                    cache.ReleaseArmSlotsFrom(cache.BakedArmCount);

                bool allSlotsValid = cache.BakedArmCount > 0;
                for (int s = 0; s < cache.BakedArmCount; s++)
                {
                    if (!cache.BakedArmVisualValid[s])
                    {
                        allSlotsValid = false;
                        break;
                    }
                }
                cache.HasBakedStreetStyle = allSlotsValid;
                cache.BakedStreetGlobalStyle = allSlotsValid ? globalKey : default;
            }
            else
            {
                float now = UnityEngine.Time.unscaledTime;
                int previousPage = cache.Page;
                float priorityUntil = cache.PriorityUntil;
                bool resolved = m_TransitInfoSystem.TryGetResolvedState(entity, out ResolvedInfoBoardState state);
                if (cache.PageCount == 0 || cache.PlaybackMode != style.PlaybackMode)
                {
                    cache.Page = 0;
                    priorityUntil = 0f;
                    cache.PageStart = now;
                    cache.PlaybackMode = style.PlaybackMode;
                }
                else if (cache.PageCount > 1 && now >= cache.NextPage && priorityUntil <= 0f)
                {
                    priorityUntil = 0f;
                    cache.Page = SignLogicHelpers.NextBoardPage(cache.Page, cache.PageCount, cache.QueueResume, resolved ? state.Rows : null);
                    cache.PageStart = now;
                }
                float adPeriod=SignLogicHelpers.PageSeconds(style.PageSpeed,false);
                if (cache.AdCount<2 || cache.AdPeriod!=adPeriod)
                {
                    cache.AdIndex=0;
                    cache.AdPeriod=adPeriod;
                    cache.NextAd=now+adPeriod;
                }
                else if (now>=cache.NextAd)
                {
                    cache.AdIndex=(cache.AdIndex+1)%cache.AdCount;
                    cache.NextAd=now+adPeriod;
                }
                bool roundedCorners = SignLogicHelpers.UsesRoundedPanelCorners(signData.Size, signData.Mount, style.PanelShape);
                ResolvedInfoBoardState bakedState = null;
                if (resolved)
                {
                    bakedState = state;
                    cache.InfoBoardTexture = m_TextureBaker.BakeInfoBoard(
                        state.StationName, state.Rows, state.HasBoundStop, signData.Size, style, cache.Page, cache.InfoBoardTexture, roundedCorners, now - cache.PageStart, cache.Bands, state.EmptyPrompt, cache.AdIndex, cache.QueueFocus, cache.QueueReading, cache.History, now, priorityUntil, cache.Rotation);
                }
                else
                {
                    cache.InfoBoardTexture = m_TextureBaker.BakeInfoBoard(
                        BoardText.Get("动态信息牌", BoardText.Resolve(style.TextFlags)), null, hasBoundStop: false, signData.Size, style, cache.Page, cache.InfoBoardTexture, roundedCorners, now - cache.PageStart, cache.Bands, adTick:cache.AdIndex);
                }

                cache.Clock = m_TextureBaker.LastClock;
                cache.QueueFocus = m_TextureBaker.QueueFocus;
                cache.PriorityUntil = m_TextureBaker.PriorityUntil;
                DynamicTextureBaker.QueueRotation.Commit(ref cache.Rotation,m_TextureBaker.RotationKeys,m_TextureBaker.LastRowPlan.PageIndex,now,m_TextureBaker.RotationStop,m_TextureBaker.CurrentBoardingGroup);
                DynamicTextureBaker.DirectionHistory.Commit(ref cache.History,m_TextureBaker.DisplayedDirection,now);
                if (m_TextureBaker.RestartedQueuePage)
                {
                    cache.Page = 0;
                    cache.PageStart = now;
                }
                cache.AdCount = m_TextureBaker.AdCount;
                cache.PageCount = m_TextureBaker.PageCount;
                cache.Page %= cache.PageCount;
                float readingStart = m_TextureBaker.ReadingStart(cache.QueueReading,cache.ReadingSince,now);
                (cache.QueueResume,cache.QueueReading,cache.QueueRetry) = m_TextureBaker.FinishQueuePage(
                    cache.QueueResume,previousPage,now-cache.ReadingSince,cache.QueueReading,cache.QueueRetry);
                cache.ReadingSince = readingStart;
                cache.HasMarquee = m_TextureBaker.HasMarquee;
                cache.NextMotion = now + kMotionInterval;
                float dwell = SignLogicHelpers.PageSeconds(style.PageSpeed, style.PlaybackMode == 0 && style.OverflowMode == 0);
                cache.NextPage = m_TextureBaker.NextQueueWake(cache.PageStart + Math.Max(dwell, m_TextureBaker.MinimumDwell));
                m_MaterialManager.ApplyScreenTextureAndEmissive(ref cache.InfoBoardMaterial, cache.InfoBoardTexture, style.EmissiveIntensity);
                cache.InfoBoardMaterialVersion++;
                cache.LastFarShare = default;
                CopyBoardingProofs(bakedState != null ? bakedState.BoardingProofs : null, cache.BakedBoardingProofs);
                CopyBoardingProofs(bakedState != null ? bakedState.BoardingProofs : null, cache.DisplayedBoardingProofs);
                cache.StaleBoardingDeferRevision = 0;
                cache.StaleBoardingDeferStartTime = -1f;
            }
        }

        private void DrawSolidModel(Camera cam, in VisibleSignDrawItem item)
        {
            var solid = m_MaterialManager.FallbackScreenMaterial;
            if (solid == null) return;
            var frame = CreateRenderParams(cam, solid, ShadowCastingMode.Off, receiveShadows: false);
            frame.matProps = m_MaterialManager.SolidTint(item.Highlighted
                ? new UnityEngine.Color(0.25f, 0.78f, 1f, 1f) : (UnityEngine.Color)item.Style.FrameColor, true);
            var face = CreateRenderParams(cam, solid, ShadowCastingMode.Off, receiveShadows: false);
            face.matProps = m_MaterialManager.SolidTint(item.Style.BackgroundColor, false);
            var matrix = Matrix4x4.TRS(item.Transform.m_Position, item.Transform.m_Rotation,
                MinimalistMeshBuilder.FaceScale(item.SignData.Size, item.SignData.EffectiveWidth));
            if (item.SignData.Mode != SignMode.StreetFingerpost)
            {
                if (item.UndergroundOverlay) matrix = UndergroundProjection(cam, matrix);
                var board = GetOrCreateBoardMeshes(item.SignData.Size, item.SignData.Mount,
                    item.Style.PanelShape, item.Style.ShowFrame != 0, item.Style.StandStyle);
                DrawInfoBoardFrame(in frame, board, item.SignData.Size, item.SignData.Mount,
                    item.Style.ShowFrame != 0, item.Transform.m_Rotation, item.SignData.SurfaceNormal, matrix,
                    item.Style.StandStyle, item.SignData.SupportExtension, allowMergedCache: true);
                Graphics.RenderMesh(in face, board.ScreenMesh, 0, matrix);
                return;
            }

            var mesh = GetOrCreateFingerpostMeshes(item.Style.StreetArmShape);
            DrawPole(in frame, mesh, matrix, item.SignData.SupportExtension);
            m_StreetSignSystem.TryGetResolvedArms(item.Entity, out var arms);
            int slot = 0;
            for (int i = 0; arms != null && i < arms.Count && slot < StreetSignTarget.kMaxTargets; i++)
            {
                if (arms[i].IsOutOfRange) continue;
                DrawSolidArm(mesh, frame, face, item.Transform, slot++, arms[i].WorldYawRadians);
            }
            if (slot == 0)
                DrawSolidArm(mesh, frame, face, item.Transform, 0, GetYawFromQuaternion(item.Transform.m_Rotation));
        }

        private static void DrawSolidArm(FingerpostMeshSet mesh, RenderParams frame, RenderParams face,
            Game.Objects.Transform transform, int slot, float yaw)
        {
            var matrix = ArmMatrix(transform, slot, yaw);
            Graphics.RenderMesh(in frame, mesh.ArmFrameMesh, 0, matrix);
            Graphics.RenderMesh(in face, mesh.ArmFaceRightTipMesh, 0, matrix);
            Graphics.RenderMesh(in face, mesh.ArmFaceLeftTipMesh, 0, matrix);
        }

        private static Matrix4x4 ArmMatrix(Game.Objects.Transform transform, int slot, float yaw)
        {
            var position = (Vector3)transform.m_Position + Vector3.up * MinimalistMeshBuilder.GetArmY(slot);
            return Matrix4x4.TRS(position, Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f), Vector3.one);
        }

        private static void DrawPole(in RenderParams frame, FingerpostMeshSet mesh, Matrix4x4 matrix, float extension)
        {
            if (Mathf.Abs(extension) < .0001f)
            {
                Graphics.RenderMesh(in frame, mesh.PoleMesh, 0, matrix);
                return;
            }

            if (mesh.Adjustable == null)
                mesh.Adjustable = MinimalistMeshBuilder.CreateAdjustablePole();
            DrawStand(in frame, mesh.Adjustable, matrix, Mathf.Clamp(extension, -.10f, 50f));
        }

        private static void DrawStand(in RenderParams frame, AdjustableStand stand, Matrix4x4 matrix, float extension)
        {
            // Scale around the fixed upper joint. Move the unscaled foot with the lower joint.
            float growth = extension / stand.PostHeight;
            var stretch = Matrix4x4.TRS(Vector3.down * (stand.PostTop * growth),
                Quaternion.identity, new Vector3(1f, 1f + growth, 1f));
            Graphics.RenderMesh(in frame, stand.Body, 0, matrix);
            Graphics.RenderMesh(in frame, stand.Posts, 0, matrix * stretch);
            if (stand.Foot != null)
                Graphics.RenderMesh(in frame, stand.Foot, 0, matrix * Matrix4x4.Translate(Vector3.down * extension));
        }

        private void DrawStreetFingerpost(
            Camera cam,
            Entity entity,
            Game.Objects.Transform transform,
            SignStyleData style,
            EntityRenderCache cache,
            float extension)
        {
            if (cache.FrameMaterial == null)
                return;

            FingerpostMeshSet meshSet = GetOrCreateFingerpostMeshes(style.StreetArmShape);
            var frameParams = CreateRenderParams(cam, cache.FrameMaterial, ShadowCastingMode.On, receiveShadows: true);
            Matrix4x4 poleMatrix = Matrix4x4.TRS(transform.m_Position, transform.m_Rotation, Vector3.one);
            DrawPole(in frameParams, meshSet, poleMatrix, extension);

            if (cache.BakedArmCount > 0)
            {
                for (int i = 0; i < cache.BakedArmCount; i++)
                {
                    float yaw = cache.BakedArmYaw[i];
                    DrawSingleStreetArm(cam, meshSet, frameParams, transform, style, cache, i,
                        float.IsNaN(yaw) ? GetYawFromQuaternion(transform.m_Rotation) : yaw);
                }
                return;
            }

            // Before the first bake draw the resolved arms with the solid fallback.
            bool hasArms = m_StreetSignSystem.TryGetResolvedArms(entity, out List<ResolvedFingerpostArm> arms) && arms.Count > 0;
            int slot = 0;

            if (hasArms)
            {
                for (int i = 0; i < arms.Count && slot < StreetSignTarget.kMaxTargets; i++)
                {
                    if (arms[i].IsOutOfRange)
                        continue;

                    DrawSingleStreetArm(cam, meshSet, frameParams, transform, style, cache, slot, arms[i].WorldYawRadians);
                    slot++;
                }
            }

            if (slot == 0)
            {
                DrawSingleStreetArm(cam, meshSet, frameParams, transform, style, cache, 0, GetYawFromQuaternion(transform.m_Rotation));
            }
        }

        private void DrawSingleStreetArm(
            Camera cam,
            FingerpostMeshSet meshSet,
            RenderParams frameParams,
            Game.Objects.Transform transform,
            SignStyleData style,
            EntityRenderCache cache,
            int slot,
            float yaw)
        {
            Matrix4x4 armMatrix = ArmMatrix(transform, slot, yaw);

            Graphics.RenderMesh(in frameParams, meshSet.ArmFrameMesh, 0, armMatrix);

            Material rightMat = slot < cache.ArmRightMaterials.Length ? cache.ArmRightMaterials[slot] : null;
            Material leftMat = slot < cache.ArmLeftMaterials.Length ? cache.ArmLeftMaterials[slot] : null;

            if (rightMat == null || leftMat == null)
            {
                // DB-04: Cold-cache solid background fallback while awaiting bake quota
                m_MaterialManager.SetFallbackScreenColor(style.BackgroundColor);
                rightMat = rightMat ?? m_MaterialManager.FallbackScreenMaterial;
                leftMat = leftMat ?? m_MaterialManager.FallbackScreenMaterial;
            }

            if (rightMat != null)
            {
                var rightParams = CreateRenderParams(cam, rightMat, ShadowCastingMode.Off, receiveShadows: true);
                Graphics.RenderMesh(in rightParams, meshSet.ArmFaceRightTipMesh, 0, armMatrix);
            }

            if (leftMat != null)
            {
                var leftParams = CreateRenderParams(cam, leftMat, ShadowCastingMode.Off, receiveShadows: true);
                Graphics.RenderMesh(in leftParams, meshSet.ArmFaceLeftTipMesh, 0, armMatrix);
            }
        }

        // Match the real board's projection while clearing terrain depth in underground edit mode.
        // Only the draw matrix changes. Picking, LOD and serialized transforms stay in world space.
        private static Matrix4x4 UndergroundProjection(Camera cam, Matrix4x4 model)
        {
            var eye = cam.transform.position;
            var forward = cam.transform.forward;
            float depth = Vector3.Dot(model.MultiplyPoint3x4(Vector3.zero) - eye, forward);
            if (depth <= cam.nearClipPlane) return model;
            float scale = Mathf.Clamp(3f * cam.nearClipPlane / depth, .075f, 1f);
            if (cam.orthographic)
                return Matrix4x4.Translate(-forward * depth * (1f - scale)) * model;
            return Matrix4x4.TRS(eye * (1f - scale), Quaternion.identity, Vector3.one * scale) * model;
        }

        private void DrawTransitInfoBoard(
            Camera cam,
            DynamicSignData signData,
            Game.Objects.Transform transform,
            SignStyleData style,
            EntityRenderCache cache,
            Material overrideScreenMaterial, bool overlay)
        {
            if (cache.FrameMaterial == null)
                return;

            BoardMeshSet meshSet = GetOrCreateBoardMeshes(
                signData.Size, signData.Mount, style.PanelShape, style.ShowFrame != 0, style.StandStyle);
            Matrix4x4 matrix = Matrix4x4.TRS(transform.m_Position, transform.m_Rotation,
                MinimalistMeshBuilder.FaceScale(signData.Size, signData.EffectiveWidth));
            if (overlay) matrix = UndergroundProjection(cam, matrix);

            var frameParams = CreateRenderParams(cam, cache.FrameMaterial, overlay ? ShadowCastingMode.Off : ShadowCastingMode.On, receiveShadows: !overlay);
            DrawInfoBoardFrame(in frameParams, meshSet, signData.Size, signData.Mount,
                style.ShowFrame != 0, transform.m_Rotation, signData.SurfaceNormal, matrix,
                style.StandStyle, signData.SupportExtension, allowMergedCache: true);

            Material screenMat = overrideScreenMaterial != null ? overrideScreenMaterial : cache.InfoBoardMaterial;
            if (screenMat == null)
            {
                // DB-04: Cold-cache solid background fallback so visible boards never appear as empty hollow frames
                m_MaterialManager.SetFallbackScreenColor(style.BackgroundColor);
                screenMat = m_MaterialManager.FallbackScreenMaterial;
            }

            if (screenMat != null)
            {
                var screenParams = CreateRenderParams(cam, screenMat, ShadowCastingMode.Off, receiveShadows: true);
                Graphics.RenderMesh(in screenParams, meshSet.ScreenMesh, 0, matrix);
            }
        }

        private void DrawPlacementPreview(Camera cam, PlacementPreviewState preview)
        {
            UnityEngine.Color col = preview.IsValid
                ? new UnityEngine.Color(0.18f, 0.76f, 0.98f, 1.0f)
                : new UnityEngine.Color(0.95f, 0.65f, 0.18f, 1.0f);

            Material previewMat = m_MaterialManager.PreviewMaterial;
            m_MaterialManager.SetPreviewColor(col);

            var rp = CreateRenderParams(cam, previewMat, ShadowCastingMode.Off, receiveShadows: false);
            Matrix4x4 mat = Matrix4x4.TRS(preview.Position, preview.Rotation, MinimalistMeshBuilder.FaceScale(
                preview.Size, DynamicSignData.ValidWidth(preview.Mode, preview.Size, preview.Mount, preview.WallWidthCm)));

            if (preview.Mode == SignMode.StreetFingerpost)
            {
                FingerpostMeshSet meshSet = GetOrCreateFingerpostMeshes(preview.StreetArmShape);
                DrawPole(in rp, meshSet, mat, preview.SupportExtension);

                Matrix4x4 armMat = Matrix4x4.TRS(
                    (Vector3)preview.Position + Vector3.up * MinimalistMeshBuilder.GetArmY(0),
                    preview.Rotation,
                    Vector3.one);
                Graphics.RenderMesh(in rp, meshSet.ArmFrameMesh, 0, armMat);
            }
            else
            {
                BoardMeshSet meshSet = GetOrCreateBoardMeshes(
                    preview.Size, preview.Mount, preview.PanelShape, preview.ShowFrame, preview.StandStyle);
                if (UndergroundEditing) mat = UndergroundProjection(cam, mat);
                DrawInfoBoardFrame(in rp, meshSet, preview.Size, preview.Mount,
                    preview.ShowFrame, preview.Rotation, preview.SurfaceNormal, mat,
                    preview.StandStyle, preview.SupportExtension, allowMergedCache: false);
                Graphics.RenderMesh(in rp, meshSet.ScreenMesh, 0, mat);
            }
        }

        private void DrawInfoBoardFrame(
            in RenderParams frameParams,
            BoardMeshSet meshSet,
            BoardSize size,
            MountType mount,
            bool showFrame,
            Quaternion rotation,
            Vector3 worldSurfaceNormal,
            Matrix4x4 boardMatrix,
            StandStyle standStyle,
            float extension,
            bool allowMergedCache)
        {
            if (Mathf.Abs(extension) >= .0001f)
            {
                if (mount == MountType.Freestanding || size == BoardSize.Totem)
                {
                    if (meshSet.Adjustable == null)
                        meshSet.Adjustable = MinimalistMeshBuilder.CreateAdjustableStand(size, standStyle);
                    float min = MinimalistMeshBuilder.MinSupportExtension(SignMode.TransitInfoBoard, size, mount,
                        showFrame, rotation, worldSurfaceNormal);
                    DrawStand(in frameParams, meshSet.Adjustable, boardMatrix, Mathf.Clamp(extension, min, 50f));
                    return;
                }

                if (mount == MountType.Suspended && meshSet.HousingOnlyMesh != null)
                {
                    // Never add a continuous drag length to the merged slope cache.
                    var adjusted = MinimalistMeshBuilder.ComputeSuspendedCeilingLayout(
                        size, showFrame, rotation, worldSurfaceNormal, extension);
                    DrawSlopedSuspendedParts(in frameParams, meshSet.HousingOnlyMesh, in adjusted, boardMatrix);
                    return;
                }
            }

            if (mount != MountType.Suspended || size == BoardSize.Totem || meshSet.HousingOnlyMesh == null ||
                !MinimalistMeshBuilder.TryComputeSuspendedLocalSlope(
                    rotation, worldSurfaceNormal, out Vector3 localNormal, out float slopeX, out float slopeZ))
            {
                Graphics.RenderMesh(in frameParams, meshSet.FrameMesh, 0, boardMatrix);
                return;
            }

            if (allowMergedCache)
            {
                var cacheKey = new SlopedFrameCacheKey(meshSet.HousingOnlyMesh, slopeX, slopeZ);
                if (m_SlopedFrameMeshes.TryGetValue(cacheKey, out Mesh cachedMerged))
                {
                    if (cachedMerged != null)
                    {
                        Graphics.RenderMesh(in frameParams, cachedMerged, 0, boardMatrix);
                        return;
                    }
                    m_SlopedFrameMeshes.Remove(cacheKey);
                }

                var layout = MinimalistMeshBuilder.ComputeSuspendedCeilingLayoutFromLocalSlope(
                    size, showFrame, localNormal, slopeX, slopeZ);
                if (TryBuildAndCacheSlopedFrameMesh(cacheKey, meshSet.HousingOnlyMesh, in layout, out Mesh builtMerged))
                {
                    Graphics.RenderMesh(in frameParams, builtMerged, 0, boardMatrix);
                    return;
                }

                DrawSlopedSuspendedParts(in frameParams, meshSet.HousingOnlyMesh, in layout, boardMatrix);
                return;
            }

            var previewLayout = MinimalistMeshBuilder.ComputeSuspendedCeilingLayoutFromLocalSlope(
                size, showFrame, localNormal, slopeX, slopeZ);
            DrawSlopedSuspendedParts(in frameParams, meshSet.HousingOnlyMesh, in previewLayout, boardMatrix);
        }

        private void DrawSlopedSuspendedParts(
            in RenderParams frameParams,
            Mesh housingMesh,
            in SuspendedCeilingLayout layout,
            Matrix4x4 boardMatrix)
        {
            SuspendedHardwareMeshSet hw = GetOrCreateSuspendedHardwareMeshes();
            Graphics.RenderMesh(in frameParams, housingMesh, 0, boardMatrix);
            Graphics.RenderMesh(in frameParams, hw.UnitRodMesh, 0, boardMatrix * layout.LeftRodLocalMatrix);
            Graphics.RenderMesh(in frameParams, hw.UnitRodMesh, 0, boardMatrix * layout.RightRodLocalMatrix);
            Graphics.RenderMesh(in frameParams, hw.FlangeMesh, 0, boardMatrix * layout.LeftFlangeLocalMatrix);
            Graphics.RenderMesh(in frameParams, hw.FlangeMesh, 0, boardMatrix * layout.RightFlangeLocalMatrix);
        }

        private bool TryBuildAndCacheSlopedFrameMesh(
            SlopedFrameCacheKey cacheKey,
            Mesh housingMesh,
            in SuspendedCeilingLayout layout,
            out Mesh mergedMesh)
        {
            mergedMesh = null;
            if (m_SlopedFrameMeshes.Count >= kMaxSlopedFrameCacheEntries)
                return false;

            int frame = UnityEngine.Time.frameCount;
            if (m_SlopedFrameBuildFrame != frame)
            {
                m_SlopedFrameBuildFrame = frame;
                m_SlopedFrameBuildsThisFrame = 0;
            }
            if (m_SlopedFrameBuildsThisFrame >= kMaxSlopedFrameBuildsPerFrame)
                return false;

            SuspendedHardwareMeshSet hw = GetOrCreateSuspendedHardwareMeshes();
            if (housingMesh == null || hw == null || hw.UnitRodMesh == null || hw.FlangeMesh == null)
                return false;

            m_SlopedFrameBuildsThisFrame++;
            Mesh combined = null;
            try
            {
                m_SlopedCombineScratch[0] = new CombineInstance { mesh = housingMesh, transform = Matrix4x4.identity };
                m_SlopedCombineScratch[1] = new CombineInstance { mesh = hw.UnitRodMesh, transform = layout.LeftRodLocalMatrix };
                m_SlopedCombineScratch[2] = new CombineInstance { mesh = hw.UnitRodMesh, transform = layout.RightRodLocalMatrix };
                m_SlopedCombineScratch[3] = new CombineInstance { mesh = hw.FlangeMesh, transform = layout.LeftFlangeLocalMatrix };
                m_SlopedCombineScratch[4] = new CombineInstance { mesh = hw.FlangeMesh, transform = layout.RightFlangeLocalMatrix };

                combined = new Mesh { name = "DynamicBoard_SlopedFrameMerged" };
                combined.CombineMeshes(m_SlopedCombineScratch, mergeSubMeshes: true, useMatrices: true);
                if (combined.vertexCount <= 0 || combined.subMeshCount != 1)
                {
                    UnityEngine.Object.Destroy(combined);
                    return false;
                }

                m_SlopedFrameMeshes[cacheKey] = combined;
                mergedMesh = combined;
                return true;
            }
            catch
            {
                if (combined != null)
                    UnityEngine.Object.Destroy(combined);
                return false;
            }
            finally
            {
                Array.Clear(m_SlopedCombineScratch, 0, m_SlopedCombineScratch.Length);
            }
        }

        private SuspendedHardwareMeshSet GetOrCreateSuspendedHardwareMeshes()
        {
            if (m_SuspendedHardwareMeshes == null)
                m_SuspendedHardwareMeshes = MinimalistMeshBuilder.CreateSuspendedHardwareMeshes();
            return m_SuspendedHardwareMeshes;
        }

        internal Material CreateHandleMaterial(Color32 color) =>
            m_MaterialManager.EnsureInitialized() ? m_MaterialManager.CreateHandleMaterial(color) : null;

        // 0 frames cast shadows (the original look), 1 they do not.
        private static int Lighting => Mod.InstanceSetting?.SignLighting ?? 0;

        private static RenderParams CreateRenderParams(Camera cam, Material mat, ShadowCastingMode shadowMode, bool receiveShadows)
        {
            var rp = new RenderParams(mat)
            {
                camera = cam,
                layer = 0,
                renderingLayerMask = kLightLayerOnlyNoDecals,
                shadowCastingMode = Lighting == 1 ? ShadowCastingMode.Off : shadowMode,
                receiveShadows = Lighting != 1 && receiveShadows,
                worldBounds = new Bounds(Vector3.zero, new Vector3(100000f, 100000f, 100000f))
            };
            return rp;
        }

        public FingerpostMeshSet GetOrCreateFingerpostMeshes(StreetArmShape shape)
        {
            StreetArmShape norm = SignLogicHelpers.NormalizeStreetArmShape((int)shape);
            if (!m_FingerpostMeshes.TryGetValue(norm, out FingerpostMeshSet set))
            {
                set = MinimalistMeshBuilder.CreateFingerpostMeshes(norm);
                m_FingerpostMeshes[norm] = set;
            }
            return set;
        }

        public BoardMeshSet GetOrCreateBoardMeshes(
            BoardSize size,
            MountType mount,
            PanelShape panelShape = PanelShape.Rectangle,
            bool showFrame = true,
            StandStyle standStyle = StandStyle.Lightbox)
        {
            SignLogicHelpers.BoardMeshKey key = SignLogicHelpers.CreateBoardMeshKey(size, mount, panelShape, showFrame, standStyle);
            if (!m_BoardMeshes.TryGetValue(key, out BoardMeshSet set))
            {
                set = MinimalistMeshBuilder.CreateInfoBoardMeshes(key.Size, key.Mount, key.PanelShape, key.ShowFrame, key.StandStyle);
                m_BoardMeshes[key] = set;
            }
            return set;
        }

        private void EnqueueCleanupCandidates(float now)
        {
            if (m_RenderCaches.Count == 0)
                return;

            foreach (var kv in m_RenderCaches)
            {
                Entity e = kv.Key;
                if (now - kv.Value.LastSeenTime > kTextureEvictSeconds ||
                    !EntityManager.Exists(e) ||
                    EntityManager.HasComponent<Deleted>(e))
                {
                    m_CleanupQueue.Enqueue(e);
                }
            }
        }

        private void CleanupUnusedCaches(float now)
        {
            for (int i = 0; i < kMaxCleanupsPerFrame && m_CleanupQueue.Count > 0; i++)
            {
                Entity e = m_CleanupQueue.Dequeue();
                if (!m_RenderCaches.TryGetValue(e, out EntityRenderCache cached))
                    continue;

                bool dead = !EntityManager.Exists(e) || EntityManager.HasComponent<Deleted>(e);
                if (!dead && now - cached.LastSeenTime <= kTextureEvictSeconds)
                    continue;

                DiscardActiveStagingSlotForEntity(e);
                cached.ReleaseTexturesAndMaterials();
                m_RenderCaches.Remove(e);
                if (!dead)
                    continue;

                m_StreetSignSystem?.RemoveFromCache(e);
                m_TransitInfoSystem?.RemoveFromCache(e);
            }
        }

        private static float GetYawFromQuaternion(quaternion q)
        {
            float3 fwd = math.mul(q, new float3(0f, 0f, 1f));
            return math.atan2(fwd.x, fwd.z);
        }
    }
}
