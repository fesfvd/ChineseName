using System;
using System.Collections.Generic;

namespace Chinese_Name.debug;

/// <summary>一次同步年度观察共用的事实索引；随本次调用释放，不跨年或跨世界保留。</summary>
internal sealed class TempleHallFactIndex
{
    internal readonly TempleHallSource source;
    internal readonly Dictionary<long, WarRecord> wars;
    internal readonly HashSet<long> rootClans;
    internal readonly HashSet<long> deceasedGenerals;
    private readonly Dictionary<(long kingdom, int dynasty), List<GeneralshipRecord>> _generalships = new();
    private readonly Dictionary<(long kingdom, int dynasty), List<SiegeCreditRecord>> _sieges = new();
    private readonly Dictionary<(long kingdom, int dynasty), List<CivilMeritEntry>> _civilMerits = new();
    private readonly Dictionary<long, List<List<LordshipRecord>>> _lordshipCities = new();
    private readonly Dictionary<long, List<ClanChiefTerm>> _chiefs = new();

    internal TempleHallFactIndex(TempleHallSource source)
    {
        this.source = source;
        wars = IndexWars(source.wars);
        rootClans = RootClans(source.clans);
        deceasedGenerals = DeceasedGenerals(source.generalships);
        if (source.siegeCredits != null)
            foreach (SiegeCreditRecord siege in source.siegeCredits)
            {
                if (siege?.contributions == null) continue;
                // 联军可分属多个国朝，同一国朝内多名将领共用这一条战果。
                var stages = new HashSet<(long, int)>();
                foreach (SiegeTermShare share in siege.contributions)
                {
                    if (share == null) continue;
                    var stage = (share.kingdomId, share.dynastyIndex);
                    if (stages.Add(stage)) Add(_sieges, stage, siege);
                }
            }
        if (source.generalships != null)
            foreach (GeneralshipRecord term in source.generalships)
                if (term != null) Add(_generalships, (term.kingdomId, term.dynastyIndex), term);
        if (source.civilMeritEntries != null)
            foreach (CivilMeritEntry entry in source.civilMeritEntries)
                if (entry != null) Add(_civilMerits, (entry.kingdomId, entry.dynastyIndex), entry);
        foreach (List<LordshipRecord> city in GroupLordships(source.lordships).Values)
        {
            var kingdoms = new HashSet<long>();
            foreach (LordshipRecord term in city)
                if (kingdoms.Add(term.kingdomId)) Add(_lordshipCities, term.kingdomId, city);
        }
        if (source.chiefs != null)
            foreach (ClanChiefTerm term in source.chiefs)
                if (term != null && term.chiefId >= 0 && term.accession == "合法宗子"
                    && rootClans.Contains(term.clanId) && term.startYear > 0)
                    Add(_chiefs, term.chiefId, term);
    }

    internal IReadOnlyList<GeneralshipRecord> Generalships(long kingdom, int dynasty) =>
        Rows(_generalships, (kingdom, dynasty));

    internal IReadOnlyList<SiegeCreditRecord> Sieges(long kingdom, int dynasty) =>
        Rows(_sieges, (kingdom, dynasty));

    internal IReadOnlyList<CivilMeritEntry> CivilMerits(long kingdom, int dynasty) =>
        Rows(_civilMerits, (kingdom, dynasty));

    // 每座相关城市保留完整任职链；外国、缺年后任仍是本国前任的终点证据。
    internal IReadOnlyList<List<LordshipRecord>> LordshipCities(long kingdom) => Rows(_lordshipCities, kingdom);

    internal IEnumerable<ClanChiefTerm> Chiefs(IEnumerable<long> actors)
    {
        foreach (long actor in actors)
            if (_chiefs.TryGetValue(actor, out List<ClanChiefTerm> terms))
                foreach (ClanChiefTerm term in terms) yield return term;
    }

    internal static Dictionary<long, List<LordshipRecord>> GroupLordships(IEnumerable<LordshipRecord> facts)
    {
        var cities = new Dictionary<long, List<LordshipRecord>>();
        if (facts != null)
            foreach (LordshipRecord fact in facts)
                if (fact != null && fact.actorId >= 0 && fact.cityId >= 0) Add(cities, fact.cityId, fact);
        return cities;
    }

    internal static Dictionary<long, WarRecord> IndexWars(IEnumerable<WarRecord> facts)
    {
        var result = new Dictionary<long, WarRecord>();
        if (facts != null)
            foreach (WarRecord war in facts)
                if (war != null && war.id >= 0 && !result.ContainsKey(war.id)) result.Add(war.id, war);
        return result;
    }

    internal static HashSet<long> RootClans(IEnumerable<ClanRecord> facts)
    {
        var result = new HashSet<long>();
        if (facts != null)
            foreach (ClanRecord clan in facts)
                if (clan != null && clan.foundedKnown && clan.foundedYear > 0
                    && clan.founderId >= 0 && clan.parentClanId < 0) result.Add(clan.clanId);
        return result;
    }

    internal static HashSet<long> DeceasedGenerals(IEnumerable<GeneralshipRecord> facts)
    {
        var result = new HashSet<long>();
        if (facts != null)
            foreach (GeneralshipRecord term in facts)
                if (term != null && term.actorId >= 0 && (term.endKind == GeneralshipEndKind.DiedInBattle
                    || term.endKind == GeneralshipEndKind.DiedOther)) result.Add(term.actorId);
        return result;
    }

    private static void Add<TKey, TValue>(Dictionary<TKey, List<TValue>> index, TKey key, TValue value)
    {
        if (!index.TryGetValue(key, out List<TValue> rows)) index.Add(key, rows = new List<TValue>());
        rows.Add(value);
    }

    private static IReadOnlyList<TValue> Rows<TKey, TValue>(Dictionary<TKey, List<TValue>> index, TKey key) =>
        index.TryGetValue(key, out List<TValue> rows) ? rows : (IReadOnlyList<TValue>)Array.Empty<TValue>();
}
