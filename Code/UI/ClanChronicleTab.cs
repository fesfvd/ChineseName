using System.Collections.Generic;
using System.Linq;
using System.Text;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;

namespace Chinese_Name.ui;

internal static class ClanChronicleTab
{
    [System.Flags]
    internal enum Focus { Overview = 0, Tier = 1, Locality = 2, Ethos = 4, Branch = 8, People = 16 }

    private sealed class Annal
    {
        internal Focus Topics;
        internal readonly List<(long actor, string name, string text)> Sentences = new();
    }

    internal static void Open(ClanWindow window, Focus focus = Focus.Overview)
    {
        Clan clan = SelectedMetas.selected_clan;
        if (window == null || clan?.data == null) return;
        ClanArchiveWindow.OpenFromSource(clan.getID(), window.transform, ClanArchiveWindow.ReturnTarget.Clan, focus);
    }

    private static string Phrase(string key, string fallback, params object[] values) =>
        string.Format(UiKit.Localize("cn_annals_" + key, fallback), values);

    internal static IEnumerable<(string text, bool focus)> Paragraphs(ClanRecord record, Focus focus,
        List<ClanHistoryText.Entry> rulers, IReadOnlyList<HonorEvent29> honors)
    {
        var years = new SortedDictionary<int, Annal>();
        void Add(int year, string text, Focus topic = Focus.Branch, long? actor = null, string name = null)
        {
            int key = year < 0 ? int.MaxValue : year;
            if (!years.TryGetValue(key, out var entry)) years[key] = entry = new Annal();
            if (actor.HasValue && string.IsNullOrWhiteSpace(name))
                name = UiKit.Localize("cn_clan_chronicle_unknown_person", "姓名未载");
            var sentence = (actor ?? -1, name, text);
            if (!entry.Sentences.Contains(sentence)) entry.Sentences.Add(sentence);
            entry.Topics |= topic;
        }

        var history = record.locality;
        int founding = record.foundedKnown ? record.foundedYear : -1;
        string opening = Founding(record);
        if (opening.Length > 0) Add(founding, opening);

        string standing = ClanResidenceService.Standing(record);
        var places = new Dictionary<int, List<string>>();
        // 居住观察只在族人首次出现于一地时入文。住地断续重记、迁入后年度重见都不是又迁了一次。
        var recorded = new HashSet<long>();
        if (record.founderCityId >= 0 && !string.IsNullOrWhiteSpace(record.founderCityName))
            recorded.Add(record.founderCityId);
        int lastTier = 0;
        bool peakRecorded = false;
        foreach (var fact in history.events.OrderBy(e => e.year))
        {
            switch (fact.kind)
            {
                case "Migration":
                    recorded.Add(fact.cityId);
                    string households = ChronicleText.Count(fact.households);
                    string people = ChronicleText.Count(fact.people);
                    bool fromOrigin = fact.year == founding && fact.fromCityId == record.founderCityId
                        && !string.IsNullOrWhiteSpace(record.founderCityName) && fact.fromCityName == record.founderCityName;
                    string move = fromOrigin
                        ? Phrase("move_from_origin", "族人{0}户，共{1}人，迁往{2}。", households, people, fact.cityName)
                        : Phrase("move", "族人{0}户，共{1}人，自{2}迁往{3}。", households, people, fact.fromCityName, fact.cityName);
                    if (!string.IsNullOrEmpty(fact.chiefName))
                        move += Phrase("branch_family_first", "首任宗子{0}仍在役，其家人先行安家。", fact.chiefName);
                    Add(fact.year, move, Focus.Locality);
                    break;
                case "Reunion":
                    Add(fact.year, Phrase("branch_family_reunion", "{0}解役后在{1}与家人团聚。", fact.chiefName, fact.cityName), Focus.Locality);
                    break;
                case "Residence":
                    Residence(fact.year, fact.cityId, fact.cityName);
                    break;
                case "Tier" when fact.tier > 0:
                    peakRecorded |= fact.year == history.highestTierYear && fact.tier == history.highestObservedTier;
                    if (fact.tier == lastTier) break;
                    string tier = ClanLocalityPanel.Tier(fact.tier);
                    string text = lastTier == 0 ? Phrase("first", "门第为{0}。", tier)
                        : fact.tier > lastTier ? Phrase("rise", "门第升为{0}。", tier) : Phrase("fall", "门第降为{0}。", tier);
                    Add(fact.year, text, Focus.Tier);
                    lastTier = fact.tier;
                    break;
            }
        }
        void Residence(int year, long cityId, string city)
        {
            if (string.IsNullOrWhiteSpace(city) || !recorded.Add(cityId)) return;
            if (record.founderCityId < 0 && city == record.founderCityName && founding >= 0 && year <= founding + 1) return;
            if (!places.TryGetValue(year, out var names)) places[year] = names = new List<string>();
            names.Add(city);
        }
        foreach (var city in history.residences)
            if (city.population > 0 && city.sinceYear >= 0) Residence(city.sinceYear, city.cityId, city.cityName);
        foreach (var place in places)
            Add(place.Key, Phrase("reside", "族人居于{0}。", string.Join("、", place.Value)), Focus.Locality);
        if (standing.Length > 0) Add(history.standingYear, Phrase("standing", "郡望始称「{0}」。", standing), Focus.Locality);
        if (!peakRecorded && history.highestObservedTier > 0)
            Add(history.highestTierYear, Phrase("peak", "门第最高至{0}。", ClanLocalityPanel.Tier(history.highestObservedTier)), Focus.Tier);
        if (ClanEthosUi.HasEthos(record.ethos))
        {
            string current = ClanEthosUi.Name(record.ethos);
            if (record.ethosShiftedYear >= 0 && ClanEthosUi.HasEthos(record.prevEthos))
                Add(record.ethosShiftedYear, Phrase("shift", "家风由「{0}」转为「{1}」。", ClanEthosUi.Name(record.prevEthos), current), Focus.Ethos);
            else Add(record.ethosYear, Phrase("ethos", "家风渐成，世称「{0}」。", current), Focus.Ethos);
        }
        foreach (var child in LineageLedger.Clans())
        {
            if (child.parentClanId != record.clanId) continue;
            string name = ClanIndexData.ClanName(child);
            string branch;
            if (child.firstChiefId > 0)
                branch = Phrase("child", "分出{0}。", name) + BranchRoles(child);
            else if (string.IsNullOrWhiteSpace(child.founderName) || name.Contains(child.founderName))
                branch = Phrase("child", "分出{0}。", name);
            else if (string.IsNullOrWhiteSpace(child.founderCityName) || name.Contains(child.founderCityName))
                branch = Phrase("child_founder", "{0}分宗，别立{1}。", child.founderName, name);
            else branch = Phrase("child_city", "{0}分宗，在{1}别立{2}。", child.founderName, child.founderCityName, name);
            Add(child.foundedKnown ? child.foundedYear : -1, branch);
        }
        foreach (var adoption in LineageLedger.AdoptionsOfClan(record.clanId))
        {
            string NameOf(long id) => LineageLedger.PersonDisplayName(id, null);
            string detail = CareerHistoryText29.Adoption(adoption, NameOf);
            if (adoption.fromClanId != adoption.toClanId)
                detail += Phrase("adoption_transfer", "{0}由{1}出继，入{2}。",
                    CareerHistoryText29.AdoptionName(adoption.childId, NameOf),
                    ClanIndexData.PeerName(adoption.fromClanId), ClanIndexData.PeerName(adoption.toClanId));
            Add(adoption.year, detail, Focus.People | Focus.Branch);
        }
        foreach (var ruler in rulers) Add(ruler.Year, ruler.ActionText, Focus.People, ruler.ActorId, ruler.Name);
        foreach (BookRecord29 book in LineageLedger.GetBooksByClan29(record.clanId))
            Add(book.writtenYear, CareerHistoryText29.Book(book, false, brief: true), Focus.Ethos, book.authorId, book.authorName);
        foreach (HonorEvent29 honor in honors)
        {
            string honorText = CareerHistoryText29.Honor(honor, false, brief: true);
            if (honorText.Length > 0) Add(honor.year, honorText, Focus.People, honor.actorId, honor.actorName);
        }
        if (CareerHistoryText29.ShowPeerages)
            foreach (PeerageEvent29 peerage in LineageLedger.ClanPeerages29(record.clanId))
            {
                string peerageText = CareerHistoryText29.Peerage(peerage, false, brief: true);
                if (peerageText.Length > 0) Add(peerage.year, peerageText, Focus.People, peerage.actorId, peerage.actorName);
            }
        if (record.ended) Add(record.endedYear, Phrase("end", "此支至此而终。"));

        return Compose(years, focus);
    }

