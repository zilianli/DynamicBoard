// D-01..07. Exercise the real panel through its bindings and the cs2/ui boundary.
const assert=require("node:assert/strict"),{run,bundle}=require("./browser.cjs");
const demo=require("./demo.cjs"),catalog=require("./cover-data.json"),{sizes}=require("./covers.cjs");
async function exercise(b,o){
 const frame=document.createElement("iframe");
 frame.style.cssText="position:absolute;left:0;top:0;border:none;width:"+o.size[0]+"px;height:"+o.size[1]+"px";
 document.body.appendChild(frame);
 const win=frame.contentWindow,d=win.document;
 d.open();d.write('<!DOCTYPE html><meta charset="utf-8"><style>'+b.css+'</style><body><div id="app"></div></body>');d.close();
 win.React=window.React;win.ReactDOM=window.ReactDOM;
 const clock=frameClock(win);
 const {render,load,state,doc,ReactDOM,calls}=setup(win,b),Panel=load("DynamicBoardPanel").DynamicBoardPanel;
 const all=(s,n=doc)=>Array.from(n.querySelectorAll(s)),q=(s,n=doc)=>n.querySelector(s),box=n=>n.getBoundingClientRect();
 const make=Function("return ("+o.demo+")")(),flush=ReactDOM.flushSync;
 const click=s=>flush(()=>{(typeof s==="string"?q(s):s).click();});
 const u=Math.min(win.innerWidth/1920,win.innerHeight/1080),narrow=win.innerWidth/win.innerHeight<1.6;
 const result={scenes:0,checks:0,errors:0,worst:0,drift:0,sample:[]};
 let id="",serial=0;
 function check(ok,msg){
   result.checks++;if(!ok){result.errors++;if(result.sample.length<12)result.sample.push(id+" "+msg);}
 }
 const bounds=()=>["[data-work]","[data-preview]","[data-screen]","[data-bar]","[data-main]","[data-search]"].flatMap(sel=>{
   const r=box(q(sel));return [r.x,r.y,r.width,r.height];
 });
 const tile=i=>q('[data-preset="'+i+'"]');
 function stable(start){
   const drift=Math.max(...bounds().map((v,i)=>Math.abs(v-start[i])));
   result.drift=Math.max(result.drift,drift);check(drift<=1,"fixed controls moved "+drift);
 }
 const inside=(el,v)=>box(el).top>=box(v).top-1&&box(el).bottom<=box(v).bottom+1;
 const hit=el=>{const r=box(el);return el.contains(doc.elementFromPoint(r.x+r.width/2,r.y+r.height/2));};
 const type=value=>flush(()=>{
   const input=q("[data-search]");
   Object.getOwnPropertyDescriptor(win.HTMLInputElement.prototype,"value").set.call(input,value);
   input.dispatchEvent(new win.Event("input",{bubbles:true}));
 });
 check(win.innerWidth===o.size[0]&&win.innerHeight===o.size[1],"actual viewport");
 for(let lang=1;lang<=12;lang++)for(const kind of [1,0])for(const editing of [false,true])for(const extra of [0,1,4,30]){
   result.scenes++;id=[lang,kind,editing?"edit":"new",extra].join("/");
   const model=make({lang,kind,step:3,editing,serial:++serial,full:true}),stock=o.catalog.slice(0,18);
   const custom=Array.from({length:extra},(_,i)=>({...stock[i%6],isBuiltIn:false,name:"Local "+(i+1),
      bg:"#41"+(1000+i),streetLayout:i%3}));
   const list=stock.concat(custom),target=extra?list.length-1:5,p=list[target];
   const colors={...p,bgColor:p.bg,primaryColor:p.text,headerBgColor:p.header};
   model.flow.colors=colors;model.flow.presetCategory=p.category;
   Object.assign(model.sign,colors,{panelLayout:""});
   Object.assign(state,model.values,{flowJson:JSON.stringify(model.flow),availablePresetsJson:JSON.stringify(list),
      selectedSignJson:JSON.stringify(model.sign)});
   render(Panel);if(editing)click('[data-tab="presets"]');
   for(const a of doc.getAnimations())a.finish();
   clock.tick(3);
   let v=q("[data-viewport]");
   const start=bounds();
   check(v&&v.dataset.viewport==="reserve"&&v.dataset.axisScroll==="vertical","native vertical Scrollable reserve");
   check(!q("[data-next],[data-prev]"),"unexpected pager");
   if(!v)return result;
   check(tile(target)?.getAttribute("aria-pressed")==="true"&&inside(tile(target),v)&&hit(tile(target)),"selection clipped at open");
   const cols=kind?4:narrow?2:3,rows=all("[data-tiles]"),tiles=all("[data-preset]");
   check(!v.contains(q("[data-search]"))&&!q("[data-viewport] [data-filter],[data-viewport] [data-pick-title]"),"heading scrolled");
   check(v.scrollWidth<=v.clientWidth+1,"horizontal overflow");
   check(tiles.length===(kind?18:6)+extra&&tiles.every(t=>v.contains(t)),"catalog completeness");
   const titles=all("[data-section]",v);
   check(titles.length===Number(!!kind)+1+Number(!!extra)&&titles.every(t=>t.textContent.trim()),"empty or missing heading");
   if(lang===1)check(titles.map(t=>t.textContent).join(" ")===(kind?"各国样式 ":"")+"通用"+(extra?" 我的模板":""),"section order");
   if(kind)check(tiles.slice(0,12).map(n=>n.dataset.preset).join()==="6,9,12,15,7,10,13,16,8,11,14,17","country order");
   const ref=box(q("[data-cover]",tiles[0]));
   for(const row of rows){
     check(row.children.length===cols,"columns");
     const r=box(row),delta=Math.abs(r.height-(kind?(narrow?122:128):(narrow?164:160))*u);
     check(delta<=1,"row height");
     const prev=row.previousElementSibling;
     if(prev)check(Math.abs(r.top-box(prev).bottom-8*u)<=1,"row gap");
   }
   for(const t of tiles){
     const cover=q("[data-cover]",t),r=box(cover),arms=all("[data-arm-shape]",cover);
     const err=Math.max(Math.abs(ref.width-r.width),Math.abs(ref.height-r.height));
     result.worst=Math.max(result.worst,err);check(err<=1,"unequal cover");
     check(box(t).left>=box(v).left-1&&box(t).right<=box(v).left+v.clientWidth+1,"outside gutter");
     if(!kind)check(arms.length===3&&arms.every(a=>inside(a,cover)),"clipped or missing arm");
   }
   v.scrollTop=0;
   // D-06's partial next row was specific to the former first-step window.
   // Both entries now share the tabbed editor and its shorter viewport.
   check(inside(tiles[0],v),"first preset clipped");
   if(!inside(tiles.at(-1),v))check(v.scrollHeight>v.clientHeight,"no vertical scroll range");
   if(!narrow&&!kind)check(tiles.some(n=>{const r=box(q("[data-cover]",n));return r.top<box(v).bottom-1&&r.bottom>box(v).bottom+1;}),"partial street cover");
   v.scrollTop=v.scrollHeight;
   check(inside(tiles.at(-1),v)&&hit(tiles.at(-1)),"last preset not reachable");stable(start);
   const end=v.scrollTop;
   if(extra===30){
     v.scrollTop=0;
     click('[data-step="3"]');click('[data-step="3"]');
     for(const a of doc.getAnimations())a.finish();
     clock.tick(3);
     v=q("[data-viewport]");
     check(inside(tile(target),v),"reopened during collapse");
     v.scrollTop=end;
     click("[data-help]");clock.tick(3);
     check(!!q("[data-instructions]"),"help opened over presets");
     click("[data-main]");clock.tick(3);
     check(q("[data-viewport]")===v&&v.scrollTop===end,"help reset preset list");
     const selected=tile(target-1);
     click(selected);
     check(v.scrollTop===end,"click moved the list");
     if(!kind){
       click(all("[data-preview] [role=group] button")[2]);
       model.sign.streetShape=2;
       state.appearanceJson=JSON.stringify({streetShape:2});
       state.selectedSignJson=JSON.stringify(model.sign);
       render(Panel);check(v.scrollTop===end,"shape change moved the list");
     }
     {
       const action=n=>'[data-preset-action="'+n+'"]';
       const fixed=bounds();
       for(const cmd of ["replace","remove"]){
         const buttons=all("[data-preset-action]");
         check(buttons.length===3&&buttons.every(n=>!v.contains(n)&&hit(n)),"unreachable actions");
         click(action(cmd));
         const confirm=q(action("confirm")),top=box(confirm).top;
         v.scrollTop=0;
         check(!v.contains(confirm)&&hit(confirm)&&box(confirm).top===top,"confirmation scrolled");
         click(action("cancel"));v.scrollTop=end;stable(fixed);
       }
       click(action("apply"));
       check(calls.some(c=>c[0]==="applyStylePreset"&&c[1]===list[target-1].name),"custom apply");
     }
     type("Local");check(v.scrollTop===0&&all("[data-preset]").length===30,"search to top");
     v.scrollTop=v.scrollHeight;type("Local ");
     check(v.scrollTop===0,"query change must reset even with same result count");
     type("impossible-match");
     const empty=q("[data-page]").lastElementChild.textContent.trim();
     check(!q("[data-section],[data-preset]")&&!!empty&&(lang!==1||empty==="没有匹配的预设"),"empty state");
     type("");check(q("[data-viewport]").scrollTop===0,"cleared search");
     if(kind){
       const view=q("[data-viewport]"),orig=box(tile(12)).x;
       view.scrollTop=view.scrollHeight;
       click('[data-filter="P"]');
       check(view.scrollTop===0&&all("[data-preset]").length===4&&tiles.length===48,"filter reset");
       type(tile(12).getAttribute("aria-label"));
       check(all("[data-preset]").length===1&&Math.abs(box(tile(12)).x-orig)<1,"country column after search");
       type("");click('[data-filter=""]');
       check(view.scrollTop===0,"clear filter");
     }
     q("[data-viewport]").scrollTop=0;
     if(editing){click('[data-tab="style"]');click('[data-tab="presets"]');}
     else {
       state.flowJson=JSON.stringify({...model.flow,step:4,reached:4,revision:++serial});render(Panel);
       state.flowJson=JSON.stringify({...model.flow,reached:4,revision:++serial});render(Panel);
     }
     clock.tick(3);
     check(inside(tile(target),q("[data-viewport]")),"reopen selection clipped");
   }
 }
 return result;
}
module.exports={exercise,sizes};
if(require.main===module){
 const b=bundle();
 for(const size of process.argv[2]?[sizes[Number(process.argv[2])]]:sizes){
   const r=run("scroll-"+size.join("-"),exercise,{demo:String(demo),catalog,size},false,size,b);
   console.log(size,r);assert.equal(r.errors,0);
 }
}
