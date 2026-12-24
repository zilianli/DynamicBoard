using System;
using System.Collections.Generic;
using DynamicBoard.Components;
using DynamicBoard.Core;
using UnityEngine;

namespace DynamicBoard.Rendering
{
    // Passenger-information faces modelled on Chinese, German, French and Italian displays.
    // They only show what the simulation knows: line, direction, neighbouring stops, vehicle
    // state and passengers waiting. There is no invented timetable, platform or crowding data.
    public sealed partial class DynamicTextureBaker
    {
        private struct Area
        {
            public int X, Y, W, H;
            public Area(int x, int y, int w, int h) { X = x; Y = y; W = w; H = h; }
            public int Right => X + W;
            public int Bottom => Y + H;
            public Area Inset(int dx, int dy) => new Area(X + dx, Y + dy, W - 2 * dx, H - 2 * dy);
        }

        private enum Side : byte { Left, Center, Right }

        private static readonly Color32 kGo = new Color32(21, 128, 61, 255);
        private static readonly Color32 kGoText = new Color32(74, 222, 128, 255);
        private static readonly Color32 kWhite = new Color32(255, 255, 255, 255);
        private static readonly Color32 kInk = new Color32(9, 9, 11, 255);

        // Set for the duration of one bake.
        private Color32[] m_Px;
        private int m_PxW, m_PxH;
        private string m_PxFont;
        private SignStyleData m_Pids;

        private void DrawPids(Color32[] pixels, int w, int h, string font, in SignStyleData style, string station,
            List<TransitLineDisplayRow> rows, RowPlanResult plan, string prompt, int adTick, bool rounded,
            BoardSize size, bool platform)
        {
            m_Px = pixels; m_PxW = w; m_PxH = h; m_PxFont = font; m_Pids = style;
            try
            {
                bool narrow = w <= 512;
                bool live = plan.VisibleRows.Count > 0;
                int side = rounded ? w / 18 : w / 45;
                Area Zone(int i)
                {
                    var r = m_Panels[i];
                    int x = w * r.X / 20, y = h * r.Y / 20;
                    return new Area(x, y, w * (r.X + r.W) / 20 - x, h * (r.Y + r.H) / 20 - y);
                }

                var body = Zone(1);
                if (m_Panels[3].W > 0)
                {
                    var ad = Zone(3);
                    var picture = RenderAd(style, adTick, ad.W, ad.H, out int count);
                    AdCount = count;
                    if (picture != null)
                        for (int j = 0; j < ad.H; j++)
                            Array.Copy(picture, j * ad.W, pixels, (h - ad.Bottom + j) * w + ad.X, ad.W);
                    else if (ad.Y == body.Y && ad.H == body.H && (body.Right == ad.X || ad.Right == body.X))
                        // Without a usable picture the timetable takes the space.
                        body = new Area(Math.Min(body.X, ad.X), body.Y, body.W + ad.W, body.H);
                }
                var lead = live ? rows[plan.VisibleRows[0].rowIndex] : default;
                if (m_Panels[0].W > 0) PidsHeader(Zone(0), side, station, in lead, live && platform, narrow || body.W < 560);
                if (m_Panels[2].W > 0) PidsNotice(Zone(2), side, platform);

                var inner = new Area(body.X + side, body.Y + 6, body.W - 2 * side, body.H - 12);
                if (!live)
                    Put(prompt, inner, Math.Min(34, inner.H / 2), style.PrimaryTextColor, Side.Center);
                else if (!platform)
                    PidsHall(inner, rows, plan, inner.W < 560);
                else if (inner.W < 560)
                    PidsTallPlatform(inner, station, rows, in lead);
                else switch (style.LayoutPreset)
                {
                    case InfoBoardLayoutPreset.PidsGermany: PidsGermanPlatform(inner, station, rows, in lead); break;
                    case InfoBoardLayoutPreset.PidsFrance: PidsFrenchPlatform(inner, rows, in lead); break;
                    case InfoBoardLayoutPreset.PidsItaly: PidsItalianPlatform(inner, station, rows, in lead); break;
                    default: PidsChinesePlatform(inner, station, rows, in lead); break;
                }
            }
            finally { m_Px = null; m_Pids = default; }
        }

        // ---- text and shapes -------------------------------------------------

        // Shrinks to three quarters first. Longer text follows the board's overflow setting.
        private void Put(string text, Area a, int nominal, Color32 ink, Side side = Side.Left, bool still = false, int floor = 55)
        {
            if (string.IsNullOrEmpty(text) || a.W < 8 || a.H < 8) return;
            int size = ScaleText(Math.Min(nominal, a.H * 4 / 5), a.H * 9 / 10);
            float width = Measure(m_PxFont, text, size);
            if (width > a.W)
            {
                size = SignLogicHelpers.ComputeAutoFitFontSize(size, still ? Math.Min(size, 13) : Math.Min(size, Math.Max(17, size * floor / 100)), width, a.W);
                width = Measure(m_PxFont, text, size);
            }
            float baseline = a.Y + a.H * .5f + m_FontManager.GetAscentPixels(m_PxFont, size) * .36f;
            if (width > a.W && !still)
            {
                DrawField(m_Px, m_PxW, m_PxH, m_PxFont, text, size, a.X, a.W, baseline, ink, false, true);
                return;
            }
            if (width > a.W) { text = TruncateText(m_PxFont, text, size, a.W); width = Measure(m_PxFont, text, size); }
            float free = a.W - width;
            float x = side == Side.Left ? AlignText(a.X, free, 0f) : a.X + (side == Side.Center ? free * .5f : free);
            DrawText(m_Px, m_PxW, m_PxH, m_PxFont, text, size, x, baseline, ink, a.X, a.Right + 1);
        }

