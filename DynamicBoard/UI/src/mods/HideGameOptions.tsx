import React from "react";
import { useValue } from "cs2/api";
import { isToolActive$ } from "bindings";

export const hideWhileActive = (Component: React.ComponentType<any>) =>
  function GameOptions(props: any) {
    return useValue(isToolActive$) ? <></> : <Component {...props} />;
  };
