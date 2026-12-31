// node tests/glyphs.cjs — read only the installed game's Noto Sans cmaps.
const fs=require("node:fs"),path=require("node:path"),assert=require("node:assert/strict");
const install=process.env.CSII_INSTALLATIONPATH;
assert(install,"Missing CSII_INSTALLATIONPATH. The game's Noto Sans fonts are required.");
const dir=path.join(install,"Cities2_Data/Content/Game/UI/Fonts");
assert(fs.existsSync(dir),"Game font directory missing: "+dir);
const fonts=fs.readdirSync(dir).filter(f=>/^NotoSans.*\.ttf$/i.test(f));
assert(fonts.length,"No Noto Sans fonts found in "+dir);

// Adapted from the reviewer's glyphs.cjs. Accept only Unicode mappings with
// nonzero glyph IDs, including the idDelta adjustment in format 4.
function readFont(name){
    const b=fs.readFileSync(path.join(dir,name)),u16=i=>b.readUInt16BE(i),u32=i=>b.readUInt32BE(i);
    let table;
    for(let i=0;i<u16(4);i++){
        const rec=12+16*i;
        if(b.toString("ascii",rec,rec+4)==="cmap")table=u32(rec+8);
    }
    assert(table,"Missing cmap in "+name);
    const maps=[];
    for(let i=0;i<u16(table+2);i++){
        const rec=table+4+8*i,platform=u16(rec),encoding=u16(rec+2);
        if(platform!==0 && !(platform===3 && [1,10].includes(encoding)))continue;
        const p=table+u32(rec+4);
        if(u16(p)===4){
            const n=u16(p+6)/2,end=p+14,start=end+2*n+2,delta=start+2*n,range=delta+2*n;
            maps.push(c=>{
                if(c>0xffff)return false;
                for(let j=0;j<2*n;j+=2){
                    if(c>u16(end+j))continue;
                    const first=u16(start+j);
                    if(c<first)return false;
                    const offset=u16(range+j);
                    const glyph=offset?u16(range+j+offset+2*(c-first)):c;
                    return (!offset || glyph!==0) && ((glyph+u16(delta+j))&0xffff)!==0;
                }
                return false;
            });
        }else if(u16(p)===12){
            const n=u32(p+12);
            maps.push(c=>{
                for(let j=p+16;j<p+16+12*n;j+=12){
                    if(c<u32(j))return false;
                    if(c<=u32(j+4))return u32(j+8)+c-u32(j)!==0;
                }
                return false;
            });
        }
    }
    assert(maps.length,"No supported Unicode cmap in "+name);
    return c=>maps.some(has=>has(c));
}

// Preserve quoted text (including coui:// URLs) and source line numbers.
function stripComments(text){
    return text.replace(/"(?:\\[\s\S]|[^"\\])*"|'(?:\\[\s\S]|[^'\\])*'|\x60(?:\\[\s\S]|[^\x60\\])*\x60|\/\/[^\r\n]*|\/\*[\s\S]*?\*\//g,
        x=>x.startsWith("/")?x.replace(/[^\r\n]/g,""):x);
}
assert.equal(stripComments('"coui://a"/*x\nx*/"y"//z'),'"coui://a"\n"y"');
const src=path.resolve(__dirname,"../src");
const files=fs.readdirSync(src,{recursive:true}).filter(f=>/\.tsx?$/i.test(f));
for(const folder of ["Core","Systems","Components"]){
    for(const file of fs.readdirSync(path.resolve(src,"../../"+folder)))if(file.endsWith(".cs"))files.push("../../"+folder+"/"+file);
}
files.push("../../Mod.cs","../../Setting.cs");
assert(files.length>=30,"No source files found");
const locations=new Map();
for(const file of files){
    const code=stripComments(fs.readFileSync(path.join(src,file),"utf8").replace(/^\uFEFF/,""));
    for(const [i,line] of code.split(/\r\n?|\n/).entries()){
        for(const ch of line)if(ch!=="\t" && !locations.has(ch))locations.set(ch,file+":"+(i+1));
    }
}
console.log("Noto Sans fonts:",fonts.length,fonts.join(", "),"(Overpass excluded)");
console.log("Source files:",files.length,"distinct characters:",locations.size);
const coverage=fonts.map(readFont),missing=[];
for(const [ch,where] of locations){
    const cp=ch.codePointAt(0);
    if(!coverage.some(has=>has(cp)))missing.push(where+"  "+ch+" U+"+cp.toString(16).toUpperCase().padStart(4,"0"));
}
if(missing.length){
    console.error("Missing Noto Sans glyphs:",missing.length,"\n"+missing.join("\n"));
    process.exitCode=1;
}else console.log("PASS: all non-comment source characters covered by game Noto Sans fonts.");
