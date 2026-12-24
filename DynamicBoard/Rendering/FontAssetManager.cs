using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using DynamicBoard.Core;
using StbTrueTypeSharp;

namespace DynamicBoard.Rendering
{
    public sealed class RasterizedGlyph
    {
        public byte[] AlphaBitmap;
        public int Width;
        public int Height;
        public int OffsetX;
        public int OffsetY;
        public float AdvanceWidth;
    }

    public sealed class LoadedFontFace : IDisposable
    {
        public string Name;
        public byte[] Data;
        public GCHandle PinnedHandle;
        public StbTrueType.stbtt_fontinfo Info;
        public int Ascent;
        public int Descent;
        public int LineGap;

        public void Dispose()
        {
            if (PinnedHandle.IsAllocated)
            {
                PinnedHandle.Free();
            }
            Data = null;
        }
    }

    /// <summary>
    /// Loads TrueType/OpenType fonts from ModsData/DynamicBoard/Fonts and Windows Fonts,
    /// with automatic CJK fallback and per-glyph raster caching.
    /// </summary>
    public sealed class FontAssetManager : IDisposable
    {
        private readonly Dictionary<string, LoadedFontFace> m_LoadedFonts = new Dictionary<string, LoadedFontFace>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<(string fontKey, int codepoint, int pixelHeight), RasterizedGlyph> m_GlyphCache
            = new Dictionary<(string, int, int), RasterizedGlyph>();

        private LoadedFontFace m_DefaultLatinFont;
        private LoadedFontFace m_DefaultCjkFont;
        private List<string> m_AvailableFontNames = new List<string>();
        private readonly string m_CustomFontsDir;

        private const int kMaxCachedGlyphs = 12000;
        // Missing custom files are common in shared cities. Avoid filesystem probes
        // per character, but retry after two seconds or immediately on asset refresh.
        private readonly Dictionary<string, long> m_FontRetryAt =
            new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private const int kMaxFontMisses = 256;

        // Scripts the CJK and Latin defaults lack (Hangul above all). Opened only when a glyph needs them.
        private static readonly string[] s_FallbackFonts =
        {
            "malgunbd.ttf", "malgun.ttf",                  // Hangul
            "YuGothB.ttc", "meiryob.ttc", "msgothic.ttc", // Japanese
            "segoeuib.ttf", "arial.ttf"                    // Cyrillic, extended Latin
        };
        private const string kFallbackKeyPrefix = "__fallback_";
        private const int kMaxFallbackMemo = 1024;
        private readonly LoadedFontFace[] m_Fallbacks = new LoadedFontFace[s_FallbackFonts.Length];
        private readonly bool[] m_FallbackTried = new bool[s_FallbackFonts.Length];
        // codepoint -> fallback index, or -1 when no installed font has it.
        private readonly Dictionary<int, int> m_FallbackByCodepoint = new Dictionary<int, int>();
        private string m_DefaultLatinFile;
        private string m_DefaultCjkFile;
        internal int FallbackLoadAttempts { get; private set; }

        public IReadOnlyList<string> AvailableFontNames => m_AvailableFontNames;
        public string EffectiveFontsDir => string.IsNullOrEmpty(m_CustomFontsDir) ? ModDataPaths.FontsDir : m_CustomFontsDir;

        public FontAssetManager(string customFontsDir = null)
        {
            m_CustomFontsDir = customFontsDir;
        }

        public void Initialize()
        {
            if (string.IsNullOrEmpty(m_CustomFontsDir))
                ModDataPaths.EnsureDirectoriesExist();
            else
                Directory.CreateDirectory(m_CustomFontsDir);

            LoadDefaultSystemFonts();
            RefreshCustomFonts();
        }

