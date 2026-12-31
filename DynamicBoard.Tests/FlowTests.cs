using System;
using DynamicBoard.Components;
using Unity.Entities;
using Unity.Mathematics;
using DynamicBoard.Core;

namespace DynamicBoard
{
    internal static class FlowTests
    {
        private static void Check(bool valid, string why)
        {
            if (!valid) throw new Exception(why);
        }

        private static void Hints()
        {
            var saved = UiText.Language;
            try
            {
                UiText.Language = BoardLanguage.English;
                var f = new BoardFlow();
                Check(f.Hint(false, null) == "", "no step 1 hint");
                f.PickExisting(true);
                Check(f.Hint(true, "") == "Click a sign · Right-click for menu", "hint: pick");
                f.PickExisting(false); f.SwitchKind();
                Check(f.Hint(false, "") == "Click to place · Right-click for menu", "hint: place");
                Check(f.Hint(true, "wall") == "wall", "hint: blocked");
                f.Landed();
                Check(f.Hint(false, "") == "Click to add a target · Right-click to reposition", "hint: target");
                Check(f.Hint(true, "") == "Click to add a stop · Right-click to reposition", "hint: stop");
                Check(f.Hint(false, "over 1 km") == "over 1 km", "hint: range");
                f.Go(2);
                Check(f.Hint(false, "") == "Click to move here · Right-click for menu", "hint: place again");
                f.Landed(); f.Fixed();
                Check(f.Hint(true, "", "Old", "TRAM", 1) == "", "no target in position mode");
                f.Finish(); f.PickExisting(true); f.Edit();
                Check(f.Hint(false, "") == "Click to add a target · Right-click for another sign", "hint: edit target");
                Check(f.Hint(true, "") == "Click to add a stop · Right-click for another sign", "hint: edit stop");
                f.Go(2);
                Check(f.Hint(true, "") == "Click to move here · Right-click to cancel", "hint: move");
                UiText.Language = BoardLanguage.ChineseSimplified;
                Check(f.Hint(true, "") == "左键放到这里 · 右键放弃移动", "hint: move zh");
            }
            finally { UiText.Language = saved; }
        }

