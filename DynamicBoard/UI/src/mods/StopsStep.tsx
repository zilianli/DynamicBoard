import React,{useState} from "react";
import {Tooltip} from "cs2/ui";
import {dbActions as db,dataLabel,statusLabel,tr,trf} from "bindings";
import {routeKey,utf8Bytes} from "./useBoardEditor";
import {caption,ContentProps,TextField} from "./TargetsStep";
import s from "./steps.module.scss";
import t from "./target.module.scss";

function pager(id:string,count:number,page:number,choose:(next:number)=>void){
  if(count<=1)return null;
  return <div className={s.row+" "+t.pager}>
    <button data-previous={id} disabled={!page} aria-label={tr("上一页","Previous")} onClick={()=>choose(page-1)}>←</button>
    <span>{(page+1)+" / "+count}</span>
    <button data-next={id} disabled={page>=count-1} aria-label={tr("下一页","Next")} onClick={()=>choose(page+1)}>→</button>
  </div>;
}
export function StopsStep({editor:e,narrow}:ContentProps){
  const info=e.current!.infoBoard;
  const [index,change]=useState(0);
  const bound=info?.boundTargets||[],nearby=(info?.nearbyCandidates||[]).filter(c=>!c.isBound);
  const auto=!!info?.isAutoMode;
  const stations=auto?[]:[...bound,...nearby];
  const rows=narrow?12:5,pages=Math.ceil(stations.length/rows),page=Math.max(0,Math.min(index,pages-1));
  const station=e.field("setStationName");
  const empty=info?.emptyPrompt?dataLabel(info.emptyPrompt):tr("暂无线路，检查站点和交通类型","Check stops and transport filters.");
  const routeCount=narrow?12:6;
  // The selected route is canonical, including selection from the preview. A
  // changed arrival order must not switch either the page or the edited route.
  const selected=Math.max(0,e.routes.findIndex(row=>routeKey(row)===e.routeKey));
  const line=e.routes[selected],start=selected-selected%routeCount;
  const current=line && e.field("setRouteOverride",line.routeIndex,line.routeVersion);
  const choose=(n:number)=>e.flush(()=>e.setRouteKey(routeKey(e.routes[n])));
  return <div className={s.columns} data-content="stops">
    <div className={s.column}>
      <div className={s.groupTitle+" "+t.listTitle}>
        <span>{tr("站点","Stops")}</span>
        <span className={s.muted}>{trf("已绑定 {0} 个","Bound: {0}",info?.stopCount||0)}</span>
        <span className={s.grow}/>
        {pager("station",pages,page,n=>e.flush(()=>change(n)))}
        <button disabled={auto||!bound.length} onClick={()=>e.flush(db.clearTransitTargets)}>{tr("清空","Clear")}</button>
      </div>
      <div className={s.row} data-line="">
        <span>{tr("绑定","Link")}</span>
        <button data-span="2" data-auto={false} aria-pressed={!auto} onClick={()=>e.flush(()=>db.setTransitAutoMode(false))}>{tr("手动","Manual")}</button>
        <button data-span="2" data-auto={true} aria-pressed={auto} onClick={()=>e.flush(()=>db.setTransitAutoMode(true))}>{tr("附近","Nearby")}</button>
      </div>
      <div className={s.row} data-line="">
        <span>{tr("交通","Type")}</span>
        {[tr("公交","Bus"),tr("电车","Tram"),tr("火车","Train"),tr("地铁","Metro")].map((label,i)=>
          <button key={i} aria-pressed={!!((info?.transportMask||0) & (1<<i))} onClick={()=>e.flush(()=>db.toggleTransportMaskBit(i))}>{label}</button>)}
      </div>
      <div className={s.row} data-line="">
        <span>{tr("站名","Name")}</span>
        <TextField name="setStationName" field={station} label={tr("站名","Station")}
          defaultName={info?.stationName} reset={tr("默认","Default")}/>
      </div>
      {auto && info?.stationName?<Tooltip tooltip={info.stationName}><div className={s.muted}>{caption(info.stationName,27)}</div></Tooltip>:!stations.length?<div className={s.muted}>{empty}</div>:
        stations.slice(page*rows,(page+1)*rows).map((c,i)=>{
          const picked=i+page*rows<bound.length,id=c.entityIndex+":"+c.entityVersion;
          const kind=dataLabel(c.kind);
          const shortKind=kind.includes("/")||kind===tr("铁路换乘","Rail interchange")||kind===tr("综合换乘","Interchange")
            ?tr("换乘","Hub"):caption(kind,5);
          const detail=c.noMatchingPlatform?tr("未匹配","No match"):trf("{0}线","{0} lines",c.routes);
          return <div key={id} data-entry="" className={t.station} data-bound={picked?id:undefined} data-candidate={picked?undefined:id}>
            <Tooltip tooltip={kind}><span className={s.muted}>{shortKind}</span></Tooltip>
            <Tooltip tooltip={c.name}><span data-name="">{caption(c.name,narrow?10:13)}</span></Tooltip>
            <span data-distance="" className={c.noMatchingPlatform?s.warn:s.muted}>{picked?detail:c.dist}</span>
            {picked?<button data-unlink={id} onClick={()=>e.flush(()=>db.removeTransitTarget(c.entityIndex,c.entityVersion))}>
              {tr("移除","Remove")}</button>:<button data-link={id}
              onClick={()=>e.flush(()=>db.addNearbyTransitCandidate(c.entityIndex,c.entityVersion,info!.candidateSnapshotVersion))}>
              {tr("+ 绑定","+ Link")}</button>}
          </div>;
        })}
    </div>
    <div className={s.column}>
      <div className={s.groupTitle+" "+t.listTitle}>
        <span>{trf("线路与方向 ({0} 条)","Lines & directions ({0})",e.routes.length)}</span>
        {pager("route",Math.ceil(e.routes.length/routeCount),start/routeCount,n=>choose(n*routeCount))}
      </div>
      {!e.routes.length && <span className={s.muted}>{empty}</span>}
      {e.routes.slice(start,start+routeCount).map((row,i)=>
        <Tooltip key={routeKey(row)} tooltip={row.line+" · "+row.dest}>
          <button className={t.route} data-entry="" data-route={routeKey(row)} aria-pressed={line===row} onClick={()=>choose(start+i)}>
            <span className={t.code} style={{borderLeftColor:row.color}}>{caption(row.line,6)}</span>
            <span data-name="">{caption(row.dest,narrow?13:17)}</span>
            <span className={s.muted}>{statusLabel(row.status)}</span>
          </button>
        </Tooltip>)}
      {current && <>
        <div className={s.row} data-line="">
          <span>{tr("终点","Terminus")}</span>
          <TextField key={routeKey(line)} name="setRouteOverride" field={current} label={tr("终点名","Destination name")}
            defaultName={line.dest} reset={tr("重置","Reset")}/>
        </div>
        <span className={s.muted}>{tr("留空自动，两个方向一起改","Leave blank for automatic. Applies to both directions here.")}</span>
      </>}
    </div>
  </div>;
}

