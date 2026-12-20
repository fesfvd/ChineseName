using System;
using System.Collections.Generic;
using System.Text;
using Chinese_Name.constants;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>一次阅读所需的事实视图；不持久化，不收集或补写历史。纯构建入口显式传入当前年。</summary>
internal sealed class ChronicleVolumeSource
{
    internal long kingdomId;
    internal string name = string.Empty;
    internal KingdomLedger ledger;
    internal CountryRecord country;
    internal List<PolityView> polities = new List<PolityView>();
    internal List<ReignFact> reignFacts = new List<ReignFact>();
    internal List<ReignFact> imperialReigns = new List<ReignFact>();
    internal List<LordshipRecord> lordships = new List<LordshipRecord>();
    internal List<GeneralshipRecord> generalships = new List<GeneralshipRecord>();
    internal HashSet<long> activeGeneralshipIds = new HashSet<long>();
    internal List<ClanRecord> clans = new List<ClanRecord>();
    internal List<ClanChiefTerm> chiefs = new List<ClanChiefTerm>();
    // 仅包含适配入口已核对活人、城主对象与城市归国的现任证据。
    internal Dictionary<long, long> currentLords = new Dictionary<long, long>();
    internal Dictionary<long, IReadOnlyList<BiographyTraitObservation>> biographyTraits =
        new Dictionary<long, IReadOnlyList<BiographyTraitObservation>>();
    internal Func<long, IReadOnlyList<BiographyTraitObservation>> readBiographyTraits;
    internal Func<long, bool, OfficeRetirementRecord> readOfficeRetirement;
    internal Func<long, IReadOnlyList<BookRecord29>> readBooks;
    internal Func<long, IReadOnlyList<HonorEvent29>> readHonors;
    internal Func<long, IReadOnlyList<PeerageEvent29>> readPeerages;
    internal Func<long, HouseAdoptionRecord> readAdoptionOf;
    internal Func<long, HouseAdoptionRecord> readAdoptionBy;
    internal Dictionary<long, List<ReignFact>> biographyRulers;
    // 谱系只读视图：父、世次、卒年与子嗣都从这里取，缺节点整段不出（宪法 10.11.6）。
    internal KinGraph graph;
    internal List<ChronicleVolumeSource> predecessors = new List<ChronicleVolumeSource>();
    // 前承切片以原朝窗口解释职官事实，不能用续统现任证明故朝开放任期。
    internal PolityView stage;
    internal long templeKingdomId = -1L;
    internal int templeDynastyIndex;
}

internal sealed class ChronicleBiography
{
    internal long actorId;
    internal string name = string.Empty;
    internal int kingTerms;
    internal bool imperial;
    internal bool posthumouslyHonored;
    internal int governorYears;
    internal List<ChronicleVolumes.YearSpan> governorSpans = new List<ChronicleVolumes.YearSpan>();
    internal List<ChronicleVolumes.GovernorTerm> governorTerms = new List<ChronicleVolumes.GovernorTerm>();
    internal int biographyYear;
    internal List<ReignRecord> reigns = new List<ReignRecord>();
    internal List<LordshipRecord> lordships = new List<LordshipRecord>();
    internal List<GeneralshipRecord> generalships = new List<GeneralshipRecord>();
    internal HashSet<long> activeGeneralshipIds = new HashSet<long>();
    internal List<ClanChiefTerm> chiefs = new List<ClanChiefTerm>();
    internal Dictionary<ReignRecord, ChronicleVolumeSource> reignSources = new Dictionary<ReignRecord, ChronicleVolumeSource>();
}

/// <summary>实录与列传的只读消费层。只认冻结身份与原文，不调用游戏对象、采集或账本写入口。</summary>
internal static class ChronicleVolumes
{
    private const string BiographyNotice = "生平据实，言谈逸事间有演绎。";

    internal static string BuildAnnals(long pKingdomId, DynastyScope pScope, int pOnlyDynasty = 0)
    {
        return BuildAnnals(ReadSource(pKingdomId, false), pScope, Date.getCurrentYear(), pOnlyDynasty);
    }

    internal static string BuildBiographies(long pKingdomId, int pCasualtyFactor = 1)
    {
        return BuildBiographies(ReadSource(pKingdomId, true), Date.getCurrentYear(), pCasualtyFactor);
    }

    internal static ChronicleVolumeSource ReadSource(long pKingdomId, bool pBiographies, bool pContinue = true)
    {
        ChronicleVolumeSource source = new ChronicleVolumeSource {
            kingdomId = pKingdomId,
            readBiographyTraits = LineageLedger.ReadBiographyTraits,
            readBooks = LineageLedger.GetBooksByAuthor29,
            readHonors = LineageLedger.Honors29,
            readPeerages = CareerHistoryText29.ShowPeerages ? LineageLedger.Peerages29 : null,
            readAdoptionOf = LineageLedger.AdoptionOf,
            readAdoptionBy = LineageLedger.AdoptionBy,
            readOfficeRetirement = (actor, military) =>
                LineageLedger.TryGetOfficeRetirement(actor, military, out OfficeRetirementRecord record) ? record : null
        };
        KingdomLedger ledger;
        if (LineageLedger.TryGet(pKingdomId, out ledger)) source.ledger = ledger;
        CountryRecord country;
        if (LineageLedger.TryGetCountry(pKingdomId, out country)) source.country = country;
        source.name = ledger != null ? ledger.name : country == null ? string.Empty : country.Name();
        source.polities = LineageLedger.PolitiesOf(pKingdomId);
        if (pContinue)
            foreach (PolityView stage in RestorationContinuity.Predecessors(pKingdomId, DynastyScope.All))
            {
                ChronicleVolumeSource previous = ReadSource(stage.kingdomId, false, false);
                previous.ledger = RestorationContinuity.Slice(stage);
                previous.polities = new List<PolityView> { stage };
                previous.stage = stage;
                previous.templeKingdomId = pKingdomId;
                previous.templeDynastyIndex = RestorationContinuity.ViewDynasty(pKingdomId, stage.kingdomId, stage.index);
                source.predecessors.Add(previous);
            }
        if (!pBiographies) return source;
        source.reignFacts = LineageLedger.CopyReignFacts();
        source.imperialReigns = LineageLedger.CopyImperialReigns();
        source.lordships = LineageLedger.CopyLordships();
        source.generalships = LineageLedger.CopyGeneralships();
        source.activeGeneralshipIds = ReadActiveGeneralshipIds();
        source.currentLords = LineageLedger.CurrentLordsOf(pKingdomId);
        source.clans = new List<ClanRecord>(LineageLedger.Clans());
        source.chiefs = new List<ClanChiefTerm>(ClanChiefArchive.All());
        source.graph = LineageLedger.Graph;
        foreach (ChronicleVolumeSource previous in source.predecessors) ShareBiographyFacts(source, previous);
        return source;
    }

    internal static HashSet<long> ReadActiveGeneralshipIds()
    {
        HashSet<long> active = new HashSet<long>();
        if (World.world != null && World.world.armies != null)
            foreach (Army army in World.world.armies)
            {
                Actor captain = army == null ? null : army.getCaptain();
                if (captain == null || captain.data == null || !captain.isAlive()) continue;
                long activeId = LineageLedger.ActiveGeneralshipId(captain.data.id);
                if (activeId >= 0) active.Add(activeId);
            }
        return active;
    }

    internal static void ShareBiographyFacts(ChronicleVolumeSource source, ChronicleVolumeSource previous)
    {
        previous.reignFacts = source.reignFacts;
        previous.imperialReigns = source.imperialReigns;
        previous.lordships = source.lordships;
        previous.generalships = source.generalships;
        previous.activeGeneralshipIds = source.activeGeneralshipIds;
        previous.clans = source.clans;
        previous.chiefs = source.chiefs;
        previous.graph = source.graph;
        previous.currentLords = new Dictionary<long, long>();
    }

