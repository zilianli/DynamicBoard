using System.Collections.Generic;
using Colossal;
using Colossal.IO.AssetDatabase;
using DynamicBoard.Core;
using DynamicBoard.Systems;
using Game.Input;
using Game.Modding;
using Game.Settings;
using Game.UI;
using Unity.Entities;

namespace DynamicBoard
{
    [FileLocation(nameof(DynamicBoard))]
    [SettingsUIGroupOrder(kGeneralGroup, kAssetsGroup, kKeybindingGroup)]
    [SettingsUIShowGroupName(kGeneralGroup, kAssetsGroup, kKeybindingGroup)]
    [SettingsUIKeyboardAction(Mod.kToggleToolActionName, ActionType.Button, usages: new string[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(Mod.kRotateCwActionName, ActionType.Button, usages: new string[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(Mod.kRotateCcwActionName, ActionType.Button, usages: new string[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(Mod.kElevUpActionName, ActionType.Button, usages: new string[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(Mod.kElevDownActionName, ActionType.Button, usages: new string[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(Mod.kDepthOutActionName, ActionType.Button, usages: new string[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(Mod.kDepthInActionName, ActionType.Button, usages: new string[] { Usages.kToolUsage })]
    public class Setting : ModSetting
    {
        public const string kSection = "Main";
        public const string kGeneralGroup = "General";
        public const string kAssetsGroup = "CustomAssets";
        public const string kKeybindingGroup = "KeyBindings";

        public Setting(IMod mod) : base(mod)
        {
            SetDefaults();
        }

        [SettingsUISlider(min = 80, max = 500, step = 10, scalarMultiplier = 1, unit = Unit.kInteger)]
        [SettingsUISection(kSection, kGeneralGroup)]
        public int RenderDistance { get; set; } = 240;

        [SettingsUISlider(min = 150, max = 200, step = 50, scalarMultiplier = 1, unit = Unit.kInteger)]
        [SettingsUISection(kSection, kGeneralGroup)]
        public int ScreenDistance { get; set; } = 150;

        [SettingsUISlider(min = 20, max = 250, step = 10, scalarMultiplier = 1, unit = Unit.kInteger)]
        [SettingsUISection(kSection, kGeneralGroup)]
        public int TransitSearchRadius { get; set; } = 120;

        private int m_SignLighting;

        /// <summary>Set from the mod panel: 0 sign models cast shadows, 1 they do not.</summary>
        [SettingsUIHidden]
        public int SignLighting
        {
            get => m_SignLighting;
            set => m_SignLighting = value == 1 ? 1 : 0;
        }

        private int m_PanelLanguage;

        /// <summary>Panel language picked in the mod panel; 0 follows the game.</summary>
        [SettingsUIHidden]
        public int PanelLanguage
        {
            get => m_PanelLanguage;
            set => m_PanelLanguage = value < 0 || value > BoardText.LanguageCount ? 0 : value;
        }

        [SettingsUIButton]
        [SettingsUISection(kSection, kAssetsGroup)]
        public bool OpenAssetsFolder
        {
            set => DynamicBoardUISystem.OpenAssetsFolder();
        }

        [SettingsUIButton]
        [SettingsUISection(kSection, kAssetsGroup)]
        public bool ReloadCustomAssets
        {
            set
            {
                // DB-16: Unified refresh path that updates both render assets AND React UI lists
                var world = World.DefaultGameObjectInjectionWorld;
                var ui = world?.GetExistingSystemManaged<DynamicBoardUISystem>();
                if (ui != null)
                {
                    ui.RefreshCustomAssetsAndSyncUI();
                }
                else
                {
                    world?.GetExistingSystemManaged<SignRenderSystem>()?.RefreshCustomAssets();
                }
            }
        }

        // Conflict-free Alt-modified defaults (and only active while Dynamic Boards tool is open)
        [SettingsUIKeyboardBinding(BindingKeyboard.B, Mod.kToggleToolActionName, alt: true, shift: true)]
        [SettingsUISection(kSection, kKeybindingGroup)]
        public ProxyBinding ToggleToolBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.E, Mod.kRotateCwActionName, alt: true)]
        [SettingsUISection(kSection, kKeybindingGroup)]
        public ProxyBinding RotateCwBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.Q, Mod.kRotateCcwActionName, alt: true)]
        [SettingsUISection(kSection, kKeybindingGroup)]
        public ProxyBinding RotateCcwBinding { get; set; }

        // RT-01: Use conflict-free Alt+PageUp / Alt+PageDown defaults so CS2 never reports a conflict
        // with built-in Shortcuts/ElevationUp (PageUp) & ElevationDown (PageDown).
        // Bare PageUp/PageDown (and Shift+PgUp/PgDn 5cm fine) work directly whenever Dynamic Boards tool is active!
        [SettingsUIKeyboardBinding(BindingKeyboard.PageUp, Mod.kElevUpActionName, alt: true)]
        [SettingsUISection(kSection, kKeybindingGroup)]
        public ProxyBinding ElevUpBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.PageDown, Mod.kElevDownActionName, alt: true)]
        [SettingsUISection(kSection, kKeybindingGroup)]
        public ProxyBinding ElevDownBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.RightArrow, Mod.kDepthOutActionName, alt: true)]
        [SettingsUISection(kSection, kKeybindingGroup)]
        public ProxyBinding DepthOutBinding { get; set; }

        [SettingsUIKeyboardBinding(BindingKeyboard.LeftArrow, Mod.kDepthInActionName, alt: true)]
        [SettingsUISection(kSection, kKeybindingGroup)]
        public ProxyBinding DepthInBinding { get; set; }

        [SettingsUIButton]
        [SettingsUISection(kSection, kKeybindingGroup)]
        public bool ResetBindings
        {
            set => ResetKeyBindings();
        }

        public override void SetDefaults()
        {
            RenderDistance = 240;
            ScreenDistance = 150;
            TransitSearchRadius = 120;
            PanelLanguage = 0;
        }
    }

    /// <summary>One source per game locale. Text comes from the zh/en pair or from the shared UiText table.</summary>
    public class SettingsLocale : IDictionarySource
    {
        public static readonly string[] LocaleIds =
        {
            "en-US", "zh-HANS", "zh-HANT", "de-DE", "fr-FR", "it-IT", "es-ES", "pt-BR", "ja-JP", "ko-KR", "pl-PL", "ru-RU"
        };

        private readonly Setting m_Setting;
        private readonly BoardLanguage m_Language;

        public SettingsLocale(Setting setting, string localeId)
        {
            m_Setting = setting;
            m_Language = BoardText.FromLocale(localeId);
        }

        private string T(string zh, string en) => UiText.For(m_Language, zh, en);

        public IEnumerable<KeyValuePair<string, string>> ReadEntries(IList<IDictionaryEntryError> errors, Dictionary<string, int> indexCounts)
        {
            return new Dictionary<string, string>
            {
                { m_Setting.GetSettingsLocaleID(), T("动态标牌", "Dynamic Boards") },
                { m_Setting.GetOptionTabLocaleID(Setting.kSection), T("常规设置", "General") },
                { m_Setting.GetOptionGroupLocaleID(Setting.kGeneralGroup), T("渲染与站点检测", "Rendering & Detection") },
                { m_Setting.GetOptionGroupLocaleID(Setting.kAssetsGroup), T("自定义字体与 PNG 背景", "Custom Fonts & PNG Backgrounds") },
                { m_Setting.GetOptionGroupLocaleID(Setting.kKeybindingGroup), T("快捷键（仅工具激活时生效，可自由改键）", "Key Bindings (Tool-Only)") },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.RenderDistance)), T("标牌模型距离（米）", "Sign model distance (m)") },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.RenderDistance)), T("中型标牌的基础距离。特大（XL）标牌最远可在 3 倍、超大（XXL）标牌可在 6 倍距离看到，大型标牌远处依然可见。超过该范围后隐藏整块标牌，牌面内容的显示距离也受此值限制。", "Base distance for a medium sign. XL shows up to 3x and XXL up to 6x farther (large signs stay visible from far away). Beyond that the entire sign is hidden. This also caps the content distance.") },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ScreenDistance)), T("牌面内容距离（米）", "Sign content distance (m)") },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ScreenDistance)), T("中型标牌上文字的基础距离：小型 0.8x、大型 1.3x、高型 1.2x、特大（XL）2.7x、超大（XXL）5.3x。超过后标牌保留外形和底色，不再绘制文字、图片和动画。", "Base distance for text on a medium sign: small 0.8x, large 1.3x, tall 1.2x, XL 2.7x, XXL 5.3x. Farther away a sign keeps its shape and solid colors without text, images or animation.") },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.TransitSearchRadius)), T("信息板站点搜索半径 (米)", "Transit Stop Search Radius (m)") },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.TransitSearchRadius)), T("信息板自动检测附近公交、电车、火车及地铁站点的半径。", "Radius around an Info Board to auto-detect Bus, Tram, Train, and Subway stops.") },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.OpenAssetsFolder)), T("打开自定义资源目录", "Open Custom Assets Folder") },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.OpenAssetsFolder)), T("打开 ModsData/DynamicBoard 目录，放入自定义 .ttf/.otf 字体与 .png 背景图。", "Opens ModsData/DynamicBoard where you can drop custom .ttf/.otf fonts and .png background images.") },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ReloadCustomAssets)), T("重新扫描字体与背景图", "Reload Fonts & PNG Backgrounds") },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ReloadCustomAssets)), T("重新加载新增的字体和 PNG 背景并刷新所有动态标牌。", "Rescans Fonts/ and Backgrounds/ folders and rebakes active signs.") },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ToggleToolBinding)), T("开启/关闭动态标牌工具", "Toggle Dynamic Boards Tool") },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ToggleToolBinding)), T("快捷切换动态标牌面板（默认 Alt+Shift+B，不占用系统按键）。", "Opens or closes the Dynamic Boards tool (default Alt+Shift+B).") },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.RotateCwBinding)), T("预览顺时针旋转 (+15°)", "Preview Rotate CW (+15°)") },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.RotateCwBinding)), T("默认 Alt+E，仅在动态标牌工具打开时生效。", "Rotates placement preview clockwise (only active while Dynamic Boards tool is open).") },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.RotateCcwBinding)), T("预览逆时针旋转 (-15°)", "Preview Rotate CCW (-15°)") },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.RotateCcwBinding)), T("默认 Alt+Q，仅在动态标牌工具打开时生效。", "Rotates placement preview counter-clockwise (only active while Dynamic Boards tool is open).") },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ElevUpBinding)), T("升高标牌 (Alt+PgUp / 激活时直按 PgUp)", "Raise Height (Alt+PgUp / PgUp)") },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ElevUpBinding)), T("默认绑定 Alt+PageUp 以避免与游戏内置高度键冲突；工具激活时亦可直接按 PageUp（按住 Shift 为 5cm 精调），不占用系统按键。", "Raises sign height (+0.2m, Shift for 5cm). Bare PageUp also works automatically while Dynamic Boards tool is active without conflicting with game shortcuts.") },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ElevDownBinding)), T("降低标牌 (Alt+PgDn / 激活时直按 PgDn)", "Lower Height (Alt+PgDn / PgDn)") },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ElevDownBinding)), T("默认绑定 Alt+PageDown 以避免与游戏内置高度键冲突；工具激活时亦可直接按 PageDown（按住 Shift 为 5cm 精调），不占用系统按键。", "Lowers sign height (-0.2m, Shift for 5cm). Bare PageDown also works automatically while Dynamic Boards tool is active without conflicting with game shortcuts.") },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.DepthOutBinding)), T("贴墙前移 (+5cm)", "Preview Wall Offset Forward (+5cm)") },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.DepthOutBinding)), T("默认 Alt+→，调整信息板远离墙面。", "Moves wall-mounted preview slightly outward from wall surface.") },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.DepthInBinding)), T("贴墙后移 (-5cm)", "Preview Wall Offset Backward (-5cm)") },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.DepthInBinding)), T("默认 Alt+←，调整信息板贴近墙面或深入室内。", "Moves wall-mounted preview slightly closer into wall/interior.") },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ResetBindings)), T("重置快捷键", "Reset Key Bindings") },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ResetBindings)), T("恢复动态标牌默认快捷键绑定。", "Restores default Dynamic Boards shortcuts.") },
                { m_Setting.GetBindingKeyLocaleID(Mod.kToggleToolActionName), T("切换动态标牌工具", "Toggle Dynamic Boards") },
                { m_Setting.GetBindingKeyLocaleID(Mod.kRotateCwActionName), T("预览顺时针旋转", "Rotate Preview CW") },
                { m_Setting.GetBindingKeyLocaleID(Mod.kRotateCcwActionName), T("预览逆时针旋转", "Rotate Preview CCW") },
                { m_Setting.GetBindingKeyLocaleID(Mod.kElevUpActionName), T("预览升高", "Raise Preview") },
                { m_Setting.GetBindingKeyLocaleID(Mod.kElevDownActionName), T("预览降低", "Lower Preview") },
                { m_Setting.GetBindingKeyLocaleID(Mod.kDepthOutActionName), T("贴墙前移", "Wall Depth Out") },
                { m_Setting.GetBindingKeyLocaleID(Mod.kDepthInActionName), T("贴墙后移", "Wall Depth In") },
                { m_Setting.GetBindingMapLocaleID(), T("动态标牌", "Dynamic Boards") }
            };
        }

        public void Unload() { }
    }
}