        private static void Checkpoints()
        {
            var a = new BoardSelection { Data = DynamicSignData.CreateStreetDefault() };
            a.Data.Mount = MountType.Freestanding;
            var b = new BoardSelection { Data = a.Data };
            var one = new StreetSignTarget { TargetEntity = new Entity { Index = 5, Version = 2 } };
            var two = new StreetSignTarget { TargetEntity = new Entity { Index = 7, Version = 3 } };
            a.Arms = new[] { one, two }; b.Arms = new[] { one, two };
            b.Data.ContentRevision++;
            b.Arms[0].CachedDistanceMeters = 100;
            b.Arms[0].IsValid = 1;
            b.Arms[1].CachedWorldYawRadians = 3;
            Check(a.Same(b), "ignore derived distance, validity and revision");
            b.Data.RoadEdge = two.TargetEntity;
            b.Data.RoadCurvePosition = .25f;
            Check(a.Same(b) && !BoardSelection.WasAligned(b.Data), "routing refresh on a freely placed sign is not an edit");
            b.Data.Mount = MountType.RoadEdge;
            Check(!a.Same(b) && BoardSelection.WasAligned(b.Data), "only curb mounting reports street snapping");
            b.Data = a.Data;
            b.Arms[0].DirectionMode = ArmDirectionMode.TurnLeft;
            Check(!a.Same(b), "direction changed");
            b.Arms = new[] { two, one };
            Check(!a.Same(b), "target order changed");
            b.Arms = new[] { one, two };
            b.Style.ClockOptions = 1;
            Check(!a.Same(b), "clock changed");
            b.Style = a.Style;
            b.Data.SupportExtension = 2;
            Check(!a.Same(b), "support changed");
            b.Data = a.Data;
            a.Data.Mode = b.Data.Mode = SignMode.TransitInfoBoard;
            b.Binding.SearchRadius = 200;
            Check(a.Same(b), "simulation refresh is not an edit");
            b.Binding.DisplayAllStops = 1;
            Check(!a.Same(b), "binding");
            b.Binding.DisplayAllStops = 0;
            b.Routes = new[] { new InfoBoardRouteOverride { RouteEntity = two.TargetEntity } };
            Check(!a.Same(b), "route overrides");
            b.Routes = null;
            b.Stops = new[] { new InfoBoardStopFilter { StopEntity = one.TargetEntity } };
            Check(!a.Same(b), "stops");
            var move = new BoardPose { Delta = new float3(1, 2, 3), Yaw = 10, Hold = true };
            var checkpoint = new BoardMovement(move);
            var drag = move;
            drag.Delta.x = 7; drag.Hold = false; drag.Yaw = 45;
            Check(!move.Same(drag), "draft changed");
            checkpoint.BeginDrag(drag);
            drag.Delta.x = 9; drag.Yaw = -10;
            drag = checkpoint.CancelDrag();
            Check(drag.Delta.x == 7 && !drag.Hold && drag.Yaw == 45 && checkpoint.Changed(drag), "restore only press");
            drag = checkpoint.Entry;
            Check(!checkpoint.Changed(drag) && drag.Delta.x == 1 && drag.Hold && drag.Yaw == 10, "restore nonzero entry");
            string exact = new string('中', 40) + "A.PNG"; // 125 UTF-8 bytes, including the suffix
            var menu = BoardInput.BackgroundNames(new[] { "", "bad/name.png", exact, "x" + exact, null, "a.jpg", "广告.png" });
            Check(menu.Count == 3 && menu[0] == "" && menu[1] == exact && menu[2] == "广告.png",
                "asset list must round-trip, retaining the empty slot and exact 125 byte names in order");
            var stamp = new BoardTicket(10, 2, 5, 2);
            Check(stamp.Matches(10, 2, one.TargetEntity) && !stamp.Matches(10, 3, one.TargetEntity) &&
                !stamp.Matches(11, 2, one.TargetEntity) && !stamp.Matches(10, 2, new Entity { Index = 5, Version = 3 }), "undo, unload or recycled entity");
            Check(BoardInput.TryRead("setTargetLabel", "[\"1:1/2:2\",\"abc\\n\\\"d\\\" \"]", out var text) && text[1] == "abc\n\"d\"", "text decode");
            const string controls = "A\nB\tC\r\b\\\"D\u0003";
            string echoed = BoardInput.Escape(controls);
            Check(echoed.IndexOf('\t') < 0 && echoed.IndexOf('\u0003') < 0 &&
                BoardInput.TryRead("setStationName", "[\"" + echoed + "\"]", out var read) && read[0] == controls, "JSON readback");
            Check(BoardInput.TryRead("setRouteOverride", "[1,2,\"\"]", out text) && text[2] == "", "clear route");
            Check(!BoardInput.TryRead("setStationName", "[\"" + new string('中', 21) + "\"]", out text), "over 61");
            Check(BoardInput.TryRead("setScrollNoticeText", "[\"" + new string('中', 41) + "\"]", out text), "notice 123");
            Check(!BoardInput.TryRead("setPosters", "[\"x\",\"" + new string('a', 62) + "\",\"\"]", out text), "overlong poster");
            Check(!BoardInput.TryRead("setPosters", "[\"ok\",\"ok\"]", out text), "incomplete array");
        }

