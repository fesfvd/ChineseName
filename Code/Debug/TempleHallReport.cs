using System;
using System.Collections.Generic;
using Chinese_Name.lineage;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

internal delegate bool ReadDeathAffiliation(long pActorId, out long? pKingdomId);

/// <summary>太庙与凌烟阁共用的显式事实输入。仅保存只读事实视图，构建过程中不采集或补写历史。</summary>
internal sealed class TempleHallSource
{
    internal long kingdomId = -1;
    internal bool readOnly;
    internal bool kingdomStatusKnown, kingdomAlive;
    internal int currentDynastyIndex;
    internal Dictionary<long, MeritAffiliation> actorAffiliations = new Dictionary<long, MeritAffiliation>();
    internal ReadDeathAffiliation tryReadDeathAffiliation;
    internal int meritTrackingStartYear = -1;
    internal KingdomLedger ledger;
    internal CountryRecord country;
    internal KinGraph graph;
    internal List<PolityView> polities = new List<PolityView>();
    internal List<LordshipRecord> lordships = new List<LordshipRecord>();
    internal Dictionary<long, long> currentLords = new Dictionary<long, long>();
    internal List<ClanRecord> clans = new List<ClanRecord>();
    internal List<ClanChiefTerm> chiefs = new List<ClanChiefTerm>();
    internal List<GeneralshipRecord> generalships = new List<GeneralshipRecord>();
    internal List<WarRecord> wars = new List<WarRecord>();
    internal List<CivilMeritEntry> civilMeritEntries = new List<CivilMeritEntry>();
    internal List<SiegeCreditRecord> siegeCredits = new List<SiegeCreditRecord>();
    internal Func<long, int, IReadOnlyList<DefenseMerit29>> readDefenseMerits29;
    internal List<MeritCollectionIssue> collectionIssues = new List<MeritCollectionIssue>();
    internal Dictionary<long, string> liveRoles = new Dictionary<long, string>();
    internal Dictionary<int, List<TempleHallSource>> restorationSources = new Dictionary<int, List<TempleHallSource>>();
    internal TempleHallFactIndex factIndex;

    internal TempleHallSource Indexed()
    {
        TempleHallSource copy = IndexedLocal();
        if (restorationSources == null) return copy;
        copy.restorationSources = new Dictionary<int, List<TempleHallSource>>();
        foreach (var entry in restorationSources)
        {
            var stages = new List<TempleHallSource>();
            foreach (TempleHallSource stage in entry.Value) stages.Add(stage.IndexedLocal());
            copy.restorationSources.Add(entry.Key, stages);
        }
        return copy;
    }

    private TempleHallSource IndexedLocal()
    {
        var copy = (TempleHallSource)MemberwiseClone();
        copy.factIndex = new TempleHallFactIndex(this);
        return copy;
    }
}

/// <summary>指定一国一朝的只读装配层；展示与敕定校验共用同一份事实，不持久化派生分数。</summary>
internal sealed class TempleHallReport
{
    internal const int UnknownPaternalGeneration = int.MinValue;
    internal long kingdomId = -1;
    internal int polityIndex, currentYear;
    internal string kingdomName = string.Empty, dynastyName = string.Empty;
    internal bool available, readOnly;
    internal List<PolityView> polities = new List<PolityView>();
    internal List<TempleReignFact> reigns = new List<TempleReignFact>();
    internal List<MeritPersonFact> people = new List<MeritPersonFact>();
    internal List<MeritDecreeFact> decrees = new List<MeritDecreeFact>();
    internal List<GeneralshipRecord> generalships = new List<GeneralshipRecord>();
    internal List<DynastyRecord> dynastyStages = new List<DynastyRecord>();
    internal TempleHallResult hall = new TempleHallResult();
    internal MeritHallResult merits = new MeritHallResult();
    private List<LedgerRow> _posthumousRows = new List<LedgerRow>();

    /// <summary>牌位任期的谥号与谥议快照；按原国家、原任定位，兼容核心复制后的牌位事实。</summary>
    internal LedgerRow PosthumousOf(TempleReignFact reign)
    {
        if (reign == null) return null;
        return _posthumousRows.Find(row => row.kingdomId == reign.sourceKingdomId
            && row.reignId == reign.reignId && row.toId == reign.actorId
            && row.year == reign.startYear && row.index == reign.sequence);
    }

    internal static TempleHallSource ReadRuntimeSource(long pKingdomId)
    {
        return ReadRuntimeSource(pKingdomId, 0, true);
    }

    internal static TempleHallFactIndex CaptureAnnualLingyanFacts() =>
        new TempleHallFactIndex(ReadRuntimeSourceLocal(-1, false));

    internal static TempleHallSource ReadAnnualLingyanSource(long kingdomId, int dynastyIndex,
        TempleHallFactIndex facts)
    {
        return ReadRuntimeSource(kingdomId, dynastyIndex, false, facts);
    }

    private static TempleHallSource ReadRuntimeSource(long pKingdomId, int selectedIndex, bool includePresentation,
        TempleHallFactIndex facts = null)
    {
        TempleHallSource source = ReadRuntimeSourceLocal(pKingdomId, includePresentation, facts);
        foreach (PolityView polity in source.polities)
        {
            if (selectedIndex > 0 && polity.index != selectedIndex) continue;
            List<PolityView> stages = RestorationContinuity.Stages(pKingdomId, polity.index);
            if (stages.Count <= 1) continue;
            var predecessors = new List<TempleHallSource>();
            foreach (PolityView stage in stages)
            {
                if (stage.kingdomId == pKingdomId && stage.index == polity.index) continue;
                LineageLedger.TryGet(stage.kingdomId, out KingdomLedger ledger);
                LineageLedger.TryGetCountry(stage.kingdomId, out CountryRecord country);
                var prior = new TempleHallSource {
                    kingdomId = stage.kingdomId, currentDynastyIndex = stage.index,
                    ledger = ledger, country = country, graph = source.graph,
                    readOnly = source.readOnly, meritTrackingStartYear = source.meritTrackingStartYear,
                    polities = LineageLedger.PolitiesOf(stage.kingdomId), lordships = source.lordships,
                    clans = source.clans, chiefs = source.chiefs, generalships = source.generalships,
                    wars = source.wars, civilMeritEntries = source.civilMeritEntries,
                    siegeCredits = source.siegeCredits, collectionIssues = source.collectionIssues,
                    readDefenseMerits29 = source.readDefenseMerits29,
                    liveRoles = source.liveRoles, tryReadDeathAffiliation = source.tryReadDeathAffiliation,
                    factIndex = source.factIndex
                };
                predecessors.Add(prior);
            }
            source.restorationSources[polity.index] = predecessors;
        }
        return source;
    }

