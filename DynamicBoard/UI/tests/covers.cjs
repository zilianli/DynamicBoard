// cover-data.json was captured from the C# preset binding with an empty catalog
// directory and four in-memory additions (national, ordinary, PNG and legacy).
const assert=require("node:assert/strict"),{run,bundle}=require("./browser.cjs");
const demo=require("./demo.cjs"),catalog=require("./cover-data.json");
const sizes=[[1920,1080],[1920,1200],[2560,1600],[1440,1080],[1280,720],[3840,2160],[1620,1080],[1280,1024],
 [1350,1080],[1426,1080],[1439,1080],[1717,1080],[1727,1080],[1728,1080],[2560,1080]];
async function exercise(b,o){
 const frame=document.createElement("iframe");
 frame.style.cssText="position:absolute;top:0;left:0;border:none;width:"+o.size[0]+"px;height:"+o.size[1]+"px";
 document.body.appendChild(frame);
 const win=frame.contentWindow,d=win.document;
 d.open();d.write('<!DOCTYPE html><meta charset="utf-8"><style>'+b.css+'</style><body><div id="app"></div></body>');d.close();
 win.React=window.React;win.ReactDOM=window.ReactDOM;
 const {doc,state,render,load,ReactDOM,calls}=setup(win,b),Panel=load("DynamicBoardPanel").DynamicBoardPanel;
 const all=(s,n=doc)=>[...n.querySelectorAll(s)],q=(s,n=doc)=>n.querySelector(s),box=n=>n.getBoundingClientRect();
 const fixture=Function("return ("+o.demo+")")(),catalog=o.catalog,stock=catalog.slice(0,18);
 const u=Math.min(win.innerWidth/1920,win.innerHeight/1080),narrow=win.innerWidth/win.innerHeight<1.6,css=n=>win.getComputedStyle(n);
 const stats={scenes:0,checked:0,texts:0,worst:0,drift:0,errors:0,sample:[]};
 let serial=0,kind=1,editing=false,lang=1,context="",before,app,model;
 function check(ok,why){
   stats.checked++;if(!ok){stats.errors++;if(stats.sample.length<14)stats.sample.push([lang,kind,editing?"edit":"new",context,why].join("/"));}
 }
 const rgb=hex=>"rgb("+hex.slice(1).match(/../g).map(x=>parseInt(x,16)).join(", ")+")";
 function click(el,key,name){
   if(typeof el==="string")el=q(el);
   if(!el)throw Error(context+" missing click");
   calls.length=0;ReactDOM.flushSync(()=>el.click());
   if(key)check(calls.some(c=>c[0]===key&&c[1]===name),"missing "+key+" "+name);
 }
 function draw(p,shape){
   if(p){
     const colors={...p,bgColor:p.bg,headerBgColor:p.header,primaryColor:p.text};
     model.flow.colors=colors;model.flow.presetCategory=p.category;
     Object.assign(model.sign,colors,{panelLayout:p.category?p.category+":0,0,20,20":""});
   }
   if(shape!==undefined){app.streetShape=shape;model.sign.streetShape=shape;}
   // Stale placement bindings must never override the selected entity.
   Object.assign(state,model.values,{appearanceJson:JSON.stringify({...app,streetShape:(app.streetShape+1)%3}),
     selectedSignJson:JSON.stringify(model.sign),flowJson:JSON.stringify(model.flow)});
   render(Panel);
 }
 function start(k,edit,list,opts={}){
   kind=k;editing=edit;app={streetShape:0,showFrame:true,panelShape:0,standStyle:0};
   model=fixture({lang,kind,step:3,editing,full:true,serial:++serial,...opts});
   model.values.availablePresetsJson=JSON.stringify(list);
   draw(list[0],0);
   if(editing){
     check(!!q("[data-screen] [data-preview-row]")&&!q("[data-screen] [data-cover]"),"editor starts with live rows");
     click('[data-tab="presets"]');
   }
   before=null;
 }
 function measure(fields=true){
   for(const a of doc.getAnimations())a.finish();
   stats.scenes++;
   const pos=["[data-preview]","[data-screen]","[data-main]"].flatMap(s=>{const r=box(q(s));return [r.x,r.y,r.width,r.height];});
   if(before)pos.forEach((x,i)=>{const v=Math.abs(x-before[i]);stats.drift=Math.max(stats.drift,v);check(v<=1,"anchor movement "+v);});
   before=pos;
   const tiles=all("[data-preset]"),covers=all("[data-preset] [data-cover]"),wide=kind?4:(narrow?2:3);
   const view=box(q("[data-viewport]"));
   check(all("[data-tiles]").every(r=>r.children.length===wide),"columns");
   check(covers.length===tiles.length&&covers.length>0,"one cover per tile");
   if(!covers.length)return;
   const ref=box(covers[0]);
   for(const [i,el] of covers.entries()){
     const r=box(el),v=Math.max(Math.abs(ref.width-r.width),Math.abs(ref.height-r.height));
     stats.worst=Math.max(stats.worst,v);
     check(v<=1&&r.height>=46*u,"unequal/short "+i+" "+r.height+" drift "+v);
     const mid=r.top+r.height/2,shown=mid>view.top+1&&mid<view.bottom-1;
     if(shown||mid<view.top-1||mid>view.bottom+1)
       check(tiles[i].contains(doc.elementFromPoint(r.left+r.width/2,mid))===shown,"scroll hit "+i);
   }
   if(!fields)return;
   const roots=fields==="left"?all("[data-screen] [data-cover]"):all("[data-cover]");
   roots.push(...all("[data-screen] [data-arm-shape]"));
   for(const root of roots){
     const outer=box(root);
     const labels=[];
     for(const n of all("*",root)){
       const r=box(n);
       if(!r.width||!r.height)continue;
       check(r.left>=outer.left-1&&r.right<=outer.right+1&&r.top>=outer.top-1&&r.bottom<=outer.bottom+1,"outside "+root.dataset.cover+" "+n.className+" "+n.textContent);
       if(n.firstChild?.nodeType!==3)continue;
       stats.texts++;
       const range=doc.createRange();range.selectNodeContents(n);const t=range.getBoundingClientRect();
       check(parseFloat(css(n).fontSize)>=12*u-.02,"font "+n.textContent);
       check(t.left>=r.left-1&&t.right<=r.right+1&&t.top>=r.top-1&&t.bottom<=r.bottom+1&&n.scrollWidth<=n.clientWidth+1&&n.scrollHeight<=n.clientHeight+1,
         "clip "+n.textContent+" "+[r.width,r.height,t.width,t.height].map(x=>x.toFixed(1)).join("/"));
       for(const [b,txt] of labels)check(Math.min(b.right,t.right)-Math.max(b.left,t.left)<=1||Math.min(b.bottom,t.bottom)-Math.max(b.top,t.top)<=1,"overlap "+txt+" "+n.textContent);
       labels.push([t,n.textContent]);
     }
   }
 }
 function verify(p,el,big=false){
   if(!el){check(false,"missing "+p.name);return;}
   const country=p.layoutPreset>=5&&p.layoutPreset<=8;
   const mode=p.bgMode===1?"image":country?(big&&p.category==="A"?"H":p.category):"G";
   check(el.dataset.cover===mode,"mode "+p.name+" expected "+mode);
   if(mode==="image"){check(!el.children.length&&css(el).backgroundColor===rgb(p.bg),"solid image substitute");return;}
   const faces=all("[data-face]",el);
   check(faces.map(x=>x.dataset.face).join("")===(mode==="A"?"HP":mode),"panels "+p.name);
   if(big)check(el.textContent.length>8,"large labels");
   if(mode==="G"&&!big)check(!el.textContent&&!!q("[data-gray]",el),"generic has text");
   for(const face of faces){
     const h=q("[data-head]",face);
     check(css(face).backgroundColor===rgb(p.bg)&&h&&css(h).backgroundColor===rgb(p.header),"colors "+p.name);
     if(face.dataset.face==="H"){
       check(h.textContent.includes(["出发信息","Abfahrt","Départs","Partenze"][p.layoutPreset-5]),"fixed title "+p.name);
       const lanes=all("[data-lane]",face);
       check(lanes.length===3&&lanes.every((row,j)=>css(row).backgroundColor===rgb(p.alternateRows?(j%2?p.evenRowColor:p.oddRowColor):p.bg)),"platform colors "+p.name);
     }
     if(face.dataset.face==="P"&&p.layoutPreset===5&&mode==="P")check(h.textContent.includes("开往"),"destination heading");
     const note=q("[data-note]",face);
     if(face.dataset.face!=="P")check(!!note===p.enableScrollZone,"notice switch");
     if(note)check(css(note).backgroundColor===rgb(p.scrollBgColor),"notice paint");
     const paints=all("*",face).flatMap(n=>[n.style.backgroundColor,n.style.color,n.style.borderColor,n.style.borderBottomColor]);
     check(paints.includes(rgb(p.accentColor)),"accent "+p.name);
   }
 }
 check(win.innerWidth===o.size[0]&&win.innerHeight===o.size[1],"viewport");
 await doc.fonts.ready;
 for(lang=1;lang<=12;lang++){
   for(const edit of [false,true]){
     context="built-in";start(1,edit,stock);
     const seen=new Set();
     for(let i=0;i<18;i++){
       context="preset "+i;
       const btn=q('[data-preset="'+i+'"]'),p=stock[i];
       btn.scrollIntoView({block:"nearest"});
       const el=btn&&q("[data-cover]",btn);
       verify(p,el);
       if(el)seen.add(el.innerHTML);
       if(i===0){
         check(all("[data-tiles]").length===5&&!q("[data-next]"),"three country and two general rows");
         measure();
       }
       click(btn,"applyStylePreset",p.name);draw(p);
       verify(p,q("[data-screen] [data-cover]"),true);
       measure("left");
     }
     check(seen.size===18,"distinct "+seen.size);
     for(const filter of ["A","P","H",""]){
       context="filter "+filter;click('[data-filter="'+filter+'"]');measure(false);
       check(all("[data-preset]").length===(filter?4:18),"filtered count");
     }
     context="board scrolling";start(1,edit,catalog);
     check(all("[data-preset]").length===22,"full catalog");
     const view=q("[data-viewport]");
     view.scrollTop=0;measure(false);view.scrollTop=view.scrollHeight;measure();
     check(box(all("[data-preset]").at(-1)).bottom<=box(view).bottom+1,"last board visible");
     view.scrollTop=0;measure(false);
     for(const extra of [false,true]){
       context="arms "+extra;
       const list=extra?[...stock.slice(0,6),...catalog.slice(19),{...stock[0],name:"Tenth",isBuiltIn:false}]:stock.slice(0,6);
       start(0,edit,list);
       const cols=narrow?2:3,rows=6/cols+(extra?2:0);
       for(const shape of [0,1,2]){
         click(all("[data-preview] [role=group] button")[shape],"setAppearance",shape);draw(null,shape);
         const preview=all("[data-screen] [data-arm-shape]");
         check(preview.length>0&&preview.every(n=>n.dataset.armShape===String(shape)&&!!q("[data-tip]",n)===(shape===1)),"left shape "+shape);
         let pos=0;
         measure();const buttons=all("[data-preset]");
         check(all("[data-tiles]").length===rows&&buttons.length===list.length,"street sections");
         for(const btn of buttons){
             btn.scrollIntoView({block:"nearest"});
             const p=list[pos++],cover=q("[data-cover]",btn);
             const arms=all("[data-arm-shape]",btn);
             check(!!cover&&!cover.textContent&&arms.length===3,"street count "+p.name);
             for(const [i,arm] of arms.entries()){
               const body=q("[data-arm-body]",arm),tip=q("[data-tip]",arm);
               check(arm.dataset.armShape===String(shape)&&!!tip===(shape===1)&&arm.dataset.layout===String(p.streetLayout),"arm shape/layout "+p.name);
               check(body&&css(body).backgroundColor===rgb(p.bg)&&css(body).borderTopColor===rgb(p.frameColor),"arm colors");
               if(tip)check((i%2?box(tip).right<=box(body).left+1:box(tip).left>=box(body).right-1)&&css(tip.firstChild).transform!=="none","tip");
             }
             if(lang===1){
               if(!p.isBuiltIn){click(btn);click("[data-preset-action=apply]","applyStylePreset",p.name);}
               else click(btn,"applyStylePreset",p.name);
               check(!calls.some(c=>c[0]==="setAppearance"),"shape changed");
               draw(p,shape);measure("left");
               check(all("[data-screen] [data-arm-shape]").every(n=>+n.dataset.armShape===shape&&+n.dataset.layout===p.streetLayout),"left layout after color change");
             }
         }
         check(pos===list.length,"all rows "+pos);
         measure(false);
       }
     }
   }
   context="custom";start(1,false,catalog.slice(18));
   measure();
   for(const [i,p] of catalog.slice(18).entries()){
     verify(p,q('[data-preset="'+i+'"] [data-cover]'));
     draw(p);verify(p,q("[data-screen] [data-cover]"),true);measure("left");
   }
   if(lang===1||lang===3||lang===4){
     for(const [size,mount,slim,frame] of [[0,1,0,true],[1,3,0,false],[2,2,1,true],[3,2,0,true],[4,1,0,true],[5,2,0,true]]){
       context="size "+size;start(1,lang===3,stock,{size,mount});
       Object.assign(app,{showFrame:frame,standStyle:slim,panelShape:1});
       Object.assign(model.sign,app);
       for(const p of [stock[7],stock[9],stock[12],stock[16],stock[17]]){
         draw(p);measure("left");
         const rim=q("[data-board-size]");
         check(!!rim&&+rim.dataset.boardSize===size,"size");
         if(rim){
           check(Math.abs(parseFloat(css(rim).borderLeftWidth)-(mount===2?(slim?2:6):frame?4:0)*u)<=1,"rim width");
           check(Math.abs(parseFloat(css(rim).borderRadius)-(mount===2?0:12*u))<.1,"radius");
           check(css(rim).borderLeftColor===rgb(p.frameColor),"frame color");
         }
         verify(p,q("[data-screen] [data-cover]"),true);
       }
     }
   }
 }
 return stats;
}
module.exports={exercise,sizes};
if(require.main===module){
 const b=bundle();
 for(const size of process.argv[2]?[sizes[Number(process.argv[2])]]:sizes){
   const r=run("covers-"+size.join("-"),exercise,{demo:String(demo),size,catalog},false,size,b);
   console.log(size,r);assert.equal(r.errors,0);
 }
}
