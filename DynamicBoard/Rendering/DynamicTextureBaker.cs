using System;
using System.Collections.Generic;
using DynamicBoard.Components;
using DynamicBoard.Core;
using UnityEngine;

namespace DynamicBoard.Rendering
{
    public struct TransitLineDisplayRow
    {
        public SupportedTransportMask Transport;
        public int RouteEntityIndex;
        public int RouteEntityVersion;
        public bool HasCustomOverride;
        public string LineNumber;
        public Color32 LineColor;
        public string OriginDestination;
        public string Passed, Upcoming;
        public string Origin; // first stop of this direction; empty at the first stop itself
        public bool HasNeighbours => !string.IsNullOrEmpty(Passed) || !string.IsNullOrEmpty(Upcoming);
        public int LegStart;
        public TransitVehicleStatus Status;
        public string StatusText;
        public string PortraitDest, PortraitNext, PortraitStatus, PortraitWait;
    }

    public struct ArmVisualOverride
    {
        public bool UseCustomStyle;
        public Color32 BgColor;
        public Color32 TextColor;
        public Color32 DistanceColor;
        public BackgroundPattern Pattern;
    }

    /// <summary>
    /// Pure-managed 2D layout compositor baking street fingerpost arms (with per-destination custom styles)
    /// and transit info boards (with Fixed Header/Pinned Rows + Scrolling/Rotating Zone + procedural patterns).
    /// </summary>
    public sealed partial class DynamicTextureBaker
    {
        private readonly FontAssetManager m_FontManager;
        private readonly PngBackgroundManager m_PngManager;
        private readonly PixelWorkBufferPool m_WorkBuffers = new PixelWorkBufferPool();
        private readonly BandScratchPool m_BandScratch = new BandScratchPool();
        // Snapshots stay leased across frames. Scratch buffers only live through submit.
        internal readonly BandScratchPool BandSnapshots = new BandScratchPool();
        private readonly PngBackgroundPixelCache m_PngBackgroundCache = new PngBackgroundPixelCache();
        private readonly byte[] m_OverlayLutR = new byte[256];
        private readonly byte[] m_OverlayLutG = new byte[256];
        private readonly byte[] m_OverlayLutB = new byte[256];

        internal BandScratchPool BandScratch => m_BandScratch;
        internal PixelWorkBufferPool WorkBuffers => m_WorkBuffers;
        // VisibleRows is borrowed until the next bake. Persist page metadata only.
        internal RowPlanResult LastRowPlan { get; private set; }
        private readonly SignLogicHelpers.RowPlanScratch m_RowScratch = new SignLogicHelpers.RowPlanScratch();
        private readonly Func<int, TransitVehicleStatus> m_StatusAt;
        private readonly Func<int, string> m_LineAt;
        private List<TransitLineDisplayRow> m_PlanningRows;
        internal (int route,int version,int leg,TransitVehicleStatus status) QueueFocus { get; private set; }
        internal bool RestartedQueuePage { get; private set; }
        internal bool SingleQueue { get; private set; }
        // Positive while the final rotating slot is borrowed. Negative once
        // returned, so a stream of arrivals cannot keep taking the same page.
        internal float PriorityUntil { get; private set; }
        private float m_OrdinaryReadUntil;
        internal (int route,int version,int leg,int page)? DisplayedDirection { get; private set; }

        private const float ReadableSeconds = 1.5f;

        // Busy multi-row boards can change their sort order several times per
        // page. Keep only direction identities and continuous display intervals.
        // Selection is read-only. Staged frames record their own keys and never
        // advance the live board's history unless their texture is committed.
        internal enum SecondRowStop : byte { None, Pair, Overflow }

        // Keep the last three or four simultaneous calls, including the
        // hidden directions. A fourth stop can leave before a normal flip.
        internal struct BoardingGroup
        {
            internal int Count;
            internal (int,int,int) Lead, A, B, C;
            internal bool Borrowed;

            internal bool Contains((int,int,int) key)
                => Lead.Equals(key) || A.Equals(key) || B.Equals(key) || (Count==4 && C.Equals(key));

            internal static BoardingGroup Capture(List<TransitLineDisplayRow> rows,int[] order)
            {
                if(rows[order[2]].Status!=TransitVehicleStatus.Boarding ||
                    (rows.Count>4 && rows[order[4]].Status==TransitVehicleStatus.Boarding))return default;
                return new BoardingGroup {
                    Count=rows[order[3]].Status==TransitVehicleStatus.Boarding?4:3,
                    Lead=QueueRotation.Key(rows[order[0]]), A=QueueRotation.Key(rows[order[1]]),
                    B=QueueRotation.Key(rows[order[2]]), C=QueueRotation.Key(rows[order[3]])
                };
            }
        }
        internal BoardingGroup CurrentBoardingGroup;

        public sealed class QueueRotation
        {
            internal const int Limit = 32;
            private const float OverdueSeconds = 30f;
            private struct Visit
            {
                public (int route,int version,int leg) Key;
                public int Generation;
                public float Since, LastRead;
            }
            private readonly Visit[] visits = new Visit[Limit];
            private int count, generation, page;
            private (int,int,int) firstSlot, lastSlot, lastReadStop;
            private SecondRowStop second;
            private BoardingGroup group;
            private float stopSince, readEnd = float.NegativeInfinity;

            internal static (int,int,int) Key(in TransitLineDisplayRow row)
                => (row.RouteEntityIndex,row.RouteEntityVersion,row.LegStart);

            private int Find((int,int,int) key)
            {
                for (int i=0;i<count;i++) if (visits[i].Key.Equals(key)) return i;
                return -1;
            }

            internal static void Commit(ref QueueRotation state, List<(int,int,int)> keys, int page, float now,
                SecondRowStop second = SecondRowStop.None, BoardingGroup group = default)
            {
                if (keys == null || keys.Count == 0) { state = null; return; }
                if (state == null) state = new QueueRotation();
                var tail=keys[keys.Count-1];
                // A readable stop must have actually occupied the second row.
                // Approaching and boarding time cannot be added together.
                if (state.second==SecondRowStop.None || second==SecondRowStop.None || !state.lastSlot.Equals(tail))
                {
                    if (state.second!=SecondRowStop.None && now-state.stopSince>=ReadableSeconds)
                    {
                        state.lastReadStop=state.lastSlot;
                        state.readEnd=now;
                    }
                    state.stopSince=now;
                }
                if (keys.Count!=2) state.readEnd=float.NegativeInfinity;
                state.second=second;
                state.group=group;
                state.page=page;
                state.firstSlot=keys[0];
                state.lastSlot=tail;
                state.generation++;
                foreach (var key in keys)
                {
                    int i = state.Find(key);
                    if (i < 0)
                    {
                        if (state.count == Limit)
                        {
                            i=0;
                            for(int j=1;j<Limit;j++)
                                if(state.visits[j].Generation<state.visits[i].Generation) i=j;
                        }
                        else i=state.count++;
                        state.visits[i]=new Visit { Key=key, Since=now, LastRead=-1f };
                    }
                    ref Visit v=ref state.visits[i];
                    if (v.Generation != state.generation-1) v.Since=now;
                    v.Generation=state.generation;
                }
                for(int i=0;i<state.count;i++)
                {
                    ref Visit v=ref state.visits[i];
                    if(v.Generation>=state.generation-1 && now-v.Since>=ReadableSeconds) v.LastRead=now;
                }
            }

            private float Rank(in TransitLineDisplayRow row,float now,bool keep)
            {
                int i=Find(Key(row));
                if(i<0) return -1f;
                ref Visit v=ref visits[i];
                if(v.Generation==generation)
                {
                    if(keep) return float.MinValue;
                    if(now-v.Since>=ReadableSeconds) return now;
                }
                return v.LastRead;
            }

            internal bool WasLastSlot(in TransitLineDisplayRow row, int currentPage)
                => currentPage == page && lastSlot.Equals(Key(row));

            internal bool WasLead(in TransitLineDisplayRow row) => firstSlot.Equals(Key(row));

            internal int FourthStop(List<TransitLineDisplayRow> rows,int[] order,float now)
            {
                if(group.Count<3 || !group.Contains(Key(rows[order[0]])))return -1;
                int fresh=-1,keep=-1;
                for(int i=1;i<4;i++)
                {
                    int index=order[i];
                    var key=Key(rows[index]);
                    if(!group.Contains(key))
                    {
                        if(fresh>=0)return -1;
                        fresh=index;
                    }
                    if(group.Borrowed && lastSlot.Equals(key) && now-stopSince<ReadableSeconds)
                        keep=index;
                }
                return fresh>=0?fresh:keep;
            }

            internal bool CanYieldRepeat(in TransitLineDisplayRow lead,in TransitLineDisplayRow repeat,int currentPage,float now)
                => second==SecondRowStop.Pair && WasLead(lead) && WasLastSlot(repeat,currentPage)
                    && lastReadStop.Equals(lastSlot) && now>=readEnd && now-readEnd<=5f;

            // A former pin can follow the new lead into the only rotating
            // slot. Release a departure only after the direction was readable
            // for a full five seconds and another service has waited 30 s.
            private int ReleaseDeparture(List<TransitLineDisplayRow> rows,int[] order,int pick,float now)
            {
                int current=Find(Key(rows[pick]));
                if(current<0 || visits[current].Generation!=generation || now-visits[current].Since<5f)
                    return pick;
                float oldest=float.PositiveInfinity;
                for(int j=1;j<rows.Count;j++)
                {
                    int candidate=order[j];
                    if(rows[candidate].Status!=TransitVehicleStatus.EnRoute) continue;
                    int i=Find(Key(rows[candidate]));
                    if(i<0)continue;
                    ref Visit v=ref visits[i];
                    if(v.Generation==generation || v.LastRead<0f || now-v.LastRead<OverdueSeconds || v.LastRead>=oldest)
                        continue;
                    oldest=v.LastRead;
                    pick=candidate;
                }
                return pick;
            }

            // A late replacement can miss the read threshold by a fraction of
            // a second, then win the whole next page again. Only defer the
            // normal flip. Repeated previews use the original committed start.
            internal float OrdinaryReadUntil(in TransitLineDisplayRow row,int currentPage,float now)
            {
                if(currentPage!=page || row.Status!=TransitVehicleStatus.EnRoute) return 0f;
                int i=Find(Key(row));
                if(i<0) return 0f;
                ref Visit v=ref visits[i];
                float start=v.Generation==generation?v.Since:now;
                return v.LastRead>=0f && start-v.LastRead>=OverdueSeconds && now-start<ReadableSeconds
                    ? start+ReadableSeconds : 0f;
            }

            internal int NextCall(List<TransitLineDisplayRow> rows,int[] order,int first,float now)
            {
                int pick=order[first];
                float oldest=Rank(rows[pick],now,false);
                for(int i=first+1;i<rows.Count;i++)
                {
                    int id=order[i];
                    if(rows[id].Status!=rows[pick].Status) break;
                    float rank=Rank(rows[id],now,false);
                    if(rank<oldest) { oldest=rank; pick=id; }
                }
                return pick;
            }

            internal void FillOrdinary(List<TransitLineDisplayRow> rows,RowPlanResult plan,int[] order,float now)
            {
                bool keep=plan.PageIndex==page;
                uint taken=0;
                for(int slot=0;slot<plan.VisibleRows.Count;slot++)
                {
                    int pick=plan.VisibleRows[slot].rowIndex;
                    var status=rows[pick].Status;
                    if(status!=TransitVehicleStatus.Boarding && status!=TransitVehicleStatus.Arriving)
                    {
                        float oldest=(taken & (1u<<pick))==0 ? Rank(rows[pick],now,keep) : float.PositiveInfinity;
                        for(int j=plan.EffectiveFixedSlots;j<rows.Count;j++)
                        {
                            int id=order[j];
                            if((taken & (1u<<id))!=0 || rows[id].Status==TransitVehicleStatus.Boarding ||
                                rows[id].Status==TransitVehicleStatus.Arriving) continue;
                            float rank=Rank(rows[id],now,keep);
                            if(rank<oldest) { oldest=rank; pick=id; }
                        }
                        if(keep && plan.MaxSlots==2 && slot==1 && plan.EffectiveFixedSlots==1 &&
                            rows[pick].Status==TransitVehicleStatus.Departed)
                            pick=ReleaseDeparture(rows,order,pick,now);
                        plan.VisibleRows[slot]=(pick,true);
                    }
                    taken|=1u<<pick;
                }
            }
        }

        internal readonly List<(int,int,int)> RotationKeys = new List<(int,int,int)>(8);
        internal SecondRowStop RotationStop;
        // Only a continuous run on a committed texture earns a turn.
        public sealed class DirectionHistory
        {
            private const int Limit = 32;
            private readonly List<(int route,int version,int leg)> recent = new List<(int,int,int)>(8);
            private int page = -1;
            private (int route,int version,int leg) showing;
            private float since;

            internal static void Commit(ref DirectionHistory history, (int route,int version,int leg,int page)? shown, float now)
            {
                if (!shown.HasValue) { history = null; return; }
                if (history == null) history = new DirectionHistory();
                var d = shown.Value;
                var key = (d.route,d.version,d.leg);
                var previous = history.showing;
                bool started = history.page >= 0;
                history.page = d.page;
                if (started && previous.Equals(key)) return;
                float elapsed = now - history.since;
                history.showing = key;
                history.since = now;
                if (!started || elapsed < ReadableSeconds) return;
                var list = history.recent;
                if (list.Count > 0 && list[list.Count-1].Equals(previous)) return;
                list.Remove(previous);
                if (list.Count == Limit) list.RemoveAt(0);
                list.Add(previous);
            }

            // During selection the on-screen direction is still pending. Avoid
            // repeating it on the next page without mutating history during staging.
            private int Rank(in TransitLineDisplayRow row)
            {
                var key = (row.RouteEntityIndex,row.RouteEntityVersion,row.LegStart);
                return showing.Equals(key) ? Limit : recent.IndexOf(key);
            }

            internal int Choose(List<TransitLineDisplayRow> rows, int candidate, int nextPage, bool released = false)
            {
                if ((nextPage == page && !released) || rows.Count > Limit) return candidate;
                var current = rows[candidate];
                if (current.Status == TransitVehicleStatus.Arriving || current.Status == TransitVehicleStatus.Boarding)
                    return candidate;
                int oldest = Rank(in current);
                for (int i = 0; oldest >= 0 && i < rows.Count; i++)
                {
                    var row = rows[i];
                    if (row.Status == TransitVehicleStatus.Arriving || row.Status == TransitVehicleStatus.Boarding) continue;
                    int age = Rank(in row);
                    if (age < oldest) { oldest = age; candidate = i; }
                }
                return candidate;
            }
        }
        internal (int route,int version,int leg,int page)? QueueReading { get; private set; }

