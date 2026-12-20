using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using Newtonsoft.Json;

namespace Chinese_Name.debug;

// 一次导出的阅读模型，既非存档 DTO，也不写回任何账本。身份全部使用十进制字符串。
internal sealed class HistoryHtmlDocument
{
    public string title = string.Empty;
    public int year;
    public int scale = ChronicleScale.ExportFactor;
    public List<HistoryHtmlSection> sections = new List<HistoryHtmlSection>();
    public List<HistoryHtmlTimeline> timeline = new List<HistoryHtmlTimeline>();
    public List<HistoryHtmlClan> clans = new List<HistoryHtmlClan>();
    public List<HistoryHtmlNode> nodes = new List<HistoryHtmlNode>();
    public List<HistoryHtmlArtifact> artifacts = new List<HistoryHtmlArtifact>();
    public List<string> warnings = new List<string>();
}

internal sealed class HistoryHtmlSection
{
    public string id = string.Empty, title = string.Empty;
    public List<HistoryHtmlItem> items = new List<HistoryHtmlItem>();
}

internal sealed class HistoryHtmlItem
{
    public string id = string.Empty, title = string.Empty, subtitle = string.Empty, text = string.Empty;
    public string clanId = string.Empty, actorId = string.Empty, countryId = string.Empty;
    public List<HistoryHtmlLink> links = new List<HistoryHtmlLink>();
}

internal sealed class HistoryHtmlLink
{
    public string target = string.Empty, label = string.Empty;
}

internal sealed class HistoryHtmlTimeline
{
    public string id = string.Empty, label = string.Empty, target = string.Empty;
    public string detail = string.Empty;
    public int start = -1, end = -1;
    public bool startKnown, ended;
}

internal sealed class HistoryHtmlClan
{
    public string id = string.Empty, founderId = string.Empty;
}

internal sealed class HistoryHtmlNode
{
    public string id = string.Empty, name = string.Empty;
    public string father = string.Empty, mother = string.Empty, parent1 = string.Empty, parent2 = string.Empty;
    public bool alive, female;
    public int birth = KinNode.UNKNOWN_BIRTH, death = -1;
}

internal sealed class HistoryHtmlArtifact
{
    public string kind = string.Empty, name = string.Empty, text = string.Empty;
}

