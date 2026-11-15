using System.Collections.Generic;
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name;

public class CultureNamePatch : IPatch
{
    public void Initialize()
    {
        new Harmony(nameof(set_culture_name)).Patch(AccessTools.Method(typeof(Culture), nameof(Culture.createCulture)),
            postfix: new HarmonyMethod(GetType(), nameof(set_culture_name)));

    }

    private static void set_culture_name(Culture __instance, Actor pActor)
    {
        if (__instance == null || pActor == null || pActor.asset == null) return;
        string race_id = __instance.data.original_actor_asset ?? pActor.asset.id;
        string template_id = $"{race_id}_culture";
        var generator = NameStyleRuntime.GetGenerator(race_id, "culture", template_id, out var context);
        if (generator == null && context == null) generator = CN_NameGeneratorLibrary.Instance.get("human_culture");
        if (generator == null) return;

        var para = new Dictionary<string, string>();

        ParameterGetters.GetCultureParameterGetter(generator.parameter_getter)(__instance, para);
        string name = NameStyleRuntime.Generate(generator, para, context);
        if (!string.IsNullOrEmpty(name)) __instance.data.name = name;

    }

}