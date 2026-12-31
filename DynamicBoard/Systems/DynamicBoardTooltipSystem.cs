using Game.UI.Localization;
using Game.UI.Tooltip;

namespace DynamicBoard.Systems
{
    public partial class DynamicBoardTooltipSystem : TooltipSystemBase
    {
        private DynamicBoardToolSystem m_Tool;
        private readonly StringTooltip m_Hint = new StringTooltip { path = "DynamicBoard.Step" };

        protected override void OnCreate()
        {
            base.OnCreate();
            m_Tool = World.GetOrCreateSystemManaged<DynamicBoardToolSystem>();
        }

        protected override void OnUpdate()
        {
            if (!m_Tool.ShowHint) return;
            string message = m_Tool.PointerHint;
            if (message.Length == 0) return;
            m_Hint.value = LocalizedString.Value(message);
            m_Hint.color = m_Tool.Problem.Length == 0 ? TooltipColor.Info : TooltipColor.Error;
            AddMouseTooltip(m_Hint);
        }
    }
}
