using System;
using Chinese_Name.lineage;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

public sealed class LocalMilitaryRevoltPatch : IPatch
{
    private static bool _initialized;

    public void Initialize()
    {
        if (_initialized) return;
        var harmony = new Harmony(nameof(LocalMilitaryRevoltPatch));
        harmony.Patch(AccessTools.Method(typeof(DiplomacyHelpersRebellion), "startRebellion"),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeRebellion)) { priority = Priority.First });
        harmony.Patch(AccessTools.Method(typeof(City), nameof(City.joinAnotherKingdom)),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeCityTransfer)),
            postfix: new HarmonyMethod(GetType(), nameof(AfterCityTransfer)));
        harmony.Patch(AccessTools.Method(typeof(WarManager), nameof(WarManager.endWar)),
            postfix: new HarmonyMethod(GetType(), nameof(AfterWarEnds)));
        harmony.Patch(AccessTools.Method(typeof(MapBox), "Update"),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeUpdate)));
        _initialized = true;
    }

    private static bool BeforeRebellion(Actor pActor, Plot pPlot)
    {
        try { return !LocalMilitaryRevoltSystem.HandleLocalPlot(pActor, pPlot); }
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
