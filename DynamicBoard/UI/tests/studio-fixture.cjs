// The page body receives its editor from the real four-step shell. Supply a
// local binding transport so all geometry and event checks share the live UI.
function mount(b,o){
  const fr=document.createElement("iframe");
  fr.style.cssText="position:absolute;top:0;left:0;border:0;width:"+o.size[0]+"px;height:"+o.size[1]+"px";
  document.body.appendChild(fr);
  const win=fr.contentWindow,d=win.document;
  d.open();d.write('<!doctype html><meta charset="utf-8"><style>'+b.css+'</style><div id="app"></div>');d.close();
  win.React=window.React;win.ReactDOM=window.ReactDOM;
  const {React,ReactDOM,load,state,calls,render}=setup(win,b),h=React.createElement,flush=ReactDOM.flushSync;
  const {Studio,AreaPreview}=load("Studio"),s=load("steps.module.scss"),p=load("window.module.scss"),m=load("bindings");
  const make=Function("return ("+o.demo+")")();
  const r={views:0,hits:0,edges:0,max:0,centers:0,maxCenter:0,checks:0,errors:[]};
  const q=s=>d.querySelector(s),all=s=>[...d.querySelectorAll(s)],rect=n=>n.getBoundingClientRect();
  let key,id=0,editor;
  const narrow=win.innerWidth<win.innerHeight*1.6,compact=win.innerWidth<win.innerHeight*(4/3),u=Math.min(win.innerWidth/1920,win.innerHeight/1080);
  const check=(ok,msg)=>{r.checks++;if(!ok)r.errors.push(key+" "+msg)};
  const click=n=>{if(!n)throw Error("missing node "+key);flush(()=>n.click());};
  const btn=sel=>{const n=q(sel);if(!n||n.disabled)throw Error("unavailable "+sel+" "+key);click(n);};
  function start(lang,kind,page,overrides={},custom={}) {
    const {flow,sign,values}=make({kind,step:3,editing:true,lang,serial:++id});
    key=[lang,kind,page,id].join("/");
    Object.assign(sign,{textScale:100,alternateRows:true,clockOptions:4+(32<<3)+(2<<9)+(80<<11)+(61<<18),ads:["Central.png","","Metro.png"]},overrides);
    Object.assign(state,values,custom);
    m.setLanguage(lang);
    const writes=[];
    function Page(){
      const [tab,selectTab]=React.useState(page);
      const [area,setArea]=React.useState(1),[color,setColor]=React.useState(null),[colorPart,setColorPart]=React.useState(0);
      const [draft,layout]=React.useState(sign.panelLayout),[ads,pictures]=React.useState(sign.ads);
      editor={flow,current:sign,stopPage:tab,setStopPage:selectTab,street:!kind,images:[],flush:f=>f(),area,setArea,color,setColor,colorPart,setColorPart,
        layout:{draft,ads,setDraft:v=>{writes.push(v);layout(v);},setAds:v=>{writes.push(v);pictures(v);}}};
      return h("div",{className:s.root,"data-small-height":String(u<1),"data-narrow":String(narrow),"data-compact":String(compact)},
        h("div",{className:s.work,style:{height:(narrow?576:326)+"rem",margin:"0 12rem",border:0,padding:0}},
          h("div",{className:p.preview},h("div",{className:p.screen},tab==="layout"?h(AreaPreview,{editor}):null)),
          h("div",{"data-studio-body":"",style:{display:"flex",flexDirection:"column",minWidth:0,flex:"1 1 0%"}},h(Studio,{editor,narrow}))));
    }
    render(Page);
    calls.length=0;
    return writes;
  }
  return {d,win,load,flush,calls,r,q,all,rect,u,check,btn,start,get editor(){return editor}};
}
module.exports=inspect=>`async (bundle,options)=>{const mount=${mount};return (${inspect})(mount(bundle,options),options);}`;
