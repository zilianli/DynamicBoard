import React from "react";
import {useValue} from "cs2/api";
import {Scrollable,Tooltip} from "cs2/ui";
import {dbActions as db,tr,templateInbox$} from "bindings";
import type {BoardEditor} from "./useBoardEditor";
import s from "./steps.module.scss";
import p from "./window.module.scss";

type Inbox={action?:string;result?:string;error?:string;files?:string[]};

export function TemplateFiles({editor:e,scroll,back}:{editor:BoardEditor;scroll:React.ComponentProps<typeof Scrollable>['controller'];back:(applied?:string)=>void}){
  const raw=useValue(templateInbox$);
  let data:Inbox={};
  try{data=JSON.parse(raw)||{};}catch{}
  const {files=[],result,error,action}=data;
  const imported=!!result&&!error&&action==="import";
  const label=tr("导入","Import");
  const help=tr("将 JSON 放入此文件夹，刷新后导入为新模板。","Place JSON files here, refresh and import as new templates.");
  const status=error?tr("请检查","Check")+" · "+error:result?(imported?tr("我的模板","My templates"):"Presets/Import")+" / "+result:"";
  function add(file:string){
    db.importTemplate(file);
    if(scroll?.container)scroll.scrollTo(0,0);
  }
  // A single scroll gutter keeps every action on the same right edge in Gameface.
  return <Scrollable vertical trackVisibility="reserve" {...(scroll?{controller:scroll}:{})} className={p.deck}>
    <div className={p.inbox}>
      <div className={p.importHead}>
        <button onClick={()=>back()}>{"‹ "+tr("预设","Presets")}</button>
        <span className={s.title}>JSON</span><span className={s.grow}/>
        <button data-export="" onClick={()=>e.flush(db.exportTemplate)}>{tr("导出当前牌面","Export current design")}</button>
      </div>
      <div className={p.importLine}>
        <span className={s.title}>{"Presets/Import · "+files.length}</span>
        <button data-import-folder="" onClick={db.openTemplates}>{tr("打开目录","Open folder")}</button>
        <button data-import-refresh="" onClick={db.listTemplates}>{tr("刷新","Refresh")}</button>
      </div>
      <div className={p.importHint}>{help+" · UTF-8 · 64 KiB"}</div>
      {status&&<div className={p.importLine+" "+p.importResult}>
        <Tooltip tooltip={status}><span className={error?s.error:s.title} data-import-status="">{status}</span></Tooltip>
        {imported&&<button data-import-apply="" onClick={()=>e.flush(()=>{db.applyStylePreset(result);back(result);})}>
          {tr("应用","Apply")}</button>}
      </div>}
      {files.map(file=><div key={file} className={p.importLine}>
        <Tooltip tooltip={file}><span>{file}</span></Tooltip>
        <button data-import={file} onClick={()=>add(file)}>{label}</button>
      </div>)}
    </div>
  </Scrollable>;
}
