const assert=require("node:assert/strict"),{run}=require("./browser.cjs");
async function measureBar(b,params){
 const {React,render,load,state,doc}=setup(window,b),s=load("steps.module.scss");
 doc.documentElement.style.fontSize="1px";
 const {StepBar}=load("StepBar"),rules=load("steps"),{setLanguage}=load("bindings");
 let level=0;
 const out={widths:{},peak:{},steps:{},mains:{},samples:0,faults:[]};
 const natural=node=>{const range=doc.createRange();range.selectNodeContents(node);return range.getBoundingClientRect().width;};
 rules.tier=()=>level;
 const styles=doc.createElement("style");
 styles.innerHTML="[data-bar]{width:2600px!important}[data-prompt]{flex-grow:0!important}[data-step]{flex-shrink:0!important}";
 doc.head.appendChild(styles);
 const editor={canUndo:true,flush:()=>{},undo:()=>{},current:{},flow:{}};
 function Screen({lang}){
   return React.createElement("div",{className:s.root},React.createElement(StepBar,{editor,language:lang,aspect:level<2?1.78:1.333,folded:false}));
 }
 await doc.fonts.ready;
 for(let lang=1;lang<=12;lang++){
   setLanguage(lang);
   const widths=out.widths[lang]=[],steps=out.steps[lang]=[0,0,0,0];
   let longest=0;
   for(level=0;level<4;level++){
     let max=0;
     for(const kind of [0,1])for(const [step,extra] of [[1,{menu:true}],[1,{back:"menu"}],[1,{editing:true,back:"menu"}],[1,{gone:true}],[2,{existing:true,back:"tostep1"}],[1,{left:true}],[2,{}],[2,{editing:true}],[2,{loose:true}],[3,{}],[3,{dragging:true}],[3,{editing:true}],[4,{}],[4,{editing:true}],[4,{overlap:true}],[4,{tooLong:12}],[4,{invalid:true}],[4,{dialog:"delete"}]]){
       const flow={kind,step,hasOffsets:step===2,placed:step>2||!!extra.editing,reached:4,back:extra.dragging?"canceldrag":extra.editing?step===2?"dropmove":step===4?"tostep3":"reselect":["","close","tostep1","tostep2","tostep3"][step],...extra};
       Object.assign(editor,{flow,tooLong:extra.tooLong,overlap:extra.overlap,invalid:extra.invalid,dialog:extra.dialog});
       state.snapRoadEdge=!extra.loose;render(Screen,{lang});
       const main=doc.querySelector("[data-main]"),r=main.getBoundingClientRect(),bar=doc.querySelector("[data-bar]");
       const back=bar.querySelector("[data-back]");
       if(back && natural(back)>back.clientWidth+1)out.faults.push([lang,"back",natural(back),back.textContent]);
       const total=r.right-bar.getBoundingClientRect().left+4;
       if(level===3 && total>max)out.peak[lang]=[step,Math.ceil(natural(bar.querySelector("[data-prompt]"))),bar.querySelector("[data-prompt]").textContent];
       max=Math.max(max,Math.ceil(total));out.samples++;
       const mw=Math.ceil(natural(main));
       if(mw>longest){longest=mw;out.mains[lang]=[mw,main.textContent];}
       if(mw>(level<2?232:202))out.faults.push([lang,"main",mw,main.textContent]);
       for(const el of bar.querySelectorAll("[data-step]")){
         const i=Number(el.dataset.step)-1,w=Math.ceil(natural(el));
         steps[i]=Math.max(steps[i],w);
         if(!params.calibrate && (w>el.clientWidth+1 || w>el.getBoundingClientRect().width-4+1))out.faults.push([lang,"step"+i,w,el.textContent]);
       }
     }
     widths.push(max);
     if(!params.calibrate && level>=2 && max>1325)out.faults.push([lang,"bar width",level,max]);
   }
 }
 return out;
}
const report=run("bar",measureBar,{calibrate:process.argv.includes("--calibrate")});
console.log(JSON.stringify(report.widths),report.samples,report.faults.length,"issues",report.faults.slice(0,4));
assert.equal(report.samples,12*2*4*18);assert.equal(report.faults.length,0);
