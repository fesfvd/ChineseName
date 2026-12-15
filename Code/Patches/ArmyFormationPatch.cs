using System;
using ai.behaviours;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

public sealed class ArmyFormationPatch : IPatch
{
    private static bool _installed;
    private static AccessTools.FieldRef<Actor, WorldTile> _behaviourTile;

    public void Initialize()
    {
        if (_installed || LineageRules.ARMY_ORDERS_ENABLED || !LineageRules.ARMY_FORMATION_ENABLED) return;
        var harmony = new Harmony(nameof(ArmyFormationPatch));
        try
        {
            _behaviourTile = AccessTools.FieldRefAccess<Actor, WorldTile>("beh_tile_target");
            harmony.Patch(AccessTools.Method(typeof(BehFindTileNearbyGroupLeader), nameof(BehFindTileNearbyGroupLeader.execute), new[] { typeof(Actor) }),
                prefix: new HarmonyMethod(GetType(), nameof(SelectFollowerTile)));
            harmony.Patch(AccessTools.Method(typeof(BehGoToTileTarget), nameof(BehGoToTileTarget.execute), new[] { typeof(Actor) }),
                prefix: new HarmonyMethod(GetType(), nameof(BeforeWalk)));
            harmony.Patch(AccessTools.Method(typeof(BehRandomWait), nameof(BehRandomWait.execute), new[] { typeof(Actor) }),
                prefix: new HarmonyMethod(GetType(), nameof(BeforeFollowerWait)));
            harmony.Patch(AccessTools.Method(typeof(ArmyManager), nameof(ArmyManager.update), new[] { typeof(float) }),
                postfix: new HarmonyMethod(GetType(), nameof(AfterArmies)));
            harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.startFightingWith), new[] { typeof(BaseSimObject) }),
                postfix: new HarmonyMethod(GetType(), nameof(AfterContact)));
            harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.updatePos), Type.EmptyTypes),
                postfix: new HarmonyMethod(GetType(), nameof(AnimateStanding)));
            ArmyFormationService.Enable();
            _installed = true;
            Debug.Log("[CN_ArmyFormation] 原版行军队列和战后整队挂接已安装（路段终点取点，五列起）");
        }
        catch
        {
            harmony.UnpatchSelf();
            throw;
        }
    }

    private static void AfterArmies(ArmyManager __instance) => ArmyFormationService.Update(__instance);

    private static void AfterContact(Actor __instance) => ArmyFormationService.CaptainContact(__instance);

    private static bool SelectFollowerTile(Actor __0, ref BehResult __result)
    {
        if (!__0.isTask(ArmyFormationService.FollowTask)) return true;
        WorldTile tile = ArmyFormationService.FollowDestination(__0);
        if (tile == null) return true;
        _behaviourTile(__0) = tile;
        __result = BehResult.Continue;
        return false;
    }

    private static bool BeforeWalk(Actor __0, ref BehResult __result)
    {
        if (__0.isTask(ArmyFormationService.LeaderTask) &&
            (ArmyFormationService.HoldCaptain(__0) || ArmyCampaignService.Hold(__0)))
        {
            if (__0.is_moving && !ArmyOrderAccess.Fighting(__0)) __0.stopMovement();
            __result = BehResult.RepeatStep;
            return false;
        }
        if (!__0.isTask(ArmyFormationService.FollowTask) ||
            !ArmyFormationService.TryStation(__0, out WorldTile slot, out bool arrived)) return true;
        _behaviourTile(__0) = slot;
        if (!arrived && ArmyFormationService.CanRetryWalk(__0)) return true;
        __result = BehResult.RepeatStep;
        return false;
    }

    private static bool BeforeFollowerWait(Actor __0, ref BehResult __result)
    {
        if (!__0.isTask(ArmyFormationService.FollowTask) ||
            !ArmyFormationService.TryStation(__0, out WorldTile slot, out bool arrived)) return true;
        _behaviourTile(__0) = slot;
        __result = arrived ? BehResult.RepeatStep : BehResult.StepBack;
        return false;
    }

    private static void AnimateStanding(Actor __instance, ref Vector3 __result) =>
        __result.y += ArmyFormationService.IdleOffset(__instance);
}
