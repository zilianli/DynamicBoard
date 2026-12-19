import React from "react";
import {TransitRowDto, SelectedSignDto, PresetSummaryDto, dbActions} from "bindings";
import s from "./DynamicBoardPanel.module.scss";

export const isPortraitQueue = (sign:SelectedSignDto) =>
  sign.mode===1 && sign.size===3 && sign.layoutPreset===4;

function queueRank(row:TransitRowDto) {
  return row.status==="正在上下客" ? 0 : row.status==="即将进站" ? 1 : 2;
}

// Only the preview is prioritized. Preserve server order within each tier, including
// repeated route IDs and deferred directions. Never mutate the editor's row list.
export function previewRows(sign:SelectedSignDto,capacity:number) {
  const rows=sign.infoBoard?.rows || [];
  if(sign.layoutPreset!==4) return rows.slice(0,capacity);
  const tiers:TransitRowDto[][]=[[],[],[]];
  for(const row of rows) tiers[queueRank(row)].push(row);
  return tiers[0].concat(tiers[1],tiers[2]).slice(0,capacity);
}

export function rowInk(sign:SelectedSignDto,row:TransitRowDto,secondary=false) {
  if(sign.layoutPreset!==4) return sign.primaryColor;
  const light=luminance(sign.bgColor)>=0.18;
  switch(queueRank(row)){
    case 0:return light?"#005830":"#43ec90";
    case 1:return light?"#7c4200":"#ffca46";
    default:return light?(secondary?"#414141":"#1c1c1c"):(secondary?"#bfbfbf":"#f5f5f5");
  }
}

// Compare white and dark badge ink using the same linear RGB weights as the baker.
function luminance(hex:string) {
  const channel=(offset:number)=>{
    const c=parseInt(hex.slice(offset,offset+2),16)/255;
    return c<=0.04045?c/12.92:Math.pow((c+0.055)/1.055,2.4);
  };
  return 0.2126*channel(1)+0.7152*channel(3)+0.0722*channel(5);
}

export function PortraitQueue({row,sign,compact=false}:{row:TransitRowDto;sign:SelectedSignDto;compact?:boolean}) {
  const dest=(row.portraitDest ?? row.dest)?.trim() || "—";
  const next=(row.portraitNext ?? row.upcoming)?.trim() || "—";
  const wait=row.portraitWait || "—";
  return <div className={s.portraitQueue} style={{fontSize:compact?"10rem":"13rem",lineHeight:compact?"14rem":"18rem"}}>
    <div className={s.queueBadge}>
      <div style={{backgroundColor:row.color,color:luminance(row.color)>=0.19?"#0a0f1c":"#fff"}}>{row.line || "—"}</div>
      <div>{row.portraitStatus || row.status}</div>
    </div>
    <div className={s.queueStops} title={`开往 ${dest} · 下一站 ${next}`}>
      <div>开往 {dest}</div>
      <div style={{color:rowInk(sign,row,true)}}>下一站 {next}</div>
    </div>
    <div className={s.queueWait} title="等候人数">
      <div style={{color:rowInk(sign,row,true)}}>等候</div><div>{wait}</div>
    </div>
  </div>;
}

export function Themes({items}: {items: PresetSummaryDto[]}) {
  return <div className={s.tiles}>
    {items.map(p => <button key={p.name} className={s.tile}
      title={`套用完整预设「${p.name}」，包括外形和配色`}
      onClick={() => dbActions.applyStylePreset(p.name)}>
      <div className={s.tileFace} style={{backgroundColor:p.bg, color:p.text, borderTopColor:p.header}}>
        <span>中央站</span><span>→</span>
      </div>
      <div className={s.clip}>{p.name}</div>
    </button>)}
  </div>;
}

