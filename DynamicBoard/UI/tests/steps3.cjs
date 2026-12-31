const assert=require("node:assert/strict"),{run}=require("./browser.cjs"),demo=require("./demo.cjs");
async function scenario(b,o){
 const {doc,render,load,state,calls,ReactDOM,win}=setup(window,b);
 const make=Function("return ("+o.demo+")")(),hook=load("useBoardEditor"),old=hook.useBoardEditor;
 let e,serial=0,now=1000;Date.now=()=>now;
 hook.useBoardEditor=f=>e=old(f);
 const Panel=load("DynamicBoardPanel").DynamicBoardPanel,q=s=>doc.querySelector(s),all=s=>[...doc.querySelectorAll(s)];
 const flush=ReactDOM.flushSync,errors=[];
 const check=(ok,msg)=>{if(!ok)errors.push(msg)};
 const click=sel=>{const n=q(sel);if(!n)throw Error("missing "+sel);flush(()=>n.click());};
 function show(opt,flags={}){
   const d=make({...opt,serial:++serial});
   Object.assign(d.flow,flags);Object.assign(state,d.values,{flowJson:JSON.stringify(d.flow)});
   render(Panel);now+=500;calls.length=0;
 }
 function sent(k,...params){
   const a=calls.splice(0).filter(c=>c[0]===k);
   check(JSON.stringify(a)===JSON.stringify([[k,...params]]),k+" "+params+" got "+JSON.stringify(a));
 }
 show({kind:1,step:3});check(!!q("[data-preview]")&&!q("[data-card]"),"L-01 shared window");
 show({step:2});check(!q("[data-work],[data-reset]"),"no offset");click('[data-step="2"]');
 check(!q("[data-work]"),"L-05 no drawer");show({step:2},{hasOffsets:true});
 if(q("[data-reset]")){click("[data-reset]");sent("resetPreviewOffsets");}else check(false,"L-05 reset");
 show({step:4});
 check(!q("[data-turn-step]")&&all("[data-axis] button").length===16,"L-06 16 moves");
 show({kind:1,step:3,full:true});
 check(all("[data-tab]").length===6,"L-07 6 tabs");
 if(errors.length)return {errors};
 for(const kind of [0,1]){
   show({kind,step:3,full:true});
   click('[data-tab="style"]');
   click('[data-preview-row="1"]');
   check(e.stopPage===(kind?"stops":"targets"),"open content");
   check(kind?e.routeKey==="5_5":e.armKey==="arm-1","linked preview");
   click("[data-again]");sent("setAgain",true);
   click("[data-save]");click("[data-save-confirm]");sent("saveStylePreset","");
   const oldRect=q("[data-delete]").getBoundingClientRect();
   click("[data-delete]");
   const cancel=q("[data-cancel]").getBoundingClientRect();
   check(Math.abs(oldRect.x-cancel.x)<1&&Math.abs(oldRect.width-cancel.width)<1,"delete hit position");
   click("[data-cancel]");check(!calls.some(c=>c[0]==="deleteSelected"),"cancel delete");
   click("[data-delete]");click("[data-delete-confirm]");sent("deleteSelected",31,8);
   show({kind,step:3,editing:true});
   click("[data-move]");sent("goStep",2);
   show({kind,step:3});click('[data-tab="style"]');
   flush(()=>e.field(...(kind?["setScrollNoticeText"]:["setTargetLabel","arm-1"])).onChange({target:{value:"地".repeat(70)}}));
   const page=kind?"playback":"targets";
   check(q('[data-tab="'+page+'"]').dataset.error==="true"&&!q("[data-main]").disabled,"L-09 error affordance");
   click("[data-main]");
   check(e.stopPage===page&&!!q("[aria-invalid=true]")&&!calls.some(c=>c[0]==="nextStep"),"error jump");
 }
 show({kind:1,step:3});flush(()=>e.layout.setDraft("H:0,0,20,4;0,3,14,15;0,18,20,2;14,4,6,14"));
 click("[data-main]");check(e.stopPage==="layout"&&q("[data-clash=true]"),"overlap jump");
 show({kind:1,step:3});
 state.selectedSignJson=JSON.stringify({...e.current,playbackMode:1,poster1:"A",poster2:"B|Night",poster3:"C"});
 render(Panel);click('[data-tab="playback"]');
 for(const [i,word] of [[1,"Night"],[2,"C"]]){
   flush(()=>q('[data-field="setPosters'+i+'"]').focus());
   check(q("[data-screen]").textContent.includes(word),"select mixed-mode poster "+i);
 }
 show({kind:0,step:3});click('[data-tab="targets"]');
 click('[data-preview-row="1"]');
 state.selectedSignJson=JSON.stringify({...e.current,targets:e.current.targets.slice(0,1)});
 render(Panel);check(q('[data-preview-row="0"]').getAttribute("aria-pressed")==="true","fallback after removal");
 return {errors};
}
const r=run("steps3",scenario,{demo:String(demo)});console.log(r);assert.deepEqual(r.errors,[]);
