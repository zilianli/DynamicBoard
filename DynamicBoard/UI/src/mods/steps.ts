import {dbActions,tr,trf,CoverFields} from "bindings";

export type Flow = {
  step:1|2|3|4; reached:number; placed:boolean; editing:boolean; existing:boolean; again:boolean;
  menu:boolean; chosen:boolean;
  back:string; canUndo:boolean; gone:boolean; dragging:boolean; index:number; version:number;
  hasOffsets?:boolean;presetCategory?:string;
  colors?:CoverFields & {bgColor:string;primaryColor:string;headerBgColor:string};
  feedback?:string; feedbackError?:boolean; backRequest?:number; kind:number; left:boolean; session:number; revision:number; problem:string; snapped:boolean;
};
export type Main = {text:string; go?:()=>void};
export function mainButton(f:Flow, board:boolean, tooLong:number, overlap:boolean):Main {
  if(f.step===1)return {text:tr("先选一种","Choose a type")};
  if(f.step===2 && f.existing)return {text:tr("在地图上点一块","Click a sign on the map")};
  if(tooLong)return {text:tooLong===1?tr("缩短 1 处文字","Shorten 1 text"):trf("缩短 {0} 处文字","Shorten {0} texts",tooLong)};
  if(overlap)return {text:tr("调整重叠的分区","Fix overlapping areas")};
  if(f.dragging)return {text:tr("松开拖柄","Release the handle")};
  if(f.problem && f.step===4)return {text:tr("请调整位置","Adjust position first")};
  if(f.step===2)return {text:board?tr("在地图上点一处","Click near a stop"):tr("在地图上点一处路边","Click beside a road")};
  return {text:f.step===3&&!f.editing?tr("调位置","Adjust position"):tr("完成标牌","Finish sign"),go:dbActions.nextStep};
}
export function backText(back:string):string {
  switch(back) {
    case "tostep1":case "menu":return tr("右键：回到菜单","Right-click: back to menu");
    case "close":return tr("右键：关闭","Right-click: close");
    case "tostep2":return tr("右键：重新放","Right-click: place again");
    case "tostep3":return tr("右键：回第 3 步","Right-click: back to step 3");
    case "dropmove":return tr("右键：放弃移动","Right-click: cancel move");
    case "reselect":return tr("右键：换一块牌","Right-click: pick another sign");
    case "canceldrag":return tr("右键：取消拖动","Right-click: cancel drag");
    default:return "";
  }
}
export function menuNames(){
  return [tr("街牌","Street"),tr("信息牌","Board"),tr("编辑","Edit")];
}
export function stepNames(_board:boolean) {
  return [tr("选类型","Type"),tr("放位置","Place"),tr("样式排版","Style"),tr("细节位置","Position")];
}
export function prompt(f:Flow,snap:boolean,compact=false) {
  if(f.gone)return tr("这块牌已经不在了。","This sign no longer exists.");
  if(f.step===1)return tr("先选要做什么。","Choose what to do first.");
  if(f.step===2){
    if(f.existing)return tr("点一块已经放好的标牌。","Click a blue marker or sign to edit.");
    if(compact)return f.kind?tr("点站台或地面放牌。","Click near a stop"):tr("点路边放牌。","Click beside a road");
    return f.kind?tr("点站点旁的路边、墙面或空地。","Click a road, wall or open ground near a stop."):
      snap?tr("点一处路边，标牌会自动吸附。","Click beside a road. The sign snaps to it."):tr("点哪里就放在哪里。","Click where the sign should go.");
  }
  if(f.step===4)return compact?tr("拖动箭头调整位置。","Adjust position"):tr("拖动地图上的箭头，或在这里改数值。","Drag the arrows on the map, or change values here.");
  return f.kind?tr("点地图上的站点，加到牌面上。","Click stops on the map to add them."):tr("点地图上的车站或建筑，加到牌面上。","Click stations or buildings to add them.");
}

// A pending action stays consumed until a different revision is rendered.
export function mainGate(){
  let key="",serial=0,after=0,used=false;
  return {
    enter(next:string,now:number){
      if(key!==next){key=next;serial++;after=now+250;used=false;}
      return serial;
    },
    ready(ticket:number,now:number){return ticket===serial && !used && now>=after;},
    accept(ticket:number,now:number){
      if(ticket!==serial || used || now<after)return false;
      used=true;return true;
    },

  };
}
export type Widths=[number,number,number,number];
export function tier(avail:number,widths:Widths):0|1|2|3 {
  return avail>=widths[0]?0:avail>=widths[1]?1:avail>=widths[2]?2:3;
}
// Include the check mark or fold indicator, independent of the current step.
export const stepWidths:Record<number,Widths>={
  1:[104,104,104,104],2:[104,104,104,104],3:[98,104,104,116],
  4:[100,132,104,122],5:[104,122,102,122],6:[102,124,106,126],
  7:[104,120,106,126],8:[104,124,106,126],9:[104,112,116,124],
  10:[104,112,112,116],11:[104,128,110,126],12:[104,140,112,148]
};
// Shorten the hint before the right-click label. Never shrink a step or main action.
export const barWidths:Record<number,Widths>={};
for(const id in stepWidths){
  const fixed=stepWidths[id].reduce((a,b)=>a+b)+250+126+168;
  barWidths[id]=[fixed+500,fixed+370,fixed+216,fixed+90];
}
