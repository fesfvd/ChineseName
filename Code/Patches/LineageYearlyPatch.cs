using Chinese_Name.debug;
using Chinese_Name.lineage;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

/// <summary>
/// P4 低频调度：
///   MapBox.updateObjectAge 每游戏年调用一次（MapStats.updateWorldTime 里按年触发），
///   用来处理分宗脏集、每 20 年一致性维护，以及 SuccessionPending 的年度兜底重试。
///   City.setLeader / removeLeader 变化会提前解除空悬王国的年度节流。
/// </summary>
public class LineageYearlyPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(LineageYearlyPatch));

        harmony.Patch(AccessTools.Method(typeof(MapBox), "updateObjectAge"),
            postfix: new HarmonyMethod(GetType(), nameof(after_update_object_age)));

        harmony.Patch(AccessTools.Method(typeof(City), nameof(City.setLeader)),
            postfix: new HarmonyMethod(GetType(), nameof(after_set_leader)));

        harmony.Patch(AccessTools.Method(typeof(City), nameof(City.removeLeader)),
            prefix: new HarmonyMethod(GetType(), nameof(before_remove_leader)));
    }

    [Hotfixable]
    private static void after_update_object_age()
    {
        try
        {
            PatriarchalSystem.OnGameYear();
        }
        catch (System.Exception e)
        {
            // 这是原版每年的对象更新入口，异常穿出去会打断整年结算。
            UnityEngine.Debug.LogWarning("[CN_Lineage] 年度谱系调度异常：" + e);
        }

        try
        {
            ChronicleYearly.ObserveYear();
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Chronicle] 年度人口观察异常：" + e);
        }
    }

    [Hotfixable]
    private static void after_set_leader(City __instance, Actor pActor)
    {
        try
        {
            if (__instance != null) PatriarchalSystem.MarkKingdomForRetry(__instance.kingdom);
            PatriarchalSystem.MarkKingdomForRetry(pActor);
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 城主变更重试标记异常：" + e);
        }
    }

    [Hotfixable]
    private static void before_remove_leader(City __instance)
    {
        try
        {
            if (__instance != null) PatriarchalSystem.MarkKingdomForRetry(__instance.kingdom);
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 城主移除重试标记异常：" + e);
        }
    }
}