    internal static string BuildAnnals(ChronicleVolumeSource pSource, DynastyScope pScope, int pCurrentYear,
                                       int pOnlyDynasty = 0)
    {
        StringBuilder text = new StringBuilder();
        text.Append('《').Append(CountryName(pSource)).Append("》实录\n\n");
        List<PolityView> eligible = pSource != null && pScope == DynastyScope.Current && pOnlyDynasty <= 0
            ? RestorationContinuity.Predecessors(pSource.kingdomId, pScope) : null;
        if (pSource != null && pOnlyDynasty <= 0)
            foreach (ChronicleVolumeSource previous in pSource.predecessors)
            {
                PolityView stage = previous.polities[0];
                if (eligible != null && !eligible.Exists(p => p.kingdomId == stage.kingdomId && p.index == stage.index)) continue;
                text.Append("前承　").Append(RestorationContinuity.Label(stage)).Append('\n')
                    .Append(BuildAnnals(previous, DynastyScope.All,
                        stage.endedKnown && stage.endedYear > 0 ? stage.endedYear : pCurrentYear)).Append('\n');
            }
        if (pSource == null || pSource.ledger == null || pSource.ledger.records == null)
            return text.Append("尚无可考实录。\n").ToString();

        List<ReignRecord> all = pSource.ledger.records;
        List<ReignRecord> selected = new List<ReignRecord>();
        HashSet<ReignRecord> selectedSet = new HashSet<ReignRecord>();
        List<PolityView> polities = pSource.polities;
        List<DynastyEpoch> epochs = DynastyEpochs.Build(pSource.ledger, polities);
        DynastyEpoch current = pOnlyDynasty > 0
            ? epochs.Find(epoch => epoch.index == pOnlyDynasty)
            : epochs.Find(epoch => epoch.current);
        foreach (PolityView polity in polities)
            if (polity.restoration != null && (pScope == DynastyScope.All || (pOnlyDynasty > 0 ? polity.index == pOnlyDynasty : polity.current)))
                text.Append("　　").Append(polity.restoration.DatedText()).Append("\n\n");
        for (int i = 0; i < all.Count; i++)
        {
            ReignRecord record = all[i];
            if (record == null) continue;
            if (pScope == DynastyScope.Current && (current == null ||
                (polities.Count > 0 ? record.dynastyIndex != current.index : i < current.start || i >= current.end))) continue;
            selected.Add(record);
            selectedSet.Add(record);
        }
        if (selected.Count == 0) return text.Append("尚无可考实录。\n").ToString();

        int endYear = pSource.stage != null && pSource.stage.endedKnown && pSource.stage.endedYear > 0
            ? pSource.stage.endedYear
            : pSource.country != null && pSource.country.HasEnded() && pSource.country.EndedYear() > 0
                ? pSource.country.EndedYear() : pCurrentYear;
        // 终年推导只供无朝表的独立旧视图；真实已登记史料沿用本纪的外键与终年口径。
        bool legacy = polities.Count == 0;
        for (int i = 0; i < all.Count; i++)
        {
            ReignRecord record = all[i];
            if (record == null || !selectedSet.Contains(record)) continue;
            int ordinal = record.seq > 0 ? record.seq : i + 1;
            text.Append("第").Append(ChronicleEvents.CountText(ordinal)).Append("任　")
                .Append(PersonName(record.toName));
            if (polities.Count > 0 && (record.dynastyIndex < 1 || !polities.Exists(p => p.index == record.dynastyIndex)))
                text.Append("　朝属待考");
            text.Append('\n');
            text.Append("　　").Append(ChronicleExport.KingTitle(record, CountryName(pSource)));
            string temple = pSource.templeKingdomId > 0
                ? RestorationContinuity.Temple(pSource.templeKingdomId, pSource.templeDynastyIndex, record) : record.EffectiveTemple;
            if (!string.IsNullOrEmpty(temple)) text.Append("，庙号").Append(temple);
            text.Append("。\n");
            bool accession = record.events != null && record.events.Exists(e => e != null && e.kind == ReignEvent.ACCESSION);
            if (!accession)
            {
                text.Append("　　").Append(record.year > 0 ? ChronicleEvents.YearText(record.year) : "即位年失载")
                    .Append('，').Append(PersonName(record.toName)).Append(ChronicleExport.AccessionPhrase(record)).Append("。\n");
            }
            ChronicleExport.AppendEvents(text, false, record, ChronicleLayout.EndYear(all, i, endYear, legacy), pAnnals: true);
            string imperialHonor = ReignTitling.ImperialHonorText(record);
            if (imperialHonor.Length > 0) text.Append("　　").Append(imperialHonor).Append('\n');
            text.Append('\n');
        }
        text.Append("补编\n");
        List<ChronicleEntry> supplement = ChronicleLayout.SupplementEntries(selected, endYear, legacy, pAnnals: true);
        if (supplement.Count == 0) text.Append("　　尚无可考补编。\n");
        for (int i = 0; i < supplement.Count; i++)
        {
            ChronicleEntry entry = supplement[i];
            text.Append("　　");
            if (entry.dated) text.Append(ChronicleEvents.YearText(entry.year)).Append('，');
            text.Append(entry.text).Append('\n');
        }
        return text.ToString();
    }

