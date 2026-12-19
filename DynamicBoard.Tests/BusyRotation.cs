using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DynamicBoard.Components;
using DynamicBoard.Rendering;

namespace DynamicBoard.Tests
{
    internal static partial class Program
    {
        private static void TestBusyRotation()
        {
            var trace=File.ReadAllLines(Path.Combine(AppContext.BaseDirectory,"small221.csv"));
            Assert(trace.Length==45,"Missing committed QA220 rows");
            string dir=Path.Combine(Path.GetTempPath(),"DB221_"+Guid.NewGuid().ToString("N"));
            using(var fonts=new FontAssetManager(dir))
            {
                fonts.Initialize();
                var baker=new DynamicTextureBaker(fonts,null);
                baker.PixelSink=(p,w,h)=>{};
                var style=SignStyleData.CreateInfoBoardMinimalistDefault();
                style.PanelLayout="H:0,0,20,4;0,4,20,14;0,18,20,2;-";
                style.LayoutPreset=InfoBoardLayoutPreset.DynamicQueue;
                style.EnableScrollZone=1;
                style.FixedRowCount=0;
                style.PageSpeed=1;
                var names=new[]{"B1","B2","B4","M1","R1","T1"};
                var rows=new List<TransitLineDisplayRow>();
                DynamicTextureBaker.QueueRotation history=null;
                (int,int,int,TransitVehicleStatus) focus=default;
                float until=0;
                int lastPage=-1;
                int[] Bake(int page,float now,bool commit=true)
                {
                    baker.BakeInfoBoard("沃本",rows,true,BoardSize.Small,style,page,
                        previousFocus:focus,now:now,priorityUntil:page==lastPage?until:0f,rotation:history);
                    var result=baker.LastRowPlan.VisibleRows.Select(r=>r.rowIndex).ToArray();
                    Assert(result.Length==2 && result[0]!=result[1],"Repeated direction");
                    if(commit)
                    {
                        DynamicTextureBaker.QueueRotation.Commit(ref history,baker.RotationKeys,page,now,baker.RotationStop,baker.CurrentBoardingGroup);
                        focus=baker.QueueFocus;
                        until=baker.PriorityUntil;
                        lastPage=page;
                    }
                    return result;
                }
                void ReadRows(string input)
                {
                    rows.Clear();
                    foreach(var entry in input.Split(' '))
                    {
                        var r=entry.Split('/');
                        var status=(TransitVehicleStatus)Enum.Parse(typeof(TransitVehicleStatus),r[2]);
                        rows.Add(new TransitLineDisplayRow { RouteEntityIndex=Array.IndexOf(names,r[0])+1,
                            RouteEntityVersion=1,LineNumber=r[0],LegStart=int.Parse(r[1]),Status=status,
                            OriginDestination="始发 → 终点",StatusText=DynamicTextureBaker.GetDefaultStatusText(status) });
                    }
                }
                int pairedMs=0;
                var seen=new HashSet<string>();
                foreach(string line in trace)
                {
                    var parts=line.Split(',');
                    int page=int.Parse(parts[3]);
                    float t=int.Parse(parts[1])/1000f;
                    if(until>0 && until<t) Bake(lastPage,until);
                    ReadRows(parts[4]);
                    var pending=Bake(page,t,false);
                    var actual=Bake(page,t);
                    Assert(actual.SequenceEqual(pending),"Discarded stage consumed a turn");
                    foreach(int i in actual)seen.Add(rows[i].LineNumber+"/"+rows[i].LegStart);
                    if(actual.All(i=>rows[i].LineNumber=="R1" && rows[i].Status==TransitVehicleStatus.Boarding))
                        pairedMs+=int.Parse(parts[2]);
                    if(parts[0]=="43376")
                    {
                        Assert(actual[0]==0 && actual[1]<3 && until>t,"Protected third boarding call never resumed");
                        int pick=actual[1];
                        Assert(Bake(page,t+1.6f,false)[1]==pick,"Live refresh must not restart a priority window");
                        Assert(Bake(page,t+2.51f,false)[1]>=3,"Return the rotating slot on deadline");
                    }
                }
                // Forced page numbers only compare the sampled decisions. Extra
                // wakeups on the new schedule are verified separately above.
                Assert(seen.Count==8 && pairedMs>=4102,$"Trace coverage {seen.Count}/8, paired {pairedMs} ms");

                history=null;focus=default;lastPage=-1;
                var live=File.ReadAllLines(Path.Combine(AppContext.BaseDirectory,"small224.csv"));
                Assert(live.Length==90,"Missing QA222 frames");
                int changed=0,missed=0,continuous=0,paired=0;
                float Number(string s)=>float.Parse(s,System.Globalization.CultureInfo.InvariantCulture);
                foreach(var line in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory,"warm224.csv")))
                {
                    var w=line.Split(',');
                    ReadRows(w[2]);
                    var committed=rows.Select(r=>DynamicTextureBaker.QueueRotation.Key(r)).ToList();
                    DynamicTextureBaker.QueueRotation.Commit(ref history,committed,int.Parse(w[1]),Number(w[0]));
                }
                foreach(var line in live)
                {
                    var p=line.Split(',');
                    ReadRows(p[4]);
                    int page=int.Parse(p[3]);
                    float now=Number(p[1]);
                    var preview=Bake(page,now,false);
                    var chosen=Bake(page,now);
                    Assert(preview.SequenceEqual(chosen),"Staged preview changed committed rotation");
                    string actual=string.Join(" ",chosen.Select(i=>rows[i].LineNumber+"/"+rows[i].LegStart+"/"+rows[i].Status+"/"));
                    Assert(Math.Abs(until-Number(p[6]))<0.002f,"Changed deadline at "+p[0]);
                    if(actual!=p[5]) {changed++;Console.WriteLine($"QA224 frame {p[0]}: {p[5]} => {actual}");}
                    if(actual=="R1/0/Boarding/ R1/2/Boarding/" || actual=="R1/2/Boarding/ R1/0/Boarding/")
                        paired+=int.Parse(p[2]);
                    if(p[0]=="52961" || p[0]=="53000" || p[0]=="53101")
                    {
                        string phase=p[0]=="52961"?"Arriving":p[0]=="53000"?"Boarding":"Departed";
                        Assert(actual=="R1/0/Boarding/ T1/0/"+phase+"/","Wrong phase at "+p[0]);
                        continuous+=int.Parse(p[2]);
                    }
                    else Assert(actual==p[5],"Unrelated rotation changed at "+p[0]);
                    if(p[0]=="53000")
                    {
                        if(actual!="R1/0/Boarding/ T1/0/Boarding/")missed+=int.Parse(p[2]);
                        Assert(Bake(page,now+0.1f,false).SequenceEqual(chosen),"Follow-up lost the stop");
                        var other=rows[2];
                        other.RouteEntityVersion++;
                        rows[2]=other;
                        Assert(Bake(page,now+0.1f,false)[1]==3,"Reused entity inherited previous stop");
                        other.RouteEntityVersion--;
                        other.LegStart++;
                        rows[2]=other;
                        Assert(Bake(page,now+0.1f,false)[1]==3,"Opposite direction inherited previous stop");
                    }
                }
                Assert(missed==0 && changed==2 && continuous==2544 && paired==10186,
                    $"QA224 T1 missed {missed} ms, continuous {continuous} ms, paired {paired} ms, changed {changed}/90");
                Console.WriteLine($"QA224 T1 continuous {continuous} ms, R1 both {paired} ms, changed {changed}/90");

