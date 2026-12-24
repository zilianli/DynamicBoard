using Colossal.Serialization.Entities;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace DynamicBoard.Components
{
    public struct SignStyleData : IComponentData, IQueryTypeParameter, ISerializable
    {
        private const int kCurrentVersion = 9;

        // v1 fields
        public FixedString64Bytes FontName;
        public BackgroundMode BackgroundMode;
        public PngFitMode PngFitMode;
        public FixedString128Bytes BackgroundPngName;
        public float BackgroundOverlayAlpha;

        public Color32 BackgroundColor;
        public Color32 PrimaryTextColor;
        public Color32 SecondaryTextColor;
        public Color32 FrameColor;
        public float EmissiveIntensity;

        // v2 fields: Frame finish, procedural pattern, per-category colors, and Info Board layout/scroll zones
        public FrameFinish FrameFinish;
        public BackgroundPattern Pattern;
        public InfoBoardLayoutPreset LayoutPreset;

        public Color32 HeaderBgColor;
        public Color32 HeaderTextColor;
        public Color32 AccentColor;
        public Color32 ScrollBgColor;
        public Color32 ScrollTextColor;

        public byte FixedRowCount;        // InfoBoard: number of top rows pinned fixed (0..4)
        public byte EnableScrollZone;     // InfoBoard: 1 = enable auto-paginating scroll zone & bottom notice bar
        public FixedString64Bytes HeaderSubtitle;   // Fixed area subtitle (e.g. "1号站台 · 往市区")
        public FixedString128Bytes ScrollNoticeText; // Scrolling footer text (e.g. "请依次排队候车")

        // v3 fields: independent scroll-zone pattern (DB-14)
        public BackgroundPattern ScrollPattern;

        // v4 fields: physical 3D appearance models (street arm shape, wall/suspended panel shape + frame toggle, standing style)
        public StreetArmShape StreetArmShape;
        public PanelShape PanelShape;
        public byte ShowFrame; // 1 = show frame bezel, 0 = frameless (for WallMounted & Suspended)
        public StandStyle StandStyle;

        // v5. Zero preserves the original inline layout, ellipsis and timetable.
        public byte StreetLayout; // 1 stacked, 2 destination only
        public byte OverflowMode; // 1 marquee, 2 static (including footer)
        public byte PlaybackMode; // 1 timetable + posters, 2 posters only
        public byte PageSpeed; // 0 standard, 1 fast, 2 slow
        public FixedString64Bytes Poster1, Poster2, Poster3;

        // v6: empty layout keeps the original compositor.
        public FixedString64Bytes PanelLayout;
        public FixedString128Bytes Ad1, Ad2, Ad3;

        public byte TextScale; // percent, 0 preserves legacy layout (100%)
        public byte TextAlign; // auto, left, center, right
        public byte TextFlags; // bit 0 bold, bit 1 italic, bits 2..5 BoardLanguage (0 follows the game)

        // v8. An unset swatch (alpha zero) follows the current board background.

        // 0 off, 1 adaptive, 2 time, 3 date, 4 date + time. Zero position docks to the header.
        public int ClockOptions;
        public Color32 ClockColor;
        public int ClockMode => ClockOptions & 7;
        public int ClockSize => (ClockOptions >> 3) & 63;
        public int ClockAlign => (ClockOptions >> 9) & 3;
        public int ClockX => (ClockOptions >> 11) & 127;
        public int ClockY => (ClockOptions >> 18) & 127;
        public bool ClockFloating => ClockY > 0;
        public void SetClock(int raw)
        {
            ClockOptions = raw;
            if (raw < 0 || raw >> 25 != 0 || ClockMode > 4 || ClockAlign > 2 || ClockX > 100 ||
                ClockY > 101 || ClockSize < 12 || ClockSize > 60 || ClockMode == 0) ClockOptions = 0;
        }
        public byte AlternateRows;
        public Color32 OddRowColor, EvenRowColor;
        public Color32 RowBackground(int slot)
        {
            var bg = BackgroundColor;
            if ((slot & 1) == 0)
                return OddRowColor.a != 0 ? OddRowColor : new Color32(bg.r, bg.g, bg.b, 255);
            if (EvenRowColor.a != 0) return EvenRowColor;
            int tint = Core.SignLogicHelpers.ComputeRelativeLuminance(bg) < .18f ? 255 : 0;
            return new Color32((byte)((7 * bg.r + tint) / 8), (byte)((7 * bg.g + tint) / 8),
                (byte)((7 * bg.b + tint) / 8), 255);
        }
        public int EffectiveTextScale => TextScale == 0 ? 100 : Mathf.Clamp((int)TextScale, 70, 150);
        public int TypographyKey => EffectiveTextScale | (TextAlign << 8) | (TextFlags << 16);

        public void SetTypography(int scale, int align, int flags)
        {
            TextScale = (byte)(scale == 0 ? 0 : Mathf.Clamp(scale, 70, 150));
            TextAlign = (byte)Mathf.Clamp(align, 0, 3);
            TextFlags = Core.BoardText.NormalizeFlags(flags);
        }

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            bool rowSettings = AlternateRows != 0 || OddRowColor.a != 0 || EvenRowColor.a != 0;
            bool clock = ClockOptions != 0 || ClockColor.a != 0;
            writer.Write(clock ? kCurrentVersion : rowSettings ? 8 : 7);
            writer.Write(FontName.ToString());
            writer.Write((byte)BackgroundMode);
            writer.Write((byte)PngFitMode);
            writer.Write(BackgroundPngName.ToString());
            writer.Write(BackgroundOverlayAlpha);
            writer.Write(BackgroundColor);
            writer.Write(PrimaryTextColor);
            writer.Write(SecondaryTextColor);
            writer.Write(FrameColor);
            writer.Write(EmissiveIntensity);

            // v2
            writer.Write((byte)FrameFinish);
            writer.Write((byte)Pattern);
            writer.Write((byte)LayoutPreset);
            writer.Write(HeaderBgColor);
            writer.Write(HeaderTextColor);
            writer.Write(AccentColor);
            writer.Write(ScrollBgColor);
            writer.Write(ScrollTextColor);
            writer.Write(FixedRowCount);
            writer.Write(EnableScrollZone);
            writer.Write(HeaderSubtitle.ToString());
            writer.Write(ScrollNoticeText.ToString());

            // v3
            writer.Write((byte)ScrollPattern);

            // v4
            writer.Write((byte)StreetArmShape);
            writer.Write((byte)PanelShape);
            writer.Write(ShowFrame);
            writer.Write((byte)StandStyle);
            writer.Write(StreetLayout);
            writer.Write(OverflowMode);
            writer.Write(PlaybackMode);
            writer.Write(PageSpeed);
            writer.Write(Poster1.ToString());
            writer.Write(Poster2.ToString());
            writer.Write(Poster3.ToString());
            writer.Write(PanelLayout.ToString());
            writer.Write(Ad1.ToString());
            writer.Write(Ad2.ToString());
            writer.Write(Ad3.ToString());
            writer.Write(TextScale);
            writer.Write(TextAlign);
            writer.Write(TextFlags);
            if (rowSettings || clock)
            {
                writer.Write(AlternateRows);
                writer.Write(OddRowColor);
                writer.Write(EvenRowColor);
            }
            if (clock) { writer.Write(ClockOptions); writer.Write(ClockColor); }
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int version);
            StreetLayout = OverflowMode = PlaybackMode = PageSpeed = 0;
            Poster1 = Poster2 = Poster3 = default;
            if (version >= 1)
            {
                reader.Read(out string fontName);
                FontName = new FixedString64Bytes(Core.SignLogicHelpers.SafeFontName(fontName));

                reader.Read(out byte bgMode);
                reader.Read(out byte fitMode);
                BackgroundMode = (BackgroundMode)bgMode;
                PngFitMode = (PngFitMode)fitMode;

                reader.Read(out string pngName);
                BackgroundPngName = new FixedString128Bytes(Core.SignLogicHelpers.SafeBackgroundName(pngName));

                reader.Read(out BackgroundOverlayAlpha);
                reader.Read(out BackgroundColor);
                reader.Read(out PrimaryTextColor);
                reader.Read(out SecondaryTextColor);
                reader.Read(out FrameColor);
                reader.Read(out EmissiveIntensity);
            }

            if (version >= 2)
            {
                reader.Read(out byte finish);
                reader.Read(out byte pattern);
                reader.Read(out byte layout);
                FrameFinish = (FrameFinish)finish;
                Pattern = (BackgroundPattern)pattern;
                LayoutPreset = (InfoBoardLayoutPreset)layout;

                reader.Read(out HeaderBgColor);
                reader.Read(out HeaderTextColor);
                reader.Read(out AccentColor);
                reader.Read(out ScrollBgColor);
                reader.Read(out ScrollTextColor);
                reader.Read(out FixedRowCount);
                reader.Read(out EnableScrollZone);

                reader.Read(out string subtitle);
                HeaderSubtitle = new FixedString64Bytes(subtitle ?? string.Empty);
                reader.Read(out string notice);
                ScrollNoticeText = new FixedString128Bytes(notice ?? string.Empty);

                if (version >= 3)
                {
                    reader.Read(out byte sp);
                    ScrollPattern = (BackgroundPattern)Mathf.Clamp(sp, 0, 4);
                }
                else
                {
                    ScrollPattern = BackgroundPattern.None;
                }

                if (version >= 4)
                {
                    reader.Read(out byte armShape);
                    reader.Read(out byte panelShape);
                    reader.Read(out byte showFrame);
                    reader.Read(out byte standStyle);
                    StreetArmShape = (StreetArmShape)Mathf.Clamp(armShape, 0, 2);
                    PanelShape = (PanelShape)Mathf.Clamp(panelShape, 0, 1);
                    ShowFrame = showFrame != 0 ? (byte)1 : (byte)0;
                    StandStyle = (StandStyle)Mathf.Clamp(standStyle, 0, 1);
                }
                else
                {
                    StreetArmShape = StreetArmShape.ArrowTip;
                    PanelShape = PanelShape.Rectangle;
                    ShowFrame = 1;
                    StandStyle = StandStyle.Lightbox;
                }
            }
            else
            {
                // Graceful defaults for v1 saves
                FrameFinish = FrameFinish.Matte;
                Pattern = BackgroundPattern.None;
                ScrollPattern = BackgroundPattern.None;
                LayoutPreset = InfoBoardLayoutPreset.SplitHeader;
                HeaderBgColor = new Color32(28, 36, 50, 255);
                HeaderTextColor = PrimaryTextColor;
                AccentColor = new Color32(56, 189, 248, 255);
                ScrollBgColor = new Color32(10, 14, 20, 255);
                ScrollTextColor = SecondaryTextColor;
                FixedRowCount = 2;
                EnableScrollZone = 1;
                HeaderSubtitle = default;
                ScrollNoticeText = default;
                StreetArmShape = StreetArmShape.ArrowTip;
                PanelShape = PanelShape.Rectangle;
                ShowFrame = 1;
                StandStyle = StandStyle.Lightbox;
                // Clamp old high emissive so v1 saves never blind the user
                if (EmissiveIntensity > 0.35f) EmissiveIntensity = 0.10f;
            }
            PanelLayout = default;
            Ad1 = Ad2 = Ad3 = default;
            if (version >= 5)
            {
                reader.Read(out byte rawStreetLayout);
                StreetLayout = (byte)Mathf.Clamp((int)rawStreetLayout, 0, 2);
                reader.Read(out byte rawOverflowMode);
                OverflowMode = (byte)Mathf.Clamp((int)rawOverflowMode, 0, 2);
                reader.Read(out byte rawPlaybackMode);
                PlaybackMode = (byte)Mathf.Clamp((int)rawPlaybackMode, 0, 2);
                reader.Read(out byte rawPageSpeed);
                PageSpeed = (byte)Mathf.Clamp((int)rawPageSpeed, 0, 2);
                reader.Read(out string rawPoster1);
                Poster1 = new FixedString64Bytes(Core.SignLogicHelpers.NormalizePoster(rawPoster1));
                reader.Read(out string rawPoster2);
                Poster2 = new FixedString64Bytes(Core.SignLogicHelpers.NormalizePoster(rawPoster2));
                reader.Read(out string rawPoster3);
                Poster3 = new FixedString64Bytes(Core.SignLogicHelpers.NormalizePoster(rawPoster3));
            }
            if (version >= 6)
            {
                reader.Read(out string layoutText);
                PanelLayout = new FixedString64Bytes(Core.SignLogicHelpers.SafePanelLayout(layoutText));
                reader.Read(out string first);
                reader.Read(out string second);
                reader.Read(out string third);
                Ad1 = new FixedString128Bytes(Core.SignLogicHelpers.SafeAd(first));
                Ad2 = new FixedString128Bytes(Core.SignLogicHelpers.SafeAd(second));
                Ad3 = new FixedString128Bytes(Core.SignLogicHelpers.SafeAd(third));
            }
            TextScale = TextAlign = TextFlags = 0;
            if (version >= 7)
            {
                reader.Read(out byte rawScale);
                reader.Read(out byte rawAlign);
                reader.Read(out byte rawFlags);
                SetTypography(rawScale, rawAlign, rawFlags);
            }
            AlternateRows = 0;
            OddRowColor = EvenRowColor = default;
            if (version >= 8)
            {
                reader.Read(out byte enabled);
                AlternateRows = enabled == 1 ? (byte)1 : (byte)0;
                reader.Read(out OddRowColor);
                reader.Read(out EvenRowColor);
            }
            ClockOptions = 0; ClockColor = default;
            if (version >= 9) { reader.Read(out int rawClock); SetClock(rawClock); reader.Read(out ClockColor); }

            // Out-of-range values from damaged saves; valid values are unchanged.
            BackgroundMode = (BackgroundMode)Core.SignLogicHelpers.ClampByte((int)BackgroundMode, (int)BackgroundMode.PngImage);
            PngFitMode = (PngFitMode)Core.SignLogicHelpers.ClampByte((int)PngFitMode, (int)PngFitMode.Contain);
            FrameFinish = (FrameFinish)Core.SignLogicHelpers.ClampByte((int)FrameFinish, (int)FrameFinish.Glossy);
            Pattern = (BackgroundPattern)Core.SignLogicHelpers.ClampByte((int)Pattern, (int)BackgroundPattern.DotMatrix);
            LayoutPreset = (InfoBoardLayoutPreset)Core.SignLogicHelpers.ClampByte((int)LayoutPreset, (int)InfoBoardLayoutPreset.PidsItaly);
            FixedRowCount = Core.SignLogicHelpers.ClampByte(FixedRowCount, 4);
            EnableScrollZone = Core.SignLogicHelpers.ClampByte(EnableScrollZone, 1);
            BackgroundOverlayAlpha = Core.SignLogicHelpers.FiniteOr(BackgroundOverlayAlpha, 0.25f);
            EmissiveIntensity = Core.SignLogicHelpers.FiniteOr(EmissiveIntensity, 0.45f);
        }

        public static SignStyleData CreateStreetMinimalistDefault()
        {
            return new SignStyleData
            {
                FontName = default,
                BackgroundMode = BackgroundMode.SolidColor,
                PngFitMode = PngFitMode.Cover,
                BackgroundPngName = default,
                BackgroundOverlayAlpha = 0.25f,
                // RT-04: Rich dark slate default with crisp daylight contrast while preserving minimalist dark identity
                BackgroundColor = new Color32(34, 44, 58, 255),
                PrimaryTextColor = new Color32(255, 255, 255, 255),
                SecondaryTextColor = new Color32(214, 226, 240, 255),
                FrameColor = new Color32(68, 78, 92, 255),
                EmissiveIntensity = 0.45f, // Balanced daylight readability matching InfoBoard default
                FrameFinish = FrameFinish.Matte,
                Pattern = BackgroundPattern.None,
                LayoutPreset = InfoBoardLayoutPreset.ClassicList,
                HeaderBgColor = new Color32(34, 44, 58, 255),
                HeaderTextColor = new Color32(255, 255, 255, 255),
                AccentColor = new Color32(56, 189, 248, 255),
                ScrollBgColor = new Color32(24, 32, 44, 255),
                ScrollTextColor = new Color32(214, 226, 240, 255),
                FixedRowCount = 0,
                EnableScrollZone = 0,
                HeaderSubtitle = default,
                ScrollNoticeText = default,
                ScrollPattern = BackgroundPattern.None,
                StreetArmShape = StreetArmShape.ArrowTip,
                PanelShape = PanelShape.Rectangle,
                ShowFrame = 1,
                StandStyle = StandStyle.Lightbox
            };
        }

        public static SignStyleData CreateInfoBoardMinimalistDefault()
        {
            return new SignStyleData
            {
                FontName = default,
                BackgroundMode = BackgroundMode.SolidColor,
                PngFitMode = PngFitMode.Cover,
                BackgroundPngName = default,
                BackgroundOverlayAlpha = 0.35f,
                BackgroundColor = new Color32(15, 19, 26, 255),
                PrimaryTextColor = new Color32(248, 250, 252, 255),
                SecondaryTextColor = new Color32(156, 163, 175, 255),
                FrameColor = new Color32(34, 39, 48, 255),
                EmissiveIntensity = 0.45f, // Balanced clear screen brightness (DB-15)
                FrameFinish = FrameFinish.Matte,
                Pattern = BackgroundPattern.DotMatrix,
                LayoutPreset = InfoBoardLayoutPreset.SplitHeader,
                HeaderBgColor = new Color32(23, 37, 64, 255),
                HeaderTextColor = new Color32(255, 255, 255, 255),
                AccentColor = new Color32(56, 189, 248, 255),
                ScrollBgColor = new Color32(10, 14, 20, 255),
                ScrollTextColor = new Color32(226, 232, 240, 255),
                FixedRowCount = 2,
                EnableScrollZone = 1,
                HeaderSubtitle = default,
                OverflowMode = 1,
                ScrollNoticeText = new FixedString128Bytes("请依次排队候车 · 注意站台安全"),
                ScrollPattern = BackgroundPattern.None,
                StreetArmShape = StreetArmShape.ArrowTip,
                PanelShape = PanelShape.Rectangle,
                ShowFrame = 1,
                StandStyle = StandStyle.Lightbox
            };
        }
    }
}