    internal static List<ChronicleBiography> SelectBiographies(ChronicleVolumeSource pSource, int pCurrentYear,
                                                             bool pQualifyingOnly = true)
    {
        if (pSource == null) return new List<ChronicleBiography>();
        Dictionary<long, ChronicleBiography> people = new Dictionary<long, ChronicleBiography>();
        Dictionary<long, List<LordshipRecord>> cities = new Dictionary<long, List<LordshipRecord>>();
        Dictionary<long, List<YearSpan>> spans = new Dictionary<long, List<YearSpan>>();
        Dictionary<long, List<int>> localYears = new Dictionary<long, List<int>>();
        foreach (LordshipRecord fact in pSource.lordships)
        {
            if (fact == null || fact.actorId < 0 || fact.cityId < 0) continue;
            List<LordshipRecord> city;
            if (!cities.TryGetValue(fact.cityId, out city)) cities[fact.cityId] = city = new List<LordshipRecord>();
            city.Add(fact); // 落表顺序就是任职先后；缺年不能重排到旁边再越过。
            if (fact.kingdomId != pSource.kingdomId || !WithinStage(pSource, fact.year)) continue;
            Person(people, fact.actorId, fact.actorName).lordships.Add(fact);
            AddLocalYear(localYears, fact.actorId, fact.year);
        }
        foreach (List<LordshipRecord> city in cities.Values)
            for (int i = 0; i < city.Count; i++)
            {
                LordshipRecord fact = city[i];
                if (fact.kingdomId != pSource.kingdomId || fact.year <= 0) continue;
                int start = fact.year;
                int end = -1;
                LordshipRecord next = i + 1 < city.Count ? city[i + 1] : null;
                if (next != null) end = next.year;
                else
                {
                    long actor;
                    if (pSource.currentLords.TryGetValue(fact.cityId, out actor) && actor == fact.actorId
                        && pCurrentYear >= fact.year && pCurrentYear < int.MaxValue) end = pCurrentYear + 1;
                }
                int lastYear = end > start ? Math.Min(end - 1, pCurrentYear) : start;
                if (pSource.stage != null && pSource.stage.endedKnown && pSource.stage.endedYear > 0)
                    lastYear = Math.Min(lastYear, pSource.stage.endedYear);
                if (WithinStage(pSource, fact.year) && people.TryGetValue(fact.actorId, out ChronicleBiography local))
                    local.governorTerms.Add(new GovernorTerm { office = fact, lastYear = lastYear, next = next,
                        stage = pSource.stage });
                if (end <= fact.year) continue;
                if (pSource.stage != null)
                    start = Math.Max(start, pSource.stage.foundedYear > 0 ? pSource.stage.foundedYear : pSource.stage.firstSeenYear);
                if (pSource.stage != null && pSource.stage.endedKnown && pSource.stage.endedYear > 0)
                    end = Math.Min(end, pSource.stage.endedYear + 1);
                if (end <= start) continue;
                ChronicleBiography governor = Person(people, fact.actorId, fact.actorName);
                if (!governor.lordships.Contains(fact)) governor.lordships.Add(fact);
                AddLocalYear(localYears, fact.actorId, start);
                List<YearSpan> actorSpans;
                if (!spans.TryGetValue(fact.actorId, out actorSpans)) spans[fact.actorId] = actorSpans = new List<YearSpan>();
                actorSpans.Add(new YearSpan { start = start, end = end });
            }
        foreach (GeneralshipRecord fact in pSource.generalships)
        {
            if (fact == null || fact.actorId < 0 || fact.kingdomId != pSource.kingdomId ||
                !WithinStage(pSource, fact.startYear)) continue;
            ChronicleBiography officer = Person(people, fact.actorId, fact.actorName);
            if (!officer.generalships.Exists(item => item != null && item.id == fact.id))
                officer.generalships.Add(fact);
            if (pSource.activeGeneralshipIds.Contains(fact.id)) officer.activeGeneralshipIds.Add(fact.id);
            AddLocalYear(localYears, fact.actorId, fact.startYear);
        }
        Dictionary<long, int> kingTerms = new Dictionary<long, int>();
        HashSet<string> factKeys = new HashSet<string>();
        foreach (ReignFact fact in pSource.reignFacts)
        {
            if (fact == null || fact.actorId < 0) continue;
            string key = fact.reignId >= 0 ? "r" + fact.reignId : "k" + fact.kingdomId + "|" + fact.actorId + "|" + fact.year;
            if (!factKeys.Add(key)) continue;
            int count; kingTerms.TryGetValue(fact.actorId, out count); kingTerms[fact.actorId] = count + 1;
            if (fact.kingdomId == pSource.kingdomId && WithinStage(pSource, fact.year))
            {
                AddLocalYear(localYears, fact.actorId, fact.year);
                ReignRecord record = pSource.ledger == null || pSource.ledger.records == null
                    ? null : pSource.ledger.records.Find(item => item != null && item.toId == fact.actorId
                        && item.reignId == fact.reignId);
                if (record != null) Person(people, fact.actorId, record.toName).reigns.Add(record);
            }
        }
        HashSet<long> emperors = new HashSet<long>();
        if (pSource.ledger != null && pSource.ledger.records != null)
            foreach (ReignRecord record in pSource.ledger.records)
                if (record != null && record.toId >= 0)
                {
                    Person(people, record.toId, record.toName).reigns.Add(record);
                    // 任期自己标了皇帝也算：名录与帝号显示读同一处事实。
                    if (record.imperial) emperors.Add(record.toId);
                    if (record.imperialHonor != null) Person(people, record.toId, record.toName).posthumouslyHonored = true;
                }
        foreach (ReignFact fact in pSource.imperialReigns)
        {
            if (fact == null || fact.actorId < 0) continue;
            emperors.Add(fact.actorId);
            if (fact.kingdomId == pSource.kingdomId && WithinStage(pSource, fact.year)) Person(people, fact.actorId, NameFromReign(pSource, fact.actorId));
        }
        HashSet<long> roots = new HashSet<long>();
        foreach (ClanRecord clan in pSource.clans)
            if (clan != null && clan.foundedKnown && clan.foundedYear > 0 && clan.founderId >= 0 && clan.parentClanId < 0)
                roots.Add(clan.clanId);
        foreach (ClanChiefTerm term in pSource.chiefs)
        {
            if (term == null || term.chiefId < 0 || term.accession != "合法宗子" || !roots.Contains(term.clanId)
                || term.startYear <= 0 || !CountryDuring(localYears, term)) continue;
            Person(people, term.chiefId, term.chiefName).chiefs.Add(term);
        }
        List<ChronicleBiography> result = new List<ChronicleBiography>();
        foreach (ChronicleBiography person in people.Values)
        {
            kingTerms.TryGetValue(person.actorId, out person.kingTerms);
            person.imperial = emperors.Contains(person.actorId);
            List<YearSpan> actorSpans;
            if (spans.TryGetValue(person.actorId, out actorSpans)) person.governorSpans.AddRange(actorSpans);
            foreach (ReignRecord reign in person.reigns) person.reignSources[reign] = pSource;
            string royal = NameFromReign(pSource, person.actorId);
            if (!string.IsNullOrEmpty(royal)) person.name = royal;
            else if (string.IsNullOrEmpty(person.name)) person.name = ActorName(pSource, person.actorId);
            result.Add(person);
        }
        foreach (ChronicleVolumeSource previous in pSource.predecessors)
        {
            ShareBiographyFacts(pSource, previous);
            int end = previous.stage != null && previous.stage.endedKnown && previous.stage.endedYear > 0
                ? previous.stage.endedYear : pCurrentYear;
            foreach (ChronicleBiography earlier in SelectBiographies(previous, end, false))
            {
                ChronicleBiography person = result.Find(p => p.actorId == earlier.actorId);
                if (person == null) { result.Add(earlier); continue; }
                person.imperial |= earlier.imperial;
                person.posthumouslyHonored |= earlier.posthumouslyHonored;
                person.kingTerms = Math.Max(person.kingTerms, earlier.kingTerms);
                person.governorSpans.AddRange(earlier.governorSpans);
                person.governorTerms.AddRange(earlier.governorTerms);
                person.reigns.AddRange(earlier.reigns);
                person.lordships.AddRange(earlier.lordships);
                foreach (GeneralshipRecord generalship in earlier.generalships)
                    if (!person.generalships.Exists(item => item != null && item.id == generalship.id))
                        person.generalships.Add(generalship);
                foreach (long activeId in earlier.activeGeneralshipIds) person.activeGeneralshipIds.Add(activeId);
                foreach (ClanChiefTerm chief in earlier.chiefs)
                    if (!person.chiefs.Contains(chief)) person.chiefs.Add(chief);
                foreach (var pair in earlier.reignSources) person.reignSources[pair.Key] = pair.Value;
            }
        }
        foreach (ChronicleBiography person in result)
        {
            person.governorYears = person.governorSpans.Count > 0 ? UnionYears(person.governorSpans) : 0;
            person.biographyYear = pCurrentYear;
        }
        result.Sort(delegate(ChronicleBiography a, ChronicleBiography b)
        {
            int cmp = b.imperial.CompareTo(a.imperial);
            if (cmp == 0) cmp = (b.kingTerms >= 2).CompareTo(a.kingTerms >= 2);
            if (cmp == 0) cmp = b.governorYears.CompareTo(a.governorYears);
            return cmp != 0 ? cmp : a.actorId.CompareTo(b.actorId);
        });
        if (pQualifyingOnly) LimitBiographyRoster(result);
        return result;
    }

    private static void LimitBiographyRoster(List<ChronicleBiography> people)
    {
        people.RemoveAll(person => !person.imperial && !person.posthumouslyHonored && person.kingTerms < 2 &&
            person.governorYears < 20 && (person.generalships == null || person.generalships.Count == 0));
        if (people.Count > 100) people.RemoveRange(100, people.Count - 100);
    }

    private static bool WithinStage(ChronicleVolumeSource source, int year) => source.stage == null ||
        year > 0 && year >= (source.stage.foundedYear > 0 ? source.stage.foundedYear : source.stage.firstSeenYear) &&
        (!source.stage.endedKnown || source.stage.endedYear <= 0 || year <= source.stage.endedYear);

    /// <summary>名录：某国入传人物（宪法 10.11.5），供列传页先出人名录、点选再成篇。</summary>
    internal static List<ChronicleBiography> Biographies(long pKingdomId)
    {
        return SelectBiographies(ReadSource(pKingdomId, true), Date.getCurrentYear());
    }

    /// <summary>一人一传（宪法 10.11.7）：按全卷口径选素材，只成此篇。</summary>
    internal static string BuildBiography(long pKingdomId, long pActorId, int pCasualtyFactor = 1)
    {
        return BuildBiography(ReadSource(pKingdomId, true), pActorId, Date.getCurrentYear(), pCasualtyFactor);
    }

    internal static string BuildBiographyFacts(long pKingdomId, long pActorId, int pCasualtyFactor = 1)
    {
        return BuildBiography(ReadSource(pKingdomId, true), pActorId, Date.getCurrentYear(), pCasualtyFactor, false);
    }

    internal static string BuildBiography(ChronicleVolumeSource pSource, long pActorId, int pCurrentYear,
                                          int pCasualtyFactor = 1, bool pIncludeTradition = true)
    {
        if (pSource == null) return "尚无可考列传。";
        List<ChronicleBiography> people = SelectBiographies(pSource, pCurrentYear, false);
        ChronicleBiography person = people.Find(entry => entry.actorId == pActorId);
        if (person == null) return "尚无可考列传。";
        if (!pIncludeTradition) return BuildChapterFacts(pSource, person, pCasualtyFactor);
        LimitBiographyRoster(people);
        if (!people.Contains(person)) people = new List<ChronicleBiography> { person };
        return BuildChapter(pSource, person, pCasualtyFactor,
            AllocateBiographyScenes(pSource, people, pActorId)[pActorId], true);
    }

    /// <summary>名录一行的身份摘要：只列确实成立的身份，不写门第与推测。</summary>
    internal static string BiographySummary(ChronicleBiography pPerson)
    {
        if (pPerson == null) return string.Empty;
        List<string> parts = new List<string>();
        if (pPerson.imperial) parts.Add("曾称帝");
        if (pPerson.posthumouslyHonored) parts.Add("曾受追尊");
        if (pPerson.kingTerms >= 2) parts.Add("历" + ChronicleEvents.CountText(pPerson.kingTerms) + "任国王");
        if (pPerson.governorYears > 0) parts.Add("太守实职" + ChronicleEvents.CountText(pPerson.governorYears) + "年");
        if (pPerson.generalships != null && pPerson.generalships.Count > 0)
            parts.Add("都尉任职" + ChronicleEvents.CountText(pPerson.generalships.Count) + "任");
        if (pPerson.lordships != null && pPerson.lordships.Count > 0 && !string.IsNullOrEmpty(pPerson.lordships[0].cityName))
            parts.Add(pPerson.lordships[0].cityName + "太守");
        return string.Join("·", parts.ToArray());
    }

