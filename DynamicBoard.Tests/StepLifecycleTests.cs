using System;
using System.Collections.Generic;
using DynamicBoard.Components;
using DynamicBoard.Core;
using DynamicBoard.Rendering;
using Unity.Entities;
using Unity.Mathematics;
using Transform = Game.Objects.Transform;

// The test host links the real BoardSteps and SignCheckpoint partials. Supply
// just the Game/Unity services those partials call, with one sign in memory.
namespace Game.Objects
{
    internal struct Transform { public float3 m_Position; public quaternion m_Rotation; }
}

namespace DynamicBoard.Systems
{
    internal enum DynamicBoardToolMode
    {
        SelectAndEdit, PlaceStreetFingerpost, PlaceInfoBoard, PickTargetBuilding,
        PickTransitTarget, MoveSelectedSign, FinePosition
    }

    public partial class DynamicBoardToolSystem
    {
        private sealed class ComponentsInMemory
        {
            private readonly Dictionary<Type, object> values = new Dictionary<Type, object>();
            public int PoseWrites;
            public void SetComponentData<T>(Entity e, T value)
            {
                if (e != sign) throw new Exception("wrong sign");
                if (typeof(T) == typeof(Transform)) PoseWrites++;
                values[typeof(T)] = value;
            }
            public T GetComponentData<T>(Entity e) => e == sign ? (T)values[typeof(T)] : throw new Exception("wrong sign");
            public bool HasComponent<T>(Entity e) => values.ContainsKey(typeof(T));
            public void AddComponent<T>(Entity e) => SetComponentData(e, default(T));
            public bool HasBuffer<T>(Entity e) => HasComponent<Buffer<T>>(e);
            public Buffer<T> AddBuffer<T>(Entity e)
            {
                var b = new Buffer<T>();
                SetComponentData(e, b);
                return b;
            }
            public Buffer<T> GetBuffer<T>(Entity e, bool readOnly = false) => GetComponentData<Buffer<T>>(e);
        }

        private sealed class Buffer<T> : List<T> { public int Length => Count; }
        private sealed class Services
        {
            public DynamicBoardToolSystem activeTool;
            public readonly SignPresetManager PresetManager = new SignPresetManager();
            public void SetSelectedSign(Entity e) { }
            public void SetSelectedBoard(Entity e) { }
            public void ForceRefreshSign(Entity e) { }
            public void ForceRefreshBoard(Entity e, bool refreshCandidatesNow) { }
        }

