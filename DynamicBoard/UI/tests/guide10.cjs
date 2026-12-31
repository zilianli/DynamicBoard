// Standalone C-01..C-10 guide checks. No webpack output or game files needed.
const assert=require("node:assert/strict"),fs=require("node:fs"),path=require("node:path");
const mods=path.resolve(__dirname,"../src/mods");
for(const name of ["street","board","edit"]){
  const file="DynamicBoardGuide-"+name+".svg";
  assert.ok(fs.existsSync(path.join(mods,"icons",file)),file+" must ship as a prefixed SVG");
  const svg=fs.readFileSync(path.join(mods,"icons",file),"utf8");
  assert.match(svg,/viewBox="0 0 84 44"/);
  assert.doesNotMatch(svg,/<text|data:|<script|<foreignObject/i);
}
console.log("PASS menu: three standalone SVGs with the approved viewBox");
assert.ok(fs.existsSync(path.join(mods,"BoardGuide.tsx")),"C-01 expected an independent guide at all four steps");
const {render,load,modules}=require("./panel-fixture.cjs");
const {Instructions}=load("mods/BoardGuide.tsx"),{setLanguage}=modules.bindings;
const copy=new Set();
for(let language=1;language<=12;language++){
  setLanguage(language);
  for(let kind=0;kind<3;kind++){
    const html=render(Instructions,{flow:{step:2,back:"menu"},language,kind,close:()=>{}});
    assert.equal((html.match(/data-guide-topic=/g)||[]).length,5);
    assert.equal((html.match(/data-guide-kind=/g)||[]).length,3);
    assert.equal((html.match(/data-guide-step=/g)||[]).length,4);
    const text=html.replace(/<[^>]+>/g,"");
    assert.ok(!copy.has(text),"Untranslated guide "+language+" / "+kind);
    copy.add(text);
    if(language===1)for(const word of ["四步怎么做","鼠标和键盘","牌面和线路","注意事项","版本与设置","选类型","放位置","样式排版","细节位置"])
      assert.ok(text.includes(word),word);
    if(![1,2,9].includes(language))assert.doesNotMatch(text,/\p{Script=Han}/u);
  }
}
console.log("PASS guide: 12 languages × 3 sign types, 5 topics and 4 steps");

process.env.DB_TEST_DIR=path.resolve(__dirname,"../../../artifacts/DynamicBoard-steps-12/logs/guide-dom");
const {run}=require("./browser.cjs");
const guideCss=require("sass").compile(path.join(mods,"guide.module.scss")).css;
assert.deepEqual(require("./game-css.cjs").scan(guideCss).issues,[]);
assert.doesNotMatch(guideCss,/display:\s*grid|margin-left:\s*auto|clip-path/);