        /// <summary>
        /// DB-16: Safely disposes previously loaded custom font handles and purges their cached glyphs
        /// so replacing a font file with the same filename (or deleting it) takes effect immediately!
        /// </summary>
        public void RefreshCustomFonts()
        {
            foreach (var kv in m_LoadedFonts)
            {
                kv.Value?.Dispose();
            }
            m_LoadedFonts.Clear();
            m_FontRetryAt.Clear();

            // Purge cached glyphs belonging to custom fonts (keep system __default_latin / __default_cjk glyphs)
            var staleGlyphKeys = new List<(string, int, int)>();
            foreach (var kv in m_GlyphCache)
            {
                if (!string.Equals(kv.Key.fontKey, "__default_latin", StringComparison.Ordinal) &&
                    !string.Equals(kv.Key.fontKey, "__default_cjk", StringComparison.Ordinal) &&
                    !kv.Key.fontKey.StartsWith(kFallbackKeyPrefix, StringComparison.Ordinal))
                {
                    staleGlyphKeys.Add(kv.Key);
                }
            }
            for (int i = 0; i < staleGlyphKeys.Count; i++)
                m_GlyphCache.Remove(staleGlyphKeys[i]);

            m_AvailableFontNames.Clear();
            m_AvailableFontNames.Add("Default");

            // Only probe a small list on refresh. Load a face when first rendered.
            string systemDir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            if (!string.IsNullOrEmpty(systemDir))
            {
                foreach (string candidate in SignLogicHelpers.WindowsFonts)
                    if (File.Exists(Path.Combine(systemDir, candidate)))
                        m_AvailableFontNames.Add(SignLogicHelpers.WindowsFontPrefix + candidate);
            }

            string dir = EffectiveFontsDir;
            if (Directory.Exists(dir))
            {
                var found = new List<string>();
                foreach (string file in Directory.GetFiles(dir))
                {
                    string name = SignLogicHelpers.SafeFontName(Path.GetFileName(file));
                    if (name.Length > 0) found.Add(name);
                }
                found.Sort(StringComparer.OrdinalIgnoreCase);
                m_AvailableFontNames.AddRange(found);
            }
        }

        private void LoadDefaultSystemFonts()
        {
            string winFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            if (string.IsNullOrEmpty(winFonts)) return;

            // Minimalist clean sans-serif candidates for Latin
            string[] latinCandidates =
            {
                "segoeuib.ttf",
                "segoeui.ttf",
                "arial.ttf",
                "calibri.ttf"
            };

            foreach (string candidate in latinCandidates)
            {
                string full = Path.Combine(winFonts, candidate);
                if (File.Exists(full))
                {
                    m_DefaultLatinFont = TryLoadFontFile("__default_latin", full);
                    if (m_DefaultLatinFont != null)
                    {
                        m_DefaultLatinFile = candidate;
                        break;
                    }
                }
            }

            // CJK fallback candidates (Simplified Chinese / Japanese / Korean)
            // QA47: Prefer Bold weights (msyhbd.ttc / Dengb.ttf) matching segoeuib.ttf so CJK strokes stay crisp at mid-close range
            string[] cjkCandidates =
            {
                "msyhbd.ttc",
                "msyh.ttc",
                "Dengb.ttf",
                "simhei.ttf",
                "Deng.ttf",
                "simsun.ttc",
                "meiryo.ttc",
                "malgun.ttf"
            };

            foreach (string candidate in cjkCandidates)
            {
                string full = Path.Combine(winFonts, candidate);
                if (File.Exists(full))
                {
                    m_DefaultCjkFont = TryLoadFontFile("__default_cjk", full);
                    if (m_DefaultCjkFont != null)
                    {
                        m_DefaultCjkFile = candidate;
                        break;
                    }
                }
            }

            if (m_DefaultLatinFont == null)
                m_DefaultLatinFont = m_DefaultCjkFont;

            Mod.log.Info($"DynamicBoard fonts initialized. Latin={(m_DefaultLatinFont?.Name ?? "none")}, CJK={(m_DefaultCjkFont?.Name ?? "none")}");
        }