    /// <summary>导出整本列传：与页内单人成篇同一构建器，体例不许分叉（宪法 10.11.7）。</summary>
    internal static string BuildBiographies(ChronicleVolumeSource pSource, int pCurrentYear,
                                           int pCasualtyFactor = 1)
    {
        StringBuilder text = new StringBuilder();
        text.Append('《').Append(CountryName(pSource)).Append('》').Append(BiographyLocale("volume", "列传")).Append("\n\n");
        List<ChronicleBiography> people = SelectBiographies(pSource, pCurrentYear);
        if (people.Count == 0) return text.Append("尚无可考列传。\n").ToString();
        text.Append(BiographyLocale("notice", BiographyNotice)).Append("\n\n");
        foreach (var chapter in BuildBiographyChapters(pSource, people, pCasualtyFactor, false))
        {
            text.Append(chapter.text.TrimEnd('\n')).Append("\n\n");
        }
        return text.ToString().TrimEnd('\n') + "\n";
    }

    internal static IEnumerable<(ChronicleBiography person, string text)> BuildBiographyChapters(
        ChronicleVolumeSource source, List<ChronicleBiography> people, int casualtyFactor, bool standalone)
    {
        var scenes = AllocateBiographyScenes(source, people);
        foreach (ChronicleBiography person in people)
            yield return (person, BuildChapter(source, person, casualtyFactor, scenes[person.actorId], standalone));
    }

    private static string BuildChapter(ChronicleVolumeSource pSource, ChronicleBiography pPerson,
                                       int pCasualtyFactor, (DatedLine opening, DatedLine turning) scenes, bool standalone)
    {
        string facts = BuildChapterFacts(pSource, pPerson, pCasualtyFactor);
        if (standalone)
            facts = facts.Insert(BiographyTitle(pPerson.name).Length, BiographyLocale("notice", BiographyNotice) + "\n\n");
        string anecdote = FormatBiographyScenes(scenes);
        return facts + (anecdote.Length == 0 ? string.Empty : "\n" + BiographyLocale("anecdote", "演绎逸闻") + "\n" + anecdote);
    }

    internal static string BuildChapterFacts(ChronicleVolumeSource pSource, ChronicleBiography pPerson,
                                             int pCasualtyFactor = 1)
    {
        string name = PersonName(pPerson.name);
        List<ReignRecord> reigns = SortedReigns(pPerson.reigns);
        List<string> blocks = new List<string>();
        AddBlock(blocks, OriginLine(pSource, pPerson));
        AddBlock(blocks, AdoptionLines(pSource, pPerson.actorId));
        AddBlock(blocks, RuleLines(pPerson, name));
        AddBlock(blocks, ReignLines(pSource, pPerson, name, reigns, pCasualtyFactor > 0 ? pCasualtyFactor : 1));
        AddBlock(blocks, CareerLines29(pSource, pPerson.actorId));
        AddBlock(blocks, EndingLines(pSource, pPerson, name, reigns));
        AddBlock(blocks, AftermathLines(pSource, pPerson));

        StringBuilder text = new StringBuilder();
        text.Append(BiographyTitle(name));
        for (int i = 0; i < blocks.Count; i++)
        {
            if (i > 0) text.Append('\n');
            text.Append(blocks[i]);
        }
        return text.ToString();
    }

    private static string AdoptionLines(ChronicleVolumeSource source, long actorId)
    {
        var facts = new[] { source.readAdoptionOf?.Invoke(actorId), source.readAdoptionBy?.Invoke(actorId) };
        if (facts[0]?.year > facts[1]?.year) (facts[0], facts[1]) = (facts[1], facts[0]);
        var text = new StringBuilder();
        foreach (var fact in facts)
            if (fact != null && (WithinStage(source, fact.year) || source.predecessors.Exists(stage => WithinStage(stage, fact.year))))
                AppendSentence(text, CareerHistoryText29.Dated(fact.year, CareerHistoryText29.Adoption(fact, NameOf)));
        return text.ToString();

        string NameOf(long id) => source.graph != null && source.graph.TryGet(id, out var person) ? person.name : null;
    }

    private static string CareerLines29(ChronicleVolumeSource source, long actorId)
    {
        return string.Concat(CareerHistoryText29.CareerLines(actorId, source.readHonors?.Invoke(actorId),
            source.readPeerages?.Invoke(actorId), InScope, source.readBooks?.Invoke(actorId)));

        bool InScope(long kingdom, int year, int dynasty)
        {
            if (Matches(source)) return true;
            foreach (ChronicleVolumeSource previous in source.predecessors)
                if (Matches(previous)) return true;
            return false;

            bool Matches(ChronicleVolumeSource stage) => kingdom == stage.kingdomId &&
                (stage.stage == null || (dynasty > 0 ? dynasty == stage.stage.index : WithinStage(stage, year)));
        }
    }

    private static string BiographyTitle(string name) => PersonName(name) + BiographyLocale("title", "传") + "\n\n";

    private static string BiographyLocale(string key, string fallback)
    {
#if !LEDGER_SIM
        string locale = "cn_bio_text_" + key;
        if (LocalizedTextManager.stringExists(locale)) return LocalizedTextManager.getText(locale);
#endif
        return fallback;
    }

    internal sealed class GovernorTerm
    {
        internal LordshipRecord office;
        internal LordshipRecord next;
        internal PolityView stage;
        internal int lastYear;
    }

    private static Dictionary<long, (DatedLine opening, DatedLine turning)> AllocateBiographyScenes(
        ChronicleVolumeSource source, List<ChronicleBiography> people, long? requestedActor = null)
    {
        List<ChronicleBiography> ordered = new List<ChronicleBiography>(people);
        ordered.Sort((left, right) => left.actorId.CompareTo(right.actorId));
        HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
        var scenes = new Dictionary<long, (DatedLine opening, DatedLine turning)>();
        foreach (ChronicleBiography person in ordered)
        {
            var selected = SelectBiographyScenes(source, person, used);
            if (selected.opening != null) used.Add(selected.opening.key);
            if (selected.turning != null) used.Add(selected.turning.key);
            scenes.Add(person.actorId, selected);
            if (person.actorId == requestedActor) break;
        }
        return scenes;
    }

