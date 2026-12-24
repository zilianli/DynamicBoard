// Run with node tests/appearance.cjs. No game or web browser required.
const assert = require("node:assert/strict");
const fs = require("node:fs");
const ts = require("typescript");
const React = require("react");
const {renderToStaticMarkup} = require("react-dom/server");
const calls = [];
const state = {isToolActive:true, activeMode:1, placementMount:1, placementSize:1};
const modules = {
  "react":React, "react/jsx-runtime":require("react/jsx-runtime"),
  "cs2/api":{bindValue:(_,key,fallback)=>({key,fallback}),
    useValue:({key,fallback})=>state[key]??fallback, trigger:(...args)=>calls.push(args)},
  "./DynamicBoardPanel.module.scss":{}
};
function load(name) {
  const source = fs.readFileSync(__dirname+"/../src/"+name,"utf8");
  const js = ts.transpileModule(source,{fileName:name,compilerOptions:{
    target:ts.ScriptTarget.ES2020, module:ts.ModuleKind.CommonJS,
    esModuleInterop:true, jsx:ts.JsxEmit.ReactJSX}}).outputText;
  const out = {};
  new Function("exports","require",js)(out, key=>{
    assert.ok(modules[key], key);
    return modules[key];
  });
  return out;
}
const LANGS=["zhHant","de","fr","it","es","pt","ja","ko","pl","ru"];
for(const name of LANGS)modules["./"+name]=load("lang/"+name+".ts");
modules.lang=load("lang/index.ts");
modules.bindings=load("bindings.ts");
const picker=modules["./AppearancePicker"]=load("mods/AppearancePicker.tsx");
modules["./DockPreview"]=load("mods/DockPreview.tsx");
const palette=modules["./Palette"]=load("mods/Palette.tsx");
modules["./BoardModules"]=load("mods/BoardModules.tsx");
const {DynamicBoardPanel}=load("mods/DynamicBoardPanel.tsx");
const render=(c,props)=>renderToStaticMarkup(React.createElement(c,props));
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
    Object.assign(state,{activeMode:street?1:2,placementMount:mount,appearanceJson:JSON.stringify(appearance)});
    const panel = render(DynamicBoardPanel);
    assert.ok(panel.includes(render(picker.AppearancePicker,props)));
    const label=["指路臂","贴墙信息牌","立式信息牌","吊装信息牌"][mount];
    assert.equal(panel.split(">"+label+"<").length-1,1);
    assert.ok(panel.indexOf('role="heading"')>=0 && panel.indexOf('role="heading"')<panel.indexOf('role="group"'));
    assert.equal(panel.includes("边框"),frame);
    assert.equal((panel.match(/>信息牌</g)||[]).length,1);
    assert.equal((panel.match(/>0\.00 m</g)||[]).length,1);
    assert.doesNotMatch(panel,/微调高度/);
    count++;
  }
}
state.placementSize=3;
state.activeMode=0;
assert.equal(render(DynamicBoardPanel).split("选择标牌").length-1,1);
assert.doesNotMatch(render(DynamicBoardPanel),/role="heading"|边框/);
state.activeMode=2;
state.placementMount=1;
state.appearanceJson="bad json";
const html=render(DynamicBoardPanel);
assert.match(html,/极简超薄/);
assert.match(html,/立式信息牌/);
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
Object.assign(state,{activeMode:0,selectedSignJson:JSON.stringify(info)});
const selectedHTML=render(DynamicBoardPanel);
assert.match(selectedHTML,/管理站点/);
assert.match(selectedHTML,/贴墙信息牌.*圆角矩形.*边框.*管理站点.*类别.*吊装.*尺寸.*XXL/);
assert.doesNotMatch(selectedHTML,/双行分隔|添加目的地/);
for(const [mount,name] of [[2,"立式信息牌"],[3,"吊装信息牌"]]){
  state.selectedSignJson=JSON.stringify({...info,mount});
  const edit=render(DynamicBoardPanel);
  assert.equal(edit.split(">"+name+"<").length-1,1);
  assert.equal(edit.includes("边框"),mount===3);
  assert.equal(edit.includes("灯箱"),mount===2);
}
state.selectedSignJson=JSON.stringify(sign);
const armEdit=render(DynamicBoardPanel);
assert.match(armEdit,/指路臂.*目的地.*添加目的地.*双行分隔/);
assert.doesNotMatch(armEdit,/管理站点|XXL|边框|>线路</);
state.selectedSignJson=JSON.stringify({...sign,targets:Array(6).fill(sign.targets[0])});
assert.match(render(DynamicBoardPanel),/管理目的地/);
assert.doesNotMatch(render(DynamicBoardPanel),/添加目的地/);
state.selectedSignJson=JSON.stringify({...info,infoBoard:{rows:[],stopCount:0,stationName:"待绑定站点",hasBoundStop:false,emptyPrompt:"请选择车站或站台"}});
assert.doesNotMatch(render(DynamicBoardPanel),/待绑定站点/);
assert.match(render(DynamicBoardPanel),/请选择车站或站台/);
state.selectedSignJson=JSON.stringify(info);
assert.match(selectedHTML,/完成并继续放置/);
assert.doesNotMatch(selectedHTML,/确认删除/);
state.activeMode=4;
assert.match(render(DynamicBoardPanel),/结束点选/);
state.activeMode=5;
assert.match(render(DynamicBoardPanel),/取消移动/);
assert.match(render(DynamicBoardPanel),/贴墙信息牌/);
assert.doesNotMatch(render(DynamicBoardPanel),/边框|管理站点/);
state.activeMode=2;
assert.doesNotMatch(render(DynamicBoardPanel),/管理站点|完成并继续放置/);
state.isToolActive=false;
assert.equal(render(DynamicBoardPanel),"");
console.log("Dock modes, preview selection and preset routing passed");

