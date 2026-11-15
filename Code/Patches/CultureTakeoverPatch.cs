using Chinese_Name.lineage;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>
/// 文化接管的三个挂接（宪法 2.6、D164）：
///   1. Culture.recalcBaseStats 后置 —— 新建、读档、任何特质变更都会经过这里，顺手剥 matriarchy
///      并按种族法度对齐兵役特质；
///   2. CultureManager.newCulture 后置 —— 兜住「建完立刻被读特质」的窗口；
///   3. BehChangeKingdomCulture.execute 前置换 false —— 原版唯一的王国换文化行为，整条停掉。
/// 只剥 matriarchy，其余 succession 特质不动（2.6.4）；关掉开关即全部回到原版（2.6.7、2.9.6）。
/// </summary>
public class CultureTakeoverPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(CultureTakeoverPatch));

        harmony.Patch(AccessTools.Method(typeof(Culture), "recalcBaseStats"),
            postfix: new HarmonyMethod(GetType(), nameof(after_recalc_base_stats)));

        harmony.Patch(AccessTools.Method(typeof(CultureManager), nameof(CultureManager.newCulture)),
            postfix: new HarmonyMethod(GetType(), nameof(after_new_culture)));

        harmony.Patch(AccessTools.Method(typeof(BehChangeKingdomCulture), nameof(BehChangeKingdomCulture.execute)),
            prefix: new HarmonyMethod(GetType(), nameof(before_change_kingdom_culture)));
    }

    private static void after_recalc_base_stats(Culture __instance)
    {
        CultureTakeover.ApplyLaw(__instance);
    }

    private static void after_new_culture(Culture __result)
    {
        CultureTakeover.ApplyLaw(__result);
    }

    private static bool before_change_kingdom_culture()
    {
        return !PatriarchalSystem.CultureTakeover;
    }
}