        private int WidthOf(string text, int size) => (int)Math.Ceiling(Measure(m_PxFont, text ?? "", ScaleText(size, 200)));

        private void Box(Area a, int radius, Color32 color)
        {
            if (a.W > 0 && a.H > 0) FillRoundedRect(m_Px, m_PxW, m_PxH, a.X, a.Y, a.W, a.H, Math.Min(radius, Math.Min(a.W, a.H) / 2), color);
        }

        private void Bar(Area a, Color32 color) => FillRect(m_Px, m_PxW, m_PxH, a.X, a.Y, a.W, a.H, color);

        private void Outline(Area a, int radius, Color32 line, Color32 fill, int thickness = 2)
        {
            Box(a, radius, line);
            Box(a.Inset(thickness, thickness), Math.Max(1, radius - thickness), fill);
        }

        private static Color32 Mix(Color32 a, Color32 b, int percent) => new Color32(
            (byte)((a.r * (100 - percent) + b.r * percent) / 100), (byte)((a.g * (100 - percent) + b.g * percent) / 100),
            (byte)((a.b * (100 - percent) + b.b * percent) / 100), 255);

        // Card surfaces follow the row colours, so recolouring a board keeps the design intact.
        private Color32 Surface(int slot)
        {
            if (m_Pids.AlternateRows == 1) return m_Pids.RowBackground(slot);
            var bg = m_Pids.BackgroundColor;
            return Mix(bg, SignLogicHelpers.GetContrastingBadgeTextColor(bg), (slot & 1) == 0 ? 10 : 6);
        }

        private Color32 Text(Color32 bg) => ReadableRowInk(m_Pids.PrimaryTextColor, bg);
        private Color32 Muted(Color32 bg) => ReadableRowInk(m_Pids.SecondaryTextColor, bg);
        private Color32 Accent(Color32 bg) => ReadableRowInk(m_Pids.AccentColor, bg);
        private static Color32 On(Color32 bg) => SignLogicHelpers.GetContrastingBadgeTextColor(bg);
        private Color32 LineOf(in TransitLineDisplayRow row) => row.LineColor.a == 0 ? m_Pids.AccentColor : row.LineColor;

        private static bool Live(TransitVehicleStatus s) => s == TransitVehicleStatus.Boarding || s == TransitVehicleStatus.Arriving;

        private Color32 StatusInk(TransitVehicleStatus status, Color32 bg)
        {
            if (status == TransitVehicleStatus.Boarding) return ReadableRowInk(kGoText, bg);
            return status == TransitVehicleStatus.Arriving ? Accent(bg) : Muted(bg);
        }

        private Color32 StatusFill(TransitVehicleStatus status, Color32 bg)
        {
            if (status == TransitVehicleStatus.Boarding) return kGo;
            return status == TransitVehicleStatus.Arriving ? m_Pids.AccentColor
                : Mix(bg, m_Pids.SecondaryTextColor, status == TransitVehicleStatus.EnRoute ? 26 : 14);
        }

        private string Destination(in TransitLineDisplayRow row)
        {
            string name = string.IsNullOrWhiteSpace(row.PortraitDest)
                ? SignLogicHelpers.PortraitDestination(row.OriginDestination, row.HasCustomOverride) : row.PortraitDest;
            return row.HasCustomOverride ? name : BoardText.Route(name, m_Language);
        }

        private string NextStop(in TransitLineDisplayRow row) =>
            string.IsNullOrWhiteSpace(row.PortraitNext) ? null : Labeled("下一站", row.PortraitNext);

        private static string Waiting(in TransitLineDisplayRow row) =>
            string.IsNullOrWhiteSpace(row.PortraitWait) ? "—" : row.PortraitWait;

        private Area LineBadge(in TransitLineDisplayRow row, Area a, int nominal, int radius = 6, Side side = Side.Center)
        {
            var color = LineOf(in row);
            string number = string.IsNullOrWhiteSpace(row.LineNumber) ? "—" : row.LineNumber;
            a = Fit(a, number, nominal, 22, a.H * 4 / 3, side);
            // A blue line on a blue board keeps its shape through a light rim.
            var under = m_Px[(m_PxH - 1 - (a.Y + a.H / 2)) * m_PxW + a.X + a.W / 2];
            if (SignLogicHelpers.ComputeContrastRatio(color, under) < 1.7f)
                Outline(a, radius, Mix(On(under), under, 15), color);
            else Box(a, radius, color);
            Put(number, a.Inset(4, 0), nominal, On(color), Side.Center, true);
            return a;
        }

