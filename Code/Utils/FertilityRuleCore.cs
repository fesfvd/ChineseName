namespace Chinese_Name.utils;

using Chinese_Name.constants;

/// <summary>
/// 生育身份的纯逻辑（分则 T5.8 / T5.9 / T6.5）。不引用任何游戏类型，Tools/sim 可直链。
/// 只有两个判定：本人该是哪一档、这一档在某个年龄的子女上限保底是多少。
/// </summary>
public static class FertilityRuleCore
{
    public const int None = 0;      // 无婚姻身份
    public const int Low = 1;       // 命妇（望族之妻）
    public const int High = 2;      // 命妇（卿 / 天潢之妻）
    public const int Queen = 3;     // 国夫人（国君之妻）
    public const int Empress = 4;   // 皇后（皇帝之妻，宪章 5.8）

    /// <summary>本人身上已有的婚姻身份特质 → 档位（互斥，高者优先）。</summary>
    public static int RankOf(bool pHasConsort, bool pHasConsortHigh, bool pHasConsortQueen)
    {
        return RankOf(pHasConsort, pHasConsortHigh, pHasConsortQueen, false);
    }

    /// <summary>四档版：皇后压国夫人（T2.10），旧档没有皇后特质时退回三档口径。</summary>
    public static int RankOf(bool pHasConsort, bool pHasConsortHigh, bool pHasConsortQueen, bool pHasEmpress)
    {
        if (pHasEmpress) return Empress;
        if (pHasConsortQueen) return Queen;
        if (pHasConsortHigh) return High;
        if (pHasConsort) return Low;
        return None;
    }

    /// <summary>夫家门第 → 妻子该得的档位（国君之妻另由 Queen 覆盖）。</summary>
    public static int RankOfClan(bool pHighOrFirst, bool pEstablished, bool pNoted)
    {
        if (pHighOrFirst || pEstablished) return High;
        if (pNoted) return Low;
        return None;
    }

    /// <summary>个人资格与婚姻待遇取高。同档优先显示本人的身份。</summary>
    public static string Entitlement(bool noble, bool titled, bool spouseTitled, int marriageRank)
    {
        if (marriageRank == Empress) return TraitIds.EMPRESS;
        if (marriageRank == Queen) return TraitIds.CONSORT_QUEEN;
        if (titled) return TraitIds.PEERESS;
        if (spouseTitled || marriageRank == High) return TraitIds.CONSORT_HIGH;
        if (noble) return TraitIds.NOBLE_WOMAN;
        return TraitIdOf(marriageRank);
    }

    public static string TraitIdOf(int pRank)
    {
        switch (pRank)
        {
            case Low: return TraitIds.CONSORT;
            case High: return TraitIds.CONSORT_HIGH;
            case Queen: return TraitIds.CONSORT_QUEEN;
            default: return null;
        }
    }

    /// <summary>
    /// 子女上限保底（分则 T6.5）：只在该年龄之前生效，之后交还原版年龄衰减。
    /// 命妇 3、命妇（上）4、国夫人 5；无身份 0。
    /// </summary>
    public static float OffspringFloor(int pRank, int pAge)
    {
        if (pRank <= None) return 0f;
        if (pAge > LineageRules.CONSORT_FLOOR_MAX_AGE) return 0f;
        switch (pRank)
        {
            case Low: return LineageRules.CONSORT_FLOOR_LOW;
            case High: return LineageRules.CONSORT_FLOOR_HIGH;
            case Queen: return LineageRules.CONSORT_FLOOR_QUEEN;
            case Empress: return LineageRules.EMPRESS_OFFSPRING_FLOOR;
            default: return 0f;
        }
    }
}
