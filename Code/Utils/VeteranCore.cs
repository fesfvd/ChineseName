namespace Chinese_Name.utils;

internal readonly struct VeteranProgress
{
    internal readonly int FirstObservedYear;
    internal readonly int CompletedYears;

    internal readonly int ServiceYears;
    internal readonly int Tier;

    internal VeteranProgress(int firstObservedYear, int completedYears, int serviceYears, int legacyTier)
    {
        FirstObservedYear = firstObservedYear;
        CompletedYears = completedYears;
        ServiceYears = serviceYears;
        Tier = System.Math.Max(legacyTier, VeteranCore.GetTier(serviceYears));
    }

    internal static VeteranProgress Unknown => new VeteranProgress(-1, 0, -1, 0);
}

internal static class VeteranCore
{
    // Date.getRawDate：每月 5 游戏秒，每年 12 个月。
    internal const double YearDuration = 60d;

    internal static int GetTier(int serviceYears)
    {
        if (serviceYears >= 5) return 3;
        if (serviceYears >= 3) return 2;
        return serviceYears >= 1 ? 1 : 0;
    }

    internal static float DamageBonus(int tier) => tier * 0.03f;
    internal static float SpeedBonus(int tier) => tier * 0.03f;
    internal static int ArmorBonus(int tier) => tier * 2;
}
