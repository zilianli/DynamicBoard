import React from "react";
import { useValue } from "cs2/api";
import { dbActions, isToolActive$ } from "bindings";
import styles from "./DynamicBoardPanel.module.scss";

export const DynamicBoardToolbarButton: React.FC = () => {
  const isActive = useValue(isToolActive$);

  return (
    <button type="button" aria-pressed={isActive}
      className={isActive ? `${styles.toolbarBtn} ${styles.toolbarBtnActive}` : styles.toolbarBtn}
      onClick={() => dbActions.toggleTool()}
      title="动态标牌 · Dynamic Boards (Alt+Shift+B)"
    >
      DB
    </button>
  );
};
