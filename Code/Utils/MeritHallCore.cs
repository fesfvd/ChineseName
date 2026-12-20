using System;
using System.Collections.Generic;

namespace Chinese_Name.utils;

internal enum MeritMode { TempleAccompany, LingyanGallery }
internal enum MeritWing { Auto = 0, EastCivil = 1, WestMilitary = 2 }
internal enum MeritCoverage { None = 0, Partial = 1, Complete = 2 }
internal enum MeritAffiliation { Unknown = 0, Domestic = 1, Foreign = 2, Stateless = 3 }
internal enum LingyanContext { Unknown = 0, Current = 1, Historical = 2 }
internal enum LingyanEligibility
{
    Unknown = 0, Eligible = 1, Foreign = 2, Stateless = 3, Historical = 4, Monarch = 5,
    ForeignAtDeath = 6, StatelessAtDeath = 7
}

internal sealed class MeritServiceSpan
{
    public long cityId = -1;
    public string cityName = string.Empty;
    public int startYear = -1, endYearExclusive = -1;
    public bool ongoing;
}

internal sealed class MeritRegencyFact
{
    public string monarchName = string.Empty;
    public int startYear = -1;
    public int endYear = -1;
}

internal sealed class MeritWarFact
{
    public long warId = -1;
    public string warName = string.Empty;
    public int startYear = -1;
    public int endYear = -1;
    public bool ended;
    public bool won;
}

internal sealed class MeritGeneralFact
{
    public long id = -1;
    public string armyName = string.Empty;
    public string cityName = string.Empty;
    public int startYear = -1;
    public int endYear = -1;
    public string endKind = string.Empty;
    public bool statsKnown, fallenInBattle;
    public int meritRuleVersion;
    public int kills, totalKills, kingsSlain, captainsSlain, leadersSlain;
    public int strictWarriorKills, strictCaptainsSlain;
    public List<MeritWarFact> wars = new List<MeritWarFact>();
}

internal sealed class MeritCityBreakdown
{
    public long cityId = -1;
    public string cityName = string.Empty;
    public double popScore;
    public double materialScore;
    public bool hasNegativePop;
    public int segments;
}

internal sealed class MeritSiegeDetail
{
    public long siegeId = -1;
    public long cityId = -1;
    public string cityName = string.Empty;
    public int year = -1;
    public double share;
}

internal sealed class MeritPersonFact
{
    public List<string> origins = new List<string>();
    public long actorId = -1;
    public string actorName = string.Empty;
    public bool deceased, inMainHall, isDynastyMonarch, legalRootChief;
    public MeritAffiliation currentAffiliation;
    public MeritAffiliation deathAffiliation;
    public int deathYear = -1;
    public int militaryCurrentYear = -1;
    internal int? closedServiceYears;
    public string currentRole = string.Empty;
    public int currentRoleKind; // 0=无 1=太守 2=队长
    public string currentRolePlace = string.Empty;
    public int regentCount;
    public MeritCoverage civilCoverage = MeritCoverage.None;
    public MeritCoverage militaryCoverage = MeritCoverage.None;
    public MeritCoverageIssue civilIssues, militaryIssues;
    public double popScoreN;
    public bool popHasNegative;
    public double materialScoreG; // 固定 5*Δu 事实单位；含复国前承段，Score 统一换算。
    public double siegeCreditsA;
    public double defensePoints29;
    public int majorDefenseActions29;
    public bool legacySnapshot;
    public MeritWing legacyWing;
    public string legacySummary = string.Empty;
    public List<MeritServiceSpan> civilServices = new List<MeritServiceSpan>();
    public List<MeritRegencyFact> regencies = new List<MeritRegencyFact>();
    public List<MeritGeneralFact> generalships = new List<MeritGeneralFact>();
    public List<MeritCityBreakdown> cityBreakdowns = new List<MeritCityBreakdown>();
    public List<MeritSiegeDetail> siegeDetails = new List<MeritSiegeDetail>();
}

internal sealed class MeritDecreeFact
{
    public long actorId = -1;
    public string actorName = string.Empty, note = string.Empty;
    public int action, wing, rank;
}

internal sealed class MeritReason
{
    public string kind = string.Empty;
    public int value, secondaryValue;
    public double scoreValue;
}

internal sealed class MeritCandidate
{
    public List<string> origins = new List<string>();
    public long actorId;
    public string actorName = string.Empty;
    public string currentRole = string.Empty;
    public int currentRoleKind;
    public string currentRolePlace = string.Empty;
    public bool deceased, inMainHall, isDynastyMonarch;
    public LingyanEligibility lingyanEligibility;
    public bool deathAffiliationUnknown;
    public int deathYear = -1;
    public MeritWing wing;
    public MeritWing earnedTrack29;
    public MeritCoverage civilCoverage, militaryCoverage;
    public MeritCoverageIssue civilIssues, militaryIssues;
    public bool civilQualified, militaryQualified, militaryPartialPassed, decreed, statsKnown, fallenInBattle;
    public bool popHasNegative, legacySnapshot;
    public string legacySummary = string.Empty;
    public int decreedRank;
    public int galleryRank;
    public int civilYears, cityCount, regentCount;
    public int militaryYears;
    public int wars, wins, kills, kingsSlain, captainsSlain, leadersSlain;
    public int strictKillsK, strictCaptainsJ;
    public double civilBaseB, civilPopN, civilMaterialG, civilRegencyR;
    public double militarySiegeA;
    public double militaryTenureScore;
    public double defensePoints29;
    public int majorDefenseActions29;
    public double civilScore, militaryScore, totalScore;
    public List<MeritReason> reasons = new List<MeritReason>();
    public List<MeritServiceSpan> civilServices = new List<MeritServiceSpan>();
    public List<MeritRegencyFact> regencies = new List<MeritRegencyFact>();
    public List<MeritGeneralFact> generalships = new List<MeritGeneralFact>();
    public List<MeritWarFact> warFacts = new List<MeritWarFact>();
    public List<MeritCityBreakdown> cityBreakdowns = new List<MeritCityBreakdown>();
    public List<MeritSiegeDetail> siegeDetails = new List<MeritSiegeDetail>();
}

