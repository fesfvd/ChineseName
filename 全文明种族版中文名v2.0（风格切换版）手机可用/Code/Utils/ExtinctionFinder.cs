using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;

namespace Chinese_Name.utils;

/// <summary>
/// 绝嗣立后。皇家氏族已经无人可继（族灭、或全族流亡在外王国）时，从族外找最近的人承接宗祧。
///
/// 亲疏三层：
///   1 女系后代 —— 皇族女性的子女。他们按父系落在别族，但母系血统仍在；
///   2 女系后代的子女 —— 再远一代；
///   3 本国城主 —— 无血亲可立时的择贤，与内政一致（同王国、存活、非现任）。
///
/// 只在本王国境内找。在敌国的血亲不召回：迁国会连带拆掉所在城市的领袖职位与住房，
/// 代价大于收益，且会让战争结果被继承规则悄悄改写。
/// </summary>
internal static class ExtinctionFinder
{
    private const int TIER_DAUGHTER_LINE = 1;
    private const int TIER_DAUGHTER_GRANDCHILD = 2;
    private const int TIER_CITY_LEADER = 3;

    public static Actor Pick(Kingdom pKingdom, Clan pRoyal, HeirGenderMode pMode)
    {
        if (!LineageRules.EXTINCTION_FALLBACK) return null;
        if (pKingdom == null || pKingdom.data == null) return null;

        List<LineageRuleCore.FallbackCandidate> candidates = new List<LineageRuleCore.FallbackCandidate>();
        Dictionary<long, Actor> byId = new Dictionary<long, Actor>();
        HashSet<long> excluded = CollectSpouses(pKingdom);

        CollectDaughterLine(pKingdom, pRoyal, candidates, byId, excluded);
        CollectCityLeaders(pKingdom, pRoyal, candidates, byId, excluded);

        if (candidates.Count == 0) return null;

        long id = LineageRuleCore.PickFallbackId(candidates, pMode, LineageRules.ADULT_FIRST);
        if (id < 0L) return null;

        Actor pick;
        return byId.TryGetValue(id, out pick) ? pick : null;
    }

    /// <summary>
    /// 配偶不得继位。宗法上配偶不是宗亲，夫妻之间没有可承的宗祧。
    /// 不排除的话，绝嗣兜底最容易被"在世的成年丈夫/妻子"抢走，王朝直接改姓——
    /// 这是实测里出现过的错误（女性建族后，王位先落到丈夫手里）。
    /// </summary>
    private static HashSet<long> CollectSpouses(Kingdom pKingdom)
    {
        HashSet<long> excluded = new HashSet<long>();

        long partner = -1L;
        pKingdom.data.get(DataS.last_king_partner, out partner, -1L);
        if (partner >= 0L) excluded.Add(partner);

        Actor king = pKingdom.king;
        if (king != null && king.data != null && !king.isRekt())
        {
            long current = KinUtils.GetPrimaryPartnerId(king);
            if (current >= 0L) excluded.Add(current);

            if (king.lover != null && king.lover.data != null) excluded.Add(king.lover.data.id);
        }

        return excluded;
    }

