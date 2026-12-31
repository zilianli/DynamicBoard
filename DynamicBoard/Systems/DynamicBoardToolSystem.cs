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
using Game.Input;
using Game.Net;
using Game.Objects;
using Game.Prefabs;
using Game.Rendering;
using Game.Simulation;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DynamicBoard.Systems
{
    public enum DynamicBoardToolMode
    {
        SelectAndEdit = 0,
        PlaceStreetFingerpost = 1,
        PlaceInfoBoard = 2,
        PickTargetBuilding = 3,
        PickTransitTarget = 4,
        MoveSelectedSign = 5,
        FinePosition = 6
    }

    /// <summary>
    /// Custom ToolBaseSystem handling:
    /// - Street Fingerpost road-edge snapping (sidewalk curb alignment)
    /// - Info Board wall surface-normal snapping, freestanding near stops, and Anarchy interior placement
    /// - Analytic selection of placed signs
    /// - Target building picking (<=1km validation)
    /// </summary>
    public partial class DynamicBoardToolSystem : ToolBaseSystem
    {
        public override string toolID => "DynamicBoardTool";

        private SignRenderSystem m_RenderSystem;
        private StreetSignLogicSystem m_StreetSignSystem;
        private TransitInfoLogicSystem m_TransitInfoSystem;
        private CameraUpdateSystem m_CameraUpdateSystem;
        private OverlayRenderSystem m_EditOverlay;
        private EntityQuery m_HighlightedQuery;
        private TerrainSystem m_TerrainSystem;
        private EntityQuery m_AllSignsQuery;
        private EntityQuery m_StationTracks;
        private readonly List<Entity> m_BuriedTracks = new List<Entity>();
        private float m_NextTrackScan;

        private readonly List<Entity> m_NearbyStopsScratch = new List<Entity>();
        private float3 m_LastStableWallNormal = new float3(0f, 0f, 1f);
        private bool m_HasStableWallNormal;
        private bool m_WorldYawInitialized;
        private float m_InitialWorldYaw;
        private float m_NextPreviewTransitScanTime;
        private float3 m_LastPreviewTransitScanPos;
        private bool m_LastPreviewHasNearbyTransit;
        private int m_LastPreviewNearbyCount;
        private int m_LastElevationHandledFrame = -1;
        private InputAction m_LocalPageUpAction;
        private InputAction m_LocalPageDownAction;
        private int m_PendingPageDir;
        private bool m_PendingPageShift;

        public bool IsUiTextInputFocused { get; set; }

        public DynamicBoardToolMode ActiveMode { get; private set; } = DynamicBoardToolMode.SelectAndEdit;
        public Entity SelectedSign { get; private set; } = Entity.Null;
        // Placement configuration controlled from UI
        public BoardSize PlacementBoardSize { get; set; } = BoardSize.Medium;
        public int PlacementWallWidthCm { get; set; }
        public MountType PlacementMountType { get; set; } = MountType.WallMounted;
        public bool SnapToRoadEdge { get; set; } = true;
        public bool AllowAnarchyInterior { get; set; } = false;
        public float PreviewElevationOffset { get; set; } = 0f;
        public override bool allowUnderground => true;

        public override void SetUnderground(bool underground)
        {
            if (requireUnderground == underground) return;
            requireUnderground = underground;
            if (m_RenderSystem != null) m_RenderSystem.UndergroundEditing = underground;
            m_NextTrackScan = 0f;
            m_HasStableWallNormal = false;
            m_NextPreviewTransitScanTime = 0f;
            m_RenderSystem?.SetPreviewState(default);
            OnStateChanged?.Invoke();
        }
        public float PreviewNormalOffset { get; set; } = 0.03f;
        public float PreviewYawDegrees { get; set; } = 0f;
        private float m_WallRelativeYawDegrees = 0f;
        private float m_RoadRelativeYawDegrees = 0f;

        // Status message surfaced to UI
        public string StatusHint { get; private set; } = string.Empty;

        public void SetStatusHint(string hint)
        {
            StatusHint = hint ?? string.Empty;
            OnStateChanged?.Invoke();
        }

        public event Action OnStateChanged;

        protected override void OnCreate()
        {
            base.OnCreate();

            m_RenderSystem = World.GetOrCreateSystemManaged<SignRenderSystem>();
            m_StreetSignSystem = World.GetOrCreateSystemManaged<StreetSignLogicSystem>();
            m_TransitInfoSystem = World.GetOrCreateSystemManaged<TransitInfoLogicSystem>();
            m_CameraUpdateSystem = World.GetOrCreateSystemManaged<CameraUpdateSystem>();
            m_EditOverlay = World.GetOrCreateSystemManaged<OverlayRenderSystem>();
            m_HighlightedQuery = GetEntityQuery(ComponentType.ReadOnly<Game.Tools.Highlighted>());
            m_TerrainSystem = World.GetOrCreateSystemManaged<TerrainSystem>();

            m_AllSignsQuery = GetEntityQuery(
                ComponentType.ReadOnly<DynamicSignData>(),
                ComponentType.ReadOnly<Game.Objects.Transform>(),
                ComponentType.Exclude<Deleted>());
            m_StationTracks = GetEntityQuery(ComponentType.ReadOnly<Game.Net.SubwayTrack>(),
                ComponentType.ReadOnly<Game.Net.Curve>(), ComponentType.ReadOnly<Owner>(),
                ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());

            // RT-01: Tool-private event-driven PageUp/PageDown actions (NOT registered in ModSetting/CS2 InputManager -> zero conflicts!)
            // Captures rapid/synthetic SendInput taps reliably without missing between-frame presses.
            m_LocalPageUpAction = new InputAction("DynamicBoard_LocalPageUp", InputActionType.Button, "<Keyboard>/pageUp");
            m_LocalPageUpAction.performed += OnLocalPageUpPerformed;
            m_LocalPageDownAction = new InputAction("DynamicBoard_LocalPageDown", InputActionType.Button, "<Keyboard>/pageDown");
            m_LocalPageDownAction.performed += OnLocalPageDownPerformed;
        }

        // "Layer lock": while this tool is active only signs are interactive. A building left
        // selected or highlighted would draw its outline over a board on or inside it.
        private void LockWorldSelection()
        {
            if (m_ToolSystem.selected != Entity.Null) m_ToolSystem.selected = Entity.Null;
            if (m_HighlightedQuery.IsEmptyIgnoreFilter) return;
            EntityManager.AddComponent<BatchesUpdated>(m_HighlightedQuery);
            EntityManager.RemoveComponent<Game.Tools.Highlighted>(m_HighlightedQuery);
        }

        protected override void OnDestroy()
        {
            ResetSession();
            m_AxisButton?.Dispose();
            m_Handles?.Dispose();
            if (m_LocalPageUpAction != null)
            {
                m_LocalPageUpAction.performed -= OnLocalPageUpPerformed;
                m_LocalPageUpAction.Disable();
                m_LocalPageUpAction.Dispose();
                m_LocalPageUpAction = null;
            }
            if (m_LocalPageDownAction != null)
            {
                m_LocalPageDownAction.performed -= OnLocalPageDownPerformed;
                m_LocalPageDownAction.Disable();
                m_LocalPageDownAction.Dispose();
                m_LocalPageDownAction = null;
            }
            base.OnDestroy();
        }

        private void OnLocalPageUpPerformed(InputAction.CallbackContext ctx) => LatchLocalPageKey(+1);
        private void OnLocalPageDownPerformed(InputAction.CallbackContext ctx) => LatchLocalPageKey(-1);

        private void LatchLocalPageKey(int direction)
        {
            if (m_ToolSystem == null || m_ToolSystem.activeTool != this || !m_HasFocus || IsTextInputActive())
                return;

            var kb = Keyboard.current;
            bool alt = kb != null && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed);
            bool ctrl = kb != null && (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed);
            if (alt || ctrl)
                return;

            bool shift = kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed);
            m_PendingPageDir = direction;
            m_PendingPageShift = shift;
        }

        public override PrefabBase GetPrefab() => null;
        public override bool TrySetPrefab(PrefabBase prefab) => false;

        protected override void OnStartRunning()
        {
            base.OnStartRunning();
            RestoreSession();
            m_PendingPageDir = 0;
            m_PendingPageShift = false;
            m_LocalPageUpAction?.Enable();
            m_LocalPageDownAction?.Enable();
            SyncToolActions(IsWorldInputAllowed());
            SetToolAdjustmentActionsEnabled(true);
            Mod.log.Info($"DynamicBoardToolSystem started (mode={ActiveMode})");
        }

        protected override void OnStopRunning()
        {
            PauseSession();
            m_LocalPageUpAction?.Disable();
            m_LocalPageDownAction?.Disable();
            m_PendingPageDir = 0;
            m_PendingPageShift = false;
            SetToolAdjustmentActionsEnabled(false);
            ClearPositionDraft();
            SyncToolActions(false);
            IsUiTextInputFocused = false;
            requireUnderground = false;
            if (m_RenderSystem != null) m_RenderSystem.UndergroundEditing = false;
            base.OnStopRunning();
            m_RenderSystem?.SetPreviewState(default);
            m_RenderSystem?.SetHighlightedEntity(Entity.Null);
            OnStateChanged?.Invoke();
        }

        private bool IsTextInputActive()
        {
            if (IsUiTextInputFocused)
                return true;
            var im = InputManager.instance;
            return im != null && im.hasInputFieldFocus;
        }

        private bool IsWorldInputAllowed()
        {
            var im = InputManager.instance;
            return m_HasFocus && im != null && !im.mouseOverUI && im.mouseOnScreen &&
                !PanelHover && !EditorBlocked && !IsTextInputActive();
        }

        private void SyncToolActions(bool allowInput)
        {
            if (applyAction != null && applyAction.shouldBeEnabled != allowInput)
                applyAction.shouldBeEnabled = allowInput;
            if (secondaryApplyAction != null && secondaryApplyAction.shouldBeEnabled)
                secondaryApplyAction.shouldBeEnabled = false;
            if (cancelAction != null && cancelAction.shouldBeEnabled != allowInput)
                cancelAction.shouldBeEnabled = allowInput;
        }

        private static void SetToolAdjustmentActionsEnabled(bool enabled)
        {
            if (Mod.RotateCwAction != null) Mod.RotateCwAction.shouldBeEnabled = enabled;
            if (Mod.RotateCcwAction != null) Mod.RotateCcwAction.shouldBeEnabled = enabled;
            if (Mod.ElevUpAction != null) Mod.ElevUpAction.shouldBeEnabled = enabled;
            if (Mod.ElevDownAction != null) Mod.ElevDownAction.shouldBeEnabled = enabled;
            if (Mod.DepthInAction != null) Mod.DepthInAction.shouldBeEnabled = enabled;
            if (Mod.DepthOutAction != null) Mod.DepthOutAction.shouldBeEnabled = enabled;
        }

        protected override void OnGameLoadingComplete(Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            ClearTransientStateForUnload();
        }

        public void ClearTransientStateForUnload()
        {
            ClearPositionDraft();
            requireUnderground = false;
            if (m_RenderSystem != null) m_RenderSystem.UndergroundEditing = false;
            ResetSession();
            SelectedSign = Entity.Null;
            IsUiTextInputFocused = false;
            m_LastElevationHandledFrame = -1;
            m_PendingPageDir = 0;
            m_PendingPageShift = false;
            m_LocalPageUpAction?.Disable();
            m_LocalPageDownAction?.Disable();
            m_HasStableWallNormal = false;
            m_WorldYawInitialized = false;
            m_RenderSystem?.SetPreviewState(default);
            m_RenderSystem?.SetHighlightedEntity(Entity.Null);
            m_StreetSignSystem?.SetSelectedSign(Entity.Null);
            m_TransitInfoSystem?.SetSelectedBoard(Entity.Null);
        }

        public void DeactivateTool()
        {
            m_RenderSystem?.SetPreviewState(default);
            m_RenderSystem?.SetHighlightedEntity(Entity.Null);
            if (m_ToolSystem.activeTool == this)
            {
                m_ToolSystem.activeTool = m_DefaultToolSystem;
            }
            OnStateChanged?.Invoke();
        }

        public void SetMode(DynamicBoardToolMode mode)
        {
            if (mode != DynamicBoardToolMode.FinePosition) ClearPositionDraft();
            ActiveMode = mode;
            m_TargetHint = null;
            if (mode == DynamicBoardToolMode.PlaceStreetFingerpost || mode == DynamicBoardToolMode.PlaceInfoBoard)
            {
                // DB-02: Clear old selection when entering placement mode
                ClearSelectionInternal();
                EnsureInitialWorldYaw();
            }
            StatusHint = GetDefaultHintForMode(mode);
            if (mode != DynamicBoardToolMode.PlaceStreetFingerpost &&
                mode != DynamicBoardToolMode.PlaceInfoBoard &&
                mode != DynamicBoardToolMode.MoveSelectedSign)
            {
                m_RenderSystem?.SetPreviewState(default);
            }
            OnStateChanged?.Invoke();
        }

        private void ClearSelectionInternal()
        {
            SelectedSign = Entity.Null;
            m_RenderSystem?.SetHighlightedEntity(Entity.Null);
            m_StreetSignSystem?.SetSelectedSign(Entity.Null);
            m_TransitInfoSystem?.SetSelectedBoard(Entity.Null);
        }

        private void EnsureInitialWorldYaw()
        {
            if (m_WorldYawInitialized)
                return;

            Camera cam = m_CameraUpdateSystem != null ? m_CameraUpdateSystem.activeCamera : Camera.main;
            if (cam != null)
            {
                float3 towardCam = math.normalizesafe(new float3(-cam.transform.forward.x, 0f, -cam.transform.forward.z), new float3(0f, 0f, 1f));
                float deg = math.degrees(math.atan2(towardCam.x, towardCam.z));
                PreviewYawDegrees = (Mathf.Round(deg / 15f) * 15f + 360f) % 360f;
                m_InitialWorldYaw = PreviewYawDegrees;
                m_WorldYawInitialized = true;
            }
        }

        public void StartMoveSelectedSign()
        {
            if (SelectedSign == Entity.Null || !EntityManager.Exists(SelectedSign) || !EntityManager.HasComponent<DynamicSignData>(SelectedSign))
                return;

            var data = EntityManager.GetComponentData<DynamicSignData>(SelectedSign);
            PreviewElevationOffset = SignLogicHelpers.AdjustElevationOffset(data.ElevationOffset,
                data.Mount == MountType.Suspended ? data.SupportExtension : -data.SupportExtension);
            PreviewNormalOffset = data.NormalOffset;

            // DB-11: Restore wall-relative vs road-relative vs world yaw cleanly without clobbering other modes!
            if (data.Mode == SignMode.TransitInfoBoard)
            {
                PlacementBoardSize = data.Size;
                PlacementWallWidthCm = data.EffectiveWidth;
                PlacementMountType = SignLogicHelpers.NormalizeMountForSize(data.Size, data.Mount);
                if (PlacementMountType == MountType.WallMounted)
                {
                    m_WallRelativeYawDegrees = data.ManualYaw;
                    float3 sn = new float3(data.SurfaceNormal.x, 0f, data.SurfaceNormal.z);
                    if (math.lengthsq(sn) > 0.01f)
                    {
                        m_LastStableWallNormal = math.normalize(sn);
                        m_HasStableWallNormal = true;
                    }
                }
                else
                {
                    PreviewYawDegrees = data.ManualYaw;
                    m_WorldYawInitialized = true;
                }
            }
            else
            {
                if (data.Mount == MountType.RoadEdge)
                    m_RoadRelativeYawDegrees = data.ManualYaw;
                else
                {
                    PreviewYawDegrees = data.ManualYaw;
                    m_WorldYawInitialized = true;
                }
            }

            SetMode(DynamicBoardToolMode.MoveSelectedSign);
        }

        public override void ElevationUp()
        {
            HandleElevationKey(0.20f, allowShiftFineScale: true);
        }

        public override void ElevationDown()
        {
            HandleElevationKey(-0.20f, allowShiftFineScale: true);
        }

        private bool CanAdjust() => BoardActive && m_HasFocus && !IsTextInputActive() && !Dragging &&
            !EditorBlocked && (Flow.Placing || Flow.Step == 4) && (!Flow.Placed || ValidSign(SelectedSign));

        public void HandleElevationKey(float baseDelta, bool allowShiftFineScale = true)
        {
            if (!CanAdjust() || !SignLogicHelpers.TryConsumeElevationFrame(ref m_LastElevationHandledFrame, UnityEngine.Time.frameCount))
                return;
            float delta = allowShiftFineScale && Keyboard.current?.shiftKey.isPressed == true ? baseDelta * .25f : baseDelta;
            if (Flow.Step == 4) SetDraftValue(1, delta, true);
            else AdjustPreviewElevation(delta);
        }

        public void HandleRotateKey(float baseDeltaDeg, bool allowShiftFineScale = true)
        {
            if (!CanAdjust()) return;
            float delta = allowShiftFineScale && Keyboard.current?.shiftKey.isPressed == true ? baseDeltaDeg / 3f : baseDeltaDeg;
            if (Flow.Step == 4) SetDraftValue(3, delta, true);
            else AdjustPreviewYaw(delta);
        }

        public void HandleDepthKey(float baseDelta)
        {
            if (!CanAdjust()) return;
            float delta = Keyboard.current?.shiftKey.isPressed == true ? baseDelta * .4f : baseDelta;
            if (Flow.Step == 4) SetDraftValue(2, delta, true);
            else AdjustPreviewNormal(delta);
        }

        public void AdjustPreviewYaw(float deltaDegrees)
        {
            bool isWallPreview = PlacingKind == SignMode.TransitInfoBoard &&
                PlacementMountType == MountType.WallMounted && PlacementBoardSize != BoardSize.Totem;

            bool isRoadSnappedStreet =
                SnapToRoadEdge &&
                (ActiveMode == DynamicBoardToolMode.PlaceStreetFingerpost ||
                 (ActiveMode == DynamicBoardToolMode.MoveSelectedSign && SelectedSign != Entity.Null && EntityManager.Exists(SelectedSign) &&
                  EntityManager.HasComponent<DynamicSignData>(SelectedSign) &&
                  EntityManager.GetComponentData<DynamicSignData>(SelectedSign).Mode == SignMode.StreetFingerpost));

            if (isWallPreview)
                m_WallRelativeYawDegrees = (m_WallRelativeYawDegrees + deltaDegrees + 360f) % 360f;
            else if (isRoadSnappedStreet)
                m_RoadRelativeYawDegrees = (m_RoadRelativeYawDegrees + deltaDegrees + 360f) % 360f;
            else
                PreviewYawDegrees = (PreviewYawDegrees + deltaDegrees + 360f) % 360f;

            OnStateChanged?.Invoke();
        }

        public void AdjustPreviewElevation(float deltaMeters)
        {
            PreviewElevationOffset = SignLogicHelpers.AdjustElevationOffset(PreviewElevationOffset, deltaMeters);
            OnStateChanged?.Invoke();
        }

        public void AdjustPreviewNormal(float deltaMeters)
        {
            PreviewNormalOffset = Mathf.Clamp(PreviewNormalOffset + deltaMeters, -2f, 5f);
            OnStateChanged?.Invoke();
        }

        internal bool HasPreviewOffsets
        {
            get
            {
                if (!Flow.Placing) return false;
                bool wall = PlacingKind == SignMode.TransitInfoBoard && PlacementMountType == MountType.WallMounted &&
                    PlacementBoardSize != BoardSize.Totem;
                bool road = PlacingKind == SignMode.StreetFingerpost && SnapToRoadEdge;
                float yaw = wall ? m_WallRelativeYawDegrees : road ? m_RoadRelativeYawDegrees : PreviewYawDegrees;
                return BoardInput.HasPreviewOffsets(PreviewElevationOffset, wall ? PreviewNormalOffset : .03f,
                    yaw, wall || road ? 0f : m_InitialWorldYaw);
            }
        }

        public void ResetPreviewOffsets()
        {
            PreviewYawDegrees = m_InitialWorldYaw = 0f;
            m_WallRelativeYawDegrees = 0f;
            m_RoadRelativeYawDegrees = 0f;
            PreviewElevationOffset = 0f;
            PreviewNormalOffset = 0.03f;
            m_HasStableWallNormal = false;
            m_WorldYawInitialized = false;
            EnsureInitialWorldYaw();
            OnStateChanged?.Invoke();
        }

        private void SelectSign(Entity sign)
        {
            SelectedSign = sign;
            m_RenderSystem?.SetHighlightedEntity(sign);
            m_StreetSignSystem?.SetSelectedSign(
                sign != Entity.Null && EntityManager.HasBuffer<StreetSignTarget>(sign) ? sign : Entity.Null);
            m_TransitInfoSystem?.SetSelectedBoard(
                sign != Entity.Null && EntityManager.HasComponent<InfoBoardBinding>(sign) ? sign : Entity.Null);
            OnStateChanged?.Invoke();
        }

        public void DeleteSelectedSign()
        {
            if (SelectedSign != Entity.Null && EntityManager.Exists(SelectedSign))
            {
                EntityManager.AddComponent<Deleted>(SelectedSign);
                m_StreetSignSystem.RemoveFromCache(SelectedSign);
                m_TransitInfoSystem.RemoveFromCache(SelectedSign);
            }
            Flow.Lost();
            m_PausedDraft = null;
            EnterStep();
            StatusHint = UiText.T("已删除标牌", "Sign deleted");
            OnStateChanged?.Invoke();
        }

        public override void InitializeRaycast()
        {
            base.InitializeRaycast();

            switch (ActiveMode)
            {
                case DynamicBoardToolMode.PlaceStreetFingerpost:
                    ConfigureStreetFingerpostRaycast();
                    break;

                case DynamicBoardToolMode.PlaceInfoBoard:
                {
                    ConfigureInfoBoardRaycast(PlacementBoardSize, PlacementMountType);
                    break;
                }

                case DynamicBoardToolMode.MoveSelectedSign:
                {
                    if (SelectedSign != Entity.Null && EntityManager.Exists(SelectedSign) &&
                        EntityManager.HasComponent<DynamicSignData>(SelectedSign))
                    {
                        var data = EntityManager.GetComponentData<DynamicSignData>(SelectedSign);
                        if (data.Mode == SignMode.StreetFingerpost)
                        {
                            ConfigureStreetFingerpostRaycast();
                        }
                        else
                        {
                            ConfigureInfoBoardRaycast(PlacementBoardSize, PlacementMountType);
                        }
                    }
                    else
                    {
                        m_ToolRaycastSystem.typeMask = TypeMask.Terrain;
                        m_ToolRaycastSystem.collisionMask = CollisionMask.OnGround;
                    }
                    break;
                }

                case DynamicBoardToolMode.PickTargetBuilding:
                    m_ToolRaycastSystem.typeMask = TypeMask.StaticObjects;
                    m_ToolRaycastSystem.collisionMask = requireUnderground ? CollisionMask.Underground
                        : CollisionMask.OnGround | CollisionMask.Overground;
                    m_ToolRaycastSystem.raycastFlags = RaycastFlags.SubBuildings | RaycastFlags.UpgradeIsMain;
                    break;

                case DynamicBoardToolMode.PickTransitTarget:
                    m_ToolRaycastSystem.typeMask = TypeMask.StaticObjects | TypeMask.Net;
                    m_ToolRaycastSystem.netLayerMask = Layer.Road | Layer.PublicTransportRoad | Layer.TramTrack | Layer.TrainTrack | Layer.SubwayTrack;
                    m_ToolRaycastSystem.collisionMask = requireUnderground ? CollisionMask.Underground
                        : CollisionMask.OnGround | CollisionMask.Overground | CollisionMask.Underground;
                    m_ToolRaycastSystem.raycastFlags = RaycastFlags.SubElements | RaycastFlags.SubBuildings | RaycastFlags.Markers;
                    break;

                default:
                    m_ToolRaycastSystem.typeMask = TypeMask.Terrain;
                    m_ToolRaycastSystem.collisionMask = CollisionMask.OnGround;
                    break;
            }
        }

        protected override JobHandle OnUpdate(JobHandle inputDeps)
        {
            applyMode = ApplyMode.None;
            LockWorldSelection();

            if (!EnsureSelection()) return inputDeps;
            Problem = "";
            m_TargetHint = null;
            bool worldInputAllowed = IsWorldInputAllowed();
            SyncToolActions(worldInputAllowed);
            // The UI consumes Back / Esc. A physical right click drives the map,
            // even over the panel if it must first abort an active handle drag.
            if (Mouse.current?.rightButton.wasPressedThisFrame == true)
            {
                if (worldInputAllowed || Dragging)
                {
                    StepBack();
                    return inputDeps;
                }
                var input = InputManager.instance;
                if (m_HasFocus && input != null && input.mouseOnScreen &&
                    BoardFlow.RequestBack(EditorBlocked, PanelHover || input.mouseOverUI, IsTextInputActive(), Dragging))
                {
                    BackRequest++;
                    OnStateChanged?.Invoke();
                }
            }
            HandleShiftScrollRotation(worldInputAllowed);
            HandleDirectPageUpDown();
            if (ActiveMode == DynamicBoardToolMode.FinePosition)
            {
                UpdatePositionDraft(worldInputAllowed);
                return inputDeps;
            }

            if (!worldInputAllowed)
            {
                m_RejectedTarget = Entity.Null;
                m_RenderSystem.SetPreviewState(default);
                return inputDeps;
            }
            bool leftClicked = applyAction != null && applyAction.WasPressedThisFrame();

            switch (ActiveMode)
            {
                case DynamicBoardToolMode.PlaceStreetFingerpost:
                    UpdatePlaceStreetFingerpost(leftClicked);
                    break;

                case DynamicBoardToolMode.PlaceInfoBoard:
                    UpdatePlaceInfoBoard(leftClicked);
                    break;

                case DynamicBoardToolMode.MoveSelectedSign:
                    UpdateMoveSelectedSign(leftClicked);
                    break;

                case DynamicBoardToolMode.PickTargetBuilding:
                    UpdatePickTargetBuilding(leftClicked);
                    break;

                case DynamicBoardToolMode.PickTransitTarget:
                    UpdatePickTransitTarget(leftClicked);
                    break;

                case DynamicBoardToolMode.SelectAndEdit:
                    if (Flow.PickingExisting) UpdateSelectAndEdit(leftClicked, worldInputAllowed);
                    break;
            }

            return inputDeps;
        }

        private void ConfigureUndergroundPlacementRaycast(bool includeNetworks, bool includeRail = false)
        {
            // Exclude terrain and surface lots so they cannot intercept a station wall hit.
            m_ToolRaycastSystem.typeMask = includeNetworks
                ? TypeMask.StaticObjects | TypeMask.Net : TypeMask.StaticObjects;
            m_ToolRaycastSystem.netLayerMask = Layer.Road | Layer.Pathway | Layer.PublicTransportRoad;
            if (includeRail) m_ToolRaycastSystem.netLayerMask |= Layer.SubwayTrack | Layer.TrainTrack;
            m_ToolRaycastSystem.collisionMask = CollisionMask.Underground;
            m_ToolRaycastSystem.raycastFlags = RaycastFlags.SubElements | RaycastFlags.SubBuildings;
            if (AllowAnarchyInterior)
                m_ToolRaycastSystem.raycastFlags |= RaycastFlags.NoMainElements;
        }

        private void ConfigureStreetFingerpostRaycast()
        {
            if (requireUnderground)
            {
                ConfigureUndergroundPlacementRaycast(SnapToRoadEdge);
                return;
            }
            if (AllowAnarchyInterior)
            {
                m_ToolRaycastSystem.typeMask = SnapToRoadEdge
                    ? (TypeMask.Net | TypeMask.Terrain)
                    : TypeMask.Terrain;
                m_ToolRaycastSystem.netLayerMask = Layer.Road | Layer.Pathway | Layer.PublicTransportRoad;
                m_ToolRaycastSystem.collisionMask = CollisionMask.OnGround | CollisionMask.Overground;
                m_ToolRaycastSystem.raycastFlags = (RaycastFlags)0;
            }
            else
            {
                // Include StaticObjects (with BuildingLots/SubElements) so fingerposts snap onto station platforms, plazas & decks
                m_ToolRaycastSystem.typeMask = SnapToRoadEdge
                    ? (TypeMask.Net | TypeMask.StaticObjects | TypeMask.Terrain)
                    : (TypeMask.StaticObjects | TypeMask.Terrain);
                m_ToolRaycastSystem.netLayerMask = Layer.Road | Layer.Pathway | Layer.PublicTransportRoad;
                m_ToolRaycastSystem.collisionMask = CollisionMask.OnGround | CollisionMask.Overground;
                m_ToolRaycastSystem.raycastFlags = RaycastFlags.SubElements | RaycastFlags.SubBuildings | RaycastFlags.BuildingLots;
            }
        }

        private void ConfigureInfoBoardRaycast(BoardSize size, MountType mount)
        {
            if (requireUnderground)
            {
                ConfigureUndergroundPlacementRaycast(true, includeRail: true);
                return;
            }
            MountType actualMount = SignLogicHelpers.NormalizeMountForSize(size, mount);
            bool wantGroundOrSuspended = actualMount == MountType.Freestanding || actualMount == MountType.Suspended;

            if (AllowAnarchyInterior)
            {
                // DB-09: Penetrate outer main building shell via NoMainElements while KEEPING interior SubElements
                // (station platforms, interior walls, pillars, and canopy undersides) hit-testable!
                m_ToolRaycastSystem.typeMask = TypeMask.StaticObjects | TypeMask.Terrain | TypeMask.Net;
                m_ToolRaycastSystem.netLayerMask = Layer.Road | Layer.Pathway | Layer.PublicTransportRoad;
                m_ToolRaycastSystem.collisionMask = CollisionMask.OnGround | CollisionMask.Overground;
                m_ToolRaycastSystem.raycastFlags = RaycastFlags.SubElements | RaycastFlags.NoMainElements | RaycastFlags.SubBuildings;
            }
            else if (wantGroundOrSuspended)
            {
                m_ToolRaycastSystem.typeMask = TypeMask.Terrain | TypeMask.Net | TypeMask.StaticObjects;
                m_ToolRaycastSystem.netLayerMask = Layer.Road | Layer.Pathway | Layer.PublicTransportRoad;
                m_ToolRaycastSystem.collisionMask = CollisionMask.OnGround | CollisionMask.Overground;
                m_ToolRaycastSystem.raycastFlags = RaycastFlags.SubElements | RaycastFlags.SubBuildings | RaycastFlags.BuildingLots;
            }
            else
            {
                m_ToolRaycastSystem.typeMask = TypeMask.StaticObjects | TypeMask.Terrain | TypeMask.Net;
                m_ToolRaycastSystem.netLayerMask = Layer.Road | Layer.Pathway | Layer.PublicTransportRoad;
                m_ToolRaycastSystem.collisionMask = CollisionMask.OnGround | CollisionMask.Overground;
                m_ToolRaycastSystem.raycastFlags = RaycastFlags.SubElements | RaycastFlags.SubBuildings | RaycastFlags.BuildingLots;
            }
        }

        private void HandleShiftScrollRotation(bool worldInputAllowed)
        {
            if (!worldInputAllowed)
                return;

            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null || mouse == null)
                return;

            float scrollY = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) <= 0.01f)
                return;

            bool shift = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            bool alt = kb.leftAltKey.isPressed || kb.rightAltKey.isPressed;
            bool ctrl = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed;
            float dir = scrollY > 0f ? 1f : -1f;

            if (shift)
            {
                HandleRotateKey(dir * (ctrl ? 5f : 15f), allowShiftFineScale: false);
            }
            else if (alt)
            {
                float step = ctrl ? 0.05f : 0.20f;
                HandleElevationKey(dir * step, allowShiftFineScale: false);
            }
        }

        /// <summary>
        /// RT-01: Handles bare PageUp / PageDown (and Shift+PageUp/PageDown 5cm fine) while DynamicBoard tool is active,
        /// combining event-latched local InputAction callbacks (captures rapid synthetic taps) with frame polling,
        /// without registering any conflicting ProxyBinding against CS2's built-in elevation shortcuts.
        /// </summary>
        private void HandleDirectPageUpDown()
        {
            var kb = Keyboard.current;
            bool polledPgUp = kb != null && kb.pageUpKey.wasPressedThisFrame;
            bool polledPgDn = kb != null && kb.pageDownKey.wasPressedThisFrame;

            if (m_PendingPageDir == 0 && !polledPgUp && !polledPgDn)
                return;

            bool polledShift = kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed);
            bool alt = kb != null && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed);
            bool ctrl = kb != null && (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed);

            if (SignLogicHelpers.TryConsumeLatchedOrPolledPageElevation(
                    isToolActive: m_ToolSystem != null && m_ToolSystem.activeTool == this,
                    hasAppFocus: m_HasFocus,
                    hasTextInputFocus: IsTextInputActive(),
                    latchedDirection: ref m_PendingPageDir,
                    latchedShift: ref m_PendingPageShift,
                    polledPageUp: polledPgUp,
                    polledPageDown: polledPgDn,
                    polledShift: polledShift,
                    altHeld: alt,
                    ctrlHeld: ctrl,
                    out float deltaMeters))
            {
                HandleElevationKey(deltaMeters, allowShiftFineScale: false);
            }
        }

        private void UpdatePlaceStreetFingerpost(bool leftClicked)
        {
            if (!ComputeStreetFingerpostPlacement(
                    out float3 pos, out quaternion rot, out MountType actualMount,
                    out Entity snappedRoadEdge, out float snappedCurveT, out string snapDetail))
            {
                m_RenderSystem.SetPreviewState(default);
                return;
            }

            SignStyleData pendingStreetStyle = m_RenderSystem.PresetManager.LastUsedStreetStyle;
            m_RenderSystem.SetPreviewState(new PlacementPreviewState
            {
                Active = true,
                Mode = SignMode.StreetFingerpost,
                Size = BoardSize.Medium,
                Mount = actualMount,
                StreetArmShape = pendingStreetStyle.StreetArmShape,
                PanelShape = pendingStreetStyle.PanelShape,
                ShowFrame = pendingStreetStyle.ShowFrame != 0,
                StandStyle = pendingStreetStyle.StandStyle,
                Position = pos,
                Rotation = rot,
                IsValid = true
            });

            StatusHint = snapDetail;

            if (leftClicked)
            {
                Entity sign = SpawnStreetFingerpost(pos, rot, actualMount, snappedRoadEdge, snappedCurveT);
                Mod.log.Info($"Placed StreetFingerpost entity #{sign.Index} at {pos} (mount={actualMount}, roadEdge={snappedRoadEdge.Index})");
                Landed(sign, EntityManager.GetComponentData<DynamicSignData>(sign), pos, rot);
                StatusHint = PointerHint;
            }
        }

        private bool ComputeStreetFingerpostPlacement(
            out float3 pos,
            out quaternion rot,
            out MountType actualMount,
            out Entity snappedRoadEdge,
            out float snappedCurveT,
            out string snapDetail)
        {
            pos = float3.zero;
            rot = quaternion.identity;
            actualMount = MountType.Freestanding;
            snappedRoadEdge = Entity.Null;
            snappedCurveT = 0.5f;
            snapDetail = UiText.T("地面吸附", "Snapped to ground");

            if (!GetRaycastResult(out Entity hitEntity, out RaycastHit hit))
            {
                StatusHint = Problem = requireUnderground
                    ? UiText.T("请指向地下设施表面，或关闭地下视图后向下调整高度", "Point at an underground surface, or leave underground view and lower the height")
                    : UiText.T("请指向能放置标牌的表面", "Point at a surface to place the sign");
                return false;
            }

            pos = hit.m_HitPosition;
            float3 rawNormal = math.lengthsq(hit.m_HitDirection) > 0.0001f
                ? math.normalize(hit.m_HitDirection)
                : new float3(0f, 1f, 0f);
            float yawRad = math.radians(PreviewYawDegrees);

            if (SnapToRoadEdge && hitEntity != Entity.Null && EntityManager.Exists(hitEntity) &&
                EntityManager.HasComponent<Game.Net.Curve>(hitEntity))
            {
                var curve = EntityManager.GetComponentData<Game.Net.Curve>(hitEntity);
                float t = math.clamp(hit.m_CurvePosition, 0f, 1f);
                float3 centerPos = MathUtils.Position(curve.m_Bezier, t);
                float3 tangent = math.normalizesafe(MathUtils.Tangent(curve.m_Bezier, t), new float3(0f, 0f, 1f));
                float3 right = math.normalizesafe(new float3(tangent.z, 0f, -tangent.x), new float3(1f, 0f, 0f));

                float halfWidth = 4.0f;
                if (EntityManager.HasComponent<Composition>(hitEntity))
                {
                    Entity compPrefab = EntityManager.GetComponentData<Composition>(hitEntity).m_Edge;
                    if (EntityManager.Exists(compPrefab) && EntityManager.HasComponent<NetCompositionData>(compPrefab))
                    {
                        halfWidth = EntityManager.GetComponentData<NetCompositionData>(compPrefab).m_Width * 0.5f;
                    }
                }

                float sideSign = math.dot(hit.m_HitPosition - centerPos, right) >= 0f ? 1f : -1f;
                float curbOffset = math.max(1.2f, halfWidth - 0.55f);
                pos = centerPos + right * (sideSign * curbOffset);
                pos.y = centerPos.y;
                yawRad = math.atan2(tangent.x, tangent.z) + math.radians(m_RoadRelativeYawDegrees);
                actualMount = MountType.RoadEdge;
                snappedRoadEdge = hitEntity;
                snappedCurveT = t;
                snapDetail = UiText.T("已吸附道路边缘（拓扑路径对齐）", "Snapped to road edge (aligned to road)");
            }
            else
            {
                Entity hitBuilding = ResolveRootBuilding(hitEntity);
                // If cursor grazed a vertical wall while placing a standing street pole, project cleanly down to ground/floor
                if (rawNormal.y < 0.65f)
                {
                    pos.y = SampleSafeFloorHeight(pos, hitBuilding);
                    snapDetail = requireUnderground ? UiText.T("地下设施表面", "Underground surface") : UiText.T("已自动落回地面（避开竖直墙面）", "Dropped to ground (avoiding a vertical wall)");
                }
                else if (hitBuilding != Entity.Null)
                {
                    snapDetail = UiText.T("已吸附建筑广场 / 站台表面", "Snapped to plaza / platform surface");
                }
                else
                {
                    snapDetail = SnapToRoadEdge ? UiText.T("地面吸附（移近道路可吸附路缘）", "On ground (move near a road to snap to its edge)") : UiText.T("自由地面放置", "Free placement on ground");
                }

                if (SnapToRoadEdge && hitBuilding != Entity.Null)
                {
                    yawRad = SnapYawToBuildingAxis(yawRad, hitBuilding);
                }
            }

            pos.y += PreviewElevationOffset;
            rot = quaternion.RotateY(yawRad);
            return true;
        }

        private void UpdatePlaceInfoBoard(bool leftClicked)
        {
            SignStyleData pendingBoardStyle = m_RenderSystem.PresetManager.LastUsedInfoBoardStyle;
            if (!ComputeInfoBoardPlacement(
                    PlacementBoardSize, PlacementMountType, pendingBoardStyle.ShowFrame != 0,
                    out float3 pos, out quaternion rot, out float3 normal,
                    out Entity attachedBuilding, out MountType actualMount, out string snapDetail))
            {
                m_RenderSystem.SetPreviewState(default);
                return;
            }

            float searchRadius = Mod.InstanceSetting != null ? Mod.InstanceSetting.TransitSearchRadius : 120f;
            float now = UnityEngine.Time.unscaledTime;
            // DB-04: Throttle preview transit scan (every 0.30s or cursor moved > 2.5m) instead of scanning city-wide every frame!
            if (now >= m_NextPreviewTransitScanTime || math.distancesq(pos, m_LastPreviewTransitScanPos) > 6.25f)
            {
                m_NextPreviewTransitScanTime = now + 0.30f;
                m_LastPreviewTransitScanPos = pos;
                m_LastPreviewHasNearbyTransit = m_TransitInfoSystem.FindNearbyStops(
                    pos,
                    attachedBuilding,
                    searchRadius,
                    SupportedTransportMask.All,
                    m_NearbyStopsScratch,
                    out _);
                m_LastPreviewNearbyCount = m_NearbyStopsScratch.Count;
            }

            m_RenderSystem.SetPreviewState(new PlacementPreviewState
            {
                Active = true,
                Mode = SignMode.TransitInfoBoard,
                Size = PlacementBoardSize,
                WallWidthCm = PlacementWallWidthCm,
                Mount = actualMount,
                StreetArmShape = pendingBoardStyle.StreetArmShape,
                PanelShape = pendingBoardStyle.PanelShape,
                ShowFrame = pendingBoardStyle.ShowFrame != 0,
                StandStyle = pendingBoardStyle.StandStyle,
                Position = pos,
                Rotation = rot,
                SurfaceNormal = normal,
                IsValid = m_LastPreviewHasNearbyTransit
            });

            string interiorTag = AllowAnarchyInterior ? UiText.T("[室内穿透] ", "[Pass through] ") : "";
            string wallOcclusionHint = (AllowAnarchyInterior && actualMount == MountType.WallMounted)
                ? UiText.T(" · 若牌面被墙遮挡，请关闭室内穿透", " · If a wall hides the sign, turn off Pass through")
                : "";
            StatusHint = m_LastPreviewHasNearbyTransit
                ? UiText.F("{0}{1}{2} · 附近 {3} 个站台", "{0}{1}{2} · Platforms nearby: {3}", interiorTag, snapDetail, wallOcclusionHint, m_LastPreviewNearbyCount)
                : UiText.F("{0}{1}{2} · 放置后可手动选站", "{0}{1}{2} · You can pick stops after placing", interiorTag, snapDetail, wallOcclusionHint);

            if (leftClicked)
            {
                Entity attachedStation = m_TransitInfoSystem.ResolveStationRoot(attachedBuilding);
                Entity board = SpawnTransitInfoBoard(pos, rot, normal, attachedBuilding, attachedStation, actualMount, searchRadius);
                Mod.log.Info($"Placed TransitInfoBoard entity #{board.Index} at {pos} (size={PlacementBoardSize}, mount={actualMount}, attachedStation={attachedStation.Index}, underground={requireUnderground}, snap={snapDetail})");
                Landed(board, EntityManager.GetComponentData<DynamicSignData>(board), pos, rot);
                StatusHint = PointerHint;
            }
        }

        private void UpdateMoveSelectedSign(bool leftClicked)
        {
            if (SelectedSign == Entity.Null || !EntityManager.Exists(SelectedSign) ||
                !EntityManager.HasComponent<DynamicSignData>(SelectedSign))
            {
                SetMode(DynamicBoardToolMode.SelectAndEdit);
                return;
            }

            var data = EntityManager.GetComponentData<DynamicSignData>(SelectedSign);
            SignStyleData moveStyle = EntityManager.HasComponent<SignStyleData>(SelectedSign)
                ? EntityManager.GetComponentData<SignStyleData>(SelectedSign)
                : SignStyleData.CreateInfoBoardMinimalistDefault();

            if (data.Mode == SignMode.StreetFingerpost)
            {
                if (!ComputeStreetFingerpostPlacement(
                        out float3 pos, out quaternion rot, out MountType actualMount,
                        out Entity snappedRoadEdge, out float snappedCurveT, out string snapDetail))
                {
                    m_RenderSystem.SetPreviewState(default);
                    return;
                }

                m_RenderSystem.SetPreviewState(new PlacementPreviewState
                {
                    Active = true,
                    Mode = SignMode.StreetFingerpost,
                    Size = BoardSize.Medium,
                    Mount = actualMount,
                    StreetArmShape = MovingStreetShape,
                    PanelShape = moveStyle.PanelShape,
                    ShowFrame = moveStyle.ShowFrame != 0,
                    StandStyle = moveStyle.StandStyle,
                    Position = pos,
                    Rotation = rot,
                    IsValid = true
                });

                StatusHint = snapDetail;

                if (leftClicked)
                {
                    data.Mount = actualMount;
                    data.ElevationOffset = PreviewElevationOffset;
                    data.ManualYaw = actualMount == MountType.RoadEdge ? m_RoadRelativeYawDegrees : PreviewYawDegrees;
                    data.RoadEdge = snappedRoadEdge;
                    data.RoadCurvePosition = snappedCurveT;
                    data.SupportExtension = 0f;
                    Landed(SelectedSign, data, pos, rot);
                }
            }
            else
            {
                // The strip changes the proposed housing. Apply it only to this
                // candidate until the map click confirms the move.
                data.Size = PlacementBoardSize;
                data.WallWidthCm = PlacementWallWidthCm;
                data.Mount = PlacementMountType;
                if (!ComputeInfoBoardPlacement(
                        data.Size, data.Mount, moveStyle.ShowFrame != 0,
                        out float3 pos, out quaternion rot, out float3 normal,
                        out Entity attachedBuilding, out MountType actualMount, out string snapDetail))
                {
                    m_RenderSystem.SetPreviewState(default);
                    return;
                }

                m_RenderSystem.SetPreviewState(new PlacementPreviewState
                {
                    Active = true,
                    Mode = SignMode.TransitInfoBoard,
                    Size = data.Size,
                    WallWidthCm = data.WallWidthCm,
                    Mount = actualMount,
                    StreetArmShape = moveStyle.StreetArmShape,
                    PanelShape = moveStyle.PanelShape,
                    ShowFrame = moveStyle.ShowFrame != 0,
                    StandStyle = moveStyle.StandStyle,
                    Position = pos,
                    Rotation = rot,
                    SurfaceNormal = normal,
                    IsValid = true
                });

                string wallInteriorTag = (AllowAnarchyInterior && actualMount == MountType.WallMounted) ? UiText.T("[室内穿透] ", "[Pass through] ") : "";
                string wallOcclusionHint = (AllowAnarchyInterior && actualMount == MountType.WallMounted)
                    ? UiText.T(" · 若牌面被墙遮挡，请关闭室内穿透", " · If a wall hides the sign, turn off Pass through")
                    : "";
                StatusHint = $"{wallInteriorTag}{snapDetail}{wallOcclusionHint}";

                if (leftClicked)
                {
                    data.Mount = actualMount;
                    data.WallWidthCm = data.EffectiveWidth;
                    data.NormalOffset = PreviewNormalOffset;
                    data.ElevationOffset = PreviewElevationOffset;
                    data.ManualYaw = actualMount == MountType.WallMounted ? m_WallRelativeYawDegrees : PreviewYawDegrees;
                    data.SurfaceNormal = normal;
                    data.AttachedBuilding = attachedBuilding;
                    data.SupportExtension = 0f;
                    Landed(SelectedSign, data, pos, rot);
                }
            }
        }

        // Station-owned subnets can be visible in underground view but omitted by the tool raycast.
        // Keep the native collider first. Only on a miss, test the actual buried station track strips.
        private bool TryBuriedStation(out Entity entity, out RaycastHit hit)
        {
            entity = Entity.Null;
            hit = default;
            Camera camera = m_CameraUpdateSystem != null ? m_CameraUpdateSystem.activeCamera : Camera.main;
            if (camera == null || Mouse.current == null || m_TerrainSystem == null) return false;
            Ray ray = camera.ScreenPointToRay(Mouse.current.position.ReadValue());
            float now = UnityEngine.Time.unscaledTime;
            if (now >= m_NextTrackScan)
            {
                m_NextTrackScan = now + 2f;
                m_BuriedTracks.Clear();
                var height = m_TerrainSystem.GetHeightData(waitForPending: false);
                using (var tracks = m_StationTracks.ToEntityArray(Allocator.Temp))
                {
                    foreach (var track in tracks)
                    {
                        Entity root = ResolveRootBuilding(track);
                        if (!EntityManager.HasComponent<Game.Buildings.TransportStation>(root)) continue;
                        var bezier = EntityManager.GetComponentData<Game.Net.Curve>(track).m_Bezier;
                        if (bezier.a.y < TerrainUtils.SampleHeight(ref height, bezier.a) - 1f &&
                            bezier.d.y < TerrainUtils.SampleHeight(ref height, bezier.d) - 1f)
                            m_BuriedTracks.Add(track);
                    }
                }
            }

            float nearest = camera.farClipPlane;
            foreach (Entity track in m_BuriedTracks)
            {
                if (!EntityManager.HasComponent<Game.Net.Curve>(track) || EntityManager.HasComponent<Deleted>(track) ||
                    !EntityManager.HasComponent<Composition>(track)) continue;
                Entity prefab = EntityManager.GetComponentData<Composition>(track).m_Edge;
                if (!EntityManager.HasComponent<NetCompositionData>(prefab)) continue;
                float width = EntityManager.GetComponentData<NetCompositionData>(prefab).m_Width;
                var curve = EntityManager.GetComponentData<Game.Net.Curve>(track).m_Bezier;
                float3 a = curve.a;
                for (int i = 0; i < 8; i++)
                {
                    float3 b = MathUtils.Position(curve, (i + 1) / 8f);
                    if (SignLogicHelpers.TryStationSection(ray.origin, ray.direction, a, b, width * .5f,
                        out float distance, out float t, out float3 point) && distance < nearest)
                    {
                        nearest = distance;
                        entity = track;
                        hit.m_HitEntity = track;
                        hit.m_HitPosition = point;
                        hit.m_HitDirection = math.up();
                        hit.m_CurvePosition = (i + t) / 8f;
                    }
                    a = b;
                }
            }
            return entity != Entity.Null;
        }

        private bool ComputeInfoBoardPlacement(
            BoardSize size,
            MountType requestedMount,
            bool showFrame,
            out float3 pos,
            out quaternion rot,
            out float3 normal,
            out Entity attachedBuilding,
            out MountType actualMount,
            out string snapDetail)
        {
            pos = float3.zero;
            rot = quaternion.identity;
            normal = new float3(0f, 0f, 1f);
            attachedBuilding = Entity.Null;
            m_InfoAligned = false;
            actualMount = size == BoardSize.Totem ? MountType.Freestanding : requestedMount;
            snapDetail = string.Empty;

            if (!GetRaycastResult(out Entity hitEntity, out RaycastHit hit) &&
                !(requireUnderground && TryBuriedStation(out hitEntity, out hit)))
            {
                StatusHint = Problem = requireUnderground
                    ? UiText.T("请指向地下设施表面，或关闭地下视图后向下调整高度", "Point at an underground surface, or leave underground view and lower the height")
                    : UiText.T("请指向能放置标牌的表面", "Point at a surface to place the sign");
                return false;
            }

            pos = hit.m_HitPosition;
            float3 rawNormal = math.lengthsq(hit.m_HitDirection) > 0.0001f
                ? math.normalize(hit.m_HitDirection)
                : new float3(0f, 1f, 0f);

            attachedBuilding = ResolveRootBuilding(hitEntity);
            bool undergroundRail = requireUnderground && hitEntity != Entity.Null &&
                (EntityManager.HasComponent<Game.Net.SubwayTrack>(hitEntity) || EntityManager.HasComponent<Game.Net.TrainTrack>(hitEntity));
            Camera cam = m_CameraUpdateSystem != null ? m_CameraUpdateSystem.activeCamera : Camera.main;

            float3 horizNormal = new float3(rawNormal.x, 0f, rawNormal.z);
            bool hasVerticalWallNormal = math.lengthsq(horizNormal) > 0.08f && math.abs(rawNormal.y) < 0.65f;
            bool hasDownwardCeilingNormal = rawNormal.y < -0.35f;

            // Locked world yaw (does NOT spin when the user orbits the camera!)
            float lockedYawRad = math.radians(PreviewYawDegrees);

            if (actualMount == MountType.Suspended)
            {
                float yawRad = ResolveAlignedGroundYaw(lockedYawRad, hitEntity, hit, attachedBuilding, out bool aligned);
                rot = quaternion.RotateY(yawRad);

                m_InfoAligned = hasDownwardCeilingNormal || aligned;
                if (hasDownwardCeilingNormal)
                {
                    // Directly hang suspension rod flanges flush against the underside of a flat or sloped canopy/ceiling!
                    float ceilingToCenter = MinimalistMeshBuilder.GetSuspendedCeilingOffset(size, showFrame);
                    var layout = MinimalistMeshBuilder.ComputeSuspendedCeilingLayout(size, showFrame, rot, rawNormal);
                    if (layout.IsSloped)
                        ceilingToCenter = layout.CeilingToCenter;
                    pos.y = hit.m_HitPosition.y - ceilingToCenter + PreviewElevationOffset;
                    normal = rawNormal;
                    snapDetail = layout.IsSloped
                        ? (aligned ? UiText.T("吊装·已斜面吸顶并对齐建筑主轴", "Hanging · On sloped ceiling, aligned to building") : UiText.T("吊装·已贴合斜面顶棚", "Hanging · On sloped ceiling"))
                        : (aligned ? UiText.T("吊装·已吸顶并对齐建筑主轴", "Hanging · On ceiling, aligned to building") : UiText.T("吊装·已直接吸附顶棚底面", "Hanging · Snapped under ceiling"));
                }
                else
                {
                    if (rawNormal.y < 0.65f)
                        pos.y = SampleSafeFloorHeight(pos, attachedBuilding);
                    float height = 3.20f * SignLogicHelpers.BoardScale(size);
                    pos.y += height + PreviewElevationOffset;
                    normal = math.mul(rot, new float3(0f, 0f, 1f));
                    snapDetail = UiText.F("吊装·站台上方{0}m", "Hanging · {0} m above platform", height.ToString("0.##")) + (aligned ? UiText.T("(已对齐建筑/道路)", " (aligned to building/road)") : "");
                }

                return true;
            }

            if (actualMount == MountType.WallMounted)
            {
                m_InfoAligned = hasVerticalWallNormal;
                if (hasVerticalWallNormal)
                {
                    horizNormal = math.normalize(horizNormal);
                    if (cam != null && math.dot(horizNormal, (float3)cam.transform.position - pos) < 0f)
                    {
                        horizNormal = -horizNormal;
                    }

                    bool lockedFacade = false;
                    if (SnapToRoadEdge && attachedBuilding != Entity.Null)
                    {
                        horizNormal = SnapNormalToBuildingFacade(horizNormal, attachedBuilding, out lockedFacade);
                    }

                    m_LastStableWallNormal = horizNormal;
                    m_HasStableWallNormal = true;

                    pos = hit.m_HitPosition + horizNormal * PreviewNormalOffset + new float3(0f, PreviewElevationOffset, 0f);
                    rot = math.mul(quaternion.LookRotationSafe(horizNormal, math.up()), quaternion.RotateY(math.radians(m_WallRelativeYawDegrees)));
                    normal = math.mul(rot, new float3(0f, 0f, 1f));
                    snapDetail = AllowAnarchyInterior
                        ? (lockedFacade ? UiText.T("贴墙·室内穿透已对齐墙向", "Wall · Pass through, aligned to wall") : UiText.T("贴墙·室内穿透吸附墙面", "Wall · Pass through, on wall"))
                        : (lockedFacade ? UiText.T("贴墙·已精准锁平建筑外墙", "Wall · Locked flat to facade") : UiText.T("贴墙·已吸附墙面法线", "Wall · Snapped to surface"));
                }
                else
                {
                    // NEVER silently turn WallMounted into Freestanding poles!
                    // Keep WallMounted orientation smooth (aligned to building facade / last stable wall / locked yaw).
                    float3 fallbackDir;
                    if (m_HasStableWallNormal && !undergroundRail)
                    {
                        fallbackDir = m_LastStableWallNormal;
                    }
                    else
                    {
                        float yawRad = ResolveAlignedGroundYaw(lockedYawRad, hitEntity, hit, attachedBuilding, out _);
                        fallbackDir = new float3(math.sin(yawRad), 0f, math.cos(yawRad));
                    }

                    float floorY = rawNormal.y >= 0.65f ? hit.m_HitPosition.y : SampleSafeFloorHeight(pos, attachedBuilding);
                    bool alignedRail = false;
                    if (undergroundRail && SnapToRoadEdge && EntityManager.HasComponent<Game.Net.Curve>(hitEntity) &&
                        EntityManager.HasComponent<Composition>(hitEntity))
                    {
                        var curve = EntityManager.GetComponentData<Game.Net.Curve>(hitEntity).m_Bezier;
                        var prefab = EntityManager.GetComponentData<Composition>(hitEntity).m_Edge;
                        float t = math.saturate(hit.m_CurvePosition);
                        float3 side = math.normalizesafe(math.cross(math.up(), MathUtils.Tangent(curve, t)));
                        if (math.lengthsq(side) > .5f && EntityManager.HasComponent<NetCompositionData>(prefab))
                        {
                            float3 center = MathUtils.Position(curve, t);
                            float halfWidth = EntityManager.GetComponentData<NetCompositionData>(prefab).m_Width * .5f;
                            pos = center + side * (math.dot(pos - center, side) < 0f ? -halfWidth : halfWidth);
                            floorY = center.y;
                            fallbackDir = cam != null && math.dot(side, (float3)cam.transform.position - pos) < 0f ? -side : side;
                            m_InfoAligned = alignedRail = true;
                        }
                    }
                    // Keep oversized boards just above rail level instead of scaling the mounting clearance.
                    float lift = undergroundRail && (size == BoardSize.XL || size == BoardSize.XXL)
                        ? MinimalistMeshBuilder.GetBoardDimensions(size).y * .5f + .30f
                        : 2.15f * SignLogicHelpers.BoardScale(size);
                    pos.y = floorY + lift + PreviewElevationOffset;
                    pos += fallbackDir * PreviewNormalOffset;
                    rot = math.mul(quaternion.LookRotationSafe(fallbackDir, math.up()), quaternion.RotateY(math.radians(m_WallRelativeYawDegrees)));
                    normal = math.mul(rot, new float3(0f, 0f, 1f));
                    snapDetail = alignedRail ? UiText.T("地下轨道·沿侧缘吸附", "Underground track · Snapped to side edge") :
                        undergroundRail ? UiText.T("地下轨道·按轨面高度悬贴", "Underground track · Mounted at rail height") : UiText.T("贴墙·悬贴模式（指向竖直墙面自动贴合）", "Wall mount (point at a vertical wall to attach)");
                }

                return true;
            }

            // Freestanding / Totem ground & platform placement
            actualMount = MountType.Freestanding;
            float standYawRad = ResolveAlignedGroundYaw(lockedYawRad, hitEntity, hit, attachedBuilding, out bool standAligned);

            if (!undergroundRail && SnapToRoadEdge && hitEntity != Entity.Null && EntityManager.Exists(hitEntity) &&
                EntityManager.HasComponent<Game.Net.Curve>(hitEntity))
            {
                // Snap cleanly to sidewalk / road curb edge when hovering a road
                var curve = EntityManager.GetComponentData<Game.Net.Curve>(hitEntity);
                float t = math.clamp(hit.m_CurvePosition, 0f, 1f);
                float3 centerPos = MathUtils.Position(curve.m_Bezier, t);
                float3 tangent = math.normalizesafe(MathUtils.Tangent(curve.m_Bezier, t), new float3(0f, 0f, 1f));
                float3 right = math.normalizesafe(new float3(tangent.z, 0f, -tangent.x), new float3(1f, 0f, 0f));

                float halfWidth = 4.0f;
                if (EntityManager.HasComponent<Composition>(hitEntity))
                {
                    Entity compPrefab = EntityManager.GetComponentData<Composition>(hitEntity).m_Edge;
                    if (EntityManager.Exists(compPrefab) && EntityManager.HasComponent<NetCompositionData>(compPrefab))
                        halfWidth = EntityManager.GetComponentData<NetCompositionData>(compPrefab).m_Width * 0.5f;
                }

                float sideSign = math.dot(hit.m_HitPosition - centerPos, right) >= 0f ? 1f : -1f;
                float curbOffset = math.max(1.2f, halfWidth - 0.65f);
                pos = centerPos + right * (sideSign * curbOffset);
                pos.y = centerPos.y + PreviewElevationOffset;
                // Face across sidewalk (perpendicular to road)
                float3 faceRoad = -right * sideSign;
                standYawRad = math.atan2(faceRoad.x, faceRoad.z);
                m_InfoAligned = true;
                snapDetail = UiText.T("立柱·已吸附道路边缘", "Post · Snapped to road edge");
            }
            else
            {
                if (rawNormal.y < 0.65f)
                {
                    // Grazed a vertical wall -> plant cleanly on the ground/floor below instead of sticking sideways!
                    pos.y = SampleSafeFloorHeight(pos, attachedBuilding);
                    snapDetail = requireUnderground ? UiText.T("立柱·地下设施表面", "Post · Underground surface")
                        : standAligned ? UiText.T("立柱·已落回地面(对齐建筑主轴)", "Post · On ground (aligned to building)") : UiText.T("立柱·已落回地面", "Post · On ground");
                }
                else
                {
                    snapDetail = attachedBuilding != Entity.Null
                        ? (standAligned ? UiText.T("立柱·站台/广场表面(对齐建筑主轴)", "Post · Platform/plaza (aligned to building)") : UiText.T("立柱·站台/广场表面", "Post · Platform/plaza"))
                        : UiText.T("立柱·地面吸附（朝向已锁定）", "Post · On ground (facing locked)");
                }
                pos.y += PreviewElevationOffset;
            }

            m_InfoAligned |= standAligned;
            rot = quaternion.RotateY(standYawRad);
            normal = math.mul(rot, new float3(0f, 0f, 1f));
            return true;
        }

        private float SampleSafeFloorHeight(float3 worldPos, Entity buildingEntity)
        {
            // Terrain height is the surface above the tunnel, not the underground floor.
            if (requireUnderground) return worldPos.y;
            float terrainY = worldPos.y;
            if (m_TerrainSystem != null)
            {
                TerrainHeightData heightData = m_TerrainSystem.GetHeightData(waitForPending: false);
                terrainY = TerrainUtils.SampleHeight(ref heightData, worldPos);
            }

            if (buildingEntity != Entity.Null && EntityManager.Exists(buildingEntity) &&
                EntityManager.HasComponent<Game.Objects.Transform>(buildingEntity))
            {
                float buildingBaseY = EntityManager.GetComponentData<Game.Objects.Transform>(buildingEntity).m_Position.y;
                if (buildingBaseY > terrainY - 0.5f && buildingBaseY < terrainY + 12f)
                    return math.max(terrainY, buildingBaseY);
            }

            return terrainY;
        }

        private float3 SnapNormalToBuildingFacade(float3 horizNormal, Entity buildingEntity, out bool snapped)
        {
            snapped = false;
            if (buildingEntity == Entity.Null || !EntityManager.Exists(buildingEntity) ||
                !EntityManager.HasComponent<Game.Objects.Transform>(buildingEntity))
                return horizNormal;

            quaternion bRot = EntityManager.GetComponentData<Game.Objects.Transform>(buildingEntity).m_Rotation;
            float3 fwd = math.mul(bRot, new float3(0f, 0f, 1f));
            fwd.y = 0f;
            if (math.lengthsq(fwd) < 0.0001f)
                return horizNormal;
            fwd = math.normalize(fwd);
            float3 right = new float3(fwd.z, 0f, -fwd.x);

            // Check 4 orthogonal building facade axes; snap if within 30° (cos 30° ≈ 0.866)
            float bestDot = 0.866f;
            float3 bestAxis = horizNormal;

            float d1 = math.dot(horizNormal, fwd);
            if (d1 > bestDot) { bestDot = d1; bestAxis = fwd; snapped = true; }
            float d2 = math.dot(horizNormal, -fwd);
            if (d2 > bestDot) { bestDot = d2; bestAxis = -fwd; snapped = true; }
            float d3 = math.dot(horizNormal, right);
            if (d3 > bestDot) { bestDot = d3; bestAxis = right; snapped = true; }
            float d4 = math.dot(horizNormal, -right);
            if (d4 > bestDot) { bestDot = d4; bestAxis = -right; snapped = true; }

            return bestAxis;
        }

        private float ResolveAlignedGroundYaw(float lockedYawRad, Entity hitEntity, RaycastHit hit, Entity buildingEntity, out bool aligned)
        {
            aligned = false;
            if (!SnapToRoadEdge)
                return lockedYawRad;

            if (hitEntity != Entity.Null && EntityManager.Exists(hitEntity) &&
                EntityManager.HasComponent<Game.Net.Curve>(hitEntity))
            {
                var curve = EntityManager.GetComponentData<Game.Net.Curve>(hitEntity);
                float t = math.clamp(hit.m_CurvePosition, 0f, 1f);
                float3 tangent = math.normalizesafe(MathUtils.Tangent(curve.m_Bezier, t), new float3(0f, 0f, 1f));
                float roadYaw = math.atan2(tangent.x, tangent.z);
                aligned = true;
                return SnapYawToNearestQuarterTurn(lockedYawRad, roadYaw);
            }

            if (buildingEntity != Entity.Null)
            {
                aligned = true;
                return SnapYawToBuildingAxis(lockedYawRad, buildingEntity);
            }

            return lockedYawRad;
        }

        private float SnapYawToBuildingAxis(float desiredYawRad, Entity buildingEntity)
        {
            if (buildingEntity == Entity.Null || !EntityManager.Exists(buildingEntity) ||
                !EntityManager.HasComponent<Game.Objects.Transform>(buildingEntity))
                return desiredYawRad;

            quaternion bRot = EntityManager.GetComponentData<Game.Objects.Transform>(buildingEntity).m_Rotation;
            float3 fwd = math.mul(bRot, new float3(0f, 0f, 1f));
            fwd.y = 0f;
            if (math.lengthsq(fwd) < 0.0001f)
                return desiredYawRad;
            fwd = math.normalize(fwd);
            float baseYaw = math.atan2(fwd.x, fwd.z);
            return SnapYawToNearestQuarterTurn(desiredYawRad, baseYaw);
        }

        private static float SnapYawToNearestQuarterTurn(float desiredYawRad, float axisYawRad)
        {
            float rel = desiredYawRad - axisYawRad;
            float snappedRel = Mathf.Round(rel / (Mathf.PI * 0.5f)) * (Mathf.PI * 0.5f);
            return axisYawRad + snappedRel;
        }

        private Entity m_RejectedTarget;
        private string m_RejectReason;
        private string m_TargetHint;
        // Only a valid hit this frame may replace the default step hint. Keep
        // click errors visible and unrelated status messages off the pointer.
        internal string PointerHint => Flow.Step == 3 && Problem.Length == 0 && m_TargetHint != null
            ? m_TargetHint : Flow.Hint(PlacingKind == SignMode.TransitInfoBoard, Problem);

        // A duplicate or full list is reported only after a click. Keep it readable
        // while hovering that target and clear it as soon as the cursor leaves.
        private void HoverTarget(Entity target)
        {
            if (target != Entity.Null && target == m_RejectedTarget) Problem = m_RejectReason;
            else m_RejectedTarget = Entity.Null;
        }

        private void TargetResult(Entity target, bool added, string reason)
        {
            m_RejectedTarget = added ? Entity.Null : target;
            m_RejectReason = Problem = added ? "" : reason ?? "";
            StatusHint = PointerHint;
            OnStateChanged?.Invoke();
        }

        private void UpdatePickTargetBuilding(bool leftClicked)
        {
            m_RenderSystem.SetPreviewState(default);

            if (SelectedSign == Entity.Null || !EntityManager.Exists(SelectedSign))
            {
                SetMode(DynamicBoardToolMode.SelectAndEdit);
                return;
            }

            if (!GetRaycastResult(out Entity hitEntity, out _))
            {
                HoverTarget(Entity.Null);
                StatusHint = "";
                return;
            }

            Entity building = ResolveRootBuilding(hitEntity);
            if (building == Entity.Null)
            {
                HoverTarget(Entity.Null);
                StatusHint = Problem = UiText.T("请指向 1 km 内的建筑物", "Point at a building within 1 km");
                return;
            }

            var signPos = EntityManager.GetComponentData<Game.Objects.Transform>(SelectedSign).m_Position;
            var bldgPos = EntityManager.GetComponentData<Game.Objects.Transform>(building).m_Position;
            float dist = math.distance(signPos.xz, bldgPos.xz);
            string bldgName = m_StreetSignSystem.ResolveBuildingDisplayName(building);
            bool withinRange = SignLogicHelpers.IsStreetTargetInRange(dist);
            string straightLabel = SignLogicHelpers.FormatDistance(dist, streetLimit: true);

            // DB-13: Visual preview beacon over hovered building (cyan if <=1km, red/amber warning if >1km)
            m_RenderSystem.SetPreviewState(new PlacementPreviewState
            {
                Active = true,
                Mode = SignMode.StreetFingerpost,
                Size = BoardSize.Small,
                Mount = MountType.Freestanding,
                StreetArmShape = StreetArmShape.ArrowTip,
                PanelShape = PanelShape.Rectangle,
                ShowFrame = true,
                StandStyle = StandStyle.Lightbox,
                Position = bldgPos + new float3(0f, 1.5f, 0f),
                Rotation = quaternion.identity,
                IsValid = withinRange
            });

            if (!withinRange)
            {
                HoverTarget(Entity.Null);
                StatusHint = Problem = UiText.F("[{0}] 直线距离 {1}，超出 1km 上限", "[{0}] is {1} away, over the 1 km limit", bldgName, straightLabel);
                return;
            }

            m_TargetHint = Flow.Hint(false, Problem, bldgName, straightLabel);
            HoverTarget(building);
            StatusHint = PointerHint;
            if (leftClicked)
            {
                bool added = m_StreetSignSystem.TryAddTargetBuilding(SelectedSign, building, out string error);
                TargetResult(building, added, error);
            }
        }

        private void UpdatePickTransitTarget(bool leftClicked)
        {
            m_RenderSystem.SetPreviewState(default);

            if (SelectedSign == Entity.Null || !EntityManager.Exists(SelectedSign))
            {
                SetMode(DynamicBoardToolMode.SelectAndEdit);
                return;
            }

            if (!GetRaycastResult(out Entity hitEntity, out _))
            {
                HoverTarget(Entity.Null);
                StatusHint = "";
                return;
            }

            SupportedTransportMask mask = EntityManager.HasComponent<InfoBoardBinding>(SelectedSign)
                ? EntityManager.GetComponentData<InfoBoardBinding>(SelectedSign).TransportMask
                : SupportedTransportMask.All;

            if (!m_TransitInfoSystem.TryResolvePickableTransitEntity(
                    hitEntity, mask, out Entity target, out string displayName, out string kindLabel, out int routeCount))
            {
                HoverTarget(Entity.Null);
                StatusHint = Problem = UiText.T("此处没有匹配的站点，请检查交通类型。", "No matching stop here. Check transport types.");
                return;
            }

            m_TargetHint = Flow.Hint(true, Problem, displayName, kindLabel, routeCount);
            HoverTarget(target);
            StatusHint = PointerHint;
            if (leftClicked)
            {
                bool added = m_TransitInfoSystem.TryAddManualTransitTarget(SelectedSign, target, out string error);
                TargetResult(target, added, error);
            }
        }

        private void UpdateSelectAndEdit(bool leftClicked, bool worldInputAllowed)
        {
            m_RenderSystem.SetPreviewState(default);

            Entity hovered = RaycastPlacedSign(worldInputAllowed);
            m_RenderSystem.SetHighlightedEntity(hovered != Entity.Null ? hovered : SelectedSign);

            if (leftClicked && hovered != Entity.Null)
            {
                ChooseSign(hovered);
                StatusHint = UiText.T("已选中标牌，可在面板自定义字体、颜色、PNG背景及内容", "Sign selected. Customize fonts, colors, PNG background and content in the panel");
            }
        }

        private struct EditMarker
        {
            public float3 Center;
            public float Diameter;
            public void Draw(OverlayRenderSystem.Buffer buffer, bool focus)
            {
                if (Diameter <= 0f) return;
                float size = focus ? Diameter * 1.25f : Diameter;
                buffer.DrawCircle(new UnityEngine.Color(.015f, .045f, .10f, .94f), Center, size);
                buffer.DrawCircle(focus ? new UnityEngine.Color(1f, .34f, .035f) : new UnityEngine.Color(.02f, .68f, 1f), Center, size * .76f);
            }
        }

        private Entity RaycastPlacedSign(bool worldInputAllowed)
        {
            Camera cam = m_CameraUpdateSystem != null ? m_CameraUpdateSystem.activeCamera : Camera.main;
            if (cam == null || m_AllSignsQuery.IsEmptyIgnoreFilter)
                return Entity.Null;

            bool pick = worldInputAllowed && Mouse.current != null;
            Vector2 mousePos = pick ? Mouse.current.position.ReadValue() : Vector2.zero;
            Ray ray = pick ? cam.ScreenPointToRay(mousePos) : default;
            Rect viewport = cam.pixelRect;
            float radius = Mathf.Clamp(viewport.height / 140f, 7f, 13f);
            float projectionHeight = Mathf.Abs(cam.projectionMatrix.m11) * viewport.height;
            bool orthographic = cam.orthographic;
            float near = cam.nearClipPlane, far = cam.farClipPlane;
            Entity markerHit = Entity.Null;
            float bestPixelsSq = float.MaxValue, bestDepth = float.MaxValue;
            EditMarker selected = default, hovered = default, direct = default;
            // Draw only while editing, using the existing picking traversal.
            // Markers are independent of screen texture culling and bake priority.
            var buffer = m_EditOverlay.GetBuffer(out var deps);
            deps.Complete();

            Entity bestEntity = Entity.Null;
            float bestDist = float.MaxValue;

            using (var entities = m_AllSignsQuery.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < entities.Length; i++)
                {
                    Entity e = entities[i];
                    var data = EntityManager.GetComponentData<DynamicSignData>(e);
                    var tf = EntityManager.GetComponentData<Game.Objects.Transform>(e);

                    Bounds localBounds;
                    if (data.Mode == SignMode.StreetFingerpost)
                    {
                        localBounds = new Bounds(new Vector3(0f, 1.8f, 0f), new Vector3(1.8f, 3.6f, 1.8f));
                    }
                    else
                    {
                        SignStyleData st = EntityManager.HasComponent<SignStyleData>(e)
                            ? EntityManager.GetComponentData<SignStyleData>(e)
                            : SignStyleData.CreateInfoBoardMinimalistDefault();
                        BoardMeshSet set = m_RenderSystem.GetOrCreateBoardMeshes(
                            data.Size, data.Mount, st.PanelShape, st.ShowFrame != 0, st.StandStyle);
                        var faceScale = MinimalistMeshBuilder.FaceScale(data.Size, data.EffectiveWidth);
                        localBounds = new Bounds(Vector3.Scale(set.BoundsCenter, faceScale),
                            Vector3.Scale(set.BoundsSize, faceScale) + new Vector3(0.25f, 0.25f, 0.35f));
                    }

                    float3 center = tf.m_Position + math.rotate(tf.m_Rotation, (float3)localBounds.center);
                    Vector3 screen = cam.WorldToScreenPoint((Vector3)center);
                    EditMarker marker = default;
                    if (screen.z >= near && screen.z <= far && viewport.Contains((Vector2)screen))
                    {
                        marker.Center = center;
                        marker.Diameter = SignLogicHelpers.EditMarkerDiameter(radius, screen.z, projectionHeight, orthographic);
                        if (e == SelectedSign) selected = marker;
                        else marker.Draw(buffer, false);
                        float pixelsSq = ((Vector2)screen - mousePos).sqrMagnitude;
                        if (pick && SignLogicHelpers.PreferEditMarker(pixelsSq, screen.z, radius, bestPixelsSq, bestDepth))
                        {
                            bestPixelsSq = pixelsSq;
                            bestDepth = screen.z;
                            markerHit = e;
                            hovered = marker;
                        }
                    }
                    if (!pick || markerHit != Entity.Null) continue;
                    Matrix4x4 inv = Matrix4x4.TRS(tf.m_Position, tf.m_Rotation, Vector3.one).inverse;
                    Ray localRay = new Ray(inv.MultiplyPoint3x4(ray.origin), inv.MultiplyVector(ray.direction));

                    if (localBounds.IntersectRay(localRay, out float hitDist) && hitDist >= 0f && hitDist < bestDist)
                    {
                        bestDist = hitDist;
                        bestEntity = e;
                        direct = marker;
                    }
                }
            }

            selected.Draw(buffer, true);
            if (markerHit != Entity.Null && markerHit != SelectedSign) hovered.Draw(buffer, true);
            else if (markerHit == Entity.Null && bestEntity != SelectedSign) direct.Draw(buffer, true);
            m_EditOverlay.AddBufferWriter(default);
            return markerHit != Entity.Null ? markerHit : bestEntity;
        }

        private Entity SpawnStreetFingerpost(float3 pos, quaternion rot, MountType mount, Entity roadEdge, float curvePos)
        {
            Entity entity = EntityManager.CreateEntity();

            var data = DynamicSignData.CreateStreetDefault();
            data.Mount = mount;
            data.ElevationOffset = PreviewElevationOffset;
            data.ManualYaw = mount == MountType.RoadEdge ? m_RoadRelativeYawDegrees : PreviewYawDegrees;
            data.RoadEdge = roadEdge;
            data.RoadCurvePosition = curvePos;

            EntityManager.AddComponentData(entity, new Game.Objects.Transform
            {
                m_Position = pos,
                m_Rotation = rot
            });
            EntityManager.AddComponentData(entity, data);
            EntityManager.AddComponentData(entity, m_RenderSystem.PresetManager.LastUsedStreetStyle);
            EntityManager.AddBuffer<StreetSignTarget>(entity);
            EntityManager.AddComponent<SignDirtyTag>(entity);

            return entity;
        }

        private Entity SpawnTransitInfoBoard(
            float3 pos,
            quaternion rot,
            float3 normal,
            Entity attachedBuilding,
            Entity attachedStation,
            MountType mount,
            float searchRadius)
        {
            Entity entity = EntityManager.CreateEntity();

            MountType normalizedMount = SignLogicHelpers.NormalizeMountForSize(PlacementBoardSize, mount);
            var data = DynamicSignData.CreateInfoBoardDefault(PlacementBoardSize, normalizedMount);
            data.WallWidthCm = DynamicSignData.ValidWidth(data.Mode, data.Size, normalizedMount, PlacementWallWidthCm);
            data.NormalOffset = PreviewNormalOffset;
            data.ElevationOffset = PreviewElevationOffset;
            data.ManualYaw = normalizedMount == MountType.WallMounted ? m_WallRelativeYawDegrees : PreviewYawDegrees;
            data.SurfaceNormal = normal;
            data.AttachedBuilding = attachedBuilding;

            var binding = InfoBoardBinding.CreateDefault();
            binding.StationEntity = Entity.Null; // DB-06: Decoupled from manual filter buffer; auto uses AttachedBuilding
            binding.DisplayAllStops = 0; // Manual selection mode by default!
            binding.SearchRadius = searchRadius;

            EntityManager.AddComponentData(entity, new Game.Objects.Transform
            {
                m_Position = pos,
                m_Rotation = rot
            });
            EntityManager.AddComponentData(entity, data);
            EntityManager.AddComponentData(entity, m_RenderSystem.PresetManager.LastUsedInfoBoardStyle);
            EntityManager.AddComponentData(entity, binding);
            var stopFilterBuf = EntityManager.AddBuffer<InfoBoardStopFilter>(entity);
            if (attachedStation != Entity.Null)
            {
                stopFilterBuf.Add(new InfoBoardStopFilter { StopEntity = attachedStation });
            }
            EntityManager.AddBuffer<InfoBoardRouteOverride>(entity);
            EntityManager.AddComponent<SignDirtyTag>(entity);

            m_TransitInfoSystem.ForceRefreshBoard(entity);
            return entity;
        }

        private Entity ResolveRootBuilding(Entity entity)
        {
            Entity cur = entity;
            int guard = 0;
            while (cur != Entity.Null && EntityManager.Exists(cur) && guard++ < 8)
            {
                if (EntityManager.HasComponent<Building>(cur))
                    return cur;

                if (EntityManager.HasComponent<Owner>(cur))
                    cur = EntityManager.GetComponentData<Owner>(cur).m_Owner;
                else
                    break;
            }
            return Entity.Null;
        }

        /// <summary>Drops the current hint so it is rebuilt in the new panel language.</summary>
        public void ResetStatusHint() => StatusHint = GetDefaultHintForMode(ActiveMode);

        private string GetDefaultHintForMode(DynamicBoardToolMode mode)
        {
            switch (mode)
            {
                case DynamicBoardToolMode.PlaceStreetFingerpost:
                    return UiText.T("将鼠标移至道路边缘即可吸附", "Move the cursor to a road edge to snap");
                case DynamicBoardToolMode.PlaceInfoBoard:
                    return UiText.T("靠近公交/电车/火车站立牌或贴墙放置 · 开启室内穿透可深入建筑内部", "Place near a bus, tram or train stop or on a wall · Turn on Pass through to place indoors");
                case DynamicBoardToolMode.PickTargetBuilding:
                    return UiText.T("左键点击 1km 内的目标建筑添加到街牌（右键返回）", "Click a building within 1 km to add it to the street sign (right-click to go back)");
                case DynamicBoardToolMode.PickTransitTarget:
                    return UiText.T("左键点击要绑定的公交站、电车站、火车站或地铁站（右键返回）", "Click the bus, tram, train or metro stop to link (right-click to go back)");
                case DynamicBoardToolMode.MoveSelectedSign:
                    return Flow.Hint(PlacingKind == SignMode.TransitInfoBoard, "");
                default:
                    return ""; // the panel shows its own idle text
            }
        }
    }
}
