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
        parameters["family_name"] = ResolveFamilySurname(__instance, pActor, familyName);
        string name = NameStyleRuntime.Generate(generator, parameters, context);
        if (!string.IsNullOrWhiteSpace(name)) __instance.data.name = name;
    }

    /// <summary>
    /// 家庭冠姓载体（宪法：族属父系随父；精灵平权亦随父，T-20261114-013）。
    /// 原版怀孕链路以孕妇为第一创始人建家庭（BabyMaker.makeBaby → newFamily(mother, tile, father)），
    /// 直接用 pActor 的姓会让家庭全部挂母姓。故取男创始人：pActor 本身是男性即用他，
    /// 否则看第二创始人（父亲）；父姓缺失或不在场才回退第一创始人的姓，不让家庭名落空。
    /// </summary>
    private static string ResolveFamilySurname(Family pFamily, Actor pActor, string pOwnSurname)
    {
        if (pActor.data != null && pActor.data.sex == ActorSex.Male) return pOwnSurname;
        if (pFamily.data.main_founder_id_2 <= 0L || World.world == null || World.world.units == null)
            return pOwnSurname;

        Actor other = World.world.units.get(pFamily.data.main_founder_id_2);
        if (other == null || other.data == null || other.isRekt()) return pOwnSurname;
        if (other.data.sex != ActorSex.Male) return pOwnSurname;
        other.data.get(Chinese_Name.constants.DataS.family_name, out var otherSurname, "");
        return string.IsNullOrEmpty(otherSurname) ? pOwnSurname : otherSurname;
    }
}