/// <summary>只读适配现有成句器；正文倍率与原件分开，图谱事实只嵌入一份，页面按需取局部。</summary>
internal static class HistoryHtml
{
    internal static HistoryHtmlDocument Capture(string pTitle, int pYear, IList<HistoryHtmlArtifact> pArtifacts = null)
    {
        HistoryHtmlDocument book = new HistoryHtmlDocument { title = pTitle ?? "史书", year = pYear };
        HistoryHtmlSection overview = Section(book, "overview", "世界总览");
        HistoryHtmlSection timeline = Section(book, "timeline", "帝系年表");
        HistoryHtmlSection countries = Section(book, "countries", "诸国本纪");
        HistoryHtmlSection clans = Section(book, "clans", "往昔氏族");
        HistoryHtmlSection biographies = Section(book, "biographies", "人物列传");
        HistoryHtmlSection world = Section(book, "world", "世界全史");

        // 原件只复制字符串，不重新格式化 CSV 或 JSON，也不施加叙事倍率。
        if (pArtifacts != null)
            for (int i = 0; i < pArtifacts.Count; i++)
            {
                HistoryHtmlArtifact item = pArtifacts[i];
                if (item != null) book.artifacts.Add(new HistoryHtmlArtifact
                    { kind = item.kind, name = item.name, text = item.text });
            }

        int saved = ChronicleScale.Push(ChronicleScale.ExportFactor);
        try
        {
            Add(overview, "overview-summary", "世界总览", ExportTables.Overview(pYear));
            CaptureNodes(book);
            CaptureClans(book, clans);
            // 全世界的事实集合共用一次快照；不按每个人重建来源或复制整张亲缘图。
            List<ReignFact> reignFacts = LineageLedger.CopyReignFacts();
            List<ReignFact> imperial = LineageLedger.CopyImperialReigns();
            List<LordshipRecord> lordships = LineageLedger.CopyLordships();
            List<GeneralshipRecord> generalships = LineageLedger.CopyGeneralships();
            HashSet<long> activeGeneralships = ChronicleVolumes.ReadActiveGeneralshipIds();
            List<ClanRecord> clanFacts = new List<ClanRecord>(LineageLedger.Clans());
            List<ClanChiefTerm> chiefs = new List<ClanChiefTerm>(ClanChiefArchive.All());
            foreach (CountryRecord country in ExportTables.SortedCountries())
            {
                if (country == null) continue;
                try
                {
                    CaptureCountry(book, countries, timeline, biographies, country, pYear,
                        reignFacts, imperial, lordships, generalships, activeGeneralships, clanFacts, chiefs);
                }
                catch (Exception error)
                {
                    book.warnings.Add("国 " + Id(country.kingdomId) + " 部分史料未能成篇：" + error.Message
                        + "。可查内嵌原件；请保留此书反馈。");
                }
            }
            WorldChronicleBook chronicle = WorldChronicle.Build(ChronicleScale.ExportFactor);
            if (chronicle.IsEmpty) Add(world, "world-empty", "世界全史", WorldChronicle.EmptyNotice);
            Dictionary<int, List<HistoryHtmlLink>> worldLinks = IndexWorldLinks(chronicle.sections);
            foreach (WorldChronicleSection year in chronicle.sections)
            {
                StringBuilder body = new StringBuilder();
                foreach (WorldChronicleEntry entry in year.entries) body.AppendLine(entry.text);
                HistoryHtmlItem item = Add(world, "world-" + year.year, year.title, body.ToString());
                // 只据结构化事件年份与国 ID 关联，不从冻结文字中的同名词反推身份。
                List<HistoryHtmlLink> links;
                if (worldLinks.TryGetValue(year.year, out links)) item.links.AddRange(links);
            }
            // 核查只在原整档路径确实产生时展示；不为离线导出额外调用活对象或补写史料。
            int audit = 0;
            foreach (HistoryHtmlArtifact artifact in book.artifacts)
                if (artifact.kind == ExportCenter.Kind.Lineage)
                    Add(countries, "audit-" + (++audit), artifact.name, artifact.text).subtitle = "传承核查 · 原件";
            ResolveLinks(book);
            return book;
        }
        finally { ChronicleScale.Pop(saved); }
    }

    // O(实际入书条目)，关联与成句共用同一事实来源，不将同年无关事件串入本篇。
    // List 保留既有“先国家、后战事”的首见顺序，HashSet 只负责同年同目标去重。
    private static Dictionary<int, List<HistoryHtmlLink>> IndexWorldLinks(IList<WorldChronicleSection> pYears)
    {
        Dictionary<int, List<HistoryHtmlLink>> links = new Dictionary<int, List<HistoryHtmlLink>>();
        Dictionary<int, HashSet<string>> seen = new Dictionary<int, HashSet<string>>();
        for (int i = 0; i < pYears.Count; i++)
        {
            int year = pYears[i].year;
            if (links.ContainsKey(year)) continue;
            links.Add(year, new List<HistoryHtmlLink>());
            seen.Add(year, new HashSet<string>(StringComparer.Ordinal));
        }
        foreach (WorldChronicleSection year in pYears)
        {
            foreach (WorldChronicleEntry entry in year.entries)
            {
                CountryRecord country;
                if (entry.kingdomId >= 0 && LineageLedger.TryGetCountry(entry.kingdomId, out country) && country != null)
                    AddWorldLink(links, seen, year.year, CountryId(entry.kingdomId), country.Name());
                if (entry.relatedKingdomId >= 0 && LineageLedger.TryGetCountry(entry.relatedKingdomId, out country) && country != null)
                    AddWorldLink(links, seen, year.year, CountryId(entry.relatedKingdomId), country.Name());
            }
        }
        return links;
    }

