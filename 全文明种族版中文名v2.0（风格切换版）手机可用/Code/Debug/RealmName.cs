using System;

namespace Chinese_Name.debug;

/// <summary>
/// 国号。史书里国号取自受封之地（汉、魏、唐、宋皆然），一朝一号、改朝换号；
/// 也有一类是以姓为号（陈、齐），所以改朝时优先取新君的族姓。
/// 游戏里的国名与城名都是多字（「琉璃甸国」「天池灵境」「金狼庭国」），
/// 所以规则是：先剥政权通名（国 / 朝 / 王朝 / 帝国 / 汗国 / 联邦 …），再取前两字——
/// 两字是史书国号的上限（北魏、东晋、西夏、南唐）。都剥不出字才退到「新」（王莽篡汉改号「新」）。
/// </summary>
internal static class RealmName
{
    /// <summary>史书国号的上限。汉、魏、唐是单字，北魏、南唐是两字，再长就不是国号了。</summary>
    public const int MaxLength = 2;

    /// <summary>实在取不出字时的国号。王莽代汉，国号「新」，正是「改朝无所承」的现成典故。</summary>
    public const string Fallback = "新";

    /// <summary>只作政权通名剥，不进国号。长的在前，剥一次就停，所以顺序即优先级。</summary>
    private static readonly string[] TitleSuffixes =
    {
        "都护府", "王朝", "帝国", "王国", "公国", "汗国", "联邦", "自治领", "伯爵领", "亲王国", "国", "朝"
    };

    /// <summary>族姓后面的通名（「房氏」「长孙家族」）。</summary>
    private static readonly string[] ClanSuffixes = { "氏族", "家族", "氏", "家" };

    /// <summary>
    /// 定国号。改朝时取新君族姓（陈、齐之例），同朝继位沿用上一任的国号——
    /// 国号是朝代的名字，不是国王的名字，换人不能换国号。
    /// </summary>
    /// <param name="pUsurped">是否改朝（前任与今上不同族）。</param>
    /// <param name="pPlace">都城名，开国取此地为号。</param>
    /// <param name="pKingdom">王国名，都城没名字时的后备。</param>
    /// <param name="pSurname">今上族姓，改朝时用。</param>
    public static string Derive(bool pUsurped, string pPlace, string pKingdom, string pSurname)
    {
        if (pUsurped)
        {
            string clan = FromSurname(pSurname);
            if (!string.IsNullOrEmpty(clan)) return clan;
        }

        string place = FromName(pPlace);
        if (!string.IsNullOrEmpty(place)) return place;

        string kingdom = FromName(pKingdom);
        if (!string.IsNullOrEmpty(kingdom)) return kingdom;

        // 改朝但旧档没记族姓，才退到族姓；同朝一路退到底就是「新」
        string fallbackClan = FromSurname(pSurname);
        if (!string.IsNullOrEmpty(fallbackClan)) return fallbackClan;

        return Fallback;
    }

    /// <summary>地名 / 国名 → 国号。剥通名，超两字取前两字。</summary>
    public static string FromName(string pName)
    {
        string text = Strip(Trim(pName), TitleSuffixes);
        if (string.IsNullOrEmpty(text)) return string.Empty;

        if (text.Length > MaxLength)
        {
            // 「大周」「大唐」两字带「大」是史书读法，保留；
            // 三字以上还留着开头的「大」，截出来就是「大琉」这种，去掉更像国号
            if (text[0] == '大') text = text.Substring(1);
            if (text.Length > MaxLength) text = text.Substring(0, MaxLength);
        }

        // 「擎国邦」这种名字，截到两字还剩个「国」；政权通名留在国号里读着别扭，取首字
        if (text.Length == MaxLength && IsTitleChar(text[1])) text = text.Substring(0, 1);

        return text;
    }

    /// <summary>政权的单字通名。国号里不出现这些字（「国」「朝」只在通名位）。</summary>
    private static bool IsTitleChar(char pChar)
    {
        switch (pChar)
        {
            case '国':
            case '朝':
            case '廷':
            case '府':
            case '城':
            case '邦':
            case '州':
            case '郡':
            case '县':
            case '镇':
                return true;
            default:
                return false;
        }
    }

    /// <summary>族姓 → 国号。两字以内照用（长孙、玄晶），三字以上取首字（房柳烟 → 房）。</summary>
    public static string FromSurname(string pSurname)
    {
        string text = Strip(Trim(pSurname), ClanSuffixes);
        if (string.IsNullOrEmpty(text)) return string.Empty;
        if (text.Length > MaxLength) text = text.Substring(0, 1);
        return text;
    }

    /// <summary>剥掉结尾的通名。最多剥两轮（「黑水靺鞨国」→ 黑水靺鞨 → 黑水），且绝不把专名剥空。</summary>
    private static string Strip(string pText, string[] pSuffixes)
    {
        string text = pText;
        for (int round = 0; round < 2; round++)
        {
            bool changed = false;
            foreach (string suffix in pSuffixes)
            {
                // 只剩通名本身（名字就叫「国」）时留着，剥成空串反而没字可用
                if (text.Length <= suffix.Length) continue;
                if (!text.EndsWith(suffix, StringComparison.Ordinal)) continue;

                text = text.Substring(0, text.Length - suffix.Length);
                changed = true;
                break;
            }

            if (!changed) break;
        }

        return text;
    }

    private static string Trim(string pText)
    {
        return pText == null ? string.Empty : pText.Trim();
    }
}
