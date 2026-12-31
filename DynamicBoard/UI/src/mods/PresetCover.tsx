import React from "react";
import type {BoardEditor} from "./useBoardEditor";
import {Appearance,CoverFields,tr,statusLabel} from "bindings";
import {StreetPost,grayBar} from "./StreetArm";
import s from "./cover.module.scss";

type Paint=CoverFields & {bg:string;header:string;text:string;category?:string};
type Props={item:Paint;shape?:number;arms?:number;large?:boolean;narrow?:boolean;dense?:boolean};

// These are example lines and service states, independent of the preset palette.
const routes=["M2","R14","T3","B21","M4"];
const lines=["#0066CC","#E4002B","#F58220","#16A34A","#7C3AED"];
const names=["市立医院","北广场","艺术中心"];
const counts=["35","8","120"];
const regions=[
  ["出发信息","正在上下客","即将进站","运行中","提示","请依次排队候车 · 注意站台安全"],
  ["Abfahrt","Einstieg","Einfahrt","Unterwegs","Hinweis","Bitte der Reihe nach einsteigen"],
  ["Départs","À quai","À l'approche","En route","Info","Merci de patienter en file"],
  ["Partenze","In sosta","In arrivo","In viaggio","Avviso","Attendere in fila"]
];
const ink="#0A0F1C",green="#15803D",lime="#4ADE80";
const rem=(n:number)=>n+"rem";

export function BoardSample({editor:e,appearance:a,mount,size,narrow}:{
  editor:BoardEditor;appearance:Appearance;mount:number;size:number;narrow:boolean
}){
  const style=e.current||e.flow.colors,stand=mount===2;
  const item={...style,bg:style?.bgColor||"#101C2C",text:style?.primaryColor||"#F0FBFF",
    header:style?.headerBgColor||"#143762",category:e.current?.panelLayout?.[0]||e.flow.presetCategory};
  const rim=stand?(a.standStyle?2:6):a.showFrame?4:0;
  // Keep the preview column fixed. Fit the face inside it at every size.
  const width=size===3?"328rem":size===0?"94%":"100%";
  const height=[231,256,242,256,232,222][size]||256;
  return <div className={s.previewBoard} data-board-size={size} style={{width,height:rem(height),
    border:rem(rim)+" solid "+(style?.frameColor||"#264155"),borderRadius:!stand&&a.panelShape?"12rem":0}}>
    <PresetCover item={item} large narrow={narrow||size===3}/>
  </div>;
}

export const PresetCover=React.memo(function PresetCover({item:p,shape,arms=2,large=false,narrow=false,dense=false}:Props){
  const country=(p.layoutPreset??0)-5;
  const view=shape!==undefined?"street":p.bgMode===1?"image":!regions[country]?"G":
    p.category==="P"?"P":p.category==="H"||large?"H":"A";
  const draw=(mode:string)=><Face item={p} mode={mode} half={view==="A"} large={large} narrow={narrow} dense={dense}/>;
  return <div className={s.cover} data-cover={view} data-large={large} style={{backgroundColor:p.bg,color:p.text}}>
    {shape!==undefined?<StreetPost item={p} shape={shape} count={arms} dense={dense}/>:
      view==="image"?null:view==="A"?<div className={s.split}>{draw("H")}{draw("P")}</div>:draw(view)}
  </div>;
});

