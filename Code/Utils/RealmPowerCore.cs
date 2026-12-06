using System;

namespace Chinese_Name.utils;

internal readonly struct RealmPowerFacts
{
    internal readonly long Land;
    internal readonly long WorldLand;
    internal readonly long Population;
    internal readonly long WorldPopulation;
    internal readonly decimal MilitaryStrength;
    internal readonly decimal WorldMilitaryStrength;
    internal readonly bool MilitaryKnown;

    internal RealmPowerFacts(long land, long worldLand, long population, long worldPopulation,
        decimal militaryStrength, decimal worldMilitaryStrength, bool militaryKnown)
    {
        Land = land;
        WorldLand = worldLand;
        Population = population;
        WorldPopulation = worldPopulation;
        MilitaryStrength = militaryStrength;
        WorldMilitaryStrength = worldMilitaryStrength;
        MilitaryKnown = militaryKnown;
    }
}

internal readonly struct RealmPowerSnapshot
{
    internal const long Scale = 1_000_000;
    internal readonly bool Known;
    internal readonly long LandMillionths;
    internal readonly long PopulationMillionths;
    internal readonly long MilitaryMillionths;
    // 36*L + 24*P + 40*M, where each component is already in millionths.
    // Keeping the weighted numerator avoids a second rounding step when comparing kingdoms.
    internal readonly long CompositeMillionths;

    internal RealmPowerSnapshot(bool known, long landMillionths, long populationMillionths,
        long militaryMillionths, long compositeMillionths)
    {
        Known = known;
        LandMillionths = landMillionths;
        PopulationMillionths = populationMillionths;
        MilitaryMillionths = militaryMillionths;
        CompositeMillionths = compositeMillionths;
    }
}

internal static class RealmPowerCore
{
    internal static bool TrySoldier(int damage, decimal damageRange, int maxHealth, decimal attackSpeed,
        decimal critChance, decimal critMultiplier, decimal armorPercent, out decimal strength)
    {
        int safeDamage = Math.Max(0, damage);
        decimal safeRange = Math.Max(0m, damageRange);
        int safeHealth = Math.Max(0, maxHealth);
        decimal speed = Math.Max(0m, attackSpeed);
        decimal chance = Math.Max(0m, Math.Min(1m, critChance));
        decimal multiplier = Math.Max(1m, critMultiplier);
        decimal armor = Math.Max(0m, Math.Min(99m, armorPercent));

        decimal averageDamage = safeDamage * (1m + safeRange) / 2m;
        decimal expectedCrit = 1m + chance * (multiplier - 1m);
        decimal damagePerSecond = averageDamage * speed * expectedCrit;
        decimal effectiveHealth = safeHealth / Math.Max(0.01m, 1m - armor / 100m);
        double product = (double)(damagePerSecond * effectiveHealth);
        if (double.IsNaN(product) || double.IsInfinity(product) || product < 0d)
        {
            strength = 0m;
            return false;
        }

        strength = (decimal)Math.Sqrt(product);
        return true;
    }

    internal static RealmPowerSnapshot Compute(RealmPowerFacts facts)
    {
        if (!Ratio(facts.Land, facts.WorldLand, out long land) ||
            !Ratio(facts.Population, facts.WorldPopulation, out long population) ||
            !facts.MilitaryKnown || facts.MilitaryStrength < 0m || facts.WorldMilitaryStrength < 0m)
            return Unknown;

        long military;
        if (facts.WorldMilitaryStrength == 0m)
        {
            if (facts.MilitaryStrength != 0m) return Unknown;
            military = 0;
        }
        else
        {
            if (!Ratio(facts.MilitaryStrength, facts.WorldMilitaryStrength, out military)) return Unknown;
        }

        long composite = checked(36L * land + 24L * population + 40L * military);
        return new RealmPowerSnapshot(true, land, population, military, composite);
    }

    internal static RestorationPowerRelation Compare(RealmPowerSnapshot first, RealmPowerSnapshot second)
    {
        if (!first.Known || !second.Known) return RestorationPowerRelation.Unknown;
        if (first.CompositeMillionths == second.CompositeMillionths) return RestorationPowerRelation.Tie;
        return first.CompositeMillionths > second.CompositeMillionths
            ? RestorationPowerRelation.FirstStronger : RestorationPowerRelation.SecondStronger;
    }

    internal static RestorationPowerBand BandOf(long strongerMillionths, long weakerMillionths)
    {
        if (strongerMillionths < 0 || weakerMillionths < 0) return RestorationPowerBand.Unknown;
        if (strongerMillionths == weakerMillionths) return RestorationPowerBand.Tie;
        if (weakerMillionths == 0) return RestorationPowerBand.AtLeast200;

        decimal strong = strongerMillionths;
        decimal weak = weakerMillionths;
        if (100m * strong < 115m * weak) return RestorationPowerBand.Under115;
        if (2m * strong < 3m * weak) return RestorationPowerBand.From115To150;
        if (strong < 2m * weak) return RestorationPowerBand.From150To200;
        return RestorationPowerBand.AtLeast200;
    }

    private static RealmPowerSnapshot Unknown => new RealmPowerSnapshot(false, -1, -1, -1, -1);

    private static bool Ratio(long numerator, long denominator, out long millionths)
    {
        millionths = -1;
        if (numerator < 0 || denominator <= 0 || numerator > denominator) return false;
        millionths = RoundRatio((decimal)numerator * RealmPowerSnapshot.Scale, denominator);
        return true;
    }

    private static bool Ratio(decimal numerator, decimal denominator, out long millionths)
    {
        millionths = -1;
        if (numerator < 0m || denominator <= 0m || numerator > denominator) return false;
        millionths = RoundRatio(numerator * RealmPowerSnapshot.Scale, denominator);
        return true;
    }

    private static long RoundRatio(decimal numerator, decimal denominator) =>
        (long)decimal.Round(numerator / denominator, 0, MidpointRounding.AwayFromZero);
}
