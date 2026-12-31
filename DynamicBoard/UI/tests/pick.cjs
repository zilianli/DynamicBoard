// Production panel protocol, movement, drag cancellation and independent ad slots.
const assert=require("node:assert/strict");
const {modules,calls,load}=require("./panel-fixture.cjs");
const mod=modules["./BoardModules"];
const full="H:0,0,20,4;0,4,14,14;0,18,20,2;14,4,6,14";
const thin="A:0,0,4,2;0,2,11,10;0,12,4,2;11,2,4,2";
const bad="P:0,0,20,4;0,3,14,16;0,18,20,2;13,4,6,14";
assert.equal(mod.valid([[0,0,20,2.5],[0,3,20,16],[],[]]),false,"fractional cells violate the save format");
for(const raw of ["",full,thin,..."APH".split("").map(k=>k+full.slice(1))]){
  assert.equal(mod.panelError(raw),"");
  if(raw)assert.equal(mod.encode(raw[0],mod.decode(raw)),raw);
}
for(const [raw,problem] of [
  [bad,"overlap"],["P:-;-;-;-","lines"],["P:-;0,0,10,10;-;-","lines"],
  ["P:-;0,0,11,9;-;-","lines"],["P:0,0,3,2;0,3,11,10;-;-","size"],
  ["P:0,0,4,1;0,3,11,10;-;-","size"],["P:17,0,4,2;0,3,11,10;-;-","bounds"],
  ["B:-;0,0,20,20;-;-","invalid"],["A:-;0,0,20,20;-","invalid"],
  ["P:000,0,20,3;0,3,20,17;-;-","invalid"],["P:-;0,0,20,20,0;-;-","invalid"]
])assert.equal(mod.panelError(raw),problem,raw);
assert.deepEqual(mod.collisions(mod.decode(bad)),[true,true,true,true]);
assert.deepEqual(mod.collisions(mod.decode(full)),[false,false,false,false]);
assert.deepEqual(mod.adjust([2,3,15,11],1,0,99),[5,3,15,11]);
assert.deepEqual(mod.adjust([2,3,15,11],1,3,-99),[2,3,15,10]);
assert.deepEqual(mod.adjust([2,3,15,11],3,2,-99),[2,3,4,11]);
assert.deepEqual(mod.adjust([2,3,15,11],3,1,-99),[2,0,15,11]);
const sign={entityIndex:1,entityVersion:2,panelLayout:full,ads:["","B.png",""]};
let local=null;
const draft=()=>mod.boardDraft(sign,local,x=>local=x);
draft().setDraft(bad); draft().apply();assert.deepEqual(calls,[]);
draft().setDraft(thin);draft().setAds(["A.png","","C.png"]);draft().apply();
assert.deepEqual(calls.splice(0),[["dynamicBoard","setPanels",thin],["dynamicBoard","setAds","A.png","","C.png"]]);
sign.panelLayout=thin;sign.ads=["A.png","","C.png"];
assert.equal(draft().dirty,false);
console.log("T7: 20 x 20 panel format, boundaries, four intersecting areas, limits and independent ad readback passed");
// Mouse sequences run in areas.cjs. Preset and style interactions run in
// pick-fixes.cjs and studio.cjs with real React DOM and native binding spies.
for(const kind of ["A","P","H"])for(const i of [0,1,2,3]){
 const raw=kind+mod.layouts[i].slice(1);
 assert.equal(mod.panelError(raw),"");
 assert.equal(mod.encode(kind,mod.decode(raw)),raw);
}
