import {tr,trf,statusLabel,dataLabel} from "bindings";
import React, {useState} from "react";
import {SelectedSignDto, dbActions, TransitRowDto} from "bindings";
import {boardLayoutSize, DockPreview, previewFrame, isPortraitQueue, isWideBoard, PortraitQueue, previewRows, rowPaint, isNational, NationalRow} from "./DockPreview";
import s from "./DynamicBoardPanel.module.scss";

type Box = number[];
const names=()=>[tr("站名","Station"),tr("线路","Lines"),tr("公告","Notice"),tr("PNG 广告","PNG ad")];
export const layouts=[
  "P:0,0,20,5;0,5,20,15;-;-",
  "H:0,0,20,4;0,4,20,14;0,18,20,2;-",
  "H:0,0,20,4;0,4,14,14;0,18,20,2;14,4,6,14",
  "H:0,0,20,3;0,3,20,11;-;0,14,20,6"
];
export const decode=(raw:string):Box[]=>raw.slice(2).split(";").map(b=>b==="-"?[]:b.split(",").map(Number));
export const encode=(kind:string,boxes:Box[])=>kind+":"+boxes.map(b=>b.length?b.join(","):"-").join(";");
export const collisions=(boxes:Box[])=>boxes.map(([x,y,w,h],i)=>x!==undefined &&
  boxes.some(([a,b,c,d],j)=>i!==j && a!==undefined && x<a+c && a<x+w && y<b+d && b<y+h));
function geometryError(boxes:Box[]) {
  if(boxes.length!==4 || boxes.some(b=>b.length && (b.length!==4 || !b.every(Number.isInteger)))) return "invalid";
  for(let i=0;i<4;i++){
    const [x,y,w,h]=boxes[i];
    if(x===undefined){if(i===1)return "lines";continue;}
    if(x<0 || y<0 || x+w>20 || y+h>20)return "bounds";
    if(i===1 ? w<11 || h<10 : w<4 || h<2)return i===1 ? "lines" : "size";
  }
  return collisions(boxes).some(Boolean) ? "overlap" : "";
}
export const valid=(boxes:Box[])=>!geometryError(boxes);
// Mirror SignLogicHelpers.ParsePanels. The empty value is the original unpartitioned layout.
export function panelError(raw:string) {
  if(!raw)return "";
  if(raw.length>60 || !/^[APH]:/.test(raw) || raw.slice(2).split(";").some(b=>b!=="-" && !/^\d{1,2}(,\d{1,2}){3}$/.test(b)))return "invalid";
  return geometryError(decode(raw));
}
export function adjust(box:Box,id:number,k:number,delta:number) {
  const min=k<2?0:id===1?(k===2?11:10):k===2?4:2;
  const max=20-box[(k+2)%4];
  return box.map((n,j)=>j===k?Math.max(min,Math.min(max,n+delta)):n);
}

// The preview uses UI units, independent of the selected in-world font.
const units=(value:string)=>Array.from(value).reduce((n,c)=>n+(c.charCodeAt(0)<128?0.56:1),0);

const splitTag=(p:string):[string,string]=>{
  const m=p.match(/#\d+(?:（环线）|\(环线\))?$|（环线）$|\(环线\)$/);
  return m ? [p.slice(0,-m[0].length), m[0]] : [p, ""];
};
const shortenBase=(base:string,hasIdx:boolean)=>{
  if(hasIdx) return base;
  const paren=base.match(/^(?:(?:欧洲|欧式|现代|高架|地下|地面)?(?:地铁|火车|有轨电车|电车|公交|客运|铁路|轻轨|巴士)?(?:总?站台?|站牌|枢纽站?))[（(]([^）)]+)[）)]$/);
  if(paren && paren[1]) {
    const inner=paren[1].trim();
    if(/^(?:小型|中型|大型)$/.test(inner)) return base.replace(/[（(][^）)]+[）)]$/,"");
    return inner;
  }
  const stripped=base.replace(/(?:有轨电车站|公交站牌|地铁站|火车站|电车站|公交站|巴士站|轻轨站|客运站|交通站|枢纽站|站台|站牌|总站)$/,"");
  if(stripped && stripped!==base && Array.from(stripped).length>=2) return stripped;
  return base;
};
const stripUnclosed=(s:string)=>{
  let out=s;
  for(const [open,close] of [["（","）"],["(",")"],["【","】"],["[","]"]]) {
    let depth=0, firstUnclosed=-1;
    for(let i=0;i<out.length;i++) {
      if(out[i]===open) { if(depth===0) firstUnclosed=i; depth++; }
      else if(out[i]===close && depth>0) { depth--; if(depth===0) firstUnclosed=-1; }
    }
    if(depth>0 && firstUnclosed>=0) out=out.slice(0,firstUnclosed);
  }
  return out.replace(/[\s·\-—、，,;；:：]+$/,"");
};
const fitPart=(base:string,tag:string,avail:number)=>{
  if(units(base)<=avail) return base+tag;
  const useEllipsis=!!tag || avail>=3.5;
  const keep=useEllipsis?avail-1:avail;
  if(keep<1) {
    if(tag) return tag;
    const chars=Array.from(base.replace(/[（(【\[）)】\]]/g,""));
    return chars.slice(0,Math.max(1,Math.floor(avail))).join("");
  }
  let left=keep, prefix="";
  for(const c of Array.from(base)) {
    left-=units(c);
    if(left<0) break;
    prefix+=c;
  }
  const clean=stripUnclosed(prefix) || prefix.replace(/[（(【\[）)】\]]/g,"");
  return (useEllipsis ? clean+"…" : clean)+tag;
};

