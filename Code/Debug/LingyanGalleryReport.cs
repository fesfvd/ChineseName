using System;
using System.Collections.Generic;
using Chinese_Name.diagnostics;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>
/// 凌烟阁（F10）单国按朝只读装配层。
/// 与 TempleHallReport 100% 共享同一事实收集通道，独立消费 dynasty.lingyanDecrees，
/// 排除本朝君主并输出正榜（24 席）、当朝俊彦、待证与旧规快照分区。
/// </summary>
internal sealed class LingyanGalleryReport
{
    // 长局 A/B 前保留编译期回退入口；不改变存档或玩家设置。
    internal static readonly bool AnnualFactsEnabled = true;
    // 以朝代对象隔离读档和换图。复国合并后核对每段起止年，战果与死因沿当次事实计分。
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DynastyRecord,
        Dictionary<long, ServiceSummary>> ServiceByDynasty = new();

    private sealed class ServiceSummary
    {
        internal (int start, int end)[] periods;
        internal int years;

        internal bool Matches(List<MeritGeneralFact> terms)
        {
            if (terms.Count != periods.Length) return false;
            for (int i = 0; i < terms.Count; i++)
                if (terms[i].startYear != periods[i].start || terms[i].endYear != periods[i].end) return false;
            return true;
        }
    }

    private static void SummarizeService(DynastyRecord dynasty, List<MeritPersonFact> people)
    {
        var summaries = ServiceByDynasty.GetOrCreateValue(dynasty);
        foreach (var person in people)
        {
            var terms = person.generalships;
            if (terms.Count < 2 || terms.Exists(t => t.endYear <= 0)) continue;
            if (!summaries.TryGetValue(person.actorId, out var summary) || !summary.Matches(terms))
            {
                summary = new ServiceSummary {
                    periods = new (int, int)[terms.Count],
                    years = MeritHallCore.UnionGeneralshipYears(terms, person.militaryCurrentYear)
                };
                for (int i = 0; i < terms.Count; i++)
                    summary.periods[i] = (terms[i].startYear, terms[i].endYear);
                summaries[person.actorId] = summary;
            }
            person.closedServiceYears = summary.years;
        }
    }
    internal long kingdomId = -1L;
    internal int polityIndex;
    internal int currentYear;
    internal string kingdomName = string.Empty;
    internal string dynastyName = string.Empty;
    internal string dynastySpan = string.Empty;
    internal bool available;
    internal bool readOnly;
    internal bool dynastyEnded;
    internal LingyanContext context;
    internal int aliveSubjectCount;
    internal List<PolityView> polities = new List<PolityView>();
    internal List<MeritPersonFact> people = new List<MeritPersonFact>();
    internal List<MeritDecreeFact> decrees = new List<MeritDecreeFact>();
    internal List<GeneralshipRecord> generalships = new List<GeneralshipRecord>();
    internal HashSet<(long kingdom, int dynasty)> honorStages29 = new HashSet<(long, int)>();
    internal MeritHallResult merits = new MeritHallResult();

    internal static LingyanGalleryReport Build(long pKingdomId, int pPolityIndex = 0)
    {
        return Build(TempleHallReport.ReadRuntimeSource(pKingdomId), pPolityIndex, Date.getCurrentYear(),
            actorId => ReadRuntimeAffiliation(actorId, pKingdomId));
    }

    internal static LingyanGalleryReport Build(TempleHallSource pSource, int pPolityIndex, int pCurrentYear)
    {
        return Build(pSource, pPolityIndex, pCurrentYear, null);
    }

    /// <summary>年度只读评定：共享功绩事实与资格规则，省去太庙礼制和实时职务文案。</summary>
    internal static LingyanGalleryReport BuildAnnual(long kingdomId, int dynastyIndex)
    {
        return BuildAnnual(kingdomId, dynastyIndex, null);
    }

    internal static LingyanGalleryReport BuildAnnual(long kingdomId, int dynastyIndex, TempleHallFactIndex facts)
    {
        if (!AnnualFactsEnabled) return Build(kingdomId, dynastyIndex);
        facts ??= TempleHallReport.CaptureAnnualLingyanFacts();
        return Build(TempleHallReport.ReadAnnualLingyanSource(kingdomId, dynastyIndex, facts), dynastyIndex,
            Date.getCurrentYear(), actorId => ReadRuntimeAffiliation(actorId, kingdomId), false);
    }

    // 京卫终选只需可比的军功。任期、攻城份额和守城功按原朝代链合并，战名及胜负只供展示。
    internal static Dictionary<long, double> MilitaryScores(long kingdomId, int dynastyIndex, HashSet<long> actors)
    {
        var scores = new Dictionary<long, double>();
        TempleHallFactIndex facts;
        using (RuntimePerformance.Measure("Officers.CapitalGuardFacts"))
        {
            var selected = new TempleHallSource {
                generalships = LineageLedger.CopyGeneralshipsForActors(actors),
                siegeCredits = LineageLedger.CopySiegeCredits(null, actors)
            };
            facts = new TempleHallFactIndex(selected);
            RuntimePerformance.Count("Officers.CapitalGuardFinalists", actors.Count);
            RuntimePerformance.Count("Officers.CapitalGuardTerms", selected.generalships.Count);
        }
        var source = TempleHallReport.ReadAnnualLingyanSource(kingdomId, dynastyIndex, facts);
        int year = Date.getCurrentYear();
        var shared = new TempleHallReport { currentYear = year };
        if (!TempleHallReport.AssembleShared(source, dynastyIndex, year, shared, out _, false)) return scores;
        foreach (MeritPersonFact person in shared.people)
            if (actors.Contains(person.actorId) && MeritHallCore.LingyanMilitaryScore(person) is double score)
                scores.Add(person.actorId, score);
        return scores;
    }

