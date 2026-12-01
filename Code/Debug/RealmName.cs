using System;
using System.Text.RegularExpressions;

namespace Chinese_Name.debug;

/// <summary>
/// 国号。史书的国号就是政权正式名里剥掉通名之后的那一段专名：
/// 「汉朝」的国号是「汉」，「元帝国」的国号是「元」，「吐谷浑」的国号就是「吐谷浑」。
///
/// 所以本模组只有一条规则：**国号从国名剥出，不另起炉灶**。
///
/// 为什么不再按族姓取号：史书里刘裕封宋王故号「宋」、萧道成封齐王故号「齐」、
/// 陈霸先封陈公故号「陈」——形制上全部来自封爵与封地，不是「因为姓刘所以号宋」。
/// 姓与号同字是封地与姓氏偶合，不是通例。早期实现按「改朝取新君族姓」定号，
/// 结果造出「国号玉门、国名吴哥国」这种史书里不存在的组合：同一份国史里
/// 帝号「玉门昭襄王」与国名「吴哥国」指的是同一个政权，读者无从对应。
/// 国名既然是词库给的地名式名称，剥出来的国号天然是「以地为号」，
/// 正合汉、魏、唐、宋的成法。
///
/// 长度不截断：吐谷浑、吐火罗、乌贪訾离都是真实存在的多字国号。
///
/// 通名分类只此一处：<see cref="RawStripSuffixes"/> 是要剥的政权通名，
/// <see cref="KeepSuffixes"/> 是看似通名、实际属于专名的尾词。运行时按长度倒序，
/// 最多剥两轮，绝不把专名剥空。`Tools/scripts/check-realm-suffixes.py` 会扫国家名
/// 生成器和词库，任何未分类的新后缀都会让检查失败；未来阿拉伯/游牧/西方词库
/// 落地时只需补表项，不要再改剥字逻辑。
/// </summary>
internal static class RealmName
{
    /// <summary>实在取不出字时的国号。王莽代汉，国号「新」，正是「改号无所承」的现成典故。</summary>
    public const string Fallback = "新";

    // 复国括注属于显示名。旧名可能已叠加多轮，剥到最里层的政权通名再照常取号。
    private static readonly Regex RestorationSuffix = new Regex(
        @"(?:[国國]\s*(?:\([复復](?:·[^()]+)?\)|（[复復](?:·[^（）]+)?）))+\z");

    /// <summary>
    /// 要剥的政权通名。分组只为阅读；运行时统一按长度倒序，不依赖书写顺序。
    ///
    /// 注意：庭/帐/部/诏/夷/蛮/蕃/城/屿/堡/司/寨/峒 以及宗/派/阁/宫/门/殿/山/谷/地
    /// 等是国名内部的专名成分，既有用例明确不剥（金狼庭、玄鹰部、九霄剑宗），
    /// 不要加进来。新增前先跑 check-realm-suffixes.py，确认它确实是外层通名。
    /// </summary>
    private static readonly string[] RawStripSuffixes =
    {
        // 东方 · 通用 / 人类
        "都护府", "亲王国", "伯爵领", "自治领", "王朝", "帝国", "王国", "公国",
        "汗国", "联邦", "联盟", "邦", "领", "国", "國", "朝",

        // 人类全名库里的政权 / 教团类型：原火教团、白垩圣约城、荒碑十字盟……
        "枢机领", "圣约城", "誓约国", "十字盟", "铁骑盟", "教团", "教廷", "议会",

        // 西幻 · 精灵 / 矮人 / 兽人
        "共和国", "长老会", "兄弟会", "工会", "军团", "战团", "血盟", "氏族",
        "部族", "部落", "王庭", "圣所", "之环", "城邦", "领地",

        // 通用 / 组合件
        "皇朝", "古国", "圣国", "仙朝", "天庭",

        // 未来：阿拉伯 / 游牧 / 西方。词库落地前先分类，检查器会确认命中；
        // 单字「领/邦/盟」等已由上面的短后缀覆盖，这里只放更长的复合词。
        "哈里发国", "苏丹国", "埃米尔国", "酋长国", "伊玛目国",
        "大公国", "伯国", "侯国", "保护国", "殖民地", "民国",
        "兀鲁思", "鄂托克", "帐庭", "骑士团", "修会", "宫廷", "同盟", "公社",
        "部落联盟",

        // 写实词库（word_libraries/default/写实素材/*国名后缀*）。
        // 这些是后缀位整词：必须整词剥掉，否则会只剥「国/邦/酋长国」等短尾，
        // 在国号里留下「联合」「伊斯兰」「民众」「自由」之类形容词残片。
        // 「帐/庭」单字仍是专名成分（见上方说明），这里只收汗帐、汗庭、王帐三个整词。
        "联合酋长国", "伊斯兰酋长国", "伊斯兰共和国", "万王之王国", "联合省",
        "崇高国", "守卫疆域", "民众国", "民族国", "独立国",
        "教国", "教区", "采邑教区", "自由邦", "元老院",
        "汗帐", "汗庭", "王帐", "忽里勒台", "那达慕", "专制国"
    };

