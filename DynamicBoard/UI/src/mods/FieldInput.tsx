import React from "react";
import {Tooltip} from "cs2/ui";
import t from "./target.module.scss";

// Gameface does not draw HTML input hints. Keep the real input mounted and
// its value untouched, including during IME composition and template saving.
export function FieldInput({hint,tooltip,span,className,children}:{
  hint:string;tooltip?:string;span?:2|4;className?:string;children:React.ReactElement<{value:string}>
}){
  const box=<div className={className?t.field+" "+className:t.field} data-span={span}>
    {children}
    {!children.props.value && <span aria-hidden="true" data-field-hint="">{hint}</span>}
  </div>;
  return tooltip?<Tooltip tooltip={tooltip}>{box}</Tooltip>:box;
}