    private static string Founding(ClanRecord record)
    {
        bool hasFounder = !string.IsNullOrWhiteSpace(record.founderName);
        bool hasCity = !string.IsNullOrWhiteSpace(record.founderCityName);
        string name = ClanIndexData.ClanName(record);
        if (record.firstChiefId > 0)
        {
            string source = ClanIndexData.PeerName(record.parentClanId);
            string split = hasCity ? Phrase("branch_created_city", "此支分自{0}，立族于{1}。", source, record.founderCityName)
                : Phrase("branch_created_from", "此支分自{0}。", source);
            return split + BranchRoles(record);
        }
        string founder = hasFounder ? record.founderName : name;
        string origin = string.Empty;
        if (record.parentClanId >= 0 && LineageLedger.FindClan(record.parentClanId) is ClanRecord parent)
        {
            string source = ClanIndexData.ClanName(parent);
            if (hasFounder && hasCity) return Phrase("split_origin", "{0}自{1}分宗，立族于{2}。", founder, source, record.founderCityName);
            origin = Phrase("branch", "{0}分自{1}。", name, source);
        }
        if (hasCity) return origin + Phrase("origin", "{0}立族于{1}。", founder, record.founderCityName);
        if (record.foundedKnown || hasFounder) return origin + Phrase("founder", "{0}立族。", founder);
        return origin;
    }

