using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

/// <summary>居住事实与同宗查询；门第只读 2.9 声望分档，不结算声望。</summary>
internal static class ClanResidenceService
{
    private static HashSet<string> cityNameRoots;
    private static readonly Dictionary<City, HashSet<Clan>> ChangedPlaces = new();
    private static int batchDepth;

    internal readonly struct ObservationBatch : IDisposable
    {
        public void Dispose()
        {
            if (--batchDepth != 0) return;
            try
            {
                if (!LineageLedger.WorldReady || LineageLedger.ReadOnly) return;
                foreach (var place in ChangedPlaces)
                {
                    try { RefreshCity(place.Key, place.Value); }
                    catch (Exception e) { ModClass.LogWarning("[CN_Lineage] 批量刷新居住事实失败：" + e.Message); }
                }
            }
            finally { ChangedPlaces.Clear(); }
        }
    }

    internal static ObservationBatch Batch()
    {
        batchDepth++;
        return default;
    }

    internal static bool IsLocalOffice(Actor actor, City city) => actor?.data != null && city?.data != null &&
        actor.isAlive() && actor.city == city && actor.kingdom == city.kingdom &&
        (city.leader == actor && actor.isCityLeader() || MilitaryOfficerService.Current(city) == actor);

    internal static string Standing(ClanRecord record)
    {
        ClanLocalHistory history = record?.locality;
        if (history == null || history.standingCityId < 0L || history.standingYear < 0 ||
            string.IsNullOrWhiteSpace(history.standingSurname)) return string.Empty;
        return Place(history.standingCityName) + history.standingSurname + "氏";
    }

    // 城市根词在模组加载时已进入词库内存；首次读取后冻结集合，读档和切换命名风格不改变旧郡望。
    internal static string Place(string name)
    {
        if (string.IsNullOrEmpty(name) || name[name.Length - 1] != '城') return name ?? string.Empty;
        string root = name.Substring(0, name.Length - 1);
        if (root == "洛阳" || (root.Length >= 2 && CityNameRoots().Contains(root))) return root;
        return name;
    }

    private static HashSet<string> CityNameRoots()
    {
        if (cityNameRoots != null) return cityNameRoots;
        var roots = new HashSet<string>(StringComparer.Ordinal);
        foreach (var library in WordLibraryManager.Instance.dict)
        {
            if (library.Key != "城市根词" && !library.Key.StartsWith("城市根词@", StringComparison.Ordinal)) continue;
            foreach (string word in library.Value.words)
                if (!string.IsNullOrWhiteSpace(word) && word.Length >= 2) roots.Add(word);
        }
        cityNameRoots = roots;
        return cityNameRoots;
    }

    internal static List<ClanRecord> Kin(long clanId)
    {
        var result = new List<ClanRecord>();
        ClanOriginService.Origin origin = ClanOriginService.Resolve(clanId);
        if (!origin.Complete) return result;
        foreach (ClanRecord record in LineageLedger.Clans())
        {
            ClanOriginService.Origin other = ClanOriginService.Resolve(record.clanId);
            if (other.Complete && other.RootId == origin.RootId) result.Add(record);
        }
        result.Sort((a, b) => a.clanId.CompareTo(b.clanId));
        return result;
    }

    /// <summary>从城市现有人口更新一个地点，离地无人即清除未成望的连续年数。</summary>
    internal static void Changed(Clan clan, City city)
    {
        if (ClanBranchMigration.Applying || clan?.data == null || city?.data == null ||
            !LineageLedger.WorldReady || LineageLedger.ReadOnly) return;
        if (batchDepth > 0)
        {
            if (!ChangedPlaces.TryGetValue(city, out var clans)) ChangedPlaces[city] = clans = new HashSet<Clan>();
            clans.Add(clan);
            return;
        }
        Refresh(clan, city);
    }

    private static void RefreshCity(City city, HashSet<Clan> clans)
    {
        if (city?.data == null) return;
        var counts = new Dictionary<Clan, (int Population, bool Office)>();
        Actor governor = city.leader;
        Actor commander = MilitaryOfficerService.Current(city);
        foreach (Actor actor in city.units)
        {
            if (actor?.data == null || actor.city != city || actor.clan == null || !clans.Contains(actor.clan) || !actor.isAlive()) continue;
            counts.TryGetValue(actor.clan, out var facts);
            facts.Population++;
            facts.Office |= HoldsLocalOffice(actor, city, governor, commander);
            counts[actor.clan] = facts;
        }
        foreach (Clan clan in clans)
        {
            if (clan?.data == null) continue;
            ClanRecord record = LineageLedger.FindClan(clan.getID());
            if (record == null || record.ended) continue;
            counts.TryGetValue(clan, out var facts);
            RecordResidence(record, city, facts.Population, facts.Office);
        }
    }

    private static void Refresh(Clan clan, City city)
    {
        ClanRecord record = LineageLedger.FindClan(clan.getID());
        if (record == null || record.ended) return;
        int count = 0;
        bool office = false;
        Actor governor = city.leader;
        Actor commander = MilitaryOfficerService.Current(city);
        foreach (Actor actor in city.units)
        {
            if (actor?.data == null || !actor.isAlive() || actor.city != city || actor.clan != clan) continue;
            count++;
            office |= HoldsLocalOffice(actor, city, governor, commander);
        }
        RecordResidence(record, city, count, office);
    }

    private static bool HoldsLocalOffice(Actor actor, City city, Actor governor, Actor commander) =>
        (actor == commander || (actor == governor && actor.isCityLeader())) && actor.kingdom == city.kingdom;

    private static void RecordResidence(ClanRecord record, City city, int count, bool office)
    {
        ClanResidence residence = record.locality.residences.Find(x => x.cityId == city.getID());
        if (residence == null && count == 0) return;
        if (residence == null)
        {
            residence = new ClanResidence { cityId = city.getID() };
            record.locality.residences.Add(residence);
        }
        int year = Date.getCurrentYear();
        if (count == 0) residence.sinceYear = -1;
        else if (residence.sinceYear < 0)
        {
            residence.sinceYear = year;
            if (!record.locality.events.Exists(x => x.kind == "Residence" && x.cityId == city.getID() && x.year == year))
                record.locality.events.Add(new ClanLocalEvent { year = year, kind = "Residence", cityId = city.getID(), cityName = city.name });
        }
        residence.lastYear = year;
        residence.cityName = city.name;
        residence.population = count;
        residence.localOffice = office;
    }
}
