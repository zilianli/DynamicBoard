import React,{useEffect,useRef,useState} from "react";
import {Tooltip} from "cs2/ui";
import {tr,dbActions as db} from "bindings";
import s from "./steps.module.scss";

type Props={editorRow?:boolean;mount:number;size:number;widthCm:number;setSize:(n:number)=>void;setWidth:(cm:number)=>void};
const standard=[120,200,360,0,1000,2500];

export function parseWidth(raw:string){
  const text=raw.trim().replace(",",".");
  if(!/^(?:\d{1,2}(?:\.\d{1,2})?|\.\d{1,2})$/.test(text))return 0;
  const cm=Math.round(Number(text)*100);
  return cm>=30&&cm<=5000?cm:0;
}

export function WallSizes({editorRow,size,mount,widthCm,setWidth,setSize}:Props){
  const wall=mount===1&&size!==3;
  const active=wall&&widthCm>0;
  const start=active?widthCm:standard[size];
  const [draft,edit]=useState<string|null>(null);
  const focused=useRef(false);
  function release(){
    if(focused.current){focused.current=false;db.setTextInputFocused(false);}
  }
  useEffect(()=>release,[]);
  const label=tr("自由缩放 · 宽度","Free scale · width")+" 0.30–50 m";
  const scale=wall?<Tooltip tooltip={label}><button data-free-size="" aria-label={label}
      aria-pressed={active} onClick={()=>edit((start/100).toFixed(2))}>
      {active?(widthCm/100).toFixed(2)+" m":tr("缩放","Scale")}</button></Tooltip>:null;
  if(!wall||draft===null)return <>
    {editorRow&&(scale||<span>{tr("尺寸","Size")}</span>)}
    {["S","M","L","XL","XXL"].map((text,i)=>{
      const n=[0,1,2,4,5][i];
      return <button key={n} data-size={n} disabled={size===3} aria-pressed={!active&&size===n}
        onClick={()=>setSize(n)}>{text}</button>;
    })}
    {!editorRow&&scale}
  </>;
  const cm=parseWidth(draft);
  function finish(save:boolean){
    if(save&&!cm)return;
    release();edit(null);
    if(save)setWidth(cm);
  }
  const step=(delta:number)=>edit((Math.min(5000,Math.max(30,(cm||start)+delta))/100).toFixed(2));
  return <div data-wall-input="" className={s.widthEdit}>
    <button aria-label="−0.1 m" disabled={cm===30} onClick={()=>step(-10)}>−</button>
    <input value={draft} aria-label={label} aria-invalid={!cm} onChange={ev=>edit(ev.target.value)}
      onFocus={()=>{focused.current=true;db.setTextInputFocused(true);}} onBlur={release}
      onKeyDown={ev=>{
        if(ev.key==="Enter"||ev.key==="Escape"||ev.keyCode===13||ev.keyCode===27){
          ev.preventDefault();ev.stopPropagation();finish(ev.key==="Enter"||ev.keyCode===13);
        }
      }}/>
    {!!cm&&<span>m</span>}
    <button aria-label="+0.1 m" disabled={cm===5000} onClick={()=>step(10)}>+</button>
    {cm?<button data-width-apply="" aria-label={tr("应用","Apply")} onClick={()=>finish(true)}>✓</button>:
      <span className={s.error}>0.30–50 m</span>}
    <button aria-label={tr("取消","Cancel")} onClick={()=>finish(false)}>×</button>
  </div>;
}
