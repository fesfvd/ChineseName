using Chinese_Name.constants;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;

namespace Chinese_Name.ui;

internal sealed partial class CourtOverviewWindow
{
    private static string Points(int? value) => value?.ToString("+0;-0;0") ?? Unknown;

    private static string Standing(LocalOfficeLoyaltyBreakdown? score) => score.HasValue
        ? LocalAreaLoyaltyPatch.StanceText(score) + (score.Value.Total is int total ? " " + total : string.Empty) : Unknown;

    private void Effect(string label, int? points) => Fact(label, Points(points),
        points < 0 ? UiPalette.Negative : points > 0 ? UiPalette.SlabAlive : UiPalette.SlabInkMuted);

    private void CityDetails(CourtCity city)
    {
        DetailHeader(city, city.Name, UiKit.Localize("cn_city_base_loyalty", "城市忠诚") + "  " + Count(city.Loyalty));
        Fact(UiKit.Localize("cn_city_revolt_readiness", "起事态势"), city.IsCapital ? L("capital_status", "京师免地方起事") :
            LocalAreaLoyaltyPatch.FormatReadiness(city.Readiness), UiPalette.SlabGold);
        Fact(L("regional", "地方小计"), Count(city.Regional));
        Office(city.Combined ? UiKit.Localize("cn_loyalty_combined", "守尉兼任") : Governor(city.IsCapital), city.Governor);
        if (!city.Combined) Office(Officer(city.Army?.IsGuard == true), city.Officer);
        if (city.Army != null) Link(city.Army);
        else Row(_detail, L("no_army", "无军团"));
        Row(_detail, string.Format(L("deduction", "守尉忠心低于{0}时，差额从地方小计中扣除。兼任只扣一次。"),
            LocalOfficeLoyaltyBreakdown.OppositionThreshold));
        Row(_detail, L("local_factors", "地方小计明细"), heading: true);
        Fact(L("phase_now", "当前国势"), _court.Review.Phase);
        Effect(L("capacity", "治城超额"), city.Reading?.Capacity);
        foreach (var factor in city.RegionalFactors) Effect(factor.Label, factor.Points);
        Row(_detail, L("local_note", "国势、胜战余威和久战压力随地方计算。君主的战功与过失另记在参战的任期。"));

        void Office(string title, CourtPerson holder)
        {
            if (holder == null) { Fact(title, Vacant); return; }
            Link(holder);
            Effect(title + L("impact", "对全城"), LocalAreaLoyaltyCore.Contribution(holder.Loyalty));
        }
    }

    private void OfficeDetails(CourtPerson person, LocalOfficeLoyaltyBreakdown score)
    {
        var city = person.City;
        if (!string.IsNullOrEmpty(person.Temperament)) Fact(L("temperament", "本人性情"), person.Temperament);
        Fact(city.Combined ? Governor(city.IsCapital) : L("loyalty", "个人忠心"), ArmyHistoryWindowView.FormatOfficerLoyalty(score), Attitude(score));
        Effect(L("effect", "对城市忠诚的影响"), LocalAreaLoyaltyCore.Contribution(score));
        if (city.Combined)
        {
            Fact(Officer(city.Army?.IsGuard == true), Standing(city.OfficerLoyalty), Attitude(city.OfficerLoyalty));
            Row(_detail, L("two_offices", "兼任时，知遇与兵权按两职分别查。地方只扣太守一职，任一职合资格都可起事。"));
        }
        if (!city.IsCapital) Fact(UiKit.Localize("cn_city_revolt_readiness", "起事态势"), LocalAreaLoyaltyPatch.FormatReadiness(city.Readiness));
        Row(_detail, UiKit.Localize("cn_office_loyalty_actions", "行动条件（另计）"), heading: true);
        Row(_detail, ArmyHistoryWindowView.ActionFactors(score));
        Row(_detail, L("action_note", "忠心跌破反对线越多，发难的动机越强。行险助长动机，持重与制衡压低动机。择主还要看谁在争位。"));
        Fact(L("prestige", "威望"), Count(_court.Review.Prestige?.Score));
        if (!string.IsNullOrEmpty(_court.Ruler?.Temperament)) Fact(L("policy", "君主性情"), _court.Ruler.Temperament);
        LoyaltyDetails(city.Combined ? Governor(city.IsCapital) : "", score);
        if (city.Combined && city.OfficerLoyalty is LocalOfficeLoyaltyBreakdown military)
            LoyaltyDetails(Officer(city.Army?.IsGuard == true), military);
        Row(_detail, L("distance_note", "离京越远，威望和制衡传到当地的分量越轻。亲情和知遇仍按原分。"));
        if (_court.Ruler != null && _court.Ruler != person) Link(_court.Ruler);
    }

