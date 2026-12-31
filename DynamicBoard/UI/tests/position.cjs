const assert=require("node:assert/strict"),{run}=require("./browser.cjs"),demo=require("./demo.cjs");
async function controls(b,cases){
 const {render,load,state,doc,calls,ReactDOM}=setup(window,b);
 const Panel=load("DynamicBoardPanel").DynamicBoardPanel,flush=ReactDOM.flushSync;
 const q=s=>doc.querySelector(s),all=s=>[...doc.querySelectorAll(s)];
 const check=(ok,msg)=>{if(!ok)throw Error(msg+" "+JSON.stringify(calls.slice(-4)));};
 const click=el=>{check(el,"missing control");flush(()=>el.click());};
 let ticket;
 function show({values,flow},extra={}){
  Object.assign(state,values,extra);
  ticket=JSON.stringify(["expectStep",flow.session,flow.revision,flow.index,flow.version]);
  render(Panel);calls.length=0;
 }
 function take(){
  const result=[];
  while(calls.length){
   check(JSON.stringify(calls.shift())===ticket&&calls.length,"missing or stale visit ticket");
   result.push(calls.shift());
  }
  return result;
 }

 // L-05: shortcuts now belong to the tool. Only toggles and a conditional reset stay in the bar.
 const placement=[];
 for(const sample of cases.place){
  for(const on of [false,true]){
   show(sample,{snapRoadEdge:on,allowAnarchy:on,underground:on,
    flowJson:JSON.stringify({...sample.flow,hasOffsets:on})});
   click(q("[data-step='2']"));
   check(!q("[data-work],[data-axis],[data-preview-axis]"),"placement panel still visible");
   const toggles=all("[data-strip] [data-toggles] button");
   check(toggles.length===3,"placement toggles");
   for(const button of toggles){
    check(button.getAttribute("aria-pressed")===String(on),"toggle state");
    click(button);
   }
   const reset=q("[data-strip] [data-reset]");
   check(!!reset===on,"reset visibility");
   if(reset)click(reset);
   placement.push(take());
  }
  state.flowJson=JSON.stringify({...sample.flow,hasOffsets:false});render(Panel);
  check(!q("[data-reset]"),"reset not hidden after offsets cleared");
 }
 click(q("[data-help]"));
 click(q('[data-guide-topic="1"]'));
 const help=q("[data-instructions]").textContent;
 for(const label of ["PgUp","PgDn","Shift","Alt","滚轮","旋转","前后"])check(help.includes(label),"missing shortcut "+label);
 click(q("[data-help]"));

 // L-06: press every button in visual order so swapping two handlers is a failure.
 const actions=[];
 for(const [i,sample] of cases.adjust.entries()){
  const support=i!==1,hold=support&&i!==3;
  show(sample,{draftValues:JSON.stringify([1,2,3,15,1.2,+hold,+support,8.5])});
  check(!q("[data-turn-step],[data-move-step],[data-reset],[data-toggles]"),"legacy selectors or placement controls");
  check(q("[data-position]").textContent.includes("8.50 m"),"total height missing");
  check(all("[data-axis]").length===4,"axis count");
  for(let axis=0;axis<4;axis++){
   const row="[data-axis='"+axis+"']",fields=all(row+" button, "+row+" input");
   check(fields.length===5&&fields[2].tagName==="INPUT","axis "+axis+" value must be centered");
   check(fields[2].value===["1.00 m","2.00 m","3.00 m","15°"][axis],"G-04 value and unit must be one text run "+axis);
   check(!fields[2].hasAttribute("placeholder"),"G-02 native hint still present");
   const buttons=all(row+" button");
   const labels=axis===3?["−15°","−5°","+5°","+15°"]:["−1 m","−10 cm","+10 cm","+1 m"];
   check(buttons.map(el=>el.textContent).join()===labels.join(),"button labels and order "+axis);
   buttons.forEach(click);
  }
  click(q('[data-five="-5"]'));click(q('[data-five="5"]'));
  const toggle=q("[data-support]");
  check(toggle.disabled===!support&&toggle.getAttribute("aria-pressed")===String(hold),"support availability");
  click(toggle);click(q("[data-zero]"));click(q("[data-resnap]"));
  actions.push(take());
 }

 const set=Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype,"value").set;
 function type(axis,values,key){
  const input=q("[data-axis='"+axis+"'] input");
  const original=input.value;
  flush(()=>input.focus());
  const hint=()=>input.parentElement.querySelector("[data-field-hint]");
  check(input.value===""&&hint()?.textContent===original,"pre-edit value hint");
  for(const text of values)flush(()=>{
   set.call(input,text);input.dispatchEvent(new Event("input",{bubbles:true}));
  });
  check(!hint()&&input.value===values.at(-1),"typed value obscured or not numeric");
  flush(()=>input.dispatchEvent(new KeyboardEvent("keydown",{key,cancelable:true,bubbles:true})));
  check(doc.activeElement!==input,"input retained focus");
  check(input.value===original&&!hint(),"unit not restored on blur");
  return take();
 }
 const typed=[
  type(0,["-1.236"],"Enter"),
  type(1,["1,25","-","3.5"],"Escape"),
  type(2,["0.014"],"Escape"),
  type(3,["-12.8","4.2"],"Escape")
 ];
 return {placement,actions,typed};
}
const samples=step=>[0,1,2,3].map(mount=>demo({step,kind:mount?1:0,mount,serial:step*10+mount}));
const {placement,actions,typed}=run("position",controls,{place:samples(2),adjust:samples(4)});
assert.equal(placement.length,8);
for(const [i,ops] of placement.entries()){
 const on=i%2===1;
 assert.deepEqual(ops,[["setSnapRoadEdge",!on],["setAllowAnarchy",!on],["setUnderground",!on],
  ...(on?[["resetPreviewOffsets"]]:[])]);
}
assert.equal(actions.length,4);
for(const [i,ops] of actions.entries()){
 const expected=[];
 for(let axis=0;axis<4;axis++)for(const delta of axis===3?[-15,-5,5,15]:[-1,-.1,.1,1]){
  expected.push(["setDraftValue",axis,delta,true]);
 }
 expected.push(["setDraftValue",1,-5,true],["setDraftValue",1,5,true]);
 if(i!==1)expected.push(["toggleSupport"]);
 expected.push(["resetDraftPosition"],["goStep",2]);
 assert.deepEqual(ops,expected,"draft controls mount "+i);
}
const absolute=(axis,values)=>[["setTextInputFocused",true],...values.map(v=>["setDraftValue",axis,v,false]),["setTextInputFocused",false]];
assert.deepEqual(typed,[absolute(0,[-1.24]),absolute(1,[1.25,2,3.5,2]),absolute(2,[.01,3]),absolute(3,[-13,4,15])]);
console.log("L-05/06 passed: 4 mounts, placement bar/toggles/conditional reset/help, 16 deltas, typed cm and degrees, Enter/Esc, 5 m, support, reset all and resnap");
