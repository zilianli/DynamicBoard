import React,{useState} from "react";
import {useValue} from "cs2/api";
import {dbActions as db,LANGUAGE_NAMES,signLighting$,tr,uiLanguageSetting$} from "bindings";
import mod from "mod.json";
import {Flow,stepNames,menuNames,backText} from "./steps";
import {walkthrough,controls,reference} from "./guideText";
import undo from "./icons/DynamicBoardUndo.svg";
import menuStreet from "./icons/DynamicBoardGuide-menu-street.svg";
import menuBoard from "./icons/DynamicBoardGuide-menu-board.svg";
import menuEdit from "./icons/DynamicBoardGuide-menu-edit.svg";
import placeStreet from "./icons/DynamicBoardGuide-place-street.svg";
import placeBoard from "./icons/DynamicBoardGuide-place-board.svg";
import styleStreet from "./icons/DynamicBoardGuide-style-street.svg";
import styleBoard from "./icons/DynamicBoardGuide-style-board.svg";
import positionStreet from "./icons/DynamicBoardGuide-position-street.svg";
import positionBoard from "./icons/DynamicBoardGuide-position-board.svg";
import street from "./icons/DynamicBoardGuide-street.svg";
import stand from "./icons/DynamicBoardGuide-stand.svg";
import hang from "./icons/DynamicBoardGuide-hang.svg";
import platform from "./icons/DynamicBoardGuide-platform.svg";
import hall from "./icons/DynamicBoardGuide-hall.svg";
import auto from "./icons/DynamicBoardGuide-auto.svg";
import s from "./guide.module.scss";

const scenes=[
  [menuStreet,placeStreet,styleStreet,positionStreet],
  [menuBoard,placeBoard,styleBoard,positionBoard],
  [menuEdit,placeBoard,styleBoard,positionBoard]
];

function Walkthrough({language,kind}:{language:number;kind:number}){
  const text=walkthrough[language],types=menuNames(),names=stepNames(kind!==0);
  const body=kind===2?text.edit:[...(kind===0?text.street:text.board),text.finish];
  const captions=[text.start(types[kind]),...body];
  return <div className={s.steps}>
    {names.map((name,i)=><div key={i} data-guide-step={i+1} className={s.step}>
      <div className={s.scene}>
        <div className={s.illustration}>
          <img src={scenes[kind][i]} alt=""/>
          {i===0&&<>
            {types.map((label,j)=><div className={s.item} key={j} style={{top:(13+j*32)/1.4+"%"}}>{label}</div>)}
            <div className={s.first}>{"1 "+name+" ▲"}</div>
          </>}
        </div>
      </div>
      <div className={s.stepName}>{(i+1)+" "+name}</div>
      <div className={s.caption}>{captions[i]}</div>
    </div>)}
  </div>;
}

function Shortcuts({language}:{language:number}){
  const t=controls[language],[left,right,wheel,step]=t.keys;
  const pairs:[string[],string][]=[
    [[left],t.mouse[0]],[[right],t.mouse[1]],[["Esc"],t.mouse[2]],[[tr("撤销","Undo")],t.mouse[3]],
    [["Shift",wheel],t.rotate[0]],[["Alt",wheel],t.height[0]],
    [["PgUp","PgDn"],t.height[1]],[["Alt","← →"],t.depth],
    [[step],t.fold],[["Alt","Q / E"],t.rotate[1]],
    [["Alt","Shift","B"],t.toggle],[["Alt","PgUp","PgDn"],t.height[1]]
  ];
  return <div className={s.keys}>
    {pairs.map(([caps,action],i)=><div key={i} data-guide-key={i}>
      <div className={s.command}>
        {i===3&&<img src={undo} alt=""/>}
        {caps.map(cap=><span key={cap} className={cap===step?undefined:s.key}>{cap}</span>)}
      </div>
      <div className={s.action}>{action}</div>
    </div>)}
  </div>;
}

const examples=[street,stand,hang,platform,hall,auto];
function Signs({language}:{language:number}){
  return <div className={s.signs}>
    {reference[language].signs.map(([title,body],i)=><div key={i} data-guide-subject={i}>
      <div className={s.card}>
        <img className={i<3?s.sign:s.preset} src={examples[i]} alt=""/>
        <div className={s.explanation}>
          <div className={s.subtitle}>{title}</div>
          <div className={s.caption}>{body}</div>
        </div>
      </div>
    </div>)}
  </div>;
}

function Warnings({language}:{language:number}){
  return <div className={s.warnings}>
    {reference[language].warnings.map(([title,body],i)=><div key={i} data-guide-warning={i}>
      <div className={s.warning}>
        <div className={s.subtitle}>{title}</div>
        <div className={s.caption}>{body}</div>
      </div>
    </div>)}
  </div>;
}

function Settings({language}:{language:number}){
  const [signs,shadow,version]=controls[language].settings;
  const lighting=useValue(signLighting$),setting=useValue(uiLanguageSetting$);
  return <div className={s.settings}>
    <div>
      <div className={s.label}>{tr("面板语言","UI language")}</div>
      <div className={s.languages}>
        {LANGUAGE_NAMES.map((name,i)=><div key={i}>
          <button data-guide-language={i} aria-pressed={i===setting}
            onClick={()=>db.setUiLanguage(i)}>{name||tr("自动","Auto")}</button>
        </div>)}
      </div>
    </div>
    <div>
      <div className={s.label}>{signs}</div>
      <div className={s.shadows}>
        <span>{shadow}</span>
        {[tr("开","On"),tr("关","Off")].map((name,i)=><button key={i}
          data-guide-shadow={i} aria-pressed={lighting===i} onClick={()=>db.setSignLighting(i)}>{name}</button>)}
      </div>
      <div className={s.label}>{version}</div>
      <div>{tr("造标牌","Dynamic Boards")+" "+mod.version}</div>
    </div>
  </div>;
}

type Props={flow:Flow;language:number;kind:number;close:()=>void};
export function Instructions({flow,language,kind,close}:Props){
  const [topic,select]=useState(0),[type,choose]=useState(kind);
  const {topics}=walkthrough[language];
  const narrow=typeof window!=="undefined"&&window.innerWidth<window.innerHeight*1.5;
  return <div className={s.guide} data-instructions="" data-guide-narrow={narrow}
    onMouseDown={event=>{
      // Leave the editor's focused input and selection intact behind the guide.
      event.preventDefault();
      if(event.button===2){event.stopPropagation();close();}
    }}>
    <div className={s.nav}>
      {topics.map((label,i)=><button key={i} data-guide-topic={i} aria-pressed={i===topic}
        onClick={()=>select(i)}>{label}</button>)}
    </div>
    <div className={s.page}>
      <div className={s.heading}>
        <span>{topics[topic]}</span><div className={s.spacer}/>
        {topic===0&&menuNames().map((name,i)=><button key={i} data-guide-kind={i} aria-pressed={i===type}
          onClick={()=>choose(i)}>{name}</button>)}
        {topic===1&&<div className={s.back}>{backText(flow.dragging?"canceldrag":flow.back)}</div>}
      </div>
      {topic===0&&<Walkthrough language={language} kind={type}/>}
      {topic===1&&<Shortcuts language={language}/>}
      {topic===2&&<Signs language={language}/>}
      {topic===3&&<Warnings language={language}/>}
      {topic===4&&<Settings language={language}/>}
    </div>
  </div>;
}
