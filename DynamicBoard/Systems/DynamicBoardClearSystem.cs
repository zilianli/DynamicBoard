using Colossal.Serialization.Entities;
using DynamicBoard.Components;
using DynamicBoard.Core;
using Game;
using Game.Serialization;
using Unity.Entities;

namespace DynamicBoard.Systems
{
    /// <summary>
    /// DBQA44: Mirrors Game.Serialization.ClearSystem in UpdateBefore(SystemUpdatePhase.Deserialize).
    /// Because DynamicBoard signs are custom ECS entities without PrefabRef/LoadedIndex, vanilla ClearSystem
    /// does not match them on hot save reload, new game, map load, or return to main menu.
    /// Destroying all old-world DynamicBoard entities right before SerializerSystem/ReadSystem runs guarantees:
    /// - Zero duplicate ghost entities on same-process save reload (44 -> 44, never 88)
    /// - Zero leaked signs across cities or into main menu
    /// - Zero coordinate-based deduplication or risk of touching newly deserialized entities
    /// </summary>
    public partial class DynamicBoardClearSystem : GameSystemBase
    {
        private LoadGameSystem m_LoadGameSystem;
        private SignRenderSystem m_RenderSystem;
        private StreetSignLogicSystem m_StreetSignSystem;
        private TransitInfoLogicSystem m_TransitInfoSystem;
        private DynamicBoardToolSystem m_ToolSystem;
        private EntityQuery m_ClearQuery;

        protected override void OnCreate()
        {
            base.OnCreate();

            m_LoadGameSystem = World.GetOrCreateSystemManaged<LoadGameSystem>();
            m_RenderSystem = World.GetOrCreateSystemManaged<SignRenderSystem>();
            m_StreetSignSystem = World.GetOrCreateSystemManaged<StreetSignLogicSystem>();
            m_TransitInfoSystem = World.GetOrCreateSystemManaged<TransitInfoLogicSystem>();
            m_ToolSystem = World.GetOrCreateSystemManaged<DynamicBoardToolSystem>();

            // Match every DynamicBoard custom entity (including any tagged Deleted) just like vanilla ClearSystem
            m_ClearQuery = GetEntityQuery(new EntityQueryDesc
            {
                Any = new[]
                {
                    ComponentType.ReadOnly<DynamicSignData>(),
                    ComponentType.ReadOnly<SignStyleData>(),
                    ComponentType.ReadOnly<InfoBoardBinding>(),
                    ComponentType.ReadOnly<StreetSignTarget>(),
                    ComponentType.ReadOnly<InfoBoardStopFilter>(),
                    ComponentType.ReadOnly<InfoBoardRouteOverride>(),
                    ComponentType.ReadOnly<SignDirtyTag>(),
                    ComponentType.ReadOnly<SignLogicDirtyTag>()
                }
            });
        }

        protected override void OnUpdate()
        {
            Purpose purpose = m_LoadGameSystem != null ? m_LoadGameSystem.context.purpose : Purpose.Cleanup;
            if (!SignLogicHelpers.ShouldClearDynamicBoardEntitiesOnDeserialize(purpose))
                return;

            m_ToolSystem?.ClearTransientStateForUnload();
            m_RenderSystem?.ClearAllRenderCaches();
            m_StreetSignSystem?.ClearAllCaches();
            m_TransitInfoSystem?.ClearAllCaches();

            if (!m_ClearQuery.IsEmptyIgnoreFilter)
            {
                int clearedCount = m_ClearQuery.CalculateEntityCount();
                EntityManager.DestroyEntity(m_ClearQuery);
                Mod.log.Info($"DynamicBoardClearSystem destroyed {clearedCount} old-world sign entities before Deserialize (purpose={purpose})");
            }
        }
    }
}
