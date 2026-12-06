using System;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>称帝御诏的只读成文入口；通知到达即生成字符串，队列不再读取后来的君主状态。</summary>
internal static class ImperialEdictText
{
    /// <summary>统一「世元」全汉字年份格式（如「一百七十四年」「元年」），供横幅与称帝御诏共用。</summary>
    internal static string WorldYearText(int worldYear)
    {
        return ChronicleEvents.YearText(worldYear);
    }

    internal static string Claim(Kingdom kingdom, string countryName, int worldYear, string opponent,
        Func<string, string, string> localize)
    {
        Actor king = kingdom == null ? null : kingdom.king;
        string name = king != null && king.data != null ? king.data.name ?? string.Empty : string.Empty;
        string subject = string.Format(localize("cn_edict_claim_subject", "{0}国君{1}"), countryName, name);
        string date = string.Empty;
        ReignRecord reign;
        if (LineageLedger.TryGetReigningRecord(kingdom, out reign) && !reign.IsRebelLeader
            && !string.IsNullOrEmpty(reign.EffectiveEra) && reign.EraYear > 0 && worldYear >= reign.EraYear)
        {
            date = string.Format(localize("cn_edict_claim_at_era", "于{0}"),
                ChronicleText.EraYear(reign.EffectiveEra, worldYear, reign.EraYear));
        }
        string yearText = WorldYearText(worldYear);
        string template = string.IsNullOrEmpty(opponent)
            ? localize("cn_edict_body_claimed", "{0}，{1}一统诸侯，定鼎天下，受命称帝（世元{2}）")
            : localize("cn_edict_body_claimed_from", "{0}，{1}大破{3}，取九鼎而定天下，受命称帝（世元{2}）");
        return string.Format(template, subject, date, yearText, opponent);
    }
}
