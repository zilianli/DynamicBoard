using Colossal.Mathematics;
using DynamicBoard.Components;
using DynamicBoard.Core;
using DynamicBoard.Rendering;
using Game.Common;
using Game.Rendering;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using Color = UnityEngine.Color;

namespace DynamicBoard.Systems
{
    public partial class DynamicBoardToolSystem
    {
        // A draft never changes the saved entity. Simulation and station bindings keep
        // using its original position until the player explicitly commits.
        private Entity m_DraftEntity;
        private DynamicSignData m_DraftData;
        private float3 m_Anchor, m_Delta;
        private quaternion m_AnchorRotation, m_DraftRotation;
        private float m_YawDelta, m_StartAngle;
        private Vector2 m_ArcCenter;
        private const float ArcWidth = 122f, ArcHeight = 92f, ArcHalfAngle = 32f;
        private int m_HoverAxis = -1;
        private HandleCanvas m_Handles;
        // An axis seen almost end-on has no usable direction on screen.
        private const float MinForeshortening = .18f;
        public string DraftValues { get; private set; } = "[]";
        private int m_DragAxis = -1;
        private InputAction m_AxisButton;
        private Vector2 m_PressPoint, m_ReleasePoint;
        private bool m_PressPending, m_ReleasePending;
        private Vector2 m_DragStart, m_DragDirection;
        private float m_DragValue, m_PixelsPerMetre, m_DepthRatio, m_DragGain;
        private float m_MinExtension, m_AnchorSlope;
        public bool HoldSupport { get; private set; }
        public bool HasSupport => m_DraftData.Mode == SignMode.StreetFingerpost || m_DraftData.Mount != MountType.WallMounted;
        private float Extension => m_DraftData.SupportExtension + (!HoldSupport ? 0f :
            m_DraftData.Mount == MountType.Suspended ? SlopeRise - m_Delta.y : m_Delta.y);
        private float SlopeRise => m_AnchorSlope * math.dot(m_DraftData.SurfaceNormal.xz, m_Delta.xz);

        private bool ValidSign(Entity e) => e != Entity.Null && EntityManager.HasComponent<DynamicSignData>(e)
            && !EntityManager.HasComponent<Deleted>(e) && EntityManager.HasComponent<Game.Objects.Transform>(e);

        public void StartFinePosition()
        {
            if (ActiveMode != DynamicBoardToolMode.SelectAndEdit || !ValidSign(SelectedSign)) return;
            var tf = EntityManager.GetComponentData<Game.Objects.Transform>(SelectedSign);
            BeginPositionDraft(EntityManager.GetComponentData<DynamicSignData>(SelectedSign), tf.m_Position, tf.m_Rotation);
        }

        private void BeginPositionDraft(DynamicSignData data, float3 pos, quaternion rot)
        {
            m_DraftEntity = SelectedSign;
            m_DraftData = data;
            m_AnchorRotation = m_DraftRotation = rot;
            m_YawDelta = 0f;
            m_Anchor = pos;
            m_Delta = default;
            m_DragAxis = -1;
            // Sample the position at button transitions. A whole drag can occur between tool ticks.
            if (m_AxisButton == null)
            {
                m_AxisButton = new InputAction("DynamicBoard_Axis", InputActionType.Button, "<Mouse>/leftButton");
                m_AxisButton.performed += ctx =>
                {
                    if (!(ctx.control.device is Mouse mouse)) return;
                    m_PressPoint = mouse.position.ReadValue();
                    m_PressPending = true;
                    m_ReleasePending = false;
                };
                m_AxisButton.canceled += ctx =>
                {
                    if (!(ctx.control.device is Mouse mouse)) return;
                    m_ReleasePoint = mouse.position.ReadValue();
                    m_ReleasePending = true;
                };
            }
            m_AxisButton.Enable();
            m_PressPending = m_ReleasePending = false;
            HoldSupport = HasSupport;
            m_AnchorSlope = data.Mount == MountType.Suspended &&
                data.SurfaceNormal.y < MinimalistMeshBuilder.SuspendedCeilingNormalYThreshold ? -1f / data.SurfaceNormal.y : 0f;
            bool framed = EntityManager.GetComponentData<SignStyleData>(SelectedSign).ShowFrame != 0;
            m_MinExtension = MinimalistMeshBuilder.MinSupportExtension(data.Mode, data.Size, data.Mount, framed, rot, data.SurfaceNormal);
            SetMode(DynamicBoardToolMode.FinePosition);
            RefreshDraft();
        }