// Retain local state across clicks while keeping the game's binding transport mocked.
const slots=[];
let cursor=0;
modules.react={...React,useEffect:()=>{},useMemo:fn=>fn(),useState:initial=>{
  const index=cursor++;
  if(index>=slots.length) slots.push(initial);
  return [slots[index],value=>slots[index]=typeof value==="function"?value(slots[index]):value];
}};
const Interactive=load("mods/DynamicBoardPanel.tsx").DynamicBoardPanel;
function rerender() { cursor=0; return Interactive(); }
function findText(node,text) {
  if(!React.isValidElement(node)) return [];
  const children=node.props.children;
  if(children===text) return [node];
  return React.Children.toArray(children).flatMap(child=>findText(child,text));
}
// A draft follows the building even if its tier changes or its name is duplicated.
const armA={armKey:"9:1/5:2",name:"市中心",distance:"80m"};
const armB={...armA,armKey:"9:1/6:2"};
function streetView(...targets){
  state.selectedSignJson=JSON.stringify({...sign,entityIndex:9,targets});
  return rerender();
}
state.isToolActive=true;
assert.equal(findText(rerender(),"XXL").length,0,"Fixed tall boards must not offer landscape sizes");
findText(rerender(),"立式")[0].props.onClick();
assert.deepEqual(calls.pop(),["dynamicBoard","setPlacementMount",2]);
state.placementSize=1;
for(const [label,id] of [["L",2],["XL",4],["XXL",5],["竖版",3]]){
  findText(rerender(),label)[0].props.onClick();
  assert.deepEqual(calls.pop(),["dynamicBoard","setPlacementSize",id]);
}
slots.length=0;
state.activeMode=0;
findText(rerender(),"XL")[0].props.onClick();
assert.deepEqual(calls.pop(),["dynamicBoard","setSelectedBoardSize",4]);
findText(rerender(),"吊装")[0].props.onClick();
assert.deepEqual(calls.pop(),["dynamicBoard","setSelectedMount",3]);
findText(streetView(armA,armB),"双行分隔")[0].props.onClick();
assert.deepEqual(calls.pop(),["dynamicBoard","setStreetLayout",1]);
findText(streetView(armA,armB),"目的地")[0].props.onClick();
findText(streetView(armA,armB),"定制")[0].props.onClick();
function aliasInput(view) {
  function inputs(node) {
    if(!React.isValidElement(node)) return [];
    if(node.type==="input" && node.props.placeholder?.includes("建筑原名")) return [node];
    return React.Children.toArray(node.props.children).flatMap(inputs);
  }
  const hits=inputs(view);
  assert.equal(hits.length,1);
  return hits[0].props;
}
const swappedView=()=>streetView(armB,{...armA,name:"中心广场"});
const untouched=calls.length;
assert.equal(findText(swappedView(),"留空跟随建筑").length,1,"Cohtml may hide placeholders");
assert.equal(aliasInput(swappedView()).value,"","automatic name must not become a permanent alias");
findText(swappedView(),"应用")[0].props.onClick?.();
assert.equal(calls.length,untouched);
const exact="站".repeat(19)+"🚉";
assert.equal(Buffer.byteLength(exact),61);
for(const value of [exact+"A","站".repeat(21),"A".repeat(62)]){
  aliasInput(swappedView()).onChange({target:{value}});
  const view=swappedView();
  assert.equal(aliasInput(view).value,value,"keep draft for IME editing");
  const apply=findText(view,"应用")[0].props;
  assert.equal(apply.disabled,true);
  apply.onClick?.();
  assert.equal(calls.length,untouched,"reject too-long drafts before transport");
}
// QA121 observed Cohtml composition changes: Chinese candidate commit can cross the byte limit again.
for(const tail of ["xue","xu","徐",""]){
  const value="1".repeat(59)+tail;
  aliasInput(swappedView()).onChange({target:{value}});
  const view=swappedView(), n=Buffer.byteLength(value);
  assert.equal(findText(view,"留空跟随建筑").length,1);
  assert.equal(findText(view,n+"/61 字节").length,1);
  assert.equal(findText(view,"应用")[0].props.disabled,n>61);
}
findText(swappedView(),"默认")[0].props.onClick();
assert.equal(aliasInput(swappedView()).value,"");
assert.equal(calls.length,untouched,"discard an unsaved draft without refreshing the street sign");
aliasInput(swappedView()).onChange({target:{value:"  "+exact+"  "}});
const swapped=swappedView();
assert.ok(!findText(swapped,"应用")[0].props.disabled);
findText(swapped,"应用")[0].props.onClick();
assert.deepEqual(calls.pop(),["dynamicBoard","setTargetLabel",armA.armKey,exact]);
const saved=()=>streetView(armB,{...armA,customLabel:exact,name:exact});
assert.equal(aliasInput(saved()).value,exact);
findText(saved(),"应用")[0].props.onClick?.();
assert.equal(calls.length,untouched);
aliasInput(saved()).onChange({target:{value:"不保存"}});
findText(saved(),"定制")[1].props.onClick();
findText(saved(),"定制")[1].props.onClick();
assert.equal(aliasInput(saved()).value,exact);
assert.equal(calls.length,untouched);
findText(saved(),"默认")[0].props.onClick();
assert.deepEqual(calls.pop(),["dynamicBoard","setTargetLabel",armA.armKey,""]);
assert.equal(aliasInput(swappedView()).value,"");
function getPreview(node) {
  if (!React.isValidElement(node)) return;
  if (node.type===dock.DockPreview) return node.props;
  for(const child of React.Children.toArray(node.props.children)){
    const props=getPreview(child);
    if(props)return props;
  }
}
getPreview(swappedView()).onArm(0);
assert.equal(aliasInput(swappedView()).value,"");
getPreview(saved()).onArm(1);
assert.equal(aliasInput(saved()).value,exact);
aliasInput(saved()).onChange({target:{value:"  "}});
findText(saved(),"应用")[0].props.onClick();
assert.deepEqual(calls.pop(),["dynamicBoard","setTargetLabel",armA.armKey,""]);
console.log("Street automatic naming, cancel, reset and UTF-8 boundaries passed");
findText(swapped,"↑")[1].props.onClick();
assert.deepEqual(calls.pop(),["dynamicBoard","moveTarget",armA.armKey,-1]);
findText(swapped,"×")[0].props.onClick();
assert.deepEqual(calls.pop(),["dynamicBoard","removeTarget",armB.armKey]);
assert.equal(findText(streetView(armA),"自定义目的地名称").length,1);
assert.equal(findText(streetView(armB,{...armA,armKey:"9:1/5:3"}),"自定义目的地名称").length,0);
console.log("Street target identity across rename, reorder, removal and index reuse passed");
slots.length=0;
const boundTargets=[{name:"西站",kind:"火车",entityIndex:29,entityVersion:7,routes:0,noMatchingPlatform:true},
  {name:"东站",kind:"地铁",entityIndex:31,entityVersion:3,routes:1}];