        internal float ReadingStart((int route,int version,int leg,int page)? previous, float since, float now)
        {
            if (!QueueReading.HasValue || !previous.HasValue) return now;
            var a = previous.Value;
            var b = QueueReading.Value;
            return a.route == b.route && a.version == b.version && a.leg == b.leg ? since : now;
        }

        // A short ordinary page may retry once after priority calls. Store the
        // direction key only. The next bake still resolves live text and status.
        internal (int resume,(int route,int version,int leg,int page)? reading,bool retry) FinishQueuePage(
            int resume, int oldPage, float elapsed, (int route,int version,int leg,int page)? reading, bool retry)
        {
            int page = LastRowPlan.PageIndex;
            int next = SignLogicHelpers.QueueResumePage(resume,oldPage,PageCount,
                RestartedQueuePage,SingleQueue,page);
            if (!SingleQueue || !reading.HasValue || reading.Value.page <= 0 || reading.Value.page >= PageCount)
                return (next,QueueReading,false);

            var key = reading.Value;
            if (RestartedQueuePage && QueueFocus.route == key.route && QueueFocus.version == key.version &&
                QueueFocus.leg == key.leg)
                return (next,QueueReading,false);

            if (retry)
            {
                if (oldPage < key.page && page < key.page && !QueueReading.HasValue)
                    return (key.page,reading,true);
                return (next,QueueReading,QueueReading.HasValue && key.Equals(QueueReading.Value));
            }
            if (RestartedQueuePage && key.page == oldPage && elapsed >= 0f && elapsed < ReadableSeconds)
                return (key.page,reading,true);
            return (next,QueueReading,false);
        }

        // Keep the direction, never its stale text or status. A priority call can
        // still preempt the page and a removed service must disappear immediately.
        private void TrackSingleDirection(List<TransitLineDisplayRow> rows, RowPlanResult plan, int[] ordered,
            (int route,int version,int leg,int page)? reading)
        {
            QueueReading = null;
            if (!SingleQueue || plan.VisibleRows.Count != 1) return;
            var entry = plan.VisibleRows[0];
            var row = rows[entry.rowIndex];
            if (row.Status == TransitVehicleStatus.Arriving || row.Status == TransitVehicleStatus.Boarding) return;
            // A held service can move into the following slot as the queue sorts.
            // Show the service displaced from the old slot instead of repeating
            // a full dwell and treating its tail as a new short interruption.
            if (!RestartedQueuePage && reading.HasValue && ordered != null)
            {
                var previous = reading.Value;
                if (previous.page + 1 == plan.PageIndex && previous.route == row.RouteEntityIndex &&
                    previous.version == row.RouteEntityVersion && previous.leg == row.LegStart)
                {
                    int displaced = ordered[previous.page];
                    var other = rows[displaced];
                    if (other.Status != TransitVehicleStatus.Boarding && other.Status != TransitVehicleStatus.Arriving)
                    {
                        plan.VisibleRows[0] = (displaced,entry.isScrollSection);
                        row = other;
                    }
                }
            }
            if (!RestartedQueuePage && reading.HasValue && reading.Value.page == plan.PageIndex)
            {
                var key = reading.Value;
                for (int i = 0; i < rows.Count; i++)
                {
                    var current = rows[i];
                    if (current.RouteEntityIndex != key.route || current.RouteEntityVersion != key.version ||
                        current.LegStart != key.leg) continue;
                    plan.VisibleRows[0] = (i,entry.isScrollSection);
                    row = current;
                    break;
                }
            }
            if (row.Status != TransitVehicleStatus.Arriving && row.Status != TransitVehicleStatus.Boarding)
                QueueReading = (row.RouteEntityIndex,row.RouteEntityVersion,row.LegStart,plan.PageIndex);
        }

        internal static RowPlanResult PlanVisibleRows(
            BoardSize size,
            IReadOnlyList<TransitLineDisplayRow> rows,
            bool hasBoundStop,
            InfoBoardLayoutPreset layoutPreset,
            int fixedRowCount,
            bool enableScroll,
            int scrollTick,
            int limit = 0)
            => PlanVisibleRows(size, rows, hasBoundStop, layoutPreset, fixedRowCount,
                enableScroll, scrollTick, limit, out _);

        internal static RowPlanResult PlanVisibleRows(
            BoardSize size, IReadOnlyList<TransitLineDisplayRow> rows, bool hasBoundStop,
            InfoBoardLayoutPreset layoutPreset, int fixedRowCount, bool enableScroll,
            int scrollTick, int limit, out int[] ordered)
        {
            int count = hasBoundStop && rows != null ? rows.Count : 0;
            if (!SignLogicHelpers.IsQueueLayout(layoutPreset) || !enableScroll ||
                count <= (limit > 0 ? limit : SignLogicHelpers.GetBoardMaxRowSlots(size)))
            {
                ordered = null;
                return SignLogicHelpers.ComputeVisibleRowPlan(size, count, fixedRowCount, enableScroll, scrollTick, limit);
            }
            return SignLogicHelpers.ComputeVisibleRowPlan(
                size,
                count,
                fixedRowCount,
                enableScroll,
                scrollTick,
                limit,
                SignLogicHelpers.IsQueueLayout(layoutPreset),
                i => rows[i].Status,
                i => GetRowLineIdentity(rows[i]), out ordered);
        }

        internal static string GetRowLineIdentity(TransitLineDisplayRow row)
        {
            string line = row.LineNumber?.Trim();
            return string.IsNullOrEmpty(line) ? $"#{row.RouteEntityIndex}:{row.RouteEntityVersion}" : line;
        }

        public DynamicTextureBaker(FontAssetManager fontManager, PngBackgroundManager pngManager)
        {
            m_FontManager = fontManager;
            m_PngManager = pngManager;
            m_StatusAt = i => m_PlanningRows[i].Status;
            m_LineAt = i => GetRowLineIdentity(m_PlanningRows[i]);
        }

        private void PrioritizeOverflow(List<TransitLineDisplayRow> rows, RowPlanResult plan, int[] order,
            (int route,int version,int leg,TransitVehicleStatus status) previous, float now, float until,
            QueueRotation rotation)
        {
            int last = plan.MaxSlots - 1;
            int index = order[last];
            var call = rows[index];
            if (until != 0f) PriorityUntil = until > 0f ? -(now + ReadableSeconds) : until;
            if (call.Status != TransitVehicleStatus.Boarding && call.Status != TransitVehicleStatus.Arriving)
                return;
            // More equal-priority vehicles than slots. Recheck the overflow
            // at each page boundary, including calls first seen during cooldown.
            // A repeated arrival announcement must not consume the next
            // page's priority window before a vehicle actually stops.
            bool boarding=rotation!=null && call.Status==TransitVehicleStatus.Boarding;
            bool crowded=boarding && rows[order[last+1]].Status==call.Status;
            var scheduled=rows[plan.VisibleRows[last].rowIndex];
            if(crowded && last==1 && CurrentBoardingGroup.Count==4)
            {
                int fresh=rotation.FourthStop(rows,order,now);
                if(fresh>=0)
                {
                    var row=rows[fresh];
                    CurrentBoardingGroup.Borrowed=true;
                    plan.VisibleRows[last]=(fresh,true);
                    QueueFocus=(row.RouteEntityIndex,row.RouteEntityVersion,row.LegStart,row.Status);
                    return;
                }
            }
            // During the returned slot's reading interval a short stop can
            // reorder the queue. Keep its live status in place if the new
            // occupant would only be approaching. Never take an ordinary
            // slot, duplicate a pinned direction or move the page deadline.
            if (boarding && until < 0f && now < -until && scheduled.Status == TransitVehicleStatus.Arriving)
            {
                for (int i=last; i<rows.Count && rows[order[i]].Status==TransitVehicleStatus.Boarding; i++)
                {
                    var stopped=rows[order[i]];
                    if (!rotation.WasLastSlot(stopped,plan.PageIndex)) continue;
                    plan.VisibleRows[last]=(order[i],true);
                    QueueFocus=(stopped.RouteEntityIndex,stopped.RouteEntityVersion,stopped.LegStart,stopped.Status);
                    return;
                }
            }
            if(scheduled.Status==call.Status)
            {
                // Removing an earlier arrival can shift the page underneath
                // an unfinished second row. Use only the existing read window.
                if(rotation!=null && last==1 && now < -until && call.Status==TransitVehicleStatus.Arriving &&
                    previous.status==call.Status && rotation.WasLead(rows[order[0]]))
                {
                    for(int i=last;i<rows.Count && rows[order[i]].Status==call.Status;i++)
                    {
                        var candidate=rows[order[i]];
                        if(!rotation.WasLastSlot(candidate,plan.PageIndex) ||
                            !previous.Equals((candidate.RouteEntityIndex,candidate.RouteEntityVersion,candidate.LegStart,candidate.Status)))
                            continue;
                        plan.VisibleRows[last]=(order[i],true);
                        QueueFocus=previous;
                        return;
                    }
                }
                QueueFocus=(scheduled.RouteEntityIndex,scheduled.RouteEntityVersion,scheduled.LegStart,scheduled.Status);
                return;
            }
            if(crowded)
            {
                index=rotation.NextCall(rows,order,last,now);
                if(until>now)
                    for(int i=last;i<rows.Count && rows[order[i]].Status==call.Status;i++)
                    {
                        var row=rows[order[i]];
                        if(previous.Equals((row.RouteEntityIndex,row.RouteEntityVersion,row.LegStart,row.Status)))
                        {
                            // When a third vehicle stops, an already read repeat
                            // may yield once, without extending this page.
                            if (plan.MaxSlots!=2 || until-now<ReadableSeconds ||
                                rows[order[3]].Status==call.Status ||
                                !rotation.CanYieldRepeat(rows[order[0]],row,plan.PageIndex,now))
                                index=order[i];
                            break;
                        }
                    }
                call=rows[index];
            }
            QueueFocus = (call.RouteEntityIndex,call.RouteEntityVersion,call.LegStart,call.Status);
            // If an update lands after the reserved reading interval, the
            // remainder of this page can show boarding calls again. Do not
            // postpone the normal flip or start a second timer on this page.
            if(boarding && until<0f && now>=-until)
            {
                plan.VisibleRows[last]=(index,true);
                return;
            }
            if (until == 0f && (boarding || !previous.Equals(QueueFocus))) until = now + 2.5f;
            if (until <= now) return;
            PriorityUntil = until;
            plan.VisibleRows[last] = (index,true);
        }

        // A positive deadline wakes the interrupted page. On return, allow a
        // continuous reading interval before resuming the original page clock.
        internal float NextQueueWake(float normalDeadline)
            => PriorityUntil > 0f ? PriorityUntil : Math.Max(Math.Max(normalDeadline, -PriorityUntil),m_OrdinaryReadUntil);

        internal RowPlanResult PlanBakeRows(BoardSize size, List<TransitLineDisplayRow> rows, bool bound,
            InfoBoardLayoutPreset layout, int fixedRows, bool scroll, int tick, int slots, out int[] order)
        {
            int count = bound && rows != null ? rows.Count : 0;
            // Avoid retaining unusually large user-created queues.
            if (count > 256 || slots > 256)
                return PlanVisibleRows(size, rows, bound, layout, fixedRows, scroll, tick, slots, out order);
            m_PlanningRows = rows;
            try
            {
                return SignLogicHelpers.ComputeVisibleRowPlan(size, count, fixedRows, scroll, tick,
                    slots, SignLogicHelpers.IsQueueLayout(layout), m_StatusAt, m_LineAt, out order, m_RowScratch);
            }
            finally
            {
                m_PlanningRows = null;
                m_RowScratch.Seen.Clear();
            }
        }

        public void ClearPngBackgroundCache()
        {
            m_PngBackgroundCache.Clear();
        }

        public void ClearWorkBuffers()
        {
            m_WorkBuffers.Clear();
            m_BandScratch.Clear();
            BandSnapshots.Clear();
            m_PngBackgroundCache.Clear();
        }

        public static Vector2Int GetInfoBoardResolution(BoardSize size)
        {
            switch (SignLogicHelpers.BoardLayoutSize(size))
            {
                case BoardSize.Small:  return new Vector2Int(512, 300);
                case BoardSize.Medium: return new Vector2Int(768, 432);
                case BoardSize.Large:  return new Vector2Int(1024, 512);
                case BoardSize.Totem:  return new Vector2Int(512, 1024);
                default:               return new Vector2Int(768, 432);
            }
        }

        private int m_TextScale = 100;
        private byte m_TextAlign, m_TextFlags;
        private BoardLanguage m_Language = BoardLanguage.ChineseSimplified;

        private string Tr(string key) => BoardText.Get(key, m_Language);
        private string Labeled(string key, string value) => Tr(key) + BoardText.Colon(m_Language) + value;

        // Rows keep the source text as their status key. A player-written status stays as typed.
        private string StatusOf(in TransitLineDisplayRow row) => Tr(
            string.IsNullOrWhiteSpace(row.StatusText) ? GetDefaultStatusText(row.Status) : row.StatusText);
        private string TitleOf(in TransitLineDisplayRow row) => row.HasCustomOverride
            ? row.OriginDestination : BoardText.Route(row.OriginDestination, m_Language);

        private void ConfigureText(in SignStyleData style)
        {
            m_TextScale = Math.Min(150, Math.Max(70, style.EffectiveTextScale));
            m_TextAlign = style.TextAlign;
            m_TextFlags = (byte)(style.TextFlags & BoardText.StyleFlagsMask);
            m_Language = BoardText.Resolve(style.TextFlags);
        }

        private int ScaleText(int size, int limit) =>
            Math.Max(1, Math.Min(limit, (size * m_TextScale + 50) / 100));

        private float AlignText(float left, float free, float automatic)
        {
            if (free <= 0) return left;
            switch (m_TextAlign)
            {
                case 1: return left;
                case 2: return left + free * .5f;
                case 3: return left + free;
                default: return left + free * automatic;
            }
        }

