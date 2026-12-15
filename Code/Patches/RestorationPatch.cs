using System;
using Chinese_Name.lineage;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>叛乱提名、原起义城拥立与完成取证；建国、迁城及开战沿用原版。</summary>
public sealed class RestorationPatch : IPatch
{
    private static bool _initialized;

    public void Initialize()
    {
        if (_initialized) return;
        new Harmony(nameof(RestorationPatch)).Patch(
            AccessTools.Method(typeof(DiplomacyHelpersRebellion), "startRebellion"),
            prefix: new HarmonyMethod(GetType(), nameof(Before)) { priority = Priority.First },
            finalizer: new HarmonyMethod(GetType(), nameof(After)));
        new Harmony(nameof(RestorationPatch)).Patch(
            AccessTools.Method(typeof(City), "makeOwnKingdom"),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeFounding)) { priority = Priority.Last });
        _initialized = true;
    }

    private static void Before(Actor pActor, Plot __1, out RestorationSystem.Attempt __state)
    {
        __state = null;
        if (__1 != null && __1.getAsset() == PlotsLibrary.rebellion) return;
        try { __state = RestorationSystem.Begin(pActor); }
        catch (Exception e) { Debug.LogWarning("[CN_Restoration] 宗室起兵提名失败：" + e); }
    }

    private static void BeforeFounding(City __instance, ref Actor pActor, bool pRebellion, bool __runOriginal)
    {
        if (!__runOriginal) return;
        try { RestorationSystem.PrepareFounding(__instance, ref pActor, pRebellion); }
        catch (Exception e) { Debug.LogWarning("[CN_Restoration] 原起义城拥立宗室失败：" + e); }
    }

    private static Exception After(RestorationSystem.Attempt __state, Exception __exception)
    {
        try { RestorationSystem.Complete(__state); }
        catch (Exception e) { Debug.LogWarning("[CN_Restoration] 复国宣称入账失败：" + e); }
        return __exception;
    }
}
