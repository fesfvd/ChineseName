namespace Chinese_Name.utils;

using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.lineage;

/// <summary>
/// 生育身份的 Actor 适配层：读配偶关系、夫族门第、国君之位，喂给纯逻辑 FertilityRuleCore。
/// 真正的授予/摘除在 TraitLifecycle.SyncConsort（年度对账 + 成婚即时各走一次）。
/// </summary>
internal static class FertilityRanker
{
    /// <summary>本人此刻持有的档位（读已有特质，不推应得）。</summary>
    internal static int RankOf(Actor pActor)
    {
        if (pActor == null || pActor.data == null) return FertilityRuleCore.None;
        return FertilityRuleCore.RankOf(
            pActor.hasTrait(TraitIds.CONSORT),
            pActor.hasTrait(TraitIds.CONSORT_HIGH),
            pActor.hasTrait(TraitIds.CONSORT_QUEEN),
            pActor.hasTrait(TraitIds.EMPRESS));
    }

    /// <summary>这个女人按配偶身份应得的档位；未婚、寡居、配偶已死一律 0（丧偶即摘）。</summary>
    internal static int RankForSpouse(Actor pWife)
    {
        if (pWife == null || pWife.data == null) return FertilityRuleCore.None;
        if (pWife.data.sex != ActorSex.Female) return FertilityRuleCore.None;
        if (pWife.isRekt() || !pWife.isAlive()) return FertilityRuleCore.None;

        Actor husband = pWife.lover;
        if (husband == null || husband.data == null) return FertilityRuleCore.None;
        if (husband.isRekt() || !husband.isAlive()) return FertilityRuleCore.None;

        // 国君之妻先于门第：国君可能出身寒门，国夫人不以夫族门第为条件；皇帝之妻为皇后。
        if (IsReigningKing(husband))
        {
            CountryRecord country;
            if (LineageLedger.TryGetCountry(husband.kingdom.getID(), out country)
                && country != null && country.regime == ImperialClaimCore.RegimeEmpire)
                return FertilityRuleCore.Empress;
            return FertilityRuleCore.Queen;
        }

        Clan clan = husband.clan;
        if (clan == null || clan.data == null || clan.isRekt()) return FertilityRuleCore.None;
        return FertilityRuleCore.RankOfClan(
            clan.hasTrait(TraitIds.TIER_ROYAL),
            clan.hasTrait(TraitIds.TIER_MINISTER),
            clan.hasTrait(TraitIds.TIER_NOTED));
    }

    /// <summary>与 TraitLifecycle.IsReigningKing 同口径（临时法统不算，T2.2）。</summary>
    internal static bool IsReigningKing(Actor pActor)
    {
        if (pActor == null || pActor.data == null) return false;
        Kingdom kingdom = pActor.kingdom;
        if (kingdom == null || kingdom.data == null || kingdom.isRekt()) return false;
        if (kingdom.king != pActor) return false;
        return !PatriarchalSystem.IsProvisional(kingdom);
    }
}
