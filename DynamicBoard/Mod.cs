using System;
using System.Collections.Generic;
using Colossal.IO.AssetDatabase;
using Colossal.Localization;
using Colossal.Logging;
using DynamicBoard.Core;
using DynamicBoard.Rendering;
using DynamicBoard.Systems;
using Game;
using Game.Input;
using Game.Modding;
using Game.SceneFlow;
using Unity.Entities;
using UnityEngine.InputSystem;

namespace DynamicBoard
{
    public class Mod : IMod
    {
        private struct BoundToolHandler
        {
            public ProxyAction Action;
            public Action<ProxyAction, InputActionPhase> Callback;
        }

        public static ILog log = LogManager.GetLogger($"{nameof(DynamicBoard)}.{nameof(Mod)}").SetShowsErrorsInUI(false);
        public static Setting InstanceSetting { get; private set; }

        public const string kToggleToolActionName = "ToggleDynamicBoardTool";
        public const string kRotateCwActionName = "DynamicBoardRotateCw";
        public const string kRotateCcwActionName = "DynamicBoardRotateCcw";
        public const string kElevUpActionName = "DynamicBoardElevUp";
        public const string kElevDownActionName = "DynamicBoardElevDown";
        public const string kDepthOutActionName = "DynamicBoardDepthOut";
        public const string kDepthInActionName = "DynamicBoardDepthIn";

        // RT-02: NEVER use inline instance field initializers on IMod!
        // CS2's ModManager instantiates IMod via FormatterServices.GetUninitializedObject(), bypassing instance constructors.
        private ProxyAction m_ToggleToolAction;
        private List<BoundToolHandler> m_BoundToolHandlers;
        private LocalizationManager m_Localization;

        public static ProxyAction RotateCwAction { get; private set; }
        public static ProxyAction RotateCcwAction { get; private set; }
        public static ProxyAction ElevUpAction { get; private set; }
        public static ProxyAction ElevDownAction { get; private set; }
        public static ProxyAction DepthOutAction { get; private set; }
        public static ProxyAction DepthInAction { get; private set; }

        public void OnLoad(UpdateSystem updateSystem)
        {
            // RT-02: Explicit instance initialization inside OnLoad + full exception logging before rethrow
            m_BoundToolHandlers = new List<BoundToolHandler>(6);
            m_ToggleToolAction = null;
            m_Localization = null;

            try
            {
                log.Info($"{nameof(DynamicBoard)} {nameof(OnLoad)}");

                if (GameManager.instance.modManager.TryGetExecutableAsset(this, out var asset))
                {
                    log.Info($"Current mod asset at {asset.path}");
                }

                ModDataPaths.EnsureDirectoriesExist();

                InstanceSetting = new Setting(this);
                InstanceSetting.RegisterInOptionsUI();
                m_Localization = GameManager.instance.localizationManager;
                foreach (string localeId in SettingsLocale.LocaleIds)
                    m_Localization.AddSource(localeId, new SettingsLocale(InstanceSetting, localeId));
                m_Localization.onActiveDictionaryChanged += OnGameLocaleChanged;
                OnGameLocaleChanged();

                InstanceSetting.RegisterKeyBindings();
                AssetDatabase.global.LoadSettings(nameof(DynamicBoard), InstanceSetting, new Setting(this));
                UiText.Language = (BoardLanguage)InstanceSetting.PanelLanguage;

                m_ToggleToolAction = InstanceSetting.GetAction(kToggleToolActionName);
                if (m_ToggleToolAction != null)
                {
                    m_ToggleToolAction.shouldBeEnabled = true;
                    m_ToggleToolAction.onInteraction += OnToggleToolInteraction;
                }

                // DB-18 + RT-02: Store explicit delegate references in OnLoad-initialized list for safe symmetrical cleanup
                RotateCwAction = BindToolAction(kRotateCwActionName, t => t.HandleRotateKey(15f));
                RotateCcwAction = BindToolAction(kRotateCcwActionName, t => t.HandleRotateKey(-15f));
                ElevUpAction = BindToolAction(kElevUpActionName, t => t.HandleElevationKey(0.2f));
                ElevDownAction = BindToolAction(kElevDownActionName, t => t.HandleElevationKey(-0.2f));
                DepthOutAction = BindToolAction(kDepthOutActionName, t => t.HandleDepthKey(0.05f));
                DepthInAction = BindToolAction(kDepthInActionName, t => t.HandleDepthKey(-0.05f));

                // DBQA44: Destroy old-world custom DynamicBoard entities alongside vanilla ClearSystem
                // strictly before SerializerSystem/ReadSystem deserializes the next save/map/new-game/main-menu!
                updateSystem.UpdateBefore<DynamicBoardClearSystem>(SystemUpdatePhase.Deserialize);

                updateSystem.UpdateAt<StreetSignLogicSystem>(SystemUpdatePhase.MainLoop);
                updateSystem.UpdateAt<TransitInfoLogicSystem>(SystemUpdatePhase.MainLoop);
                updateSystem.UpdateAt<SignRenderSystem>(SystemUpdatePhase.Rendering);
                updateSystem.UpdateBefore<DynamicBoardHandleSystem, Game.Rendering.OverlayRenderSystem>(SystemUpdatePhase.Rendering);
                updateSystem.UpdateAt<DynamicBoardToolSystem>(SystemUpdatePhase.ToolUpdate);
                updateSystem.UpdateAt<DynamicBoardUISystem>(SystemUpdatePhase.UIUpdate);
                updateSystem.UpdateAt<DynamicBoardTooltipSystem>(SystemUpdatePhase.UITooltip);

                log.Info($"{nameof(DynamicBoard)} {nameof(OnLoad)} completed successfully");
            }
            catch (Exception ex)
            {
                log.Error(ex, $"{nameof(DynamicBoard)} {nameof(OnLoad)} failed with exception");
                throw;
            }
        }