        // Keep the original advances, reserving the final glyph's overhang once per string.
        private static int Stroke(int size) => Math.Max(1, size / 32);
        private static int Slant(int height) => Math.Max(0, (height + 2) / 5);
        private float Measure(string font, string text, int size)
        {
            float width = m_FontManager.MeasureTextWidth(font, text, size);
            if (m_TextFlags == 0 || width == 0) return width;
            if ((m_TextFlags & 1) != 0) width += Stroke(size);
            if ((m_TextFlags & 2) != 0) width += Slant(size);
            return width;
        }

        // Transforms are reused by all boards and marquee updates. Key by the actual
        // face's glyph so replacing a font cannot reuse bitmaps from an older file.
        private readonly Dictionary<(RasterizedGlyph, byte), RasterizedGlyph> m_StyledGlyphs
            = new Dictionary<(RasterizedGlyph, byte), RasterizedGlyph>();
        private int m_StyledBytes;
        private RasterizedGlyph StyleGlyph(RasterizedGlyph source, int size)
        {
            var key = (source, m_TextFlags);
            if (m_StyledGlyphs.TryGetValue(key, out var cached)) return cached;
            int stroke = (m_TextFlags & 1) == 0 ? 0 : Stroke(size);
            bool italic = (m_TextFlags & 2) != 0;
            int width = source.Width + stroke + (italic ? Slant(-source.OffsetY) : 0);
            var mask = new byte[width * source.Height];
            for (int y = 0; y < source.Height; y++)
            {
                int start = width * y + (italic ? Slant(-source.OffsetY - y) : 0);
                for (int x = 0; x < source.Width; x++)
                {
                    byte alpha = source.AlphaBitmap[source.Width * y + x];
                    if (alpha == 0) continue;
                    for (int n = start + x; n <= start + x + stroke; n++)
                        if (alpha > mask[n]) mask[n] = alpha;
                }
            }
            if (m_StyledGlyphs.Count >= 2048 || m_StyledBytes + mask.Length > 2 * 1024 * 1024)
            {
                m_StyledGlyphs.Clear();
                m_StyledBytes = 0;
            }
            m_StyledBytes += mask.Length;
            return m_StyledGlyphs[key] = new RasterizedGlyph
            {
                AlphaBitmap = mask, Width = width, Height = source.Height,
                OffsetX = source.OffsetX, OffsetY = source.OffsetY, AdvanceWidth = source.AdvanceWidth
            };
        }

        public Texture2D BakeFingerpostArm(
            string label,
            string distanceText,
            bool tipOnRight,
            SignStyleData style,
            ArmVisualOverride armOverride,
            Texture2D reuseTexture = null)
        {
            // RT-04: High-DPI 1024x224 blade canvas (4x pixel density) for razor-sharp close-up CJK & distance legibility
            const int w = 1024;
            const int h = 224;

            SignStyleData effective = style;
            ConfigureText(in style);
            if (armOverride.UseCustomStyle)
            {
                effective.BackgroundMode = BackgroundMode.SolidColor;
                effective.BackgroundColor = armOverride.BgColor;
                effective.PrimaryTextColor = armOverride.TextColor;
                effective.SecondaryTextColor = armOverride.DistanceColor;
                effective.Pattern = armOverride.Pattern;
            }

            Color32[] pixels = m_WorkBuffers.Acquire(w, h);
            DrawBackground(pixels, w, h, effective);

            string fontName = effective.FontName.ToString();
            Color32 primary = effective.PrimaryTextColor;
            Color32 secondary = effective.SecondaryTextColor;

            // Crisp top & bottom edge hairlines + accent strip at pole edge so dark blades keep clean silhouette after deselect
            Color32 ruleColor = new Color32(primary.r, primary.g, primary.b, 84);
            FillRect(pixels, w, h, 0, 0, w, 4, ruleColor);
            FillRect(pixels, w, h, 0, h - 4, w, 4, ruleColor);

            int accentW = 14;
            FillRect(pixels, w, h, tipOnRight ? 0 : (w - accentW), 0, accentW, h, effective.AccentColor);

            StreetArmShape armShape = SignLogicHelpers.NormalizeStreetArmShape((int)effective.StreetArmShape);
            int padPoleX = 44;
            int padTipX = armShape == StreetArmShape.ArrowTip ? 128 : (armShape == StreetArmShape.RoundedTip ? 96 : 48);
            int arrowSize = 64;
            int labelFontSize = ScaleText(94, 144);
            int distFontSize = ScaleText(66, 100);

            string safeLabel = string.IsNullOrWhiteSpace(label) ? Tr("未命名建筑") : label.Trim();
            string safeDist = string.IsNullOrWhiteSpace(distanceText) ? "" : distanceText.Trim();
            if (style.StreetLayout == 0)
                safeDist = TruncateText(fontName, safeDist, distFontSize, w - padTipX - padPoleX - arrowSize - 184);
            float distW = Measure(fontName, safeDist, distFontSize);

            int arrowCenterY = h / 2;
            float labelBaselineY = (h + m_FontManager.GetAscentPixels(fontName, labelFontSize) * 0.72f) * 0.5f;
            float distBaselineY = (h + m_FontManager.GetAscentPixels(fontName, distFontSize) * 0.72f) * 0.5f;

            if (style.StreetLayout != 0)
            {
                int left = tipOnRight ? padPoleX : padTipX + arrowSize + 24;
                int right = tipOnRight ? w - padTipX - arrowSize - 24 : w - padPoleX;
                DrawChevronArrow(pixels, w, h, tipOnRight ? w-padTipX-arrowSize/2 : padTipX+arrowSize/2,
                    arrowCenterY, arrowSize, tipOnRight, primary);
                bool stacked = style.StreetLayout == 1 && safeDist.Length > 0;
                int width = right-left;
                int desired = stacked ? ScaleText(90, 103) : ScaleText(114, 170);
                int size = SignLogicHelpers.ComputeAutoFitFontSize(desired, 56,
                    Measure(fontName,safeLabel,desired), width);
                string name = TruncateText(fontName,safeLabel,size,width);
                float x = AlignText(left, width - Measure(fontName,name,size), .5f);
                DrawText(pixels,w,h,fontName,name,size,x,(stacked ? 68 : 112) +
                    m_FontManager.GetAscentPixels(fontName,size)*.36f, primary,left,right);
                if (stacked)
                {
                    FillRect(pixels,w,h,left,126,width,3,effective.AccentColor);
                    int d = ScaleText(58, 74);
                    string dist = TruncateText(fontName,safeDist,d,width);
                    DrawText(pixels,w,h,fontName,dist,d,AlignText(left, width - Measure(fontName,dist,d), .5f),
                        188 + (d-58)*.32f,secondary,left,right);
                }
                return UploadPixels(pixels,w,h,reuseTexture);
            }

            if (tipOnRight)
            {
                int arrowRightX = w - padTipX;
                DrawChevronArrow(pixels, w, h, arrowRightX - arrowSize / 2, arrowCenterY, arrowSize, pointingRight: true, primary);

                float distX = arrowRightX - arrowSize - 30 - distW;
                DrawText(pixels, w, h, fontName, safeDist, distFontSize, distX, distBaselineY, secondary);

                float maxLabelW = Math.Max(120f, distX - padPoleX - 34f);
                string clipped = TruncateText(fontName, safeLabel, labelFontSize, maxLabelW);
                float alignedX = m_TextAlign == 0 ? padPoleX :
                    AlignText(padPoleX, maxLabelW - Measure(fontName, clipped, labelFontSize), 0);
                DrawText(pixels, w, h, fontName, clipped, labelFontSize, alignedX, labelBaselineY, primary,
                    padPoleX, padPoleX + (int)maxLabelW);
            }
            else
            {
                int arrowLeftX = padTipX;
                DrawChevronArrow(pixels, w, h, arrowLeftX + arrowSize / 2, arrowCenterY, arrowSize, pointingRight: false, primary);

                float distX = arrowLeftX + arrowSize + 30;
                DrawText(pixels, w, h, fontName, safeDist, distFontSize, distX, distBaselineY, secondary);

                float labelStartX = distX + distW + 34f;
                float maxLabelW = Math.Max(120f, w - padPoleX - labelStartX);
                string clipped = TruncateText(fontName, safeLabel, labelFontSize, maxLabelW);
                float actualW = Measure(fontName, clipped, labelFontSize);
                float alignedX = AlignText(labelStartX, maxLabelW - actualW, 1);
                DrawText(pixels, w, h, fontName, clipped, labelFontSize, alignedX, labelBaselineY, primary,
                    (int)labelStartX, w-padPoleX);
            }

            return UploadPixels(pixels, w, h, reuseTexture);
        }

        // Reset on every bake. The render system copies these results into the entity cache.
        public int PageCount { get; private set; }
        public float MinimumDwell { get; private set; }
        public bool HasMarquee { get; private set; }
        private float m_PageTime;
        private byte m_Overflow;

        // QA78: Dedicated bounded exact-length borrow/return scratch pool for marquee bands.
        // Kept strictly separate from m_WorkBuffers so narrow strip sizes never evict full-canvas buffers.
        internal sealed class BandScratchPool
        {
            // Mixed station layouts can alternate more than eight strip sizes per frame.
            public const int kDefaultMaxEntries = 32;
            public const long kDefaultMaxBytes = 2L * 1024L * 1024L;

            private struct Entry
            {
                public Color32[] Buffer;
                public long LastUsedStamp;
            }

            private readonly int m_MaxEntries;
            private readonly long m_MaxBytes;
            private readonly List<Entry> m_Entries;
            private long m_TotalBytes;
            private long m_UseStamp;

            public BandScratchPool(int maxEntries = kDefaultMaxEntries, long maxBytes = kDefaultMaxBytes)
            {
                m_MaxEntries = Math.Max(1, maxEntries);
                m_MaxBytes = Math.Max(4L, maxBytes);
                m_Entries = new List<Entry>(m_MaxEntries);
            }

            public int MaxEntries => m_MaxEntries;
            public long MaxBytes => m_MaxBytes;
            public int PooledCount => m_Entries.Count;
            public long PooledBytes => m_TotalBytes;
            public long RentCount { get; private set; }
            public long HitCount { get; private set; }
            public long AllocationCount { get; private set; }

            public Color32[] Rent(int length)
            {
                if (length <= 0)
                    throw new ArgumentOutOfRangeException(nameof(length));

                RentCount++;
                int bestIdx = -1;
                long newestStamp = long.MinValue;
                for (int i = 0; i < m_Entries.Count; i++)
                {
                    Entry e = m_Entries[i];
                    if (e.Buffer != null && e.Buffer.Length == length && e.LastUsedStamp >= newestStamp)
                    {
                        newestStamp = e.LastUsedStamp;
                        bestIdx = i;
                    }
                }

                if (bestIdx >= 0)
                {
                    Color32[] reused = m_Entries[bestIdx].Buffer;
                    m_TotalBytes -= reused.Length * 4L;
                    m_Entries.RemoveAt(bestIdx);
                    HitCount++;
                    return reused;
                }

                AllocationCount++;
                return new Color32[length];
            }

            public void Return(Color32[] buffer)
            {
                if (buffer == null || buffer.Length == 0)
                    return;

                long entryBytes = buffer.Length * 4L;
                if (entryBytes > m_MaxBytes)
                    return;

                for (int i = 0; i < m_Entries.Count; i++)
                {
                    if (ReferenceEquals(m_Entries[i].Buffer, buffer))
                        return;
                }

                while (m_Entries.Count >= m_MaxEntries || m_TotalBytes + entryBytes > m_MaxBytes)
                {
                    if (m_Entries.Count == 0)
                        break;

                    int lruIdx = 0;
                    long oldestStamp = m_Entries[0].LastUsedStamp;
                    for (int i = 1; i < m_Entries.Count; i++)
                    {
                        if (m_Entries[i].LastUsedStamp < oldestStamp)
                        {
                            oldestStamp = m_Entries[i].LastUsedStamp;
                            lruIdx = i;
                        }
                    }

                    m_TotalBytes -= m_Entries[lruIdx].Buffer.Length * 4L;
                    m_Entries.RemoveAt(lruIdx);
                }

                m_UseStamp++;
                m_Entries.Add(new Entry
                {
                    Buffer = buffer,
                    LastUsedStamp = m_UseStamp
                });
                m_TotalBytes += entryBytes;
            }

            public void Clear()
            {
                m_Entries.Clear();
                m_TotalBytes = 0;
                m_UseStamp = 0;
            }
        }

        // Snapshots contain only the narrow bands behind overflowing glyphs. The
        // renderer assigns these to a bounded number of nearby signs.
        public sealed class MotionBands
        {
            internal readonly List<Band> Items = new List<Band>();
            internal int Count;
            internal BandScratchPool Owner;

            internal void Release()
            {
                // A shorter page can leave snapshots in slots beyond Count.
                foreach (var band in Items)
                {
                    Owner?.Return(band.Background);
                    band.Background = null;
                    band.Text = band.Font = null;
                }
                Count = 0;
                Owner = null;
            }
        }

        internal sealed class Band
        {
            public byte TextFlags;
            public int X, Y, W, H, Size, Offset;
            public float Baseline, Period, Speed;
            public int Split;
            public Color32 NextInk;
            public Color32 Ink;
            public string Font, Text;
            public Color32[] Background;
        }

        private MotionBands m_Bands;
        private void CaptureBand(Color32[] pixels, int w, int h, string font, string text, int size,
            float left, float width, float baseline, Color32 ink, float period, float speed, int offset, int split, Color32 nextInk)
        {
            int top=h, bottom=0;
            for (int i=0; i<text.Length; i++)
            {
                var g=m_FontManager.GetGlyph(font,char.ConvertToUtf32(text,i),size);
                if (char.IsHighSurrogate(text[i])) i++;
                if (g == null || g.Height == 0) continue;
                int y=(int)Math.Round(baseline)+g.OffsetY;
                top=Math.Min(top,y);
                bottom=Math.Max(bottom,y+g.Height);
            }
            top=Math.Max(0,top);
            bottom=Math.Min(h,bottom);
            int bx=(int)Math.Ceiling(left);
            int bw=(int)(left+width)-bx;
            int bh=bottom-top;
            if (bw<=0 || bh<=0) return;
            // A moving strip must not overwrite a manually positioned clock.
            if (LastClock.Mode>0 && bx<LastClock.X+LastClock.W && bx+bw>LastClock.X &&
                h-bottom<LastClock.Y+LastClock.H && h-top>LastClock.Y) return;
            if (m_Bands.Count==m_Bands.Items.Count) m_Bands.Items.Add(new Band());
            var b=m_Bands.Items[m_Bands.Count++];
            b.X=bx;
            b.Y=h-bottom;
            b.W=bw;
            b.H=bh;
            b.Size=size;
            b.TextFlags=m_TextFlags;
            b.Offset=offset;
            b.Baseline=(float)Math.Round(baseline)-top;
            b.Period=period;
            b.Split=split;
            b.NextInk=nextInk;
            b.Speed=speed;
            b.Ink=ink;
            b.Font=font;
            b.Text=text;
            int len=bw*bh;
            if (b.Background==null || b.Background.Length!=len)
            {
                BandSnapshots.Return(b.Background);
                b.Background=null;
                b.Background=BandSnapshots.Rent(len);
            }
            for(int y=0;y<bh;y++)
                Array.Copy(pixels,(b.Y+y)*w+bx,b.Background,y*bw,bw);
        }

