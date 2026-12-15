using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using ai.behaviours;
using Chinese_Name.constants;
using Chinese_Name.diagnostics;
using Chinese_Name.lineage;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

public sealed class ArmyCampaignPatch : IPatch
{
    private const string CaptainPatrol = "warrior_army_captain_idle_walking_city";
    private const string CaptainWait = "warrior_army_captain_waiting";
    private const string CaptainWander = "warrior_army_leader_move_random";
    private static bool _installed;
    private static AccessTools.FieldRef<Actor, WorldTile> _behaviourTile;
    private static readonly Dictionary<DecisionAsset, DecisionAction> Bound = new();

    public void Initialize()
    {
        if (_installed || LineageRules.ARMY_ORDERS_ENABLED || !LineageRules.ARMY_CAMPAIGN_ENABLED) return;
        var harmony = new Harmony(nameof(ArmyCampaignPatch));
        try
        {
            _behaviourTile = AccessTools.FieldRefAccess<Actor, WorldTile>("beh_tile_target");
            harmony.Patch(AccessTools.Method(typeof(BehCityActorCheckAttack), nameof(BehCityActorCheckAttack.execute), new[] { typeof(Actor) }),
                prefix: new HarmonyMethod(GetType(), nameof(FriendlyDestination)),
                transpiler: new HarmonyMethod(GetType(), nameof(ReadArmyTarget)));
            harmony.Patch(AccessTools.Method(typeof(BehCityActorCheckAttack), "isAttackingZoneAvailable", new[] { typeof(Actor), typeof(TileZone), typeof(City) }),
                postfix: new HarmonyMethod(GetType(), nameof(AllowAssignedMarch)));
            harmony.Patch(AccessTools.Method(typeof(BehVerifierAttackZone), nameof(BehVerifierAttackZone.execute), new[] { typeof(Actor) }),
                prefix: new HarmonyMethod(GetType(), nameof(VerifyOrder)));
            harmony.Patch(AccessTools.Method(typeof(ArmyManager), nameof(ArmyManager.update), new[] { typeof(float) }),
                postfix: new HarmonyMethod(GetType(), nameof(Update)) { priority = Priority.First });
            harmony.Patch(AccessTools.Method(typeof(WorldTile), nameof(WorldTile.updateStats)),
                prefix: new HarmonyMethod(GetType(), nameof(BeforeTerrain)),
                postfix: new HarmonyMethod(GetType(), nameof(AfterTerrain)));
            harmony.Patch(AccessTools.Method(typeof(WorldTile), nameof(WorldTile.setFireData), new[] { typeof(bool) }),
                prefix: new HarmonyMethod(GetType(), nameof(BeforeFire)),
                postfix: new HarmonyMethod(GetType(), nameof(AfterFire)));
            _installed = true;
        }
        catch
        {
            harmony.UnpatchSelf();
            throw;
        }
    }

    private static void Update(ArmyManager __instance)
    {
        using (PerfProbe.Measure("ArmyCampaign.Update"))
        {
            if (BindDecisions()) ArmyCampaignService.Update(__instance);
            else ArmyCampaignService.ResetWorld();
        }
    }

    private static int TerrainMask(WorldTile tile)
    {
        TileTypeBase type = tile.Type;
        return type == null ? 0 :
            (type.ground && !type.block && !type.ocean && !type.lava ? 1 : 0) | (type.wall ? 2 : 0);
    }

    private static void BeforeTerrain(WorldTile __instance, out int __state) =>
        __state = ArmyCampaignService.TracksTerrain ? TerrainMask(__instance) : -1;

    private static void AfterTerrain(WorldTile __instance, int __state)
    {
        if (__state < 0) return;
        int changed = __state ^ TerrainMask(__instance);
        if (changed != 0) ArmyCampaignService.TerrainChanged(__instance, (changed & 1) != 0);
    }

