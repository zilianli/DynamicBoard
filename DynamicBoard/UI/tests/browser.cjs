// Exercise real React DOM handlers with a process-local game binding transport.
const assert=require("node:assert/strict"),fs=require("node:fs"),path=require("node:path"),ts=require("typescript");
const {spawnSync}=require("node:child_process"),{pathToFileURL}=require("node:url"),sass=require("sass");
const scrollModding=require("./scroll-hook.cjs");
const base=process.env.DB_TEST_DIR||path.resolve(__dirname,"../../../artifacts/DynamicBoard-steps-12"),shots=path.join(base,"shots");
fs.mkdirSync(shots,{recursive:true});
const root=path.resolve(__dirname,"../src");
const chrome=[process.env.PANEL_BROWSER,"C:/Program Files/Google/Chrome/Application/chrome.exe",
  "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe"].find(p=>p && fs.existsSync(p));
assert(chrome,"Chromium is required");
function bundle(){
  const code={},styles=[];
  for(const folder of ["","lang","mods"])for(const filename of fs.readdirSync(path.join(root,folder))){
    const full=path.join(root,folder,filename);
    if(filename.endsWith(".scss")){
      const prefix=filename.split(".")[0]+"_";
      let css=sass.compile(full,{logger:sass.Logger.silent}).css
        .replace(/url\(["']?(\.\/icons\/[^"')]+)["']?\)/g,(_,p)=>'url("'+pathToFileURL(path.resolve(root,"mods",p)).href+'")')
      const sheet=require("postcss").parse(css);
      sheet.walkRules(rule=>rule.selector=rule.selector.replace(/\.([a-zA-Z_][\w-]*)/g,"."+prefix+"$1"));
      styles.push(sheet.toString());
    }else if(/\.tsx?$/.test(filename)){
      const key=filename==="index.ts" && folder==="lang"?"lang":filename.replace(/\.tsx?$/,"");
      code[key]=ts.transpileModule(fs.readFileSync(full,"utf8"),{fileName:filename,compilerOptions:{
        target:ts.ScriptTarget.ES2020,module:ts.ModuleKind.CommonJS,esModuleInterop:true,jsx:ts.JsxEmit.React}}).outputText;
    }
  }
  const files=["react","react-dom"].map(n=>pathToFileURL(path.resolve(__dirname,"../node_modules/"+n+"/umd/"+n+".production.min.js")).href);
  const css="html{font-size:calc(100vh / 1080)}@media (max-aspect-ratio:16/9){html{font-size:calc(100vw / 1920)}}*{box-sizing:border-box}body{margin:0;background:#485f56;overflow:hidden;font-family:'Segoe UI','Microsoft YaHei',sans-serif}button,input{font:inherit;color:inherit;padding:0;border:0;background:transparent}"+styles.join("\n");
  const game=require("./game-css.cjs").scan(css);
  return {code,css:game.css,files,images:pathToFileURL(path.join(root,"mods/icons/")).href};
}
// cs2/ui exposes Scrollable only. Its optional controller is provided by
// the hook in cs2/modding. Chromium supplies native scrolling and clipping.
function scrollUI(win){
  const {React}=win;
  function Scrollable({vertical,horizontal,trackVisibility,className,controller,children}){
    const box=React.useRef(null);
    React.useLayoutEffect(()=>{
      if(!controller)return;
      controller.container=box.current;
      return ()=>{controller.container=null;};
    },[controller]);
    return React.createElement("div",{className,ref:box,"data-viewport":trackVisibility,
      "data-axis-scroll":vertical&&!horizontal?"vertical":"other",
      style:{overflowY:vertical?"auto":"hidden",overflowX:horizontal?"auto":"hidden",
        scrollbarGutter:trackVisibility==="reserve"?"stable":"auto",colorScheme:"dark"}},children);
  }
  return {Scrollable};
}
function setup(win,b){
  const {React,ReactDOM}=win, doc=win.document, calls=[],state={isToolActive:true,uiLanguage:1};
  const modules={react:React,"react-dom":ReactDOM,"cs2/api":{bindValue:(group,key,fallback)=>({key,fallback}),
    useValue:({key,fallback})=>state[key]??fallback,trigger:(_,key,...args)=>calls.push([key,...args])},
    "cs2/modding":scrollModding(React),
    "cs2/ui":{...scrollUI(win),Tooltip:({children,tooltip})=>React.cloneElement(children,{"data-test-tooltip":tooltip}),FloatingButton:({onSelect})=>React.createElement("button",{"data-launch":"",onClick:onSelect})},
    "cs2/input":{InputActionConsumer:({children,actions})=>{win.back=actions.Back;return children||null;}},
    "mod.json":{version:"1.2.0"}};
  function load(raw){
    const name=raw.replace(/^(\.\/|mods\/)/,"");
    if(modules[name])return modules[name];
    if(name.endsWith(".scss"))return new Proxy({},{get:(_,key)=>key==="__esModule"?false:name.split(".")[0]+"_"+String(key)});
    if(name.endsWith(".svg"))return b.images+name.split("/").pop();
    if(!b.code[name])throw Error("Missing module "+name);
    const out=modules[name]={};new win.Function("exports","require",b.code[name])(out,load);return out;
  }
  const tree=ReactDOM.createRoot(doc.getElementById("app"));
  function render(Component,props={}){ReactDOM.flushSync(()=>tree.render(React.createElement(Component,props)));}
  return {load,render,React,ReactDOM,doc,win,state,calls};
}
// Advance the tested iframe independently of Chromium's virtual-time budget.
function frameClock(win){
  let key=0,frame=0;
  const pending=new Map();
  win.requestAnimationFrame=fn=>{pending.set(++key,fn);return key;};
  win.cancelAnimationFrame=id=>pending.delete(id);
  return {get frame(){return frame;},get pending(){return pending.size;},tick(count=1){
    for(let i=0;i<count;i++){
      frame++;
      for(const [id,fn] of [...pending])if(pending.delete(id))fn(frame*1000/60);
    }
  }};
}
function run(name,fn,params={},shot=false,size=[1920,1080],assets=bundle()){
  assert(/^[a-zA-Z0-9_-]+$/.test(name));
  const html=path.join(base,name+".html"),png=path.join(shots,name+".png");
  const json=JSON.stringify([assets,params]).replace(/</g,"\\u003c");
  fs.writeFileSync(html,'<!doctype html><meta charset="utf-8"><style>'+assets.css+'</style>'+
    assets.files.map(src=>'<script src="'+src+'"></script>').join("")+
    '<body><div id="app"></div><script>const frameClock='+frameClock+';const scrollModding='+scrollModding+';const scrollUI='+scrollUI+';const setup='+setup+';('+fn+')(...'+json+').then(x=>{if(!'+!!shot+')document.body.textContent=JSON.stringify(x)}).catch(e=>{document.body.textContent="ERROR "+e.stack})</script>');
  const args=["--headless","--disable-gpu","--no-first-run","--no-default-browser-check","--disable-background-networking","--disable-extensions","--disable-sync","--host-resolver-rules=MAP * ~NOTFOUND","--allow-file-access-from-files","--user-data-dir="+path.join(base,"profile-"+(process.env.DB_RUN||"layout")),"--window-size="+size.join(","),"--force-device-scale-factor=1","--virtual-time-budget=420000",shot?"--screenshot="+png:"--dump-dom",pathToFileURL(html).href];
  const ret=spawnSync(chrome,args,{encoding:"utf8",windowsHide:true,timeout:240000,maxBuffer:32*1024*1024});
  if(ret.error)throw ret.error;
  assert.equal(ret.status,0,ret.stderr.slice(-900));
  if(shot){assert(fs.statSync(png).size>12000,name);return;}
  const body=ret.stdout.match(/<body[^>]*>(\{.*\})<\/body>/s);
  if(!body)throw Error(ret.stdout.split("<body").at(-1).slice(0,700));
  const report=JSON.parse(body[1].replaceAll("&gt;",">").replaceAll("&lt;","<").replaceAll("&amp;","&"));
  fs.writeFileSync(path.join(base,name+".json"),JSON.stringify(report,null,2));return report;
}
module.exports={base,shots,bundle,run,chrome};
