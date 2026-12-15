using System;
using System.Collections.Generic;

namespace Chinese_Name.debug;

internal sealed class PrestigeBaseline
{
    public int lastYear = -1;
    public List<int> zoneIds = new List<int>();
    public List<PrestigeCity> cities = new List<PrestigeCity>();
}

internal sealed class PrestigeCity
{
    public long id = -1;
    public int initial = -1;
    public int[] samples = { -1, -1, -1, -1, -1 };
}

internal static partial class LineageLedger
{
    internal struct PrestigeEvidence
    {
        internal int wins, losses, capitalLosses;
        internal bool warsIncomplete;
        internal int? populationPoints, territoryPoints;
    }

    internal static PrestigeEvidence ReadPrestigeEvidence(ReignRecord reign)
    {
        if (reign == null) return new PrestigeEvidence { warsIncomplete = true };
        PrestigeEvidence evidence = reign.prestigeWars ?? ReadPrestigeWars(reign);
        reign.prestigeWars = evidence;
        evidence.populationPoints = reign.prestigePopulationPoints;
        evidence.territoryPoints = reign.prestigeTerritoryPoints;
        return evidence;
    }

    private static PrestigeEvidence ReadPrestigeWars(ReignRecord reign)
    {
        var evidence = new PrestigeEvidence();
        if (reign.warIds?.Count > 0)
        {
            long kingdomId = -1;
            if (_actorReigns.TryGetValue(reign.toId, out var entries))
                foreach (var entry in entries)
                    if (ReferenceEquals(entry.record, reign)) { kingdomId = entry.kingdomId; break; }
            var seen = new HashSet<long>();
            foreach (long id in reign.warIds)
            {
                if (!seen.Add(id)) continue;
                WarParticipantRecord participant = id < 0 ? null : FindWar(id)?.ParticipantOf(kingdomId);
                if (participant == null || !participant.credited || !participant.settled || reign.reignId < 0 ||
                    participant.reignId != reign.reignId || participant.actorId != reign.toId)
                {
                    evidence.warsIncomplete = true;
                    continue;
                }
                if (participant.outcome == WAR_WON) evidence.wins++;
                else if (participant.outcome == WAR_LOST)
                {
                    evidence.losses++;
                    if (participant.capitalLost == true) evidence.capitalLosses++;
                    if (!participant.capitalLost.HasValue) evidence.warsIncomplete = true;
                }
                else if (participant.outcome != WAR_PEACE) evidence.warsIncomplete = true;
            }
        }
        evidence.warsIncomplete |= evidence.wins != reign.warWon || evidence.losses != reign.warLost;
        return evidence;
    }

    private static void CapturePrestigeCities(Kingdom kingdom, PrestigeBaseline baseline, int cities, int land)
    {
        if (land <= 0) baseline.zoneIds = null;
        try
        {
            foreach (City city in kingdom.getCities())
            {
                if (city?.data == null || city.isRekt() || city.kingdom != kingdom || city.getID() < 0) continue;
                baseline.cities.Add(new PrestigeCity { id = city.getID(), initial = city.getPopulationPeople() });
            }
            if (cities <= 0 || baseline.cities.Count != cities) baseline.cities = null;
        }
        catch (Exception error)
        {
            baseline.cities = null;
            ModClass.LogWarning("[CN_Prestige] 即位人口失载：" + error.Message);
        }
    }

    private static void RemovePrestigeCity(long kingdomId, long cityId)
    {
        if (!TryGet(kingdomId, out var ledger) || ledger.records.Count == 0) return;
        ReignRecord reign = ledger.records[ledger.records.Count - 1];
        var cities = reign?.prestigeBaseline?.cities;
        if (cities != null && cities.RemoveAll(city => city.id == cityId) > 0)
            reign.prestigePopulationPoints = PopulationPoints(cities);
    }

    internal static bool ObservePrestige(Kingdom kingdom, int year)
    {
        if (ReadOnly || !WorldReady || !TryGetReigningRecord(kingdom, out ReignRecord reign)) return false;
        PrestigeBaseline baseline = reign.prestigeBaseline;
        if (baseline == null || year <= baseline.lastYear || year <= reign.year) return false;
        int? population = SamplePrestigeCities(kingdom, baseline, year);
        int? territory = TerritoryPoints(kingdom, baseline.zoneIds);
        bool changed = population != reign.prestigePopulationPoints || territory != reign.prestigeTerritoryPoints;
        reign.prestigePopulationPoints = population;
        reign.prestigeTerritoryPoints = territory;
        baseline.lastYear = year;
        MarkDynastyPhaseDirty();
        return changed;
    }

    private static int? SamplePrestigeCities(Kingdom kingdom, PrestigeBaseline baseline, int year)
    {
        var cities = baseline.cities;
        if (cities == null) return null;
        for (int index = cities.Count - 1; index >= 0; index--)
        {
            PrestigeCity sample = cities[index];
            if (year != baseline.lastYear + 1) sample.samples = new[] { -1, -1, -1, -1, -1 };
            int slot = year % sample.samples.Length;
            sample.samples[slot] = -1;
            if (World.world?.cities == null) continue;
            City city = World.world.cities.get(sample.id);
            if (city?.data == null || city.isRekt() || city.kingdom != kingdom)
            {
                cities.RemoveAt(index);
                continue;
            }
            try { sample.samples[slot] = city.getPopulationPeople(); }
            catch (Exception error) { ModClass.LogWarning("[CN_Prestige] 年度人口失载：" + error.Message); }
        }
        return PopulationPoints(cities);
    }

    private static int? PopulationPoints(List<PrestigeCity> cities)
    {
        if (cities.Count == 0) return null;
        long initial = 0;
        long[] totals = new long[5];
        foreach (PrestigeCity city in cities)
        {
            if (city.initial < 0) return null;
            initial += city.initial;
            for (int slot = 0; slot < totals.Length; slot++)
            {
                if (city.samples[slot] < 0) return null;
                totals[slot] += city.samples[slot];
            }
        }
        if (initial == 0) return null;
        long lowest = totals[0];
        foreach (long total in totals) lowest = Math.Min(lowest, total);
        long delta = lowest - initial;
        return (int)(delta >= 0 ? delta * 5 / initial * 4 : delta * 10 / initial * 2);
    }

    private static int? TerritoryPoints(Kingdom kingdom, List<int> ids)
    {
        var calculator = World.world?.zone_calculator;
        if (ids == null || ids.Count == 0 || calculator?.zones == null) return null;
        int lost = 0;
        foreach (int id in ids)
        {
            if (id < 0 || id >= calculator.zones.Count) return null;
            TileZone zone = calculator.getZoneByID(id);
            if (zone == null) return null;
            if (zone.city?.kingdom != kingdom || zone.tiles_with_ground <= 0) lost++;
        }
        return -(lost * 10 / ids.Count) * 3;
    }
}
