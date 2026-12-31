using DynamicBoard.Components;
using DynamicBoard.Core;
using Unity.Entities;
using Unity.Mathematics;

namespace DynamicBoard.Systems
{
    public partial class DynamicBoardToolSystem
    {
        private sealed class StepEntry
        {
            public Entity Sign;
            public BoardSelection Edit;
            public Game.Objects.Transform Pose;
            public BoardMovement Fine;
            public SignStyleData Pending;
            public BoardSize Size;
            public int WallWidthCm;
            public MountType Mount;
            public StreetArmShape MovingShape;
            public bool Snap, Interior, Underground, StableWall, YawSet;
            public float Elevation, Normal, Yaw, InitialYaw, WallYaw, RoadYaw;
            public float3 LastWall;
        }
        private StepEntry m_Entry;

        private T[] ReadEntries<T>(Entity e) where T : unmanaged, IBufferElementData
        {
            if (!EntityManager.HasBuffer<T>(e)) return null;
            var buffer = EntityManager.GetBuffer<T>(e, true);
            var copy = new T[buffer.Length];
            for (int i = 0; i < copy.Length; i++) copy[i] = buffer[i];
            return copy;
        }

        private void RestoreEntries<T>(Entity e, T[] entries) where T : unmanaged, IBufferElementData
        {
            if (!EntityManager.HasBuffer<T>(e) && entries == null) return;
            var buffer = EntityManager.HasBuffer<T>(e) ? EntityManager.GetBuffer<T>(e) : EntityManager.AddBuffer<T>(e);
            buffer.Clear();
            if (entries != null) foreach (var entry in entries) buffer.Add(entry);
        }

        internal SignStyleData PendingStyle
        {
            get => PlacingKind == SignMode.StreetFingerpost ? m_RenderSystem.PresetManager.LastUsedStreetStyle :
                m_RenderSystem.PresetManager.LastUsedInfoBoardStyle;
            set
            {
                if (PlacingKind == SignMode.StreetFingerpost) m_RenderSystem.PresetManager.LastUsedStreetStyle = value;
                else m_RenderSystem.PresetManager.LastUsedInfoBoardStyle = value;
            }
        }

        private BoardSelection ReadEdit(Entity e)
        {
            var copy = new BoardSelection {
                Data = EntityManager.GetComponentData<DynamicSignData>(e),
                Style = EntityManager.GetComponentData<SignStyleData>(e)
            };
            if (copy.Data.Mode == SignMode.StreetFingerpost)
                copy.Arms = ReadEntries<StreetSignTarget>(e);
            else
            {
                copy.Binding = EntityManager.GetComponentData<InfoBoardBinding>(e);
                copy.Stops = ReadEntries<InfoBoardStopFilter>(e);
                copy.Routes = ReadEntries<InfoBoardRouteOverride>(e);
            }
            return copy;
        }

        private void CaptureStep()
        {
            m_Entry = new StepEntry {
                Sign = SelectedSign, Pending = PendingStyle, Size = PlacementBoardSize, WallWidthCm = PlacementWallWidthCm, Mount = PlacementMountType,
                MovingShape = MovingStreetShape, Fine = Flow.Step == 4 ? new BoardMovement(Pose) : null,
                Snap = SnapToRoadEdge, Interior = AllowAnarchyInterior, Underground = requireUnderground,
                Elevation = PreviewElevationOffset, Normal = PreviewNormalOffset, Yaw = PreviewYawDegrees, InitialYaw = m_InitialWorldYaw,
                WallYaw = m_WallRelativeYawDegrees, RoadYaw = m_RoadRelativeYawDegrees, YawSet = m_WorldYawInitialized,
                StableWall = m_HasStableWallNormal, LastWall = m_LastStableWallNormal
            };
            if (Flow.Step == 3 && Flow.Placed)
            {
                m_Entry.Edit = ReadEdit(SelectedSign);
                m_Entry.Pose = EntityManager.GetComponentData<Game.Objects.Transform>(SelectedSign);
            }
        }

