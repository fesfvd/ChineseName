namespace Chinese_Name.utils;

using Chinese_Name.constants;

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

    /// <summary>
    /// 算档。计数为负按 0 处理（旧档哨兵）；阈值全部读 LineageRules，不在此处写死。
    /// </summary>
    public static int Compute(int pReigns, int pLordships, bool pRoyalNow, bool pGovernorNow)
    {
        if (pReigns < 0) pReigns = 0;
        if (pLordships < 0) pLordships = 0;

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
            default: return null;
        }
    }
}
