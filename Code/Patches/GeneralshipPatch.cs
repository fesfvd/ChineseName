using System;
using Chinese_Name.debug;
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>队长事实采集；原版任职与归属变更完成后转交账本，不参与游戏决定。</summary>
public sealed class GeneralshipPatch : IPatch
{
    private static bool _initialized;

    public void Initialize()
    {
        if (_initialized) return;
        Harmony harmony = new Harmony(nameof(GeneralshipPatch));
        harmony.Patch(AccessTools.Method(typeof(Army), nameof(Army.addCaptain), new[] { typeof(Actor) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_add_captain)));
        harmony.Patch(AccessTools.Method(typeof(ArmyManager), nameof(ArmyManager.newArmy)),
            postfix: new HarmonyMethod(GetType(), nameof(after_new_army)));
        harmony.Patch(AccessTools.Method(typeof(Army), nameof(Army.captainLeft)),
            postfix: new HarmonyMethod(GetType(), nameof(after_captain_left)));
        harmony.Patch(AccessTools.Method(typeof(Army), nameof(Army.disband)),
            prefix: new HarmonyMethod(GetType(), nameof(before_disband)));
        harmony.Patch(AccessTools.Method(typeof(Actor), "newKillAction", new[] { typeof(Actor), typeof(Kingdom), typeof(AttackType) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_kill)));
        harmony.Patch(AccessTools.Method(typeof(Actor), "setKingdom", new[] { typeof(Kingdom) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_set_kingdom)));
        _initialized = true;
        LineageLedger.NotifyGeneralshipCollectorReady();
        UnityEngine.Debug.Log("[CN_Lineage] 将领事实采集已挂接");
    }

    private static void after_add_captain(Army __instance, Actor __0)
    {
        // 新军在 createArmy 内先任命、后生成军名，newArmy 返回时军属才完整。
        if (__0 == null || __0.army != __instance) return;
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly) return;
        long termId = LineageLedger.GetGeneralshipCollectionId(__instance, __0);
        try { LineageLedger.RecordGeneralshipStart(__instance, __0); }
        catch (Exception e) { LineageLedger.RecordGeneralshipCollectionFailure(MeritCollectionPhase.GeneralshipStart, e, termId, __instance, __0); }
    }

    private static void after_new_army(Army __result)
    {
        if (__result != null) after_add_captain(__result, __result.getCaptain());
    }

    private static void after_captain_left(Army __instance)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly) return;
        long termId = LineageLedger.GetGeneralshipCollectionId(__instance);
        try { LineageLedger.RecordGeneralshipEnd(__instance, GeneralshipEndKind.Left); }
        catch (Exception e) { LineageLedger.RecordGeneralshipCollectionFailure(MeritCollectionPhase.GeneralshipEnd, e, termId, __instance); }
    }

    private static void before_disband(Army __instance)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly) return;
        long termId = LineageLedger.GetGeneralshipCollectionId(__instance);
        try { LineageLedger.RecordGeneralshipEnd(__instance, GeneralshipEndKind.Disbanded); }
        catch (Exception e) { LineageLedger.RecordGeneralshipCollectionFailure(MeritCollectionPhase.GeneralshipDisband, e, termId, __instance); }
    }

    private static void after_kill(Actor __instance, Actor __0, Kingdom __1)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || __instance == null || !__instance.is_army_captain) return;
        long termId = LineageLedger.GetGeneralshipCollectionId(actor: __instance);
        try { LineageLedger.RecordGeneralshipKill(__instance, __0, __1); }
        catch (Exception e) { LineageLedger.RecordGeneralshipCollectionFailure(MeritCollectionPhase.GeneralshipKill, e, termId, actor: __instance); }
    }

    private static void after_set_kingdom(Actor __instance)
    {
        // 旧归属以任期事实为准；销毁时原生旧国可能已 Dispose，不能再读取其 ID。
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly) return;
        long termId = LineageLedger.GetGeneralshipCollectionId(actor: __instance);
        try { LineageLedger.RecordGeneralshipAllegiance(__instance); }
        catch (Exception e) { LineageLedger.RecordGeneralshipCollectionFailure(MeritCollectionPhase.GeneralshipAllegiance, e, termId, actor: __instance); }
    }
}
