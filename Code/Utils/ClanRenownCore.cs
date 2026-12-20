using System;
using Chinese_Name.constants;

namespace Chinese_Name.utils;

internal struct ClanRenownWindow
{
    internal bool observed;
    internal int startYear;
    internal int baseRenown;
    internal int lastYear;
}

internal struct ClanRenownResult
{
    internal int renown;
    internal ClanRenownWindow window;
    internal string reason;
}

/// <summary>2.9 已定算术。活跃资格由调用方提供；本轮尚未接年度余额写入。</summary>
internal static class ClanRenownCore
{
    // 新制度档位独立于旧 PedigreeTierCore；旧峰值仍按旧制度回放。
    internal static int Tier(int renown, bool hasClan = true)
    {
        if (!hasClan) return 0;
        if (renown >= LineageRules.RENOWN_TIER_FIRST) return 5;
        if (renown >= LineageRules.RENOWN_TIER_HIGH) return 4;
        if (renown >= LineageRules.RENOWN_TIER_ESTABLISHED) return 3;
        if (renown >= LineageRules.RENOWN_TIER_NOTED) return 2;
        return 1;
    }

    internal static string TierTrait(int renown) => Tier(renown) switch
    {
        1 => TraitIds.TIER_HUMBLE,
        2 => TraitIds.TIER_NOTED,
        3 => TraitIds.TIER_MINISTER,
        4 => TraitIds.TIER_HIGH,
        5 => TraitIds.TIER_FIRST,
        _ => null
    };

    internal static int BranchSeed(int directParentRenown) => (int)Math.Min(
        LineageRules.RENOWN_BRANCH_CAP, (long)Math.Max(0, directParentRenown) *
        LineageRules.RENOWN_BRANCH_PERCENT / 100);

    /// <summary>每次输入一个完整年度。跳年、断证及首次观察只立新起点；重复调用保持原窗口。</summary>
    internal static ClanRenownResult Evaluate(ClanRenownWindow window, int year, int current,
        bool completeYear, bool active)
    {
        current = Math.Max(0, current);
        if (window.observed && year <= window.lastYear)
            return Result(current, window, "AlreadyObserved");
        if (!window.observed || !completeYear || (long)year != (long)window.lastYear + 1)
            return Result(current, Start(year, current), "ObservationStart");
        if (active) return Result(current, Start(year, current), "Active");
        window.lastYear = year;
        if ((long)year - window.startYear < LineageRules.RENOWN_QUIET_YEARS)
            return Result(current, window, "Quiet");
        int target = (int)((long)Math.Max(0, window.baseRenown) * LineageRules.RENOWN_RETAIN_PERCENT / 100);
        int settled = Math.Min(current, target);
        return Result(settled, Start(year, settled), "QuietDecayed");
    }

    private static ClanRenownWindow Start(int year, int renown) => new ClanRenownWindow
        { observed = true, startYear = year, lastYear = year, baseRenown = renown };

    private static ClanRenownResult Result(int renown, ClanRenownWindow window, string reason) =>
        new ClanRenownResult { renown = renown, window = window, reason = reason };
}
