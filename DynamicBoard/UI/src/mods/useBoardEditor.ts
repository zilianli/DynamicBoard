import {useEffect, useMemo, useRef, useState} from "react";
import {useValue} from "cs2/api";
import {dbActions as db, isToolActive$, selectedSignJson$, previewImages$, SelectedSignDto, TransitRowDto} from "bindings";
import {boardDraft, panelError} from "./BoardModules";
import type {ColorDraft} from "./Palette";
import type {Flow} from "./steps";

type Command = "setStationName" | "setTargetLabel" | "setRouteOverride" | "setHeaderSubtitle" | "setScrollNoticeText" | "setPosters";
type Key = number | string;
type Edit = {
  field:Command; args:Key[]; value:string; saved:string; sent?:string; focus?:string;
  superseded?:Set<string>;
  timer?:number; composing?:boolean; paused?:boolean; detached?:boolean;
};
export function utf8Bytes(value:string) {
  let bytes=0;
  for(const letter of Array.from(value.trim())){
    const n=letter.codePointAt(0)!;
    bytes+=n<128?1:n<2048?2:n<65536?3:4;
  }
  return bytes;
}
const maxBytes=(name:Command)=>name==="setScrollNoticeText"?125:61;
const keyOf=(field:Command,args:Key[])=>JSON.stringify([field,...args]);
export const routeKey=(row:TransitRowDto)=>row.routeIndex+"_"+row.routeVersion;
function normalized(edit:Edit){
  if(edit.field!=="setPosters")return edit.value.trim();
  const text=edit.value.replace(/[\x00-\x1f\x7f-\x9f]/g," ").trim();
  return /[^|\s]/.test(text)?text:"";
}
function read(sign:SelectedSignDto, field:Command, args:Key[]):string|undefined {
  switch(field){
    case "setTargetLabel":{
      const arm=sign.targets?.find(t=>t.armKey===args[0]);
      return arm ? arm.customLabel || "" : undefined;
    }
    case "setRouteOverride":{
      const row=sign.infoBoard?.rows?.find(r=>r.routeIndex===args[0] && r.routeVersion===args[1]);
      return row ? row.hasCustomOverride?row.dest:"" : undefined;
    }
    case "setStationName": return sign.infoBoard?.customStationName || "";
    case "setHeaderSubtitle": return sign.headerSubtitle || "";
    case "setScrollNoticeText": return sign.scrollNotice || "";
    case "setPosters": return [sign.poster1,sign.poster2,sign.poster3][Number(args[0])] || "";
  }
}
function parse<T>(raw:string, fallback:T):T {
  try{return JSON.parse(raw)??fallback;}catch{return fallback;}
}
function stop(edit:Edit){
  if(edit.timer!==undefined)window.clearTimeout(edit.timer);
  edit.timer=undefined;
}
type Dialog = "" | "delete" | "name" | "removePreset" | "replacePreset";
function makeSession(key:string) {
  return {
    key,active:false,resume:false,sign:null as SelectedSignDto|null,edits:new Map<string,Edit>(),
    area:1,colorPart:0,preset:"",stopPage:"",color:null as ColorDraft|null,
    draft:undefined as string|undefined, ads:undefined as string[]|undefined,
    sentPanels:undefined as string|undefined,
    after:undefined as (()=>void)|undefined,dialog:"" as Dialog,dialogId:0,
    generation:0,guide:false,blocked:false,focused:"",armKey:"",routeKey:"",poster:0,routeOrder:[] as string[]
  };
}
type Session=ReturnType<typeof makeSession>;
// Only the sleeping tool can resume this book. A changed city, entry point or entity version invalidates it.
let sleeping:Session|undefined;
function release(book:Session){
  book.generation++;
  book.active=false;book.resume=true;
  book.after=undefined;book.dialog="";book.dialogId++;
  book.edits.forEach(edit=>{
    stop(edit);edit.focus=undefined;
    // IME pre-edit text survives a tool switch but is not a committed string.
    if(edit.composing){edit.paused=true;edit.composing=false;}
  });
  if(book.focused)db.setTextInputFocused(false);
  if(book.blocked)db.setEditorBlocked(false);
  book.blocked=false;book.focused="";
}
function expect(edit:Edit,next:string){
  // Two commits can be in flight together. Keep the later receipt authoritative after blur.
  if(edit.sent!==undefined && edit.sent!==next)(edit.superseded??=new Set()).add(edit.sent);
  edit.superseded?.delete(next);
  edit.sent=next;
}
function reconcile(book:Session,sign:SelectedSignDto){
  for(const [key,edit] of book.edits){
    if(edit.detached)continue;
    const value=read(sign,edit.field,edit.args);
    if(value===undefined){
      stop(edit);
      if(edit.sent!==undefined || normalized(edit)!==edit.saved){
        edit.detached=true;
        book.after=undefined;
      }else book.edits.delete(key);
      continue;
    }
    edit.superseded?.delete(value);
    // Native handlers can reject a command sent on the frame the tool deactivates.
    // On re-entry only the same entity's fresh value can acknowledge it.
    if(value===edit.sent || (book.resume && edit.sent!==undefined)){edit.sent=undefined;edit.saved=value;}
    if(value===normalized(edit) && edit.sent===undefined && edit.focus===undefined && !edit.composing){
      stop(edit);
      if(edit.superseded?.size)edit.value=value;
      else book.edits.delete(key);
    }
  }
  if(book.sentPanels!==undefined && book.sentPanels===(sign.panelLayout || "")){
    if(book.draft===book.sentPanels)book.draft=undefined;
    book.sentPanels=undefined;
  }
  if(book.ads?.every((file,i)=>file===(sign.ads?.[i]||"")))book.ads=undefined;
}
function state(book:Session) {
  const problem=panelError(book.draft||"");
  const issues=new Map<string,Edit|undefined>();
  let tooLong=0,dirty=false,composing=false,paused=false,detached:string|undefined;
  for(const edit of book.edits.values()){
    const long=utf8Bytes(edit.value)>maxBytes(edit.field);
    if(long)tooLong++;
    if(long||edit.paused||edit.detached){
      const tab=edit.field==="setTargetLabel"?"targets":
        edit.field==="setStationName"||edit.field==="setRouteOverride"?"stops":"playback";
      if(!issues.has(tab))issues.set(tab,edit);
    }
    if(edit.detached)detached=edit.value;
    if(edit.composing)composing=true;
    if(edit.paused)paused=true;
    if(normalized(edit)!==edit.saved || edit.sent!==undefined)dirty=true;
  }
  const invalid=!!(tooLong || problem || book.color?.valid===false || detached!==undefined || paused);
  const pending=dirty || composing || book.sentPanels!==undefined || book.ads!==undefined;
  if(problem)issues.set("layout",undefined);
  if(book.color?.valid===false)issues.set("style",undefined);
  return {invalid,pending,tooLong,detached,overlap:problem==="overlap",issues};
}
export function useBoardEditor(flow:Flow,guide=false) {
  const active=useValue(isToolActive$);
  const raw=useValue(selectedSignJson$),preview=useValue(previewImages$);
  const selected=useMemo(()=>parse<SelectedSignDto|null>(raw,null),[raw]);
  const current=active && flow.placed && selected?.entityIndex===flow.index && selected.entityVersion===flow.version ? selected:null;
  const imageList=useMemo(()=>parse<string[]>(preview,[]),[preview]);
  const id=current?.entityIndex??-1;
  const images=id>=0 && imageList[0]===String(id)?imageList.slice(1).map(url=>url.startsWith("data:")?"":url):[];
  // The game cannot display the legacy data: snapshots. CompactFace draws from
  // the same DTO, without requesting an extra bake/PNG encode on every edit.
  const [,redraw]=useState(0);
  const ref=useRef<Session|null>(null);
  const key=[flow.session,flow.revision,flow.index,flow.version,flow.step,flow.kind].join("/");
  if(!ref.current || active && ref.current.key!==key){
    ref.current=sleeping?.key===key?sleeping:makeSession(key);
    sleeping=undefined;
  }
  const book=ref.current;
  book.active=active;
  book.sign=current;book.guide=guide;
  if(current)reconcile(book,current);
  const rows=new Map<string,TransitRowDto>();
  current?.infoBoard?.rows?.forEach(row=>{
    if(!rows.has(routeKey(row)))rows.set(routeKey(row),row);
  });
  // Arrival times reorder the actual face. Keep each editable row under the same pointer.
  book.routeOrder=book.routeOrder.filter(k=>rows.has(k));
  for(const id of rows.keys())if(!book.routeOrder.includes(id))book.routeOrder.push(id);
  if(current && !rows.has(book.routeKey))book.routeKey="";
  const generation=book.generation;
  const live=()=>ref.current===book && generation===book.generation && book.active && (!flow.placed || !!book.sign);
  const gate=(on:boolean)=>{
    on=on||book.guide;
    if(book.blocked!==on){book.blocked=on;db.setEditorBlocked(on);}
  };
  const update=()=>{
    if(!live())return;
    const {pending,invalid}=state(book);
    gate(pending || invalid || !!book.dialog);
    redraw(n=>n+1);
  };
  function send(edit:Edit){
    if(!live() || !book.sign || edit.composing || edit.paused || edit.detached || read(book.sign,edit.field,edit.args)===undefined)return;
    stop(edit);
    const next=normalized(edit);
    if(utf8Bytes(edit.value)>maxBytes(edit.field))return;
    let payload:Key[]=[...edit.args,next];
    if(edit.field==="setPosters"){
      const drafts=[0,1,2].map(i=>book.edits.get(keyOf("setPosters",[i])));
      if(drafts.some(d=>d && (d.composing || d.paused || utf8Bytes(d.value)>61)))return;
      if(!drafts.some(d=>d && normalized(d)!==(d.sent??d.saved)))return;
      payload=drafts.map((d,i)=>d?normalized(d):read(book.sign!,"setPosters",[i])!);
      drafts.forEach(d=>{if(d){stop(d);expect(d,normalized(d));}});
    }else{
      if((edit.sent??edit.saved)===next)return;
      expect(edit,next);
    }
    db.commitText(flow.index,flow.version,edit.field,payload);
    update();
  }
  function flush(then?:()=>void) {
    if(!live() || book.dialog || book.guide)return;
    book.edits.forEach(send);
    const {invalid,pending}=state(book);
    if(invalid || [...book.edits.values()].some(d=>d.composing))return;
    if(pending){
      if(!book.after)book.after=then;
      return;
    }
    gate(false);
    then?.();
  }
  function field(name:Command,...args:Key[]){
    const key=keyOf(name,args);
    const target=()=>book.sign?read(book.sign,name,args):undefined;
    const begin=()=>{
      const saved=target();
      if(!live() || saved===undefined)return;
      let edit=book.edits.get(key);
      if(!edit){
        edit={field:name,args,saved,value:saved};
        book.edits.set(key,edit);
      }
      if(!edit.detached)return edit;
    };
    const draft=book.edits.get(key);
    const value=draft && !draft.detached?draft.value:target()||"";
    const change=(text:string,instant=false)=>{
      const edit=begin();
      if(!edit)return;
      stop(edit);
      book.after=undefined;
      edit.paused=false;edit.value=text;
      if(instant)send(edit);
      else if(!edit.composing)edit.timer=window.setTimeout(()=>send(edit),400);
      update();
    };
    return {value,paused:!!draft?.paused,over:Math.max(0,utf8Bytes(value)-maxBytes(name)),set:(text:string)=>change(text,true),
      onFocus:()=>{
        const edit=begin();if(!edit)return;
        edit.focus=edit.paused?edit.saved:edit.value;
        book.focused=key;db.setTextInputFocused(true);
      },
      onChange:(e:{target:{value:string}})=>change(e.target.value),
      onCompositionStart:()=>{const edit=begin();if(edit){edit.composing=true;stop(edit);update();}},
      onCompositionEnd:(e:{currentTarget:{value:string}})=>{
        const edit=begin();if(!edit)return;
        edit.composing=false;change(e.currentTarget.value,book.focused!==key);
      },
      onBlur:()=>{
        if(!live())return;
        if(book.focused===key){book.focused="";db.setTextInputFocused(false);}
        const edit=book.edits.get(key);if(!edit)return;
        edit.focus=undefined;send(edit);update();
      }
    };
  }
  const token=book.dialogId;
  function setDialog(dialog:Dialog){
    if(!live())return;
    book.dialog=dialog;book.dialogId++;
    update();
  }
  function resolveDialog(dialog:Dialog,then:()=>void){
    if(!live() || token!==book.dialogId || book.dialog!==dialog)return;
    setDialog("");flush(then);
  }
  function resetDialogs(){if(live() && book.dialog)setDialog("");}
  function cancel(){
    if(!live())return false;
    if(book.dialog){resetDialogs();return true;}
    const edit=book.edits.get(book.focused);
    if(!edit || edit.focus===undefined)return false;
    stop(edit);book.after=undefined;
    edit.value=edit.focus;edit.composing=false;edit.paused=false;edit.focus=undefined;
    book.focused="";db.setTextInputFocused(false);
    send(edit);update();
    return true;
  }
  function undo(){
    if(!live())return;
    const sendUndo=flow.canUndo || book.sentPanels!==undefined || !!book.ads || [...book.edits.values()].some(d=>d.sent!==undefined);
    release(book);
    ref.current=null;
    if(sendUndo)db.undoStep();
    redraw(n=>n+1);
  }
  const board=current?.mode===1?current:null;
  const base=boardDraft(board,null,()=>{});
  const source={key:base.key,draft:book.draft??base.draft,ads:book.ads??base.ads};
  const layout=boardDraft(board,source,next=>{
    if(!live() || !book.sign || !next)return;
    const saved=book.sign.panelLayout || "";
    if(next.draft!==source.draft && next.draft!==(book.draft??saved)){
      book.after=undefined;
      book.draft=next.draft;
      if(!panelError(next.draft) && next.draft!==(book.sentPanels??saved)){
        book.sentPanels=next.draft;db.setPanels(next.draft);
      }
    }
    if(next.ads!==source.ads && next.ads.some((a,i)=>a!==((book.ads??book.sign!.ads)?.[i]||""))){
      book.after=undefined;
      book.ads=next.ads.slice();db.setAds(next.ads[0],next.ads[1],next.ads[2]);
    }
    update();
  });
  useEffect(()=>{
    if(!active)return;
    book.active=true;
    sleeping=undefined;
    return ()=>{
      release(book);
      if(ref.current===book)sleeping=book;
    };
  },[book,active]);
  useEffect(()=>{
    if(!current || !live())return;
    if(book.resume){
      book.resume=false;
      // reconcile() already removed acknowledged values. Retry the rest once per re-entry.
      if(book.sentPanels!==undefined)db.setPanels(book.sentPanels);
      if(book.ads)db.setAds(book.ads[0],book.ads[1],book.ads[2]);
    }
    book.edits.forEach(edit=>{
      if(!edit.detached && !edit.composing && edit.sent===undefined && edit.timer===undefined && normalized(edit)!==edit.saved)send(edit);
    });
  },[book,active,!!current]);
  const flags=state(book);
  useEffect(()=>{
    if(!book.focused || !active)return;
    const focused=book.edits.get(book.focused);
    if(!current || !focused || focused.detached){
      book.focused="";
      if(focused)focused.focus=undefined;
      db.setTextInputFocused(false);
    }
  },[book,active,current]);
  useEffect(()=>{
    if(!live())return;
    const blocked=guide || flags.invalid || flags.pending || !!book.dialog;
    gate(blocked);
    if(!blocked && book.after){
      const run=book.after;book.after=undefined;run();
    }
  },[book,active,!!current,flags.invalid,flags.pending,guide]);
  return {
    flow,current,images,kind:flow.kind,street:flow.kind===0,field,flush,undo,cancel,layout,...flags,
    canUndo:flow.canUndo || flags.invalid || flags.pending,
    area:book.area,setArea:(n:number)=>{if(live()){book.area=n;update();}},
    colorPart:book.colorPart,setColorPart:(n:number)=>{if(live()){book.colorPart=n;update();}},
    preset:book.preset,setPreset:(name:string)=>{if(live()){book.preset=name;update();}},
    stopPage:book.stopPage || (!flow.editing?"presets":flow.kind?"stops":"targets"),setStopPage:(page:string)=>{if(live()){book.stopPage=page;update();}},
    armKey:book.armKey,setArmKey:(id:string)=>{if(live()){book.armKey=id;update();}},
    routeKey:book.routeKey,setRouteKey:(id:string)=>{if(live()){book.routeKey=id;update();}},
    routes:book.routeOrder.map(id=>rows.get(id)!),
    poster:book.poster,setPoster:(id:number)=>{if(live()){book.poster=id;update();}},
    color:book.color,setColor:(value:ColorDraft|null)=>{if(live()){book.after=undefined;book.color=value;update();}},
    dialog:book.dialog,setDialog,resolveDialog,resetDialogs,
    showIssue:()=>{
      if(!live())return;
      const page=flags.issues.keys().next().value;
      if(!page)return;
      const edit=flags.issues.get(page);
      book.after=undefined;
      book.stopPage=page;
      if(edit?.field==="setTargetLabel")book.armKey=String(edit.args[0]);
      if(edit?.field==="setRouteOverride")book.routeKey=edit.args.join("_");
      if(edit?.field==="setPosters")book.poster=Number(edit.args[0]);
      update();
    },
    discardDetached:()=>{
      if(!live())return;
      for(const [key,edit] of book.edits)if(edit.detached)book.edits.delete(key);
      update();
    }
  };
}
export type BoardEditor=ReturnType<typeof useBoardEditor>;
