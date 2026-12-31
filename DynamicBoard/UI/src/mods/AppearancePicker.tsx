import {tr} from "bindings";
import React from "react";
import { Appearance, dbActions } from "bindings";


export const defaults: Appearance = { streetShape: 1, panelShape: 0, showFrame: true, standStyle: 0 };

export function signKind(street:boolean, mount:number) {
  if (street) return "arm";
  return mount===2 ? "stand" : mount===3 ? "hanging" : "wall";
}

type Kind = ReturnType<typeof signKind>;
type PickerProps = { kind:Kind; appearance:Appearance; separateBorder?:boolean; apply?:(next:Appearance)=>void };

export function AppearancePicker({ kind, appearance, separateBorder,apply=dbActions.setAppearance }:PickerProps) {
  const a = { ...defaults, ...appearance };
  const street = kind==="arm", stand = kind==="stand";
  const key = street ? "streetShape" : stand ? "standStyle" : "panelShape";
  const labels = street ? [tr("直板","Straight"), tr("箭头","Arrow"), tr("圆头","Rounded")] : stand ? [tr("灯箱","Lightbox"), tr("极简超薄","Slim")] : [tr("矩形","Rectangle"), tr("圆角矩形","Rounded")];
  return <div role="group" aria-label={street ? tr("街牌外形","Arm shape") : stand ? tr("立式款式","Stand style") : tr("牌面轮廓","Board shape")}>
    {labels.map((label,i)=><button key={label} aria-pressed={a[key]===i}
      onClick={()=>apply({...a,[key]:i})}>{label}</button>)}
    {!street && !stand && !separateBorder && <button aria-pressed={a.showFrame}
      onClick={()=>apply({...a,showFrame:!a.showFrame})}>{a.showFrame ? tr("有边框","Border") : tr("无边框","Borderless")}</button>}
  </div>;
}
