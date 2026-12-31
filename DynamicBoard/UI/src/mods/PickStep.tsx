import React,{useEffect,useMemo,useRef,useState} from "react";
import {useValue} from "cs2/api";
import {Scrollable,Tooltip} from "cs2/ui";
import {getModule} from "cs2/modding";
import {dbActions as db,tr,presetLabel,availablePresetsJson$,appearanceJson$,PresetSummaryDto} from "bindings";
import {TemplateFiles} from "./TemplateFiles";
import {PresetCover} from "./PresetCover";
import type {BoardEditor} from "./useBoardEditor";
import s from "./steps.module.scss";
import p from "./window.module.scss";

type ScrollHook=()=>React.ComponentProps<typeof Scrollable>["controller"];
// Resolve once so every render calls the same hook. Scrollable supports
// manual scrolling on game versions without the registered hook.
function resolveScrollHook():ScrollHook{
  try{
    return getModule("game-ui/common/hooks/use-scroll-controller.tsx","useScrollController");
  }catch{
    return ()=>undefined;
  }
}
const useScrollController=resolveScrollHook();

function read(raw:string):PresetSummaryDto[]{
  try{return JSON.parse(raw)||[];}catch{return [];}
}

type Row=(PresetSummaryDto|undefined)[];
function rows(items:PresetSummaryDto[],cols:number):Row[]{
  const result:Row[]=[];
  for(let i=0;i<items.length;i+=cols)result.push(items.slice(i,i+cols));
  return result;
}