    private static TempleHallSource ReadRuntimeSourceLocal(long pKingdomId, bool includePresentation,
        TempleHallFactIndex facts = null)
    {
        LineageLedger.TryGet(pKingdomId, out KingdomLedger ledger);
        LineageLedger.TryGetCountry(pKingdomId, out CountryRecord country);
        var roles = new Dictionary<long, string>();
        if (includePresentation && World.world != null && World.world.cities != null)
        {
            foreach (City city in World.world.cities)
            {
                if (city == null || city.data == null || city.kingdom == null || city.kingdom.getID() != pKingdomId) continue;
                Actor leader = city.leader;
                if (leader != null && leader.data != null && leader.isAlive() && city.kingdom.king != leader)
                    roles[leader.data.id] = "现任" + (string.IsNullOrEmpty(city.name) ? "城" : city.name) + "太守";
            }
        }
        if (includePresentation && World.world != null && World.world.armies != null)
        {
            foreach (Army army in World.world.armies)
            {
                if (army == null || army.data == null) continue;
                Kingdom ak = army.getKingdom();
                if (ak == null || ak.getID() != pKingdomId) continue;
                Actor cap = army.getCaptain();
                if (cap != null && cap.data != null && cap.isAlive() && !roles.ContainsKey(cap.data.id))
                    roles[cap.data.id] = "现任" + (string.IsNullOrEmpty(army.data.name) ? "军团" : army.data.name) + "都尉";
            }
        }
        bool kingdomKnown = LineageLedger.WorldReady && World.world != null && World.world.kingdoms != null;
        Kingdom liveKingdom = kingdomKnown ? World.world.kingdoms.get(pKingdomId) : null;
        List<DynastyRecord> dynasties = country == null ? null : country.dynasties;
        DynastyRecord current = dynasties != null && dynasties.Count > 0 ? dynasties[dynasties.Count - 1] : null;
        return new TempleHallSource
        {
            kingdomId = pKingdomId,
            tryReadDeathAffiliation = LineageLedger.TryReadDeathAffiliation,
            kingdomStatusKnown = kingdomKnown,
            kingdomAlive = liveKingdom != null && liveKingdom.data != null && liveKingdom.isAlive() && liveKingdom.isCiv(),
            currentDynastyIndex = current == null ? 0 : current.index,
            readOnly = LineageLedger.ReadOnly || !LineageLedger.WorldReady,
            meritTrackingStartYear = LineageLedger.MeritTrackingStartYear,
            ledger = ledger, country = country, graph = LineageLedger.Graph,
            polities = LineageLedger.PolitiesOf(pKingdomId),
            lordships = facts != null ? facts.source.lordships : LineageLedger.CopyLordships(),
            currentLords = LineageLedger.CurrentLordsOf(pKingdomId),
            clans = facts != null ? facts.source.clans : new List<ClanRecord>(LineageLedger.Clans()),
            chiefs = facts != null ? facts.source.chiefs : new List<ClanChiefTerm>(ClanChiefArchive.All()),
            generalships = facts != null ? facts.source.generalships : LineageLedger.CopyGeneralships(),
            wars = facts != null ? facts.source.wars : LineageLedger.CopyWars(),
            civilMeritEntries = facts != null ? facts.source.civilMeritEntries : LineageLedger.CopyCivilMeritEntries(),
            siegeCredits = facts != null ? facts.source.siegeCredits : LineageLedger.CopySiegeCredits(),
            readDefenseMerits29 = LineageLedger.DefenseMerits29,
            collectionIssues = facts != null ? facts.source.collectionIssues : LineageLedger.CopyMeritCollectionIssues(),
            liveRoles = roles, factIndex = facts
        };
    }

    internal static TempleHallReport Build(long pKingdomId, int pPolityIndex = 0)
    {
        return Build(ReadRuntimeSource(pKingdomId), pPolityIndex, Date.getCurrentYear());
    }

    internal static TempleHallReport Build(TempleHallSource pSource, int pPolityIndex, int pCurrentYear)
    {
        var report = new TempleHallReport { currentYear = pCurrentYear };
        DynastyRecord dynasty;
        if (!AssembleShared(pSource, pPolityIndex, pCurrentYear, report, out dynasty)) return report;

        foreach (DynastyRecord stage in report.dynastyStages)
            if (stage.templeMeritDecrees != null) foreach (TempleMeritDecree d in stage.templeMeritDecrees)
                if (d != null) report.decrees.Add(new MeritDecreeFact { actorId = d.actorId,
                    actorName = d.actorName ?? string.Empty, action = d.action, wing = d.wing, note = d.note ?? string.Empty });
        report.merits = MeritHallCore.Evaluate(report.people, report.decrees, MeritMode.TempleAccompany, LingyanContext.Historical);
        return report;
    }