        private static void ContentAndStyle()
        {
            var f = new BoardFlow();
            void Expect(string state, bool cards, bool housing, bool content, bool reset)
            {
                foreach (var key in new[] { "applyStylePreset", "overwriteStylePreset", "deleteStylePreset" })
                    Check(BoardInput.CanEdit(f, key, true) == cards && BoardInput.CanEdit(f, key, false) == cards, state + " " + key);
                bool placing = f.Step == 2 && !f.PickingExisting;
                Check(BoardInput.CanEdit(f, "setAppearance", false) == (placing || content) &&
                    BoardInput.CanEdit(f, "setAppearance", true) == content, state + " street shape");
                foreach (var key in new[] { "setPlacementWallWidth", "setPlacementSize", "setPlacementMount" })
                    Check(BoardInput.CanEdit(f, key, true) == placing && !BoardInput.CanEdit(f, key, false), state + " " + key);
                foreach (var key in new[] { "setSelectedWallWidth", "importTemplate", "exportTemplate", "openTemplates", "listTemplates", "setSelectedMount", "setSelectedBoardSize" })
                    Check(BoardInput.CanEdit(f, key, true) == housing && !BoardInput.CanEdit(f, key, false), state + " " + key);
                foreach (var key in new[] { "setBackgroundColor", "setPrimaryColor", "setPanels", "setAds", "setFont",
                    "setTypography", "setBackgroundPng", "setClock", "setLayoutPreset", "refreshAssets" })
                    Check(BoardInput.CanEdit(f, key, true) == content && BoardInput.CanEdit(f, key, false) == content, state + " " + key);
                Check(BoardInput.CanEdit(f, "setTargetDirection", false) == content &&
                    !BoardInput.CanEdit(f, "setTargetDirection", true), state + " direction");
                Check(BoardInput.CanEdit(f, "resetDraftPosition", false) == reset, state + " draft");
            }
            Expect("menu", false, false, false, false);
            f.PickExisting(true); Expect("waiting", false, false, false, false);
            f.PickExisting(false); f.SwitchKind(); Expect("place", false, false, false, false);
            f.Landed(); Expect("content", true, true, true, false);
            f.Fixed(); Expect("adjust", false, false, false, true);
            f.Go(3); Expect("back to content", true, true, true, false);
            f.Go(2); Expect("move", false, false, false, false);
            f.Go(1); Expect("menu after placement", false, false, false, false);
            f.PickExisting(true); f.Edit();
            Expect("editing", true, true, true, false);
            Check(f.Go(2) && f.Editing && f.Placed, "move existing");
            Expect("move existing", false, false, false, false);

            var arm = new StreetSignTarget { TierIndex = 3, TargetEntity = new Entity { Index = 13, Version = 7 } };
            foreach (int mode in new[] { 5, 0, 4, 2, 3, 1, 1 })
            {
                Check(BoardInput.TrySetDirection(ref arm, mode) && (int)arm.DirectionMode == mode, "direction " + mode);
                Check(arm.TierIndex == 3 && arm.TargetEntity.Index == 13 && arm.TargetEntity.Version == 7, "target identity");
            }
            var before = arm;
            foreach (int bad in new[] { int.MinValue, -1, 6, 255, 256, int.MaxValue })
                Check(!BoardInput.TrySetDirection(ref arm, bad) && arm.Equals(before), "invalid direction " + bad);

            var saved = new BoardSelection { Data = DynamicSignData.CreateStreetDefault() };
            saved.Data.Mode = SignMode.TransitInfoBoard;
            saved.Data.Size = BoardSize.Medium;
            saved.Data.Mount = MountType.Suspended;
            saved.Data.SurfaceNormal = new float3(0, -1, 0);
            saved.Data.SupportExtension = 3;
            var current = saved.Data;
            current.Mount = MountType.Freestanding;
            current.Size = BoardSize.XXL;
            current.SupportExtension = 0;
            current.SurfaceNormal = new float3(0, 0, 1);
            current.ContentRevision++;
            saved.RestoreHousing(ref current);
            Check(current.Size == saved.Data.Size && current.Mount == saved.Data.Mount &&
                current.SurfaceNormal.Equals(saved.Data.SurfaceNormal) && current.SupportExtension == saved.Data.SupportExtension &&
                current.ContentRevision != saved.Data.ContentRevision, "restore third-step size, mount and support without rewinding live revision");

            Check(!BoardInput.HasPreviewOffsets(0f, .03f, 270f, 270f), "initial yaw and mounting clearance are neutral");
            Check(!BoardInput.HasPreviewOffsets(0f, .03f + 1e-7f, 360f, 0f), "round trip is neutral");
            Check(BoardInput.HasPreviewOffsets(0f, .05f, 0f, 0f), "wall offset");
            Check(BoardInput.HasPreviewOffsets(-.05f, .03f, 0f, 0f), "height offset");
            Check(BoardInput.HasPreviewOffsets(0f, .03f, 275f, 270f), "turn offset");
        }

