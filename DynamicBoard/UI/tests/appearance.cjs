// Run with node tests/appearance.cjs. No game or web browser required.
const assert = require("node:assert/strict");
const fs = require("node:fs");
const ts = require("typescript");
const React = require("react");
const {renderToStaticMarkup} = require("react-dom/server");
const {calls,state,modules,load,LANGS,picker,palette,DynamicBoardPanel,render}=require("./panel-fixture.cjs");
function buttons(node) {
  if(!React.isValidElement(node))return [];
  return node.type==="button"?[node]:React.Children.toArray(node.props.children).flatMap(buttons);
}
let count=0;
for(const mount of [0,1,2,3]){
  const street=mount===0;
  const field=street?"streetShape":mount===2?"standStyle":"panelShape";
  for(const value of street?[0,1,2]:[0,1])for(const showFrame of [false,true]){
    const appearance={streetShape:2,panelShape:1,standStyle:1,showFrame,[field]:value};
    const props={kind:picker.signKind(street,mount),appearance};
    const choices=buttons(picker.AppearancePicker(props));
    const frame=!street&&mount!==2;
    assert.equal(choices.length,street?3:frame?3:2);
    choices.forEach((button,i)=>{
      const toggle=frame&&i===2;
      const index=i;
      assert.equal(button.props["aria-pressed"],toggle?showFrame:index===value);
      button.props.onClick();
      const a=toggle?{...appearance,showFrame:!showFrame}:{...appearance,[field]:index};
      assert.deepEqual(calls.pop(),["dynamicBoard","setAppearance",a.streetShape,a.panelShape,a.showFrame,a.standStyle]);
    });
    const sample=require("./demo.cjs")({kind:+!street,mount,step:3});
    Object.assign(state,sample.values,{selectedSignJson:JSON.stringify({...sample.sign,...appearance})});
    const panel=render(DynamicBoardPanel);
    assert.ok(panel.includes(render(picker.AppearancePicker,{...props,separateBorder:true})));
    assert.equal(panel.includes("data-border="),frame);
    assert.match(panel,/data-page="presets"/);
    assert.doesNotMatch(panel,/data-kind=/);
    assert.equal((panel.match(/data-preset=/g)||[]).length,6);
    assert.doesNotMatch(panel,/微调高度|管理站点|稍后添加|稍后绑定|应用修改/);
    count++;
  }
}
Object.assign(state,require("./demo.cjs")({step:2,existing:true}).values);
assert.match(render(DynamicBoardPanel),/点一块已经放好的标牌/);
assert.equal((render(DynamicBoardPanel).match(/data-kind=/g)||[]).length,0);
assert.doesNotMatch(render(DynamicBoardPanel),/role="group"|边框/);
Object.assign(state,require("./demo.cjs")({step:3,kind:1,size:3,mount:1}).values);

state.appearanceJson="bad json";
const html=render(DynamicBoardPanel);
assert.match(html,/极简超薄/);
assert.doesNotMatch(html,/圆角矩形/);
const sign={bgColor:"#123456",mode:0,targets:[{armKey:"1:1/2:1",name:"市中心",distance:"350 m"}]};
const streetHtml=render(palette.Palette,{sign});
assert.match(streetHtml,/市中心/);
assert.doesNotMatch(streetHtml,/滚动字/);
const infoHtml=render(palette.Palette,{sign:{...sign,mode:1,infoBoard:{stationName:"中央站",rows:[{dest:"机场"}]}}});
assert.match(infoHtml,/中央站/);
assert.match(infoHtml,/机场/);
assert.match(infoHtml,/滚动字/);
console.log(count+" appearance cases + Totem fallback + both palettes passed");

