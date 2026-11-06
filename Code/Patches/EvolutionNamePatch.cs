using System.Collections.Generic;
using HarmonyLib;

namespace Chinese_Name;

public class EvolutionNamePatch : IPatch
{
    public void Initialize()
    {
        new Harmony(nameof(EvolutionNamePatch)).Patch(
            AccessTools.Method(typeof(ActorManager), nameof(ActorManager.evolutionEvent)),
            postfix: new HarmonyMethod(typeof(EvolutionNamePatch), nameof(set_evolution_name)));
    }

    private static void set_evolution_name(Actor __result, bool pAscension)
    {
        if (!pAscension || __result == null || !__result.hasSubspecies()) return;
        Subspecies subspecies = __result.subspecies;
        if (subspecies == null || subspecies.data == null) return;
        var generator = CN_NameGeneratorLibrary.Instance.get("evolution_subspecies");
        if (generator == null) return;
        var parameters = new Dictionary<string, string>();
        ParameterGetters.GetSubspeciesParameterGetter(generator.parameter_getter)(subspecies, parameters);
        string name = generator.GenerateName(parameters);
        if (!string.IsNullOrWhiteSpace(name)) subspecies.data.name = name;
    }
}
