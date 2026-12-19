import React, {useEffect, useState} from "react";
import {dbActions as db, SelectedSignDto} from "bindings";
import s from "./DynamicBoardPanel.module.scss";


const BG_COLOR_PRESETS = [
  "#0F131A",
  "#181C24",
  "#1E293B",
  "#1D4ED8",
  "#14532D",
  "#7C2D12",
  "#F4F5F7",
  "#E2E8F0",
];

const TEXT_COLOR_PRESETS = [
  "#F8FAFC",
  "#CBD5E1",
  "#FBBF24",
  "#38BDF8",
  "#4ADE80",
  "#F87171",
  "#111827",
  "#334155",
];

const FRAME_COLOR_PRESETS = [
  "#1E222A",
  "#334155",
  "#64748B",
  "#CBD5E1",
  "#F8FAFC",
  "#14532D",
  "#1E3A8A",
  "#78350F",
];

const ACCENT_COLOR_PRESETS = [
  "#38BDF8",
  "#22C55E",
  "#F59E0B",
  "#EF4444",
  "#A855F7",
  "#EC4899",
  "#F8FAFC",
  "#64748B",
];

type Part = [string, string, (color:string) => void, string[]];

export function Palette({sign}: {sign: SelectedSignDto}) {
  const parts: Part[] = [
    ["底色", sign.bgColor, db.setBackgroundColor, BG_COLOR_PRESETS],
    ["主字", sign.primaryColor, db.setPrimaryColor, TEXT_COLOR_PRESETS],
    ["次字", sign.secondaryColor, db.setSecondaryColor, TEXT_COLOR_PRESETS],
    ["框架", sign.frameColor, db.setFrameColor, FRAME_COLOR_PRESETS],
    ["强调", sign.accentColor, db.setAccentColor, ACCENT_COLOR_PRESETS],
  ];
  if (sign.mode === 1) parts.push(
    ["顶栏", sign.headerBgColor, db.setHeaderBgColor, BG_COLOR_PRESETS],
    ["站名", sign.headerTextColor, db.setHeaderTextColor, TEXT_COLOR_PRESETS],
    ["滚动底", sign.scrollBgColor, db.setScrollBgColor, BG_COLOR_PRESETS],
    ["滚动字", sign.scrollTextColor, db.setScrollTextColor, TEXT_COLOR_PRESETS]
  );
  const [index, pick] = useState(0);
  const [label, color, update, colors] = parts[index] || parts[0];
  const [draft, setDraft] = useState(color);
  useEffect(() => setDraft(color), [label, color]);
  useEffect(() => () => db.setTextInputFocused(false), []);
  const hex = draft.trim().replace(/^#/, "").toUpperCase();
  const valid = /^[0-9A-F]{6}$/.test(hex);
  const info = sign.infoBoard;
  const row = info?.rows[0];
  const arm = sign.targets?.[0];
  return <div className={s.section}>
    <div className={s.sectionTitle}>配色示意 · 点选要调整的部分</div>
    <div className={s.board} style={{backgroundColor: sign.bgColor,
      borderColor: sign.mode === 1 && sign.mount !== 2 && !sign.showFrame ? "transparent" : sign.frameColor}}
      onClick={() => pick(0)}>
      {sign.mode === 1 && <div className={s.station} style={{backgroundColor:sign.headerBgColor}}
        onClick={e=>{e.stopPropagation();pick(5);}}>
        <div style={{color:sign.headerTextColor}} onClick={e=>{e.stopPropagation();pick(6);}}>
          {info?.customStationName || info?.stationName || "站名"}
        </div>
      </div>}
      <div className={s.line}>
        <div className={s.destination} style={{color:sign.primaryColor}}
          onClick={e=>{e.stopPropagation();pick(1);}}>
          {sign.mode === 0 ? arm?.customLabel || arm?.name || "目的地" : row?.dest || "线路方向"}
        </div>
        <div style={{color:sign.secondaryColor}} onClick={e=>{e.stopPropagation();pick(2);}}>
          {sign.mode === 0 ? arm?.distance || "250 m" : row?.status || "运行中"}
        </div>
      </div>
    </div>
    <div className={s.btnGroup}>{parts.map(([name, value], i) =>
      <button key={name} className={i === index ? s.frameOn : s.frameOff} onClick={()=>pick(i)}>
        <div className={s.dot} style={{backgroundColor:value}}/>{name}
      </button>)}</div>
    <div className={s.swatchRow}>{colors.map(c =>
      <button aria-label={c} key={c} className={color.toUpperCase() === c ? s.swatch + " " + s.swatchActive : s.swatch}
        style={{backgroundColor:c}} onClick={()=>{setDraft(c);update(c);}}/>)}</div>
    <div className={s.inputRow}>
      <span>{label}</span>
      <input className={s.textInput} value={draft} onFocus={()=>db.setTextInputFocused(true)}
        onBlur={()=>db.setTextInputFocused(false)} onChange={e=>setDraft(e.target.value)}
        onKeyDown={e=>{if(e.key==="Enter" && valid) update("#"+hex);}}/>
      <button className={s.miniBtn} disabled={!valid} onClick={()=>update("#"+hex)}>应用</button>
    </div>
    {!valid && <div className={s.mutedText}>请输入六位色值，例如 #147D89</div>}
  </div>;
}