internal sealed class MeritLegacyItem
{
    public long actorId = -1;
    public string actorName = string.Empty;
    public MeritWing wing;
    public string summary = string.Empty;
}

internal sealed class MeritHallResult
{
    public List<MeritCandidate> eastCivil = new List<MeritCandidate>();
    public List<MeritCandidate> westMilitary = new List<MeritCandidate>();
    public List<MeritCandidate> ranking = new List<MeritCandidate>();
    public List<MeritCandidate> candidates = new List<MeritCandidate>();
    public List<MeritCandidate> risingCandidates = new List<MeritCandidate>();
    public List<MeritCandidate> partialCandidates = new List<MeritCandidate>();
    public List<MeritCandidate> affiliationPending = new List<MeritCandidate>();
    public List<MeritCandidate> legacySnapshots = new List<MeritCandidate>();
}

internal sealed class MeritDecreeValidation { public bool valid; public string error = string.Empty; }

/// <summary>
/// 功臣累计模型纯逻辑评估（宪法 10.13.4–10.13.10，规则版本 2）。
/// 同一底座服务太庙两庑与凌烟阁；不采集、不写入、不原地改动输入。
/// </summary>
internal static class MeritHallCore
{
    private const double Eps = 1e-9;

    public static MeritHallResult Evaluate(IList<MeritPersonFact> pPeople,
        IList<MeritDecreeFact> pDecrees, MeritMode pMode, LingyanContext pContext)
    {
        return Compose(pPeople, pDecrees, pMode, true, pContext);
    }

    /// <summary>太庙两庑敕定校验：仅限有据已故且未入正殿者；受每庑 24 席安全上限约束。</summary>
    public static MeritDecreeValidation ValidateMeritDecree(IList<MeritPersonFact> pPeople,
        IList<MeritDecreeFact> pDecrees, long pActorId, int pAction, int pWing)
    {
        if (pAction < 0 || pAction > 2) return Invalid("merit_invalid_action");
        if (pWing < 0 || pWing > 2) return Invalid("merit_invalid_wing");
        MeritPersonFact target = FindTarget(pPeople, pActorId);
        if (target == null || pActorId < 0) return Invalid("merit_actor_not_found");
        if (!target.deceased) return Invalid("merit_deceased_required");
        if (target.inMainHall) return Invalid("merit_main_hall_excluded");
        if (pAction == 1 && pWing == 0 && Score(target).wing == MeritWing.Auto)
            return Invalid("merit_wing_required");
        List<MeritDecreeFact> proposed = ReplaceDecree(pDecrees, pActorId, pAction, pWing, 0);
        MeritHallResult trial = Compose(pPeople, proposed, MeritMode.TempleAccompany, false, LingyanContext.Historical);
        if (trial.eastCivil.Count > MeritHallRules.MaxWingCap || trial.westMilitary.Count > MeritHallRules.MaxWingCap)
            return Invalid("merit_wing_cap");
        return new MeritDecreeValidation { valid = true };
    }

    /// <summary>凌烟阁独立敕定校验（宪法 10.13.10）：允许在世与已故非君主臣属，支持指定主轨与 1–24 席次。</summary>
    public static MeritDecreeValidation ValidateLingyanDecree(IList<MeritPersonFact> pPeople,
        IList<MeritDecreeFact> pDecrees, long pActorId, int pAction, int pWing, int pRank, LingyanContext pContext)
    {
        if (pAction < 0 || pAction > 2) return Invalid("merit_invalid_action");
        if (pWing < 0 || pWing > 2) return Invalid("merit_invalid_wing");
        if (pRank < 0 || pRank > MeritHallRules.GalleryCap) return Invalid("lingyan_invalid_rank");
        MeritPersonFact target = FindTarget(pPeople, pActorId);
        if (target == null || pActorId < 0) return Invalid("merit_actor_not_found");
        if (target.isDynastyMonarch) return Invalid("lingyan_monarch_excluded");
        if (pAction != 1) return new MeritDecreeValidation { valid = true };
        Dictionary<long, MeritDecreeFact> commands = EffectiveCommands(pDecrees);
        MeritDecreeFact existing;
        bool retainedGrant = commands.TryGetValue(pActorId, out existing) && existing.action == 1;
        string eligibilityError = LingyanEligibilityError(GetLingyanEligibility(target, pContext));
        if (!target.deceased && !retainedGrant && eligibilityError.Length > 0) return Invalid(eligibilityError);
        if (pWing == 0 && Score(target).wing == MeritWing.Auto)
            return Invalid("merit_wing_required");
        if (pRank > 0)
            foreach (MeritDecreeFact decree in commands.Values)
                if (decree != null && decree.actorId != pActorId && decree.action == 1 && decree.rank == pRank
                    && FindTarget(pPeople, decree.actorId) is MeritPersonFact occupant && !occupant.isDynastyMonarch)
                    return Invalid("lingyan_rank_occupied");
        List<MeritDecreeFact> proposed = ReplaceDecree(pDecrees, pActorId, pAction, pWing, pRank);
        MeritHallResult trial = Compose(pPeople, proposed, MeritMode.LingyanGallery, false, pContext);
        if (trial.ranking.Count > MeritHallRules.GalleryCap
            && !Evaluate(pPeople, pDecrees, MeritMode.LingyanGallery, pContext).ranking.Exists(c => c.actorId == pActorId))
            return Invalid("lingyan_cap_exceeded");
        return new MeritDecreeValidation { valid = true };
    }

