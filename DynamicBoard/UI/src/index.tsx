import { ModRegistrar } from "cs2/modding";
import { DynamicBoardToolbarButton } from "mods/DynamicBoardToolbarButton";
import { DynamicBoardPanel } from "mods/DynamicBoardPanel";

const register: ModRegistrar = (moduleRegistry) => {
  moduleRegistry.append("GameTopLeft", DynamicBoardToolbarButton);
  moduleRegistry.append("Game", DynamicBoardPanel);
};

export default register;
