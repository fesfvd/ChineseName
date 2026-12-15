using System;
using System.Collections.Generic;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

/// <summary>
/// 某年（及可选所属王国）的年号纪年与在位君主解析结果。
/// 供原版各元窗口统计页「始建于 / 始现于 / 始于」行与悬停详卡共用（单一事实源）。
/// </summary>
internal sealed class EraDateInfo
{
    public bool hasEra;
    public bool hasReign;
    public long kingdomId = -1L;
    public int worldYear;
    public string realm = string.Empty;
    public string eraName = string.Empty;
    public string eraYearText = string.Empty;
    public string rulerName = string.Empty;
    public string rulerDisplay = string.Empty;
    public string dynastyDisplay = string.Empty;
    public bool rulerEnded;
    public bool rulerDeceased;
    public string valueText = string.Empty;
    public string tipTitle = string.Empty;
    public string tipDescription = string.Empty;
}

/// <summary>
/// 按「王国 id + 世元年份」从账本只读反查当年在位君主与年号纪年。
/// 不引用 Unity / UI 类型，可被 <c>Tools/ledger-sim</c> 直链验证。
/// </summary>
internal static class EraDateResolver
{
    internal static EraDateInfo Resolve(long pKingdomId, int pWorldYear, string pVanillaDate = null,
                                        Func<string, string, string> pLocalize = null)
    {
        Func<string, string, string> loc = pLocalize ?? DefaultLocalize;
        int worldYear = pWorldYear > 0 ? pWorldYear : 1;
        string worldPrefix = loc("cn_wl_world_era_prefix", "世元");
        string worldTag = string.Format(loc("cn_era_world_year_short", "{0}{1}年"), worldPrefix, worldYear);

        EraDateInfo info = new EraDateInfo
        {
            kingdomId = pKingdomId,
            worldYear = worldYear,
            valueText = worldTag,
            tipTitle = worldTag
        };

        CountryRecord country = null;
        if (pKingdomId >= 0L) LineageLedger.TryGetCountry(pKingdomId, out country);

        bool ended;
        int effectiveEnd;
        ReignRecord reign = FindReignAtYear(pKingdomId, worldYear, country, out ended, out effectiveEnd);

        if (reign != null)
        {
            info.hasReign = true;
            info.rulerEnded = ended;
            info.rulerDeceased = reign.deathYear > 0;
            info.realm = (reign.realm ?? string.Empty).Trim();
            info.rulerName = (reign.toName ?? string.Empty).Trim();
            info.rulerDisplay = ComposeRulerDisplay(reign, info.realm, info.rulerName, loc);
            info.dynastyDisplay = ResolveDynastyDisplay(country, reign, worldYear);

            string era = (reign.EffectiveEra ?? string.Empty).Trim();
            if (!reign.IsRebelLeader && era.Length > 0 && reign.EraYear > 0 && worldYear >= reign.EraYear)
            {
                info.hasEra = true;
                info.eraName = era;
                info.eraYearText = ChronicleText.EraYear(era, worldYear, reign.EraYear);
                info.valueText = string.Format(
                    loc("cn_era_founded_value", "{0}（{1}）"),
                    info.eraYearText, worldTag);
                info.tipTitle = info.realm.Length > 0
                    ? info.realm + " · " + info.eraYearText
                    : info.eraYearText + " · " + worldTag;
            }
            else
            {
                info.tipTitle = info.realm.Length > 0
                    ? info.realm + " · " + worldTag
                    : worldTag;
            }

            info.tipDescription = BuildReignTip(info, reign, effectiveEnd, worldPrefix, worldTag, pVanillaDate, loc);
            return info;
        }

        // 无在位记录（亚种、无国建城、旧档/开国前）：清晰保留世元纪年与原版纪日。
        List<string> fallbackLines = new List<string>(2);
        if (!string.IsNullOrEmpty(pVanillaDate))
        {
            fallbackLines.Add(string.Format(
                loc("cn_era_tip_world_date", "世元纪日：{0}（{1}）"),
                worldTag, pVanillaDate));
        }
        else
        {
            fallbackLines.Add(string.Format(loc("cn_era_tip_world_only", "世元纪年：{0}"), worldTag));
        }
        if (pKingdomId >= 0L)
            fallbackLines.Add(loc("cn_era_tip_no_reign", "当时尚未记入在位君主与年号"));
        info.tipDescription = string.Join("\n", fallbackLines.ToArray());
        return info;
    }

