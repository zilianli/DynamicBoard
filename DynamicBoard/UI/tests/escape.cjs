const {run}=require("./browser.cjs"),demo=require("./demo.cjs"),assert=require("node:assert/strict");
async function escapes(b,o){
 const {load,state,calls,doc,render,ReactDOM,win}=setup(window,b);
 const mod=load("useBoardEditor"),hook=mod.useBoardEditor;
 let e,time=1200;Date.now=()=>time;
 mod.useBoardEditor=f=>e=hook(f);
 const Panel=load("DynamicBoardPanel").DynamicBoardPanel;
 const q=s=>doc.querySelector(s),flush=ReactDOM.flushSync,errors=[];
 const check=(ok,msg)=>{if(!ok)errors.push(msg);};
 Object.assign(state,o.values);
 render(Panel);
 const page=name=>flush(()=>e.setStopPage(name));
 page("layout");
 for(const order of ["Back","DOM+Back","Back+DOM"]){
   time+=400;calls.length=0;
   const grip=q("[data-resize]"),r=grip.getBoundingClientRect();
   const mouse=(el,type,dx)=>flush(()=>el.dispatchEvent(new MouseEvent(type,{clientX:r.left+2+dx,clientY:r.top+2,button:0,bubbles:true,cancelable:true})));
   mouse(grip,"mousedown",0);mouse(win,"mousemove",-32);
   for(const source of order.split("+"))flush(()=>source==="Back"?win.back():win.dispatchEvent(new KeyboardEvent("keydown",{key:"Escape",bubbles:true,cancelable:true})));
   mouse(win,"mouseup",-32);
   check(!calls.some(([k])=>["toggleTool","stepBack","setPanels"].includes(k)),order+JSON.stringify(calls));
 }
 page("files");
 function plus(){return doc.querySelector('[data-alpha="1"]');}
 calls.length=0;flush(()=>plus().click());
 check(calls.some(([k,n])=>k==="setOverlayAlpha"&&n===.85),"80 -> 85");
 state.selectedSignJson=JSON.stringify({...o.sign,overlayAlpha:.85});render(Panel);check(plus().disabled,"disable at 85");
 const f={...o.flow,feedback:"此站点已失效",feedbackError:true};
 state.flowJson=JSON.stringify(f);render(Panel);
 check(q("[data-feedback]")?.textContent===f.feedback,"failure message lost");
 state.flowJson=JSON.stringify(o.flow);render(Panel);
 check(!q("[data-feedback]"),"stale feedback");
 page("presets");
 const search=q("[data-page] input");
 time+=400;calls.length=0;
 flush(()=>search.focus());
 flush(()=>search.dispatchEvent(new KeyboardEvent("keydown",{key:"Escape",bubbles:true,cancelable:true})));
 flush(()=>win.back());
 check(!calls.some(([k])=>k==="toggleTool"||k==="stepBack"),"duplicate input back");
 time+=400;
 flush(()=>win.back());
 check(calls.filter(([k])=>k==="stepBack").length===1,"second explicit back");
 return {errors};
}
const o=demo({step:3,kind:1,editing:true});o.sign.overlayAlpha=.80;o.values.selectedSignJson=JSON.stringify(o.sign);
const result=run("escape",escapes,o);
console.log(result);assert.deepEqual(result.errors,[]);

