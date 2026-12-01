using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name;

/// <summary>
/// 子女上限保底（分则 T6.5，2026-11-20）。
///
/// 原版把 stats["offspring"] 按 age/lifespan 的比例永久改写（Actor.calculateOffspringBasedOnAge，
/// 阈值 0.3/0.5/0.7/0.9），命妇与国夫人在四十岁后就掉到 1–2 个。这里只抬「读出来的上限」：
/// Actor.getMaxOffspring 是唯一读出点（hasReachedOffspringLimit 与人物面板都走它），
/// 不动 BaseStats（internal readonly，运行期直接访问会 FieldAccessException），也不改年龄衰减本身。
/// 45 岁以上不保底，交还原版曲线。
/// </summary>
public class OffspringFloorPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(OffspringFloorPatch));
        var target = AccessTools.Method(typeof(Actor), "getMaxOffspring");
        if (Harmony.GetPatchInfo(target)?.Owners.Contains(harmony.Id) == true) return;
        harmony.Patch(target, postfix: new HarmonyMethod(GetType(), nameof(Postfix)));
    }

    private static void Postfix(Actor __instance, ref int __result)
    {
        if (__instance == null || __instance.data == null) return;
        int rank = FertilityRanker.RankOf(__instance);
        if (rank == FertilityRuleCore.None) return;
        float floor = FertilityRuleCore.OffspringFloor(rank, __instance.getAge());
        if (floor > __result) __result = (int)floor;
    }
}
