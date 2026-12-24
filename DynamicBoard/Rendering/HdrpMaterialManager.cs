using DynamicBoard.Components;
using DynamicBoard.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace DynamicBoard.Rendering
{
    /// <summary>
    /// Creates and manages opaque HDRP materials for DynamicBoard frames, poles, and screens.
    ///
    /// Why opaque HDRP/Unlit (ForwardOnly + DepthForwardOnly) is used in Cities: Skylines II:
    /// CS2 uses a custom deferred GBuffer / decal / temporal pipeline where stock Unity HDRP/Lit (GBuffer + DepthOnly)
    /// exhibited severe semi-transparent bleed-through of background building walls, tiles, and station interiors.
    /// Opaque HDRP/Unlit (ForwardOnly + DepthForwardOnly, renderQueue=2000, ZWrite=1) substantially reduces
    /// that interior/GBuffer bleed-through, though it does not guarantee zero bleed-through in every scene
    /// (for example, faint distant road markings can still bleed faintly onto dark faces at specific camera angles,
    /// and disabling DepthForwardOnly or moving to queue 2501/3100 worsens it).
    /// Note: HDRP/Unlit exposes DepthForwardOnly (not DepthOnly; DepthOnly belongs to HDRP/Lit), and
    /// Material.GetShaderPassEnabled can report True for absent passes unless paired with Material.FindPass >= 0.
    ///
    /// Frame Matte (磨砂) vs Glossy (反光) finishes are rendered using procedural metallic shading textures
    /// mapped onto _UnlitColorMap and tinted by _UnlitColor.
    /// </summary>
    public sealed class HdrpMaterialManager
    {
        private Shader m_UnlitShader;
        private Shader m_FallbackLitShader;

        private Material m_FrameMaterialTemplate;
        private Material m_ScreenMaterialTemplate;
        private Material m_PreviewMaterial;
        private Material m_FallbackScreenMaterial;

        private Texture2D m_MatteFinishTexture;
        private Texture2D m_GlossyFinishTexture;
        private Texture2D m_WhiteTexture;

        private static readonly int s_UnlitColorId = Shader.PropertyToID("_UnlitColor");
        private static readonly int s_UnlitColorMapId = Shader.PropertyToID("_UnlitColorMap");
        private static readonly int s_BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int s_BaseColorMapId = Shader.PropertyToID("_BaseColorMap");

        public Material FrameMaterialTemplate => m_FrameMaterialTemplate;
        public Material ScreenMaterialTemplate => m_ScreenMaterialTemplate;
        public Material PreviewMaterial => m_PreviewMaterial;
        public Material FallbackScreenMaterial => m_FallbackScreenMaterial;
        public bool IsReady => m_FrameMaterialTemplate != null && m_ScreenMaterialTemplate != null;

        public bool EnsureInitialized()
        {
            if (IsReady)
                return true;

            m_UnlitShader = FindShaderByName("HDRP/Unlit");
            m_FallbackLitShader = FindShaderByName("HDRP/Lit");

            Shader primaryShader = m_UnlitShader != null ? m_UnlitShader : m_FallbackLitShader;
            if (primaryShader == null)
                return false;

            bool usingUnlit = m_UnlitShader != null;

            m_MatteFinishTexture = CreateProceduralFinishTexture(glossy: false);
            m_GlossyFinishTexture = CreateProceduralFinishTexture(glossy: true);
            m_WhiteTexture = CreateSolidWhiteTexture();

            m_FrameMaterialTemplate = new Material(primaryShader)
            {
                name = "DynamicBoard_FrameTemplate"
            };
            ConfigureOpaqueMaterial(m_FrameMaterialTemplate, usingUnlit);
            ApplyFrameStyle(m_FrameMaterialTemplate, new Color(0.16f, 0.18f, 0.22f, 1f), FrameFinish.Matte);

            m_ScreenMaterialTemplate = new Material(primaryShader)
            {
                name = "DynamicBoard_ScreenTemplate"
            };
            ConfigureOpaqueMaterial(m_ScreenMaterialTemplate, usingUnlit);

            m_FallbackScreenMaterial = new Material(primaryShader)
            {
                name = "DynamicBoard_FallbackScreen"
            };
            ConfigureOpaqueMaterial(m_FallbackScreenMaterial, usingUnlit);
            SetFallbackScreenColor(new Color(0.08f, 0.10f, 0.14f, 1f));

            m_PreviewMaterial = new Material(primaryShader)
            {
                name = "DynamicBoard_PlacementPreview"
            };
            ConfigureOpaqueMaterial(m_PreviewMaterial, usingUnlit);
            SetPreviewColor(new Color(0.20f, 0.72f, 1.0f, 1.0f));

            string shadePass = FormatFirstExistingPass(m_ScreenMaterialTemplate, "ForwardOnly", "GBuffer", "Forward");
            string depthPass = FormatFirstExistingPass(m_ScreenMaterialTemplate, "DepthForwardOnly", "DepthOnly");
            string motionPass = FormatPassState(m_ScreenMaterialTemplate, "MotionVectors");
            string tBackPass = FormatPassState(m_ScreenMaterialTemplate, "TransparentBackface");
            string distPass = FormatPassState(m_ScreenMaterialTemplate, "DistortionVectors");

            Mod.log.Info(
                $"DynamicBoard HDRP materials initialized (shader={primaryShader.name}, q={m_ScreenMaterialTemplate.renderQueue}, " +
                $"shade={shadePass}, depth={depthPass}, motion={motionPass}, TBack={tBackPass}, Dist={distPass})");

            return true;
        }

        private static string FormatFirstExistingPass(Material mat, params string[] passNames)
        {
            if (mat == null || passNames == null)
                return "None:Missing";

            for (int i = 0; i < passNames.Length; i++)
            {
                string passName = passNames[i];
                if (mat.FindPass(passName) >= 0)
                    return $"{passName}:{mat.GetShaderPassEnabled(passName)}";
            }

            return "None:Missing";
        }

        private static string FormatPassState(Material mat, string passName)
        {
            if (mat == null || mat.FindPass(passName) < 0)
                return "Missing";

            return mat.GetShaderPassEnabled(passName).ToString();
        }

        private static Shader FindShaderByName(string shaderName)
        {
            Shader s = Shader.Find(shaderName);
            if (s != null)
                return s;

            foreach (Material mat in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (mat != null && mat.shader != null && mat.shader.name == shaderName)
                    return mat.shader;
            }
            return null;
        }

        public Material CreateFrameMaterialInstance()
        {
            bool usingUnlit = m_UnlitShader != null;
            var mat = new Material(m_FrameMaterialTemplate)
            {
                name = "DynamicBoard_FrameInstance"
            };
            ValidateOpaquePasses(mat, usingUnlit);
            return mat;
        }

        // Flat, unlit colour for the position handles.
        public Material CreateHandleMaterial(Color32 color)
        {
            var mat = new Material(m_PreviewMaterial) { name = "DynamicBoard_HandleInk" };
            mat.SetTexture(s_UnlitColorMapId, m_WhiteTexture);
            mat.SetColor(s_UnlitColorId, color);
            mat.SetColor(s_BaseColorId, color);
            return mat;
        }

        public Material CreateScreenMaterialInstance()
        {
            bool usingUnlit = m_UnlitShader != null;
            var mat = new Material(m_ScreenMaterialTemplate)
            {
                name = "DynamicBoard_ScreenInstance"
            };
            ValidateOpaquePasses(mat, usingUnlit);
            return mat;
        }

        // RenderMesh copies the overrides on submission. Keep frame and face colors independent.
        private readonly MaterialPropertyBlock m_FrameTint = new MaterialPropertyBlock();
        private readonly MaterialPropertyBlock m_FaceTint = new MaterialPropertyBlock();

        internal MaterialPropertyBlock SolidTint(Color color, bool frame)
        {
            var block = frame ? m_FrameTint : m_FaceTint;
            color.a = 1f;
            block.SetColor(s_UnlitColorId, color);
            block.SetColor(s_BaseColorId, color);
            return block;
        }

        public void SetFallbackScreenColor(Color color)
        {
            if (m_FallbackScreenMaterial == null)
                return;

            color.a = 1f;
            if (m_UnlitShader != null)
            {
                m_FallbackScreenMaterial.SetTexture(s_UnlitColorMapId, m_WhiteTexture);
                m_FallbackScreenMaterial.SetColor(s_UnlitColorId, color);
            }
            else
            {
                m_FallbackScreenMaterial.SetTexture(s_BaseColorMapId, m_WhiteTexture);
                m_FallbackScreenMaterial.SetColor(s_BaseColorId, color);
            }
        }

        public void SetPreviewColor(Color color)
        {
            if (m_PreviewMaterial == null)
                return;

            color.a = 1f;
            if (m_UnlitShader != null)
            {
                m_PreviewMaterial.SetTexture(s_UnlitColorMapId, m_MatteFinishTexture);
                m_PreviewMaterial.SetColor(s_UnlitColorId, color);
            }
            else
            {
                m_PreviewMaterial.SetColor(s_BaseColorId, color);
            }
        }

        public void ApplyFrameStyle(Material mat, Color baseColor, FrameFinish finish)
        {
            if (mat == null)
                return;

            baseColor.a = 1f;
            if (m_UnlitShader != null && mat.shader == m_UnlitShader)
            {
                Texture2D finishTex = finish == FrameFinish.Glossy ? m_GlossyFinishTexture : m_MatteFinishTexture;
                // Slightly boost glossy luminance so metallic specular sheen reads clearly on dark anodized frames
                Color tint = finish == FrameFinish.Glossy
                    ? Color.Lerp(baseColor, Color.white, 0.14f)
                    : baseColor;
                tint.a = 1f;

                mat.SetTexture(s_UnlitColorMapId, finishTex);
                mat.SetColor(s_UnlitColorId, tint);
            }
            else
            {
                mat.SetTexture(s_BaseColorMapId, m_WhiteTexture);
                mat.SetColor(s_BaseColorId, baseColor);
                mat.SetFloat("_Metallic", finish == FrameFinish.Glossy ? 0.80f : 0.18f);
                mat.SetFloat("_Smoothness", finish == FrameFinish.Glossy ? 0.84f : 0.22f);
            }
        }

        public void ApplyScreenTextureAndEmissive(ref Material mat, Texture2D tex, float emissiveIntensity)
        {
            if (tex == null)
                return;

            if (mat == null)
                mat = CreateScreenMaterialInstance();

            float intensity = Mathf.Clamp(emissiveIntensity, 0f, 1.0f);

            float brightness = SignLogicHelpers.ComputeScreenUnlitTint(intensity);
            float emissiveBoost = SignLogicHelpers.ComputeScreenEmissiveBoost(intensity);

            if (m_UnlitShader != null)
            {
                // DB-15 + RT-04 + Night calibration:
                // - LDR _UnlitColor [0.82 .. 1.00] preserves authored user colors without crushing 0% dark signs.
                // - Exposure-weighted (_EmissiveExposureWeight = 1.0) _EmissiveColorMap adds [0.00 .. 0.65]
                //   above 25% so 45% vs 100% has clear visual separation at night while staying bloom-safe at all EVs.
                mat.SetTexture(s_UnlitColorMapId, tex);
                mat.SetColor(s_UnlitColorId, new Color(brightness, brightness, brightness, 1f));
                mat.SetFloat("_EmissiveExposureWeight", 1.0f);
                mat.SetFloat("_UseEmissiveIntensity", 0f);
                if (emissiveBoost > 0.001f)
                {
                    mat.EnableKeyword("_EMISSIVE_COLOR_MAP");
                    mat.SetTexture("_EmissiveColorMap", tex);
                    mat.SetColor("_EmissiveColor", new Color(emissiveBoost, emissiveBoost, emissiveBoost, 1f));
                }
                else
                {
                    mat.DisableKeyword("_EMISSIVE_COLOR_MAP");
                    mat.SetTexture("_EmissiveColorMap", null);
                    mat.SetColor("_EmissiveColor", Color.black);
                }
            }
            else
            {
                mat.SetTexture(s_BaseColorMapId, tex);
                mat.SetColor(s_BaseColorId, new Color(brightness, brightness, brightness, 1f));
                mat.SetFloat("_EmissiveExposureWeight", 1.0f);
                if (emissiveBoost > 0.001f)
                {
                    mat.EnableKeyword("_EMISSIVE_COLOR_MAP");
                    mat.SetTexture("_EmissiveColorMap", tex);
                    mat.SetColor("_EmissiveColor", new Color(emissiveBoost, emissiveBoost, emissiveBoost, 1f));
                }
                else
                {
                    mat.DisableKeyword("_EMISSIVE_COLOR_MAP");
                    mat.SetTexture("_EmissiveColorMap", null);
                    mat.SetColor("_EmissiveColor", Color.black);
                }
            }
        }

        private static void ConfigureOpaqueMaterial(Material mat, bool isUnlit)
        {
            mat.SetFloat("_SurfaceType", 0f);
            mat.SetFloat("_BlendMode", 0f);
            mat.SetFloat("_AlphaCutoffEnable", 0f);
            mat.SetFloat("_DoubleSidedEnable", 0f);
            mat.SetFloat("_DistortionEnable", 0f);
            mat.SetFloat("_EnableFogOnTransparent", 0f);
            mat.SetFloat("_TransparentZWrite", 0f);
            mat.SetFloat("_TransparentBackfaceEnable", 0f);
            mat.SetFloat("_TransparentDepthPrepassEnable", 0f);
            mat.SetFloat("_TransparentDepthPostpassEnable", 0f);
            mat.SetFloat("_ZWrite", 1f);
            mat.SetFloat("_UseEmissiveIntensity", 0f);
            mat.SetFloat("_EmissiveExposureWeight", 1.0f);
            mat.SetColor("_EmissiveColor", Color.black);
            mat.SetTexture("_EmissiveColorMap", null);

            if (isUnlit)
            {
                mat.SetColor(s_UnlitColorId, Color.white);
            }
            else
            {
                mat.SetFloat("_SupportDecals", 0f);
                mat.SetFloat("_ReceivesSSR", 0f);
                mat.SetFloat("_ReceivesSSRTransparent", 0f);
                mat.SetColor(s_BaseColorId, Color.white);
            }

            ValidateOpaquePasses(mat, isUnlit);
        }

        private static void ValidateOpaquePasses(Material mat, bool isUnlit)
        {
            if (mat == null)
                return;

            HDMaterial.SetSurfaceType(mat, false);
            HDMaterial.SetAlphaClipping(mat, false);
            HDMaterial.ValidateMaterial(mat);

            mat.renderQueue = (int)RenderQueue.Geometry;
            mat.SetFloat("_SrcBlend", (float)BlendMode.One);
            mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
            mat.SetFloat("_AlphaSrcBlend", (float)BlendMode.One);
            mat.SetFloat("_AlphaDstBlend", (float)BlendMode.Zero);
            mat.SetFloat("_ZWrite", 1f);
            mat.SetFloat("_CullMode", (float)CullMode.Back);
            mat.SetFloat("_CullModeForward", (float)CullMode.Back);

            mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.DisableKeyword("_EMISSIVE_COLOR_MAP");
            mat.SetColor("_EmissiveColor", Color.black);
            mat.SetFloat("_EmissiveExposureWeight", 1.0f);

            mat.SetShaderPassEnabled("DistortionVectors", false);
            mat.SetShaderPassEnabled("TransparentBackface", false);
            mat.SetShaderPassEnabled("TransparentDepthPrepass", false);
            mat.SetShaderPassEnabled("TransparentDepthPostpass", false);

            if (!isUnlit)
            {
                mat.SetFloat("_SupportDecals", 0f);
                mat.EnableKeyword("_DISABLE_DECALS");
                mat.EnableKeyword("_DISABLE_SSR");
                mat.EnableKeyword("_DISABLE_SSR_TRANSPARENT");
            }
        }

        private static Texture2D CreateProceduralFinishTexture(bool glossy)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true, linear: false)
            {
                name = glossy ? "DynamicBoard_GlossyFinishTex" : "DynamicBoard_MatteFinishTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)(size - 1);
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)(size - 1);
                    float shade;
                    if (glossy)
                    {
                        // Sharp anisotropic metallic reflection band for Glossy (反光) finish
                        float diag = Mathf.Abs((u * 0.72f + v * 0.28f) - 0.34f);
                        float spec1 = Mathf.Exp(-diag * diag * 75f) * 0.58f;
                        float diag2 = Mathf.Abs((u * 0.72f + v * 0.28f) - 0.76f);
                        float spec2 = Mathf.Exp(-diag2 * diag2 * 40f) * 0.24f;
                        float baseGrad = Mathf.Lerp(0.56f, 0.76f, v);
                        shade = Mathf.Clamp01(baseGrad + spec1 + spec2);
                    }
                    else
                    {
                        // Subtle top-to-bottom anodized matte shading + micro-grain for Matte (磨砂) finish
                        float edgeBevel = 1f - 0.10f * Mathf.Abs(u - 0.5f) * 2f;
                        float topLight = Mathf.Lerp(0.84f, 1.00f, v);
                        float grain = ((((x * 37 + y * 17) ^ (x * 13)) & 7) - 3.5f) * 0.008f;
                        shade = Mathf.Clamp01(topLight * edgeBevel + grain);
                    }

                    byte c = (byte)Mathf.RoundToInt(shade * 255f);
                    pixels[y * size + x] = new Color32(c, c, c, 255);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            return tex;
        }

        private static Texture2D CreateSolidWhiteTexture()
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false, linear: false)
            {
                name = "DynamicBoard_SolidWhite",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Point
            };
            var w = new Color32(255, 255, 255, 255);
            tex.SetPixels32(new[] { w, w, w, w });
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return tex;
        }

        public void Dispose()
        {
            if (m_FrameMaterialTemplate != null) Object.Destroy(m_FrameMaterialTemplate);
            if (m_ScreenMaterialTemplate != null) Object.Destroy(m_ScreenMaterialTemplate);
            if (m_PreviewMaterial != null) Object.Destroy(m_PreviewMaterial);
            if (m_FallbackScreenMaterial != null) Object.Destroy(m_FallbackScreenMaterial);
            if (m_MatteFinishTexture != null) Object.Destroy(m_MatteFinishTexture);
            if (m_GlossyFinishTexture != null) Object.Destroy(m_GlossyFinishTexture);
            if (m_WhiteTexture != null) Object.Destroy(m_WhiteTexture);
            m_FrameMaterialTemplate = null;
            m_ScreenMaterialTemplate = null;
            m_PreviewMaterial = null;
            m_FallbackScreenMaterial = null;
            m_MatteFinishTexture = null;
            m_GlossyFinishTexture = null;
            m_WhiteTexture = null;
        }
    }
}
