using System.Collections.Generic;
using HarmonyLib;

namespace Chinese_Name;

public class ArmyNamePatch : IPatch
{
    public void Initialize()
    {
        new Harmony(nameof(ArmyNamePatch)).Patch(
            AccessTools.Method(typeof(Army), "generateName"),
            postfix: new HarmonyMethod(typeof(ArmyNamePatch), nameof(set_army_name)));
    }

    private static void set_army_name(Army __instance, Kingdom pKingdom)
    {
        if (__instance == null || __instance.data == null || __instance.data.custom_name) return;
        Kingdom kingdom = pKingdom ?? __instance.getKingdom();
        var generator = CN_NameGeneratorLibrary.Instance.get("army_name");
        if (generator == null) return;
        var parameters = new Dictionary<string, string>();
        parameters["kingdom"] = kingdom?.data.name ?? string.Empty;
        parameters["city"] = __instance.getCity()?.name ?? string.Empty;
        string name = generator.GenerateName(parameters);
        if (!string.IsNullOrWhiteSpace(name)) __instance.data.name = name;
    }
}
