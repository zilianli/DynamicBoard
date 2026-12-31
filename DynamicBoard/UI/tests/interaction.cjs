// Mouse and keyboard events go through Chromium's private debugging pipe.
// No external server, network port, game data, or user profile is needed.
const {base,chrome,run}=require("./browser.cjs"),demo=require("./demo.cjs");
const path=require("node:path"),fs=require("node:fs"),assert=require("node:assert/strict");
const {pathToFileURL}=require("node:url"),{spawn}=require("node:child_process");
async function fixture(b,options) {
 document.documentElement.style.fontSize="1px";
 const {load,render,state,doc,calls}=setup(window,b),Panel=load("DynamicBoardPanel").DynamicBoardPanel;
 window.commands=calls;
 window.step=i=>{Object.assign(state,options[i].values);render(Panel);};
 window.step(0);return {ready:!!doc.querySelector("[data-help]")};
}
run("interaction",fixture,[demo({step:3}),demo({step:2,serial:2}),demo({step:4,serial:3}),demo({menu:true,chosen:true,serial:4}),
 demo({step:2,existing:true,serial:5}),demo({editing:true,step:3,serial:6}),demo({step:3,serial:7}),
 demo({menu:true,serial:8}),demo({kind:1,step:3,serial:9}),demo({step:2,editing:true,serial:10}),demo({step:2,kind:1,serial:11})],true);
fs.renameSync(path.join(base,"shots","interaction.png"),path.join(base,"interaction.png"));
const chromeProc=spawn(chrome,["--headless","--no-first-run","--no-default-browser-check","--disable-sync",
 "--disable-background-networking","--disable-extensions","--disable-gpu","--host-resolver-rules=MAP * ~NOTFOUND",
 "--remote-debugging-pipe","--allow-file-access-from-files","--user-data-dir="+path.join(base,"profile-colors"),"about:blank"],
 {windowsHide:true,stdio:["ignore","ignore","ignore","pipe","pipe"]});
