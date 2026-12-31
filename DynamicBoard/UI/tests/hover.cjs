// Simulate the exact loss of mouseout: after a removed button no synthetic leave is delivered.
// A captured move on the map must clear the latch, even if no pointer crossed the bar.
const assert=require("node:assert/strict"),{run}=require("./browser.cjs"),demo=require("./demo.cjs");
async function hover(b,o){
 const {load,state,doc,render,ReactDOM,calls,win}=setup(window,b);
 const make=Function("return ("+o.demo+")")(),Panel=load("DynamicBoardPanel").DynamicBoardPanel;
 const q=s=>doc.querySelector(s),flush=ReactDOM.flushSync;
 let serial=0,checks=0,id,held=false;
 const errors=[],check=(ok,msg)=>{checks++;if(!ok)errors.push(id+" "+msg);};
 function draw(opt){
   Object.assign(state,make({...opt,serial:++serial}).values);render(Panel);
   for(const a of doc.getAnimations())a.finish();
 }
 const center=n=>{const r=n.getBoundingClientRect();return [r.x+r.width/2,r.y+r.height/2];};
 const send=(el,type,[clientX,clientY])=>flush(()=>el.dispatchEvent(new MouseEvent(type,{clientX,clientY,bubbles:true,cancelable:true})));
 function drain(){
   let cmd;
   while(calls.length){
     const a=calls.shift();
     if(a[0]==="setPanelHover")held=a[1];
     if(!["expectStep","setPanelHover","setEditorBlocked"].includes(a[0]))cmd=a[0];
   }
   return cmd;
 }
 const move=(el,pt=center(el))=>{send(el,"mousemove",pt);drain();};
 for(const [name,before,sel,action,after] of [
   ["move",{editing:true,step:3},"[data-move]","goStep",{step:2,editing:true}],
   ["delete",{step:3},"[data-delete-confirm]","deleteSelected",{menu:true}],
   ["edit",{menu:true},'[data-kind="2"]',"pickExisting",{existing:true,step:2}],
   ["street",{menu:true},'[data-kind="0"]',"setMode",{step:2,kind:0}],
   ["board",{menu:true},'[data-kind="1"]',"setMode",{step:2,kind:1}],
   ["first",{step:3,kind:1},'[data-step="1"]',"goStep",{menu:true,chosen:true,kind:1}],
   ["strip",{step:2,kind:1},'[data-size="2"]',"setPlacementSize",{step:2,kind:1,size:2}],
   ["change step",{step:4},'[data-step="3"]',"goStep",{step:3}]
 ]){
   id=name;draw(before);
   if(name==="delete")flush(()=>q("[data-delete]").click());
   const el=q(sel);
   if(!el){check(false,"missing");continue;}
   const pt=center(el);
   send(el,"mouseover",pt);move(el,pt);check(held,"must block the map before click");
   for(const type of ["mousedown","mouseup","click"])send(el,type,pt);
   check(drain()===action,"missing action");draw(after);drain();
   const current=JSON.parse(state.flowJson);
   const nowOver=!!doc.elementFromPoint(...pt)?.closest("[data-bar],[data-menu],[data-strip],[data-work]");
   check(held===nowOver,"stationary after change "+held+" != "+nowOver);
   // No mouseleave / mouseout here. The next event comes from the map.
   move(doc.body,[3,5]);check(!held,"world stuck after button removal");
   const button=q('[data-step="1"]');
   move(button);check(held,"bar lets clicks through");
   move(doc.body,[5,8]);check(!held,"stuck over map");
   if(q("[data-menu]")){
     const r=q("[data-menu]").getBoundingClientRect();
     const blank=doc.elementFromPoint(r.right+10,r.top+32);
     check(!blank.closest("[data-tool]"),"invisible full-width window");
   }
 }
 // H-01: the game may stop sending mousemove after crossing into the world.
 id="mouse out";draw({kind:1,step:3});
 const a=q("[data-search]"),b2=q("[data-main]");
 const out=(from,to)=>flush(()=>from.dispatchEvent(new MouseEvent("mouseout",{relatedTarget:to,bubbles:true})));
 move(a);out(a,b2);
 check(!calls.some(c=>c[0]==="setPanelHover"&&!c[1]),"brief release between controls");
 drain();check(held,"movement inside panel must stay blocked");
 out(b2,doc.body);drain();check(!held,"map exit without a move");
 move(a);out(a,null);drain();check(!held,"missing relatedTarget must clear hover");
 move(b2);out(doc.body,a);drain();check(held,"unrelated exit");
 move(doc.body,[1,2]);check(!held,"move fallback");
 draw({step:3});move(q("[data-save]"));check(held,"save before fold");
 flush(()=>q('[data-step="3"]').click());
 await new Promise(ok=>setTimeout(ok,190));drain();check(!held,"folded window");
 return {checks,errors};
}
const r=run("hover",hover,{demo:String(demo)});console.log(r);assert.deepEqual(r.errors,[]);
