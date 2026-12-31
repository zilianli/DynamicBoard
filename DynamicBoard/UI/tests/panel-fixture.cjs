// Shared, process-local bindings for the actual React panel and its event tests.
const assert = require("node:assert/strict");
const fs = require("node:fs");
const ts = require("typescript");
const React = require("react");
const {renderToStaticMarkup} = require("react-dom/server");
const calls = [];
const state = {isToolActive:true, activeMode:1, placementMount:1, placementSize:1};
const modules = {
  "cs2/ui":{Tooltip:({children})=>children,Scrollable:({children})=>children},
  "cs2/modding":require("./scroll-hook.cjs")(React),
  "react":React, "react/jsx-runtime":require("react/jsx-runtime"),
  "cs2/api":{bindValue:(_,key,fallback)=>({key,fallback}),
    useValue:({key,fallback})=>state[key]??fallback, trigger:(...args)=>calls.push(args)},
  "./DynamicBoardPanel.module.scss":new Proxy({}, {get:(_,key)=>key==="__esModule"?false:String(key)})
};
function load(name) {
  const source = fs.readFileSync(__dirname+"/../src/"+name,"utf8");
  const js = ts.transpileModule(source,{fileName:name,compilerOptions:{
    target:ts.ScriptTarget.ES2020, module:ts.ModuleKind.CommonJS,
    esModuleInterop:true, jsx:ts.JsxEmit.ReactJSX}}).outputText;
  const out = {};
  new Function("exports","require",js)(out, key=>{
    if(!modules[key]){
      if(key.endsWith(".scss"))return modules["./DynamicBoardPanel.module.scss"];
      if(key.endsWith(".svg"))return key;
      if(key==="mod.json")return require("../mod.json");
      if(key==="cs2/input")return {InputActionConsumer:({children})=>children};
      if(key.startsWith("./")){
        const stem="mods/"+key.slice(2);
        modules[key]=load(stem+(fs.existsSync(__dirname+"/../src/"+stem+".tsx")?".tsx":".ts"));
      }
    }
    assert.ok(modules[key], key);
    return modules[key];
  });
  return out;
}
const LANGS=["zhHant","de","fr","it","es","pt","ja","ko","pl","ru"];
for(const name of LANGS)modules["./"+name]=load("lang/"+name+".ts");
modules.lang=load("lang/index.ts");
modules.bindings=load("bindings.ts");
const picker=modules["./AppearancePicker"]=load("mods/AppearancePicker.tsx");
modules["./DockPreview"]=load("mods/DockPreview.tsx");
const palette=modules["./Palette"]=load("mods/Palette.tsx");
modules["./BoardModules"]=load("mods/BoardModules.tsx");
const {DynamicBoardPanel}=load("mods/DynamicBoardPanel.tsx");
const render=(c,props)=>renderToStaticMarkup(React.createElement(c,props));
module.exports={calls,state,modules,load,LANGS,picker,palette,DynamicBoardPanel,render};
