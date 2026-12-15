using System;
using Chinese_Name.constants;

namespace Chinese_Name.utils;

internal static class RealmCapacityCore
{
    internal static double ManagementMultiplier(float finalStewardship)
    {
        int tier = 0;
        while (tier < LineageRules.REALM_CAPACITY_THRESHOLDS.Length &&
            finalStewardship >= LineageRules.REALM_CAPACITY_THRESHOLDS[tier])
            tier++;
        return LineageRules.REALM_CAPACITY_MULTIPLIERS[tier];
    }

    internal static bool TrySplit(float stewardship, float otherCities, float finalCities,
        out int otherCapacity, out int managementCapacity)
    {
        otherCapacity = 0;
        managementCapacity = 0;
        // Actor.updateStats adds this after the first normalize. The current assets
        // do not normalize cities or register any modifier that multiplies it.
        int managementCities = (int)stewardship / 6 + 1;
        if (finalCities != otherCities + managementCities) return false;

        // Kingdom.getMaxCities truncates the actor's combined cities. Preserve that
        // boundary by taking the difference between the two truncated values.
        otherCapacity = (int)otherCities;
        managementCapacity = (int)finalCities - otherCapacity;
        return true;
    }

    internal static int EffectiveCapacity(int speciesCapacity, int otherCapacity, int managementCapacity,
        double managementMultiplier)
    {
        if (!(managementMultiplier >= 1d && managementMultiplier <= 2d))
            throw new ArgumentOutOfRangeException(nameof(managementMultiplier));

        return Math.Max(1, speciesCapacity + otherCapacity + (int)(managementCapacity * managementMultiplier));
    }

    internal static int OverCapacityLoyalty(int actualCities, int effectiveCapacity, bool isCapital)
    {
        if (isCapital) return 0;

        double excess = Math.Max(0d, actualCities / (double)Math.Max(1, effectiveCapacity) - 1d);
        double penalty = Math.Min(100d, 80d * excess + 40d * excess * excess);
        return -(int)Math.Round(penalty, MidpointRounding.AwayFromZero);
    }
}
