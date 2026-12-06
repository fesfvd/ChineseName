using System;
using System.Collections.Generic;
using Chinese_Name.lineage;
using HarmonyLib;

namespace Chinese_Name;

public sealed class RestorationUnionPatch : IPatch
{
    private static bool _initialized;
    [ThreadStatic] private static Capture _capture;
    [ThreadStatic] private static int _stopPlotDepth, _nativeTotalWarDepth;

    private sealed class Capture
    {
        internal City City;
        internal Kingdom Attacker;
        internal Capture Previous;
    }

    public void Initialize()
    {
        if (_initialized) return;
        PlotAsset peace = AssetManager.plots_library.get("attacker_stop_war");
        if (peace?.try_to_start_advanced == null || peace.action == null || peace.check_should_continue == null)
            throw new InvalidOperationException("同旗全面战：原版停战入口缺失");
        var harmony = new Harmony(nameof(RestorationUnionPatch));
        Type patch = typeof(RestorationUnionPatch);
        harmony.Patch(AccessTools.Method(typeof(City), "finishCapture", new[] { typeof(Kingdom) }),
            prefix: new HarmonyMethod(patch, nameof(BeginCapture)),
            finalizer: new HarmonyMethod(patch, nameof(EndCapture)));
        harmony.Patch(AccessTools.Method(typeof(City), nameof(City.joinAnotherKingdom),
            new[] { typeof(Kingdom), typeof(bool), typeof(bool) }),
            prefix: new HarmonyMethod(patch, nameof(BeforeCity)),
            postfix: new HarmonyMethod(patch, nameof(AfterCity)));
        harmony.Patch(AccessTools.Method(typeof(WarManager), nameof(WarManager.endWar), new[] { typeof(War), typeof(WarWinner) }),
            prefix: new HarmonyMethod(patch, nameof(BeforeEnd)) { priority = Priority.First });
        harmony.Patch(AccessTools.Method(typeof(War), "removeFromWar", new[] { typeof(Kingdom), typeof(bool) }),
            prefix: new HarmonyMethod(patch, nameof(BeforeDeparture)) { priority = Priority.First });
        harmony.Patch(AccessTools.Method(typeof(War), "leaveWar", new[] { typeof(Kingdom) }),
            prefix: new HarmonyMethod(patch, nameof(BeforeLeave)) { priority = Priority.First });
        harmony.Patch(AccessTools.Method(typeof(War), "isSameAs", new[] { typeof(War) }),
            prefix: new HarmonyMethod(patch, nameof(BeforeMerge)));
        harmony.Patch(AccessTools.Method(typeof(DiplomacyManager), "startTotalWar",
                new[] { typeof(Kingdom), typeof(WarTypeAsset) }),
            prefix: new HarmonyMethod(patch, nameof(BeginNativeTotalWar)),
            finalizer: new HarmonyMethod(patch, nameof(EndNativeTotalWar)));
        harmony.Patch(AccessTools.Method(typeof(Kingdom), "getWars", new[] { typeof(bool) }),
            postfix: new HarmonyMethod(patch, nameof(FilterWars)));
        harmony.Patch(AccessTools.Method(typeof(War), nameof(War.joinAttackers), new[] { typeof(Kingdom) }),
            prefix: new HarmonyMethod(patch, nameof(BeforeJoinAttackers)));
        harmony.Patch(AccessTools.Method(typeof(War), nameof(War.joinDefenders), new[] { typeof(Kingdom) }),
            prefix: new HarmonyMethod(patch, nameof(BeforeJoinDefenders)));

        var start = peace.try_to_start_advanced;
        var action = peace.action;
        var continuing = peace.check_should_continue;
        peace.try_to_start_advanced = (actor, asset, forced) =>
        {
            _stopPlotDepth++;
            try { return start(actor, asset, forced); }
            finally { _stopPlotDepth--; }
        };
        peace.action = actor => !BlocksPlot(actor) && action(actor);
        peace.check_should_continue = actor => !BlocksPlot(actor) && continuing(actor);
        _initialized = true;
    }

    private static void BeginCapture(City __instance, Kingdom __0, out Capture __state)
    {
        __state = new Capture { City = __instance, Attacker = __0, Previous = _capture };
        _capture = __state;
    }

    private static Exception EndCapture(Capture __state, Exception __exception)
    {
        if (__state != null) _capture = __state.Previous;
        return __exception;
    }

    private static void BeforeCity(City __instance, Kingdom __0, bool __1,
        out RestorationUnionCityEvidence __state)
    {
        Kingdom attacker = __1 && ReferenceEquals(_capture?.City, __instance) ? _capture.Attacker : null;
        __state = RestorationUnionSystem.BeforeCityTransfer(__instance, __0, attacker);
    }

    private static void AfterCity(City __instance, RestorationUnionCityEvidence __state, bool __runOriginal)
    {
        if (__runOriginal) RestorationUnionSystem.AfterCityTransfer(__instance, __state);
    }

    private static bool BeforeEnd(War __0, WarWinner __1) => OrthodoxWarPatch.InPlayerPeacePower
        || (__1 != WarWinner.Peace && __1 != WarWinner.Merged) || !RestorationUnionSystem.IsFullPurpose(__0);

    private static bool BeforeDeparture(War __instance, Kingdom __0, bool __1) =>
        !__1 || BeforeLeave(__instance, __0);

    private static bool BeforeLeave(War __instance, Kingdom __0) => OrthodoxWarPatch.InPlayerPeacePower
        || !RestorationUnionSystem.IsFullPurpose(__instance, __0);

    private static bool BeforeMerge(War __instance, War __0, ref bool __result)
    {
        if (!RestorationUnionSystem.IsFullPurpose(__instance) && !RestorationUnionSystem.IsFullPurpose(__0)) return true;
        __result = false;
        return false;
    }

    private static bool BeforeJoinAttackers(War __instance, Kingdom __0) =>
        !RestorationUnionSystem.IsFullPurpose(__instance, __0) ||
        !__instance.data.list_defenders.Contains(__0.getID());

    private static bool BeforeJoinDefenders(War __instance, Kingdom __0) =>
        !RestorationUnionSystem.IsFullPurpose(__instance, __0) ||
        !__instance.data.list_attackers.Contains(__0.getID());

    private static bool BlocksPlot(Actor actor) =>
        RestorationUnionSystem.IsFullPurpose(actor?.plot?.target_war, actor?.kingdom);

    private static void BeginNativeTotalWar(out int __state) { __state = _nativeTotalWarDepth; _nativeTotalWarDepth++; }
    private static Exception EndNativeTotalWar(int __state, Exception __exception)
    { _nativeTotalWarDepth = __state; return __exception; }

    private static void FilterWars(Kingdom __instance, ref IEnumerable<War> __result)
    {
        if (_stopPlotDepth > 0 || _nativeTotalWarDepth > 0)
            __result = WithoutFullPurpose(__result, __instance);
    }

    private static IEnumerable<War> WithoutFullPurpose(IEnumerable<War> wars, Kingdom kingdom)
    {
        foreach (War war in wars)
            if (!RestorationUnionSystem.IsFullPurpose(war, kingdom)) yield return war;
    }
}