const filtered={...queue,infoBoard:{...queue.infoBoard,rows:[...rows, {...rows[0],dest:"反向站"}],
  hasBoundStop:true,boundTargets,nearbyCandidates:[],transportMask:8}};
Object.assign(state,{isToolActive:true,activeMode:0,selectedSignJson:JSON.stringify(filtered)});
const compact=rerender();
assert.equal(findText(compact,"4 个站台 · 5 条线路").length,1);
findText(compact,"管理站点")[0].props.onClick();
const editor=rerender();
for(const [label,id] of [["L",2],["XL",4],["XXL",5],["竖版",3]]){
  findText(editor,label)[0].props.onClick();
  assert.deepEqual(calls.pop(),["dynamicBoard","setSelectedBoardSize",id]);
}
assert.equal(findText(editor,"内容预览 · 最多 6 行").length,1);
assert.equal(findText(editor,"未匹配").length,1);
for(const [i,bt] of boundTargets.entries()){
  findText(editor,"×")[i].props.onClick();
  assert.deepEqual(calls.pop(),["dynamicBoard","removeTransitTarget",bt.entityIndex,bt.entityVersion]);
}
findText(editor,"线路")[0].props.onClick();
const routeTab=rerender();
assert.equal(findText(routeTab,"终点0").length,1);
assert.equal(findText(routeTab,"反向站").length,0);
assert.equal(findText(routeTab,"改向").length,5);
console.log("Filtered binding removal, route identity and preview capacity passed");
// QA122: equality at the UTF-8 payload boundary, and suppression of no-op / overflow requests.
function inputs122(node){
  if(!React.isValidElement(node))return [];
  if(node.type==="input")return [node.props];
  return React.Children.toArray(node.props.children).flatMap(inputs122);
}
function field122(placeholder){
  const input=inputs122(rerender()).find(p=>p.placeholder===placeholder);
  assert.ok(input,placeholder);
  return input;
}
function button122(label,index=0){
  const b=findText(rerender(),label)[index];
  assert.ok(b,label);
  return b.props;
}
function check122(placeholder,label,index,limit,action,...args){
  const before=calls.length;
  const input=()=>field122(placeholder);
  const apply=()=>button122(label,index);
  assert.equal(input().value,"",action+" should not copy automatic content");
  apply().onClick?.();
  assert.equal(calls.length,before,action+" no change");
  const exact="站".repeat((limit-4)/3)+"🚉"+"a".repeat((limit-4)%3);
  assert.equal(Buffer.byteLength(exact),limit);
  for(const suffix of ["a","站","🚉"]){
    const value=exact+suffix;
    input().onChange({target:{value}});
    assert.equal(input().value,value);
    assert.equal(apply().disabled,true,action);
    apply().onClick?.();
    assert.equal(calls.length,before,action+" overflow");
  }
  input().onChange({target:{value:"  "+exact+"  "}});
  assert.ok(!apply().disabled,action);
  apply().onClick();
  assert.deepEqual(calls.pop(),["dynamicBoard",action,...args,exact]);
  if(action!=="setRouteOverride")assert.equal(input().value,exact);
}
button122("改向").onClick();
check122("输入自定义起终点或方向","保存",0,61,"setRouteOverride",rows[0].routeIndex,rows[0].routeVersion);
const mocked122={...filtered,enableScrollZone:true,panelLayout:"",infoBoard:{...filtered.infoBoard,rows:filtered.infoBoard.rows.map(r=>r.routeIndex===rows[0].routeIndex?{...r,hasCustomOverride:true,dest:"南站 - 北站"}:r)}};
state.selectedSignJson=JSON.stringify(mocked122);
button122("改向").onClick();
assert.equal(field122("输入自定义起终点或方向").value,"南站 - 北站");
button122("重置").onClick();
assert.deepEqual(calls.pop(),["dynamicBoard","setRouteOverride",rows[0].routeIndex,rows[0].routeVersion,""]);
button122("站点").onClick();
check122(mocked122.infoBoard.stationName,"改名",0,61,"setStationName");
button122("排版").onClick();
check122("如：1号站台 · 往市区方向","应用",0,61,"setHeaderSubtitle");
check122("输入底部滚动公告文案","应用",1,125,"setScrollNoticeText");
button122("换乘大厅").onClick();
assert.deepEqual(calls.pop(),["dynamicBoard","setHeaderSubtitle","换乘大厅"]);
button122("排队候车提醒").onClick();
assert.deepEqual(calls.pop(),["dynamicBoard","setScrollNoticeText","请依次排队候车 · 注意站台安全"]);
state.availableFontsJson=JSON.stringify(["Default","win:msyh.ttc","Local.ttf"]);
state.selectedSignJson=JSON.stringify({...mocked122,textScale:105,textAlign:2,textFlags:1});
for(const [label,args] of [["放大",[110,2,1]],["居右",[105,3,1]],["斜体",[105,2,3]],["恢复默认",[100,0,0]]]){
  button122(label).onClick();
  assert.deepEqual(calls.pop(),["dynamicBoard","setTypography",...args]);
}
button122("微软雅黑").onClick();
assert.deepEqual(calls.pop(),["dynamicBoard","setFont","win:msyh.ttc"]);
button122("自定义资源").onClick();
button122("刷新资源").onClick();
assert.deepEqual(calls.pop(),["dynamicBoard","refreshAssets"]);
button122("Local.ttf").onClick();
assert.deepEqual(calls.pop(),["dynamicBoard","setFont","Local.ttf"]);
state.previewImages=JSON.stringify([String(mocked122.entityIndex),"data:image/png;base64,QUJD"]);
assert.match(renderToStaticMarkup(rerender()),/data:image\/png;base64,QUJD/);
state.previewImages=JSON.stringify(["9999999","data:image/png;base64,QUJD"]);
assert.doesNotMatch(renderToStaticMarkup(rerender()),/data:image\/png;base64,QUJD/);
delete state.previewImages;
delete state.availableFontsJson;
button122("排版").onClick();
console.log("Typography controls, resource imports and selection-scoped preview passed");
state.selectedSignJson=JSON.stringify(filtered);
console.log("Station, route, subtitle, notice and preset UTF-8 payload checks passed");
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

