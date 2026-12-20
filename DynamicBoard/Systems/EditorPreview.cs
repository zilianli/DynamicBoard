using System;
using System.Collections.Generic;
using Colossal.UI.Binding;
using DynamicBoard.Components;
using DynamicBoard.Core;
using DynamicBoard.Rendering;
using Unity.Entities;
using UnityEngine;

namespace DynamicBoard.Systems
{
    public partial class SignRenderSystem
    {
        internal DateTime PreviewTime => m_TextureBaker.GameTime;
        internal int PreviewAssets => m_AssetGeneration;

        internal Texture2D PreviewScreen(Entity entity, uint revision, out int page, out int ad, out long clock)
        {
            page = ad = 0; clock = 0;
            if (!m_RenderCaches.TryGetValue(entity, out var cache) || cache.BakedRevision != revision ||
                cache.BakedAssetGeneration != m_AssetGeneration || !cache.InfoBoardTexture) return null;
            clock = cache.Clock.Stamp;
            page = cache.Page;
            ad = cache.AdIndex;
            return cache.InfoBoardTexture;
        }
    }

    public partial class DynamicBoardUISystem
    {
        // Keep binary data out of the regularly refreshed inspector JSON. A snapshot
        // follows content/page changes, never the animation clock or camera position.
        private ValueBinding<string> m_PreviewImages;
        private int m_PreviewRequest = -1;
        private (Entity sign, uint revision, int assets, int page, int ad, long clock) m_PreviewKey;
        private DynamicTextureBaker m_EditorBaker;

        private void BindEditorPreview()
        {
            AddBinding(m_PreviewImages = new ValueBinding<string>(kGroup, "previewImages", "[]"));
            AddBinding(new TriggerBinding<int>(kGroup, "previewSign", index => {
                m_PreviewRequest = index;
                UpdateEditorPreview(m_ToolSystem.activeTool == m_Tool);
            }));
        }

        private void UpdateEditorPreview(bool active)
        {
            var e = m_Tool.SelectedSign;
            if (!active || e == Entity.Null || e.Index != m_PreviewRequest ||
                !EntityManager.HasComponent<DynamicSignData>(e) || !EntityManager.HasComponent<SignStyleData>(e) ||
                EntityManager.HasComponent<Game.Common.Deleted>(e))
            {
                if (m_PreviewKey.sign != Entity.Null)
                {
                    m_EditorBaker?.ClearWorkBuffers();
                    m_EditorBaker = null;
                    m_PreviewKey = default;
                    m_PreviewImages.Update("[]");
                }
                return;
            }

            var data = EntityManager.GetComponentData<DynamicSignData>(e);
            var screen = m_RenderSystem.PreviewScreen(e, data.ContentRevision, out int page, out int ad, out long clock);
            if (!screen && data.Mode == SignMode.TransitInfoBoard &&
                EntityManager.GetComponentData<SignStyleData>(e).ClockMode != 0)
                clock = m_RenderSystem.PreviewTime.Ticks / TimeSpan.TicksPerMinute;
            var key = (e, data.ContentRevision, m_RenderSystem.PreviewAssets, page, ad, clock);
            if (m_PreviewKey.Equals(key)) return;
            if (m_PreviewKey.assets != m_RenderSystem.PreviewAssets) m_EditorBaker?.ClearPngBackgroundCache();
            m_PreviewKey = key;
            try
            {
                var images = new List<string> { e.Index.ToString() };
                if (screen)
                {
                    images.Add(EncodePreview(screen.GetPixels32(1), screen.width / 2, screen.height / 2));
                }
                else
                {
                    // Far signs have no screen texture. Do not promote them into the
                    // live render queue or advance the simulation's reading history.
                    var style = EntityManager.GetComponentData<SignStyleData>(e);
                    var baker = m_EditorBaker ??= new DynamicTextureBaker(m_RenderSystem.FontManager, m_RenderSystem.PngManager);
                    baker.GameTime = m_RenderSystem.PreviewTime;
                    baker.PixelSink = (pixels, w, h) => images.Add(EncodePreview(pixels, w, h));
                    if (data.Mode == SignMode.TransitInfoBoard)
                    {
                        m_TransitSystem.TryGetResolvedState(e, out var state);
                        baker.BakeInfoBoard(state?.StationName ?? "动态信息板", state?.Rows, state?.HasBoundStop ?? false,
                            data.Size, style, roundedCorners: SignLogicHelpers.UsesRoundedPanelCorners(data.Size, data.Mount, style.PanelShape),
                            emptyPrompt: state?.EmptyPrompt);
                    }
                    else if (m_StreetSystem.TryGetResolvedArms(e, out var arms))
                    {
                        foreach (var a in arms)
                        {
                            if (a.IsOutOfRange) { images.Add(""); continue; }
                            baker.BakeFingerpostArm(a.DisplayName, a.DistanceText, true, style, new ArmVisualOverride {
                                UseCustomStyle = a.UseCustomStyle, BgColor = a.BgColor, TextColor = a.TextColor,
                                DistanceColor = a.DistanceColor, Pattern = a.Pattern
                            });
                        }
                    }
                }
                m_PreviewImages.Update(SerializeStringList(images));
            }
            catch (Exception ex)
            {
                m_PreviewImages.Update("[]");
                Mod.log.Warn($"Editor preview unavailable: {ex.Message}");
            }
            finally
            {
                if (m_EditorBaker != null) m_EditorBaker.PixelSink = null;
            }
        }

        private static string EncodePreview(Color32[] pixels, int w, int h)
        {
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try
            {
                texture.SetPixels32(pixels);
                return "data:image/png;base64," + Convert.ToBase64String(texture.EncodeToPNG());
            }
            finally { UnityEngine.Object.Destroy(texture); }
        }
    }
}
