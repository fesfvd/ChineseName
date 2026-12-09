using System;
using ai.behaviours;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using Chinese_Name.diagnostics;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>军团统一发布逐格路径，原版保留找敌、战斗、进食和实际移动。</summary>
public sealed class ArmyOrderPatch : IPatch
{
    private static bool _initialized;

    public void Initialize()
    {
        if (_initialized) return;
        if (!LineageRules.ARMY_ORDERS_ENABLED)
        {
            UnityEngine.Debug.Log("[CN_ArmyOrders] 行军接管已停用");
            return;
        }
        var harmony = new Harmony(nameof(ArmyOrderPatch));
        harmony.Patch(AccessTools.Method(typeof(AssetManager), nameof(AssetManager.init)),
            postfix: new HarmonyMethod(GetType(), nameof(Bind)));
        harmony.Patch(AccessTools.Method(typeof(ArmyManager), nameof(ArmyManager.update), new[] { typeof(float) }),
            postfix: new HarmonyMethod(GetType(), nameof(Update)));
        harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.setTask),
                new[] { typeof(string), typeof(bool), typeof(bool), typeof(bool) }),
            prefix: new HarmonyMethod(GetType(), nameof(AllowTask)));
        harmony.Patch(AccessTools.Method(typeof(BaseSimObject), "findEnemyObjectTarget",
                new[] { typeof(bool) }),
            postfix: new HarmonyMethod(GetType(), nameof(FilterProactiveTarget)));
        harmony.Patch(AccessTools.Method(typeof(WorldTile), nameof(WorldTile.setTileType),
                new[] { typeof(TileType), typeof(bool) }),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeTerrain)),
            postfix: new HarmonyMethod(GetType(), nameof(AfterTerrain)));
        harmony.Patch(AccessTools.Method(typeof(WorldTile), nameof(WorldTile.setTopTileType),
                new[] { typeof(TopTileType), typeof(bool) }),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeTerrain)),
            postfix: new HarmonyMethod(GetType(), nameof(AfterTerrain)));
        harmony.Patch(AccessTools.Method(typeof(WorldTile), nameof(WorldTile.setFireData),
                new[] { typeof(bool) }),
            prefix: new HarmonyMethod(GetType(), nameof(BeforeTerrain)),
            postfix: new HarmonyMethod(GetType(), nameof(AfterTerrain)));
        Bind();
        _initialized = true;
        UnityEngine.Debug.Log("[CN_ArmyOrders] 军团执行挂接已安装");
    }

    private static void Bind() => ArmyOrderService.Bind();
    private static void Update(float __0)
    {
        using (PerfProbe.Measure("ArmyOrders.Tick")) ArmyOrderService.Tick(__0);
    }
    private static bool AllowTask(Actor __instance, string __0) =>
        !ArmyOrderService.SuppressMovementTask(__instance, __0);
    private static void FilterProactiveTarget(BaseSimObject __instance, ref BaseSimObject __result)
    {
        if (__result != null && __instance is Actor actor &&
            !ArmyOrderService.AllowProactiveTarget(actor, __result)) __result = null;
    }
    private static void BeforeTerrain(WorldTile __instance, out int __state) => __state = TerrainMask(__instance);
    private static void AfterTerrain(WorldTile __instance, int __state)
    {
        if (TerrainMask(__instance) != __state) ArmyOrderService.TerrainChanged(__instance.tile_id);
    }
    private static int TerrainMask(WorldTile tile)
    {
        TileTypeBase type = tile.Type;
        if (type == null) return 0;
        return (type.ground ? 1 : 0) | (type.block ? 2 : 0) | (type.ocean ? 4 : 0) |
            (type.lava ? 8 : 0) | (type.wall ? 16 : 0) | (tile.isOnFire() ? 32 : 0);
    }
}

internal sealed class ArmyOrderWait : BehaviourActionActor
{
    public override BehResult execute(Actor actor) => BehResult.RepeatStep;
}