        private void ClearPositionDraft()
        {
            m_AxisButton?.Disable();
            m_PressPending = m_ReleasePending = false;
            m_DraftEntity = Entity.Null;
            DraftValues = "[]";
            m_DragAxis = -1;
            HoldSupport = false;
            if (ActiveMode == DynamicBoardToolMode.FinePosition) ActiveMode = DynamicBoardToolMode.SelectAndEdit;
        }

        public void ToggleSupport()
        {
            if (ActiveMode != DynamicBoardToolMode.FinePosition || !HasSupport || !ValidSign(m_DraftEntity)) return;
            HoldSupport = !HoldSupport;
            if (HoldSupport) ConstrainSupport();
            RefreshDraft();
        }

        private void ConstrainSupport()
        {
            float extra = Extension - math.clamp(Extension, m_MinExtension, 50f);
            m_Delta.y += m_DraftData.Mount == MountType.Suspended ? extra : -extra;
        }

        // All controls edit the same relative values. Resolve increments against the current
        // draft here, so several rapid button presses cannot overwrite one another.
        public void SetDraftValue(int axis, float value, bool increment)
        {
            if (ActiveMode != DynamicBoardToolMode.FinePosition || axis < 0 || axis > 3 ||
                !math.isfinite(value) || !ValidSign(m_DraftEntity) || SelectedSign != m_DraftEntity) return;
            if (increment) value += axis == 3 ? m_YawDelta : m_Delta[axis];
            if (axis == 3)
            {
                m_YawDelta = Mathf.DeltaAngle(0f, Mathf.Round((value % 360f) * 100f) * .01f);
                m_DraftRotation = math.mul(quaternion.RotateY(math.radians(m_YawDelta)), m_AnchorRotation);
                bool framed = EntityManager.GetComponentData<SignStyleData>(m_DraftEntity).ShowFrame != 0;
                m_MinExtension = MinimalistMeshBuilder.MinSupportExtension(m_DraftData.Mode, m_DraftData.Size,
                    m_DraftData.Mount, framed, m_DraftRotation, m_DraftData.SurfaceNormal);
            }
            else
            {
                float before = m_Delta[axis];
                m_Delta[axis] = Mathf.Round(Mathf.Clamp(value, -100f, 100f) * 100f) * .01f;
                if (axis == 1)
                    m_Delta.y = SignLogicHelpers.AdjustElevationOffset(m_DraftData.ElevationOffset, m_Delta.y) - m_DraftData.ElevationOffset;
                else if (HoldSupport && (Extension < m_MinExtension - .0001f || Extension > 50.0001f))
                    m_Delta[axis] = before;
            }
            if (HoldSupport) ConstrainSupport();
            RefreshDraft();
        }

        private void RefreshDraft()
        {
            var d = m_DraftData;
            var style = EntityManager.GetComponentData<SignStyleData>(m_DraftEntity);
            m_RenderSystem.SetPreviewState(new PlacementPreviewState
            {
                Active = true, IsValid = true, Mode = d.Mode, Mount = d.Mount, Size = d.Size,
                Position = m_Anchor + m_Delta, Rotation = m_DraftRotation, SurfaceNormal = d.SurfaceNormal,
                StreetArmShape = style.StreetArmShape, PanelShape = style.PanelShape,
                ShowFrame = style.ShowFrame != 0, StandStyle = style.StandStyle, SupportExtension = Extension
            });
            DraftValues = System.FormattableString.Invariant($"[{m_Delta.x:0.00},{m_Delta.y:0.00},{m_Delta.z:0.00},{m_YawDelta:0.00},{Extension:0.00},{(HoldSupport ? 1 : 0)},{(HasSupport ? 1 : 0)}]");
            StatusHint = UiText.T("拖动直箭头平移，拖动弧线水平旋转。按住 Shift 慢速微调。", "Drag straight arrows to move, the arc to rotate. Hold Shift for fine steps.");
        }

