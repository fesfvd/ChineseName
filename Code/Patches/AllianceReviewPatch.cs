using System;
using Chinese_Name.lineage;
using HarmonyLib;

namespace Chinese_Name;

public class AllianceReviewPatch : IPatch
{
    private static MapStats _worldStats;
    private static int _lastYear;
    private static bool _hasPending;
    private static bool _diplomacyChanged;

    public void Initialize()
    {
        var harmony = new Harmony(nameof(AllianceReviewPatch));
        if (Harmony.HasAnyPatches(harmony.Id)) return;
        var changed = new HarmonyMethod(GetType(), nameof(AfterDiplomacyChanged));
        harmony.Patch(AccessTools.Method(typeof(MapStats), "updateWorldTime"),
            postfix: new HarmonyMethod(GetType(), nameof(AfterWorldTime)));
        harmony.Patch(AccessTools.Method(typeof(WarManager), nameof(WarManager.warStateChanged)),
            postfix: changed);
        harmony.Patch(AccessTools.Method(typeof(Alliance), nameof(Alliance.join)), postfix: changed);
        harmony.Patch(AccessTools.Method(typeof(Alliance), nameof(Alliance.leave)), postfix: changed);
    }

    private static void AfterDiplomacyChanged() => _diplomacyChanged |= _hasPending;

    private static void AfterWorldTime(MapStats __instance)
    {
        int year = Date.getCurrentYear();
        bool yearly = !ReferenceEquals(__instance, _worldStats) || _lastYear != year;
        if (!yearly && !_diplomacyChanged) return;
        _worldStats = __instance;
        _lastYear = year;
        _diplomacyChanged = false;
        try { _hasPending = AllianceReviewService.Review(year, !yearly); }
        catch (Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_AllianceReview] 普通盟约复议异常：" + e);
        }
    }
}