        internal bool AdvanceBands(MotionBands bands, float seconds, Action<int,int,int,int,Color32[]> submit)
        {
            bool changed=false;
            for(int i=0;i<bands.Count;i++)
            {
                var b=bands.Items[i];
                int offset=(int)Math.Round(SignLogicHelpers.MarqueeOffset(b.Period,seconds,b.Speed));
                if (offset==b.Offset) continue;
                int len=b.Background.Length;
                Color32[] work=m_BandScratch.Rent(len);
                byte flags=m_TextFlags;
                try
                {
                    m_TextFlags=b.TextFlags;
                    Array.Copy(b.Background,work,len);
                    DrawLoop(work,b.W,b.H,b.Font,b.Text,b.Size,-offset,b.Baseline,b.Ink,0,b.W,b.Split,b.NextInk,b.Period);
                    submit(b.X,b.Y,b.W,b.H,work);
                    b.Offset=offset;
                    changed=true;
                }
                finally
                {
                    m_TextFlags=flags;
                    m_BandScratch.Return(work);
                }
            }
            return changed;
        }

        private void DrawLoop(Color32[] pixels,int w,int h,string font,string text,int size,float x,
            float baseline,Color32 ink,int left,int right,int split,Color32 nextInk,float period)
        {
            DrawText(pixels,w,h,font,text,size,x,baseline,ink,left,right,split,nextInk);
            if (period>0 && x+period<right)
                DrawText(pixels,w,h,font,text,size,x+period,baseline,ink,left,right,split,nextInk);
        }

        private void DrawField(Color32[] pixels, int w, int h, string font, string text,
            int size, float left, float width, float baseline, Color32 color, bool center = false, bool footer = false, int split = int.MaxValue, Color32 nextInk = default)
        {
            float measured = Measure(font, text, size);
            float overflow = measured - width;
            float period = 0;
            float x = AlignText(left, -overflow, center ? .5f : 0f);
            if (overflow > 0)
            {
                if (m_Overflow == 1 || (m_Overflow == 0 && footer))
                {
                    HasMarquee = true;
                    float speed = Math.Max(32f, size * 1.65f);
                    MinimumDwell = Math.Max(MinimumDwell, 2f + overflow / speed);
                    period = (float)Math.Ceiling(measured) + 2*size;
                    int offset = (int)Math.Round(SignLogicHelpers.MarqueeOffset(period, m_PageTime, speed));
                    if (m_Bands != null)
                        CaptureBand(pixels,w,h,font,text,size,left,width,baseline,color,period,speed,offset,split,nextInk);
                    x = (float)Math.Ceiling(left) - offset;
                }
                else
                {
                    text = TruncateText(font, text, size, width);
                    if (m_TextAlign != 0) x = AlignText(left, width - Measure(font, text, size), 0f);
                }
            }
            DrawLoop(pixels,w,h,font,text,size,x,baseline,color,(int)Math.Ceiling(left),(int)(left+width),split,nextInk,period);
        }

        private void DrawPoster(Color32[] pixels, int w, int h, string font, SignStyleData style,
            int pad, string copy, int index, int count)
        {
            int split = copy.IndexOf('|');
            string title = (split < 0 ? copy : copy.Substring(0, split)).Trim();
            string caption = split < 0 ? "" : copy.Substring(split + 1).Trim();
            if (title.Length == 0) { title = caption; caption = ""; }
            int width = w - 2 * pad;
            int heading = ScaleText(Math.Min(w / 8, h / 4), h / 3);
            int size = SignLogicHelpers.ComputeAutoFitFontSize(heading, heading / 2,
                Measure(font, title, heading), width);
            int band = h / 5;
            FillRect(pixels, w, h, 0, 0, w, band, style.HeaderBgColor);
            FillRect(pixels, w, h, 0, band, w, 4, style.AccentColor);
            string label = style.HeaderSubtitle.ToString().Trim();
            if (label.Length == 0) label = Tr("城市公告");
            DrawField(pixels,w,h,font,label,ScaleText(Math.Min(38, band / 2), band*2/3),pad,width,band*.67f,style.HeaderTextColor,true);
            float middle = caption.Length == 0 ? .56f : .47f;
            DrawField(pixels,w,h,font,title,size,pad,width,h*middle + m_FontManager.GetAscentPixels(font,size)*.36f,
                style.PrimaryTextColor,true);
            if (caption.Length > 0)
                DrawField(pixels,w,h,font,caption,ScaleText(Math.Min(38, w/18), h/7),pad,width,h*.76f,style.SecondaryTextColor,true);
            for (int i=0; i<count; i++)
                FillRect(pixels,w,h,w/2 - count*18 + i*36,h - h/11,28,5,
                    i==index ? style.AccentColor : new Color32(140,150,160,140));
        }

        public int AdCount { get; private set; }
        // Resolve from the full filtered timetable, never just the visible page.
        public static (bool single,string label) StationProfile(BoardSize size,List<TransitLineDisplayRow> rows)
        {
            var mask=SupportedTransportMask.None;
            if (rows!=null) foreach (var row in rows) mask|=row.Transport;
            string label;
            switch(mask)
            {
                case SupportedTransportMask.Train: label="火车"; break;
                case SupportedTransportMask.Subway: label="地铁"; break;
                case SupportedTransportMask.Tram: label="有轨电车"; break;
                case SupportedTransportMask.Bus: label="公交"; break;
                case SupportedTransportMask.Train | SupportedTransportMask.Subway: label="铁路换乘"; break;
                case SupportedTransportMask.Bus | SupportedTransportMask.Tram: label="公交 · 电车"; break;
                case SupportedTransportMask.None: label=""; break;
                default: label="综合换乘"; break;
            }
            bool rail=mask==SupportedTransportMask.Train || mask==SupportedTransportMask.Subway;
            return (rows==null || rows.Count<=1 || (size==BoardSize.Small && rail),label);
        }

        private string m_LastLayout;
        private SignLogicHelpers.PanelRect[] m_Panels;
        private readonly CachedPngImage[] m_Ads=new CachedPngImage[3];

        private SignLogicHelpers.PanelRect[] ResolvePanels(string layout)
        {
            if (m_LastLayout!=layout)
            {
                m_LastLayout=layout;
                m_Panels=SignLogicHelpers.ParsePanels(layout);
            }
            return m_Panels;
        }

        private Color32[] RenderAd(SignStyleData style,int tick,int width,int height,out int count)
        {
            int n=0;
            void Add(string file)
            {
                if (file.Length==0) return;
                var png=m_PngManager?.GetOrLoad(file);
                if (png?.Pixels!=null && png.Width>0 && png.Height>0) m_Ads[n++]=png;
            }
            Add(style.Ad1.ToString()); Add(style.Ad2.ToString()); Add(style.Ad3.ToString());
            count=n;
            if (n==0) return null;
            var image=m_Ads[tick%n];
            Array.Clear(m_Ads,0,n);
            var buf=m_WorkBuffers.Acquire(width,height);
            m_PngBackgroundCache.CopyOrBlit(buf,width,height,image,image.Pixels,image.Width,image.Height,style.PngFitMode,style.BackgroundColor);
            return buf;
        }

        internal bool TryUpdateAd(SignStyleData style,int w,int h,int tick,int expectedCount,Action<int,int,int,int,Color32[]> submit)
        {
            var panels=ResolvePanels(style.PanelLayout.ToString());
            if (panels==null || panels[3].W==0 || expectedCount<2) return false;
            var r=panels[3];
            int x=w*r.X/20, y=h*r.Y/20;
            int width=w*(r.X+r.W)/20-x, height=h*(r.Y+r.H)/20-y;
            var buf=RenderAd(style,tick,width,height,out int count);
            if (count!=expectedCount) return false;
            submit(x,h-y-height,width,height,buf);
            return true;
        }

        // Keep live data changes and page turns, but never register a horizontal
        // motion band for a portrait queue cell, even with forced text scrolling.
        private void DrawPortraitRow(Color32[] pixels, int w, int h, string font,
            in TransitLineDisplayRow row, int left, int top, int width, int height,
            Color32 bg, Color32 fallbackLine)
        {
            int badge = width * 19 / 100, wait = width * 17 / 100;
            int gap = Math.Max(4, width / 52);
            int middle = left + badge + gap, span = width - badge - wait - gap * 2;
            int right = left + width - wait;
            int half = Math.Min(54, (height - 4) / 2);
            int mid = top + height / 2;
            int y = mid - half;
            void Cell(string value, int x, int cellY, int cellW, int maxSize, Color32 color, bool center)
            {
                int size = ScaleText(Math.Min(maxSize, half * 4 / 5), half * 4 / 5);
                float measured = Measure(font, value, size);
                if (measured > cellW)
                {
                    size = SignLogicHelpers.ComputeAutoFitFontSize(size, width < 300 ? 13 : 16, measured, cellW);
                    value = TruncateText(font, value, size, cellW);
                    if (center || m_TextAlign != 0) measured = Measure(font, value, size);
                }
                float start = center ? x + (cellW - measured) * .5f : AlignText(x, cellW - measured, 0f);
                float baseline = cellY + half * .5f + m_FontManager.GetAscentPixels(font, size) * .36f;
                DrawText(pixels, w, h, font, value, size, start, baseline, color, x, x + cellW);
            }

            Color32 line = row.LineColor.a == 0 ? fallbackLine : row.LineColor;
            var ink = SignLogicHelpers.QueueInk(row.Status, bg);
            var secondary = SignLogicHelpers.QueueInk(row.Status, bg, true);
            var pill = QueueTint(ink);
            FillRoundedRect(pixels, w, h, left, y + 2, badge, half - 4, 5, line);
            FillRoundedRect(pixels, w, h, left, mid + 2, badge, half - 4, 5, pill);
            FillRoundedRect(pixels, w, h, right, y + 2, wait, half * 2 - 4, 5, pill);
            Cell(string.IsNullOrWhiteSpace(row.LineNumber) ? "—" : row.LineNumber,
                left + 2, y, badge - 4, 32, GetContrastingTextColor(line), true);
            string status = string.IsNullOrWhiteSpace(row.PortraitStatus) ? row.StatusText : row.PortraitStatus;
            Cell(string.IsNullOrWhiteSpace(status) ? StatusOf(in row) : Tr(status),
                left + 2, mid, badge - 4, 24, ink, true);
            string destination = string.IsNullOrWhiteSpace(row.PortraitDest) ? row.OriginDestination : row.PortraitDest;
            if (!row.HasCustomOverride) destination = BoardText.Route(destination, m_Language);
            string next = string.IsNullOrWhiteSpace(row.PortraitNext) ? row.Upcoming : row.PortraitNext;
            Cell(Tr("开往") + " " + (string.IsNullOrWhiteSpace(destination) ? "—" : destination),
                middle, y, span, 30, ink, false);
            Cell(Tr("下一站") + " " + (string.IsNullOrWhiteSpace(next) ? "—" : next),
                middle, mid, span, 25, secondary, false);
            Cell(Tr("等候"), right + 2, y, wait - 4, 22, secondary, true);
            Cell(string.IsNullOrWhiteSpace(row.PortraitWait) ? "—" : row.PortraitWait,
                right + 2, mid, wait - 4, 32, ink, true);
            FillRect(pixels, w, h, left, top + height - 1, width, 1, new Color32(ink.r, ink.g, ink.b, 32));
        }

        private static Color32 QueueTint(Color32 ink) => new Color32(ink.r, ink.g, ink.b, 26);

        // PortraitNext carries the next real stop for this direction, independent of
        // queue expansion. Never parse an override or the multi-stop route strip.
        private static bool WideRoute(BoardSize size, int units, in TransitLineDisplayRow row) =>
            (size == BoardSize.Medium || size == BoardSize.Large) && units >= 14 &&
            !string.IsNullOrWhiteSpace(row.PortraitNext);

        private void DrawWideRoute(Color32[] pixels, int w, int h, string font, in TransitLineDisplayRow row,
            int x, int y, int width, int height, Color32 ink, Color32 secondary, bool queue, bool platform = false)
        {
            string title = string.IsNullOrWhiteSpace(row.OriginDestination) ? "—" : TitleOf(in row);
            string next = Labeled("下一站", row.PortraitNext);
            // Keep text together on sparse boards. A short slot with a side ad
            // instead uses two columns so its text remains readable.
            bool compact = height < 46 && (!queue || string.IsNullOrWhiteSpace(row.Passed));
            int band = compact ? height : Math.Min(height/2, platform ? 94 : 64);
            int top = compact ? y : y + height/2 - band;
            int first = compact ? width * 3/5 - 5 : width;
            void Write(string value, int left, int span, int at, int nominal, Color32 color)
            {
                int size = ScaleText(nominal, band * 4/5);
                size = SignLogicHelpers.ComputeAutoFitFontSize(size, size * 3/4, Measure(font, value, size), span);
                DrawField(pixels,w,h,font,value,size,left,span,
                    at + band*.5f + m_FontManager.GetAscentPixels(font,size)*.36f,color,platform,true);
            }
            Write(title, x, first, top, platform ? 52 : 36, ink);
            int labelSize = platform ? 38 : 26;
            if (compact)
                Write(next,x+first+10,width-first-10,top,labelSize,secondary);
            else if (queue && !string.IsNullOrWhiteSpace(row.Passed))
            {
                int column = (width-10)/2;
                Write(Labeled("上站", row.Passed),x,column,top+band,labelSize,secondary);
                Write(next,x+width-column,column,top+band,labelSize,secondary);
            }
            else Write(next,x,width,top+band,labelSize,secondary);
        }

        private static Color32 ReadableRowInk(Color32 ink, Color32 bg) =>
            SignLogicHelpers.ComputeContrastRatio(ink, bg) >= 3f ? ink : SignLogicHelpers.GetContrastingBadgeTextColor(bg);