    private static void AddWorldLink(Dictionary<int, List<HistoryHtmlLink>> pLinks,
        Dictionary<int, HashSet<string>> pSeen, int pYear, string pTarget, string pLabel)
    {
        List<HistoryHtmlLink> entries;
        if (!pLinks.TryGetValue(pYear, out entries) || !pSeen[pYear].Add(pTarget)) return;
        entries.Add(new HistoryHtmlLink { target = pTarget, label = Label(pLabel, "关联史料") });
    }

    internal static string Build(HistoryHtmlDocument pDocument, string pPaletteCss = null)
    {
        if (pDocument == null) throw new ArgumentNullException(nameof(pDocument));
        string json = JsonConvert.SerializeObject(pDocument, new JsonSerializerSettings
            { StringEscapeHandling = StringEscapeHandling.EscapeHtml });
        return HistoryHtmlPage.Build(json, pPaletteCss ?? UiPalette.HistoryHtmlCss);
    }

    private static void CaptureCountry(HistoryHtmlDocument pBook, HistoryHtmlSection pCountries,
        HistoryHtmlSection pTimeline, HistoryHtmlSection pBiographies, CountryRecord pCountry, int pYear,
        List<ReignFact> pReigns, List<ReignFact> pImperial, List<LordshipRecord> pLordships,
        List<GeneralshipRecord> pGeneralships, HashSet<long> pActiveGeneralships,
        List<ClanRecord> pClans, List<ClanChiefTerm> pChiefs)
    {
        long id = pCountry.kingdomId;
        string name = Label(pCountry.Name(), "国 " + Id(id));
        ChronicleVolumeSource source = ChronicleVolumes.ReadSource(id, false);
        source.reignFacts = pReigns;
        source.imperialReigns = pImperial;
        source.lordships = pLordships;
        source.generalships = pGeneralships;
        source.activeGeneralshipIds = pActiveGeneralships;
        source.clans = pClans;
        source.chiefs = pChiefs;
        source.currentLords = LineageLedger.CurrentLordsOf(id);
        source.graph = LineageLedger.Graph;
        HistoryHtmlItem main = Add(pCountries, CountryId(id), name,
            source.ledger == null ? "尚无可考君统正文。" : ChronicleExport.BuildPlainText(id, ChronicleScale.ExportFactor));
        main.subtitle = "君统本纪 · 国 " + Id(id);
        main.countryId = Id(id);
        foreach (ChronicleVolumeSource previous in source.predecessors)
        {
            PolityView stage = previous.polities[0];
            Link(main, "polity-" + Id(stage.kingdomId) + "-" + stage.index,
                "前承　" + RestorationContinuity.Label(stage));
            if (previous.ledger == null) continue;
            foreach (ReignRecord reign in previous.ledger.records)
                Link(main, "office-" + Id(stage.kingdomId) + "-" + Id(reign.toId),
                    Label(reign.toName, "姓名失载") + "原任职资料");
        }
        Dictionary<long, List<long>> actorClans = new Dictionary<long, List<long>>();
        foreach (ReignFact fact in pReigns)
        {
            if (fact == null || fact.kingdomId != id || fact.actorId < 0 || fact.clanId < 0) continue;
            List<long> known;
            if (!actorClans.TryGetValue(fact.actorId, out known)) actorClans[fact.actorId] = known = new List<long>();
            if (!known.Contains(fact.clanId)) known.Add(fact.clanId);
        }
        foreach (PolityView polity in source.polities)
        {
            if (polity == null) continue;
            string key = "polity-" + Id(id) + "-" + polity.index;
            string title = Label(polity.dynastyName, Label(polity.name, name)) + " · 第" + polity.index + "朝";
            HistoryHtmlItem history = Add(pCountries, key, title,
                ChronicleExport.BuildCountryHistory(id, false, polity.index, ChronicleScale.ExportFactor));
            history.subtitle = "国史 · 国 " + Id(id);
            history.countryId = Id(id);
            Link(main, key, title);
            Link(history, main.id, name + "本纪");
            // firstSeenYear 是国家始见年，不能拿来当后朝的始见年。
            int firstSeen = polity.index == 1 ? polity.firstSeenYear : -1;
            RestorationAccession restoration = polity.restoration;
            string begin = polity.foundedYear > 0 ? (restoration == null ? "立于第 " : "起兵于第 ") + polity.foundedYear + " 年"
                : firstSeen > 0 ? "始年失载，始见于第 " + firstSeen + " 年" : "始年失载";
            string end = !polity.endedKnown ? "本朝存续，记至第 " + pYear + " 年"
                : polity.endedYear > 0 ? "终于第 " + polity.endedYear + " 年" : "已终，终年失载";
            HistoryHtmlItem row = Add(pTimeline, "timeline-" + key, title, begin + "；" + end + "。");
            string restorationDetail = string.Empty;
            if (restoration != null)
            {
                restorationDetail = restoration.DatedText() + "故朝太祖" + Label(polity.founderName, "失载") + "。";
                row.text += "\n" + restorationDetail;
            }
            Link(row, key, "阅本朝国史");
            if (source.ledger != null && source.ledger.records != null)
                foreach (ReignRecord reign in source.ledger.records)
                {
                    if (reign == null || reign.dynastyIndex != polity.index) continue;
                    row.text += "\n" + Label(reign.toName, "姓名失载")
                        + (reign.year > 0 ? "，第 " + reign.year + " 年"
                            + (string.IsNullOrEmpty(reign.restorationRole) ? "即位" : ChronicleExport.AccessionPhrase(reign)) : "，任始年失载")
                        + (reign.reignEndYear > 0 ? "，第 " + reign.reignEndYear + " 年去位" : "，终年未载")
                        + (reign.restored ? "，复位" : string.Empty) + "。";
                    if (reign.toId >= 0)
                    {
                        Link(row, "office-" + Id(id) + "-" + Id(reign.toId), Label(reign.toName, "姓名失载") + "任职资料");
                        Link(history, "office-" + Id(id) + "-" + Id(reign.toId), Label(reign.toName, "姓名失载") + "任职资料");
                    }
                }
            pBook.timeline.Add(new HistoryHtmlTimeline { id = key,
                label = restoration == null ? title : title + " · " + RestorationAccession.Label, detail = restorationDetail,
                start = polity.foundedYear > 0 ? polity.foundedYear : firstSeen,
                startKnown = polity.foundedYear > 0,
                end = polity.endedKnown ? polity.endedYear : pYear, ended = polity.endedKnown, target = key });
        }
        HistoryHtmlItem annals = Add(pCountries, "annals-" + Id(id), name + "实录",
            ChronicleVolumes.BuildAnnals(source, DynastyScope.All, pYear));
        annals.subtitle = "实录 · 国 " + Id(id);
        annals.countryId = Id(id);
        Link(main, annals.id, "阅实录");
        Link(annals, main.id, name + "本纪");
        if (source.ledger != null && source.ledger.records != null)
        {
            Dictionary<long, HistoryHtmlItem> people = new Dictionary<long, HistoryHtmlItem>();
            for (int r = 0; r < source.ledger.records.Count; r++)
            {
                ReignRecord reign = source.ledger.records[r];
                if (reign == null || reign.toId < 0) continue;
                HistoryHtmlItem person;
                if (!people.TryGetValue(reign.toId, out person))
                {
                    person = Add(pCountries, "office-" + Id(id) + "-" + Id(reign.toId),
                        Label(reign.toName, "姓名失载") + "任职资料", string.Empty);
                    person.subtitle = name + " · 可考任期";
                    person.actorId = Id(reign.toId);
                    person.countryId = Id(id);
                    LinkActorClans(person, actorClans, reign.toId);
                    foreach (HistoryHtmlLink reference in person.links) Link(main, reference.target, reference.label);
                    people[reign.toId] = person;
                    Link(person, main.id, name + "本纪");
                    Link(main, person.id, Label(reign.toName, "姓名失载") + "任职资料");
                }
                person.text += "第" + ChronicleEvents.CountText(reign.seq > 0 ? reign.seq
                    : r + 1) + "任，"
                    + (reign.year > 0 ? "第 " + reign.year + " 年即位" : "即位年失载")
                    + (reign.reignEndYear > 0 ? "，第 " + reign.reignEndYear + " 年去位" : "，终年未载")
                    + (reign.restored ? "，复位" : string.Empty) + "。\n";
                string imperialHonor = ReignTitling.ImperialHonorText(reign);
                if (imperialHonor.Length > 0) person.text += imperialHonor + "\n";
                if (!string.IsNullOrEmpty(reign.EffectivePosthumous))
                    person.text += "王号：" + ChronicleExport.KingTitle(reign, name) + "。\n";
                string discussion = ChronicleText.Posthumous(LineageReport.PosthumousReason(reign));
                if (discussion.Length > 0) person.text += discussion + "\n";
            }
        }
        List<ChronicleBiography> selected = ChronicleVolumes.SelectBiographies(source, pYear);
        foreach (var (person, chapter) in ChronicleVolumes.BuildBiographyChapters(
            source, selected, ChronicleScale.ExportFactor, true))
        {
            HistoryHtmlItem biography = Add(pBiographies, "biography-" + Id(id) + "-" + Id(person.actorId),
                Label(person.name, "姓名失载") + "传",
                chapter);
            biography.actorId = Id(person.actorId);
            biography.countryId = Id(id);
            LinkActorClans(biography, actorClans, person.actorId);
            foreach (ClanChiefTerm term in person.chiefs)
                if (term != null) LinkClan(biography, term.clanId);
            biography.subtitle = name + " · " + ChronicleVolumes.BiographySummary(person);
            Link(main, biography.id, biography.title);
            Link(biography, main.id, name + "本纪");
            foreach (ReignRecord reign in person.reigns)
            {
                long sourceId = person.reignSources.TryGetValue(reign, out ChronicleVolumeSource origin)
                    ? origin.kingdomId : id;
                Link(biography, "office-" + Id(sourceId) + "-" + Id(person.actorId), "任职资料");
            }
            HistoryHtmlItem office = pCountries.items.Find(item => item.id == "office-" + Id(id) + "-" + Id(person.actorId));
            if (office != null) Link(office, biography.id, biography.title);
        }
    }

