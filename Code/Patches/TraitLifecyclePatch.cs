using System;
using Chinese_Name.traits;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

/// <summary>
/// 太守特质的生命周期挂点（分则 T2.5）。
///
/// 原版换城主只有 City.setLeader / City.removeLeader 两个入口，
/// 前者不带前任信息，所以用 prefix 先把旧 leader 存进 __state，postfix 再对齐。
/// 其余漏网（旧档、直接改 leader 字段、外部模组）由年度对账兜住。
/// </summary>
public class TraitLifecyclePatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(TraitLifecyclePatch));

        harmony.Patch(AccessTools.Method(typeof(City), nameof(City.setLeader)),
            prefix: new HarmonyMethod(GetType(), nameof(on_set_leader_prefix)),
            postfix: new HarmonyMethod(GetType(), nameof(on_set_leader_postfix)));
        harmony.Patch(AccessTools.Method(typeof(City), nameof(City.removeLeader)),
            prefix: new HarmonyMethod(GetType(), nameof(on_remove_leader_prefix)),
            postfix: new HarmonyMethod(GetType(), nameof(on_remove_leader_postfix)));
    }

    [Hotfixable]
    private static void on_set_leader_prefix(City __instance, ref Actor __state)
    {
        __state = __instance != null ? __instance.leader : null;
    }

    [Hotfixable]
    private static void on_set_leader_postfix(City __instance, Actor __state)
    {
        try
        {
            // 不传 pActor：setLeader 有两个提前 return（城主为空、城主就是本国国王），
            // 参数里的那一份未必是最终生效的人，SyncGovernor 自己读 __instance.leader。
            TraitLifecycle.SyncGovernor(__instance, __state);
        }
        catch (Exception pException)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 太守特质同步失败: " + pException);
        }
    }

    [Hotfixable]
    private static void on_remove_leader_prefix(City __instance, ref Actor __state)
    {
        __state = __instance != null ? __instance.leader : null;
    }

    [Hotfixable]
    private static void on_remove_leader_postfix(City __instance, Actor __state)
    {
        try
        {
            TraitLifecycle.SyncGovernor(__instance, __state);
        }
        catch (Exception pException)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 太守特质同步失败: " + pException);
        }
    }
}