        private void DrawModules(Color32[] pixels,int w,int h,string font, SignStyleData style,
            string station,List<TransitLineDisplayRow> rows,RowPlanResult plan,string prompt,int adTick,bool rounded,BoardSize boardSize,bool platform,string subtitle)
        {
            var boxes=m_Panels;
            bool queue = style.LayoutPreset == InfoBoardLayoutPreset.DynamicQueue;
            bool portrait = boardSize == BoardSize.Totem && queue;
            void Field(string text,int x,int y,int width,int height,int maxSize,Color32 ink,bool center=false,bool fitted=false)
            {
                if (string.IsNullOrEmpty(text) || width<4 || height<4) return;
                int size=Math.Min(maxSize,(int)(height*.69f));
                if (!fitted) size=ScaleText(size,height*4/5);
                DrawField(pixels,w,h,font,text,size,x,width,y+height*.5f+
                    m_FontManager.GetAscentPixels(font,size)*.36f,ink,center,true);
            }
            void Badge(string text,int x,int y,int width,int height,int bar,int maxSize,Color32 ink)
            {
                if (string.IsNullOrEmpty(text) || width<4 || bar<4) return;
                int size=ScaleText(Math.Min(maxSize,(int)(height*.69f)),bar*9/10);
                float measured=Measure(font,text,size);
                if (measured>width)
                {
                    size=SignLogicHelpers.ComputeAutoFitFontSize(size,Math.Min(14,size),measured,width);
                    text=TruncateText(font,text,size,width);
                    measured=Measure(font,text,size);
                }
                DrawText(pixels,w,h,font,text,size,x+(width-measured)*.5f,y+height*.5f+
                    m_FontManager.GetAscentPixels(font,size)*.36f,ink,x,x+width);
            }
            // Resolve the ad first so missing or invalid PNGs free the same space as an empty slot.
            for(int pass=0;pass<4;pass++)
            {
                int i = (pass + 3) % 4;
                var r=boxes[i];
                if (r.W==0) continue;
                if (portrait && i == 1 && AdCount == 0)
                {
                    var ad = boxes[3];
                    if (ad.W > 0 && ad.Y == r.Y && ad.H == r.H && (r.X + r.W == ad.X || ad.X + ad.W == r.X))
                    {
                        r.X = Math.Min(r.X, ad.X);
                        r.W += ad.W;
                    }
                }
                int x=w*r.X/20, y=h*r.Y/20;
                int width=w*(r.X+r.W)/20-x, height=h*(r.Y+r.H)/20-y;
                int pad=Math.Min(width/10,rounded ? w/18 : w/42);
                if (i==0)
                {
                    FillRect(pixels,w,h,x,y,width,height,style.HeaderBgColor);
                    FillRect(pixels,w,h,x,y+height-3,width,3,style.AccentColor);
                    int reserve = style.ClockFloating ? 0 : PlaceClock(style,w,h,x+pad,y,width-2*pad,height);
                    width-=reserve;
                    int sub=subtitle.Length==0 ? 0 : (width-2*pad)/3;
                    Field(string.IsNullOrWhiteSpace(station)?Tr("待绑定站点"):station,x+pad,y,width-2*pad-sub,height-3,platform?48:38,style.HeaderTextColor);
                    if (sub>0) Field(subtitle,x+width-pad-sub+4,y,sub-4,height-3,platform?32:26,style.HeaderTextColor,true);
                }
                else if(i==2)
                {
                    FillRect(pixels,w,h,x,y,width,height,style.ScrollBgColor);
                    Field(Tr(style.ScrollNoticeText.ToString()),x+pad,y,width-2*pad,height,26,style.ScrollTextColor,true);
                }
                else if(i==3)
                {
                    var buf=RenderAd(style,adTick,width,height,out int count);
                    AdCount=count;
                    if (buf==null) continue;
                    for(int j=0;j<height;j++)
                        Array.Copy(buf,j*width,pixels,(h-y-height+j)*w+x,width);
                }
                else
                {
                    if (plan.VisibleRows.Count==0)
                    {
                        Field(prompt,x+pad,y,width-2*pad,height,28,style.PrimaryTextColor,true);
                        continue;
                    }
                    int rowH=height/plan.VisibleRows.Count;
                    int inner=width-2*pad;
                    int code=inner/6, state=inner/4;
                    int line=0;
                    bool striped=style.AlternateRows==1 && plan.VisibleRows.Count>1;
                    foreach(var entry in plan.VisibleRows)
                    {
                        var row=rows[entry.rowIndex];
                        row.OriginDestination=TitleOf(in row);
                        // Alternate by visible slot, not route identity or page offset.
                        Color32 rowBg=striped ? style.RowBackground(line) : style.BackgroundColor;
                        int top=y+rowH*line++;
                        if (striped) FillRect(pixels,w,h,x,top,width,line==plan.VisibleRows.Count ? y+height-top : rowH,rowBg);
                        if (portrait)
                        {
                            DrawPortraitRow(pixels, w, h, font, in row, x + pad, top, inner, rowH,
                                rowBg, style.AccentColor);
                            continue;
                        }
                        var color=row.LineColor.a==0 ? style.AccentColor : row.LineColor;
                        string status=StatusOf(in row);
                        Color32 pill, accent, label;
                        Color32 routeInk = striped && !queue ? ReadableRowInk(style.PrimaryTextColor,rowBg) : style.PrimaryTextColor;
                        Color32 detailInk = striped && !queue ? ReadableRowInk(style.SecondaryTextColor,rowBg) : style.SecondaryTextColor;
                        if (queue)
                        {
                            routeInk = accent = label = SignLogicHelpers.QueueInk(row.Status, rowBg);
                            pill = QueueTint(routeInk);
                        }
                        else SignLogicHelpers.ComputeStatusPillColors(row.Status, rowBg, routeInk,
                            detailInk, out pill, out accent, out label);
                        if (platform)
                        {
                            string route=row.OriginDestination;
                            bool wide = WideRoute(boardSize,r.W,in row) && rowH>=76;
                            int arrow=route?.IndexOf(" → ",StringComparison.Ordinal) ?? -1;
                            bool stack=!wide && !row.HasCustomOverride && arrow>0 && arrow+3<route.Length && route.LastIndexOf('→')==arrow+1 &&
                                Measure(font,route,ScaleText(56,(int)(rowH/2*.69f)))>inner;
                            int half=stack || wide ? rowH/3 : rowH/2;
                            int badge=Math.Min(half*2/3,code);
                            FillRoundedRect(pixels,w,h,x+pad,top+(half-badge)/2,code,badge,5,color);
                            Badge(row.LineNumber,x+pad+2,top,code-4,half,badge,code/2,GetContrastingTextColor(color));
                            Field(status,x+pad+code+10,top,inner-code-10,half,48,accent,true);
                            if (wide)
                                DrawWideRoute(pixels,w,h,font,in row,x+pad,top+half,inner,rowH-half,routeInk,
                                    queue ? SignLogicHelpers.QueueInk(row.Status,rowBg,true) : detailInk,queue,true);
                            else if (stack)
                            {
                                // Keep the direction marker visible even when a single name scrolls.
                                int marker=Math.Min(half,inner/6);
                                string from=route.Substring(0,arrow);
                                string to=route.Substring(arrow+3);
                                int nominal=ScaleText(48,(int)(half*.69f));
                                float widest=Math.Max(Measure(font,from,nominal),
                                    Measure(font,to,nominal));
                                int fit=Math.Min(nominal,Math.Max(26,(int)(nominal*(inner-marker)/Math.Max(1f,widest))));
                                Field(from,x+pad+marker,top+half,inner-marker,half,fit,routeInk,fitted:true);
                                Field("→",x+pad,top+2*half,marker,half,fit,routeInk,true,true);
                                Field(to,x+pad+marker,top+2*half,inner-marker,half,fit,routeInk,fitted:true);
                            }
                            else Field(route,x+pad,top+half,inner,half,56,routeInk,true);
                            continue;
                        }
                        if (!striped && line%2==0) FillRect(pixels,w,h,x,top,width,rowH,new Color32(255,255,255,14));
                        void Neighbours(int start,int available,int origin,int bandHeight)
                        {
                            bool both=!string.IsNullOrEmpty(row.Passed) && !string.IsNullOrEmpty(row.Upcoming);
                            int col=both ? available/2-3 : available;
                            bool light=!queue && SignLogicHelpers.ComputeRelativeLuminance(rowBg)>.35f;
                            var stopInk = queue ? SignLogicHelpers.QueueInk(row.Status, rowBg, true) : default;
                            Field(string.IsNullOrEmpty(row.Passed)?null:(queue?Tr("上站")+" ":"")+row.Passed,start,origin,col,bandHeight,23,queue?stopInk:light?new Color32(155,15,15,255):new Color32(255,101,94,255));
                            Field(string.IsNullOrEmpty(row.Upcoming)?null:(queue?Tr("下站")+" ":"")+row.Upcoming,start+available-col,origin,col,bandHeight,23,queue?stopInk:light?new Color32(0,94,49,255):new Color32(67,236,144,255));
                        }
                        // In a portrait hall with a side ad the horizontal status pill
                        // can leave less than half the row for both endpoints.
                        if (boardSize==BoardSize.Totem && r.W<20)
                        {
                            bool showStops=r.W>=14 && row.HasNeighbours;
                            int band=rowH/(showStops?3:2), tag=inner/3, bar=Math.Min(48,band-4);
                            int barTop=top+(band-bar)/2;
                            FillRoundedRect(pixels,w,h,x+pad,barTop,tag,bar,4,color);
                            FillRoundedRect(pixels,w,h,x+pad+tag+6,barTop,inner-tag-6,bar,5,pill);
                            Badge(row.LineNumber,x+pad+2,top,tag-4,band,bar,tag/3,GetContrastingTextColor(color));
                            Badge(status,x+pad+tag+8,top,inner-tag-10,band,bar,Math.Min(26,(inner-tag-10)/5),label);
                            Field(row.OriginDestination,x+pad,top+band,inner,band,28,routeInk,true);
                            if (showStops) Neighbours(x+pad,inner,top+2*band,band);
                            continue;
                        }
                        int badgeH=Math.Min(56,rowH*3/4);
                        FillRoundedRect(pixels,w,h,x+pad,top+(rowH-badgeH)/2,code,badgeH,4,color);
                        Badge(row.LineNumber,x+pad+2,top,code-4,rowH,badgeH,Math.Min(code/2,32),GetContrastingTextColor(color));
                        int right=x+width-pad-state;
                        FillRoundedRect(pixels,w,h,right,top+(rowH-badgeH)/2,state,badgeH,5,pill);
                        Badge(status,right+2,top,state-4,rowH,badgeH,Math.Min(26,state/5),label);
                        int left=x+pad+code+8, space=right-left-8;
                        if (WideRoute(boardSize,r.W,in row))
                        {
                            DrawWideRoute(pixels,w,h,font,in row,left,top,space,rowH,routeInk,
                                queue ? SignLogicHelpers.QueueInk(row.Status,rowBg,true) : detailInk,queue);
                            continue;
                        }
                        // On a two-service S board the destination can still
                        // be offscreen when a vehicle leaves. Use the spare
                        // height only when both endpoints will be fully legible.
                        if (queue && boardSize==BoardSize.Small && plan.VisibleRows.Count==2 &&
                            rowH>=80 && space>=160 && !row.HasCustomOverride)
                        {
                            string route=row.OriginDestination;
                            int arrow=route?.IndexOf(" → ",StringComparison.Ordinal) ?? -1;
                            if (arrow>0 && arrow+3<route.Length && route.IndexOf('→')==arrow+1 &&
                                route.LastIndexOf('→')==arrow+1 && Measure(font,route,ScaleText(32,rowH*4/5))>space)
                            {
                                string from=route.Substring(0,arrow), to=route.Substring(arrow+3);
                                int half=rowH/2;
                                int nominal=ScaleText(32,(int)(half*.69f));
                                int marker=(int)Math.Ceiling(Measure(font,"→",nominal))+6;
                                int available=space-marker;
                                float widest=Math.Max(Measure(font,from,nominal),
                                    Measure(font,to,nominal));
                                int fit=SignLogicHelpers.ComputeAutoFitFontSize(nominal,22,widest,available);
                                if (Measure(font,from,fit)<=available &&
                                    Measure(font,to,fit)<=available)
                                {
                                    int inset=(half-fit-4)/2;
                                    Field(from,left+marker,top+inset,available,half,fit,
                                        SignLogicHelpers.QueueInk(row.Status,rowBg,true),fitted:true);
                                    Field("→",left,top+half-inset,marker,half,fit,routeInk,true,true);
                                    Field(to,left+marker,top+half-inset,available,half,fit,routeInk,fitted:true);
                                    continue;
                                }
                            }
                        }
                        bool detail=boardSize!=BoardSize.Small && row.HasNeighbours && rowH>=46 && space>=160;
                        Field(row.OriginDestination,left,top,space,detail?rowH/2:rowH,32,routeInk);
                        if (detail) Neighbours(left,space,top+rowH/2,rowH/2);
                    }
                }
            }
        }

        // Only the small clock tile is repainted at the next game minute.
        internal DateTime GameTime { get; set; }
        internal struct ClockTile
        {
            public int X, Y, W, H, Size, Mode;
            public Color32 Bg, Ink; // alpha zero follows the header
            public long Stamp;
            public long Key(DateTime t) => t.Ticks / (Mode == 3 ? TimeSpan.TicksPerDay : TimeSpan.TicksPerMinute);
        }
        internal ClockTile LastClock;
        internal static DateTime BoardDate(DateTime time, float normalizedDate)
        {
            int month = 1 + Math.Min(11, Math.Max(0, (int)(normalizedDate * 12f)));
            return new DateTime(time.Year, month, 1, time.Hour, time.Minute, 0);
        }

        internal static string ClockText(DateTime date, int mode) =>
            date.ToString(mode == 2 ? "HH:mm" : mode == 3 ? "yyyy-MM" : "HH:mm  yyyy-MM",
                System.Globalization.CultureInfo.InvariantCulture);

