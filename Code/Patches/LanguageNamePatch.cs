using System.Collections.Generic;
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name;

public class LanguageNamePatch : IPatch
{
    public void Initialize()
    {
        new Harmony(nameof(set_lang_name)).Patch(AccessTools.Method(typeof(Language), nameof(Language.generateName)),
            postfix: new HarmonyMethod(GetType(), nameof(set_lang_name)));
    }
    private static void set_lang_name(Language __instance, Actor pActor)
    {
        if (__instance == null || pActor == null || pActor.asset == null) return;
        var template_id = $"{pActor.asset.id}_lang";
        var generator = NameStyleRuntime.GetGenerator(pActor.asset.id, "language", template_id, out var context);
        if (generator == null && context == null) generator = CN_NameGeneratorLibrary.Instance.get("human_lang");
        if (generator == null) return;

        var para = new Dictionary<string, string>();

        ParameterGetters.GetLanguageParameterGetter(generator.parameter_getter)(__instance, para);

        string name = NameStyleRuntime.Generate(generator, para, context);
        if (!string.IsNullOrEmpty(name)) __instance.data.name = name;
    }
}