    private static void LinkActorClans(HistoryHtmlItem pItem, Dictionary<long, List<long>> pClans, long pActor)
    {
        List<long> clans;
        if (!pClans.TryGetValue(pActor, out clans)) return;
        foreach (long clan in clans) LinkClan(pItem, clan);
    }

    private static void LinkClan(HistoryHtmlItem pItem, long pClan)
    {
        if (pClan < 0) return;
        if (pItem.clanId.Length == 0) pItem.clanId = Id(pClan);
        Link(pItem, "clan-" + Id(pClan), "关联氏族 " + Id(pClan));
    }

    private static void CaptureNodes(HistoryHtmlDocument pBook)
    {
        if (LineageLedger.Graph == null) return;
        foreach (KinNode node in LineageLedger.Graph.All())
            pBook.nodes.Add(new HistoryHtmlNode { id = Id(node.id), name = node.name ?? string.Empty,
                father = Id(node.father), mother = Id(node.mother), parent1 = Id(node.parent1), parent2 = Id(node.parent2),
                alive = node.alive, female = node.female, birth = node.birth, death = node.deathYear });
        pBook.nodes.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
    }

    private static void CaptureClans(HistoryHtmlDocument pBook, HistoryHtmlSection pSection)
    {
        Add(pSection, "clan-register", "氏族宗子总表", ClanChiefExport.Build());
        Dictionary<long, ClanRecord> records = new Dictionary<long, ClanRecord>();
        foreach (ClanRecord clan in LineageLedger.Clans()) if (clan != null) records[clan.clanId] = clan;
        foreach (ClanChiefTerm term in ClanChiefArchive.All())
            if (term != null && !records.ContainsKey(term.clanId)) records[term.clanId] = null;
        List<long> ids = new List<long>(records.Keys);
        ids.Sort();
        foreach (long id in ids)
        {
            ClanRecord clan = records[id];
            IReadOnlyList<ClanChiefTerm> terms = ClanChiefArchive.Terms(id);
            string name = clan == null ? (terms.Count > 0 ? terms[0].clanName : string.Empty) : clan.Name();
            HistoryHtmlItem item = Add(pSection, "clan-" + Id(id), Label(name, "族名失载"),
                ClanChiefExport.BuildClan(clan, id));
            item.clanId = Id(id);
            item.subtitle = "氏族 " + Id(id) + " · 全血缘闭包（含双亲、跨族后代），焦点上下各两代";
            pBook.clans.Add(new HistoryHtmlClan { id = Id(id), founderId = clan == null ? string.Empty : Id(clan.founderId) });
            if (clan != null && clan.parentClanId >= 0) Link(item, "clan-" + Id(clan.parentClanId), "本支所出氏族");
        }
    }