        private static class UnityEngine { internal static class Time { internal static int frameCount; } }
        private static readonly Entity sign = new Entity { Index = 3, Version = 7 };
        private readonly ComponentsInMemory EntityManager = new ComponentsInMemory();
        private readonly Services m_ToolSystem = new Services(), m_RenderSystem = new Services(),
            m_StreetSignSystem = new Services(), m_TransitInfoSystem = new Services();
        private DynamicBoardToolMode ActiveMode;
        private Entity SelectedSign, m_DraftEntity, m_RejectedTarget;
        private DynamicSignData m_DraftData;
        private float3 m_Anchor, m_Delta, m_LastStableWallNormal;
        private quaternion m_DraftRotation;
        private float Extension => m_DraftData.SupportExtension + (HoldSupport ? m_Delta.y : 0);
        private float m_YawDelta, PreviewNormalOffset, PreviewElevationOffset, PreviewYawDegrees,
            m_InitialWorldYaw, m_WallRelativeYawDegrees, m_RoadRelativeYawDegrees;
        private int m_DragAxis = -1, m_PendingPageDir;
        private bool HoldSupport, m_PressPending, m_ReleasePending, m_PendingPageShift, m_WorldYawInitialized,
            m_HasStableWallNormal, IsUiTextInputFocused, requireUnderground, SnapToRoadEdge, AllowAnarchyInterior;
        private BoardSize PlacementBoardSize;
        private int PlacementWallWidthCm;
        private MountType PlacementMountType;
        private string StatusHint;
        private Action OnStateChanged = () => { };
        private bool IsWorldInputAllowed() => !EditorBlocked && !IsUiTextInputFocused;
        private bool IsTextInputActive() => IsUiTextInputFocused;
        private bool ValidSign(Entity e) => e == sign;
        private void SetUnderground(bool value) => requireUnderground = value;
        private void StartMoveSelectedSign()
        {
            PlacementBoardSize = Data.Size;
            PlacementWallWidthCm = Data.EffectiveWidth;
            PlacementMountType = Data.Mount;
            SetMode(DynamicBoardToolMode.MoveSelectedSign);
        }
        private void ClearSelectionInternal() => SelectedSign = Entity.Null;
        private void SelectSign(Entity e) => SelectedSign = e;
        private void SetMode(DynamicBoardToolMode mode)
        {
            if (mode != DynamicBoardToolMode.FinePosition) m_DraftEntity = Entity.Null;
            ActiveMode = mode;
        }
        private void DeactivateTool()
        {
            PauseSession();
            m_ToolSystem.activeTool = null;
            SetMode(DynamicBoardToolMode.SelectAndEdit);
        }
        private void BeginPositionDraft(DynamicSignData data, float3 pos, quaternion rot)
        {
            m_DraftEntity = SelectedSign;
            m_DraftData = data;
            m_Anchor = pos;
            m_DraftRotation = rot;
            m_Delta = default; m_YawDelta = 0;
            HoldSupport = data.Mount != MountType.WallMounted;
            SetMode(DynamicBoardToolMode.FinePosition);
        }
        private void SetDraftValue(int axis, float value, bool increment)
        {
            if (axis == 3) m_YawDelta = value;
            else m_Delta[axis] = value;
        }
        private DynamicSignData Data => EntityManager.GetComponentData<DynamicSignData>(sign);
        private SignStyleData Style => EntityManager.GetComponentData<SignStyleData>(sign);
        private float X => EntityManager.GetComponentData<Transform>(sign).m_Position.x;
        private void Right() { UnityEngine.Time.frameCount++; StepBack(); }
        private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
        private static DynamicBoardToolSystem Start(bool edit = false, bool street = false)
        {
            var t = new DynamicBoardToolSystem();
            t.ResetSession(); t.OpenBoards();
            var data = street ? DynamicSignData.CreateStreetDefault() : DynamicSignData.CreateInfoBoardDefault();
            t.EntityManager.SetComponentData(sign, data);
            t.EntityManager.SetComponentData(sign, street ? SignStyleData.CreateStreetMinimalistDefault() : SignStyleData.CreateInfoBoardMinimalistDefault());
            t.EntityManager.SetComponentData(sign, new Transform { m_Rotation = quaternion.identity });
            t.EntityManager.PoseWrites = 0;
            t.EntityManager.SetComponentData(sign, InfoBoardBinding.CreateDefault());
            t.EntityManager.AddBuffer<StreetSignTarget>(sign);
            t.EntityManager.AddBuffer<InfoBoardStopFilter>(sign);
            t.EntityManager.AddBuffer<InfoBoardRouteOverride>(sign);
            if (edit)
            {
                t.PickExisting(true);
                Check(t.Flow.Step == 2 && t.ActiveMode == DynamicBoardToolMode.SelectAndEdit, "edit must wait on step 2");
                t.ChooseSign(sign);
            }
            else
            {
                t.ChooseKind(street ? 1 : 2);
                Check(t.Flow.Step == 2, "type must skip the preset page");
                t.m_InfoAligned = true;
                t.Landed(sign, data, default, quaternion.identity);
            }
            return t;
        }

