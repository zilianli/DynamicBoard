import {tr,trf,presetLabel,statusLabel,dataLabel} from "bindings";
import React from "react";
import p from "./pick.module.scss";
import {TransitRowDto, SelectedSignDto, PresetSummaryDto, dbActions} from "bindings";
import s from "./DynamicBoardPanel.module.scss";

export const boardLayoutSize = (size:number) => size===4 || size===5 ? 2 : size;
export const isWideBoard = (size:number) => size===1 || boardLayoutSize(size)===2;

export const isPortraitQueue = (sign:SelectedSignDto) =>
  sign.mode===1 && sign.size===3 && sign.layoutPreset===4;

// 5 China, 6 Germany, 7 France, 8 Italy.
export const isNational = (layout:number) => layout>=5 && layout<=8;

function queueRank(row:Pick<TransitRowDto,"status">) {
  return row.status==="正在上下客" ? 0 : row.status==="即将进站" ? 1 : 2;
}

const compact=(v:string,n:number)=>Array.from(v).length>n?Array.from(v).slice(0,n-1).join("")+"…":v;

// The game ignores data URLs. Use the board bindings, including
// route order and queue priorities, while an external texture is unavailable.
function CompactServices({sign}:{sign:SelectedSignDto}){
  const info=sign.infoBoard;
  const national=isNational(sign.layoutPreset),portrait=isPortraitQueue(sign);
  const platform=sign.panelLayout?.startsWith("P") || (sign.panelLayout?.startsWith("A") && !!sign.autoSingle);
  const rows=previewRows(sign,Math.min(sign.previewSlots||2,national||portrait||platform?1:2));
  if(!rows.length)return <span>{compact(info?.emptyPrompt?dataLabel(info.emptyPrompt):tr("暂无匹配线路","No matching services"),23)}</span>;
  return <>{rows.map((row,i)=>{
    const ink=rowPaint(sign,row,i,rows.length);
    const status=statusLabel(row.status || "运行中");
    if(national)return <div key={i} data-national={sign.layoutPreset} style={{width:"100%",height:"42rem",lineHeight:"18rem"}}>
      <NationalRow sign={sign} row={row} slot={i}/>
    </div>;
    if(portrait)return <div key={i} data-queue="" style={{color:ink.color,width:"100%"}}>
      <PortraitQueue row={row} secondary={ink.secondary}/>
    </div>;
    return <div key={i} style={{display:"flex",flexDirection:"row",alignItems:"center",justifyContent:"space-between",
      color:ink.color,backgroundColor:ink.backgroundColor,width:"100%",height:"20rem",fontSize:"12rem",padding:"0 4rem"}}>
      <span style={{borderLeft:"4rem solid "+row.color,paddingLeft:"4rem"}}>{compact(row.line || "—",5)}</span>
      <span title={row.dest}>{compact(row.dest,13)}</span>
      <span style={{color:ink.secondary}}>{compact(status,9)}</span>
    </div>;
  })}</>;
}

export function CompactFace({editor:e,item,appearance,mount}:{
  editor:Pick<import("./useBoardEditor").BoardEditor,"current"|"street"|"images"|"flow">;
  item?:PresetSummaryDto;appearance?:import("bindings").Appearance;mount?:number;
}){
  const sign=e.current,arm=sign?.targets?.[0],info=sign?.infoBoard;
  const screen=e.images[0],colors=sign || e.flow?.colors;
  const a=sign || appearance;
  const stand=mount===2;
  const frame=e.street?{borderRadius:a?.streetShape===2?"16rem":"4rem"}:sign?previewFrame(sign):
    {border:(stand?(a?.standStyle===1?2:6):a?.showFrame?4:0)+"rem solid "+(colors?.frameColor || "#B7CBD9"),
      borderRadius:!stand && a?.panelShape?"12rem":"0rem"};
  const poster=sign?.playbackMode===2?(sign.poster1 || sign.poster2 || sign.poster3 || ""):"";
  const [first,...rest]=poster.split("|"),second=rest.join("|").trim();
  const title=e.street?(arm?.customLabel || arm?.name || tr("中央站","Central")):
    poster?(sign?.headerSubtitle || tr("城市公告","City news")):
    (info?.customStationName || info?.stationName || tr("中央站","Central"));
  const ad=sign?.panelLayout && !sign.panelLayout.endsWith(";-")?sign.ads?.find(Boolean):"";
  const ticker=sign?.enableScrollZone?sign.scrollNotice:"";
  const note=[ticker,ad].filter(Boolean).map(v=>compact(v!,12)).join(" · ");
  return <div data-compact-face="" style={{...frame,display:"flex",flexDirection:"column",alignItems:"center",
    minHeight:0,flexGrow:1,flexBasis:0,justifyContent:"center",backgroundColor:arm?.useCustom?arm.bgColor:colors?.bgColor || item?.bg || "#141B22",
    color:arm?.useCustom?arm.textColor:colors?.primaryColor || item?.text}}>
    {screen && !screen.startsWith("data:")?<img style={{width:"100%",height:"100%"}} src={screen} alt={tr("标牌预览","Sign preview")}/>:<>
      <div style={{fontSize:"20rem",lineHeight:"28rem",fontWeight:700,textAlign:"center",width:"100%",
        backgroundColor:e.street?undefined:colors?.headerBgColor || item?.header,color:e.street?undefined:colors?.headerTextColor}}>
        {compact(title,14)+(e.street && a?.streetShape===1?" →":"")}
      </div>
      {e.street?arm && sign?.streetLayout!==2 && <span style={{color:arm.useCustom?arm.distanceColor:sign?.secondaryColor}}>{arm.distance}</span>:
        poster?<><span>{compact(first.trim() || second,22)}</span>{first.trim() && second && <span>{compact(second,22)}</span>}</>:
        sign?<CompactServices sign={sign}/>:<span>M1   09:25</span>}
      {!e.street && !poster && note && <span title={note} style={{fontSize:"12rem",lineHeight:"18rem",backgroundColor:sign?.scrollBgColor,color:sign?.scrollTextColor}}>{note}</span>}
    </>}
  </div>;
}

