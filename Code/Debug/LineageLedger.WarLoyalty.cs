using System;
using System.Collections.Generic;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

internal sealed class WarLoyaltySide
{
    public long kingdomId = -1;
    public bool attacker;
    public int year = -1;
    public int currentFrontYear = -1;
    public int? zones;
    public int? population;
    public int? openingCities;
    public long? observedWorldZones;
    public long? observedWorldPopulation;
    public HashSet<long> observedCombatants;
    public bool combatAttributionUnknown;
    public Dictionary<long, List<long>> soldiersByArmy;
    public Dictionary<long, List<long>> availableByArmy;
    public HashSet<long> combatants = new HashSet<long>();
    public HashSet<long> losses = new HashSet<long>();
    public Dictionary<long, int> cities = new Dictionary<long, int>();
    public bool cityAttributionUnknown;
    public bool casualtyAttributionUnknown;
}

internal sealed class WarLoyaltyVictory
{
    public long kingdomId = -1;
    public int dynasty = -1;
    public int year = -1;
    public int? points;
    public int? netCities;
    public int? combatants;
    public int? losses;
    public int? scoreVersion;
    public long? enemyOpeningCities;
    public double? friendlyWorldShare;
    public double? enemyWorldShare;
    public double? enemyDeployedWorldShare;
    public int? friendlyDeployed;
    public int? enemyDeployed;
    public double? cityPoints;
    public double? enemyWeightPoints;
    public double? difficultyPoints;
}

internal sealed class WarLoyaltyWar
{
    public long warId = -1;
    public int? combatEvidenceVersion;
    public long? openingAttacker;
    public long? openingDefender;
    public int? worldZones;
    public int? worldPopulation;
    public List<WarLoyaltySide> sides = new List<WarLoyaltySide>();
    public List<WarLoyaltyVictory> victories = new List<WarLoyaltyVictory>();
}

internal sealed class WarLoyaltyRound
{
    public long kingdomId = -1;
    public int year = -1;
    public HashSet<long> initialSoldiers;
    public HashSet<long> losses = new HashSet<long>();
    public Dictionary<long, int> cities = new Dictionary<long, int>();
    public bool complete;
    public bool citiesUnknown;
    public bool lossesUnknown;
    // 普通外战议和成本：首次连续外战入轮人口基准。旧档缺失时由一次观测段补齐。
    public int? peacePopulation;
    public int peaceBasisYear = -1;
    public int peaceLossOffset;
    public bool peaceObservedSegment;
}

internal static partial class LineageLedger
{
    private static readonly Dictionary<long, WarLoyaltyWar> WarLoyaltyWars = new Dictionary<long, WarLoyaltyWar>();
    private static readonly Dictionary<long, WarLoyaltyRound> WarLoyaltyRounds = new Dictionary<long, WarLoyaltyRound>();
    private static readonly Dictionary<long, List<WarLoyaltyVictory>> WarLoyaltyVictories =
        new Dictionary<long, List<WarLoyaltyVictory>>();

    internal static void ClearWarLoyalty()
    {
        WarLoyaltyWars.Clear();
        WarLoyaltyRounds.Clear();
        WarLoyaltyVictories.Clear();
    }

    internal static void RestoreWarLoyalty(List<WarLoyaltyWar> wars, List<WarLoyaltyRound> rounds)
    {
        ClearWarLoyalty();
        if (wars != null)
            foreach (WarLoyaltyWar war in wars)
            {
                if (war == null || war.warId < 0 || WarLoyaltyWars.ContainsKey(war.warId)) continue;
                WarLoyaltyWars.Add(war.warId, war);
                foreach (WarLoyaltyVictory victory in war.victories)
                    if (victory != null) IndexWarLoyaltyVictory(victory);
            }
        if (rounds != null)
            foreach (WarLoyaltyRound round in rounds)
                if (round != null && round.kingdomId >= 0) WarLoyaltyRounds[round.kingdomId] = round;
    }

    internal static List<WarLoyaltyWar> SnapshotWarLoyaltyWars() => new List<WarLoyaltyWar>(WarLoyaltyWars.Values);
    internal static List<WarLoyaltyRound> SnapshotWarLoyaltyRounds() => new List<WarLoyaltyRound>(WarLoyaltyRounds.Values);
    internal static WarLoyaltyWar ReadWarLoyaltyFacts(long warId) =>
        WarLoyaltyWars.TryGetValue(warId, out WarLoyaltyWar war) ? war : null;
    internal static WarLoyaltyRound ReadWarLoyaltyRound(long id) =>
        WarLoyaltyRounds.TryGetValue(id, out WarLoyaltyRound round) ? round : null;

    internal static bool TryReadPeaceCost(long id, out long losses, out int population,
        out bool burdenUnknown, out int basisYear)
    {
        losses = 0;
        population = 0;
        burdenUnknown = true;
        basisYear = -1;
        if (!WarLoyaltyRounds.TryGetValue(id, out WarLoyaltyRound round) ||
            !round.peacePopulation.HasValue || round.peacePopulation.Value <= 0) return false;
        losses = Math.Max(0, round.losses.Count - round.peaceLossOffset);
        population = round.peacePopulation.Value;
        burdenUnknown = round.lossesUnknown || round.peaceObservedSegment;
        basisYear = round.peaceBasisYear;
        return true;
    }

    internal static WarLoyaltyWar RememberWarLoyaltyFacts(WarLoyaltyWar war)
    {
        if (WarLoyaltyWars.TryGetValue(war.warId, out WarLoyaltyWar existing)) return existing;
        WarLoyaltyWars.Add(war.warId, war);
        return war;
    }

    internal static void RememberWarLoyaltyRound(WarLoyaltyRound round) => WarLoyaltyRounds[round.kingdomId] = round;
    internal static void EndWarLoyaltyRound(long id) => WarLoyaltyRounds.Remove(id);

    internal static int WarLoyaltyDynasty(long id) =>
        _countries.TryGetValue(id, out CountryRecord country) && !country.HasEnded()
            ? country.Current()?.index ?? -1 : -1;

    internal static bool RecordWarLoyaltyVictory(WarLoyaltyWar war, WarLoyaltyVictory victory)
    {
        // 一国一战只有一次正式结局，包括改朝后重复派发的回调。
        if (war.victories.Exists(item => item.kingdomId == victory.kingdomId)) return false;
        war.victories.Add(victory);
        IndexWarLoyaltyVictory(victory);
        return true;
    }

    private static void IndexWarLoyaltyVictory(WarLoyaltyVictory victory)
    {
        if (!WarLoyaltyVictories.TryGetValue(victory.kingdomId, out List<WarLoyaltyVictory> items))
            WarLoyaltyVictories[victory.kingdomId] = items = new List<WarLoyaltyVictory>();
        items.Add(victory);
    }

    internal static (int Points, bool Known) ReadWarLoyaltyVictory(long id, int dynasty, int year,
        Func<int, int, int> decay = null)
    {
        int best = 0;
        bool known = dynasty > 0;
        if (known && WarLoyaltyVictories.TryGetValue(id, out List<WarLoyaltyVictory> items))
            for (int i = items.Count - 1; i >= 0; i--)
            {
                WarLoyaltyVictory item = items[i];
                if (item.dynasty != dynasty && item.dynasty > 0) continue;
                int? remaining = WarLoyaltyCore.RemainingVictory(item.dynasty > 0 ? item.points : null, item.year, year, decay);
                if (remaining.HasValue) best = Math.Max(best, remaining.Value);
                else known = false;
            }
        return (best, known);
    }
}