    private static (DatedLine opening, DatedLine turning) SelectBiographyScenes(
        ChronicleVolumeSource source, ChronicleBiography person, HashSet<string> used)
    {
        if (!source.biographyTraits.TryGetValue(person.actorId, out IReadOnlyList<BiographyTraitObservation> traits))
        {
            if (source.readBiographyTraits == null) return default;
            traits = source.readBiographyTraits(person.actorId);
            source.biographyTraits[person.actorId] = traits;
        }
        if (traits == null || traits.Count == 0) return default;

        int death = BiographyDeathYear(source, person, traits);
        int horizon = death > 0 ? Math.Min(death, person.biographyYear) : person.biographyYear;
        DatedLine opening = null;
        DatedLine turning = null;
        OfficeRetirementRecord retirement = person.governorTerms.Count == 0 || source.readOfficeRetirement == null
            ? null : source.readOfficeRetirement(person.actorId, false);
        foreach (GovernorTerm term in person.governorTerms)
        {
            LordshipRecord office = term.office;
            int start = office.year;
            if (start > horizon || start == death) continue;
            int entrance = BiographyTraitMaskAt(traits, start, start, "Office", "Lordship", office.cityId, office.kingdomId);
            DatedLine arrival = GovernorArrival(used, office, entrance);

            int departure = GovernorDeparture(term, retirement, person.biographyYear);
            int last = Math.Min(horizon, departure > start ? Math.Min(term.lastYear, departure - 1) : term.lastYear);
            if (death > 0) last = Math.Min(last, death - 1);
            if (last > start && (BiographyTraitsIn(traits, start, last) & (TraitMask.Mandate | TraitMask.Honest)) != 0)
            {
                foreach (int year in GovernorSuccessions(source, term, last))
                {
                    int mask = BiographyTraitMaskAt(traits, start, year);
                    if (TraitMask.Has(mask, TraitMask.Mandate))
                        OfferScene(ref turning, used, year, 0, "mandate_succession", "新王立，其人仍守旧郡。归自府，见群儿戏为朝会。一儿南面坐，见之遽起。其人敛手曰：「臣候陛下坐。」儿乃复坐。");
                    else if (TraitMask.Has(mask, TraitMask.Honest))
                        OfferScene(ref turning, used, year, 0, "honest_succession", "新王立，其人仍守旧郡。客问新政何如，答曰：「今日方闻诏。君且记此问，明年再来。」遂取纸记其日，交与客。");
                }
            }

            if (departure > start && departure <= horizon && departure != death)
            {
                int leaving = BiographyTraitMaskAt(traits, start, departure, "Departure", "Lordship", office.cityId, office.kingdomId);
                bool retired = retirement != null && retirement.year == departure && retirement.officeId == office.cityId &&
                    retirement.kingdomId == office.kingdomId;
                if (TraitMask.Has(leaving, TraitMask.Mandate))
                    OfferScene(ref turning, used, departure, 1, "mandate_departure", "去官后，故吏来谒，犹称使君。其人将席让与故吏，道：「今日在家，只叙旧。」");
                else if (arrival != null && retired && TraitMask.Has(leaving, TraitMask.Hegemon))
                {
                    if (arrival.key == "hegemon_arrival")
                        OfferScene(ref arrival.ending, used, departure, 1, "hegemon_retire", "致仕将行，老吏复来角力。是日，吏始胜。太守笑曰：「明日吾当来。」吏默然，出为之束装。");
                    else if (arrival.key == "hegemon_gate")
                        OfferScene(ref arrival.ending, used, departure, 1, "hegemon_gate_retire", "太守既去，吏送至门外，还推其门。一人推之不动，乃呼同伴。");
                }
                else if (arrival != null && arrival.key == "thrifty_arrival" && TraitMask.Has(leaving, TraitMask.Thrifty))
                    OfferScene(ref arrival.ending, used, departure, 1, "thrifty_departure", "及去，吏奉新绳至。其人引旧结再三，仍以旧绳束箧。");
            }
            if (EarlierScene(arrival, opening)) opening = arrival;
        }

        foreach (GeneralshipRecord term in person.generalships)
        {
            if (term.startYear <= 0 || term.startYear > horizon || term.startYear == death) continue;
            int entrance = BiographyTraitMaskAt(traits, term.startYear, term.startYear, "Office", "Generalship", term.id, term.kingdomId);
            if (TraitMask.Has(entrance, TraitMask.Hegemon))
                OfferScene(ref opening, used, term.startYear, 1, "hegemon_general", "初领军，见人合力移石，乃自执其一端。石既正，众释手；其人犹以足抵之，待众退尽，乃退。");
            if (term.endKind == GeneralshipEndKind.Disbanded && term.endYear > term.startYear &&
                term.endYear <= horizon && term.endYear != death && TraitMask.Has(
                    BiographyTraitMaskAt(traits, term.startYear, term.endYear, "Departure", "Generalship", term.id, term.kingdomId), TraitMask.Hegemon))
                OfferScene(ref turning, used, term.endYear, 2, "hegemon_disbanded", "军罢，旧卒来还弓。其人接之，试引如故，因挂弓壁上，逐一问诸卒归处。");
        }

        foreach (ReignRecord reign in person.reigns)
        {
            if (reign.year <= 0 || reign.year > horizon || reign.year == death ||
                reign.accessionKind == AccessionKinds.Provisional || reign.IsRebelLeader) continue;
            long kingdom = person.reignSources.TryGetValue(reign, out ChronicleVolumeSource origin) ? origin.kingdomId : source.kingdomId;
            int entrance = BiographyTraitMaskAt(traits, reign.year, reign.year, "Office", "Reign", reign.reignId, kingdom);
            if (TraitMask.Has(entrance, TraitMask.Mandate))
                OfferScene(ref opening, used, reign.year, 2, "mandate_accession", "践位之初，旧侍进简，仍循故称，言已自惊。王取简读毕，乃道：「所奏之事，且仍照旧说来。」");
            else if (TraitMask.Has(entrance, TraitMask.SunFace))
                OfferScene(ref opening, used, reign.year, 2, "sunface_accession", "初临朝，执笔者失其次。罢朝后，问所误何字，答曰：「方才举首，竟忘笔在手。」");
        }

        if (opening != null && EarlierScene(opening.ending, turning)) turning = opening.ending;
        if (opening != null && turning != null && turning.year == opening.year) turning = null;
        return (opening, turning);
    }

    private static string FormatBiographyScenes((DatedLine opening, DatedLine turning) scenes)
    {
        var (opening, turning) = scenes;
        if (opening == null) return SceneText(turning);
        if (turning == null) return SceneText(opening);
        return turning.year > opening.year ? SceneText(opening) + "\n" + SceneText(turning)
            : SceneText(turning) + "\n" + SceneText(opening);
    }

    private static int BiographyDeathYear(ChronicleVolumeSource source, ChronicleBiography person,
                                          IReadOnlyList<BiographyTraitObservation> traits)
    {
        int year = int.MaxValue;
        if (source.graph != null && source.graph.TryGet(person.actorId, out KinNode self) && self.deathYear > 0)
            year = self.deathYear;
        foreach (ReignRecord reign in person.reigns)
            if (reign.deathYear > 0) year = Math.Min(year, reign.deathYear);
        foreach (GeneralshipRecord term in person.generalships)
            if (term.endYear > 0 && (term.endKind == GeneralshipEndKind.DiedInBattle ||
                term.endKind == GeneralshipEndKind.DiedOther)) year = Math.Min(year, term.endYear);
        foreach (BiographyTraitObservation trait in traits)
            if (trait.source == "Death" && trait.year > 0) year = Math.Min(year, trait.year);
        return year == int.MaxValue ? -1 : year;
    }

    private static int BiographyTraitMaskAt(IReadOnlyList<BiographyTraitObservation> traits, int start, int year,
                                            string anchor = null, string officeKind = null, long officeId = -1L,
                                            long kingdomId = -1L)
    {
        int prior = 0;
        int atYear = 0;
        int disagreement = 0;
        bool anchored = false;
        bool observed = false;
        foreach (BiographyTraitObservation trait in traits)
        {
            if (trait.year < start) continue;
            if (trait.year > year) break;
            bool historical = trait.source == "Office" || trait.source == "Change";
            if (trait.year < year)
            {
                if (historical) prior = trait.mask;
                continue;
            }
            bool boundary = trait.source == anchor && (string.IsNullOrEmpty(trait.officeKind) ||
                trait.officeKind == officeKind && trait.officeId == officeId && trait.kingdomId == kingdomId);
            if (!boundary && (!historical || anchor != null && trait.source == "Office")) continue;
            if (boundary) anchored = true;
            if (observed) disagreement |= atYear ^ trait.mask;
            if (trait.source == "Change") disagreement |= trait.changedMask;
            atYear = trait.mask;
            observed = true;
        }
        if (anchor == "Office" && !anchored) return 0;
        if (!observed) return prior;
        if (!anchored) atYear &= prior;
        return atYear & ~disagreement;
    }

    private static int BiographyTraitsIn(IReadOnlyList<BiographyTraitObservation> traits, int start, int end)
    {
        int mask = 0;
        foreach (BiographyTraitObservation trait in traits)
        {
            if (trait.year > end) break;
            if (trait.year >= start && (trait.source == "Office" || trait.source == "Change")) mask |= trait.mask;
        }
        return mask;
    }

    private static int GovernorDeparture(GovernorTerm term, OfficeRetirementRecord retirement, int year)
    {
        LordshipRecord office = term.office;
        int departure = retirement != null && retirement.kingdomId == office.kingdomId &&
            retirement.officeId == office.cityId && retirement.year > office.year &&
            (term.next == null || retirement.year <= term.next.year) ? retirement.year : -1;
        if (departure < 0 && term.next != null && term.next.kingdomId == office.kingdomId &&
            term.next.actorId != office.actorId) departure = term.next.year;
        if (departure > year || term.stage != null && term.stage.endedKnown &&
            term.stage.endedYear > 0 && departure > term.stage.endedYear) return -1;
        return departure;
    }

    private static IEnumerable<int> GovernorSuccessions(ChronicleVolumeSource source, GovernorTerm term, int lastYear)
    {
        if (source.biographyRulers == null)
        {
            source.biographyRulers = new Dictionary<long, List<ReignFact>>();
            foreach (ReignFact reign in source.reignFacts)
            {
                if (reign == null || reign.provisional || reign.actorId < 0 || reign.year <= 0) continue;
                if (!source.biographyRulers.TryGetValue(reign.kingdomId, out List<ReignFact> entries))
                    source.biographyRulers[reign.kingdomId] = entries = new List<ReignFact>();
                entries.Add(reign);
            }
            foreach (List<ReignFact> entries in source.biographyRulers.Values)
                entries.Sort((left, right) => left.year.CompareTo(right.year));
        }
        LordshipRecord office = term.office;
        if (!source.biographyRulers.TryGetValue(office.kingdomId, out List<ReignFact> rulers)) yield break;
        long previous = office.appointmentRulerId ?? -1L;
        for (int index = 0; index < rulers.Count;)
        {
            ReignFact ruler = rulers[index++];
            if (ruler.year > lastYear) yield break;
            long actor = ruler.actorId;
            while (index < rulers.Count && rulers[index].year == ruler.year)
                if (rulers[index++].actorId != ruler.actorId) actor = -1L;
            if (ruler.year > office.year && previous >= 0 && actor >= 0 && actor != previous &&
                previous != office.actorId && actor != office.actorId) yield return ruler.year;
            previous = ruler.year <= office.year && office.appointmentRulerId.HasValue
                ? office.appointmentRulerId.Value : actor;
        }
    }