// Budget for the badge, status and horizontal padding in the editor preview.
function hallRoute(text:string,status:string,width:number,vertical:boolean) {
  if(!text) return "";
  const room=(vertical?156:368)*width/20-14-38-12-units(status || "")*10.5;
  const budget=vertical?(156*width/20-14)/9.5:room/11;
  if(units(text)<=budget) return text;
  const parts=text.split(" → ");
  if(parts.length===2 && parts[0] && parts[1]) {
    const segs=parts.map(p=>{
      const [b,t]=splitTag(p);
      return [shortenBase(b,t.startsWith("#")), t] as [string,string];
    });
    const shortFull=segs.map(([b,t])=>b+t);
    if(units(shortFull.join(" → "))<=budget) return shortFull.join(" → ");
    if(units(shortFull.join("→"))<=budget) return shortFull.join("→");
    const sep=budget<10?"→":" → ";
    const spare=budget-units(sep)-units(segs[0][1])-units(segs[1][1]);
    if(spare<2 && segs[0][1] && segs[1][1]) return segs[0][1]+"→"+segs[1][1];
    const u0=units(segs[0][0]), u1=units(segs[1][0]);
    const half=Math.max(0,spare)/2;
    const left=u0<=half?u0:u1<=half?Math.max(0,spare-u1):half;
    const right=Math.max(0,spare-left);
    return fitPart(segs[0][0],segs[0][1],left)+sep+fitPart(segs[1][0],segs[1][1],right);
  }
  const [b,t]=splitTag(text);
  const sb=shortenBase(b,t.startsWith("#"));
  if(units(sb+t)<=budget) return sb+t;
  return fitPart(sb,t,Math.max(0,budget-units(t)));
}

// Fit portrait neighbour stop names to full row when single-sided, or half row when both sides exist.
function portraitStop(name:string,width:number,both:boolean) {
  const trimmed=name.trim();
  if(!trimmed) return "";
  const total=156*width/20-14;
  const budget=(both?(total-6)/2:total)/9.2;
  if(units(trimmed)<=budget) return trimmed;
  const [b,t]=splitTag(trimmed);
  const sb=shortenBase(b,false);
  if(units(sb+t)<=budget) return sb+t;
  return fitPart(sb,t,Math.max(0,budget-units(t)));
}

function platformRoute(text:string, width:number, vertical:boolean) {
  const parts=text.split(" → ");
  const space=(vertical?156:416)*width/20-14;
  if(parts.length!==2 || !parts[0] || !parts[1] || units(text)*16<=space)
    return <div className={s.modulePlatformDest}>{text}</div>;
  const fontUnits=Math.max(12,Math.min(16,Math.floor((space-18)/Math.max(units(parts[0]),units(parts[1])))));
  const fontSize=fontUnits+"rem";
  // Keep distinguishing suffixes such as #1 and #3 visible on narrow previews.
  function fit(name:string) {
    const max=(space-18)/fontUnits;
    if(units(name)<=max) return name;
    const letters=Array.from(name);
    const suffix=letters.slice(-Math.min(4,Math.floor(max/2))).join("");
    let available=max-units(suffix)-1;
    let prefix="";
    for(const c of letters){
      available-=units(c);
      if(available<0) break;
      prefix+=c;
    }
    return prefix+"…"+suffix;
  }
  return <div className={s.moduleEndpoints}>
    <div className={s.moduleSingleLine} style={{fontSize,paddingLeft:"18rem"}}>{fit(parts[0])}</div>
    <div className={s.moduleSingleLine} style={{fontSize}}>{"→ "+fit(parts[1])}</div>
  </div>;
}