        private Area StatusChip(in TransitLineDisplayRow row, Area a, int nominal, Color32 bg, int radius = 7, Side side = Side.Center)
        {
            var fill = StatusFill(row.Status, bg);
            a = Fit(a, StatusOf(in row), nominal, 30, a.H * 2, side);
            Box(a, radius, fill);
            Put(StatusOf(in row), a.Inset(8, 0), nominal, On(fill), Side.Center, true);
            return a;
        }

        // A coloured frame hugs its text; the given area is only the most it may take.
        private Area Fit(Area a, string text, int nominal, int padding, int least, Side side)
        {
            int w = Math.Min(a.W, Math.Max(least, WidthOf(text, Math.Min(nominal, a.H * 4 / 5)) + padding));
            int x = side == Side.Left ? a.X : side == Side.Right ? a.Right - w : a.X + (a.W - w) / 2;
            return new Area(x, a.Y, w, a.H);
        }

        // ---- header and notice ----------------------------------------------

        private void PidsHeader(Area a, int side, string station, in TransitLineDisplayRow lead, bool platform, bool compact)
        {
            var preset = m_Pids.LayoutPreset;
            bool tinted = platform && preset == InfoBoardLayoutPreset.PidsChina;
            Color32 bg = tinted ? LineOf(in lead) : m_Pids.HeaderBgColor;
            Color32 ink = tinted ? On(bg) : ReadableRowInk(m_Pids.HeaderTextColor, bg);
            bg.a = 255;
            Bar(a, bg);
            if (!platform && (preset == InfoBoardLayoutPreset.PidsChina || preset == InfoBoardLayoutPreset.PidsItaly))
                Bar(new Area(a.X, a.Bottom - 4, a.W, 4), m_Pids.AccentColor);
            var c = a.Inset(side, 0);
            if (!m_Pids.ClockFloating)
            {
                c.W -= PlaceClock(m_Pids, m_PxW, m_PxH, c.X, c.Y + 1, c.W, c.H - 6);
                LastClock.Bg = bg;
                LastClock.Ink = tinted ? ink : preset == InfoBoardLayoutPreset.PidsGermany ? ink : Accent(bg);
            }
            string name = string.IsNullOrWhiteSpace(station) ? Tr("待绑定站点") : station.Trim();
            int big = Math.Min(a.H * 60 / 100, m_PxH > 600 ? 46 : 54);
            if (platform && !compact)
            {
                bool heading = preset == InfoBoardLayoutPreset.PidsChina || preset == InfoBoardLayoutPreset.PidsGermany;
                int bw = Math.Min(c.W / 4, Math.Max(a.H, WidthOf(lead.LineNumber, big) + 26));
                var badge = new Area(c.X, a.Y + a.H * 17 / 100, bw, a.H * 66 / 100);
                if (tinted)
                {
                    Box(badge, 8, kWhite);
                    Put(lead.LineNumber, badge.Inset(4, 0), big, ReadableRowInk(bg, kWhite), Side.Center, true);
                }
                else LineBadge(in lead, badge, big, preset == InfoBoardLayoutPreset.PidsItaly ? 8 : 40);
                c.X += bw + 16; c.W -= bw + 16;
                string text = heading ? (preset == InfoBoardLayoutPreset.PidsChina ? Tr("开往") + " " : "") + Destination(in lead) : name;
                Put(text, c, big, ink);
                return;
            }
            if (!compact)
            {
                string custom = m_Pids.HeaderSubtitle.ToString().Trim();
                string title = custom.Length > 0 ? custom : Tr("出发信息");
                int tw = Math.Min(c.W * 45 / 100, WidthOf(title, big) + 4);
                Put(title, new Area(c.X, c.Y, tw, c.H), big, preset == InfoBoardLayoutPreset.PidsGermany || preset == InfoBoardLayoutPreset.PidsChina ? ink : Accent(bg));
                c.X += tw + 22; c.W -= tw + 22;
                Put(name, c, big * 7 / 8, Mix(ink, bg, 6));
                return;
            }
            Put(name, c, big, ink);
        }

        private void PidsNotice(Area a, int side, bool platform)
        {
            string text = Tr(m_Pids.ScrollNoticeText.ToString().Trim());
            Color32 bg = m_Pids.ScrollBgColor;
            bool alert = platform && m_Pids.LayoutPreset == InfoBoardLayoutPreset.PidsFrance;
            Color32 mark = alert ? new Color32(220, 38, 38, 255) : m_Pids.AccentColor;
            Bar(a, bg);
            Bar(new Area(a.X, a.Y, a.W, 2), Mix(bg, mark, 70));
            if (text.Length == 0) return;
            var c = a.Inset(side, 0);
            if (c.W >= 560)
            {
                string label = Tr("温馨提示");
                int size = Math.Min(27, a.H * 56 / 100);
                var chip = new Area(c.X, a.Y + a.H * 14 / 100, Math.Min(c.W / 4, WidthOf(label, size) + 26), a.H * 72 / 100);
                Box(chip, 6, mark);
                Put(label, chip.Inset(5, 0), size, On(mark), Side.Center, true);
                c.X += chip.W + 16; c.W -= chip.W + 16;
            }
            Put(text, c, Math.Min(31, a.H * 64 / 100), ReadableRowInk(m_Pids.ScrollTextColor, bg), floor: 85);
        }

