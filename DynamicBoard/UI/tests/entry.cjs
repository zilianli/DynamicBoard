const assert=require("node:assert/strict"),{run}=require("./browser.cjs"),demo=require("./demo.cjs");
async function entry(b,props){
 const {load,render,state,doc,ReactDOM,calls,win}=setup(window,b);
 const Board=load("DynamicBoardPanel").DynamicBoardPanel,Toolbar=load("DynamicBoardToolbarButton").DynamicBoardToolbarButton;
 const h=win.React.createElement,Panel=()=>h(win.React.Fragment,null,h(Board),h(Toolbar));
 const check=(ok,msg)=>{if(!ok)throw Error(msg+" "+JSON.stringify(calls.slice(-5)));};
 let clock=100;win.Date.now=()=>clock;
 function show(key){
   Object.assign(state,props[key].values);render(Panel);calls.length=0;
   check(doc.querySelectorAll("[data-step]").length===4,"four step buttons: "+key);
 }
 const q=s=>doc.querySelector(s);
 function click(sel){
   check(q(sel),sel);ReactDOM.flushSync(()=>q(sel).click());
 }
 function take(){return calls.splice(0).filter(([name])=>!["expectStep","previewSign","setPanelHover","setEditorBlocked"].includes(name));}
 const main="[data-main]";
 show("start");click(main);check(!take().length,"delay");
 click("[data-step='4']");check(!take().length,"unreached");
 clock+=249;click(main);check(!take().length,"249ms");
 const stale=q(main);clock++;click(main);click(main);clock+=900;click(main);
 check(JSON.stringify(take())==='[["nextStep"]]','one action per revision');
 show("place");check(!q("[data-work]") && q(main).disabled,"place is folded");
 click("[data-step='2']");check(!q("[data-work]") && !take().length,"step two stays bar-only");
 click("[data-toggles] button");check(JSON.stringify(take())==='[["setSnapRoadEdge",false]]',"snap");
 show("adjust");check(q("[data-axis]") && !q(main).disabled,"draft");
 clock+=251;click(main);check(take().at(-1)?.[0]==="nextStep","draft applied");
 show("street");check(q("[data-arm]"),"street editor");
 click("[data-step='1']");check(JSON.stringify(take())==='[["goStep",1]]',"visited");
 show("board");check(q("[data-page=stops]"),"info");
 show("move");check(!!q("[data-strip]") && q(main).disabled,"move waits for a map click");
 show("pick");check(q(main).disabled,"existing without selection");
 show("near");check(q(main).disabled,"place info");
 show("lost");check(q("[data-prompt]").textContent.includes("不在"),"lost");
 click("[data-help]");click('[data-guide-topic="4"]');check(q("[data-instructions]")?.textContent.includes("1.2.0"),"help");
 click('[data-guide-shadow="1"]');
 check(JSON.stringify(take())==='[["setSignLighting",1]]',"shadows");
 const languages=[...doc.querySelectorAll("[data-guide-language]")];
 check(languages.length===13,"language setting");
 for(let i=0;i<13;i++){
   ReactDOM.flushSync(()=>languages[i].click());
   check(JSON.stringify(take())===JSON.stringify([["setUiLanguage",i]]),"language "+i);
 }
 ReactDOM.flushSync(()=>win.back());check(!q("[data-instructions]")&&!take().length,"Back only dismisses help");
 clock+=500;ReactDOM.flushSync(()=>win.back());check(take().at(-1)?.[0]==="stepBack","native back");
 state.isToolActive=false;render(Panel);calls.length=0;stale.click();check(!calls.length&&!q(main),"old DOM");
 click("[data-launch]");check(JSON.stringify(take())==='[["toggleTool"]]','toolbar open');
 show("street");click("[data-launch]");check(JSON.stringify(take())==='[["toggleTool"]]','toolbar close');
 return {modes:[...new Set(Object.values(props).map(p=>p.values.activeMode))].sort()};
}
const cases={start:{step:3},place:{step:2},adjust:{step:4},street:{step:3,editing:true},board:{kind:1,step:3,editing:true},move:{step:2,editing:true},pick:{step:2,existing:true},near:{kind:1,step:2},lost:{gone:true}};
const report=run("entry",entry,Object.fromEntries(Object.entries(cases).map(([key,p],i)=>[key,demo({...p,serial:i+1})])));
assert.deepEqual(report.modes,[0,1,2,3,4,5,6]);console.log("Live React entry, seven modes, lock, 250 ms / stale / slow updates, Back, drawer, loss and close passed");
