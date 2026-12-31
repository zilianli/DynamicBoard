using System;
using Colossal.UI.Binding;
using DynamicBoard.Components;
using DynamicBoard.Core;
using Unity.Collections;
using Unity.Entities;

namespace DynamicBoard.Systems
{
    public partial class DynamicBoardUISystem
    {
        private ValueBinding<string> m_FlowJson;
        private BoardTicket? m_Ticket;
        private BoardTicket? m_LastEdit, m_PreviousEdit;

        private void BindSteps()
        {
            AddBinding(m_FlowJson = new ValueBinding<string>(kGroup, "flowJson", "{}"));
            AddBinding(new TriggerBinding<int, int, int, int>(kGroup, "expectStep", (city, visit, id, version) =>
                m_Ticket = new BoardTicket(city, visit, id, version)));
            AddBinding(StepTrigger<int>("goStep", m_Tool.GoStep));
            AddBinding(StepTrigger("nextStep", m_Tool.NextStep));
            AddBinding(StepTrigger("stepBack", m_Tool.StepBack));
            AddBinding(StepTrigger<bool>("pickExisting", m_Tool.PickExisting));
            AddBinding(StepTrigger<bool>("setAgain", on => { m_Tool.Flow.Again = on; PushImmediateUiState(); }));
            AddBinding(StepTrigger("undoStep", m_Tool.UndoStep));
            AddBinding(StepTrigger("cancelDrag", m_Tool.CancelDrag));
            AddBinding(StepTrigger<bool>("setPanelHover", on => m_Tool.PanelHover = on));
            AddBinding(StepTrigger<bool>("setEditorBlocked", on => m_Tool.EditorBlocked = on));
            AddBinding(new TriggerBinding<int, int, string, string>(kGroup, "commitText", CommitText));
        }

        private static string Flag(bool value) => value ? "true" : "false";

        private string FlowJson(SignStyleData style)
        {
            var f = m_Tool.Flow;
            var e = m_Tool.SelectedSign;
            var back = f.Right(m_Tool.Dragging).ToString().ToLowerInvariant();
            string layout = SignLogicHelpers.EffectivePanelLayout(style.LayoutPreset, style.PanelLayout.ToString());
            string category = layout.Length == 0 ? "" : layout.Substring(0, 1);
            string cover = f.Step == 3 ? CoverFields(style) :
                $"\"headerTextColor\":\"{ToHexColor(style.HeaderTextColor)}\",\"frameColor\":\"{ToHexColor(style.FrameColor)}\"";
            return $"{{\"step\":{f.Step},\"reached\":{f.Reached},\"placed\":{Flag(f.Placed)},\"editing\":{Flag(f.Editing)}," +
                $"\"presetCategory\":\"{EscapeJson(category)}\",\"hasOffsets\":{Flag(m_Tool.HasPreviewOffsets)}," +
                $"\"menu\":{Flag(f.Menu)},\"chosen\":{Flag(f.Chosen)}," +
                $"\"existing\":{Flag(f.PickingExisting)},\"again\":{Flag(f.Again)},\"back\":\"{back}\",\"canUndo\":{Flag(m_Tool.CanUndo)}," +
                $"\"gone\":{Flag(m_Tool.Gone)},\"dragging\":{Flag(m_Tool.Dragging)},\"index\":{e.Index},\"version\":{e.Version}," +
                $"\"kind\":{(int)m_Tool.PlacingKind},\"left\":{Flag(m_Tool.LeftInPlace)},\"session\":{m_Tool.Session}," +
                $"\"colors\":{{\"bgColor\":\"{ToHexColor(style.BackgroundColor)}\",\"primaryColor\":\"{ToHexColor(style.PrimaryTextColor)}\"," +
                $"\"headerBgColor\":\"{ToHexColor(style.HeaderBgColor)}\",{cover}}}," +
                $"\"feedback\":\"{EscapeJson(f.Feedback)}\",\"feedbackError\":{Flag(f.FeedbackError)}," +
                $"\"revision\":{m_Tool.Revision},\"backRequest\":{m_Tool.BackRequest},\"snapped\":{Flag(m_Tool.Snapped)},\"problem\":\"{EscapeJson(m_Tool.Problem)}\"}}";
        }

        // All editor commands are preceded by a one-use ticket from the displayed
        // visit. A delayed click must not edit a replacement with the same index.
        private bool Accept(string action)
        {
            var ticket = m_Ticket;
            m_Ticket = null;
            if (!ticket.HasValue || !m_Tool.BoardActive || !m_Tool.EnsureSelection() ||
                !ticket.Value.Matches(m_Tool.Session, m_Tool.Revision, m_Tool.SelectedSign)) return false;
            var f = m_Tool.Flow;
            switch (action)
            {
                case "setTextInputFocused": case "setPanelHover": case "setEditorBlocked":
                case "cancelDrag": case "stepBack": return true;
            }
            if (m_Tool.Dragging) return false;
            switch (action)
            {
                case "setUiLanguage": case "setSignLighting": case "goStep":
                case "undoStep": case "previewSign": return true;
                case "nextStep": return f.Placed && f.Step >= 3;
                case "setMode": return f.Menu;
                case "pickExisting": return f.Menu || f.PickingExisting;
                case "setSnapRoadEdge": case "setUnderground": case "setAllowAnarchy":
                case "resetPreviewOffsets": case "adjustPreviewYaw": case "adjustPreviewElevation": case "adjustPreviewNormal":
                    return f.Placing;
                case "setAgain": return f.Step == 3 && f.Placed && !f.Editing;
                default: return BoardInput.CanEdit(f, action, m_Tool.PlacingKind == SignMode.TransitInfoBoard);
            }
        }

