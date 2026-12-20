using System;
using Chinese_Name.lineage;
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>统军增益跟随原版属性重建与实际军属，不依赖考课频率。</summary>
public sealed class MilitaryCommandPatch : IPatch
{
    private static bool _initialized;
    private static float _elapsed;

    public void Initialize()
    {
        if (_initialized) return;
        Harmony harmony = new Harmony(nameof(MilitaryCommandPatch));
        harmony.Patch(AccessTools.Method(typeof(Actor), "updateStats"),
            prefix: new HarmonyMethod(GetType(), nameof(before_update_stats)),
            postfix: new HarmonyMethod(GetType(), nameof(after_update_stats)),
            finalizer: new HarmonyMethod(GetType(), nameof(finish_update_stats)));
        harmony.Patch(AccessTools.Method(typeof(BaseStats), "mergeStats", new[] { typeof(BaseStats), typeof(float) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_merge_stats)));
        harmony.Patch(AccessTools.Method(typeof(BaseStats), nameof(BaseStats.checkMultipliers)),
            prefix: new HarmonyMethod(GetType(), nameof(before_multipliers)));
        harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.setArmy)),
            prefix: new HarmonyMethod(GetType(), nameof(before_actor_change)),
            postfix: new HarmonyMethod(GetType(), nameof(after_actor_change)));
        harmony.Patch(AccessTools.Method(typeof(Actor), "setKingdom", new[] { typeof(Kingdom) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_actor_change)),
            postfix: new HarmonyMethod(GetType(), nameof(after_actor_change)));
        harmony.Patch(AccessTools.Method(typeof(Army), nameof(Army.setCaptain)),
            prefix: new HarmonyMethod(GetType(), nameof(before_captain)),
            postfix: new HarmonyMethod(GetType(), nameof(after_captain)));
        harmony.Patch(AccessTools.Method(typeof(ArmyManager), nameof(ArmyManager.newArmy)),
            postfix: new HarmonyMethod(GetType(), nameof(after_new_army)));
        harmony.Patch(AccessTools.Method(typeof(City), nameof(City.setArmy)),
            prefix: new HarmonyMethod(GetType(), nameof(before_city_army)),
            postfix: new HarmonyMethod(GetType(), nameof(after_city_army)));
        harmony.Patch(AccessTools.Method(typeof(City), "setKingdom", new[] { typeof(Kingdom), typeof(bool) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_city_army)),
            postfix: new HarmonyMethod(GetType(), nameof(after_city_army)));
        harmony.Patch(AccessTools.Method(typeof(Kingdom), nameof(Kingdom.setKing), new[] { typeof(Actor), typeof(bool) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_ruler_change)),
            postfix: new HarmonyMethod(GetType(), nameof(after_ruler_change)));
        harmony.Patch(AccessTools.Method(typeof(Kingdom), "removeKing", Type.EmptyTypes),
            prefix: new HarmonyMethod(GetType(), nameof(before_ruler_change)),
            postfix: new HarmonyMethod(GetType(), nameof(after_ruler_change)));
        harmony.Patch(AccessTools.Method(typeof(Actor), "getMovementDelta", new[] { typeof(float), typeof(float) }),
            prefix: new HarmonyMethod(GetType(), nameof(before_movement_delta)));
        harmony.Patch(AccessTools.Method(typeof(ArmyManager), nameof(ArmyManager.update), new[] { typeof(float) }),
            postfix: new HarmonyMethod(GetType(), nameof(after_armies_update)));
        _initialized = true;
    }

    private static void before_update_stats(Actor __instance, out MilitaryCommandService.StatsFrame __state)
    {
        __state = MilitaryCommandService.Begin(__instance);
    }

    private static void before_multipliers(BaseStats __instance)
    {
        MilitaryCommandService.Apply(__instance);
    }

    private static void before_merge_stats(BaseStats __instance, BaseStats __0, float __1)
    {
        MilitaryCommandService.ObserveSource(__instance, __0, __1);
    }

    private static void after_update_stats(Actor __instance)
    {
        MilitaryCommandService.Complete(__instance);
    }

    private static Exception finish_update_stats(MilitaryCommandService.StatsFrame __state, Exception __exception)
    {
        MilitaryCommandService.End(__state);
        return __exception;
    }

    private static void before_actor_change(Actor __instance, out Army __state) { __state = __instance.army; }

    private static void after_actor_change(Actor __instance, Army __state)
    {
        MilitaryCommandService.MembershipChanged(__instance, __state);
    }

    private static void before_captain(Army __instance, out Actor __state) { __state = __instance.getCaptain(); }

    private static void after_captain(Army __instance, Actor __state)
    {
        MilitaryCommandService.Invalidate(__state);
        Actor captain = __instance.getCaptain();
        MilitaryCommandService.Invalidate(captain);
        MilitaryCommandService.Invalidate(__instance);
    }

    private static void after_new_army(Army __result) { MilitaryCommandService.Invalidate(__result); }

    private struct CityArmyFrame
    {
        public Army army;
        public bool wasCapital;
    }

    private static void before_city_army(City __instance, out CityArmyFrame __state)
    {
        __state = new CityArmyFrame
        {
            army = __instance?.army,
            wasCapital = __instance != null && __instance.kingdom?.capital == __instance
        };
    }

    private static void after_city_army(City __instance, CityArmyFrame __state)
    {
        bool capitalNow = __instance != null && __instance.kingdom?.capital == __instance;
        if ((__state.wasCapital || capitalNow) && __state.army != __instance?.army)
        {
            traits.CapitalGuardIdentity.SyncMembers(__state.army);
            traits.CapitalGuardIdentity.SyncMembers(__instance?.army);
        }
        if (__state.wasCapital || capitalNow) ArmyDesignationService.Refresh(__instance?.army);
        MilitaryCommandService.Invalidate(__state.army);
        MilitaryCommandService.Invalidate(__instance?.army);
    }

    private static void before_ruler_change(Kingdom __instance, out Actor __state) { __state = __instance.king; }

    private static void after_ruler_change(Kingdom __instance, Actor __state)
    {
        if (__instance.king != __state) MilitaryCommandService.Invalidate(__instance);
    }

    private static void before_movement_delta(Actor __instance, ref float __0)
    {
        if (__instance.army == null) return;
        if (__instance.isTask(ArmyFormationService.LeaderTask) && !ArmyOrderAccess.Fighting(__instance) &&
            ArmyCampaignService.Hold(__instance))
        {
            __0 = 0f;
            return;
        }
        float individualSpeed = __instance.stats["speed"];
        if (individualSpeed > 0f && ArmyCampaignService.TryMarchBudget(__instance, out float pace))
        {
            float taskMultiplier = ArmyOrderAccess.LiveActor.ReadTaskSpeed(__instance);
            if (taskMultiplier > 0f) __0 *= ArmyFormationCore.MarchBudgetScale(individualSpeed, taskMultiplier, pace);
            return;
        }
        if (individualSpeed > 0f && ArmyOrderService.TryGetMarchSpeed(__instance, out float speed))
        {
            // Scale the frame budget before vanilla subtracts the distance already walked.
            __0 *= speed / individualSpeed;
            return;
        }
        if (MilitaryCommandService.TryGetSovereignMovement(__instance, out _, out float factor))
            __0 *= factor;
    }

    private static void after_armies_update(float __0)
    {
        MilitaryCommandService.Flush();
        _elapsed += __0;
        if (_elapsed < 1f) return;
        _elapsed = 0f;
        MilitaryCommandService.ReconcileAll();
        CapitalGuardService.Update();
    }
}