    /// <summary>太庙与凌烟阁共享同一份一国一朝事实装配，绝不复制第二套计算口径。</summary>
    internal static bool AssembleShared(TempleHallSource pSource, int pPolityIndex, int pCurrentYear,
        TempleHallReport report, out DynastyRecord dynasty, bool includeTemple = true)
    {
        if (!AssembleLocal(pSource, pPolityIndex, pCurrentYear, report, out dynasty, includeTemple)) return false;
        List<TempleHallSource> predecessors;
        if (pSource.restorationSources == null ||
            !pSource.restorationSources.TryGetValue(dynasty.index, out predecessors) || predecessors.Count == 0)
            return true;
        var parts = new List<TempleHallReport>();
        foreach (TempleHallSource prior in predecessors)
        {
            var part = new TempleHallReport { currentYear = pCurrentYear };
            if (AssembleLocal(prior, prior.currentDynastyIndex, pCurrentYear, part, out _, includeTemple)) parts.Add(part);
        }
        parts.Add(report);
        var reigns = new List<TempleReignFact>();
        var people = new Dictionary<long, MeritPersonFact>();
        var generals = new List<GeneralshipRecord>();
        var stages = new List<DynastyRecord>();
        var posthumousRows = new List<LedgerRow>();
        for (int stageOrder = 0; stageOrder < parts.Count; stageOrder++)
        {
            TempleHallReport part = parts[stageOrder];
            stages.AddRange(part.dynastyStages);
            posthumousRows.AddRange(part._posthumousRows);
            foreach (TempleReignFact reign in part.reigns) reign.stageOrder = stageOrder;
            reigns.AddRange(part.reigns);
            generals.AddRange(part.generalships);
            foreach (MeritPersonFact person in part.people)
            {
                if (!people.TryGetValue(person.actorId, out MeritPersonFact target))
                    people.Add(person.actorId, person);
                else MergePerson(target, person);
            }
        }
        report.generalships = generals;
        report.dynastyStages = stages;
        report.people = new List<MeritPersonFact>(people.Values);
        report.people.Sort((a, b) => a.actorId.CompareTo(b.actorId));
        // 年度凌烟只消费功绩与君主身份；昭穆、牌位和谥议不参与阁榜评定。
        if (!includeTemple) return true;

        // 任序属于原阶段，法统礼序另存；同人后段显式敕令覆盖前段有效号。
        GenealogyRepository genealogy = pSource.graph == null ? null : new GenealogyRepository(pSource.graph);
        var generations = new Dictionary<long, int>();
        long founderId = stages[0].founderId;
        foreach (TempleReignFact reign in reigns)
        {
            if (!generations.TryGetValue(reign.actorId, out int generation))
            {
                generation = PaternalGeneration(genealogy, founderId, reign.actorId);
                generations[reign.actorId] = generation;
            }
            reign.dynastyGeneration = generation;
            reign.generationKnown = generation > 0;
        }
        var templeCommands = new Dictionary<long, TempleDecree>();
        foreach (TempleHallReport part in parts)
        {
            foreach (TempleReignFact reign in part.reigns)
                if (reign.templeDecreeMode != TempleDecreeMode.Auto)
                    templeCommands[reign.actorId] = new TempleDecree {
                        actorId = reign.actorId, mode = reign.templeDecreeMode, temple = reign.effectiveTemple };
            foreach (DynastyRecord stage in part.dynastyStages)
                if (stage.templeDecrees != null) foreach (TempleDecree command in stage.templeDecrees)
                    if (command != null) templeCommands[command.actorId] = command;
        }
        foreach (TempleReignFact reign in reigns)
            if (templeCommands.TryGetValue(reign.actorId, out TempleDecree command))
            {
                reign.templeDecreeMode = command.mode;
                reign.effectiveTemple = command.mode == TempleDecreeMode.Auto ? reign.autoTemple
                    : command.mode == TempleDecreeMode.Revoked ? string.Empty : command.temple;
                reign.absenceReason = command.mode == TempleDecreeMode.Revoked ? "Revoked" : "NotGranted";
            }
        report.reigns = reigns;
        report._posthumousRows = posthumousRows;
        var templePeople = TemplePeopleForReigns(pSource.graph, reigns);
        report.hall = TempleHallCore.Build(reigns, templePeople);
        var main = new HashSet<long>();
        if (report.hall.centerFounder != null) main.Add(report.hall.centerFounder.actorId);
        foreach (TempleTablet t in report.hall.ancestors) main.Add(t.actorId);
        foreach (TempleTablet t in report.hall.leftZhao) main.Add(t.actorId);
        foreach (TempleTablet t in report.hall.rightMu) main.Add(t.actorId);
        foreach (MeritPersonFact person in report.people) person.inMainHall = main.Contains(person.actorId);
        return true;
    }

    private static void MergePerson(MeritPersonFact target, MeritPersonFact source)
    {
        target.deceased |= source.deceased;
        target.isDynastyMonarch |= source.isDynastyMonarch;
        target.legalRootChief |= source.legalRootChief;
        target.deathYear = Math.Max(target.deathYear, source.deathYear);
        target.militaryCurrentYear = Math.Max(target.militaryCurrentYear, source.militaryCurrentYear);
        target.regentCount += source.regentCount;
        target.popScoreN += source.popScoreN;
        target.materialScoreG += source.materialScoreG;
        target.popHasNegative |= source.popHasNegative;
        target.siegeCreditsA += source.siegeCreditsA;
        target.defensePoints29 += source.defensePoints29;
        target.majorDefenseActions29 += source.majorDefenseActions29;
        target.civilCoverage = MergeCoverage(target.civilCoverage, source.civilCoverage);
        target.militaryCoverage = MergeCoverage(target.militaryCoverage, source.militaryCoverage);
        target.civilIssues |= source.civilIssues;
        target.militaryIssues |= source.militaryIssues;
        target.civilServices.AddRange(source.civilServices);
        target.regencies.AddRange(source.regencies);
        target.generalships.AddRange(source.generalships);
        target.cityBreakdowns.AddRange(source.cityBreakdowns);
        target.siegeDetails.AddRange(source.siegeDetails);
        target.legacySnapshot |= source.legacySnapshot;
        if (!string.IsNullOrEmpty(source.legacySummary)) target.legacySummary = source.legacySummary;
        if (!string.IsNullOrEmpty(source.currentRole)) target.currentRole = source.currentRole;
        foreach (string origin in source.origins) if (!target.origins.Contains(origin)) target.origins.Add(origin);
    }

    private static MeritCoverage MergeCoverage(MeritCoverage a, MeritCoverage b) =>
        a == MeritCoverage.Partial || b == MeritCoverage.Partial ? MeritCoverage.Partial
        : a == MeritCoverage.Complete || b == MeritCoverage.Complete ? MeritCoverage.Complete : MeritCoverage.None;

