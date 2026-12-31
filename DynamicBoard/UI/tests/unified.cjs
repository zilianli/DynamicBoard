// Actual webpack module with its CSS and the independently built interchange CSS in one page.
const fs=require("node:fs"),path=require("node:path"),assert=require("node:assert/strict");
const {pathToFileURL}=require("node:url"),{base,run,bundle}=require("./browser.cjs");
const demo=require("./demo.cjs"),prepare=require("./steps3-fixture.cjs");
const dir=path.resolve(process.env.DB_PACKAGE||path.join(__dirname,"../build"));
const b=bundle();
b.code={};
b.module=fs.readFileSync(path.join(dir,"DynamicBoard.mjs"),"utf8").replace("coui://ui-mods/",pathToFileURL(dir+"/").href);
b.css=b.css.split("background:transparent}")[0]+"background:transparent}\n"+fs.readFileSync(path.join(dir,"DynamicBoard.css"),"utf8");
b.ic=fs.readFileSync(process.argv[2],"utf8");
async function inspect(b,o){
 const [width,height]=o.size,u=Math.min(width/1920,height/1080);
 const frame=document.createElement("iframe");
 frame.style.cssText="position:absolute;top:0;left:0;border:none;width:"+width+"px;height:"+height+"px";
 document.body.appendChild(frame);
 const w=frame.contentWindow,d=w.document;
 d.open();d.write('<!DOCTYPE html><meta charset="utf-8"><style>'+b.css+'</style><body><div id="app"></div>');d.close();
 w.React=React;w.ReactDOM=ReactDOM;
 const values={},components={},clock=frameClock(w),calls=[];
 w["cs2/api"]={bindValue:(_,key,def)=>({key,def}),useValue:({key,def})=>values[key]??def,trigger:(_,key,...args)=>calls.push([key,...args])};
 w["cs2/ui"]={...scrollUI(w),Tooltip:({children})=>children,FloatingButton:()=>null};
 w["cs2/modding"]=scrollModding(React);
 w["cs2/input"]={InputActionConsumer:({children,actions})=>{w.back=actions.Back;return children;}};
 const url=w.URL.createObjectURL(new w.Blob([b.module],{type:"text/javascript"}));
 const pkg=await new w.Function("url","return import(url)")(url);w.URL.revokeObjectURL(url);
 pkg.default({append:(name,c)=>components[name]=c,extend:()=>{}});
 const make=Function("return ("+o.demo+")")(),prepare=Function("return ("+o.prepare+")")();
 const root=ReactDOM.createRoot(d.querySelector("#app")),flush=ReactDOM.flushSync;
 const q=s=>d.querySelector(s),all=s=>[...d.querySelectorAll(s)],box=n=>n.getBoundingClientRect();
 const errors=[],coords=[],check=(ok,m)=>{if(!ok)errors.push(id+" "+m);};
 let id="",serial=0,mode=0,now=1000,total=0;w.Date.now=()=>now;
 const draw=()=>{flush(()=>root.render(React.createElement(components.Game)));finish();};
 function finish(){for(const a of d.getAnimations())a.finish();clock.tick(4);}
 function show(step,lang=1,kind=1,editing=false){
   id=[width,height,mode,lang,step,kind,editing].join("/");
   const opt={lang,kind,step,editing,serial:++serial,full:true,sample:true,offset:true};
   const m=prepare(make(opt),opt);
   if(kind){m.values.availablePresetsJson=JSON.stringify(o.catalog);}
   if(step===2&&editing)Object.assign(m.flow,{existing:true,editing:false,placed:false,back:"tostep1",reached:2});
   Object.assign(values,m.values,{flowJson:JSON.stringify(m.flow),snapRoadEdge:true});
   now+=500;draw();return m;
 }
 const click=sel=>{flush(()=>q(sel).click());finish();};
 const mouse=(el,button=0)=>flush(()=>el.dispatchEvent(new w.MouseEvent("mousedown",{button,bubbles:true,cancelable:true})));
 function mark(step,lang,help){
   const steps=all("[data-step]").map(n=>box(n).x),main=box(q("[data-main]")).x,back=q("[data-back]");
   const buttons=["undo","help","close"].map(k=>box(q("[data-bar] [data-"+k+"]")));
   const lines=all("[data-bar] > i").map(box),gap=(width/height<1.5?8:12)*u;
   const near=(a,b,tag)=>check(Math.abs(a-b)<=1,tag+" "+a+" vs "+b);
   check(Math.abs(parseFloat(w.getComputedStyle(d.documentElement).fontSize)-u)<.001,"rem "+w.getComputedStyle(d.documentElement).fontSize+" expected "+u);
   check((q("[data-tool]").dataset.smallHeight==="true")===(u<1),"small-height border");
   // Shape breakpoints use the ratio, while usable space uses the game's rem.
   check((q("[data-tool]").dataset.narrow==="true")===(width/height<1.6),"window ratio");
   check((q("[data-bar]").dataset.slim==="true")===(width/height<1.5),"bar ratio");
   if(help)check((q("[data-instructions]").dataset.guideNarrow==="true")===(width/height<1.5),"guide ratio");
   for(const b of buttons)near(b.width,28*u,"icon width");
   near(lines[0].x,box(q('[data-step="4"]')).right+gap,"left separator");
   if(back){
     const range=d.createRange();range.selectNodeContents(back);
     const right=range.getBoundingClientRect();
     near(right.x,box(back).left,"text left");
     near(lines[1].x,box(back).left-gap-1,"right separator");
     check(right.right<=box(back).right+1&&range.getClientRects().length===1,"right label clipped "+back.textContent);
     const edge=[...buttons.map(b=>b.left),...lines.map(l=>l.left)];
     if(lang===1)coords.push({width,height,lang:"zh",step,help,steps,main,right:right.x,buttons:edge.slice(0,3),lines:edge.slice(3)});
   }
   if(back){
     const cs=w.getComputedStyle(back);
     check(cs.backgroundColor==="rgba(0, 0, 0, 0)"&&cs.boxShadow==="none"&&parseFloat(cs.borderLeftWidth)===0,"boxed back");
     check(Math.abs(box(back).width-126*u)<1,"back width");
   }else check(false,"missing right-click");
   for(const el of all("[data-bar] button,[data-prompt],[data-back]")){
     check(el.scrollHeight<=el.clientHeight+1&&el.scrollWidth<=el.clientWidth+1,"overflow "+el.textContent);
   }
   const bar=box(q("[data-bar]"));
   check(Math.abs(bar.height-44*u)<1&&Math.abs(bar.bottom-height+98*u)<1,"bar position");
   for(const surface of all("[data-strip],[data-menu],[data-instructions]")){
     const r=box(surface);
     check(Math.abs(bar.left-r.left)<1&&Math.abs(bar.top-r.bottom-6*u)<1,"surface anchor");
     if(surface.hasAttribute("data-strip"))check(Math.abs(r.height-40*u)<1&&r.right<bar.right,"strip size");
     if(!help)check(!d.elementFromPoint(r.right+6,r.top+5).closest("[data-tool]"),"map obstructed");
   }
   total++;return [...steps,main,...buttons.map(b=>b.left),...lines.map(l=>l.left)];
 }
 async function emptyBoard(preset,mount,lang,frameOn){
   const opt={lang,kind:1,editing:true,empty:true,step:3,mount,size:mount===0?3:1,serial:++serial};
   const m=prepare(make(opt),opt),sign=m.sign;
   id=[width,height,preset.name,mount,lang,frameOn].join("/");
   Object.assign(sign,preset,{bgColor:preset.bg,primaryColor:preset.text,headerBgColor:preset.header,headerSubtitle:"",
      panelLayout:(preset.category||"H")+":0,0,20,4;0,4,20,14;0,18,20,2",showFrame:frameOn,enableScrollZone:true,
      scrollNotice:"M1 · Central",playbackMode:0});
   Object.assign(sign.infoBoard,{rows:[],stationName:"",customStationName:"",emptyPrompt:"请选择车站或站台",hasBoundStop:false});
   Object.assign(values,m.values,{availablePresetsJson:JSON.stringify(o.catalog),selectedSignJson:JSON.stringify(sign)});
   now+=500;draw();
   click('[data-tab="stops"]');
   const face=q("[data-screen]").firstElementChild;
   const start=node=>{const r=d.createRange();r.selectNodeContents(node.firstElementChild);return r.getBoundingClientRect().left;};
   const [title,body,ticker]=face.children;
   check(title&&body&&ticker&&title.textContent&&body.textContent&&ticker.textContent,"unbound content "+face.textContent);
   if(lang===1)check(title.textContent==="待绑定站点"&&body.textContent==="请选择车站或站台","missing unbound prompt");
   const edges=[start(title),start(body),start(ticker)];
   check(Math.max(...edges)-Math.min(...edges)<=1,"preview left "+edges.join("/"));
   check(body.scrollWidth<=body.clientWidth+1&&body.scrollHeight<=body.clientHeight+1,"message overflow");
   total++;return edges;
 }
 if(o.unbound){
   const edges=await emptyBoard(o.catalog[2],2,1,true);
   if(o.shot){await d.fonts.ready;finish();return {};}
   for(const p of o.catalog)for(const mount of [0,1,2,3])for(const lang of [1,2])
     for(const frameOn of [true,false])await emptyBoard(p,mount,lang,frameOn);
   return {edges,total,errors};
 }
 const css=d.createElement("style");css.textContent=b.ic;
 if(o.shot){
   d.head.appendChild(css);
   show(o.step);if(o.help!=null){click("[data-help]");click('[data-guide-topic="'+o.help+'"]');}
   await d.fonts.ready;finish();return {};
 }
 const baselines={};
 for(mode=0;mode<=2;mode++){
   if(mode===1)d.head.appendChild(css);
   if(mode===2)d.head.prepend(css);
   for(let lang=1;lang<=12;lang++){
     for(const step of [1,2,3,4]){
       show(step,lang);
       const ref=baselines[lang]??=mark(step,lang,false);
       const stable=p=>check(p.every((v,i)=>Math.abs(v-ref[i])<=1),"step drift");
       if(lang===1&&mode===0&&step===1)coords.length=0;
       stable(mark(step,lang,false));click("[data-help]");
       for(let i=0;i<5;i++){
         click('[data-guide-topic="'+i+'"]');stable(mark(step,lang,true));
         check(q("[data-help]").getAttribute("aria-pressed")==="true","help not active");
       }
       click("[data-main]");check(!q("[data-instructions]"),"close guide");
     }
   }
 }
 for(const step of [3,4]){
   const m=show(step);
   const input=q(step===3?"[data-search]":"[data-axis] input");
   const value=step===3?"轨交":"-0.30";
   flush(()=>input.focus());
   flush(()=>{Object.getOwnPropertyDescriptor(w.HTMLInputElement.prototype,"value").set.call(input,value);
     input.dispatchEvent(new w.Event("input",{bubbles:true}));});
   input.setSelectionRange(1,2);
   mouse(q("[data-help]"));click("[data-help]");
   check(calls.filter(c=>c[0]==="setEditorBlocked").at(-1)?.[1]===true,"guide gate");
   calls.length=0;
   flush(()=>input.dispatchEvent(new w.KeyboardEvent("keydown",{key:"x",bubbles:true,cancelable:true})));
   if(step===3){
     now+=300;values.flowJson=JSON.stringify({...m.flow,backRequest:1});draw();
     await new Promise(resolve=>setTimeout(resolve,50));
   }else{
     now+=300;flush(()=>input.dispatchEvent(new w.KeyboardEvent("keydown",{key:"Escape",bubbles:true,cancelable:true})));
   }
   check(!q("[data-instructions]")&&input.value===value&&input===d.activeElement&&input.selectionStart===1,"lost editor input");
   check(!calls.some(([k])=>["setDraftValue","stepBack","toggleTool"].includes(k)),"guide committed edits");
   flush(()=>input.blur());
 }
 show(1);click("[data-help]");
 const el=q("[data-guide-topic]"),r=box(el);
 const move=(node,x,y)=>flush(()=>node.dispatchEvent(new w.MouseEvent("mousemove",{bubbles:true,clientX:x,clientY:y})));
 const held=()=>calls.filter(c=>c[0]==="setPanelHover").at(-1)?.[1];
 move(el,r.x+10,r.y+10);check(held(),"guide leaks click");
 mouse(el,2);move(d.body,5,5);check(held()===false&&!q("[data-instructions]"),"map stuck");
 return {total,errors,coords};
}
const sizes=[[1440,1080],[1728,1080],[1920,1080],[1920,1200],[2560,1600],[2560,1080],[1280,720]],coords=[];
for(const size of sizes){
 const opts={size,catalog:require("./cover-data.json").slice(0,18),demo:String(demo),prepare:String(prepare)};
 const id="db12-"+size.join("x");
 if(process.argv.includes("--shots")){
   if(([1440,1920].includes(size[0])&&size[1]===1080)||size[1]===1600){
     run(id+"-unbound",inspect,{...opts,unbound:true,shot:true},true,size,b);
     for(let step=1;step<=4;step++)run(id+"-step-"+step,inspect,{...opts,step,shot:true},true,size,b);
     for(let help=0;help<5;help++)run(id+"-help-"+(help+1),inspect,{...opts,step:3,help,shot:true},true,size,b);
   }
   continue;
 }
 if(process.argv.includes("--unbound")){
   const r=run(id+"-unbound-check",inspect,{...opts,unbound:true},false,size,b);
   console.log(id,r.total,r.edges,r.errors.length,r.errors.slice(0,3));assert.equal(r.errors.length,0);
   continue;
 }
 const r=run(id,inspect,opts,false,size,b);
 console.log(id,r.total,r.errors.length,r.errors.slice(0,5));
 assert.equal(r.errors.length,0);
 for(const step of [1,2,3,4])for(const help of [false,true]){
   const row=r.coords.find(x=>x.step===step&&x.help===help);assert(row);coords.push(row);
 }
}
if(coords.length)fs.writeFileSync(path.join(base,"coordinates.json"),JSON.stringify(coords,null,2));