    /// <summary>一次性 v25→v26 旧规迁移快照推算：仅在读取旧档时运行一次，绝不参与现行自动排位。</summary>
    public static List<MeritLegacyItem> EvaluateLegacySnapshot(IList<MeritPersonFact> pPeople)
    {
        var items = new List<MeritLegacyItem>();
        if (pPeople == null) return items;
        var seen = new HashSet<long>();
        foreach (MeritPersonFact p in pPeople)
        {
            if (p == null || p.actorId < 0 || !seen.Add(p.actorId) || p.inMainHall) continue;
            var spans = new List<MeritServiceSpan>();
            var cities = new HashSet<long>();
            if (p.civilServices != null) foreach (MeritServiceSpan s in p.civilServices)
                if (s != null && s.cityId >= 0 && s.startYear > 0 && s.endYearExclusive > s.startYear)
                { spans.Add(s); cities.Add(s.cityId); }
            int years = UnionYears(spans);
            double civYears = (double)years / MeritHallRules.LegacyCivilYearsThreshold;
            double civMulti = Math.Min((double)years / MeritHallRules.LegacyCivilMultiCityYears,
                (double)cities.Count / MeritHallRules.LegacyCivilMultiCityCount);
            double civChief = p.legalRootChief ? (double)years / MeritHallRules.LegacyCivilClanChiefYears : 0.0;
            double civScore = Math.Max(Math.Max(civYears, civMulti), Math.Max(civChief, p.regentCount > 0 ? 1.0 : 0.0));
            bool civOk = civScore >= 1.0;

            int kills = 0, kings = 0, caps = 0, leaders = 0, wins = 0;
            var wars = new Dictionary<long, bool>();
            bool fallen = false;
            var termIds = new HashSet<long>();
            if (p.generalships != null) foreach (MeritGeneralFact g in p.generalships)
            {
                if (g == null || (g.id >= 0 && !termIds.Add(g.id))) continue;
                fallen |= g.fallenInBattle;
                if (!g.statsKnown) continue;
                kills = Add(kills, g.kills);
                kings = Add(kings, g.kingsSlain);
                caps = Add(caps, g.captainsSlain);
                leaders = Add(leaders, g.leadersSlain);
                if (g.wars != null) foreach (MeritWarFact w in g.wars)
                    if (w != null && w.warId >= 0) { bool prev; wars.TryGetValue(w.warId, out prev); wars[w.warId] = prev || w.won; }
            }
            foreach (bool won in wars.Values) if (won) wins++;
            double camp = Math.Min(Math.Min((double)wars.Count / MeritHallRules.LegacyMilitaryCampaignMinWars,
                (double)wins / MeritHallRules.LegacyMilitaryCampaignMinWins), (double)kills / MeritHallRules.LegacyMilitaryCampaignMinKills);
            double milScore = Math.Max(Math.Max(camp, (double)kills / MeritHallRules.LegacyMilitaryHighKillsThreshold),
                Math.Max((double)kings / MeritHallRules.LegacyMilitarySlainKingThreshold,
                    (double)Add(caps, leaders) / MeritHallRules.LegacyMilitarySlainLeadersThreshold));
            if (fallen) milScore = Math.Max(milScore, (double)kills / MeritHallRules.LegacyMilitaryFallenMinKills);
            bool milOk = milScore >= 1.0;
            if (!civOk && !milOk) continue;

            MeritWing wing = milOk && !civOk ? MeritWing.WestMilitary
                : civOk && !milOk ? MeritWing.EastCivil
                : (kings > 0 || fallen) ? MeritWing.WestMilitary
                : p.regentCount > 0 ? MeritWing.EastCivil
                : milScore > civScore ? MeritWing.WestMilitary : MeritWing.EastCivil;

            string summary = wing == MeritWing.EastCivil
                ? (p.regentCount > 0 ? "旧规辅政 " + p.regentCount + " 任" : "旧规太守 " + years + " 年")
                : (kings > 0 ? "旧规斩敌王 " + kings : "旧规战时击杀 " + kills);
            items.Add(new MeritLegacyItem
            {
                actorId = p.actorId,
                actorName = p.actorName ?? string.Empty,
                wing = wing,
                summary = summary
            });
        }
        items.Sort((a, b) => a.actorId.CompareTo(b.actorId));
        return items;
    }

    private static MeritPersonFact FindTarget(IList<MeritPersonFact> people, long actorId)
    {
        if (people == null) return null;
        foreach (MeritPersonFact p in people)
            if (p != null && p.actorId == actorId) return p;
        return null;
    }

    private static List<MeritDecreeFact> ReplaceDecree(IList<MeritDecreeFact> decrees, long actorId,
        int action, int wing, int rank)
    {
        var proposed = new List<MeritDecreeFact>();
        if (decrees != null) foreach (MeritDecreeFact d in decrees)
            if (d != null && d.actorId != actorId) proposed.Add(d);
        if (action != 0)
            proposed.Add(new MeritDecreeFact { actorId = actorId, action = action, wing = wing, rank = rank });
        return proposed;
    }

