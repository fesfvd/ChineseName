using System;
using System.Collections.Generic;

namespace Chinese_Name.utils;

internal static class WarLoyaltyCore
{
    internal const int VictoryYears = 12;
    internal const int MinimumVictory = 5;
    internal const int MaximumVictory = 30;

    internal readonly struct Loyalty
    {
        internal readonly int Victory;
        internal readonly bool VictoryKnown;
        internal readonly int? Pressure;

        internal Loyalty(int victory, bool victoryKnown, int? pressure)
        {
            Victory = victory;
            VictoryKnown = victoryKnown;
            Pressure = pressure;
        }
    }

    internal static int DecayVictory(int points, int age) =>
        age <= 2 ? points : Round(points * (VictoryYears - age) / 10d);

    internal static (int Points, double Cities, double EnemyWeight, double Difficulty) ScoreVictory(
        int netCities, long enemyCities, bool defended, double openingEnemyShare, double enemyShare,
        double friendlyShare, int enemySoldiers, int friendlySoldiers)
    {
        double cities = enemyCities > 0 ? Clamp(10d * netCities / enemyCities, 10d) : 0d;
        if (defended && netCities >= 0) cities = Math.Max(5d, cities);
        double enemyWeight = Clamp(25d * openingEnemyShare, 5d);
        double forceDifficulty = Clamp(5d * enemySoldiers / friendlySoldiers, 10d);
        double scaleDifficulty = Clamp(5d * enemyShare / friendlyShare, 10d);
        double difficulty = (forceDifficulty + scaleDifficulty) / 2d;
        return (Round(Clamp(MinimumVictory + cities + enemyWeight + difficulty, MaximumVictory)),
            cities, enemyWeight, difficulty);
    }

    private static double Clamp(double value, double max) => Math.Min(max, Math.Max(0d, value));
    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    internal static int? RemainingVictory(int? points, int startYear, int year, Func<int, int, int> decay)
    {
        long age = (long)year - startYear;
        if (startYear < 0 || age < 0 || age >= VictoryYears) return 0;
        if (points == null || points < MinimumVictory || points > MaximumVictory) return null;
        if (age <= 2) return points;
        return (decay ?? DecayVictory)(points.Value, (int)age);
    }

    internal static int? Pressure(bool? longFront, int? initial, int? casualties,
        int? netCities, int? friendlyAvailable, int? enemyAvailable)
    {
        bool? losses = initial > 0 && casualties.HasValue
            ? (long)casualties.Value * 4 >= initial.Value
            : initial == 0 ? false : (bool?)null;
        if (longFront == false || losses == false || netCities > 0 || friendlyAvailable > enemyAvailable)
            return 0;
        if (!longFront.HasValue || !losses.HasValue || !netCities.HasValue ||
            !friendlyAvailable.HasValue || !enemyAvailable.HasValue) return null;
        return -15;
    }

    internal static void NoteCity(IDictionary<long, int> changes, long id, bool gained)
    {
        // 同一座城重复通知不叠加，失而复得（或得而复失）回到起点。
        int sign = gained ? 1 : -1;
        if (!changes.TryGetValue(id, out int previous)) changes[id] = sign;
        else if (previous != sign) changes.Remove(id);
    }
}