    private static ReignRecord FindReignAtYear(long pKingdomId, int pWorldYear, CountryRecord pCountry,
                                               out bool pEnded, out int pEffectiveEndYear)
    {
        pEnded = false;
        pEffectiveEndYear = -1;
        if (pKingdomId < 0L || pWorldYear <= 0) return null;

        KingdomLedger ledger;
        if (!LineageLedger.TryGet(pKingdomId, out ledger) || ledger == null || ledger.records == null)
            return null;

        bool countryEnded = pCountry != null && pCountry.HasEnded();
        int countryEndYear = countryEnded ? pCountry.EndedYear() : -1;

        ReignRecord best = null;
        bool bestEnded = false;
        int bestEndYear = -1;

        List<ReignRecord> records = ledger.records;
        for (int i = 0; i < records.Count; i++)
        {
            ReignRecord rec = records[i];
            if (rec == null || rec.year <= 0 || rec.year > pWorldYear) continue;

            int nextStart = -1;
            for (int j = i + 1; j < records.Count; j++)
            {
                if (records[j] != null && records[j].year > 0)
                {
                    nextStart = records[j].year;
                    break;
                }
            }

            bool isEnded = rec.reignEndYear > 0 || rec.deathYear > 0 || nextStart > 0 || countryEnded;
            int endBound;
            if (rec.reignEndYear > 0)
            {
                endBound = rec.reignEndYear;
            }
            else if (nextStart > 0)
            {
                endBound = nextStart;
            }
            else if (countryEnded && countryEndYear > 0)
            {
                endBound = countryEndYear;
            }
            else
            {
                endBound = int.MaxValue;
            }

            if (pWorldYear > endBound) continue;

            // 同年改朝或同年即位时，取后即位者（与新朝/新事件归属一致）。
            if (best == null || rec.year >= best.year)
            {
                best = rec;
                bestEnded = isEnded;
                bestEndYear = endBound == int.MaxValue ? -1 : endBound;
            }
        }

        pEnded = bestEnded;
        pEffectiveEndYear = bestEndYear;
        return best;
    }

    private static string ComposeRulerDisplay(ReignRecord pRecord, string pRealm, string pName,
                                              Func<string, string, string> pLoc)
    {
        string temple = (pRecord.EffectiveTemple ?? string.Empty).Trim();
        string posthumous = (pRecord.TitledPosthumous ?? string.Empty).Trim();
        string suffix = pRecord.ImperialTitle ? pLoc("cn_wl_rank_emperor", "帝") : pLoc("cn_wl_rank_king", "王");

        string honorific = string.Empty;
        if (temple.Length > 0 && posthumous.Length > 0)
        {
            string postTitle = EndsWithRank(posthumous) ? posthumous : posthumous + suffix;
            honorific = pRealm + temple + postTitle;
        }
        else if (posthumous.Length > 0)
        {
            honorific = ReignTitling.Regnal(pRecord);
        }
        else if (temple.Length > 0)
        {
            honorific = pRealm + temple;
        }
        else if (pRecord.IsRebelLeader && !string.IsNullOrEmpty(pRecord.restorationRole))
        {
            honorific = pRecord.restorationRole.Trim();
        }
        else if (pRealm.Length > 0)
        {
            string liveRank = pRecord.imperial
                ? pLoc("cn_era_rank_emperor_full", "皇帝")
                : pLoc("cn_wl_rank_king", "王");
            honorific = pRealm + liveRank;
        }

        if (honorific.Length > 0 && pName.Length > 0) return honorific + " · " + pName;
        if (pName.Length > 0) return pName;
        if (honorific.Length > 0) return honorific;
        return pLoc("cn_clan_index_unrecorded", "未载");
    }

    private static bool EndsWithRank(string pText)
    {
        if (string.IsNullOrEmpty(pText)) return false;
        char last = pText[pText.Length - 1];
        return last == '王' || last == '帝' || last == '君' || last == '后';
    }

