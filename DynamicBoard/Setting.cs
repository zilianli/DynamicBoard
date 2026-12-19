using System.Collections.Generic;
using Colossal;
using Colossal.IO.AssetDatabase;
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
        }
    }

    public class LocaleEN : IDictionarySource
    {
        private readonly Setting m_Setting;
        public LocaleEN(Setting setting) => m_Setting = setting;

        public IEnumerable<KeyValuePair<string, string>> ReadEntries(IList<IDictionaryEntryError> errors, Dictionary<string, int> indexCounts)
        {
            return new Dictionary<string, string>
            {
                { m_Setting.GetSettingsLocaleID(), "Dynamic Boards" },
                { m_Setting.GetOptionTabLocaleID(Setting.kSection), "General" },

                { m_Setting.GetOptionGroupLocaleID(Setting.kGeneralGroup), "Rendering & Detection" },
                { m_Setting.GetOptionGroupLocaleID(Setting.kAssetsGroup), "Custom Fonts & PNG Backgrounds" },
                { m_Setting.GetOptionGroupLocaleID(Setting.kKeybindingGroup), "Key Bindings (Tool-Only)" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.RenderDistance)), "Sign model distance (m)" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.RenderDistance)), "Beyond this distance the entire sign is hidden. This also caps the screen distance." },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ScreenDistance)), "Sign content distance (m)" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ScreenDistance)), "Choose 150 or 200 m. Farther away, signs keep their shape and solid colors without text, images or animation." },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.TransitSearchRadius)), "Transit Stop Search Radius (m)" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.TransitSearchRadius)), "Radius around an Info Board to auto-detect Bus, Tram, Train, and Subway stops." },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.OpenAssetsFolder)), "Open Custom Assets Folder" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.OpenAssetsFolder)), "Opens ModsData/DynamicBoard where you can drop custom .ttf/.otf fonts and .png background images." },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ReloadCustomAssets)), "Reload Fonts & PNG Backgrounds" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ReloadCustomAssets)), "Rescans Fonts/ and Backgrounds/ folders and rebakes active signs." },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ToggleToolBinding)), "Toggle Dynamic Boards Tool" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ToggleToolBinding)), "Opens or closes the Dynamic Boards tool (default Alt+Shift+B)." },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.RotateCwBinding)), "Preview Rotate CW (+15°)" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.RotateCwBinding)), "Rotates placement preview clockwise (only active while Dynamic Boards tool is open)." },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.RotateCcwBinding)), "Preview Rotate CCW (-15°)" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.RotateCcwBinding)), "Rotates placement preview counter-clockwise (only active while Dynamic Boards tool is open)." },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ElevUpBinding)), "Raise Height (Alt+PgUp / PgUp)" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ElevUpBinding)), "Raises sign height (+0.2m, Shift for 5cm). Bare PageUp also works automatically while Dynamic Boards tool is active without conflicting with game shortcuts." },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ElevDownBinding)), "Lower Height (Alt+PgDn / PgDn)" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ElevDownBinding)), "Lowers sign height (-0.2m, Shift for 5cm). Bare PageDown also works automatically while Dynamic Boards tool is active without conflicting with game shortcuts." },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.DepthOutBinding)), "Preview Wall Offset Forward (+5cm)" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.DepthOutBinding)), "Moves wall-mounted preview slightly outward from wall surface." },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.DepthInBinding)), "Preview Wall Offset Backward (-5cm)" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.DepthInBinding)), "Moves wall-mounted preview slightly closer into wall/interior." },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ResetBindings)), "Reset Key Bindings" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ResetBindings)), "Restores default Dynamic Boards shortcuts." },

                { m_Setting.GetBindingKeyLocaleID(Mod.kToggleToolActionName), "Toggle Dynamic Boards" },
                { m_Setting.GetBindingKeyLocaleID(Mod.kRotateCwActionName), "Rotate Preview CW" },
                { m_Setting.GetBindingKeyLocaleID(Mod.kRotateCcwActionName), "Rotate Preview CCW" },
                { m_Setting.GetBindingKeyLocaleID(Mod.kElevUpActionName), "Raise Preview" },
                { m_Setting.GetBindingKeyLocaleID(Mod.kElevDownActionName), "Lower Preview" },
                { m_Setting.GetBindingKeyLocaleID(Mod.kDepthOutActionName), "Wall Depth Out" },
                { m_Setting.GetBindingKeyLocaleID(Mod.kDepthInActionName), "Wall Depth In" },
                { m_Setting.GetBindingMapLocaleID(), "Dynamic Boards" }
            };
        }

        public void Unload() { }
    }

    public class LocaleZH : IDictionarySource
    {
        private readonly Setting m_Setting;
        public LocaleZH(Setting setting) => m_Setting = setting;

        public IEnumerable<KeyValuePair<string, string>> ReadEntries(IList<IDictionaryEntryError> errors, Dictionary<string, int> indexCounts)
        {
            return new Dictionary<string, string>
            {
                { m_Setting.GetSettingsLocaleID(), "动态标牌" },
                { m_Setting.GetOptionTabLocaleID(Setting.kSection), "常规设置" },

                { m_Setting.GetOptionGroupLocaleID(Setting.kGeneralGroup), "渲染与站点检测" },
                { m_Setting.GetOptionGroupLocaleID(Setting.kAssetsGroup), "自定义字体与 PNG 背景" },
                { m_Setting.GetOptionGroupLocaleID(Setting.kKeybindingGroup), "快捷键（仅工具激活时生效，可自由改键）" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.RenderDistance)), "标牌模型距离（米）" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.RenderDistance)), "超过此距离隐藏整块标牌。牌面内容的显示距离也受此值限制。" },
                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ScreenDistance)), "牌面内容距离（米）" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ScreenDistance)), "可选 150 或 200 米。超过后只显示牌体和底色，停止绘制文字、图片和动画。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.TransitSearchRadius)), "信息板站点搜索半径 (米)" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.TransitSearchRadius)), "信息板自动检测附近公交、电车、火车及地铁站点的半径。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.OpenAssetsFolder)), "打开自定义资源目录" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.OpenAssetsFolder)), "打开 ModsData/DynamicBoard 目录，放入自定义 .ttf/.otf 字体与 .png 背景图。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ReloadCustomAssets)), "重新扫描字体与背景图" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ReloadCustomAssets)), "重新加载新增的字体和 PNG 背景并刷新所有动态标牌。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ToggleToolBinding)), "开启/关闭动态标牌工具" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ToggleToolBinding)), "快捷切换动态标牌面板（默认 Alt+Shift+B，不占用系统按键）。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.RotateCwBinding)), "预览顺时针旋转 (+15°)" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.RotateCwBinding)), "默认 Alt+E，仅在动态标牌工具打开时生效。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.RotateCcwBinding)), "预览逆时针旋转 (-15°)" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.RotateCcwBinding)), "默认 Alt+Q，仅在动态标牌工具打开时生效。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ElevUpBinding)), "升高标牌 (Alt+PgUp / 激活时直按 PgUp)" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ElevUpBinding)), "默认绑定 Alt+PageUp 以避免与游戏内置高度键冲突；工具激活时亦可直接按 PageUp（按住 Shift 为 5cm 精调），不占用系统按键。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ElevDownBinding)), "降低标牌 (Alt+PgDn / 激活时直按 PgDn)" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ElevDownBinding)), "默认绑定 Alt+PageDown 以避免与游戏内置高度键冲突；工具激活时亦可直接按 PageDown（按住 Shift 为 5cm 精调），不占用系统按键。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.DepthOutBinding)), "贴墙前移 (+5cm)" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.DepthOutBinding)), "默认 Alt+→，调整信息板远离墙面。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.DepthInBinding)), "贴墙后移 (-5cm)" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.DepthInBinding)), "默认 Alt+←，调整信息板贴近墙面或深入室内。" },

                { m_Setting.GetOptionLabelLocaleID(nameof(Setting.ResetBindings)), "重置快捷键" },
                { m_Setting.GetOptionDescLocaleID(nameof(Setting.ResetBindings)), "恢复动态标牌默认快捷键绑定。" },

                { m_Setting.GetBindingKeyLocaleID(Mod.kToggleToolActionName), "切换动态标牌工具" },
                { m_Setting.GetBindingKeyLocaleID(Mod.kRotateCwActionName), "预览顺时针旋转" },
                { m_Setting.GetBindingKeyLocaleID(Mod.kRotateCcwActionName), "预览逆时针旋转" },
                { m_Setting.GetBindingKeyLocaleID(Mod.kElevUpActionName), "预览升高" },
                { m_Setting.GetBindingKeyLocaleID(Mod.kElevDownActionName), "预览降低" },
                { m_Setting.GetBindingKeyLocaleID(Mod.kDepthOutActionName), "贴墙前移" },
                { m_Setting.GetBindingKeyLocaleID(Mod.kDepthInActionName), "贴墙后移" },
                { m_Setting.GetBindingMapLocaleID(), "动态标牌" }
            };
        }

        public void Unload() { }
    }
}
