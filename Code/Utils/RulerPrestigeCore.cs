using System;
using Chinese_Name.constants;

namespace Chinese_Name.utils;

/// <summary>宪法 5.10 的当任年资与个人威望。</summary>
internal static class RulerPrestigeCore
{
    internal static int ReignYears(int accessionYear, int observedYear) =>
        accessionYear >= 0 && observedYear >= accessionYear ? observedYear - accessionYear : -1;

    // 即位年为御极第一年。威望的年资分则只取完整年数。
    internal static bool IsLongReign(int reignYears) => reignYears >= 39;

    internal static int Score(int reignYears, bool? adult, double age, double effectiveLifespan, bool immortal,
        float stewardship = 0, float warfare = 0, float intelligence = 0)
    {
        int ability = AbilityScore(stewardship) + AbilityScore(warfare) + AbilityScore(intelligence);
        if (adult == false) return ability;
        int tenure = Math.Max(0, Math.Min(reignYears / 2, 20));
        if (adult != true || immortal || !(age >= 0) || double.IsInfinity(age) ||
            !(effectiveLifespan > 0) || double.IsInfinity(effectiveLifespan)) return tenure + ability;
        return tenure + ability + (age / effectiveLifespan < 0.40 ? 2 : 5);
    }

    internal static int AbilityScore(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value)) return 0;
        int score = 0;
        foreach (int threshold in LineageRules.ABILITY_TIER_THRESHOLDS)
        {
            if (value < threshold) break;
            score++;
        }
        return score;
    }

    internal static int Governance(float diplomacy, float stewardship)
    {
        double total = (double)diplomacy + stewardship;
        if (double.IsNaN(total) || double.IsInfinity(total)) return 0;
        return (int)Math.Round(Math.Max(0, Math.Min(LineageRules.RULER_GOVERNANCE_MAX, total)),
            MidpointRounding.AwayFromZero);
    }
}
