using System;
using System.Collections.Generic;
using System.Reflection;
using NeoModLoader.api;
using NeoModLoader.General;
using System.IO;

namespace Chinese_Name
{
    class ModClass : BasicMod<ModClass>, IReloadable
    {
        internal Dictionary<string, string> GlobalParameters = new();

        private void Update()
        {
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
        }

        protected override void OnModLoad()
        {
            WordLibraryManager.Instance.init();
            CN_NameGeneratorLibrary.Instance.init();
            LoadLocales();
            Chinese_Name.ui.kit.UiFont.Prime();
            NameModeSettings.Initialize(GetConfig());
            CN_NameGeneratorLibrary.Instance.ApplyProfile(NameModeSettings.HumanWestern,
                                                           NameModeSettings.OtherSpeciesAssimilation);

            Config.isEditor = true;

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