    private static MeritDecreeValidation Invalid(string key) { return new MeritDecreeValidation { error = key }; }

    public static LingyanEligibility GetLingyanEligibility(MeritPersonFact person, LingyanContext context)
    {
        if (person == null) return LingyanEligibility.Unknown;
        if (person.isDynastyMonarch) return LingyanEligibility.Monarch;
        if (context == LingyanContext.Historical) return LingyanEligibility.Historical;
        if (person.deceased)
        {
            if (context == LingyanContext.Current)
            {
                if (person.deathAffiliation == MeritAffiliation.Foreign) return LingyanEligibility.ForeignAtDeath;
                if (person.deathAffiliation == MeritAffiliation.Stateless) return LingyanEligibility.StatelessAtDeath;
            }
            return LingyanEligibility.Historical;
        }
        if (context != LingyanContext.Current) return LingyanEligibility.Unknown;
        switch (person.currentAffiliation)
        {
            case MeritAffiliation.Domestic: return LingyanEligibility.Eligible;
            case MeritAffiliation.Foreign: return LingyanEligibility.Foreign;
            case MeritAffiliation.Stateless: return LingyanEligibility.Stateless;
            default: return LingyanEligibility.Unknown;
        }
    }

    public static string LingyanEligibilityError(LingyanEligibility eligibility)
    {
        switch (eligibility)
        {
            case LingyanEligibility.Eligible:
            case LingyanEligibility.Historical: return string.Empty;
            case LingyanEligibility.Foreign: return "lingyan_foreign_subject";
            case LingyanEligibility.Stateless: return "lingyan_stateless_subject";
            case LingyanEligibility.ForeignAtDeath: return "lingyan_foreign_at_death";
            case LingyanEligibility.StatelessAtDeath: return "lingyan_stateless_at_death";
            case LingyanEligibility.Monarch: return "lingyan_monarch_excluded";
            default: return "lingyan_affiliation_unknown";
        }
    }

    private static Dictionary<long, MeritDecreeFact> EffectiveCommands(IList<MeritDecreeFact> decrees)
    {
        var commands = new Dictionary<long, MeritDecreeFact>();
        if (decrees != null) foreach (MeritDecreeFact d in decrees)
            if (d != null && d.actorId >= 0 && d.action >= 0 && d.action <= 2 && d.wing >= 0 && d.wing <= 2)
            {
                if (d.action == 0) commands.Remove(d.actorId);
                else commands[d.actorId] = d;
            }
        return commands;
    }

    private static MeritHallResult Compose(IList<MeritPersonFact> people, IList<MeritDecreeFact> decrees,
        MeritMode mode, bool cap, LingyanContext context)
    {
        var result = new MeritHallResult();
        var facts = new Dictionary<long, MeritPersonFact>();
        if (people != null) foreach (MeritPersonFact p in people)
            if (p != null && p.actorId >= 0 && !facts.ContainsKey(p.actorId)) facts.Add(p.actorId, p);

        Dictionary<long, MeritDecreeFact> commands = EffectiveCommands(decrees);

        if (mode == MeritMode.LingyanGallery)
            return ComposeLingyan(facts, commands, cap, context);

        foreach (MeritPersonFact p in facts.Values)
        {
            MeritCandidate c = Score(p);
            result.candidates.Add(c);
            if (p.legacySnapshot) result.legacySnapshots.Add(c);
            if (!p.deceased || p.inMainHall) continue;
            MeritDecreeFact d;
            if (commands.TryGetValue(p.actorId, out d) && d.action == 2) continue;
            if (c.wing == MeritWing.EastCivil) result.eastCivil.Add(c);
            if (c.wing == MeritWing.WestMilitary) result.westMilitary.Add(c);
        }
        result.candidates.Sort((a, b) => a.actorId.CompareTo(b.actorId));
        result.legacySnapshots.Sort((a, b) => a.actorId.CompareTo(b.actorId));
        result.eastCivil.Sort(CompareEast);
        result.westMilitary.Sort(CompareWest);
        Trim(result.eastCivil, MeritHallRules.DefaultWingCap);
        Trim(result.westMilitary, MeritHallRules.DefaultWingCap);

        foreach (MeritCandidate c in result.candidates)
        {
            MeritDecreeFact d;
            MeritPersonFact p = facts[c.actorId];
            if (!p.deceased || p.inMainHall || !commands.TryGetValue(c.actorId, out d) || d.action != 1) continue;
            MeritWing wing = d.wing == 0 ? c.wing : (MeritWing)d.wing;
            if (wing == MeritWing.Auto) continue;
            result.eastCivil.Remove(c);
            result.westMilitary.Remove(c);
            c.wing = wing;
            c.decreed = true;
            Reason(c, "Decreed", d.wing);
            (wing == MeritWing.EastCivil ? result.eastCivil : result.westMilitary).Add(c);
        }
        result.eastCivil.Sort(CompareEast);
        result.westMilitary.Sort(CompareWest);
        if (cap)
        {
            Trim(result.eastCivil, MeritHallRules.MaxWingCap);
            Trim(result.westMilitary, MeritHallRules.MaxWingCap);
        }
        result.ranking.AddRange(result.eastCivil);
        result.ranking.AddRange(result.westMilitary);
        result.ranking.Sort(CompareGallery);
        return result;
    }

