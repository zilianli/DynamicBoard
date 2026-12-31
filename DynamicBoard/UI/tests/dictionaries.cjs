// Node-only. Read the production AST rather than a separately maintained list of labels.
const fs=require("node:fs"),path=require("node:path"),ts=require("typescript"),assert=require("node:assert/strict");
const root=path.resolve(__dirname,"../src");
const languages=["zhHant","de","fr","it","es","pt","ja","ko","pl","ru"];
const used=new Map(),tokens=v=>(v.match(/\{\d+\}/g)||[]).sort().join(",");
const read=file=>ts.createSourceFile(file,fs.readFileSync(path.join(root,file),"utf8"),ts.ScriptTarget.Latest,true,
  file.endsWith(".tsx")?ts.ScriptKind.TSX:ts.ScriptKind.TS);
function each(file,fn){
  const src=read(file);
  assert.equal(src.parseDiagnostics.length,0,file+": parse failure");
  (function visit(node){fn(node);ts.forEachChild(node,visit);})(src);
}
const testable=name=>/\.tsx?$/.test(name) && !/\.d\.ts$/.test(name);
const files=fs.readdirSync(root).filter(testable).concat(fs.readdirSync(path.join(root,"mods")).filter(testable).map(f=>"mods/"+f));
assert(files.includes("bindings.ts") && files.includes("mods/steps.ts") && files.includes("mods/useBoardEditor.ts"));
for(const file of files) each(file,node=>{
  if(file==="bindings.ts" && ts.isVariableDeclaration(node) && node.name.getText()==="labels"){
    for(const item of node.initializer.properties)used.set(item.initializer.text,item.name.text);
  }
  if(!ts.isCallExpression(node) || !/^trf?$/.test(node.expression.getText()))return;
  const [zh,en]=node.arguments;
  if(!ts.isStringLiteralLike(en)){
    assert.equal(file,"bindings.ts",file+": "+node.getText());
    return;
  }
  assert(ts.isStringLiteralLike(zh),file+": "+node.getText());
  assert.equal(tokens(zh.text),tokens(en.text),file+" original placeholders "+en.text);
  used.set(en.text,zh.text);
});
assert(used.size>0);
const absent={},errors=[];
for(const lang of languages){
  const data=new Map();
  each("lang/"+lang+".ts",node=>{
    if(!ts.isPropertyAssignment(node))return;
    assert(ts.isStringLiteralLike(node.name) && ts.isStringLiteralLike(node.initializer),node.getText());
    const key=node.name.text,value=node.initializer.text;
    if(data.has(key))errors.push(lang+" duplicate "+key);
    data.set(key,value);
    if(tokens(key)!==tokens(value))errors.push(lang+" placeholder mismatch "+key);
    if(lang!=="ja" && lang!=="zhHant" && /\p{Script=Han}/u.test(value))errors.push(lang+" untranslated "+key);
    if(!used.has(key))errors.push(lang+" unused "+key);
  });
  for(const [key,zh] of used)if(!data.get(key)?.trim()){
    absent[key]=zh;errors.push(lang+" missing "+key);
  }
}
if(process.argv.includes("--missing"))console.log(JSON.stringify(absent,null,1));
else if(process.argv.includes("--keys"))console.log(JSON.stringify([...used.keys()]));
else{
  if(errors.length)console.error(errors.join("\n"));
  assert.equal(errors.length,0,"Missing, obsolete, duplicate or malformed UI entries");
  console.log(files.length+" TS/TSX sources, "+used.size+" translated strings in "+languages.length+" dictionaries. No missing, duplicate, unused or invalid placeholders.");
}
