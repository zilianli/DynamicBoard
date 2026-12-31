import React,{useLayoutEffect,useState} from "react";
import {tr,dbActions as db} from "bindings";
import {FieldInput} from "./FieldInput";
import type {BoardEditor} from "./useBoardEditor";
import {Presets} from "./PickStep";
import {Studio} from "./Studio";
import {PreviewColumn} from "./PreviewColumn";
import {TargetsStep,Detached} from "./TargetsStep";
import {StopsStep,Playback} from "./StopsStep";
import s from "./steps.module.scss";
import p from "./window.module.scss";

type Props={editor:BoardEditor;narrow:boolean;folded:boolean;drag:React.MutableRefObject<null|(()=>void)>};
function Tools({editor:e}:{editor:BoardEditor}){
  const [name,setName]=useState("");
  const {index,version}=e.flow;
  const cancel=<button data-cancel="" onClick={e.resetDialogs}>{tr("取消","Cancel")}</button>;
  if(e.dialog==="name"){
    const hint=tr("保存本牌样式 · 留空自动编号","Save this style · Leave blank to auto-name");
    return <div className={p.tools} data-finish="">
      <FieldInput hint={tr("自动编号","Auto")} tooltip={hint}>
        <input aria-label={hint} value={name}
          onFocus={()=>db.setTextInputFocused(true)} onBlur={()=>db.setTextInputFocused(false)} onChange={ev=>setName(ev.target.value)}/>
      </FieldInput>
      <button data-save-confirm="" onClick={()=>e.resolveDialog("name",()=>db.saveStylePreset(name.trim()))}>{tr("保存","Save")}</button>
      {cancel}
    </div>;
  }
  return <div className={p.tools} data-finish="">
    {e.dialog==="delete"?<>
      <span>{tr("确认删除","Delete now")+" #"+index+"?"}</span>
      <button data-delete-confirm="" className={s.error} onClick={()=>e.resolveDialog("delete",()=>db.deleteSelected(index,version))}>{tr("确认删除","Delete now")}</button>
      {cancel}
    </>:<>
      {e.flow.editing?<button data-move="" disabled={e.invalid} onClick={()=>e.flush(()=>db.goStep(2))}>{tr("移动","Move")}</button>:
        <button data-again="" aria-pressed={e.flow.again} onClick={()=>e.flush(()=>db.setAgain(!e.flow.again))}>{tr("连续放牌","Repeat")}</button>}
      <button data-save="" disabled={e.invalid} onClick={()=>e.flush(()=>{setName("");e.setDialog("name");})}>{tr("保存模板","Save preset")}</button>
      <button data-delete="" className={s.error} disabled={e.invalid} onClick={()=>e.flush(()=>e.setDialog("delete"))}>{tr("删除","Delete")}</button>
    </>}
  </div>;
}

function Tabs({editor:e}:{editor:BoardEditor}) {
  const tabs=e.street?[["targets",tr("目的地","Targets")]]:[
    ["stops",tr("站点与线路","Stops & lines")],["layout",tr("排版","Layout")],["playback",tr("轮播","Playback")]];
  tabs.unshift(["presets",tr("预设","Presets")]);
  tabs.push(["style",tr("样式","Style")],["files",tr("字体与图片","Fonts & images")]);
  return <div className={s.heading+" "+p.top}>
    {tabs.map(([tab,title])=>
      <button key={tab} data-tab={tab} data-error={e.issues.has(tab)} aria-pressed={e.stopPage===tab}
        onClick={()=>{if(!e.dialog)e.setStopPage(tab);}}>{title}</button>)}
    <div className={s.grow}/>
    <Tools editor={e}/>
  </div>;
}

export function StepShell(props:Props){
  const {editor:e,narrow}=props;
  const page=e.stopPage;
  // Keep the preset filters mounted, but show the export source alongside JSON files.
  const [inbox,showInbox]=useState(false);
  useLayoutEffect(()=>{if(page!=="presets")showInbox(false);},[page]);
  const Body=page==="targets"?TargetsStep:page==="stops"?StopsStep:page==="playback"?Playback:Studio;
  return <div className={s.work} data-work="">
    <PreviewColumn {...props} inbox={inbox}/>
    <div className={p.settings} data-page={page}>
      <Tabs editor={e}/>
      {page==="presets"?<Presets inbox={inbox} showInbox={showInbox} editor={e} narrow={narrow} folded={props.folded}/>:<Body editor={e} narrow={narrow}/>}
      {e.detached!==undefined&&<div className={p.detached}><Detached editor={e}/></div>}
    </div>
  </div>;
}
