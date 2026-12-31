// Real component handlers under a deterministic hook clock, using the production binding names.
const assert=require("node:assert/strict"), React=require("react"), ts=require("typescript"), fs=require("node:fs"), path=require("node:path");
const calls=[], s={isToolActive:true,activeMode:0}, tasks=new Map();
let clock=0, sequence=0;
const timer=(fn,delay)=>{tasks.set(++sequence,{when:clock+delay,fn});return sequence;};
function advance(ms){
  const end=clock+ms;
  for(;;){
    const job=[...tasks].sort((a,b)=>a[1].when-b[1].when)[0];
    if(!job || job[1].when>end)break;
    tasks.delete(job[0]);clock=job[1].when;job[1].fn();
  }
  clock=end;
}
let instance;
const hooks={...React,useRef:init=>instance.memo(()=>({current:init}),[]),useMemo:(fn,d)=>instance.memo(fn,d),
  useCallback:(fn,d)=>instance.memo(()=>fn,d),useEffect:(fn,d)=>instance.effect(fn,d),
  useLayoutEffect:(fn,d)=>instance.effect(fn,d),useState:v=>instance.state(v),
  useReducer:(reduce,init)=>{const [v,put]=instance.state(init);return [v,arg=>put(old=>reduce(old,arg))];}};
class Runner {
  cells=[];
  memo(fn,deps){
    const i=this.index++, prev=this.cells[i];
    if(!prev || !deps || deps.some((v,k)=>!Object.is(v,prev.deps[k])))this.cells[i]={value:fn(),deps};
    return this.cells[i].value;
  }
  effect(fn,d){
    const i=this.index, prev=this.cells[i];
    this.memo(()=>this.jobs.push(()=>{prev?.cleanup?.();this.cells[i].cleanup=fn();}),d);
  }
  state(init){
    const i=this.index,v=this.memo(()=>typeof init==="function"?init():init,[]);
    return [v,next=>{
      const latest=this.cells[i], n=typeof next==="function"?next(latest.value):next;
      if(!Object.is(latest.value,n)){latest.value=n;this.dirty=true;}
    }];
  }
  render(fn){
    for(let n=0;n<20;n++){
      instance=this;this.index=0;this.dirty=false;this.jobs=[];
      const tree=fn();this.jobs.forEach(job=>job());
      if(!this.dirty)return tree;
    }
    assert.fail("editor did not settle");
  }
  unmount(){this.cells.forEach(cell=>cell.cleanup?.());this.cells=[];}
}
const api={bindValue:(_,name,fallback)=>({name,fallback}),useValue:({name,fallback})=>s[name]??fallback,
  trigger:(_,key,...args)=>calls.push([key,...args])};
const modules={react:hooks,"react/jsx-runtime":require("react/jsx-runtime"),"cs2/api":api,
  "cs2/ui":{Tooltip:({children})=>children}};
