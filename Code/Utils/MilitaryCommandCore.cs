using System;
using Chinese_Name.constants;

namespace Chinese_Name.utils;

/// <summary>宪法 2.11.7：三项独立倍率增量，同一时刻只取一档。</summary>
internal readonly struct MilitaryCommandBonus
{
    internal readonly float Damage;
    internal readonly float Health;
    internal readonly float Speed;

    internal MilitaryCommandBonus(float damage, float health, float speed)
    {
        Damage = damage;
        Health = health;
        Speed = speed;
    }
}

internal static class MilitaryCommandCore
{
    internal static int GetTier(float warfare, bool hegemon) => hegemon
        ? Math.Max(GetWarfareTier(warfare), LineageRules.MILITARY_COMMAND_HEGEMON_MIN_TIER)
        : GetWarfareTier(warfare);

    internal static int GetWarfareTier(float warfare)
    {
        if (float.IsNaN(warfare) || float.IsInfinity(warfare)) return 0;
        int[] thresholds = LineageRules.ABILITY_TIER_THRESHOLDS;
        for (int i = thresholds.Length - 1; i >= 0; i--)
            if (warfare >= thresholds[i]) return i + 1;
        return 0;
    }

    internal static MilitaryCommandBonus GetBonus(int tier)
    {
        if (!ValidTier(tier)) return default;
        return new MilitaryCommandBonus(LineageRules.MILITARY_COMMAND_DAMAGE[tier],
            LineageRules.MILITARY_COMMAND_HEALTH[tier], LineageRules.MILITARY_COMMAND_SPEED[tier]);
    }

    internal static int GetSovereignArmor(int tier) =>
        ValidTier(tier) ? LineageRules.SOVEREIGN_ARMOR[tier] : 0;

    internal static float GetSovereignMovement(int tier) =>
        ValidTier(tier) ? LineageRules.SOVEREIGN_MOVEMENT[tier] : 0f;

    private static bool ValidTier(int tier) => tier > 0 && tier <= LineageRules.ABILITY_TIER_THRESHOLDS.Length;
}
