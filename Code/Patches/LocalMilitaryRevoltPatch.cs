using System;
using Chinese_Name.lineage;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

public sealed class LocalMilitaryRevoltPatch : IPatch
{
    private static bool _initialized;
    private static PlotAsset _boundRebellion;

    public void Initialize()
    {
        if (_initialized) return;
        var harmony = new Harmony(nameof(LocalMilitaryRevoltPatch));
        harmony.Patch(AccessTools.Method(typeof(PlotAsset), nameof(PlotAsset.canBeDoneByRole)),
            postfix: new HarmonyMethod(GetType(), nameof(AfterRoleCheck)));
        harmony.Patch(AccessTools.Method(typeof(AssetManager), nameof(AssetManager.init)),
            postfix: new HarmonyMethod(GetType(), nameof(BindRebellion)));
        harmony.Patch(AccessTools.Method(typeof(DiplomacyHelpersRebellion), "startRebellion"),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeRebellion)) { priority = Priority.First });
        harmony.Patch(AccessTools.Method(typeof(City), nameof(City.joinAnotherKingdom)),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeCityTransfer)),
            postfix: new HarmonyMethod(GetType(), nameof(AfterCityTransfer)));
        harmony.Patch(AccessTools.Method(typeof(WarManager), nameof(WarManager.endWar)),
            postfix: new HarmonyMethod(GetType(), nameof(AfterWarEnds)));
        harmony.Patch(AccessTools.Method(typeof(MapBox), "Update"),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeUpdate)));
        BindRebellion();
        _initialized = true;
    }

    private static void AfterRoleCheck(PlotAsset __instance, Actor __0, ref bool __result)
    {
        if (__instance == PlotsLibrary.rebellion)
            __result = LocalMilitaryRevoltSystem.IsRebellionOfficeholder(__0);
    }

    private static void BindRebellion()
    {
        PlotAsset rebellion = PlotsLibrary.rebellion;
        if (rebellion == null || rebellion == _boundRebellion) return;
        PlotCheckerDelegate nativePossible = rebellion.check_is_possible;
        PlotCheckerDelegate nativeForced = rebellion.check_can_be_forced;
        PlotCheckerDelegate nativeContinue = rebellion.check_should_continue;
        PlotTryToStart nativeStart = rebellion.try_to_start_advanced;
        if (nativePossible == null || nativeForced == null || nativeContinue == null || nativeStart == null) return;
        rebellion.check_is_possible = actor => LocalMilitaryRevoltSystem.CanOpenLocalRebellion(actor) && nativePossible(actor);
        rebellion.check_can_be_forced = actor => LocalMilitaryRevoltSystem.CanOpenLocalRebellion(actor) && nativeForced(actor);
        rebellion.try_to_start_advanced = (actor, asset, forced) => LocalMilitaryRevoltSystem.CanOpenLocalRebellion(actor) &&
            (!forced || nativeForced(actor)) && nativeStart(actor, asset, forced);
        rebellion.check_should_continue = actor => LocalMilitaryRevoltSystem.CanOpenLocalRebellion(actor) &&
            (nativeContinue(actor) || IsOwnRebellion(actor, actor.plot));
        _boundRebellion = rebellion;
    }

    private static bool IsOwnRebellion(Actor actor, Plot plot) =>
        actor?.data != null && plot?.data?.founder_id == actor.data.id && plot.target_kingdom == actor.kingdom;

    private static bool BeforeRebellion(Actor __0, Plot __1)
    {
        try
        {
            if (__1 == null || __1.getAsset() != PlotsLibrary.rebellion) return true;
            if (!LocalMilitaryRevoltSystem.CanOpenLocalRebellion(__0) || !IsOwnRebellion(__0, __1)) return false;
            if (LocalMilitaryRevoltSystem.HandleLocalPlot(__0, __1)) return false;
            return __0.city.countWarriors() > 0 && PatriarchalSystem.CanFoundKingdom(__0);
        }
        catch (Exception error) { Debug.LogWarning("[CN_Lineage] 地方兵变建案：" + error.Message); return false; }
    }

    private static void BeforeCityTransfer(City __instance, bool pCaptured, out Kingdom __state) =>
        __state = pCaptured ? __instance.kingdom : null;

    private static void AfterCityTransfer(City __instance, Kingdom pNewSetKingdom, Kingdom __state, bool __runOriginal)
    {
        if (!__runOriginal || __state == null) return;
        try { LocalMilitaryRevoltSystem.ObserveCapture(__instance, __state, pNewSetKingdom); }
        catch (Exception error) { Debug.LogWarning("[CN_Lineage] 地方兵变攻城取证：" + error.Message); }
    }

    private static void AfterWarEnds(War pWar, bool __runOriginal)
    {
        if (!__runOriginal) return;
        try { LocalMilitaryRevoltSystem.ObserveClosure(pWar); }
        catch (Exception error) { Debug.LogWarning("[CN_Lineage] 地方兵变战果取证：" + error.Message); }
    }

    private static void BeforeUpdate() => LocalMilitaryRevoltSystem.Pump();
}
