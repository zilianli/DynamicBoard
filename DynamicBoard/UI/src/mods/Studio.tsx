import React,{useState,useRef,useEffect} from "react";
import {useValue} from "cs2/api";
import {Tooltip} from "cs2/ui";
import {dbActions as db,tr,trf,availableBgsJson$,availableFontsJson$,LANGUAGE_NAMES,fontLabel} from "bindings";
import {colorParts} from "./Palette";
import {adjust,collisions,decode,encode,layouts,panelError} from "./BoardModules";
import type {BoardEditor} from "./useBoardEditor";
import s from "./steps.module.scss";
import p from "./studio.module.scss";

type Props={editor:BoardEditor;narrow:boolean};
type Cell=React.ReactElement;
function line(label:string|null,children:Cell[],key?:string){
  const count=children.reduce((sum,n)=>sum+Number(n.props["data-span"]||1),0);
  return <div className={s.row} data-line={label===null?"full":""} key={key}>
    {label!==null && <span>{label}</span>}
    {children}
    {Array.from({length:4-count},(_,i)=><span key={"empty"+i}/>)}
  </div>;
}

// Work in whole cells. The narrow layout has two wider groups per row.
// Use a larger step for longer localized captions without measuring the DOM.
function spanFor(label:string,narrow:boolean){
  const units=Array.from(label).reduce((n,c)=>n+(
    /[\u2e80-\uffff]/.test(c) ? 1 : /[MW@%]/.test(c) ? .88 : /[ iljrtf.]/.test(c) ? .35 : .61
  ),0);
  return units<=(narrow?5.15:3.36)?1:2;
}
function options(id:string,title:string|null,labels:string[],selected:number,send:(i:number)=>void,narrow:boolean,minimum=1,attrs?:(n:number)=>React.ButtonHTMLAttributes<HTMLButtonElement> & {"data-area"?:number;"data-target-color"?:number}){
  const lines:Cell[]=[];
  let cells:Cell[]=[],used=0;
  const flush=()=>{
    if(cells.length)lines.push(line(lines.length&&title!==null?"":title,cells,id+"-"+lines.length));
    used=0;cells=[];
  };
  labels.forEach((name,i)=>{
    const span=Math.max(minimum,spanFor(name,narrow));
    if(used+span>4)flush();
    cells.push(<button key={i} {...attrs?.(i)} data-choice={id+"-"+i} data-span={span} aria-pressed={i===selected} onClick={()=>send(i)}>{name}</button>);
    used+=span;
  });
  flush();
  return lines;
}
function numberCell(id:string,n:number,min:number,max:number,step:number,apply:(v:number)=>void,caption:string,span=4){
  const control=(d:number)=><button data-adjust={id+":"+d} data-alpha={id==="alpha"?d:undefined}
    data-pin={id==="pin"?d:undefined} data-nudge={id.startsWith("box")?id.slice(3)+":"+d:undefined}
    aria-label={caption+(d<0?" −":" +")} disabled={d<0?n<=min:n>=max}
    onClick={()=>apply(Math.min(max,Math.max(min,n+d*step)))}>{d<0?"−":"+"}</button>;
  return <div className={p.number} data-span={span} key={id}>
    {control(-1)}
    <div className={p.value}><span>{caption}</span></div>
    {control(1)}
  </div>;
}

const panelWarning=(error:ReturnType<typeof panelError>)=>{
  switch(error){
    case "overlap":return tr("调整重叠的分区","Fix overlapping areas");
    case "lines":return tr("线路区至少 11 × 10","Lines need 11 × 10");
    case "size":return tr("分区至少 4 × 2","Minimum area 4 × 2");
    case "bounds":return tr("分区超出牌面","Area outside the sign");
    case "invalid":return tr("分区格式无效","Invalid area format");
    default:return "";
  }
};