        // ---- departures table -----------------------------------------------

        private void PidsHall(Area a, List<TransitLineDisplayRow> rows, RowPlanResult plan, bool narrow)
        {
            var preset = m_Pids.LayoutPreset;
            int count = plan.VisibleRows.Count;
            bool china = preset == InfoBoardLayoutPreset.PidsChina, france = preset == InfoBoardLayoutPreset.PidsFrance;
            bool italy = preset == InfoBoardLayoutPreset.PidsItaly, germany = preset == InfoBoardLayoutPreset.PidsGermany;
            bool strips = germany;
            int pad = narrow ? 8 : 14;
            if (strips) { a.X -= m_PxW / 45; a.W += 2 * (m_PxW / 45); pad += m_PxW / 45; }

            // Shared columns keep headings and values aligned across pages.
            int x = a.X + pad, right = a.Right - pad;
            int line = a.W * (narrow ? 17 : 10) / 100;
            int state = a.W * (narrow ? 29 : 19) / 100;
            int wait = narrow ? 0 : a.W * 9 / 100;
            int gap = narrow ? 8 : 16;
            // China puts the state last; the others end with the large number block.
            int stateX = china || narrow ? right - state : right - wait - gap - state;
            int waitX = china ? stateX - gap - wait : right - wait;
            int destX = x + line + gap;
            int textEnd = (wait > 0 ? Math.Min(stateX, waitX) : stateX) - gap;
            int space = strips ? 3 : narrow ? 5 : 4;
            // Dense tables put the next stop beside the destination, so both stay readable.
            int estimate = (a.H - Math.Min(30, a.H / 9)) / count - space;
            bool nextColumn = !narrow && (china || estimate < 66);
            int nextW = nextColumn ? (textEnd - destX) * 36 / 100 : 0;
            int destW = textEnd - destX - (nextColumn ? nextW + gap : 0);

            int head = narrow ? 0 : Math.Min(36, a.H * 11 / 100);
            if (head >= 18)
            {
                Color32 bg = china ? Mix(m_Pids.HeaderBgColor, kWhite, 8) : strips ? Mix(m_Pids.BackgroundColor, new Color32(0, 0, 0, 255), 30) : m_Pids.BackgroundColor;
                if (china) Box(new Area(a.X, a.Y, a.W, head), 5, bg);
                else if (strips) Bar(new Area(a.X, a.Y - 6, a.W, head + 6), bg);
                Color32 ink = china ? Accent(bg) : Muted(bg);
                int size = Math.Min(25, head * 72 / 100);
                Put(Tr("线路"), new Area(x, a.Y, line, head), size, ink, Side.Center, true);
                Put(Tr("终点站"), new Area(destX, a.Y, destW, head), size, ink, Side.Left, true);
                if (nextColumn) Put(Tr("下一站"), new Area(destX + destW + gap, a.Y, nextW, head), size, ink, Side.Left, true);
                Put(Tr("等候"), new Area(waitX, a.Y, wait, head), size, ink, Side.Center, true);
                Put(Tr("状态"), new Area(stateX, a.Y, state, head), size, ink, Side.Center, true);
                a.Y += head + 5; a.H -= head + 5;
            }

            // A single remaining service must not turn into one giant row.
            int cap = narrow ? (m_PxH > 600 ? 190 : 110) : 120;
            int rowH = Math.Min(cap, (a.H - space * (count - 1)) / count);
            for (int i = 0; i < count; i++)
            {
                var row = rows[plan.VisibleRows[i].rowIndex];
                var r = new Area(a.X, a.Y + i * (rowH + space), a.W, rowH);
                Color32 bg = Surface(i);
                if (strips) Bar(r, bg); else Box(r, 7, bg);
                if (narrow && rowH >= 116) { PidsStacked(r.Inset(pad, 7), in row, bg); continue; }

                int tag = Math.Min(rowH * 78 / 100, 66), tagY = r.Y + (rowH - tag) / 2;
                var badge = new Area(x, tagY, line, tag);
                if (france)
                {
                    badge = Fit(badge, row.LineNumber, 40, 38, tag * 3 / 2, Side.Center);
                    // Yellow block with the line colour on its edge.
                    Box(badge, 6, m_Pids.AccentColor);
                    Box(new Area(badge.X + 5, tagY + 5, 9, tag - 10), 3, LineOf(in row));
                    Put(row.LineNumber, new Area(badge.X + 17, tagY, badge.W - 21, tag), 40, On(m_Pids.AccentColor), Side.Center, true);
                }
                else LineBadge(in row, badge, narrow ? 32 : 40, germany ? 40 : 6);

                string next = NextStop(in row), name = Destination(in row);
                Color32 title = italy ? (i & 1) == 0 ? Accent(bg) : ReadableRowInk(kGoText, bg) : Text(bg);
                bool two = !nextColumn && next != null && rowH >= 50;
                if (two)
                {
                    int top = rowH * 56 / 100;
                    Put(name, new Area(destX, r.Y + 2, destW, top - 2), 42, title);
                    Put(next, new Area(destX, r.Y + top - 3, destW, rowH - top), 28, Muted(bg));
                }
                else Put(name, new Area(destX, r.Y, destW, rowH), 40, title);
                if (nextColumn)
                    Put(string.IsNullOrWhiteSpace(row.PortraitNext) ? "—" : row.PortraitNext,
                        new Area(destX + destW + gap, r.Y, nextW, rowH), 32, Muted(bg));

                var s = new Area(stateX, r.Y + (rowH - Math.Min(tag, 54)) / 2, state, Math.Min(tag, 54));
                if (china || (germany && Live(row.Status))) StatusChip(in row, s, 32, bg, germany ? 4 : 7);
                else Put(StatusOf(in row), new Area(stateX, r.Y, state, rowH), 32, StatusInk(row.Status, bg), Side.Center, true);

                if (wait == 0) continue;
                var b = new Area(waitX, tagY, wait, tag);
                Color32 number = Muted(bg);
                if (france) { Box(b, 7, kWhite); number = m_Pids.BackgroundColor; number = ReadableRowInk(number, kWhite); }
                else if (italy) { Box(b, 6, m_Pids.AccentColor); number = On(m_Pids.AccentColor); }
                else if (germany) number = Text(bg);
                Put(Waiting(in row), china ? new Area(waitX, r.Y, wait, rowH) : b, china ? 40 : 44, number, Side.Center, true);
            }
        }

