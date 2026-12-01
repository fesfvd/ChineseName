using System;
using System.Collections.Generic;
using Chinese_Name.debug;

namespace Chinese_Name;

/// <summary>一次起兵的两阶段游戏名。只在事务中生成，读取史书与年度巡检不重新命名。</summary>
internal sealed class RestorationCountryNames
{
    internal readonly string uprising;
    internal readonly string restored;

    private RestorationCountryNames(string uprising, string restored)
    {
        this.uprising = uprising;
        this.restored = restored;
    }

    internal static RestorationCountryNames Create(string realm, string origin, string claimant,
        int year, ISet<string> occupied)
    {
        realm = realm?.Trim() ?? string.Empty;
        origin = origin?.Trim() ?? string.Empty;
        claimant = claimant?.Trim() ?? string.Empty;
        if (realm.Length == 0) return null;
        string place = origin.Length > 0 ? origin : claimant;
        string army = place + "复" + realm + "军";
        string who = claimant.Length > 0 ? claimant : "首领失载";
        string dated = year >= 0 ? ChronicleEvents.YearText(year) + "起兵" : "起兵年失载";
        string qualifier = string.Empty;
        int stage = 0;
        while (occupied != null && occupied.Contains(army + qualifier))
        {
            stage++;
            qualifier = stage == 1 ? "（" + who + "）" : stage == 2 ? "（" + who + "，" + dated + "）"
                : "（" + who + "，" + dated + "，" + ChronicleEvents.CountText(stage - 1) + "支）";
        }
        army += qualifier;

        string identity = origin.Length > 0 ? origin : who;
        string details = identity == who ? identity : identity + "·" + who;
        string country = realm + "国";
        qualifier = "复";
        stage = 0;
        while (occupied != null && occupied.Contains(country + "（" + qualifier + "）"))
        {
            stage++;
            qualifier = stage == 1 ? "复·" + identity : stage == 2 ? "复·" + details
                : stage == 3 ? "复·" + details + "·" + dated
                : "复·" + details + "·" + dated + "·" + ChronicleEvents.CountText(stage - 2) + "支";
        }
        return new RestorationCountryNames(army, country + "（" + qualifier + "）");
    }
}