    private static DatedLine GovernorArrival(HashSet<string> used, LordshipRecord office, int traits)
    {
        DatedLine arrival = null;
        if (TraitMask.Has(traits, TraitMask.SunFace))
        {
            int variant = ChronicleText.StableSeed(office.kingdomId, office.actorId, office.year, "biography-arrival-v1") & 1;
            OfferScene(ref arrival, used, office.year, variant, "sunface_mirror", "初入郡，行过市。市人争出观之。独卖镜翁不出，徐转其镜，照见之。");
            OfferScene(ref arrival, used, office.year, 1 - variant, "sunface_guest", "初至郡，杂坐堂下。谒者未及通名，来客已收袖趋前。及问何以知之，客只指其座。");
        }
        if (arrival != null) { arrival.order = 0; return arrival; }
        if (TraitMask.Has(traits, TraitMask.Hegemon))
        {
            if (TraitMask.Has(traits, TraitMask.Thrifty))
                OfferScene(ref arrival, used, office.year, 0, "hegemon_thrifty", "初到郡，旧案一足不平，吏欲换之。其人独举案一角，折纸垫足，俟墨面平，乃放手。");
            OfferScene(ref arrival, used, office.year, 0, "hegemon_arrival", "初到郡，府有老吏，喜与之角力。吏每负，束袖而去，辄曰：「明日又当来。」");
            OfferScene(ref arrival, used, office.year, 0, "hegemon_gate", "郡门久涩，吏常二人启之。新守至，独推而入。吏循例来助，守已在门内展牍。");
        }
        if (arrival == null && TraitMask.Has(traits, TraitMask.Thrifty))
            OfferScene(ref arrival, used, office.year, 0, "thrifty_arrival", "初到郡，箧绳适断。吏欲取新绳，其人已将断处接作一结，提箧入门。");
        return arrival;
    }

    private static bool EarlierScene(DatedLine candidate, DatedLine chosen) => candidate != null &&
        (chosen == null || candidate.year < chosen.year || candidate.year == chosen.year && candidate.order < chosen.order);

    private static void OfferScene(ref DatedLine chosen, HashSet<string> used, int year, int order, string key, string text)
    {
        if (used.Contains(key) || chosen != null && (chosen.year < year || chosen.year == year && chosen.order <= order)) return;
        chosen = new DatedLine { year = year, order = order, key = key, text = text };
    }

    private static string SceneText(DatedLine scene) => scene == null ? string.Empty
        : ChronicleEvents.YearText(scene.year) + "，" + BiographyLocale(scene.key, scene.text);

    private static void AddBlock(List<string> pBlocks, string pBlock)
    {
        if (!string.IsNullOrEmpty(pBlock)) pBlocks.Add(pBlock);
    }

    /// <summary>起家：姓名、族属、父、世次，只写有据项。</summary>
    private static string OriginLine(ChronicleVolumeSource pSource, ChronicleBiography pPerson)
    {
        string clan = ClanOf(pSource, pPerson);
        string father = string.Empty;
        int generation = 0;
        KinNode self;
        if (pSource.graph != null && pSource.graph.TryGet(pPerson.actorId, out self))
        {
            generation = self.generation;
            KinNode parent;
            if (self.father > 0 && pSource.graph.TryGet(self.father, out parent) && !string.IsNullOrEmpty(parent.name))
                father = parent.name.Trim();
        }
        if (clan.Length == 0 && father.Length == 0 && generation <= 0) return string.Empty;

        StringBuilder line = new StringBuilder(PersonName(pPerson.name));
        if (clan.Length > 0) line.Append('，').Append(clan).Append("人");
        if (father.Length > 0) line.Append('，').Append(father).Append("之子");
        if (generation > 0) line.Append("，第").Append(ChronicleEvents.CountText(generation)).Append("世");
        line.Append('。');

        StringBuilder text = new StringBuilder();
        AppendSentence(text, line.ToString());
        return text.ToString();
    }

    /// <summary>族属：只取账本里该人物确实挂过的氏族名，取不到就空着。</summary>
    private static string ClanOf(ChronicleVolumeSource pSource, ChronicleBiography pPerson)
    {
        string name = string.Empty;
        List<ReignRecord> reigns = SortedReigns(pPerson.reigns);
        for (int i = 0; i < reigns.Count && name.Length == 0; i++) name = reigns[i].clanName;
        if (name.Length == 0 && pPerson.chiefs != null)
            for (int i = 0; i < pPerson.chiefs.Count && name.Length == 0; i++)
                if (pPerson.chiefs[i] != null) name = pPerson.chiefs[i].clanName;
        if (name.Length == 0 && pSource.clans != null)
        {
            for (int i = 0; i < pSource.clans.Count && name.Length == 0; i++)
                if (pSource.clans[i] != null && pSource.clans[i].founderId == pPerson.actorId)
                    name = pSource.clans[i].Name();
        }
        return name == null ? string.Empty : name.Trim();
    }

    /// <summary>治绩：太守、都尉任职与合法宗子任期，一件一句，段内按年升序。</summary>
    private static string RuleLines(ChronicleBiography pPerson, string pName)
    {
        List<DatedLine> items = new List<DatedLine>();
        if (pPerson.lordships != null)
        {
            List<LordshipRecord> lordships = new List<LordshipRecord>(pPerson.lordships);
            lordships.RemoveAll(fact => fact == null);
            lordships.Sort(CompareLordship);
            for (int i = 0; i < lordships.Count; i++)
            {
                string city = string.IsNullOrEmpty(lordships[i].cityName) ? "失载之城" : lordships[i].cityName;
                items.Add(new DatedLine { year = lordships[i].year, order = items.Count, text = pName + "为" + city + "太守" });
            }
        }
        if (pPerson.chiefs != null)
        {
            List<ClanChiefTerm> chiefs = new List<ClanChiefTerm>(pPerson.chiefs);
            chiefs.RemoveAll(term => term == null);
            chiefs.Sort((a, b) => a.startYear.CompareTo(b.startYear));
            for (int i = 0; i < chiefs.Count; i++)
            {
                string clan = string.IsNullOrEmpty(chiefs[i].clanName) ? "族名失载之" : chiefs[i].clanName;
                items.Add(new DatedLine { year = chiefs[i].startYear, order = items.Count, text = pName + "为" + clan + "大宗子" });
            }
        }
        if (pPerson.generalships != null)
        {
            List<GeneralshipRecord> generalships = new List<GeneralshipRecord>(pPerson.generalships);
            generalships.RemoveAll(term => term == null);
            generalships.Sort((a, b) => a.startYear.CompareTo(b.startYear));
            for (int i = 0; i < generalships.Count; i++)
            {
                GeneralshipRecord term = generalships[i];
                string army = string.IsNullOrEmpty(term.armyName) ? "军名失载之" : term.armyName;
                string line = pName + "为" + army + "都尉";
                if (term.endYear > 0 && (term.startYear <= 0 || term.endYear >= term.startYear))
                    line += "，至" + ChronicleEvents.YearText(term.endYear) + GeneralshipEndText(term.endKind);
                else if (term.endYear < 0 && pPerson.activeGeneralshipIds.Contains(term.id))
                    line += "，仍在任";
                else if (term.endYear < 0) line += "，任期终年失载";
                line += "，" + GeneralshipMeritText(term);
                items.Add(new DatedLine { year = term.startYear, order = items.Count, text = line });
            }
        }
        items.Sort((a, b) => a.year != b.year ? a.year.CompareTo(b.year) : a.order.CompareTo(b.order));

        StringBuilder text = new StringBuilder();
        for (int i = 0; i < items.Count; i++) AppendYearSentence(text, items[i].year, "受任年失载，", items[i].text);
        if (pPerson.governorYears > 0)
            AppendSentence(text, "本国太守实职可考凡" + ChronicleEvents.CountText(pPerson.governorYears) + "年。");
        return text.ToString();
    }

    private static string GeneralshipEndText(string pEndKind)
    {
        switch (pEndKind)
        {
            case GeneralshipEndKind.DiedInBattle: return "，战殁";
            case GeneralshipEndKind.DiedOther: return "，卒";
            case GeneralshipEndKind.Disbanded: return "，军团裁撤";
            case GeneralshipEndKind.Left: return "，离任";
            default: return "，任终";
        }
    }

    private static string GeneralshipMeritText(GeneralshipRecord pTerm)
    {
        bool known = pTerm != null && pTerm.statsKnown;
        if (!known) return "本人战绩失载";
        bool strict = pTerm.meritRuleVersion >= MeritHallRules.RuleVersion
            && pTerm.meritCollectionVersion >= MeritCoverageCore.CollectionVersion;
        int kills = strict ? pTerm.strictWarriorKills : pTerm.kills;
        int captains = strict ? pTerm.strictCaptainsSlain : pTerm.captainsSlain;
        List<string> parts = new List<string>();
        if (kills > 0) parts.Add("斩敌" + ChronicleEvents.CountText(kills));
        if (captains > 0) parts.Add("斩将" + ChronicleEvents.CountText(captains));
        if (pTerm.kingsSlain > 0) parts.Add("斩王" + ChronicleEvents.CountText(pTerm.kingsSlain));
        if (pTerm.leadersSlain > 0) parts.Add("斩城主" + ChronicleEvents.CountText(pTerm.leadersSlain));
        return parts.Count > 0 ? string.Join("，", parts.ToArray()) : "本任未录斩获";
    }

