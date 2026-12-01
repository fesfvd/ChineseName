using System.Collections.Generic;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

/// <summary>
/// 摘掉原版两条「族法私刑」决策。
///   blood_pact  → banish_unruly_clan_members：宗子遍历族人，对敌视者 setClan(null)，直接抹掉族籍；
///   deathbound → kill_unruly_clan_members：同上，改为 getHitFullHealth 处死。
/// 两者的触发条件都只有「本人是宗子 + 本国正在交战」，与「不胜任」无关，
/// 且绕过宗法制「出族只能由宗法判定」的整条链路（save25 里明朝皇帝断籍即此路径）。
/// 处置：只摘决策、不删特质——两条特质的战力加成（warfare 1 / 5）保留；
/// 氏族实例的决策表在 recalc 时重建，故在重建之后剔除，老档读入同样即时生效。
/// 宪法分则 T1.10。
/// </summary>
public class VanillaClanLawPatch : IPatch
{
    internal const string BanishedDecision = "banish_unruly_clan_members";
    internal const string KilledDecision = "kill_unruly_clan_members";

    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(VanillaClanLawPatch));

        // 氏族实例的决策表由特质汇总而来，读档、授予、复制都走这里；
        // 只改特质资产管不到已经算好的实例，所以在汇总完成之后剔除。
        harmony.Patch(AccessTools.Method(typeof(Clan), "recalcBaseStats"),
            postfix: new HarmonyMethod(GetType(), nameof(on_clan_recalc_base_stats)));

        // 兜底：任何仍持有这两条决策的旧实例（读档缓存、其他模组改回）都点不出去。
        harmony.Patch(AccessTools.Method(typeof(DecisionsLibrary), nameof(DecisionsLibrary.init)),
            postfix: new HarmonyMethod(GetType(), nameof(on_decisions_init)));
    }

    [Hotfixable]
    private static void on_clan_recalc_base_stats(Clan __instance)
    {
        if (__instance == null) return;

        List<DecisionAsset> decisions = __instance.decisions_assets;
        if (decisions == null || decisions.Count == 0) return;

        decisions.RemoveAll(IsClanLawDecision);
    }

    [Hotfixable]
    private static void on_decisions_init(DecisionsLibrary __instance)
    {
        if (__instance == null) return;

        Disable(__instance, BanishedDecision);
        Disable(__instance, KilledDecision);
    }

    private static bool IsClanLawDecision(DecisionAsset pDecision)
    {
        if (pDecision == null) return false;

        string id = pDecision.id;
        return id == BanishedDecision || id == KilledDecision;
    }

    private static void Disable(DecisionsLibrary pLibrary, string pDecisionId)
    {
        DecisionAsset decision = pLibrary.get(pDecisionId);
        if (decision == null) return;

        decision.action_check_launch = NeverLaunch;
    }

    private static bool NeverLaunch(Actor pActor)
    {
        return false;
    }
}