        public LoadedFontFace ResolvePrimaryFont(string requestedFontName)
        {
            if (string.IsNullOrWhiteSpace(requestedFontName) ||
                string.Equals(requestedFontName, "Default", StringComparison.OrdinalIgnoreCase))
            {
                return m_DefaultLatinFont ?? m_DefaultCjkFont;
            }

            if (m_LoadedFonts.TryGetValue(requestedFontName, out LoadedFontFace cached))
                return cached;

            if (m_FontRetryAt.TryGetValue(requestedFontName, out long retryAt))
            {
                if (System.Diagnostics.Stopwatch.GetTimestamp() < retryAt)
                    return m_DefaultLatinFont ?? m_DefaultCjkFont;
                m_FontRetryAt.Remove(requestedFontName);
            }

            if (SignLogicHelpers.SafeFontName(requestedFontName).Length == 0)
                return m_DefaultLatinFont ?? m_DefaultCjkFont;

            bool systemOnly = requestedFontName.StartsWith(SignLogicHelpers.WindowsFontPrefix, StringComparison.Ordinal);
            string customPath = systemOnly ? null : Path.Combine(EffectiveFontsDir, requestedFontName);
            if (!systemOnly && File.Exists(customPath))
            {
                var face = TryLoadFontFile(requestedFontName, customPath);
                if (face != null)
                {
                    m_LoadedFonts[requestedFontName] = face;
                    return face;
                }
            }

            // Older saves use plain filenames and retain their Windows fallback.
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            string fileName = systemOnly ? requestedFontName.Substring(SignLogicHelpers.WindowsFontPrefix.Length) : requestedFontName;
            string winPath = string.IsNullOrEmpty(winDir) ? null : Path.Combine(winDir, fileName);
            if (winPath != null && File.Exists(winPath))
            {
                var face = TryLoadFontFile(requestedFontName, winPath);
                if (face != null)
                {
                    m_LoadedFonts[requestedFontName] = face;
                    return face;
                }
            }

            if (m_FontRetryAt.Count >= kMaxFontMisses)
                m_FontRetryAt.Clear();
            m_FontRetryAt[requestedFontName] = System.Diagnostics.Stopwatch.GetTimestamp()
                + 2L * System.Diagnostics.Stopwatch.Frequency;
            return m_DefaultLatinFont ?? m_DefaultCjkFont;
        }

        private unsafe LoadedFontFace TryLoadFontFile(string key, string path)
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                if (bytes == null || bytes.Length < 64)
                    return null;

                var info = new StbTrueType.stbtt_fontinfo();
                GCHandle pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
                byte* ptr = (byte*)pinned.AddrOfPinnedObject();

                int offset = StbTrueType.stbtt_GetFontOffsetForIndex(ptr, 0);
                if (offset < 0 || StbTrueType.stbtt_InitFont(info, ptr, offset) == 0)
                {
                    pinned.Free();
                    return null;
                }

                int ascent = 0, descent = 0, lineGap = 0;
                StbTrueType.stbtt_GetFontVMetrics(info, &ascent, &descent, &lineGap);

