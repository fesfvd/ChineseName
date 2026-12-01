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
        harmony.Patch(AccessTools.Method(typeof(Plot), nameof(Plot.updateProgressTarget)),
            prefix: new HarmonyMethod(typeof(UsurpationPlotPatch), nameof(BeforeProgress)));
        harmony.Patch(AccessTools.Method(typeof(AssetManager), nameof(AssetManager.init)),
            postfix: new HarmonyMethod(typeof(UsurpationPlotPatch), nameof(AfterAssetInit)));
        harmony.Patch(AccessTools.Method(typeof(BehTryNewPlot), "fillRandomPlots"),
            postfix: new HarmonyMethod(typeof(UsurpationPlotPatch), nameof(AfterFillRandomPlots)));
        UsurpationPlots.EnsureAsset();
        _initialized = true;
    }

    private static void AfterAssetInit() => UsurpationPlots.EnsureAsset();

    private static void AfterFillRandomPlots(Actor __0, IList<PlotAsset> __1) =>
        UsurpationPlots.ShapeAttempt(__0, __1);
    private static bool BeforeProgress(Plot __instance, Actor pActor, ref bool __result)
    {
        if (!UsurpationPlots.IsOurs(__instance)) return true;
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
