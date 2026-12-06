using System;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal static class SoldierStrength
{
    internal static bool TryRead(Actor actor, out decimal strength)
    {
        strength = 0;
        float damage = actor.stats["damage"];
        float health = actor.stats["health"];
        float range = actor.stats["damage_range"];
        float speed = actor.stats["attack_speed"];
        float armor = actor.stats["armor"];
        float chance = actor.stats["critical_chance"];
        float multiplier = actor.stats["critical_damage_multiplier"];
        if (!Finite(damage) || !Finite(health) || !Finite(range) || !Finite(speed) ||
            !Finite(armor) || !Finite(chance) || !Finite(multiplier) ||
            damage >= int.MaxValue || health >= int.MaxValue)
            return false;

        return RealmPowerCore.TrySoldier((int)Math.Max(0, damage), (decimal)range, (int)Math.Max(0, health),
            (decimal)speed, (decimal)chance, (decimal)multiplier, (decimal)armor, out strength);
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