export type LayoutDraft = {key:string;draft:string;ads:string[]};
export function boardDraft(sign:SelectedSignDto|null,local:LayoutDraft|null,change:(v:LayoutDraft|null)=>void) {
  const saved=sign?.panelLayout || "";
  const images=sign?.ads || ["","",""];
  const key=JSON.stringify([sign?.entityIndex,sign?.entityVersion,saved,images]);
  const {draft,ads}=local?.key===key ? local : {draft:saved,ads:images};
  const adDirty=ads.some((a,i)=>a!==(images[i]||""));
  const dirty=draft!==saved || adDirty;
  const ok=!panelError(draft);
  return {draft,ads,dirty,ok,key,
    setDraft:(value:string)=>change({key,draft:value,ads}),
    setAds:(value:string[])=>change({key,draft,ads:value}),
    apply:()=>{
      if (!ok) return;
      if (draft!==saved) dbActions.setPanels(draft);
      if (adDirty) dbActions.setAds(ads[0],ads[1],ads[2]);
    }};
}

export function BoardModules({sign,edit,files,onRoute,image,layout}:{layout?:ReturnType<typeof boardDraft>;image?:string;sign:SelectedSignDto;edit:boolean;files:string[];onRoute:(r:TransitRowDto)=>void}) {
  const {draft,setDraft,ads,setAds,dirty}=layout || boardDraft(sign,null,()=>{});
  const [id,select]=useState(1);
  const [slot,setSlot]=useState(0);
  const [drag,setDrag]=useState<number[]|null>(null);
  const info=sign.infoBoard;
  const raw=draft || layouts[sign.size===0?0:1];
  const boxes=decode(raw);
  const portrait=isPortraitQueue(sign);
  // Keep the empty PNG slot draggable in the editor. The live preview reclaims its space.
  // [""] is also the binding's loading placeholder. Only infer a missing file
  // from a populated list. Keep the stored names intact for the editor.
  const knownFiles=new Set(files.filter(Boolean).map(f=>f.toLowerCase()));
  const activeAds=ads.filter(a=>a.trim() && (edit || !knownFiles.size || knownFiles.has(a.toLowerCase())));
  if (portrait && !edit && !activeAds.length && boxes[3].length) {
    const [x,y,w,h]=boxes[1], [a,b,c,d]=boxes[3];
    if(y===b && h===d && (a+c===x || x+w===a)) {
      boxes[1]=[Math.min(x,a),y,w+c,h];
      boxes[3]=[];
    }
  }
  const auto=raw[0]==="A";
  const platform=raw[0]==="P" || (auto && !!sign.autoSingle);
  const subtitle=sign.headerSubtitle || (auto?sign.stationProfile:"");
  const ok=valid(boxes);
  const limit=[2,5,6,8][boardLayoutSize(sign.size)] || 2;
  const capacity=platform?1:Math.max(1,Math.min(limit,Math.floor(limit*boxes[1][3]/14)));
  function update(b:Box) {
    setDraft(encode(raw[0],boxes.map((v,i)=>i===id?b:v)));
  }
  function chooseAd(name:string) {
    setAds(ads.map((v,i)=>i===slot?name:v));
  }
  const chip=(text:string,active:boolean,action:()=>void)=><button key={text} className={active?s.chipBtn+" "+s.chipBtnActive:s.chipBtn} onClick={action}>{text}</button>;
  const theme=[sign.headerBgColor,sign.bgColor,sign.scrollBgColor,"#23445a"];
  const ink=[sign.headerTextColor,sign.primaryColor,sign.scrollTextColor,"#c0e7ff"];
  const title=info?.customStationName || info?.stationName || tr("待绑定站点","Select a stop");
  const label=[title, tr("线路","Lines"),sign.scrollNotice || tr("公告","Notice"),(sign.layoutPreset===4?activeAds:ads.filter(Boolean)).join("  /  ") || tr("选择 PNG","Select PNG")];
  const selected=boxes[id];
  const snapshot=!dirty && image;
  const geometry={height:sign.size===3?"396rem":boardLayoutSize(sign.size)===2?"188rem":"208rem",width:sign.size===3?"198rem":"100%"};
  const preview=snapshot && <img className={s.snapshot} src={snapshot} alt={tr("标牌预览","Sign preview")}/>;
  return <>
    {edit && !draft && (preview ? <div className={s.moduleCanvas} style={{...geometry,...previewFrame(sign)}}>{preview}</div> : <DockPreview sign={sign} onArm={()=>{}} onRoute={onRoute}/>)}
    {(draft || !edit) && <>
      <div className={s.moduleCanvas} style={{...previewFrame(sign),...snapshot?geometry:{backgroundColor:sign.bgColor,height:portrait?"448rem":sign.size===3?"312rem":"208rem",width:portrait?"224rem":sign.size===3?"156rem":"100%"}}}
        onMouseMove={e=>{
          if (!drag) return;
          const rect=e.currentTarget.getBoundingClientRect();
          const [, ,w,h]=selected;
          const pos=(p:number,d:number,n:number)=>Math.max(0,Math.min(20-n,p+Math.round(d)));
          update([pos(drag[2],(e.clientX-drag[0])*20/rect.width,w),pos(drag[3],(e.clientY-drag[1])*20/rect.height,h),w,h]);
        }} onMouseUp={()=>setDrag(null)} onMouseLeave={()=>setDrag(null)}>
        {preview}
        {boxes.map(([x,y,w,h],i)=>x===undefined?null:
          <div key={i} className={s.moduleBox} style={{left:x*5+"%",top:y*5+"%",width:w*5+"%",height:h*5+"%",
            backgroundColor:snapshot?"transparent":theme[i],color:ink[i],borderColor:edit && id===i?(ok?"#57dafa":"#ff6a60"):"transparent",
            zIndex:edit && id===i?2:1,cursor:edit?"move":"default"}}
            onMouseDown={e=>{if(edit){select(i);setDrag([e.clientX,e.clientY,x,y]);}}}>
            {snapshot && (edit || i!==1) ? null : i===0?<div className={s.moduleHeaderRow}>
              <span className={s.moduleHeaderMain}>{title}</span>
              {subtitle && <span className={s.moduleHeaderSub}>{subtitle}</span>}
            </div>:i!==1?<div className={s.moduleSingleLine}>{label[i]}</div>:
              !info?.rows.length?snapshot?null:<div className={s.clip}>{info?.emptyPrompt ? dataLabel(info.emptyPrompt) : tr("暂无线路","No services")}</div>:
              previewRows(sign,capacity).map((row,j,visible)=>{
                const {color,backgroundColor,secondary,light}=rowPaint(sign,row,j,visible.length);
                return <button className={s.moduleLine} key={j} style={{opacity:snapshot?0:1,color,backgroundColor:isNational(sign.layoutPreset)?undefined:backgroundColor,fontSize:platform?"17rem":"11rem"}}
                onClick={()=>{if(!edit)onRoute(row);}}>
                {isNational(sign.layoutPreset) ? <NationalRow sign={sign} row={row} slot={j} single={platform}/> : portrait ? <PortraitQueue row={row} secondary={secondary} compact/> : platform ? <div className={s.modulePlatform}>
                  <div className={s.modulePlatformTop}>
                    <span className={s.modulePlatformCode} style={{borderLeftColor:row.color}}>{row.line}</span>
                    <span className={s.modulePlatformStatus}>{statusLabel(row.status)}</span>
                  </div>
                  {platformRoute(row.dest,w,sign.size===3)}
                  {w>=14 && isWideBoard(sign.size) && row.portraitNext && <div className={s.moduleSingleLine}>{tr("下一站：","Next:")+row.portraitNext}</div>}
                </div> : sign.size===3 ? <div className={s.modulePortrait}>
                  <div className={s.modulePlatformTop}>
                    <span className={s.moduleCode} style={{borderLeftColor:row.color}}>{row.line}</span>
                    <span className={s.moduleStatus}>{statusLabel(row.status)}</span>
                  </div>
                  <div className={s.moduleDest}>{hallRoute(row.dest,row.status,w,true)}</div>
                  {w>=14 && (h*15.6-4)/Math.min(info.rows.length,capacity)>=34 &&
                    (row.passed?.trim() || row.upcoming?.trim()) && (() => {
                      const prev=row.passed?.trim() || "";
                      const next=row.upcoming?.trim() || "";
                      const both=!!(prev && next);
                      return <div className={s.moduleStops}>
                        {prev && <span className={s.moduleStop} style={{color:light?"#9b0f0f":"#ff655e"}}>{portraitStop(prev,w,both)}</span>}
                        {next && <span className={s.moduleStop} style={{color:light?"#005e31":"#43ec90"}}>{portraitStop(next,w,both)}</span>}
                      </div>;
                    })()}
                </div> : <>
                <span className={s.moduleCode} style={{borderLeftColor:row.color}}>{row.line}</span>
                <div className={s.moduleMain}>
                  <div className={s.moduleDest}>{hallRoute(row.dest,row.status,w,false)}</div>
                  {sign.size!==0 && w>=14 && row.portraitNext ? <div className={s.moduleSingleLine}>{tr("下一站：","Next:")+row.portraitNext}</div> : sign.size!==0 && h*10/Math.min(info.rows.length,capacity)>=30 &&
                    (row.passed || row.upcoming) && <div className={s.moduleStops}>
                    <span className={s.moduleStop} style={{color:sign.layoutPreset===4?secondary:light?"#9b0f0f":"#ff655e"}}>{row.passed}</span>
                    <span className={s.moduleStop} style={{color:sign.layoutPreset===4?secondary:light?"#005e31":"#43ec90"}}>{row.upcoming}</span>
                  </div>}
                </div><span className={s.moduleStatus}>{statusLabel(row.status)}</span></>}
              </button>})}
          </div>)}
      </div>
    </>}
    {edit && <div className={s.btnGroup}>
      {[tr("车站自动","Auto"),tr("站台单班","Platform"),tr("门厅多行","Concourse")].map((name,i)=>{
        const kind="APH"[i];
        return chip(name,draft[0]===kind,()=>{
          // Keep custom geometry, including the ad panel, when changing service mode.
          const base=draft || layouts[kind==="P"?0:1];
          setDraft(kind+base.slice(1));
          select(1);
        });
      })}
      {chip(tr("原排版","Classic"),!draft,()=>setDraft(""))}
    </div>}
    {edit && <div className={s.btnGroup}>
      {[tr("右侧广告","Side ad"),tr("底部广告","Bottom ad"),tr("无广告","No ads")].map((name,i)=>{
        const kind=draft[0] || "H";
        const geometry=layouts[i===2?(kind==="P"?0:1):i+2].slice(1);
        return chip(name,draft===kind+geometry,()=>{
          setDraft(kind+geometry);
          select(i===2?1:3);
        });
      })}
    </div>}
    {draft && edit && <>
        <div className={s.note}>{ok?(auto?(sign.stationProfile||tr("待识别","Detecting"))+" · ":"")+(platform?tr("单班大字","Single service"):trf("最多{0}行","Up to {0} rows",capacity))+" "+tr("· 拖动分区或按下方按钮微调，每格 5%","· Drag or adjust in 5% steps"):tr("分区重叠，请移开或缩小后应用","Move or shrink overlapping panels.")}</div>
        <div className={s.btnGroup}>{names().map((name,i)=>chip(name,id===i,()=>select(i)))}</div>
        <div className={s.stepGroup}>
          {selected.length>0 && [tr("横","X"),tr("纵","Y"),tr("宽","W"),tr("高","H")].map((name,k)=><div key={name} className={s.moduleStep}>
            <button onClick={()=>update(selected.map((v,j)=>j===k?Math.max(k<2?0:id===1?(k===2?11:10):k===2?4:2,v-1):v))}>−</button>
            <span>{name+" "+selected[k]}</span><button onClick={()=>update(selected.map((v,j)=>j===k?Math.min(20-selected[(k+2)%4],v+1):v))}>+</button>
          </div>)}
          {id!==1 && chip(selected.length?tr("隐藏","Hide"):tr("添加","Add"),false,()=>update(selected.length?[]:id===3?[14,4,6,14]:id===2?[0,18,20,2]:[0,0,20,4]))}
        </div>
        {id===3 && selected.length>0 && <>
          <div className={s.note}>{tr("把 PNG 放入 Backgrounds，在「自定义资源」刷新。应用后预览广告，轮播跳过空位。","Add PNGs to Backgrounds and refresh Assets. Apply to preview. Empty slots are skipped.")}</div>
          <div className={s.note}>{trf("停留 {0} 秒 · 轮播页调速 · 底图与广告共用，立即生效","Interval {0} s · Change speed in Pages. Fit applies to backgrounds and ads.",[8,5,12][sign.pageSpeed||0])}</div>
          <div className={s.btnGroup}>{[tr("裁切铺满","Cover"),tr("拉伸填充","Stretch"),tr("完整显示","Fit")].map((name,i)=>chip(name,(sign.pngFitMode||0)===i,()=>dbActions.setPngFitMode(i)))}</div>
          <div className={s.btnGroup}>{ads.map((a,i)=>chip((i+1)+" · "+(a||tr("空","Empty")),i===slot,()=>setSlot(i)))}</div>
          <div className={s.btnGroup}>
            {chip(tr("清除此位","Clear slot"),false,()=>chooseAd(""))}
            {files.filter(Boolean).map(f=>chip(f,ads[slot]===f,()=>chooseAd(f)))}</div>
        </>}
    </>}
  </>;
}
