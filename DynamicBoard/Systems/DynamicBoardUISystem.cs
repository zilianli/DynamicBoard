using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Colossal.UI.Binding;
using DynamicBoard.Components;
using DynamicBoard.Core;
using DynamicBoard.Rendering;
using Game.Objects;
using Game.Tools;
using Game.UI;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace DynamicBoard.Systems
{
    /// <summary>
    /// Bridges C# ECS systems to the Placemaker-inspired tabbed React/Coherent UI panel.
    /// Implements mode-safe preset routing (DB-02), entity-verified stop/candidate actions (DB-03),
    /// route override editing (DB-08), mount anchor conversion (DB-12), full customization controls (DB-14),
    /// and unified custom-asset refresh (DB-16).
    /// </summary>
    public partial class DynamicBoardUISystem : UISystemBase
    {
        private const string kGroup = "dynamicBoard";

        private ToolSystem m_ToolSystem;
        private DynamicBoardToolSystem m_Tool;
        private StreetSignLogicSystem m_StreetSystem;
        private TransitInfoLogicSystem m_TransitSystem;
        private SignRenderSystem m_RenderSystem;

        private ValueBinding<bool> m_IsToolActiveBinding;
        private ValueBinding<string> m_DraftBinding;
        private ValueBinding<int> m_PlacementSizeBinding;
        private ValueBinding<int> m_PlacementWidthBinding;
        private ValueBinding<int> m_PlacementMountBinding;
        private ValueBinding<bool> m_SnapRoadEdgeBinding;
        private ValueBinding<bool> m_AllowAnarchyBinding;
        private ValueBinding<bool> m_UndergroundBinding;
        private ValueBinding<float> m_PreviewElevationBinding;
        private ValueBinding<string> m_AppearanceJsonBinding;
        private ValueBinding<string> m_AvailableFontsJsonBinding;
        private ValueBinding<string> m_AvailableBgsJsonBinding;
        private ValueBinding<string> m_AvailablePresetsJsonBinding;
        private ValueBinding<string> m_SelectedSignJsonBinding;

        private ValueBinding<int> m_UiLanguageBinding;
        private ValueBinding<int> m_SignLightingBinding;
        private ValueBinding<int> m_UiLanguageSettingBinding;
        private float m_NextUiSyncTime;
        private bool m_LastPushedToolActive;

        protected override void OnCreate()
        {
            base.OnCreate();

            m_ToolSystem = World.GetOrCreateSystemManaged<ToolSystem>();
            m_Tool = World.GetOrCreateSystemManaged<DynamicBoardToolSystem>();
            m_StreetSystem = World.GetOrCreateSystemManaged<StreetSignLogicSystem>();
            m_TransitSystem = World.GetOrCreateSystemManaged<TransitInfoLogicSystem>();
            m_RenderSystem = World.GetOrCreateSystemManaged<SignRenderSystem>();

            m_Tool.OnStateChanged += PushImmediateUiState;

            AddBinding(m_UiLanguageBinding = new ValueBinding<int>(kGroup, "uiLanguage", (int)UiText.Effective));
            AddBinding(m_UiLanguageSettingBinding = new ValueBinding<int>(kGroup, "uiLanguageSetting", (int)UiText.Language));
            AddBinding(StepTrigger<int>("setUiLanguage", SetUiLanguage));
            AddBinding(m_SignLightingBinding = new ValueBinding<int>(kGroup, "signLighting", Mod.InstanceSetting?.SignLighting ?? 0));
            AddBinding(StepTrigger<int>("setSignLighting", SetSignLighting));
            BindSteps();
            AddBinding(m_IsToolActiveBinding = new ValueBinding<bool>(kGroup, "isToolActive", false));
            AddBinding(m_DraftBinding = new ValueBinding<string>(kGroup, "draftValues", "[]"));
            AddBinding(m_PlacementWidthBinding = new ValueBinding<int>(kGroup, "placementWallWidth", 0));
            AddBinding(m_PlacementSizeBinding = new ValueBinding<int>(kGroup, "placementSize", (int)BoardSize.Medium));
            AddBinding(m_PlacementMountBinding = new ValueBinding<int>(kGroup, "placementMount", (int)MountType.WallMounted));
            AddBinding(m_SnapRoadEdgeBinding = new ValueBinding<bool>(kGroup, "snapRoadEdge", true));
            AddBinding(m_AllowAnarchyBinding = new ValueBinding<bool>(kGroup, "allowAnarchy", false));
            AddBinding(m_UndergroundBinding = new ValueBinding<bool>(kGroup, "underground", false));
            AddBinding(m_PreviewElevationBinding = new ValueBinding<float>(kGroup, "previewElevation", 0f));
            AddBinding(m_AppearanceJsonBinding = new ValueBinding<string>(
                kGroup, "appearanceJson", SignLogicHelpers.BuildAppearanceJson(SignStyleData.CreateInfoBoardMinimalistDefault())));
            AddBinding(m_AvailableFontsJsonBinding = new ValueBinding<string>(kGroup, "availableFontsJson", "[\"Default\"]"));
            AddBinding(m_AvailableBgsJsonBinding = new ValueBinding<string>(kGroup, "availableBgsJson", "[\"\"]"));
            AddBinding(m_AvailablePresetsJsonBinding = new ValueBinding<string>(kGroup, "availablePresetsJson", "[]"));
            AddBinding(m_SelectedSignJsonBinding = new ValueBinding<string>(kGroup, "selectedSignJson", "null"));
            BindEditorPreview();

            // Tool controls
            AddBinding(new TriggerBinding(kGroup, "toggleTool", ToggleTool));
            AddBinding(StepTrigger<int>("setMode", m_Tool.ChooseKind));
            AddBinding(StepTrigger<int>("setPlacementWallWidth", cm =>
            {
                if (!DynamicSignData.CanScale(m_Tool.PlacingKind, m_Tool.PlacementBoardSize, m_Tool.PlacementMountType) ||
                    (cm != 0 && (cm < DynamicSignData.MinWallWidth || cm > DynamicSignData.MaxWallWidth))) return;
                m_Tool.PlacementWallWidthCm = cm;
                PushImmediateUiState();
            }));
            AddBinding(StepTrigger<int>("setSelectedWallWidth", cm =>
            {
                var e = m_Tool.SelectedSign;
                if (!EntityManager.HasComponent<DynamicSignData>(e)) return;
                var data = EntityManager.GetComponentData<DynamicSignData>(e);
                if (!DynamicSignData.CanScale(data.Mode, data.Size, data.Mount) ||
                    (cm != 0 && cm != DynamicSignData.ValidWidth(data.Mode, data.Size, data.Mount, cm))) return;
                if (cm == data.WallWidthCm) return;
                // Only the draw matrix changes. Keep the content cache and live transit state.
                data.WallWidthCm = cm;
                EntityManager.SetComponentData(e, data);
                PushImmediateUiState();
            }));
            AddBinding(StepTrigger<int>("setPlacementSize", size =>
            {
                // DB-12: Normalize (Size, Mount) combination consistently
                BoardSize nextSize = (BoardSize)Mathf.Clamp(size, 0, (int)BoardSize.XXL);
                m_Tool.PlacementBoardSize = nextSize;
                m_Tool.PlacementWallWidthCm = 0;
                m_Tool.PlacementMountType = SignLogicHelpers.NormalizeMountForSize(nextSize, m_Tool.PlacementMountType);
                PushImmediateUiState();
            }));
            AddBinding(StepTrigger<int>("setPlacementMount", mount =>
            {
                MountType nextMount = (MountType)Mathf.Clamp(mount, 1, 3);
                if (m_Tool.PlacementBoardSize == BoardSize.Totem)
                {
                    m_Tool.PlacementBoardSize = BoardSize.Medium;
                }
                m_Tool.PlacementMountType = SignLogicHelpers.NormalizeMountForSize(m_Tool.PlacementBoardSize, nextMount);
                if (nextMount != MountType.WallMounted) m_Tool.PlacementWallWidthCm = 0;
                PushImmediateUiState();
            }));
            AddBinding(StepTrigger<bool>("setSnapRoadEdge", val =>
            {
                m_Tool.SnapToRoadEdge = val;
                PushImmediateUiState();
            }));
            AddBinding(StepTrigger<bool>("setUnderground", val => m_Tool.SetUnderground(val)));
            AddBinding(StepTrigger<bool>("setAllowAnarchy", val =>
            {
                m_Tool.AllowAnarchyInterior = val;
                PushImmediateUiState();
            }));
            AddBinding(StepTrigger<bool>("setTextInputFocused", focused =>
            {
                m_Tool.IsUiTextInputFocused = focused;
            }));
            AddBinding(StepTrigger<float>("adjustPreviewYaw", delta => m_Tool.AdjustPreviewYaw(delta)));
            AddBinding(StepTrigger<float>("adjustPreviewElevation", delta => m_Tool.AdjustPreviewElevation(delta)));
            AddBinding(StepTrigger<float>("adjustPreviewNormal", delta => m_Tool.AdjustPreviewNormal(delta)));
            AddBinding(StepTrigger("resetPreviewOffsets", () => m_Tool.ResetPreviewOffsets()));

            AddBinding(new TriggerBinding<int, int, bool, int>(kGroup, "setAppearance", (streetShape, panelShape, showFrame, standStyle) =>
            {
                if (!Accept("setAppearance")) return;
                if (m_Tool.Flow.Placing)
                {
                    var shape = (StreetArmShape)Mathf.Clamp(streetShape, 0, (int)StreetArmShape.RoundedTip);
                    if (m_Tool.Flow.Placed) m_Tool.MovingStreetShape = shape;
                    else
                    {
                        var style = m_Tool.PendingStyle;
                        style.StreetArmShape = shape;
                        m_Tool.PendingStyle = style;
                    }
                    PushImmediateUiState();
                }
                else ModifySelectedStyle(s => SignLogicHelpers.ApplyAppearanceToStyle(s, streetShape, panelShape, showFrame, standStyle));
            }));

            // Assets & Presets (DB-01, DB-02, DB-16)
            BindTemplates();
            AddBinding(StepTrigger("refreshAssets", RefreshCustomAssetsAndSyncUI));
            AddBinding(StepTrigger("openAssetsFolder", OpenAssetsFolder));

            AddBinding(StepTrigger<string>("saveStylePreset", name =>
            {
                SignStyleData styleToSave = GetActiveOrSelectedStyle();
                if (m_RenderSystem.PresetManager.SavePreset(name, styleToSave, out string savedName, out string err))
                {
                    Feedback(UiText.F("已保存新预设「{0}」", "Saved new preset \"{0}\"", savedName));
                    PushAssetLists();
                }
                else
                {
                    Feedback(err ?? UiText.T("保存预设失败", "Could not save preset"), true);
                }
                PushImmediateUiState();
            }));
            AddBinding(StepTrigger<string>("overwriteStylePreset", name =>
            {
                SignStyleData styleToSave = GetActiveOrSelectedStyle();
                if (m_RenderSystem.PresetManager.OverwritePreset(name, styleToSave, out string err))
                {
                    Feedback(UiText.F("已覆盖预设「{0}」", "Overwrote preset \"{0}\"", name));
                    PushAssetLists();
                }
                else
                {
                    Feedback(err ?? UiText.T("覆盖预设失败", "Could not overwrite preset"), true);
                }
                PushImmediateUiState();
            }));
            AddBinding(StepTrigger<string>("applyStylePreset", name =>
            {
                if (!m_RenderSystem.PresetManager.TryGetPreset(name, out SignStyleData preset))
                {
                    Feedback(UiText.F("预设「{0}」不存在", "Preset \"{0}\" does not exist", name), true);
                    PushImmediateUiState();
                    return;
                }
                m_Tool.Flow.RefreshFeedback(0, true);

                // The step 3 ticket identifies the placed sign, including a new one.
                bool street = m_Tool.PlacingKind == SignMode.StreetFingerpost;
                ModifySelectedStyle(current => street ? StreetPreset(current, preset) : preset);
                m_Tool.SetStatusHint(UiText.F("已将预设「{0}」应用至当前选中标牌", "Applied preset \"{0}\" to the selected sign", name));
                PushImmediateUiState();
            }));
            AddBinding(StepTrigger<string>("deleteStylePreset", name =>
            {
                if (m_RenderSystem.PresetManager.DeletePreset(name))
                    Feedback(UiText.F("已删除预设「{0}」", "Deleted preset \"{0}\"", name));
                else
                    Feedback(UiText.T("删除预设失败", "Could not delete preset"), true);
                PushAssetLists();
                PushImmediateUiState();
            }));

            // Selected sign operations
            AddBinding(StepTrigger<int,int>("deleteSelected", (index, version) =>
            {
                Entity current = m_Tool.SelectedSign;
                if (current.Index == index && current.Version == version) m_Tool.DeleteSelectedSign();
            }));
            AddBinding(StepTrigger("toggleSupport", () => { m_Tool.ToggleSupport(); PushImmediateUiState(); }));
            AddBinding(StepTrigger("resetDraftPosition", () => { m_Tool.ResetDraftPosition(); PushImmediateUiState(); }));
            AddBinding(StepTrigger<int, float, bool>("setDraftValue", (axis, value, increment) =>
            {
                m_Tool.SetDraftValue(axis, value, increment);
                PushImmediateUiState();
            }));

            AddBinding(StepTrigger<string>("setFont", font => ModifySelectedStyle(s =>
            {
                s.FontName = new FixedString64Bytes(SignLogicHelpers.SafeFontName(font));
                return s;
            })));
            AddBinding(StepTrigger<int, int, int>("setTypography", (scale, align, flags) => ModifySelectedStyle(s =>
            {
                // The UI only owns the two style bits; the board language bits stay as they are.
                s.SetTypography(scale, align, BoardText.PackFlags(flags, s.TextFlags >> BoardText.LanguageShift));
                return s;
            })));
            AddBinding(StepTrigger<int>("setBoardLanguage", language => ModifySelectedStyle(s =>
            {
                s.TextFlags = BoardText.PackFlags(s.TextFlags, language);
                return s;
            })));
            AddBinding(StepTrigger<int>("setClock", raw => ModifySelectedStyle(s =>
            {
                s.SetClock(raw);
                return s;
            }, infoOnly:true)));
            AddBinding(StepTrigger<string>("setClockColor", hex =>
            {
                if (TryParseHexColor(hex, out var color))
                    ModifySelectedStyle(s => { s.ClockColor = color; return s; }, infoOnly:true);
            }));
            AddBinding(StepTrigger<bool>("setAlternateRows", enabled => ModifySelectedStyle(s =>
            {
                s.AlternateRows = enabled ? (byte)1 : (byte)0;
                return s;
            }, infoOnly:true)));
            AddBinding(StepTrigger<int, string>("setRowColor", (slot, hex) =>
            {
                if (slot < 0 || slot > 1 || !TryParseHexColor(hex, out var color)) return;
                ModifySelectedStyle(s =>
                {
                    if (slot == 0) s.OddRowColor = color;
                    else s.EvenRowColor = color;
                    return s;
                }, infoOnly:true);
            }));
            AddBinding(StepTrigger("resetRowColors", () => ModifySelectedStyle(s =>
            {
                s.OddRowColor = s.EvenRowColor = default;
                return s;
            }, infoOnly:true)));
            AddBinding(StepTrigger<string>("setPrimaryColor", hex => ModifySelectedStyle(s =>
            {
                if (TryParseHexColor(hex, out Color32 c)) s.PrimaryTextColor = c;
                return s;
            })));
            AddBinding(StepTrigger<string>("setSecondaryColor", hex => ModifySelectedStyle(s =>
            {
                if (TryParseHexColor(hex, out Color32 c)) s.SecondaryTextColor = c;
                return s;
            })));
            AddBinding(StepTrigger<string>("setBackgroundColor", hex => ModifySelectedStyle(s =>
            {
                if (TryParseHexColor(hex, out Color32 c)) s.BackgroundColor = c;
                return s;
            })));
            AddBinding(StepTrigger<string>("setFrameColor", hex => ModifySelectedStyle(s =>
            {
                if (TryParseHexColor(hex, out Color32 c)) s.FrameColor = c;
                return s;
            })));
            AddBinding(StepTrigger<int>("setFrameFinish", finish => ModifySelectedStyle(s =>
            {
                s.FrameFinish = finish == 1 ? FrameFinish.Glossy : FrameFinish.Matte;
                return s;
            })));
            AddBinding(StepTrigger<int>("setPattern", pattern => ModifySelectedStyle(s =>
            {
                s.Pattern = (BackgroundPattern)Mathf.Clamp(pattern, 0, 4);
                return s;
            })));
            AddBinding(StepTrigger<int>("setScrollPattern", pattern => ModifySelectedStyle(s =>
            {
                s.ScrollPattern = (BackgroundPattern)Mathf.Clamp(pattern, 0, 4);
                return s;
            })));
            AddBinding(StepTrigger<int>("setStreetLayout", value => ModifySelectedStyle(s =>
            {
                s.StreetLayout = (byte)Mathf.Clamp(value, 0, 2);
                return s;
            })));
            AddBinding(StepTrigger<int>("setOverflowMode", value => ModifySelectedStyle(s =>
            {
                s.OverflowMode = (byte)Mathf.Clamp(value, 0, 2);
                return s;
            })));
            AddBinding(StepTrigger<int>("setPlaybackMode", value => ModifySelectedStyle(s =>
            {
                s.PlaybackMode = (byte)Mathf.Clamp(value, 0, 2);
                return s;
            })));
            AddBinding(StepTrigger<int>("setPageSpeed", value => ModifySelectedStyle(s =>
            {
                s.PageSpeed = (byte)Mathf.Clamp(value, 0, 2);
                return s;
            })));
            AddBinding(StepTrigger<string>("setPanels", value =>
            {
                if (!string.IsNullOrEmpty(value) && SignLogicHelpers.ParsePanels(value)==null) return;
                ModifySelectedStyle(s =>
                {
                    if (!string.IsNullOrEmpty(value) && (s.PanelLayout.Length==0 || s.PanelLayout.ToString()[0]!=value[0]))
                        s.EnableScrollZone=(byte)(value[0]=='P'?0:1);
                    s.PanelLayout=new FixedString64Bytes(value ?? "");
                    return s;
                });
            }));
            AddBinding(StepTrigger<string,string,string>("setAds", (a,b,c) => ModifySelectedStyle(s =>
            {
                s.Ad1=new FixedString128Bytes(SignLogicHelpers.SafeAd(a));
                s.Ad2=new FixedString128Bytes(SignLogicHelpers.SafeAd(b));
                s.Ad3=new FixedString128Bytes(SignLogicHelpers.SafeAd(c));
                return s;
            })));

            AddBinding(StepTrigger<int>("setLayoutPreset", layout => ModifySelectedStyle(s =>
            {
                s.LayoutPreset = (InfoBoardLayoutPreset)Mathf.Clamp(layout, 0, (int)InfoBoardLayoutPreset.PidsItaly);
                if (SignLogicHelpers.IsPids(s.LayoutPreset) && s.PanelLayout.Length == 0)
                    s.PanelLayout = new FixedString64Bytes(SignLogicHelpers.kPidsDefaultPanels);
                return s;
            })));
            AddBinding(StepTrigger<string>("setHeaderBgColor", hex => ModifySelectedStyle(s =>
            {
                if (TryParseHexColor(hex, out Color32 c)) s.HeaderBgColor = c;
                return s;
            })));
            AddBinding(StepTrigger<string>("setHeaderTextColor", hex => ModifySelectedStyle(s =>
            {
                if (TryParseHexColor(hex, out Color32 c)) s.HeaderTextColor = c;
                return s;
            })));
            AddBinding(StepTrigger<string>("setAccentColor", hex => ModifySelectedStyle(s =>
            {
                if (TryParseHexColor(hex, out Color32 c)) s.AccentColor = c;
                return s;
            })));
            AddBinding(StepTrigger<string>("setScrollBgColor", hex => ModifySelectedStyle(s =>
            {
                if (TryParseHexColor(hex, out Color32 c)) s.ScrollBgColor = c;
                return s;
            })));
            AddBinding(StepTrigger<string>("setScrollTextColor", hex => ModifySelectedStyle(s =>
            {
                if (TryParseHexColor(hex, out Color32 c)) s.ScrollTextColor = c;
                return s;
            })));
            AddBinding(StepTrigger<int>("setFixedRowCount", count => ModifySelectedStyle(s =>
            {
                s.FixedRowCount = (byte)Mathf.Clamp(count, 0, 4);
                return s;
            })));
            AddBinding(StepTrigger<bool>("setEnableScrollZone", enabled => ModifySelectedStyle(s =>
            {
                s.EnableScrollZone = enabled ? (byte)1 : (byte)0;
                return s;
            })));

            AddBinding(StepTrigger<int>("setBackgroundMode", mode => ModifySelectedStyle(s =>
            {
                s.BackgroundMode = mode == 1 ? BackgroundMode.PngImage : BackgroundMode.SolidColor;
                return s;
            })));
            AddBinding(StepTrigger<string>("setBackgroundPng", png => ModifySelectedStyle(s =>
            {
                string clean = SignLogicHelpers.SafeBackgroundName(png);
                s.BackgroundPngName = new FixedString128Bytes(clean);
                s.BackgroundMode = string.IsNullOrWhiteSpace(clean) ? BackgroundMode.SolidColor : BackgroundMode.PngImage;
                return s;
            })));
            AddBinding(StepTrigger<int>("setPngFitMode", fit => ModifySelectedStyle(s =>
            {
                s.PngFitMode = fit == 2 ? PngFitMode.Contain : fit == 1 ? PngFitMode.Stretch : PngFitMode.Cover;
                return s;
            })));
            AddBinding(StepTrigger<float>("setOverlayAlpha", alpha => ModifySelectedStyle(s =>
            {
                s.BackgroundOverlayAlpha = Mathf.Clamp(alpha, 0f, 0.85f);
                return s;
            })));
            AddBinding(StepTrigger<float>("setEmissiveIntensity", val => ModifySelectedStyle(s =>
            {
                s.EmissiveIntensity = Mathf.Clamp(val, 0f, 1.0f);
                return s;
            })));

            // Size / Mount / Transform adjustments (DB-12: anchor Y conversion preserves world screen height!)
            AddBinding(StepTrigger<int>("setSelectedBoardSize", size => ModifySelectedData((ref DynamicSignData d, ref Game.Objects.Transform tf) =>
            {
                BoardSize oldSize = d.Size;
                MountType oldMount = d.Mount;
                BoardSize nextSize = (BoardSize)Mathf.Clamp(size, 0, (int)BoardSize.XXL);
                MountType nextMount = SignLogicHelpers.NormalizeMountForSize(nextSize, oldMount);

                float oldCenterY = SignLogicHelpers.GetBoardScreenCenterY(oldSize, oldMount);
                float newCenterY = SignLogicHelpers.GetBoardScreenCenterY(nextSize, nextMount);
                // Preserve the contact point when scaling a large stand or ceiling fixture.
                bool scaled = SignLogicHelpers.BoardScale(oldSize) != SignLogicHelpers.BoardScale(nextSize);
                if (scaled && oldMount == MountType.Suspended && nextMount == MountType.Suspended &&
                    d.SurfaceNormal.y < MinimalistMeshBuilder.SuspendedCeilingNormalYThreshold)
                {
                    bool framed = EntityManager.GetComponentData<SignStyleData>(m_Tool.SelectedSign).ShowFrame != 0;
                    tf.m_Position.y += MinimalistMeshBuilder.GetSuspendedCeilingOffset(oldSize, framed, tf.m_Rotation, d.SurfaceNormal)
                        - MinimalistMeshBuilder.GetSuspendedCeilingOffset(nextSize, framed, tf.m_Rotation, d.SurfaceNormal);
                }
                else if (!scaled || oldMount != MountType.Freestanding || nextMount != MountType.Freestanding)
                    tf.m_Position.y += (oldCenterY - newCenterY);

                d.WallWidthCm = 0;
                d.Size = nextSize;
                d.Mount = nextMount;
                if (nextMount != MountType.Suspended &&
                    d.SurfaceNormal.y < MinimalistMeshBuilder.SuspendedCeilingNormalYThreshold)
                {
                    float3 fwd = math.mul(tf.m_Rotation, new float3(0f, 0f, 1f));
                    d.SurfaceNormal = math.normalizesafe(new float3(fwd.x, 0f, fwd.z), new float3(0f, 0f, 1f));
                }
            })));
            AddBinding(StepTrigger<int>("setSelectedMount", mount => ModifySelectedData((ref DynamicSignData d, ref Game.Objects.Transform tf) =>
            {
                BoardSize oldSize = d.Size;
                MountType oldMount = d.Mount;
                MountType requested = (MountType)Mathf.Clamp(mount, 1, 3);
                BoardSize nextSize = (oldSize == BoardSize.Totem) ? BoardSize.Medium : oldSize;
                MountType nextMount = SignLogicHelpers.NormalizeMountForSize(nextSize, requested);

                float oldCenterY = SignLogicHelpers.GetBoardScreenCenterY(oldSize, oldMount);
                float newCenterY = SignLogicHelpers.GetBoardScreenCenterY(nextSize, nextMount);
                tf.m_Position.y += (oldCenterY - newCenterY);

                d.Size = nextSize;
                d.Mount = nextMount;
                if (nextMount != MountType.Suspended &&
                    d.SurfaceNormal.y < MinimalistMeshBuilder.SuspendedCeilingNormalYThreshold)
                {
                    float3 fwd = math.mul(tf.m_Rotation, new float3(0f, 0f, 1f));
                    d.SurfaceNormal = math.normalizesafe(new float3(fwd.x, 0f, fwd.z), new float3(0f, 0f, 1f));
                }
            })));

            AddBinding(StepTrigger<string>("removeTarget", key =>
            {
                int idx = FindStreetArm(key);
                if (idx < 0) return;
                m_StreetSystem.RemoveTargetAt(m_Tool.SelectedSign, idx);
                PushImmediateUiState();
            }));
            AddBinding(StepTrigger<string, int>("moveTarget", (key, delta) =>
            {
                int idx = FindStreetArm(key);
                if (idx < 0) return;
                m_StreetSystem.MoveTargetTier(m_Tool.SelectedSign, idx, delta);
                PushImmediateUiState();
            }));
            AddBinding(StepTrigger<string>("cycleTargetDirection", key =>
            {
                int idx = FindStreetArm(key);
                if (idx < 0) return;
                m_StreetSystem.CycleTargetDirectionMode(m_Tool.SelectedSign, idx);
                PushImmediateUiState();
            }));
            AddBinding(StepTrigger<string, int>("setTargetDirection", (key, mode) =>
            {
                int idx = FindStreetArm(key);
                if (idx >= 0 && m_StreetSystem.SetTargetDirectionMode(m_Tool.SelectedSign, idx, mode))
                    PushImmediateUiState();
            }));

            AddBinding(StepTrigger<string, bool>("setArmUseCustom", (key, val) =>
            {
                int idx = FindStreetArm(key);
                if (idx < 0) return;
                m_StreetSystem.SetTargetArmCustomStyle(m_Tool.SelectedSign, idx, useCustom: val);
                PushImmediateUiState();
            }));
            AddBinding(StepTrigger<string, string>("setArmBgColor", (key, hex) =>
            {
                int idx = FindStreetArm(key);
                if (idx < 0) return;
                if (TryParseHexColor(hex, out Color32 c))
                    m_StreetSystem.SetTargetArmCustomStyle(m_Tool.SelectedSign, idx, bgColor: c);
                PushImmediateUiState();
            }));
            AddBinding(StepTrigger<string, string>("setArmTextColor", (key, hex) =>
            {
                int idx = FindStreetArm(key);
                if (idx < 0) return;
                if (TryParseHexColor(hex, out Color32 c))
                    m_StreetSystem.SetTargetArmCustomStyle(m_Tool.SelectedSign, idx, textColor: c);
                PushImmediateUiState();
            }));
            AddBinding(StepTrigger<string, string>("setArmDistanceColor", (key, hex) =>
            {
                int idx = FindStreetArm(key);
                if (idx < 0) return;
                if (TryParseHexColor(hex, out Color32 c))
                    m_StreetSystem.SetTargetArmCustomStyle(m_Tool.SelectedSign, idx, distColor: c);
                PushImmediateUiState();
            }));
            AddBinding(StepTrigger<string, int>("setArmPattern", (key, pat) =>
            {
                int idx = FindStreetArm(key);
                if (idx < 0) return;
                m_StreetSystem.SetTargetArmCustomStyle(m_Tool.SelectedSign, idx, pattern: (BackgroundPattern)Mathf.Clamp(pat, 0, 4));
                PushImmediateUiState();
            }));

            // Info Board actions (DB-03: entity-verified removal & candidate adding; DB-08: route override)

            AddBinding(StepTrigger<int, int>("removeTransitTarget", (entIdx, entVer) =>
            {
                m_TransitSystem.RemoveManualTransitTarget(m_Tool.SelectedSign, entIdx, entVer);
                PushImmediateUiState();
            }));
            AddBinding(StepTrigger("clearTransitTargets", () =>
            {
                m_TransitSystem.ClearManualTransitTargets(m_Tool.SelectedSign);
                PushImmediateUiState();
            }));
            AddBinding(StepTrigger<int, int, int>("addNearbyTransitCandidate", (entIdx, entVer, snapVer) =>
            {
                if (!m_TransitSystem.TryAddNearbyCandidate(m_Tool.SelectedSign, entIdx, entVer, snapVer, out string err) && !string.IsNullOrEmpty(err))
                {
                    Feedback(err, true);
                }
                else m_Tool.Flow.RefreshFeedback(0, true);
                PushImmediateUiState();
            }));
            AddBinding(StepTrigger<bool>("setTransitAutoMode", autoMode =>
            {
                m_TransitSystem.SetAutoRadiusMode(m_Tool.SelectedSign, autoMode);
                PushImmediateUiState();
            }));

            AddBinding(StepTrigger<int>("toggleTransportMaskBit", bit =>
            {
                Entity e = m_Tool.SelectedSign;
                if (e != Entity.Null && EntityManager.Exists(e) && EntityManager.HasComponent<InfoBoardBinding>(e))
                {
                    var binding = EntityManager.GetComponentData<InfoBoardBinding>(e);
                    SupportedTransportMask flag = (SupportedTransportMask)(1 << bit);
                    binding.TransportMask ^= flag;
                    EntityManager.SetComponentData(e, binding);
                    m_TransitSystem.ForceRefreshBoard(e, refreshCandidatesNow: true);
                    PushImmediateUiState();
                }
            }));

            PushAssetLists();
        }

        public void RefreshCustomAssetsAndSyncUI()
        {
            m_RenderSystem.RefreshCustomAssets();
            PushAssetLists();
            PushImmediateUiState();
        }

        private void SetSignLighting(int value)
        {
            var setting = Mod.InstanceSetting;
            if (setting == null) return;
            setting.SignLighting = value;
            setting.ApplyAndSave();
            m_SignLightingBinding.Update(setting.SignLighting);
        }

        private void SetUiLanguage(int value)
        {
            if (value < 0 || value > BoardText.LanguageCount) value = 0;
            var setting = Mod.InstanceSetting;
            if (setting != null)
            {
                setting.PanelLanguage = value;
                setting.ApplyAndSave();
            }
            UiText.Language = (BoardLanguage)value;
            m_UiLanguageSettingBinding.Update(value);
            m_UiLanguageBinding.Update((int)UiText.Effective);
            m_Tool.ResetStatusHint();
            m_Tool.Flow.RefreshFeedback(0, true);
            if (m_Tool.SelectedSign != Entity.Null && EntityManager.Exists(m_Tool.SelectedSign) &&
                EntityManager.HasComponent<InfoBoardBinding>(m_Tool.SelectedSign))
                m_TransitSystem.ForceRefreshBoard(m_Tool.SelectedSign, refreshCandidatesNow: true);
            PushImmediateUiState();
        }

        protected override void OnDestroy()
        {
            if (m_Tool != null)
                m_Tool.OnStateChanged -= PushImmediateUiState;
            base.OnDestroy();
        }

        protected override void OnUpdate()
        {
            base.OnUpdate();
            m_DraftBinding.Update(m_Tool.DraftValues);

            // QA50: Avoid periodic string/JSON allocations every 0.35s while the DynamicBoard tool is closed.
            bool active = m_ToolSystem != null && m_ToolSystem.activeTool == m_Tool;
            if (!active && !m_LastPushedToolActive)
                return;

            float now = UnityEngine.Time.unscaledTime;
            if (active != m_LastPushedToolActive || now >= m_NextUiSyncTime)
            {
                m_NextUiSyncTime = now + 0.35f;
                // Follows the game language while the panel setting is Auto.
                m_UiLanguageBinding.Update((int)UiText.Effective);
                PushImmediateUiState();
            }
        }

        public void ToggleTool()
        {
            if (m_ToolSystem.activeTool == m_Tool)
                m_Tool.DeactivateTool();
            else
                m_Tool.OpenBoards();
            PushImmediateUiState();
        }

        // Explicit per-file import. No watcher, background I/O, or change to the selected sign.
        private ValueBinding<string> m_TemplateInbox;
        private void BindTemplates()
        {
            AddBinding(m_TemplateInbox = new ValueBinding<string>(kGroup, "templateInbox", "{}"));
            AddBinding(StepTrigger("listTemplates", () => TemplateAction("list")));
            AddBinding(StepTrigger("openTemplates", () => TemplateAction("open")));
            AddBinding(StepTrigger("exportTemplate", () => TemplateAction("export")));
            AddBinding(StepTrigger<string>("importTemplate", file => TemplateAction("import",file)));
        }

        private void TemplateAction(string action, string file = null)
        {
            var manager = m_RenderSystem.PresetManager;
            string result = "", error = "";
            string[] files = Array.Empty<string>();
            try
            {
                files = BoardTemplate.List(manager);
                if (action == "open")
                    Process.Start(new ProcessStartInfo { FileName = BoardTemplate.Folder(manager), UseShellExecute = true });
                else if (action == "export")
                {
                    result = BoardTemplate.Export(manager,GetActiveOrSelectedStyle());
                    files = BoardTemplate.List(manager);
                }
                else if (action == "import")
                {
                    result = BoardTemplate.Import(manager,file);
                    PushAssetLists();
                }
            }
            catch (Newtonsoft.Json.JsonReaderException ex) { error = "JSON · L" + ex.LineNumber; }
            catch (FormatException ex) { error = ex.Message; }
            catch (Exception ex)
            {
                error = ex is System.IO.IOException || ex is UnauthorizedAccessException ? "I/O" : "JSON";
                Mod.log.Warn($"Template {action}: {ex.GetType().Name}");
            }
            m_TemplateInbox.Update(Newtonsoft.Json.JsonConvert.SerializeObject(new { action, result, error, files }));
        }

        public static void OpenAssetsFolder()
        {
            try
            {
                ModDataPaths.EnsureDirectoriesExist();
                Process.Start(new ProcessStartInfo
                {
                    FileName = ModDataPaths.RootDir,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                Mod.log.Warn($"Failed to open DynamicBoard folder: {ex.Message}");
            }
        }

        private SignStyleData GetActiveOrSelectedStyle()
        {
            var e = m_Tool.SelectedSign;
            if (!m_Tool.ValidSign(e)) return m_Tool.PendingStyle;
            var style = EntityManager.GetComponentData<SignStyleData>(e);
            if (m_Tool.Flow.Placing && m_Tool.PlacingKind == SignMode.StreetFingerpost)
                style.StreetArmShape = m_Tool.MovingStreetShape;
            return style;
        }

        // A street preset is a palette and an arm layout. Apply both in one
        // edit, leaving the current physical shape and typography alone.
        private static SignStyleData StreetPreset(SignStyleData current, SignStyleData preset)
        {
            current.BackgroundColor = preset.BackgroundColor;
            current.PrimaryTextColor = preset.PrimaryTextColor;
            current.SecondaryTextColor = preset.SecondaryTextColor;
            current.FrameColor = preset.FrameColor;
            current.AccentColor = preset.AccentColor;
            current.HeaderBgColor = preset.HeaderBgColor;
            current.HeaderTextColor = preset.HeaderTextColor;
            current.ScrollBgColor = preset.ScrollBgColor;
            current.ScrollTextColor = preset.ScrollTextColor;
            current.StreetLayout = preset.StreetLayout;
            return current;
        }

        private delegate void ModifyDataDelegate(ref DynamicSignData data, ref Game.Objects.Transform transform);

        private void ModifySelectedStyle(Func<SignStyleData, SignStyleData> mutator, bool infoOnly = false)
        {
            Entity e = m_Tool.SelectedSign;
            if (e == Entity.Null || !EntityManager.Exists(e) || !EntityManager.HasComponent<SignStyleData>(e))
                return;

            var data = EntityManager.GetComponentData<DynamicSignData>(e);
            if (infoOnly && data.Mode != SignMode.TransitInfoBoard) return;
            var style = EntityManager.GetComponentData<SignStyleData>(e);
            var oldLayout = style.LayoutPreset;
            style = mutator(style);
            EntityManager.SetComponentData(e, style);
            if (oldLayout != style.LayoutPreset && !EntityManager.HasComponent<SignLogicDirtyTag>(e))
                EntityManager.AddComponent<SignLogicDirtyTag>(e);

            data.ContentRevision++;
            EntityManager.SetComponentData(e, data);

            if (data.Mode == SignMode.StreetFingerpost)
                m_RenderSystem.PresetManager.LastUsedStreetStyle = style;
            else
                m_RenderSystem.PresetManager.LastUsedInfoBoardStyle = style;

            if (!EntityManager.HasComponent<SignDirtyTag>(e))
                EntityManager.AddComponent<SignDirtyTag>(e);

            PushImmediateUiState();
        }

        private void ModifySelectedData(ModifyDataDelegate mutator)
        {
            Entity e = m_Tool.SelectedSign;
            if (e == Entity.Null || !EntityManager.Exists(e) || !EntityManager.HasComponent<DynamicSignData>(e))
                return;

            var data = EntityManager.GetComponentData<DynamicSignData>(e);
            var tf = EntityManager.GetComponentData<Game.Objects.Transform>(e);
            var previousMount = data.Mount;
            mutator(ref data, ref tf);
            data.WallWidthCm = data.EffectiveWidth;
            if (previousMount != data.Mount) data.SupportExtension = 0f;
            else if (data.SupportExtension < 0f)
            {
                var framed = EntityManager.GetComponentData<SignStyleData>(e).ShowFrame != 0;
                data.SupportExtension = Mathf.Max(data.SupportExtension, MinimalistMeshBuilder.MinSupportExtension(
                    data.Mode, data.Size, data.Mount, framed, tf.m_Rotation, data.SurfaceNormal));
            }
            data.ContentRevision++;

            EntityManager.SetComponentData(e, data);
            EntityManager.SetComponentData(e, tf);

            if (data.Mode == SignMode.StreetFingerpost)
                m_StreetSystem.ForceRefreshSign(e);
            else
                m_TransitSystem.ForceRefreshBoard(e, refreshCandidatesNow: false);

            PushImmediateUiState();
        }

        // Shared by the preset list and the current style in step 3.
        // Never include a local image path or load an image for a thumbnail.
        private static string CoverFields(SignStyleData style)
        {
            return $"\"layoutPreset\":{(int)style.LayoutPreset},\"streetLayout\":{style.StreetLayout}," +
                $"\"accentColor\":\"{ToHexColor(style.AccentColor)}\",\"headerTextColor\":\"{ToHexColor(style.HeaderTextColor)}\"," +
                $"\"secondaryColor\":\"{ToHexColor(style.SecondaryTextColor)}\",\"frameColor\":\"{ToHexColor(style.FrameColor)}\"," +
                $"\"alternateRows\":{Flag(style.AlternateRows == 1)},\"oddRowColor\":\"{ToHexColor(style.RowBackground(0))}\"," +
                $"\"evenRowColor\":\"{ToHexColor(style.RowBackground(1))}\",\"scrollBgColor\":\"{ToHexColor(style.ScrollBgColor)}\"," +
                $"\"scrollTextColor\":\"{ToHexColor(style.ScrollTextColor)}\",\"enableScrollZone\":{Flag(style.EnableScrollZone != 0)}," +
                $"\"playbackMode\":{style.PlaybackMode},\"bgMode\":{(int)style.BackgroundMode}";
        }

        private void PushAssetLists()
        {
            m_AvailableFontsJsonBinding.Update(SerializeStringList(m_RenderSystem.FontManager.AvailableFontNames));
            m_AvailableBgsJsonBinding.Update(SerializeStringList(BoardInput.BackgroundNames(m_RenderSystem.PngManager.AvailableBackgrounds)));

            var sb = new StringBuilder();
            sb.Append('[');
            var presets = m_RenderSystem.PresetManager.Presets;
            for (int i = 0; i < presets.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append('{');
                sb.Append($"\"name\":\"{EscapeJson(presets[i].Name)}\",");
                var style = presets[i].Style;
                string layout = SignLogicHelpers.EffectivePanelLayout(style.LayoutPreset, style.PanelLayout.ToString());
                sb.Append($"\"category\":\"{(layout.Length==0 ? "" : layout.Substring(0,1))}\",");
                sb.Append($"\"isBuiltIn\":{(presets[i].IsBuiltIn ? "true" : "false")},");
                sb.Append($"\"bg\":\"{ToHexColor(style.BackgroundColor)}\",");
                sb.Append($"\"header\":\"{ToHexColor(style.HeaderBgColor)}\",");
                sb.Append($"\"text\":\"{ToHexColor(style.PrimaryTextColor)}\",");
                sb.Append(CoverFields(style));
                sb.Append('}');
            }
            sb.Append(']');
            m_AvailablePresetsJsonBinding.Update(sb.ToString());
        }

        private void Feedback(string text, bool error = false) =>
            m_Tool.Flow.SetFeedback(text, error, UnityEngine.Time.unscaledTime);

        private void PushImmediateUiState()
        {
            bool active = m_ToolSystem != null && m_ToolSystem.activeTool == m_Tool;
            if (m_Tool.ChangingStep) return;
            if (active && !m_Tool.EnsureSelection()) return;
            if (!active) m_Ticket = null;
            m_Tool.Flow.RefreshFeedback(UnityEngine.Time.unscaledTime,
                !active || m_LastVisit != m_Tool.Revision || m_LastSession != m_Tool.Session);
            RememberVisit();
            var style = GetActiveOrSelectedStyle();
            m_FlowJson.Update(FlowJson(style));
            m_DraftBinding.Update(m_Tool.DraftValues);
            m_LastPushedToolActive = active;
            m_IsToolActiveBinding.Update(active);
            m_PlacementSizeBinding.Update((int)m_Tool.PlacementBoardSize);
            m_PlacementWidthBinding.Update(m_Tool.PlacementWallWidthCm);
            m_PlacementMountBinding.Update((int)SignLogicHelpers.NormalizeMountForSize(m_Tool.PlacementBoardSize, m_Tool.PlacementMountType));
            m_SnapRoadEdgeBinding.Update(m_Tool.SnapToRoadEdge);
            m_AllowAnarchyBinding.Update(m_Tool.AllowAnarchyInterior);
            m_UndergroundBinding.Update(m_Tool.requireUnderground);
            m_PreviewElevationBinding.Update(m_Tool.PreviewElevationOffset);
            m_AppearanceJsonBinding.Update(SignLogicHelpers.BuildAppearanceJson(style));
            m_SelectedSignJsonBinding.Update(BuildSelectedSignJson());
            UpdateEditorPreview(active);
        }

        // An intervening reorder or demolition can change a tier before a UI event arrives.
        private static string StreetArmKey(Entity sign, Entity target)
            => $"{sign.Index}:{sign.Version}/{target.Index}:{target.Version}";

        private int FindStreetArm(string key) => FindStreetArm(m_Tool.SelectedSign, key);

        private int FindStreetArm(Entity sign, string key)
        {
            if (sign == Entity.Null || !EntityManager.Exists(sign) ||
                EntityManager.HasComponent<Game.Common.Deleted>(sign) ||
                !EntityManager.HasBuffer<StreetSignTarget>(sign)) return -1;

            var targets = EntityManager.GetBuffer<StreetSignTarget>(sign, true);
            for (int i = 0; i < targets.Length; i++)
            {
                var target = targets[i].TargetEntity;
                if (key == StreetArmKey(sign, target) && EntityManager.Exists(target) &&
                    !EntityManager.HasComponent<Game.Common.Deleted>(target)) return i;
            }
            return -1;
        }

        private string BuildSelectedSignJson()
        {
            Entity e = m_Tool.SelectedSign;
            if (!m_Tool.ValidSign(e)) return "null";

            var data = EntityManager.GetComponentData<DynamicSignData>(e);
            var style = EntityManager.GetComponentData<SignStyleData>(e);

            MountType normalizedMount = data.Mode == SignMode.TransitInfoBoard
                ? SignLogicHelpers.NormalizeMountForSize(data.Size, data.Mount)
                : data.Mount;

            int rowCount = 0;
            ResolvedInfoBoardState boardState = null;
            if (data.Mode == SignMode.TransitInfoBoard)
            {
                m_TransitSystem.TryGetResolvedState(e, out boardState);
                rowCount = boardState?.Rows.Count ?? 0;
            }

            var profile=DynamicTextureBaker.StationProfile(data.Size,boardState?.Rows);
            string panel=SignLogicHelpers.EffectivePanelLayout(style.LayoutPreset, style.PanelLayout.ToString());
            bool autoSingle=panel.StartsWith("A:",StringComparison.Ordinal) && profile.single;
            int slots=autoSingle ? 1 : SignLogicHelpers.PanelSlots(data.Size,panel);
            RowPlanResult rowPlan = DynamicTextureBaker.PlanVisibleRows(
                data.Size, boardState?.Rows, boardState?.HasBoundStop == true, style.LayoutPreset,
                style.FixedRowCount, style.EnableScrollZone != 0, 0, slots, out int[] order);
            int maxAllowedFixed = SignLogicHelpers.GetMaxAllowedFixedRows(data.Size, rowCount, style.EnableScrollZone != 0, slots);

            SignLogicHelpers.SignAppearanceData appearance = SignLogicHelpers.ExtractNormalizedAppearance(style);

            var sb = new StringBuilder(1536);
            sb.Append('{');
            sb.Append($"\"entityIndex\":{e.Index},");
            sb.Append($"\"entityVersion\":{e.Version},");
            sb.Append($"\"supportExtension\":{data.SupportExtension.ToString("0.00", CultureInfo.InvariantCulture)},");
            sb.Append($"\"mode\":{(int)data.Mode},");
            sb.Append($"\"size\":{(int)data.Size},");
            sb.Append($"\"wallWidthCm\":{data.EffectiveWidth},");
            sb.Append($"\"mount\":{(int)normalizedMount},");
            sb.Append($"\"streetShape\":{(int)appearance.StreetShape},");
            sb.Append($"\"panelShape\":{(int)appearance.PanelShape},");
            sb.Append($"\"showFrame\":{(appearance.ShowFrame ? "true" : "false")},");
            sb.Append($"\"standStyle\":{(int)appearance.StandStyle},");
            sb.Append($"\"elevationOffset\":{data.ElevationOffset.ToString("0.00", CultureInfo.InvariantCulture)},");
            sb.Append($"\"font\":\"{EscapeJson(string.IsNullOrEmpty(style.FontName.ToString()) ? "Default" : style.FontName.ToString())}\",");
            sb.Append($"\"bgMode\":{(int)style.BackgroundMode},");
            sb.Append($"\"pngFitMode\":{(int)style.PngFitMode},");
            sb.Append($"\"bgPng\":\"{EscapeJson(style.BackgroundPngName.ToString())}\",");
            sb.Append($"\"overlayAlpha\":{style.BackgroundOverlayAlpha.ToString("0.00", CultureInfo.InvariantCulture)},");
            sb.Append($"\"bgColor\":\"{ToHexColor(style.BackgroundColor)}\",");
            if (data.Mode == SignMode.TransitInfoBoard)
            {
                sb.Append($"\"clockOptions\":{style.ClockOptions},\"clockColor\":\"{ToHexColor(style.ClockColor.a==0 ? style.HeaderTextColor : style.ClockColor)}\",");
                sb.Append($"\"alternateRows\":{(style.AlternateRows == 1 ? "true" : "false")},");
                sb.Append($"\"oddRowColor\":\"{ToHexColor(style.RowBackground(0))}\",");
                sb.Append($"\"evenRowColor\":\"{ToHexColor(style.RowBackground(1))}\",");
            }
            sb.Append($"\"primaryColor\":\"{ToHexColor(style.PrimaryTextColor)}\",");
            sb.Append($"\"secondaryColor\":\"{ToHexColor(style.SecondaryTextColor)}\",");
            sb.Append($"\"frameColor\":\"{ToHexColor(style.FrameColor)}\",");
            sb.Append($"\"frameFinish\":{(int)style.FrameFinish},");
            sb.Append($"\"pattern\":{(int)style.Pattern},");
            sb.Append($"\"scrollPattern\":{(int)style.ScrollPattern},");
            sb.Append($"\"streetLayout\":{style.StreetLayout},");
            sb.Append($"\"textScale\":{style.EffectiveTextScale},\"textAlign\":{style.TextAlign},\"textFlags\":{style.TextFlags & BoardText.StyleFlagsMask},\"boardLanguage\":{BoardText.PackFlags(0, style.TextFlags >> BoardText.LanguageShift) >> BoardText.LanguageShift},");
            sb.Append($"\"overflowMode\":{style.OverflowMode},");
            sb.Append($"\"playbackMode\":{style.PlaybackMode},");
            sb.Append($"\"pageSpeed\":{style.PageSpeed},");
            sb.Append($"\"poster1\":\"{EscapeJson(style.Poster1.ToString())}\",");
            sb.Append($"\"poster2\":\"{EscapeJson(style.Poster2.ToString())}\",");
            sb.Append($"\"autoSingle\":{(profile.single?"true":"false")},\"stationProfile\":\"{profile.label}\",");
            sb.Append($"\"panelLayout\":\"{style.PanelLayout}\",");
            sb.Append($"\"ads\":[\"{EscapeJson(style.Ad1.ToString())}\",\"{EscapeJson(style.Ad2.ToString())}\",\"{EscapeJson(style.Ad3.ToString())}\"],");
            sb.Append($"\"poster3\":\"{EscapeJson(style.Poster3.ToString())}\",");
            sb.Append($"\"layoutPreset\":{(int)style.LayoutPreset},");
            sb.Append($"\"headerBgColor\":\"{ToHexColor(style.HeaderBgColor)}\",");
            sb.Append($"\"headerTextColor\":\"{ToHexColor(style.HeaderTextColor)}\",");
            sb.Append($"\"accentColor\":\"{ToHexColor(style.AccentColor)}\",");
            sb.Append($"\"scrollBgColor\":\"{ToHexColor(style.ScrollBgColor)}\",");
            sb.Append($"\"scrollTextColor\":\"{ToHexColor(style.ScrollTextColor)}\",");
            sb.Append($"\"fixedRowCount\":{style.FixedRowCount},");
            sb.Append($"\"effectiveFixedRows\":{rowPlan.EffectiveFixedSlots},");
            sb.Append($"\"linePages\":{rowPlan.TotalPages},");
            sb.Append($"\"previewSlots\":{rowPlan.MaxSlots},");
            sb.Append($"\"lightBackground\":{(SignLogicHelpers.ComputeRelativeLuminance(style.BackgroundColor) > .35f ? "true" : "false")},");
            sb.Append($"\"maxFixedRows\":{maxAllowedFixed},");
            sb.Append($"\"enableScrollZone\":{(style.EnableScrollZone != 0 ? "true" : "false")},");
            sb.Append($"\"headerSubtitle\":\"{EscapeJson(style.HeaderSubtitle.ToString())}\",");
            sb.Append($"\"scrollNotice\":\"{EscapeJson(style.ScrollNoticeText.ToString())}\",");
            sb.Append($"\"emissive\":{style.EmissiveIntensity.ToString("0.00", CultureInfo.InvariantCulture)},");

            // Street targets (DB-13: isOutOfRange; DB-14: customLabel, distanceColor)
            sb.Append("\"targets\":[");
            if (data.Mode == SignMode.StreetFingerpost &&
                m_StreetSystem.TryGetResolvedArms(e, out List<ResolvedFingerpostArm> arms))
            {
                for (int i = 0; i < arms.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    var a = arms[i];
                    sb.Append('{');
                    sb.Append($"\"armKey\":\"{StreetArmKey(e, a.TargetEntity)}\",");
                    sb.Append($"\"tier\":{a.TierIndex},");
                    sb.Append($"\"directionMode\":{(int)a.DirectionMode},");
                    sb.Append($"\"dirLabel\":\"{EscapeJson(a.DirectionLabel)}\",");
                    sb.Append($"\"name\":\"{EscapeJson(a.DisplayName)}\",");
                    sb.Append($"\"customLabel\":\"{EscapeJson(a.CustomLabel)}\",");
                    sb.Append($"\"distance\":\"{EscapeJson(a.DistanceText)}\",");
                    sb.Append($"\"straightDistance\":\"{EscapeJson(a.StraightDistanceText)}\",");
                    sb.Append($"\"isRoadDistance\":{(a.IsRoadDistance ? "true" : "false")},");
                    sb.Append($"\"isOutOfRange\":{(a.IsOutOfRange ? "true" : "false")},");
                    sb.Append($"\"useCustom\":{(a.UseCustomStyle ? "true" : "false")},");
                    sb.Append($"\"bgColor\":\"{ToHexColor(a.BgColor)}\",");
                    sb.Append($"\"textColor\":\"{ToHexColor(a.TextColor)}\",");
                    sb.Append($"\"distanceColor\":\"{ToHexColor(a.DistanceColor)}\",");
                    sb.Append($"\"pattern\":{(int)a.Pattern}");
                    sb.Append('}');
                }
            }
            sb.Append("],");

            // Info board state (DB-03: entityIndex/entityVersion/snapshotVersion; DB-08: routeIndex/routeVersion/hasCustomOverride)
            if (data.Mode == SignMode.TransitInfoBoard && EntityManager.HasComponent<InfoBoardBinding>(e))
            {
                var binding = EntityManager.GetComponentData<InfoBoardBinding>(e);

                sb.Append("\"infoBoard\":{");
                sb.Append($"\"hasBoundStop\":{(boardState != null && boardState.HasBoundStop ? "true" : "false")},");
                sb.Append($"\"isAutoMode\":{(binding.DisplayAllStops != 0 ? "true" : "false")},");
                sb.Append($"\"stationName\":\"{EscapeJson(boardState?.StationName ?? string.Empty)}\",");
                sb.Append($"\"emptyPrompt\":\"{EscapeJson(BoardText.Get(boardState?.EmptyPrompt ?? string.Empty, UiText.Effective))}\",");
                sb.Append($"\"customStationName\":\"{EscapeJson(binding.CustomStationName.ToString())}\",");
                sb.Append($"\"transportMask\":{(int)binding.TransportMask},");
                sb.Append($"\"stopCount\":{(boardState?.CandidateStops.Count ?? 0)},");
                sb.Append($"\"candidateSnapshotVersion\":{(boardState?.CandidateSnapshotVersion ?? 0)},");

                sb.Append("\"boundTargets\":[");
                if (boardState != null)
                {
                    for (int i = 0; i < boardState.BoundTargets.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        var bt = boardState.BoundTargets[i];
                        sb.Append('{');
                        sb.Append($"\"entityIndex\":{bt.Entity.Index},");
                        sb.Append($"\"entityVersion\":{bt.Entity.Version},");
                        sb.Append($"\"name\":\"{EscapeJson(bt.Name)}\",");
                        sb.Append($"\"kind\":\"{EscapeJson(bt.KindLabel)}\",");
                        sb.Append($"\"dist\":\"{EscapeJson(bt.DistanceText)}\",");
                        sb.Append($"\"noMatchingPlatform\":{(bt.NoMatchingPlatform ? "true" : "false")},");
                        sb.Append($"\"routes\":{bt.RouteCount}");
                        sb.Append('}');
                    }
                }
                sb.Append("],");

                sb.Append("\"nearbyCandidates\":[");
                if (boardState != null)
                {
                    for (int i = 0; i < boardState.NearbyCandidates.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        var nc = boardState.NearbyCandidates[i];
                        sb.Append('{');
                        sb.Append($"\"entityIndex\":{nc.Entity.Index},");
                        sb.Append($"\"entityVersion\":{nc.Entity.Version},");
                        sb.Append($"\"name\":\"{EscapeJson(nc.Name)}\",");
                        sb.Append($"\"kind\":\"{EscapeJson(nc.KindLabel)}\",");
                        sb.Append($"\"dist\":\"{EscapeJson(nc.DistanceText)}\",");
                        sb.Append($"\"routes\":{nc.RouteCount},");
                        sb.Append($"\"isBound\":{(nc.IsBound ? "true" : "false")}");
                        sb.Append('}');
                    }
                }
                sb.Append("],");

                sb.Append("\"rows\":[");
                if (boardState != null)
                {
                    // Keep the editor's leading rows in sync with the physical sign, including deferred directions.
                    for (int i = 0; i < boardState.Rows.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        var r = boardState.Rows[order == null ? i : order[i]];
                        sb.Append('{');
                        sb.Append($"\"routeIndex\":{r.RouteEntityIndex},");
                        sb.Append($"\"routeVersion\":{r.RouteEntityVersion},");
                        sb.Append($"\"hasCustomOverride\":{(r.HasCustomOverride ? "true" : "false")},");
                        sb.Append($"\"line\":\"{EscapeJson(r.LineNumber)}\",");
                        sb.Append($"\"color\":\"{ToHexColor(r.LineColor)}\",");
                        sb.Append($"\"dest\":\"{EscapeJson(r.OriginDestination)}\",");
                        sb.Append($"\"passed\":\"{EscapeJson(r.Passed ?? "")}\",\"upcoming\":\"{EscapeJson(r.Upcoming ?? "")}\",");
                        if (r.PortraitNext != null)
                            sb.Append($"\"portraitNext\":\"{EscapeJson(r.PortraitNext)}\",");
                        if (r.PortraitWait != null)
                        {
                            sb.Append($"\"portraitDest\":\"{EscapeJson(r.PortraitDest ?? "")}\",");
                            sb.Append($"\"portraitStatus\":\"{EscapeJson(r.PortraitStatus ?? "")}\",");
                            sb.Append($"\"portraitWait\":\"{EscapeJson(r.PortraitWait ?? "")}\",");
                        }
                        sb.Append($"\"status\":\"{EscapeJson(r.StatusText)}\"");
                        sb.Append('}');
                    }
                }
                sb.Append("]}");
            }
            else
            {
                sb.Append("\"infoBoard\":null");
            }

            sb.Append('}');
            return sb.ToString();
        }

        private static string SerializeStringList(IReadOnlyList<string> list)
        {
            var sb = new StringBuilder();
            sb.Append('[');
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append('"').Append(EscapeJson(list[i] ?? string.Empty)).Append('"');
            }
            sb.Append(']');
            return sb.ToString();
        }

        private static string EscapeJson(string s) => BoardInput.Escape(s);

        private static string ToHexColor(Color32 c) => $"#{c.r:X2}{c.g:X2}{c.b:X2}";

        private static bool TryParseHexColor(string hex, out Color32 color)
        {
            color = default;
            if (string.IsNullOrWhiteSpace(hex)) return false;
            string s = hex.Trim().TrimStart('#');
            if (s.Length != 6) return false;
            if (byte.TryParse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte r) &&
                byte.TryParse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte g) &&
                byte.TryParse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
            {
                color = new Color32(r, g, b, 255);
                return true;
            }
            return false;
        }
    }
}