async function inspect(b,{sizes}){
  const report={screens:0,controls:0,settings:0,errors:[]};
  let title;
  function check(ok,msg){if(!ok)report.errors.push(title+" "+msg);}
  for(const [w,h] of sizes){
    const f=document.createElement("iframe");
    f.style.cssText="border:none;width:"+w+"px;height:"+h+"px";
    document.body.appendChild(f);
    const win=f.contentWindow,d=win.document,u=Math.min(w/1920,h/1080);
    d.open();d.write('<!DOCTYPE html><meta charset="utf-8"><style>'+b.css+'</style><body><div id="app"></div>');d.close();
    win.React=React;win.ReactDOM=ReactDOM;
    const {load,state,calls,render}=setup(win,b),q=s=>d.querySelector(s),all=s=>[...d.querySelectorAll(s)];
    // A sentinel version catches a copied example from the mock-up.
    load("mod.json").version="3.21.7";
    const {Instructions}=load("BoardGuide"),bindings=load("bindings");
    let closes=0;
    const shell=props=>React.createElement("div",{className:load("steps.module.scss").root,"data-small-height":u<1},
      React.createElement(Instructions,{...props,key:props.language+"-"+props.kind,close:()=>closes++}));
    const rect=n=>n.getBoundingClientRect(),approx=(a,b)=>Math.abs(a-b)<1;
    const pressed=el=>el.getAttribute("aria-pressed")==="true";
    const click=sel=>ReactDOM.flushSync(()=>q(sel).click());
    async function measure(){
      await d.fonts.ready;
      for(const img of all("img")){
        await img.decode().catch(()=>{});
        check(img.naturalWidth>0&&img.src.includes("DynamicBoard"),"missing "+img.src);
      }
      report.screens++;
      const page=q("[data-instructions]"),r=rect(page);
      check(approx(r.left,w*.04)&&approx(r.right,w*.96)&&approx(r.bottom,h-148*u)&&approx(r.height,290*u),"guide geometry");
      check(approx(rect(q("[data-guide-topic]")).width,172*u),"navigation width");
      for(const el of all("[data-instructions] *")){
        const a=rect(el),label=el.className+" "+el.textContent.slice(0,80);
        if(el.tagName==="BUTTON")report.controls++;
        check(a.left>=r.left-1&&a.right<=r.right+1&&a.top>=r.top-1&&a.bottom<=r.bottom+1,"out of bounds "+label);
        check(el.scrollWidth<=el.clientWidth+1&&el.scrollHeight<=el.clientHeight+1,"overflow "+label);
        if(el.children.length||!el.textContent)continue;
        const range=d.createRange();range.selectNodeContents(el);
        const lines=[...range.getClientRects()];
        check(new Set(lines.map(x=>Math.round(x.top))).size<=2,"third line "+label);
        for(const line of lines)check(line.left>=a.left-1&&line.right<=a.right+1,"clipped "+label);
      }
    }
    for(let language=1;language<=12;language++){
      bindings.setLanguage(language);
      state.uiLanguage=language;
      const flow={step:3,back:"tostep2"};
      for(let kind=0;kind<3;kind++){
        title=[w,h,language,"type",kind].join("/");
        render(shell,{language,kind,flow});
        check(pressed(q('[data-guide-kind="'+kind+'"]')),"wrong default type");
        check(all("[data-guide-step] img").length===4,"four illustrations");
        await measure();
      }
      click('[data-guide-kind="0"]');
      check(pressed(q('[data-guide-kind="0"]')),"switch type");
      check(q("[data-guide-step]").textContent.includes(load("steps").menuNames()[0]),"menu localization");
      for(let i=1;i<5;i++){
        title=[w,h,language,"topic",i].join("/");
        const sel='[data-guide-topic="'+i+'"]';
        click(sel);check(pressed(q(sel)),"topic selection");
        const text=q("[data-instructions]").textContent;
        if(i===1){
          const keys=all("[data-guide-key]");
          check(keys.length>=9&&keys[2].textContent.includes("Esc"),"controls in order");
          for(const str of ["15°","5°","Ctrl","20 cm","5 cm","2 cm","PgUp","PgDn","Alt","Shift",load("steps").backText(flow.back)])
            check(text.includes(str),"missing "+str);
        }
        if(i===2)check(all("[data-guide-subject] img").length===6&&text.includes("6"),"sign examples");
        if(i===3)check(all("[data-guide-warning]").length===4&&text.includes("ModsData/DynamicBoard"),"four warnings");
        if(i===4){
          check(text.includes("3.21.7"),"program version");
          for(const [attr,count,key] of [["language",13,"setUiLanguage"],["shadow",2,"setSignLighting"]]){
            const buttons=all("[data-guide-"+attr+"]");
            check(buttons.length===count,key);
            for(let n=0;n<buttons.length;n++){
              calls.length=0;
              ReactDOM.flushSync(()=>buttons[n].click());
              check(calls.length===1&&calls[0][0]===key&&calls[0][1]===n,"wrong action "+key+"/"+n);
              state[attr==="language"?"uiLanguageSetting":"signLighting"]=n;
              render(shell,{language,kind:2,flow});
              check(pressed(buttons[n]),"selection "+key+"/"+n);
              report.settings++;
            }
          }
        }
        await measure();
      }
      click('[data-guide-topic="0"]');
      check(pressed(q('[data-guide-kind="0"]')),"type was lost on return");
      q("[data-instructions]").dispatchEvent(new win.MouseEvent("mousedown",{bubbles:true,button:2}));
      check(closes===language,"right-click closes once");
    }
    f.remove();
  }
  return report;
}

const sizes=[[1440,1080],[1728,1080],[1920,1080],[1920,1200],[2560,1600],[2560,1080],[1280,720]];
const result=run("guide10",inspect,{sizes});
console.log({...result,errors:result.errors.slice(0,18)},result.errors.length,"errors");
assert.equal(result.errors.length,0);
assert.equal(result.screens,sizes.length*12*7);
assert.equal(result.settings,sizes.length*12*15);
