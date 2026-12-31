import React from "react";
import {useValue} from "cs2/api";
import {Tooltip} from "cs2/ui";
import {dbActions as db,tr,appearanceJson$,placementWallWidth$,placementSize$,placementMount$,statusLabel,dataLabel} from "bindings";
import {routeKey,BoardEditor} from "./useBoardEditor";
import {AppearancePicker,defaults,signKind} from "./AppearancePicker";
import {previewFrame,previewRows,rowPaint,NationalRow,isNational,isPortraitQueue,PortraitQueue} from "./DockPreview";
import {AreaPreview} from "./Studio";
import {StreetPreview} from "./StreetArm";
import {BoardSample} from "./PresetCover";
import {WallSizes} from "./WallSizes";
import s from "./steps.module.scss";
import p from "./window.module.scss";

type Props={editor:BoardEditor;drag:React.MutableRefObject<null|(()=>void)>};
function Label({value}:{value:string}){
  return <Tooltip tooltip={value}><span className={p.name}>{value}</span></Tooltip>;
}
function Poster({value}:{value:string}){
  // Gameface cannot reliably wrap an unbroken word. Native posters have a
  // 61-byte budget. Limit the preview while an overlong draft is being fixed.
  const [title,...sub]=value.split("|");
  const lines=[title,sub.join("|")].flatMap(v=>{
    const chars=Array.from(v.trim().slice(0,100)),parts:string[]=[];
    for(let i=0;i<chars.length;i+=20)parts.push(chars.slice(i,i+20).join(""));
    return parts;
  });
  return <Tooltip tooltip={value}><div className={p.poster}>
    {lines.slice(0,5).map((text,i)=><span key={i}>{text}</span>)}
  </div></Tooltip>;
}
function Face({editor:e,drag,shape:armShape}:Props & {shape:number}){
  const sign=e.current,info=sign?.infoBoard,live=e.flow.step===3;
  const colors=sign||e.flow.colors,primary=colors?.primaryColor||"#F0FBFF",bg=colors?.bgColor||"#101C2C";
  if(live && e.stopPage==="layout")return <AreaPreview editor={e} drag={drag}/>;

  const choose=(id:string)=>{if(live && !e.dialog)e.flush(()=>{
    if(e.street)e.setArmKey(id);else e.setRouteKey(id);
    e.setStopPage(e.street?"targets":"stops");
  });};
  if(e.street)return <StreetPreview editor={e} shape={sign?.streetShape??armShape} choose={choose}/>;
  const detailed=!!sign && (isNational(sign.layoutPreset)||isPortraitQueue(sign));
  const rows=sign?previewRows(sign,Math.min(sign.previewSlots||5,detailed?3:5)):[];
  const station=sign?(info?.customStationName||info?.stationName||tr("待绑定站点","Select a stop")):tr("中央站","Central");
  const poster=sign?.playbackMode && e.stopPage==="playback"?e.field("setPosters",e.poster).value:
    sign?.playbackMode===2?(sign.poster1||sign.poster2||sign.poster3):"";
  const selected=e.routes.find(r=>routeKey(r)===e.routeKey)??e.routes[0];
  const frame=sign?previewFrame(sign):{};
  return <div className={p.face} style={{...frame,backgroundColor:bg,color:primary}}>
    <div className={p.destination} style={{backgroundColor:colors?.headerBgColor||"#143762",color:colors?.headerTextColor}}>
      <Label value={poster?sign?.headerSubtitle||tr("城市公告","City news"):station}/>
      {!poster && sign?.headerSubtitle && <Label value={sign.headerSubtitle}/>}
    </div>
    <div className={p.services} data-detail={detailed}>
      {poster?<Poster value={poster}/>:sign?rows.length?rows.map((row,i)=>{
        const id=routeKey(row),ink=rowPaint(sign,row,i,rows.length);
        const inner=isNational(sign.layoutPreset)?<NationalRow sign={sign} slot={i} row={row}/>:
          isPortraitQueue(sign)?<PortraitQueue row={row} secondary={ink.secondary}/>:<>
            <span className={p.code} style={{borderLeftColor:row.color}}>{row.line}</span>
            <Label value={row.dest}/><span style={{color:ink.secondary}}>{statusLabel(row.status||"运行中")}</span>
          </>;
        const style={color:ink.color,backgroundColor:ink.backgroundColor||bg};
        return live?<button key={i} className={p.service} style={style} data-preview-row={i}
          aria-pressed={e.stopPage==="stops" && !!selected && routeKey(selected)===id}
          onClick={()=>choose(id)}>{inner}</button>:<div className={p.service} style={style} key={i}>{inner}</div>;
      }):<span>{info?.emptyPrompt?dataLabel(info.emptyPrompt):tr("暂无匹配线路","No matching services")}</span>:null}
    </div>
    {sign?.enableScrollZone && sign.scrollNotice && <div className={p.ticker} style={{backgroundColor:sign.scrollBgColor,color:sign.scrollTextColor}}>
      <Label value={sign.scrollNotice}/></div>}
  </div>;
}