        private static void FirstStep()
        {
            var first = new BoardFlow();
            first.Edit(); first.Landed(); first.Fixed(); first.Finish();
            Check(first.Step == 1 && first.Reached == 1 && !first.Placed &&
                !BoardInput.CanEdit(first, "applyStylePreset", false), "menu rejects placement, preset and edit commands");
            Check(first.Menu && !first.Chosen && !first.PickingExisting && !first.Go(1) &&
                first.Right(false) == BoardBack.Close, "folding the menu does not change the visit");
            first.SwitchKind();
            Check(first.Chosen && !first.Menu && first.Step == 2 && first.Reached == 2 &&
                first.Right(false) == BoardBack.ToStep1, "directly place the chosen type");
            Check(first.Go(1) && first.Menu && !first.Chosen && !first.Placed, "2 to menu");
            first.SwitchKind(); first.Landed();
            Check(first.Go(1) && first.Menu && !first.Placed && first.Reached == 1, "3 to menu");
            first.SwitchKind(); first.Landed(); first.Fixed();
            Check(first.Go(1) && first.Menu && !first.Placed && first.Reached == 1, "4 to menu");
            first.PickExisting(true); first.Landed();
            Check(first.Step == 2 && first.PickingExisting && !first.Placed && !first.Menu &&
                first.Right(false) == BoardBack.ToStep1, "picker cannot create a new sign");
            Check(first.Go(1) && first.Menu && !first.PickingExisting, "picker back to menu");
            first.PickExisting(true); first.Edit();
            Check(first.Step == 3 && first.Editing && first.Right(false) == BoardBack.Reselect, "edit in step 3");
            first.Reselect();
            Check(first.Step == 2 && first.PickingExisting && !first.Placed && !first.Menu, "right-click another sign");
            first.Edit(); first.Finish();
            Check(first.Menu && !first.Editing && !first.Placed && !first.Chosen && !first.PickingExisting, "finish old sign from 3");
            first.SwitchKind(); first.Landed(); first.Finish();
            Check(first.Step == 3 && first.Placed, "new sign cannot finish from 3");
            first.Fixed(); first.Finish();
            Check(first.Menu && !first.Chosen && !first.Placed && first.Reached == 1, "finish new sign to menu");
            first.Again = true;
            first.SwitchKind(); first.Landed(); first.Fixed(); first.Finish();
            Check(!first.Menu && first.Chosen && first.Step == 2 && !first.Placed, "repeat bypasses menu");
            first.Landed(); first.Fixed(); first.Lost();
            Check(first.Menu && !first.Placed && first.Step == 1 && !first.Chosen, "delete to menu, even during repeat");
        }