    private void LoyaltyDetails(string office, LocalOfficeLoyaltyBreakdown score)
    {
        Row(_detail, office + L("personal", "忠心明细"), heading: true);
        if (!score.Known) Row(_detail, string.Format(UiKit.Localize("cn_army_loyalty_partial_desc", "已知分项合计 {0}。"), score.KnownSubtotal));
        foreach (var part in ArmyHistoryWindowView.LoyaltyFactors(score)) Effect(part.Label, part.Points);
    }

    private void ReignDetails(CourtPoliticalReview review)
    {
        Fact(L("prestige", "威望"), Count(review.Prestige?.Score), UiPalette.SlabGold);
        if (!string.IsNullOrEmpty(_court.Ruler.Temperament)) Fact(L("policy", "君主性情"), _court.Ruler.Temperament);
        if (review.Prestige is ReignPrestige score)
        {
            var facts = review.Evidence;
            Effect(L("balance", "本任功过与资历"), score.Balance);
            Fact(L("talent", "才干"), string.Format(L("abilities", "外交 {0}  管理 {1}  军事 {2}"), score.Diplomacy, score.Stewardship, score.Warfare));
            Fact(L("seniority", "年龄与年资"), string.Format(L("service", "年龄 {0}  年资 {1}"),
                review.Immortal ? L("immortal", "不朽") : Points(score.Age), Points(score.Tenure)));
            Effect(L("battle", "战功与败绩"), score.War);
            Row(_detail, string.Format(L("wars", "{0}胜 {1}败，其中失都 {2} 次"), facts.wins, facts.losses, facts.capitalLosses));
            if (facts.warsIncomplete) Row(_detail, L("partial", "战果或失都记录不全，仅计可考部分"));
            Effect(L("land", "民生与疆土"), score.Recovery);
            Row(_detail, string.Format(L("recovery", "原城人口 {0}  失地 {1}"), Points(facts.populationPoints), Points(facts.territoryPoints)));
            if (!facts.territoryPoints.HasValue || !facts.populationPoints.HasValue)
                Row(_detail, L("estimates", "缺证项目暂缓计入。"));
            Row(_detail, L("prestige_note", "威望越过40和80后，每点对忠心的影响逐段减小。宽仁者善用外交怀柔，刚戾者效果较弱。沉猜者更重管理制衡。"));
        }
        Row(_detail, L("phase", "本朝国势"), heading: true);
        var state = review.Dynasty;
        Fact(L("phase_now", "当前国势"), review.Phase, UiPalette.SlabGold);
        if (state == null) return;
        if (state.confirmationYears > 0)
            Fact(L("pending", "待确认"), WorldBriefingWindow.DynastyPhaseLabel(state.pendingPhase) +
                $" {state.confirmationYears}/{LineageRules.DYNASTY_PHASE_CONFIRMATION_YEARS}");
        var latest = state.observations.Find(point => point.year == state.lastObservedYear);
        if (latest == null) return;
        Fact(L("peace_state", "战与和"), !latest.peaceKnown ? Unknown : latest.atWar ? L("war", "交战中") :
            string.Format(L("peace", "无战{0}年"), state.peaceYears));
        Row(_detail, string.Format(L("scale", "占天下 · 土地 {0}  人口 {1}"),
            Ratio(latest.landTiles, latest.worldLand), Ratio(latest.population, latest.worldPopulation)));
        var prior = DynastyPhaseCore.FiveYearsAgo(state);
        Row(_detail, string.Format(L("trend", "五年间 · 疆域 {0}  人口 {1}"),
            Ratio(latest.land, prior?.land ?? -1, true), Ratio(latest.population, prior?.population ?? -1, true)));
    }

    private static string Ratio(long value, long baseline, bool change = false) => value < 0 || baseline <= 0 ? Unknown :
        change ? ((double)value / baseline - 1).ToString("+0.#%;-0.#%;0%") : ((double)value / baseline).ToString("0.#%");
}
