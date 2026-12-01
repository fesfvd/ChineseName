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
    internal static int GetTier(float warfare)
    {
        if (float.IsNaN(warfare) || float.IsInfinity(warfare) || warfare < 10f) return 0;
        if (warfare < 20f) return 1;
        return warfare < 40f ? 2 : 3;
    }

    internal static MilitaryCommandBonus GetBonus(int tier)
    {
        switch (tier)
        {
            case 1: return new MilitaryCommandBonus(0.10f, 0.12f, 0f);
            case 2: return new MilitaryCommandBonus(0.20f, 0.25f, 0f);
            case 3: return new MilitaryCommandBonus(0.35f, 0.40f, 0.20f);
            default: return default;
        }
    }
}