    private static bool AssembleLocal(TempleHallSource pSource, int pPolityIndex, int pCurrentYear,
        TempleHallReport report, out DynastyRecord dynasty, bool includeTemple)
    {
        dynasty = null;
        if (pSource == null) return false;
        report.kingdomId = pSource.kingdomId;
        report.readOnly = pSource.readOnly;
        report.kingdomName = pSource.ledger != null ? pSource.ledger.name ?? string.Empty
            : pSource.country == null ? string.Empty : pSource.country.Name();
        if (pSource.polities != null) report.polities.AddRange(pSource.polities);
        List<DynastyRecord> dynasties = pSource.country == null ? null : pSource.country.dynasties;
        if (dynasties == null || dynasties.Count == 0) return false;
        dynasty = pPolityIndex <= 0 ? dynasties[dynasties.Count - 1]
            : dynasties.Find(d => d != null && d.index == pPolityIndex);
        if (dynasty == null || dynasty.index <= 0) return false;
        report.polityIndex = dynasty.index;
        report.dynastyStages.Add(dynasty);
        report.available = true;
        report.dynastyName = DynastyName.Build(dynasty.houseSurname, dynasty.realm);
        if (string.IsNullOrEmpty(report.dynastyName)) report.dynastyName = dynasty.lastName ?? string.Empty;
        int selectedIndex = dynasty.index;
        string stageLabel = report.polities.Find(p => p.index == selectedIndex) is PolityView stage
            ? RestorationContinuity.Label(stage) : report.dynastyName;

        int from = dynasty.foundedYear;
        bool last = ReferenceEquals(dynasty, dynasties[dynasties.Count - 1]);
        int to = dynasty.endedYear > 0 ? AfterYear(dynasty.endedYear)
            : last ? AfterYear(pCurrentYear) : -1;
        var byActor = new Dictionary<long, MeritPersonFact>();
        var localYears = new Dictionary<long, List<int>>();
        var deceased = KnownDeaths(pSource);
        var dynastyMonarchs = new HashSet<long>();
        var generations = new Dictionary<long, int>();
        GenealogyRepository genealogy = !includeTemple || pSource.graph == null ? null : new GenealogyRepository(pSource.graph);
        var regencies = new HashSet<string>();
        var titleScope = !includeTemple ? null : new ReignTitling.TitleScope { ledger = pSource.ledger,
            hasDynasties = report.polities.Count > 0,
            epochs = DynastyEpochs.Build(pSource.ledger, report.polities) };
        if (pSource.ledger != null && pSource.ledger.records != null)
            foreach (ReignRecord r in pSource.ledger.records)
            {
                if (r == null || r.dynastyIndex != dynasty.index || r.toId < 0) continue;
                dynastyMonarchs.Add(r.toId);
                if (includeTemple)
                {
                    report._posthumousRows.Add(new LedgerRow { kingdomId = pSource.kingdomId,
                        reignId = r.reignId, toId = r.toId, year = r.year, index = r.seq,
                        posthumous = r.EffectivePosthumous, posthumousReason = LineageReport.PosthumousReason(r) });
                    int generation;
                    if (!generations.TryGetValue(r.toId, out generation))
                    {
                        generation = PaternalGeneration(genealogy, dynasty.founderId, r.toId);
                        generations[r.toId] = generation;
                    }
                    report.reigns.Add(new TempleReignFact { actorId = r.toId, reignId = r.reignId,
                        actorName = r.toName ?? string.Empty, autoTemple = r.temple ?? string.Empty,
                        effectiveTemple = r.EffectiveTemple, templeDecreeMode = r.templeDecreeMode,
                        absenceReason = r.templeDecreeMode == TempleDecreeMode.Revoked ? "Revoked"
                            : ReignTitling.TempleAbsenceReason(titleScope, r),
                        sequence = r.seq, startYear = r.year, endYear = r.reignEndYear,
                        sourceKingdomId = pSource.kingdomId, sourceDynastyIndex = dynasty.index, sourceStage = stageLabel,
                        dynastyGeneration = generation, generationKnown = generation > 0,
                        deceased = IsDeceased(pSource.graph, deceased, r.toId) });
                }
                Person(byActor, pSource.graph, deceased, r.toId, r.toName);
                if (InWindow(r.year, from, to)) AddYear(localYears, r.toId, r.year);
                if (r.regentId < 0) continue;
                MeritPersonFact regent = Person(byActor, pSource.graph, deceased, r.regentId, string.Empty);
                string identity = r.reignId >= 0 ? "r" + r.reignId : "s" + r.seq + "|" + r.toId + "|" + r.year;
                if (regencies.Add(identity + "|" + r.regentId))
                {
                    regent.regentCount++;
                    regent.regencies.Add(new MeritRegencyFact
                    {
                        monarchName = r.toName ?? string.Empty,
                        startYear = r.year,
                        endYear = r.reignEndYear
                    });
                }
                if (InWindow(r.year, from, to)) AddYear(localYears, r.regentId, r.year);
            }
        AddRestorationSuccess(report, pSource, dynasty, genealogy, deceased, dynastyMonarchs, byActor, includeTemple);
        foreach (TempleReignFact reign in report.reigns)
        {
            reign.sourceKingdomId = pSource.kingdomId;
            reign.sourceDynastyIndex = dynasty.index;
            reign.sourceStage = stageLabel;
        }
        if (includeTemple)
            report.hall = TempleHallCore.Build(report.reigns, TemplePeopleForReigns(pSource.graph, report.reigns));
        var mainHall = new HashSet<long>();
        if (report.hall.centerFounder != null) mainHall.Add(report.hall.centerFounder.actorId);
        foreach (TempleTablet t in report.hall.ancestors) mainHall.Add(t.actorId);
        foreach (TempleTablet t in report.hall.leftZhao) mainHall.Add(t.actorId);
        foreach (TempleTablet t in report.hall.rightMu) mainHall.Add(t.actorId);

        AddCivilServices(report, pSource, from, to, byActor, localYears, deceased);
        AddCivilAccumulation(pSource, dynasty.index, byActor, deceased);
        AddMilitaryFacts(report, pSource, dynasty.index, from, to, byActor, localYears, deceased);
        AddSiegeCredits(pSource, dynasty.index, byActor, deceased);
        if (pSource.readDefenseMerits29 != null)
            foreach (DefenseMerit29 fact in pSource.readDefenseMerits29(pSource.kingdomId, dynasty.index))
            {
                MeritPersonFact person = Person(byActor, pSource.graph, deceased, fact.actorId, fact.actorName);
                person.defensePoints29 += fact.points;
                if (fact.points >= 10) person.majorDefenseActions29++;
            }
        AddChiefEvidence(pSource, from, to, byActor, localYears);
        ApplyLegacySnapshots(dynasty, pSource.graph, deceased, byActor);

        var hasGapCivil = new HashSet<long>();
        var hasTrackedCivil = new HashSet<long>();
        var civilEvidence = new Dictionary<long, Dictionary<long, CivilMeritEntry>>();
        if (pSource.civilMeritEntries != null)
        {
            foreach (CivilMeritEntry e in pSource.factIndex != null
                ? pSource.factIndex.CivilMerits(pSource.kingdomId, dynasty.index) : pSource.civilMeritEntries)
            {
                if (e == null || e.kingdomId != pSource.kingdomId || e.dynastyIndex != dynasty.index || e.actorId < 0) continue;
                hasTrackedCivil.Add(e.actorId);
                Dictionary<long, CivilMeritEntry> cityEntries;
                if (!civilEvidence.TryGetValue(e.actorId, out cityEntries))
                    civilEvidence[e.actorId] = cityEntries = new Dictionary<long, CivilMeritEntry>();
                cityEntries[e.cityId] = e;
                MeritPersonFact trackedPerson;
                if (byActor.TryGetValue(e.actorId, out trackedPerson))
                {
                    trackedPerson.civilIssues |= e.coverageIssues;
                    if (e.meritCollectionVersion < MeritCoverageCore.CollectionVersion)
                        trackedPerson.civilIssues |= MeritCoverageIssue.LegacyUnknown;
                }
                if (e.hasUntrackedGap)
                {
                    hasGapCivil.Add(e.actorId);
                    MeritPersonFact person;
                    if (byActor.TryGetValue(e.actorId, out person))
                        person.civilIssues |= e.coverageIssues == MeritCoverageIssue.None ? MeritCoverageIssue.LegacyUnknown : e.coverageIssues;
                }
            }
        }

        foreach (MeritPersonFact person in byActor.Values)
        {
            person.origins.Add(stageLabel);
            person.inMainHall = mainHall.Contains(person.actorId);
            person.isDynastyMonarch = dynastyMonarchs.Contains(person.actorId);
            string liveRole;
            if (!person.deceased && pSource.liveRoles != null && pSource.liveRoles.TryGetValue(person.actorId, out liveRole))
                person.currentRole = liveRole;

            // 文治覆盖判定：无实职且无辅政无记录 → None；有实职须全程在累计采集起点之后且无缺口才为 Complete
            bool hasCivil = person.civilServices.Count > 0 || person.regentCount > 0 || person.cityBreakdowns.Count > 0;
            if (!hasCivil)
            {
                person.civilCoverage = MeritCoverage.None;
            }
            else if (person.civilServices.Count == 0 && person.cityBreakdowns.Count == 0)
            {
                person.civilCoverage = MeritCoverage.Complete; // 仅辅政事实，无缺项
            }
            else
            {
                bool allAfterStart = pSource.meritTrackingStartYear > 0;
                if (allAfterStart)
                {
                    foreach (MeritServiceSpan s in person.civilServices)
                        if (s.startYear < pSource.meritTrackingStartYear) { allAfterStart = false; break; }
                }
                if (!allAfterStart) person.civilIssues |= MeritCoverageIssue.BeforeTracking;
                if (!hasTrackedCivil.Contains(person.actorId)) person.civilIssues |= MeritCoverageIssue.LegacyUnknown;
                Dictionary<long, CivilMeritEntry> cityEntries;
                civilEvidence.TryGetValue(person.actorId, out cityEntries);
                foreach (MeritServiceSpan service in person.civilServices)
                {
                    CivilMeritEntry entry;
                    if (cityEntries == null || !cityEntries.TryGetValue(service.cityId, out entry) || entry.trackedStartYear <= 0)
                        person.civilIssues |= MeritCoverageIssue.ObservationUnknown;
                    else if (entry.trackedStartYear > service.startYear) person.civilIssues |= MeritCoverageIssue.BeforeTracking;
                    else if (!MeritCoverageCore.CoversObservation(entry.observedSpans, service.startYear, service.endYearExclusive - 1))
                        person.civilIssues |= MeritCoverageIssue.ObservationUnknown;
                }
                person.civilCoverage = allAfterStart && !hasGapCivil.Contains(person.actorId)
                    && hasTrackedCivil.Contains(person.actorId)
                    ? MeritCoverage.Complete : MeritCoverage.Partial;
            }

            ApplyCivilCollectionIssues(pSource, dynasty.index, person);
            if (person.civilCoverage != MeritCoverage.None && person.civilIssues != MeritCoverageIssue.None)
                person.civilCoverage = MeritCoverage.Partial;

            // 规则版只说明计数字段语义；采集健康必须另有全任期契约，且不存在相关失败/未知范围。
            bool hasMil = person.generalships.Count > 0 || person.siegeDetails.Count > 0 || person.defensePoints29 > 0;
            if (!hasMil)
            {
                person.militaryCoverage = MeritCoverage.None;
            }
            else
            {
                if (person.generalships.Count == 0 && person.siegeDetails.Count > 0)
                    person.militaryIssues |= MeritCoverageIssue.StatisticsUnknown;
                person.militaryCoverage = person.militaryIssues == MeritCoverageIssue.None ? MeritCoverage.Complete : MeritCoverage.Partial;
            }

            report.people.Add(person);
        }
        report.people.Sort((a, b) => a.actorId.CompareTo(b.actorId));
        return true;
    }