        // Three bands for tall boards and small platform displays.
        private void PidsStacked(Area a, in TransitLineDisplayRow row, Color32 bg)
        {
            string next = NextStop(in row);
            int top = a.H * (next == null ? 55 : 40) / 100, mid = next == null ? 0 : a.H * 28 / 100;
            int foot = a.H - top - mid;
            int bw = a.W * 24 / 100, tag = Math.Min(top - 6, 72);
            var number = LineBadge(in row, new Area(a.X, a.Y + (top - tag) / 2, bw, tag), 44, side: Side.Left);
            Put(Destination(in row), new Area(number.Right + 14, a.Y, a.Right - number.Right - 14, top), 42, Text(bg));
            if (next != null) Put(next, new Area(a.X, a.Y + top, a.W, mid), 33, Muted(bg));
            int chip = Math.Min(foot - 4, 54), y = a.Bottom - chip - (foot - chip) / 4;
            StatusChip(in row, new Area(a.X, y, a.W * 56 / 100, chip), 34, bg, side: Side.Left);
            string wait = Tr("等候") + " " + Waiting(in row);
            Put(wait, new Area(a.X + a.W * 58 / 100, y, a.W * 42 / 100, chip), 33, Text(bg), Side.Right, true);
        }

        // ---- platform displays ----------------------------------------------

        private static bool SameRow(in TransitLineDisplayRow a, in TransitLineDisplayRow b) =>
            a.RouteEntityIndex == b.RouteEntityIndex && a.RouteEntityVersion == b.RouteEntityVersion &&
            a.LegStart == b.LegStart && a.OriginDestination == b.OriginDestination;

        private int FollowRows(Area a, List<TransitLineDisplayRow> rows, in TransitLineDisplayRow lead, int limit, int cap, bool cards)
        {
            int available = 0;
            foreach (var row in rows) if (!SameRow(in row, in lead)) available++;
            int count = Math.Min(limit, available);
            if (count == 0) return 0;
            int gap = cards ? 6 : 1, rowH = Math.Min(cap, (a.H - gap * (count - 1)) / count), i = 0;
            foreach (var row in rows)
            {
                if (SameRow(in row, in lead)) continue;
                if (i == count) break;
                var r = new Area(a.X, a.Y + i * (rowH + gap), a.W, rowH);
                Color32 bg = Surface(cards ? i : 0);
                if (cards) Box(r, 8, bg);
                else if (i > 0) Bar(new Area(r.X + 14, r.Y - 1, r.W - 28, 1), Mix(bg, m_Pids.SecondaryTextColor, 30));
                int tag = Math.Min(rowH - 8, 48), bw = Math.Max(54, a.W * 11 / 100), state = a.W * 28 / 100;
                LineBadge(in row, new Area(r.X + 12, r.Y + (rowH - tag) / 2, bw, tag), 30, 40);
                Put(Destination(in row), new Area(r.X + bw + 26, r.Y, r.W - bw - state - 48, rowH), 33, Text(bg));
                Put(StatusOf(in row), new Area(r.Right - state - 14, r.Y, state, rowH), 29, StatusInk(row.Status, bg), Side.Right, true);
                i++;
            }
            return count;
        }

