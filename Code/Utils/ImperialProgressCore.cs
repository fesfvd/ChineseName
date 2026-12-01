using System;
using Chinese_Name.constants;

namespace Chinese_Name.utils;

[Flags]
internal enum ImperialBlockFlags
{
    None = 0, TooEarly = 1, NoKing = 2, MinorKing = 4, Provisional = 8,
    Cooldown = 16, LandShort = 32, PopShort = 64
}

internal sealed class ImperialProgressEval
{
    public long kingdomId = -1L;
    public bool isEmpire = false, lostMandate = false, inOrthodoxWar = false, qualifies = false;
    public int year = 0, minYear = 0, land = 0, worldLand = 0, pop = 0, worldPop = 0;
    public float landRatio = 0f, landTargetRatio = 0f, popRatio = 0f, popTargetRatio = 0f;
    public float lostLandRatio = 0f, restoreLandRatio = 0f, readinessScore = 0f;
    public int cooldownUntil = -1, cooldownRemaining = 0, primaryBlock = 0;
    public ImperialBlockFlags blockFlags = ImperialBlockFlags.None;
}

internal static class ImperialProgressCore
{
    public static ImperialProgressEval Evaluate(int pYear, int pLand, int pWorldLand,
        int pPop, int pWorldPop, bool pHasKing, bool pAdultKing, bool pProvisional,
        int pCooldownUntil, bool pIsEmpire = false, bool pLostMandate = false, bool pInOrthodoxWar = false,
        long pKingdomId = -1L)
    {
        bool cooldown = pCooldownUntil >= pYear;
        var result = new ImperialProgressEval
        {
            kingdomId = pKingdomId,
            year = pYear, minYear = LineageRules.IMPERIAL_MIN_YEAR,
            land = pLand, worldLand = pWorldLand, pop = pPop, worldPop = pWorldPop,
            landRatio = pWorldLand > 0 ? (float)pLand / pWorldLand : 0f,
            popRatio = pWorldPop > 0 ? (float)pPop / pWorldPop : 0f,
            landTargetRatio = LineageRules.IMPERIAL_LAND_RATIO,
            popTargetRatio = LineageRules.IMPERIAL_POP_RATIO,
            lostLandRatio = LineageRules.IMPERIAL_LOST_LAND_RATIO,
            restoreLandRatio = LineageRules.IMPERIAL_RESTORE_LAND_RATIO,
            cooldownUntil = pCooldownUntil,
            cooldownRemaining = cooldown ? (int)Math.Min(int.MaxValue, (long)pCooldownUntil - pYear + 1L) : 0,
            isEmpire = pIsEmpire, lostMandate = pLostMandate, inOrthodoxWar = pInOrthodoxWar
        };
        result.qualifies = ImperialClaimCore.Qualifies(pYear, pLand, pWorldLand, pPop, pWorldPop,
            pHasKing && pAdultKing, !pProvisional, cooldown, out result.primaryBlock);
        if (pYear < result.minYear) result.blockFlags |= ImperialBlockFlags.TooEarly;
        if (!pHasKing) result.blockFlags |= ImperialBlockFlags.NoKing;
        else if (!pAdultKing) result.blockFlags |= ImperialBlockFlags.MinorKing;
        if (pProvisional) result.blockFlags |= ImperialBlockFlags.Provisional;
        if (cooldown) result.blockFlags |= ImperialBlockFlags.Cooldown;
        if (pWorldLand <= 0 || pLand <= 0 || pLand < pWorldLand * LineageRules.IMPERIAL_LAND_RATIO)
            result.blockFlags |= ImperialBlockFlags.LandShort;
        if (pWorldPop <= 0 || pPop <= 0 || pPop < pWorldPop * LineageRules.IMPERIAL_POP_RATIO)
            result.blockFlags |= ImperialBlockFlags.PopShort;
        result.readinessScore = Math.Max(0f, Math.Min(1f, Math.Min(
            result.landRatio / result.landTargetRatio, result.popRatio / result.popTargetRatio)));
        return result;
    }

    // Negative means left precedes right; stable country identity breaks equal progress ties.
    public static int CompareContenders(ImperialProgressEval pLeft, ImperialProgressEval pRight)
    {
        if (ReferenceEquals(pLeft, pRight)) return 0;
        if (pLeft == null) return 1;
        if (pRight == null) return -1;
        int value = pRight.qualifies.CompareTo(pLeft.qualifies);
        if (value != 0) return value;
        value = pRight.readinessScore.CompareTo(pLeft.readinessScore);
        if (value != 0) return value;
        value = pRight.landRatio.CompareTo(pLeft.landRatio);
        if (value != 0) return value;
        value = pRight.popRatio.CompareTo(pLeft.popRatio);
        return value != 0 ? value : pLeft.kingdomId.CompareTo(pRight.kingdomId);
    }
}