    private static MeritHallResult ComposeLingyan(Dictionary<long, MeritPersonFact> facts,
        Dictionary<long, MeritDecreeFact> commands, bool cap, LingyanContext context)
    {
        var result = new MeritHallResult();
        var pinned = new List<MeritCandidate>();
        var autoMain = new List<MeritCandidate>();

        foreach (MeritPersonFact p in facts.Values)
        {
            MeritCandidate c = Score(p);
            if (p.isDynastyMonarch) continue;
            c.lingyanEligibility = GetLingyanEligibility(p, context);
            c.deathAffiliationUnknown = p.deceased && p.deathAffiliation == MeritAffiliation.Unknown;
            result.candidates.Add(c);
            if (p.legacySnapshot) result.legacySnapshots.Add(c);

            MeritDecreeFact d;
            bool hasCmd = commands.TryGetValue(p.actorId, out d);
            if (hasCmd && d.action == 2) continue;

            if (hasCmd && d.action == 1)
            {
                MeritWing wing = d.wing == 0 ? c.wing : (MeritWing)d.wing;
                if (wing == MeritWing.Auto)
                    wing = BestDisplayWing(c);
                c.wing = wing;
                c.decreed = true;
                c.decreedRank = d.rank >= 1 && d.rank <= MeritHallRules.GalleryCap ? d.rank : 0;
                Reason(c, "Decreed", (int)wing, c.decreedRank);
                if (c.decreedRank >= 1) pinned.Add(c);
                else autoMain.Add(c);
                continue;
            }

            if (LingyanEligibilityError(c.lingyanEligibility).Length == 0 && (c.civilQualified || c.militaryQualified))
            {
                autoMain.Add(c);
            }
        }

        result.candidates.Sort((a, b) => a.actorId.CompareTo(b.actorId));
        pinned.Sort((a, b) => a.decreedRank != b.decreedRank
            ? a.decreedRank.CompareTo(b.decreedRank)
            : a.actorId.CompareTo(b.actorId));

        var seats = new MeritCandidate[MeritHallRules.GalleryCap];
        foreach (MeritCandidate pin in pinned)
        {
            int slot = pin.decreedRank - 1;
            if (seats[slot] == null) seats[slot] = pin;
            else autoMain.Add(pin); // 兼容旧档中重复指定的席次
        }
        autoMain.Sort(CompareGallery);
        int nextAuto = 0;
        for (int slot = 0; slot < seats.Length; slot++)
        {
            MeritCandidate candidate = seats[slot];
            if (candidate == null && nextAuto < autoMain.Count) candidate = autoMain[nextAuto++];
            if (candidate == null) continue;
            candidate.galleryRank = slot + 1;
            result.ranking.Add(candidate);
        }
        if (!cap)
            for (; nextAuto < autoMain.Count; nextAuto++)
                result.ranking.Add(autoMain[nextAuto]);
        var finalMain = new HashSet<long>();
        foreach (MeritCandidate c in result.ranking)
        {
            finalMain.Add(c.actorId);
            (c.wing == MeritWing.WestMilitary ? result.westMilitary : result.eastCivil).Add(c);
        }

        foreach (MeritCandidate c in result.candidates)
        {
            if (finalMain.Contains(c.actorId)) continue;
            MeritDecreeFact d;
            if (commands.TryGetValue(c.actorId, out d) && d.action == 2) continue;

            if (LingyanEligibilityError(c.lingyanEligibility).Length > 0)
            {
                if (c.lingyanEligibility == LingyanEligibility.Unknown) result.affiliationPending.Add(c);
                continue;
            }

            bool hasComplete = c.civilCoverage == MeritCoverage.Complete || c.militaryCoverage == MeritCoverage.Complete;
            bool hasPartial = c.civilCoverage == MeritCoverage.Partial || c.militaryCoverage == MeritCoverage.Partial;
            if (!c.deceased && hasComplete)
            {
                result.risingCandidates.Add(c);
            }
            else if (hasPartial)
            {
                result.partialCandidates.Add(c);
            }
        }

        result.risingCandidates.Sort(CompareRising);
        result.partialCandidates.Sort(ComparePartial);
        result.affiliationPending.Sort((a, b) => a.actorId.CompareTo(b.actorId));
        result.legacySnapshots.Sort((a, b) => a.actorId.CompareTo(b.actorId));
        return result;
    }

    internal static double? LingyanMilitaryScore(MeritPersonFact person)
    {
        if (person.isDynastyMonarch || person.militaryCoverage == MeritCoverage.None) return null;
        return Score(person).militaryScore;
    }

