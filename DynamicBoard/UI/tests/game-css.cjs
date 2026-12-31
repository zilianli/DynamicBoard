// Gameface discards unsupported selectors (including the other branches of
// a comma rule) and unsupported declarations. Use the same gate for fixtures
// and the final webpack output, never masking a violation in the latter.
const pc=require("postcss"),fs=require("node:fs"),path=require("node:path"),assert=require("node:assert/strict");
const pseudos=new Set(["first-child","last-child","nth-child","only-child","root","hover","focus","active"]);
function scan(css){
 const sheet=pc.parse(css),issues=[];
 sheet.walkDecls(d=>{
   if(/^(outline(?:-.*)?|object-fit)$/i.test(d.prop)||/\b(?:min|max|clamp)\s*\(|url\(\s*["']?data:/i.test(d.value)){
     issues.push(d.prop+" "+d.value.slice(0,60));d.remove();
   }
 });
 sheet.walkRules(r=>{
   const ps=r.selector.replace(/\[[^\]]*\]/g,"").match(/::?[\w-]+/g)||[];
   if(ps.some(p=>!pseudos.has(p.slice(1)))){issues.push(r.selector);r.remove();}
 });
 return {css:sheet.toString(),issues};
}
module.exports={scan};
if(require.main===module){
 const sample=scan(".a:hover,.b:disabled{color:red}.c:focus{outline:0;object-fit:cover;width:max(1px,1rem);color:blue}.d:not(.x){border:0}.e[disabled]{width:clamp(1px,2rem,3px);height:min(2rem,3rem);color:green}");
 assert.equal(sample.issues.length,7);assert.equal(sample.css,".c:focus{color:blue}.e[disabled]{color:green}");
 const file=process.argv[2]||path.resolve(__dirname,"../build/DynamicBoard.css");
 const raw=fs.readFileSync(file,"utf8"),{issues}=scan(raw);
 const mods=path.resolve(__dirname,"../src/mods");
 for(const name of fs.readdirSync(mods).filter(n=>n.endsWith(".tsx"))){
   const text=fs.readFileSync(path.join(mods,name),"utf8");
   for(const decl of text.match(/\b(?:outline[A-Za-z]*|objectFit)\s*:/g)||[])issues.push(name+" inline "+decl);
 }
 console.log(file,issues.length,"unsupported rules or declarations",issues);
 assert.equal(issues.length,0);assert.match(raw,/\[disabled\]/);
 assert.match(raw,/:focus\s*{[^}]*border-color:\s*#ffcb00/i);
 console.log("PASS: Gameface CSS and removal fixture");
}