function load(name,base=path.resolve(__dirname,"../src")){
  if(modules[name])return modules[name];
  if(name.endsWith(".scss"))return new Proxy({}, {get:(_,k)=>k==="__esModule"?false:String(k)});
  if(name.endsWith(".svg"))return name;
  const id=path.resolve(base,name), file=[id+".ts",id+".tsx",id+"/index.ts"].find(f=>fs.existsSync(f));
  assert.ok(file,"missing "+id);
  if(modules[file])return modules[file];
  const dest=modules[file]={},src=fs.readFileSync(file,"utf8");
  const js=ts.transpileModule(src,{fileName:file,compilerOptions:{target:ts.ScriptTarget.ES2020,module:ts.ModuleKind.CommonJS,esModuleInterop:true,jsx:ts.JsxEmit.ReactJSX}}).outputText;
  new Function("exports","require","setTimeout","clearTimeout","window","Date",js)(dest,
    n=>load(n,n.startsWith(".")?path.dirname(file):undefined),timer,id=>tasks.delete(id),{setTimeout:timer,clearTimeout:id=>tasks.delete(id)},{now:()=>clock});
  return dest;
}
function collect(node,condition){
  if(Array.isArray(node))return node.flatMap(child=>collect(child,condition));
  if(!React.isValidElement(node))return [];
  if(typeof node.type==="function")return collect(node.type(node.props),condition);
  return [...(condition(node)?[node.props]:[]),...collect(node.props.children,condition),...collect(node.props.page,condition),...collect(node.props.card,condition)];
}
const flow={step:3,reached:4,session:101,revision:1,index:12,version:1,placed:true,editing:false,kind:1};
const row={routeIndex:4,routeVersion:5,dest:"West",line:"L1",status:"运行中",color:"#111111",hasCustomOverride:false};
const target={armKey:"12:1/3:1",name:"Airport",distance:"125 m",customLabel:"",dirLabel:"前向",useCustom:false};
const info={stationName:"Station",customStationName:"",rows:[row],boundTargets:[],nearbyCandidates:[],transportMask:15};
const sign={entityIndex:flow.index,entityVersion:flow.version,mode:1,size:1,mount:1,targets:[],infoBoard:info,ads:["","",""],panelLayout:"",font:"Default",headerSubtitle:"",scrollNotice:"",poster1:"",poster2:"",poster3:"",maxFixedRows:3,enableScrollZone:true};
const selected=()=>s.selectedSignJson=JSON.stringify(sign);
const commits=()=>calls.filter(([key])=>key==="commitText").map(([key,id,v,field,raw])=>[id,v,field,JSON.parse(raw)]);
const edit=(input,value)=>input.onChange({target:{value},currentTarget:{value}});
const exists=name=>fs.existsSync(path.join(__dirname,"../src/mods/"+name));
if(!exists("useBoardEditor.ts")){
  selected();
  const old=new Runner(), panel=load("mods/DynamicBoardPanel").DynamicBoardPanel;
  const field=collect(old.render(()=>panel()),x=>x.type==="input" && x.props.placeholder==="Station")[0];
  assert.ok(field,"original station input");
  field.onFocus();edit(field,"中央车站 ");old.render(()=>panel());advance(400);
  assert.deepEqual(commits(),[[12,1,"setStationName",["中央车站"]]],"station must automatically commit after 400 ms");
}
const {useBoardEditor}=load("mods/useBoardEditor");
const owner=new Runner();
const render=()=>{selected();return owner.render(()=>useBoardEditor({...flow}));};
const field=()=>render().field("setStationName");
field().onFocus();edit(field(),"中央车站 ");advance(399);assert.deepEqual(commits(),[]);
advance(1);assert.deepEqual(commits(),[[12,1,"setStationName",["中央车站"]]]);
sign.infoBoard.customStationName="中央车站";assert.equal(field().value,"中央车站 ");
edit(field(),"上海站 ");advance(100);let finished=0;
render().flush(()=>finished++);field().onBlur();advance(400);
assert.equal(commits().length,2);assert.equal(finished,0);
info.customStationName="上海站";render();assert.equal(finished,1);render();assert.equal(finished,1);
console.log("399/400 ms, trailing space, blur collision and confirmed early finish passed");
const last=key=>calls.filter(c=>c[0]===key).at(-1);
function input(name,...args){return render().field(name,...args);}
function change(f,text){f.onFocus();edit(f,text);}
function ack(f,text){advance(400);f.onBlur();render();}
function nextBoard(kind){
  flow.revision++; flow.version++;flow.kind=kind;
  sign.entityVersion=flow.version;sign.mode=kind;sign.infoBoard=kind?info:null;
  sign.targets=kind?[]:[{...target},{...target,armKey:"12:1/4:1",name:"Harbor"}];
  calls.length=0;render();
}
change(field(),"已保存");advance(400);info.customStationName="已保存";render();
assert(render().cancel());assert(!render().cancel());field().onBlur();
assert.deepEqual(commits().at(-1).slice(2),["setStationName",["上海站"]]);
assert.equal(commits().length,4);info.customStationName="上海站";render();
let composing=field();composing.onFocus();composing.onCompositionStart();
edit(composing,"未完成");advance(800);assert.equal(commits().length,4);
composing.onCompositionEnd({currentTarget:{value:"完成"}});
advance(400);assert.deepEqual(commits().at(-1).slice(2),["setStationName",["完成"]]);
info.customStationName="完成";field().onBlur();render();
for(const [fieldName,limit,saved,params] of [
  ["setStationName",61,x=>info.customStationName=x,[]],
  ["setHeaderSubtitle",61,x=>sign.headerSubtitle=x,[]],
  ["setScrollNoticeText",125,x=>sign.scrollNotice=x,[]],
  ["setRouteOverride",61,x=>Object.assign(row,{dest:x||"West",hasCustomOverride:!!x}),[4,5]],
  ...[0,1,2].map(i=>["setPosters",61,x=>sign["poster"+(i+1)]=x,[i]])]){
  const get=()=>input(fieldName,...params);
  const boundary="站".repeat(Math.floor((limit-4)/3))+"x".repeat((limit-4)%3)+"😀";
  const before=commits().length;
  change(get(),boundary+"a");advance(500);
  assert.equal(get().over,1);assert.equal(render().tooLong,1);
  render().flush(()=>assert.fail("invalid cannot finish"));assert.equal(commits().length,before);
  edit(get(),boundary+" ");advance(399);assert.equal(commits().length,before);
  ack(get());assert.equal(commits().length,before+1);
  const payload=fieldName==="setPosters"?[0,1,2].map(i=>i===params[0]?boundary:""):[...params,boundary];
  assert.deepEqual(commits().at(-1).slice(2),[fieldName,payload]);
  saved(boundary);assert(!render().pending,fieldName);
  get().set("");saved("");assert(!render().pending);
}
console.log("Focused Escape compensation, IME, UTF-8 limits, empty fields and all six text commands passed");
nextBoard(1);
change(field(),"先发");advance(400);edit(field(),"后发");field().onBlur();
info.customStationName="后发";assert(!render().pending);info.customStationName="先发";
assert.equal(field().value,"后发","a superseded reply cannot replace a newer confirmed value after blur");
info.customStationName="后发";assert(!render().pending);
nextBoard(1);
const poster=i=>input("setPosters",i);
change(poster(0),"North");change(poster(1),"x".repeat(62));advance(400);assert(!commits().length);
edit(poster(1),"");advance(400);
assert.deepEqual(commits(),[[12,flow.version,"setPosters",["North","",""]]],"clearing the invalid sibling unblocks the valid poster");
sign.poster1="North";assert(!render().pending);
poster(0).set("City\u0086East");assert.equal(commits().at(-1)[3][0],"City East");
sign.poster1="";
nextBoard(0);
const a=target.armKey,label=()=>input("setTargetLabel",a);
change(label(),"南港");sign.targets.reverse();advance(400);
assert.deepEqual(commits(),[[12,flow.version,"setTargetLabel",[a,"南港"]]]);
edit(label(),"北港");advance(400);
sign.targets[1].customLabel="南港";assert.equal(label().value,"北港");
sign.targets[1].customLabel="北港";assert.equal(label().value,"北港");
edit(label(),"测试");sign.targets.pop();render();advance(400);
assert.equal(commits().length,2);assert.equal(render().detached,"测试");render().discardDetached();
assert(!render().invalid);
nextBoard(0);sign.targets[0].customLabel="机场";
change(label(),"");sign.targets.shift();advance(400);
assert.equal(render().detached,"");assert(render().invalid);
render().discardDetached();assert(!render().invalid && !render().pending);
assert.deepEqual(last("setTextInputFocused"),["setTextInputFocused",false]);
nextBoard(1);
const partial=field();partial.onFocus();partial.onCompositionStart();edit(partial,"zhong");
s.isToolActive=false;render();s.isToolActive=true;render();advance(500);
assert.equal(field().value,"zhong");assert.deepEqual(commits(),[]);assert(render().invalid);
change(field(),"中");advance(400);assert.deepEqual(commits().at(-1).slice(2),["setStationName",["中"]]);
info.customStationName="中";assert(!render().pending);field().onBlur();
nextBoard(1);
change(field(),"待核验");advance(400);
render().flush(()=>assert.fail("passive switch must cancel earlier transition"));
s.isToolActive=false;render();info.customStationName="待核验";s.isToolActive=true;
assert(!render().pending);advance(400);assert.equal(commits().length,1,"already saved must not be sent twice");
nextBoard(1);change(field(),"已发未存");advance(400);
render().flush(()=>assert.fail("an old transition cannot resume on a retry"));
s.isToolActive=false;render();advance(500);assert.equal(commits().length,1);
s.isToolActive=true;render();render();advance(500);
assert.equal(commits().length,2,"resend once after an inactive tool rejected the sent command");
assert.deepEqual(commits()[1],commits()[0]);assert(render().pending);
info.customStationName="已发未存";assert(!render().pending);
nextBoard(1);
const old=field();change(old,"旧牌");nextBoard(1);old.onBlur();advance(400);
assert.deepEqual(commits(),[]);
change(field(),"同城");s.isToolActive=false;render();advance(400);assert.deepEqual(commits(),[]);
s.isToolActive=true;render();advance(400);assert.deepEqual(commits(),[[12,flow.version,"setStationName",["同城"]]]);
info.customStationName="同城";render();change(field(),"撤销");advance(400);
render().flush(()=>assert.fail("undo must invalidate pending transitions"));
render().undo();flow.revision++;render();info.customStationName="撤销";render();
assert(last("undoStep"));assert.equal(commits().length,2);
nextBoard(1);
render().setPreset("Central");
render().setStopPage("style");render().setStopPage("presets");
assert.equal(render().preset,"Central");
nextBoard(1);assert.equal(render().preset,"");
const layout="H:0,0,20,4;0,4,14,14;0,18,20,2;14,4,6,14";
render().layout.setDraft(layout);render().layout.setDraft(layout);
assert.deepEqual(calls.filter(c=>c[0]==="setPanels"),[["setPanels",layout]]);
sign.panelLayout=layout;assert(!render().pending);
render().layout.setDraft(layout.replace("0,4,14","0,3,14"));
assert(render().overlap && render().invalid);assert.equal(calls.filter(c=>c[0]==="setPanels").length,1);
render().layout.setAds(["ad.png","","other.png"]);sign.ads=["ad.png","","other.png"];
assert.deepEqual(last("setAds"),["setAds",...sign.ads]);assert(render().overlap);
render().undo();assert.equal(render().layout.draft,layout);
const revised=layout.replace("0,4,14","0,4,13");
render().layout.setDraft(revised);
render().flush(()=>assert.fail("corrected invalid layout must not trigger the old transition"));
render().layout.setDraft(layout.replace("0,4,14","0,3,14"));
sign.panelLayout=revised;assert(render().invalid);
render().layout.setDraft(revised);assert(!render().pending && !render().invalid);
const sameFrame=render().layout;
sameFrame.setDraft(layout);sameFrame.setAds(["third.png","",""]);
assert.equal(render().layout.draft,layout,"same-render ad update should not roll back the panels");
sign.panelLayout=layout;sign.ads=["third.png","",""];assert(!render().pending);
nextBoard(1);render().layout.setDraft(revised);render().layout.setAds(["rev.png","",""]);
render().flush(()=>assert.fail("passive switch invalidates the panel transition"));
s.isToolActive=false;render();s.isToolActive=true;render();render();
for(const command of ["setPanels","setAds"]){
  const actions=calls.filter(c=>c[0]===command);assert.equal(actions.length,2,command+" replay once");assert.deepEqual(actions[1],actions[0]);
}
sign.panelLayout=revised;sign.ads=["rev.png","",""];assert(!render().pending);
render().layout.setDraft(layout);render().layout.setAds(["third.png","",""]);
s.isToolActive=false;render();sign.panelLayout=layout;sign.ads=["third.png","",""];s.isToolActive=true;
assert(!render().pending);
for(const command of ["setPanels","setAds"])assert.equal(calls.filter(c=>c[0]===command).length,3,command+" already acknowledged");
console.log("Stale timers, entity reuse, sorting/removal, passive reopen, undo and layout/ad acknowledgements passed");
assert(exists("TargetsStep.tsx"),"street fourth step must use the production editor");
const {TargetsStep}=load("mods/TargetsStep");
const targets=new Runner();
nextBoard(0);
const street=()=>{const editor=render();return targets.render(()=>TargetsStep({editor,narrow:false}));};
const by=(tree,label)=>{const el=collect(tree,x=>x.props.children===label)[0];assert.ok(el,"button "+label);return el;};
const action=(tree,name,value)=>{const el=collect(tree,x=>x.props["data-"+name]===value)[0];assert.ok(el,"action "+name+" "+value);return el;};
assert.equal(collect(street(),x=>x.props["data-arm"]).length,2);
for(let mode=0;mode<=5;mode++){
  action(street(),"direction",mode).onClick();assert.deepEqual(last("setTargetDirection"),["setTargetDirection",a,mode]);
}
for(let pattern=0;pattern<=4;pattern++){
  action(street(),"arm-pattern",pattern).onClick();assert.deepEqual(last("setArmPattern"),["setArmPattern",a,pattern]);
}
for(const state of [true,false]){
  action(street(),"arm-custom",state).onClick();assert.deepEqual(last("setArmUseCustom"),["setArmUseCustom",a,state]);
}
const ink=["#F8FAFC","#CBD5E1","#FBBF24","#38BDF8","#4ADE80","#F87171","#111827","#334155"];
const baseColors=["#0F131A","#181C24","#1E293B","#1D4ED8","#14532D","#7C2D12","#F4F5F7","#E2E8F0"];
for(const [name,palette] of [["setArmBgColor",baseColors],["setArmTextColor",ink],["setArmDistanceColor",ink]]){
  const swatches=collect(street(),x=>x.props["data-paint"]===name);
  assert.deepEqual(swatches.map(s=>s["data-hex"]),palette);
  for(const swatch of swatches){
    swatch.onClick();assert.deepEqual(last(name),[name,a,swatch["data-hex"]]);
  }
}
by(street(),"↓").onClick();assert.deepEqual(last("moveTarget"),["moveTarget",a,1]);
const second=sign.targets[1].armKey;
action(street(),"select-arm",second).onClick();assert.equal(render().armKey,second);
collect(street(),x=>x.props.children==="↑" && !x.props.disabled)[0].onClick();assert.deepEqual(last("moveTarget"),["moveTarget",second,-1]);
by(street(),"×").onClick();assert.deepEqual(last("removeTarget"),["removeTarget",a]);
const rename=action(street(),"field","setTargetLabel");
change(rename,"Harbor A");advance(400);assert.deepEqual(commits().at(-1).slice(2),["setTargetLabel",[second,"Harbor A"]]);
sign.targets[1].customLabel="Harbor A";rename.onBlur();render();
action(street(),"reset","setTargetLabel").onClick();
assert.deepEqual(commits().at(-1).slice(2),["setTargetLabel",[second,""]]);
sign.targets[1].customLabel="";render();
// Header controls now live outside the three content tabs. Retain the editor's
// stale-token, unmount and duplicate confirmation checks here.
const openDelete=()=>{
  render().setDialog("delete");
  const e=render();return ()=>e.resolveDialog("delete",()=>load("bindings").dbActions.deleteSelected(e.flow.index,e.flow.version));
};
const staleDelete=openDelete();render().resetDialogs();staleDelete();assert.equal(last("deleteSelected"),undefined);
const confirm=openDelete();confirm();confirm();assert.deepEqual(calls.filter(c=>c[0]==="deleteSelected"),[["deleteSelected",12,flow.version]]);
const stale=openDelete();s.isToolActive=false;render();stale();assert.equal(calls.filter(c=>c[0]==="deleteSelected").length,1);
s.isToolActive=true;nextBoard(0);stale();assert(!last("deleteSelected"));
sign.targets=[];assert(by(street(),"牌面会空着"));assert(!render().invalid);
console.log("Street ordering, removal, 6 directions, 5 patterns, shared and custom colors, 24 swatches, rename, empty sign, stale/double confirmations passed");
const {StopsStep,Playback}=load("mods/StopsStep");
const stops=new Runner(),playback=new Runner();
nextBoard(1);
const page=()=>{const editor=render();return stops.render(()=>StopsStep({editor,narrow:false}));};
const play=()=>{const editor=render();return playback.render(()=>Playback({editor,narrow:false}));};
info.boundTargets=[{name:"地铁",entityIndex:40,entityVersion:3,kind:"地铁",routes:2}];
info.nearbyCandidates=[{...info.boundTargets[0],isBound:true},{name:"港口",kind:"电车",entityIndex:14,entityVersion:5,routes:1,dist:"25 m"}];
info.candidateSnapshotVersion=92;
action(page(),"link","14:5").onClick();assert.deepEqual(last("addNearbyTransitCandidate"),["addNearbyTransitCandidate",14,5,92]);
action(page(),"unlink","40:3").onClick();assert.deepEqual(last("removeTransitTarget"),["removeTransitTarget",40,3]);
by(page(),"清空").onClick();assert(last("clearTransitTargets"));
for(const [bit,text] of ["公交","电车","火车","地铁"].entries()){
  by(page(),text).onClick();assert.deepEqual(last("toggleTransportMaskBit"),["toggleTransportMaskBit",bit]);
}
action(page(),"auto",true).onClick();assert.deepEqual(last("setTransitAutoMode"),["setTransitAutoMode",true]);
info.isAutoMode=true;assert.equal(collect(page(),n=>n.props["data-candidate"]).length,0);
action(page(),"auto",false).onClick();assert.deepEqual(last("setTransitAutoMode"),["setTransitAutoMode",false]);info.isAutoMode=false;
const station=action(page(),"field","setStationName");
change(station,"Station A");advance(400);assert.deepEqual(commits().at(-1).slice(2),["setStationName",["Station A"]]);
info.customStationName="Station A";station.onBlur();render();
action(page(),"reset","setStationName").onClick();
assert.deepEqual(commits().at(-1).slice(2),["setStationName",[""]]);info.customStationName="";render();
const other={...row,routeIndex:64,line:"M2",dest:"South"};
info.rows=[row,other,{...row,dest:"Reverse"}];
const routeRows=()=>collect(page(),n=>n.props["data-route"]);
assert.deepEqual(routeRows().map(p=>p["data-route"]),["4_5","64_5"]);
routeRows()[0].onClick();
const dest=()=>action(page(),"field","setRouteOverride");
change(dest(),"Terminal");info.rows=[other,{...row,status:"即将进站"}];
assert.deepEqual(routeRows().map(p=>p["data-route"]),["4_5","64_5"]);
assert.equal(dest().value,"Terminal");advance(400);
assert.deepEqual(commits().at(-1).slice(2),["setRouteOverride",[4,5,"Terminal"]]);
info.rows=[other,{...row,routeVersion:6}];page();advance(400);
assert.equal(render().detached,"Terminal");render().discardDetached();assert(!render().invalid);
info.rows=[{...other,hasCustomOverride:true}];action(page(),"reset","setRouteOverride").onClick();
assert.deepEqual(commits().at(-1).slice(2),["setRouteOverride",[64,5,""]]);info.rows=[other];render();
for(const [name,command] of [["mode","setPlaybackMode"],["speed","setPageSpeed"]]){
  for(let i=0;i<3;i++){
    action(play(),name,i).onClick();assert.deepEqual(last(command),[command,i]);
  }
}
by(play(),"默认 3.5 秒");sign.playbackMode=2;by(play(),"标准 8 秒");
const posterBoxes=collect(play(),x=>x.type==="input" && x.props["data-field"].startsWith("setPosters"));assert.equal(posterBoxes.length,3);
change(posterBoxes[2],"行一|行二");advance(400);
assert.deepEqual(commits().at(-1).slice(2),["setPosters",["","","行一|行二"]]);
sign.poster3="行一|行二";posterBoxes[2].onBlur();render();
for(const [command,key,values] of [["setHeaderSubtitle","headerSubtitle",["1号站台","2号站台","往市区方向","换乘大厅"]],
  ["setScrollNoticeText","scrollNotice",["请依次排队候车 · 注意站台安全","Please stand behind the yellow line","换乘通道直行 · 请照看好随身物品",""]]]){
  const list=collect(play(),x=>x.props["data-template"]===command);
  assert.equal(list.length,values.length);
  for(let i=0;i<values.length;i++){
    list[i].onClick();
    assert.deepEqual(commits().at(-1).slice(2),[command,[values[i]]]);
    sign[key]=values[i];render();
  }
  if(!sign[key]){list[0].onClick();sign[key]=values[0];render();}
  action(play(),"reset",command).onClick();
  assert.deepEqual(commits().at(-1).slice(2),[command,[""]]);sign[key]="";render();
}
console.log("Bound stop identity, candidates, auto/manual, route identity, stale line, station and destination reset, poster, all subtitle and notice templates and playback actions passed");
