// J-01. Gameface can attach the scroll controller several frames before layout.
const assert=require("node:assert/strict"),{run}=require("./browser.cjs");
const demo=require("./demo.cjs"),catalog=require("./cover-data.json").slice(0,18);
async function exercise(b,o){
 const make=Function("return ("+o.demo+")")(),results=[],errors=[];
 for(const editing of [false,true])for(const mode of ["late","deck","view","tile","never","fold","unmount","search","filter","click","manual"]){
   const f=document.createElement("iframe");
   f.style.cssText="position:absolute;inset:0;width:1920px;height:1080px;border:none";
   document.body.appendChild(f);
   const win=f.contentWindow,d=win.document;
   d.open();d.write('<!doctype html><style>'+b.css+'</style><body><div id="app"></div>');d.close();
   win.React=window.React;win.ReactDOM=window.ReactDOM;
   const clock=frameClock(win),reads=[],moves=[];
   const proto=win.Element.prototype,rect=proto.getBoundingClientRect,move=proto.scrollTo;
   const which={deck:"[data-deck]",view:"[data-viewport]",tile:"[data-preset]"};
   proto.getBoundingClientRect=function(){
     if(this.matches(which[mode]||"[data-viewport],[data-deck],[data-preset]")){
       reads.push(clock.frame);
       if(mode==="never"||clock.frame<3)return new win.DOMRect();
     }
     return rect.call(this);
   };
   proto.scrollTo=function(x,y){if(this.matches("[data-viewport]"))moves.push([clock.frame,y]);move.call(this,x,y);};
   const {render,load,state,ReactDOM}=setup(win,b),Panel=load("DynamicBoardPanel").DynamicBoardPanel;
   const q=s=>d.querySelector(s),click=s=>ReactDOM.flushSync(()=>q(s).click());
   const {sign,flow,values}=make({kind:1,step:3,editing,full:true}),p=o.catalog[3];
   const colors={...p,bgColor:p.bg,primaryColor:p.text,headerBgColor:p.header};
   Object.assign(flow,{colors,presetCategory:p.category});Object.assign(sign,colors,{panelLayout:""});
   Object.assign(state,values,{flowJson:JSON.stringify(flow),availablePresetsJson:JSON.stringify(o.catalog),
     selectedSignJson:JSON.stringify(sign)});
   render(Panel);if(editing)click('[data-tab="presets"]');
   for(const a of d.getAnimations())a.finish();
   const v=q("[data-viewport]"),tile=q('[data-preset="3"][aria-pressed=true]');
   const check=(ok,msg)=>{if(!ok)errors.push((editing?"edit":"new")+"/"+mode+" "+msg);};
   check(tile&&tile.textContent.includes("城际绿白")&&rect.call(tile).bottom+v.scrollTop>rect.call(v).bottom,"fixture must start below fold");
   clock.tick();
   if(mode==="fold"){
     click('[data-step="3"]');
     check(q("[data-drawer]").getAttribute("aria-hidden")==="true","drawer did not close");
   }
   if(mode==="unmount"){state.isToolActive=false;render(Panel);}
   if(mode==="search")ReactDOM.flushSync(()=>{
     const field=q("[data-search]");
     Object.getOwnPropertyDescriptor(win.HTMLInputElement.prototype,"value").set.call(field," ");
     field.dispatchEvent(new win.Event("input",{bubbles:true}));
   });
   if(mode==="filter"){click('[data-filter="P"]');click('[data-filter=""]');}
   if(mode==="click")click('[data-preset="6"]');
   if(mode==="manual"){v.scrollTop=37;v.dispatchEvent(new win.Event("scroll"));}
   clock.tick();
   const reveal=mode==="late"||!!which[mode];
   if(reveal){
     check(v.scrollTop===0,"moved on zero bounds");
     clock.tick();
     check(rect.call(tile).top>=rect.call(v).top-1&&rect.call(tile).bottom<=rect.call(v).bottom+1,
       "城际绿白 clipped after frame 3");
     const y=v.scrollTop;
     render(Panel);clock.tick(32);
     check(y>0&&v.scrollTop===y&&moves.filter(m=>m[1]>0).length===1,"expected one reveal without reset");
     v.scrollTop=0;click('[data-preset="6"]');clock.tick(5);
     check(v.scrollTop===0,"clicked or scrolled back to selection");
   }else{
     if(mode!=="never")check(!clock.pending,"late callback still scheduled");
     clock.tick(28);
     check(!clock.pending,"still scheduled at frame 30");
     if(mode==="never")check(reads.some(frame=>frame>2)&&Math.max(...reads)<=30,"expected bounded retries");
     check(v.scrollTop===(mode==="manual"?37:0)&&moves.every(m=>m[1]===0),"stale reveal");
   }
   results.push({step:3,editing,mode,moves,reads:[reads[0],reads.at(-1)],pending:clock.pending});f.remove();
 }
 return {results,errors};
}
if(require.main===module){
 const r=run(process.argv[2]||"reveal",exercise,{demo:String(demo),catalog},false,[1920,1080]);
 console.log(r.results.length,"cases",r.errors);assert.deepEqual(r.errors,[]);
}
module.exports={exercise};
