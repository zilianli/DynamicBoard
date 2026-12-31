// Gameface has no visible HTML placeholder. Check real hint nodes and the
// input under their exact text location, without relying on the browser fallback.
const assert=require("node:assert/strict"),{run,bundle}=require("./browser.cjs"),demo=require("./demo.cjs");
async function checkFields(b,o){
 const frame=document.createElement("iframe");
 frame.style.cssText="position:absolute;left:0;top:0;border:0;width:"+o.size[0]+"px;height:"+o.size[1]+"px";
 document.body.appendChild(frame);
 const win=frame.contentWindow,d=win.document;
 d.open();d.write('<!DOCTYPE html><meta charset="utf-8"><style>'+b.css+'</style><body><div id="app"></div></body>');d.close();
 win.React=window.React;win.ReactDOM=window.ReactDOM;
 const {load,render,state,doc,ReactDOM,calls}=setup(win,b);
 const Panel=load("DynamicBoardPanel").DynamicBoardPanel,make=Function("return ("+o.demo+")")();
 const q=s=>doc.querySelector(s),flush=ReactDOM.flushSync;
 const set=Object.getOwnPropertyDescriptor(win.HTMLInputElement.prototype,"value").set;
 let serial=0,axes=0,drift=0;
 const cases=[["targets","setTargetLabel"],["stops","setStationName"],["stops","setRouteOverride"],
  ...[0,1,2].map(i=>["playback","setPosters"+i]),["playback","setHeaderSubtitle"],
  ["playback","setScrollNoticeText"],["save","template"]];
 const check=(ok,msg)=>{if(!ok)throw Error(serial+" "+msg);};
 const near=(a,b,msg)=>{drift=Math.max(drift,Math.abs(a-b));check(Math.abs(a-b)<=1,msg);};
 const rect=el=>el.getBoundingClientRect(),cy=r=>r.y+r.height/2,cx=r=>r.x+r.width/2;
 const stable=(el,box)=>{for(const k of ["left","right","top","bottom"])near(rect(el)[k],box[k],"input moved "+k);};
 const type=(input,value)=>flush(()=>{set.call(input,value);input.dispatchEvent(new win.Event("input",{bubbles:true}));});
 const hintText=el=>{const range=doc.createRange();range.selectNodeContents(el);return range.getBoundingClientRect();};
 for(let lang=1;lang<=12;lang++)for(const [tab,id] of cases){
   const d=make({lang,kind:tab==="targets"?0:1,step:3,serial:++serial});
   const long="港".repeat(75)+"中央";
   if(id==="setTargetLabel")d.sign.targets[0].name=long;
   if(id==="setStationName")d.sign.infoBoard.stationName=long;
   if(id==="setRouteOverride")d.sign.infoBoard.rows[0].dest=long;
   d.values.selectedSignJson=JSON.stringify(d.sign);
   Object.assign(state,d.values);render(Panel);
   const save=tab==="save";
   flush(()=>q(save?"[data-save]":'[data-tab="'+tab+'"]').click());
   for(const a of doc.getAnimations())a.finish();
   const input=q(save?"[data-finish] input":'[data-field="'+id+'"]');
   check(!!input&&!input.hasAttribute("placeholder"),id+" requires a visible hint");
   const hint=()=>input.parentElement.querySelector("[data-field-hint]");
   const initial=hint()?.textContent;
   check(!!initial,id+" missing hint");
   const r=hintText(hint()),box=rect(input);
   check(doc.elementFromPoint(cx(r),cy(r))===input,id+" hint blocks clicks");
   check(r.left>=box.left&&r.right<=box.right,id+" hint overflow");
   near(cy(r),cy(box),id+" hint not centered vertically");
   if(["setTargetLabel","setStationName","setRouteOverride"].includes(id))
     check(initial.endsWith("中央")&&input.parentElement.dataset.testTooltip===long,id+" full hint missing");
   flush(()=>input.focus());
   type(input,"Metro");check(!hint()&&input.value==="Metro",id+" hint must disappear");
   stable(input,box);
   type(input,"");check(hint()?.textContent===initial,id+" hint must return on clearing");
   flush(()=>input.blur());
   if(save){
     calls.length=0;flush(()=>q("[data-save-confirm]").click());
     check(calls.some(([name,value])=>name==="saveStylePreset"&&value===""),"automatic name must remain blank");
   }
 }
 for(let lang=1;lang<=12;lang++){
   Object.assign(state,make({lang,kind:1,step:4,serial:serial+lang}).values);render(Panel);
   for(const a of doc.getAnimations())a.finish();
   for(const input of doc.querySelectorAll("[data-axis] input")){
     const before=input.value,box=rect(input);
     check(win.getComputedStyle(input).textAlign==="center"&&input.scrollWidth<=input.clientWidth+1,"formatted number");
     flush(()=>input.focus());
     const hint=input.parentElement.querySelector("[data-field-hint]");
     check(hint?.textContent===before,"same formatted value on focus");
     const r=hintText(hint);
     near(cx(box),cx(r),"horizontal center");near(cy(box),cy(r),"vertical center");
     stable(input,box);type(input,"-12.45");stable(input,box);
     check(!input.parentElement.querySelector("[data-field-hint]")&&input.value==="-12.45","editable draft");
     flush(()=>input.dispatchEvent(new win.KeyboardEvent("keydown",{key:"Escape",bubbles:true,cancelable:true})));
     check(input.value===before,"Esc did not restore value and unit");
     stable(input,box);axes++;
   }
 }
 return {size:[win.innerWidth,win.innerHeight],checks:serial,axes,drift};
}
const assets=bundle();
for(const size of [[1280,1024],[1620,1080],[1440,1080],[1920,1080],[1920,1200],[2560,1600],[1280,720],[3840,2160]]){
 const r=run("fields-"+size.join("x"),checkFields,{demo:String(demo),size},false,size,assets);
 console.log(r);assert.deepEqual(r.size,size);assert.equal(r.checks,108);assert.equal(r.axes,48);
}
