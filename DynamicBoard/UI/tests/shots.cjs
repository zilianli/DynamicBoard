// Capture the live TSX with the offline binding transport and the Gameface CSS filter.
const {run,shots,bundle}=require("./browser.cjs"),demo=require("./demo.cjs"),prepare=require("./steps3-fixture.cjs");
const fs=require("node:fs"),path=require("node:path"),assert=require("node:assert/strict");
async function frame(b,o){
 // Chrome's dump-dom and screenshot modes give different inner heights.
 // Mount in the same sized viewport for both the geometry assertion and the PNG.
 const frame=document.createElement("iframe");
 frame.style.cssText="position:absolute;left:0;top:0;border:none;width:"+o.size[0]+"px;height:"+o.size[1]+"px";
 document.body.appendChild(frame);
 const win=frame.contentWindow,d=win.document;
 d.open();d.write('<!DOCTYPE html><meta charset="utf-8"><style>'+b.css+'</style><body><div id="app"></div></body>');d.close();
 win.React=window.React;win.ReactDOM=window.ReactDOM;
 const {state,render,load,ReactDOM,doc}=setup(win,b);
 const make=Function("return ("+o.demo+")")(),prepare=Function("return ("+o.prepare+")")();
 const data=prepare(make(o),o);
 const stock=o.catalog.slice(0,18),p=stock[o.pick??2],streetShape=o.shape??1;
 const catalog=o.scroll?o.catalog.map((p,i)=>p.isBuiltIn?p:{...p,
   name:({1:"我的模板",3:"My template",4:"Meine Vorlage"}[o.lang])+" "+(i-17)}):stock;
 data.values.availablePresetsJson=JSON.stringify(catalog);
 data.values.appearanceJson=JSON.stringify({streetShape,showFrame:true,panelShape:0,standStyle:0});
 data.flow.colors={...p,bgColor:p.bg,primaryColor:p.text,headerBgColor:p.header};
 data.flow.presetCategory=p.category;
 data.values.flowJson=JSON.stringify(data.flow);
 data.values.draftValues=JSON.stringify([0,o.kind?1.5:.25,-.05,o.kind?15:-5,1,1,1,o.kind?1.5:.25]);
 if(data.flow.placed){
   Object.assign(data.sign,data.flow.colors,{streetShape,panelLayout:p.category?p.category+data.sign.panelLayout.slice(1):"",ads:["Central.png","","Metro.png"],pageSpeed:0});
   data.values.selectedSignJson=JSON.stringify(data.sign);
 }
 Object.assign(state,data.values);
 render(load("DynamicBoardPanel").DynamicBoardPanel);
 const q=s=>doc.querySelector(s),flush=ReactDOM.flushSync;
 await new Promise(resolve=>setTimeout(resolve,60));
 flush(()=>win.dispatchEvent(new Event("resize")));
 if(o.tab)flush(()=>q('[data-tab="'+o.tab+'"]').click());
 await doc.fonts.ready;
 await new Promise(resolve=>setTimeout(resolve,180));
 for(const animation of doc.getAnimations())animation.finish();
 const work=q("[data-work]"),main=q("[data-main]");
 const u=Math.min(win.innerWidth/1920,win.innerHeight/1080),small=o.step<3;
 if(win.innerWidth!==o.size[0]||win.innerHeight!==o.size[1])throw Error("resolution "+o.id);
 if(!!work===small||!!q("[data-menu]")!==(o.step===1)||work&&Math.abs(work.getBoundingClientRect().height-u*(o.step===4?196:win.innerWidth/win.innerHeight<1.6?640:390))>1)throw Error("window height "+o.id);
 if(small&&(!main?.disabled||!!q("[data-strip]")!==(o.step===2&&!o.existing)))throw Error("menu "+o.id);
 if(!main||o.tab&&q("[data-page]").dataset.page!==o.tab||!q('[data-step="'+o.step+'"][aria-pressed="true"]'))throw Error("wrong page "+o.id);
 if(o.pick!==undefined){
   const index=o.pick;
   if(!q('[data-preset="'+index+'"][aria-pressed="true"] [data-cover]'))throw Error("inactive "+o.id);
   if(!o.kind&&([...doc.querySelectorAll("[data-arm-shape]")].some(n=>+n.dataset.armShape!==streetShape)))throw Error("wrong shape "+o.id);
   if(o.kind&&o.step===3&&q("[data-screen] [data-cover]")?.dataset.cover!==(p.category==="P"?"P":p.category?"H":"G"))throw Error("wrong preview "+o.id);
 }
 let position;
 if(o.scroll){
   const view=q("[data-viewport]"),last=Array.from(doc.querySelectorAll("[data-preset]")).at(-1);
   const distance=view.scrollHeight-view.clientHeight;
   if(distance<1||view.scrollWidth>view.clientWidth+1)throw Error("wrong scroll range "+o.id);
   const ratio={top:0,mid:.5,bottom:1,tab:1}[o.scroll];
   view.scrollTop=distance*ratio;
   if(o.scroll==="tab")flush(()=>last.click());
   const rect=view.getBoundingClientRect();
   if(Math.abs(view.scrollTop-distance*ratio)>1||ratio===1&&last.getBoundingClientRect().bottom>rect.bottom+1)
     throw Error("unreachable "+o.id);
   if(o.scroll==="tab"&&!q("[data-preset-action=apply]"))throw Error("missing actions");
   position={id:o.scroll,offset:view.scrollTop,max:distance,entries:doc.querySelectorAll("[data-preset]").length};
 }
 const faces=Array.from(doc.querySelectorAll("[data-preset] [data-cover]"),el=>{
   const r=el.getBoundingClientRect();
   return [r.left,r.top,r.width,r.height];
 });
 return {name:o.id,main:main.textContent,disabled:main.disabled,step:o.step,buttons:doc.querySelectorAll("button").length,faces,position};
}
const b=bundle(),list=[],locale=process.argv[2]||"zh",lang={zh:1,en:3,de:4,narrow:1,wide:1,compact:1}[locale];
assert(lang,"Expected zh, en, de, narrow, wide or compact");
const covers=process.argv[3]==="covers";
const size=locale==="wide"?[1620,1080]:locale==="compact"?[1280,1024]:locale==="narrow"?[1440,1080]:[1920,1080];
function add(id,options){
  list.push({id:id+"-"+locale,catalog:require("./cover-data.json"),demo:String(demo),prepare:String(prepare),kind:1,step:3,lang,full:true,sample:true,size,...options});
}
const scrolling=process.argv[3]==="scroll";
if(scrolling){
 for(const kind of [1,0]){
   const id=kind?"scroll-board-":"scroll-street-",pick=kind?6:3;
   for(const scroll of ["top","mid","bottom"])add(id+scroll,{kind,pick,scroll});
   if(locale==="zh")add(id+"tab",{kind,pick,scroll:"tab",step:3,editing:true,tab:"presets"});
 }
}else if(covers){
 for(const [shape,pick] of [4,3,5].entries())add("arm"+shape,{kind:0,shape,pick});
 for(const pick of [7,12,10,16,6,8,9,11,13,14,15,17,0,1,2,3,4,5])add("board"+pick,{pick});
 add("placed-street",{kind:0,step:3,editing:true,tab:"presets",pick:3,shape:1});
 add("placed-board",{step:3,editing:true,tab:"presets",pick:8});
}else{
add("menu",{step:1,kind:0,menu:true});
add("street",{kind:0});
add("board",{});
add("edit",{step:2,kind:0,existing:true});
add("placed",{step:2});
add("position",{step:4});
for(const tab of ["stops","layout","playback","style","files","presets"])add(tab,{step:3,editing:true,tab});
}
const hashes=new Set();
for(const o of list){

 const row=run(o.id,frame,o,false,size,b);
 assert.equal(row.step,o.step);
 run(o.id,frame,o,true,size,b);
 const png=fs.readFileSync(path.join(shots,o.id+".png"));
 assert.deepEqual([png.readUInt32BE(16),png.readUInt32BE(20)],size);
 const hash=require("node:crypto").createHash("sha256").update(png).digest("hex");
 assert(!hashes.has(hash),o.id+" duplicate");hashes.add(hash);
 console.log(o.id,size.join("x"),row.buttons,row.main,hash);
}
assert.equal(hashes.size,scrolling?(locale==="zh"?8:6):covers?23:12);