function panelState(e:BoardEditor,moving?:string|null){
  const raw=moving ?? (e.layout.draft || layouts[e.current!.size===0?0:1]);
  const error=panelError(raw);
  const boxes=error==="invalid"?[[],[],[],[]]:decode(raw);
  const patch=(i:number,box:number[])=>encode(raw[0],boxes.map((b,j)=>j===i?box:b));
  const change=(next:string)=>{if(next!==e.layout.draft)e.layout.setDraft(next);};
  return {raw,error,boxes,bad:collisions(boxes),patch,change} as const;
}

export function AreaPreview({editor:e,drag}:{editor:BoardEditor;drag?:React.MutableRefObject<null|(()=>void)>}){
  const sign=e.current!,layout=e.layout,id=e.area,select=e.setArea;
  const [moving,showDrag]=useState<string|null>(null);
  const grid=useRef<HTMLDivElement>(null);
  const abort=useRef<null|(()=>void)>(null);
  const {raw,boxes,bad,patch,change}=panelState(e,moving);
  const left=areaLabels();
  useEffect(()=>()=>abort.current?.(),[sign.entityIndex,sign.entityVersion,e.flow.revision,layout.draft]);

  // Keep transient pointer motion local. Only a changed mouse-up reaches the editor.
  function start(ev:React.MouseEvent,i:number,resize:boolean){
    if(ev.button!==0 || !grid.current || abort.current)return;
    const rect=grid.current.getBoundingClientRect();
    if(!rect.width || !rect.height)return;
    ev.stopPropagation();ev.preventDefault();
    select(i);
    const startX=ev.clientX,startY=ev.clientY;
    const owner=grid.current;
    const first=resize?2:0;
    db.setEditorBlocked(true);
    function at(m:MouseEvent){
      const x=Math.round((m.clientX-startX)*20/rect.width),y=Math.round((m.clientY-startY)*20/rect.height);
      return patch(i,adjust(adjust(boxes[i],i,first,x),i,first+1,y));
    }
    function stop(next:string){
      if(!abort.current)return;
      abort.current=null;
      if(drag?.current===cancel)drag.current=null;
      window.removeEventListener("mousemove",move,true);
      window.removeEventListener("mouseup",up,true);
      window.removeEventListener("mousedown",right,true);
      window.removeEventListener("keydown",key,true);
      window.removeEventListener("blur",cancel);
      owner.removeEventListener("mouseleave",cancel);
      showDrag(null);
      db.setEditorBlocked(!!panelError(next) || e.color?.valid===false || !!e.pending);
      if(next!==raw)change(next);
    }
    function move(m:MouseEvent){showDrag(at(m));}
    function up(m:MouseEvent){if(m.button===0)stop(at(m));}
    function cancel(){stop(raw);}
    function consume(m:Event){m.preventDefault();m.stopImmediatePropagation();cancel();}
    function right(m:MouseEvent){if(m.button===2)consume(m);}
    function key(k:KeyboardEvent){if(!drag && (k.key==="Escape" || k.keyCode===27))consume(k);}
    abort.current=cancel;
    if(drag)drag.current=cancel;
    window.addEventListener("mousemove",move,true);
    window.addEventListener("mouseup",up,true);
    window.addEventListener("mousedown",right,true);
    window.addEventListener("keydown",key,true);
    window.addEventListener("blur",cancel);
    owner.addEventListener("mouseleave",cancel);
  }

  return <div className={p.canvas}>
    <div ref={grid} data-board-grid="20" className={sign.size===3?p.vertical:p.horizontal}>
      {boxes.map(([x,y,w,h],i)=>x===undefined?null:
        <div key={i} data-box={i} className={p.box} title={left[i]}
          data-active={i===id} data-clash={bad[i]}
          style={{top:y*5+"%",left:x*5+"%",width:w*5+"%",height:h*5+"%",zIndex:i===id?3:1}}
          onMouseDown={m=>start(m,i,false)}>
          {h>=2 && (sign.size!==3 || w>=16 ? <span>{left[i]}</span> :
            <Tooltip tooltip={left[i]}><span>{i+1}</span></Tooltip>)}
          {id===i && <div data-resize="true" className={p.handle} onMouseDown={m=>start(m,i,true)}/>}
        </div>)}
    </div>
  </div>;
}
function areaLabels(){return [tr("站名","Station"),tr("线路","Lines"),tr("公告","Notice"),tr("广告","Ad")];}
function Areas({editor:e,narrow}:Props){
  const {draft,ads,setAds}=e.layout;
  const [chooser,open]=useState(false),[slot,choose]=useState(0);
  const files=readFiles(useValue(availableBgsJson$));
  const {error,boxes,bad,patch,change}=panelState(e);
  const id=e.area,selected=boxes[id],kind=draft[0]||"H";
  const coords=[tr("横","X"),tr("纵","Y"),tr("宽","W"),tr("高","H")];
  const adVariants=[2,3,kind==="P"?0:1].map(i=>kind+layouts[i].slice(1));
  const labels=areaLabels();
  function nudge(k:number){
    const n=selected[k],a=adjust(selected,id,k,-20)[k],b=adjust(selected,id,k,20)[k];
    return numberCell("box"+k,n,a,b,1,x=>change(patch(id,adjust(selected,id,k,x-n))),coords[k]+" "+n,2);
  }
  function setImage(file:string){
    setAds(ads.map((a,i)=>slot===i?file:a));
    if(file)open(false);
  }
  useEffect(()=>{if(id!==3)open(false);},[id]);
  if(chooser && id===3)return <>
    <div className={s.groupTitle}>{tr("广告图片","Advert artwork")}</div>
    {line(null,[0,1,2].map(i=>
      <Tooltip key={i} tooltip={ads[i]||tr("空","Empty")}>
        <button data-slot={i} aria-pressed={i===slot} onClick={()=>choose(i)}>{String(i+1)}</button>
      </Tooltip>)
      .concat(<button key="close" data-close-ads="" onClick={()=>open(false)}>{tr("返回","Back")}</button>))}
    {line(null,[<button key="clear" data-span="2" data-clear-ad="" disabled={!ads[slot]} onClick={()=>setImage("")}>{tr("清除此位","Clear slot")}</button>,
      <button key="refresh" data-span="2" onClick={db.refreshAssets}>{tr("刷新资源","Refresh")}</button>])}
    <Files id="ad" files={files} active={ads[slot]} select={setImage} limit={4}/>
  </>;
  const templates=options("template",tr("模板","Type"),[tr("自动","Auto"),tr("单班","Platform"),tr("多行","Concourse"),tr("原版","Classic")],
      draft?"APH".indexOf(kind):3,i=>{
        const base=draft || layouts[i===1?0:1];
        change(i===3?"":"APH"[i]+base.slice(1));e.setArea(1);
      },narrow);
  const adsPosition=options("ad",tr("广告","Ad"),[tr("右侧","Right"),tr("底部","Below"),tr("无","Off")],
      adVariants.indexOf(draft),i=>{change(adVariants[i]);e.setArea(i===2?1:3);},narrow);
  const regions=options("region",tr("选分区","Area"),labels,id,e.setArea,narrow,
      1,i=>({"data-area":i,className:bad[i]?s.error:undefined}));
  const capacity=e.current!.previewSlots;
  const note=tr("每格 5%","5% per cell")+(capacity?" · "+trf("最多显示 {0} 行","Up to {0} rows",capacity):"");
  const short=templates.length+adsPosition.length+regions.length+(selected.length?2:0)+(id!==1?1:0)>=8;
  const dragHint=tr("可在左边预览里直接拖","· Drag or adjust in 5% steps").replace(/^·\s*/,"");
  return <>
    <div className={s.groupTitle}>
      <span>{tr("分区","Areas")}</span>
      {error?<span data-panel-error="" className={s.error}>{panelWarning(error)}</span>:
        short?<Tooltip tooltip={dragHint}><span className={s.muted}>{note}</span></Tooltip>:
        <span className={s.muted}>{dragHint}</span>}
    </div>
    {templates}{adsPosition}{regions}
    {selected.length>0 && <>
      {line(tr("位置","Anchor"),[nudge(0),nudge(1)])}
      {line(tr("大小","Size"),[nudge(2),nudge(3)])}
    </>}
    {id!==1 && line(tr("此分区","Area"),[
      <button key="toggle" data-span="2" data-toggle-area="" onClick={()=>change(patch(id,selected.length?[]:id===3?[14,4,6,14]:id===2?[0,18,20,2]:[0,0,20,4]))}>
        {selected.length?tr("隐藏","Hide"):tr("添加","Add")}</button>,
      ...(id===3?[<button key="choose" data-span="2" data-choose-png="" disabled={!!error||!selected.length} onClick={()=>open(true)}>{tr("选择图片","Select PNG")}</button>]:[])
    ])}
    {!short && <span className={s.muted} data-capacity="">{note}</span>}
  </>;
}

