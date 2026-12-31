// Snapshot-shaped data. No game data, services or user settings.
module.exports=function demo({kind=0,step=1,editing=false,existing=false,menu=step===1,chosen=!menu&&!existing,again=false,gone=false,mount=2,size=1,lang=1,serial=1,full=false,empty=false,long=false,placed=editing||step>2,over=false}={}){
 const labels=lang<=2?["中央站","市立医院","北广场","艺术中心","东门","博物馆"]:["Central","Hospital","North","Arts","East","Museum"];
 const colors=["#111A25","#F3F6FA","#112754","#175035","#201910","#F2EDD7"];
 const presets=colors.map((bg,i)=>({bg,text:i===1||i===5?"#133033":i===4?"#FFCA4A":"#F0FBFF",header:i===4?"#845022":"#207DA8",isBuiltIn:i!==5,
  name:(lang<=2?["极简暗黑","瑞士白牌","轨交蓝白","城际绿白","琥珀点阵","燕麦米白"]:["Dark","Swiss","Transit","Express","Amber","Oat"])[i]}));
 const targets=labels.slice(0,empty?0:full?6:2).map((name,i)=>({name,armKey:"arm-"+i,tier:i,dirLabel:["↑","←","→"][i%3],customLabel:long?"A".repeat(61):"",
  distance:over&&i===0?"1.2 km":(320+i*102)+" m",straightDistance:over&&i===0?"1.1 km":(300+i*89)+" m",isRoadDistance:true,
  isOutOfRange:over&&i===0,useCustom:false,bgColor:"#0F131A",textColor:"#F8FAFC",distanceColor:"#CBD5E1",pattern:0}));
 const rows=labels.slice(0,empty?0:full?6:3).map((dest,i)=>({dest,line:"M"+(i+1),routeIndex:i+4,routeVersion:5,hasCustomOverride:false,color:"#237DA4",status:"运行中"}));
 const stops=labels.slice(0,empty?0:full?6:3).map((name,i)=>({name,kind:i%2?"公交":"地铁",entityIndex:i+21,entityVersion:8,dist:(i+1)*44+" m",routes:2,isBound:i===0}));
 const infoBoard=!kind?null:{rows,hasBoundStop:!empty,isAutoMode:false,stationName:labels[0],customStationName:"",transportMask:15,stopCount:empty?0:1,
  candidateSnapshotVersion:36,boundTargets:stops.slice(0,1),nearbyCandidates:stops.slice(1)};
 const shape={streetShape:1,panelShape:0,standStyle:0,showFrame:true};
 const sign={...shape,entityIndex:31,entityVersion:8,mode:kind,size,mount:kind?mount:0,targets:kind?[]:targets,infoBoard,elevationOffset:0,supportExtension:0,font:"Default",textScale:1,textAlign:0,textFlags:0,
  clockOptions:0,clockColor:"#FFFFAA",boardLanguage:0,alternateRows:false,oddRowColor:"#153469",evenRowColor:"#224077",bgMode:0,pngFitMode:0,bgPng:"",overlayAlpha:.5,
  bgColor:"#101C2C",primaryColor:"#F0FBFF",secondaryColor:"#B7CBD9",frameColor:"#264155",frameFinish:0,pattern:0,scrollPattern:0,streetLayout:0,overflowMode:0,playbackMode:0,pageSpeed:5,
  poster1:"",poster2:"",poster3:"",panelLayout:"H:0,0,20,4;0,4,14,14;0,18,20,2;14,4,6,14",autoSingle:false,stationProfile:"",ads:["","",""],layoutPreset:0,headerBgColor:"#143762",headerTextColor:"#F0FBFF",accentColor:"#FFCB00",scrollBgColor:"#122742",scrollTextColor:"#F0FBFF",
  fixedRowCount:0,effectiveFixedRows:4,linePages:1,previewSlots:4,lightBackground:false,maxFixedRows:6,enableScrollZone:true,headerSubtitle:"",scrollNotice:"",emissive:1};
 const flow={step,menu,chosen,reached:editing?4:placed?Math.max(3,step):step,placed,editing,existing,again,kind,canUndo:editing,gone,dragging:false,left:false,snapped:true,problem:"",
  index:placed?31:0,version:placed?8:0,session:1,revision:serial,back:step===1?"close":editing?["","close","dropmove","reselect","tostep3"][step]:["","close","tostep1","tostep2","tostep3"][step]};
 const values={flowJson:JSON.stringify(flow),selectedSignJson:JSON.stringify(placed?sign:null),activeMode:[0,0,existing?0:placed?5:kind+1,kind?4:3,6][step],
  draftValues:JSON.stringify([0,1.5,-.05,15,1,1,kind&&mount===1?0:1]),availablePresetsJson:JSON.stringify(presets),appearanceJson:JSON.stringify(shape),
  uiLanguage:lang,placementMount:kind?mount:0,placementSize:size,availableFontsJson:'["Default","Font.otf"]',availableBgsJson:'["Central.png","Metro.png"]',isToolActive:true};
 return {sign,flow,values};
};
