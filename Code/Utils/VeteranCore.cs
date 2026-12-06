namespace Chinese_Name.utils;

internal readonly struct VeteranProgress
{
    internal readonly int FirstObservedYear;
    internal readonly int CompletedYears;

    internal VeteranProgress(int firstObservedYear, int completedYears)
    {
        FirstObservedYear = firstObservedYear;
        CompletedYears = completedYears;
    }

    internal int Tier => VeteranCore.GetTier(CompletedYears);
    internal static VeteranProgress Unknown => new VeteranProgress(-1, 0);
}

internal static class VeteranCore
{
    internal static int GetTier(int completedYears)
    {
        if (completedYears >= 10) return 3;
        if (completedYears >= 5) return 2;
        return completedYears >= 2 ? 1 : 0;
    }

    internal static float DamageBonus(int tier) => tier * 0.03f;
    internal static float SpeedBonus(int tier) => tier * 0.03f;
    internal static int ArmorBonus(int tier) => tier * 2;
}
