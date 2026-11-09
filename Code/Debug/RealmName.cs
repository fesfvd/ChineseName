using System;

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
/// </summary>
internal static class RealmName
{
    /// <summary>实在取不出字时的国号。王莽代汉，国号「新」，正是「改号无所承」的现成典故。</summary>
    public const string Fallback = "新";

    /// <summary>
    /// 只作政权通名剥，不进国号。剥一次就停，所以顺序即优先级：含「王国」的
    /// 「亲王国」必须排在「王国」之前，否则「黑水靺鞨亲王国」会先命中「王国」剥成
    /// 「黑水靺鞨亲」。其余同理，长的通名在前。
    /// </summary>
    private static readonly string[] TitleSuffixes =
    {
        "都护府", "自治领", "伯爵领", "亲王国", "王朝", "帝国", "王国", "公国", "汗国", "联邦", "国", "朝"
    };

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
        string text = Strip(Trim(pName), TitleSuffixes);
        if (string.IsNullOrEmpty(text)) return string.Empty;

        // 剥完只剩通名字（名字就叫「国」）时，原样留着，剥成空串反而没字可用。
        return text;
    }

    /// <summary>
    /// 剥掉结尾的通名。最多剥两轮（「琉璃甸国」→ 琉璃甸；「黑水靺鞨亲王国」→ 黑水靺鞨），
    /// 且绝不把专名剥空。
    /// </summary>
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
