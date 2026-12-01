using System;
using System.Collections.Generic;
using System.Reflection;
using ai.behaviours;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name;

/// <summary>士兵到达仓库后一次交清资源，保留原版逐资源投掷与收益结算。</summary>
public class WarriorResourceUnloadPatch : IPatch
{
    private static readonly FieldInfo BuildingTarget = AccessTools.Field(typeof(Actor), "beh_building_target");
    private static readonly FieldInfo IsVisible = AccessTools.Field(typeof(Actor), "is_visible");
    private static readonly FieldInfo ThrowManager = AccessTools.Field(typeof(MapBox), "resource_throw_manager");

    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(WarriorResourceUnloadPatch));
        MethodInfo target = AccessTools.Method(typeof(BehThrowResources), nameof(BehThrowResources.execute));
        if (Harmony.GetPatchInfo(target)?.Owners.Contains(harmony.Id) != true)
            harmony.Patch(target, prefix: new HarmonyMethod(GetType(), nameof(Prefix)));
    }

    internal static bool Prefix(Actor __0, ref BehResult __result)
    {
        if (!__0.isWarrior() || !__0.isCarryingResources()) return true;

        Building target = (Building)BuildingTarget.GetValue(__0);
        bool visible = (bool)IsVisible.GetValue(__0);
        ResourceThrowManager throws = visible
            ? (ResourceThrowManager)ThrowManager.GetValue(World.world)
            : null;
        float duration = Mathf.Clamp(Toolbox.DistTile(__0.current_tile, target.current_tile), 1f, 1.5f);
        // takeFromInventory 会删除字典项；先快照，避免遍历中修改原背包。
        var resources = new List<KeyValuePair<string, ResourceContainer>>(__0.inventory.getResources());
        foreach (KeyValuePair<string, ResourceContainer> resource in resources)
        {
            string id = resource.Key;
            int amount = resource.Value.amount;
            ResourceAsset asset = AssetManager.resources.get(id);
            if (visible)
            {
                Vector2 start = __0.getThrowStartPosition();
                Vector2 end = target.current_position + target.asset.stockpile_center_offset;
                end.x += Randy.randomFloat(-0.1f, 0.1f);
                end.y += Randy.randomFloat(-0.1f, 0.1f);
                throws.addNew(start, end, duration, id, amount, 4f, target);
            }
            __0.takeFromInventory(id, amount);
            // 新槽 addNew 不钳上限：先按原版交一件建槽，再补不超过容量的余量。
            int stored = target.addResources(id, 1);
            long remaining = Math.Min((long)amount - 1, Math.Max(0L, (long)asset.maximum - stored));
            if (amount > 1) target.addResources(id, (int)remaining);
            // 原版每单位 addLoot 并钳在 0..99999；单种资源同号，批量等价。
            long loot = (long)asset.loot_value * amount;
            __0.addLoot((int)Math.Max(-99999L, Math.Min(99999L, loot)));
        }
        __0.makeWait(0.2f);
        __result = BehResult.Continue;
        return false;
    }
}