    /// <summary>
    /// 女系后代必须从「上一位国王的女儿」起算，不能从全族任意女性起算——
    /// 后者会把旁支女性的外孙当成最近血亲，压过故王自己的孙辈。
    ///
    /// 中间人不合格也继续往下走：母亲已死、女儿嫁到族外、某个子女不符资格，
    /// 都不能遮住更下一代的合格孙辈。这正是旧实现最大的漏点。
    /// </summary>
    private static void CollectDaughterLine(Kingdom pKingdom, Clan pRoyal,
                                            List<LineageRuleCore.FallbackCandidate> pCandidates,
                                            Dictionary<long, Actor> pById,
                                            HashSet<long> pExcluded)
    {
        long previousId = -1L;
        pKingdom.data.get(DataS.last_king_id, out previousId, -1L);

        List<long> motherIds = new List<long>();
        HashSet<long> seenMothers = new HashSet<long>();

        // 故王通常已经从 units 里移除，只能靠谱系图取女儿；活着的旧档再补活体子女。
        if (previousId >= 0L) CollectDaughterIds(previousId, motherIds, seenMothers);

        Actor previous = previousId >= 0L ? World.world.units.get(previousId) : null;
        if (previous != null && previous.data != null)
        {
            foreach (Actor child in previous.getChildren(false))
            {
                if (child == null || child.data == null) continue;
                if (child.data.sex != ActorSex.Female) continue;
                if (seenMothers.Add(child.data.id)) motherIds.Add(child.data.id);
            }
        }

        // 旧档或谱系缺失时退回皇家氏族女性，保证仍有女系可查。
        if (motherIds.Count == 0 && pRoyal != null && !pRoyal.isRekt() && pRoyal.units != null)
        {
            foreach (Actor member in pRoyal.units)
            {
                if (member == null || member.data == null || member.isRekt()) continue;
                if (member.data.sex != ActorSex.Female) continue;
                if (seenMothers.Add(member.data.id)) motherIds.Add(member.data.id);
            }
        }

        foreach (long motherId in motherIds)
        {
            List<long> childIds = ChildIds(motherId);
            Actor mother = World.world.units.get(motherId);

            if (childIds.Count == 0 && mother != null && mother.data != null)
            {
                foreach (Actor child in mother.getChildren(false))
                {
                    if (child != null && child.data != null) childIds.Add(child.data.id);
                }
            }

            foreach (long childId in childIds)
            {
                Actor child = World.world.units.get(childId);
                if (child != null && child.data != null)
                {
                    Add(pCandidates, pById, child, TIER_DAUGHTER_LINE, pKingdom, pRoyal, pExcluded);
                }

                foreach (long grandchildId in ChildIds(childId))
                {
                    Actor grandchild = World.world.units.get(grandchildId);
                    if (grandchild != null && grandchild.data != null)
                    {
                        Add(pCandidates, pById, grandchild, TIER_DAUGHTER_GRANDCHILD, pKingdom, pRoyal, pExcluded);
                    }
                }
            }
        }
    }

    /// <summary>女儿只认父或母为故王的人；parent1/parent2 是收养/旁证边，不算承宗血亲。</summary>
    private static void CollectDaughterIds(long pParentId, List<long> pResult, HashSet<long> pSeen)
    {
        List<long> childIds;
        if (!LineageLedger.Graph.TryGetChildIds(pParentId, out childIds)) return;

        foreach (long childId in childIds)
        {
            KinNode node;
            if (!LineageLedger.Graph.TryGet(childId, out node)) continue;
            if (!node.female) continue;
            if (node.father != pParentId && node.mother != pParentId) continue;
            if (pSeen.Add(childId)) pResult.Add(childId);
        }
    }

    private static List<long> ChildIds(long pParentId)
    {
        List<long> ids;
        return LineageLedger.Graph.TryGetChildIds(pParentId, out ids) ? ids : new List<long>();
    }

    private static void CollectCityLeaders(Kingdom pKingdom, Clan pRoyal,
                                           List<LineageRuleCore.FallbackCandidate> pCandidates,
                                           Dictionary<long, Actor> pById,
                                           HashSet<long> pExcluded)
    {
        foreach (City city in pKingdom.getCities())
        {
            if (city == null || !city.hasLeader()) continue;
            Add(pCandidates, pById, city.leader, TIER_CITY_LEADER, pKingdom, pRoyal, pExcluded);
        }
    }

    /// <summary>
    /// 同一个资格口径与原版选王保持一致：本王国、存活、非现任国王。
    /// 族内成员不重复入池——那一层已经由 LineageRanker 排过，走到这里说明它一个都没选出来。
    /// </summary>
    private static bool Add(List<LineageRuleCore.FallbackCandidate> pCandidates, Dictionary<long, Actor> pById,
                            Actor pActor, int pTier, Kingdom pKingdom, Clan pRoyal, HashSet<long> pExcluded)
    {
        if (pActor == null || pActor.data == null) return false;
        if (pActor.isRekt() || !pActor.isAlive()) return false;
        if (!pActor.isUnitFitToRule()) return false;
        if (pActor.kingdom != pKingdom) return false;
        if (pActor.isKing()) return false;
        if (pExcluded != null && pExcluded.Contains(pActor.data.id)) return false;
        if (pRoyal != null && pActor.hasClan() && pActor.clan == pRoyal) return false;
        if (pById.ContainsKey(pActor.data.id)) return false;

        pById[pActor.data.id] = pActor;
        pCandidates.Add(new LineageRuleCore.FallbackCandidate
        {
            id = pActor.data.id,
            tier = pTier,
            age = pActor.getAge(),
            female = pActor.data.sex == ActorSex.Female,
            adult = pActor.isAdult()
        });

        return true;
    }
}
