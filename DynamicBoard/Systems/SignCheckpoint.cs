using DynamicBoard.Components;
using Unity.Entities;

namespace DynamicBoard.Systems
{
    public partial class DynamicBoardUISystem
    {
        // One per selection. Keep live simulation rows and assets outside the checkpoint.
        private sealed class SignCheckpoint
        {
            public Entity Sign;
            public DynamicSignData Data;
            public Game.Objects.Transform Pose;
            public SignStyleData Style;
            public InfoBoardBinding Binding;
            public StreetSignTarget[] Arms;
            public InfoBoardStopFilter[] Stops;
            public InfoBoardRouteOverride[] Routes;
        }

        private SignCheckpoint m_Checkpoint;
        private T[] ReadEntries<T>(Entity e) where T : unmanaged, IBufferElementData
        {
            if (!EntityManager.HasBuffer<T>(e)) return null;
            var buffer = EntityManager.GetBuffer<T>(e, true);
            var copy = new T[buffer.Length];
            for (int i=0; i<copy.Length; i++) copy[i] = buffer[i];
            return copy;
        }

        private void RestoreEntries<T>(Entity e, T[] entries) where T : unmanaged, IBufferElementData
        {
            if (!EntityManager.HasBuffer<T>(e) && entries == null) return;
            var buffer = EntityManager.HasBuffer<T>(e) ? EntityManager.GetBuffer<T>(e) : EntityManager.AddBuffer<T>(e);
            buffer.Clear();
            if (entries != null) foreach (var entry in entries) buffer.Add(entry);
        }

        private void TrackSelection(bool active)
        {
            Entity e = active ? m_Tool.SelectedSign : Entity.Null;
            if (e == Entity.Null || !EntityManager.Exists(e) || !EntityManager.HasComponent<DynamicSignData>(e) ||
                !EntityManager.HasComponent<SignStyleData>(e) || !EntityManager.HasComponent<Game.Objects.Transform>(e))
            {
                m_Checkpoint = null;
                return;
            }
            if (m_Checkpoint != null && m_Checkpoint.Sign == e) return;
            var snapshot = new SignCheckpoint {
                Sign=e, Data=EntityManager.GetComponentData<DynamicSignData>(e),
                Style=EntityManager.GetComponentData<SignStyleData>(e),
                Pose=EntityManager.GetComponentData<Game.Objects.Transform>(e)
            };
            if (snapshot.Data.Mode == SignMode.StreetFingerpost)
                snapshot.Arms = ReadEntries<StreetSignTarget>(e);
            else if (EntityManager.HasComponent<InfoBoardBinding>(e))
            {
                snapshot.Binding = EntityManager.GetComponentData<InfoBoardBinding>(e);
                snapshot.Stops = ReadEntries<InfoBoardStopFilter>(e);
                snapshot.Routes = ReadEntries<InfoBoardRouteOverride>(e);
            }
            m_Checkpoint = snapshot;
        }

        private void FinishChanges(int index, bool undo)
        {
            Entity e = m_Tool.SelectedSign;
            if (m_ToolSystem.activeTool != m_Tool || m_Tool.ActiveMode != DynamicBoardToolMode.SelectAndEdit ||
                e == Entity.Null || e.Index != index || m_Checkpoint == null || m_Checkpoint.Sign != e ||
                !EntityManager.Exists(e) || !EntityManager.HasComponent<DynamicSignData>(e)) return;
            if (undo)
            {
                var snapshot = m_Checkpoint;
                var data = snapshot.Data;
                data.ContentRevision = EntityManager.GetComponentData<DynamicSignData>(e).ContentRevision + 1;
                EntityManager.SetComponentData(e, data);
                EntityManager.SetComponentData(e, snapshot.Pose);
                EntityManager.SetComponentData(e, snapshot.Style);
                if (data.Mode == SignMode.StreetFingerpost)
                {
                    RestoreEntries(e, snapshot.Arms);
                    m_StreetSystem.ForceRefreshSign(e);
                }
                else
                {
                    if (EntityManager.HasComponent<InfoBoardBinding>(e)) EntityManager.SetComponentData(e, snapshot.Binding);
                    RestoreEntries(e, snapshot.Stops);
                    RestoreEntries(e, snapshot.Routes);
                    m_TransitSystem.ForceRefreshBoard(e, refreshCandidatesNow:true);
                }
                if (!EntityManager.HasComponent<SignDirtyTag>(e)) EntityManager.AddComponent<SignDirtyTag>(e);
            }
            m_Checkpoint = null;
            PushImmediateUiState();
        }
    }
}