export function PreviewColumn({editor:e,drag,narrow,inbox}:Props & {narrow:boolean;inbox:boolean}){
  const width=useValue(placementWallWidth$);
  const mount0=useValue(placementMount$),size0=useValue(placementSize$),raw=useValue(appearanceJson$);
  const sign=e.current,size=sign?.size??size0,mount=size===3?2:sign?.mount??mount0;
  let a=defaults;
  try{a={...defaults,...(sign||JSON.parse(raw))};}catch{}
  const kind=signKind(e.street,mount);
  const sizeChange=sign?db.setSelectedBoardSize:db.setPlacementSize;
  const mountChange=sign?db.setSelectedMount:db.setPlacementMount;
  const picking=e.flow.existing&&!sign;
  const apply=(next:typeof a)=>e.flush(()=>db.setAppearance(next));
  const selectable=e.flow.step===3 && e.stopPage!=="presets" && e.stopPage!=="layout" && (e.street?sign?.targets?.length:
    sign?.infoBoard?.rows?.length && sign.playbackMode!==2 && !(e.stopPage==="playback"&&sign.playbackMode));
  const presetView=!e.street && e.stopPage==="presets";
  const sample=presetView && (!inbox || !sign);
  const hint=sample?tr("样式示例","Style sample"):presetView?tr("当前牌面","Current board"):
    selectable?tr("点一行就改它","Select a row to edit"):tr("预览","Preview");
  const mode=kind==="arm"?tr("街牌","Street"):mount===1?tr("贴墙","Wall"):mount===3?tr("吊装","Hang"):tr("立式","Stand");
  return <div className={p.preview} data-preview="">
    <div className={s.row}><span className={s.title}>{mode+(e.street?"":" · "+tr("信息牌","Board"))}</span>
      <span className={s.grow}/><span className={s.muted} data-preview-hint="">{hint}</span></div>
    <div className={p.screen} data-screen="">
      {picking?<span className={s.muted}>{tr("点击蓝色标记或标牌进行编辑","Click a blue marker or sign to edit.")}</span>:
        sample?<BoardSample editor={e} appearance={a} mount={mount} size={size} narrow={narrow}/>:
        <Face editor={e} drag={drag} shape={a.streetShape}/>}
    </div>
    {!picking && (e.street?<div className={p.street}>
      <div className={s.row}><span>{tr("外形","Shape")}</span><AppearancePicker kind="arm" appearance={a} apply={apply}/></div>
      {e.flow.step===3?<div className={s.row}><span>{tr("排法","Layout")}</span>
        <div role="group">{[tr("单行","One row"),tr("双行分隔","Split"),tr("仅地名","Name only")].map((label,i)=>
          <button key={i} data-street-layout={i} aria-pressed={i===(sign?.streetLayout||0)} onClick={()=>e.flush(()=>db.setStreetLayout(i))}>{label}</button>)}</div>
      </div>:<div className={s.muted}>{tr("放好后可设置排法和颜色","Set layout and colors after placement")}</div>}
    </div>:<div className={p.dimensions}>
      <div className={p.sizing}>
        <div className={s.row}>
          <span>{tr("类别","Type")}</span>
          {[tr("竖版","Tall"),tr("贴墙","Wall"),tr("立式","Stand"),tr("吊装","Hang")].map((label,i)=>
            <button key={i} data-mount={i} aria-pressed={i===(size===3?0:mount)} onClick={()=>e.flush(()=>i===0?sizeChange(3):mountChange(i))}>{label}</button>)}
          {mount===2?<span/>:<button data-border="" aria-pressed={a.showFrame} onClick={()=>e.flush(()=>db.setAppearance({...a,showFrame:!a.showFrame}))}>{tr("边框","Frame")}</button>}
        </div>
        <div className={s.row}>
          <WallSizes editorRow key={[sign?.entityIndex,sign?.entityVersion,mount,size].join("/")} mount={mount} size={size}
            widthCm={sign?sign.wallWidthCm||0:width} setSize={n=>e.flush(()=>sizeChange(n))}
            setWidth={cm=>e.flush(()=>sign?db.setSelectedWallWidth(cm):db.setPlacementWallWidth(cm))}/>
        </div>
      </div>
      <AppearancePicker kind={kind} appearance={a} separateBorder apply={apply}/>
    </div>)}
  </div>;
}
