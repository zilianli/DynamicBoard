import React,{useRef} from "react";
import {useValue} from "cs2/api";
import {dbActions as db,tr,snapRoadEdge$} from "bindings";
import type {BoardEditor} from "./useBoardEditor";
import {stepWidths,stepNames,backText,mainButton,mainGate,barWidths,prompt,tier} from "./steps";
import {shortBack} from "./shortBack";
import s from "./steps.module.scss";
import undo from "./icons/DynamicBoardUndo.svg";

type BarProps={editor:BoardEditor;language:number;aspect:number;folded:boolean;fold:()=>void;guide:boolean;help:()=>void;onClose:()=>void};
export function StepBar({editor:e,language,aspect,folded,fold,guide,help,onClose}:BarProps){
  const f=e.flow,board=!!f.kind,slim=aspect<1.5;
  // width / min(width / 1920, height / 1080), including 16:10.
  const level=tier(Math.max(1920,aspect*1080)*.92,barWidths[language]||barWidths[1]);
  const guard=useRef(mainGate()).current;
  const ticket=guard.enter([f.session,f.revision,f.index,f.version,f.step].join("/"),Date.now());
  const names=stepNames(board),slots=stepWidths[language]||stepWidths[1];
  const snap=useValue(snapRoadEdge$);
  const missing=f.placed && !e.current;
  const main=guide?{text:tr("知道了","Got it"),go:help}:
    e.dialog?{text:tr("请先确认或取消","Confirm or cancel")}:missing?{text:tr("正在读取…","Loading…")}:
    e.invalid && !e.tooLong && !e.overlap?{text:tr("请修正输入","Check the input")}:
    mainButton(f,board,e.tooLong,e.overlap);
  const locate=!guide && f.step===3 && e.invalid && !missing && !e.dialog;
  const action=locate?e.showIssue:main.go;
  const back=guide?"help":f.dragging?"canceldrag":f.back;
  const full=back==="help"?tr("右键：关闭说明","Right-click: close help"):backText(back);
  const label=language<=2?full:shortBack(language,back);
  return <div className={s.bar} data-bar="" data-tier={level} data-language={language} data-slim={slim}>
    {names.map((name,i)=>{
      const n=i+1,current=n===f.step,visited=n<=f.reached;
      const text=n+" "+name+(current&&n!==2?(folded===(n!==1)?" ▲":" ▼"):"");
      const w=slim&&language<=2?98:slots[i];
      return <button data-step={n} data-done={n<f.step} key={n} style={{width:w+"rem"}} aria-label={n+" "+name} aria-pressed={current}
        disabled={!visited || (!current && (!!e.dialog || missing||f.dragging||e.invalid))}
        aria-expanded={current&&n!==2?!folded:undefined}
        onClick={()=>{
          if(guide)return;
          if(current){if(n!==2)fold();return;}
          e.flush(()=>db.goStep(n));
        }}>{n<f.step&&<span className={s.tick}>✓</span>}<span>{text}</span></button>;
    })}
    <i className={s.divider}/>
    <span data-prompt="" className={s.grow+" "+(f.gone?s.error:s.hint)}>
      {guide?tr("使用说明","Help")+" · "+tr("造标牌","Dynamic Boards"):prompt(f,snap,level>0)}</span>
    <i className={s.divider}/>
    {level!==3 && <span className={s.right} data-back="" title={full}>{label}</span>}
    <button data-undo="" className={s.icon} title={tr("撤销","Undo")} aria-label={tr("撤销","Undo")}
      disabled={guide||!e.canUndo||f.dragging||missing} onClick={e.undo}><img src={undo} alt=""/></button>
    <button data-help="" className={s.icon} aria-pressed={guide} aria-label={tr("操作说明","Help")} onMouseDown={ev=>ev.preventDefault()} onClick={help}>?</button>
    <button data-close="" className={s.icon} aria-label={tr("关闭","Close")} onClick={guide?help:onClose}>×</button>
    <button data-main="" className={s.main} disabled={!action} onClick={event=>{
      if(!action || event.detail>1)return;
      if(guide){help();return;}
      if(locate){if(folded)fold();e.showIssue();return;}
      if(!guard.ready(ticket,Date.now()))return;
      e.flush(()=>{if(guard.accept(ticket,Date.now()))action();});
    }}>{main.text}</button>
  </div>;
}
