// Run a built MOD against the installed game's public surface. One iframe
// per entry point makes a render exception in one case visible in all four.
const fs=require("node:fs"),path=require("node:path"),assert=require("node:assert/strict");
const {run,bundle}=require("./browser.cjs"),demo=require("./demo.cjs"),catalog=require("./cover-data.json");
const dir=path.resolve(process.argv[3]||process.env.DB_PACKAGE||path.join(__dirname,"../build"));
const assets=bundle(),size=[1458,1176];
assets.code={};
assets.module=fs.readFileSync(path.join(dir,"DynamicBoard.mjs"),"utf8");
assets.css=assets.css.split("background:transparent}")[0]+"background:transparent}\n"+fs.readFileSync(path.join(dir,"DynamicBoard.css"),"utf8");
async function exercise(b,o){
 const make=Function("return ("+o.demo+")")(),report=[];
 for(const kind of [0,1])for(const editing of [false,true]){
   const f=document.createElement("iframe");
   f.style.cssText="position:absolute;inset:0;border:0;width:1458px;height:1176px";
   document.body.appendChild(f);
   const w=f.contentWindow,d=w.document;
   d.open();d.write('<!doctype html><style>'+b.css+'</style><body><div id="app"></div>');d.close();
   w.React=React;w.ReactDOM=ReactDOM;
   const clock=frameClock(w);
   const errors=[],events=[],components={},lookups=[],instances=new Set();
   const entry={kind,step:3,editing,lookups,errors};report.push(entry);
   const check=(ok,msg)=>{if(!ok)errors.push(msg);};
   const onerror=e=>{e.preventDefault();errors.push(e.message);};
   w.addEventListener("error",onerror);window.addEventListener("error",onerror);
   try{
     const {flow,sign,values}=make({lang:1,step:3,editing,kind,full:true,serial:report.length});
     const last={...o.catalog[0],name:"Last custom",isBuiltIn:false,bg:"#113355"};
     const colors={...last,bgColor:last.bg,primaryColor:last.text,headerBgColor:last.header};
     Object.assign(flow,{colors,presetCategory:""});
     Object.assign(sign,colors,{panelLayout:""});
     Object.assign(values,{availablePresetsJson:JSON.stringify(o.catalog.slice(0,18).concat(last)),
       flowJson:JSON.stringify(flow),selectedSignJson:JSON.stringify(sign)});
     const registry=scrollModding(React,o.missing),ui=scrollUI(w);
     w["cs2/api"]={useValue:({key,def})=>values[key]??def,bindValue:(_,key,def)=>({key,def}),
       trigger:(_,key,...args)=>events.push([key,...args])};
     w["cs2/input"]={InputActionConsumer:({children})=>children};
     w["cs2/modding"]={getModule(path,name){
       lookups.push(path+"@"+name);
       return registry.getModule(path,name);
     }};
     w["cs2/ui"]={Tooltip:({children})=>children,FloatingButton:()=>null,Scrollable:props=>{
       check(Object.hasOwn(props,"controller")===!o.missing,"controller prop");
       if(props.controller)instances.add(props.controller);
       return React.createElement(ui.Scrollable,props);
     }};
     const url=w.URL.createObjectURL(new w.Blob([b.module],{type:"text/javascript"}));
     const pkg=await new w.Function("url","return import(url)")(url);
     w.URL.revokeObjectURL(url);
     pkg.default({append:(name,component)=>components[name]=component,extend:()=>{}});
     const root=ReactDOM.createRoot(d.getElementById("app")),flush=ReactDOM.flushSync,q=s=>d.querySelector(s);
     const click=s=>flush(()=>q(s).click());
     const draw=()=>flush(()=>root.render(React.createElement(components.Game)));
     const type=text=>flush(()=>{
       const input=q("[data-search]");
       Object.getOwnPropertyDescriptor(w.HTMLInputElement.prototype,"value").set.call(input,text);
       input.dispatchEvent(new w.Event("input",{bubbles:true}));
     });
     draw();
     check(q("[data-page]")?.dataset.page===(editing?(kind?"stops":"targets"):"presets"),"initial tab");
     if(editing)click('[data-tab="presets"]');
     for(const a of d.getAnimations())a.finish();
     clock.tick(3);
     const v=q("[data-viewport]"),selected=q('[data-preset="18"][aria-pressed="true"]');
     if(!q("[data-main]")||!v||!selected)throw Error("panel or presets disappeared");
     check(lookups.length===1&&lookups[0]==="game-ui/common/hooks/use-scroll-controller.tsx@useScrollController","registry lookup");
     check(v.scrollHeight>v.clientHeight&&v.dataset.viewport==="reserve","no scroll range");
     const rect=n=>n.getBoundingClientRect();
     if(o.missing)check(v.scrollTop===0,"unexpected automatic positioning");
     else check(rect(selected).bottom<=rect(v).bottom+1&&rect(selected).top>=rect(v).top-1,"selected preset clipped");
     v.scrollTop=0;v.scrollTop=v.scrollHeight;
     check(v.scrollTop>0&&rect(selected).bottom<=rect(v).bottom+1,"cannot scroll to last preset");
     click('[data-preset="0"]');
     check(events.some(e=>e[0]==="applyStylePreset"&&e[1]===o.catalog[0].name),"built-in must apply in one click");
     click('[data-preset="18"]');
     check(!events.some(e=>e[0]==="applyStylePreset"&&e[1]===last.name),"custom applied before confirmation");
     click("[data-preset-action=apply]");
     check(events.some(e=>e[0]==="applyStylePreset"&&e[1]===last.name),"preset action lost");
     type("no-match-777");check(!q("[data-preset]")&&q("[data-main]"),"empty search");
     type("");draw();check(q("[data-viewport]")&&q("[data-main]"),"restore after empty search");
     check(instances.size===(o.missing?0:1),"unstable controller or fallback");
     entry.controllers=instances.size;entry.applied=true;
     flush(()=>root.unmount());
   }catch(err){errors.push(String(err));}
   finally{window.removeEventListener("error",onerror);f.remove();}
 }
 return {missing:o.missing,report};
}
for(const mode of process.argv[2]?[process.argv[2]]:["registered","missing"]){
 assert(["registered","missing"].includes(mode));
 const result=run("hook-"+mode,exercise,{missing:mode==="missing",demo:String(demo),catalog},false,size,assets);
 console.log(dir,mode,JSON.stringify(result));
 assert.equal(result.report.length,4);
 assert(result.report.every(r=>!r.errors.length&&r.applied),"preset panel regression: "+mode);
}
