// Synthetic equivalent of the published catalog. No city resources are used.
module.exports=function prepare(d,o){
 const stock=JSON.parse(d.values.availablePresetsJson);
 const names=["极简暗黑","瑞士白牌","轨交蓝白","城际绿白","琥珀点阵","搪瓷米白"];
 stock.forEach((x,i)=>x.name=names[i]);
 if(o.kind){
   for(const [country,region] of ["国铁","德国","法国","意大利"].entries())
     for(const [i,title] of ["门厅","站台","自动"].entries())
       stock.push({...stock[0],layoutPreset:5+country,category:"HPA"[i],name:region+" · "+title,bg:["#162445","#112754","#162445"][i],header:"#163450",isBuiltIn:true});
 }else for(let i=0;i<4;i++)stock.push({...stock[5],name:"Custom "+(i+1)});
 if(o.many)for(let i=0;i<22;i++)stock.push({...stock[5],name:"Item "+i});
 d.values.availablePresetsJson=JSON.stringify(stock);
 d.flow.colors={bgColor:stock[2].bg,primaryColor:stock[2].text,headerBgColor:stock[2].header,headerTextColor:"#F0FBFF",frameColor:"#264155"};
 d.flow.hasOffsets=!!o.offset;
 d.values.flowJson=JSON.stringify(d.flow);
 Object.assign(d.sign,{textScale:100,alternateRows:true,clockOptions:4+(32<<3)+(2<<9)+(80<<11)+(61<<18)});
 d.sign.targets.forEach((a,i)=>a.directionMode=i);
 if(o.detail){
   d.sign.layoutPreset=o.detail;d.sign.previewSlots=5;
   d.sign.scrollNotice="M1 · Central";
   d.sign.infoBoard.rows.forEach(row=>Object.assign(row,{portraitNext:"Central",portraitWait:"10+",status:"正在上下客"}));
 }
 if(o.poster)Object.assign(d.sign,{playbackMode:2,poster1:"W".repeat(48)+"|Central",poster2:"Station 2"});
 if(o.sample&&o.kind){d.sign.scrollNotice=o.lang<=2?"换乘通道直行 · 请照看好随身物品":"Central · M1";d.sign.previewSlots=5;}
 if(o.classic)d.sign.panelLayout="";
 if(o.placed||d.flow.placed)d.values.selectedSignJson=JSON.stringify(d.sign);
 return d;
};