export function Presets({editor:e,narrow,folded,inbox,showInbox}:{
  editor:BoardEditor;narrow:boolean;folded:boolean;inbox:boolean;showInbox:(open:boolean)=>void
}){
  const sign=e.current;
  const [query,setQuery]=useState(""),[category,filter]=useState("");
  const source=useValue(availablePresetsJson$),appearance=useValue(appearanceJson$);
  const available=useMemo(()=>read(source),[source]);
  let shape=sign?.streetShape;
  if(e.street&&!sign)try{shape=JSON.parse(appearance).streetShape;}catch{}
  const searchFocus=useRef<string|null>(null);
  function release(){
    if(searchFocus.current!==null){searchFocus.current=null;db.setTextInputFocused(false);}
  }
  useEffect(()=>release,[]);
  const term=query.trim().toLowerCase();
  const items=available.filter(x=>(e.street?!x.category:!category||x.category===category) &&
    (!term||presetLabel(x).toLowerCase().includes(term)));
  const cols=e.street?(narrow?2:3):4;
  // Layouts 5..8 are China, Germany, France and Italy. Keep empty slots
  // after a search, but omit a row if none of its countries matched.
  const national=items.filter(x=>x.isBuiltIn&&x.category);
  const world=["P","H","A"].map(mode=>[5,6,7,8].map(layout=>
    national.find(x=>x.category===mode&&x.layoutPreset===layout)
  )).filter(row=>row.some(Boolean));
  const sections=[
    {title:tr("各国样式","Country styles"),rows:world},
    {title:tr("通用","General"),rows:rows(items.filter(x=>x.isBuiltIn&&!x.category),cols)},
    {title:tr("我的模板","My templates"),rows:rows(items.filter(x=>!x.isBuiltIn),cols)}
  ].filter(section=>section.rows.length);
  const colors=sign||e.flow.colors;
  const paint=[colors?.bgColor,colors?.primaryColor,colors?.headerBgColor].join("/").toUpperCase();
  const same=(x:PresetSummaryDto)=>[x.bg,x.text,x.header].join("/").toUpperCase()===paint;
  const matches=available.filter(same);
  // Automatic and concourse variants can have identical colors.
  const variant=sign?sign.panelLayout?.[0]:e.flow.presetCategory;
  const picked=available.find(x=>x.name===e.preset);
  const [clicked,mark]=useState<string|null>(null);
  useEffect(()=>{if(clicked!==null&&clicked!==paint)mark(null);},[paint,clicked]);
  const active=picked&&(clicked===paint||same(picked)&&(!picked.category||picked.category===variant))?picked:
    matches.find(x=>x.category===variant&&x.layoutPreset===colors?.layoutPreset)||matches.find(x=>x.category===variant)||matches[0];
  const scroll=useScrollController();
  const deck=useRef<HTMLDivElement>(null);
  const cancelReveal=useRef<(()=>void)|null>(null);
  const filters=useRef({query,category});
  useEffect(()=>{
    if(filters.current.query===query&&filters.current.category===category)return;
    filters.current={query,category};
    cancelReveal.current?.();
    if(scroll?.container)scroll.scrollTo(0,0);
  },[query,category,scroll]);
  // The drawer stays mounted briefly while folding. Reveal once on opening
  // or when the initial bindings arrive, never on a click or style readback.
  const ready=!inbox&&!folded&&!!available.length&&!!colors;
  useEffect(()=>{
    if(!ready||!scroll)return;
    let frame:number,attempt=0;
    const container=scroll.container;
    function cancel(){
      cancelAnimationFrame(frame);
      container?.removeEventListener("scroll",cancel);
      cancelReveal.current=null;
    }
    const reveal=()=>{
      // Gameface can attach the controller before it has laid out the list.
      if(++attempt<2){frame=requestAnimationFrame(reveal);return;}
      const list=deck.current,view=scroll.container;
      const tile=list?.querySelector("[aria-pressed=true]");
      const rect=tile?.getBoundingClientRect(),bounds=view?.getBoundingClientRect();
      const content=list?.getBoundingClientRect();
      if(!tile||!rect?.height||!bounds?.height||!content?.height){
        if(attempt<30)frame=requestAnimationFrame(reveal);
        else cancel();
        return;
      }
      cancel();
      if(rect.top>=bounds.top&&rect.bottom<=bounds.bottom)return;
      const row=tile.closest("[data-tiles]");
      const above=row?.previousElementSibling;
      const top=above?.hasAttribute("data-section")?above.getBoundingClientRect().top:rect.top;
      scroll.scrollTo(0,top-content.top);
    };
    cancelReveal.current=cancel;
    container?.addEventListener("scroll",cancel);
    frame=requestAnimationFrame(reveal);
    return cancel;
  },[ready,scroll]);
  const custom=picked&&!picked.isBuiltIn?picked:undefined;
  const pending=e.dialog==="removePreset"||e.dialog==="replacePreset";
  function clear(){if(pending)e.resetDialogs();}
  useEffect(()=>{if(pending&&!custom)clear();},[pending,!!custom]);
  function confirm(){
    if(!custom||!pending)return;
    const dialog=e.dialog;
    e.resolveDialog(dialog,()=>{
      if(dialog==="removePreset"){db.deleteStylePreset(custom.name);e.setPreset("");}
      else db.overwriteStylePreset(custom.name);
    });
  }
  if(inbox&&!e.street)return <TemplateFiles editor={e} scroll={scroll} back={applied=>{
    if(applied){setQuery("");filter("");mark(paint);e.setPreset(applied);}
    showInbox(false);
  }}/>;
  const files=tr("导入","Import")+" / JSON";
  const search=tr("搜索预设","Find presets");
  return <>
    <div className={s.heading+" "+p.top}>
      {custom&&<div className={p.actions}>
        {pending?<><button data-preset-action="confirm" className={e.dialog==="removePreset"?s.error:undefined} onClick={confirm}>
          {e.dialog==="removePreset"?tr("确认删除","Delete now"):tr("确认覆盖","Replace now")}</button>
          <button data-preset-action="cancel" onClick={clear}>{tr("取消","Cancel")}</button></>:<>
          <button data-preset-action="apply" onClick={()=>e.flush(()=>db.applyStylePreset(custom.name))}>{tr("应用","Apply")}</button>
          <button data-preset-action="replace" onClick={()=>e.flush(()=>e.setDialog("replacePreset"))}>{tr("覆盖","Replace")}</button>
          <button data-preset-action="remove" className={s.error} onClick={()=>e.flush(()=>e.setDialog("removePreset"))}>{tr("删除","Delete")}</button>
        </>}
      </div>}
      <div className={s.grow}/>
        {!e.street&&[tr("全部","All"),tr("自动","Auto"),tr("站台","Stop"),tr("门厅","Hall")].map((label,i)=>{
          const id=" APH"[i].trim();
          return <button key={i} data-filter={id} aria-pressed={id===category} onClick={()=>{filter(id);clear();}}>{label}</button>;
        })}
        <span className={s.muted} data-search-label="">{tr("搜索","Search")}</span>
        <input data-search="" aria-label={search} value={query}
          onFocus={()=>{searchFocus.current=query;db.setTextInputFocused(true);}} onBlur={release}
          onChange={ev=>{setQuery(ev.target.value);clear();}}
          onKeyDown={ev=>{
            if(ev.key==="Escape"||ev.keyCode===27){
              ev.preventDefault();ev.stopPropagation();
              const saved=searchFocus.current;
              if(saved!==null)setQuery(saved);
              ev.currentTarget.blur();
            }else if(ev.key==="Enter")ev.currentTarget.blur();
          }}/>
        {!e.street&&<Tooltip tooltip={files}><button data-json="" aria-label={files}
          onClick={()=>{clear();release();db.listTemplates();showInbox(true);}}>JSON</button></Tooltip>}
    </div>
    {!sections.length?<span className={s.muted}>{tr("没有匹配的预设","No matches")}</span>:
      <Scrollable vertical trackVisibility="reserve" {...(scroll?{controller:scroll}:{})} className={p.deck}>
        <div ref={deck} data-deck="" data-street={e.street}>
        {sections.map(section=><div key={section.title} className={p.section}>
          <div className={p.sectionTitle} data-section="">{section.title}</div>
          {section.rows.map((row,r)=><div className={p.tiles} key={r} data-tiles="">
            {Array.from({length:cols},(_,j)=>{
              const item=row[j];
              if(!item)return <div key={j}/>;
              const title=presetLabel(item);
              return <Tooltip key={item.name} tooltip={title}><button data-preset={available.indexOf(item)} aria-label={title} aria-pressed={item===active}
                onClick={()=>{cancelReveal.current?.();e.flush(()=>{
                  mark(paint);e.setPreset(item.name);
                  if(item.isBuiltIn)db.applyStylePreset(item.name);
                });}}>
                <PresetCover item={item} shape={e.street?shape??1:undefined} arms={3}/>
                <span className={p.caption}>{title}</span>
              </button></Tooltip>;
            })}
          </div>)}
        </div>)}
        </div>
      </Scrollable>}
  </>;
}
