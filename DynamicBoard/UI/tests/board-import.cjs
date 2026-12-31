const assert=require("node:assert/strict");
const {load,state,render}=require("./panel-fixture.cjs");
const {WallSizes,parseWidth}=load("mods/WallSizes.tsx"),{TemplateFiles}=load("mods/TemplateFiles.tsx");
for(const [raw,cm] of [["0.3",30],["50,00",5000],[".34",34],["12.34",1234],["1e1",0],["",0],["0.29",0],["0.301",0],["50.01",0],["NaN",0],["-4",0]])assert.equal(parseWidth(raw),cm);
for(const mount of [0,1,2,3])for(const size of [0,1,2,3,4,5]){
  const html=render(WallSizes,{mount,size,widthCm:1234});
  assert.equal((html.match(/data-size=/g)||[]).length,5);
  assert.equal(html.includes("data-free-size"),mount===1&&size!==3);
  assert.equal(html.includes("12.34 m"),mount===1&&size!==3);
}
for(const action of ["list","export","import"]){
  state.templateInbox=JSON.stringify({action,files:["a.json","测试.json"],result:"Board_123"});
  const html=render(TemplateFiles,{editor:{}});
  assert.equal(html.includes("data-import-apply"),action==="import");
  assert.equal((html.match(/data-import=/g)||[]).length,2);
}
state.templateInbox=JSON.stringify({action:"import",error:"OddRowColor"});
assert.match(render(TemplateFiles,{editor:{}}),/OddRowColor/);
console.log("Wall sizes, localized decimals, width limits and import status OK");
