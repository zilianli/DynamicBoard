using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using DynamicBoard.Components;
using DynamicBoard.Core;
using Unity.Collections;
using UnityEngine;

namespace DynamicBoard.Rendering
{
    public sealed class SignStylePreset
    {
        public string Name;
        public bool IsBuiltIn;
        public SignStyleData Style;
    }

    /// <summary>
    /// Manages built-in and user-saved style/layout presets (persisted to ModsData/DynamicBoard/Presets/)
    /// as well as Recent Style Memory so newly placed signs automatically continue with the latest style.
    /// DB-01: SavePreset strictly creates a brand-new unique file via FileMode.CreateNew and never silently overwrites.
    /// Overwriting an existing user preset requires an explicit OverwritePreset call.
    /// </summary>
    public sealed class SignPresetManager
    {
        private readonly List<SignStylePreset> m_Presets = new List<SignStylePreset>();
        private readonly string m_CustomPresetsDir;

        public SignStyleData LastUsedStreetStyle { get; set; } = SignStyleData.CreateStreetMinimalistDefault();
        public SignStyleData LastUsedInfoBoardStyle { get; set; } = SignStyleData.CreateInfoBoardMinimalistDefault();

        public IReadOnlyList<SignStylePreset> Presets => m_Presets;
        public string EffectivePresetsDir => string.IsNullOrEmpty(m_CustomPresetsDir) ? ModDataPaths.PresetsDir : m_CustomPresetsDir;

        public SignPresetManager(string customPresetsDir = null)
        {
            m_CustomPresetsDir = customPresetsDir;
        }

        public void Initialize()
        {
            EnsurePresetsDirectory();
            ReloadPresets();
        }

        private void EnsurePresetsDirectory()
        {
            if (string.IsNullOrEmpty(m_CustomPresetsDir))
            {
                ModDataPaths.EnsureDirectoriesExist();
            }
            else
            {
                Directory.CreateDirectory(m_CustomPresetsDir);
            }
        }

        public void ReloadPresets()
        {
            m_Presets.Clear();
            AddBuiltInPresets();
            LoadUserPresets();
        }

        /// <summary>
        /// DB-01: Saves a brand-new preset file atomically using FileMode.CreateNew.
        /// Guarantees a unique name against both built-in names and existing disk files; never overwrites an existing preset.
        /// </summary>
        public bool SavePreset(string rawName, SignStyleData style, out string savedName, out string error)
        {
            savedName = string.Empty;
            error = null;

            try
            {
                EnsurePresetsDirectory();
                string dir = EffectivePresetsDir;

                var existingNames = CollectExistingPresetNames(dir);
                string sanitized = SanitizePresetName(rawName);
                string payload = SerializeStyle(style);
                byte[] bytes = Encoding.UTF8.GetBytes(payload);

                // Retry loop protects against concurrent filename race conditions while strictly using FileMode.CreateNew
                for (int attempt = 0; attempt < 32; attempt++)
                {
                    string candidate = SignLogicHelpers.GenerateUniquePresetName(sanitized, existingNames);
                    string path = Path.Combine(dir, candidate + ".preset");
                    try
                    {
                        using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            fs.Write(bytes, 0, bytes.Length);
                        }

                        savedName = candidate;
                        ReloadPresets();
                        return true;
                    }
                    catch (IOException) when (File.Exists(path))
                    {
                        existingNames.Add(candidate);
                    }
                }

                error = UiText.T("无法生成唯一预设文件名，请更换名称重试", "Could not create a unique preset file name. Try another name");
                return false;
            }
            catch (Exception ex)
            {
                error = UiText.F("保存预设失败：{0}", "Could not save preset: {0}", ex.Message);
                try { Mod.log.Warn($"Failed to save preset '{rawName}': {ex.Message}"); } catch { }
                return false;
            }
        }

