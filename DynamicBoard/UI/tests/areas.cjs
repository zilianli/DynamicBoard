function measure(ui,o){
  const {d,win,flush,calls,r,q,all,rect,check,btn,start}=ui;
  const writes=start(o.lang,1,"layout",{size:o.portrait?3:1});
  const initial=ui.editor.layout.draft,grid=q("[data-board-grid]"),bounds=rect(grid);
  check(Math.abs(bounds.height-256*ui.u)<=1,"grid must occupy the left preview");
  check(all("[data-box]").length===4,"grid areas");
  check(q("[data-capacity]")?.textContent.includes(String(ui.editor.current.previewSlots)),"row capacity from selected sign");
  for(const box of all("[data-box]")){
    const a=rect(box),label=rect(box.querySelector("span"));
    check(label.left>=a.left-1&&label.right<=a.right+1&&label.top>=a.top-1&&label.bottom<=a.bottom+1,"area caption");
    check(box.contains(d.elementFromPoint(a.left+a.width/2,a.top+a.height/2)),"grid hit "+box.dataset.box);
  }
  const mouse=(el,type,x,y,button=0)=>flush(()=>el.dispatchEvent(new win.MouseEvent(type,{button,clientX:x,clientY:y,bubbles:true,cancelable:true})));
  for(const stop of ["Escape","right","leave","blur","no motion","up"]){
    const handle=q("[data-resize]"),a=rect(handle),x=a.left+3,y=a.top+3;
    mouse(handle,"mousedown",x,y);
    const dx=stop==="no motion"?0:bounds.width/20;
    mouse(win,"mousemove",x-dx,y);
    check(!writes.length,"premature write");
    if(stop==="Escape")flush(()=>win.dispatchEvent(new win.KeyboardEvent("keydown",{key:"Escape",bubbles:true,cancelable:true})));
    if(stop==="right")mouse(win,"mousedown",x,y,2);
    if(stop==="leave")mouse(grid,"mouseleave",x-dx,y);
    if(stop==="blur")flush(()=>win.dispatchEvent(new win.Event("blur")));
    mouse(win,"mouseup",x-dx,y);
    mouse(win,"mouseup",x-dx,y);
    check(writes.length===(stop==="up"?1:0),"cancel/resize "+stop);
  }
  check(writes.pop()===initial.replace("14,14;","13,14;"),"one cell resize");
  btn('[data-nudge="2:-1"]');
  check(writes.pop()===initial.replace("14,14;","12,14;"),"one cell nudge");
  const ad=q('[data-box="3"]'),a=rect(ad);
  mouse(ad,"mousedown",a.left+2,a.top+2);
  mouse(win,"mousemove",a.left+2,a.top+2+bounds.height/20);
  check(!writes.length&&all('[data-clash="true"]').length===2,"transient conflict");
  mouse(win,"mouseup",a.left+2,a.top+2+bounds.height/20);
  check(ui.editor.area===3&&writes.pop()===initial.replace("14,14;","12,14;").replace("14,4,6","14,5,6"),"moving selects and updates area");
  check(calls.filter(c=>c[0]==="setEditorBlocked").length===14&&calls.at(-1)[1]===true,"cancel and commit gates");
  check(q("[data-panel-error]")?.textContent,"missing conflict text");
  return r;
}
const {run,bundle}=require("./browser.cjs"),demo=require("./demo.cjs"),assert=require("node:assert/strict");
const assets=bundle(),inspect=require('./studio-fixture.cjs')(measure);
for(const portrait of [false,true])for(const size of [[1920,1080],[1440,1080],[1620,1080],[1280,1024],[2560,1600]]){
 const name="area-interaction-"+size.join("-")+"-"+Number(portrait);
 const report=run(name,inspect,{size,lang:portrait?4:1,portrait,demo:String(demo)},false,size,assets);
 console.log(name,report.checks,report.errors);assert.deepEqual(report.errors,[]);
}
