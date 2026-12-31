// Every tab is mounted through the production component tree in a fixed viewport.
// Sizes are design rem, errors are physical pixels.
module.exports=async function inspect(b,o){
 const frame=document.createElement("iframe");
 frame.style.cssText="position:absolute;left:0;top:0;border:none;width:"+o.size[0]+"px;height:"+o.size[1]+"px";
 document.body.appendChild(frame);
 const win=frame.contentWindow,d=win.document;
 d.open();d.write('<!DOCTYPE html><meta charset="utf-8"><style>'+b.css+'</style><body><div id="app"></div></body>');d.close();
 win.React=window.React;win.ReactDOM=window.ReactDOM;
 const {render,load,state,doc,ReactDOM}=setup(win,b);
 const Panel=load("DynamicBoardPanel").DynamicBoardPanel;
 const q=s=>doc.querySelector(s),all=s=>[...doc.querySelectorAll(s)],rect=n=>n.getBoundingClientRect();
 const make=Function("return ("+o.demo+")")(),prepare=Function("return ("+o.prepare+")")();
 const report={screens:0,controls:0,texts:0,align:0,columns:0,previews:0,worst:0,tooltips:0,faults:[],count:0};
 const u=Math.min(win.innerWidth/1920,win.innerHeight/1080),narrow=win.innerWidth/win.innerHeight<1.6,compact=win.innerWidth/win.innerHeight<(4/3);
 if(win.innerWidth!==o.size[0]||win.innerHeight!==o.size[1])throw Error("viewport mismatch");
 let id;
 const check=(ok,name)=>{if(!ok){report.count++;if(report.faults.length<3000)report.faults.push(id+" "+name);}};
 const eq=(x,y,label)=>{const drift=Math.abs(x-y);report.worst=Math.max(report.worst,drift);report.align++;check(drift<=1,label+" "+drift.toFixed(3))};
 const click=sel=>{const el=q(sel);if(!el)throw Error(id+" missing "+sel);ReactDOM.flushSync(()=>el.click());};
 const cy=r=>(r.top+r.bottom)/2;
 for(const lang of o.langs)for(const kind of [0,1]){
   let ref,prior;
   const tabs=kind?["stops","layout","playback","style","files","presets"]:["targets","style","files","presets"];
   for(const c of o.extra?o.extra.filter(item=>!item.onlyBoard||kind):
     [{step:1,menu:true,label:"menu"},{step:3},{step:2,existing:true,label:"select"},{step:3,editing:true,label:"existing"},
      {step:2},{step:2,offset:true},{step:4},...tabs.map(tab=>({step:3,tab}))]){
     const opt={full:true,...c,kind,lang,serial:++report.screens};
     id=[lang,kind,c.step,c.tab||"",c.label||""].join("/");
     const data=prepare(make(opt),opt);Object.assign(state,data.values);
     render(Panel);
     if(c.tab)click('[data-tab="'+c.tab+'"]');
     if(c.help)click("[data-help]");
     if(c.save)click("[data-save]");
     if(c.remove)click("[data-delete]");
     if(c.custom)click('[data-preset="5"]');
     if(c.custom)check(!!q("[data-preset-action]"),"custom preset actions");
     if(c.maintenance)click('[data-preset-action="replace"]');
     await d.fonts.ready;
     for(const a of d.getAnimations())a.finish();
     const bar=rect(q("[data-bar]")),main=q("[data-main]"),btn=rect(main),work=q("[data-work]"),view=q("[data-preview]");
     const menu=q("[data-menu]"),small=c.step===1&&!c.help;
     check(!!work===(c.step>2)&&!!menu===small,"window visibility");
     if(menu){
       const a=rect(q('[data-step="1"]')),box=rect(menu);
       eq(bar.top-box.bottom,6*u,"menu gap");
       const items=all("[data-kind]");check(items.length===3,"three menu items");
       for(const [i,el] of items.entries()){
         const r=rect(el);
         eq(box.left,bar.left,"menu anchor");eq(box.width,196*u,"menu width");
         eq(r.left-box.left,7*u,"menu inset");eq(box.right-r.right,7*u,"menu inset");
         eq(r.height,54*u,"menu item height");eq(rect(el.querySelector("img")).width,76*u,"image width");
         if(i)eq(r.top-rect(items[i-1]).bottom,4*u,"menu spacing");
         check(el.getAttribute("aria-pressed")==="false","menu selection");
       }
       check(main.disabled&&!q("[data-preview]"),"no big window");
     }
     const base=[bar.x,bar.y,bar.width,bar.height,btn.x,btn.y,btn.width,btn.height,+q("[data-bar]").dataset.tier];
     if(prior)base.forEach((n,i)=>eq(n,prior[i],"bar drift "+i));prior=base;
     eq(bar.x,win.innerWidth*.04,"left");eq(bar.bottom,win.innerHeight-98*u,"bottom");
     eq(bar.width,win.innerWidth*.92,"bar width");eq(bar.height,44*u,"bar height");
     eq(btn.width,(win.innerWidth/win.innerHeight<1.5?210:250)*u,"main width");eq(btn.height,36*u,"main height");eq(btn.right,bar.right-4*u,"main right");
     const css=win.getComputedStyle(main);
     check(css.backgroundColor===(main.disabled?"rgb(34, 49, 65)":"rgb(20, 117, 152)"),"main color");
     for(const el of all("[data-step]"))check(el.textContent.length>1,"named steps");
     if(c.step===2){
       check(!!q("[data-reset]")===!!c.offset,"offset reset");
       for(const el of all("[data-toggles] button")){
         check(!!el.getAttribute("aria-label"),"switch label");
         if(c.offset && el===q("[data-toggles] button")){report.tooltips++;check(!!q("[data-reset]").dataset.testTooltip,"tooltip");}
       }
     }
     if(work){
       const r=rect(work);
       eq(r.x,bar.x,"work left");eq(r.width,c.step===4?808*u:bar.width,"width");
       eq(r.height,(c.step===4?196:narrow?640:390)*u,"height");eq(bar.top-r.bottom,6*u,"gap");
       if(c.step!==4){
         const col=rect(view),face=rect(q("[data-screen]"));
         const coords=[col.x,col.y,col.width,col.height,face.x,face.y,face.width,face.height];
         if(ref)coords.forEach((n,i)=>eq(n,ref[i],"preview drift "+i));ref=coords;report.previews++;
         eq(face.width,(compact?356:narrow?400:516)*u,"preview width");eq(face.height,256*u,"face height");
         if(c.tab)check(q("[data-page]").dataset.page===c.tab && all("[data-tab]").length===tabs.length,"wrong page");
       }else{
         const rows=all("[data-axis]");
         check(rows.length===4,"4 axes");
         for(const row of rows){
           const cells=[...row.children];
           cells.forEach((el,i)=>{eq(rect(el).left,rect(rows[0].children[i]).left,"axis left");eq(cy(rect(el)),cy(rect(row)),"axis center");});
           const field=row.querySelector("input"),start=rect(rows[0].querySelector("input"));
           eq(rect(field).left,start.left,"input left");eq(rect(field).right,start.right,"input right");
           check((row.dataset.axis==="3"?/^-?\d+°$/:/^-?\d+\.\d{2} m$/).test(field.value),"unit in input");
         }
       }
     }
     for(const row of all("[data-line],[data-tiles]")){
       const area=rect(row),heading=row.dataset.line==="",cols=row.hasAttribute("data-tiles")&&!kind?(narrow?2:3):4;
       const start=area.left+(heading?64*u:0),pitch=(area.right-start+8*u)/cols;
       let used=0;
       for(const [i,el] of [...row.children].entries()){
         const r=rect(el),span=Number(el.dataset.span||1);
         if(!i&&heading){eq(r.width,56*u,"heading width");eq(area.left,r.left,"heading x");continue;}
         check([1,2,4].includes(span),"invalid span "+span);
         eq(r.left,start+used*pitch,"grid left "+el.textContent.slice(0,16));
         used+=span;eq(r.right,start+used*pitch-8*u,"grid right");
         if(r.height)eq(cy(r),cy(area),"grid vertical center");
         report.columns++;
       }
       check(used===cols,"slots "+used+"/"+cols);
     }
     const controls=[];
     const lines=all("[data-preview-row]");
     for(const [i,line] of lines.entries()){
       const r=rect(line);
       if(i)check(rect(lines[i-1]).bottom<=r.top+1,"preview row overlap");
       for(const el of line.querySelectorAll("*")){
         const box=rect(el);
         check(box.top>=r.top-1&&box.bottom<=r.bottom+1,"preview content crosses row "+el.textContent.slice(0,15));
       }
     }
     const sizes=all("[data-size]"),mounts=all("[data-mount]");
     if(work&&mounts.length)for(const [i,mount] of mounts.entries()){
       eq(rect(mount).left,rect(sizes[i]).left,"mount origin");eq(rect(mount).right,rect(sizes[i]).right,"mount width");
     }
     for(const el of all("[data-tool] *")){
       const r=rect(el);if(!r.width||!r.height)continue;
       const style=win.getComputedStyle(el),label=el.textContent.slice(0,29)||el.getAttribute("aria-label")||el.className;
       const deck=el.closest("[data-deck]"),viewport=el.closest("[data-viewport]");
       const holder=deck||el.closest("[data-instructions],[data-menu],[data-strip],[data-bar],[data-work]");
       if(holder){
         const box=rect(holder);
         check(r.left>=box.left-1&&r.right<=box.right+1&&r.top>=box.top-1&&r.bottom<=box.bottom+1,"out of window "+label);
       }
       if(el.matches("[data-work],[data-page],[data-preview],[data-menu],[data-strip],[data-bar],[data-instructions]")){
         check(el.scrollHeight<=el.clientHeight+1&&el.scrollWidth<=el.clientWidth+1,"overflow "+el.className+" "+el.scrollWidth+"/"+el.clientWidth+" "+el.scrollHeight+"/"+el.clientHeight);
       }
       if(viewport===el)check(el.scrollWidth<=el.clientWidth+1&&el.dataset.axisScroll==="vertical","wrong scroll axis");
       else check(!["auto","scroll"].includes(style.overflowY),"scrollbar "+label);
       if([...el.childNodes].some(n=>n.nodeType===3)){
         report.texts++;
         check(el.childNodes.length===1,"split "+label);
         const t=doc.createRange();t.selectNodeContents(el);const z=t.getBoundingClientRect();
         check(z.width<=r.width+1&&z.left>=r.left-1&&z.right<=r.right+1&&z.top>=r.top-1&&z.bottom<=r.bottom+1,"clip "+label+" "+[z.width,r.width,z.height,r.height].map(n=>n.toFixed(1)).join("/"));
         check(el.scrollWidth<=el.clientWidth+1&&el.scrollHeight<=el.clientHeight+1,"scroll "+label+" "+el.scrollWidth+"/"+el.clientWidth);
         if(holder===q("[data-bar]"))eq(cy(z),cy(bar),"bar text "+label);
       }
       if(!el.matches("button,input"))continue;
       if(c.help&&holder===work)continue;
       const hit=doc.elementFromPoint(r.x+r.width/2,cy(r));
       // Offscreen rows stay mounted. Check their full geometry above, and
       // only their visible portion for collision with fixed controls.
       const top=deck?Math.max(rect(viewport).top,r.top):r.top,bottom=deck?Math.min(rect(viewport).bottom,r.bottom):r.bottom;
       if(cy(r)>=top&&cy(r)<bottom)check(el.contains(hit),"miss "+label);
       else check(!el.contains(hit),"uncropped hit "+label);
       if(bottom<=top)continue;
       for(const [a,other] of controls){
         check(Math.min(r.right,a.right)-Math.max(a.left,r.left)<=1||Math.min(bottom,a.bottom)-Math.max(a.top,top)<=1,"overlap "+label+" / "+other);
       }
       controls.push([{top,bottom,left:r.left,right:r.right},label]);report.controls++;
     }
   }
 }
 return report;
};