    private static bool CollectionIssueMatches(MeritCollectionIssue issue, long kingdomId, int dynastyIndex,
        long actorId, long termId, long cityId, int startYear, int endExclusive)
    {
        if (issue.kingdomId >= 0 && issue.kingdomId != kingdomId) return false;
        if (issue.dynastyIndex > 0 && issue.dynastyIndex != dynastyIndex) return false;
        if (issue.actorId >= 0 && issue.actorId != actorId) return false;
        if (issue.generalshipId >= 0) return termId == issue.generalshipId;
        if (!issue.military && issue.cityId >= 0 && cityId != issue.cityId) return false;
        if (endExclusive > 0 && issue.firstYear > 0 && issue.firstYear >= endExclusive) return false;
        if (startYear > 0 && issue.lastYear > 0 && issue.lastYear < startYear) return false;
        return true;
    }

    private static void ApplyCivilCollectionIssues(TempleHallSource source, int dynastyIndex, MeritPersonFact person)
    {
        if (source.collectionIssues == null) return;
        foreach (MeritCollectionIssue issue in source.collectionIssues)
        {
            if (issue == null || issue.military) continue;
            bool matched = false;
            foreach (MeritServiceSpan service in person.civilServices)
                if (CollectionIssueMatches(issue, source.kingdomId, dynastyIndex, person.actorId, -1,
                    service.cityId, service.startYear, service.endYearExclusive)) { matched = true; break; }
            if (!matched && issue.actorId == person.actorId)
                matched = CollectionIssueMatches(issue, source.kingdomId, dynastyIndex, person.actorId, -1, issue.cityId, -1, -1);
            if (!matched && person.civilServices.Count == 0)
                foreach (MeritCityBreakdown city in person.cityBreakdowns)
                    if (CollectionIssueMatches(issue, source.kingdomId, dynastyIndex, person.actorId, -1, city.cityId, -1, -1))
                    { matched = true; break; }
            if (matched) person.civilIssues |= issue.reason;
        }
    }