// QA124: retain state, refs and effect dependencies while a live board changes order.
{
  const cells=[];
  let i,dirty,pending;
  const memo=(fn,deps)=>{
    const pos=i++, old=cells[pos];
    if(!old || !deps || deps.length!==old.deps.length || deps.some((v,j)=>!Object.is(v,old.deps[j])))
      cells[pos]={deps,value:fn()};
    return cells[pos].value;
  };
  const effect=(fn,deps)=>memo(()=>pending.push(fn),deps);
  modules.react={...React,useMemo:memo,useRef:value=>memo(()=>({current:value}),[]),
    useEffect:effect,useLayoutEffect:effect,useCallback:(fn,deps)=>memo(()=>fn,deps),
    useState:init=>{
      const pos=i++;
      if(!(pos in cells))cells[pos]=typeof init==="function"?init():init;
      return [cells[pos],next=>{
        const val=typeof next==="function"?next(cells[pos]):next;
        if(!Object.is(cells[pos],val)){dirty=true;cells[pos]=val;}
      }];
    }};
  const Panel=load("mods/DynamicBoardPanel.tsx").DynamicBoardPanel;
  function tick(){
    for(let pass=0;pass<10;pass++){
      i=0;pending=[];dirty=false;
      const tree=Panel();
      pending.forEach(fn=>fn());
      if(!dirty)return tree;
    }
    assert.fail("route editor failed to settle");
  }
  const route=(line,index)=>({line,routeIndex:index,routeVersion:1,status:"运行中",dest:"方向"+line,color:"#abcdef"});
  const m=route("M1",72424), b=route("B1",72425), r=route("R1",229519), t=route("T1",229520);
  function live(list,board=222757){
    state.selectedSignJson=JSON.stringify({...filtered,entityIndex:board,infoBoard:{...filtered.infoBoard,rows:list}});
    return tick();
  }
  const editBox=tree=>inputs122(tree).find(p=>p.placeholder==="输入自定义起终点或方向");
  function order(node){
    if(!React.isValidElement(node))return [];
    const c=node.props.children;
    return typeof c==="string" && /^[MBRT]1$/.test(c)?[c]:React.Children.toArray(c).flatMap(order);
  }
  const click=(tree,label,n=0)=>findText(tree,label)[n].props.onClick();
  click(live([m,b,r]),"线路");
  click(tick(),"改向");
  editBox(tick()).onChange({target:{value:"市中心"}});
  const updated=live([r,b,{...m,status:"正在上下客",dest:"北行"}]);
  assert.deepEqual(order(updated),["M1","B1","R1"],"arrival sorting moved the editor");
  assert.equal(editBox(updated).value,"市中心");
  assert.equal(findText(updated,"正在上下客").length,1);
  assert.equal(findText(updated,"北行").length,1);
  assert.deepEqual(getPreview(updated).sign.infoBoard.rows.map(x=>x.line),["R1","B1","M1"]);
  const plus=live([t,r,m,b,{...m,dest:"南行"}]);
  assert.deepEqual(order(plus),["M1","B1","R1","T1"]);
  click(plus,"保存");
  assert.deepEqual(calls.pop(),["dynamicBoard","setRouteOverride",72424,1,"市中心"]);
  const again=live([m,b,r]);
  getPreview(again).onRoute(m);
  const first=order(tick());
  editBox(tick()).onChange({target:{value:"不可串线"}});
  assert.deepEqual(order(live([b,r,m])),first);
  assert.ok(!editBox(live([b,r,{...m,routeVersion:2}])));
  assert.ok(!editBox(live([b,r,m])),"removed route draft must not resurrect");
  getPreview(tick()).onRoute(m);
  editBox(tick()).onChange({target:{value:"旧牌草稿"}});
  live([m,r,b],71999);
  click(tick(),"线路");
  assert.ok(!editBox(tick()));
  console.log("Live route edit stability, preview order, replacement and board switch passed");
}