const dock=modules["./DockPreview"];
const rows=["B1","T1","M1","R1","B2"].map((line,i)=>({
  line,routeIndex:i,routeVersion:1,dest:"终点"+i,status:"运行中",color:"#226699"
}));
const info={...sign,mode:1,mount:1,size:1,entityIndex:1,infoBoard:{stationName:"中央站",rows,stopCount:4}};
let clicked;
const board=dock.DockPreview({sign:info,onRoute:row=>clicked=row});
for (const emptyPrompt of ["请选择车站或站台","附近无匹配站点，请检查交通类型","已选站点无匹配站台，请检查交通类型","本站暂无停靠线路"]) {
  const empty={...info,infoBoard:{...info.infoBoard,rows:[],emptyPrompt}};
  const markup=render(dock.DockPreview,{sign:empty});
  assert.ok(markup.includes(emptyPrompt));
  assert.doesNotMatch(markup,/暂无匹配线路/);
  assert.ok(!render(dock.DockPreview,{sign:empty,poster:"换乘指引|向左走"}).includes(emptyPrompt));
  assert.ok(!render(dock.DockPreview,{sign:{...info,infoBoard:{...info.infoBoard,emptyPrompt}}}).includes(emptyPrompt));
}
assert.equal(buttons(board).length,4);
const queue={...info,layoutPreset:4,previewSlots:6,infoBoard:{...info.infoBoard,
  rows:[{...rows[0],status:"即将进站",passed:"东门",upcoming:"西口"},...rows,...rows]}};