    private static void AddCivilAccumulation(TempleHallSource source, int dynastyIndex,
        Dictionary<long, MeritPersonFact> people, DeathEvidence deceased)
    {
        if (source.civilMeritEntries == null) return;
        foreach (CivilMeritEntry e in source.factIndex != null
            ? source.factIndex.CivilMerits(source.kingdomId, dynastyIndex) : source.civilMeritEntries)
        {
            if (e == null || e.kingdomId != source.kingdomId || e.dynastyIndex != dynastyIndex || e.actorId < 0) continue;
            MeritPersonFact person = Person(people, source.graph, deceased, e.actorId, e.actorName);
            person.popScoreN += e.popScore;
            person.materialScoreG = Math.Min(MeritHallRules.CivilMaterialStoredCap, person.materialScoreG + Math.Max(0.0, e.materialScore));
            if (e.hasNegativePop) person.popHasNegative = true;
            person.cityBreakdowns.Add(new MeritCityBreakdown
            {
                cityId = e.cityId,
                cityName = e.cityName ?? string.Empty,
                popScore = e.popScore,
                materialScore = e.materialScore,
                hasNegativePop = e.hasNegativePop,
                segments = e.segments
            });
        }
    }

    private static void AddMilitaryFacts(TempleHallReport report, TempleHallSource source, int dynastyIndex,
        int from, int to, Dictionary<long, MeritPersonFact> people, Dictionary<long, List<int>> localYears,
        DeathEvidence deceased)
    {
        Dictionary<long, WarRecord> wars = source.factIndex != null
            ? source.factIndex.wars : TempleHallFactIndex.IndexWars(source.wars);
        if (source.generalships == null) return;
        foreach (GeneralshipRecord g in source.factIndex != null
            ? source.factIndex.Generalships(source.kingdomId, dynastyIndex) : source.generalships)
        {
            if (g == null || g.actorId < 0 || g.kingdomId != source.kingdomId || g.dynastyIndex != dynastyIndex) continue;
            report.generalships.Add(CopyGeneralship(g));
            MeritPersonFact person = Person(people, source.graph, deceased, g.actorId, g.actorName);
            person.militaryCurrentYear = report.currentYear;
            if (!g.statsKnown || g.meritRuleVersion < MeritHallRules.RuleVersion)
                person.militaryIssues |= MeritCoverageIssue.StatisticsUnknown;
            if (g.meritCollectionVersion < MeritCoverageCore.CollectionVersion)
                person.militaryIssues |= MeritCoverageIssue.LegacyUnknown;
            if (source.collectionIssues != null) foreach (MeritCollectionIssue issue in source.collectionIssues)
                if (issue != null && issue.military && CollectionIssueMatches(issue, source.kingdomId, dynastyIndex, g.actorId,
                    g.id, -1, g.startYear, g.endYear < 0 ? AfterYear(report.currentYear) : AfterYear(g.endYear)))
                    person.militaryIssues |= issue.reason;
            var fact = new MeritGeneralFact
            {
                id = g.id,
                armyName = g.armyName ?? string.Empty,
                cityName = g.cityName ?? string.Empty,
                startYear = g.startYear,
                endYear = g.endYear,
                endKind = g.endKind ?? string.Empty,
                statsKnown = g.statsKnown, meritRuleVersion = g.meritRuleVersion,
                kills = g.kills, totalKills = g.totalKills,
                kingsSlain = g.kingsSlain, captainsSlain = g.captainsSlain, leadersSlain = g.leadersSlain,
                strictWarriorKills = g.strictWarriorKills, strictCaptainsSlain = g.strictCaptainsSlain,
                fallenInBattle = g.endKind == GeneralshipEndKind.DiedInBattle
            };
            if (g.warIds != null) foreach (long warId in g.warIds)
            {
                WarRecord war;
                if (wars.TryGetValue(warId, out war))
                    fact.wars.Add(new MeritWarFact
                    {
                        warId = warId,
                        warName = war.name ?? string.Empty,
                        startYear = war.startYear,
                        endYear = war.endYear,
                        ended = war.ended,
                        won = Won(war, source.kingdomId)
                    });
            }
            person.generalships.Add(fact);
            if (InWindow(g.startYear, from, to)) AddYear(localYears, g.actorId, g.startYear);
        }
    }

    private static void AddSiegeCredits(TempleHallSource source, int dynastyIndex,
        Dictionary<long, MeritPersonFact> people, DeathEvidence deceased)
    {
        if (source.siegeCredits == null) return;
        foreach (SiegeCreditRecord s in source.factIndex != null
            ? source.factIndex.Sieges(source.kingdomId, dynastyIndex) : source.siegeCredits)
        {
            if (s == null || s.contributions == null) continue;
            foreach (SiegeTermShare sh in s.contributions)
            {
                if (sh == null || sh.kingdomId != source.kingdomId || sh.dynastyIndex != dynastyIndex || sh.actorId < 0) continue;
                if (sh.share <= 1e-9) continue;
                MeritPersonFact person = Person(people, source.graph, deceased, sh.actorId, sh.actorName);
                person.siegeCreditsA += sh.share;
                person.siegeDetails.Add(new MeritSiegeDetail
                {
                    siegeId = s.id, cityId = s.cityId, cityName = s.cityName ?? string.Empty,
                    year = s.year, share = sh.share
                });
            }
        }
    }

