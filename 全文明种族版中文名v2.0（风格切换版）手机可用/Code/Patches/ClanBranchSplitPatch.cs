using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.utils;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

/// <summary>
/// 五服别族。
///
/// 满员别支是「没位置了」的被动分家；这里是礼制分家：
/// 旁支距始祖满五世，就不再与大宗同宗，另立小宗。
///
/// 触发点放在宗子更替，而不是每年扫描全族：
/// 五服是随代际推进的，宗子换代时检查一次最自然，也天然限流。
/// 每次更替最多分出一支（LineageRules.MAX_BRANCH_SPLIT_PER_CHIEF）。
/// </summary>
public class ClanBranchSplitPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(ClanBranchSplitPatch));
        harmony.Patch(AccessTools.Method(typeof(Clan), nameof(Clan.setChief)),
            postfix: new HarmonyMethod(GetType(), nameof(on_chief_set)));
    }

    [Hotfixable]
    private static void on_chief_set(Clan __instance, Actor pActor)
    {
        if (!LineageRules.ENABLE_BRANCH_SPLIT) return;
        if (__instance == null || __instance.data == null) return;
        if (pActor == null || pActor.isRekt() || pActor.data == null) return;

        // 只处理「就任」，不处理 setChief(null) 的离任
        if (__instance.getChief() != pActor) return;

        int founder_generation = GetFounderGeneration(__instance);
        if (founder_generation <= 0) return;

        Actor pivot = FindPivot(__instance, pActor, founder_generation);
        if (pivot == null) return;

        int split_count = 0;
        while (pivot != null && split_count < LineageRules.MAX_BRANCH_SPLIT_PER_CHIEF)
        {
            if (!Split(__instance, pivot)) break;
            split_count++;
            pivot = FindPivot(__instance, pActor, founder_generation);
        }
    }

    /// <summary>
    /// 旧档缺少始祖代数快照时不从当前成员推断：始祖可能已死，族内最小代数未必是始祖。
    /// 保守跳过本次五服判定，避免把分宗阈值静默写错。
    /// </summary>
    private static int GetFounderGeneration(Clan pClan)
    {
        pClan.data.get(DataS.founder_generation, out int stored, 0);
        return stored > 0 ? stored : 0;
    }

    /// <summary>
    /// 找该分出的一支：成年、在族内、距始祖满五世、不属于宗子直系，取最年长者。
    /// 一次只取一个，剩下的等下次宗子更替。
    /// </summary>
    private static Actor FindPivot(Clan pClan, Actor pChief, int pFounderGeneration)
    {
        Actor best = null;

        foreach (Actor unit in pClan.units)
        {
            if (unit == null || unit.data == null || unit == pChief) continue;
            if (unit.isRekt() || !unit.isAlive()) continue;
            if (!unit.hasClan() || unit.clan != pClan) continue;

            int generations = unit.data.generation - pFounderGeneration + 1;

            bool chief_line = KinUtils.IsDescendantOf(unit, pChief);
            if (!LineageRuleCore.ShouldSplitBranch(true, unit.isAdult(), true, chief_line,
                    generations, LineageRules.BRANCH_SPLIT_GENERATION))
            {
                continue;
            }

            if (best == null || unit.getAge() > best.getAge()) best = unit;
        }

        return best;
    }

    private static bool Split(Clan pOrigin, Actor pPivot)
    {
        Clan founded = World.world.clans.newClan(pPivot, true);
        if (founded == null || founded.data == null) return false;

        // 宗支关系：新族是原族的小宗，始祖从 pivot 这一代重新起算
        founded.data.set(DataS.parent_clan_id, pOrigin.getID());
        founded.data.set(DataS.clan_tier, 2);
        founded.data.set(DataS.founder_generation, pPivot.data.generation);

        pOrigin.data.set(DataS.branch_clan, founded.getID());

        MoveDescendants(pOrigin, founded, pPivot);
        KinUtils.RenameAsBranch(founded, pPivot);
        return true;
    }

    /// <summary>
    /// 把 pivot 的直系后代从原族迁到新族。原版 newClan 只拉同一 Family 的子女，
    /// 已婚、分居出去的那些仍在原族，需要手动带走。
    /// 受新族人数上限约束——迁不完的留在原族，等下次分宗。
    /// </summary>
    private static void MoveDescendants(Clan pOrigin, Clan pFounded, Actor pPivot)
    {
        int max = pFounded.getMaxMembers();
        int total = pFounded.units == null ? 0 : pFounded.units.Count;

        List<Actor> frontier = new List<Actor> { pPivot };
        for (int depth = 0; depth < 4 && frontier.Count > 0; depth++)
        {
            List<Actor> next = new List<Actor>();
            foreach (Actor parent in frontier)
            {
                if (parent == null || parent.isRekt()) continue;

                foreach (Actor child in parent.getChildren(false))
                {
                    if (child == null || child.data == null || child.isRekt()) continue;
                    next.Add(child);

                    if (!child.hasClan() || child.clan != pOrigin) continue;
                    if (max > 0 && total >= max) continue;

                    child.setClan(pFounded);
                    total++;
                }
            }

            frontier = next;
        }
    }
}
