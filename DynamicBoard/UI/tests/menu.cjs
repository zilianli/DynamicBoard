const assert=require("node:assert/strict"),{run}=require("./browser.cjs"),demo=require("./demo.cjs");
async function test(b,o){
 const {load,state,doc,render,ReactDOM,calls,win}=setup(window,b);
 const make=Function("return ("+o.demo+")")(),Panel=load("DynamicBoardPanel").DynamicBoardPanel;
 const q=s=>doc.querySelector(s),all=s=>[...doc.querySelectorAll(s)],flush=ReactDOM.flushSync;
 let time=1000,serial=0,checks=0;Date.now=()=>time;
 const errors=[],check=(ok,msg)=>{checks++;if(!ok)errors.push(msg);};
 function show(options){
   const d=make({...options,serial:++serial});
   Object.assign(state,d.values);render(Panel);
   for(const a of doc.getAnimations())a.finish();
   time+=500;calls.length=0;
 }
 function expect(sel,...params){
   calls.length=0;
   if(sel==="Esc"){time+=500;flush(()=>win.dispatchEvent(new KeyboardEvent("keydown",{key:"Escape",bubbles:true,cancelable:true})));flush(()=>win.back());}
   else if(sel==="Back"){time+=500;flush(()=>win.back());}
   else if(sel==="right"){time+=500;flush(()=>q("[data-bar]").dispatchEvent(new MouseEvent("mousedown",{bubbles:true,cancelable:true,button:2})));}
   else{const n=q(sel);if(!n){check(false,"missing "+sel);return;}flush(()=>n.click());}
   const got=calls.filter(([k])=>!["expectStep","setPanelHover","setEditorBlocked"].includes(k));
   check(JSON.stringify(got)===JSON.stringify(params.length?[params]:[]),sel+" expected "+JSON.stringify(params)+" got "+JSON.stringify(got));
 }
 for(const kind of [0,1])for(const edit of [false,true]){
   const steps=[1,2,3,4,3,2,1];
   for(const [index,step] of steps.entries()){
     const existing=edit&&step===2,editing=edit&&step>=3;
     show({step,kind,editing,existing});
     const current='[data-step="'+step+'"]';
     check(q(current).getAttribute("aria-pressed")==="true","current");
     check(q("[data-step='4']").disabled===(step<4&&!editing),"guard");
     if(step===1){
       check(q("[data-menu]")&&!q("[data-work]")&&all("[data-kind]").length===3,"menu");
       check(q("[data-main]").disabled&&q("[data-main]").textContent==="先选一种","menu label");
       check(!q("[data-strip]")&&all("[data-kind] img").length===3,"illustrated menu");
       expect(current);check(!q("[data-menu]"),"fold menu");expect(current);
       if(edit)expect('[data-kind="2"]',"pickExisting",true);
       else expect('[data-kind="'+kind+'"]',"setMode",kind+1);
     }
     if(step===2){
       check(!q("[data-work],[data-menu]")&&!!q("[data-strip]")===!edit,"map strip");
       check(!q(current).hasAttribute("aria-expanded"),"no fold");
       if(edit)check(q("[data-prompt]").textContent==="点一块已经放好的标牌。","edit prompt");
       else if(kind){expect('[data-size="2"]',"setPlacementSize",2);expect('[data-mount="3"]',"setPlacementMount",3);}
       else expect('[data-strip] [role="group"] button',"setAppearance",0,0,true,0);
     }
     if(step>=3){
       expect(current);check(q("[data-drawer]").getAttribute("aria-hidden")==="true","fold");
       expect(current);check(q("[data-drawer]").getAttribute("aria-hidden")==="false","expand");
       if(step===3){
         check(all("[data-tab]").map(n=>n.dataset.tab).join("/")===
           (kind?"presets/stops/layout/playback/style/files":"presets/targets/style/files"),"tab order");
         check(q("[data-page]").dataset.page===(edit?(kind?"stops":"targets"):"presets"),"default page");
         check(!!q("[data-move]")===edit,"move only when editing");
         if(edit){expect("[data-move]","goStep",2);expect('[data-step="4"]',"goStep",4);}
         else check(q("[data-search]")?.previousElementSibling.textContent==="搜索","search label");
       }
       check(q("[data-main]").textContent===(edit||step===4?"完成标牌":"调位置"),"main label");
     }
     expect("[data-help]");
     check(q("[data-instructions]")&&!q("[data-menu],[data-strip]"),"guide opens");
     check(q("[data-main]").textContent==="知道了"&&q("[data-back]").textContent==="右键：关闭说明","guide labels");
     expect(["Esc","right","[data-help]","[data-main]","Back"][index%5]);
     check(!q("[data-instructions]"),"guide closes");
     if(index<4&&step>2)expect("[data-main]","nextStep");
     for(const key of ["Esc","Back","right"])expect(key,"stepBack");
   }
   show({kind,step:2,editing:true});
   check(!!q("[data-strip]"),"move strip");
   if(kind)expect('[data-size="2"]',"setPlacementSize",2);
   for(const key of ["Esc","Back","right"])expect(key,"stepBack");
 }
 return {checks,errors};
}
const r=run("menu",test,{demo:String(demo)});console.log(r.checks,r.errors.length,r.errors.slice(0,16));assert.equal(r.errors.length,0);