{
  Object.assign(state,{isToolActive:true,activeMode:6,selectedSignJson:JSON.stringify(info),
    draftValues:"[2.62,4.68,-3.5,15,4.68,1,1]"});
  const fine = render(DynamicBoardPanel,{});
  for (const label of ["X","Y 高度","Z","水平旋转"]) {
    assert.ok(fine.includes('aria-label="'+label+'"'));
    for(const action of ["减少","增加"]) assert.ok(fine.includes('aria-label="'+label+' '+action+'"'));
  }
  for (const n of ["2.62","4.68","-3.50","15.00"]) assert.ok(fine.includes('value="'+n+'"'));
  assert.match(fine,/role="checkbox"[^>]+aria-checked="true"/);
  state.draftValues="[0,0,0,0,0,0,0]";
  assert.doesNotMatch(render(DynamicBoardPanel,{}),/支架随动伸缩/);
  modules.bindings.dbActions.setDraftValue(3,5,true);
  assert.deepEqual(calls.pop().slice(1),["setDraftValue",3,5,true]);
  console.log("Draft inputs, axis steps, rotation and support visibility passed");
}

{
  slots.length=0;
  Object.assign(state,{isToolActive:true,uiLanguage:3,activeMode:0,selectedSignJson:JSON.stringify({...info,frameColor:"#E6F2FF"})});
  const view=rerender();
  for (const name of ["Apply","Undo","Save preset","Type","Size"]) assert.equal(findText(view,name).length,1,name);
  findText(view,"Undo")[0].props.onClick();
  assert.deepEqual(calls.pop(),["dynamicBoard","finishChanges",1,true]);
  findText(view,"Apply")[0].props.onClick();
  assert.deepEqual(calls.pop(),["dynamicBoard","finishChanges",1,false]);
  findText(view,"Save preset")[0].props.onClick();
  assert.equal(findText(rerender(),"Apply and save").length,1);
  const framed={...info,frameColor:"#E6F2FF",panelShape:1,showFrame:true};
  assert.equal(dock.previewFrame(framed).border,"4rem solid #E6F2FF");
  assert.equal(dock.previewFrame({...framed,showFrame:false}).border,"0rem solid #E6F2FF");
  assert.equal(dock.previewFrame({...framed,mount:2,standStyle:1}).border,"2rem solid #E6F2FF");
  assert.equal(dock.previewFrame({...framed,mount:2,standStyle:0}).border,"6rem solid #E6F2FF");
  assert.match(renderToStaticMarkup(mod.BoardModules({sign:framed,image:"sample",edit:false,files:[]})),/4rem solid #E6F2FF/);
  assert.equal(dock.previewFrame(framed).borderRadius,"12rem");
  console.log("English global controls, undo scope and frame preview passed");
}

// Every translatable string has an entry in every dictionary, and nothing is left over.
{
  const used=new Set(Object.values(modules.bindings.labels));
  const root=__dirname+"/../src/";
  for(const file of ["bindings.ts",...fs.readdirSync(root+"mods").filter(f=>f.endsWith(".tsx")).map(f=>"mods/"+f)]){
    const source=ts.createSourceFile(file,fs.readFileSync(root+file,"utf8"),ts.ScriptTarget.Latest,true,
      file.endsWith("x")?ts.ScriptKind.TSX:ts.ScriptKind.TS);
    (function walk(node){
      if(ts.isCallExpression(node) && /^trf?$/.test(node.expression.getText())){
        const en=node.arguments[1];
        if(ts.isStringLiteralLike(en))used.add(en.text);
        // bindings.ts forwards variables to tr(); the panel must pass literals.
        else assert.equal(file,"bindings.ts",file+": "+node.getText());
      }
      ts.forEachChild(node,walk);
    })(source);
  }
  const marks=text=>(text.match(/\{\d+\}/g)||[]).sort().join();
  for(const name of LANGS){
    const dictionary=modules["./"+name].default;
    for(const key of used){
      assert.ok(dictionary[key]?.trim(),name+" misses: "+key);
      assert.equal(marks(dictionary[key]),marks(key),name+" placeholders: "+key);
    }
    for(const [key,value] of Object.entries(dictionary)){
      assert.ok(used.has(key),name+" unused: "+key);
      if(!["zhHant","ja"].includes(name))assert.doesNotMatch(value,/\p{Script=Han}/u,name+": "+key);
    }
  }
  console.log(used.size+" strings present in "+LANGS.length+" dictionaries");
}
{
  modules.react=React;
  modules["./DockPreview"]=dock;
  const Panel=load("mods/DynamicBoardPanel.tsx").DynamicBoardPanel;
  const streetSign={...sign,entityIndex:3,targets:[{armKey:"a",name:"A",distance:"80 m"}]};
  const names=modules.bindings.LANGUAGE_NAMES;
  for(let language=1;language<=12;language++){
    for(const selected of [streetSign,info]){
      Object.assign(state,{isToolActive:true,activeMode:0,uiLanguage:language,selectedSignJson:JSON.stringify(selected)});
      const markup=render(Panel);
      assert.ok(markup.includes(">"+names[language]+"<"),names[language]);
      if(language>2 && language!==9)assert.doesNotMatch(markup.replace(/中央站|市中心|终点\d|运行中/g,""),/应用修改|撤销|管理站点/);
    }
  }
  modules.bindings.setLanguage(4);
  assert.equal(modules.bindings.statusLabel("正在上下客"),"Einstieg");
  assert.equal(modules.bindings.presetLabel({name:"德国 · 站台",isBuiltIn:true}),"Deutschland · Bahnsteig");
  assert.equal(modules.bindings.trf("最多{0}行","Up to {0} rows",4),"Bis zu 4 Zeilen");
  modules.bindings.setLanguage(1);
  console.log("Street and info panels render in all 12 languages");
}
{
  slots.length=0;
  modules.react={...React,useEffect:()=>{},useMemo:fn=>fn(),useState:initial=>{
    const index=cursor++;
    if(index>=slots.length) slots.push(initial);
    return [slots[index],value=>slots[index]=typeof value==="function"?value(slots[index]):value];
  }};
  const Panel=load("mods/DynamicBoardPanel.tsx").DynamicBoardPanel;
  const view=()=>{cursor=0;return Panel();};
  const click=text=>findText(view(),text)[0].props.onClick();
  const board={...filtered,layoutPreset:0,boardLanguage:0,panelLayout:""};
  Object.assign(state,{isToolActive:true,activeMode:0,uiLanguage:1,selectedSignJson:JSON.stringify(board)});
  click("简体中文");
  click("日本語");
  assert.deepEqual(calls.pop(),["dynamicBoard","setUiLanguage",9]);
  assert.equal(findText(view(),"日本語").length,0,"menu closes on selection");
  click("管理站点");
  click("排版");
  click("Deutsch");
  assert.deepEqual(calls.pop(),["dynamicBoard","setBoardLanguage",4]);
  click("跟随游戏");
  assert.deepEqual(calls.pop(),["dynamicBoard","setBoardLanguage",0]);
  click("轮播");
  for(const [i,name] of ["中国","德国","法国","意大利"].entries()){
    click(name);
    assert.deepEqual(calls.pop(),["dynamicBoard","setLayoutPreset",i+5]);
  }
  state.selectedSignJson=JSON.stringify({...board,layoutPreset:6,panelLayout:"H:0,0,20,4;0,4,20,16;-;-"});
  const markup=renderToStaticMarkup(view());
  assert.match(markup,/候车人数满 10 人后按档显示/);
  for(const b of ["简洁","动态站序"])assert.equal(findText(view(),b)[0].props["aria-pressed"],false);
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
  console.log("Language menu, board language and national designs passed");
}
