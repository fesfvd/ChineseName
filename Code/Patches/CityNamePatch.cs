using System.Collections.Generic;
using Chinese_Name.utils;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

public class CityNamePatch : IPatch
{
    public void Initialize()
    {
        new Harmony(nameof(set_city_name)).Patch(AccessTools.Method(typeof(City), nameof(City.generateName)),
            postfix: new HarmonyMethod(typeof(CityNamePatch), nameof(set_city_name)));
    }
    [Hotfixable]
    private static void set_city_name(City __instance, Actor pActor)
    {
        if (__instance == null || pActor == null || pActor.asset == null) return;
        string race_id = __instance.data.original_actor_asset ?? pActor.asset.id;
        string template_id = $"{race_id}_city";
        var generator = NameStyleRuntime.GetGenerator(race_id, "city", template_id, out var context);
        if (generator == null && context == null) generator = CN_NameGeneratorLibrary.Instance.get("human_city");
        if (generator == null) return;

        var para = new Dictionary<string, string>();

        ParameterGetters.GetCityParameterGetter(generator.parameter_getter)(__instance, para);

        string name = NameStyleRuntime.Generate(generator, para, context);
        if (!string.IsNullOrEmpty(name)) __instance.data.name = name;
    }
}