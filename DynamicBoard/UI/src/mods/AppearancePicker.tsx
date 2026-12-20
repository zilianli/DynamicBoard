import {tr} from "bindings";
import React from "react";
import { Appearance, dbActions } from "bindings";
import s from "./DynamicBoardPanel.module.scss";

export const defaults: Appearance = { streetShape: 1, panelShape: 0, showFrame: true, standStyle: 0 };

export function signKind(street:boolean, mount:number) {
  if (street) return "arm";
  return mount===2 ? "stand" : mount===3 ? "hanging" : "wall";
}

type Kind = ReturnType<typeof signKind>;
const titles = () => ( { arm:tr("指路臂","Sign arm"), wall:tr("贴墙信息牌","Wall board"), stand:tr("立式信息牌","Standing board"), hanging:tr("吊装信息牌","Hanging board") });

export function SignTitle({kind}:{kind:Kind}) {
  const mounts = { arm:s.armMount, wall:s.wallMount, stand:s.standMount, hanging:s.hangingMount };
  return <div className={kind==="arm" ? s.armTitle : s.boardTitle} role="heading" aria-level={2}>
    <div className={s.kindIcon} aria-hidden="true">
      <div className={mounts[kind]}/>
      {kind==="arm" && <div className={s.kindTip}/>}
      <div className={s.kindFace}/>
    </div>
    <span>{titles()[kind]}</span>
  </div>;
}

type PickerProps = { kind:Kind; appearance:Appearance };

export function AppearancePicker({ kind, appearance }:PickerProps) {
  const a = { ...defaults, ...appearance };
  const street = kind==="arm", stand = kind==="stand";
  const key = street ? "streetShape" : stand ? "standStyle" : "panelShape";
  const labels = street ? [tr("直板","Straight"), tr("箭头","Arrow"), tr("圆头","Rounded")] : stand ? [tr("灯箱","Lightbox"), tr("极简超薄","Slim")] : [tr("矩形","Rectangle"), tr("圆角矩形","Rounded")];
  const framed = !street && !stand && a.showFrame;
  return <div className={s.options} role="group" aria-label={street ? tr("街牌外形","Arm shape") : stand ? tr("立式款式","Stand style") : tr("牌面轮廓","Board shape")}>
      {labels.map((label, i) => <button key={label} aria-pressed={a[key] === i}
        className={a[key] === i ? s.chosen : s.option}
        onClick={() => dbActions.setAppearance({...a, [key]: i})}>
        <div className={s.sample}>
          {street ? <>
            <div className={s.post} />
            <div className={i === 2 ? s.roundArm : s.arm}><div className={s.stroke} /></div>
            {i === 1 && <div className={s.tip} />}
          </> : <>
            {stand && <div className={s.pedestal} />}
            <div className={stand ? (i ? s.slim : s.lightBox) : (i ? s.roundPanel : s.rectangle)}
              style={framed ? {border: "2rem solid #9dc9d9"} : undefined}>
              <div className={s.stroke} /><div className={s.shortStroke} />
            </div>
          </>}
        </div>
        {label}
      </button>)}
      {!street && !stand && <button className={s.option} aria-pressed={a.showFrame}
        onClick={() => dbActions.setAppearance({...a, showFrame: !a.showFrame})}>
        <div className={s.sample}>
          <div className={a.showFrame ? s.switchOn : s.switchOff}><div/></div>
        </div>
        {a.showFrame ? tr("有边框","Border") : tr("无边框","Borderless")}
      </button>}
  </div>;
}
