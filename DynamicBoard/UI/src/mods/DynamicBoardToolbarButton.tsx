import React from "react";
import { useValue } from "cs2/api";
import { FloatingButton, Tooltip } from "cs2/ui";
import { toggleBoard, isToolActive$, uiLanguage$, setLanguage, tr } from "bindings";

import quickIcon from "./icons/DynamicBoard.svg";

export const DynamicBoardToolbarButton: React.FC = () => {
  const active = useValue(isToolActive$);
  setLanguage(useValue(uiLanguage$));
  const title = tr("造标牌", "Dynamic Boards") + " (Alt+Shift+B)";
  return (
    <Tooltip tooltip={title}>
      <FloatingButton
        src={quickIcon}
        tinted={false}
        selected={active}
        aria-pressed={active}
        aria-label={title}
        onSelect={toggleBoard}
      />
    </Tooltip>
  );
};