    internal static LingyanGalleryReport BuildAnnual(TempleHallSource source, int dynastyIndex, int year)
    {
        if (!AnnualFactsEnabled) return Build(source, dynastyIndex, year);
        return Build(source?.Indexed(), dynastyIndex, year, null, false);
    }

    private static LingyanGalleryReport Build(TempleHallSource pSource, int pPolityIndex, int pCurrentYear,
        Func<long, MeritAffiliation> readAffiliation, bool includePresentation = true)
    {
        var report = new LingyanGalleryReport { currentYear = pCurrentYear };
        var shared = new TempleHallReport { currentYear = pCurrentYear };
        DynastyRecord dynasty;
        if (!TempleHallReport.AssembleShared(pSource, pPolityIndex, pCurrentYear, shared, out dynasty, includePresentation))
            return report;

        report.kingdomId = shared.kingdomId;
        report.polityIndex = shared.polityIndex;
        report.kingdomName = shared.kingdomName;
        report.dynastyName = shared.dynastyName;
        report.available = true;
        report.readOnly = shared.readOnly;
        report.polities.AddRange(shared.polities);
        report.people.AddRange(shared.people);
        report.generalships.AddRange(shared.generalships);
        report.honorStages29.Add((pSource.kingdomId, dynasty.index));
        if (pSource.restorationSources != null && pSource.restorationSources.TryGetValue(dynasty.index, out var ancestors))
            foreach (TempleHallSource stage in ancestors)
                report.honorStages29.Add((stage.kingdomId, stage.currentDynastyIndex));

        bool ended = dynasty.endedYear > 0 || !string.IsNullOrEmpty(dynasty.endKind);
        bool previous = pSource.country.dynasties[pSource.country.dynasties.Count - 1] != dynasty;
        report.context = ended || previous || (pSource.kingdomStatusKnown && !pSource.kingdomAlive)
            ? LingyanContext.Historical
            : pSource.kingdomStatusKnown && pSource.kingdomAlive && pSource.currentDynastyIndex == dynasty.index
                ? LingyanContext.Current : LingyanContext.Unknown;
        report.dynastyEnded = report.context == LingyanContext.Historical;
        foreach (MeritPersonFact person in report.people)
        {
            if (person.deceased)
            {
                if (pSource.tryReadDeathAffiliation != null
                    && pSource.tryReadDeathAffiliation(person.actorId, out long? kingdomId))
                    person.deathAffiliation = ToAffiliation(kingdomId, report.kingdomId);
                continue;
            }
            MeritAffiliation affiliation;
            person.currentAffiliation = readAffiliation != null ? readAffiliation(person.actorId)
                : pSource.actorAffiliations != null && pSource.actorAffiliations.TryGetValue(person.actorId, out affiliation)
                    ? affiliation : MeritAffiliation.Unknown;
        }
        if (report.dynastyEnded)
        {
            string start = dynasty.foundedYear > 0 ? dynasty.foundedYear.ToString() : "?";
            string end = dynasty.endedYear > 0 ? dynasty.endedYear.ToString() : "?";
            report.dynastySpan = "故阁 · " + start + "—" + end + " 年";
        }
        else if (report.context == LingyanContext.Unknown)
        {
            report.dynastySpan = "国朝状态待核";
        }
        else if (dynasty.foundedYear > 0)
        {
            report.dynastySpan = "存续 · 始于 " + dynasty.foundedYear + " 年";
        }
        else
        {
            report.dynastySpan = "存续";
        }

        foreach (DynastyRecord stage in shared.dynastyStages)
        if (stage.lingyanDecrees != null)
        {
            foreach (LingyanDecree d in stage.lingyanDecrees)
            {
                if (d == null) continue;
                report.decrees.Add(new MeritDecreeFact
                {
                    actorId = d.actorId,
                    actorName = d.actorName ?? string.Empty,
                    action = d.action,
                    wing = d.wing,
                    rank = d.rank,
                    note = d.note ?? string.Empty
                });
            }
        }

        if (!includePresentation) SummarizeService(dynasty, report.people);
        report.merits = MeritHallCore.Evaluate(report.people, report.decrees, MeritMode.LingyanGallery, report.context);
        int alive = 0;
        foreach (MeritCandidate c in report.merits.candidates)
            if (!c.deceased && c.lingyanEligibility == LingyanEligibility.Eligible) alive++;
        report.aliveSubjectCount = alive;
        return report;
    }

    private static MeritAffiliation ReadRuntimeAffiliation(long actorId, long kingdomId)
    {
        if (!LineageLedger.WorldReady || World.world == null || World.world.units == null)
            return MeritAffiliation.Unknown;
        Actor actor = World.world.units.get(actorId);
        if (actor == null || actor.data == null || actor.data.id != actorId || !actor.isAlive())
            return MeritAffiliation.Unknown;
        return ToAffiliation(LineageLedger.CaptureDeathKingdomId(actor), kingdomId);
    }

    private static MeritAffiliation ToAffiliation(long? pActualKingdomId, long pReportKingdomId)
    {
        if (!pActualKingdomId.HasValue) return MeritAffiliation.Unknown;
        if (pActualKingdomId == LineageLedger.StatelessKingdomId) return MeritAffiliation.Stateless;
        return pActualKingdomId == pReportKingdomId ? MeritAffiliation.Domestic : MeritAffiliation.Foreign;
    }
}