    private static MeritCandidate Score(MeritPersonFact p)
    {
        var c = new MeritCandidate
        {
            actorId = p.actorId,
            actorName = p.actorName ?? string.Empty,
            currentRole = p.currentRole ?? string.Empty,
            currentRoleKind = p.currentRoleKind,
            currentRolePlace = p.currentRolePlace ?? string.Empty,
            deceased = p.deceased,
            inMainHall = p.inMainHall,
            isDynastyMonarch = p.isDynastyMonarch,
            deathYear = p.deathYear,
            regentCount = Math.Max(0, p.regentCount),
            civilCoverage = p.civilCoverage,
            militaryCoverage = p.militaryCoverage,
            civilIssues = p.civilIssues, militaryIssues = p.militaryIssues,
            popHasNegative = p.popHasNegative,
            legacySnapshot = p.legacySnapshot,
            legacySummary = p.legacySummary ?? string.Empty
        };
        if (p.origins != null) c.origins.AddRange(p.origins);

        var spans = new List<MeritServiceSpan>();
        var cities = new HashSet<long>();
        if (p.civilServices != null) foreach (MeritServiceSpan s in p.civilServices)
            if (s != null && s.cityId >= 0 && s.startYear > 0 && s.endYearExclusive > s.startYear)
            {
                spans.Add(s);
                cities.Add(s.cityId);
                c.civilServices.Add(new MeritServiceSpan
                {
                    cityId = s.cityId,
                    cityName = s.cityName ?? string.Empty,
                    startYear = s.startYear,
                    endYearExclusive = s.endYearExclusive,
                    ongoing = s.ongoing
                });
            }
        if (p.regencies != null) foreach (MeritRegencyFact r in p.regencies)
            if (r != null)
            {
                c.regencies.Add(new MeritRegencyFact
                {
                    monarchName = r.monarchName ?? string.Empty,
                    startYear = r.startYear,
                    endYear = r.endYear
                });
            }
        c.cityCount = cities.Count;
        c.civilYears = UnionYears(spans);
        c.civilBaseB = Math.Min(MeritHallRules.CivilTenureCap, MeritHallRules.CivilTenurePerYear * c.civilYears);
        c.civilPopN = p.popScoreN;
        c.civilMaterialG = Math.Min(MeritHallRules.CivilMaterialCap,
            Math.Max(0.0, p.materialScoreG) * MeritHallRules.CivilMaterialScoreMultiplier);
        c.civilRegencyR = Math.Min(MeritHallRules.CivilRegencyCap, MeritHallRules.CivilRegencyPerTerm * c.regentCount);
        if (p.cityBreakdowns != null) foreach (MeritCityBreakdown b in p.cityBreakdowns)
            if (b != null) c.cityBreakdowns.Add(new MeritCityBreakdown
            {
                cityId = b.cityId, cityName = b.cityName ?? string.Empty,
                popScore = b.popScore,
                materialScore = b.materialScore * MeritHallRules.CivilMaterialScoreMultiplier,
                hasNegativePop = b.hasNegativePop, segments = b.segments
            });

        if (c.civilCoverage != MeritCoverage.None)
            c.civilScore = c.civilBaseB + c.civilPopN + c.civilMaterialG + c.civilRegencyR;
        c.civilQualified = c.civilCoverage == MeritCoverage.Complete
            && c.civilScore >= MeritHallRules.QualifyThreshold - Eps;

        if (c.civilYears > 0) Reason(c, "CivilBaseB", c.civilYears, c.cityCount, c.civilBaseB);
        if (Math.Abs(c.civilPopN) > Eps) Reason(c, "CivilPopN", c.cityBreakdowns.Count, c.popHasNegative ? 1 : 0, c.civilPopN);
        if (c.civilMaterialG > Eps) Reason(c, "CivilMaterialG", 0, 0, c.civilMaterialG);
        if (c.regentCount > 0) Reason(c, "CivilRegencyR", c.regentCount, 0, c.civilRegencyR);
        if (c.civilCoverage == MeritCoverage.Partial) Reason(c, "CivilCoveragePartial", 0);

        var terms = new HashSet<long>();
        var anonymous = new HashSet<MeritGeneralFact>();
        var wars = new Dictionary<long, bool>();
        var warDetails = new Dictionary<long, MeritWarFact>();
        bool fallen = false, unknown = false;
        if (p.generalships != null) foreach (MeritGeneralFact g in p.generalships)
        {
            if (g == null || (g.id >= 0 ? !terms.Add(g.id) : !anonymous.Add(g))) continue;
            var copiedTerm = new MeritGeneralFact
            {
                id = g.id,
                armyName = g.armyName ?? string.Empty,
                cityName = g.cityName ?? string.Empty,
                startYear = g.startYear,
                endYear = g.endYear,
                endKind = g.endKind ?? string.Empty,
                statsKnown = g.statsKnown,
                fallenInBattle = g.fallenInBattle,
                meritRuleVersion = g.meritRuleVersion,
                kills = g.kills,
                totalKills = g.totalKills,
                kingsSlain = g.kingsSlain,
                captainsSlain = g.captainsSlain,
                leadersSlain = g.leadersSlain,
                strictWarriorKills = g.strictWarriorKills,
                strictCaptainsSlain = g.strictCaptainsSlain
            };
            if (g.wars != null) foreach (MeritWarFact w in g.wars)
            {
                if (w == null || w.warId < 0) continue;
                copiedTerm.wars.Add(new MeritWarFact
                {
                    warId = w.warId,
                    warName = w.warName ?? string.Empty,
                    startYear = w.startYear,
                    endYear = w.endYear,
                    ended = w.ended,
                    won = w.won
                });
            }
            c.generalships.Add(copiedTerm);
            fallen |= g.fallenInBattle;
            if (!g.statsKnown) { unknown = true; continue; }
            c.statsKnown = true;
            c.kills = Add(c.kills, g.kills);
            c.kingsSlain = Add(c.kingsSlain, g.kingsSlain);
            c.captainsSlain = Add(c.captainsSlain, g.captainsSlain);
            c.leadersSlain = Add(c.leadersSlain, g.leadersSlain);
            c.strictKillsK = Add(c.strictKillsK, g.strictWarriorKills);
            c.strictCaptainsJ = Add(c.strictCaptainsJ, g.strictCaptainsSlain);
            if (g.wars != null) foreach (MeritWarFact w in g.wars)
            {
                if (w == null || w.warId < 0) continue;
                bool won;
                wars.TryGetValue(w.warId, out won);
                wars[w.warId] = won || w.won;
                MeritWarFact existingWar;
                if (!warDetails.TryGetValue(w.warId, out existingWar))
                {
                    warDetails[w.warId] = new MeritWarFact
                    {
                        warId = w.warId,
                        warName = w.warName ?? string.Empty,
                        startYear = w.startYear,
                        endYear = w.endYear,
                        ended = w.ended,
                        won = w.won
                    };
                }
                else
                {
                    existingWar.won |= w.won;
                    existingWar.ended |= w.ended;
                    if (string.IsNullOrEmpty(existingWar.warName) && !string.IsNullOrEmpty(w.warName))
                        existingWar.warName = w.warName;
                }
            }
        }
        c.wars = wars.Count;
        foreach (bool won in wars.Values) if (won) c.wins++;
        foreach (MeritWarFact wf in warDetails.Values) c.warFacts.Add(wf);
        c.warFacts.Sort((a, b) => a.startYear != b.startYear ? a.startYear.CompareTo(b.startYear) : a.warId.CompareTo(b.warId));
        c.fallenInBattle = fallen;
        c.militarySiegeA = Math.Max(0.0, p.siegeCreditsA);
        c.defensePoints29 = p.defensePoints29;
        c.majorDefenseActions29 = p.majorDefenseActions29;
        c.militaryYears = p.closedServiceYears ?? UnionGeneralshipYears(c.generalships, p.militaryCurrentYear);
        c.militaryTenureScore = Math.Min(MeritHallRules.MilitaryTenureCap,
            MeritHallRules.MilitaryTenurePerYear * c.militaryYears);
        if (p.siegeDetails != null) foreach (MeritSiegeDetail s in p.siegeDetails)
            if (s != null) c.siegeDetails.Add(new MeritSiegeDetail
            {
                siegeId = s.siegeId, cityId = s.cityId, cityName = s.cityName ?? string.Empty,
                year = s.year, share = s.share
            });

        if (c.militaryCoverage != MeritCoverage.None)
        {
            c.militaryScore = c.militaryTenureScore
                + MeritHallRules.MilitarySiegePoints * c.militarySiegeA
                + c.defensePoints29
                + MeritHallRules.MilitaryWarriorKillPoints * c.strictKillsK
                + MeritHallRules.MilitaryCaptainBonusPoints * c.strictCaptainsJ
                + MeritHallRules.MilitaryKingPoints * c.kingsSlain
                + (fallen ? MeritHallRules.MilitaryFallenPoints : 0.0);
        }
        c.militaryQualified = c.militaryCoverage == MeritCoverage.Complete
            && c.militaryScore >= MeritHallRules.QualifyThreshold - Eps;
        c.militaryPartialPassed = c.militaryCoverage == MeritCoverage.Partial
            && c.militaryScore >= MeritHallRules.QualifyThreshold - Eps;

        double completeCiv = c.civilCoverage == MeritCoverage.Complete ? Math.Max(0.0, c.civilScore) : 0.0;
        double completeMil = c.militaryCoverage == MeritCoverage.Complete ? Math.Max(0.0, c.militaryScore) : 0.0;
        c.totalScore = (c.civilCoverage == MeritCoverage.Complete || c.militaryCoverage == MeritCoverage.Complete)
            ? completeCiv + completeMil
            : Math.Max(0.0, c.civilScore) + Math.Max(0.0, c.militaryScore);

        if (c.militarySiegeA > Eps) Reason(c, "MilitarySiegeA", c.siegeDetails.Count, 0, MeritHallRules.MilitarySiegePoints * c.militarySiegeA);
        if (c.militaryYears > 0) Reason(c, "MilitaryTenure", c.militaryYears, 0, c.militaryTenureScore);
        if (c.strictKillsK > 0) Reason(c, "StrictWarriorKills", c.strictKillsK, c.strictCaptainsJ,
            MeritHallRules.MilitaryWarriorKillPoints * c.strictKillsK + MeritHallRules.MilitaryCaptainBonusPoints * c.strictCaptainsJ);
        if (fallen) Reason(c, "FallenInBattle", 1, 0, MeritHallRules.MilitaryFallenPoints);
        if (c.kingsSlain > 0) Reason(c, "SlainKing", c.kingsSlain, 0, MeritHallRules.MilitaryKingPoints * c.kingsSlain);
        if (c.leadersSlain > 0) Reason(c, "SlainLeaderFootnote", c.leadersSlain);
        if (unknown || c.militaryCoverage == MeritCoverage.Partial) Reason(c, "MilitaryCoveragePartial", 0);

        if (c.militaryQualified && !c.civilQualified) c.wing = MeritWing.WestMilitary;
        else if (c.civilQualified && !c.militaryQualified) c.wing = MeritWing.EastCivil;
        else if (c.civilQualified && c.militaryQualified)
            c.wing = c.militaryScore > c.civilScore + Eps ? MeritWing.WestMilitary : MeritWing.EastCivil;
        // 事实主轨在敕定改写榜上列位前固定。证据缺口不能借另一轨的分数晋荣。
        if (c.civilCoverage == MeritCoverage.Complete && completeCiv > Eps)
            c.earnedTrack29 = MeritWing.EastCivil;
        if (c.militaryCoverage == MeritCoverage.Complete && completeMil > completeCiv + Eps)
            c.earnedTrack29 = MeritWing.WestMilitary;
        return c;
    }

