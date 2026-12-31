import {tr,statusLabel} from "bindings";
import React, {useEffect, useState} from "react";
import {dbActions as db, SelectedSignDto} from "bindings";
import {rowPaint} from "./DockPreview";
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

export function colorParts(sign:SelectedSignDto) {
  const parts: Part[] = [
    [tr("底色","Base"), sign.bgColor, db.setBackgroundColor, BG_COLOR_PRESETS],
    [tr("主字","Text"), sign.primaryColor, db.setPrimaryColor, TEXT_COLOR_PRESETS],
    [tr("次字","Detail"), sign.secondaryColor, db.setSecondaryColor, TEXT_COLOR_PRESETS],
    [tr("框架","Frame"), sign.frameColor, db.setFrameColor, FRAME_COLOR_PRESETS],
    [tr("强调","Accent"), sign.accentColor, db.setAccentColor, ACCENT_COLOR_PRESETS],
  ];
  if (sign.mode === 1) parts.push(
    [tr("顶栏","Header"), sign.headerBgColor, db.setHeaderBgColor, BG_COLOR_PRESETS],
    [tr("站名","Station"), sign.headerTextColor, db.setHeaderTextColor, TEXT_COLOR_PRESETS],
    [tr("滚动底","Ticker"), sign.scrollBgColor, db.setScrollBgColor, BG_COLOR_PRESETS],
    [tr("滚动字","Message"), sign.scrollTextColor, db.setScrollTextColor, TEXT_COLOR_PRESETS]
  );
  if (sign.mode===1 && sign.clockOptions) parts.push(
    [tr("时钟","Clock"),sign.clockColor || sign.headerTextColor,db.setClockColor,TEXT_COLOR_PRESETS]
  );
  const striped=sign.mode===1 && !!sign.alternateRows;
  const rowStart=parts.length;
  if (striped) parts.push(
    [tr("奇数行","Odd"),sign.oddRowColor || sign.bgColor,c=>db.setRowColor(0,c),BG_COLOR_PRESETS],
    [tr("偶数行","Even"),sign.evenRowColor || sign.bgColor,c=>db.setRowColor(1,c),BG_COLOR_PRESETS]
  );
  return {parts,rowStart,striped};
}

export type ColorDraft = {part:number; text:string; valid:boolean; apply:()=>void};
export function Palette({sign,pending,change}: {sign: SelectedSignDto;pending?:ColorDraft|null;change?:(value:ColorDraft|null)=>void}) {
  const {parts,rowStart,striped}=colorParts(sign);
  const [selected, select] = useState(0);
  const pick=(i:number)=>{if(!pending) select(i);};
  // Clock visibility can change the index of the two row colors.
  const wanted=pending ? (pending.part<0 ? rowStart-1-pending.part : pending.part) : selected;
  const index=parts[wanted] ? wanted : 0;
  const [label, color, update, colors] = parts[index];
  const [local, setDraft] = useState(color);
  const draft=change ? pending?.text ?? color : local;
  useEffect(() => setDraft(color), [label, color]);
  const write=(value:string)=>{setDraft(value);update(value);change?.(null);};
  const input=(text:string)=>{
    setDraft(text);
    const value="#"+text.trim().replace(/^#/,"").toUpperCase();
    const part=index>=rowStart ? rowStart-1-index : index;
    change?.(value===color.toUpperCase()?null:{part,text,valid:/^#[0-9A-F]{6}$/.test(value),apply:()=>update(value)});
  };
  useEffect(() => () => db.setTextInputFocused(false), []);
  const hex = draft.trim().replace(/^#/, "").toUpperCase();
  const valid = /^[0-9A-F]{6}$/.test(hex);
  const info = sign.infoBoard;
  const arm = sign.targets?.[0];
  return <div className={s.section}>
    {sign.mode===1 && <div className={s.row}>
      <span>{tr("线路底色","Row colors")}</span>
      <div className={s.segment}>
        <button disabled={!!pending} aria-pressed={!striped} onClick={()=>{pick(0);db.setAlternateRows(false);}}>{tr("沿用模板","Template")}</button>
        <button disabled={!!pending} aria-pressed={striped} onClick={()=>{pick(rowStart);db.setAlternateRows(true);}}>{tr("交替行色","Alternate")}</button>
      </div>
    </div>}
    <div className={s.sectionTitle}>{tr("配色示意 · 点选要调整的部分","Select a color to edit")}</div>
    <div className={s.board} style={{backgroundColor: sign.bgColor,
      borderColor: sign.mode === 1 && sign.mount !== 2 && !sign.showFrame ? "transparent" : sign.frameColor}}
      onClick={() => pick(0)}>
      {sign.mode === 1 && <div className={s.station} style={{backgroundColor:sign.headerBgColor}}
        onClick={e=>{e.stopPropagation();pick(5);}}>
        <div style={{color:sign.headerTextColor}} onClick={e=>{e.stopPropagation();pick(6);}}>
          {info?.customStationName || info?.stationName || tr("站名","Station")}
        </div>
      </div>}
      {(striped ? [0,1] : [0]).map(i=>{
        const row=info?.rows[i];
        const paint=striped ? rowPaint(sign,row || {status:"运行中"},i,2) : undefined;
        return <div key={i} className={s.line} style={{backgroundColor:paint?.backgroundColor}}
          onClick={e=>{e.stopPropagation();pick(striped ? rowStart+i : 0);}}>
        <div className={s.destination} style={{color:paint?.color || sign.primaryColor}}
          onClick={e=>{e.stopPropagation();pick(1);}}>
          {sign.mode === 0 ? arm?.customLabel || arm?.name || tr("目的地","Targets") : row?.dest || (i ? tr("返程方向","Return") : tr("线路方向","Direction"))}
        </div>
        <div style={{color:paint?.secondary || sign.secondaryColor}} onClick={e=>{e.stopPropagation();pick(2);}}>
          {sign.mode === 0 ? arm?.distance || "250 m" : statusLabel(row?.status || "运行中")}
        </div>
      </div>})}
    </div>
    <div className={s.btnGroup}>{parts.map(([name, value], i) =>
      <button key={name} disabled={!!pending && i!==index} aria-pressed={i===index} className={i === index ? s.frameOn : s.frameOff} onClick={()=>pick(i)}>
        <div className={s.dot} style={{backgroundColor:value}}/>{name}
      </button>)}</div>
    <div className={s.swatchRow}>{colors.map(c =>
      <button aria-label={c} key={c} className={color.toUpperCase() === c ? s.swatch + " " + s.swatchActive : s.swatch}
        style={{backgroundColor:c}} onClick={()=>write(c)}/>)}</div>
    <div className={s.inputRow}>
      <span>{label}</span>
      <input className={s.textInput} value={draft} onFocus={()=>db.setTextInputFocused(true)}
        onBlur={()=>db.setTextInputFocused(false)} onChange={e=>input(e.target.value)}
        onKeyDown={e=>{if(e.key==="Enter" && valid) write("#"+hex);}}/>
      <button className={s.miniBtn} disabled={!valid} onClick={()=>write("#"+hex)}>{tr("应用","Apply")}</button>
    </div>
    {!valid && <div className={s.mutedText}>{tr("请输入六位色值，例如 #147D89","Enter six hex digits, e.g. #147D89")}</div>}
    {striped && <div className={s.row}>
      <span className={s.note}>{tr("显示两行及以上时生效","Visible with at least two rows")}</span>
      <button className={s.miniBtn} disabled={!!pending} onClick={db.resetRowColors}>{tr("重置行色","Reset rows")}</button>
    </div>}
  </div>;
}