// Only the preview is prioritized. Preserve server order within each tier, including
// repeated route IDs and deferred directions. Never mutate the editor's row list.
export function previewRows(sign:SelectedSignDto,capacity:number) {
  const rows=sign.infoBoard?.rows || [];
  if(!(sign.layoutPreset>=4)) return rows.slice(0,capacity);
  const tiers:TransitRowDto[][]=[[],[],[]];
  for(const row of rows) tiers[queueRank(row)].push(row);
  return tiers[0].concat(tiers[1],tiers[2]).slice(0,capacity);
}

function queueInk(row:Pick<TransitRowDto,"status">,light:boolean,secondary=false) {
  switch(queueRank(row)){
    case 0:return light?"#005830":"#43ec90";
    case 1:return light?"#7c4200":"#ffca46";
    default:return light?(secondary?"#414141":"#1c1c1c"):(secondary?"#bfbfbf":"#f5f5f5");
  }
}

function readable(ink:string, bg:number) {
  const fg=luminance(ink || "#FFFFFF");
  if ((Math.max(fg,bg)+.05)/(Math.min(fg,bg)+.05)>=3) return ink;
  return (bg+.05)/(luminance("#0A0F1C")+.05) >= 1.05/(bg+.05) ? "#0A0F1C" : "#FFFFFF";
}

export function rowPaint(sign:SelectedSignDto,row:Pick<TransitRowDto,"status">,slot:number,count:number) {
  const backgroundColor=sign.alternateRows && count>1 ? (slot%2 ? sign.evenRowColor : sign.oddRowColor) : undefined;
  const bg=luminance(backgroundColor || sign.bgColor || "#000000");
  const queue=sign.layoutPreset===4;
  const color=queue ? queueInk(row,bg>=.18) : backgroundColor ? readable(sign.primaryColor,bg) : sign.primaryColor;
  const secondary=queue ? queueInk(row,bg>=.18,true) : backgroundColor ? readable(sign.secondaryColor,bg) : sign.secondaryColor;
  return {backgroundColor,color,secondary,light:backgroundColor ? bg>.35 : sign.lightBackground};
}

// Compare white and dark badge ink using the same linear RGB weights as the baker.
function luminance(hex:string) {
  const channel=(offset:number)=>{
    const c=parseInt(hex.slice(offset,offset+2),16)/255;
    return c<=0.04045?c/12.92:Math.pow((c+0.055)/1.055,2.4);
  };
  return 0.2126*channel(1)+0.7152*channel(3)+0.0722*channel(5);
}

export function PortraitQueue({row,secondary,compact=false}:{row:TransitRowDto;secondary:string;compact?:boolean}) {
  const dest=(row.portraitDest ?? row.dest)?.trim() || "—";
  const next=(row.portraitNext ?? row.upcoming)?.trim() || "—";
  const wait=row.portraitWait || "—";
  return <div className={p.portraitQueue} style={{fontSize:"12rem",lineHeight:compact?"14rem":"18rem"}}>
    <div className={p.queueBadge}>
      <div style={{backgroundColor:row.color,color:luminance(row.color)>=0.19?"#0a0f1c":"#fff"}}>{row.line || "—"}</div>
      <div>{statusLabel(row.portraitStatus || row.status)}</div>
    </div>
    <div className={p.queueStops} title={trf("开往 {0} · 下一站 {1}","To {0} · Next {1}",dest,next)}>
      <div>{tr("开往","To")+" "+dest}</div>
      <div style={{color:secondary}}>{tr("下一站","Next")+" "+next}</div>
    </div>
    <div className={p.queueWait} title={tr("等候人数","Waiting passengers")}>
      <div style={{color:secondary}}>{tr("等候","Waiting")}</div><div>{wait}</div>
    </div>
  </div>;
}

