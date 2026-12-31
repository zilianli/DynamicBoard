import React from "react";
import {Tooltip} from "cs2/ui";
import {CoverFields,tr} from "bindings";
import {armArrow,caption} from "./TargetsStep";
import type {BoardEditor} from "./useBoardEditor";
import s from "./cover.module.scss";
import panel from "./steps.module.scss";

export function grayBar(width:string,height:number,bg:string){
  const hex=parseInt(bg.slice(1),16);
  const light=(hex>>16)*.3+(hex>>8&255)*.59+(hex&255)*.11>140;
  return <div data-gray="" className={s.band} style={{width,height:height+"rem",backgroundColor:light?"#6B7580":"#A3ADB7"}}/>;
}

type ArmProps={height:number;right:boolean;shape:number;layout:number;frame:string;bg:string;children:React.ReactNode};
function Arm({height:h,right,shape,layout,frame,bg,children}:ArmProps){
  // Half of a rotated square. Its diagonal equals the full arm height.
  const side=h*Math.SQRT1_2,arrow=shape===1,round=shape===2;
  const tip=arrow&&<div className={s.tip} data-tip="" style={{width:h/2+"rem"}}>
    <div style={{width:side+"rem",height:side+"rem",top:(h-side)/2+"rem",
      [right?"left":"right"]:-side/2+"rem",backgroundColor:bg,borderColor:frame,
      borderWidth:right?"2rem 2rem 0 0":"0 0 2rem 2rem"}}/>
  </div>;
  return <div className={s.arm} data-arm-shape={shape} data-layout={layout} style={{height:h+"rem"}}>
    {!right&&tip}
    <div className={s.plank} data-arm-body="" style={{backgroundColor:bg,borderColor:frame,
      borderWidth:arrow?(right?"2rem 0 2rem 2rem":"2rem 2rem 2rem 0"):undefined,
      borderRadius:round?(right?"0 18rem 18rem 0":"18rem 0 0 18rem"):0,padding:round?"0 13rem":"0 8rem"}}>
      {children}
    </div>
    {right&&tip}
  </div>;
}

export function StreetPost({item:p,shape,count,dense}:{item:CoverFields&{bg:string;text:string};shape:number;count:number;dense:boolean}){
  const h=count===3?(dense?31:36):(dense?24:30),layout=p.streetLayout||0;
  return <div className={s.post}>
    <div className={s.pole}/>
    {Array.from({length:count},(_,i)=>{
      const right=i%2===0;
      return <div key={i} className={s.branch} style={{justifyContent:right?"flex-end":"flex-start"}}>
        <Arm right={right} height={h} bg={p.bg} frame={p.frameColor||p.text} shape={shape} layout={layout}>
          {layout===1?<div className={s.stack}>
            {grayBar("62%",5,p.bg)}
            <div className={s.rule} style={{backgroundColor:p.accentColor||p.text}}/>
            {grayBar("30%",4,p.bg)}
          </div>:layout===2?<div className={s.stack}>{grayBar("60%",7,p.bg)}</div>:
            <>{grayBar("46%",7,p.bg)}<div className={s.spacer}/>{grayBar("18%",5,p.bg)}</>}
        </Arm>
      </div>;
    })}
  </div>;
}

export function StreetPreview({editor:e,shape,choose}:{editor:BoardEditor;shape:number;choose:(id:string)=>void}){
  const sign=e.current,arms=sign?.targets,live=e.flow.step===3,colors=sign||e.flow.colors;
  const selected=arms?.find(a=>a.armKey===e.armKey)??arms?.[0],layout=colors?.streetLayout||0;
  const height=layout===1?38:36;
  const sample=[tr("中央站","Central"),tr("往市区方向","Downtown"),tr("换乘大厅","Concourse"),
    tr("1号站台","Platform 1"),tr("2号站台","Platform 2"),tr("市立医院","Hospital")];
  return <div className={s.previewArms}>
    {arms && !arms.length && <span className={panel.muted}>{tr("在地图上添加目的地后，这里会显示指路臂。","Pick a destination on the map to see its sign arm.")}</span>}
    {Array.from({length:arms?arms.length:sample.length},(_,i)=>{
      const a=arms?.[i],name=a?(a.customLabel||a.name):sample[i],custom=a?.useCustom;
      const bg=custom?a!.bgColor:colors?.bgColor||"#101C2C",text=custom?a!.textColor:colors?.primaryColor||"#F0FBFF";
      const distance=<span className={s.distance} style={{color:custom?a!.distanceColor:colors?.secondaryColor||text}}>{a?a.distance:(320+i*102)+" m"}</span>;
      const title=<Tooltip tooltip={name}><span style={{color:text}}>{caption(name,layout===0?10:16)}</span></Tooltip>;
      const row=<Arm shape={shape} right height={height} bg={bg} layout={layout}
        frame={live&&selected===a?"#4AC0F0":colors?.frameColor||"#264155"}>
        {e.images[i]?<img src={e.images[i]} alt={name}/>:layout===1?
          <div className={s.stack}><div className={s.line} style={{borderColor:colors?.accentColor||text}}>{title}</div>{distance}</div>:
          layout===2?<div className={s.stack}>{title}</div>:<>
            <span className={s.mark} style={{color:text}}>{a?armArrow(a.directionMode,a.dirLabel):["↑","←","→"][i%3]}</span>
            {title}<div className={s.spacer}/>{distance}
          </>}
      </Arm>;
      return live&&a?<button key={a.armKey} data-preview-row={i} aria-pressed={selected===a}
        style={{height:height+"rem",borderWidth:0,padding:0,backgroundColor:"transparent"}} onClick={()=>choose(a.armKey)}>{row}</button>:
        <React.Fragment key={i}>{row}</React.Fragment>;
    })}
  </div>;
}