        public void FinishPosition(bool commit)
        {
            if (ActiveMode != DynamicBoardToolMode.FinePosition) return;
            Entity e = m_DraftEntity;
            if (commit && e == SelectedSign && ValidSign(e))
            {
                var d = m_DraftData;
                d.ContentRevision = EntityManager.GetComponentData<DynamicSignData>(e).ContentRevision + 1;
                d.ElevationOffset += m_Delta.y;
                d.ManualYaw = Mathf.Repeat(d.ManualYaw + m_YawDelta, 360f);
                d.SupportExtension = DynamicSignData.ClampSupportExtension(Extension);
                EntityManager.SetComponentData(e, d);
                EntityManager.SetComponentData(e, new Game.Objects.Transform { m_Position = m_Anchor + m_Delta, m_Rotation = m_DraftRotation });
                if (d.Mode == SignMode.StreetFingerpost) m_StreetSignSystem.ForceRefreshSign(e);
                else m_TransitInfoSystem.ForceRefreshBoard(e, refreshCandidatesNow: true);
                Mod.log.Info($"Fixed sign #{e.Index} size={d.Size} mount={d.Mount} delta={m_Delta} yaw={m_YawDelta:0.00} support={d.SupportExtension:0.00}m");
            }
            SetMode(DynamicBoardToolMode.SelectAndEdit);
            StatusHint = commit ? UiText.T("位置已固定", "Position confirmed") : UiText.T("已取消，保留原位", "Cancelled, position unchanged");
            OnStateChanged?.Invoke();
        }

        private static float ArcAngle(Vector2 p) => Mathf.Atan2(p.y / ArcHeight, p.x / ArcWidth) * Mathf.Rad2Deg;
        private static Vector2 ArcPoint(float degrees)
        {
            float r = degrees * Mathf.Deg2Rad;
            return new Vector2(-ArcWidth * Mathf.Cos(r), -ArcHeight * Mathf.Sin(r));
        }

