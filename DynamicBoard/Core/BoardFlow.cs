namespace DynamicBoard.Core
{
    public enum BoardBack { None, CancelDrag, Close, ToStep1, ToStep2, ToStep3, DropMove, Reselect }

    /// <summary>One transient four-step session. This class never persists an entity or mutates a sign.</summary>
    public sealed class BoardFlow
    {
        public int Step { get; private set; } = 1;
        public int Reached { get; private set; } = 1;
        public bool Placed { get; private set; }
        public bool Editing { get; private set; }
        public bool PickingExisting { get; private set; }
        public bool Menu => Step == 1;
        public bool Chosen => !Menu && !PickingExisting;
        public bool Placing => Step == 2 && !PickingExisting;
        public bool Again { get; set; }
        public string Feedback { get; private set; } = "";
        public bool FeedbackError { get; private set; }
        private float feedbackUntil;

        public void SetFeedback(string text, bool error, float now)
        {
            Feedback = text ?? "";
            FeedbackError = error && Feedback.Length > 0;
            feedbackUntil = now + 4f;
        }

        public void RefreshFeedback(float now, bool clear)
        {
            if (!clear && now < feedbackUntil) return;
            Feedback = "";
            FeedbackError = false;
            feedbackUntil = 0;
        }

        public void Clear()
        {
            RefreshFeedback(0, true);
            Lost();
            Again = false;
        }

        public void PickExisting(bool on)
        {
            if (on && Menu)
            {
                PickingExisting = true;
                Advance();
            }
            else if (!on && PickingExisting) Lost();
        }

        public void Edit()
        {
            if (!PickingExisting) return;
            PickingExisting = false;
            Editing = Placed = true;
            Step = 3;
            Reached = 4; // Existing signs may open the optional position step immediately.
        }

        private void Advance()
        {
            Step++;
            if (Reached < Step) Reached = Step;
        }

        public void Landed()
        {
            if (!Placing) return;
            Placed = true;
            Advance();
        }

        public void Fixed()
        {
            if (Step == 3 && Placed && !Editing) Advance();
        }

        public bool Go(int step)
        {
            if (step < 1 || step > Reached || step == Step || step > 2 && !Placed) return false;
            if (step == 1) Lost();
            else Step = step;
            return true;
        }

        public void SwitchKind()
        {
            if (Menu) Advance();
        }

        public void Finish()
        {
            if (!Placed || Step != 4 && !(Editing && Step == 3)) return;
            bool repeat = !Editing && Again;
            Lost();
            if (repeat) SwitchKind();
        }

        public void Reselect()
        {
            if (Step != 3 || !Editing) return;
            Lost();
            PickExisting(true);
        }

        public bool Resume(bool alive)
        {
            if (!Placed || alive) return true;
            Lost();
            return false;
        }

        public bool DropMove() => Right(false) == BoardBack.DropMove && Go(3);

        public static bool RequestBack(bool blocked, bool overUi, bool typing, bool dragging) =>
            (blocked || typing) && !overUi && !dragging;

        public void Lost()
        {
            Placed = Editing = PickingExisting = false;
            Step = Reached = 1;
        }

        public string Hint(bool board, string problem, string name = null, string detail = null, int routeCount = 0)
        {
            if (Menu || Step == 4) return "";
            if (PickingExisting) return UiText.T("左键选一块标牌 · 右键回菜单", "Click a sign · Right-click for menu");
            if (!string.IsNullOrEmpty(problem)) return problem;
            if (Step == 2)
            {
                if (Editing) return UiText.T("左键放到这里 · 右键放弃移动", "Click to move here · Right-click to cancel");
                return Placed ? UiText.T("左键放到这里 · 右键回菜单", "Click to move here · Right-click for menu")
                    : UiText.T("左键放下 · 右键回菜单", "Click to place · Right-click for menu");
            }
            if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(detail))
            {
                if (board)
                    return Editing
                        ? UiText.F("左键添加「{0}」（{1}，{2} 条线路）· 右键换一块牌", "Click to add “{0}” ({1}, lines: {2}) · Right-click for another sign", name, detail, routeCount)
                        : UiText.F("左键添加「{0}」（{1}，{2} 条线路）· 右键重新放", "Click to add “{0}” ({1}, lines: {2}) · Right-click to reposition", name, detail, routeCount);
                return Editing
                    ? UiText.F("左键添加「{0}」· 直线 {1} · 右键换一块牌", "Click to add “{0}” · Straight-line distance {1} · Right-click for another sign", name, detail)
                    : UiText.F("左键添加「{0}」· 直线 {1} · 右键重新放", "Click to add “{0}” · Straight-line distance {1} · Right-click to reposition", name, detail);
            }
            if (Editing)
                return board ? UiText.T("左键添加站点 · 右键换一块牌", "Click to add a stop · Right-click for another sign")
                    : UiText.T("左键添加目的地 · 右键换一块牌", "Click to add a target · Right-click for another sign");
            return board ? UiText.T("左键添加站点 · 右键重新放", "Click to add a stop · Right-click to reposition")
                : UiText.T("左键添加目的地 · 右键重新放", "Click to add a target · Right-click to reposition");
        }

        public BoardBack Right(bool dragging)
        {
            if (dragging) return BoardBack.CancelDrag;
            switch (Step)
            {
                case 1: return BoardBack.Close;
                case 2: return Editing ? BoardBack.DropMove : BoardBack.ToStep1;
                case 3: return Editing ? BoardBack.Reselect : BoardBack.ToStep2;
                default: return BoardBack.ToStep3;
            }
        }
    }
}
