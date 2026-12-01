using System;
using System.Collections.Generic;
using Chinese_Name.constants;

namespace Chinese_Name.utils;

/// <summary>宪法5.10纯判定；随机输入由调用方给出，排期与动机从不产生案件。</summary>
internal static class UsurpationCore
{
    internal static bool HasMotive(int rulerTotal, int candidateTotal, int rulerWar, int candidateWar)
    {
        long lead = (long)candidateTotal - rulerTotal;
        return (rulerTotal < LineageRules.USURPATION_WEAK_RULER_TOTAL &&
                candidateTotal >= LineageRules.USURPATION_WEAK_CANDIDATE_TOTAL &&
                lead >= LineageRules.USURPATION_WEAK_TOTAL_LEAD) ||
               (candidateTotal >= LineageRules.USURPATION_STRONG_TOTAL &&
                lead >= LineageRules.USURPATION_STRONG_TOTAL_LEAD) ||
               (candidateWar >= LineageRules.USURPATION_WAR_MIN &&
                (long)candidateWar - rulerWar >= LineageRules.USURPATION_WAR_LEAD);
    }

    internal static double IntentMultiplier(bool ambitious, bool domineeringRegent, bool loyal, bool filialToRoyalKin,
        bool orderlyWithHeir = false, bool deliberate = false, bool riskTaking = false, bool strengthAdmiring = false,
        double successPercent = LineageRules.USURPATION_UNFAVORABLE_BELOW, int rulerTotal = 0)
    {
        double encourage = ambitious ? LineageRules.USURPATION_AMBITIOUS :
            domineeringRegent ? LineageRules.USURPATION_DOMINEERING : 1;
        double suppress = filialToRoyalKin ? LineageRules.USURPATION_FILIAL :
            loyal ? LineageRules.USURPATION_LOYAL : 1;
        if (orderlyWithHeir) suppress = Math.Min(suppress, LineageRules.USURPATION_ORDERLY);
        if (strengthAdmiring && rulerTotal >= LineageRules.USURPATION_ADMIRED_RULER_TOTAL)
            suppress = Math.Min(suppress, LineageRules.USURPATION_STRENGTH_ADMIRING);
        if (successPercent < LineageRules.USURPATION_UNFAVORABLE_BELOW)
        {
            if (deliberate) suppress = Math.Min(suppress, LineageRules.USURPATION_DELIBERATE);
            if (riskTaking) encourage = Math.Max(encourage, LineageRules.USURPATION_RISK_TAKING);
        }
        return encourage * suppress;
    }

    internal static double SuccessPercent(int candidateWar, int rulerWar, bool actualRegent,
        bool hasTerritory, int cityTroops, int capitalTroops)
    {
        double troops = 0;
        long sum = (long)cityTroops + capitalTroops;
        if (hasTerritory && cityTroops >= 0 && capitalTroops >= 0 && sum > 0)
            troops = LineageRules.USURPATION_TROOP_FACTOR * ((double)cityTroops - capitalTroops) / sum;
        double war = Math.Max(-LineageRules.USURPATION_WAR_LIMIT,
            Math.Min(LineageRules.USURPATION_WAR_LIMIT, (double)candidateWar - rulerWar));
        return Math.Max(LineageRules.USURPATION_SUCCESS_MIN, Math.Min(LineageRules.USURPATION_SUCCESS_MAX,
            LineageRules.USURPATION_SUCCESS_BASE + war + troops +
            (actualRegent ? LineageRules.USURPATION_REGENT_BONUS : 0)));
    }

    internal static bool TryKillPredecessorPercent(bool cruelOrBloodthirsty, bool benevolent, out double percent)
    {
        percent = double.NaN;
        if (cruelOrBloodthirsty && benevolent) return false;
        percent = benevolent ? LineageRules.USURPATION_KILL_BENEVOLENT :
            cruelOrBloodthirsty ? LineageRules.USURPATION_KILL_CRUEL : LineageRules.USURPATION_KILL_ORDINARY;
        return true;
    }

    /// <summary>一次原版人物尝试的保留选项。</summary>
    internal static double InclusionProbability(double baseWeight, double reserveWeight, double multiplier)
    {
        if (!Finite(baseWeight) || !Finite(reserveWeight) || !Finite(multiplier) ||
            baseWeight <= 0 || reserveWeight <= 0 || multiplier < 0) return double.NaN;
        double weight = baseWeight * multiplier;
        if (!Finite(weight) || !Finite(weight + reserveWeight)) return double.NaN;
        return weight / (weight + reserveWeight);
    }

    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    internal static bool IncludeInAttempt(double baseWeight, double reserveWeight, double multiplier, double roll)
    {
        double probability = InclusionProbability(baseWeight, reserveWeight, multiplier);
        return roll >= 0 && roll < 1 && roll < probability;
    }

    internal static void ShapeAttempt<T>(IList<T> pool, T coup, double baseWeight, double reserveWeight,
        double multiplier, Func<double> random)
    {
        bool present = false;
        for (int i = pool.Count - 1; i >= 0; i--)
            if (EqualityComparer<T>.Default.Equals(pool[i], coup)) { pool.RemoveAt(i); present = true; }
        if (!present || !IncludeInAttempt(baseWeight, reserveWeight, multiplier, random())) return;
        double weight = baseWeight * multiplier;
        double u = random();
        if (!(u > 0 && u < 1) || weight <= 0) return;
        double coupTime = -Math.Log(u) / weight;
        int position = 0;
        double time = 0;
        for (int remaining = pool.Count; remaining > 0; remaining--)
        {
            u = random();
            if (!(u > 0 && u < 1)) return;
            time += -Math.Log(u) / remaining;
            if (time > coupTime) break;
            position++;
        }
        pool.Insert(position, coup);
    }

    internal static bool ReviewDue(int year, int accessionYear, int cooldownUntilYear,
        int nextReviewYear, long reviewedReignId, long activeAttemptId)
    {
        if (accessionYear < 0 || (long)year - accessionYear < LineageRules.USURPATION_FIRST_REVIEW_YEARS ||
            year < cooldownUntilYear || activeAttemptId >= 0) return false;
        return reviewedReignId < 0 || nextReviewYear < 0 || year >= nextReviewYear;
    }

    internal static bool CancelPreparing(bool preparing, bool stillValid) => preparing && !stillValid;

    internal static bool Eligible(bool alive, bool adult, bool ownCountry, bool hasClan, bool isRuler,
        bool nearRoyalKin, bool holdsOffice, bool protectionKnown, bool motive, bool protectedRuler) =>
        alive && adult && ownCountry && hasClan && !isRuler && (nearRoyalKin || holdsOffice) &&
        protectionKnown && motive && !protectedRuler;
}