    private static void ResolveLinks(HistoryHtmlDocument pBook)
    {
        HashSet<string> targets = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, List<HistoryHtmlItem>> actors = new Dictionary<string, List<HistoryHtmlItem>>(StringComparer.Ordinal);
        foreach (HistoryHtmlSection section in pBook.sections)
        {
            targets.Add(section.id);
            foreach (HistoryHtmlItem item in section.items)
            {
                targets.Add(item.id);
                if (item.actorId.Length > 0)
                {
                    List<HistoryHtmlItem> chapters;
                    if (!actors.TryGetValue(item.actorId, out chapters)) actors[item.actorId] = chapters = new List<HistoryHtmlItem>();
                    chapters.Add(item);
                }
            }
        }
        foreach (HistoryHtmlSection section in pBook.sections)
            foreach (HistoryHtmlItem item in section.items)
            {
                item.links.RemoveAll(link => !targets.Contains(link.target));
                if (section.id == "clans" && item.clanId.Length > 0)
                    foreach (ClanChiefTerm term in ClanChiefArchive.Terms(long.Parse(item.clanId, CultureInfo.InvariantCulture)))
                    {
                        List<HistoryHtmlItem> chapters;
                        if (term != null && actors.TryGetValue(Id(term.chiefId), out chapters))
                            foreach (HistoryHtmlItem person in chapters)
                                Link(item, person.id, Label(term.chiefName, "姓名失载") + " · " + person.subtitle);
                    }
            }
    }

    private static HistoryHtmlSection Section(HistoryHtmlDocument pBook, string pId, string pTitle)
    {
        HistoryHtmlSection section = new HistoryHtmlSection { id = pId, title = pTitle };
        pBook.sections.Add(section);
        return section;
    }

    private static HistoryHtmlItem Add(HistoryHtmlSection pSection, string pId, string pTitle, string pText)
    {
        HistoryHtmlItem item = new HistoryHtmlItem { id = pId, title = pTitle, text = pText ?? string.Empty };
        pSection.items.Add(item);
        return item;
    }

    private static void Link(HistoryHtmlItem pItem, string pTarget, string pLabel)
    {
        if (string.IsNullOrEmpty(pTarget) || pItem.id == pTarget || pItem.links.Exists(link => link.target == pTarget)) return;
        pItem.links.Add(new HistoryHtmlLink { target = pTarget, label = Label(pLabel, "关联史料") });
    }

    private static string Id(long pId) { return pId >= 0 ? pId.ToString(CultureInfo.InvariantCulture) : string.Empty; }
    private static string CountryId(long pId) { return "country-" + Id(pId); }
    private static string Label(string pValue, string pFallback) { return string.IsNullOrEmpty(pValue) ? pFallback : pValue; }
}
