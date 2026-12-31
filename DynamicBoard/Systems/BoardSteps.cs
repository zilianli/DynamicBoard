using DynamicBoard.Components;
using DynamicBoard.Core;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace DynamicBoard.Systems
{
    public partial class DynamicBoardToolSystem
    {
        public BoardFlow Flow { get; } = new BoardFlow();
        public SignMode PlacingKind { get; private set; }
        public string Problem { get; private set; } = "";
        internal bool Gone { get; private set; }
        internal bool LeftInPlace { get; private set; }
        internal bool EditorBlocked { get; set; }
        internal bool PanelHover { get; set; }
        internal bool Dragging => m_DragAxis >= 0;
        internal bool ShowHint => BoardActive && IsWorldInputAllowed();
        internal bool BoardActive => m_ToolSystem != null && m_ToolSystem.activeTool == this;
        internal bool ChangingStep { get; private set; }
        internal int Session { get; private set; } = ++s_Session;
        internal int Revision { get; private set; } = 1;
        private static int s_Session;
        private int m_LastBack = -1;
        private bool m_RestoreUnderground, m_Suspended;
        internal int BackRequest { get; private set; }
        private BoardPose? m_PausedDraft;
        internal StreetArmShape MovingStreetShape { get; set; }

        private BoardPose Pose => new BoardPose { Delta = m_Delta, Yaw = m_YawDelta, Hold = HoldSupport };

        private void RestorePose(BoardPose pose)
        {
            m_Delta = pose.Delta;
            HoldSupport = pose.Hold;
            // Recompute rotation, support limits and the preview in the original reference frame.
            SetDraftValue(3, pose.Yaw, false);
        }

        internal void ResetDraftPosition()
        {
            if (ActiveMode != DynamicBoardToolMode.FinePosition || Dragging ||
                !ValidSign(m_DraftEntity) || SelectedSign != m_DraftEntity) return;
            // Reset together: on a sloping ceiling, a single-axis move can be rejected.
            RestorePose(new BoardPose { Hold = HoldSupport });
        }

        // Alignment belongs to the candidate pose, not to the persisted mount:
        // a wall sign can be floating and a free-standing one can snap to a curb.
        private bool m_InfoAligned, m_DraftAligned;
        private bool? m_LandedAlignment;
        internal bool Snapped => Flow.Step == 4 && m_DraftEntity == SelectedSign && m_DraftAligned;

        private void OpenDraft()
        {
            var saved = m_PausedDraft;
            m_PausedDraft = null;
            // Step 3 may have changed size, mount and the anchor height. Never
            // reopen the landing snapshot over these edits, even after a pause.
            var data = EntityManager.GetComponentData<DynamicSignData>(SelectedSign);
            var pose = EntityManager.GetComponentData<Game.Objects.Transform>(SelectedSign);
            m_DraftAligned = m_LandedAlignment ?? BoardSelection.WasAligned(data);
            BeginPositionDraft(data, pose.m_Position, pose.m_Rotation);
            if (saved.HasValue) RestorePose(saved.Value);
        }

        private void NewVisit()
        {
            Revision++;
            Problem = "";
            m_RejectedTarget = Entity.Null;
            if (!Flow.Placed) m_LandedAlignment = null;
            m_PendingPageDir = 0;
            m_PendingPageShift = false;
            IsUiTextInputFocused = EditorBlocked = false;
            CaptureStep();
        }

        // Keep mode setup atomic: SetMode/SelectSign may notify observers during initialization.
        private void EnterStep(bool resume = false)
        {
            ChangingStep = true;
            try
            {
                if (!Flow.Placed) ClearSelectionInternal();
                else
                {
                    PlacingKind = EntityManager.GetComponentData<DynamicSignData>(SelectedSign).Mode;
                    SelectSign(SelectedSign);
                }
                bool road = PlacingKind == SignMode.StreetFingerpost;
                switch (Flow.Step)
                {
                    case 1:
                        SetMode(DynamicBoardToolMode.SelectAndEdit);
                        break;
                    case 2:
                        if (Flow.PickingExisting) SetMode(DynamicBoardToolMode.SelectAndEdit);
                        else if (!Flow.Placed) SetMode(road ? DynamicBoardToolMode.PlaceStreetFingerpost : DynamicBoardToolMode.PlaceInfoBoard);
                        else if (resume) SetMode(DynamicBoardToolMode.MoveSelectedSign);
                        else
                        {
                            if (road) MovingStreetShape = EntityManager.GetComponentData<SignStyleData>(SelectedSign).StreetArmShape;
                            StartMoveSelectedSign();
                        }
                        break;
                    case 3:
                        SetMode(road ? DynamicBoardToolMode.PickTargetBuilding : DynamicBoardToolMode.PickTransitTarget);
                        break;
                    case 4:
                        OpenDraft();
                        break;
                }
                if (!resume || m_Entry == null) NewVisit();
            }
            finally { ChangingStep = false; }
            OnStateChanged?.Invoke();
        }

        public void OpenBoards()
        {
            if (BoardActive) return;
            m_ToolSystem.activeTool = this;
            // Open now as the panel can receive bindings before the first tool update.
            RestoreSession();
        }

        private void RestoreSession()
        {
            if (!BoardActive || !m_Suspended && m_Entry != null) return;
            m_Suspended = false;
            if (m_RestoreUnderground) SetUnderground(true);
            if (EnsureSelection()) EnterStep(true);
        }

        private void PauseSession()
        {
            if (m_Entry == null) return;
            m_Suspended = true;
            m_RestoreUnderground = requireUnderground;
            if (Dragging) CancelDrag();
            if (Flow.Step == 4 && ValidSign(m_DraftEntity)) m_PausedDraft = Pose;
            EditorBlocked = PanelHover = false;
            Problem = "";
            m_StreetSignSystem?.SetSelectedSign(Entity.Null);
            m_TransitInfoSystem?.SetSelectedBoard(Entity.Null);
        }

        private void ResetSession()
        {
            Session = ++s_Session;
            Revision = 1;
            Flow.Clear();
            PlacingKind = SignMode.StreetFingerpost;
            m_Entry = null;
            m_PausedDraft = null;
            Gone = LeftInPlace = EditorBlocked = PanelHover = m_Suspended = m_RestoreUnderground = false;
            SnapToRoadEdge = true;
            AllowAnarchyInterior = false;
            PlacementBoardSize = BoardSize.Medium;
            PlacementWallWidthCm = 0;
            PlacementMountType = MountType.WallMounted;
            PreviewNormalOffset = .03f;
            PreviewElevationOffset = PreviewYawDegrees = m_InitialWorldYaw = m_WallRelativeYawDegrees = m_RoadRelativeYawDegrees = 0;
            ActiveMode = DynamicBoardToolMode.SelectAndEdit;
            m_LastBack = -1;
            BackRequest = 0;
            m_LandedAlignment = null;
            m_RejectedTarget = Entity.Null;
            m_InfoAligned = m_DraftAligned = false;
            StatusHint = Problem = "";
        }

        internal bool EnsureSelection()
        {
            if (!Flow.Placed || Flow.Resume(ValidSign(SelectedSign))) return true;
            Gone = true;
            LeftInPlace = false;
            m_PausedDraft = null;
            EnterStep();
            return false;
        }

        internal void ChooseKind(int mode)
        {
            if (!Flow.Menu || mode != 1 && mode != 2) return;
            var kind = mode == 1 ? SignMode.StreetFingerpost : SignMode.TransitInfoBoard;
            LeftInPlace = false;
            Gone = false;
            m_PausedDraft = null;
            PlacingKind = kind;
            Flow.SwitchKind();
            EnterStep();
        }

        internal void PickExisting(bool on)
        {
            if (!(Flow.Menu || Flow.PickingExisting) || Flow.PickingExisting == on) return;
            LeftInPlace = Flow.Placed;
            Gone = false;
            m_PausedDraft = null;
            Flow.PickExisting(on);
            EnterStep();
        }

        private void ChooseSign(Entity sign)
        {
            if (!Flow.PickingExisting || !ValidSign(sign)) return;
            SelectedSign = sign;
            Flow.Edit();
            Gone = LeftInPlace = false;
            EnterStep();
        }

        private void Landed(Entity sign, DynamicSignData data, float3 pos, quaternion rotation)
        {
            if (!Flow.Placing || !ValidSign(sign) || Flow.Placed && SelectedSign != sign) return;
            m_LandedAlignment = data.Mode == SignMode.TransitInfoBoard ? m_InfoAligned : BoardSelection.WasAligned(data);
            // A newly spawned sign already has its transform. A move only
            // becomes real on the map click, before step 3 captures its undo.
            if (Flow.Placed)
            {
                if (data.Mode == SignMode.StreetFingerpost)
                {
                    var style = EntityManager.GetComponentData<SignStyleData>(sign);
                    if (style.StreetArmShape != MovingStreetShape)
                    {
                        style.StreetArmShape = MovingStreetShape;
                        EntityManager.SetComponentData(sign, style);
                        PendingStyle = style;
                    }
                }
                WritePosition(sign, data, pos, rotation);
            }
            Flow.Landed();
            SelectedSign = sign;
            EnterStep();
        }

        private void CommitPosition()
        {
            Entity e = m_DraftEntity;
            if (ActiveMode != DynamicBoardToolMode.FinePosition || SelectedSign != e || !ValidSign(e)) return;
            // Returning to an unchanged draft must not write or refresh the sign twice.
            if (m_YawDelta == 0f && m_Delta.Equals(float3.zero)) return;
            var d = EntityManager.GetComponentData<DynamicSignData>(e);
            d.ElevationOffset += m_Delta.y;
            d.ManualYaw = Mathf.Repeat(d.ManualYaw + m_YawDelta, 360f);
            d.SupportExtension = DynamicSignData.ClampSupportExtension(Extension);
            m_LandedAlignment = m_DraftAligned;
            WritePosition(e, d, m_Anchor + m_Delta, m_DraftRotation);
            Mod.log.Info($"Fixed sign #{e.Index} size={d.Size} mount={d.Mount} delta={m_Delta} yaw={m_YawDelta:0.00} support={d.SupportExtension:0.00}m");
        }

        private void WritePosition(Entity sign, DynamicSignData data, float3 position, quaternion rotation)
        {
            data.ContentRevision++;
            EntityManager.SetComponentData(sign, data);
            EntityManager.SetComponentData(sign, new Game.Objects.Transform { m_Position = position, m_Rotation = rotation });
            if (data.Mode == SignMode.StreetFingerpost) m_StreetSignSystem.ForceRefreshSign(sign);
            else m_TransitInfoSystem.ForceRefreshBoard(sign, refreshCandidatesNow: true);
        }

        public void GoStep(int step)
        {
            if (!BoardActive || !EnsureSelection() || Dragging || EditorBlocked) return;
            bool position = Flow.Step == 4, placed = Flow.Placed;
            if (!Flow.Go(step)) return;
            if (position) CommitPosition();
            LeftInPlace = placed && step == 1;
            Gone = false;
            EnterStep();
        }

        public void NextStep()
        {
            if (!BoardActive || !EnsureSelection() || Dragging || EditorBlocked) return;
            if (!Flow.Placed || Flow.Step < 3) return;
            if (Flow.Editing || Flow.Step == 4)
            {
                if (Flow.Step == 4) CommitPosition();
                if (!Flow.Editing && Flow.Again)
                {
                    var data = EntityManager.GetComponentData<DynamicSignData>(SelectedSign);
                    var style = EntityManager.GetComponentData<SignStyleData>(SelectedSign);
                    if (data.Mode == SignMode.StreetFingerpost) m_RenderSystem.PresetManager.LastUsedStreetStyle = style;
                    else
                    {
                        m_RenderSystem.PresetManager.LastUsedInfoBoardStyle = style;
                        PlacementBoardSize = data.Size;
                        PlacementWallWidthCm = data.EffectiveWidth;
                        PlacementMountType = data.Mount;
                    }
                }
                m_PausedDraft = null;
                Flow.Finish();
            }
            else Flow.Fixed();
            Gone = LeftInPlace = false;
            EnterStep();
        }

        public void CancelDrag()
        {
            if (!Dragging || !ValidSign(m_DraftEntity)) return;
            m_DragAxis = -1;
            m_PressPending = m_ReleasePending = false;
            m_LastBack = UnityEngine.Time.frameCount;
            RestorePose(m_Entry.Fine.CancelDrag());
            OnStateChanged?.Invoke();
        }

        public void StepBack()
        {
            if (!BoardActive || !EnsureSelection() || m_LastBack == UnityEngine.Time.frameCount) return;
            m_LastBack = UnityEngine.Time.frameCount;
            if (Dragging) { CancelDrag(); return; }
            if (EditorBlocked || IsTextInputActive()) return;
            switch (Flow.Right(false))
            {
                case BoardBack.ToStep1: GoStep(1); break;
                case BoardBack.ToStep2: GoStep(2); break;
                case BoardBack.ToStep3: GoStep(3); break;
                case BoardBack.DropMove:
                    // All adjustments are still a preview; discard only that preview.
                    m_PausedDraft = null;
                    if (Flow.DropMove()) EnterStep();
                    break;
                case BoardBack.Reselect:
                    m_PausedDraft = null;
                    Flow.Reselect();
                    EnterStep();
                    break;
                case BoardBack.Close: DeactivateTool(); break;
            }
        }
    }
}