        /// <summary>
        /// DB-01: Explicit overwrite of an existing non-built-in user preset.
        /// </summary>
        public bool OverwritePreset(string existingName, SignStyleData style, out string error)
        {
            error = null;
            string clean = SanitizePresetName(existingName);
            if (string.IsNullOrWhiteSpace(clean))
            {
                error = UiText.T("预设名称无效", "Invalid preset name");
                return false;
            }

            for (int i = 0; i < m_Presets.Count; i++)
            {
                if (m_Presets[i].IsBuiltIn && string.Equals(m_Presets[i].Name, clean, StringComparison.OrdinalIgnoreCase))
                {
                    error = UiText.T("内置预设不可覆盖，请使用「保存为新预设」", "Built-in presets cannot be overwritten. Use \"Save as new preset\"");
                    return false;
                }
            }

            try
            {
                EnsurePresetsDirectory();
                string path = Path.Combine(EffectivePresetsDir, clean + ".preset");
                if (!File.Exists(path))
                {
                    error = UiText.F("预设「{0}」不存在", "Preset \"{0}\" does not exist", clean);
                    return false;
                }

                // Write beside the preset and swap, so an interrupted write cannot corrupt it.
                string tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(tempPath, SerializeStyle(style), Encoding.UTF8);
                    File.Replace(tempPath, path, null);
                }
                finally
                {
                    if (File.Exists(tempPath)) File.Delete(tempPath);
                }
                ReloadPresets();
                return true;
            }
            catch (Exception ex)
            {
                error = UiText.F("覆盖预设失败：{0}", "Could not overwrite preset: {0}", ex.Message);
                try { Mod.log.Warn($"Failed to overwrite preset '{clean}': {ex.Message}"); } catch { }
                return false;
            }
        }

        public bool DeletePreset(string name)
        {
            try
            {
                string clean = SanitizePresetName(name);
                if (string.IsNullOrWhiteSpace(clean)) return false;

                string path = Path.Combine(EffectivePresetsDir, clean + ".preset");
                if (File.Exists(path))
                {
                    File.Delete(path);
                    ReloadPresets();
                    return true;
                }
            }
            catch (Exception ex)
            {
                try { Mod.log.Warn($"Failed to delete preset '{name}': {ex.Message}"); } catch { }
            }
            return false;
        }

        public bool TryGetPreset(string name, out SignStyleData style)
        {
            for (int i = 0; i < m_Presets.Count; i++)
            {
                if (string.Equals(m_Presets[i].Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    style = m_Presets[i].Style;
                    return true;
                }
            }
            style = default;
            return false;
        }

        private HashSet<string> CollectExistingPresetNames(string dir)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < m_Presets.Count; i++)
                names.Add(m_Presets[i].Name);

            if (Directory.Exists(dir))
            {
                foreach (string file in Directory.GetFiles(dir, "*.preset"))
                {
                    names.Add(Path.GetFileNameWithoutExtension(file));
                }
            }
            return names;
        }

        private void AddBuiltInPresets()
        {
            // 1. 极简暗黑 (Minimal Dark)
            var dark = SignStyleData.CreateInfoBoardMinimalistDefault();
            m_Presets.Add(new SignStylePreset { Name = "极简暗黑", IsBuiltIn = true, Style = dark });

            // 2. 瑞士白牌 (Swiss Light)
            var swiss = SignStyleData.CreateInfoBoardMinimalistDefault();
            swiss.BackgroundColor = new Color32(244, 245, 247, 255);
            swiss.PrimaryTextColor = new Color32(17, 24, 39, 255);
            swiss.SecondaryTextColor = new Color32(71, 85, 105, 255);
            swiss.FrameColor = new Color32(51, 65, 85, 255);
            swiss.FrameFinish = FrameFinish.Matte;
            swiss.Pattern = BackgroundPattern.FineGrid;
            swiss.ScrollPattern = BackgroundPattern.None;
            swiss.LayoutPreset = InfoBoardLayoutPreset.SplitHeader;
            swiss.HeaderBgColor = new Color32(226, 232, 240, 255);
            swiss.HeaderTextColor = new Color32(15, 23, 42, 255);
            swiss.AccentColor = new Color32(220, 38, 38, 255);
            swiss.ScrollBgColor = new Color32(226, 232, 240, 255);
            swiss.ScrollTextColor = new Color32(30, 41, 59, 255);
            swiss.EmissiveIntensity = 0.20f;
            m_Presets.Add(new SignStylePreset { Name = "瑞士白牌", IsBuiltIn = true, Style = swiss });

            // 3. 轨交蓝白 (Metro Transit)
            var metro = SignStyleData.CreateInfoBoardMinimalistDefault();
            metro.BackgroundColor = new Color32(14, 23, 38, 255);
            metro.FrameColor = new Color32(203, 213, 225, 255);
            metro.FrameFinish = FrameFinish.Glossy;
            metro.Pattern = BackgroundPattern.BrushedMetal;
            metro.ScrollPattern = BackgroundPattern.DotMatrix;
            metro.LayoutPreset = InfoBoardLayoutPreset.SplitHeader;
            metro.HeaderBgColor = new Color32(29, 78, 216, 255);
            metro.HeaderTextColor = new Color32(255, 255, 255, 255);
            metro.AccentColor = new Color32(96, 165, 250, 255);
            metro.ScrollBgColor = new Color32(9, 15, 26, 255);
            metro.ScrollTextColor = new Color32(191, 219, 254, 255);
            metro.EmissiveIntensity = 0.55f;
            m_Presets.Add(new SignStylePreset { Name = "轨交蓝白", IsBuiltIn = true, Style = metro });

            // 4. 城际绿白 (Wayfinding Green)
            var green = SignStyleData.CreateStreetMinimalistDefault();
            green.BackgroundColor = new Color32(20, 83, 45, 255);
            green.PrimaryTextColor = new Color32(255, 255, 255, 255);
            green.SecondaryTextColor = new Color32(187, 247, 208, 255);
            green.FrameColor = new Color32(226, 232, 240, 255);
            green.FrameFinish = FrameFinish.Glossy;
            green.Pattern = BackgroundPattern.DiagonalStripe;
            green.ScrollPattern = BackgroundPattern.None;
            green.LayoutPreset = InfoBoardLayoutPreset.MinimalCard;
            green.HeaderBgColor = new Color32(16, 65, 36, 255);
            green.HeaderTextColor = new Color32(255, 255, 255, 255);
            green.AccentColor = new Color32(74, 222, 128, 255);
            green.ScrollBgColor = new Color32(12, 50, 28, 255);
            green.ScrollTextColor = new Color32(220, 252, 231, 255);
            green.EmissiveIntensity = 0.35f;
            m_Presets.Add(new SignStylePreset { Name = "城际绿白", IsBuiltIn = true, Style = green });

            var amber = dark;
            amber.BackgroundColor = new Color32(23, 19, 12, 255);
            amber.HeaderBgColor = new Color32(255, 183, 48, 255);
            amber.HeaderTextColor = amber.BackgroundColor;
            amber.PrimaryTextColor = amber.ScrollTextColor = amber.AccentColor = amber.HeaderBgColor;
            amber.SecondaryTextColor = new Color32(255, 226, 167, 255);
            amber.StreetLayout = 1;
            amber.PlaybackMode = 1;
            amber.Poster1 = new FixedString64Bytes("夜间专线|末班车请留意站内广播");
            m_Presets.Add(new SignStylePreset { Name = "琥珀点阵", IsBuiltIn = true, Style = amber });

            var porcelain = swiss;
            porcelain.StreetLayout = 2;
            porcelain.StreetArmShape = StreetArmShape.RoundedTip;
            porcelain.BackgroundColor = new Color32(242, 238, 220, 255);
            porcelain.PrimaryTextColor = porcelain.HeaderBgColor = new Color32(15, 70, 80, 255);
            porcelain.HeaderTextColor = porcelain.BackgroundColor;
            porcelain.AccentColor = new Color32(215, 80, 43, 255);
            porcelain.LayoutPreset = InfoBoardLayoutPreset.MinimalCard;
            m_Presets.Add(new SignStylePreset { Name = "搪瓷米白", IsBuiltIn = true, Style = porcelain });

            // National PIDS sets: hall table, platform display and a variant that picks between them.
            AddRegion("国铁", InfoBoardLayoutPreset.PidsChina, BoardLanguage.ChineseSimplified,
                new[] { 0x071947, 0x0D2B73, 0xFFFFFF, 0xFFD60A, 0xFFFFFF, 0x93C5FD, 0x0E2A6D, 0x0A2057, 0x061233, 0xE2E8F0 },
                new[] { 0x0F172A, 0x0066CC, 0xFFFFFF, 0xFFD60A, 0xFFFFFF, 0xCBD5E1, 0x1E293B, 0x1E293B, 0x0F294A, 0xE2E8F0 });
            AddRegion("德国", InfoBoardLayoutPreset.PidsGermany, BoardLanguage.German,
                new[] { 0x002466, 0x00338D, 0xFFFFFF, 0xFFED00, 0xFFFFFF, 0xBFDBFE, 0x00338D, 0x002B78, 0x001A4D, 0xE2E8F0 },
                new[] { 0x001B4E, 0x00338D, 0xFFFFFF, 0xFFED00, 0xFFFFFF, 0xBFDBFE, 0x002975, 0x002975, 0x001A4D, 0xE2E8F0 });
            AddRegion("法国", InfoBoardLayoutPreset.PidsFrance, BoardLanguage.French,
                new[] { 0x001B4E, 0x002B7A, 0xFFFFFF, 0xFFDD00, 0xFFFFFF, 0xCBD5E1, 0x002D80, 0x002366, 0x00153D, 0xE2E8F0 },
                new[] { 0x09090B, 0x18181B, 0xFFFFFF, 0xFFB000, 0xFFFFFF, 0xA1A1AA, 0x151519, 0x151519, 0x450A0A, 0xFECACA });
            AddRegion("意大利", InfoBoardLayoutPreset.PidsItaly, BoardLanguage.Italian,
                new[] { 0x111315, 0x1B1F24, 0xE5E7EB, 0xFACC15, 0xFFFFFF, 0xB4BAC4, 0x1C2026, 0x14171A, 0x1B1F24, 0xE5E7EB },
                new[] { 0x0F172A, 0x1E293B, 0xFFFFFF, 0xFBBF24, 0xFFFFFF, 0xCBD5E1, 0x1E293B, 0x1E293B, 0x020617, 0xE2E8F0 });
        }

        // Colors: background, header, header text, accent, text, secondary, odd row, even row, notice, notice text.
        private void AddRegion(string region, InfoBoardLayoutPreset layout, BoardLanguage language, int[] hall, int[] stop)
        {
            Color32 Rgb(int c) => new Color32((byte)(c>>16),(byte)(c>>8),(byte)c,255);
            foreach (string kind in new[]{"站台","门厅","自动"})
            {
                bool platform = kind == "站台";
                int[] c = platform ? stop : hall;
                var s = SignStyleData.CreateInfoBoardMinimalistDefault();
                s.PanelLayout = new FixedString64Bytes((platform ? "P" : kind == "门厅" ? "H" : "A") + ":0,0,20,3;0,3,20,15;0,18,20,2;-");
                s.LayoutPreset = layout;
                s.BackgroundColor = Rgb(c[0]);
                s.FrameColor = new Color32(24, 28, 36, 255);
                s.HeaderBgColor = Rgb(c[1]); s.HeaderTextColor = Rgb(c[2]);
                s.AccentColor = Rgb(c[3]);
                s.PrimaryTextColor = Rgb(c[4]); s.SecondaryTextColor = Rgb(c[5]);
                s.AlternateRows = 1; s.OddRowColor = Rgb(c[6]); s.EvenRowColor = Rgb(c[7]);
                s.ScrollBgColor = Rgb(c[8]); s.ScrollTextColor = Rgb(c[9]);
                s.Pattern = BackgroundPattern.None;
                s.FixedRowCount = 0;
                s.EnableScrollZone = (byte)(platform ? 0 : 1);
                s.SetTypography(0, 0, BoardText.PackFlags(0, (int)language));
                s.SetClock(2 | 40 << 3 | 2 << 9);
                m_Presets.Add(new SignStylePreset { Name = region + " · " + kind, IsBuiltIn = true, Style = s });
            }
        }

        private void LoadUserPresets()
        {
            string dir = EffectivePresetsDir;
            if (!Directory.Exists(dir))
                return;

            string[] files = Directory.GetFiles(dir, "*.preset");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);

            foreach (string file in files)
            {
                try
                {
                    string name = Path.GetFileNameWithoutExtension(file);
                    string content = File.ReadAllText(file, Encoding.UTF8);
                    SignStyleData style = DeserializeStyle(content);
                    m_Presets.Add(new SignStylePreset { Name = name, IsBuiltIn = false, Style = style });
                }
                catch (Exception ex)
                {
                    try { Mod.log.Warn($"Failed to read preset '{file}': {ex.Message}"); } catch { }
                }
            }
        }

        public static string SerializeStyle(SignStyleData s)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"FontName={s.FontName}");
            sb.AppendLine($"TextScale={s.TextScale}");
            sb.AppendLine($"TextAlign={s.TextAlign}");
            sb.AppendLine($"TextFlags={s.TextFlags}");
            if (s.ClockOptions != 0) sb.AppendLine($"ClockOptions={s.ClockOptions}");
            if (s.ClockColor.a != 0) sb.AppendLine($"ClockColor={ToHex(s.ClockColor)}");
            if (s.AlternateRows != 0) sb.AppendLine("AlternateRows=1");
            if (s.OddRowColor.a != 0) sb.AppendLine($"OddRowColor={ToHex(s.OddRowColor)}");
            if (s.EvenRowColor.a != 0) sb.AppendLine($"EvenRowColor={ToHex(s.EvenRowColor)}");
            sb.AppendLine($"BackgroundMode={(int)s.BackgroundMode}");
            sb.AppendLine($"PngFitMode={(int)s.PngFitMode}");
            sb.AppendLine($"BackgroundPngName={s.BackgroundPngName}");
            sb.AppendLine($"BackgroundOverlayAlpha={s.BackgroundOverlayAlpha.ToString("0.00", CultureInfo.InvariantCulture)}");
            sb.AppendLine($"BackgroundColor={ToHex(s.BackgroundColor)}");
            sb.AppendLine($"PrimaryTextColor={ToHex(s.PrimaryTextColor)}");
            sb.AppendLine($"SecondaryTextColor={ToHex(s.SecondaryTextColor)}");
            sb.AppendLine($"FrameColor={ToHex(s.FrameColor)}");
            sb.AppendLine($"EmissiveIntensity={s.EmissiveIntensity.ToString("0.00", CultureInfo.InvariantCulture)}");
            sb.AppendLine($"FrameFinish={(int)s.FrameFinish}");
            sb.AppendLine($"Pattern={(int)s.Pattern}");
            sb.AppendLine($"ScrollPattern={(int)s.ScrollPattern}");
            sb.AppendLine($"LayoutPreset={(int)s.LayoutPreset}");
            sb.AppendLine($"HeaderBgColor={ToHex(s.HeaderBgColor)}");
            sb.AppendLine($"HeaderTextColor={ToHex(s.HeaderTextColor)}");
            sb.AppendLine($"AccentColor={ToHex(s.AccentColor)}");
            sb.AppendLine($"ScrollBgColor={ToHex(s.ScrollBgColor)}");
            sb.AppendLine($"ScrollTextColor={ToHex(s.ScrollTextColor)}");
            sb.AppendLine($"FixedRowCount={s.FixedRowCount}");
            sb.AppendLine($"EnableScrollZone={s.EnableScrollZone}");
            sb.AppendLine($"StreetLayout={s.StreetLayout}");
            sb.AppendLine($"OverflowMode={s.OverflowMode}");
            sb.AppendLine($"PlaybackMode={s.PlaybackMode}");
            sb.AppendLine($"PageSpeed={s.PageSpeed}");
            sb.AppendLine($"Poster1={s.Poster1}");
            sb.AppendLine($"Poster2={s.Poster2}");
            sb.AppendLine($"Poster3={s.Poster3}");
            sb.AppendLine($"PanelLayout={s.PanelLayout}");
            sb.AppendLine($"Ad1={s.Ad1}");
            sb.AppendLine($"Ad2={s.Ad2}");
            sb.AppendLine($"Ad3={s.Ad3}");
            sb.AppendLine($"HeaderSubtitle={s.HeaderSubtitle}");
            sb.AppendLine($"ScrollNoticeText={s.ScrollNoticeText}");
            sb.AppendLine($"StreetArmShape={(int)SignLogicHelpers.NormalizeStreetArmShape((int)s.StreetArmShape)}");
            sb.AppendLine($"PanelShape={(int)SignLogicHelpers.NormalizePanelShape((int)s.PanelShape)}");
            sb.AppendLine($"ShowFrame={(s.ShowFrame != 0 ? 1 : 0)}");
            sb.AppendLine($"StandStyle={(int)SignLogicHelpers.NormalizeStandStyle((int)s.StandStyle)}");
            return sb.ToString();
        }

        public static SignStyleData DeserializeStyle(string content)
        {
            SignStyleData s = SignStyleData.CreateInfoBoardMinimalistDefault();
            s.OverflowMode = 0; // v1–4 presets used ellipsis
            if (string.IsNullOrEmpty(content)) return s;

            foreach (string rawLine in content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = rawLine.IndexOf('=');
                if (eq <= 0) continue;
                string k = rawLine.Substring(0, eq).Trim();
                string v = rawLine.Substring(eq + 1).Trim();

                switch (k)
                {
                    case "FontName": s.FontName = new FixedString64Bytes(SignLogicHelpers.SafeFontName(v)); break;
                    case "TextScale": if (int.TryParse(v, out int scale)) s.SetTypography(scale, s.TextAlign, s.TextFlags); break;
                    case "TextAlign": if (int.TryParse(v, out int align)) s.SetTypography(s.TextScale, align, s.TextFlags); break;
                    case "TextFlags": if (int.TryParse(v, out int flags)) s.SetTypography(s.TextScale, s.TextAlign, flags); break;
                    case "ClockOptions": if (int.TryParse(v, out int clock)) s.SetClock(clock); break;
                    case "ClockColor": if (TryParseHex(v, out Color32 clockColor)) s.ClockColor=clockColor; break;
                    case "AlternateRows": s.AlternateRows = v == "1" ? (byte)1 : (byte)0; break;
                    case "OddRowColor": if (TryParseHex(v, out Color32 odd)) s.OddRowColor = odd; break;
                    case "EvenRowColor": if (TryParseHex(v, out Color32 even)) s.EvenRowColor = even; break;
                    case "BackgroundMode": if (int.TryParse(v, out int bm)) s.BackgroundMode = (BackgroundMode)SignLogicHelpers.ClampByte(bm, (int)BackgroundMode.PngImage); break;
                    case "PngFitMode": if (int.TryParse(v, out int pf)) s.PngFitMode = (PngFitMode)SignLogicHelpers.ClampByte(pf, (int)PngFitMode.Contain); break;
                    case "BackgroundPngName": s.BackgroundPngName = new FixedString128Bytes(SignLogicHelpers.SafeBackgroundName(v)); break;
                    case "BackgroundOverlayAlpha": if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float oa) && !float.IsNaN(oa)) s.BackgroundOverlayAlpha = Mathf.Clamp(oa, 0f, 0.9f); break;
                    case "BackgroundColor": if (TryParseHex(v, out Color32 c1)) s.BackgroundColor = c1; break;
                    case "PrimaryTextColor": if (TryParseHex(v, out Color32 c2)) s.PrimaryTextColor = c2; break;
                    case "SecondaryTextColor": if (TryParseHex(v, out Color32 c3)) s.SecondaryTextColor = c3; break;
                    case "FrameColor": if (TryParseHex(v, out Color32 c4)) s.FrameColor = c4; break;
                    case "EmissiveIntensity": if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float em) && !float.IsNaN(em)) s.EmissiveIntensity = Mathf.Clamp(em, 0f, 1f); break;
                    case "FrameFinish": if (int.TryParse(v, out int ff)) s.FrameFinish = (FrameFinish)SignLogicHelpers.ClampByte(ff, (int)FrameFinish.Glossy); break;
                    case "Pattern": if (int.TryParse(v, out int pt)) s.Pattern = (BackgroundPattern)Mathf.Clamp(pt, 0, 4); break;
                    case "ScrollPattern": if (int.TryParse(v, out int sp)) s.ScrollPattern = (BackgroundPattern)Mathf.Clamp(sp, 0, 4); break;
                    case "LayoutPreset": if (int.TryParse(v, out int lp)) s.LayoutPreset = (InfoBoardLayoutPreset)Mathf.Clamp(lp, 0, (int)InfoBoardLayoutPreset.PidsItaly); break;
                    case "HeaderBgColor": if (TryParseHex(v, out Color32 c5)) s.HeaderBgColor = c5; break;
                    case "HeaderTextColor": if (TryParseHex(v, out Color32 c6)) s.HeaderTextColor = c6; break;
                    case "AccentColor": if (TryParseHex(v, out Color32 c7)) s.AccentColor = c7; break;
                    case "ScrollBgColor": if (TryParseHex(v, out Color32 c8)) s.ScrollBgColor = c8; break;
                    case "ScrollTextColor": if (TryParseHex(v, out Color32 c9)) s.ScrollTextColor = c9; break;
                    case "FixedRowCount": if (byte.TryParse(v, out byte fc)) s.FixedRowCount = (byte)Mathf.Clamp(fc, 0, 4); break;
                    case "EnableScrollZone": if (byte.TryParse(v, out byte es)) s.EnableScrollZone = es != 0 ? (byte)1 : (byte)0; break;
                    case "StreetLayout": if (int.TryParse(v, out int rawStreetLayout)) s.StreetLayout = (byte)Mathf.Clamp(rawStreetLayout, 0, 2); break;
                    case "OverflowMode": if (int.TryParse(v, out int rawOverflowMode)) s.OverflowMode = (byte)Mathf.Clamp(rawOverflowMode, 0, 2); break;
                    case "PlaybackMode": if (int.TryParse(v, out int rawPlaybackMode)) s.PlaybackMode = (byte)Mathf.Clamp(rawPlaybackMode, 0, 2); break;
                    case "PageSpeed": if (int.TryParse(v, out int rawPageSpeed)) s.PageSpeed = (byte)Mathf.Clamp(rawPageSpeed, 0, 2); break;
                    case "Poster1": s.Poster1 = new FixedString64Bytes(SignLogicHelpers.NormalizePoster(v)); break;
                    case "Poster2": s.Poster2 = new FixedString64Bytes(SignLogicHelpers.NormalizePoster(v)); break;
                    case "PanelLayout": s.PanelLayout = new FixedString64Bytes(SignLogicHelpers.SafePanelLayout(v)); break;
                    case "Ad1": s.Ad1 = new FixedString128Bytes(SignLogicHelpers.SafeAd(v)); break;
                    case "Ad2": s.Ad2 = new FixedString128Bytes(SignLogicHelpers.SafeAd(v)); break;
                    case "Ad3": s.Ad3 = new FixedString128Bytes(SignLogicHelpers.SafeAd(v)); break;
                    case "Poster3": s.Poster3 = new FixedString64Bytes(SignLogicHelpers.NormalizePoster(v)); break;
                    case "HeaderSubtitle": s.HeaderSubtitle = new FixedString64Bytes(SignLogicHelpers.TruncateUtf8Bytes(v, 61)); break;
                    case "ScrollNoticeText": s.ScrollNoticeText = new FixedString128Bytes(SignLogicHelpers.TruncateUtf8Bytes(v, 125)); break;
                    case "StreetArmShape": if (int.TryParse(v, out int sas)) s.StreetArmShape = SignLogicHelpers.NormalizeStreetArmShape(sas); break;
                    case "PanelShape": if (int.TryParse(v, out int ps)) s.PanelShape = SignLogicHelpers.NormalizePanelShape(ps); break;
                    case "ShowFrame": if (int.TryParse(v, out int sf)) s.ShowFrame = sf != 0 ? (byte)1 : (byte)0; break;
                    case "StandStyle": if (int.TryParse(v, out int st)) s.StandStyle = SignLogicHelpers.NormalizeStandStyle(st); break;
                }
            }
            return s;
        }

        private static string SanitizePresetName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            var invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(raw.Length);
            foreach (char ch in raw.Trim())
            {
                if (Array.IndexOf(invalid, ch) < 0 && ch != '.' && ch != '/' && ch != '\\')
                    sb.Append(ch);
            }
            return sb.ToString().Trim();
        }

        private static string ToHex(Color32 c) => $"#{c.r:X2}{c.g:X2}{c.b:X2}";

        private static bool TryParseHex(string hex, out Color32 color)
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