        private void UpdatePositionDraft(bool allowed)
        {
            var mouse = Mouse.current;
            if (!ValidSign(m_DraftEntity) || SelectedSign != m_DraftEntity ||
                (allowed && mouse != null && mouse.rightButton.wasPressedThisFrame))
            {
                FinishPosition(false);
                return;
            }
            var cam = m_CameraUpdateSystem?.activeCamera ?? Camera.main;
            if (mouse == null || cam == null || !m_HasFocus)
            {
                m_DragAxis = -1;
                m_PressPending = m_ReleasePending = false;
                return;
            }
            Vector2 cursor = mouse.position.ReadValue();
            bool pressed = m_PressPending || mouse.leftButton.wasPressedThisFrame;
            Vector2 pickPoint = m_PressPending ? m_PressPoint : cursor;
            m_PressPending = false;
            if (m_DragAxis >= 0)
            {
                var end = m_ReleasePending ? m_ReleasePoint : cursor;
                if (m_DragAxis == 3)
                {
                    var offset = end - m_ArcCenter;
                    if (offset.sqrMagnitude > 225f)
                    {
                        float angle = ArcAngle(offset);
                        m_DragValue += Mathf.DeltaAngle(angle, m_StartAngle) * m_DragGain;
                        m_StartAngle = angle;
                        if (Mathf.Abs(Mathf.DeltaAngle(m_YawDelta, m_DragValue)) >= .005f)
                            SetDraftValue(3, m_DragValue, false);
                    }
                }
                else
                {
                    float distance = Vector2.Dot(end - m_DragStart, m_DragDirection) * m_DragGain;
                    float travel = distance / Mathf.Max(m_PixelsPerMetre * .25f, m_PixelsPerMetre - distance * m_DepthRatio);
                    if (Mathf.Abs(m_DragValue + travel - m_Delta[m_DragAxis]) >= .005f)
                        SetDraftValue(m_DragAxis, m_DragValue + travel, false);
                }
                if (m_ReleasePending || !mouse.leftButton.isPressed)
                {
                    m_DragAxis = -1;
                    m_ReleasePending = false;
                    OnStateChanged?.Invoke();
                }
            }
            float height = m_DraftData.Mode == SignMode.StreetFingerpost ? 1.8f :
                SignLogicHelpers.GetBoardScreenCenterY(m_DraftData.Size, m_DraftData.Mount);
            Vector3 pivot = (Vector3)(m_Anchor + m_Delta) + Vector3.up * height;
            Vector3 screen = cam.WorldToScreenPoint(pivot);
            if (screen.z <= cam.nearClipPlane) { m_HoverAxis = -1; return; }
            float unit = Mathf.Clamp(cam.pixelHeight / 1080f, .85f, 2f);
            float length = unit * 98f;
            float pixel = 2f * (cam.orthographic ? 1f : screen.z) / (Mathf.Abs(cam.projectionMatrix.m11) * cam.pixelHeight);
            int hover = -1;
            float closest = 17f * unit;
            Vector2 relative = (pickPoint - (Vector2)screen) / unit;
            float arcAngle = Mathf.Clamp(Mathf.DeltaAngle(180f, ArcAngle(relative)), -ArcHalfAngle, ArcHalfAngle);
            float arcError = (relative - ArcPoint(arcAngle)).magnitude * unit;
            if (allowed && m_DragAxis < 0 && arcError < closest)
            {
                hover = 3;
                closest = arcError;
            }
            for (int i = 0; i < 3; i++)
            {
                var axis = i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;
                Vector2 projected = cam.WorldToScreenPoint(pivot + axis) - screen;
                if (projected.magnitude * pixel < MinForeshortening) continue;
                Vector2 dir = projected.normalized;
                Vector2 offset = pickPoint - (Vector2)screen;
                float error = (offset - dir * Mathf.Clamp(Vector2.Dot(offset, dir), 20f * unit, length)).magnitude;
                if (allowed && error < closest && m_DragAxis < 0)
                {
                    hover = i;
                    closest = error;
                }
            }
            if (hover == 3 && pressed)
            {
                m_DragAxis = 3;
                m_ArcCenter = screen;
                m_StartAngle = ArcAngle(relative);
                m_DragValue = m_YawDelta;
                m_DragGain = Keyboard.current?.shiftKey.isPressed == true ? .1f : 1f;
            }
            for (int i = 0; i < 3; i++)
            {
                var axis = i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;
                Vector2 projected = cam.WorldToScreenPoint(pivot + axis) - screen;
                if (projected.magnitude * pixel < MinForeshortening) continue;
                Vector2 dir = projected.normalized;
                if (i == hover && pressed)
                {
                    m_DragAxis = i;
                    m_DragStart = pickPoint;
                    m_DragValue = m_Delta[i];
                    m_DragDirection = dir;
                    m_DepthRatio = cam.orthographic ? 0f : Vector3.Dot(cam.transform.forward, axis) / screen.z;
                    m_PixelsPerMetre = Mathf.Max(.3f / pixel, projected.magnitude * (1f + m_DepthRatio));
                    m_DragGain = Keyboard.current?.shiftKey.isPressed == true ? .1f : 1f;
                }
            }
            m_HoverAxis = hover;
        }

