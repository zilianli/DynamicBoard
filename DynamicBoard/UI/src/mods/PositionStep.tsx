import React,{useRef,useState} from "react";
import {useValue} from "cs2/api";
import {dbActions as db,tr,draftValues$} from "bindings";
import type {BoardEditor} from "./useBoardEditor";
import {FieldInput} from "./FieldInput";
import s from "./steps.module.scss";
import p from "./position.module.scss";

function DraftField({axis,value}:{axis:number;value:number}){
  const [text,setText]=useState<string|null>(null),initial=useRef(value);
  const name=[tr("左右","Side"),tr("高度","Height"),tr("前后","Depth"),tr("旋转","Turn")][axis];
  const turn=axis===3;
  const preview=(v:string)=>{
    setText(v);
    const raw=v.trim().replace(",",".");
    const n=/^[+-]?(?:\d+\.?\d*|\.\d+)$/.test(raw)?Number(raw):NaN;
    const scale=turn?1:100;
    db.setDraftValue(axis,Number.isFinite(n)?Math.max(-360000,Math.min(360000,Math.round(n*scale)/scale)):initial.current);
  };
  // A single text run gives the number and unit the same baseline in Gameface.
  // Editing always receives just the numeric draft, never a formatted suffix.
  const label=value.toFixed(turn?0:2)+(turn?"°":" m");
  const delta=(n:number)=>{
    const absolute=Math.abs(n);
    const unit=turn?absolute+"°":absolute===1?"1 m":"10 cm";
    return <button data-delta={n} aria-label={name+" "+n} onClick={()=>db.setDraftValue(axis,n,true)}>{(n<0?"−":"+")+unit}</button>;
  };
  return <div className={s.row+" "+p.axis} data-axis={axis}>
    <span className={s.muted}>{name}</span>
    {delta(turn?-15:-1)}{delta(turn?-5:-.1)}
    <FieldInput className={p.measure} hint={label}>
      <input aria-label={name} value={text??label}
        onChange={event=>preview(event.target.value)}
        onFocus={()=>{initial.current=value;setText("");db.setTextInputFocused(true);}}
        onKeyDown={event=>{
          event.stopPropagation();
          const cancel=event.key==="Escape" || event.keyCode===27;
          if(cancel || event.key==="Enter" || event.keyCode===13){
            event.preventDefault();
            if(cancel)db.setDraftValue(axis,initial.current);
            event.currentTarget.blur();
          }
        }}
        onBlur={()=>{db.setTextInputFocused(false);setText(null);}}/>
    </FieldInput>
    {delta(turn?5:.1)}{delta(turn?15:1)}
  </div>;
}

export function PositionStep({editor:e}:{editor:BoardEditor}){
  const values:number[]=JSON.parse(useValue(draftValues$)||"[]");
  const height=values[7]??((e.current?.elevationOffset||0)+(values[1]||0));
  return <div className={s.work} data-work="" data-position="">
    {values.length>=7?<><div className={s.column+" "+p.moves}>
      <div className={s.groupTitle}>
        <span>{tr("位置","Position")}</span>
        {e.flow.problem?<span className={s.error}>{e.flow.problem}</span>:<span className={s.muted}>{tr("数字可以直接输入","Type a value directly")}</span>}
      </div>
      {[0,1,2,3].map(i=><DraftField key={i} axis={i} value={values[i]}/>)}
    </div>
    <div className={s.column}>
      <div className={s.groupTitle}><span>{tr("支架","Support")}</span>
        <span className={s.blue}>{(e.flow.snapped?tr("已吸附","Snapped"):tr("自由放置","Free placement"))+" · "+height.toFixed(2)+" m"}</span></div>
      <div data-line="" className={s.row}>
        <span>{tr("升降","Height")}</span>
        {[-5,5].map(n=><button key={n} data-five={n} data-span="2" onClick={()=>db.setDraftValue(1,n,true)}>{n<0?"−5 m":"+5 m"}</button>)}
      </div>
      <button data-support="" aria-pressed={!!values[5]} disabled={!values[6]} onClick={db.toggleSupport}>
        {values[6]?tr("支架跟着伸缩","Extend supports")+" · "+values[4].toFixed(2)+" m":tr("贴墙无支架","No wall supports")}
      </button>
      <button data-resnap="" onClick={()=>e.flush(()=>db.goStep(2))}>{tr("重新吸附","Snap again")}</button>
      <button data-zero="" onClick={db.resetDraftPosition}>{tr("全部归零","Reset all")}</button>
    </div></>:<span>{tr("正在读取…","Loading…")}</span>}
  </div>;
}