const badgeInk=(hex:string)=>luminance(hex)>=0.19?"#0a0f1c":"#fff";

// One row of a national design: line badge, destination with the next stop, status and waiting count.
export function NationalRow({sign,row,slot,single=false}:{sign:SelectedSignDto;row:TransitRowDto;slot:number;single?:boolean}) {
  const background=(slot%2 ? sign.evenRowColor : sign.oddRowColor) || sign.bgColor;
  const bg=luminance(background || "#000000");
  const rank=queueRank(row);
  const primary=readable(sign.primaryColor,bg), secondary=readable(sign.secondaryColor,bg);
  const next=(row.portraitNext || row.upcoming || "").trim();
  const layout=sign.layoutPreset;
  const tone=rank===0 ? "#16a34a" : rank===1 ? sign.accentColor : "";
  let status:React.CSSProperties={color:tone || secondary};
  if (layout===5) {
    const fill=tone || "#64748b";
    status={backgroundColor:fill,color:badgeInk(fill),borderRadius:"10rem",padding:"1rem 7rem"};
  } else if (layout===6) {
    status=tone ? {backgroundColor:sign.accentColor,color:"#0a0f1c",padding:"2rem 6rem"} : {color:secondary};
  } else if (layout===8) {
    status={color:tone || secondary,border:"1rem solid "+(tone || secondary),borderRadius:"10rem",padding:"1rem 6rem"};
  }
  return <div className={p.nationalRow} style={{backgroundColor:background,color:primary,fontSize:single?"16rem":"12rem"}}>
    <span className={p.nationalCode} style={{backgroundColor:row.color,color:badgeInk(row.color)}}>{row.line}</span>
    <div className={p.nationalMain}>
      <div title={row.dest}>{row.dest}</div>
      {next && <div style={{color:secondary,fontSize:"12rem"}}>{tr("下一站","Next")+" · "+next}</div>}
    </div>
    <span className={p.nationalStatus} style={status}>{statusLabel(row.status)}</span>
    {row.portraitWait && <span className={p.nationalWait}>{row.portraitWait}</span>}
  </div>;
}

export function SampleFace({item:p,street}:{item:PresetSummaryDto;street:boolean}) {
  return <div className={s.tileFace} style={{backgroundColor:p.bg,color:p.text,borderTopColor:p.header}}>
    <span className={s.clip}>{tr("中央站","Central")+(street ? " →" : tr("中央站","Central")==="Central" ? " · 中央站" : " · Central")}</span>
    {!street && <div className={s.sampleLine}>
      <span>M1</span><span>09:25</span>
    </div>}
    {!street && p.category==="H" && <div className={s.sampleLine}><span>B2</span><span>09:30</span></div>}
  </div>;
}

export function Themes({items,street=false}: {items: PresetSummaryDto[];street?:boolean}) {
  return <div className={s.tiles}>
    {items.map(p => <button key={p.name} className={s.tile}
      title={trf("套用完整预设「{0}」，包括外形和配色","Apply {0}, including shape and colors",presetLabel(p))}
      onClick={() => dbActions.applyStylePreset(p.name)}>
      <SampleFace item={p} street={street}/>
      <div className={s.clip}>{presetLabel(p)}</div>
    </button>)}
  </div>;
}

// Simulate the housing separately from the screen texture and the selection glow.
export function previewFrame(sign:SelectedSignDto) {
  const stand=sign.mount===2 || sign.size===3;
  const width=stand ? (sign.standStyle===1 ? 2 : 6) : sign.showFrame ? 4 : 0;
  return {border:width+"rem solid "+(sign.frameColor || "#263744"),
    borderRadius:!stand && sign.panelShape===1 ? "12rem" : "0rem"};
}

