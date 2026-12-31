const fs=require("node:fs"),path=require("node:path"),{spawnSync}=require("node:child_process");
const tests={
 runtime:["game-exports","preset-runtime","right-labels"],
 test:["appearance","steps","pick","editor","glyphs","text-nodes","board-import"],
 layout:["template-events","bar","layout","entry","escape","position","areas","pick-fixes","views","last-views","interaction","steps3","studio","menu","hover","fields","covers","scroll","reveal"]
};
const group=process.argv[2];
if(!tests[group])throw Error("Expected test, layout or runtime");
const id=new Date().toISOString().replace(/[:.]/g,"-")+"-"+group;
const folder=path.resolve(process.env.DB_TEST_DIR||path.resolve(__dirname,"../../../artifacts/DynamicBoard-steps-13"),"logs");
fs.mkdirSync(folder,{recursive:true});
for(const test of tests[group]){
 const file=path.join(__dirname,test+".cjs");
 const result=spawnSync(process.execPath,[file],{encoding:"utf8",windowsHide:true,timeout:360000,maxBuffer:16*1024*1024});
 const msg=[result.stdout,result.stderr,result.error?.stack,"exit "+result.status].filter(Boolean).join("\n")+"\n";
 const log=id+"-"+test+".log";
 fs.writeFileSync(path.join(folder,log),msg,{flag:"wx"});
 console.log(log);
 process.stdout.write(msg);
 if(result.status!==0 || result.error)process.exit(1);
}
console.log(tests[group].length+" "+group+" commands passed");