        // Previous, current and next stop on the line colour.
        private void StopStrip(Area a, string station, in TransitLineDisplayRow row, Color32 bg)
        {
            bool before = !string.IsNullOrWhiteSpace(row.Origin), after = !string.IsNullOrWhiteSpace(row.PortraitNext);
            bool ends = !after || row.PortraitNext == SignLogicHelpers.PortraitDestination(row.OriginDestination, row.HasCustomOverride);
            int track = Math.Max(6, a.H / 9), cy = a.Y + a.H * 34 / 100;
            int slots = ends ? 3 : 4, step = a.W / slots;
            int x0 = a.X + step / 2, here = x0 + step, x2 = here + step, x3 = x2 + step;
            var line = LineOf(in row);
            Color32 done = Mix(bg, m_Pids.SecondaryTextColor, 45);
            // Solid only for the hop being made: here to the next stop. The rest of the route is dashed.
            if (before) Dashes(x0, here, cy, track, done);
            bool faint = SignLogicHelpers.ComputeContrastRatio(line, bg) < 1.7f;
            Color32 rim = Mix(On(bg), bg, 15);
            if (after)
            {
                if (faint) Bar(new Area(here, cy - track / 2 - 2, step, track + 4), rim);
                Bar(new Area(here, cy - track / 2, step, track), line);
            }
            if (!ends) Dashes(x2, x3, cy, track, line, faint ? rim : (Color32?)null);
            int ny = cy + track + 6, nh = a.Bottom - ny, size = Math.Min(29, nh * 9 / 10);
            void Stop(int x, string name, Color32 dot, Color32 ink, int radius)
            {
                FillCircle(m_Px, m_PxW, m_PxH, x, cy, radius + 3, bg);
                FillCircle(m_Px, m_PxW, m_PxH, x, cy, radius, dot);
                Put(name, new Area(x - step / 2 + 6, ny, step - 12, nh), size, ink, Side.Center, true);
            }
            if (before) Stop(x0, row.Origin, done, Muted(bg), track);
            if (after) Stop(x2, row.PortraitNext, Text(bg), Text(bg), track);
            if (!ends) Stop(x3, Destination(in row), Text(bg), Text(bg), track);
            FillCircle(m_Px, m_PxW, m_PxH, here, cy, track + 5, Text(bg));
            Stop(here, station, m_Pids.AccentColor, Accent(bg), track + 1);
        }

        // Evenly spaced dashes that leave a gap next to both station dots.
        private void Dashes(int from, int to, int cy, int track, Color32 color, Color32? rim = null)
        {
            int start = from + track + 8, span = to - track - 8 - start;
            int count = Math.Max(2, (span + track) / (track * 3));
            float pitch = span / (count - .4f);
            int dash = Math.Max(3, (int)(pitch * .6f));
            for (int i = 0; i < count; i++)
            {
                var piece = new Area(start + (int)(i * pitch), cy - track / 2, dash, track);
                if (rim.HasValue) Box(new Area(piece.X - 2, piece.Y - 2, piece.W + 4, piece.H + 4), 3, rim.Value);
                Box(piece, 2, color);
            }
        }

        // Other lines serving this stop.
        private int LineChips(Area a, List<TransitLineDisplayRow> rows, in TransitLineDisplayRow lead)
        {
            m_ChipLines.Clear();
            m_ChipLines.Add(GetRowLineIdentity(lead));
            // Narrow boxes use smaller chips, so four lines still fit.
            bool tight = a.W < 320;
            int x = a.X, n = 0, h = Math.Min(a.H, 48), y = a.Y + (a.H - h) / 2;
            foreach (var row in rows)
            {
                if (!m_ChipLines.Add(GetRowLineIdentity(row))) continue;
                int width = Math.Max(tight ? 50 : 64, WidthOf(row.LineNumber, tight ? 24 : 30) + (tight ? 12 : 24));
                if (x + width > a.Right) break;
                LineBadge(in row, new Area(x, y, width, h), tight ? 24 : 30, 8);
                x += width + (tight ? 7 : 10); n++;
            }
            return n;
        }
        private readonly HashSet<string> m_ChipLines = new HashSet<string>(StringComparer.Ordinal);

        private static bool HasOtherLines(List<TransitLineDisplayRow> rows, in TransitLineDisplayRow lead)
        {
            string own = GetRowLineIdentity(lead);
            foreach (var row in rows) if (GetRowLineIdentity(row) != own) return true;
            return false;
        }