    /// <summary>
    /// 看似通名、实际属于专名的尾词：不剥。
    /// 「深境」是地名（矮人深境不是「矮人」政权）；「中国」「天朝」是专名，
    /// 不能被单字「国」「朝」剥成「中」「天」。
    /// </summary>
    internal static readonly string[] KeepSuffixes = { "深境", "中国", "中國", "天朝" };

    /// <summary>运行时表：按长度倒序；同长保持原顺序（同长后缀不会互相包含）。</summary>
    internal static readonly string[] StripSuffixes = SortByLength(RawStripSuffixes);
    internal static readonly string[] SortedKeepSuffixes = SortByLength(KeepSuffixes);

    /// <summary>
    /// 定国号：从国名剥政权通名。国名为空时退回 <see cref="Fallback"/>。
    /// 不看都城、不看族姓——国号是政权的名，与这两者没有形制上的关系。
    /// </summary>
    public static string Derive(string pKingdomName)
    {
        string realm = FromName(pKingdomName);
        return string.IsNullOrEmpty(realm) ? Fallback : realm;
    }

    /// <summary>地名 / 国名 → 国号。只剥通名，不截断。</summary>
    public static string FromName(string pName)
    {
        string text = Trim(pName);
        if (string.IsNullOrEmpty(text)) return string.Empty;

        char tail = text[text.Length - 1];
        if (tail == '）' || tail == ')')
        {
            Match suffix = RestorationSuffix.Match(text);
            if (suffix.Success) text = text.Substring(0, suffix.Index + 1);
        }

        // 先认专名尾词：中国、天朝、矮人深境都不能被单字通名误剥。
        if (EndsWithAny(text, SortedKeepSuffixes)) return text;

        // 剥完只剩通名字（名字就叫「国」）时，原样留着，剥成空串反而没字可用。
        return Strip(text, StripSuffixes);
    }

    /// <summary>
    /// 剥掉结尾的通名。最多剥两轮（「秦王朝国」→ 秦，「青羌邦国」→ 青羌），
    /// 且绝不把专名剥空。
    /// </summary>
    private static string Strip(string pText, string[] pSuffixes)
    {
        string text = pText;
        for (int round = 0; round < 2; round++)
        {
            bool changed = false;
            for (int i = 0; i < pSuffixes.Length; i++)
            {
                string suffix = pSuffixes[i];
                if (string.IsNullOrEmpty(suffix)) continue;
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

    private static bool EndsWithAny(string pText, string[] pSuffixes)
    {
        for (int i = 0; i < pSuffixes.Length; i++)
        {
            string suffix = pSuffixes[i];
            if (string.IsNullOrEmpty(suffix)) continue;
            if (pText.Length >= suffix.Length && pText.EndsWith(suffix, StringComparison.Ordinal)) return true;
        }

        return false;
    }

    private static string[] SortByLength(string[] pSuffixes)
    {
        string[] copy = new string[pSuffixes.Length];
        Array.Copy(pSuffixes, copy, pSuffixes.Length);
        Array.Sort(copy, (left, right) => right.Length.CompareTo(left.Length));
        return copy;
    }

    private static string Trim(string pText)
    {
        return pText == null ? string.Empty : pText.Trim();
    }
}
