import React from "react";
import {useValue} from "cs2/api";
import {Tooltip} from "cs2/ui";
import {dbActions as db,tr,appearanceJson$,placementWallWidth$,placementSize$,placementMount$,snapRoadEdge$,allowAnarchy$,underground$,previewElevation$} from "bindings";
import type {BoardEditor} from "./useBoardEditor";
import {menuNames} from "./steps";
import {AppearancePicker,defaults} from "./AppearancePicker";
import {WallSizes} from "./WallSizes";
import s from "./steps.module.scss";
import street from "./icons/DynamicBoardGuide-street.svg";
import board from "./icons/DynamicBoardGuide-board.svg";
import edit from "./icons/DynamicBoardGuide-edit.svg";

export function StartMenu({editor:e}:{editor:BoardEditor}){
  return <div className={s.menu} data-menu="">
    {menuNames().map((label,i)=>
      <button key={i} data-kind={i} aria-pressed={false}
        onClick={()=>e.flush(()=>i===2?db.pickExisting(true):db.setMode(i+1))}>
        <span>{label}</span><img src={[street,board,edit][i]} alt=""/>
      </button>)}
  </div>;
}

export function PlacementTools({editor:e}:{editor:BoardEditor}){
  const width=useValue(placementWallWidth$);
  const size=useValue(placementSize$),mount=useValue(placementMount$),raw=useValue(appearanceJson$);
  const snap=useValue(snapRoadEdge$),indoor=useValue(allowAnarchy$),underground=useValue(underground$);
  const height=useValue(previewElevation$);
  let appearance=defaults;
  try{appearance={...defaults,...JSON.parse(raw)};}catch{}
  const option=(label:string,active:boolean,update:(value:boolean)=>void)=>
    <button aria-label={label} aria-pressed={active} onClick={()=>update(!active)}>{label}</button>;
  return <div className={s.strip} data-strip="">
    {e.street?<><span>{tr("外形","Shape")}</span><AppearancePicker kind="arm" appearance={appearance}/></>:<>
      <span>{tr("类别","Type")}</span>
      {[tr("竖版","Tall"),tr("贴墙","Wall"),tr("立式","Stand"),tr("吊装","Hang")].map((label,i)=>
        <button key={i} data-mount={i} aria-pressed={i===(size===3?0:mount)}
          onClick={()=>i===0?db.setPlacementSize(3):db.setPlacementMount(i)}>{label}</button>)}
      <i className={s.divider}/><span>{tr("尺寸","Size")}</span>
      <WallSizes key={mount+"/"+size} mount={mount} size={size} widthCm={width}
        setWidth={db.setPlacementWallWidth} setSize={db.setPlacementSize}/>
    </>}
    <i className={s.divider}/>
    <div data-toggles="">
      {option(tr("吸附","Snap"),snap,db.setSnapRoadEdge)}
      {option(tr("室内穿透","Allow clipping"),indoor,db.setAllowAnarchy)}
      {option(tr("地下视图","Underground"),underground,db.setUnderground)}
    </div>
    {e.flow.hasOffsets && <Tooltip tooltip={tr("高度","Height")+" · "+height.toFixed(2)+" m"}>
      <button data-reset="" onClick={db.resetPreviewOffsets}>{tr("重置微调","Reset position")}</button>
    </Tooltip>}
  </div>;
}