const sleep=ms=>new Promise(r=>setTimeout(r,ms));
let id=0,raw="",sessionId;
const pending=new Map();
chromeProc.stdio[4].setEncoding("utf8");
chromeProc.stdio[4].on("data",chunk=>{
 raw+=chunk;
 while(raw.includes("\0")){
  const split=raw.indexOf("\0"),data=JSON.parse(raw.slice(0,split));raw=raw.slice(split+1);
  const cb=pending.get(data.id);if(cb){pending.delete(data.id);cb(data);}
 }
});
function send(method,params={}){
 return new Promise((ok,no)=>{
   const key=++id,timer=setTimeout(()=>no(Error("timeout "+method)),8000);
   pending.set(key,message=>{clearTimeout(timer);if(message.error)no(Error(JSON.stringify(message.error)));else ok(message.result);});
   chromeProc.stdio[3].write(JSON.stringify({method,params,id:key,sessionId})+"\0");
 });
}
async function read(expression){
 const reply=await send("Runtime.evaluate",{expression,returnByValue:true});
 if(reply.exceptionDetails)throw Error(reply.exceptionDetails.exception?.description||expression);
 return reply.result.value;
}
const inspect=s=>read('('+function(s){
 const el=document.querySelector(s),cs=getComputedStyle(el),r=el.getBoundingClientRect();
 return {x:r.x+r.width/2,y:r.y+r.height/2,bg:cs.backgroundColor,ink:cs.color,edge:cs.borderTopColor,w:cs.borderTopWidth,
   duration:cs.transitionDuration,focused:document.activeElement===el,h:r.height};
}+')('+JSON.stringify(s)+')');
async function test(){
 const {targetId}=await send("Target.createTarget",{url:"about:blank"});
 sessionId=(await send("Target.attachToTarget",{targetId,flatten:true})).sessionId;
 await send("Emulation.setDeviceMetricsOverride",{width:1920,height:1080,deviceScaleFactor:1,mobile:false});
 await send("Page.navigate",{url:pathToFileURL(path.join(base,"interaction.html")).href});
 for(let i=0;i<80 && !await read("!!document.querySelector('[data-main]')");i++)await sleep(50);
 await sleep(200);
 const mouse=async(s,type="mouseMoved")=>{
   const {x,y}=s?await inspect(s):{x:4,y:4};
   const drag=type==="mousePressed";
   await send("Input.dispatchMouseEvent",{type,x,y,buttons:drag?1:0,...(type==="mouseMoved"?{}:{button:"left",clickCount:1})});
   await sleep(150);
 };
 const cases={};
 async function compare(name,s,props){
   const value=cases[name]=await inspect(s);
   console.log(name,value.bg,value.edge,value.w);
   for(const [k,v] of Object.entries(props))assert.equal(value[k],v,name+" "+k);
 }
 const help="[data-help]",main="[data-main]",sel="[data-step='3']",idle="[data-step='4']";
 const blue="rgb(20, 117, 152)",light="rgb(24, 133, 172)",dark="rgb(34, 49, 65)",accent="rgb(74, 192, 240)",clear="rgba(0, 0, 0, 0)",edge="rgba(153, 211, 233, 0.22)";
 await compare("normal",help,{bg:dark,ink:"rgb(240, 251, 255)",edge,w:"1px",duration:"0.08s"});
 await compare("tileCaption","[data-preset='1']",{ink:"rgb(240, 251, 255)"});
 await compare("lightTile","[data-preset='1'] [data-arm-body]",{bg:"rgb(243, 246, 250)",edge:"rgb(19, 48, 51)"});
 await compare("darkTile","[data-preset='0'] [data-arm-body]",{bg:"rgb(17, 26, 37)",edge:"rgb(240, 251, 255)"});
 await compare("bar","[data-bar]",{bg:"rgba(20, 27, 34, 0.9)",edge:"rgba(153, 211, 233, 0.42)",h:44});
 await compare("work","[data-work]",{bg:"rgba(28, 41, 54, 0.9)",edge:"rgba(153, 211, 233, 0.42)",h:390});
 await compare("disabled",idle,{bg:clear,edge:clear,ink:"rgb(157, 178, 192)"});
 await compare("selected",sel,{bg:blue,w:"2px",edge:accent});
 await compare("primary",main,{bg:blue,w:"1px",edge:accent,h:36});
 await mouse(main);await compare("primaryHover",main,{bg:light});
 await mouse(sel);await compare("selectedHover",sel,{bg:light});
 await mouse(help);await compare("hover",help,{bg:"rgb(52, 74, 98)"});
 await mouse(help,"mousePressed");await compare("pressed",help,{bg:"rgb(18, 111, 146)"});
 await mouse(null);await mouse(null,"mouseReleased");
 await read("document.querySelector('[data-help]').focus()");
 for(const type of ["keyDown","keyUp"])await send("Input.dispatchKeyEvent",{key:"Tab",code:"Tab",windowsVirtualKeyCode:9,type});
 await compare("keyboard","[data-close]",{focused:true,edge});
 await read("step(1)");await sleep(180);
 await compare("disabledMain",main,{bg:dark,edge,ink:"rgb(157, 178, 192)"});
 await compare("folded","[data-drawer]",{h:0,duration:"0.12s"});
 await read("document.querySelector('[data-step=\"2\"]').click()");await sleep(180);
 await compare("barOnly","[data-drawer]",{h:0});
 await read("step(0)");await sleep(220);
 await compare("open","[data-drawer]",{h:396,duration:"0.12s"});
 await read("document.querySelector('[data-step=\"1\"]').click()");
 assert.equal(await read("JSON.stringify(commands.at(-1))"),'["goStep",1]');
 await read("step(3)");await sleep(220);
 assert(await read("!!document.querySelector('[data-menu]')"));
 await compare("closed","[data-drawer]",{h:0});
 assert(await read("!document.querySelector('[data-work]')"));
 await read("step(2)");await sleep(180);
 const field="[data-axis='0'] input";
 await read("document.querySelector(\"[data-axis='0'] button:nth-child(3)\").focus()");
 for(const type of ["keyDown","keyUp"])await send("Input.dispatchKeyEvent",{key:"Tab",code:"Tab",windowsVirtualKeyCode:9,type});
 await compare("keyboardInput",field,{focused:true,edge:"rgb(255, 203, 0)",w:"1px"});
 await read("document.activeElement.blur()");
 await compare("blurredInput",field,{focused:false,edge:"rgba(153, 211, 233, 0.4)",w:"1px"});
 // Real pointer events across a binding update. No return trip via the panel.
 const held=()=>read("commands.filter(c=>c[0]==='setPanelHover').at(-1)?.[1]");
 const click=async s=>{await mouse(s);assert.equal(await held(),true,"map not blocked "+s);
   await mouse(s,"mousePressed");await mouse(s,"mouseReleased");};
 for(const [before,selector,command,after] of [
   [5,"[data-move]","goStep",9],[6,"[data-delete-confirm]","deleteSelected",7],
   [7,"[data-kind='0']","setMode",1],[7,"[data-kind='1']","setMode",10],
   [7,"[data-kind='2']","pickExisting",4],[0,"[data-step='1']","goStep",3],[10,"[data-size='2']","setPlacementSize",10],
   [5,"[data-step='4']","goStep",2],[2,"[data-step='4']",null,null]
 ]){
   await read("step("+before+")");await sleep(180);
   if(before===6&&after===7)await click("[data-delete]");
   const count=await read("commands.length");
   await click(selector);
   if(command){
     assert(await read("commands.slice("+count+").some(c=>c[0]==="+JSON.stringify(command)+")"),selector);
     await read("step("+after+")");
   }
   await sleep(180);
   if(after===null)assert.equal((await inspect("[data-drawer]")).h,0);
   await mouse(null);assert.equal(await held(),false,"world stuck "+selector);
   await mouse(help);assert.equal(await held(),true,"map exposed over bar "+selector);
   console.log("CDP map release + bar block",before,selector,after);
 }
 // Exercise Chromium's vertical scroller with real input, not a synthetic
 // scroll event. The in-game thumb belongs to cs2/ui and needs a live check.
 for(const index of [8,0,6]){
   await read("step("+index+")");await sleep(180);
   if(index===6)await click('[data-tab="presets"]');
   const view=async()=>read('('+function(){
     const v=document.querySelector("[data-viewport]"),r=v.getBoundingClientRect();
     const fixed=["[data-search]","[data-preview]","[data-main]"].map(s=>document.querySelector(s).getBoundingClientRect().toJSON());
     return {x:r.left+v.clientWidth/2,y:r.top+r.height/2,top:r.top,height:v.clientHeight,
       page:v.scrollHeight,offset:v.scrollTop,thumb:r.left+(v.clientWidth+v.offsetWidth)/2,gutter:v.offsetWidth-v.clientWidth,fixed};
   }+')()');
   const start=await view(),limit=start.page-start.height;
   assert(limit>1&&start.gutter>0);
   const {x,y}=start;
   await mouse("[data-viewport]");
   for(const deltaY of [900,-900]){
     await send("Input.dispatchMouseEvent",{type:"mouseWheel",x,y,deltaX:0,deltaY});
     await sleep(320);
     const now=await view();
     assert(Math.abs(now.offset-(deltaY>0?limit:0))<=1,"wheel "+index+" "+now.offset);
     assert.deepEqual(now.fixed,start.fixed);assert(await held());
   }
   const px=start.thumb,py=start.top+30;
   for(const [type,dy,buttons] of [["mouseMoved",0,0],["mousePressed",0,1],["mouseMoved",24,1],["mouseMoved",42,1],["mouseReleased",42,0]]){
     await send("Input.dispatchMouseEvent",{type,x:px,y:py+dy,buttons,button:buttons||type==="mouseReleased"?"left":"none",clickCount:type==="mouseMoved"?0:1});
     await sleep(80);
   }
   const last=await view();
   assert(last.offset>0,"thumb drag "+index);assert.deepEqual(last.fixed,start.fixed);
   await mouse(null);assert.equal(await held(),false);
   console.log("CDP wheel, drag, fixed controls and map release",index,limit,last.offset);
 }
 fs.writeFileSync(path.join(base,"colors.json"),JSON.stringify(cases,null,2));
}
test().catch(error=>{console.error(error);process.exitCode=1;}).finally(()=>{
 chromeProc.stdio[3].write(JSON.stringify({id:++id,method:"Browser.close"})+"\0");
 setTimeout(()=>{if(chromeProc.exitCode===null)chromeProc.kill();},3000).unref();
});

