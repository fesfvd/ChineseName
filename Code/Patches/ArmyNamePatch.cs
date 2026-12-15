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
        City city = __instance.getCity();
        Kingdom kingdom = __0 ?? city?.kingdom ?? __instance.getKingdom();
        __instance.data.get(DataS.army_designation, out string recorded);
        if (!ArmyNaming.TryGenerate(CN_NameGeneratorLibrary.Get("army_name"), kingdom?.data?.name,
                city?.data?.name, city != null && city.kingdom == kingdom && kingdom?.capital == city,
                recorded, out string name, out string designation)) return true;
        if (name != __instance.name) __instance.setName(name, true);
        __instance.data.set(DataS.army_designation, designation);
        return false;
    }
}