        private int PlaceClock(SignStyleData style, int w, int h, int left, int top, int width, int height)
        {
            if (style.ClockMode == 0) return 0;
            bool free = style.ClockFloating;
            int mode = style.ClockMode == 1 ? (w <= 512 || width < 600 ? 2 : 4) : style.ClockMode;
            int size = Math.Min(style.ClockSize, free ? 60 : Math.Max(10, (height-6)*2/3));
            int limit = free ? w*9/10 : width*46/100;
            int factor = mode == 2 ? 36 : mode == 3 ? 49 : 86;
            size = Math.Min(size, Math.Max(9,(limit-10)*10/factor));
            int cw = Math.Min(limit, size*factor/10+10);
            int ch = Math.Min(free ? h : height-3, size*3/2+2);
            if (cw < 20 || ch < 10) return 0;
            int x = free ? left+(w-2*left-cw)*style.ClockX/100 : left+width-cw;
            int y = free ? 6+(h-ch-12)*(style.ClockY-1)/100 : top+(height-ch)/2;
            LastClock = new ClockTile { X=x, Y=h-y-ch, W=cw, H=ch, Size=size, Mode=mode };
            return free ? 0 : cw+6;
        }

        internal void PaintClock(ref ClockTile tile, SignStyleData style, Color32[] pixels, int stride,
            Action<int,int,int,int,Color32[]> submit = null)
        {
            if (tile.Mode == 0) return;
            var work = m_BandScratch.Rent(tile.W * tile.H);
            byte oldFlags=m_TextFlags;
            try
            {
                m_TextFlags=(byte)(style.TextFlags & BoardText.StyleFlagsMask);
                string font=style.FontName.ToString(), value=ClockText(GameTime,tile.Mode);
                int size=tile.Size;
                while (size>6 && Measure(font,value,size)>tile.W-8) size--;
                float dx=(tile.W-8-Measure(font,value,size))*style.ClockAlign*.5f;
                Color32 bg=tile.Bg.a==0 ? style.HeaderBgColor : tile.Bg;
                bg.a=255;
                FillRect(work,tile.W,tile.H,0,0,tile.W,tile.H,bg);
                DrawText(work,tile.W,tile.H,font,value,size,4+dx,
                    tile.H*.5f+m_FontManager.GetAscentPixels(font,size)*.36f,
                    style.ClockColor.a!=0 ? style.ClockColor : tile.Ink.a!=0 ? tile.Ink : style.HeaderTextColor);
                if (submit!=null) submit(tile.X,tile.Y,tile.W,tile.H,work);
                else for(int j=0;j<tile.H;j++)
                    Array.Copy(work,j*tile.W,pixels,(tile.Y+j)*stride+tile.X,tile.W);
                tile.Stamp=tile.Key(GameTime);
            }
            finally { m_TextFlags=oldFlags; m_BandScratch.Return(work); }
        }