    private static void BeforeFire(WorldTile __instance, out bool __state) => __state = __instance.isOnFire();
    private static void AfterFire(WorldTile __instance, bool __state)
    {
        if (__state != __instance.isOnFire()) ArmyCampaignService.TerrainChanged(__instance, false);
    }

    private static bool BindDecisions()
    {
        DecisionsLibrary library = AssetManager.decisions_library;
        if (library == null) return false;
        DecisionAsset first = library.get(ArmyFormationService.LeaderTask);
        if (first != null && Bound.ContainsKey(first))
            return Bound.All(entry => entry.Key.action_check_launch == entry.Value);

        var ids = new[] { ArmyFormationService.LeaderTask, ArmyFormationService.FollowTask, CaptainPatrol, CaptainWait, CaptainWander };
        var decisions = ids.Select(library.get).ToArray();
        if (decisions.Any(decision => decision?.action_check_launch == null)) return false;
        if (decisions.Any(decision => decision.action_check_launch.GetInvocationList().Any(callback =>
                callback.Method.DeclaringType?.Assembly != typeof(Actor).Assembly))) return false;

        Bound.Clear();
        foreach (DecisionAsset decision in decisions)
        {
            DecisionAction original = decision.action_check_launch;
            string id = decision.id;
            DecisionAction replacement = actor => CanLaunch(actor, id, original);
            decision.action_check_launch = replacement;
            Bound.Add(decision, replacement);
        }
        Debug.Log("[CN_ArmyCampaign] 全国调兵挂接已安装（陆地整军）");
        return true;
    }

    private static bool CanLaunch(Actor actor, string decision, DecisionAction original)
    {
        if (!ArmyCampaignService.TryGet(actor, out _)) return original(actor);
        if (decision == ArmyFormationService.FollowTask)
            return actor.hasCity() && actor.isArmyGroupWarrior() && actor.army.hasCaptain() &&
                actor.current_tile.isSameIsland(actor.army.getCaptain().current_tile);
        return decision == ArmyFormationService.LeaderTask && actor.hasCity() && actor.isArmyGroupLeader();
    }

    private static bool VerifyOrder(Actor __0, ref BehResult __result)
    {
        if (!ArmyCampaignService.TryGet(__0, out _)) return true;
        __result = __0.isArmyGroupLeader() ? BehResult.Continue : BehResult.Stop;
        return false;
    }

    private static bool FriendlyDestination(Actor __0, ref BehResult __result)
    {
        if (!ArmyCampaignService.TryGet(__0, out var order) ||
            order.IsCityAttack && __0.current_tile?.zone?.city == order.Target && !ArmyCampaignService.Hold(__0)) return true;
        _behaviourTile(__0) = order.Landing;
        __result = BehResult.Continue;
        return false;
    }

    private static void AllowAssignedMarch(Actor __0, TileZone __1, City __2, ref bool __result)
    {
        if (ArmyCampaignService.TryGet(__0, out var order) && order.Zone == __1 && order.Target == __2)
            __result = true;
    }

    private static IEnumerable<CodeInstruction> ReadArmyTarget(IEnumerable<CodeInstruction> instructions)
    {
        var city = AccessTools.Field(typeof(Actor), "city");
        var target = AccessTools.Field(typeof(City), "target_attack_zone");
        var read = ((Func<Actor, TileZone>)ArmyCampaignService.TargetZone).Method;
        var code = instructions.ToList();
        var matches = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsField(city) &&
            code[i + 1].LoadsField(target) && code[i + 1].labels.Count == 0 && code[i + 1].blocks.Count == 0).ToArray();
        if (matches.Length != 2) throw new InvalidOperationException("原版招集行为的城市目标读取已变化");
        foreach (int i in matches.Reverse())
        {
            code[i].opcode = OpCodes.Call;
            code[i].operand = read;
            code.RemoveAt(i + 1);
        }
        return code;
    }
}
