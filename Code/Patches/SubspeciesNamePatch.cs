using System.Collections.Generic;
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name;

public class SubspeciesNamePatch : IPatch
{
    public void Initialize()
    {
        new Harmony(nameof(set_subspecies_name)).Patch(AccessTools.Method(typeof(Subspecies), nameof(Subspecies.generateName)),
            postfix: new HarmonyMethod(GetType(), nameof(set_subspecies_name)));
    }
    private static void set_subspecies_name(Subspecies __instance)
    {
        if (__instance == null || __instance.data == null || string.IsNullOrEmpty(__instance.species_id)) return;
        // 根据物种ID选择不同的模板
        string template_id;
        if (__instance.species_id == "human")
        {
            template_id = "human_subspecies";
        }
        else if (__instance.species_id == "elf")
        {
            template_id = "elf_subspecies";
        }
        else if (__instance.species_id == "dwarf")
        {
            template_id = "dwarf_subspecies";
        }
        else if (__instance.species_id == "orc")
        {
            template_id = "orc_subspecies";
        }
        else
        {
            template_id = "nonhuman_subspecies";
        }
        
        var generator = NameStyleRuntime.GetGenerator(__instance.species_id, "subspecies", template_id, out var context);
        if (generator == null) return;

        var para = new Dictionary<string, string>();

        ParameterGetters.GetSubspeciesParameterGetter(generator.parameter_getter)(__instance, para);

        string name = NameStyleRuntime.Generate(generator, para, context);
        if (!string.IsNullOrEmpty(name)) __instance.data.name = name;
    }
}