using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NeoModLoader.api;
using NeoModLoader.constants;
using NeoModLoader.General;
using System.IO;

namespace Chinese_Name
{
    class ModClass : BasicMod<ModClass>, IReloadable
    {
        internal Dictionary<string, string> GlobalParameters = new();

        private int _paramsYear = int.MinValue;
        private int _paramsMonth = int.MinValue;

        private void Update()
        {
            // P0-7：全局参数只随游戏年月变化，原来每帧重拼（月份名、年号、干支各一次
            // 本地化查表）。改成年月变了才刷新，空世界直接跳过。
            if (World.world == null) return;

            int year = Date.getCurrentYear();
            int month = Date.getCurrentMonth();
            if (year == _paramsYear && month == _paramsMonth) return;

            _paramsYear = year;
            _paramsMonth = month;
            foreach (var getter in ParameterGetters.global_parameter_getters)
            {
                getter(GlobalParameters);
            }
        }

        private void LoadLocales()
        {
            string localeDir = GetLocaleFilesDirectory(GetDeclaration());
            LM.LoadLocale("cz", Path.Combine(localeDir, "cz.json"));
            LM.LoadLocale("ch", Path.Combine(localeDir, "ch.json"));
            LM.ApplyLocale();
        }

        public void Reload()
        {
            LoadLocales();
            WordLibraryManager.Instance.Reload();
            CN_NameGeneratorLibrary.Instance.Reload();
            NameStyleRuntime.Initialize();
        }

        private IEnumerator Start()
        {
            // NML 在 OnModLoad 返回后才激活对象，Unity 随后执行 Start 协程。
            while (!Config.game_loaded || SmoothLoader.isLoading())
            {
                yield return null;
            }

            NameModeSettings.ApplyMapDisplayOptions();
            DebugConfig.setOption(DebugOption.DebugButton, true);

            string status = $"[CN_Startup] 军队人数={DebugConfig.isOn(DebugOption.ShowAmountNearArmy)}" +
                $"，城市士兵数={DebugConfig.isOn(DebugOption.ShowWarriorsCityText)}" +
                $"，调试入口={DebugConfig.isOn(DebugOption.DebugButton)}";
            LogInfo(status);

            yield return ui.ModWelcomeWindow.ShowOnce();
            yield return UpdateChecker.CheckAndShow();
        }

        protected override void OnModLoad()
        {
            ChineseNameLoadGuard.Install();
            ModConfig config = GetConfig();
            NameModeSettings.MigrateLegacyConfig(config, Paths.ModsConfigPath, GetDeclaration().UID);
            NameModeSettings.Initialize(config);
            WordLibraryManager.Instance.init();
            CN_NameGeneratorLibrary.Instance.init();
            NameStyleRuntime.Initialize();
            LoadLocales();
            Chinese_Name.ui.kit.UiFont.Prime();

            Type[] types = Assembly.GetExecutingAssembly().GetTypes();
            // 虽然可以直接patch getName和getNameFromTemplate, 但那样无法获取更多的参数
            foreach (Type type in types)
            {
                if (type.GetInterface(nameof(IPatch)) != null)
                {
                    try
                    {
                        IPatch patch = (IPatch)type.GetConstructor(new Type[] { }).Invoke(new object[] { });
                        patch.Initialize();
                    }
                    catch (Exception e)
                    {
                        LogWarning("Failed to initialize patch: " + type.Name);
                        LogWarning(e.ToString());
                    }
                }
            }
        }
    }
}