    /// <summary>君纪：每任即位来路、在位年数，及任内城疆民兵与战损；数据行句式与本纪「疆域」行相异。</summary>
    private static string ReignLines(ChronicleVolumeSource pSource, ChronicleBiography pPerson, string pName,
                                     List<ReignRecord> pReigns, int pCasualtyFactor)
    {
        StringBuilder text = new StringBuilder();
        if (pPerson.imperial) AppendSentence(text, "曾称帝。");
        int missing = pPerson.kingTerms - pReigns.Count;
        if (missing > 0)
            AppendSentence(text, "历国王" + ChronicleEvents.CountText(pPerson.kingTerms) + "任，其"
                + ChronicleEvents.CountText(missing) + "任正文失载。");
        for (int i = 0; i < pReigns.Count; i++)
        {
            ReignRecord reign = pReigns[i];
            ChronicleVolumeSource origin = pPerson.reignSources.TryGetValue(reign, out ChronicleVolumeSource original)
                ? original : pSource;
            if (origin.stage != null) AppendSentence(text, "前承" + RestorationContinuity.Label(origin.stage) + "。");
            int endYear = reign.reignEndYear > 0 ? reign.reignEndYear : (reign.deathYear > 0 ? reign.deathYear : -1);
            int duration = reign.year > 0 && endYear >= reign.year ? endYear - reign.year + 1 : -1;
            string span = (endYear > 0 ? "至" + ChronicleEvents.YearText(endYear) : "终年失载")
                + (duration > 0 ? (string.IsNullOrEmpty(reign.restorationRole) ? "，在位" : "，本任历")
                    + ChronicleEvents.CountText(duration) + "年" : string.Empty);
            string head = pName + ChronicleExport.AccessionPhrase(reign) + "；" + span + "。";
            if (reign.year > 0) AppendYearSentence(text, reign.year, string.Empty, head.Substring(0, head.Length - 1));
            else AppendSentence(text, "即位年失载，" + head);
            string imperialHonor = ReignTitling.ImperialHonorText(reign);
            if (imperialHonor.Length > 0) AppendSentence(text, imperialHonor);

            List<string> trends = new List<string>();
            string cities = ReignStatsText.Trend("城", "座", reign.reignCities, reign.endCities);
            string land = ReignStatsText.Trend("疆", "里", reign.reignLand, reign.endLand);
            string population = ReignStatsText.Trend("民", "口", reign.reignPopulation, reign.endPopulation);
            string troops = ReignStatsText.Trend("兵", "人", reign.reignTroops, reign.endTroops);
            if (cities.Length > 0) trends.Add(cities);
            if (land.Length > 0) trends.Add(land);
            if (population.Length > 0) trends.Add(population);
            if (troops.Length > 0) trends.Add(troops);
            if (trends.Count > 0) AppendSentence(text, string.Join("，", trends.ToArray()) + "。");

            int wars = reign.warWon + reign.warLost + reign.warPeace;
            if (wars > 0)
            {
                string war = "凡战" + ChronicleEvents.CountText(wars);
                if (reign.warWon > 0) war += "，胜" + ChronicleEvents.CountText(reign.warWon);
                if (reign.warLost > 0) war += "，败" + ChronicleEvents.CountText(reign.warLost);
                if (reign.warPeace > 0) war += "，和" + ChronicleEvents.CountText(reign.warPeace);
                AppendSentence(text, war + "。");
                if (reign.deadOurs > 0 || reign.deadTheirs > 0)
                {
                    string loss = "我折" + CasualtyText(reign.deadOurs, pCasualtyFactor)
                        + "，彼折" + CasualtyText(reign.deadTheirs, pCasualtyFactor) + "。";
                    AppendSentence(text, loss);
                }
            }
            if (i == 0)
            {
                string together = TogetherLine(origin, pPerson, reign);
                if (together.Length > 0) AppendSentence(text, "是岁，" + together + "。");
            }
        }
        return text.ToString();
    }

    private static string CasualtyText(int pValue, int pFactor)
    {
        if (pValue <= 0) return "失载";
        return pFactor == 1 ? ChronicleEvents.CountText(pValue) : ((long)pValue * pFactor).ToString();
    }

    /// <summary>
    /// 同时并置（宪法 10.11.6）：只并置同年同国他人已冻结之事，一条任期至多一句，
    /// 即位先于太守；不跨年、不跨国，也不由并置推因果。
    /// </summary>
    private static string TogetherLine(ChronicleVolumeSource pSource, ChronicleBiography pPerson, ReignRecord pReign)
    {
        if (pReign.year <= 0) return string.Empty;
        if (pSource.reignFacts != null)
        {
            for (int i = 0; i < pSource.reignFacts.Count; i++)
            {
                ReignFact fact = pSource.reignFacts[i];
                if (fact == null || fact.year != pReign.year || fact.actorId == pPerson.actorId) continue;
                if (fact.kingdomId >= 0 && fact.kingdomId != pSource.kingdomId) continue;
                string other = ActorName(pSource, fact.actorId);
                if (other.Length > 0) return other + "即位";
            }
        }
        if (pSource.lordships != null)
        {
            LordshipRecord first = null;
            for (int i = 0; i < pSource.lordships.Count; i++)
            {
                LordshipRecord fact = pSource.lordships[i];
                if (fact == null || fact.year != pReign.year || fact.actorId == pPerson.actorId) continue;
                if (fact.kingdomId >= 0 && fact.kingdomId != pSource.kingdomId) continue;
                if (first == null || fact.cityId < first.cityId) first = fact;
            }
            if (first != null)
            {
                string city = string.IsNullOrEmpty(first.cityName) ? "失载之城" : first.cityName;
                string other = ActorName(pSource, first.actorId);
                if (other.Length > 0) return other + "为" + city + "太守";
            }
        }
        return string.Empty;
    }

    /// <summary>终局：去位或身死、死地与享年、谥号庙号；谥号只书其字，不载谥法判据。</summary>
    private static string EndingLines(ChronicleVolumeSource pSource, ChronicleBiography pPerson, string pName,
                                      List<ReignRecord> pReigns)
    {
        StringBuilder text = new StringBuilder();
        if (pReigns.Count > 0)
        {
            ReignRecord last = pReigns[pReigns.Count - 1];
            if (last.deathYear > 0 || !string.IsNullOrEmpty(last.deathNarrative))
            {
                string narrative = last.deathNarrative == null ? string.Empty : last.deathNarrative.Trim();
                if (narrative.Length == 0)
                {
                    DeathFact fact = new DeathFact
                    {
                        cause = last.deathCause == null ? string.Empty : last.deathCause,
                        foe = last.deathFoe
                    };
                    int seed = ChronicleText.StableSeed(pSource.kingdomId, pPerson.actorId, last.deathYear, "death");
                    narrative = ChronicleText.DeathSentence(string.Empty, pName, fact, last.deathCity, last.deathAge, seed);
                }
                if (narrative.Length > 0 && narrative[narrative.Length - 1] != '。') narrative += "。";
                AppendSentence(text, last.deathYear > 0
                    ? ChronicleEvents.YearText(last.deathYear) + "，" + narrative
                    : narrative);
            }
            else if (last.reignEndYear > 0 && last.endKind != ReignEndKind.Unknown && last.endKind != ReignEndKind.Death)
            {
                if (last.endKind == ReignEndKind.CountryEnded)
                    AppendSentence(text, ChronicleEvents.YearText(last.reignEndYear) + "，" + pName + "国终。");
                else
                    AppendSentence(text, ChronicleEvents.YearText(last.reignEndYear) + "，"
                        + ChronicleText.AbdicationSentence(pName,
                            ChronicleText.AbdicationSeed(pPerson.actorId, last.reignEndYear, "end")));
            }
            else if (last.reignEndYear > 0)
                AppendSentence(text, ChronicleEvents.YearText(last.reignEndYear) + "，" + pName + "卒。");
            AppendSentence(text, ChronicleText.PosthumousEnding(last.posthumous, last.revisedPosthumous,
                last.EffectivePosthumous, last.HasPosthumousDecree));
            ChronicleVolumeSource origin = pPerson.reignSources.TryGetValue(last, out ChronicleVolumeSource recorded)
                ? recorded : pSource;
            string temple = RestorationContinuity.Temple(pSource.kingdomId,
                RestorationContinuity.ViewDynasty(pSource.kingdomId, origin.kingdomId, last.dynastyIndex), last);
            if (!string.IsNullOrEmpty(temple)) AppendSentence(text, "庙号" + temple.Trim() + "。");
        }
        else
        {
            KinNode self;
            if (pSource.graph != null && pSource.graph.TryGet(pPerson.actorId, out self) && self.deathYear > 0)
                AppendSentence(text, ChronicleEvents.YearText(self.deathYear) + "，" + pName + "卒。");
        }
        return text.ToString();
    }

