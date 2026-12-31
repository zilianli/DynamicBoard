const fs=require("node:fs"),path=require("node:path"),postcss=require("postcss");
function names(file){
 const css=postcss.parse(fs.readFileSync(file,"utf8")), names=new Set();
 css.walkRules(r=>{ for(const [,name] of r.selector.matchAll(/\.([\w-]+)/g))names.add(name); });
 if(!names.size)throw new Error("no classes: "+file);
 return names;
}
const [board,ic]=process.argv.slice(2).map(names);
const collisions=[...board].filter(n=>ic.has(n));
const bad=(set,prefix)=>[...set].filter(n=>!n.startsWith(prefix)||!/_[-\w]{5}$/.test(n));
const a=bad(board,"DynamicBoard_"),b=bad(ic,"Interchange_");
console.log({board:board.size,ic:ic.size,collisions,unprefixed:[a.length,b.length],examples:[...a.slice(0,2),...b.slice(0,2)]});
if(collisions.length||a.length||b.length)process.exitCode=1;
