using System;
using Chinese_Name.constants;

namespace Chinese_Name.utils;

internal readonly struct ReignPrestige
{
    internal readonly int Diplomacy, Stewardship, Warfare, Tenure, War, Recovery;
    internal readonly int? Age;
    internal int Balance => Diplomacy + Stewardship + Warfare + Tenure + (Age ?? 0) + War + Recovery;
    internal int Score => Math.Max(0, Balance);

    internal ReignPrestige(int years, bool? adult, double age, double lifespan, bool immortal,
        float diplomacy, float stewardship, float warfare, int wins, int losses, int capitalLosses,
        int? population, int? territory)
    {
        Diplomacy = RulerPrestigeCore.OpenAbility(diplomacy);
        Stewardship = RulerPrestigeCore.OpenAbility(stewardship);
        Warfare = RulerPrestigeCore.OpenAbility(warfare);
        Tenure = RulerPrestigeCore.Tenure(years, adult);
        Age = RulerPrestigeCore.AgePoints(adult, age, lifespan, immortal);
        War = 2 * wins - 3 * losses - 5 * capitalLosses;
        Recovery = Math.Max(0, population ?? 0) + Math.Min(territory ?? 0, Math.Min(0, population ?? 0));
    }
}

/// <summary>宪法 5.10 的当任年资与个人威望。</summary>
internal static class RulerPrestigeCore
{
    internal static int ReignYears(int accessionYear, int observedYear) =>
        accessionYear >= 0 && observedYear >= accessionYear ? observedYear - accessionYear : -1;

    // 即位年为御极第一年。威望的年资分则只取完整年数。
    internal static bool IsLongReign(int reignYears) => reignYears >= 39;

    internal static int Score(int reignYears, bool? adult, double age, double effectiveLifespan, bool immortal,
        float diplomacy = 0, float stewardship = 0, float warfare = 0) =>
        new ReignPrestige(reignYears, adult, age, effectiveLifespan, immortal, diplomacy, stewardship,
            warfare, 0, 0, 0, null, null).Score;

    internal static int Influence(int prestige) => prestige <= 40 ? Math.Max(0, prestige) / 2 :
        prestige <= 80 ? 20 + (prestige - 40) / 4 : 30 + (prestige - 80) / 8;

    internal static int Tenure(int years, bool? adult) => adult == false ? 0 : Math.Max(0, Math.Min(years / 2, 20));

    internal static int? AgePoints(bool? adult, double age, double effectiveLifespan, bool immortal)
    {
        if (adult == false) return 0;
        if (adult != true || immortal || !(age >= 0) || double.IsInfinity(age) ||
            !(effectiveLifespan > 0) || double.IsInfinity(effectiveLifespan)) return null;
        return age / effectiveLifespan < 0.40 ? 2 : 5;
    }

    internal static int OpenAbility(float value) => AbilityScore(value) +
        (value >= 80 && !float.IsInfinity(value) ? (int)((value - 60) / 20) : 0);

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
