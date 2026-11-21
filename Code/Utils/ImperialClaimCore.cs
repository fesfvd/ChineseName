namespace Chinese_Name.utils;

using Chinese_Name.constants;

/// <summary>
/// 称帝判定纯逻辑（宪法 §5.8）：输入是当年量好的数字与否决事实，输出「能不能称、为什么不能」
/// 与正统之战的胜负归属，不引用 Actor / Kingdom / Unity，能被 Tools/sim 直链。
///
/// 比值一律用乘法比较（本国值 ≥ 全图值 × 比例），不做整除，避免 39.9% 被截成 39% 再判成 40%。
/// 全部否决理由返回同一个整数，调用方只用于日志与调试，不参与判定。
/// </summary>
internal static class ImperialClaimCore
{
    /// <summary>王国（未称帝）。</summary>
    public const int RegimeKingdom = 0;
    /// <summary>帝国（已称帝）。</summary>
    public const int RegimeEmpire = 1;

    /// <summary>无否决。</summary>
    public const int BlockNone = 0;
    /// <summary>未到称帝年限（IMPERIAL_MIN_YEAR）。</summary>
    public const int BlockTooEarly = 1;
    /// <summary>君主缺位、未成年，或继承事务未结。</summary>
    public const int BlockKing = 2;
    /// <summary>疆域不足全图陆地的 IMPERIAL_LAND_RATIO。</summary>
    public const int BlockLand = 3;
    /// <summary>人口不足全图智慧人口的 IMPERIAL_POP_RATIO。</summary>
    public const int BlockPeople = 4;
    /// <summary>正统之战败北后的冷却期未满。</summary>
    public const int BlockCooldown = 5;

    /// <summary>胜负未分（调用方应保持现状，次年重判）。</summary>
    public const int WarNone = 0;
    /// <summary>挑战者胜（夺帝号）。</summary>
    public const int WarChallenger = 1;
    /// <summary>在位帝胜（保住帝号）。</summary>
    public const int WarEmperor = 2;

    /// <summary>
    /// 是否够格称帝（宪法 5.8.3）。分母为 0 视为不可考，直接否决——宁可当年不称帝，
    /// 也不能让一个「0/0」的国家凭空洞比值称帝。
    /// </summary>
    public static bool Qualifies(int pYear, int pLand, int pWorldLand, int pPopulation, int pWorldPopulation,
        bool pAdultKing, bool pSuccessionSettled, bool pInCooldown, out int pBlock)
    {
        pBlock = BlockNone;

        if (pYear < LineageRules.IMPERIAL_MIN_YEAR)
        {
            pBlock = BlockTooEarly;
            return false;
        }
        if (!pAdultKing || !pSuccessionSettled)
        {
            pBlock = BlockKing;
            return false;
        }
        if (pInCooldown)
        {
            pBlock = BlockCooldown;
            return false;
        }
        if (pWorldLand <= 0 || pLand <= 0 ||
            pLand < pWorldLand * LineageRules.IMPERIAL_LAND_RATIO)
        {
            pBlock = BlockLand;
            return false;
        }
        if (pWorldPopulation <= 0 || pPopulation <= 0 ||
            pPopulation < pWorldPopulation * LineageRules.IMPERIAL_POP_RATIO)
        {
            pBlock = BlockPeople;
            return false;
        }
        return true;
    }

    /// <summary>
    /// 失鼎滞回（宪法 5.8.9）：已失者回到 45% 才摘，未失者跌破 35% 才授；
    /// 中间地带维持原状，避免在阈值上反复抖动。
    /// </summary>
    public static bool NextLostMandate(bool pLost, float pLandRatio)
    {
        if (pLost) return pLandRatio < LineageRules.IMPERIAL_RESTORE_LAND_RATIO;
        return pLandRatio < LineageRules.IMPERIAL_LOST_LAND_RATIO;
    }

    /// <summary>
    /// 正统之战胜负（宪法 5.8.7）：占对方首都者胜；都没占到或互相占到，比结束时城池数，
    /// 同数守方（在位帝）胜。挑战者一侧的「占首都」由调用方按战场事实传入。
    /// </summary>
    public static int ResolveWar(bool pChallengerHoldsCapital, bool pEmperorHoldsCapital,
        int pChallengerCities, int pEmperorCities)
    {
        if (pEmperorHoldsCapital) return WarEmperor;
        if (pChallengerHoldsCapital) return WarChallenger;
        if (pChallengerCities > pEmperorCities) return WarChallenger;
        return WarEmperor;
    }

    /// <summary>称帝年限是否已到（给 UI 与日志用，判定本身仍走 Qualifies）。</summary>
    public static bool YearReached(int pYear)
    {
        return pYear >= LineageRules.IMPERIAL_MIN_YEAR;
    }
}
