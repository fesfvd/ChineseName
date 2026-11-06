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
        var generator = CN_NameGeneratorLibrary.Instance.get("family_name");
        if (generator == null) return;
        var parameters = new Dictionary<string, string>();
        parameters["founder"] = pActor.getName();
        parameters["city"] = pActor.city?.name ?? string.Empty;
        parameters["kingdom"] = pActor.kingdom?.data.name ?? string.Empty;
        // 家族名统一成「地名 + 姓 + 家/氏」：根族带地望，小宗另立时才能区分同姓不同地。
        // 城、国都取不到时退回随机真实城名，避免再出现光秃秃的「高氏」。
        string familyHome = pActor.city?.name;
        if (string.IsNullOrEmpty(familyHome)) familyHome = pActor.kingdom?.data.name;
        if (string.IsNullOrEmpty(familyHome)) familyHome = WordLibraryManager.GetRandomWord("真实城名");
        parameters["family_home"] = familyHome ?? string.Empty;
        pActor.data.get(Chinese_Name.constants.DataS.family_name, out var familyName, "");
        parameters["family_name"] = familyName;
        string name = generator.GenerateName(parameters);
        if (!string.IsNullOrWhiteSpace(name)) __instance.data.name = name;
    }
}