        public Texture2D BakeInfoBoard(
            string stationName,
            List<TransitLineDisplayRow> rows,
            bool hasBoundStop,
            BoardSize size,
            SignStyleData style,
            int scrollTick = 0,
            Texture2D reuseTexture = null,
            bool roundedCorners = false, float pageTime = 0f, MotionBands bands = null, string emptyPrompt = null, int adTick = 0,
            (int route,int version,int leg,TransitVehicleStatus status)? previousFocus = null,
            (int route,int version,int leg,int page)? reading = null, DirectionHistory history = null,
            float now = 0f, float priorityUntil = 0f, QueueRotation rotation = null)
        {
            LastClock = default;
            size = SignLogicHelpers.BoardLayoutSize(size);
            Vector2Int res = GetInfoBoardResolution(size);
            ConfigureText(in style);
            int w = res.x;
            int h = res.y;

            Color32[] pixels = m_WorkBuffers.Acquire(w, h);
            DrawBackground(pixels, w, h, style);

            string fontName = style.FontName.ToString();
            Color32 primary = style.PrimaryTextColor;
            Color32 secondary = style.SecondaryTextColor;
            Color32 headerBg = style.HeaderBgColor;
            Color32 headerText = style.HeaderTextColor;
            Color32 accent = style.AccentColor;

            // Extra safe corner padding when PanelShape == RoundedRectangle so text stays cleanly inside the curved perimeter
            int padX = roundedCorners ? (int)(w * 0.068f) : (int)(w * 0.045f);
            m_Bands = bands;
            if (bands != null)
            {
                if (bands.Owner != null && bands.Owner != BandSnapshots) bands.Release();
                bands.Owner = BandSnapshots;
                bands.Count=0;
            }
            m_PageTime = pageTime;
            m_Overflow = style.OverflowMode;
            HasMarquee = false;
            MinimumDwell = 0;
            bool enableScroll = style.EnableScrollZone != 0;
            AdCount=0;
            string layout=SignLogicHelpers.EffectivePanelLayout(style.LayoutPreset, style.PanelLayout.ToString());
            stationName = Tr(stationName);
            bool pids = SignLogicHelpers.IsPids(style.LayoutPreset);
            ResolvePanels(layout);
            bool auto=m_Panels!=null && layout[0]=='A';
            var profile=auto ? StationProfile(size,rows) : default;
            bool platform=m_Panels!=null && (layout[0]=='P' || auto && profile.single);
            int slots=platform ? 1 : SignLogicHelpers.PanelSlots(size,m_Panels,layout);
            // A single row has no pinned zone. Give each new leading call one full
            // dwell, then resume rotation even if the vehicle remains at the stop.
            QueueFocus = default;
            RestartedQueuePage = false;
            SingleQueue = slots == 1 && enableScroll && SignLogicHelpers.IsQueueLayout(style.LayoutPreset) &&
                style.PlaybackMode == 0 && hasBoundStop && rows != null && rows.Count > 1;
            if (SingleQueue)
            {
                var lead = rows[0]; // TransitInfoLogicSystem sorts boarding before arriving.
                if (lead.Status == TransitVehicleStatus.Boarding || lead.Status == TransitVehicleStatus.Arriving)
                {
                    QueueFocus = (lead.RouteEntityIndex, lead.RouteEntityVersion, lead.LegStart, lead.Status);
                    if (previousFocus.HasValue && !QueueFocus.Equals(previousFocus.Value))
                    {
                        RestartedQueuePage = true;
                        scrollTick = 0;
                        m_PageTime = 0f;
                    }
                }
            }
            RowPlanResult plan = PlanBakeRows(size, rows, hasBoundStop, style.LayoutPreset,
                style.FixedRowCount, enableScroll, scrollTick, slots,out int[] queueOrder);
            PriorityUntil = 0f;
            m_OrdinaryReadUntil = 0f;
            RotationKeys.Clear();
            RotationStop=SecondRowStop.None;
            CurrentBoardingGroup=default;
            if (queueOrder != null && plan.MaxSlots > 1 && style.PlaybackMode == 0 &&
                style.FixedRowCount == 0 && previousFocus.HasValue)
            {
                bool busy=rows.Count>=2*plan.MaxSlots && rows.Count<=QueueRotation.Limit;
                if(busy && plan.MaxSlots==2 && plan.EffectiveFixedSlots==1)
                    CurrentBoardingGroup=BoardingGroup.Capture(rows,queueOrder);
                PrioritizeOverflow(rows,plan,queueOrder,previousFocus.Value,now,priorityUntil,busy?rotation:null);
                if(busy)
                {
                    rotation?.FillOrdinary(rows,plan,queueOrder,now);
                    if(rotation!=null && plan.MaxSlots==2 && plan.EffectiveFixedSlots==1)
                        m_OrdinaryReadUntil=rotation.OrdinaryReadUntil(rows[plan.VisibleRows[1].rowIndex],plan.PageIndex,now);
                    foreach(var v in plan.VisibleRows) RotationKeys.Add(QueueRotation.Key(rows[v.rowIndex]));
                    if (plan.MaxSlots==2 && rows[plan.VisibleRows[1].rowIndex].Status==TransitVehicleStatus.Boarding)
                        RotationStop=rows[queueOrder[2]].Status==TransitVehicleStatus.Boarding
                            ? SecondRowStop.Overflow : SecondRowStop.Pair;
                }
            }
            TrackSingleDirection(rows,plan,queueOrder,reading);
            DisplayedDirection = null;
            if (SingleQueue && plan.VisibleRows.Count == 1)
            {
                var entry = plan.VisibleRows[0];
                int index = entry.rowIndex;
                // Never replace an interrupted direction on its retry page.
                if (history != null && reading?.page != plan.PageIndex)
                {
                    // A priority vehicle can leave well before page zero expires.
                    // Use the remaining time once, without restarting the page clock.
                    bool released = plan.PageIndex == 0 && previousFocus.HasValue &&
                        (previousFocus.Value.status == TransitVehicleStatus.Boarding ||
                         previousFocus.Value.status == TransitVehicleStatus.Arriving) &&
                        QueueFocus.status == TransitVehicleStatus.NoService &&
                        pageTime >= 0 && pageTime + ReadableSeconds <=
                            SignLogicHelpers.PageSeconds(style.PageSpeed, style.OverflowMode == 0);
                    index = history.Choose(rows,index,plan.PageIndex,released);
                }
                var visible = rows[index];
                DisplayedDirection = (visible.RouteEntityIndex,visible.RouteEntityVersion,visible.LegStart,plan.PageIndex);
                if (index != entry.rowIndex)
                {
                    plan.VisibleRows[0] = (index,entry.isScrollSection);
                    QueueReading = DisplayedDirection;
                }
            }
            LastRowPlan = plan;
            int posterCount = (style.Poster1.Length > 0 ? 1 : 0) + (style.Poster2.Length > 0 ? 1 : 0)
                + (style.Poster3.Length > 0 ? 1 : 0);
            int mode = style.PlaybackMode;
            if (mode == 1 && (!hasBoundStop || rows == null || rows.Count == 0)) mode = 2;
            int poster = SignLogicHelpers.PosterIndex(mode, plan.TotalPages, posterCount, scrollTick, out int pages);
            PageCount = pages;
            if (poster >= 0)
            {
                int slot = poster;
                string copy = style.Poster1.Length > 0 && slot-- == 0 ? style.Poster1.ToString() :
                    style.Poster2.Length > 0 && slot-- == 0 ? style.Poster2.ToString() : style.Poster3.ToString();
                DrawPoster(pixels, w, h, fontName, style, padX, Tr(copy), poster, posterCount);
                return UploadPixels(pixels, w, h, reuseTexture);
            }
            if (scrollTick >= pages && posterCount > 0)
            {
                plan = PlanBakeRows(size, rows, hasBoundStop, style.LayoutPreset,
                    style.FixedRowCount, enableScroll, scrollTick % pages, slots, out _);
                LastRowPlan = plan;
            }
            if (style.ClockFloating || (m_Panels!=null && m_Panels[0].W==0))
                PlaceClock(style,w,h,padX,0,w-2*padX,h/6);
            if (m_Panels!=null)
            {
                string prompt = Tr(emptyPrompt ?? SignLogicHelpers.EmptyBoardPrompt(false,false,hasBoundStop));
                if (pids)
                    DrawPids(pixels,w,h,fontName,in style,stationName,rows,plan,prompt,adTick,roundedCorners,size,platform);
                else DrawModules(pixels,w,h,fontName,style,stationName,rows,plan,prompt,adTick,roundedCorners,size,platform,
                    auto && style.HeaderSubtitle.Length==0 ? Tr(profile.label) : style.HeaderSubtitle.ToString());
                PaintClock(ref LastClock,style,pixels,w);
                return UploadPixels(pixels,w,h,reuseTexture);
            }
            string subtitle = style.HeaderSubtitle.ToString();
            bool hasSubtitle = !string.IsNullOrWhiteSpace(subtitle);

            int headerH = size == BoardSize.Totem
                ? (hasSubtitle ? 156 : 126)
                : (hasSubtitle ? (int)(h * 0.25f) : (int)(h * 0.20f));
            int titleSize = size == BoardSize.Small ? 28 : (size == BoardSize.Large ? 44 : 36);
            int subSize = size == BoardSize.Small ? 18 : 22;
            titleSize = ScaleText(titleSize, hasSubtitle ? headerH*2/5 : headerH*3/4);
            subSize = ScaleText(subSize, headerH/4);

            // --- 1. FIXED HEADER ZONE (固定标题区) ---
            if (style.LayoutPreset == InfoBoardLayoutPreset.SplitHeader || style.LayoutPreset == InfoBoardLayoutPreset.MinimalCard)
            {
                FillHeader(pixels, w, h, headerH, in style, headerBg, 235);
                FillRect(pixels, w, h, 0, headerH - 4, w, 4, accent);
            }
            else
            {
                FillHeader(pixels, w, h, headerH, in style, headerBg, 90);
                FillRect(pixels, w, h, padX, headerH - 2, w - padX * 2, 2, new Color32(accent.r, accent.g, accent.b, 180));
            }

            int clockSpace = style.ClockFloating ? 0 : PlaceClock(style,w,h,padX,0,w-2*padX,headerH);
            string title = string.IsNullOrWhiteSpace(stationName) ? "TRANSIT STATION" : stationName.Trim();
            float titleCenter = m_TextScale == 100 ? .44f : .36f;
            float titleBaseY = hasSubtitle
                ? (headerH * titleCenter + m_FontManager.GetAscentPixels(fontName, titleSize) * 0.35f)
                : ((headerH + m_FontManager.GetAscentPixels(fontName, titleSize) * 0.72f) * 0.5f);
            DrawField(pixels, w, h, fontName, title, titleSize, padX, w - 2*padX - clockSpace, titleBaseY, headerText);

            if (hasSubtitle)
            {
                float subBaseY = headerH - 14f;
                DrawField(pixels, w, h, fontName, subtitle.Trim(), subSize, padX, w - 2*padX - clockSpace, subBaseY,
                    new Color32(headerText.r, headerText.g, headerText.b, 195));
            }

            // --- 2. OPTIONAL BOTTOM SCROLLING NOTICE BAR (底部滚动公告区) ---
            string noticeText = Tr(style.ScrollNoticeText.ToString());
            bool hasNoticeBar = enableScroll && !string.IsNullOrWhiteSpace(noticeText);
            int footerH = hasNoticeBar ? (size == BoardSize.Small ? 38 : 48) : 0;

            if (hasNoticeBar)
            {
                int fy = h - footerH;
                Color32 scrollBg = style.ScrollBgColor;
                FillRect(pixels, w, h, 0, fy, w, footerH, new Color32(scrollBg.r, scrollBg.g, scrollBg.b, 235));
                FillRect(pixels, w, h, 0, fy, w, 2, new Color32(accent.r, accent.g, accent.b, 120));

                int noticeFont = size == BoardSize.Small ? 21 : (size == BoardSize.Large ? 28 : 26);
                noticeFont = ScaleText(noticeFont, footerH*3/4);
                string marqueeStr = noticeText.Trim();
                float footerBaseY = fy + (footerH + m_FontManager.GetAscentPixels(fontName, noticeFont) * 0.70f) * 0.5f;

                DrawField(pixels,w,h,fontName,marqueeStr,noticeFont,padX,w-2*padX,
                    footerBaseY,style.ScrollTextColor,footer:true);
            }

            // --- 3. BODY: FIXED ROWS + SCROLLING/PAGINATED ROWS ---
            int bodyTop = headerH + 10;
            int bodyBottom = h - footerH - 10;
            int bodyH = Math.Max(40, bodyBottom - bodyTop);

            if (!hasBoundStop || rows == null || rows.Count == 0)
            {
                int emptySize = ScaleText(size == BoardSize.Small ? 24 : 30, bodyH*3/4);
                string msg = Tr(emptyPrompt ?? SignLogicHelpers.EmptyBoardPrompt(false, false, hasBoundStop));
                int available = w - 2 * padX;
                emptySize = SignLogicHelpers.ComputeAutoFitFontSize(emptySize, 16,
                    Measure(fontName, msg, emptySize), available);
                msg = TruncateText(fontName, msg, emptySize, available);
                float tw = Measure(fontName, msg, emptySize);
                Color32 promptColor = SignLogicHelpers.ComputeEmptyPromptColor(primary, secondary);
                DrawText(pixels, w, h, fontName, msg, emptySize,
                    AlignText(padX, available-tw, .5f), bodyTop + bodyH * 0.5f, promptColor, padX, w-padX);
                PaintClock(ref LastClock,style,pixels,w);
                return UploadPixels(pixels, w, h, reuseTexture);
            }

            // DB-10: Use shared row planner so S-size screens & overflow lists ALWAYS reserve at least 1 scrolling slot when scrolling is enabled!

            int fixedSlots = plan.EffectiveFixedSlots;
            int scrollSlots = plan.ScrollSlots;
            int pageIdx = plan.PageIndex;
            int totalPages = plan.TotalPages;
            int visibleCount = plan.VisibleRows.Count;
            int remainingCount = Math.Max(0, rows.Count - fixedSlots);

            bool showSectionSplit = fixedSlots > 0 && remainingCount > 0 && scrollSlots > 0;
            int splitGap = showSectionSplit ? 16 : 0;
            bool queue = style.LayoutPreset == InfoBoardLayoutPreset.DynamicQueue;
            bool portrait = queue && size == BoardSize.Totem;
            int queueBadgeWidth = queue ? SignLogicHelpers.QueueBadgeWidth(size, w) : 0;
            int active = 0, activeFixed = 0;
            if (queue)
            {
                foreach (var entry in plan.VisibleRows)
                {
                    if (!portrait && !rows[entry.rowIndex].HasNeighbours) continue;
                    active++;
                    if (!entry.isScrollSection) activeFixed++;
                }
            }
            var heights = SignLogicHelpers.QueueHeights(bodyH - splitGap, visibleCount, active,
                size == BoardSize.Small ? 64 : 86);

            // DB-14: Apply optional independent pattern to scrolling rows area
            if (style.ScrollPattern != BackgroundPattern.None && scrollSlots > 0 && remainingCount > 0)
            {
                int scrollAreaTop = bodyTop + (fixedSlots - activeFixed) * heights.compact +
                    activeFixed * heights.expanded + splitGap;
                int scrollAreaH = Math.Max(0, bodyBottom - scrollAreaTop);
                if (scrollAreaH > 4)
                {
                    ApplyProceduralPatternRect(pixels, w, h, padX, scrollAreaTop, w - padX * 2, scrollAreaH, style.ScrollBgColor, style.ScrollPattern);
                }
            }

            bool striped = style.AlternateRows == 1 && visibleCount > 1;
            int curY = bodyTop;
            for (int i = 0; i < visibleCount; i++)
            {
                var (rowIdx, isScrollRow) = plan.VisibleRows[i];
                var row = rows[rowIdx];
                bool expanded = portrait || (queue && row.HasNeighbours);
                int rowH = expanded ? heights.expanded : heights.compact;
                var typo = SignLogicHelpers.ComputeInfoBoardRowTypography(size, rowH);
                int badgeFontSize = ScaleText(typo.BadgeFontSize, rowH*11/20);
                int destFontSize = ScaleText(typo.DestFontSize, rowH*3/4);
                int minDestFontSize = ScaleText(typo.MinDestFontSize, destFontSize);
                int statusFontSize = ScaleText(typo.StatusFontSize, rowH/2);

                if (showSectionSplit && i == fixedSlots)
                {
                    // Draw clear Fixed / Scrolling zone divider + page badge
                    FillRect(pixels, w, h, padX, curY + 5, w - padX * 2, 2, new Color32(accent.r, accent.g, accent.b, 95));
                    if (totalPages > 1)
                    {
                        string pageTag = $"{pageIdx + 1}/{totalPages}";
                        float pw = Measure(fontName, pageTag, 16);
                        DrawText(pixels, w, h, fontName, pageTag, 16, w - padX - pw, curY + 13, secondary);
                    }
                    curY += splitGap;
                }

                Color32 rowBg = striped ? style.RowBackground(i) : isScrollRow ? style.ScrollBgColor : style.BackgroundColor;
                if (striped)
                {
                    if (style.LayoutPreset == InfoBoardLayoutPreset.MinimalCard)
                        FillRoundedRect(pixels, w, h, padX, curY + 3, w - padX * 2, rowH - 6, 8, rowBg);
                    else
                        FillRect(pixels, w, h, 0, curY, w, rowH, rowBg);
                }
                else if (style.LayoutPreset == InfoBoardLayoutPreset.MinimalCard)
                {
                    Color32 cardBg = isScrollRow
                        ? new Color32(style.ScrollBgColor.r, style.ScrollBgColor.g, style.ScrollBgColor.b, 140)
                        : new Color32(255, 255, 255, 16);
                    FillRoundedRect(pixels, w, h, padX, curY + 3, w - padX * 2, rowH - 6, 8, cardBg);
                }
                else if (isScrollRow)
                {
                    FillRect(pixels, w, h, padX, curY + 1, w - padX * 2, rowH - 2,
                        new Color32(style.ScrollBgColor.r, style.ScrollBgColor.g, style.ScrollBgColor.b, 85));
                }
                else if (i % 2 == 1)
                {
                    FillRect(pixels, w, h, padX, curY + 2, w - padX * 2, rowH - 4, new Color32(255, 255, 255, 10));
                }

                int rowPadL = style.LayoutPreset == InfoBoardLayoutPreset.MinimalCard ? (padX + 10) : padX;
                int rowPadR = style.LayoutPreset == InfoBoardLayoutPreset.MinimalCard ? (padX + 10) : padX;

                if (portrait)
                {
                    DrawPortraitRow(pixels, w, h, fontName, in row, padX, curY, w - 2 * padX, rowH,
                        rowBg, style.AccentColor);
                    curY += rowH;
                    continue;
                }

                // 1. Line Number Badge
                int badgeH = Math.Max(30, (int)(rowH * 0.64f));
                int badgeY = curY + (rowH - badgeH) / 2;
                string lineNum = string.IsNullOrWhiteSpace(row.LineNumber) ? "-" : row.LineNumber;
                float numW = Measure(fontName, lineNum, badgeFontSize);
                int badgeW = queue ? queueBadgeWidth :
                    Math.Min(Math.Max(badgeH + 10, (int)numW + 22), (int)(w * 0.21f));
                if (queue)
                    badgeFontSize = SignLogicHelpers.ComputeAutoFitFontSize(badgeFontSize, 16, numW, badgeW - 10);

                Color32 badgeColor = row.LineColor.a == 0 ? new Color32(59, 130, 246, 255) : row.LineColor;
                FillRoundedRect(pixels, w, h, rowPadL, badgeY, badgeW, badgeH, 6, badgeColor);

                Color32 badgeTextColor = GetContrastingTextColor(badgeColor);
                string clippedNum = TruncateText(fontName, lineNum, badgeFontSize, badgeW - 10);
                float actualNumW = Measure(fontName, clippedNum, badgeFontSize);
                float numBaseY = badgeY + (badgeH + m_FontManager.GetAscentPixels(fontName, badgeFontSize) * 0.72f) * 0.5f;
                DrawText(pixels, w, h, fontName, clippedNum, badgeFontSize,
                    rowPadL + (badgeW - actualNumW) * 0.5f, numBaseY, badgeTextColor);

                // 2. Vehicle Status Pill (no exact countdown!)
                string statusText = StatusOf(in row);
                float statusTextW = Measure(fontName, statusText, statusFontSize);
                int statusLimit = w/3 - 30;
                if (statusTextW > statusLimit)
                {
                    statusFontSize = SignLogicHelpers.ComputeAutoFitFontSize(statusFontSize, 15, statusTextW, statusLimit);
                    statusText = TruncateText(fontName, statusText, statusFontSize, statusLimit);
                    statusTextW = Measure(fontName,statusText,statusFontSize);
                }
                int statusPillW = (int)statusTextW + 30;
                int statusPillH = Math.Max(28, (int)(rowH * 0.58f));
                int statusPillX = w - rowPadR - statusPillW;
                int statusPillY = curY + (rowH - statusPillH) / 2;

                Color32 pillBg, statusAccent, statusLabelColor;
                Color32 rowTextColor = isScrollRow ? style.ScrollTextColor : primary;
                Color32 detailInk = striped && !queue ? ReadableRowInk(secondary,rowBg) : secondary;
                if (striped && !queue) rowTextColor = ReadableRowInk(rowTextColor,rowBg);
                if (queue)
                {
                    rowTextColor = statusAccent = statusLabelColor = SignLogicHelpers.QueueInk(row.Status, rowBg);
                    pillBg = QueueTint(rowTextColor);
                }
                else SignLogicHelpers.ComputeStatusPillColors(
                    row.Status, striped ? rowBg : style.BackgroundColor, striped ? rowTextColor : primary, detailInk,
                    out pillBg, out statusAccent, out statusLabelColor);
                FillRoundedRect(pixels, w, h, statusPillX, statusPillY, statusPillW, statusPillH, 6, pillBg);
                FillCircle(pixels, w, h, statusPillX + 11, statusPillY + statusPillH / 2, 4, statusAccent);

                float statusBaseY = statusPillY + (statusPillH + m_FontManager.GetAscentPixels(fontName, statusFontSize) * 0.72f) * 0.5f;
                DrawText(pixels, w, h, fontName, statusText, statusFontSize, statusPillX + 20, statusBaseY, statusLabelColor);

                // 3. Origin - Destination (auto-fit downscale within readable floor before truncating to avoid cutting off 4-row names)
                float destX = rowPadL + badgeW + 14;
                float maxDestW = Math.Max(48f, statusPillX - destX - 12f);
                string destStr = string.IsNullOrWhiteSpace(row.OriginDestination) ? "—" : TitleOf(in row);
                if (WideRoute(size,20,in row))
                {
                    DrawWideRoute(pixels,w,h,fontName,in row,(int)destX,curY,(int)maxDestW,rowH,rowTextColor,
                        queue ? SignLogicHelpers.QueueInk(row.Status,rowBg,true) : detailInk,queue);
                }
                else if (expanded)
                {
                    int titleSizeQueue = Math.Min(destFontSize, (int)(rowH * .48f));
                    int neighbourSize = Math.Min(destFontSize, (int)(rowH * .43f));
                    DrawField(pixels,w,h,fontName,destStr,titleSizeQueue,destX,maxDestW,
                        curY+rowH*.26f+m_FontManager.GetAscentPixels(fontName,titleSizeQueue)*.36f,rowTextColor,footer:true);
                    float y = curY + rowH*.74f + m_FontManager.GetAscentPixels(fontName,neighbourSize)*.36f;
                    bool both = !string.IsNullOrEmpty(row.Passed) && !string.IsNullOrEmpty(row.Upcoming);
                    float column = both ? (maxDestW - 12f) * .5f : maxDestW;
                    Color32 stopInk = SignLogicHelpers.QueueInk(row.Status, rowBg, true);
                    if (!string.IsNullOrEmpty(row.Passed))
                        DrawField(pixels,w,h,fontName,Tr("上站") + " " + row.Passed,neighbourSize,destX,column,y,
                            stopInk,footer:true);
                    if (!string.IsNullOrEmpty(row.Upcoming))
                        DrawField(pixels,w,h,fontName,Tr("下站") + " " + row.Upcoming,neighbourSize,destX+maxDestW-column,column,y,
                            stopInk,footer:true);
                }
                else if (style.LayoutPreset == InfoBoardLayoutPreset.RouteStrip && !string.IsNullOrEmpty(row.Upcoming))
                {
                    int topSize = Math.Min(destFontSize,(int)(rowH*.49f));
                    int viaSize = ScaleText((int)(rowH*.39f),(int)(rowH*.43f));
                    DrawField(pixels,w,h,fontName,destStr,topSize,destX,maxDestW,
                        curY+rowH*.27f+m_FontManager.GetAscentPixels(fontName,topSize)*.36f,rowTextColor,footer:true);
                    bool light = striped && SignLogicHelpers.ComputeRelativeLuminance(rowBg) > .35f;
                    DrawField(pixels,w,h,fontName,row.Passed+row.Upcoming,viaSize,destX,maxDestW,
                        curY+rowH*.75f+m_FontManager.GetAscentPixels(fontName,viaSize)*.36f,
                        light ? new Color32(155,15,15,255) : new Color32(255,101,94,255),footer:true,
                        split:row.Passed?.Length ?? 0,nextInk:light ? new Color32(0,94,49,255) : new Color32(67,236,144,255));
                }
                else
                {
                    float measuredDestW = Measure(fontName, destStr, destFontSize);
                    int rowDestFontSize = SignLogicHelpers.ComputeAutoFitFontSize(destFontSize, minDestFontSize, measuredDestW, maxDestW);
                    float destBaseY = curY + (rowH + m_FontManager.GetAscentPixels(fontName, rowDestFontSize) * 0.72f) * 0.5f;
                    DrawField(pixels, w, h, fontName, destStr, rowDestFontSize, destX, maxDestW, destBaseY, rowTextColor, footer:queue);
                }

                if (style.LayoutPreset != InfoBoardLayoutPreset.MinimalCard && i < visibleCount - 1)
                {
                    FillRect(pixels, w, h, padX, curY + rowH - 1, w - padX * 2, 1, new Color32(primary.r, primary.g, primary.b, 22));
                }

                curY += rowH;
            }

            PaintClock(ref LastClock,style,pixels,w);
            return UploadPixels(pixels, w, h, reuseTexture);
        }