// Use the same DTO as the inspector. No mock service data or extra simulation polling.
export function DockPreview({sign, onArm, onRoute, poster, images}: {
  images?:string[]; poster?:string; sign: SelectedSignDto; onArm:(index:number)=>void; onRoute:(row:TransitRowDto)=>void;
}) {
  const info = sign.infoBoard;
  if (sign.mode === 0) return <div className={s.arms}>
    {!sign.targets.length && <div className={s.note}>在地图上添加目的地后，这里会显示指路臂。</div>}
    {sign.targets.map((arm,i) => <button key={arm.armKey} className={s.previewArm}
      style={{backgroundColor:arm.useCustom ? arm.bgColor : sign.bgColor,
        color:arm.useCustom ? arm.textColor : sign.primaryColor,
        borderRadius:sign.streetShape===2 ? "16rem" : "3rem"}}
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
    return <div className={s.face} style={{backgroundColor:sign.bgColor,color:sign.primaryColor,borderColor:sign.frameColor}}>
      <div className={s.faceTitle} style={{textAlign:"center",backgroundColor:sign.headerBgColor,color:sign.headerTextColor,borderBottomColor:sign.accentColor}}>
        {sign.headerSubtitle || "城市公告"}
      </div>
      <div className={s.clip} style={{fontSize:"30rem",fontWeight:700,textAlign:"center",margin:"30rem 12rem 12rem"}}>{title.trim() || caption}</div>
      <div className={s.clip} style={{color:sign.secondaryColor,textAlign:"center",marginBottom:"26rem"}}>{title.trim() ? caption : ""}</div>
    </div>;
  }
  return <div className={s.face} style={{backgroundColor:sign.bgColor, color:sign.primaryColor,
      borderColor:sign.mount!==2 && !sign.showFrame ? "transparent" : sign.frameColor,
      borderRadius:sign.panelShape===1 && sign.mount!==2 ? "10rem" : "2rem"}}>
    <div className={s.faceTitle} style={{backgroundColor:sign.headerBgColor,color:sign.headerTextColor,borderBottomColor:sign.accentColor}}>
      <div className={s.clip}>{info?.customStationName || info?.stationName || "待绑定站点"}</div>
      {sign.headerSubtitle && <div className={s.clip}>{sign.headerSubtitle}</div>}
    </div>
    {!info?.rows.length && <div className={s.note}>{info?.emptyPrompt || "暂无匹配线路"}</div>}
    {previewRows(sign,sign.previewSlots ?? 4).map((r,i)=><button key={i} className={s.previewLine} style={{color:rowInk(sign,r)}} onClick={()=>onRoute(r)}>
      {isPortraitQueue(sign) ? <PortraitQueue row={r} sign={sign}/> : <>
      <div className={s.lineCode} style={{borderLeftColor:r.color}}>{r.line}</div>
      <div className={s.clip}>{r.dest}
        {sign.layoutPreset===3 && r.upcoming && <div className={s.clip}>
          <span style={{color:"#ff655e"}}>{r.passed}</span><span style={{color:"#43ec90"}}>{r.upcoming}</span>
        </div>}
        {(sign.size===1 || sign.size===2) && r.portraitNext ? <div className={s.clip}>{"下一站："+r.portraitNext}</div> : sign.layoutPreset===4 && (r.passed || r.upcoming) && <div style={{display:"flex",flexDirection:"row"}}>
          {r.passed && <div className={s.clip} style={{color:rowInk(sign,r,true)}}>上站 {r.passed}</div>}
          {r.upcoming && <div className={s.clip} style={{color:rowInk(sign,r,true)}}>下站 {r.upcoming}</div>}
        </div>}
      </div>
      <span style={{color:sign.layoutPreset===4?rowInk(sign,r):sign.secondaryColor}}>{r.status}</span>
      </>}
    </button>)}
    {sign.enableScrollZone && sign.scrollNotice && <div className={s.ticker}
      style={{backgroundColor:sign.scrollBgColor,color:sign.scrollTextColor}}>{sign.scrollNotice}</div>}
  </div>;
}