    public static MeritWing BestDisplayWing(MeritCandidate c)
    {
        if (c == null) return MeritWing.EastCivil;
        if (c.wing != MeritWing.Auto) return c.wing;
        if (c.militaryCoverage != MeritCoverage.None && c.civilCoverage == MeritCoverage.None) return MeritWing.WestMilitary;
        if (c.civilCoverage != MeritCoverage.None && c.militaryCoverage == MeritCoverage.None) return MeritWing.EastCivil;
        return c.militaryScore > c.civilScore + Eps ? MeritWing.WestMilitary : MeritWing.EastCivil;
    }

    public static double PrimaryTrackScore(MeritCandidate c)
    {
        if (c == null) return 0.0;
        MeritWing w = BestDisplayWing(c);
        return w == MeritWing.WestMilitary ? c.militaryScore : c.civilScore;
    }

    private static int UnionYears(List<MeritServiceSpan> spans)
    {
        if (spans.Count == 0) return 0;
        spans.Sort((a, b) => a.startYear != b.startYear ? a.startYear.CompareTo(b.startYear) : a.endYearExclusive.CompareTo(b.endYearExclusive));
        int start = spans[0].startYear, end = spans[0].endYearExclusive; long total = 0;
        for (int i = 1; i < spans.Count; i++)
        {
            MeritServiceSpan s = spans[i];
            if (s.startYear <= end) end = Math.Max(end, s.endYearExclusive);
            else { total += (long)end - start; start = s.startYear; end = s.endYearExclusive; }
        }
        return (int)Math.Min(int.MaxValue, total + (long)end - start);
    }

