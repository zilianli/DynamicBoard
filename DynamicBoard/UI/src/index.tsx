import { ModRegistrar } from "cs2/modding";
import { DynamicBoardToolbarButton } from "mods/DynamicBoardToolbarButton";
import { DynamicBoardPanel } from "mods/DynamicBoardPanel";
import { hideWhileActive } from "mods/HideGameOptions";

const register: ModRegistrar = (moduleRegistry) => {
  moduleRegistry.append("GameTopLeft", DynamicBoardToolbarButton);
  moduleRegistry.append("Game", DynamicBoardPanel);
  moduleRegistry.extend("game-ui/game/components/tool-options/tool-options-panel.tsx", "ToolOptionsPanel", hideWhileActive);
  moduleRegistry.extend("game-ui/game/components/tool-options/console-tool-options-panel.tsx", "ConsoleToolOptionsPanel", hideWhileActive);
};

export default register;