        private void OnGameLocaleChanged()
        {
            BoardText.SetGameLocale(m_Localization?.activeLocaleId);
        }

        private ProxyAction BindToolAction(string actionName, Action<DynamicBoardToolSystem> handler)
        {
            if (InstanceSetting == null)
                return null;

            var action = InstanceSetting.GetAction(actionName);
            if (action == null)
            {
                log.Warn($"DynamicBoard action '{actionName}' not found on Setting.");
                return null;
            }

            if (m_BoundToolHandlers == null)
                m_BoundToolHandlers = new List<BoundToolHandler>(6);

            action.shouldBeEnabled = false;
            Action<ProxyAction, InputActionPhase> callback = (_, phase) =>
            {
                if (phase != InputActionPhase.Performed)
                    return;
                var world = World.DefaultGameObjectInjectionWorld;
                var tool = world?.GetExistingSystemManaged<DynamicBoardToolSystem>();
                if (tool != null)
                {
                    handler(tool);
                }
            };
            action.onInteraction += callback;
            m_BoundToolHandlers.Add(new BoundToolHandler { Action = action, Callback = callback });
            return action;
        }

        private void OnToggleToolInteraction(ProxyAction action, InputActionPhase phase)
        {
            if (phase != InputActionPhase.Performed)
                return;

            var world = World.DefaultGameObjectInjectionWorld;
            var uiSystem = world?.GetExistingSystemManaged<DynamicBoardUISystem>();
            uiSystem?.ToggleTool();
        }

        /// <summary>
        /// RT-02: Fully null-safe and idempotent disposal, safe even when invoked after a bypassed constructor
        /// or a partially completed OnLoad.
        /// </summary>
        public void OnDispose()
        {
            try
            {
                log?.Info($"{nameof(DynamicBoard)} {nameof(OnDispose)}");
            }
            catch
            {
            }

            if (m_Localization != null)
            {
                try { m_Localization.onActiveDictionaryChanged -= OnGameLocaleChanged; } catch { }
                m_Localization = null;
            }

            if (m_ToggleToolAction != null)
            {
                try { m_ToggleToolAction.onInteraction -= OnToggleToolInteraction; } catch { }
                m_ToggleToolAction = null;
            }

            if (m_BoundToolHandlers != null)
            {
                for (int i = 0; i < m_BoundToolHandlers.Count; i++)
                {
                    var item = m_BoundToolHandlers[i];
                    if (item.Action != null && item.Callback != null)
                    {
                        try { item.Action.onInteraction -= item.Callback; } catch { }
                    }
                }
                m_BoundToolHandlers.Clear();
                m_BoundToolHandlers = null;
            }

            RotateCwAction = null;
            RotateCcwAction = null;
            ElevUpAction = null;
            ElevDownAction = null;
            DepthOutAction = null;
            DepthInAction = null;

            if (InstanceSetting != null)
            {
                try { InstanceSetting.UnregisterInOptionsUI(); } catch { }
                InstanceSetting = null;
            }
        }
    }
}
