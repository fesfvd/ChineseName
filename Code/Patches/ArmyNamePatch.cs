using System.Collections.Generic;
using Chinese_Name.constants;
using HarmonyLib;

namespace Chinese_Name;

public class ArmyNamePatch : IPatch
{
    public void Initialize()
    {
        var harmony = new Harmony(nameof(ArmyNamePatch));
        var target = AccessTools.Method(typeof(Army), "generateName");
        if (Harmony.GetPatchInfo(target)?.Owners.Contains(harmony.Id) == true) return;
        harmony.Patch(target, prefix: new HarmonyMethod(typeof(ArmyNamePatch), nameof(before_generate_name)));
    }

    private static bool before_generate_name(Army __instance, Kingdom __0)
    {
        if (__instance?.data == null || __instance.data.custom_name) return true;
        string country = (__0 ?? __instance.getKingdom())?.data?.name;
        string city = __instance.getCity()?.data?.name;
        var generator = CN_NameGeneratorLibrary.Get("army_name");
        if (generator == null || string.IsNullOrWhiteSpace(country) || string.IsNullOrWhiteSpace(city)) return true;
        __instance.data.get(DataS.army_designation, out string designation);
        var parameters = new Dictionary<string, string> {
            ["kingdom"] = country, ["city"] = city, ["designation"] = designation
        };
        string name = generator.GenerateName(parameters);
        if (string.IsNullOrWhiteSpace(name) || !parameters.TryGetValue("designation", out designation) ||
            string.IsNullOrWhiteSpace(designation)) return true;
        if (name != __instance.name) __instance.setName(name, true);
        __instance.data.set(DataS.army_designation, designation);
        return false;
    }
}
