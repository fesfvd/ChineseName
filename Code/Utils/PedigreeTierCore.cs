namespace Chinese_Name.utils;

using System.Collections.Generic;
using Chinese_Name.constants;

/// <summary>
/// 门第回放事件：某年本族出了一任人王（reign=true）或一任太守。
/// 只带年份与种类，不带人物——峰值只关心「哪年、出了什么」，与账本事实层解耦。
/// </summary>
public struct PedigreeEvent
{
    public int year;
    public bool reign;

    public PedigreeEvent(int pYear, bool pReign)
    {
        year = pYear;
        reign = pReign;
    }
}

/// <summary>
/// 氏族门第分档的纯逻辑（分则 T5）。输入是「累计人王 / 累计太守」两个计数与两个现任旗标，
/// 输出一个档位整数；不引用 Actor / Clan / Unity，能被 Tools/sim 直链。
///
/// 判定次序是从高到低：先看天潢，再看卿、望、微——「现任重于累计」体现在最高两档：
/// 现任皇家氏族只是进天潢的必要条件之一，累计人王不够仍按累计档算；反之失位后
/// 下一年度对账就会掉回累计档（T5.4），不需要另存历史最高档。
/// </summary>
internal static class PedigreeTierCore
{
    /// <summary>无门第（不授任何门第特质）。</summary>
    public const int None = 0;
    /// <summary>微：出过太守，或今有太守。</summary>
    public const int Humble = 1;
    /// <summary>望：太守成势，或已出人王。</summary>
    public const int Noted = 2;
    /// <summary>卿：累世有人王。</summary>
    public const int Minister = 3;
    /// <summary>天潢贵胄：今为皇家之族，兼累世人王。</summary>
    public const int Royal = 4;
    /// <summary>帝室：累世出过称帝之君（宪法 5.8.10、分则 T5.5）。压天潢。</summary>
    public const int Imperial = 5;

    /// <summary>
    /// 算档（旧签名，无帝制输入）：帝室计数按 0 处理，行为与 1.44 完全一致。
    /// Tools/sim 的既有用例继续直链这一支。
    /// </summary>
    public static int Compute(int pReigns, int pLordships, bool pRoyalNow, bool pGovernorNow)
    {
        return Compute(pReigns, pLordships, pRoyalNow, pGovernorNow, 0);
    }

    /// <summary>
    /// 算档。计数为负按 0 处理（旧档哨兵）；阈值全部读 LineageRules，不在此处写死。
    /// 帝室与现任无关、只看累计称帝数（去帝号不降档，5.8.10）。
    /// </summary>
    public static int Compute(int pReigns, int pLordships, bool pRoyalNow, bool pGovernorNow,
        int pImperialReigns)
    {
        if (pReigns < 0) pReigns = 0;
        if (pLordships < 0) pLordships = 0;
        if (pImperialReigns < 0) pImperialReigns = 0;

        if (pImperialReigns >= LineageRules.PEDIGREE_IMPERIAL_REIGNS) return Imperial;
        if (pRoyalNow && pReigns >= LineageRules.PEDIGREE_REIGNS_ROYAL) return Royal;
        if (pReigns >= LineageRules.PEDIGREE_REIGNS_MINISTER) return Minister;
        if (pReigns >= LineageRules.PEDIGREE_REIGNS_NOTED) return Noted;
        if (pLordships >= LineageRules.PEDIGREE_LORDSHIPS_NOTED) return Noted;
        if (pLordships >= LineageRules.PEDIGREE_LORDSHIPS_HUMBLE) return Humble;
        if (pGovernorNow) return Humble;
        return None;
    }

    /// <summary>档位对应的氏族特质 id；None 返回 null（不授）。</summary>
    public static string TraitIdOf(int pTier)
    {
        switch (pTier)
        {
            case Humble: return TraitIds.TIER_HUMBLE;
            case Noted: return TraitIds.TIER_NOTED;
            case Minister: return TraitIds.TIER_MINISTER;
            case Royal: return TraitIds.TIER_ROYAL;
            case Imperial: return TraitIds.TIER_IMPERIAL;
            default: return null;
        }
    }

    /// <summary>
    /// 历史峰值回放：把任职事件按年累计，逐事件用 <see cref="Compute"/> 算档，
    /// 取历史最高档与**首次**达成年（并列保留更早的年）。
    ///
    /// 同年先君后守：人王就任即「现任皇家」（天潢的必要条件），先累计才不漏；
    /// 同键（同年同种）事件次序无关结果——累计计数可交换，排序不稳定也不影响。
    /// 现任旗标只在事件当刻为真：太守只在守任事件、皇家只在君任事件。
    /// 事件表为空返回 false（调用方显示「无门第」）；只吃事件表，不引用游戏类型。
    /// </summary>
    public static bool Peak(List<PedigreeEvent> pEvents, out int pTier, out int pYear)
    {
        pTier = None;
        pYear = -1;
        if (pEvents == null || pEvents.Count == 0) return false;

        pEvents.Sort(delegate (PedigreeEvent a, PedigreeEvent b)
        {
            if (a.year != b.year) return a.year.CompareTo(b.year);
            if (a.reign != b.reign) return a.reign ? -1 : 1;
            return 0;
        });

        int reigns = 0;
        int lordships = 0;
        for (int i = 0; i < pEvents.Count; i++)
        {
            if (pEvents[i].reign) reigns++;
            else lordships++;
            int tier = Compute(reigns, lordships, pEvents[i].reign, !pEvents[i].reign);
            if (tier > pTier)
            {
                pTier = tier;
                pYear = pEvents[i].year;
            }
        }
        return true;
    }

    /// <summary>
    /// 带帝室输入的峰值回放（分则 T5.5）：本族首次称帝之年即达帝室（压天潢），
    /// 且帝室只增不减——称帝年前无论累积到什么档，峰值都是帝室、记称帝当年。
    /// 帝室年不可考（&lt;0）时退回无帝室的两轴回放。只吃数据，不引用游戏类型。
    /// </summary>
    public static bool Peak(List<PedigreeEvent> pEvents, int pImperialYear, out int pTier, out int pYear)
    {
        if (pImperialYear >= 0)
        {
            pTier = Imperial;
            pYear = pImperialYear;
            return true;
        }
        return Peak(pEvents, out pTier, out pYear);
    }
}
