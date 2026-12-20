using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

/// <summary>城市与本支档案共用的人口、郡望归属和有据任官统计。</summary>
internal static class ClanLocalityData
{
    internal sealed class OfficeEntry
    {
        internal long ActorId;
        internal string Name;
        internal string City;
        internal int Year;
    }

    internal sealed class Row
    {
        internal ClanRecord Record;
        internal int Population, LocalPopulation, Tier;
        internal bool Governor, Commander;
        internal Actor GovernorActor, CommanderActor;
        internal readonly HashSet<long> Governors = new HashSet<long>();
        internal readonly HashSet<long> Commanders = new HashSet<long>();
        internal readonly List<OfficeEntry> GovernorTerms = new List<OfficeEntry>();
        internal readonly List<OfficeEntry> CommanderTerms = new List<OfficeEntry>();
        internal readonly Dictionary<long, ClanResidence> Cities = new Dictionary<long, ClanResidence>();
        internal bool LocalStanding(long cityId) => Record.locality.standingCityId == cityId;
    }

    internal static Row CaptureClan(ClanRecord record, bool includePopulation)
    {
        Clan clan = World.world.clans.get(record.clanId);
        Row row = NewRow(record, clan);
        if (includePopulation && clan?.data != null)
        {
            foreach (Actor actor in World.world.units.getSimpleList())
            {
                if (actor?.data == null || actor.clan != clan || !actor.isAlive()) continue;
                row.Population++;
                City city = actor.city;
                if (city?.data == null) continue;
                long id = city.getID();
                if (!row.Cities.TryGetValue(id, out var place)) row.Cities[id] = place = new ClanResidence { cityId = id, cityName = city.name };
                place.population++;
            }
        }
        foreach (var fact in LineageLedger.CopyLordships(clanId: record.clanId))
            if (fact.actorId >= 0) AddGovernor(row, GovernorTerm(fact));
        foreach (var fact in LineageLedger.CopyGeneralships(clanId: record.clanId))
            if (fact.actorId >= 0) AddCommander(row, CommanderTerm(fact));
        return row;
    }

    internal static List<Row> Capture(City city)
    {
        var byId = new Dictionary<long, Row>();
        Actor currentCommander = MilitaryOfficerService.Current(city);
        foreach (Actor actor in city.units)
        {
            if (actor?.data == null || actor.city != city || !actor.isAlive() || actor.clan?.data == null) continue;
            Row row = FindOrAdd(actor.clan.getID(), actor.clan);
            if (row == null) continue;
            row.LocalPopulation++;
            if (city.leader == actor && actor.isCityLeader())
            {
                row.Governor = true;
                row.GovernorActor = actor;
            }
            if (currentCommander == actor)
            {
                row.Commander = true;
                row.CommanderActor = actor;
            }
        }
        if (byId.Count > 0)
            foreach (Actor actor in World.world.units.getSimpleList())
                if (actor?.data != null && actor.clan?.data != null && byId.TryGetValue(actor.clan.getID(), out Row row) && actor.isAlive())
                    row.Population++;

        long cityId = city.getID();
        foreach (var fact in LineageLedger.CopyLordships(cityId: cityId))
            if (fact.actorId >= 0 && FindOrAdd(fact.clanId) is Row row) AddGovernor(row, GovernorTerm(fact));
        foreach (var fact in LineageLedger.CopyGeneralships(cityId: cityId))
            if (fact.actorId >= 0 && FindOrAdd(fact.clanId) is Row row) AddCommander(row, CommanderTerm(fact));
        var result = new List<Row>(byId.Values);
        result.Sort((a, b) => a.Record.clanId.CompareTo(b.Record.clanId));
        return result;

        Row FindOrAdd(long id, Clan clan = null)
        {
            if (byId.TryGetValue(id, out Row row)) return row;
            ClanRecord record = LineageLedger.FindClan(id);
            if (record == null) return null;
            return byId[id] = NewRow(record, clan ?? World.world.clans.get(id));
        }
    }

    internal static List<OfficeEntry> CityOfficeHistory(City city, bool governor)
    {
        var byClan = new SortedDictionary<long, List<OfficeEntry>>();
        if (governor)
        {
            foreach (var fact in LineageLedger.CopyLordships(cityId: city.getID()))
                if (fact.actorId >= 0 && LineageLedger.FindClan(fact.clanId) != null) Add(fact.clanId, GovernorTerm(fact));
        }
        else
        {
            foreach (var fact in LineageLedger.CopyGeneralships(cityId: city.getID()))
                if (fact.actorId >= 0 && LineageLedger.FindClan(fact.clanId) != null) Add(fact.clanId, CommanderTerm(fact));
        }
        var result = new List<OfficeEntry>();
        foreach (var terms in byClan.Values) result.AddRange(terms);
        return result;

        void Add(long clanId, OfficeEntry entry)
        {
            if (!byClan.TryGetValue(clanId, out var terms)) byClan[clanId] = terms = new List<OfficeEntry>();
            terms.Add(entry);
        }
    }

    private static Row NewRow(ClanRecord record, Clan clan) => new Row { Record = record,
        Tier = clan?.data == null ? record.locality.observedTier : ClanRenownCore.Tier(clan.data.renown) };

    private static OfficeEntry GovernorTerm(LordshipRecord fact) =>
        new OfficeEntry { ActorId = fact.actorId, Name = fact.actorName, City = fact.cityName, Year = fact.year };

    private static OfficeEntry CommanderTerm(GeneralshipRecord fact) =>
        new OfficeEntry { ActorId = fact.actorId, Name = fact.actorName, City = fact.cityName, Year = fact.startYear };

    private static void AddGovernor(Row row, OfficeEntry term)
    {
        row.Governors.Add(term.ActorId);
        row.GovernorTerms.Add(term);
    }

    private static void AddCommander(Row row, OfficeEntry term)
    {
        row.Commanders.Add(term.ActorId);
        row.CommanderTerms.Add(term);
    }
}
