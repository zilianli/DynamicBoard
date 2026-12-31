// K-06 and L-02/04/07. Step 2 changes the preview. Both step 3 entry points
// operate on the selected sign and protect the user's custom templates.
const assert=require("node:assert/strict"),{run}=require("./browser.cjs"),demo=require("./demo.cjs"),prepare=require("./steps3-fixture.cjs");
async function test(b,o){
 const {ReactDOM,doc,load,render,state,calls}=setup(window,b);
 const make=Function("return ("+o.demo+")")(),prepare=Function("return ("+o.prepare+")")();
 const Panel=load("DynamicBoardPanel").DynamicBoardPanel,flush=ReactDOM.flushSync;
 const q=s=>doc.querySelector(s),all=s=>[...doc.querySelectorAll(s)];
 const failures=[];let serial=0,id,checks=0,actions=0;
 const check=(ok,msg)=>{checks++;if(!ok)failures.push(id+" "+msg);};
 const click=s=>{const el=q(s);if(!el)throw Error(id+" missing "+s);flush(()=>el.click());};
 const pressed=()=>all('[data-preset][aria-pressed="true"]').map(n=>n.dataset.preset).join("/");
 const colors=p=>({bgColor:p.bg.toLowerCase(),primaryColor:p.text.toLowerCase(),headerBgColor:p.header.toLowerCase()});
 const draw=d=>{Object.assign(state,d.values,{flowJson:JSON.stringify(d.flow),selectedSignJson:JSON.stringify(d.flow.placed?d.sign:null)});render(Panel);calls.length=0;};
 function show(opts){
   const opt={...opts,serial:++serial},d=prepare(make(opt),opt);draw(d);return d;
 }
 function act(sel,name,...args){
   calls.length=0;click(sel);
   const data=calls.splice(0).filter(a=>!["setEditorBlocked","expectStep"].includes(a[0]));
   check(JSON.stringify(data)===JSON.stringify(name?[[name,...args]]:[]),sel+" "+name+" received "+JSON.stringify(data));actions++;
 }
 for(const lang of [1,3,4])for(const kind of [0,1])for(const editing of [false,true]){
   id=[lang,kind,editing].join("/");
   const d=show({kind,lang,step:3,editing});
   const stock=JSON.parse(d.values.availablePresetsJson);
   const paint=shade=>{Object.assign(d.sign,shade);draw(d);};
   check(q("[data-page]").dataset.page===(editing?(kind?"stops":"targets"):"presets"),"entry tab");
   if(editing)click('[data-tab="presets"]');
   paint(colors(stock[2]));check(pressed()==="2","K-06 match: "+pressed());
   check(!q("[data-kind]")&&q('[data-tab="presets"][aria-pressed=true]'),"mode selectors only in menu");
   check(all("[data-tiles]").length===(kind?6:4)&&all("[data-tiles]").every(n=>n.children.length===(kind?4:3)),"section rows including custom presets");
   for(const field of ["bgColor","primaryColor","headerBgColor"]){
     paint({...colors(stock[2]),[field]:"#000001"});check(pressed()==="","K-06 mismatch "+field);
   }
   paint(colors(stock[5]));check(pressed()==="5"&&!q("[data-preset-action]"),"automatic match must not arm maintenance");
   if(!editing){
     show({kind,lang,step:1});
     check(!q("[data-work],[data-preset]"),"no preset drawer on the menu");
     for(let i=0;i<2;i++)act('[data-kind="'+i+'"]',"setMode",i+1);
     act('[data-kind="2"]',"pickExisting",true);
     draw(d);
     for(const i of [2,4])act('[data-preset="'+i+'"]',"applyStylePreset",stock[i].name);
     show({step:2,kind,lang});d.flow.revision=++serial;paint(colors(stock[2]));
     check(pressed()==="2","return from step 2");
     act('[data-preset="3"]',"applyStylePreset",stock[3].name);
     paint(colors(stock[3]));paint({...colors(stock[3]),headerBgColor:"#000001"});
     check(pressed()==="","stale selection after readback");
   }
   {
     if(!kind)for(let i=0;i<3;i++)act('[data-street-layout="'+i+'"]',"setStreetLayout",i);
     act('[data-preset="2"]',"applyStylePreset",stock[2].name);
     paint(colors(stock[2]));check(pressed()==="2","applied stock match");
     act('[data-preset="5"]',null);
     const op=n=>'[data-preset-action="'+n+'"]';
     act(op("apply"),"applyStylePreset",stock[5].name);paint(colors(stock[5]));
     click('[data-tab="style"]');paint({...colors(stock[5]),bgColor:"#1D4ED8"});click('[data-tab="presets"]');
     check(pressed()===""&&q(op("replace")),"retain management without stale highlight after style edit");
     for(const cmd of ["replace","remove"]){
       const r=q(op(cmd)).getBoundingClientRect();act(op(cmd),null);
       const t=q(op("cancel")).getBoundingClientRect();
       check(t.left<=r.left+1&&t.right>=r.right-1,"double click safety");act(op("cancel"),null);
       act(op(cmd),null);act(op("confirm"),cmd==="replace"?"overwriteStylePreset":"deleteStylePreset",stock[5].name);
     }
     check(!q("[data-preset-action]"),"maintenance dismissed");
   }
 }
 for(const editing of [false,true])for(const category of ["H","A"]){
   id="tie/"+category+"/"+editing;
   const d=show({kind:1,step:3,editing}),p=JSON.parse(d.values.availablePresetsJson)[1];
   d.values.availablePresetsJson=JSON.stringify(["H","A"].map(k=>({...p,name:k,category:k,layoutPreset:5})));
   d.flow.colors=colors(p);d.flow.presetCategory="P";
   Object.assign(d.sign,colors(p),{panelLayout:category+d.sign.panelLayout.slice(1)});draw(d);
   if(editing)click('[data-tab="presets"]');
   check(pressed()===String(category==="A"?1:0),"tied palette must favor matching layout");
 }
 for(const step of [2,3])for(const editing of [false,true])for(const mount of [1,2,3]){
   id=[step,editing,mount].join("/");
   show({kind:1,step,mount,editing});
   const selected=step===3;
   for(let i=0;i<4;i++)act('[data-mount="'+i+'"]',i?(selected?"setSelectedMount":"setPlacementMount"):(selected?"setSelectedBoardSize":"setPlacementSize"),i||3);
   for(const n of [0,1,2,4,5])act('[data-size="'+n+'"]',selected?"setSelectedBoardSize":"setPlacementSize",n);
   if(selected){
     check(all("[data-preview] [role=group] button").length===2,"two shapes");
     act("[data-preview] [role=group] button:last-child","setAppearance",1,+(mount!==2),true,+(mount===2));
     if(mount!==2)act("[data-border]","setAppearance",1,0,false,0);
   }else{
     check(q("[data-strip]")&&!q("[data-preset]"),"placement strip");
     show({kind:0,step,editing});
     act("[data-strip] [role=group] button:last-child","setAppearance",2,0,true,0);
   }
   show({kind:1,step,editing,size:3});check(all("[data-size]").length===5&&all("[data-size]").every(n=>n.disabled),"tall");
 }
 id="more";
 const d=show({kind:1,step:3,many:true}),items=JSON.parse(d.values.availablePresetsJson);
 items[20].bg="#003366";d.values.availablePresetsJson=JSON.stringify(items);Object.assign(d.sign,colors(items[20]));draw(d);
 check(pressed()==="20"&&q('[data-preset="20"]').getAttribute("aria-label")===items[20].name,"match below fold");
 check(!q("[data-next],[data-prev]")&&all("[data-preset]").length===40,"one continuous catalog");
 const search=q("[data-search]");flush(()=>search.focus());
 flush(()=>{Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,"value").set.call(search,"item 19");search.dispatchEvent(new Event("input",{bubbles:true}));});
 check(all("[data-preset]").length===1&&q("[data-preset]").getAttribute("aria-label")==="Item 19","search");
 flush(()=>search.dispatchEvent(new KeyboardEvent("keydown",{key:"Escape",bubbles:true,cancelable:true})));
 check(search.value===""&&q("[data-viewport]").scrollTop===0&&all("[data-preset]").length===40,"escape restores results at top");
 check(pressed()==="20","restore selection");
 for(const c of ["A","P","H",""]){click('[data-filter="'+c+'"]');check(all("[data-preset]").length===(c?4:40),"filter "+c);}
 return {checks,actions,failures};
}
const r=run("pick-fixes",test,{demo:String(demo),prepare:String(prepare)});
console.log(r);assert.deepEqual(r.failures,[]);
