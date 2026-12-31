const assert=require("node:assert/strict"),{run}=require("./browser.cjs"),demo=require("./demo.cjs"),prepare=require("./steps3-fixture.cjs");
async function test(b,o){
 const {ReactDOM,doc,load,render,state,calls}=setup(window,b);
 const make=Function("return ("+o.demo+")")(),prepare=Function("return ("+o.prepare+")")();
 const Panel=load("DynamicBoardPanel").DynamicBoardPanel,flush=ReactDOM.flushSync;
 const q=s=>doc.querySelector(s),all=s=>[...doc.querySelectorAll(s)];
 const failures=[];let serial=0,id,checks=0;
 const check=(ok,msg)=>{checks++;if(!ok)failures.push(id+" "+msg);};
 function click(sel){const el=q(sel);if(!el)throw Error(id+" missing "+sel);calls.length=0;flush(()=>el.click());}
 function sent(name,...args){check(calls.some(row=>JSON.stringify(row)===JSON.stringify([name,...args])),name+" "+JSON.stringify(calls));}
 function show(opts){
   const opt={...opts,serial:++serial},d=prepare(make(opt),opt);
   Object.assign(state,d.values,{flowJson:JSON.stringify(d.flow),selectedSignJson:JSON.stringify(d.flow.placed?d.sign:null)});
   render(Panel);calls.length=0;
 }
 function fits(sel){
   for(const el of all(sel)){
     const b=el.getBoundingClientRect();
     check(b.left>=-1&&b.right<=innerWidth+1&&b.width>0&&el.scrollWidth<=el.clientWidth+2,sel+" "+el.innerText+" "+b.width+" "+el.scrollWidth);
   }
 }
 function type(input,s){flush(()=>{Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,"value").set.call(input,s);
   input.dispatchEvent(new Event("input",{bubbles:true}));});}
 for(const lang of [1,2,3,4,5,6,7,8,9,10,11,12]){
   for(const step of [2,3]){
     id=[lang,step].join("/");
     show({kind:1,lang,step,mount:1,size:2});
     fits("[data-free-size],[data-size],[data-json]");
     if(step===3)for(const [index,el] of all("[data-mount]").entries()){
       const a=el.getBoundingClientRect(),b=all("[data-size]")[index].getBoundingClientRect();
       check(Math.abs(a.x-b.x)<1&&Math.abs(a.right-b.right)<1,"housing and size columns");
     }
     click("[data-free-size]");
     const field=q("[data-wall-input] input");
     check(field.value==="3.60","base L");
     flush(()=>field.focus());sent("setTextInputFocused",true);
     type(field,"75.00");check(!q("[data-width-apply]"),"range");
     fits("[data-wall-input] button");
     type(field,"7,42");click("[data-width-apply]");
     sent(step===2?"setPlacementWallWidth":"setSelectedWallWidth",742);
     check(!q("[data-wall-input]"),"numeric input closed");
     click("[data-free-size]");click("[data-wall-input] button:last-child");
     check(!calls.some(x=>x[0].includes("WallWidth")),"cancel changed size");
   }
   click('[data-preset="5"]');fits("[data-json],[data-preset-action],[data-search-label]");
   const sampleHint=q("[data-preview-hint]").textContent;
   check(!!q("[data-screen] [data-cover]"),"preset displays sample");
   click("[data-json]");sent("listTemplates");
   check(!q("[data-screen] [data-cover]")&&!!q("[data-preview-row]"),"export shows selected board instead of sample");
   check(sampleHint!==q("[data-preview-hint]").textContent,"export and sample labels are distinct");
   fits("[data-preview-hint]");
   state.templateInbox=JSON.stringify({action:"list",files:["板.json"]});render(Panel);
   fits("[data-import],[data-export],[data-import-folder],[data-import-refresh]");
   click("[data-import-folder]");sent("openTemplates");
   click("[data-export]");sent("exportTemplate");
   click("[data-import-refresh]");sent("listTemplates");
   click("[data-import]");sent("importTemplate","板.json");
   check(!calls.some(x=>x[0]==="applyStylePreset"),"unwanted apply");
   state.templateInbox=JSON.stringify({action:"import",result:"Hall_1",files:["板.json"]});render(Panel);
   const edge=q("[data-import]").getBoundingClientRect();
   function aligned(){
     for(const el of all("[data-import],[data-import-apply],[data-import-refresh],[data-export]")){
       const a=el.getBoundingClientRect();
       check(Math.abs(a.right-edge.right)<=1&&(el.hasAttribute("data-export")||Math.abs(a.left-edge.left)<=1),"action column "+el.textContent);
     }
   }
   aligned();
   const many=Array.from({length:20},(_,i)=>i+"非常长的名称".repeat(12)+".json");
   state.templateInbox=JSON.stringify({action:"import",error:"style.HeaderBgColor",files:many});render(Panel);
   check(!q("[data-import-apply]")&&q("[data-import-status]").textContent.includes("HeaderBgColor"),"error state");
   check(all("[data-import]").length===20,"long list");aligned();
   const view=q("[data-import]").closest("[data-viewport]");
   check(view.scrollWidth<=view.clientWidth+1&&view.scrollHeight>view.clientHeight,"overflow");
   view.scrollTop=400;click("[data-import]");check(view.scrollTop===0,"reveal result");
   state.templateInbox=JSON.stringify({action:"list",files:[]});render(Panel);
   check(!q("[data-import]")&&!q("[data-import-apply]")&&q("[data-import-folder]"),"empty state");
   state.templateInbox=JSON.stringify({action:"import",result:"Hall_1",files:["板.json"]});render(Panel);
   click("[data-import-apply]");sent("applyStylePreset","Hall_1");check(!!q("[data-json]"),"back");
   check(!!q("[data-screen] [data-cover]"),"sample restored after apply");
   click("[data-json]");click('[data-tab="stops"]');
   check(!!q('[data-page="stops"]'),"switch to stops "+q('[data-page]')?.dataset.page);
   click('[data-tab="presets"]');
   check(!!q("[data-json]")&&!!q("[data-screen] [data-cover]"),"tab change closes JSON");
   for(const [kind,size,mount] of [[0,1,1],[1,3,2],[1,1,2],[1,1,3]]){
     show({kind,lang,step:3,size,mount});
     check(!q("[data-free-size]"),"unsupported mount");if(!kind)check(!q("[data-json]"),"street import");
   }
 }
 return {checks,failures};
}
for(const size of [[1920,1080],[1280,800],[1280,1024]]){
 const r=run("template-events-"+size[0],test,{demo:String(demo),prepare:String(prepare)},false,size);
 console.log(size,r.checks,r.failures.slice(0,5));assert.deepEqual(r.failures,[]);
}