        public static string GetDefaultStatusText(TransitVehicleStatus status)
        {
            switch (status)
            {
                case TransitVehicleStatus.Boarding:  return "正在上下客";
                case TransitVehicleStatus.Arriving:  return "即将进站";
                case TransitVehicleStatus.Departed:  return "已出站";
                case TransitVehicleStatus.EnRoute:   return "运行中";
                default:                             return "暂无班次";
            }
        }

        private static Color32 GetContrastingTextColor(Color32 bg)
        {
            return SignLogicHelpers.GetContrastingBadgeTextColor(bg);
        }

        private void DrawBackground(Color32[] pixels, int w, int h, SignStyleData style)
        {
            Color32 bg = style.BackgroundColor;
            bg.a = 255;

            bool drewPng = false;
            if (style.BackgroundMode == BackgroundMode.PngImage)
            {
                CachedPngImage png = m_PngManager.GetOrLoad(style.BackgroundPngName.ToString());
                if (png != null && png.Pixels != null && png.Width > 0 && png.Height > 0 &&
                    png.Pixels.Length >= png.Width * png.Height)
                {
                    m_PngBackgroundCache.CopyOrBlit(
                        pixels, w, h, png, png.Pixels, png.Width, png.Height, style.PngFitMode, bg);
                    float overlay = Mathf.Clamp(style.BackgroundOverlayAlpha, 0f, 0.90f);
                    if (overlay > 0.005f)
                    {
                        byte oa = (byte)(overlay * 255f);
                        SignLogicHelpers.ApplyOpaqueOverlay(pixels, bg, oa, m_OverlayLutR, m_OverlayLutG, m_OverlayLutB);
                    }
                    drewPng = true;
                }
            }

            if (!drewPng)
            {
                SignLogicHelpers.FillSolidOpaque(pixels, bg);
            }

            if (style.Pattern != BackgroundPattern.None)
            {
                ApplyProceduralPattern(pixels, w, h, bg, style.Pattern);
            }
        }

        private static void ApplyProceduralPattern(Color32[] pixels, int w, int h, Color32 baseBg, BackgroundPattern pattern)
        {
            ApplyProceduralPatternRect(pixels, w, h, 0, 0, w, h, baseBg, pattern);
        }

        private static void ApplyProceduralPatternRect(Color32[] pixels, int w, int h, int rx, int ry, int rw, int rh, Color32 baseBg, BackgroundPattern pattern)
        {
            float lum = (0.299f * baseBg.r + 0.587f * baseBg.g + 0.114f * baseBg.b) / 255f;
            byte patVal = lum > 0.55f ? (byte)0 : (byte)255;

            int x0 = Math.Max(0, rx);
            int y0 = Math.Max(0, ry);
            int x1 = Math.Min(w, rx + rw);
            int y1 = Math.Min(h, ry + rh);

            for (int y = y0; y < y1; y++)
            {
                int row = (h - 1 - y) * w;
                for (int x = x0; x < x1; x++)
                {
                    int alpha = 0;
                    switch (pattern)
                    {
                        case BackgroundPattern.BrushedMetal:
                            alpha = ((y % 3 == 0) ? 11 : 0) + (((x * 13 + y * 7) & 15) == 0 ? 7 : 0);
                            break;
                        case BackgroundPattern.FineGrid:
                            if ((x % 20) == 0 || (y % 20) == 0) alpha = 15;
                            break;
                        case BackgroundPattern.DiagonalStripe:
                            if (((x + y) % 18) < 4) alpha = 13;
                            break;
                        case BackgroundPattern.DotMatrix:
                            if ((x % 8) == 0 && (y % 8) == 0) alpha = 22;
                            break;
                    }

                    if (alpha > 0)
                    {
                        BlendPixel(ref pixels[row + x], patVal, patVal, patVal, alpha);
                    }
                }
            }
        }

        private string TruncateText(string fontName, string text, int pixelHeight, float maxWidth)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            if (Measure(fontName, text, pixelHeight) <= maxWidth)
                return text;

            const string ellipsis = "…";
            float ellW = Measure(fontName, ellipsis, pixelHeight);
            float avail = Math.Max(0f, maxWidth - ellW);

            float acc = 0f;
            int cut = 0;
            for (int i = 0; i < text.Length; i++)
            {
                int cp = char.ConvertToUtf32(text, i);
                int step = char.IsHighSurrogate(text[i]) ? 2 : 1;
                var g = m_FontManager.GetGlyph(fontName, cp, pixelHeight);
                float adv = g != null ? g.AdvanceWidth : 0f;
                if (acc + adv > avail)
                    break;
                acc += adv;
                cut = i + step;
                if (step == 2) i++;
            }

            return text.Substring(0, cut) + ellipsis;
        }

        private void DrawText(
            Color32[] pixels, int w, int h,
            string fontName, string text, int pixelHeight,
            float startX, float baselineY, Color32 color, int clipLeft = 0, int clipRight = int.MaxValue, int split = int.MaxValue, Color32 nextInk = default)
        {
            if (string.IsNullOrEmpty(text))
                return;

            float penX = startX;
            int left = Math.Max(0, clipLeft);
            int right = Math.Min(w, clipRight);
            if (left >= right) return;
            float inkLuma = SignLogicHelpers.GlyphLuma(color);
            for (int i = 0; i < text.Length; i++)
            {
                if (i >= split)
                {
                    color = nextInk;
                    inkLuma = SignLogicHelpers.GlyphLuma(color);
                    split = int.MaxValue;
                }
                int cp = char.ConvertToUtf32(text, i);
                if (char.IsHighSurrogate(text[i])) i++;

                RasterizedGlyph glyph = m_FontManager.GetGlyph(fontName, cp, pixelHeight);
                if (glyph == null)
                    continue;

                if (glyph.AlphaBitmap != null && glyph.Width > 0 && glyph.Height > 0)
                {
                    if (m_TextFlags != 0) glyph = StyleGlyph(glyph, pixelHeight);
                    int gx0 = (int)Math.Round(penX) + glyph.OffsetX;
                    int gy0 = (int)Math.Round(baselineY) + glyph.OffsetY;

                    int firstX = Math.Max(0, left - gx0);
                    int endX = Math.Min(glyph.Width, right - gx0);
                    int endY = Math.Min(glyph.Height, h - gy0);
                    for (int gy = Math.Max(0, -gy0); gy < endY && firstX < endX; gy++)
                    {
                        int py = gy0 + gy;
                        int unityRow = (h - 1 - py) * w + gx0;
                        int bmpRow = gy * glyph.Width;

                        for (int gx = firstX; gx < endX; gx++)
                        {
                            byte alpha = glyph.AlphaBitmap[bmpRow + gx];
                            if (alpha == 0) continue;

                            ref Color32 dst = ref pixels[unityRow + gx];
                            if (alpha == 255 && color.a == 255)
                            {
                                dst = color;
                                continue;
                            }
                            byte perceptualAlpha = SignLogicHelpers.ComputePerceptualGlyphAlpha(alpha, dst, inkLuma);
                            int finalAlpha = (perceptualAlpha * color.a) / 255;
                            BlendPixel(ref dst, color.r, color.g, color.b, finalAlpha);
                        }
                    }
                }

                penX += glyph.AdvanceWidth;
            }
        }

        private static void DrawChevronArrow(
            Color32[] pixels, int w, int h,
            int centerX, int centerY, int size, bool pointingRight, Color32 color)
        {
            int half = size / 2;
            float thickness = Math.Max(2.5f, size * 0.14f);

            int shaftLeft = centerX - half;
            int shaftRight = centerX + half;
            int shaftThickness = Math.Max(4, size / 8);
            int shaftHalf = shaftThickness / 2;
            FillRect(pixels, w, h, shaftLeft + (pointingRight ? 0 : shaftHalf + 1), centerY - shaftHalf, size - shaftHalf - 1, shaftThickness, color);

            int tipX = pointingRight ? shaftRight : shaftLeft;
            int dir = pointingRight ? -1 : 1;

            for (int dy = -half; dy <= half; dy++)
            {
                int py = centerY + dy;
                if (py < 0 || py >= h) continue;
                float exactX = tipX + dir * Math.Abs(dy) * 0.85f;
                int xStart = (int)Math.Floor(exactX - thickness);
                int xEnd = (int)Math.Ceiling(exactX + thickness);
                for (int px = xStart; px <= xEnd; px++)
                {
                    if (px < 0 || px >= w) continue;
                    float dist = Math.Abs(px - exactX);
                    if (dist <= thickness)
                    {
                        float cov = Mathf.Clamp01(thickness - dist + 0.5f);
                        int a = (int)(cov * color.a);
                        BlendPixel(ref pixels[(h - 1 - py) * w + px], color.r, color.g, color.b, a);
                    }
                }
            }
        }

        // Only the first full-width layer is guaranteed to cover untouched background.
        internal static void FillHeader(Color32[] pixels, int w, int h, int height, in SignStyleData style, Color32 ink, byte alpha)
        {
            if (style.BackgroundMode == BackgroundMode.SolidColor && style.Pattern == BackgroundPattern.None)
            {
                Color32 mixed = pixels[(h - 1) * w];
                BlendPixel(ref mixed, ink.r, ink.g, ink.b, alpha);
                SignLogicHelpers.FillOpaqueRange(pixels, (h - height) * w, height * w, mixed);
                return;
            }
            ink.a = alpha;
            FillRect(pixels, w, h, 0, 0, w, height, ink);
        }

        private static void FillRect(Color32[] pixels, int w, int h, int x, int y, int rw, int rh, Color32 color)
        {
            int x0 = Math.Max(0, x);
            int y0 = Math.Max(0, y);
            int x1 = Math.Min(w, x + rw);
            int y1 = Math.Min(h, y + rh);

            if (color.a == 255 && x0 == 0 && x1 == w && y1 > y0)
            {
                SignLogicHelpers.FillOpaqueRange(pixels, (h - y1) * w, (y1 - y0) * w, color);
                return;
            }
            for (int py = y0; py < y1; py++)
                FillSpan(pixels, (h - 1 - py) * w + x0, x1 - x0, color);
        }

        private static void FillSpan(Color32[] pixels, int start, int count, Color32 color)
        {
            if (count <= 0 || color.a == 0) return;
            if (color.a == 255)
            {
                SignLogicHelpers.FillOpaqueRange(pixels, start, count, color);
                return;
            }
            for (int i = start; i < start + count; i++)
                BlendPixel(ref pixels[i], color.r, color.g, color.b, color.a);
        }

        internal static void FillRoundedRect(Color32[] pixels, int w, int h, int x, int y, int rw, int rh, int radius, Color32 color)
        {
            int r = Math.Min(radius, Math.Min(rw, rh) / 2);
            int x0 = Math.Max(0, x);
            int y0 = Math.Max(0, y);
            int x1 = Math.Min(w, x + rw);
            int y1 = Math.Min(h, y + rh);

            for (int py = y0; py < y1; py++)
            {
                int row = (h - 1 - py) * w;
                // Only the top and bottom bands need corner coverage.
                if (py >= y + r && py < y + rh - r)
                {
                    FillSpan(pixels, row + x0, x1 - x0, color);
                    continue;
                }
                for (int px = x0; px < x1; px++)
                {
                    float dx = 0f;
                    if (px < x + r) dx = (x + r) - px;
                    else if (px >= x + rw - r) dx = px - (x + rw - r - 1);

                    float dy = 0f;
                    if (py < y + r) dy = (y + r) - py;
                    else if (py >= y + rh - r) dy = py - (y + rh - r - 1);

                    if (dx > 0f && dy > 0f)
                    {
                        float dist = Mathf.Sqrt(dx * dx + dy * dy);
                        if (dist > r + 0.5f) continue;
                        float cov = Mathf.Clamp01(r + 0.5f - dist);
                        BlendPixel(ref pixels[row + px], color.r, color.g, color.b, (int)(color.a * cov));
                    }
                    else
                    {
                        BlendPixel(ref pixels[row + px], color.r, color.g, color.b, color.a);
                    }
                }
            }
        }

        private static void FillCircle(Color32[] pixels, int w, int h, int cx, int cy, int r, Color32 color)
        {
            for (int py = Math.Max(0, cy - r - 1); py <= Math.Min(h - 1, cy + r + 1); py++)
            {
                int row = (h - 1 - py) * w;
                for (int px = Math.Max(0, cx - r - 1); px <= Math.Min(w - 1, cx + r + 1); px++)
                {
                    float d = Mathf.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy));
                    if (d <= r + 0.5f)
                    {
                        float cov = Mathf.Clamp01(r + 0.5f - d);
                        BlendPixel(ref pixels[row + px], color.r, color.g, color.b, (int)(color.a * cov));
                    }
                }
            }
        }

        private static void BlendPixel(ref Color32 dst, byte sr, byte sg, byte sb, int sa)
        {
            if (sa <= 0) return;
            if (sa >= 255)
            {
                dst = new Color32(sr, sg, sb, 255);
                return;
            }
            int inv = 255 - sa;
            dst.r = (byte)((sr * sa + dst.r * inv) / 255);
            dst.g = (byte)((sg * sa + dst.g * inv) / 255);
            dst.b = (byte)((sb * sa + dst.b * inv) / 255);
            dst.a = 255;
        }

        // Allow the regression host to inspect the same pixels without a Unity graphics device.
        internal Action<Color32[], int, int> PixelSink { get; set; }
        private Texture2D UploadPixels(Color32[] pixels, int w, int h, Texture2D reuseTexture)
        {
            m_Bands = null;
            if (PixelSink != null)
            {
                PixelSink(pixels, w, h);
                return null;
            }
            return UploadToUnity(pixels,w,h,reuseTexture);
        }

        private static Texture2D UploadToUnity(Color32[] pixels, int w, int h, Texture2D reuseTexture)
        {
            Texture2D tex = reuseTexture;
            if (tex == null || tex.width != w || tex.height != h)
            {
                if (tex != null) UnityEngine.Object.Destroy(tex);
                tex = new Texture2D(w, h, TextureFormat.RGBA32, mipChain: true, linear: false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Trilinear,
                    anisoLevel = 8,
                    mipMapBias = -0.5f
                };
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: true, makeNoLongerReadable: false);
            return tex;
        }
    }
}