    private static string BranchRoles(ClanRecord record) => Phrase("branch_roles", "房祖为{0}，首任宗子为{1}。",
        CareerHistoryText29.AdoptionName(record.founderId, id => LineageLedger.PersonDisplayName(id, record.founderName)),
        CareerHistoryText29.AdoptionName(record.firstChiefId, id => LineageLedger.PersonDisplayName(id, null)));

    private static IEnumerable<(string text, bool focus)> Compose(SortedDictionary<int, Annal> years, Focus focus)
    {
        // 立支、迁居、门第与成望相连，同类事迹也可接续。换题只就近合叙，缺年另记。
        const Focus family = Focus.Branch | Focus.Locality | Focus.Tier;
        const int paragraphLength = 140;
        var paragraph = new StringBuilder();
        Focus topics = Focus.Overview;
        int start = 0;
        (long actor, string name) subject = (-1, null);
        foreach (var pair in years)
        {
            int year = pair.Key;
            Annal entry = pair.Value;
            bool related = (topics & entry.Topics) != 0 || (topics & family) != 0 && (entry.Topics & family) != 0;
            int length = entry.Sentences.Sum(s => s.text.Length + (s.name?.Length ?? 0));
            if (paragraph.Length > 0 && (year == int.MaxValue || year - start > (related ? 20 : 5)
                || paragraph.Length + length > paragraphLength))
            {
                yield return (paragraph.ToString(), (topics & focus) != 0);
                paragraph.Clear();
                topics = Focus.Overview;
                subject = (-1, null);
            }
            if (paragraph.Length == 0)
            {
                start = year;
                paragraph.Append("　　").Append(year == int.MaxValue ? Phrase("undated", "年月未详，")
                    : Phrase("year", "世元{0}年，", ChronicleText.Count(year)));
            }
            else paragraph.Append(ChronicleText.Year(year)).Append('，');
            foreach (var sentence in entry.Sentences)
            {
                if (sentence.actor < 0 || (sentence.actor, sentence.name) != subject)
                    paragraph.Append(sentence.name);
                paragraph.Append(sentence.text);
                subject = (sentence.actor, sentence.name);
            }
            topics |= entry.Topics;
        }
        if (paragraph.Length > 0) yield return (paragraph.ToString(), (topics & focus) != 0);
    }
}