        private TriggerBinding StepTrigger(string name, Action apply) =>
            new TriggerBinding(kGroup, name, () => { if (Accept(name)) apply(); });
        private TriggerBinding<T> StepTrigger<T>(string name, Action<T> apply) =>
            new TriggerBinding<T>(kGroup, name, value => { if (Accept(name)) apply(value); });
        private TriggerBinding<T,U> StepTrigger<T,U>(string name, Action<T,U> apply) =>
            new TriggerBinding<T,U>(kGroup, name, (a,b) => { if (Accept(name)) apply(a,b); });
        private TriggerBinding<T,U,V> StepTrigger<T,U,V>(string name, Action<T,U,V> apply) =>
            new TriggerBinding<T,U,V>(kGroup, name, (a,b,c) => { if (Accept(name)) apply(a,b,c); });

        private void CommitText(int index, int version, string field, string json)
        {
            var ticket = m_Ticket;
            m_Ticket = null;
            var sign = new Entity { Index = index, Version = version };
            if (!ticket.HasValue || !m_Tool.BoardActive || !m_Tool.ValidSign(sign) ||
                !BoardInput.TryRead(field, json, out var args)) return;
            bool current = m_Tool.Flow.Step == 3 && sign == m_Tool.SelectedSign &&
                ticket.Value.Matches(m_Tool.Session, m_Tool.Revision, sign);
            if (!current && !(m_PreviousEdit.HasValue && sign != m_Tool.SelectedSign &&
                m_PreviousEdit.Value.Equals(ticket.Value) && ticket.Value.Matches(m_Tool.Session, m_PreviousVisit, sign))) return;
            var data = EntityManager.GetComponentData<DynamicSignData>(sign);
            if (field == "setTargetLabel")
            {
                if (data.Mode != SignMode.StreetFingerpost) return;
                int arm = FindStreetArm(sign, args[0]);
                if (arm < 0) return;
                m_StreetSystem.SetTargetCustomLabel(sign, arm, args[1]);
            }
            else
            {
                if (data.Mode != SignMode.TransitInfoBoard) return;
                if (field == "setStationName")
                {
                    var binding = EntityManager.GetComponentData<InfoBoardBinding>(sign);
                    binding.CustomStationName = new FixedString64Bytes(args[0]);
                    EntityManager.SetComponentData(sign, binding);
                    m_TransitSystem.ForceRefreshBoard(sign, refreshCandidatesNow:false);
                }
                else if (field == "setRouteOverride")
                {
                    int route = int.Parse(args[0]), ver = int.Parse(args[1]);
                    var target = new Entity { Index = route, Version = ver };
                    if (!EntityManager.Exists(target) || EntityManager.HasComponent<Game.Common.Deleted>(target)) return;
                    m_TransitSystem.SetRouteOverride(sign, route, ver, args[2]);
                }
                else
                {
                    var style = EntityManager.GetComponentData<SignStyleData>(sign);
                    if (field == "setHeaderSubtitle") style.HeaderSubtitle = new FixedString64Bytes(args[0]);
                    else if (field == "setScrollNoticeText") style.ScrollNoticeText = new FixedString128Bytes(args[0]);
                    else if (field == "setPosters")
                    {
                        style.Poster1 = new FixedString64Bytes(SignLogicHelpers.NormalizePoster(args[0]));
                        style.Poster2 = new FixedString64Bytes(SignLogicHelpers.NormalizePoster(args[1]));
                        style.Poster3 = new FixedString64Bytes(SignLogicHelpers.NormalizePoster(args[2]));
                    }
                    else return;
                    EntityManager.SetComponentData(sign, style);
                    data.ContentRevision++;
                    EntityManager.SetComponentData(sign, data);
                    if (!EntityManager.HasComponent<SignDirtyTag>(sign)) EntityManager.AddComponent<SignDirtyTag>(sign);
                    if (current) m_Tool.PendingStyle = style;
                }
            }
            PushImmediateUiState();
        }

        private int m_LastSession, m_LastVisit, m_PreviousVisit;
        private void RememberVisit()
        {
            // Permit a late text command only for the immediately preceding sign,
            // never for the visit before an Undo on the same entity.
            if (m_LastSession != m_Tool.Session)
            {
                m_LastSession = m_Tool.Session;
                m_LastVisit = m_PreviousVisit = 0;
                m_Ticket = m_LastEdit = m_PreviousEdit = null;
            }
            if (m_LastVisit == m_Tool.Revision) return;
            var e = m_Tool.SelectedSign;
            if (m_LastEdit.HasValue)
            {
                m_PreviousVisit = m_LastVisit;
                m_PreviousEdit = m_LastEdit.Value.Matches(m_Tool.Session, m_LastVisit, e) ? (BoardTicket?)null : m_LastEdit;
            }
            if (m_PreviousEdit.HasValue && m_PreviousEdit.Value.Matches(m_Tool.Session, m_PreviousVisit, e))
                m_PreviousEdit = null;
            m_LastVisit = m_Tool.Revision;
            m_LastEdit = m_Tool.Flow.Step == 3 && m_Tool.Flow.Placed
                ? new BoardTicket(m_Tool.Session, m_LastVisit, e.Index, e.Version) : (BoardTicket?)null;
        }
    }
}