    private static void ApplyLegacySnapshots(DynastyRecord dynasty, KinGraph graph, DeathEvidence deceased,
        Dictionary<long, MeritPersonFact> people)
    {
        if (dynasty == null || dynasty.legacyMeritSnapshots == null) return;
        foreach (LegacyMeritSnapshot snap in dynasty.legacyMeritSnapshots)
        {
            if (snap == null || snap.actorId < 0) continue;
            MeritPersonFact person = Person(people, graph, deceased, snap.actorId, snap.actorName);
            person.legacySnapshot = true;
            person.legacyWing = (MeritWing)snap.wing;
            person.legacySummary = snap.summary ?? string.Empty;
        }
    }

    private static void AddCivilServices(TempleHallReport report, TempleHallSource source,
        int from, int to, Dictionary<long, MeritPersonFact> people, Dictionary<long, List<int>> years,
        DeathEvidence deceased)
    {
        IEnumerable<List<LordshipRecord>> cities = source.factIndex != null
            ? source.factIndex.LordshipCities(source.kingdomId)
            : TempleHallFactIndex.GroupLordships(source.lordships).Values;
        foreach (List<LordshipRecord> city in cities)
            for (int i = 0; i < city.Count; i++)
            {
                LordshipRecord fact = city[i];
                if (fact.kingdomId != source.kingdomId) continue;
                if (InWindow(fact.year, from, to))
                {
                    Person(people, source.graph, deceased, fact.actorId, fact.actorName);
                    AddYear(years, fact.actorId, fact.year);
                }
                if (fact.year <= 0 || from <= 0 || to <= from) continue;
                int end = -1;
                bool ongoing = false;
                if (i + 1 < city.Count) end = city[i + 1].year;
                else
                {
                    long current;
                    if (source.currentLords != null && source.currentLords.TryGetValue(fact.cityId, out current)
                        && current == fact.actorId)
                    {
                        end = AfterYear(report.currentYear);
                        ongoing = true;
                    }
                }
                if (end <= fact.year) continue;
                int start = Math.Max(from, fact.year);
                int clampedEnd = Math.Min(to, end);
                if (clampedEnd <= start) continue;
                if (clampedEnd < end) ongoing = false;
                Person(people, source.graph, deceased, fact.actorId, fact.actorName).civilServices.Add(
                    new MeritServiceSpan
                    {
                        cityId = fact.cityId,
                        cityName = fact.cityName ?? string.Empty,
                        startYear = start,
                        endYearExclusive = clampedEnd,
                        ongoing = ongoing
                    });
            }
    }

    private static void AddChiefEvidence(TempleHallSource source, int from, int to,
        Dictionary<long, MeritPersonFact> people, Dictionary<long, List<int>> years)
    {
        if (source.clans == null || source.chiefs == null || from <= 0 || to <= from) return;
        HashSet<long> roots = source.factIndex != null
            ? source.factIndex.rootClans : TempleHallFactIndex.RootClans(source.clans);
        foreach (ClanChiefTerm term in source.factIndex != null
            ? source.factIndex.Chiefs(people.Keys) : source.chiefs)
        {
            if (term == null || term.chiefId < 0 || term.accession != "合法宗子" || !roots.Contains(term.clanId)
                || term.startYear <= 0) continue;
            MeritPersonFact person;
            if (!people.TryGetValue(term.chiefId, out person)) continue;
            int start = Math.Max(from, term.startYear);
            int end = term.endYear > 0 ? Math.Min(to, AfterYear(term.endYear)) : to;
            if (end <= start) continue;
            List<int> dates;
            if (years.TryGetValue(term.chiefId, out dates) && dates.Exists(y => y >= start && y < end))
                person.legalRootChief = true;
            if (!person.legalRootChief) foreach (MeritServiceSpan service in person.civilServices)
                if (service.startYear < end && service.endYearExclusive > start)
                { person.legalRootChief = true; break; }
        }
    }

    /// <summary>独立接统证据不随任期正文裁剪；只投影本国本朝，不回写任期或补造庙号。</summary>
    private static void AddRestorationSuccess(TempleHallReport report, TempleHallSource source,
        DynastyRecord dynasty, GenealogyRepository genealogy, DeathEvidence deceased,
        HashSet<long> monarchs, Dictionary<long, MeritPersonFact> people, bool includeTemple)
    {
        RestorationClaim claim = source.country.restoration;
        RestorationSuccessFact success = claim?.success;
        if (claim == null || claim.status != RestorationStatus.Confirmed ||
            claim.claimedDynastyIndex != dynasty.index || success == null || success.actorId <= 0 ||
            success.reignId < 0 || success.year < 0) return;
        monarchs.Add(success.actorId);
        Person(people, source.graph, deceased, success.actorId, success.actorName);
        if (!includeTemple) return;
        TempleReignFact fact = report.reigns.Find(r => r.actorId == success.actorId && r.reignId == success.reignId);
        if (fact == null)
        {
            int generation = PaternalGeneration(genealogy, dynasty.founderId, success.actorId);
            fact = new TempleReignFact { actorId = success.actorId, reignId = success.reignId,
                actorName = success.actorName ?? string.Empty, sequence = success.seq,
                startYear = success.reignYear, dynastyGeneration = generation, generationKnown = generation > 0,
                templeDecreeMode = success.templeDecreeMode,
                effectiveTemple = success.templeDecreeMode == TempleDecreeMode.Decreed
                    ? success.decreedTemple ?? string.Empty : string.Empty,
                absenceReason = success.templeDecreeMode == TempleDecreeMode.Revoked ? "Revoked" : "NotGranted",
                deceased = IsDeceased(source.graph, deceased, success.actorId) };
            report.reigns.Add(fact);
        }
        fact.restorationSuccess = true;
    }