export function Playback({editor:e}:ContentProps){
  const sign=e.current!;
  const subtitle=e.field("setHeaderSubtitle"),notice=e.field("setScrollNoticeText");
  const titles=[tr("1号站台","Platform 1"),tr("2号站台","Platform 2"),tr("往市区方向","Downtown"),tr("换乘大厅","Concourse")];
  const notes=[
    [tr("排队候车","Queue"),tr("请依次排队候车 · 注意站台安全","Please queue and stay clear of the platform edge")],
    [tr("黄线安全 (EN)","Yellow line"),"Please stand behind the yellow line"],
    [tr("换乘指引","Transfer"),tr("换乘通道直行 · 请照看好随身物品","Follow signs for transfers. Keep your belongings with you.")],
    [tr("隐藏公告","Hide notice"),""]
  ];
  const times=[!sign.playbackMode&&!sign.overflowMode?tr("默认 3.5 秒","Default 3.5 s"):tr("标准 8 秒","Normal 8 s"),
    tr("快 5 秒","Fast 5 s"),tr("慢 12 秒","Slow 12 s")];
  const labels=[tr("线路","Lines"),tr("线路 + 海报","Lines + posters"),tr("仅海报","Posters")];
  const heading=(title:string,v:string,max:number)=>
    <div className={s.groupTitle}>
      <span>{title}</span>
      <span className={utf8Bytes(v)>max?s.error:s.muted}>{trf("{0}/{1} 字节","Bytes {0}/{1}",utf8Bytes(v),max)}</span>
    </div>;
  const templates=(type:"setHeaderSubtitle"|"setScrollNoticeText",items:string[][])=>{
    const isTitle=type==="setHeaderSubtitle",field=isTitle?subtitle:notice;
    return [0,2].map(offset=>
      <div className={s.row} key={offset} data-line="">
        <span>{offset?"":tr("常用","Quick")}</span>
        {items.slice(offset,offset+2).map(([text,value],i)=>
          <button data-span="2" data-template={type} key={i} aria-pressed={field.value.trim()===value}
            disabled={utf8Bytes(value)>(isTitle?61:125)} onClick={()=>field.set(value)}>{text}</button>)}
      </div>);
  };
  return <div className={s.columns} data-content="playback">
    <div className={s.column}>
      <div className={s.groupTitle}><span>{tr("播放","Pages")}</span></div>
      <div className={s.row} data-line="">
        <span>{tr("内容","Show")}</span>
        {labels.map((label,i)=><button key={i} data-mode={i} data-span={i===1?2:1} aria-pressed={sign.playbackMode===i}
          onClick={()=>e.flush(()=>db.setPlaybackMode(i))}>{label}</button>)}
      </div>
      <div className={s.row} data-line="">
        <span>{tr("停留","Hold")}</span>
        <button data-speed={0} data-span="4" aria-pressed={!sign.pageSpeed} onClick={()=>e.flush(()=>db.setPageSpeed(0))}>{times[0]}</button>
      </div>
      <div className={s.row} data-line="">
        <span/>
        {[1,2].map(i=><button key={i} data-speed={i} data-span="2" aria-pressed={sign.pageSpeed===i}
          onClick={()=>e.flush(()=>db.setPageSpeed(i))}>{times[i]}</button>)}
      </div>
      <div className={s.groupTitle}><span>{tr("海报","Poster")}</span><span className={s.muted}>{tr("主标题 | 副标题","Title / subtitle")}</span></div>
      {[0,1,2].map(i=>
        <div key={i} className={s.row} data-line="">
          <span>{String(i+1)}</span>
          <TextField name={"setPosters"+i} field={e.field("setPosters",i)} label={trf("海报 {0}","Poster {0}",i+1)}
            hint={tr("主标题 | 副标题","Title / subtitle")} autoFocus={()=>e.setPoster(i)}/>
        </div>)}
    </div>
    <div className={s.column}>
      {heading(tr("顶栏副标题","Subtitle"),subtitle.value,61)}
      <div className={s.row} data-line="">
        <span>{tr("文字","Text")}</span>
        <TextField field={subtitle} name="setHeaderSubtitle" label={tr("顶栏副标题","Subtitle")}
          reset={tr("清空","Clear")} hint={sign.panelLayout?.startsWith("A")?tr("自动识别","Auto"):tr("无副标题","No subtitle")}/>
      </div>
      {templates("setHeaderSubtitle",titles.map(name=>[name,name]))}
      {heading(tr("滚动公告","Notice"),notice.value,125)}
      <div className={s.row} data-line="">
        <span>{tr("文字","Text")}</span>
        <TextField field={notice} name="setScrollNoticeText" label={tr("滚动公告","Notice")} reset={tr("清空","Clear")}/>
      </div>
      {templates("setScrollNoticeText",notes)}
    </div>
  </div>;
}
