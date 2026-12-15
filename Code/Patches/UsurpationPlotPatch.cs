using Chinese_Name.lineage;
using Chinese_Name.debug;
using HarmonyLib;
using System.Collections.Generic;

namespace Chinese_Name;

/// <summary>接入原版阴谋选取及本资产的结算。</summary>
public sealed class UsurpationPlotPatch : IPatch
{
    private static bool _initialized;
    public void Initialize()
    {
        if (_initialized) return;
        var harmony = new Harmony(nameof(UsurpationPlotPatch));
        harmony.Patch(AccessTools.Method(typeof(PlotManager), nameof(PlotManager.tryStartPlot)),
            prefix: new HarmonyMethod(typeof(UsurpationPlotPatch), nameof(BeforeStart)));
        harmony.Patch(AccessTools.Method(typeof(Plot), nameof(Plot.updateProgressTarget)),
            prefix: new HarmonyMethod(typeof(UsurpationPlotPatch), nameof(BeforeProgress)));
        harmony.Patch(AccessTools.Method(typeof(AssetManager), nameof(AssetManager.init)),
            postfix: new HarmonyMethod(typeof(UsurpationPlotPatch), nameof(AfterAssetInit)));
        harmony.Patch(AccessTools.Method(typeof(BehTryNewPlot), "fillRandomPlots"),
            postfix: new HarmonyMethod(typeof(UsurpationPlotPatch), nameof(AfterFillRandomPlots)));
        AfterAssetInit();
        _initialized = true;
    }

    private static void AfterAssetInit()
    {
        UsurpationPlots.EnsureAsset();
        ImperialContestPlots.EnsureAsset();
    }

    private static void AfterFillRandomPlots(Actor __0, IList<PlotAsset> __1)
    {
        if (!PoliticalEligibility.CanHoldOffice(__0))
            for (int i = __1.Count - 1; i >= 0; i--)
                if (IsPolitical(__1[i])) __1.RemoveAt(i);
        UsurpationPlots.ShapeAttempt(__0, __1);
    }

    private static bool IsPolitical(PlotAsset asset) => asset?.group_id == "diplomacy";

    private static bool BeforeStart(Actor __0, PlotAsset __1, ref bool __result)
    {
        if (!IsPolitical(__1) || PoliticalEligibility.CanHoldOffice(__0)) return true;
        __result = false;
        return false;
    }

    private static bool BeforeProgress(Plot __instance, Actor pActor, ref bool __result)
    {
        if (ImperialContestPlots.IsOurs(__instance) && ImperialContestPlots.WaitingForRanking())
        {
            __result = false;
            return false;
        }
        if (!UsurpationPlots.IsOurs(__instance))
        {
            if (!IsPolitical(__instance.getAsset()) || PoliticalEligibility.CanHoldOffice(pActor)) return true;
            __instance.finishPlot(PlotState.Cancelled, pActor);
            __result = false;
            return false;
        }
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly) { __result = false; return false; }
        if (!UsurpationPlots.Continue(pActor)) { __result = false; return false; }
        if (__instance.data.progress_current < __instance.getProgressMax()) return true;
        UsurpationPlots.TryAttempt(__instance, out CoupAttempt attempt);
        bool applied = UsurpationPlots.Resolve(__instance,pActor);
        if (applied) UsurpationPlots.FinishRecorded(__instance, pActor, attempt);
        __result = applied;
        return false;
    }
}
