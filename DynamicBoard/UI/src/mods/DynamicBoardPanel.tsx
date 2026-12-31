import React,{useEffect,useMemo,useRef,useState} from "react";
import {useValue} from "cs2/api";
import {InputActionConsumer} from "cs2/input";
import {isToolActive$,flowJson$,uiLanguage$,
  tr,setLanguage,dbActions as db,bindSession,interceptClose} from "bindings";
import {Instructions} from "./BoardGuide";
import {StartMenu,PlacementTools} from "./PlacementTools";
import {Flow} from "./steps";
import {StepBar} from "./StepBar";
import {StepShell} from "./StepShell";
import {useBoardEditor} from "./useBoardEditor";
import {PositionStep} from "./PositionStep";
import s from "./steps.module.scss";

// React cannot synthesize mouseleave for a button which has already unmounted.
// During movement use the event target, and recheck the stationary pointer
// against the new surfaces after a visit, fold, resize or help toggle.
function usePanelPointer(visible:boolean,key:string,folded:boolean,guide:boolean,language:number){
  const root=useRef<HTMLDivElement>(null);
  const last=useRef<{x:number;y:number}|null>(null),sent=useRef(false);
  useEffect(()=>{
    if(!visible){sent.current=false;last.current=null;return;}
    const send=(over:boolean,force=false)=>{
      if(!force && sent.current===over)return;
      sent.current=over;db.setPanelHover(over);
    };
    const track=(ev:MouseEvent)=>{
      last.current={x:ev.clientX,y:ev.clientY};
      send(!!root.current && ev.target instanceof Node && root.current.contains(ev.target));
    };
    const recheck=()=>{
      const point=last.current,node=root.current;
      if(!point||!node)return;
      const boxes=node.querySelectorAll("[data-bar],[data-menu],[data-strip],[data-work],[data-instructions],[data-feedback]");
      for(let i=0;i<boxes.length;i++){
        if((folded||guide) && boxes[i].hasAttribute("data-work"))continue;
        const r=boxes[i].getBoundingClientRect();
        if(point.x>=r.left && point.x<r.right && point.y>=r.top && point.y<r.bottom){
          send(true,true);return;
        }
      }
      send(false,true);
    };
    const leave=()=>{last.current=null;send(false);};
    // The map may receive the pointer without forwarding another mousemove.
    const out=(ev:MouseEvent)=>{
      const node=root.current;
      if(!node || !(ev.target instanceof Node) || !node.contains(ev.target))return;
      if(ev.relatedTarget instanceof Node && node.contains(ev.relatedTarget))return;
      leave();
    };
    const events=["mousemove","mousedown","mouseup"] as const;
    for(const type of events)window.addEventListener(type,track,true);
    window.addEventListener("mouseout",out,true);
    window.addEventListener("blur",leave);
    window.addEventListener("resize",recheck);
    recheck();
    const timer=window.setTimeout(recheck,145);
    return ()=>{
      window.clearTimeout(timer);
      for(const type of events)window.removeEventListener(type,track,true);
      window.removeEventListener("mouseout",out,true);
      window.removeEventListener("blur",leave);
      window.removeEventListener("resize",recheck);
    };
  },[visible,key,folded,guide,language]);
  return root;
}