                return new LoadedFontFace
                {
                    Name = key,
                    Data = bytes,
                    PinnedHandle = pinned,
                    Info = info,
                    Ascent = ascent,
                    Descent = descent,
                    LineGap = lineGap
                };
            }
            catch (Exception ex)
            {
                Mod.log.Warn($"Failed to load font '{path}': {ex.Message}");
                return null;
            }
        }

        public unsafe RasterizedGlyph GetGlyph(string requestedFontName, int codepoint, int pixelHeight)
        {
            LoadedFontFace primary = ResolvePrimaryFont(requestedFontName);
            if (primary == null)
                return null;

            LoadedFontFace chosen = primary;
            int glyphIndex = StbTrueType.stbtt_FindGlyphIndex(primary.Info, codepoint);

            if (glyphIndex == 0 && m_DefaultCjkFont != null && m_DefaultCjkFont != primary)
            {
                int cjkIndex = StbTrueType.stbtt_FindGlyphIndex(m_DefaultCjkFont.Info, codepoint);
                if (cjkIndex != 0)
                {
                    chosen = m_DefaultCjkFont;
                    glyphIndex = cjkIndex;
                }
            }

            if (glyphIndex == 0 && m_DefaultLatinFont != null && m_DefaultLatinFont != chosen)
            {
                int latinIndex = StbTrueType.stbtt_FindGlyphIndex(m_DefaultLatinFont.Info, codepoint);
                if (latinIndex != 0)
                {
                    chosen = m_DefaultLatinFont;
                    glyphIndex = latinIndex;
                }
            }

            if (glyphIndex == 0)
            {
                LoadedFontFace fallback = FindFallback(codepoint, out int fallbackIndex);
                if (fallback != null)
                {
                    chosen = fallback;
                    glyphIndex = fallbackIndex;
                }
            }

            var cacheKey = (chosen.Name, codepoint, pixelHeight);
            if (m_GlyphCache.TryGetValue(cacheKey, out RasterizedGlyph cached))
                return cached;

            if (m_GlyphCache.Count >= kMaxCachedGlyphs)
            {
                m_GlyphCache.Clear();
            }

            float scale = StbTrueType.stbtt_ScaleForPixelHeight(chosen.Info, pixelHeight);
            int advance = 0, lsb = 0;
            StbTrueType.stbtt_GetGlyphHMetrics(chosen.Info, glyphIndex, &advance, &lsb);

            int x0 = 0, y0 = 0, x1 = 0, y1 = 0;
            StbTrueType.stbtt_GetGlyphBitmapBox(chosen.Info, glyphIndex, scale, scale, &x0, &y0, &x1, &y1);

            int gw = x1 - x0;
            int gh = y1 - y0;
            byte[] bitmap = null;

            if (gw > 0 && gh > 0)
            {
                bitmap = new byte[gw * gh];
                fixed (byte* bmpPtr = bitmap)
                {
                    StbTrueType.stbtt_MakeGlyphBitmap(chosen.Info, bmpPtr, gw, gh, gw, scale, scale, glyphIndex);
                }
            }

            var glyph = new RasterizedGlyph
            {
                AlphaBitmap = bitmap,
                Width = gw,
                Height = gh,
                OffsetX = x0,
                OffsetY = y0,
                AdvanceWidth = advance * scale
            };

            m_GlyphCache[cacheKey] = glyph;
            return glyph;
        }

        private LoadedFontFace FindFallback(int codepoint, out int glyphIndex)
        {
            glyphIndex = 0;
            if (m_FallbackByCodepoint.TryGetValue(codepoint, out int known))
            {
                if (known < 0) return null;
                glyphIndex = StbTrueType.stbtt_FindGlyphIndex(m_Fallbacks[known].Info, codepoint);
                return m_Fallbacks[known];
            }

            if (m_FallbackByCodepoint.Count >= kMaxFallbackMemo)
                m_FallbackByCodepoint.Clear();

            for (int i = 0; i < s_FallbackFonts.Length; i++)
            {
                LoadedFontFace face = LoadFallback(i);
                if (face == null) continue;
                glyphIndex = StbTrueType.stbtt_FindGlyphIndex(face.Info, codepoint);
                if (glyphIndex == 0) continue;
                m_FallbackByCodepoint[codepoint] = i;
                return face;
            }

            m_FallbackByCodepoint[codepoint] = -1;
            return null;
        }

        private LoadedFontFace LoadFallback(int index)
        {
            if (m_FallbackTried[index]) return m_Fallbacks[index];
            m_FallbackTried[index] = true;

            string file = s_FallbackFonts[index];
            // Already searched as a default face.
            if (string.Equals(file, m_DefaultLatinFile, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(file, m_DefaultCjkFile, StringComparison.OrdinalIgnoreCase))
                return null;

            string winFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            if (string.IsNullOrEmpty(winFonts)) return null;
            string full = Path.Combine(winFonts, file);
            if (!File.Exists(full)) return null;

            FallbackLoadAttempts++;
            m_Fallbacks[index] = TryLoadFontFile(kFallbackKeyPrefix + file, full);
            return m_Fallbacks[index];
        }

        public float MeasureTextWidth(string requestedFontName, string text, int pixelHeight)
        {
            if (string.IsNullOrEmpty(text))
                return 0f;

            float width = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                int cp = char.ConvertToUtf32(text, i);
                if (char.IsHighSurrogate(text[i])) i++;

                var g = GetGlyph(requestedFontName, cp, pixelHeight);
                if (g != null)
                    width += g.AdvanceWidth;
            }
            return width;
        }

        public float GetAscentPixels(string requestedFontName, int pixelHeight)
        {
            var face = ResolvePrimaryFont(requestedFontName);
            if (face == null) return pixelHeight * 0.8f;
            float scale = StbTrueType.stbtt_ScaleForPixelHeight(face.Info, pixelHeight);
            return face.Ascent * scale;
        }

        public void Dispose()
        {
            foreach (var kv in m_LoadedFonts)
            {
                kv.Value?.Dispose();
            }
            m_LoadedFonts.Clear();
            m_FontRetryAt.Clear();
            m_GlyphCache.Clear();

            for (int i = 0; i < m_Fallbacks.Length; i++)
            {
                m_Fallbacks[i]?.Dispose();
                m_Fallbacks[i] = null;
                m_FallbackTried[i] = false;
            }
            m_FallbackByCodepoint.Clear();
            m_DefaultLatinFile = m_DefaultCjkFile = null;

            if (m_DefaultLatinFont != null && m_DefaultLatinFont != m_DefaultCjkFont)
            {
                m_DefaultLatinFont.Dispose();
            }
            m_DefaultCjkFont?.Dispose();
            m_DefaultLatinFont = null;
            m_DefaultCjkFont = null;
        }
    }
}