        internal bool CanUndo
        {
            get
            {
                StepEntry a = m_Entry;
                if (!BoardActive || a == null || a.Sign != SelectedSign || Flow.Placed && !ValidSign(a.Sign)) return false;
                if (Flow.Step == 4) return a.Fine.Changed(Pose);
                if (Flow.Placing)
                    return a.Size != PlacementBoardSize || a.WallWidthCm != PlacementWallWidthCm || a.Mount != PlacementMountType ||
                        (Flow.Placed ? a.MovingShape != MovingStreetShape : !a.Pending.Equals(PendingStyle)) ||
                        a.Snap != SnapToRoadEdge || a.Interior != AllowAnarchyInterior || a.Underground != requireUnderground ||
                        a.Elevation != PreviewElevationOffset || a.Normal != PreviewNormalOffset || a.Yaw != PreviewYawDegrees ||
                        a.InitialYaw != m_InitialWorldYaw || a.WallYaw != m_WallRelativeYawDegrees || a.RoadYaw != m_RoadRelativeYawDegrees;
                return Flow.Step == 3 && !a.Edit.Same(ReadEdit(a.Sign));
            }
        }

        private void RestoreSelection(StepEntry entry)
        {
            var e = entry.Sign;
            var saved = entry.Edit;
            var data = EntityManager.GetComponentData<DynamicSignData>(e);
            if (data.Mode == SignMode.TransitInfoBoard && !saved.SameHousing(data))
            {
                // Mount/size conversion may also adjust the housing position and wall normal.
                saved.RestoreHousing(ref data);
                EntityManager.SetComponentData(e, entry.Pose);
            }
            if (data.Mode == SignMode.StreetFingerpost)
            {
                // Reuse current derived fields by target, not by the old display index.
                var live = ReadEntries<StreetSignTarget>(e);
                var arms = new StreetSignTarget[saved.Arms.Length];
                for (int i = 0; i < arms.Length; i++)
                {
                    var item = BoardSelection.Editable(saved.Arms[i]);
                    foreach (var now in live)
                    {
                        if (now.TargetEntity != item.TargetEntity) continue;
                        item.CachedDistanceMeters = now.CachedDistanceMeters;
                        item.CachedWorldYawRadians = now.CachedWorldYawRadians;
                        item.IsValid = now.IsValid;
                        break;
                    }
                    arms[i] = item;
                }
                RestoreEntries(e, arms);
            }
            else
            {
                var binding = EntityManager.GetComponentData<InfoBoardBinding>(e);
                binding.DisplayAllStops = saved.Binding.DisplayAllStops;
                binding.CustomStationName = saved.Binding.CustomStationName;
                binding.TransportMask = saved.Binding.TransportMask;
                EntityManager.SetComponentData(e, binding);
                RestoreEntries(e, saved.Stops);
                RestoreEntries(e, saved.Routes);
            }
            data.ContentRevision++;
            EntityManager.SetComponentData(e, data);
            EntityManager.SetComponentData(e, saved.Style);
            PendingStyle = saved.Style;
            if (data.Mode == SignMode.StreetFingerpost) m_StreetSignSystem.ForceRefreshSign(e);
            else m_TransitInfoSystem.ForceRefreshBoard(e, refreshCandidatesNow:true);
            if (!EntityManager.HasComponent<SignDirtyTag>(e)) EntityManager.AddComponent<SignDirtyTag>(e);
        }

        internal void UndoStep()
        {
            if (!BoardActive || !EnsureSelection() || m_Entry == null || Dragging || m_Entry.Sign != SelectedSign) return;
            // Also invalidate outstanding input for a UI-only draft (e.g. an overlong label).
            Revision++;
            EditorBlocked = IsUiTextInputFocused = false;
            var a = m_Entry;
            if (CanUndo)
            {
                if (Flow.Step == 4) RestorePose(a.Fine.Entry);
                else if (Flow.Placing)
                {
                    PlacementBoardSize = a.Size;
                    PlacementWallWidthCm = a.WallWidthCm;
                    PlacementMountType = a.Mount;
                    if (Flow.Placed) MovingStreetShape = a.MovingShape;
                    else PendingStyle = a.Pending;
                    SnapToRoadEdge = a.Snap;
                    AllowAnarchyInterior = a.Interior;
                    PreviewElevationOffset = a.Elevation;
                    PreviewNormalOffset = a.Normal;
                    PreviewYawDegrees = a.Yaw;
                    m_InitialWorldYaw = a.InitialYaw;
                    m_RoadRelativeYawDegrees = a.RoadYaw;
                    m_WallRelativeYawDegrees = a.WallYaw;
                    m_WorldYawInitialized = a.YawSet;
                    SetUnderground(a.Underground);
                    m_HasStableWallNormal = a.StableWall;
                    m_LastStableWallNormal = a.LastWall;
                }
                else RestoreSelection(a);
            }
            OnStateChanged?.Invoke();
        }
    }
}