    /// <summary>后事：有名字的子嗣与同城后任太守，均须账本明载。</summary>
    private static string AftermathLines(ChronicleVolumeSource pSource, ChronicleBiography pPerson)
    {
        StringBuilder text = new StringBuilder();
        AppendSentence(text, ChildrenLine(pSource, pPerson));
        AppendSentence(text, SuccessorLine(pSource, pPerson));
        return text.ToString();
    }

    private static string ChildrenLine(ChronicleVolumeSource pSource, ChronicleBiography pPerson)
    {
        if (pSource.graph == null) return string.Empty;
        List<long> ids;
        if (!pSource.graph.TryGetChildIds(pPerson.actorId, out ids) || ids.Count == 0) return string.Empty;
        List<string> sons = new List<string>();
        List<string> daughters = new List<string>();
        for (int i = 0; i < ids.Count; i++)
        {
            KinNode child;
            if (!pSource.graph.TryGet(ids[i], out child) || string.IsNullOrEmpty(child.name)) continue;
            if (child.female) daughters.Add(child.name.Trim());
            else sons.Add(child.name.Trim());
        }
        sons.Sort(StringComparer.Ordinal);
        daughters.Sort(StringComparer.Ordinal);
        List<string> parts = new List<string>();
        if (sons.Count > 0) parts.Add("子" + NameList(sons));
        if (daughters.Count > 0) parts.Add("女" + NameList(daughters));
        return parts.Count == 0 ? string.Empty : string.Join("，", parts.ToArray()) + "。";
    }

    private static string NameList(List<string> pNames)
    {
        if (pNames.Count <= 5) return string.Join("、", pNames.ToArray());
        return string.Join("、", pNames.GetRange(0, 5).ToArray()) + "等" + ChronicleEvents.CountText(pNames.Count) + "人";
    }

    private static string SuccessorLine(ChronicleVolumeSource pSource, ChronicleBiography pPerson)
    {
        if (pSource.lordships == null || pPerson.lordships == null) return string.Empty;
        List<LordshipRecord> own = new List<LordshipRecord>(pPerson.lordships);
        own.RemoveAll(fact => fact == null);
        own.Sort(CompareLordship);
        for (int i = 0; i < own.Count; i++)
        {
            LordshipRecord mine = own[i];
            if (mine.cityId < 0) continue;
            LordshipRecord next = null;
            for (int j = 0; j < pSource.lordships.Count; j++)
            {
                LordshipRecord other = pSource.lordships[j];
                if (other == null || other.actorId == pPerson.actorId) continue;
                if (other.cityId != mine.cityId || other.year <= mine.year || other.year <= 0) continue;
                if (next == null || other.year < next.year) next = other;
            }
            if (next == null) continue;
            string city = string.IsNullOrEmpty(next.cityName) ? "失载之城" : next.cityName;
            string heir = PersonName(ActorName(pSource, next.actorId));
            return "其后" + city + "太守为" + heir + "。";
        }
        return string.Empty;
    }

    private static List<ReignRecord> SortedReigns(List<ReignRecord> pReigns)
    {
        List<ReignRecord> reigns = new List<ReignRecord>();
        HashSet<long> seen = new HashSet<long>();
        if (pReigns != null)
            for (int i = 0; i < pReigns.Count; i++)
            {
                ReignRecord record = pReigns[i];
                if (record == null) continue;
                // 同一任既可能由即位事实匹配进档，也可能在正文遍历时再进一次，按 reignId 去重。
                if (record.reignId >= 0 && !seen.Add(record.reignId)) continue;
                reigns.Add(record);
            }
        reigns.Sort((a, b) =>
        {
            int cmp = a.year.CompareTo(b.year);
            if (cmp == 0) cmp = a.seq.CompareTo(b.seq);
            return cmp != 0 ? cmp : a.reignId.CompareTo(b.reignId);
        });
        return reigns;
    }

    private static int CompareLordship(LordshipRecord a, LordshipRecord b)
    {
        int cmp = a.year.CompareTo(b.year);
        if (cmp == 0) cmp = a.cityId.CompareTo(b.cityId);
        if (cmp == 0) cmp = string.CompareOrdinal(a.cityName, b.cityName);
        return cmp;
    }

    private static void AppendSentence(StringBuilder pText, string pSentence)
    {
        if (string.IsNullOrEmpty(pSentence)) return;
        pText.Append("　　").Append(pSentence).Append('\n');
    }

    private static void AppendYearSentence(StringBuilder pText, int pYear, string pUnknownYear, string pBody)
    {
        pText.Append("　　");
        if (pYear > 0) pText.Append(ChronicleEvents.YearText(pYear)).Append('，');
        else pText.Append(pUnknownYear);
        pText.Append(pBody).Append("。\n");
    }

    private sealed class DatedLine { internal int year; internal int order; internal string text; internal string key; internal DatedLine ending; }

    internal sealed class YearSpan { internal int start; internal int end; }

    private static int UnionYears(List<YearSpan> pSpans)
    {
        pSpans.Sort((a, b) => a.start != b.start ? a.start.CompareTo(b.start) : a.end.CompareTo(b.end));
        int start = pSpans[0].start, end = pSpans[0].end;
        long total = 0;
        for (int i = 1; i < pSpans.Count; i++)
        {
            if (pSpans[i].start <= end) end = Math.Max(end, pSpans[i].end);
            else { total += (long)end - start; start = pSpans[i].start; end = pSpans[i].end; }
        }
        total += (long)end - start;
        return (int)Math.Min(int.MaxValue, total);
    }

    private static ChronicleBiography Person(Dictionary<long, ChronicleBiography> pPeople, long pId, string pName)
    {
        ChronicleBiography person;
        if (!pPeople.TryGetValue(pId, out person)) pPeople[pId] = person = new ChronicleBiography { actorId = pId };
        if (string.IsNullOrEmpty(person.name) && !string.IsNullOrEmpty(pName)) person.name = pName;
        return person;
    }

    private static void AddLocalYear(Dictionary<long, List<int>> pYears, long pActor, int pYear)
    {
        if (pYear <= 0) return;
        List<int> years;
        if (!pYears.TryGetValue(pActor, out years)) pYears[pActor] = years = new List<int>();
        years.Add(pYear);
    }

    private static bool CountryDuring(Dictionary<long, List<int>> pYears, ClanChiefTerm pTerm)
    {
        List<int> years;
        if (!pYears.TryGetValue(pTerm.chiefId, out years)) return false;
        for (int i = 0; i < years.Count; i++)
            if (years[i] >= pTerm.startYear && (pTerm.endYear < 0 || years[i] <= pTerm.endYear)) return true;
        return false;
    }

    /// <summary>人物名：先取正文君主名，再取太守/宗子档案里记下的名字，取不到返回空串（由调用方写「姓名失载」）。</summary>
    private static string ActorName(ChronicleVolumeSource pSource, long pActor)
    {
        string name = NameFromReign(pSource, pActor);
        if (!string.IsNullOrEmpty(name)) return name;
        if (pSource.lordships != null)
            for (int i = 0; i < pSource.lordships.Count; i++)
                if (pSource.lordships[i] != null && pSource.lordships[i].actorId == pActor && !string.IsNullOrEmpty(pSource.lordships[i].actorName))
                    return pSource.lordships[i].actorName;
        if (pSource.chiefs != null)
            for (int i = 0; i < pSource.chiefs.Count; i++)
                if (pSource.chiefs[i] != null && pSource.chiefs[i].chiefId == pActor && !string.IsNullOrEmpty(pSource.chiefs[i].chiefName))
                    return pSource.chiefs[i].chiefName;
        return string.Empty;
    }

    private static string NameFromReign(ChronicleVolumeSource pSource, long pActor)
    {
        if (pSource.ledger != null && pSource.ledger.records != null)
            foreach (ReignRecord record in pSource.ledger.records)
                if (record != null && record.toId == pActor && !string.IsNullOrEmpty(record.toName)) return record.toName;
        return string.Empty;
    }

    private static string CountryName(ChronicleVolumeSource pSource)
    {
        return pSource == null || string.IsNullOrEmpty(pSource.name) ? "国名失载" : pSource.name;
    }

    private static string PersonName(string pName) { return string.IsNullOrEmpty(pName) ? "姓名失载" : pName; }
}