export const DynamicBoardPanel:React.FC=()=>{
  const active=useValue(isToolActive$),language=useValue(uiLanguage$),raw=useValue(flowJson$);
  setLanguage(language);
  const f=useMemo<Flow>(()=>{try{return JSON.parse(raw);}catch{return {}; }},[raw]);
  const visible=active && !!f && f.step>=1 && f.step<=4;
  bindSession(visible?f:undefined);
  const key=[f?.session,f?.revision,f?.index,f?.version,f?.step].join("/");
  const [guideKey,setGuideKey]=useState("");
  const guide=visible && guideKey===key;
  const help=(open:boolean)=>setGuideKey(open?key:"");
  const e=useBoardEditor(f||{} as Flow,guide);
  const ratio=()=>typeof window!=="undefined"?window.innerWidth/window.innerHeight:16/9;
  const [aspect,setAspect]=useState(ratio);
  // Shape breakpoints are ratios. Pixel borders depend on the actual game rem.
  const narrow=aspect<1.6;
  const subpixelRem=()=>typeof window!=="undefined" && Math.min(window.innerWidth/1920,window.innerHeight/1080)<1;
  const [smallHeight,setSmallHeight]=useState(subpixelRem);
  useEffect(()=>{
    if(!visible)return;
    const resize=()=>{setSmallHeight(subpixelRem());setAspect(ratio());};
    resize();
    window.addEventListener("resize",resize);
    return ()=>window.removeEventListener("resize",resize);
  },[visible]);
  const [drawer,setDrawer]=useState({key:"",closed:false});
  const menu=f?.step===1;
  const folded=f?.step===2 || (drawer.key===key&&drawer.closed);
  const panel=usePanelPointer(visible,key,folded,guide,language);
  // Keep only the closing page for the 120 ms clip. Never retain a previous
  // step's handlers across a change of entity or revision.
  const [openKey,setOpenKey]=useState("");
  useEffect(()=>{
    if(!visible || !folded){setOpenKey(visible?key:"");return;}
    const timer=window.setTimeout(()=>setOpenKey(""),120);
    return ()=>window.clearTimeout(timer);
  },[folded,key,visible]);
  const lastBack=useRef(-1000),lastKey=useRef(-1000);
  const drag=useRef<null|(()=>void)>(null);
  // A native right-click can arrive during the 400ms edit window. Wait for
  // this sign's acknowledgement before stepping back, at most once.
  const seenBack=useRef({key:"",request:0});
  useEffect(()=>{
    const request=f?.backRequest||0,previous=seenBack.current;
    seenBack.current={key:visible?key:"",request};
    if(!visible || previous.key!==key || request<=previous.request)return;
    back();
  },[visible,key,f?.backRequest]);
  function close(){
    if(e.dialog){e.resetDialogs();return;}
    if(drag.current){drag.current();return;}
    if(f.dragging){db.cancelDrag();return;}
    if(e.invalid)db.toggleTool();
    else e.flush(db.toggleTool);
  }
  function back(){
    const now=Date.now();
    if(now-lastBack.current<100)return;
    lastBack.current=now;
    const input=document.activeElement as HTMLInputElement|null;
    if(guide){help(false);return;}
    if(e.cancel()){if(input?.tagName==="INPUT")input.blur();return;}
    if(input?.tagName==="INPUT"){
      input.dispatchEvent(new KeyboardEvent("keydown",{key:"Escape",bubbles:true,cancelable:true}));
      input.blur();return;
    }
    if(drag.current){drag.current();return;}
    if(f.dragging){db.cancelDrag();return;}
    e.flush(db.stepBack);
  }
  useEffect(()=>{
    if(!visible){help(false);return;}
    // A focused field can consume the DOM key before it reaches document.
    const capture=(event:KeyboardEvent)=>{
      if(guide && event.target instanceof HTMLInputElement && event.key!=="Escape" && event.keyCode!==27){
        event.preventDefault();event.stopImmediatePropagation();return;
      }
      if(event.key!=="Escape" && event.keyCode!==27)return;
      lastKey.current=Date.now();
      if(guide || drag.current) {
        event.preventDefault();event.stopImmediatePropagation();back();
      }
    };
    window.addEventListener("keydown",capture,true);
    const keyDown=(event:KeyboardEvent)=>{
      if(!event.defaultPrevented&&!event.repeat&&(event.key==="Escape"||event.keyCode===27)){
        event.preventDefault();event.stopPropagation();back();
      }
    };
    window.addEventListener("keydown",keyDown);
    interceptClose(close);
    return ()=>{window.removeEventListener("keydown",capture,true);window.removeEventListener("keydown",keyDown);interceptClose();};
  });

  if(!visible)return null;
  const missing=f.placed&&!e.current;
  const height=f.step===4?196:narrow?640:390;
  const fold=()=>{e.resetDialogs();help(false);setDrawer({key,closed:!folded});};
  return <InputActionConsumer actions={{Back:()=>{if(Date.now()-lastKey.current>=100)back();}}} ignoreFocusState>
    <div className={s.root} ref={panel} data-tool="" data-small-height={smallHeight} data-narrow={narrow} data-compact={aspect<(4/3)}
      onContextMenu={event=>{event.preventDefault();event.stopPropagation();}}
      onMouseDown={event=>{if(guide)event.preventDefault();if(event.button===2){event.preventDefault();event.stopPropagation();back();}}}>
      {menu&&!folded&&!guide&&<StartMenu editor={e}/>}
      {f.step===2&&!f.existing&&!guide&&<PlacementTools editor={e}/>}
      <div className={s.drawer} aria-hidden={folded} data-drawer="" style={{height:(folded?0:height+6)+"rem",opacity:guide?0:undefined,pointerEvents:guide?"none":undefined,display:menu||f.step===2?"none":undefined}}>
        {!menu && f.step!==2 && (!folded || openKey===key) && (missing?<div className={s.work}>{tr("正在读取…","Loading…")}</div>:
          f.step===4?<PositionStep key={key} editor={e}/>:<StepShell key={key} editor={e} drag={drag} narrow={narrow} folded={folded}/>)}
      </div>
      <StepBar editor={e} language={language} aspect={aspect} guide={guide} folded={folded} fold={fold} help={()=>help(!guide)} onClose={close}/>
      {f.feedback && !guide && <div className={s.feedback} data-feedback="" role="status">
        <span className={f.feedbackError?s.error:undefined}>{f.feedback}</span>
      </div>}
      {guide && <Instructions flow={f} language={language} kind={f.editing||f.existing?2:f.kind} close={()=>help(false)}/>}
    </div>
  </InputActionConsumer>;
};
