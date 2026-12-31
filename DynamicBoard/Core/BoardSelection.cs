using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using DynamicBoard.Components;
using Unity.Entities;
using Unity.Mathematics;

namespace DynamicBoard.Core
{
    // The snapshot deliberately omits the render cache, live distances and arrival rows.
    internal sealed class BoardSelection
    {
        public DynamicSignData Data;
        public SignStyleData Style;
        public InfoBoardBinding Binding;
        public StreetSignTarget[] Arms;
        public InfoBoardStopFilter[] Stops;
        public InfoBoardRouteOverride[] Routes;

        public static StreetSignTarget Editable(StreetSignTarget item)
        {
            item.CachedDistanceMeters = item.CachedWorldYawRadians = 0;
            item.IsValid = 0;
            return item;
        }

        private static bool SameRows<T>(T[] a, T[] b, Func<T,T,bool> match)
        {
            int count = a?.Length ?? 0;
            if (count != (b?.Length ?? 0)) return false;
            for (int i = 0; i < count; i++) if (!match(a[i], b[i])) return false;
            return true;
        }

        // Street routing may project any sign onto a nearby edge after placement.
        // Only the mounting mode records whether the user actually snapped to it.
        internal static bool WasAligned(DynamicSignData data) => data.Mode == SignMode.StreetFingerpost
            ? data.Mount == MountType.RoadEdge : data.AttachedBuilding != Entity.Null;

        internal bool SameHousing(DynamicSignData data) =>
            Data.Size == data.Size && Data.Mount == data.Mount && Data.EffectiveWidth == data.EffectiveWidth &&
            Data.SurfaceNormal.Equals(data.SurfaceNormal) && Data.SupportExtension == data.SupportExtension;

        internal void RestoreHousing(ref DynamicSignData data)
        {
            data.Size = Data.Size;
            data.WallWidthCm = Data.EffectiveWidth;
            data.Mount = Data.Mount;
            data.SurfaceNormal = Data.SurfaceNormal;
            data.SupportExtension = Data.SupportExtension;
        }

        public bool Same(BoardSelection other)
        {
            if (other == null) return false;
            var a = Data;
            // Match the fields restored in SignCheckpoint, excluding live road projection.
            if (a.Mode != other.Data.Mode || !SameHousing(other.Data) || !Style.Equals(other.Style)) return false;
            if (a.Mode == SignMode.StreetFingerpost)
                return SameRows(Arms, other.Arms, (x,y) => Editable(x).Equals(Editable(y)));
            return Binding.DisplayAllStops == other.Binding.DisplayAllStops &&
                Binding.TransportMask == other.Binding.TransportMask &&
                Binding.CustomStationName.Equals(other.Binding.CustomStationName) &&
                SameRows(Stops, other.Stops, (x,y) => x.StopEntity == y.StopEntity) &&
                SameRows(Routes, other.Routes, (x,y) => x.RouteEntity == y.RouteEntity &&
                    x.CustomOriginDestination.Equals(y.CustomOriginDestination));
        }
    }

    internal struct BoardPose
    {
        public float3 Delta;
        public float Yaw;
        public bool Hold;
        public bool Same(BoardPose other) => Delta.Equals(other.Delta) && Yaw == other.Yaw && Hold == other.Hold;
    }

    // Dragging and Undo have different baselines, even after suspending the tool.
    internal sealed class BoardMovement
    {
        public readonly BoardPose Entry;
        private BoardPose beforeDrag;
        public BoardMovement(BoardPose entry) { Entry = entry; }
        public bool Changed(BoardPose pose) => !Entry.Same(pose);
        public void BeginDrag(BoardPose pose) => beforeDrag = pose;
        public BoardPose CancelDrag() => beforeDrag;
    }

    internal readonly struct BoardTicket
    {
        private readonly int session, revision, index, version;
        internal BoardTicket(int session, int revision, int index, int version)
        {
            this.session = session; this.revision = revision;
            this.index = index; this.version = version;
        }
        internal bool Matches(int city, int visit, Entity e) =>
            session == city && revision == visit && index == e.Index && version == e.Version;
    }