        private void PidsChinesePlatform(Area a, string station, List<TransitLineDisplayRow> rows, in TransitLineDisplayRow lead)
        {
            bool transfer = HasOtherLines(rows, in lead);
            int g = 8, units = transfer ? 100 : 78;
            int first = (a.H - g * 2) * 40 / units, last = transfer ? (a.H - g * 2) * 22 / units : 0;
            Color32 bg = Surface(0);
            int split = a.W * 58 / 100;
            var here = new Area(a.X, a.Y, split, first);
            Box(here, 11, bg);
            var t = here.Inset(20, 8);
            Put(Tr("本站"), new Area(t.X, t.Y, t.W * 3 / 5, t.H * 32 / 100), 27, Muted(bg), Side.Left, true);
            Put(Tr("等候") + " " + Waiting(in lead), new Area(t.X + t.W * 3 / 5, t.Y, t.W * 2 / 5, t.H * 32 / 100), 27, Muted(bg), Side.Right, true);
            Put(station, new Area(t.X, t.Y + t.H * 34 / 100, t.W, t.H * 66 / 100), 54, Text(bg));

            // The state card takes the place of the countdown, which the game does not expose.
            bool boarding = lead.Status == TransitVehicleStatus.Boarding;
            Color32 mark = boarding ? kGo : lead.Status == TransitVehicleStatus.Arriving ? m_Pids.AccentColor : Mix(bg, m_Pids.SecondaryTextColor, 40);
            Color32 fill = Live(lead.Status) ? Mix(m_Pids.BackgroundColor, mark, 26) : bg;
            var card = new Area(a.X + split + g, a.Y, a.W - split - g, first);
            Outline(card, 11, mark, fill);
            t = card.Inset(12, 8);
            Put(Tr("下一班"), new Area(t.X, t.Y, t.W, t.H * 32 / 100), 27, Muted(fill), Side.Center, true);
            Put(StatusOf(in lead), new Area(t.X, t.Y + t.H * 32 / 100, t.W, t.H * 66 / 100), 46, StatusInk(lead.Status, fill), Side.Center, true);

            var strip = new Area(a.X, a.Y + first + g, a.W, a.H - first - last - g * (transfer ? 2 : 1));
            Box(strip, 11, bg);
            StopStrip(strip.Inset(12, 8), station, in lead, bg);
            if (!transfer) return;
            var foot = new Area(a.X, a.Bottom - last, a.W, last);
            Color32 tint = Mix(m_Pids.BackgroundColor, m_Pids.HeaderBgColor, 26);
            Outline(foot, 11, Mix(tint, m_Pids.HeaderBgColor, 60), tint);
            string label = Tr("本站换乘");
            int lw = Math.Min(foot.W * 2 / 5, WidthOf(label, 28) + 8);
            Put(label, new Area(foot.X + 20, foot.Y, lw, foot.H), 28, Muted(tint), Side.Left, true);
            LineChips(new Area(foot.X + lw + 40, foot.Y + 6, foot.W - lw - 56, foot.H - 12), rows, in lead);
        }

        private void PidsFrenchPlatform(Area a, List<TransitLineDisplayRow> rows, in TransitLineDisplayRow lead)
        {
            TransitLineDisplayRow other = default;
            bool pair = false;
            foreach (var row in rows)
                if (!SameRow(in row, in lead)) { other = row; pair = true; break; }
            int g = 10, h = pair ? (a.H - g) / 2 : Math.Min(a.H, 190);
            for (int i = 0; i < (pair ? 2 : 1); i++)
            {
                var row = i == 0 ? lead : other;
                var card = new Area(a.X, a.Y + i * (h + g), a.W, h);
                Color32 bg = Surface(i);
                Outline(card, 12, Mix(bg, m_Pids.SecondaryTextColor, 22), bg);
                int disc = Math.Min(h * 52 / 100, 76);
                var badge = new Area(card.X + 18, card.Y + (h - disc) / 2, Math.Max(disc, Math.Min(a.W / 6, WidthOf(row.LineNumber, disc / 2) + 22)), disc);
                LineBadge(in row, badge, disc * 54 / 100, 60);
                int bw = a.W * 17 / 100, waitX = card.Right - bw - 16, stateW = a.W * 24 / 100, stateX = waitX - stateW - 12;
                int x = badge.Right + 18, tw = stateX - x - 16;
                Put(Tr("终点站"), new Area(x, card.Y + h * 6 / 100, tw, h * 24 / 100), 25, Muted(bg), Side.Left, true);
                Put(Destination(in row), new Area(x, card.Y + h * 31 / 100, tw, h * 37 / 100), 46, Text(bg));
                Put(NextStop(in row), new Area(x, card.Y + h * 69 / 100, tw, h * 26 / 100), 28, Muted(bg));
                var black = new Color32(0, 0, 0, 255);
                var amber = Accent(black);
                Color32 rim = Mix(black, m_Pids.SecondaryTextColor, 45);
                var box = new Area(stateX, card.Y + 14, stateW, h - 28);
                Outline(box, 9, Live(row.Status) ? m_Pids.AccentColor : rim, black);
                Put(StatusOf(in row), box.Inset(10, 6), 40, amber, Side.Center, true);
                box = new Area(waitX, card.Y + 14, bw, h - 28);
                Outline(box, 9, rim, black);
                Put(Waiting(in row), new Area(box.X + 6, box.Y + 6, box.W - 12, box.H * 60 / 100), 64, amber, Side.Center, true);
                Put(Tr("等候"), new Area(box.X + 4, box.Y + box.H * 62 / 100, box.W - 8, box.H * 34 / 100), 28, amber, Side.Center, true);
            }
        }

