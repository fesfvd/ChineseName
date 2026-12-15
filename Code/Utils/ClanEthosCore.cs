using System;
using Chinese_Name.constants;

namespace Chinese_Name.utils;

/// <summary>家风事实输入；只含值，无游戏对象或门第档位（分则 T8）。</summary>
internal struct ClanEthosFacts
{
    internal int clanSpanYears;
    internal int generalshipTerms;
    internal double siegeShares;
    internal int strictWarriorKills;
    internal int fallenGenerals;
    internal int booksAuthored;
    internal int literaryReigns;
    internal int wiseReigns;
    internal int lordshipTerms;
    internal double netCivilMerit;
    internal int usurpedReigns;
    internal int failedCoups;
    internal int rebellionFoundings;
    internal int rebelDynasties;
    internal int hegemonReigns;
    internal int plotSupporters;
}

internal struct ClanEthosScores
{
    internal double martial;
    internal double scholar;
    internal double civic;
    internal double warlord;

    internal double For(string pEthos)
    {
        switch (pEthos)
        {
            case TraitIds.ETHOS_MARTIAL: return martial;
            case TraitIds.ETHOS_SCHOLAR: return scholar;
            case TraitIds.ETHOS_CIVIC: return civic;
            case TraitIds.ETHOS_WARLORD: return warlord;
            default: return 0;
        }
    }
}

/// <summary>持久状态的值副本；Empty 显式保留旧档负一年哨兵。</summary>
internal struct ClanEthosState
{
    internal string ethos;
    internal int ethosYear;
    internal string prevEthos;
    internal int ethosShiftedYear;

    internal static ClanEthosState Empty
    {
        get { return new ClanEthosState { ethos = string.Empty, ethosYear = -1,
            prevEthos = string.Empty, ethosShiftedYear = -1 }; }
    }
}

/// <summary>分则 T8 的计分与一次更易状态机，Tools/sim 直链。</summary>
internal static class ClanEthosCore
{
    internal static ClanEthosScores Score(ClanEthosFacts pFacts)
    {
        double civil = Finite(pFacts.netCivilMerit);
        return new ClanEthosScores
        {
            martial = Sum(Sum(Weight(pFacts.generalshipTerms, LineageRules.ETHOS_GENERALSHIP_WEIGHT),
                Weight(pFacts.siegeShares, LineageRules.ETHOS_SIEGE_WEIGHT)),
                Sum(Weight(pFacts.strictWarriorKills, LineageRules.ETHOS_STRICT_KILL_WEIGHT),
                    Weight(pFacts.fallenGenerals, LineageRules.ETHOS_FALLEN_GENERAL_WEIGHT))),
            scholar = Sum(Weight(pFacts.booksAuthored, LineageRules.ETHOS_BOOK_WEIGHT),
                Sum(Weight(pFacts.literaryReigns, LineageRules.ETHOS_LITERARY_REIGN_WEIGHT),
                    Weight(pFacts.wiseReigns, LineageRules.ETHOS_WISE_REIGN_WEIGHT))),
            civic = Math.Max(0, Sum(Weight(pFacts.lordshipTerms, LineageRules.ETHOS_LORDSHIP_WEIGHT),
                Product(civil, civil < 0 ? LineageRules.ETHOS_NEGATIVE_CIVIL_MERIT_WEIGHT
                    : LineageRules.ETHOS_CIVIL_MERIT_WEIGHT))),
            warlord = Weight(pFacts.usurpedReigns, LineageRules.ETHOS_USURPED_REIGN_WEIGHT)
                + Weight(pFacts.failedCoups, LineageRules.ETHOS_FAILED_COUP_WEIGHT)
                + Weight(pFacts.rebellionFoundings, LineageRules.ETHOS_REBELLION_FOUNDING_WEIGHT)
                + Weight(pFacts.rebelDynasties, LineageRules.ETHOS_REBEL_DYNASTY_WEIGHT)
                + Weight(pFacts.hegemonReigns, LineageRules.ETHOS_HEGEMON_REIGN_WEIGHT)
                + Weight(pFacts.plotSupporters, LineageRules.ETHOS_PLOT_SUPPORT_WEIGHT)
        };
    }

    internal static ClanEthosState Evaluate(ClanEthosFacts pFacts, ClanEthosState pState, int pCurrentYear)
    {
        if (!TraitIds.IsEthos(pState.ethos)) pState = ClanEthosState.Empty;
        if (pCurrentYear < 0) return pState;

        bool first = pState.ethos == string.Empty;
        if (first)
        {
            if (pFacts.clanSpanYears < LineageRules.ETHOS_MIN_YEARS) return pState;
        }
        else
        {
            // 两项历史证据任一存在即已更易；不因部分旧档缺字段允许再次更易。
            if (pState.ethosShiftedYear >= 0 || TraitIds.IsEthos(pState.prevEthos)) return pState;
            if (pState.ethosYear < 0 || (long)pCurrentYear - pState.ethosYear < LineageRules.ETHOS_SHIFT_MIN_YEARS)
                return pState;
        }

        ClanEthosScores scores = Score(pFacts);
        string topKind = string.Empty;
        double top = 0, second = 0;
        string excluded = first ? string.Empty : pState.ethos;
        Rank(TraitIds.ETHOS_MARTIAL, scores.martial, excluded, ref topKind, ref top, ref second);
        Rank(TraitIds.ETHOS_SCHOLAR, scores.scholar, excluded, ref topKind, ref top, ref second);
        Rank(TraitIds.ETHOS_CIVIC, scores.civic, excluded, ref topKind, ref top, ref second);
        Rank(TraitIds.ETHOS_WARLORD, scores.warlord, excluded, ref topKind, ref top, ref second);

        // 比较前除比例，避免有限大分数乘比例溢出；饱和并列仍不具领先。
        if (top < LineageRules.ETHOS_THRESHOLD || top / LineageRules.ETHOS_LEAD_RATIO < second)
            return pState;
        if (!first && top / LineageRules.ETHOS_SHIFT_RATIO < Math.Max(1.0, scores.For(pState.ethos)))
            return pState;

        if (first) pState.ethosYear = pCurrentYear;
        else
        {
            pState.prevEthos = pState.ethos;
            pState.ethosShiftedYear = pCurrentYear;
        }
        pState.ethos = topKind;
        return pState;
    }

    private static void Rank(string pKind, double pScore, string pExcluded,
        ref string pTopKind, ref double pTop, ref double pSecond)
    {
        if (pKind == pExcluded) return;
        if (pScore > pTop)
        {
            pSecond = pTop;
            pTop = pScore;
            pTopKind = pKind;
        }
        else if (pScore > pSecond) pSecond = pScore;
    }

    private static double Finite(double pValue)
    {
        return double.IsNaN(pValue) || double.IsInfinity(pValue) ? 0 : pValue;
    }

    private static double Weight(double pCount, double pWeight)
    {
        return Product(Math.Max(0, Finite(pCount)), pWeight);
    }

    private static double Product(double pValue, double pWeight)
    {
        double value = pValue * pWeight;
        if (double.IsPositiveInfinity(value)) return double.MaxValue;
        if (double.IsNegativeInfinity(value)) return -double.MaxValue;
        return value;
    }

    private static double Sum(double pLeft, double pRight)
    {
        double value = pLeft + pRight;
        if (double.IsPositiveInfinity(value)) return double.MaxValue;
        if (double.IsNegativeInfinity(value)) return -double.MaxValue;
        return value;
    }
}
