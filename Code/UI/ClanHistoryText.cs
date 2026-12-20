using System.Collections.Generic;
using System.Linq;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;

namespace Chinese_Name.ui;

internal static class ClanHistoryText
{
    internal sealed class Entry
    {
        internal long ActorId;
        internal string Name;
        internal int Year;
        internal string Role;
        internal string Place;
        internal string ActionText;
    }

    internal static List<Entry> Rulers(long clanId)
    {
        var entries = new List<Entry>();
        if (clanId < 0) return entries;
        var reigns = LineageLedger.CopyReignFacts()
            .Where(f => !f.provisional && f.actorId >= 0 &&
                (f.clanId == clanId || f.imperial && f.imperialClanId == clanId))
            .GroupBy(f => f.kingdomId);
        foreach (var kingdom in reigns)
        {
            var records = LineageLedger.ReignRecordsOf(kingdom.Key)
                .Where(r => r != null && r.reignId >= 0).ToLookup(r => (r.reignId, r.toId));
            var claims = LineageLedger.CountryEvents(kingdom.Key)
                .Where(e => e != null && e.kind == CountryEventKind.ImperialClaimed &&
                    e.imperialClaimantReignId >= 0 && e.year >= 0)
                .ToLookup(e => (e.imperialClaimantReignId, e.imperialClaimantId), e => e.year);
            foreach (ReignFact fact in kingdom)
            {
                var key = (fact.reignId, fact.actorId);
                ReignRecord record = records[key].FirstOrDefault();
                string name = PersonName(fact.actorId, record?.toName);
                bool emperor = fact.imperial && fact.imperialClanId == clanId;
                // 帝号可能是承袭的。即位与称帝各取当时的族籍，只有本人的本任事件能给出称帝年。
                var dates = claims[key].Where(year => year >= fact.year).Distinct().ToList();
                if (fact.clanId == clanId)
                {
                    string action = record?.restored == true ? UiKit.Localize("cn_clan_restored", "复位")
                        : UiKit.Localize("cn_clan_acceded", "即位");
                    string role = UiKit.Localize("cn_clan_ruler_role", "国君") + " · " + action;
                    string sentence = action + "。";
                    if (emperor && dates.Count == 0)
                    {
                        string title = UiKit.Localize("cn_clan_reign_emperor", "任内曾为皇帝");
                        role += " · " + title;
                        sentence = action + "，" + title + "。";
                    }
                    Add(fact.year, role, sentence);
                }
                if (!emperor) continue;
                string imperial = UiKit.Localize("cn_clan_emperor_role", "皇帝");
                if (dates.Count == 0 && fact.clanId != clanId)
                    Add(-1, imperial, UiKit.Localize("cn_clan_held_empire", "曾为皇帝") + "。");
                foreach (int date in dates)
                    Add(date, imperial, UiKit.Localize("cn_clan_proclaimed", "称帝") + "。");

                void Add(int year, string role, string sentence)
                {
                    entries.Add(new Entry { ActorId = fact.actorId, Name = name, Year = year,
                        Role = role, Place = record?.realm, ActionText = sentence });
                }
            }
        }
        return entries;
    }

    internal static IEnumerable<(long actorId, string name, string description)> Careers(
        ClanLocalityData.Row row, List<Entry> rulers)
    {
        var entries = new List<Entry>(rulers);
        Append(row.GovernorTerms, UiKit.Localize("cn_local_role_governor", "太守"));
        Append(row.CommanderTerms, UiKit.Localize("cn_local_role_commander", "都尉"));
        foreach (var person in entries.GroupBy(e => e.ActorId).OrderByDescending(group => group.Max(e => e.Year)))
        {
            string name = person.Select(e => e.Name).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));
            var lines = person.OrderBy(e => e.Year < 0 ? int.MaxValue : e.Year).Select(Describe).Distinct();
            yield return (person.Key, PersonName(person.Key, name), string.Join("\n", lines));
        }

        void Append(List<ClanLocalityData.OfficeEntry> terms, string role)
        {
            foreach (var term in terms)
                entries.Add(new Entry { ActorId = term.ActorId, Name = term.Name, Year = term.Year,
                    Role = role, Place = term.City });
        }
    }

    private static string Describe(Entry entry)
    {
        string date = entry.Year < 0 ? UiKit.Localize("cn_local_unknown_year", "年份未载")
            : string.Format(UiKit.Localize("cn_clan_index_years", "{0} 年"), entry.Year);
        return date + " · " + entry.Role + (string.IsNullOrWhiteSpace(entry.Place) ? "" : " · " + entry.Place);
    }

    private static string PersonName(long actorId, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) name = ClanLineageCanvas.Live(actorId)?.getName();
        if (string.IsNullOrWhiteSpace(name) && LineageLedger.Graph != null && LineageLedger.Graph.TryGet(actorId, out var node))
            name = node.name;
        return string.IsNullOrWhiteSpace(name) ? UiKit.Localize("cn_clan_chronicle_unknown_person", "姓名未载") : name;
    }
}
