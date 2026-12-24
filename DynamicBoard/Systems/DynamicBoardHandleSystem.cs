using Game;

namespace DynamicBoard.Systems
{
    /// <summary>Draws the position handles once the camera for this frame is final.</summary>
    public partial class DynamicBoardHandleSystem : GameSystemBase
    {
        private DynamicBoardToolSystem m_Tool;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Tool = World.GetOrCreateSystemManaged<DynamicBoardToolSystem>();
        }

        protected override void OnUpdate() => m_Tool.DrawPositionHandles();
    }
}
