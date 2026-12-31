import React from "react";
import {Tooltip} from "cs2/ui";
import {tr,trf,dbActions as db} from "bindings";
import type {BoardEditor} from "./useBoardEditor";
import {FieldInput} from "./FieldInput";
import s from "./steps.module.scss";
import t from "./target.module.scss";

export type ContentProps={editor:BoardEditor;narrow:boolean};
type Field=ReturnType<BoardEditor["field"]>;

// Keep the error beside the input, with its reset action still available.
export function TextField({field,label,hint,defaultName,autoFocus,name,reset}:{
  field:Field;label:string;hint?:string;defaultName?:string;autoFocus?:()=>void;name:string;reset?:string
}){
  const {over,paused,value,onChange,onFocus,onBlur,onCompositionStart,onCompositionEnd}=field;
  const error=over?trf("超出 {0} 字节","{0} bytes over",over):paused?tr("请修正输入","Check the input"):"";
  const button=reset && <button data-reset={name} data-span="2" aria-label={reset} onClick={()=>field.set("")}>{error?"×":reset}</button>;
  return <>
    <FieldInput span={reset||error?2:4} hint={defaultName?caption(defaultName,10):hint||label} tooltip={defaultName}>
      <input data-field={name} value={value} aria-label={label} aria-invalid={!!error}
        onChange={onChange} onBlur={onBlur} onFocus={()=>{onFocus();autoFocus?.();}}
        onCompositionStart={onCompositionStart} onCompositionEnd={onCompositionEnd}/>
    </FieldInput>
    {error?<div className={t.errorTools} data-span="2">
      <span className={s.error} data-problem="">{error}</span>{button && <Tooltip tooltip={reset!}>{button}</Tooltip>}
    </div>:button}
  </>;
}
export function Detached({editor:e}:{editor:BoardEditor}){
  return <div className={s.row}>
    <span className={s.error}>{tr("此项已失效","Item no longer available")}</span>
    <input className={s.grow} value={e.detached} readOnly onFocus={()=>db.setTextInputFocused(true)} onBlur={()=>db.setTextInputFocused(false)}/>
    <button onClick={e.discardDetached}>{tr("取消","Cancel")}</button>
  </div>;
}

