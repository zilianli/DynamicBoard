// J-02 and K-01. Exercise the actual webpack module and its hashed CSS selectors.
const assert=require("node:assert/strict"),fs=require("node:fs"),path=require("node:path");
const {run,bundle}=require("./browser.cjs"),demo=require("./demo.cjs");
const catalog=require("./cover-data.json").slice(0,18);
const dir=path.resolve(process.env.DB_PACKAGE||path.join(__dirname,"../build"));
const assets=bundle();
assets.code={};
assets.module=fs.readFileSync(path.join(dir,"DynamicBoard.mjs"),"utf8");
assets.css=assets.css.split("background:transparent}")[0]+"background:transparent}\n"+
  fs.readFileSync(path.join(dir,"DynamicBoard.css"),"utf8");
async function exercise(b,o){
  const f=document.createElement("iframe");
  f.style.cssText="position:absolute;inset:0;border:0;width:"+o.size[0]+"px;height:"+o.size[1]+"px";
  document.body.appendChild(f);
  const w=f.contentWindow,d=w.document;
  d.open();d.write('<!doctype html><style>'+b.css+'</style><body><div id="app"></div>');d.close();
  w.React=React;w.ReactDOM=ReactDOM;
  const values={},components={},clock=frameClock(w);
  w["cs2/api"]={bindValue:(_,key,def)=>({key,def}),useValue:({key,def})=>values[key]??def,trigger:()=>{}};
  w["cs2/ui"]={...scrollUI(w),Tooltip:({children})=>children,FloatingButton:()=>null};
  w["cs2/modding"]=scrollModding(React);
  w["cs2/input"]={InputActionConsumer:({children})=>children};
  const url=w.URL.createObjectURL(new w.Blob([b.module],{type:"text/javascript"}));
  const pkg=await new w.Function("url","return import(url)")(url);
  w.URL.revokeObjectURL(url);
  pkg.default({append:(name,c)=>components[name]=c,extend:()=>{}});
  const root=ReactDOM.createRoot(d.getElementById("app")),make=Function("return ("+o.demo+")")();
  const all=(selector,node=d)=>[...node.querySelectorAll(selector)],box=n=>n.getBoundingClientRect();
  const unit=parseFloat(w.getComputedStyle(d.documentElement).fontSize);
  // Gameface drops automatic left margins on every element, including
  // empty divs. CSSOM expands the shorthand. Keep the other margins intact.
  const selectors=[...d.styleSheets[0].cssRules].filter(r=>r.style?.marginLeft==="auto").map(r=>r.selectorText);
  if(!o.reference)for(const rule of d.styleSheets[0].cssRules)
    if(rule.style?.marginLeft==="auto")rule.style.marginLeft="0";
  const violations=new Set(),errors=[],counts={small:0,large:0,status:0,distance:0,center:0};
  const edges={},visual=[];
  function edge(key,row,bar){
    const r=box(row),t=box(bar),cs=w.getComputedStyle(row);
    const delta=Math.abs(r.right-parseFloat(cs.borderRightWidth)-parseFloat(cs.paddingRight)-t.right);
    const entry=edges[key]??={rows:0,maxPx:0,failed:0};
    entry.rows++;
    entry.maxPx=Math.max(entry.maxPx,delta);
    const left=row.children[bar.parentElement===row?row.children.length-3:row.children.length-2];
    if(!t.width||!t.height||delta>1||t.left<box(left).right-0.1)entry.failed++;
  }
  function covers(street,shape){
    const items=all("[data-preset] [data-cover]");
    if(items.length!==(street?6:18))throw Error("Missing covers: "+items.length);
    for(const el of items){
      const p=o.catalog[Number(el.closest("[data-preset]").dataset.preset)];
      if(street){
        if(Number(el.querySelector("[data-arm-shape]").dataset.armShape)!==shape)throw Error("Wrong street shape");
        if(!p.streetLayout)for(const arm of all("[data-arm-body]",el))edge("street",arm,arm.lastElementChild);
      }else if(!p.category){
        const head=el.querySelector("[data-head]");
        edge("header",head,head.lastElementChild);
        for(const lane of all("[data-lane]",el))edge("route",lane,lane.lastElementChild);
      }else if(p.layoutPreset===6||p.layoutPreset===8){
        const prefix=o.reference?"":"DynamicBoard_";
        for(const row of all('[data-face="P"] [class^="'+prefix+'row_"]',el)){
          if(!row.children[2]?.className.startsWith(prefix+"band_")||row.children.length<4)continue;
          const end=row.lastElementChild;
          edge(p.layoutPreset===6?"germany":"italy",row,end.lastElementChild||end);
        }
      }
      // Optional comparison with steps-9 under normal browser layout. Ignore
      // unpainted wrappers, retain visible content, colours and relative bounds.
      if(o.compare){
        const origin=box(el),paint=[];
        for(const n of [el,...all("*",el)]){
          const s=w.getComputedStyle(n),r=box(n);
          if(s.backgroundColor==="rgba(0, 0, 0, 0)"&&!parseFloat(s.borderTopWidth)&&!n.matches("span"))continue;
          paint.push([n.matches("span")?n.textContent:"",s.color,s.backgroundColor,s.borderColor,s.borderRadius,
            ...[r.left-origin.left,r.top-origin.top,r.width,r.height].map(x=>Math.round(x*64))]);
        }
        visual.push([p.name,shape,paint]);
      }
    }
  }
  let serial=0,minGap=Infinity,maxError=0;
  function draw(kind,editing,p,shape=1){
    const step=o.reference?(editing?4:1):3;
    const {flow,sign,values:v}=make({lang:1,kind,step,editing,menu:false,chosen:true,serial:++serial,full:true});
    const colors={...p,bgColor:p.bg,primaryColor:p.text,headerBgColor:p.header};
    Object.assign(flow,{colors,presetCategory:p.category});
    Object.assign(sign,colors,{streetShape:shape,panelLayout:p.category?p.category+":0,0,20,20":""});
    Object.assign(values,v,{flowJson:JSON.stringify(flow),availablePresetsJson:JSON.stringify(o.catalog),
      appearanceJson:JSON.stringify({...JSON.parse(v.appearanceJson),streetShape:shape}),
      selectedSignJson:JSON.stringify(flow.placed?sign:null)});
    ReactDOM.flushSync(()=>root.render(React.createElement(components.Game)));
    if(editing)ReactDOM.flushSync(()=>d.querySelector('[data-tab="presets"]').click());
    for(const a of d.getAnimations())a.finish();
    clock.tick(3);
    for(const el of all("*")){
      const auto=el.style.marginLeft==="auto"?"inline":selectors.find(s=>el.matches(s));
      if(!auto)continue;
      if(el.closest("[data-cover]")||(el.matches("span")&&el.textContent.trim()))violations.add(auto);
      if(!o.reference && auto==="inline")el.style.setProperty("margin-left","0","important");
    }
  }
  function measure(row,kind,text){
    const label=all("span",row).find(n=>n.textContent===text);
    if(!label)throw Error("Missing "+kind+" "+text+" in "+row.textContent);
    const r=box(row),t=box(label),css=w.getComputedStyle(row);
    const left=r.left+parseFloat(css.borderLeftWidth)+parseFloat(css.paddingLeft);
    const right=r.right-parseFloat(css.borderRightWidth)-parseFloat(css.paddingRight);
    const delta=kind==="center"?(left+right-t.left-t.right)/2:right-t.right;
    maxError=Math.max(maxError,Math.abs(delta));
    if(!t.width||!t.height||Math.abs(delta)>1)errors.push([kind,text,"offset px",delta]);
    if(kind!=="center"){
      // Some small platform covers put a colored stripe before the clock.
      const prev=[...row.children].filter(n=>n!==label&&(n.textContent.trim()||n.style.backgroundColor)).at(-1);
      if(!prev)throw Error("Missing preceding label or stripe for "+text);
      const gap=(t.left-box(prev).right)/unit;
      minGap=Math.min(minGap,gap);
      if(gap<6-.03)errors.push([kind,row.textContent,"gap rem",gap]);
    }
    counts[kind]++;
  }
  for(const [i,p] of o.catalog.entries()){
    draw(1,false,p);
    if(!i)covers(false,null);
    measure(d.querySelector("[data-screen] [data-head]"),"large","14:28");
    if(!i)for(const head of all('[data-preset] [data-cover="H"] [data-head],[data-preset] [data-cover="P"] [data-head]'))
      measure(head,"small","14:28");
    if(!p.category)for(const row of all("[data-screen] [data-lane]"))measure(row,"status","运行中");
  }
  for(const editing of [false,true])for(const shape of [0,1,2])for(const layout of [0,1]){
    draw(0,editing,{...o.catalog[0],streetLayout:layout},shape);
    if(!editing&&layout===0)covers(true,shape);
    const rows=all('[data-screen] [data-layout="'+layout+'"] [data-arm-body]');
    rows.forEach((row,i)=>measure(row,layout?"center":"distance",(320+102*i)+" m"));
  }
  ReactDOM.flushSync(()=>root.unmount());f.remove();
  return {counts,minGap,maxError,violations:[...violations],errors,edges,visual};
}
for(const size of [[1920,1080],[1458,1176]]){
  const options={size,catalog,demo:String(demo),compare:!!process.env.DB_COMPARE};
  const {visual,...result}=run("right-labels-"+size.join("-"),exercise,options,false,size,assets);
  console.log(dir,size,JSON.stringify(result));
  assert.deepEqual(Object.keys(result.edges).sort(),["germany","header","italy","route","street"]);
  for(const [key,n] of Object.entries({germany:4,italy:2,header:6,route:15,street:36}))
    assert.equal(result.edges[key].rows,n,key+" sample count");
  assert.deepEqual(Object.keys(result.edges).filter(k=>result.edges[k].failed),[],"K-01: bars not aligned to the padded edge");
  assert.deepEqual(result.counts,{small:8,large:18,status:18,distance:36,center:36});
  assert.deepEqual(result.violations,[],"Packaged CSS applied automatic left margins to covers or labels");
  assert.deepEqual(result.errors,[],"Right label alignment or spacing");
  if(options.compare){
    const read=ext=>fs.readFileSync(path.join(process.env.DB_COMPARE,"DynamicBoard."+ext),"utf8");
    const ref={...assets,module:read("mjs"),css:assets.css.split("background:transparent}")[0]+"background:transparent}\n"+read("css")};
    const old=run("right-reference-"+size.join("-"),exercise,{...options,reference:true},false,size,ref);
    assert.equal(visual.length,36);
    visual.forEach((v,i)=>assert.deepEqual(v,old.visual[i],"Changed paint: "+v[0]+" shape "+v[1]));
    console.log("Matched steps-9 paint for 18 boards and 6 streets x 3 shapes");
  }
}