// Use the same DTO as the inspector. No mock service data or extra simulation polling.
export function DockPreview({sign, onArm, onRoute, poster, images}: {
  images?:string[]; poster?:string; sign: SelectedSignDto; onArm:(index:number)=>void; onRoute:(row:TransitRowDto)=>void;
}) {
  const info = sign.infoBoard;
  if (sign.mode === 0) return <div className={s.arms}>
    {!sign.targets.length && <div className={s.note}>{tr("在地图上添加目的地后，这里会显示指路臂。","Pick a destination on the map to see its sign arm.")}</div>}
    {sign.targets.map((arm,i) => <button key={arm.armKey} className={s.previewArm}
      style={{backgroundColor:arm.useCustom ? arm.bgColor : sign.bgColor,
        color:arm.useCustom ? arm.textColor : sign.primaryColor,
        border:"2rem solid "+sign.frameColor, borderRadius:sign.streetShape===2 ? "16rem" : "3rem"}}
      onClick={()=>onArm(i)}>
      {images?.[i] ? <img src={images[i]} className={s.armImage} alt={arm.name}/> : <>
      <span className={s.direction}>{arm.dirLabel || String(i+1)}</span>
      <div className={s.clip} style={{textAlign:sign.streetLayout ? "center" : "left"}}>
        <div className={s.clip} style={{textAlign:sign.streetLayout ? "center" : "left"}}>{arm.customLabel || arm.name}</div>
        {sign.streetLayout===1 && <div style={{borderTop:"2rem solid "+sign.accentColor,color:arm.useCustom ? arm.distanceColor : sign.secondaryColor}}>{arm.distance}</div>}
      </div>
      {!sign.streetLayout && <span style={{color:arm.useCustom ? arm.distanceColor : sign.secondaryColor}}>{arm.distance}</span>}
      </>}
    </button>)}
  </div>;
  if (poster?.trim()) {
    const [title,...rest]=poster.split("|");
    const caption=rest.join("|").trim();
    return <div className={s.face} style={{backgroundColor:sign.bgColor,color:sign.primaryColor,...previewFrame(sign)}}>
      <div className={s.faceTitle} style={{textAlign:"center",backgroundColor:sign.headerBgColor,color:sign.headerTextColor,borderBottomColor:sign.accentColor}}>
        {sign.headerSubtitle || tr("城市公告","City news")}
      </div>
      <div className={s.clip} style={{fontSize:"20rem",fontWeight:700,textAlign:"center",margin:"30rem 12rem 12rem"}}>{title.trim() || caption}</div>
      <div className={s.clip} style={{color:sign.secondaryColor,textAlign:"center",marginBottom:"26rem"}}>{title.trim() ? caption : ""}</div>
    </div>;
  }
  return <div className={s.face} style={{backgroundColor:sign.bgColor, color:sign.primaryColor,
      ...previewFrame(sign)}}>
    <div className={s.faceTitle} style={{backgroundColor:sign.headerBgColor,color:sign.headerTextColor,borderBottomColor:sign.accentColor}}>
      <div className={s.clip}>{info?.customStationName || info?.stationName || tr("待绑定站点","Select a stop")}</div>
      {sign.headerSubtitle && <div className={s.clip}>{sign.headerSubtitle}</div>}
    </div>
    {!info?.rows.length && <div className={s.note}>{info?.emptyPrompt ? dataLabel(info.emptyPrompt) : tr("暂无匹配线路","No matching services")}</div>}
    {previewRows(sign,sign.previewSlots ?? 4).map((r,i,visible)=>{
      const {color,backgroundColor,secondary,light}=rowPaint(sign,r,i,visible.length);
      if (isNational(sign.layoutPreset)) return <button key={i} className={s.nationalLine} onClick={()=>onRoute(r)}>
        <NationalRow sign={sign} row={r} slot={i} single={sign.panelLayout?.startsWith("P") || (!!sign.panelLayout?.startsWith("A") && !!sign.autoSingle)}/>
      </button>;
      return <button key={i} className={s.previewLine} style={{color,backgroundColor}} onClick={()=>onRoute(r)}>
      {isPortraitQueue(sign) ? <PortraitQueue row={r} secondary={secondary}/> : <>
      <div className={s.lineCode} style={{borderLeftColor:r.color}}>{r.line}</div>
      <div className={s.clip}><span>{r.dest}</span>
        {sign.layoutPreset===3 && r.upcoming && <div className={s.clip}>
          <span style={{color:light?"#9b0f0f":"#ff655e"}}>{r.passed}</span><span style={{color:light?"#005e31":"#43ec90"}}>{r.upcoming}</span>
        </div>}
        {isWideBoard(sign.size) && r.portraitNext ? <div className={s.clip}>{tr("下一站：","Next:")+r.portraitNext}</div> : sign.layoutPreset===4 && (r.passed || r.upcoming) && <div style={{display:"flex",flexDirection:"row"}}>
          {r.passed && <div className={s.clip} style={{color:secondary}}>{tr("上站","Prev")+" "+r.passed}</div>}
          {r.upcoming && <div className={s.clip} style={{color:secondary}}>{tr("下站","Next")+" "+r.upcoming}</div>}
        </div>}
      </div>
      <span style={{color:sign.layoutPreset===4?color:secondary}}>{statusLabel(r.status)}</span>
      </>}
    </button>})}
    {sign.enableScrollZone && sign.scrollNotice && <div className={s.ticker}
      style={{backgroundColor:sign.scrollBgColor,color:sign.scrollTextColor}}>{sign.scrollNotice}</div>}
  </div>;
}