        internal static void TestHousing()
        {
            var t = Start();
            Check(t.ActiveMode == DynamicBoardToolMode.PickTransitTarget, "landing opens station picking");
            var d = t.Data; d.Size = BoardSize.XXL; d.Mount = MountType.Suspended;
            var s = t.Style; s.ClockOptions = 27;
            t.EntityManager.SetComponentData(sign, d); t.EntityManager.SetComponentData(sign, s);
            t.DeactivateTool(); t.OpenBoards();
            Check(t.Flow.Step == 3 && t.CanUndo && t.Style.ClockOptions == 27, "style survives suspension");
            t.NextStep();
            Check(t.ActiveMode == DynamicBoardToolMode.FinePosition && t.Snapped &&
                t.m_DraftData.Size == d.Size && t.m_DraftData.Mount == d.Mount && !t.CanUndo,
                "use latest housing, independent undo and actual snap, even without a building");
            t.NextStep();
            Check(t.Flow.Menu && t.Data.Size == d.Size && t.Data.Mount == d.Mount && t.Style.ClockOptions == 27 &&
                t.EntityManager.PoseWrites == 0, "no changes to pose on a plain finish");
        }

        internal static void TestResume()
        {
            var t = Start();
            t.EditorBlocked = true;
            t.Right(); t.NextStep(); t.GoStep(2);
            Check(t.Flow.Step == 3 && t.EntityManager.PoseWrites == 0, "help must block native navigation");
            t.EditorBlocked = false;
            t.IsUiTextInputFocused = true; t.Right(); t.IsUiTextInputFocused = false;
            Check(t.Flow.Step == 3, "an input gets the first right-click");
            t.NextStep(); t.SetDraftValue(0, 7, false);
            int visit = t.Revision;
            for (int i = 0; i < 2; i++)
            {
                t.DeactivateTool(); t.OpenBoards();
                Check(t.Flow.Step == 4 && t.Revision == visit && t.CanUndo && t.Snapped &&
                    t.m_Delta.x == 7 && t.X == 0 && t.EntityManager.PoseWrites == 0, "suspension must only pause the draft");
            }
            t.Right();
            Check(t.Flow.Step == 3 && t.X == 7 && !t.CanUndo && t.EntityManager.PoseWrites == 1, "back keeps adjustment exactly once");
            var style = t.Style; style.ClockOptions = 13;
            t.EntityManager.SetComponentData(sign, style);
            t.UndoStep();
            Check(t.Style.ClockOptions != 13 && t.EntityManager.PoseWrites == 1 && t.X == 7, "undo style does not rewrite position");
            t.DeactivateTool(); t.OpenBoards(); t.NextStep();
            Check(t.m_Anchor.x + t.m_Delta.x == 7 && !t.CanUndo, "revisit with the adjusted anchor");
            t.NextStep(); t.NextStep();
            Check(t.Flow.Menu && t.X == 7 && t.EntityManager.PoseWrites == 1, "no second write on finish");
        }

        internal static void TestUndo()
        {
            var t = Start(street:true);
            Check(t.ActiveMode == DynamicBoardToolMode.PickTargetBuilding, "street target picking");
            var arms = t.EntityManager.GetBuffer<StreetSignTarget>(sign);
            arms.Add(new StreetSignTarget { TargetEntity = new Entity { Index = 12 } });
            Check(t.CanUndo, "third step tracks map targets");
            t.UndoStep();
            Check(arms.Count == 0 && !t.CanUndo, "undo target only");
            arms.Add(new StreetSignTarget { TargetEntity = new Entity { Index = 15 } });
            t.NextStep(); t.SetDraftValue(0, 2, false);
            t.m_Entry.Fine.BeginDrag(t.Pose); t.m_DragAxis = 0; t.SetDraftValue(0, 8, false);
            t.Right();
            Check(t.Flow.Step == 4 && !t.Dragging && t.m_Delta.x == 2 && t.CanUndo &&
                !t.m_PressPending && !t.m_ReleasePending, "cancel only current drag");
            t.UndoStep();
            Check(!t.CanUndo && t.m_Delta.x == 0 && arms.Count == 1, "undo position, retain earlier map targets");
            t.Right(); t.Right(); t.PreviewElevationOffset = 5;
            Check(t.Flow.Step == 2 && t.CanUndo && t.m_PendingPageDir == 0 && !t.m_PendingPageShift, "move has a separate baseline");
            t.UndoStep();
            Check(t.PreviewElevationOffset == 0 && !t.CanUndo, "undo placement");
        }

