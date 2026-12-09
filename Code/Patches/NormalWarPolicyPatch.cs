using System;
using System.Collections.Generic;
using Chinese_Name.lineage;
using HarmonyLib;

namespace Chinese_Name;

public sealed class NormalWarPolicyPatch : IPatch
{
    private static bool _initialized;

    public void Initialize()
    {
        if (_initialized) return;
        var harmony = new Harmony(nameof(NormalWarPolicyPatch));
        harmony.Patch(AccessTools.Method(typeof(AssetManager), nameof(AssetManager.init)),
            postfix: new HarmonyMethod(GetType(), nameof(AfterAssets)));
        harmony.Patch(AccessTools.Method(typeof(BehTryNewPlot), nameof(BehTryNewPlot.execute)),
            prefix: new HarmonyMethod(GetType(), nameof(BeginAttempt)),
            finalizer: new HarmonyMethod(GetType(), nameof(EndAttempt)));
        harmony.Patch(AccessTools.Method(typeof(DiplomacyHelpers), nameof(DiplomacyHelpers.isWarNeeded)),
            prefix: new HarmonyMethod(GetType(), nameof(WarNeeded)));
        harmony.Patch(AccessTools.Method(typeof(DiplomacyHelpers), nameof(DiplomacyHelpers.getWarTarget)),
            prefix: new HarmonyMethod(GetType(), nameof(WarTarget)));
        harmony.Patch(AccessTools.Method(typeof(WarManager), nameof(WarManager.newWar),
                new[] { typeof(Kingdom), typeof(Kingdom), typeof(WarTypeAsset) }),
            postfix: new HarmonyMethod(GetType(), nameof(AfterDeclaration)));
        harmony.Patch(AccessTools.Method(typeof(Kingdom), nameof(Kingdom.getWars), new[] { typeof(bool) }),
            postfix: new HarmonyMethod(GetType(), nameof(FilterVanillaPeaceWars)));
        harmony.Patch(AccessTools.Method(typeof(Kingdom), nameof(Kingdom.hasEnemies), Type.EmptyTypes),
            prefix: new HarmonyMethod(GetType(), nameof(DuringDefensiveAllianceCheck)));
        NormalWarPolicyService.Bind();
        _initialized = true;
    }

    private static void AfterAssets() => NormalWarPolicyService.Bind();
    private static void BeginAttempt(out int __state)
    {
        __state = NormalWarPolicyService.AiAttemptDepth;
        NormalWarPolicyService.AiAttemptDepth++;
    }
    private static Exception EndAttempt(Exception __exception, int __state)
    {
        NormalWarPolicyService.AiAttemptDepth = __state;
        return __exception;
    }
    private static bool WarNeeded(Kingdom __0, ref bool __result)
    {
        if (__0 == null || NormalWarPolicyService.PolicyKingdom != __0) return true;
        __result = NormalWarPolicyService.CanConsider(__0);
        return false;
    }
    private static bool WarTarget(Kingdom __0, ref Kingdom __result)
    {
        if (__0 == null || NormalWarPolicyService.PolicyKingdom != __0) return true;
        __result = NormalWarPolicyService.SelectTarget(__0);
        return false;
    }

    private static void AfterDeclaration(Kingdom __0, Kingdom __1, War __result) =>
        NormalWarPolicyService.MarkDeclaredWar(__0, __1, __result);

    private static void FilterVanillaPeaceWars(Kingdom __instance, ref IEnumerable<War> __result)
    {
        if (NormalWarPolicyService.VanillaPeaceKingdom == __instance)
            __result = WithoutModelPeaceWars(__instance, __result);
    }

    private static IEnumerable<War> WithoutModelPeaceWars(Kingdom kingdom, IEnumerable<War> wars)
    {
        foreach (War war in wars)
            if (!NormalWarPolicyService.IsModelPeaceWar(kingdom, war)) yield return war;
    }

    private static bool DuringDefensiveAllianceCheck(Kingdom __instance, ref bool __result)
    {
        if (NormalWarPolicyService.DefensiveAllianceApplicant != __instance) return true;
        __result = false;
        return false;
    }
}
