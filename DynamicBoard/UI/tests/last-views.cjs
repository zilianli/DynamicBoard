// Final step, production components + hook, isolated binding transport.
const assert=require("node:assert/strict");
const {run,bundle}=require("./browser.cjs"),demo=require("./demo.cjs");
async function lastViews(b,o) {
  const frame=document.createElement("iframe");
  frame.style.cssText="display:block;position:absolute;top:0;left:0;border:none;width:"+o.size[0]+"px;height:"+o.size[1]+"px";
  document.body.appendChild(frame);
  const win=frame.contentWindow,d=frame.contentDocument;
  d.open();d.write('<!DOCTYPE html><meta charset="utf-8"><style>'+b.css+'</style><body><div id="app"></div></body>');d.close();
  win.React=window.React;win.ReactDOM=window.ReactDOM;
  const {React,ReactDOM,doc,load,render,state,calls}=setup(win,b),h=React.createElement;
  const make=Function("return ("+o.demo+")")();
  const {useBoardEditor,routeKey}=load("useBoardEditor"),{TargetsStep}=load("TargetsStep"),{StopsStep,Playback}=load("StopsStep");
  const s=load("steps.module.scss"),m=load("bindings");
  const ratio=win.innerWidth/win.innerHeight,narrow=ratio<1.6,compact=ratio<(4/3),u=Math.min(win.innerWidth/1920,win.innerHeight/1080);
  const width=win.innerWidth*.92/u-24-(compact?373:narrow?417:541),height=narrow?576:326;
  const q=selector=>doc.querySelector(selector),all=selector=>[...doc.querySelectorAll(selector)];
  const rect=n=>n.getBoundingClientRect(),cy=r=>r.y+r.height/2,cx=r=>r.x+r.width/2;
  const text=n=>{const t=doc.createRange();t.selectNodeContents(n);return t.getBoundingClientRect();};
  const report={size:[win.innerWidth,win.innerHeight],languages:0,runs:0,controls:0,texts:0,alignments:0,maxDrift:0,selections:0,
    paged:0,focused:0,overlong:0,custom:0,actions:0,redirects:0,pages:{},columns:0,errors:[]};
  let editor,id,serial=0;
  const check=(ok,message)=>{if(!ok)report.errors.push(id+" "+message);};
  const same=(a,b,label)=>{
    const drift=Math.abs(a-b);
    report.alignments++;report.maxDrift=Math.max(report.maxDrift,drift);
    check(drift<=1,label+" "+drift.toFixed(2));
  };
  function stable(before,after,label){for(const k of ["x","y","width","height"])same(before[k],after[k],label+" "+k);}
  function Screen({flow,play}){
    editor=useBoardEditor(flow);
    return h("div",{className:s.root,"data-narrow":narrow,"data-compact":compact,"data-small-height":u<1,
      style:{width:width+"rem",height:height+"rem",top:"10rem",left:"10rem",bottom:"auto"}},
      h("div",{className:s.work,style:{width:"100%",height:"100%",padding:0,border:0,marginBottom:0,flexDirection:"column"}},h(play?Playback:flow.kind?StopsStep:TargetsStep,{editor,narrow})));
  }
  const flush=ReactDOM.flushSync,click=n=>flush(()=>n.click());
  const tap=(button,...expected)=>{
    calls.length=0;
    click(button);
    const actual=calls.filter(([name])=>name===expected[0]);
    check(actual.length===1 && JSON.stringify(actual[0])===JSON.stringify(expected),"wrong action "+JSON.stringify({actual,expected}));
    report.actions++;
  };
  const contains=(a,b)=>a.left>=b.left-1 && a.right<=b.right+1 && a.top>=b.top-1 && a.bottom<=b.bottom+1;
  for(let lang=1;lang<=12;lang++){
    report.languages++;
    m.setLanguage(lang);
    for(const page of o.pages){
      const kind=page.startsWith("street")?0:1,empty=page.endsWith("Empty"),long=page.endsWith("Long");
      id=lang+"/"+page;
      const {flow,values,sign}=make({kind,step:3,editing:page.endsWith("Edit"),full:true,over:true,empty,long,lang,serial:++serial});
      if(page==="auto")sign.infoBoard.isAutoMode=true;
      if(page==="streetCustom")sign.targets[0].useCustom=true;
      if(page==="streetNames"){
        sign.targets.forEach((arm,i)=>Object.assign(arm,{directionMode:i,dirLabel:["拓扑","四向","前向","后向","左转","右转"][i],isOutOfRange:false,
          name:"新".repeat(100),customLabel:"港".repeat(20),distance:"21.7 km",straightDistance:"987 m"}));
      }
      if(page==="streetSplit")sign.streetLayout=1;
      if(page==="streetNameOnly")sign.streetLayout=2;
      if(page==="posters")sign.poster1="城际站|Central";
      if(page==="notice")sign.scrollNotice="Boarding · 请依次排队";
      if(page==="subtitle")sign.headerSubtitle="Concourse";
      if(page==="stopsLong"){
        sign.infoBoard.boundTargets[0].kind="铁路换乘";sign.infoBoard.boundTargets[0].noMatchingPlatform=true;
        sign.infoBoard.stationName="站".repeat(80);
        sign.infoBoard.nearbyCandidates[0].kind="Train / metro / tram / bus station";
        sign.infoBoard.nearbyCandidates[1].kind="火车/地铁/电车/公交站";
        for(const row of [...sign.infoBoard.nearbyCandidates,...sign.infoBoard.boundTargets])row.name="街".repeat(100);
      }
      if(page==="routesLong"){
        for(const row of sign.infoBoard.rows){row.dest="很".repeat(20);row.line="W".repeat(40);row.status="正在上下客";row.hasCustomOverride=true;}
      }
      if(page==="stopsMany"){
        const info=sign.infoBoard;
        info.rows=Array.from({length:23},(_,i)=>({...info.rows[0],routeIndex:200+i,dest:"Central "+i}));
        info.nearbyCandidates=Array.from({length:21},(_,i)=>({...info.nearbyCandidates[0],entityIndex:300+i,name:"West "+i}));
      }
      if(page==="postersLong")sign.poster1="A".repeat(61);
      if(page==="notice" || page==="subtitle"){sign.layoutPreset=4;sign.playbackMode=1;sign.pageSpeed=1;}
      values.selectedSignJson=JSON.stringify(sign);
      Object.assign(state,values);
      const play=/^(notice|posters|subtitle)/.test(page);
      render(Screen,{flow,key:serial,play});
      const colors=page==="streetColors" || page==="streetCustom";
      if(page.endsWith("Over")){
        const args=({streetOver:["setTargetLabel","arm-0"],stopsOver:["setStationName"],routesOver:["setRouteOverride",4,5],
          postersOver:["setPosters",0],noticeOver:["setScrollNoticeText"],subtitleOver:["setHeaderSubtitle"]})[page];
        const value="超".repeat(page==="noticeOver"?42:21);
        flush(()=>editor.field(...args).onChange({target:{value}}));
        check(editor.invalid && q("[aria-invalid=true]")?.value===value,"overlong field not preserved");
        check(q("[data-problem]")?.textContent,"error not shown beside the field");
        report.overlong++;
      }
      await doc.fonts.ready;
      const panel=q("[data-content]");
      if(!panel || !Playback){check(false,"missing unified content tabs");return report;}
      report.runs++;report.pages[page]=(report.pages[page]||0)+1;
      const controls=all("button,input");
      for(const field of all("input[data-field]")){
        const hint=field.parentElement.querySelector("[data-field-hint]");
        check(!field.hasAttribute("placeholder"),"Gameface does not draw native placeholder");
        check(field.value?!hint:!!hint?.textContent,"wrong hint state "+field.dataset.field);
        if(hint){
          check(win.getComputedStyle(hint).pointerEvents==="none","hint must let clicks through");
          check(contains(text(hint),rect(field)),"hint outside field "+field.dataset.field);
          same(cy(text(hint)),cy(rect(field)),"hint center "+field.dataset.field);
          if(page==="stopsLong"&&field.dataset.field==="setStationName"){
            check(hint.textContent.includes("…")&&hint.textContent.endsWith("站站"),"short station hint lacks ends");
            check(field.parentElement.dataset.testTooltip===sign.infoBoard.stationName,"full station hint lost");
          }
        }
      }
      check(controls.length>0||page==="streetEmpty","missing controls");
      const groups=[...panel.children];
      check(groups.length===2,"must have exactly two groups");
      same(rect(groups[0]).width,rect(groups[1]).width,"group width");
      same(rect(groups[1]).left-rect(groups[0]).right,(narrow?16:24)*u,"group spacing");
      for(const line of all("[data-line]")){
        const [title,...members]=line.children;
        const full=line.dataset.line==="full",gap=8*u;
        if(!full)same(rect(title).width,56*u,"label "+title.textContent);
        const start=rect(line).left+(full?0:64*u),pitch=(rect(line).right-start+gap)/4;
        let slot=0;
        for(const member of full?[title,...members]:members){
          const span=Number(member.dataset.span||1);
          check([1,2,4].includes(span),"span "+span);
          const r=rect(member);
          same(r.left,start+slot*pitch,"slot start "+member.textContent);
          same(r.right,start+(slot+span)*pitch-gap,"slot end "+member.textContent);
          same(cy(r),cy(rect(line)),"slot centre "+member.textContent);
          const chips=member.querySelectorAll("[data-paint]");
          if(chips.length){
            check(chips.length===8,"palette lost a color");
            chips.forEach((chip,i)=>{
              same(rect(chip).left,start+pitch*i/2,"palette left "+i);
              same(rect(chip).right,start+pitch*(i+1)/2-gap,"palette right "+i);
            });
          }
          slot+=span;report.columns++;
        }
        check(slot===4,"row incomplete "+slot);
      }
      for(const group of groups){
        const list=[...group.querySelectorAll("[data-entry]")];
        list.forEach((line,i)=>{
          const name=line.querySelector("[data-name]");
          check(win.getComputedStyle(name).textAlign==="left","name must be left aligned");
          same(text(name).left,rect(name).left,"name text edge");
          if(line.hasAttribute("data-arm")){
            same(rect(name).left,rect(line).left+64*u,"arm name follows label grid");
            if(page==="streetNames")check(line.querySelector("[data-select-arm] span").textContent===["↑↓","↑↓←→","↑","↓","←","→"][i],"arm mode indicator");
          }
          for(const sel of ["[data-name]","[data-distance]","button:last-child"]){
            const first=list[0].querySelector(sel),current=line.querySelector(sel);
            if(first&&current){
              same(rect(first).left,rect(current).left,sel+" left");
              same(rect(first).right,rect(current).right,sel+" right");
            }
          }
        });
      }
      for(const box of [panel,...groups]){
        check(contains(rect(box),rect(q("."+s.root))),"group outside panel");
        check(box.scrollWidth<=box.clientWidth+1 && box.scrollHeight<=box.clientHeight+1,
          "overflow "+box.className+" "+box.scrollWidth+"/"+box.clientWidth+" "+box.scrollHeight+"/"+box.clientHeight);
      }
      for(const n of all("[data-content] *")){
        if(![...n.childNodes].some(c=>c.nodeType===3))continue;
        check(n.childNodes.length===1,"split text "+n.textContent);
        const t=text(n),r=rect(n);
        report.texts++;
        if(n.closest("[data-line],[data-entry]") || n.tagName==="BUTTON")check(t.height<24*u,"wrap "+n.textContent);
        check(t.width>0 && t.height>0 && contains(t,r),
          "text clipped "+n.textContent+" "+t.width.toFixed(1)+"/"+r.width.toFixed(1)+" "+t.height.toFixed(1)+"/"+r.height.toFixed(1));
        if(n.tagName==="BUTTON" || n.parentElement.classList.contains(s.row) || n.parentElement.classList.contains(s.groupTitle))
          same(cy(t),cy(r),"text centre "+n.textContent);
        if(n.parentElement.classList.contains(s.row) || n.parentElement.classList.contains(s.groupTitle))
          same(cy(t),cy(rect(n.parentElement)),"row "+n.textContent);
      }
      for(const [j,n] of controls.entries()){
        const r=rect(n),label=n.textContent || n.getAttribute("aria-label"),area=rect(panel);
        check(r.width>0 && r.height>0 && n.contains(doc.elementFromPoint(cx(r),cy(r))),"miss "+label);
        check(contains(r,area),"outside "+label);
        if(n.tagName==="INPUT" && n.value && n.scrollWidth>n.clientWidth+1){
          const value=n.value;
          n.setSelectionRange(value.length,value.length);n.scrollLeft=n.scrollWidth;
          check(n.selectionStart===value.length && n.scrollLeft+n.clientWidth>=n.scrollWidth-1 && n.scrollHeight<=n.clientHeight+1,"unreachable end "+label);
          n.setSelectionRange(0,0);n.scrollLeft=0;
          check(n.scrollLeft===0 && n.selectionStart===0 && n.value===value,"unreachable start "+label);
        }else check(n.scrollWidth<=n.clientWidth+1 && n.scrollHeight<=n.clientHeight+1,"clip "+label+" "+n.scrollWidth+"/"+n.clientWidth);
        for(const other of controls.slice(j+1)){
          const a=rect(other);
          check(Math.min(r.right,a.right)-Math.max(r.left,a.left)<=1 || Math.min(r.bottom,a.bottom)-Math.max(r.top,a.top)<=1,
            "collision "+label+"/"+other.textContent);
        }
        report.controls++;
      }
      if(page==="stopsMany"){
        for(const type of ["station","route"]){
          const nav=q('[data-next="'+type+'"]');
          check(!!nav,"missing page control "+type);
          nav.focus();check(doc.activeElement===nav,"pager focus");report.focused++;
          click(nav);
          check(q('[data-previous="'+type+'"]').disabled===false,"page not changed");
          report.paged++;
        }
        click(q("[data-route]"));
        check(editor.routeKey!==routeKey(editor.routes[0]),"route choice must follow page");
        flush(()=>editor.setRouteKey(routeKey(editor.routes.at(-1))));
        check(q('[data-route="222_5"][aria-pressed=true]'),"external preview selection must follow the last route");
        flush(()=>editor.field("setRouteOverride",222,5).onChange({target:{value:"超".repeat(21)}}));
        flush(()=>{editor.setStopPage("style");editor.setRouteKey(routeKey(editor.routes[0]));});
        flush(()=>editor.showIssue());
        check(editor.stopPage==="stops" && q('[data-route="222_5"][aria-pressed=true]') && q('[aria-invalid=true]')?.value==="超".repeat(21),"issue jump to paged route");
        report.redirects++;
      }
      if(play){
        check(all("[data-field]").length===5,"all fields on one page");
        check(q('[data-field=setPosters0]').value===(page==="postersOver"?"超".repeat(21):sign.poster1),"poster content");
        check(q('[data-field=setScrollNoticeText]').value===(page==="noticeOver"?"超".repeat(42):sign.scrollNotice),"notice content");
        check(q('[data-field=setHeaderSubtitle]').value===(page==="subtitleOver"?"超".repeat(21):sign.headerSubtitle),"subtitle content");
      }
      if(page==="streetNames"){
        const key=sign.targets[2].armKey;
        click(all("[data-select-arm]")[2]);
        for(const btn of all("[data-direction]"))tap(btn,"setTargetDirection",key,Number(btn.dataset.direction));
        for(const btn of all("[data-arm-pattern]"))tap(btn,"setArmPattern",key,Number(btn.dataset.armPattern));
        for(const btn of all("[data-paint]"))tap(btn,btn.dataset.paint,key,btn.dataset.hex);
        const buttons=[...all("[data-arm]")[2].querySelectorAll("button")];
        tap(buttons[1],"moveTarget",key,-1);tap(buttons[2],"moveTarget",key,1);tap(buttons[3],"removeTarget",key);
        flush(()=>editor.field("setTargetLabel",key).onChange({target:{value:"超".repeat(21)}}));
        flush(()=>{editor.setStopPage("presets");editor.setArmKey(sign.targets[0].armKey);});
        flush(()=>editor.showIssue());
        check(editor.stopPage==="targets" && q('[data-select-arm="arm-2"][aria-pressed=true]') && q('[aria-invalid=true]')?.value==="超".repeat(21),"issue jump to arm");
        report.redirects++;
      }
      if(page==="posters"){
        for(const btn of all("[data-mode]"))tap(btn,"setPlaybackMode",Number(btn.dataset.mode));
        for(const btn of all("[data-speed]"))tap(btn,"setPageSpeed",Number(btn.dataset.speed));
        flush(()=>editor.field("setPosters",2).onChange({target:{value:"超".repeat(21)}}));
        flush(()=>editor.setStopPage("files"));
        flush(()=>editor.showIssue());
        check(editor.stopPage==="playback" && editor.poster===2 && q('[data-field="setPosters2"]')?.getAttribute("aria-invalid")==="true","issue jump to third poster");
        report.redirects++;
      }
      if(page==="stops"){
        tap(q('[data-auto="true"]'),"setTransitAutoMode",true);
        tap(q('[data-auto="false"]'),"setTransitAutoMode",false);
        tap(q("[data-link]"),"addNearbyTransitCandidate",22,8,36);
        tap(q("[data-unlink]"),"removeTransitTarget",21,8);
        tap(q("[data-content=stops] ."+s.groupTitle+" > button:last-child"),"clearTransitTargets");
        const types=all("[data-content=stops] [data-line]")[1].querySelectorAll("button");
        types.forEach((el,i)=>tap(el,"toggleTransportMaskBit",i));
      }
      if(colors){
        calls.length=0;
        const toggle=q('[data-arm-custom="'+!sign.targets[0].useCustom+'"]');
        click(toggle);
        check(calls.some(c=>c[0]==="setArmUseCustom" && c[1]==="arm-0" && c[2]===!sign.targets[0].useCustom),"arm custom");
        report.custom++;
      }
      if(page==="street" || page==="routes"){
        const path=kind?"[data-route]":"[data-select-arm]";
        const capture=()=>all(path).map(rect);
        const before=capture();
        flush(()=>kind?editor.setRouteKey(routeKey(editor.routes[1])):editor.setArmKey(sign.targets[1].armKey));
        check(all(path)[1].getAttribute("aria-pressed")==="true","preview selection");
        const after=capture();
        before.forEach((r,i)=>stable(r,after[i],"selected "+i));
        click(all(path)[0]);
        check(all(path)[0].getAttribute("aria-pressed")==="true","list selection");
        report.selections++;
      }
    }
  }
  return report;
}
const pages=["street","streetNames","streetEmpty","streetEdit","streetOver","streetLong","streetColors","streetCustom","streetSplit","streetNameOnly",
  "stops","stopsLong","stopsEmpty","stopsEdit","stopsOver","auto","stopsMany","routes","routesEmpty","routesLong","routesOver",
  "posters","postersLong","postersOver","notice","noticeOver","subtitle","subtitleOver"];
process.env.DB_RUN=process.env.DB_RUN||"lastviews";
const assets=bundle();
for(const size of [[1280,1024],[1620,1080],[1440,1080],[1920,1080],[1920,1200],[2560,1600],[1280,720],[3840,2160]]){
  const report=run(process.env.DB_RUN+"-"+size.join("x"),lastViews,{demo:String(demo),size,pages},false,size,assets);
  assert.deepEqual(report.size,size);
  console.log({...report,errors:report.errors.length},report.errors.slice(0,15));
  assert.equal(report.errors.length,0);
  assert.equal(report.languages,12);assert.equal(report.runs,12*pages.length);
  assert.equal(report.selections,24);assert.equal(report.custom,24);assert.equal(report.overlong,72);
  assert.equal(report.actions,12*(38+6+9));assert.equal(report.redirects,36);
  assert(report.texts && report.controls && report.alignments && report.columns && report.paged===24 && report.focused===24);
  assert.equal(Object.keys(report.pages).length,pages.length);
}