function Lines({editor:e,narrow}:Props){
  const sign=e.current!,layout=sign.layoutPreset;
  const fixed=sign.fixedRowCount||0;
  const pin=numberCell("pin",fixed,0,Math.min(4,sign.maxFixedRows??4),1,db.setFixedRowCount,fixed?String(fixed):tr("不固定","Unpinned"));
  return <>
    <div className={s.groupTitle}>
      <span>{tr("线路显示","Lines")}</span>
      <span className={s.muted}>{trf("置顶 {0} 行 · 共 {1} 页","{0} pinned · {1} pages",sign.effectiveFixedRows||0,sign.linePages||1)}</span>
    </div>
    {options("layout",tr("排法","Layout"),[tr("简洁","Simple"),tr("动态站序","Live stops")],layout>=5?-1:layout===4?1:0,i=>db.setLayoutPreset(i?4:0),narrow,2)}
    {options("nation",tr("国家","Nation"),[tr("中国","China"),tr("德国","Germany"),tr("法国","France"),tr("意大利","Italy")],layout-5,n=>db.setLayoutPreset(n+5),narrow)}
    {line(tr("置顶","Pin"),[pin])}
    {options("paging",tr("分页","Page"),[tr("开","On"),tr("关","Off")],sign.enableScrollZone?0:1,n=>db.setEnableScrollZone(n===0),narrow,2)}
    {options("overflow",tr("超宽时","Width"),[tr("原版","Default"),tr("滚动","Loop"),tr("省略","Ellipsis")],sign.overflowMode||0,db.setOverflowMode,narrow)}
    {options("stripe",tr("行底色","Rows"),[tr("沿用模板","Template"),tr("交替","Alternate")],Number(!!sign.alternateRows),i=>db.setAlternateRows(!!i),narrow,2)}
  </>;
}
function Clock({editor:e,narrow}:Props){
  const raw=e.current!.clockOptions||0;
  const mode=raw&7,size=raw?(raw>>3)&63:32,align=raw?(raw>>9)&3:2;
  const x=raw?(raw>>11)&127:100,y=(raw>>18)&127;
  const set=(m=mode,z=size,a=align,h=x,v=y)=>db.setClock(m?m|(z<<3)|(a<<9)|(h<<11)|(v<<18):0);
  return <>
    <div className={s.groupTitle}>{tr("车站时钟 · 游戏时间","Station clock · Game time")}</div>
    {options("clock",tr("内容","Mode"),[tr("关闭","Off"),tr("自动","Auto"),tr("时间","Time"),tr("年月","Date"),tr("时间和年月","Both")],mode,n=>set(n),narrow)}
    {!!mode && <>
      {options("clock-align",tr("对齐","Align"),[tr("居左","Left"),tr("居中","Center"),tr("居右","Right")],align,n=>set(mode,size,n),narrow)}
      {options("anchor",tr("位置","Anchor"),[tr("顶栏右侧","Header"),tr("自由定位","Custom")],y?1:0,n=>set(mode,size,align,x,n?1:0),narrow,2)}
      {line(tr("字号","Size"),[numberCell("clock",size,12,60,2,n=>set(mode,n),String(size))])}
      {!!y && line("",[
        numberCell("clock-x",x,0,100,5,n=>set(mode,size,align,n),"X "+x+"%",2),
        numberCell("clock-y",y-1,0,100,5,n=>set(mode,size,align,x,n+1),"Y "+(y-1)+"%",2)])}
    </>}
  </>;
}
function Colors({editor:e,narrow}:Props){
  const sign=e.current!;
  // A clock toggle shifts the row indices. Store unfinished odd/even edits
  // separately, so reopening this tab never redirects them to another part.
  const pending=e.color?.part;
  const {parts,rowStart,striped}=colorParts({
    ...sign,clockOptions:pending===9?sign.clockOptions||1:sign.clockOptions,
    alternateRows:pending!==undefined&&pending<0?true:sign.alternateRows
  });
  const chosen=e.colorPart,select=e.setColorPart;
  const focus=useRef<{i:number;before:string;sent?:string}|null>(null);
  const [typing,setTyping]=useState<{part:number;text:string}|null>(null);
  useEffect(()=>()=>{if(focus.current)db.setTextInputFocused(false);},[]);
  const active=pending===undefined ? chosen : pending<0 ? rowStart-1-pending : pending;
  const i=parts[active]?active:0;
  const [title,,,swatches]=parts[i];
  const locked=(j:number)=>!!e.color && i!==j;
  const current=(j:number)=>parts[j][1] || "#000000";
  function apply(j:number,text:string){
    const value="#"+text.trim().replace(/^#/,"").toUpperCase();
    if(!/^#[0-9A-F]{6}$/.test(value)){
      e.setColor({part:j>=rowStart?rowStart-1-j:j,text,valid:false,apply:()=>{}});
      return;
    }
    const active=focus.current;
    if(value!==(active?.sent ?? current(j).toUpperCase())){
      parts[j][2](value);
      if(active && active.i===j)active.sent=value;
    }
    e.setColor(null);
  }

  const typed=typing?.part===i?typing.text:e.color?.text??current(i);
  const error=tr("请输入六位色值，例如 #147D89","Enter six hex digits, e.g. #147D89");
  const field=<input key="hex" data-span="2" data-color={i} aria-label={title} aria-invalid={!!e.color}
    value={typed} onChange={ev=>{
      if(focus.current?.i===i)setTyping({part:i,text:ev.target.value});
      apply(i,ev.target.value);
    }}
    onFocus={()=>{select(i);focus.current={i,before:current(i)};db.setTextInputFocused(true);}}
    onBlur={()=>{focus.current=null;setTyping(null);db.setTextInputFocused(false);}}
    onKeyDown={ev=>{
      if(ev.key==="Escape" || ev.keyCode===27){
        ev.stopPropagation();ev.preventDefault();
        if(focus.current?.sent)parts[i][2](focus.current.before);
        e.setColor(null);ev.currentTarget.blur();
      }else if(ev.key==="Enter" && !e.color)ev.currentTarget.blur();
    }}/>;
  return <>
    <div className={s.groupTitle}><span>{tr("配色","Colors")}</span><span className={s.muted}>{title}</span></div>
    {options("part",tr("改哪里","Part"),parts.map(part=>part[0]),i,select,narrow,1,j=>({"data-target-color":j,disabled:locked(j)}))}
    {line(tr("颜色","Color"),[<div key="palette" data-span="4" className={p.swatches}>
      {swatches.map(value=><button key={value} aria-label={value} onClick={()=>apply(i,value)}
        aria-pressed={value===current(i).toUpperCase()}><div style={{backgroundColor:value}}/></button>)}
    </div>])}
    {line("HEX",[field,e.color?
      <span key="error" data-span="2" data-hex-error="" className={s.error}>
        <Tooltip tooltip={error}><span>#RRGGBB</span></Tooltip>
      </span>:striped?
      <button data-span="2" key="reset" data-reset-rows="" disabled={!!e.color} onClick={db.resetRowColors}>{tr("恢复行色","Reset rows")}</button>:
      <button data-span="2" key="apply" disabled={!!e.color} onClick={()=>apply(i,typed)}>{tr("应用","Apply")}</button>])}
  </>;
}
function Patterns({editor:e,narrow}:Props){
  const sign=e.current!;
  const names=[tr("无","None"),tr("拉丝","Brushed"),tr("网格","Grid"),tr("斜纹","Diagonal"),tr("点阵","Dots")];
  return <>
    <div className={s.groupTitle}>{tr("牌面与底纹","Board & texture")}</div>
    {!e.street && options("design",tr("设计","Format"),[tr("经典列表","Classic"),tr("双色顶栏","Split"),tr("极简卡片","Cards"),tr("途经站","Stop list")],
      sign.layoutPreset,db.setLayoutPreset,narrow,2)}
    {options("pattern",tr("主底纹","Texture"),names,sign.pattern,db.setPattern,narrow)}
    {!e.street && options("ticker",tr("滚动底纹","Banner"),names,sign.scrollPattern,db.setScrollPattern,narrow)}
  </>;
}
function Materials({editor:e,narrow}:Props){
  const sign=e.current!,scale=sign.textScale||100,align=sign.textAlign||0,flags=sign.textFlags||0;
  const resetScale=tr("字号","Size")+" 100%";
  return <>
    <div className={s.groupTitle}><span>{tr("材质与文字","Finish & font")}</span>
      <span className={s.muted}>{trf("屏幕亮度 ({0}%)","Brightness ({0}%)",Math.round(sign.emissive*100))}</span></div>
    {options("finish",tr("边框","Frame"),[tr("磨砂","Matte"),tr("金属高光","Metal")],sign.frameFinish,db.setFrameFinish,narrow,2)}
    {options("brightness",tr("亮度","Light"),[tr("暗","Dim"),tr("标准","Normal"),tr("亮","Bright"),tr("高亮","Max")],
      [0,.45,.85,1].indexOf(sign.emissive),i=>db.setEmissiveIntensity([0,.45,.85,1][i]),narrow)}
    {line(tr("字号","Size"),[
      numberCell("scale",scale,70,150,5,n=>db.setTypography(n,align,flags),scale+"%",2),
      <Tooltip key="resetScale" data-span="2" tooltip={resetScale}>
        <button data-span="2" data-reset-scale="" aria-label={resetScale} onClick={()=>db.setTypography(100,align,flags)}>
          {tr("默认","Default")}
        </button>
      </Tooltip>])}
    {options("align",tr("对齐","Align"),[tr("自动","Auto"),tr("居左","Left"),tr("居中","Center"),tr("居右","Right")],
      align,n=>db.setTypography(scale,n,flags),narrow)}
    {line(tr("字形","Font"),[tr("粗体","Bold"),tr("斜体","Italic")].map((name,i)=>
      <button key={i} data-span="2" data-choice={"flags-"+i} aria-pressed={!!(flags&(1<<i))}
        onClick={()=>db.setTypography(scale,align,flags^(1<<i))}>{name}</button>))}
    {line("",[<button key="reset" data-span="4" data-reset-typography="" onClick={()=>db.setTypography(100,0,0)}>{tr("恢复默认","Defaults")}</button>])}
  </>;
}
function readFiles(raw:string):string[]{
  try{
    const files=JSON.parse(raw);
    return Array.isArray(files)?files.filter(name=>typeof name==="string"&&name):[];
  }catch{return [];}
}
type ListProps={id:"font"|"background"|"ad";files:string[];active:string;select:(file:string)=>void;limit:number};
function Files({id,files,active,select,limit}:ListProps){
  const [page,turn]=useState<number|null>(null);
  const names=active&&!files.includes(active)?[active,...files]:files;
  const total=Math.ceil(names.length/limit);
  const start=Math.max(0,Math.floor(names.indexOf(active)/limit));
  const index=Math.max(0,Math.min(total-1,page??start));
  return <>
    {names.slice(index*limit,index*limit+limit).map(file=>{
      const label=id==="font"?fontLabel(file):file;
      // Only user file names can be arbitrarily long. Keep the extension
      // and the start visible together, with the exact name in the game tooltip.
      const chars=Array.from(label);
      const caption=chars.length>18?chars.slice(0,10).join("")+"…"+chars.slice(-6).join(""):label;
      const choice=<button key={file} data-span="4" data-file={file} aria-label={label} aria-pressed={active===file}
        onClick={()=>select(file)}>{caption}</button>;
      return <div className={s.row} data-line="full" key={file}>
        {caption===label?choice:<Tooltip tooltip={label}>{choice}</Tooltip>}
      </div>;
    })}
    {!names.length && <span className={s.muted}>{tr("未选择图片","No image")}</span>}
    {total>1 && line(null,[<button key="prev" data-prev={id} aria-label={tr("上一页","Previous")} disabled={!index} onClick={()=>turn(index-1)}>←</button>,
      <span key="count" data-span="2" className={p.count}>{(index+1)+" / "+total}</span>,
      <button key="next" data-next={id} aria-label={tr("下一页","Next")} disabled={index+1===total} onClick={()=>turn(index+1)}>→</button>])}
  </>;
}
function Languages({editor:e,narrow}:Props){
  return <>
    <div className={s.groupTitle}>{tr("牌面文字语言","Board text language")}</div>
    {options("language",null,LANGUAGE_NAMES.map((n,i)=>i?n:tr("跟随游戏","Follow game")),e.current!.boardLanguage||0,db.setBoardLanguage,narrow,2)}
  </>;
}
function Fonts({editor:e,narrow}:Props){
  const files=readFiles(useValue(availableFontsJson$));
  return <>
    <div className={s.groupTitle}>{tr("本机字体","Fonts")}</div>
    <Files id="font" files={files} active={e.current!.font||"Default"} select={db.setFont} limit={narrow?5:6}/>
    {line(null,[<button key="refresh" data-span="2" data-refresh="" onClick={db.refreshAssets}>{tr("刷新资源","Refresh")}</button>,
      <button key="folder" data-span="2" data-folder="" onClick={db.openAssetsFolder}>{tr("打开资源目录","Open folder")}</button>])}
  </>;
}
function Images({editor:e,narrow}:Props){
  const sign=e.current!,alpha=Math.round(sign.overlayAlpha*100);
  const bgs=readFiles(useValue(availableBgsJson$));
  return <>
    <div className={s.groupTitle}>{tr("背景图片","Background image")}</div>
    {options("background",tr("背景","Base"),[tr("纯色 + 底纹","Solid"),tr("PNG 图片","PNG")],sign.bgMode,db.setBackgroundMode,narrow,2)}
    {options("fit",tr("铺法","Fill"),[tr("裁切","Cover"),tr("拉伸","Stretch"),tr("完整","Fit")],sign.pngFitMode||0,db.setPngFitMode,narrow)}
    {line(tr("压暗","Shade"),[numberCell("alpha",alpha,0,85,10,n=>db.setOverlayAlpha(n/100),alpha+"%")])}
    <Files id="background" files={bgs} active={sign.bgPng} select={db.setBackgroundPng} limit={narrow?2:3}/>
  </>;
}
export function Studio(props:Props){
  const page=props.editor.stopPage;
  const groups=page==="layout"?[Areas,Lines,Clock]:page==="style"?[Colors,Patterns,Materials]:[Languages,Fonts,Images];
  const cols=groups.map((Component,i)=><div className={s.column} data-studio-group={i} key={page+i}><Component {...props}/></div>);
  return <div className={p.studio}>
    <div className={s.columns}>{cols.slice(0,props.narrow?2:3)}</div>
    {props.narrow && <div className={s.columns}>{cols[2]}<div className={s.column}/></div>}
  </div>;
}
