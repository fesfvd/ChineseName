using System;

namespace Chinese_Name.utils;

/// <summary>都尉择优输入；不引用游戏对象（宪法 2.11）。</summary>
internal readonly struct MilitaryOfficerCandidate
{
    internal readonly long Id;
    internal readonly float Warfare;
    internal readonly double CombatPower;

    internal MilitaryOfficerCandidate(long id, float warfare, double combatPower)
    {
        Id = id;
        Warfare = warfare;
        CombatPower = combatPower;
    }
}

internal static class MilitaryOfficerCore
{
    internal const long None = -1;
    internal const int ReviewYears = 10;

    /// <summary>负值表示 a 更优；同才具留现任，空缺同分按稳定 ID。</summary>
    internal static int Compare(MilitaryOfficerCandidate a, MilitaryOfficerCandidate b,
        long incumbentId = None, long aDistance = 0, long bDistance = 0)
    {
        bool aValid = IsValid(a);
        bool bValid = IsValid(b);
        if (!aValid || !bValid) return aValid ? -1 : bValid ? 1 : 0;

        int result = b.Warfare.CompareTo(a.Warfare);
        if (result != 0) return result;
        result = aDistance.CompareTo(bDistance);
        if (result != 0) return result;
        result = b.CombatPower.CompareTo(a.CombatPower);
        if (result != 0) return result;
        bool aIncumbent = a.Id == incumbentId;
        bool bIncumbent = b.Id == incumbentId;
        if (aIncumbent != bIncumbent) return aIncumbent ? -1 : 1;
        return a.Id.CompareTo(b.Id);
    }

    private static bool IsValid(MilitaryOfficerCandidate candidate)
    {
        return candidate.Id > 0 && candidate.Warfare >= 0 &&
               !float.IsNaN(candidate.Warfare) && !float.IsInfinity(candidate.Warfare) &&
               candidate.CombatPower >= 0 && !double.IsNaN(candidate.CombatPower) &&
               !double.IsInfinity(candidate.CombatPower);
    }

    /// <summary>
    /// 平均物理 DPS × 有效生命，仅作同统率排序，不冒充实战胜率。
    /// 原版攻速为每秒次数、护甲上限 99，生命、伤害与暴击倍率取整；不用剩余血量。
    /// </summary>
    internal static double CombatPower(float maxHealth, float damage, float attackSpeed,
        float armor, float criticalChance, float criticalMultiplier, float damageRange = 1f)
    {
        double health = Math.Truncate(NonNegative(maxHealth));
        double averageDamage = Math.Truncate(NonNegative(damage)) * (1 + NonNegative(damageRange)) / 2;
        double speed = NonNegative(attackSpeed);
        double chance = Math.Min(1, NonNegative(criticalChance));
        double multiplier = Math.Max(1, Math.Truncate(NonNegative(criticalMultiplier)));
        double reduction = Math.Max(0.01, 1 - Math.Min(99, NonNegative(armor)) / 100);
        return health * averageDamage * speed * (1 + chance * (multiplier - 1)) / reduction;
    }

    private static double NonNegative(float value)
    {
        return float.IsNaN(value) || float.IsInfinity(value) || value < 0 ? 0 : value;
    }
}
