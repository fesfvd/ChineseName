namespace Chinese_Name.lineage;

/// <summary>现职军称只读样式，沿真实任职与京师直属军判断，不增设官职事实。</summary>
internal static class MilitaryOfficerTitle
{
    internal static bool IsGuard(Actor actor) => MilitaryOfficerService.IsCurrent(actor) &&
        CapitalGuardService.IsArmy(actor.army);

    internal static string LocaleKey(Actor actor) => IsGuard(actor)
        ? "cn_capital_guard_officer" : "cn_city_military_officer";
    internal static string Fallback(Actor actor) => IsGuard(actor) ? "禁军都尉" : "都尉";
    internal static string LoyaltyKey(Army army) => IsGuard(army?.getCaptain())
        ? "cn_capital_guard_officer_loyalty" : "cn_army_history_officer_loyalty";
    internal static string LoyaltyFallback(Army army) => IsGuard(army?.getCaptain())
        ? "禁军都尉忠心" : "都尉忠心";
}