        public static void Run()
        {
            FirstStep();
            var feedback = new BoardFlow();
            feedback.SetFeedback("stale", true, 1);
            feedback.RefreshFeedback(4.9f, false);
            Check(feedback.Feedback == "stale" && feedback.FeedbackError, "show delayed rejection");
            feedback.RefreshFeedback(5, false);
            Check(feedback.Feedback == "" && !feedback.FeedbackError, "expire without another input");
            feedback.SetFeedback("saved", false, 10);
            Check(feedback.Feedback == "saved" && !feedback.FeedbackError, "success");
            feedback.RefreshFeedback(10, true);
            Check(feedback.Feedback == "", "hide on step change or suspend");
            Checkpoints();
            Hints();
            ContentAndStyle();
            var f = new BoardFlow();
            Check(f.Step == 1 && f.Reached == 1 && !f.Go(0) && !f.Go(2) && !f.Go(5), "unvisited");
            Check(f.Right(false) == BoardBack.Close && f.Right(true) == BoardBack.CancelDrag, "first");
            f.Fixed(); f.Landed(); f.Finish();
            Check(f.Step == 1 && !f.Placed, "out of order");
            f.SwitchKind(); f.SwitchKind();
            Check(f.Step == 2 && !f.Placed && f.Right(false) == BoardBack.ToStep1 && !f.Go(3), "place once");
            f.Landed(); f.Landed();
            Check(f.Step == 3 && f.Placed && f.Right(false) == BoardBack.ToStep2 && !f.Go(4), "land once");
            f.Fixed(); f.Fixed();
            Check(f.Right(false) == BoardBack.ToStep3 && f.Step == 4 && f.Reached == 4, "adjust");
            Check(f.Go(3) && f.Placed && f.Go(4) && !f.Go(4), "revisit same sign");
            f.Again = true;
            f.Finish(); f.Finish();
            Check(f.Step == 2 && f.Reached == 2 && !f.Placed && !f.Go(3), "again");
            f.Again = false;
            f.Landed(); f.Fixed(); f.Finish();
            Check(f.Step == 1 && f.Reached == 1 && !f.Placed, "done");
            f.SwitchKind(); f.Landed();
            Check(f.Go(2) && f.Placed, "move rather than create");
            f.Landed();
            Check(f.Step == 3 && f.Placed && f.Go(1) && !f.Go(2), "choose a fresh type in the menu");
            f.PickExisting(true);
            Check(f.PickingExisting && f.Step == 2 && f.Right(false) == BoardBack.ToStep1, "waiting");
            f.Edit();
            Check(f.Editing && f.Placed && f.Step == 3 && f.Reached == 4, "picked");
            foreach (int step in new[] { 4, 3, 2 })
            {
                Check(f.Go(step) && f.Right(true) == BoardBack.CancelDrag, "edit drag");
                Check(f.Right(false) == (step == 2 ? BoardBack.DropMove : step == 3 ? BoardBack.Reselect : BoardBack.ToStep3), "edit back");
                f.Fixed();
                Check(f.Step == step, "edit does not advance like a new sign");
            }
            f.Finish();
            Check(f.Step == 2 && f.Editing && f.Resume(true) && f.DropMove() && f.Step == 3, "cancel move");
            f.Go(2); f.Landed();
            Check(f.Step == 3 && f.Editing && f.Go(4), "move returns to editor");
            f.Again = true; f.Finish();
            Check(f.Step == 1 && f.Reached == 1 && f.Menu && !f.Editing && !f.Placed, "finish editing does not trigger repeat");
            f.PickExisting(true); f.Edit();
            Check(!f.DropMove() && !f.Resume(false), "lost while closed");
            Check(!BoardFlow.RequestBack(true, true, false, false) &&
                BoardFlow.RequestBack(true, false, true, false) &&
                BoardFlow.RequestBack(false, false, true, false) &&
                !BoardFlow.RequestBack(true, false, false, true) &&
                !BoardFlow.RequestBack(false, false, false, false) &&
                BoardFlow.RequestBack(true, false, false, false), "defer map right click while editing or reading help");
            Check(f.Step == 1 && f.Reached == 1 && !f.Editing && !f.Placed, "lost");
            f.Clear();
            Check(!f.PickingExisting && !f.Again, "unload");
        }
    }
}
