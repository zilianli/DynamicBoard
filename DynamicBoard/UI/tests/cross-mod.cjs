const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const [db,mr,ic,source]=process.argv.slice(2);
const read=f=>fs.readFileSync(f,'utf8');
const panel=read(source),scripts=[read(db+'/DynamicBoard.mjs'),read(ic+'/InterchangeMod.mjs')];
const ids=[...panel.matchAll(/\.id\s*=(?!=)\s*(.*?);/g)].map(m=>m[1]);
assert(ids.length>0&&ids.every(x=>x.startsWith('"mrc-')));
assert(!/setAttribute\(["']id|\bid\s*=\s*["'](?!mrc-)/.test(panel));
assert(scripts.every(s=>!s.toLowerCase().includes("mrc-")));
const images=d=>fs.readdirSync(d,{recursive:true}).filter(f=>/\.(svg|jpe?g|png|gif|webp)$/i.test(f)).map(f=>path.basename(f).toLowerCase());
const names=[mr,db,ic].map(images);
for(const a of names)assert(a.length);
assert(names[0].every(n=>n.startsWith("mountainrivercreator")&&!names[1].includes(n)&&!names[2].includes(n)));
console.log("A-03",ids,"other modules mrc- = 0, image counts MR DB IC",names.map(a=>a.length),"MR overlaps = 0");
const coords=p=>JSON.parse(read(path.join(p,"../coordinates.json")).replace(/^\uFEFF/,""));
const a=coords(db),b=coords(mr),data=[];
const fields=["step1","step2","step3","step4","line1","line2","rightText","undo","help","close","main"];
const pos=r=>[...r.steps,...r.lines,r.right,...r.buttons,r.main];
console.log("CSS pixels, left edges:",fields.join(" / "));
assert.equal(a.length,56);assert.equal(b.length,56);
for(const size of ["2560x1600","1920x1200"])assert.equal(a.filter(r=>r.width+"x"+r.height===size).length,8);
for(const item of a){
 const {width,height,step,help}=item;
 const match=b.filter(r=>r.width===width&&r.height===height&&r.step===step&&r.help===help);
 assert.equal(match.length,1);

 const ref=pos(a.find(r=>r.width===width&&r.height===height));
 const x=pos(item),y=pos(match[0]);
 const delta=Math.max(...x.map((v,i)=>Math.abs(y[i]-v)));
 assert.equal(x.length,fields.length);
 assert.equal(y.length,fields.length);
 for(const [i,key] of fields.entries()){
   assert(Number.isFinite(x[i])&&Number.isFinite(y[i])&&Math.abs(x[i]-y[i])<=1,
     [width,height,step,help,key,x[i],y[i]].join(" "));
 }
 assert(x.every((v,i)=>Math.abs(v-ref[i])<=1));
 assert(y.every((v,i)=>Math.abs(v-ref[i])<=1));
 data.push({width,height,step,help,fields,x,y,delta});
}
for(const d of data.filter(d=>d.step===1&&!d.help)){
 const xy=x=>x.map(v=>v.toFixed(3)).join(" / ");
 console.log('| '+d.width+'×'+d.height+' | '+xy(d.x)+' | '+xy(d.y)+' | '+Math.max(...data.filter(s=>s.width===d.width&&s.height===d.height).map(s=>s.delta)).toFixed(3)+' |');
}
console.log("A-09 / L-01 matched",data.length,"max",Math.max(...data.map(d=>d.delta)));
fs.writeFileSync(path.resolve(db,"../cross-coordinates.json"),JSON.stringify(data,null,2));
