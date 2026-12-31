const assert=require("node:assert/strict"),fs=require("node:fs"),ts=require("typescript");
const actions=[],bindings=new Proxy({tr:(zh,en)=>en,trf:(_,en,n)=>en.replace("{0}",n),dbActions:new Proxy({},{get:(_,key)=>(...args)=>actions.push([key,...args])})},{get:(t,k)=>t[k]});
const file=__dirname+"/../src/mods/steps.ts";
assert(fs.existsSync(file),"the production four-step decision module must exist");
const rules={};
new Function("exports","require",ts.transpileModule(fs.readFileSync(file,"utf8"),{compilerOptions:{module:ts.ModuleKind.CommonJS,target:ts.ScriptTarget.ES2020}}).outputText)(rules,()=>bindings);
const {mainButton,tier,barWidths,backText,mainGate}=rules;
assert.equal(Object.keys(barWidths).length,12);
for(const k in barWidths)for(let i=0;i<4;i++){
  const w=barWidths[k];
  assert.equal(tier(w[i],w),i);
  assert.equal(tier(w[i]-1,w),Math.min(i+1,3));
}
for(const [back,meaning] of Object.entries({menu:"menu",close:"close",tostep1:"menu",tostep2:"place again",tostep3:"back to step 3",dropmove:"cancel move",reselect:"pick another sign",canceldrag:"cancel drag"}))
  assert(backText(back).endsWith(meaning),back);
let cases=0;
function check(f,board,count,overlap,text,call){
  const main=mainButton(f,board,count,overlap);
  assert.equal(main.text,text);
  assert.equal(!!main.go,!!call);
  main.go?.();assert.deepEqual(actions.splice(0),call?[call]:[]);cases++;
}
for(const b of [true,false]){
  check({step:1,menu:true},b,0,false,"Choose a type");
  check({step:1,placed:true,menu:true,editing:true},b,0,false,"Choose a type");
  assert.deepEqual(rules.stepNames(b),["Type","Place","Style","Position"]);
  assert.deepEqual(rules.menuNames(),["Street","Board","Edit"]);
  check({step:2,existing:true},b,0,false,"Click a sign on the map");
  check({step:2},b,0,false,b?"Click near a stop":"Click beside a road");
  check({step:3,placed:true},b,0,false,"Adjust position",["nextStep"]);
  check({step:4},b,0,false,"Finish sign",["nextStep"]);
  check({step:4,problem:"outside"},b,0,false,"Adjust position first");
  for(const step of [3,4]){
    const f={step,placed:true,editing:true};
    check(f,b,0,false,"Finish sign",["nextStep"]);
    check(f,b,0,true,"Fix overlapping areas");
    check(f,b,2,true,"Shorten 2 texts");
    check({...f,dragging:true},b,0,false,"Release the handle");
  }
}
const gate=mainGate();
let now=100;
const old=gate.enter("city1/1",now);
assert(!gate.ready(old,349));assert(gate.ready(old,350));assert(gate.ready(old,351),"an invalidated save callback must leave the button available");
assert(!gate.accept(old,349));assert(gate.accept(old,350));assert(!gate.accept(old,351));
assert(!gate.accept(gate.enter("city1/1",900),1200),"slow reply");
const fit=gate.enter("city1/2",1200);
assert(!gate.accept(old,1600));assert(gate.accept(fit,1600));
const fresh=gate.enter("city1/1",2000);
assert(!gate.accept(old,2300));assert(gate.accept(fresh,2300));
console.log(cases,"main actions, 12 tier tables, 8 Back actions and single-shot 250ms guard passed");
