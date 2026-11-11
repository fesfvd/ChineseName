using System.Collections.Generic;
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name;

public class ClanNamePatch : IPatch
{
    public void Initialize()
    {
       new Harmony(nameof(set_clan_name)).Patch(AccessTools.Method(typeof(Clan), nameof(Clan.newClan)),
           postfix: new HarmonyMethod(AccessTools.Method(GetType(), nameof(set_clan_name))));
       new Harmony(nameof(set_clan_motto)).Patch(AccessTools.Method(typeof(Clan), nameof(Clan.getMotto)),
           prefix: new HarmonyMethod(AccessTools.Method(GetType(), nameof(set_clan_motto))));
    }

    private static bool set_clan_motto(Clan __instance)
    {
        if (__instance == null || __instance.data == null) return true;
        if (!string.IsNullOrWhiteSpace(__instance.data.motto)) return true;
        var generator = CN_NameGeneratorLibrary.Instance.get("clan_mottos");
        if (generator == null) return true;

        var para = new Dictionary<string, string>();

        ParameterGetters.GetClanParameterGetter(generator.parameter_getter)(__instance, null, para);

        __instance.data.motto = generator.GenerateName(para);
        return true;
    }

    private static void set_clan_name(Clan __instance, Actor pFounder)
    {
    if (__instance == null || pFounder == null || pFounder.asset == null) return;
    // 名字是懒生成的，不先落名会取到“无名”，族名与族姓从此不一致
    pFounder.getName();
    string race_id = __instance.data.original_actor_asset ?? pFounder.asset.id;
    string template_id = $"{race_id}_clan";
    var generator = NameStyleRuntime.GetGenerator(race_id, "clan", template_id, out var context);
    if (generator == null && context == null) generator = CN_NameGeneratorLibrary.Instance.get("human_clan");
    if (generator == null) return;

        var para = new Dictionary<string, string>();

        ParameterGetters.GetClanParameterGetter(generator.parameter_getter)(__instance, pFounder, para);

        string name = NameStyleRuntime.Generate(generator, para, context);
        if (!string.IsNullOrEmpty(name)) __instance.data.name = name;
    }

}