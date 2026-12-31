const assert=require("node:assert/strict"),{run,bundle}=require("./browser.cjs");
const inspect=require("./columns.cjs"),demo=require("./demo.cjs"),prepare=require("./steps3-fixture.cjs");
module.exports=function suite(extra){
 const assets=bundle(),langs=Array.from({length:12},(_,i)=>i+1);
 let count=0;
 for(const size of [[1920,1080],[1920,1200],[2560,1600],[1440,1080],[1280,720],[3840,2160],[1728,1080],[2560,1080],[1620,1080],[1280,1024]]){
   const r=run((extra?"more-":"full-")+size.join("-"),inspect,{size,langs,extra,demo:String(demo),prepare:String(prepare)},false,size,assets);
   console.log(size,r.screens,"screens",r.controls,"controls",r.texts,"texts",r.align,"alignment checks",r.columns,"slots",r.previews,"previews",r.tooltips,"tips",r.worst,"max",r.count,"faults",r.faults.slice(0,4));
   assert.equal(r.screens,extra?12*extra.reduce((n,e)=>n+(e.onlyBoard?1:2),0):12*24);
   assert(r.columns&&r.previews&&r.align&&r.controls);
   if(!extra&&size[0]===1440)assert.equal(r.tooltips,24);
   count+=r.count;
 }
 assert.equal(count,0);
};
if(require.main===module)module.exports();