    internal static class BoardInput
    {
        // Called after the UI visit, selection and drag checks in Accept.
        internal static bool CanEdit(BoardFlow flow, string action, bool infoBoard)
        {
            bool content = flow.Step == 3 && flow.Placed;
            switch (action)
            {
                case "setPlacementWallWidth": case "setPlacementSize": case "setPlacementMount": return infoBoard && flow.Placing;
                case "setAppearance": return content || flow.Placing && !infoBoard;
                case "setSelectedWallWidth": case "listTemplates": case "importTemplate": case "openTemplates": case "exportTemplate":
                case "setSelectedBoardSize": case "setSelectedMount": return infoBoard && content;
                case "setTargetDirection": return content && !infoBoard;
                case "toggleSupport": case "setDraftValue": case "resetDraftPosition":
                    return flow.Step == 4 && flow.Placed;
                default: return content;
            }
        }

        internal static bool TrySetDirection(ref StreetSignTarget item, int mode)
        {
            if (mode < 0 || mode > (int)ArmDirectionMode.TurnRight) return false;
            item.DirectionMode = (ArmDirectionMode)mode;
            return true;
        }

        // A fresh wall sign has 3 cm clearance. A free sign starts facing the camera.
        internal static bool HasPreviewOffsets(float elevation, float normal, float yaw, float initialYaw) =>
            Math.Abs(elevation) > .00001f || Math.Abs(normal - .03f) > .00001f ||
            Math.Abs(Math.IEEERemainder(yaw - initialYaw, 360)) > .0001;

        // The bridge only sends JSON.stringify on arrays of 1–3 strings or two
        // non-negative route IDs and one string. Reject extra or malformed tokens.
        private static readonly Regex Token = new Regex(
            "\\G\\s*(?:\"(?<text>(?:[^\"\\\\\\x00-\\x1f]|\\\\(?:[\"\\\\/bfnrt]|u[0-9a-fA-F]{4}))*)\"|(?<id>[0-9]+))\\s*",
            RegexOptions.CultureInvariant);

        // Backgrounds and all three ad slots share a menu. Offer only names the
        // native setters can return unchanged, including the intentional empty slot.
        internal static IReadOnlyList<string> BackgroundNames(IReadOnlyList<string> names)
        {
            var choices = new List<string>(names.Count);
            foreach (string name in names)
                if (name == SignLogicHelpers.SafeAd(name)) choices.Add(name);
            return choices;
        }

        public static string Escape(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            StringBuilder encoded = null;
            for (int i = 0; i < text.Length; ++i)
            {
                char c = text[i];
                if (c < ' ' || c == '"' || c == '\\')
                {
                    if (encoded == null) encoded = new StringBuilder(text.Length + 8).Append(text, 0, i);
                    if (c < ' ') encoded.Append("\\u").Append(((int)c).ToString("x4"));
                    else encoded.Append('\\').Append(c);
                }
                else encoded?.Append(c);
            }
            return encoded == null ? text : encoded.ToString();
        }

        public static bool TryRead(string field, string json, out string[] args)
        {
            args = null;
            if (string.IsNullOrEmpty(json) || json.Length > 2048 || json[0] != '[') return false;
            int count;
            switch (field)
            {
                case "setTargetLabel": count = 2; break;
                case "setRouteOverride": case "setPosters": count = 3; break;
                case "setStationName": case "setHeaderSubtitle": case "setScrollNoticeText": count = 1; break;
                default: return false;
            }
            int at = 1;
            var values = new string[count];
            for (int i = 0; i < count; i++)
            {
                Match match = Token.Match(json, at);
                if (!match.Success) return false;
                at += match.Length;
                if (at >= json.Length || json[at++] != (i + 1 == count ? ']' : ',')) return false;
                var id = match.Groups["id"];
                if (field == "setRouteOverride" && i < 2)
                {
                    if (!id.Success || !int.TryParse(id.Value, out _)) return false;
                    values[i] = id.Value;
                    continue;
                }
                if (id.Success) return false;
                var value = Regex.Unescape(match.Groups["text"].Value).Trim();
                if (Encoding.UTF8.GetByteCount(value) > (field == "setScrollNoticeText" ? 125 : 61)) return false;
                values[i] = value;
            }
            if (at != json.Length) return false;
            args = values;
            return true;
        }
    }
}