    internal static int UnionGeneralshipYears(List<MeritGeneralFact> terms, int currentYear)
    {
        if (terms == null || terms.Count == 0) return 0;
        if (terms.Count == 1)
        {
            var term = terms[0];
            if (term == null || term.startYear <= 0) return 0;
            return Math.Max(0, (term.endYear > 0 ? term.endYear : currentYear) - term.startYear);
        }
        var intervals = new List<(int start, int end)>();
        foreach (MeritGeneralFact term in terms)
        {
            if (term == null || term.startYear <= 0) continue;
            int endExclusive = term.endYear > 0 ? term.endYear : currentYear;
            if (endExclusive <= term.startYear) continue;
            intervals.Add((term.startYear, endExclusive));
        }
        if (intervals.Count == 0) return 0;
        intervals.Sort((a, b) => a.start != b.start ? a.start.CompareTo(b.start) : a.end.CompareTo(b.end));
        long total = 0;
        int start = intervals[0].start, end = intervals[0].end;
        for (int i = 1; i < intervals.Count; i++)
        {
            var interval = intervals[i];
            if (interval.start <= end) end = Math.Max(end, interval.end);
            else { total += (long)end - start; start = interval.start; end = interval.end; }
        }
        return (int)Math.Min(int.MaxValue, total + (long)end - start);
    }

    private static int Add(int a, int b) { return (int)Math.Min(int.MaxValue, (long)a + Math.Max(0, b)); }

    private static void Reason(MeritCandidate c, string kind, int value, int secondary = 0, double scoreValue = 0.0)
    { c.reasons.Add(new MeritReason { kind = kind, value = value, secondaryValue = secondary, scoreValue = scoreValue }); }

    private static int CompareGallery(MeritCandidate a, MeritCandidate b)
    {
        double pa = PrimaryTrackScore(a), pb = PrimaryTrackScore(b);
        int n = Math.Abs(pb - pa) > Eps ? pb.CompareTo(pa) : 0;
        if (n != 0) return n;
        n = Math.Abs(b.totalScore - a.totalScore) > Eps ? b.totalScore.CompareTo(a.totalScore) : 0;
        return n != 0 ? n : a.actorId.CompareTo(b.actorId);
    }

    private static int CompareEast(MeritCandidate a, MeritCandidate b)
    {
        int n = Math.Abs(b.civilScore - a.civilScore) > Eps ? b.civilScore.CompareTo(a.civilScore) : 0;
        if (n != 0) return n;
        n = Math.Abs(b.totalScore - a.totalScore) > Eps ? b.totalScore.CompareTo(a.totalScore) : 0;
        return n != 0 ? n : a.actorId.CompareTo(b.actorId);
    }

    private static int CompareWest(MeritCandidate a, MeritCandidate b)
    {
        int n = Math.Abs(b.militaryScore - a.militaryScore) > Eps ? b.militaryScore.CompareTo(a.militaryScore) : 0;
        if (n != 0) return n;
        n = Math.Abs(b.totalScore - a.totalScore) > Eps ? b.totalScore.CompareTo(a.totalScore) : 0;
        return n != 0 ? n : a.actorId.CompareTo(b.actorId);
    }

    private static int CompareRising(MeritCandidate a, MeritCandidate b)
    {
        double sa = Math.Max(a.civilCoverage == MeritCoverage.Complete ? a.civilScore : -9999.0,
            a.militaryCoverage == MeritCoverage.Complete ? a.militaryScore : -9999.0);
        double sb = Math.Max(b.civilCoverage == MeritCoverage.Complete ? b.civilScore : -9999.0,
            b.militaryCoverage == MeritCoverage.Complete ? b.militaryScore : -9999.0);
        int n = Math.Abs(sb - sa) > Eps ? sb.CompareTo(sa) : 0;
        return n != 0 ? n : a.actorId.CompareTo(b.actorId);
    }

    private static int ComparePartial(MeritCandidate a, MeritCandidate b)
    {
        if (a.militaryPartialPassed != b.militaryPartialPassed)
            return a.militaryPartialPassed ? -1 : 1;
        return CompareGallery(a, b);
    }

    private static void Trim(List<MeritCandidate> list, int count)
    { if (list.Count > count) list.RemoveRange(count, list.Count - count); }
}
