async function measure(ui,o){
  const {d,win,load,flush,calls,r,q,all,rect,u,check,btn,start}=ui;
  check(win.innerWidth===o.size[0]&&win.innerHeight===o.size[1],"viewport");
  // Reproduce Gameface ignoring text-align on the value between buttons.
  // Measure the actual text range, not the full width of its parent.
  const forceStart=d.createElement("style");
  forceStart.textContent="[data-adjust] + *,[data-adjust] + * * {text-align:left!important}";
  d.head.appendChild(forceStart);
  function geom(){
    r.views++;
    const box=q("[data-studio-body]"),B=rect(box),same=(x,y,msg)=>{
      const delta=Math.abs(x-y);r.max=Math.max(r.max,delta);r.edges++;check(delta<=1,msg+" "+delta);
    };
    const groups=all("[data-studio-group]");
    check(groups.length===3,"all groups visible");
    for(const x of groups)same(rect(x).width,rect(groups[0]).width,"group width");
    const lines=all("[data-line]");
    check(lines.length>5,"missing rows");
    for(const n of lines){
      const a=rect(n),full=n.dataset.line==="full",left=a.left+(full?0:64*u),unit=(a.right-left+8*u)/4;
      same(a.height,28*u,"line height");
      let offset=0;
      for(const el of [...n.children].slice(full?0:1)){
        const p=rect(el),span=+(el.dataset.span||1);
        check([1,2,4].includes(span),"unexpected span");
        same(p.left,left+offset*unit,"left "+el.textContent);
        same(p.right,left+(offset+span)*unit-8*u,"right "+el.textContent);
        offset+=span;
      }
      check(offset===4,"incomplete track "+n.textContent);
    }
    for(const minus of all('[data-adjust$=":-1"]')){
      const holder=minus.nextElementSibling,plus=holder.nextElementSibling;
      const a=rect(minus),b=rect(plus),range=d.createRange();
      range.selectNodeContents(holder.querySelector("span")||holder);
      const text=range.getBoundingClientRect();
      const delta=Math.abs((text.left+text.right-a.right-b.left)/2);
      r.centers++;r.maxCenter=Math.max(delta,r.maxCenter);
      check(text.width>0&&delta<=1,"G-03 "+minus.dataset.adjust+" off center "+delta);
      check(Math.abs(text.top+text.bottom-a.top-a.bottom)<=2,"G-03 value vertical center "+minus.dataset.adjust);
      check(text.left>=a.right-1&&text.right<=b.left+1,"G-03 buttons overlap value");
      same(a.left,rect(minus.parentElement).left,"minus edge");
      same(b.right,rect(minus.parentElement).right,"plus edge");
    }
    const scale=q('[data-adjust="scale:1"]');
    if(scale){
      const reset=q("[data-reset-scale]");
      check(!!reset&&reset.closest("[data-line]")===scale.closest("[data-line]")&&reset.textContent!=="100%","M-02 size reset location and label");
      check(reset?.dataset.testTooltip?.includes("100%")&&reset.dataset.testTooltip===reset.getAttribute("aria-label"),"M-02 size reset percentage");
    }
    const controls=[];
    for(const n of all("[data-studio-body] *")){
      const p=rect(n);
      check(p.left>=B.left-1&&p.right<=B.right+1&&p.top>=B.top-1&&p.bottom<=B.bottom+1,"outside "+n.textContent.slice(0,32));
      if([...n.childNodes].some(k=>k.nodeType===3&&k.textContent.trim())){
        const t=d.createRange();t.selectNodeContents(n);const a=t.getBoundingClientRect();
        check(a.left>=p.left-1&&a.right<=p.right+1&&a.top>=p.top-1&&a.bottom<=p.bottom+1,
          "text "+n.textContent.slice(0,40)+" "+(a.width/u).toFixed(1)+"/"+(p.width/u).toFixed(1)+" "+(a.height/u).toFixed(1)+"/"+(p.height/u).toFixed(1));
      }
      if(!n.matches("button,input"))continue;
      r.hits++;
      check(p.height>0&&p.width>0&&n.contains(d.elementFromPoint(p.x+p.width/2,p.y+p.height/2)),"miss "+n.textContent);
      check(n.scrollWidth<=n.clientWidth+1&&n.scrollHeight<=n.clientHeight+1,"cut "+n.textContent);
      for(const v of controls)check(Math.min(v.right,p.right)-Math.max(v.left,p.left)<=1||Math.min(v.bottom,p.bottom)-Math.max(v.top,p.top)<=1,"overlap "+n.textContent);
      controls.push(p);
    }
    check(box.scrollWidth<=box.clientWidth+1&&box.scrollHeight<=box.clientHeight+1,"body overflow");
  }
  const longName="中心城区直达线路_駅名と路線を改名します.LongName.in.city.png";
  const files={availableBgsJson:JSON.stringify([...Array.from({length:14},(_,i)=>"Test-"+i+".png"),longName]),
    availableFontsJson:JSON.stringify(["Default",...Array.from({length:15},(_,i)=>"Font-"+i+".otf")])};
  await d.fonts.ready;
  for(let lang=1;lang<=12;lang++){
    for(const kind of [0,1])for(const page of ["style","files"]){
      start(lang,kind,page,{},files);geom();
      if(page==="style"){
        flush(()=>ui.editor.setColor({part:0,text:"bad",valid:false,apply:()=>{}}));geom();
      }
    }
    start(lang,1,"layout",{},files);geom();
    btn('[data-area="3"]');geom();btn("[data-choose-png]");geom();
    start(lang,1,"layout",{panelLayout:"",clockOptions:0});geom();
    start(lang,1,"layout",{panelLayout:"H:0,0,20,4;0,3,14,14;0,18,20,2;14,4,6,14"});geom();
    start(lang,1,"files",{bgPng:longName,font:longName+".otf"},files);geom();
    for(const file of [longName,longName+".otf"]){
      const choice=q('[data-file="'+file+'"]');
      check(choice&&choice.textContent.length>10&&choice.dataset.testTooltip===file,"long filename");
    }
    start(lang,1,"files",{},{availableBgsJson:'[""]',availableFontsJson:'["Default"]'});geom();
  }
  if(o.size[0]!==1920||o.size[1]!==1080)return r;
  function expect(sel,...args){
    calls.length=0;btn(sel);
    check(JSON.stringify(calls)===JSON.stringify([args]),sel+" "+JSON.stringify(calls)+" expected "+JSON.stringify(args));
  }
  const set=(sel,action,...args)=>expect("[data-choice='"+sel+"']",action,...args);
  const geometry=load("BoardModules").layouts;
  const writes=start(1,1,"layout");
  for(const [i,kind] of [..."APH"].entries())for(const [j,k] of [2,3,kind==="P"?0:1].entries()){
    const template="[data-choice='template-"+i+"']",ad="[data-choice='ad-"+j+"']";
    for(const order of j===2?[[template,ad]]:[[template,ad],[ad,template]]){
      flush(()=>ui.editor.layout.setDraft(""));
      for(const selector of order)btn(selector);
      check(ui.editor.layout.draft===kind+geometry[k].slice(1),"template order "+order);
    }
  }
  btn("[data-choice='ad-0']");btn("[data-area='3']");btn("[data-choose-png]");
  btn("[data-slot='1']");btn("[data-file='Metro.png']");
  check(writes.at(-1).join(",")==="Central.png,Metro.png,Metro.png"&&q("[data-choose-png]"),"set ad and return");
  btn("[data-choose-png]");btn("[data-clear-ad]");
  check(writes.at(-1).join(",")==="Central.png,,Metro.png","clear ad");
  btn("[data-close-ads]");
  btn("[data-toggle-area]");check(!q("[data-box='3']"),"hide ad area");
  btn("[data-toggle-area]");check(!!q("[data-box='3']"),"restore ad area");
  for(let i=0;i<4;i++)set("nation-"+i,"setLayoutPreset",5+i);
  set("layout-0","setLayoutPreset",0);set("layout-1","setLayoutPreset",4);set("stripe-0","setAlternateRows",false);
  const clock=(mode=4,size=32,align=2,x=80,y=61)=>mode?mode|(size<<3)|(align<<9)|(x<<11)|(y<<18):0;
  for(let n=0;n<=4;n++)set("clock-"+n,"setClock",clock(n));
  for(let n=0;n<=2;n++)set("clock-align-"+n,"setClock",clock(4,32,n));
  set("anchor-0","setClock",clock(4,32,2,80,0));
  expect('[data-adjust="clock:1"]',"setClock",clock(4,34));
  expect('[data-adjust="clock-x:-1"]',"setClock",clock(4,32,2,75));
  expect('[data-adjust="clock-y:1"]',"setClock",clock(4,32,2,80,66));
  expect("[data-pin='1']","setFixedRowCount",1);
  set("paging-1","setEnableScrollZone",false);set("overflow-1","setOverflowMode",1);
  start(1,1,"layout",{panelLayout:"",clockOptions:0});
  set("clock-2","setClock",2|(32<<3)|(2<<9)|(100<<11));
  start(1,1,"style",{textScale:100});
  for(let i=0;i<4;i++)set("design-"+i,"setLayoutPreset",i);
  for(let i=0;i<=4;i++){set("pattern-"+i,"setPattern",i);set("ticker-"+i,"setScrollPattern",i);}
  set("finish-1","setFrameFinish",1);
  for(const [i,v] of [0,.45,.85,1].entries())set("brightness-"+i,"setEmissiveIntensity",v);
  expect('[data-adjust="scale:-1"]',"setTypography",95,0,0);
  set("align-2","setTypography",100,2,0);set("flags-0","setTypography",100,0,1);
  expect("[data-reset-rows]","resetRowColors");
  const parts=load("Palette").colorParts(ui.editor.current).parts;
  check(parts.length===12,"missing colors");
  for(const [i,row] of parts.entries()){
    btn("[data-target-color='"+i+"']");
    const action=["setBackgroundColor","setPrimaryColor","setSecondaryColor","setFrameColor","setAccentColor","setHeaderBgColor","setHeaderTextColor","setScrollBgColor","setScrollTextColor","setClockColor","setRowColor","setRowColor"][i];
    const color=row[3].find(x=>x!==row[1]);
    expect('[aria-label="'+color+'"]',action,...(i>9?[i-10]:[]),color);
  }
  btn("[data-target-color='0']");
  let input=q("[data-color='0']");const original=input.value;
  flush(()=>input.focus());calls.length=0;
  const type=text=>flush(()=>{
    Object.getOwnPropertyDescriptor(win.HTMLInputElement.prototype,"value").set.call(input,text);
    input.dispatchEvent(new win.Event("input",{bubbles:true}));
  });
  type("abc");check(ui.editor.color.valid===false&&input.value==="abc"&&!calls.length,"invalid color");
  type("  #aabbcc ");check(!ui.editor.color&&input.value==="  #aabbcc "&&calls.at(-1)[1]==="#AABBCC","color readback");
  flush(()=>input.dispatchEvent(new win.KeyboardEvent("keydown",{key:"Escape",bubbles:true,cancelable:true})));
  check(input.value===original&&calls.at(-2)[1]===original&&calls.at(-1)[1]===false,"compensate Esc");
  btn("[data-target-color='10']");input=q("[data-color='10']");
  flush(()=>input.focus());type("##K");
  check(!!q("[data-hex-error]")&&q("[data-target-color='11']").disabled,"cross-part lock");
  flush(()=>ui.editor.setStopPage("layout"));
  ui.editor.current.clockOptions=0;
  flush(()=>ui.editor.setStopPage("style"));
  input=q("[data-color='9']");
  check(input.value==="##K","preserve invalid odd-row color despite clock toggle");
  flush(()=>input.focus());calls.length=0;type("1FCA8A");
  check(!ui.editor.color&&JSON.stringify(calls)===JSON.stringify([["setRowColor",0,"#1FCA8A"]]),"correct original row");
  for(const kind of [0,1]){
    start(1,kind,"style",{textScale:135,textAlign:2,textFlags:3});
    expect("[data-reset-scale]","setTypography",100,2,3);
    expect("[data-reset-typography]","setTypography",100,0,0);
  }
  start(1,1,"files",{overlayAlpha:.8},files);
  for(let i=0;i<=12;i++)set("language-"+i,"setBoardLanguage",i);
  set("background-0","setBackgroundMode",0);set("fit-2","setPngFitMode",2);
  expect("[data-alpha='1']","setOverlayAlpha",.85);expect("[data-refresh]","refreshAssets");expect("[data-folder]","openAssetsFolder");
  expect("[data-file='Test-0.png']","setBackgroundPng","Test-0.png");
  expect("[data-file='Font-0.otf']","setFont","Font-0.otf");
  btn("[data-next='font']");btn("[data-next='background']");
  return r;
}
const {run,bundle}=require("./browser.cjs"),demo=require("./demo.cjs"),assert=require("node:assert/strict");
const assets=bundle(),inspect=require('./studio-fixture.cjs')(measure);let errors=0;
for(const size of [[1920,1080],[1920,1200],[2560,1600],[1440,1080],[1280,720],[3840,2160],[1620,1080],[1280,1024]]){
 const report=run("studio-"+size.join("-"),inspect,{size,demo:String(demo)},false,size,assets);
 console.log(size,report.views,report.hits,report.edges,report.max,report.checks,"centers",report.centers,report.maxCenter,report.errors.length,report.errors.slice(0,6));
 assert(report.centers>0);
 errors+=report.errors.length;
}
assert.equal(errors,0);
