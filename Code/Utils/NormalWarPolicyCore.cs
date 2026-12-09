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

internal enum NormalWarPeaceDecision { Unknown, Continue, SeekPeace }

internal readonly struct NormalWarPeaceReading
{
    internal readonly NormalWarPeaceDecision Decision;
    internal readonly string Reason;
    internal readonly decimal ForceRatio;
    internal readonly decimal BaseBudget;
    internal readonly decimal MinBudget;
    internal readonly decimal MaxBudget;
    internal readonly decimal BurdenLower;
    internal readonly decimal? BurdenUpper;
    internal readonly decimal? ExchangeRatio;

    internal NormalWarPeaceReading(NormalWarPeaceDecision decision, string reason, decimal forceRatio,
        decimal baseBudget, decimal minBudget, decimal maxBudget, decimal burdenLower,
        decimal? burdenUpper, decimal? exchangeRatio)
    {
        Decision = decision; Reason = reason; ForceRatio = forceRatio; BaseBudget = baseBudget;
        MinBudget = minBudget; MaxBudget = maxBudget; BurdenLower = burdenLower;
        BurdenUpper = burdenUpper; ExchangeRatio = exchangeRatio;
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
    internal const decimal PeaceBudgetRatio = 0.04m;
    internal const decimal PeaceBudgetFloor = 0.02m;
    internal const decimal PeaceBudgetCeiling = 0.12m;

    internal static NormalWarPeaceReading EvaluatePeace(bool targetConquered, long? attackers,
        long? defenders, long? ownWarLosses, long? enemyWarLosses, long? roundLosses,
        long? population, bool exchangeUnknown = false, bool burdenUnknown = false)
    {
        if (targetConquered) return new NormalWarPeaceReading(NormalWarPeaceDecision.SeekPeace,
            "original_target_conquered", 0m, 0m, 0m, 0m, 0m, 0m, null);
        if (!attackers.HasValue || !defenders.HasValue) return Unknown("missing_force_ratio");
        long f = Math.Max(0L, attackers.Value), e = Math.Max(0L, defenders.Value);
        if (f == 0 && e > 0) return Seek("no_force", 0m, 0m, 0m, 0m, 0m, null, null);
        if (f == 0 && e == 0) return Unknown("zero_force_both");
        if (!population.HasValue || population <= 0) return Unknown("missing_population");
        if (!roundLosses.HasValue) return Unknown("missing_round_losses");
        decimal ratio = e == 0 ? decimal.MaxValue : f / (decimal)e;
        decimal baseBudget = ratio == decimal.MaxValue
            ? PeaceBudgetCeiling : Math.Clamp(PeaceBudgetRatio * ratio, PeaceBudgetFloor, PeaceBudgetCeiling);
        decimal minBudget = baseBudget / 2m;
        decimal maxBudget = baseBudget;
        decimal burdenLower = Math.Max(0L, roundLosses.Value) / (decimal)population.Value;
        decimal? burdenUpper = burdenUnknown ? (decimal?)null : burdenLower;
        decimal? exchange = null;
        if (!exchangeUnknown && ownWarLosses.HasValue && enemyWarLosses.HasValue)
        {
            long own = Math.Max(0L, ownWarLosses.Value), enemy = Math.Max(0L, enemyWarLosses.Value);
            exchange = enemy == 0 ? (own == 0 ? 1m : 2m) : own / (decimal)enemy;
            decimal m = Math.Clamp(exchange.Value, 1m, 2m);
            minBudget = maxBudget = baseBudget / m;
        }
        if (burdenLower >= maxBudget)
            return Seek("burden_reached", ratio, baseBudget, minBudget, maxBudget, burdenLower, burdenUpper, exchange);
        if (burdenUpper.HasValue && burdenUpper.Value < minBudget)
            return Continue("burden_below_budget", ratio, baseBudget, minBudget, maxBudget, burdenLower, burdenUpper, exchange);
        return new NormalWarPeaceReading(NormalWarPeaceDecision.Unknown, "exchange_or_burden_unknown",
            ratio, baseBudget, minBudget, maxBudget, burdenLower, burdenUpper, exchange);
    }

    private static NormalWarPeaceReading Unknown(string reason) =>
        new NormalWarPeaceReading(NormalWarPeaceDecision.Unknown, reason, 0m, 0m, 0m, 0m, 0m, null, null);
    private static NormalWarPeaceReading Seek(string reason, decimal ratio, decimal baseBudget, decimal minBudget,
        decimal maxBudget, decimal burdenLower, decimal? burdenUpper, decimal? exchange) =>
        new NormalWarPeaceReading(NormalWarPeaceDecision.SeekPeace, reason, ratio, baseBudget, minBudget, maxBudget,
            burdenLower, burdenUpper, exchange);
    private static NormalWarPeaceReading Continue(string reason, decimal ratio, decimal baseBudget, decimal minBudget,
        decimal maxBudget, decimal burdenLower, decimal? burdenUpper, decimal? exchange) =>
        new NormalWarPeaceReading(NormalWarPeaceDecision.Continue, reason, ratio, baseBudget, minBudget, maxBudget,
            burdenLower, burdenUpper, exchange);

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
