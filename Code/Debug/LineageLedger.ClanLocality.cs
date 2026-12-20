using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

internal sealed class ClanResidence
{
    public long cityId = -1L;
    public string cityName = string.Empty;
    public int sinceYear = -1;
    public int lastYear = -1;
    public int population;
    public bool localOffice;
}

internal sealed class ClanLocalEvent
{
    public int year = -1;
    public string kind = string.Empty;
    public long fromCityId = -1L;
    public string fromCityName = string.Empty;
    public long cityId = -1L;
    public string cityName = string.Empty;
    public int people;
    public int households;
    public int tier;
    public string chiefName;
}

internal sealed class ClanFamilyReunion
{
    public long cityId = -1L;
    public List<long> familyIds = new List<long>();
}

internal sealed class ClanLocalHistory
{
    // -1 是未抽取；旧支不会从观察或读档补抽。
    public int migrationYear = -1;
    public int migrationRoll = -1;
    public string migrationResult = string.Empty;
    public ClanFamilyReunion pendingReunion;
    public List<ClanResidence> residences = new List<ClanResidence>();
    public List<ClanLocalEvent> events = new List<ClanLocalEvent>();
    public int observedTier;
    public int highestObservedTier;
    public int highestTierYear = -1;
    public int tierYear = -1;
    public long standingCityId = -1L;
    public string standingCityName = string.Empty;
    public string standingSurname = string.Empty;
    public int standingYear = -1;
}

internal static partial class LineageLedger
{
    private static void NormalizeClanLocality(ClanRecord record)
    {
        if (record.locality == null) record.locality = new ClanLocalHistory();
        ClanLocalHistory history = record.locality;
        if (history.residences == null) history.residences = new List<ClanResidence>();
        if (history.events == null) history.events = new List<ClanLocalEvent>();
        history.residences.RemoveAll(x => x == null || x.cityId < 0L);
        history.events.RemoveAll(x => x == null || x.year < 0);
    }

    private static readonly IReadOnlyDictionary<long, ClanResidence> EmptyResidences = new Dictionary<long, ClanResidence>();

    private static (Dictionary<long, int> Counts, Dictionary<long, Dictionary<long, ClanResidence>> Places) CollectClanCensus()
    {
        var counts = new Dictionary<long, int>();
        var populations = new Dictionary<long, Dictionary<long, ClanResidence>>();
        var commanders = new Dictionary<City, Actor>();
        List<Actor> units = World.world.units?.getSimpleList();
        if (units == null) return (counts, populations);
        foreach (Actor actor in units)
        {
            if (actor?.data == null || !actor.isAlive() || !actor.hasClan()) continue;
            RecordClanMembership(actor);
            long clanId = actor.clan.getID();
            counts.TryGetValue(clanId, out int count);
            counts[clanId] = count + 1;
            City city = actor.city;
            if (city?.data == null) continue;
            if (!populations.TryGetValue(clanId, out var cities))
                populations[clanId] = cities = new Dictionary<long, ClanResidence>();
            long cityId = city.getID();
            if (!cities.TryGetValue(cityId, out ClanResidence residence))
                cities[cityId] = residence = new ClanResidence { cityId = cityId, cityName = city.name };
            residence.population++;
            if (residence.localOffice || actor.kingdom != city.kingdom) continue;
            if (city.leader == actor && actor.isCityLeader()) { residence.localOffice = true; continue; }
            if (!commanders.TryGetValue(city, out Actor commander)) commanders[city] = commander = MilitaryOfficerService.Current(city);
            if (commander == actor) residence.localOffice = true;
        }
        return (counts, populations);
    }

    /// <summary>年度及真实迁入迁出共用的事实入口；输入不含过去推定。</summary>
    internal static void ObserveClanLocality(ClanRecord record, int year, int tier,
        IEnumerable<ClanResidence> present, bool annual = true)
    {
        var byCity = new Dictionary<long, ClanResidence>();
        foreach (ClanResidence item in present)
            if (item != null && item.cityId >= 0 && item.population > 0) byCity[item.cityId] = item;
        ObserveClanLocality(record, year, tier, byCity, annual);
    }

    private static void ObserveClanLocality(ClanRecord record, int year, int tier,
        IReadOnlyDictionary<long, ClanResidence> byCity, bool annual = true)
    {
        if (ReadOnly || !WorldReady || record == null || record.ended || year < 0) return;
        ClanLocalHistory history = record.locality;
        if (history.tierYear > year) return;
        int matched = 0;
        foreach (ClanResidence residence in history.residences)
        {
            if (byCity.TryGetValue(residence.cityId, out ClanResidence present))
            {
                Update(residence, present);
                matched++;
            }
            else
            {
                residence.population = 0;
                residence.localOffice = false;
                residence.sinceYear = -1;
            }
        }
        if (matched < byCity.Count)
        {
            var recordedCities = new HashSet<long>();
            foreach (ClanResidence residence in history.residences) recordedCities.Add(residence.cityId);
            foreach (ClanResidence item in byCity.Values)
            {
                if (item.cityId < 0 || !recordedCities.Add(item.cityId)) continue;
                var residence = new ClanResidence { cityId = item.cityId };
                history.residences.Add(residence);
                Update(residence, item);
            }
        }

        void Update(ClanResidence residence, ClanResidence item)
        {
            // 旧档及观察断年只建立可证起点；同年重读保持起点。
            if (residence.sinceYear < 0 || (annual && residence.lastYear >= 0 && year > residence.lastYear + 1))
            {
                residence.sinceYear = year;
                history.events.Add(new ClanLocalEvent { year = year, kind = "Residence", cityId = item.cityId,
                    cityName = item.cityName });
            }
            residence.cityName = item.cityName ?? string.Empty;
            residence.lastYear = year;
            residence.population = item.population;
            residence.localOffice = item.localOffice;
        }
        if (annual && tier != history.observedTier)
        {
            history.observedTier = tier;
            history.tierYear = year;
            history.events.Add(new ClanLocalEvent { year = year, kind = "Tier", tier = tier });
        }
        if (annual && tier > history.highestObservedTier)
        {
            history.highestObservedTier = tier;
            history.highestTierYear = year;
        }
        if (history.standingCityId >= 0 || tier < 2 || string.IsNullOrWhiteSpace(record.surname)) return;
        ClanResidence chosen = null;
        foreach (ClanResidence residence in history.residences)
        {
            int required = residence.localOffice ? LineageRules.CLAN_OFFICE_ROOT_YEARS : LineageRules.CLAN_ROOT_YEARS;
            if (residence.population <= 0 || residence.sinceYear < 0 || (long)year - residence.sinceYear < required ||
                string.IsNullOrWhiteSpace(residence.cityName)) continue;
            if (chosen == null || residence.sinceYear < chosen.sinceYear ||
                residence.sinceYear == chosen.sinceYear && residence.cityId < chosen.cityId) chosen = residence;
        }
        if (chosen == null) return;
        history.standingCityId = chosen.cityId;
        history.standingCityName = chosen.cityName;
        history.standingSurname = record.surname;
        history.standingYear = year;
        history.events.Add(new ClanLocalEvent { year = year, kind = "Standing", cityId = chosen.cityId,
            cityName = chosen.cityName });
    }
}
