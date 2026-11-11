using System.Collections.Generic;
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name;

public class ReligionNamePatch : IPatch
{
    public void Initialize()
    {
        new Harmony(nameof(set_religion_name)).Patch(AccessTools.Method(typeof(Religion), nameof(Religion.generateName)),
            postfix: new HarmonyMethod(GetType(), nameof(set_religion_name)));
    }
    private static void set_religion_name(Religion __instance, Actor pActor)
    {
        if (__instance == null || __instance.data == null) return;
        string template_id = $"{__instance.data.creator_species_id}_religion";
        var generator = NameStyleRuntime.GetGenerator(__instance.data.creator_species_id, "religion", template_id, out var context);
        if (generator == null && context == null) generator = CN_NameGeneratorLibrary.Instance.get("human_religion");

        if (generator != null)
        {
            var para = new Dictionary<string, string>();
            ParameterGetters.GetReligionParameterGetter(generator.parameter_getter)(__instance, para);
            string name = NameStyleRuntime.Generate(generator, para, context);
            if (!string.IsNullOrEmpty(name))
            {
                __instance.data.name = name;
                return;
            }
        }

        if (context != null) return;
        string religionName = WordLibraryManager.GetRandomWord("宗教名");
        if (!string.IsNullOrEmpty(religionName))
        {
            __instance.data.name = religionName;
        }
    }
}