function Face({item:p,mode,half,large:big,narrow,dense}:Props & {mode:string;half:boolean}){
  const id=(p.layoutPreset??0)-5,region=regions[id]||regions[0];
  const cn=id===0,de=id===1,fr=id===2,it=id===3;
  const k=big?(narrow?2:3):1,u=(n:number)=>rem(n*k);
  const accent=p.accentColor||p.text,muted=p.secondaryColor||p.text,hi=p.headerTextColor||p.text;
  const noteBg=p.scrollBgColor||p.bg,noteText=p.scrollTextColor||p.text;
  const rowBg=(i:number)=>p.alternateRows?(i%2?p.evenRowColor:p.oddRowColor)||p.bg:p.bg;
  const gap=(n:number)=><div className={s.gap} style={{width:u(n),height:u(n)}}/>;
  const words=(text:string,color:string,size=6,right=false)=>{
    const font=big?Math.max(12,size*k):12;
    const label=<span className={s.label} style={{color,fontSize:rem(font),lineHeight:rem(big?font*1.46:16)}}>{text}</span>;
    return right?<><div className={s.spacer}/>{label}</>:label;
  };
  const bar=(width:number,color:string,text:string,h=4)=>
    big?words(text,color,h*1.7):<div className={s.band} style={{width:u(width),height:u(h),backgroundColor:color}}/>;
  const tag=(i:number,w:number,h:number,r:number,show=big)=>{
    const color=i===2||i===3?ink:"#FFFFFF";
    return <div className={s.tag} style={{width:u(w),height:u(h),borderRadius:u(r),backgroundColor:lines[i]}}>
      {show&&words(routes[i],color,Math.min(6.3,h*.74))}
    </div>;
  };
  const chip=(w:number,h:number,bg:string,text:string,color="#FFFFFF",r=1.6)=>
    <div className={s.chip} style={{minWidth:u(w),height:u(h),backgroundColor:bg,borderRadius:u(r),padding:big?"0 "+u(1.4):0}}>
      {big&&words(text,color,5.2)}
    </div>;
  const head=(children:React.ReactNode,line=false,clock=hi)=>
    <div className={s.head} data-head="" style={{height:u(big?17:18),backgroundColor:p.header,padding:"0 "+u(half?3:5),
      borderBottom:line?u(1.5)+" solid "+accent:undefined}}>
      {children}{!half&&words("14:28",clock,8,true)}
    </div>;
  const notice=(alert=false)=>{
    const mark=alert?"#DC2626":accent;
    return <div className={s.notice} data-note="" style={{height:u(big?9:dense?6:8),backgroundColor:noteBg,
      borderTop:u(.7)+" solid "+mark,padding:"0 "+u(4)}}>
      {chip(16,big?7:4,mark,region[4],alert?"#FFFFFF":ink)}{gap(4)}{bar(half?24:62,noteText,region[5],2.6)}
    </div>;
  };

  function hall(){
    const row=(i:number)=>{
      const badge=fr?<div className={s.tag} style={{backgroundColor:accent,width:u(18),height:u(9),borderRadius:u(1.6)}}>
        <div style={{width:u(2.6),height:u(6.6),backgroundColor:lines[i],borderRadius:u(.8)}}/>
        <div className={s.stop}>{big&&words(routes[i],ink,6)}</div>
      </div>:tag(i,18,9,de?4.5:1.6);
      const state=cn||de&&i<2?
        chip(half?16:28,8,[green,accent,"#3B568F"][i],region[i+1],i===1?ink:"#FFFFFF",de?0.8:1.6):
        <div className={s.tag} style={{width:u(half?16:big?34:28)}}>
          {bar(half?13:20,[lime,accent,muted][i],region[i+1],3)}
        </div>;
      const wait=fr||it?chip(15,8,fr?"#FFFFFF":accent,counts[i],ink):
        <div className={s.tag} style={{width:u(15)}}>{bar(8,cn?muted:p.text,counts[i],3.6)}</div>;
      return <div key={i} className={s.lane} data-lane={i} style={{backgroundColor:rowBg(i),
        padding:"0 "+u(half?3:de?7:4),borderRadius:de?0:u(1.6),marginTop:i||!de?u(dense?1:1.6):0}}>
        {badge}{gap(half?3:5)}
        <div className={s.row+" "+s.fill}>{bar([50,38,44][i],it?(i%2?lime:accent):p.text,names[i],4.4)}</div>
        {!half&&<div className={s.row} style={{width:u(30),flexShrink:0}}>{bar(24,muted,["北广场","东门","博物馆"][i],3)}</div>}
        {gap(2)}{cn&&!half?<>{wait}{gap(3)}{state}</>:<>{state}{!half&&<>{gap(3)}{wait}</>}</>}
      </div>;
    };
    return <>
      {head(<>{words(region[0],cn||de?hi:accent,9)}{big&&<>{gap(5)}{words("中央站",hi,7)}</>}</>,cn||it,de?hi:accent)}
      <div className={s.body} style={{padding:"0 "+u(de?0:half?2:4)+" "+u(1.5)}}>{[0,1,2].map(row)}</div>
      {p.enableScrollZone!==false&&notice()}
    </>;
  }

  function stops(){
    const point=(color:string,r=5)=><div className={s.dot} style={{width:u(r),height:u(r),backgroundColor:color}}/>;
    const path=(color:string)=><div className={s.row+" "+s.fill} style={{justifyContent:"space-around"}}>
      {Array.from({length:half?2:3},(_,i)=><div key={i} style={{width:"18%",height:u(2.4),backgroundColor:color}}/>)}
    </div>;
    return <div className={s.track} style={{padding:"0 "+u(half?2:10)}}>
      {point("#64748B")}{path("#64748B")}{point(accent,7)}
      <div className={s.fill} style={{height:u(2.6),backgroundColor:lines[0]}}/>{point("#FFFFFF")}
      {!half&&<>{path(lines[0])}{point("#FFFFFF")}</>}
    </div>;
  }

  function platform(){
    const card=(i=0,rim?:string):React.CSSProperties=>({backgroundColor:rowBg(i),borderRadius:u(2.4),
      border:rim?rem(big?2:1)+" solid "+rim:undefined});
    const frame=(bg:string)=>rem(big?2:1)+" solid "+bg;
    const header=cn?<><div className={s.tag} style={{backgroundColor:"#FFFFFF",borderRadius:u(2),width:u(23),height:u(13)}}>
      {words("M2",p.header,8)}</div>{!half&&<>{gap(5)}{words(big?"开往 市立医院":"开往",hi,9)}</>}</>:
      <>{tag(0,23,13,de||fr?6.5:2.4,true)}{gap(5)}{bar(half?18:44,hi,de?names[0]:"中央站",5)}</>;
    const space=dense?1:2;
    const china=()=> <>
      <div className={s.row} style={{flex:"1.25 1 0%",alignItems:"stretch"}}>
        <div className={s.row} style={{...card(),flex:"1.4 1 0%",padding:"0 "+u(4)}}>{bar(half?18:46,p.text,"中央站",5)}</div>
        {gap(space)}
        <div className={s.stop} style={{...card(0,green),backgroundColor:"#12322E"}}>{bar(half?18:34,lime,region[1],4.4)}</div>
      </div>
      {gap(space)}<div className={s.stop} style={card()}>{stops()}</div>
      {gap(space)}<div className={s.row+" "+s.fill} style={{...card(0,"#0B4A8F"),padding:"0 "+u(4)}}>
        {(half?[1,2,3]:[1,2,3,4]).map(i=><React.Fragment key={i}>{tag(i,half?12:16,8,1.8)}{gap(3)}</React.Fragment>)}
      </div>
    </>;
    const germany=()=> <>
      <div className={s.col} style={{...card(0,"#41609A"),flex:"2.1 1 0%",justifyContent:"space-around",padding:"0 "+u(4)}}>
        <div className={s.row}>{chip(half?18:28,8,green,region[1])}{gap(4)}{bar(half?14:40,muted,"Nächster Halt: 北广场",3)}</div>
        {stops()}
      </div>
      {[1,2].map(i=><div key={i} className={s.row} style={{...card(i),flex:".85 1 0%",marginTop:u(space),padding:"0 "+u(4)}}>
        {tag(i,15,7.5,3.7)}{gap(4)}{bar(i===1?40:30,p.text,names[i],3.6)}
        <div className={s.spacer}/>{bar(half?10:20,i===1?accent:muted,region[i+1],3.2)}
      </div>)}
    </>;
    const france=()=>[0,1].map(i=>{
      const cell={height:u(dense?13:14.5),backgroundColor:"#000000",borderRadius:u(1.8)};
      return <div key={i} className={s.row+" "+s.fill} style={{...card(i,"#34343A"),padding:"0 "+u(3),marginTop:i?u(space):0}}>
        {tag(i,half?12:15,half||dense?12:15,8)}{gap(4)}
        <div className={s.body} style={{alignItems:"flex-start"}}>
          {bar(half?14:44,p.text,names[i],4.6)}{gap(2)}{bar(half?10:28,muted,(narrow?"Arrêt · ":"Prochain arrêt · ")+names[i+1],2.6)}
        </div>
        {!half&&<div className={s.chip} style={{...cell,border:frame(accent),width:u(big?42:34)}}>
          {bar(20,accent,region[i+1],3.6)}
        </div>}{gap(2)}
        <div className={s.chip} style={{...cell,border:frame("#52525B"),width:u(half?18:19)}}>{words(counts[i],accent,9)}</div>
      </div>;
    });
    const italy=()=> <>
      <div className={s.row} style={{flex:"1.7 1 0%",alignItems:"stretch"}}>
        <div className={s.col} style={{...card(0,"#40506A"),flex:"2 1 0%",alignItems:"flex-start",justifyContent:"space-around",padding:"0 "+u(4)}}>
          {bar(half?22:56,p.text,names[0],5)}{chip(half?18:28,8,green,region[1])}
        </div>{gap(space)}
        <div className={s.stop} style={card(0,"#40506A")}>
          {big?words("35",accent,18):<span style={{fontSize:half?"14rem":"20rem",lineHeight:half?"20rem":"29rem",color:accent}}>35</span>}
        </div>
      </div>
      {gap(space)}
      <div className={s.row+" "+s.fill} style={{alignItems:"stretch"}}>
        <div className={s.col} style={{...card(1),flex:"2 1 0%",justifyContent:"space-around",padding:"0 "+u(half?2:5)}}>
          {[1,2].map(i=><div className={s.row} key={i}>
            {tag(i,10,5.6,2.8,false)}{gap(3)}{bar(half?16:36,p.text,names[i],3)}
            {!half&&<><div className={s.spacer}/>{bar(16,i===1?accent:muted,region[i+1],2.8)}</>}
          </div>)}
        </div>{gap(space)}
        <div className={s.stop} style={card(1)}>
          {(half?[1,2]:[1,2,3,4]).map((i,j)=><React.Fragment key={i}>{j>0&&gap(1.5)}{tag(i,half?8:9,8,1.6,false)}</React.Fragment>)}
        </div>
      </div>
    </>;
    return <>
      {head(header,false,fr||it?accent:hi)}
      <div className={s.body} style={{padding:u(space)+" "+u(half?2:4)}}>{cn?china():de?germany():fr?france():italy()}</div>
      {fr&&notice(true)}
    </>;
  }

  function generic(){
    const cards=p.layoutPreset===2;
    const lane=(i:number)=>{
      const bg=p.alternateRows?rowBg(i):cards?tint(p.bg):p.bg;
      return <div key={i} className={s.lane} data-lane={i} style={{backgroundColor:bg,
        borderRadius:cards?u(2):0,marginTop:cards?u(1.5):0,padding:cards?"0 "+u(3):0,
        borderTop:!cards&&i?"1rem solid "+tint(p.bg):undefined}}>
        <div style={{width:u(big?3:4),height:u(8),backgroundColor:big?lines[i]:accent,borderRadius:u(1)}}/>
        {gap(big?3:5)}
        {big?<>{words(routes[i],p.text,7)}{gap(6)}{words(names[i],p.text,7)}{words(statusLabel("运行中"),muted,5.4,true)}</>:
          <>{grayBar(["42%","32%","37%"][i],4.4,bg)}<div className={s.spacer}/>{grayBar("24rem",4,bg)}</>}
      </div>;
    };
    return <>
      {big?head(words(tr("中央站","Central"),hi,9),true):
        <div className={s.head} data-head="" style={{height:dense?"15rem":"17rem",backgroundColor:p.header,borderBottom:"1.5rem solid "+accent,padding:"0 5rem"}}>
          {grayBar("54rem",6,p.header)}<div className={s.spacer}/>{grayBar("22rem",6,p.header)}
        </div>}
      {!big&&!!p.playbackMode?<div className={s.body} style={{alignItems:"center",justifyContent:"center"}}>
        {grayBar("76rem",9,p.bg)}{gap(5)}{grayBar("108rem",5,p.bg)}
      </div>:<div className={s.body} style={{padding:cards?"0 "+u(4)+" "+u(2):"0 "+u(5)}}>{[0,1,2].map(lane)}</div>}
      {p.enableScrollZone!==false&&(big?notice():<div className={s.notice} data-note="" style={{height:"9rem",backgroundColor:noteBg,padding:"0 5rem"}}>
        {chip(16,5,accent,"")}{gap(4)}{grayBar("64rem",3,noteBg)}
      </div>)}
    </>;
  }
  return <div className={s.face} data-face={mode} style={{backgroundColor:p.bg}}>
    {mode==="H"?hall():mode==="P"?platform():generic()}
  </div>;
}

// Minimal-card presets without alternating colors use a subtle contrast tint.
function tint(bg:string){
  const x=parseInt(bg.slice(1),16),rgb=[x>>16,x>>8&255,x&255];
  const target=rgb[0]*.3+rgb[1]*.59+rgb[2]*.11>140?0:255;
  return "#"+rgb.map(n=>Math.round(n*.95+target*.05).toString(16).padStart(2,"0")).join("");
}
