import React from "react";
import { Appearance, dbActions } from "bindings";
import s from "./DynamicBoardPanel.module.scss";

export const defaults: Appearance = { streetShape: 1, panelShape: 0, showFrame: true, standStyle: 0 };

export function AppearancePicker({ street, mount, appearance }: {
  street: boolean; mount: number; appearance: Appearance;
}) {
  const a = { ...defaults, ...appearance };
  const stand = !street && mount === 2;
  const key = street ? "streetShape" : stand ? "standStyle" : "panelShape";
  const labels = street ? ["直板", "箭头", "圆头"] : stand ? ["灯箱", "极简超薄"] : ["矩形", "圆角矩形"];
  const framed = !street && !stand && a.showFrame;
  return <div className={s.section}>
    <div className={s.caption}>
      <div className={s.sectionTitle}>{street ? "指路臂" : stand ? "立式信息牌" : "牌面轮廓"}</div>
      {!street && !stand && <button className={framed ? s.frameOn : s.frameOff}
        aria-pressed={framed} onClick={() => dbActions.setAppearance({...a, showFrame: !framed})}>
        {framed ? "✓ 有边框" : "无边框"}</button>}
    </div>
    <div className={s.options}>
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
    </div>
  </div>;
}
