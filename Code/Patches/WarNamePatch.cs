using System.Collections.Generic;
using Chinese_Name.lineage;
using HarmonyLib;

namespace Chinese_Name;

public class WarNamePatch : IPatch
{
    private static bool _initialized;

    public void Initialize()
    {
        if (_initialized) return;
        new Harmony(nameof(set_war_name)).Patch(AccessTools.Method(typeof(WarManager), nameof(WarManager.newWar)),
            postfix: new HarmonyMethod(typeof(WarNamePatch), nameof(set_war_name)));
        _initialized = true;
    }

    private static void set_war_name(War __result, Kingdom pAttacker, Kingdom pDefender, WarTypeAsset pType)
    {
        if (__result == null || pType == null) return;
        if (ImperialSystem.TryNameNewWar(__result, pAttacker, pDefender, pType)) return;
        if (RestorationSystem.TryNameNewWar(__result, pAttacker, pDefender, pType)) return;
        if (pDefender != null && pDefender.getAge() <= 1)
        {
            pType = WarTypeLibrary.rebellion;
        }

        var generator = CN_NameGeneratorLibrary.Instance.get(pType.name_template);
        if (generator == null) return;

        var para = new Dictionary<string, string>();
        ParameterGetters.GetWarParameterGetter(generator.parameter_getter)(__result, para);

        __result.data.name = generator.GenerateName(para);
    }
}
