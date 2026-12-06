using System;

namespace Chinese_Name.utils;

internal readonly struct NormalWarPolicyReading
{
    internal readonly int Tier;
    internal readonly float SelectionWeight;
    internal readonly int Available;
    internal readonly int Required;
    internal readonly long EnemyStrength;
    internal readonly bool Eligible;
    internal readonly int Reserve;
    internal readonly int Committed;

    internal NormalWarPolicyReading(int tier, float selectionWeight, int available, int required, long enemyStrength,
        bool eligible, int reserve, int committed)
    {
        Tier = tier;
        SelectionWeight = selectionWeight;
        Available = available;
        Required = required;
        EnemyStrength = enemyStrength;
        Eligible = eligible;
        Reserve = reserve;
        Committed = committed;
    }
}

internal static class NormalWarPolicyCore
{
    internal const decimal ReserveRatio = 0.15m;
    internal const decimal SuperiorityRatio = 1.05m;
    internal const decimal LongPeaceBorderRatio = 0.90m;
    internal const int LongPeaceYears = 30;
    private const int BorderWarWarfare = 20;
    private const decimal DeliberateAdvantage = 1.20m;
    internal const int StalledYears = 8;

    internal static int Tier(float warfare)
    {
        if (float.IsNaN(warfare) || float.IsInfinity(warfare)) return 0;
        int tier = 0;
        foreach (int threshold in constants.LineageRules.ABILITY_TIER_THRESHOLDS)
        {
            if (warfare < threshold) break;
            tier++;
        }
        return tier;
    }

    internal static bool CanRelaxBorderWar(float warfare, bool riskTaking, bool hegemon) =>
        riskTaking || hegemon || (!float.IsInfinity(warfare) && warfare >= BorderWarWarfare);

    internal static float Weight(int tier, bool riskTaking = false, bool hegemon = false,
        bool deliberate = false, int available = 0, long enemyStrength = 0)
    {
        float ambition = hegemon ? 2f : riskTaking ? 1.5f : 1f;
        float caution = deliberate && enemyStrength > 0 && available < enemyStrength * DeliberateAdvantage
            ? 0.75f : 1f;
        return 1.5f * (tier switch
        {
            1 => 1.15f,
            2 => 1.45f,
            3 => 1.55f,
            4 => 1.85f,
            5 => 2.20f,
            _ => 1f
        }) * ambition * caution;
    }

    internal static bool PreferTarget(bool borders, long enemyStrength, float distance,
        bool otherBorders, long otherEnemyStrength, float otherDistance)
    {
        if (borders != otherBorders) return borders;
        if (enemyStrength != otherEnemyStrength) return enemyStrength < otherEnemyStrength;
        return distance < otherDistance;
    }

    internal static bool CanSeekPeace(bool targetConquered, bool newFront, int attackers, int defenders,
        int yearsWithoutCapture) =>
        targetConquered || newFront || attackers < defenders || yearsWithoutCapture >= StalledYears;

    internal static NormalWarPolicyReading Evaluate(int totalWarriors, int occupiedWarriors,
        int targetWarriors, int alliedWarriors, float warfare, int ordinaryPeaceYears, bool borders,
        bool riskTaking = false, bool hegemon = false, bool deliberate = false)
    {
        int total = Math.Max(0, totalWarriors);
        int occupied = Math.Max(0, Math.Min(total, occupiedWarriors));
        int target = Math.Max(0, targetWarriors);
        int allies = Math.Max(0, alliedWarriors);
        int reserve = (int)Math.Ceiling(total * ReserveRatio);
        int surplus = total - occupied - reserve;
        int available = Math.Max(0, surplus);
        int tier = Tier(warfare);
        decimal ratio = borders && ordinaryPeaceYears >= LongPeaceYears && CanRelaxBorderWar(warfare, riskTaking, hegemon)
            ? LongPeaceBorderRatio : SuperiorityRatio;
        long enemyStrength = (long)target + allies;
        decimal requiredForce = Math.Ceiling(enemyStrength * ratio);
        int required = (int)Math.Min(int.MaxValue, requiredForce);
        return new NormalWarPolicyReading(tier, Weight(tier, riskTaking, hegemon, deliberate, available, enemyStrength),
            available, required, enemyStrength,
            surplus >= 0 && available >= requiredForce, reserve, occupied);
    }
}
