using System.Collections.Generic;
using HarmonyLib;

namespace Chinese_Name;

public class WildKingdomNamePatch : IPatch
{
    public void Initialize()
    {
        new Harmony(nameof(WildKingdomNamePatch)).Patch(
            AccessTools.Method(typeof(WildKingdomsManager), "newWildKingdom"),
            postfix: new HarmonyMethod(typeof(WildKingdomNamePatch), nameof(set_wild_kingdom_name)));
    }

    private static void set_wild_kingdom_name(Kingdom __result, KingdomAsset pAsset)
    {
        if (__result == null || __result.data == null || pAsset == null) return;
        var generator = CN_NameGeneratorLibrary.Instance.get("wild_kingdom_name");
        if (generator == null) return;
        var parameters = new Dictionary<string, string>();
        parameters["id"] = pAsset.id ?? string.Empty;
        parameters["type"] = pAsset.id ?? string.Empty;
        string name = generator.GenerateName(parameters);
        if (!string.IsNullOrWhiteSpace(name)) __result.data.name = name;
    }
}