    private static string ResolveDynastyDisplay(CountryRecord pCountry, ReignRecord pReign, int pWorldYear)
    {
        if (pCountry != null && pCountry.dynasties != null)
        {
            DynastyRecord matched = null;
            for (int i = 0; i < pCountry.dynasties.Count; i++)
            {
                DynastyRecord d = pCountry.dynasties[i];
                if (d == null) continue;
                int start = d.foundedYear > 0 ? d.foundedYear : (i == 0 && pCountry.firstSeenYear > 0 ? pCountry.firstSeenYear : -1);
                if (start > 0 && start > pWorldYear) continue;
                if (d.endedYear > 0 && pWorldYear > d.endedYear) continue;
                matched = d;
            }
            if (matched != null)
            {
                string built = DynastyName.Build(matched.houseSurname, matched.realm);
                if (!string.IsNullOrEmpty(built)) return built;
                if (!string.IsNullOrEmpty(matched.realm)) return matched.realm;
                if (!string.IsNullOrEmpty(matched.lastName)) return matched.lastName;
                if (!string.IsNullOrEmpty(matched.firstName)) return matched.firstName;
            }
        }
        return (pReign.realm ?? string.Empty).Trim();
    }

    private static string BuildReignTip(EraDateInfo pInfo, ReignRecord pReign, int pEffectiveEndYear,
                                        string pWorldPrefix, string pWorldTag, string pVanillaDate,
                                        Func<string, string, string> pLoc)
    {
        List<string> lines = new List<string>(4);

        string statusTag = pInfo.rulerDeceased
            ? pLoc("cn_era_ruler_deceased", "已故")
            : (pInfo.rulerEnded
                ? pLoc("cn_era_ruler_former", "先君")
                : pLoc("cn_era_ruler_current", "今君"));
        lines.Add(string.Format(
            pLoc("cn_era_tip_ruler", "在位君主：{0}（{1}）"),
            pInfo.rulerDisplay, statusTag));

        int startY = pInfo.hasEra ? pReign.EraYear : pReign.year;
        if (pInfo.hasEra)
        {
            if (pInfo.rulerEnded && pEffectiveEndYear > 0)
            {
                int dur = Math.Max(1, pEffectiveEndYear - pReign.year + 1);
                lines.Add(string.Format(
                    pLoc("cn_era_tip_era_ended", "年号：{0}（{1}{2}年—{1}{3}年，在位{4}年）"),
                    pInfo.eraName, pWorldPrefix, startY, pEffectiveEndYear, dur));
            }
            else
            {
                lines.Add(string.Format(
                    pLoc("cn_era_tip_era_live", "年号：{0}（{1}{2}年起在位）"),
                    pInfo.eraName, pWorldPrefix, startY));
            }
        }
        else
        {
            if (pInfo.rulerEnded && pEffectiveEndYear > 0)
            {
                int dur = Math.Max(1, pEffectiveEndYear - pReign.year + 1);
                lines.Add(string.Format(
                    pLoc("cn_era_tip_term_ended", "任期：{0}{1}年—{0}{2}年（在位{3}年）"),
                    pWorldPrefix, pReign.year, pEffectiveEndYear, dur));
            }
            else
            {
                lines.Add(string.Format(
                    pLoc("cn_era_tip_term_live", "任期：{0}{1}年起在位"),
                    pWorldPrefix, pReign.year));
            }
        }

        if (!string.IsNullOrEmpty(pInfo.dynastyDisplay))
        {
            lines.Add(string.Format(
                pLoc("cn_era_tip_dynasty", "所属朝代：{0}"),
                pInfo.dynastyDisplay));
        }

        if (!string.IsNullOrEmpty(pVanillaDate))
        {
            lines.Add(string.Format(
                pLoc("cn_era_tip_world_date", "世元纪日：{0}（{1}）"),
                pWorldTag, pVanillaDate));
        }
        else
        {
            lines.Add(string.Format(
                pLoc("cn_era_tip_world_only", "世元纪年：{0}"),
                pWorldTag));
        }

        return string.Join("\n", lines.ToArray());
    }

    private static string DefaultLocalize(string pKey, string pFallback)
    {
        return pFallback;
    }
}
