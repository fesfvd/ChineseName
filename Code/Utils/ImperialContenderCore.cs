namespace Chinese_Name.utils;

using System;
using System.Collections.Generic;
using Chinese_Name.constants;

internal sealed class ImperialContender
{
    internal long Id, Land, Power = -1;
    internal int Rank;
    internal string Block;
    internal bool Candidate, HasSoldiers;
}

internal sealed class ImperialContestSnapshot
{
    internal int Year;
    internal long EmperorId = -1;
    internal long SettledLand;
    internal ImperialContender Baseline;
    internal readonly List<ImperialContender> Ranking = new();
    internal readonly Dictionary<long, ImperialContender> ById = new();
    internal string Block;
    internal bool ContestedVacancy;

    internal ImperialContender Find(long id) => ById.TryGetValue(id, out var entry) ? entry : null;

    internal float? LandShare(long id) => SettledLand > 0 && Find(id) is ImperialContender country
        ? (float)country.Land / SettledLand : null;
}

internal static class ImperialContenderCore
{
    internal static long Target(ImperialContestSnapshot ranking, long actorCountry, int year)
    {
        if (ranking == null || ranking.Year != year || ranking.Block != null) return -1;
        var entry = ranking.Find(actorCountry);
        if (entry == null || !entry.Candidate || entry.Block != null) return -1;
        if (ranking.EmperorId >= 0) return ranking.EmperorId;
        return ranking.ContestedVacancy && entry == ranking.Baseline ? ranking.Ranking[1].Id : -1;
    }

    internal static bool WillConsider(long ruler, long target, int year, int tier, bool ambitious, bool cautious, bool peaceful)
    {
        int willingness = 15 + 2 * tier + (ambitious ? 10 : 0);
        if (cautious) willingness /= 2;
        if (peaceful) willingness /= 3;
        return AnnualRoll(ruler, target, year) < willingness;
    }

    internal static int AnnualRoll(long ruler, long target, int year)
    {
        unchecked
        {
            ulong sample = ((ulong)ruler * 0x9E3779B97F4A7C15UL) ^ ((ulong)target * 0xBF58476D1CE4E5B9UL) ^ (uint)year;
            sample = (sample ^ (sample >> 30)) * 0xBF58476D1CE4E5B9UL;
            sample = (sample ^ (sample >> 27)) * 0x94D049BB133111EBUL;
            return (int)((sample ^ (sample >> 31)) % 100);
        }
    }

    internal static ImperialContestSnapshot Rank(int year, long emperorId, List<ImperialContender> entries,
        bool known, bool hasMilitary)
    {
        var result = new ImperialContestSnapshot { Year = year, EmperorId = emperorId };
        long settledLand = 0;
        result.Ranking.AddRange(entries);
        foreach (ImperialContender entry in entries)
        {
            result.ById.Add(entry.Id, entry);
            settledLand += entry.Land;
            known &= entry.Power >= 0;
        }
        result.Ranking.Sort((a, b) =>
        {
            int power = b.Power.CompareTo(a.Power);
            return power == 0 ? a.Id.CompareTo(b.Id) : power;
        });
        result.Baseline = emperorId >= 0 ? result.Find(emperorId) :
            result.Ranking.Count > 0 ? result.Ranking[0] : null;
        if (!known || result.Baseline == null || result.Baseline.Power <= 0)
        {
            result.Block = "power_unknown";
            return result;
        }

        result.SettledLand = settledLand;
        result.ContestedVacancy = emperorId < 0 && result.Ranking.Count > 1 &&
            ReachesThreshold(result.Ranking[1].Power, result.Baseline.Power);
        if (emperorId < 0 && !result.ContestedVacancy && (settledLand <= 0 ||
            result.Baseline.Land * 100 < settledLand * LineageRules.IMPERIAL_SETTLED_LAND_PERCENT))
            result.Block = "land_short";
        int candidates = 0;
        for (int i = 0; i < result.Ranking.Count; i++)
        {
            ImperialContender entry = result.Ranking[i];
            entry.Rank = i + 1;
            if (entry.Id == emperorId) continue;
            if (!ReachesThreshold(entry.Power, result.Baseline.Power))
            {
                entry.Block ??= "below_half";
                continue;
            }
            if (emperorId >= 0 && entry.Block != null) continue;
            if (candidates >= LineageRules.IMPERIAL_MAX_CONTENDERS)
            {
                entry.Block ??= "rank_limit";
                continue;
            }
            candidates++;
            entry.Candidate = entry.Block == null;
        }
        if (!hasMilitary && (emperorId >= 0 || result.ContestedVacancy)) result.Block = "no_military";
        return result;
    }

    internal static bool ReachesThreshold(long challenger, long baseline) =>
        challenger * 100 >= baseline * LineageRules.IMPERIAL_CHALLENGE_PERCENT;

    internal static int ResolveVacancy(bool attackerAlive, bool defenderAlive, bool attackerHolds,
        bool defenderHolds, int attackerCities, int defenderCities)
    {
        if (!attackerAlive) return defenderAlive ? ImperialClaimCore.WarEmperor : 0;
        if (!defenderAlive) return ImperialClaimCore.WarChallenger;
        if (attackerHolds != defenderHolds) return attackerHolds ? ImperialClaimCore.WarChallenger : ImperialClaimCore.WarEmperor;
        if (attackerCities == defenderCities) return 0;
        return attackerCities > defenderCities ? ImperialClaimCore.WarChallenger : ImperialClaimCore.WarEmperor;
    }
}
