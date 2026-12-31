// Verify the actual webpack externals in a built MOD, without running the game
// or relying on the SDK declarations. Resolve identifiers in their lexical scope.
const ts=require("typescript"),path=require("node:path"),assert=require("node:assert/strict");
const files=require("node:fs"),{createHash}=require("node:crypto");
const root=process.env.CSII_INSTALLATIONPATH;
assert(root,"CSII_INSTALLATIONPATH is required to verify the installed game");
const game=path.join(root,"Cities2_Data/Content/Game/UI/index.js");
const mod=path.resolve(process.argv[2]||process.env.DB_PACKAGE||path.join(__dirname,"../build"),"DynamicBoard.mjs");
const apis=["cs2/ui","cs2/api","cs2/input","cs2/modding"];
const program=ts.createProgram([game,mod],{allowJs:true,noResolve:true,noLib:true,noEmit:true,target:ts.ScriptTarget.Latest});
const checker=program.getTypeChecker(),symbol=node=>checker.getSymbolAtLocation(node);
function walk(file,visit){
 const source=program.getSourceFile(file);
 assert(source,"Cannot read "+file);
 assert.equal(source.parseDiagnostics.length,0,"Cannot parse "+file);
 console.log(path.basename(file),"SHA-256",createHash("sha256").update(files.readFileSync(file)).digest("hex"));
 function scan(n){visit(n);ts.forEachChild(n,scan);}
 scan(source);
}
function member(n){
 if(ts.isPropertyAccessExpression(n))return n.name.text;
 if(ts.isElementAccessExpression(n)&&ts.isStringLiteralLike(n.argumentExpression))return n.argumentExpression.text;
}
const definitions=new Map(),published=new Map();
let hook=false;
walk(game,n=>{
 if(!ts.isCallExpression(n)||n.arguments.length!==2)return;
 const [target,table]=n.arguments;
 if(!ts.isObjectLiteralExpression(table))return;
 const method=member(n.expression);
 if(method==="defineProperties"&&target.text==="window"){
   for(const key of table.properties){
     const name=key.name?.text;
     if(!apis.includes(name))continue;
     const value=key.initializer.properties.find(p=>p.name?.text==="value")?.initializer;
     assert(value&&symbol(value),"Unknown global export format: "+name);
     published.set(name,symbol(value));
   }
 }else if(method==="d"&&ts.isIdentifier(target)){
   const id=symbol(target);
   if(!id)return;
   if(!definitions.has(id))definitions.set(id,new Set());
   for(const entry of table.properties)definitions.get(id).add(entry.name?.text);
 }else if(method==="add"&&target.text==="game-ui/common/hooks/use-scroll-controller.tsx"){
   hook=table.properties.some(p=>p.name?.text==="useScrollController");
 }
});
assert(hook,"useScrollController registration missing in game");
console.log("Registered hook: game-ui/common/hooks/use-scroll-controller.tsx / useScrollController");
const imports=new Map(),uses=new Map(apis.map(k=>[k,new Set()]));
function collect(node,api){
 const parent=node.parent;
 if(ts.isVariableDeclaration(parent)&&parent.initializer===node){
   if(ts.isIdentifier(parent.name)){
     const id=symbol(parent.name);assert(id,"Unresolved external "+api);imports.set(id,api);return;
   }
   if(ts.isObjectBindingPattern(parent.name)){
     for(const field of parent.name.elements){
       assert(!field.dotDotDotToken&&!field.propertyName?.expression,"Dynamic destructuring of "+api);
       uses.get(api).add((field.propertyName||field.name).text);
     }
     return;
   }
 }
 const name=member(parent);
 assert(name&&parent.expression===node,"Unrecognized or dynamic access to "+api+" at "+node.pos);
 uses.get(api).add(name);
}
walk(mod,n=>{
 if(ts.isElementAccessExpression(n)&&n.expression.text==="window"){
   assert(ts.isStringLiteralLike(n.argumentExpression),"Dynamic window lookup at "+n.pos);
   const api=member(n);
   if(api.startsWith("cs2/")){
     assert(uses.has(api),"Unchecked game external "+api);collect(n,api);
   }
 }else if(ts.isIdentifier(n)&&!ts.isDeclarationName(n)){
   const api=imports.get(symbol(n));if(api)collect(n,api);
 }
});
const missing=[];
for(const api of apis){
 const available=definitions.get(published.get(api));
 assert(available?.size,"Could not recover "+api+" exports from installed index.js");
 const taken=[...uses.get(api)].sort();
 console.log(api,"exports",available.size,"used",taken.join(", ")||"(none)");
 if(api==="cs2/ui")console.log("UI names:",[...available].sort().join(" "));
 for(const name of taken)if(!available.has(name))missing.push(api+"."+name);
}
assert(uses.get("cs2/ui").has("Scrollable")&&uses.get("cs2/input").size&&uses.get("cs2/api").size,"Incomplete externals scan");
assert.deepEqual(missing,[],"Game does not export "+missing.join(", "));
assert(uses.get("cs2/modding").has("getModule"),"Missing cs2/modding.getModule");
console.log("All four game namespaces verified.");
