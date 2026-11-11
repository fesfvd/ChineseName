using System.Collections.Generic;
using HarmonyLib;

namespace Chinese_Name;

public class FamilyNamePatch : IPatch
{
    public void Initialize()
    {
        new Harmony(nameof(FamilyNamePatch)).Patch(
            AccessTools.Method(typeof(Family), "generateName"),
            postfix: new HarmonyMethod(typeof(FamilyNamePatch), nameof(set_family_name)));
    }

    private static void set_family_name(Family __instance, Actor pActor)
    {
        if (__instance == null || __instance.data == null || pActor == null) return;
        var generator = NameStyleRuntime.GetGenerator(pActor.asset?.id, "family", "family_name", out var context);
        if (generator == null) return;
        var parameters = new Dictionary<string, string>();
        parameters["founder"] = pActor.getName();
        parameters["city"] = pActor.city?.name ?? string.Empty;
        parameters["kingdom"] = pActor.kingdom?.data.name ?? string.Empty;
        // 缺地望时由当前族的家庭方案提供地名，不借用另一族词库。
        string familyHome = pActor.city?.name;
        if (string.IsNullOrEmpty(familyHome)) familyHome = pActor.kingdom?.data.name;
        if (string.IsNullOrEmpty(familyHome)) familyHome = context == null
            ? WordLibraryManager.GetRandomWord("真实城名")
            : NameStyleRuntime.GetParameterWord(context, "family_home");
        parameters["family_home"] = familyHome ?? string.Empty;
        pActor.data.get(Chinese_Name.constants.DataS.family_name, out var familyName, "");
        parameters["family_name"] = familyName;
        string name = NameStyleRuntime.Generate(generator, parameters, context);
        if (!string.IsNullOrWhiteSpace(name)) __instance.data.name = name;
    }
}