// Player and city names can be arbitrarily long. A short head/tail in the
// list and a native tooltip retain access to the original name.
export function caption(value:string,width:number) {
  const chars=Array.from(value||"");
  let length=0;
  for(let i=0;i<chars.length;i++){
    length+=/[\u2e80-\uffff]|[MW@%]/.test(chars[i]) || chars[i].length>1?1:0.72;
    if(length>width)return chars.slice(0,Math.max(1,i-3)).join("")+"…"+chars.slice(-2).join("");
  }
  return value;
}
const background=["#0F131A","#181C24","#1E293B","#1D4ED8","#14532D","#7C2D12","#F4F5F7","#E2E8F0"];
const text=["#F8FAFC","#CBD5E1","#FBBF24","#38BDF8","#4ADE80","#F87171","#111827","#334155"];
// The DTO reports the mode, not the computed world yaw. Only fixed modes
// can be represented by a single arrow.
export function armArrow(mode:number,label:string){
  return mode==null && ["↑","←","→","↓"].includes(label)?label:["↑↓","↑↓←→","↑","↓","←","→"][mode||0];
}
export function TargetsStep({editor:e,narrow}:ContentProps) {
  const arms=e.current!.targets||[],arm=arms.find(a=>a.armKey===e.armKey)||arms[0];
  const key=arm?.armKey;
  const name=arm?.customLabel||arm?.name;
  const distance=arm && (arm.isOutOfRange?trf("超距 · 直线 {0}","Too far · direct {0}",arm.straightDistance||arm.distance):
    arm.isRoadDistance?trf("沿路 {0} · 直线 {1}","Road {0} · Direct {1}",arm.distance,arm.straightDistance||arm.distance):
    trf("直线 {0}","Direct {0}",arm.straightDistance||arm.distance));
  const paint=(label:string,palette:string[],color:string,command:"setArmBgColor"|"setArmTextColor"|"setArmDistanceColor")=>
    <div className={s.row} data-line="">
      <span>{label}</span>
      <div data-span="4" className={t.palette}>{palette.map(hex=>
        <button key={hex} aria-label={label+" "+hex} data-paint={command} data-hex={hex}
          aria-pressed={arm.useCustom && color?.toUpperCase()===hex} onClick={()=>e.flush(()=>db[command](key,hex))}>
          <span style={{backgroundColor:hex}}/>
        </button>)}</div>
    </div>;
  const patterns=[tr("无","None"),tr("拉丝","Brushed"),tr("网格","Grid"),tr("斜纹","Diagonal"),tr("点阵","Dots")];
  const directions=[tr("自动","Auto"),tr("四向","4 dirs"),"↑ "+tr("直行","Forward"),"↓ "+tr("反向","Reverse"),"← "+tr("左","Left"),"→ "+tr("右","Right")];
  const choice=(list:string[],start:number,label:string,active:number,apply:(v:number)=>void,turn=false)=>
    <div className={s.row} data-line="">
      <span>{label}</span>
      {[0,1,2,3].map(i=>{
        const j=start+i;
        return list[j]?<button key={j} aria-pressed={active===j} data-direction={turn?j:undefined}
          data-arm-pattern={!turn?j:undefined} onClick={()=>e.flush(()=>apply(j))}>{list[j]}</button>:<span key={j}/>;
      })}
    </div>;
  return <div className={s.columns} data-content="targets">
    <div className={s.column}>
      <div className={s.groupTitle}>
        <span>{trf("目的地 ({0} / 6)","Targets ({0} / 6)",arms.length)}</span>
        {!!arms.length && <span className={s.muted}>{tr("点击地图上的建筑或站点添加。","Click stations or buildings to add them.")}</span>}
      </div>
      {arms.map((item,i)=>{
        const id=item.armKey,title=item.customLabel||item.name,bad=item.isOutOfRange;
        const mode=item.directionMode||0;
        const arrow=armArrow(item.directionMode,item.dirLabel);
        return <div key={id} className={t.arm} data-arm={id} data-entry="">
          <Tooltip tooltip={title+" · "+directions[mode]}>
            <button className={t.name} aria-pressed={item===arm} onClick={()=>e.flush(()=>e.setArmKey(id))} data-select-arm={id}>
              <span>{arrow}</span>
              <span data-name="">{caption(title,narrow?10:13)}</span>
              <span data-distance="" className={bad?s.error:s.muted}>{bad?tr("超距","Too far"):item.distance}</span>
            </button>
          </Tooltip>
          <button disabled={!i} aria-label={tr("上移","Move up")} onClick={()=>e.flush(()=>db.moveTarget(id,-1))}>↑</button>
          <button disabled={i===arms.length-1} aria-label={tr("下移","Move down")} onClick={()=>e.flush(()=>db.moveTarget(id,1))}>↓</button>
          <button aria-label={tr("移除","Remove")} onClick={()=>e.flush(()=>db.removeTarget(id))}>×</button>
        </div>;
      })}
      {arm?<div className={s.row} data-line="">
        <span>{tr("改名","Rename")}</span>
        <TextField key={key} field={e.field("setTargetLabel",key)} name="setTargetLabel" label={tr("自定义目的地名称","Destination name")}
          defaultName={arm.name} reset={tr("默认","Default")}/>
      </div>:<span className={s.muted}>{tr("+ 在地图上添加目的地（1 km 内）","+ Pick destination within 1 km")}</span>}
    </div>
    <div className={s.column}>
      {arm?<>
        <div className={s.groupTitle}>
          <Tooltip tooltip={name}><span className={s.blue}>{caption(name,12)}</span></Tooltip>
          <span className={arm.isOutOfRange?s.error:s.muted}>{distance}</span>
        </div>
        {choice(directions,0,tr("方向","Heading"),arm.directionMode||0,i=>db.setTargetDirection(key,i),true)}
        {choice(directions,4,"",arm.directionMode||0,i=>db.setTargetDirection(key,i),true)}
        <div className={s.row} data-line="">
          <span>{tr("配色","Colors")}</span>
          {[false,true].map((value,i)=><button key={i} data-span="2" data-arm-custom={value} aria-pressed={!!arm.useCustom===value}
            onClick={()=>e.flush(()=>db.setArmUseCustom(key,value))}>{value?tr("单独设置","Custom"):tr("跟随整牌","Shared")}</button>)}
        </div>
        {paint(tr("底色","Base"),background,arm.bgColor,"setArmBgColor")}
        {paint(tr("文字","Text"),text,arm.textColor,"setArmTextColor")}
        {paint(tr("距离","Range"),text,arm.distanceColor,"setArmDistanceColor")}
        {choice(patterns,0,tr("底纹","Pattern"),arm.pattern||0,i=>db.setArmPattern(key,i))}
        {choice(patterns,4,"",arm.pattern||0,i=>db.setArmPattern(key,i))}
      </>:<span className={s.muted}>{tr("牌面会空着","The sign will be blank")}</span>}
    </div>
  </div>;
}