const queueHtml=render(dock.DockPreview,{sign:queue});
assert.equal(buttons(dock.DockPreview({sign:queue})).length,6);
assert.equal((queueHtml.match(/上站 东门/g)||[]).length,1);
assert.equal((queueHtml.match(/下站 西口/g)||[]).length,1);
assert.match(render(dock.DockPreview,{sign:{...queue,bgColor:"#ffffff",lightBackground:true}}),/#7c4200/);
assert.doesNotMatch(render(dock.DockPreview,{sign:{...queue,infoBoard:info.infoBoard}}),/上站|下站/);
buttons(board)[2].props.onClick();
assert.equal(clicked,rows[2]);
buttons(dock.DockPreview({sign,onArm:i=>clicked=i}))[0].props.onClick();
assert.equal(clicked,0);
buttons(dock.Themes({items:[{name:"城际绿白"}]}))[0].props.onClick();
assert.deepEqual(calls.pop(),["dynamicBoard","applyStylePreset","城际绿白"]);
for(const lang of Array.from({length:12},(_,i)=>i+1)){
  for(const kind of [0,1])for(const step of [1,2,3,4]){
    Object.assign(state,require("./demo.cjs")({kind,step,lang,full:true,editing:step===3}).values);
    const markup=render(DynamicBoardPanel);
    assert.equal((markup.match(/data-step=/g)||[]).length,4);
    assert.equal((markup.match(/data-work=/g)||[]).length,Number(step>2));
    if(step===3)assert.equal((markup.match(kind?/data-page="stops"/g:/data-arm=/g)||[]).length,kind?1:6);
    assert(!markup.includes("data:image"));
  }
  const {tr}=modules.bindings;
  for(const [mount,size] of [[0,1],[2,3],[2,1],[1,1],[3,1]]){
    Object.assign(state,require("./demo.cjs")({kind:+!!mount,step:2,mount,size,lang}).values);
    const bar=render(DynamicBoardPanel);
    assert(!bar.includes("data-work=")&&!bar.includes("data-reset="));
    assert.equal((bar.match(/data-toggles=/g)||[]).length,1);
  }
}
console.log("96 live pages, 60 bar-only placement modes, full targets and existing-sign picker passed");
modules.bindings.setLanguage(1);modules.bindings.bindSession();state.isToolActive=false;state.uiLanguage=1;
assert.equal(render(DynamicBoardPanel),"");
calls.length=0;
function inputs122(node){
  if(!React.isValidElement(node))return [];
  if(node.type==="input")return [node.props];
  return React.Children.toArray(node.props.children).flatMap(inputs122);
}
const slots=[];
let cursor=0;
modules.react={...React,useEffect:()=>{},useMemo:fn=>fn(),useState:initial=>{
  const index=cursor++;
  if(index>=slots.length) slots.push(initial);
  return [slots[index],value=>slots[index]=typeof value==="function"?value(slots[index]):value];
}};
function findText(node,text) {
  if(!React.isValidElement(node)) return [];
  const children=node.props.children;
  if(children===text) return [node];
  return React.Children.toArray(children).flatMap(child=>findText(child,text));
}
const boundTargets=[{name:"西站",kind:"火车",entityIndex:29,entityVersion:7,routes:0,noMatchingPlatform:true},
  {name:"东站",kind:"地铁",entityIndex:31,entityVersion:3,routes:1}];
const filtered={...queue,infoBoard:{...queue.infoBoard,rows:[...rows, {...rows[0],dest:"反向站"}],
  hasBoundStop:true,boundTargets,nearbyCandidates:[],transportMask:8}};
const mod=load("mods/BoardModules.tsx");
assert.ok(!mod.valid(mod.decode("H:0,0,20,4;0,3,20,17;-;-")));
assert.ok(mod.valid(mod.decode("P:0,0,20,5;0,5,20,15;-;-")));
slots.length=0;
let layout;
function draw(){
  cursor=0;
  const sign={...filtered,size:2,ads:["","",""]};
  layout=mod.boardDraft(sign,...modules.react.useState(null));
  return mod.BoardModules({sign,layout,edit:true,files:["广告.png","蓝.png"]});
}
findText(draw(),"右侧广告")[0].props.onClick();
findText(draw(),"广告.png")[0].props.onClick();
findText(draw(),"2 · 空")[0].props.onClick();
findText(draw(),"蓝.png")[0].props.onClick();
assert.ok(renderToStaticMarkup(draw()).includes("1 · 广告.png"));
assert.ok(renderToStaticMarkup(draw()).includes("2 · 蓝.png"));
findText(draw(),"完整显示")[0].props.onClick();
assert.deepEqual(calls.pop(),["dynamicBoard","setPngFitMode",2]);
const unsaved=renderToStaticMarkup(draw());
assert.doesNotMatch(unsaved,/应用分区|撤销草稿/);
draw(); layout.apply();
assert.deepEqual(calls.pop(),["dynamicBoard","setAds","广告.png","蓝.png",""]);
assert.deepEqual(calls.pop(),["dynamicBoard","setPanels","H:0,0,20,4;0,4,14,14;0,18,20,2;14,4,6,14"]);
findText(draw(),"站台单班")[0].props.onClick();
assert.match(renderToStaticMarkup(draw()),/终点0/);
assert.doesNotMatch(renderToStaticMarkup(draw()),/终点1|反向站/);
findText(draw(),"门厅多行")[0].props.onClick();
assert.match(renderToStaticMarkup(draw()),/终点1/);
findText(draw(),"右侧广告")[0].props.onClick();
findText(draw(),"车站自动")[0].props.onClick();
assert.match(renderToStaticMarkup(draw()),/广告\.png\s+\/\s+蓝\.png/);
draw(); layout.apply();
assert.deepEqual(calls.pop(),["dynamicBoard","setAds","广告.png","蓝.png",""]);
assert.deepEqual(calls.pop(),["dynamicBoard","setPanels","A:0,0,20,4;0,4,14,14;0,18,20,2;14,4,6,14"]);
findText(draw(),"无广告")[0].props.onClick();
draw(); layout.apply();
assert.deepEqual(calls.pop(),["dynamicBoard","setAds","广告.png","蓝.png",""]);
assert.deepEqual(calls.pop(),["dynamicBoard","setPanels","A:0,0,20,4;0,4,20,14;0,18,20,2;-"]);
// Advertising geometry and station mode must be independent in either click order.
for(const [mode,kind] of [["车站自动","A"],["站台单班","P"],["门厅多行","H"]]){
  for(const [ad,geometry] of [["右侧广告",":0,0,20,4;0,4,14,14;0,18,20,2;14,4,6,14"],
                              ["底部广告",":0,0,20,3;0,3,20,11;-;0,14,20,6"]]){
    for(const order of [[mode,ad],[ad,mode]]){
      slots.length=0;
      for(const label of order)findText(draw(),label)[0].props.onClick();
      draw(); layout.apply();
      assert.deepEqual(calls.pop(),["dynamicBoard","setPanels",kind+geometry],order.join(" → "));
    }
  }
}
slots.length=0;
cursor=0;
const rail={...filtered,size:0,autoSingle:true,ads:["广告.png","",""],panelLayout:"A:0,0,20,4;0,4,14,14;0,18,20,2;14,4,6,14",
  infoBoard:{...filtered.infoBoard,rows:[{...rows[0],dest:"火车站（中型）#1 → 火车站（中型）#3"}]}};
const railView=renderToStaticMarkup(mod.BoardModules({sign:rail,edit:false,files:[]}));
assert.match(railView,/火车站（中型）#1<\/div><div[^>]*>→ 火车站（中型）#3/);
cursor=0;
rail.infoBoard.rows[0].dest="国际航空港城际客运铁路综合换乘中心航站楼#1 → 国际航空港城际客运铁路综合换乘中心航站楼#3";
rail.size=3;
const narrowView=renderToStaticMarkup(mod.BoardModules({sign:{...rail,layoutPreset:0,overflowMode:1},edit:true,files:[]}));
assert.match(narrowView,/…[^<]*#1<\/div><div[^>]*>→ [^<]*…[^<]*#3/);
// DynamicQueue on a totem uses fixed cells even with forced scrolling.
const portraitRow={...rail.infoBoard.rows[0],line:"R1",portraitDest:"火车站#3",portraitNext:"中央站#2",
  portraitStatus:"将进站",portraitWait:"23",passed:"旧站",upcoming:"旧下站"};
const portraitSign={...rail,layoutPreset:4,overflowMode:1,ads:["","",""],
  infoBoard:{...rail.infoBoard,rows:[portraitRow]}};
function queuePreview(sign,edit=false,files=[]){
  slots.length=0;
  cursor=0;
  return renderToStaticMarkup(mod.BoardModules({sign,edit,files}));
}
for(const html of [render(dock.DockPreview,{sign:portraitSign}),queuePreview(portraitSign),queuePreview(portraitSign,true)]){
  for(const field of ["R1","将进站","开往 火车站#3","下一站 中央站#2","等候","23"])
    assert.ok(html.includes(">"+field+"<"),field);
  assert.doesNotMatch(html,/国际航空港|旧站|旧下站|分钟/);
}
const portraitMulti={...portraitSign,autoSingle:false,infoBoard:{...rail.infoBoard,rows:[
  {...portraitRow,portraitWait:"0"}, {...portraitRow,portraitDest:"火车站#1",portraitWait:"",portraitNext:""}]}};
const multiView=queuePreview(portraitMulti);
assert.match(multiView,/>等候<\/div><div>0<\/div>/);
assert.match(multiView,/>等候<\/div><div>—<\/div>/);
assert.match(multiView,/>开往 火车站#1<\/div>/);
assert.match(multiView,/>下一站 —<\/div>/);
assert.doesNotMatch(multiView,/选择 PNG|旧下站/);
assert.match(queuePreview({...portraitMulti,ads:["车站.png","",""]}),/车站\.png/);
assert.match(queuePreview(portraitMulti,true),/选择 PNG/);
const missingAd={...portraitMulti,ads:["海报.png","",""]};
assert.doesNotMatch(queuePreview(missingAd,false,["","广告.png"]),/海报.png|选择 PNG|width:70%/);
assert.match(queuePreview(missingAd,true,["","广告.png"]),/海报.png/);
assert.match(queuePreview(missingAd,false,[""]),/海报.png/);
assert.match(queuePreview(missingAd,false,["海报.PNG"]),/海报.png/);
const arrivals=["运行中","即将进站","正在上下客","已出站","正在上下客"].map((status,i)=>({
  ...portraitRow,status,portraitStatus:status,line:"M1",dest:"方向"+i,portraitDest:"方向"+i
}));
for(const size of [2,3]){
  const sign={...portraitMulti,size,previewSlots:3,infoBoard:{...portraitMulti.infoBoard,rows:arrivals}};
  assert.deepEqual(dock.previewRows(sign,5),[2,4,1,0,3].map(i=>arrivals[i]));
  assert.deepEqual(dock.previewRows(sign,3),[2,4,1].map(i=>arrivals[i]));
  assert.deepEqual(arrivals.map(r=>r.dest),["方向0","方向1","方向2","方向3","方向4"]);
  const preview=dock.DockPreview({sign,onRoute:r=>clicked=r});
  buttons(preview)[1].props.onClick();
  assert.equal(clicked,arrivals[4]);
  const html=renderToStaticMarkup(preview);
  assert.doesNotMatch(html,/方向0|方向3/);
  for(const view of [html,queuePreview(sign)]){
    assert.match(view,/方向2.*方向4.*方向1/);
    assert.match(view,/#43ec90/);
    assert.match(view,/#ffca46/);
    assert.match(view,/#226699/);
  }
  assert.match(queuePreview(sign),/#f5f5f5/);
  const pale=queuePreview({...sign,bgColor:"#ffffff",lightBackground:true});
  for(const color of ["#1c1c1c","#005830","#7c4200"])assert.ok(pale.includes(color));
  assert.deepEqual(dock.previewRows({...sign,layoutPreset:0},3),arrivals.slice(0,3));
}
const wideQueue=queuePreview({...portraitSign,size:2});
for (const size of [4,5]) {
  assert.equal(queuePreview({...portraitSign,size}),wideQueue,"XL and XXL share the L queue");
  assert.equal(dock.boardLayoutSize(size),2);
  assert.equal(dock.isWideBoard(size),true);
}
assert.doesNotMatch(wideQueue,/>等候<|>开往 /);
assert.match(wideQueue,/#1<\/div><div[^>]*>→ [^<]*#3/);
slots.length=0;
cursor=0;
const hallRows=[
  {...rows[0],line:"R1",dest:"火车站（中型）#1 → 火车站（中型）#3",status:"即将进站"},
  {...rows[0],line:"B1",dest:"欧式公交站牌#1 → 欧式公交站牌#1（环线）",status:"正在上下客"},
  {...rows[0],line:"T1",dest:"北站 → 南站",status:"运行中"},
  {...rows[0],line:"R1",dest:"火车站（中型）#3 → 火车站（中型）#1",status:"正在上下客"},
  ...rows.slice(0,2)
];
const hall={...rail,size:2,autoSingle:false,infoBoard:{...rail.infoBoard,rows:hallRows}};
const hallView=renderToStaticMarkup(mod.BoardModules({sign:hall,edit:false,files:[]}));
{
  const striped={...hall,alternateRows:true,oddRowColor:"#132948",evenRowColor:"#F4F7FC",
    layoutPreset:4,previewSlots:4,panelLayout:"H:0,0,20,4;0,4,20,14;0,18,20,2;-"};
  assert.doesNotMatch(streetHtml,/交替行色|偶数行|重置行色/);
  assert.doesNotMatch(infoHtml,/偶数行|重置行色/);
  assert.match(render(palette.Palette,{sign:striped}),/交替行色.*奇数行.*偶数行.*重置行色/);
  for(const markup of [render(dock.DockPreview,{sign:striped}),queuePreview(striped),queuePreview(striped,true)]){
    assert.match(markup,/background-color:#132948.*background-color:#F4F7FC.*background-color:#132948/);
  }
  assert.doesNotMatch(render(dock.DockPreview,{sign:{...striped,previewSlots:1}}),/#132948|#F4F7FC/);
  assert.doesNotMatch(queuePreview({...striped,alternateRows:false}),/#132948|#F4F7FC/);
  const approaching={status:"即将进站"};
  assert.equal(dock.rowPaint(striped,approaching,0,2).color,"#ffca46");
  assert.equal(dock.rowPaint(striped,approaching,1,2).color,"#7c4200");
  assert.equal(dock.rowPaint({...striped,layoutPreset:0,primaryColor:"#FFFFFF"},approaching,1,2).color,"#0A0F1C");
  slots.length=0;
  const interactivePalette=load("mods/Palette.tsx");
  const paletteView=()=>{cursor=0;return interactivePalette.Palette({sign:striped});};
  const controls=()=>buttons(paletteView());
  function clickPart(name){
    controls().find(b=>React.Children.toArray(b.props.children).includes(name)).props.onClick();
  }
  clickPart("沿用模板");
  assert.deepEqual(calls.pop(),["dynamicBoard","setAlternateRows",false]);
  clickPart("交替行色");
  assert.deepEqual(calls.pop(),["dynamicBoard","setAlternateRows",true]);
  for(const [slot,name] of ["奇数行","偶数行"].entries()){
    clickPart(name);
    controls().find(b=>b.props["aria-label"]==="#1D4ED8").props.onClick();
    assert.deepEqual(calls.pop(),["dynamicBoard","setRowColor",slot,"#1D4ED8"]);
    inputs122(paletteView())[0].onChange({target:{value:"#abc"}});
    assert.ok(controls().find(b=>b.props.children==="应用").props.disabled);
    inputs122(paletteView())[0].onChange({target:{value:"  #a4C19e "}});
    inputs122(paletteView())[0].onKeyDown({key:"Enter"});
    assert.deepEqual(calls.pop(),["dynamicBoard","setRowColor",slot,"#A4C19E"]);
  }
  clickPart("重置行色");
  assert.deepEqual(calls.pop(),["dynamicBoard","resetRowColors"]);
  console.log("Alternating backgrounds, scoped palette controls and per-row contrast passed");
}
for(const size of [4,5]){
  slots.length=0;
  cursor=0;
  assert.equal(renderToStaticMarkup(mod.BoardModules({sign:{...hall,size},edit:false,files:[]})),hallView);
}
assert.match(hallView,/#1\s*→[^<]*#3</);
assert.match(hallView,/#1\s*→[^<]*#1（环线）</);
assert.match(hallView,/北站 → 南站/);
assert.match(hallView,/#3\s*→[^<]*#1</);
cursor=0;
slots.length=0;
const wideHall=renderToStaticMarkup(mod.BoardModules({sign:{...hall,panelLayout:"H:0,0,20,4;0,4,20,16;-;-"},edit:false,files:[]}));
assert.ok(wideHall.includes(hallRows[0].dest) && wideHall.includes(hallRows[1].dest));
assert.match(hallView,/…[^<]*#3</,"fit the long R1 endpoint before CSS truncation");
slots.length=0;
cursor=0;
const classicPortrait={...hall,size:3,layoutPreset:0,overflowMode:1};
const portraitHall=renderToStaticMarkup(mod.BoardModules({sign:{...classicPortrait,panelLayout:"H:0,0,20,4;0,4,11,14;0,18,20,2;11,4,9,14"},edit:false,files:[]}));
assert.match(portraitHall,/正在上下客<\/span><\/div><div[^>]*>#1→#1（环线）</);
assert.match(portraitHall,/#3\s*→[^<]*#1</);
for(const cols of [11,14]){
  slots.length=0;
  cursor=0;
  const panelLayout=`H:0,0,20,4;0,4,${cols},14;0,18,20,2;${cols},4,${20-cols},14`;
  const sign={...classicPortrait,panelLayout,infoBoard:{...hall.infoBoard,rows:hallRows.map(r=>({...r,passed:"红色前站",upcoming:"绿色后站"}))}};
  const view=renderToStaticMarkup(mod.BoardModules({sign,edit:false,files:[]}));
  for(const name of ["红色前站","绿色后站"])assert.equal(view.split(name).length-1,cols===14?6:0);
}
// Woburn 15: check actual neighbor spans, independently of the route text.
for(const [passed,upcoming,expected] of [
  ["火车站（中型）#1","火车站（中型）#3",["#1","#3"]],
  ["","欧洲有轨电车站#2",["#2"]],
  ["地铁站（高架旁路）","现代地铁站",["高架旁路","现代"]],
  ["中央广场西门","",["中央广场西门"]]
]){
  slots.length=0;
  cursor=0;
  const sign={...classicPortrait,panelLayout:"H:0,0,20,4;0,4,14,14;0,18,20,2;14,4,6,14",
    infoBoard:{...hall.infoBoard,rows:hallRows.map(r=>({...r,passed,upcoming}))}};
  const html=renderToStaticMarkup(mod.BoardModules({sign,edit:false,files:[]}));
  const stops=Array.from(html.matchAll(/<span[^>]*style="color:#[^"]+"[^>]*>([^<]*)<\/span>/g),m=>m[1]);
  const colors=Array.from(html.matchAll(/<span[^>]*style="color:(#[^"]+)"[^>]*>/g),m=>m[1]);
  const pair=[passed && (sign.lightBackground?"#9e1616":"#ff655e"),upcoming && (sign.lightBackground?"#005e31":"#43ec90")].filter(Boolean);
  assert.deepEqual(colors,Array(6).fill(pair).flat());
  assert.equal(stops.length,6*expected.length,"only render non-empty neighbors");
  stops.forEach((value,i)=>{
    assert.ok(value.includes(expected[i%expected.length]),value);
    assert.ok(Array.from(value).reduce((n,c)=>n+(c.charCodeAt(0)<128?0.56:1),0)<=10/expected.length,value);
    assert.equal(value.split("（").length,value.split("）").length);
  });
}
const metroEnds=["现代地铁站","地铁站（高架旁路）"];
const metroRows=[0,1].map(i=>({...hallRows[i],line:"M1",status:"正在上下客",dest:metroEnds[i]+" → "+metroEnds[1-i]}));
for(const [size,cols] of [[2,14],[3,14],[3,11],[2,20]]){
  slots.length=0;
  cursor=0;
  const panelLayout=cols===20?"H:0,0,20,4;0,4,20,16;-;-":`H:0,0,20,4;0,4,${cols},14;0,18,20,2;${cols},4,${20-cols},14`;
  const sign={...(size===3?classicPortrait:hall),size,panelLayout,infoBoard:{...hall.infoBoard,rows:metroRows}};
  const result=renderToStaticMarkup(mod.BoardModules({sign,edit:false,files:[]}));
  const routes=result.split(/<[^>]+>/).filter(t=>t.includes("→"));
  assert.strictEqual(routes.length,2);
  for(const [i,route] of routes.entries()){
    assert.match(route,i===0?/现代.*→.*高架/:/高架.*→.*现代/,route);
    assert.doesNotMatch(route.replace(/（[^（）]*）/g,""),/[（）]/);
    if(cols===20)assert.strictEqual(route,metroRows[i].dest);
  }
}
console.log("Panel layout validation, compact capacity and PNG routing passed");
// The old manual Apply, draft protection and mode-switch suites now use production
// hooks in editor.cjs and pick.cjs plus the actual DOM in entry.cjs and position.cjs.
modules.react=React;
{
  const framed={...info,frameColor:"#E6F2FF",panelShape:1,showFrame:true};
  assert.equal(dock.previewFrame(framed).border,"4rem solid #E6F2FF");
  assert.equal(dock.previewFrame({...framed,showFrame:false}).border,"0rem solid #E6F2FF");
  assert.equal(dock.previewFrame({...framed,mount:2,standStyle:1}).border,"2rem solid #E6F2FF");
  assert.equal(dock.previewFrame({...framed,mount:2,standStyle:0}).border,"6rem solid #E6F2FF");
  assert.match(renderToStaticMarkup(mod.BoardModules({sign:framed,image:"sample",edit:false,files:[]})),/4rem solid #E6F2FF/);
  assert.equal(dock.previewFrame(framed).borderRadius,"12rem");
}
{
  const row={...rows[0],status:"正在上下客",upcoming:"西口",portraitWait:"10+"};
  for(const layoutPreset of [5,6,7,8]){
    const national={...info,layoutPreset,accentColor:"#FFAA00",infoBoard:{...info.infoBoard,rows:[{...row,status:"运行中"},row]}};
    assert.equal(dock.previewRows(national,2)[0],national.infoBoard.rows[1]);
    assert.equal(dock.isPortraitQueue({...national,size:3}),false);
    for(const html of [render(dock.DockPreview,{sign:national}),render(mod.BoardModules,{sign:national,edit:false,files:[]})]){
      assert.match(html,/下一站 · 西口/);
      assert.match(html,/>10\+</);
      assert.match(html,layoutPreset===6?/#FFAA00/:/#16a34a/);
    }
  }
  console.log("National designs, frame and preview checks passed");
}

{
  modules["mods/DynamicBoardPanel"]={DynamicBoardPanel};
  modules["mods/DynamicBoardToolbarButton"]={DynamicBoardToolbarButton:()=>null};
  modules["mods/HideGameOptions"]=load("mods/HideGameOptions.tsx");
  const extensions=[];
  load("index.tsx").default({append(){},extend:(...args)=>extensions.push(args)});
  assert.deepEqual(extensions.map(([path,name])=>[path,name]),[
    ["game-ui/game/components/tool-options/tool-options-panel.tsx","ToolOptionsPanel"],
    ["game-ui/game/components/tool-options/console-tool-options-panel.tsx","ConsoleToolOptionsPanel"]
  ]);
  for(const [,,wrap] of extensions){
    const received=[], props={title:"Roads",data:{id:17},onPress:()=>{}};
    const Wrapped=wrap(p=>{received.push(p);return React.createElement("b",null,p.title);});
    for(const active of [false,true,false]){
      state.isToolActive=active;
      const before=received.length;
      assert.equal(render(Wrapped,props),active?"":"<b>Roads</b>");
      assert.equal(received.length,before+Number(!active));
      if(!active){
        assert.deepEqual(received.at(-1),props);
        assert.equal(received.at(-1).data,props.data);
      }
    }
  }
  console.log("Both game options panels hide and restore with unchanged props");
}

require("./dictionaries.cjs");