        internal static void TestEdit()
        {
            var t = Start(edit:true);
            Check(t.Flow.Step == 3 && t.Flow.Editing && t.ActiveMode == DynamicBoardToolMode.PickTransitTarget, "edit opens content");
            t.GoStep(2); t.PlacementBoardSize = BoardSize.XL;
            Check(t.CanUndo, "moving size is in step 2 undo");
            t.Right();
            Check(t.Flow.Step == 3 && t.Data.Size == BoardSize.Medium && t.EntityManager.PoseWrites == 0, "cancel without a write");
            t.GoStep(2); t.m_InfoAligned = true;
            var moved = t.Data; moved.Size = BoardSize.XL;
            t.Landed(sign, moved, new float3(9, 0, 0), quaternion.identity);
            Check(t.Flow.Step == 3 && t.Flow.Editing && t.X == 9 && t.Data.Size == BoardSize.XL &&
                t.EntityManager.PoseWrites == 1, "a real move lands before editing");
            t.GoStep(4); t.SetDraftValue(0, -3, false); t.Right();
            Check(t.Flow.Step == 3 && t.X == 6 && t.EntityManager.PoseWrites == 2, "back from detail retains old sign adjustment");
            t.NextStep();
            Check(t.Flow.Menu && t.EntityManager.PoseWrites == 2, "finish from 3 does not recommit");
            t.PickExisting(true); t.ChooseSign(sign); t.Right();
            Check(t.Flow.PickingExisting && t.Flow.Step == 2 && t.SelectedSign == Entity.Null, "right reselects from step 3");
            t.ChooseSign(sign); t.GoStep(4); t.SetDraftValue(0, 1, false); t.NextStep();
            Check(t.Flow.Menu && t.X == 7 && t.EntityManager.PoseWrites == 3, "direct finish from 4");

            t = Start(edit:true, street:true);
            t.GoStep(2);
            StreetArmShape shape = t.Style.StreetArmShape;
            t.MovingStreetShape = StreetArmShape.RoundedTip;
            Check(t.CanUndo && t.Style.StreetArmShape == shape, "move only changes preview shape");
            t.UndoStep();
            Check(!t.CanUndo && t.MovingStreetShape == shape, "shape undo in strip");
            t.MovingStreetShape = StreetArmShape.RoundedTip;
            t.Right();
            Check(t.Style.StreetArmShape == shape && t.EntityManager.PoseWrites == 0, "cancel discards a move preview");
            t.GoStep(2);
            t.MovingStreetShape = StreetArmShape.RoundedTip;
            t.Landed(sign, t.Data, new float3(3, 0, 0), quaternion.identity);
            Check(t.Style.StreetArmShape == StreetArmShape.RoundedTip && t.X == 3 && !t.CanUndo, "landing keeps shape");
        }

        internal static void TestRepeat()
        {
            var t = Start();
            t.Flow.Again = true; t.Right();
            Check(t.Flow.Step == 2 && t.Flow.Placed && !t.Flow.Editing, "same new sign moves");
            var moved = t.Data; moved.Size = BoardSize.Large; moved.Mount = MountType.Suspended;
            t.m_InfoAligned = false;
            t.Landed(sign, moved, new float3(4, 0, 0), quaternion.identity);
            var s = t.Style; s.ClockOptions = 23;
            t.EntityManager.SetComponentData(sign, s);
            t.NextStep();
            Check(!t.Snapped && t.m_Anchor.x == 4, "second landing can be unsnapped");
            t.NextStep();
            Check(t.Flow.Step == 2 && !t.Flow.Placed && t.PlacementBoardSize == moved.Size &&
                t.PlacementMountType == moved.Mount && t.PendingStyle.ClockOptions == 23, "repeat carries all placement settings");
            t.PlacementBoardSize = BoardSize.Small; t.PlacementMountType = MountType.Freestanding;
            Check(t.CanUndo, "strip changes are undoable");
            t.UndoStep();
            Check(!t.CanUndo && t.PlacementBoardSize == moved.Size && t.PlacementMountType == moved.Mount, "restore strip");
        }
    }
}
