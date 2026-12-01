using System;
using Chinese_Name.lineage;
using HarmonyLib;

namespace Chinese_Name;

public sealed class UsurpationAnnualPatch : IPatch
{
    private static bool _initialized;
    public void Initialize()
    {
        if (_initialized) return;
        new Harmony(nameof(UsurpationAnnualPatch)).Patch(AccessTools.Method(typeof(MapBox), "updateObjectAge"),
            postfix: new HarmonyMethod(typeof(UsurpationAnnualPatch), nameof(After)) { priority = Priority.Last });
        _initialized = true;
    }
    private static void After()
    {
        try { UsurpationSystem.Annual(); }
        catch (Exception e) { UnityEngine.Debug.LogWarning("[CN_Usurpation] 年度资格核对异常：" + e); }
    }
}
