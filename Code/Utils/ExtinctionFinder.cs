using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.lineage;

namespace Chinese_Name.utils;

/// <summary>
/// 绝嗣立后的游戏适配层。真正的遍历在 LineageExtinctionSearch 里（纯数据、可推演），
/// 这里只负责把 Actor 世界的「合格 / 配偶 / 城主」翻译成 id 判定，并把结果交回门面。
///
/// 旧实现的两个错误已彻底删除：
///   1. 从全族任意女性起算女系后代，会把旁支外孙当最近血亲；
///   2. 中间人 Add 失败就不再下探，会遮住更下一代的合格孙辈。
/// </summary>
internal static class ExtinctionFinder
{
    /// <summary>
    /// 返回唯一继承人；pProvisional 为 true 表示只能由无血缘城主维持国家，
    /// 调用方必须把王国写成临时法统，不得把城主记成王朝太祖。
    /// </summary>
    public static Actor Pick(Kingdom pKingdom, Actor pPrevious, long pPreviousId,
                             GenderLaw pGender, DescentLaw pDescent, out bool pProvisional)
    {
        pProvisional = false;
        if (pKingdom == null || pKingdom.data == null) return null;
        if (!LineageRules.EXTINCTION_FALLBACK) return null;
        if (pPreviousId <= 0L) return null;

        HashSet<long> spouses = CollectSpouses(pKingdom, pPrevious, pPreviousId);
        List<long> cityIds = CollectCityCandidateIds(pKingdom, spouses, pPreviousId);

        // D62：城主摄政也要合于法度性别。男系国里没有男性城主时就是没有继承人，
        // 不许拿女性城主填空；平权/母系照各自方向收窄。收窄为空时下面的搜索自然返回 null。
        cityIds = PreferLawfulSex(cityIds, pKingdom, pGender);

        LineageExtinctionSearch search = new LineageExtinctionSearch(GenealogyArchive.Graph);
        ExtinctionPlan plan = search.Build(pPreviousId, pGender, pDescent,
            delegate(long pId) { return IsEligible(pId, pKingdom, pPreviousId, pGender); },
            delegate(long pId) { return spouses.Contains(pId); },
            cityIds,
            delegate(long pId) { return IsAdult(pId); });

        for (int i = 0; i < plan.BloodCandidates.Count; i++)
        {
            Actor actor = Resolve(plan.BloodCandidates[i], pKingdom, pPreviousId);
            if (actor == null) continue;
            pProvisional = false;
            return actor;
        }

        for (int i = 0; i < plan.CityCandidates.Count; i++)
        {
            Actor actor = Resolve(plan.CityCandidates[i], pKingdom, pPreviousId);
            if (actor == null) continue;
            pProvisional = true;
            return actor;
        }

        return null;
    }

    /// <summary>
    /// 配偶不得继位。宗法上配偶不是宗亲，夫妻之间没有可承的宗祧。
    /// 不排除的话，绝嗣兜底最容易被在世的成年丈夫/妻子抢走，王朝直接改姓。
    /// </summary>
    private static HashSet<long> CollectSpouses(Kingdom pKingdom, Actor pPrevious, long pPreviousId)
    {
        HashSet<long> excluded = new HashSet<long>();

        if (pPrevious != null && pPrevious.data != null)
        {
            long partner = KinUtils.GetPrimaryPartnerId(pPrevious);
            if (partner >= 0L) excluded.Add(partner);
        }

        long last_partner = -1L;
        pKingdom.data.get(DataS.last_king_partner, out last_partner, -1L);
        if (last_partner >= 0L) excluded.Add(last_partner);

        Actor king = pKingdom.king;
        if (king != null && king.data != null && !king.isRekt())
        {
            long current = KinUtils.GetPrimaryPartnerId(king);
            if (current >= 0L) excluded.Add(current);

            if (king.lover != null && king.lover.data != null) excluded.Add(king.lover.data.id);
        }

        excluded.Remove(pPreviousId);
        return excluded;
    }

    /// <summary>
    /// 按法度性别收窄城主名单；收窄后为空就返回空。
    /// 父系国里连一个合法男性城主都没有时，宁可不立君（交内核走裂国/空位），
    /// 也不让女性以城主身份即位——城主摄政同样是王位，不属于「非继承」的例外。
    /// </summary>
    private static List<long> PreferLawfulSex(List<long> pIds, Kingdom pKingdom, GenderLaw pGender)
    {
        if (pIds == null || pIds.Count == 0) return pIds;
        if (pGender == GenderLaw.Equal) return pIds;

        List<long> lawful = new List<long>();
        for (int i = 0; i < pIds.Count; i++)
        {
            Actor actor = World.world.units.get(pIds[i]);
            if (actor == null || actor.data == null) continue;
            if (PatriarchalSystem.SexMatchesLaw(pGender, actor.data.sex == ActorSex.Female))
            {
                lawful.Add(pIds[i]);
            }
        }

        return lawful;
    }

    private static List<long> CollectCityCandidateIds(Kingdom pKingdom, HashSet<long> pSpouses,
                                                      long pPreviousId)
    {
        List<long> result = new List<long>();
        HashSet<long> seen = new HashSet<long>();

        foreach (City city in pKingdom.getCities())
        {
            if (city == null || !city.hasLeader()) continue;

            Actor leader = city.leader;
            if (leader == null || leader.data == null) continue;

            long id = leader.data.id;
            if (id <= 0L || id == pPreviousId) continue;
            if (pSpouses.Contains(id)) continue;
            if (!seen.Add(id)) continue;
            if (Resolve(id, pKingdom, pPreviousId) == null) continue;

            // 皇家氏族成员已在血亲层处理；走到这里说明血亲一个都没选出来，
            // 不再把族内不相干成员混进城主层。
            if (IsRoyalClanMember(leader, pKingdom)) continue;

            result.Add(id);
        }

        return result;
    }

    private static Actor Resolve(long pId, Kingdom pKingdom, long pPreviousId)
    {
        if (pId <= 0L || pId == pPreviousId) return null;

        Actor actor = World.world.units.get(pId);
        if (actor == null || actor.data == null) return null;
        if (actor.isRekt() || !actor.isAlive()) return null;
        if (!actor.isUnitFitToRule()) return null;
        if (actor.kingdom != pKingdom) return null;
        if (actor.isKing()) return null;

        return actor;
    }

    /// <summary>
    /// 血亲层的双重门：既要是本国可继位的活人，也要符合法度的性别（C21）。
    /// 城主层不走这里——城主是无血缘的临时执政，不是继承人。
    /// </summary>
    private static bool IsEligible(long pId, Kingdom pKingdom, long pPreviousId, GenderLaw pGender)
    {
        Actor actor = Resolve(pId, pKingdom, pPreviousId);
        if (actor == null) return false;
        return PatriarchalSystem.SexMatchesLaw(pGender, actor.data.sex == ActorSex.Female);
    }

    private static bool IsAdult(long pId)
    {
        Actor actor = World.world.units.get(pId);
        return actor != null && actor.data != null && actor.isAdult();
    }

    private static bool IsRoyalClanMember(Actor pActor, Kingdom pKingdom)
    {
        if (pActor == null || pActor.data == null || !pActor.hasClan() || pActor.clan == null) return false;

        if (!pKingdom.data.royal_clan_id.hasValue()) return false;

        long royal_id = pKingdom.data.royal_clan_id;
        return royal_id >= 0L && pActor.clan.getID() == royal_id;
    }
}