        private void PidsGermanPlatform(Area a, string station, List<TransitLineDisplayRow> rows, in TransitLineDisplayRow lead)
        {
            bool more = false;
            foreach (var row in rows) if (!SameRow(in row, in lead)) { more = true; break; }
            int top = more ? a.H * 56 / 100 : a.H;
            var card = new Area(a.X, a.Y, a.W, top);
            Color32 bg = Surface(0);
            Outline(card, 10, Mix(bg, m_Pids.SecondaryTextColor, 25), bg);
            var t = card.Inset(20, 8);
            int info = Math.Min(54, t.H * 34 / 100);
            var chip = StatusChip(in lead, new Area(t.X, t.Y + 2, t.W * 34 / 100, info - 4), 33, bg, 4, Side.Left);
            Put(NextStop(in lead), new Area(chip.Right + 18, t.Y, t.X + t.W * 78 / 100 - chip.Right - 18, info), 29, Muted(bg));
            Put(Tr("等候") + " " + Waiting(in lead), new Area(t.X + t.W * 80 / 100, t.Y, t.W * 20 / 100, info), 29, Text(bg), Side.Right, true);
            Bar(new Area(t.X, t.Y + info + 6, t.W, 1), Mix(bg, m_Pids.SecondaryTextColor, 35));
            int left = t.H - info - 14, strip = Math.Min(left, 120);
            StopStrip(new Area(t.X, t.Y + info + 14 + (left - strip) / 2, t.W, strip), station, in lead, bg);
            if (!more) return;
            int y = card.Bottom + 4, head = Math.Min(32, a.H / 10);
            Put(Tr("后续线路"), new Area(a.X + 4, y, a.W, head), 24, Muted(m_Pids.BackgroundColor), Side.Left, true);
            y += head + 3;
            FollowRows(new Area(a.X, y, a.W, a.Bottom - y), rows, in lead, 2, 70, true);
        }

        private void PidsItalianPlatform(Area a, string station, List<TransitLineDisplayRow> rows, in TransitLineDisplayRow lead)
        {
            bool transfer = HasOtherLines(rows, in lead), more = false;
            foreach (var row in rows) if (!SameRow(in row, in lead)) { more = true; break; }
            int g = 10, top = more ? a.H * 58 / 100 : a.H;
            Color32 bg = Surface(0), rim = Mix(bg, m_Pids.SecondaryTextColor, 20);
            int split = a.W * 68 / 100;
            var card = new Area(a.X, a.Y, split, top);
            Outline(card, 13, rim, bg);
            var t = card.Inset(22, 10);
            Put(Tr("下一班"), new Area(t.X, t.Y, t.W, t.H * 19 / 100), 27, Muted(bg), Side.Left, true);
            Put(Destination(in lead), new Area(t.X, t.Y + t.H * 19 / 100, t.W, t.H * 33 / 100), 50, Text(bg));
            Put(NextStop(in lead), new Area(t.X, t.Y + t.H * 52 / 100, t.W, t.H * 20 / 100), 29, Muted(bg));
            int chip = Math.Min(50, t.H * 26 / 100);
            StatusChip(in lead, new Area(t.X, t.Bottom - chip, t.W * 58 / 100, chip), 33, bg, 12, Side.Left);

            var wait = new Area(card.Right + g, a.Y, a.Right - card.Right - g, top);
            Outline(wait, 13, rim, bg);
            t = wait.Inset(16, 10);
            Put(Tr("等候"), new Area(t.X, t.Y, t.W, t.H * 19 / 100), 27, Muted(bg), Side.Center, true);
            Put(Waiting(in lead), new Area(t.X, t.Y + t.H * 20 / 100, t.W, t.H * 74 / 100), 96, Accent(bg), Side.Center, true);
            if (!more) return;

            var foot = new Area(a.X, a.Y + top + g, transfer ? split : a.W, a.H - top - g);
            Box(foot, 13, bg);
            int head = Math.Min(30, foot.H * 28 / 100);
            Put(Tr("后续线路"), new Area(foot.X + 22, foot.Y + 4, foot.W - 44, head), 23, Muted(bg), Side.Left, true);
            FollowRows(new Area(foot.X + 8, foot.Y + head + 6, foot.W - 16, foot.H - head - 10), rows, in lead, 2, 66, false);
            if (!transfer) return;
            foot = new Area(card.Right + g, foot.Y, wait.W, foot.H);
            Box(foot, 13, bg);
            Put(Tr("本站换乘"), new Area(foot.X + 14, foot.Y + 4, foot.W - 28, head), 23, Muted(bg), Side.Left, true);
            LineChips(new Area(foot.X + 14, foot.Y + head + 6, foot.W - 28, foot.H - head - 12), rows, in lead);
        }

        private void PidsTallPlatform(Area a, string station, List<TransitLineDisplayRow> rows, in TransitLineDisplayRow lead)
        {
            Color32 bg = Surface(0);
            bool tall = a.H > 420;
            var card = new Area(a.X, a.Y, a.W, tall ? a.H * 36 / 100 : a.H);
            bool china = m_Pids.LayoutPreset == InfoBoardLayoutPreset.PidsChina;
            Outline(card, 11, Live(lead.Status) ? StatusFill(lead.Status, bg) : Mix(bg, m_Pids.SecondaryTextColor, 20), bg);
            PidsStacked(card.Inset(16, tall ? 14 : 8), in lead, bg);
            if (!tall) return;
            var strip = new Area(a.X, card.Bottom + 10, a.W, a.H * 17 / 100);
            Box(strip, 11, bg);
            StopStrip(strip.Inset(8, 14), station, in lead, bg);
            int y = strip.Bottom + 12;
            bool more = false;
            foreach (var row in rows) if (!SameRow(in row, in lead)) { more = true; break; }
            if (!more) return;
            Put(Tr("后续线路"), new Area(a.X + 4, y, a.W, 34), 27, Muted(m_Pids.BackgroundColor), Side.Left, true);
            y += 40;
            FollowRows(new Area(a.X, y, a.W, a.Bottom - y), rows, in lead, 5, 72, true);
        }
    }
}