    /// <summary>只读父系共祖辈差；非正数保留为礼制待定，不冒充缺证或擅自压成第一世。</summary>
    private static int PaternalGeneration(GenealogyRepository genealogy, long founderId, long actorId)
    {
        if (founderId < 0 || actorId < 0) return UnknownPaternalGeneration;
        if (founderId == actorId) return 1;
        if (genealogy == null) return UnknownPaternalGeneration;
        GenealogyProof proof = genealogy.Prove(founderId, actorId, DescentLaw.Patrilineal);
        if (proof.Kind != RelationKind.Direct && proof.Kind != RelationKind.Collateral)
            return UnknownPaternalGeneration;
        return 1 + proof.DownDepth - proof.UpDepth;
    }

    private readonly struct DeathEvidence
    {
        internal readonly HashSet<long> LegacyActorIds;
        internal readonly ReadDeathAffiliation ReadConfirmedDeath;

        internal DeathEvidence(HashSet<long> pLegacyActorIds, ReadDeathAffiliation pReadConfirmedDeath)
        {
            LegacyActorIds = pLegacyActorIds;
            ReadConfirmedDeath = pReadConfirmedDeath;
        }
    }

    private static DeathEvidence KnownDeaths(TempleHallSource source)
    {
        var result = source.factIndex != null
            ? new HashSet<long>(source.factIndex.deceasedGenerals)
            : TempleHallFactIndex.DeceasedGenerals(source.generalships);
        if (source.ledger != null && source.ledger.records != null) foreach (ReignRecord r in source.ledger.records)
            if (r != null && r.toId >= 0 && (r.deathYear > 0 || r.deathActorId == r.toId || r.endKind == ReignEndKind.Death))
                result.Add(r.toId);
        return new DeathEvidence(result, source.tryReadDeathAffiliation);
    }

    private static MeritPersonFact Person(Dictionary<long, MeritPersonFact> people, KinGraph graph,
        DeathEvidence deceased, long actor, string name)
    {
        MeritPersonFact person;
        if (!people.TryGetValue(actor, out person))
        {
            KinNode node = default(KinNode);
            bool hasNode = graph != null && graph.TryGet(actor, out node);
            string recorded = hasNode ? node.name ?? string.Empty : string.Empty;
            int dy = hasNode && node.deathYear > 0 && node.deathYear != KinNode.UNKNOWN_BIRTH ? node.deathYear : -1;
            people[actor] = person = new MeritPersonFact
            {
                actorId = actor,
                actorName = string.IsNullOrEmpty(name) ? recorded : name,
                deceased = IsDeceased(graph, deceased, actor),
                deathYear = dy
            };
        }
        else if (string.IsNullOrEmpty(person.actorName) && !string.IsNullOrEmpty(name)) person.actorName = name;
        return person;
    }

    private static bool IsDeceased(KinGraph graph, DeathEvidence deceased, long actor)
    {
        if (deceased.ReadConfirmedDeath != null && deceased.ReadConfirmedDeath(actor, out _)) return true;
        KinNode node;
        return graph != null && graph.TryGet(actor, out node) ? !node.alive : deceased.LegacyActorIds.Contains(actor);
    }

    private static bool InWindow(int year, int from, int to) { return from > 0 && to > from && year >= from && year < to; }
    private static int AfterYear(int year) { return year > 0 && year < int.MaxValue ? year + 1 : -1; }

    /// <summary>
    /// 太庙只读取任期人物及其正/末位配偶。遍历整张谱系图会把年度凌烟观察的成本
    /// 绑定到历史节点总数；相关 ID 集合已经足够复现 TempleHallCore 的全部输入。
    /// </summary>
    private static List<TemplePersonFact> TemplePeopleForReigns(KinGraph graph,
        IList<TempleReignFact> reigns)
    {
        var ids = new HashSet<long>();
        if (reigns != null)
            foreach (TempleReignFact reign in reigns)
            {
                if (reign == null || reign.actorId < 0) continue;
                ids.Add(reign.actorId);
                KinNode node;
                if (graph == null || !graph.TryGet(reign.actorId, out node)) continue;
                if (node.partner >= 0) ids.Add(node.partner);
                if (node.lastPartner >= 0) ids.Add(node.lastPartner);
            }

        var result = new List<TemplePersonFact>(ids.Count);
        if (graph == null) return result;
        foreach (long id in ids)
        {
            KinNode node;
            if (!graph.TryGet(id, out node)) continue;
            result.Add(new TemplePersonFact {
                actorId = node.id, actorName = node.name ?? string.Empty,
                partnerId = node.partner, lastPartnerId = node.lastPartner
            });
        }
        return result;
    }

    private static void AddYear(Dictionary<long, List<int>> years, long actor, int year)
    {
        List<int> dates;
        if (!years.TryGetValue(actor, out dates)) years[actor] = dates = new List<int>();
        dates.Add(year);
    }

    private static bool Won(WarRecord war, long kingdom)
    {
        WarParticipantRecord participant = war.ParticipantOf(kingdom);
        if (participant != null) return participant.settled && participant.outcome == LineageLedger.WAR_WON;
        if (!war.ended) return false;
        bool attacker = war.attackerIds != null && war.attackerIds.Contains(kingdom);
        bool defender = war.defenderIds != null && war.defenderIds.Contains(kingdom);
        if (attacker == defender) return false;
        return attacker ? war.winner == LineageLedger.WAR_WINNER_ATTACKERS : war.winner == LineageLedger.WAR_WINNER_DEFENDERS;
    }

    private static GeneralshipRecord CopyGeneralship(GeneralshipRecord g)
    {
        return new GeneralshipRecord
        {
            id = g.id, armyId = g.armyId, armyName = g.armyName, cityId = g.cityId,
            cityName = g.cityName, kingdomId = g.kingdomId, dynastyIndex = g.dynastyIndex,
            actorId = g.actorId, actorName = g.actorName, clanId = g.clanId, startYear = g.startYear,
            appointmentReignId = g.appointmentReignId,
            endYear = g.endYear, endKind = g.endKind, statsKnown = g.statsKnown, kills = g.kills,
            totalKills = g.totalKills, kingsSlain = g.kingsSlain, captainsSlain = g.captainsSlain,
            leadersSlain = g.leadersSlain, warIds = g.warIds == null ? new List<long>() : new List<long>(g.warIds),
            meritRuleVersion = g.meritRuleVersion, meritCollectionVersion = g.meritCollectionVersion,
            strictWarriorKills = g.strictWarriorKills,
            strictCaptainsSlain = g.strictCaptainsSlain
        };
    }
}
