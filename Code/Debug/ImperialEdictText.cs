using System;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>称帝御诏的只读成文入口；通知到达即生成字符串，队列不再读取后来的君主状态。</summary>
internal static class ImperialEdictText
{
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
        string template = string.IsNullOrEmpty(opponent)
            ? localize("cn_edict_body_claimed", "{0}，{1}定鼎天下，受命称帝（世界第{2}年）")
            : localize("cn_edict_body_claimed_from", "{0}，{1}克胜{3}、定鼎天下，受命称帝（世界第{2}年）");
        return string.Format(template, subject, date, worldYear, opponent);
    }
}