        // Drawn from the rendering phase, after the camera has moved. The handles sit just in
        // front of the lens, so a camera that is one frame old would fling them off the sign.
        internal void DrawPositionHandles()
        {
            if (ActiveMode != DynamicBoardToolMode.FinePosition || !ValidSign(m_DraftEntity)) return;
            var cam = m_CameraUpdateSystem?.activeCamera ?? Camera.main;
            if (cam == null) return;
            float height = m_DraftData.Mode == SignMode.StreetFingerpost ? 1.8f :
                SignLogicHelpers.GetBoardScreenCenterY(m_DraftData.Size, m_DraftData.Mount);
            Vector3 pivot = (Vector3)(m_Anchor + m_Delta) + Vector3.up * height;
            Vector3 screen = cam.WorldToScreenPoint(pivot);
            if (screen.z <= cam.nearClipPlane) return;
            float unit = Mathf.Clamp(cam.pixelHeight / 1080f, .85f, 2f);
            float length = unit * 98f;
            float pixel = 2f * (cam.orthographic ? 1f : screen.z) / (Mathf.Abs(cam.projectionMatrix.m11) * cam.pixelHeight);
            var canvas = m_Handles ?? (m_Handles = new HandleCanvas(m_RenderSystem.CreateHandleMaterial));
            int hover = m_HoverAxis;
            // Near the lens, so walls and the placement ghost never cover the handles.
            float depth = Mathf.Min(screen.z, Mathf.Max(cam.nearClipPlane * 1.5f, .035f * screen.z));
            Vector3 origin = cam.ScreenToWorldPoint(new Vector3(screen.x, screen.y, depth));
            float drawPixel = cam.orthographic ? pixel : pixel * depth / screen.z;
            var rim = new Color32(5, 10, 20, 255);
            var white = new Color32(255, 255, 255, 255);
            var gold = new Color32(255, 201, 19, 255);
            // Handles that are not in use step back by darkening.
            Color32 Dim(Color32 c, bool dim) => dim ? Color32.Lerp(c, rim, .5f) : c;
            // A solid arrowhead on a slightly larger dark one.
            void Arrow(Vector2 tip, Vector2 direction, float size, float half, Color32 ink)
            {
                Vector2 side = new Vector2(-direction.y, direction.x);
                Vector2 back = tip - direction * size;
                canvas.Triangle(tip + direction * 4f, back - direction * 2.5f + side * (half + 3f),
                    back - direction * 2.5f - side * (half + 3f), rim, 1);
                canvas.Triangle(tip, back + side * half, back - side * half, ink, 3);
            }
            int active = m_DragAxis >= 0 ? m_DragAxis : hover;
            for (int i = 0; i < 3; i++)
            {
                var axis = i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;
                Vector2 projected = cam.WorldToScreenPoint(pivot + axis) - screen;
                if (projected.magnitude * pixel < MinForeshortening) continue;
                Vector2 dir = projected.normalized;
                var color = i == 0 ? new Color32(255, 84, 92, 255) : i == 1 ? new Color32(115, 230, 71, 255) : new Color32(64, 158, 255, 255);
                bool hot = i == active;
                Vector2 tip = dir * (length / unit);
                if (i == m_DragAxis) canvas.Line(-dir * 420f, dir * 420f, 1.6f, Dim(color, true), 0);
                color = hot ? gold : Dim(color, active >= 0);
                Vector2 from = dir * 11f, to = tip - dir * 14f;
                canvas.Line(from, to, hot ? 9f : 7f, rim, 1);
                canvas.Line(from, to, hot ? 5f : 3.5f, color, 2);
                Arrow(tip, dir, hot ? 23f : 19f, hot ? 10f : 8f, color);
            }
            // A ring marks the pivot without covering the sign behind it.
            for (int k = 0; k < 20; k++)
            {
                float a0 = k * Mathf.PI / 10f, a1 = (k + 1) * Mathf.PI / 10f;
                Vector2 p0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * 7f, p1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * 7f;
                canvas.Line(p0, p1, 5f, rim, 4);
                canvas.Line(p0, p1, 2.4f, white, 5);
            }
            bool turning = active == 3;
            Color32 arcInk = turning ? gold : Dim(new Color32(255, 107, 235, 255), active >= 0);
            float sweep = ArcHalfAngle - 9f, thick = turning ? 10f : 8f;
            Vector2 last = ArcPoint(-sweep);
            for (int j = 1; j <= 12; j++)
            {
                Vector2 next = ArcPoint(-sweep + j * sweep / 6f);
                canvas.Line(last, next, thick + 5f, rim, 1);
                canvas.Line(last, next, thick, arcInk, 2);
                canvas.Dot(last, thick * .5f, arcInk, 2);
                last = next;
            }
            foreach (float way in new[] { -1f, 1f })
            {
                Vector2 tip = ArcPoint(way * (ArcHalfAngle + 6f));
                Arrow(tip, (tip - ArcPoint(way * sweep)).normalized, 23f, turning ? 15f : 13f, arcInk);
            }
            canvas.Submit(cam, origin, drawPixel * unit, 1u);
        }
    }
}