                // Each run starts with its own four-row commitments. Replay all
                // two-row decisions, including a third stop joining a repeated pair.
                var rotations=File.ReadAllLines(Path.Combine(AppContext.BaseDirectory,"rotation229.csv"))
                    .Concat(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory,"rotation233.csv")))
                    .Concat(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory,"rotation236.csv")))
                    .Concat(File.ReadAllLines(Path.Combine(AppContext.BaseDirectory,"rotation239.csv"))).ToArray();
                foreach(var revision in new[]{"225","227","230","234","237"})
                {
                    history=null;focus=default;lastPage=-1;until=0;
                    int checkedFrames=0,tramMs=0,trainMs=0,arrivalMs=0;
                    bool recordedPages=revision=="230"||revision=="234"||revision=="237";
                    float nextFlip=0;
                    foreach(var line in rotations)
                    {
                        var p=line.Split(',');
                        if(p[0]!=revision)continue;
                        ReadRows(p[5]);
                        float now=int.Parse(p[3])/1000f;
                        int page=int.Parse(p[4]);
                        if(p[1]=="3")
                        {
                            var keys229=rows.Select(r=>DynamicTextureBaker.QueueRotation.Key(r)).ToList();
                            DynamicTextureBaker.QueueRotation.Commit(ref history,keys229,page,now);
                            // The 4-to-2 slot switch can keep the same page and
                            // its ongoing reading interval (QA230 frame 25434).
                            if(recordedPages){lastPage=page;until=Number(p[6]);}
                            continue;
                        }
                        // A shorter queue folds the previous page into its
                        // new range without advancing the page timer.
                        if(recordedPages && lastPage>=0)lastPage%=int.Parse(p[9]);
                        if(revision=="237" && p[2]=="45454")
                        {
                            Assert(Math.Abs(nextFlip-444.312f)<.002f,"Overdue service should finish its 1.5 s before flipping");
                            now=nextFlip;
                        }
                        if(revision=="234" && p[2]=="42851")
                        {
                            // Probe the committed state before presenting the real frame.
                            int prior=rows.FindIndex(r=>r.LineNumber=="R1" && r.LegStart==0);
                            int scheduled=rows.FindIndex(r=>r.LineNumber=="T1");
                            Assert(Bake(page,-until-.001f,false)[1]==prior,"Lost the last millisecond of the read");
                            Assert(Bake(page,-until,false)[1]==scheduled,"Protection extended past the deadline");
                            Assert(Bake(page+1,now,false)[1]!=prior,"Protection leaked into the next page");
                            foreach(var i in new[]{0,prior})
                            {
                                var original=rows[i];
                                var replacement=original;
                                replacement.RouteEntityVersion++;
                                rows[i]=replacement;
                                Assert(Bake(page,now,false)[1]==scheduled,"New entity inherited arrival protection");
                                rows[i]=original;
                            }
                            var old=rows[scheduled];
                            var stopped=old;
                            stopped.Status=TransitVehicleStatus.Boarding;
                            // Match TransitInfoLogicSystem.CompareDisplayRows:
                            // the only boarding call moves ahead of all arrivals.
                            rows.RemoveAt(scheduled);
                            rows.Insert(0,stopped);
                            var promoted=Bake(page,now,false);
                            // Page 3 now schedules R1 at index 4 on its own.
                            Assert(rows[promoted[0]].LineNumber=="T1" && promoted[1]==4,
                                "Boarding call must take the lead and keep the newly scheduled second row");
                            rows.RemoveAt(0);
                            rows.Insert(scheduled,old);
                        }
                        var preview=Bake(page,now,false);
                        var chosen=Bake(page,now);
                        if(recordedPages)Assert(baker.PageCount==int.Parse(p[9]),"Changed page count at "+p[2]);
                        Assert(preview.SequenceEqual(chosen),"Discarded preview changed QA"+revision+" frame "+p[2]);
                        string actual=string.Join(" ",chosen.Select(i=>rows[i].LineNumber+"/"+rows[i].LegStart+"/"+rows[i].Status+"/"));
                        Assert(actual==p[6],$"QA{revision} frame {p[2]}: {actual}, expected {p[6]}");
                        if(revision=="237" && (p[2]=="45359" || p[2]=="45428"))
                        {
                            nextFlip=baker.NextQueueWake(443.908f);
                            Assert(Math.Abs(nextFlip-444.312f)<.002f,"QA237 "+p[2]+" early page flip at "+nextFlip);
                            Assert(baker.NextQueueWake(446f)==446f,"Do not shorten an already adequate page");
                            Console.WriteLine($"QA239 {p[2]} nextFlipMs={Math.Round(nextFlip*1000)}");
                            if(p[2]=="45428")
                            {
                                var a=rows[0];var b=rows[1];
                                var stopped=a;stopped.Status=TransitVehicleStatus.Boarding;rows[0]=stopped;
                                stopped=b;stopped.Status=TransitVehicleStatus.Boarding;rows[1]=stopped;
                                Assert(Bake(page,now+.1f,false).SequenceEqual(new[]{0,1}),
                                    "An overdue ordinary direction must not suppress two new stops");
                                Assert(baker.NextQueueWake(443.908f)==443.908f,"Stale ordinary deadline after priority override");
                                rows[0]=a;rows[1]=b;
                            }
                        }
                        if(revision=="237" && p[2]=="45454")
                            Assert(baker.NextQueueWake(now+5)==now+5,"New page inherited previous read");
                        if(revision=="234" && (p[2]=="42787" || p[2]=="42851"))
                        {
                            Assert(actual=="B1/0/Arriving/ R1/0/Arriving/","Reordered an unfinished arrival");
                            arrivalMs+=int.Parse(p[8]);
                        }
                        if(revision=="230")
                        {
                            if(p[2]=="42111"||p[2]=="42134")
                            {
                                Assert(actual.Contains("T1/0/Boarding/"),"Short tram stop interrupted");
                                tramMs+=int.Parse(p[8]);
                            }
                            if(chosen.All(i=>rows[i].LineNumber=="R1"&&rows[i].Status==TransitVehicleStatus.Boarding))
                                trainMs+=int.Parse(p[8]);
                        }
                        Assert(Math.Abs(until-Number(p[7]))<.002f,"Changed deadline at "+p[2]);
                        checkedFrames++;
                    }
                    Assert(checkedFrames==(revision=="225"?85:revision=="227"?91:revision=="230"?154:160),"Missing QA"+revision+" frames");
                    if(revision=="234")Assert(arrivalMs==1517,"R1 arrival needs a full reading interval");
                    if(revision=="230")Assert(tramMs==1070&&trainMs==17546,$"T1 {tramMs} ms, R1 paired {trainMs} ms");
                    Console.WriteLine($"Verified {checkedFrames} committed QA{revision} frames and deadlines");
                }

                // Two stopped vehicles become three. Only a recently read,
                // repeated second row is eligible to yield the borrowed slot.
                int ThirdStop(float read=1.5f,float age=5f,float remaining=1.5f,
                    bool overflow=false,bool changedLead=false,bool changedVersion=false)
                {
                    history=null;
                    ReadRows("R1/0/Boarding/ R1/2/Boarding/ T1/0/Boarding/ B2/0/EnRoute/ B1/0/EnRoute/ B4/0/EnRoute/");
                    var pairKeys=new List<(int,int,int)> { DynamicTextureBaker.QueueRotation.Key(rows[0]),
                        DynamicTextureBaker.QueueRotation.Key(rows[1]) };
                    var pair=DynamicTextureBaker.SecondRowStop.Pair;
                    DynamicTextureBaker.QueueRotation.Commit(ref history,pairKeys,2,10-read,pair);
                    pairKeys[1]=DynamicTextureBaker.QueueRotation.Key(rows[3]);
                    DynamicTextureBaker.QueueRotation.Commit(ref history,pairKeys,2,10);
                    pairKeys[1]=DynamicTextureBaker.QueueRotation.Key(rows[1]);
                    DynamicTextureBaker.QueueRotation.Commit(ref history,pairKeys,3,10+age-.3f,
                        overflow?DynamicTextureBaker.SecondRowStop.Overflow:pair);
                    if(changedLead || changedVersion)
                    {
                        int i=changedLead?0:1;
                        var replacement=rows[i];
                        replacement.RouteEntityVersion++;
                        rows[i]=replacement;
                    }
                    focus=(rows[1].RouteEntityIndex,rows[1].RouteEntityVersion,rows[1].LegStart,rows[1].Status);
                    lastPage=3;
                    until=10+age+remaining;
                    int result=Bake(3,10+age)[1];
                    Assert(until==10+age+remaining,"Third stop changed the deadline");
                    Assert(Bake(3,10+age+.1f,false)[1]==result,"Repeated refresh changed the third stop decision");
                    return result;
                }
                Assert(ThirdStop()==2,"Give a new stop the recently read repeat");
                Assert(ThirdStop(read:1.49f)==1,"Protect an unfinished stop");
                Assert(ThirdStop(age:5.01f)==1,"Old stops cannot yield");
                Assert(ThirdStop(remaining:1.49f)==1,"Do not start a short flash");
                Assert(ThirdStop(overflow:true)==1,"No third stop joined");
                Assert(ThirdStop(changedLead:true)==1,"Keep the tail when the lead changes");
                Assert(ThirdStop(changedVersion:true)==1,"Do not transfer the previous stop to a replacement entity");

                // QA241: both train legs and B4 are stopped. T1 only stays
                // for a single service sample before M1 takes its place.
                var timings=File.ReadAllLines(Path.Combine(AppContext.BaseDirectory,"timing242.csv"));
                Assert(timings.Length==54,"Missing QA241 small displays");
                foreach(string timing in timings)
                {
                    var sample=timing.Split(',');
                    int page=int.Parse(sample[0])%7;
                    float tramAt=20+int.Parse(sample[1])/1000f;
                    float metroAt=20+int.Parse(sample[2])/1000f;
                    history=null;focus=default;until=0;lastPage=-1;
                    ReadRows("B4/0/Boarding/ R1/0/Boarding/ R1/2/Boarding/ T1/0/Arriving/ M1/0/Arriving/ M1/1/EnRoute/ B1/0/EnRoute/ B2/0/EnRoute/");
                    Bake(page,20);
                    var tram=rows[3];tram.Status=TransitVehicleStatus.Boarding;rows[3]=tram;
                    var preview=Bake(page,tramAt,false);
                    Assert(preview[0]==0&&preview[1]==3,$"QA241 page {page} missed fourth stop T1, got {preview[0]}/{preview[1]}");
                    Assert(Bake(page,tramAt+.01f).SequenceEqual(preview),"Preview consumed T1's first appearance");
                    Assert(Bake(page+1,(tramAt+metroAt)/2)[1]==3,"Page flip cut short T1");
                    var metro=rows[4];metro.Status=TransitVehicleStatus.Boarding;
                    tram.Status=TransitVehicleStatus.Departed;
                    rows[3]=rows[2];rows[2]=rows[1];rows[1]=metro;rows[4]=tram;
                    Assert(Bake(page+1,metroAt)[1]==1,"Fourth slot must follow M1 after T1 departs");
                }
                Console.WriteLine("QA242: checked 54 fourth-stop timings across seven page offsets");

                // Last read of B2 ends at 10. The outgoing M1 direction first
                // becomes visible at 35. Check both boundaries independently.
                int ReturnedSlot(float now,float since,int version=1)
                {
                    history=null;focus=default;until=0;lastPage=-1;
                    ReadRows("R1/0/Arriving/ M1/1/Departed/ B2/0/EnRoute/ B4/0/EnRoute/");
                    void Show(float time,int index)
                    {
                        var visible=new List<(int,int,int)> { DynamicTextureBaker.QueueRotation.Key(rows[index]) };
                        DynamicTextureBaker.QueueRotation.Commit(ref history,visible,1,time);
                    }
                    Show(7,2);
                    Show(10,3);
                    Show(since,1);
                    var service=rows[2];
                    service.RouteEntityVersion=version;
                    rows[2]=service;
                    return Bake(1,now,false)[1];
                }
                Assert(ReturnedSlot(39.99f,34f)==1,"Must wait for 30 seconds of absence");
                Assert(ReturnedSlot(40f,35.01f)==1,"Must finish five seconds of visibility");
                Assert(ReturnedSlot(40f,35f)==2,"Overdue service should replace the departure");
                Assert(ReturnedSlot(40f,35f,2)==1,"A replacement entity cannot inherit a long absence");
                Assert(history.OrdinaryReadUntil(rows[2],1,40)==0,"Replacement inherited previous deadline");
                var due=rows[2];due.RouteEntityVersion=1;
                Assert(history.OrdinaryReadUntil(due,1,39.99f)==0,"Ordinary turn extended before 30 s");
                Assert(history.OrdinaryReadUntil(due,1,40)==41.5f,"Missing overdue ordinary turn");
                Assert(history.OrdinaryReadUntil(due,2,40)==0,"Do not extend fresh pages");
                due.LegStart++;
                Assert(history.OrdinaryReadUntil(due,1,40)==0,"Opposite direction inherited read time");
                due.LegStart--;due.Status=TransitVehicleStatus.Arriving;
                Assert(history.OrdinaryReadUntil(due,1,40)==0,"Arrival inherited a regular turn");
                history=null;focus=default;until=0;lastPage=-1;
                rows=Enumerable.Range(0,8).Select(i=>new TransitLineDisplayRow {
                    LineNumber=i==0?"M1":i<3?"R1":"B"+i,RouteEntityIndex=i==2?2:i+1,
                    RouteEntityVersion=1,LegStart=i==2?2:0,OriginDestination="终点",StatusText="状态",
                    Status=i<3?TransitVehicleStatus.Boarding:TransitVehicleStatus.EnRoute }).ToList();
                history=null;focus=default;lastPage=-1;
                var ordinary=new HashSet<int>();
                var priority=new List<int>();
                for(int n=0;n<14;n++)
                {
                    int page=n%7;
                    float t=100+5*n;
                    int[] shown=Bake(page,t);
                    Assert(shown[0]==0 && shown[1]<3,"Do not show ordinary pages before a waiting boarding call");
                    priority.Add(shown[1]);
                    if(page<2)continue;
                    var normal=Bake(page,t+2.51f);
                    Assert(normal[1]>=3 && until<0,"Borrowed slot must resume even under constant saturation");
                    ordinary.Add(normal[1]);
                    Assert(Bake(page,t+3.3f)[1]==normal[1],"A live update should preserve the reading interval");
                    if(page==6){Assert(ordinary.Count==5,"Ordinary direction starved");ordinary.Clear();}
                }
                Assert(priority.Contains(1)&&priority.Contains(2),"Both R1 directions need a turn");
                // Exercise selection and commit independently of glyph drawing.
                // Keep the working lists alive as in the game rendering system.
                var keys=baker.RotationKeys;
                void Cycle(int i)
                {
                    float now=200+5*i;
                    var plan=baker.PlanBakeRows(BoardSize.Small,rows,true,InfoBoardLayoutPreset.DynamicQueue,
                        0,true,i,2,out int[] order);
                    int next=history.NextCall(rows,order,1,now);
                    if(i%2==0)plan.VisibleRows[1]=(next,true);
                    history.FillOrdinary(rows,plan,order,now);
                    history.OrdinaryReadUntil(rows[plan.VisibleRows[1].rowIndex],plan.PageIndex,now);
                    keys.Clear();
                    foreach(var entry in plan.VisibleRows)
                        keys.Add(DynamicTextureBaker.QueueRotation.Key(rows[entry.rowIndex]));
                    DynamicTextureBaker.QueueRotation.Commit(ref history,keys,plan.PageIndex,now);
                }
                AppDomain.MonitoringIsEnabled=true;
                for(int i=0;i<1000;i++) Cycle(i);
                var timer=System.Diagnostics.Stopwatch.StartNew();
                long start=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
                for(int i=1000;i<11000;i++) Cycle(i);
                long delta=AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize-start;
                timer.Stop();
                Console.WriteLine($"QA221 10000 rotation plans and commits: {delta} bytes, {timer.Elapsed.TotalMilliseconds:F2} ms");
                Assert(delta<65536,"Recurring rotation allocation");
                style.EnableScrollZone=0;
                Bake(0,56000);
                Assert(history==null && until==0,"Clear history when paging is off");
            }
            if(Directory.Exists(dir))Directory.Delete(dir,true);
        }
    }
}
