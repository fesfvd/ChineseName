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

    internal static (double RebellionMultiplier, double CoupBonus) TraitBonuses(Func<string, bool> hasTrait)
    {
        if (hasTrait(TraitIds.HEGEMON))
            return (LineageRules.REBELLION_HEGEMON_WEIGHT, LineageRules.USURPATION_TOP_TRAIT_BONUS);
        if (hasTrait(TraitIds.SUN_FACE) || hasTrait(TraitIds.MANDATE))
            return (LineageRules.REBELLION_EXCEPTIONAL_TRAIT_WEIGHT, LineageRules.USURPATION_TOP_TRAIT_BONUS);
        if (hasTrait(TraitIds.PHOENIX) || hasTrait(TraitIds.STRATEGIST))
            return (LineageRules.REBELLION_EXCEPTIONAL_TRAIT_WEIGHT, LineageRules.USURPATION_OTHER_TRAIT_BONUS);
        return (1, 0);
    }

    internal static double SuccessPercent(int candidateWar, int rulerWar, bool actualRegent,
        int rulerPrestige, double coupBonus = 0, double guardPoints = 0)
    {
        double war = Math.Max(-LineageRules.USURPATION_WAR_LIMIT,
            Math.Min(LineageRules.USURPATION_WAR_LIMIT, (double)candidateWar - rulerWar));
        double unopposed = Math.Max(LineageRules.USURPATION_SUCCESS_MIN,
            Math.Min(LineageRules.USURPATION_SUCCESS_MAX, LineageRules.USURPATION_SUCCESS_BASE + war +
                coupBonus + guardPoints + (actualRegent ? LineageRules.USURPATION_REGENT_BONUS : 0)));
        return Math.Max(0, unopposed - Math.Min(40, rulerPrestige));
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
        double multiplier, Func<double> random, T rebellion = default, double rebellionMultiplier = 1,
        T foreignWar = default, double foreignWarMultiplier = 1, T contest = default, double contestWeight = 0)
    {
        int coupTickets = coup is null ? 0 : TakeTickets(pool, coup);
        double coupTime = coupTickets != 0 && IncludeInAttempt(baseWeight, reserveWeight, multiplier, random())
            ? DrawArrival(baseWeight * multiplier, random) : double.PositiveInfinity;
        int rebellionTickets = rebellion is not null && rebellionMultiplier > 1 ? TakeTickets(pool, rebellion) : 0;
        double rebellionTime = rebellionTickets != 0
            ? DrawArrival(rebellionTickets * rebellionMultiplier, random) : double.PositiveInfinity;
        int warTickets = foreignWar is not null && foreignWarMultiplier > 1 ? TakeTickets(pool, foreignWar) : 0;
        double warTime = warTickets != 0
            ? DrawArrival(warTickets * foreignWarMultiplier, random) : double.PositiveInfinity;
        var arrivals = new List<(T Option, double Time)>(4);
        if (contest is not null && contestWeight > 0 && TakeTickets(pool, contest) > 0)
            arrivals.Add((contest, DrawArrival(1.5 * contestWeight, random)));
        if (!double.IsPositiveInfinity(coupTime)) arrivals.Add((coup, coupTime));
        if (!double.IsPositiveInfinity(rebellionTime)) arrivals.Add((rebellion, rebellionTime));
        if (!double.IsPositiveInfinity(warTime)) arrivals.Add((foreignWar, warTime));
        if (arrivals.Count == 0) return;
        arrivals.Sort((left, right) => left.Time.CompareTo(right.Time));

        // 原版已均匀打乱普通票。按剩余票数生成相邻名次的间隔，再插入加权候选。
        // 同一阴谋的原版票可重复，原版开始尝试时仍只尝试一次。
        int position = 0;
        int arrival = 0;
        double time = 0;
        for (int remaining = pool.Count; remaining > 0; remaining--)
        {
            time += DrawArrival(remaining, random);
            while (arrival < arrivals.Count && time > arrivals[arrival].Time)
            {
                pool.Insert(position++, arrivals[arrival++].Option);
            }
            if (arrival == arrivals.Count) return;
            position++;
        }
        while (arrival < arrivals.Count) pool.Insert(position++, arrivals[arrival++].Option);
    }

    private static int TakeTickets<T>(IList<T> pool, T option)
    {
        int count = 0;
        for (int i = pool.Count - 1; i >= 0; i--)
        {
            if (!EqualityComparer<T>.Default.Equals(pool[i], option)) continue;
            pool.RemoveAt(i);
            count++;
        }
        return count;
    }

    private static double DrawArrival(double weight, Func<double> random) => -Math.Log(1 - random()) / weight;

    internal static bool ReviewDue(int year, int accessionYear, int cooldownUntilYear,
        int nextReviewYear, long reviewedReignId, long activeAttemptId)
    {
        if (accessionYear < 0 || (long)year - accessionYear < LineageRules.USURPATION_FIRST_REVIEW_YEARS ||
            year < cooldownUntilYear || activeAttemptId >= 0) return false;
        return reviewedReignId < 0 || nextReviewYear < 0 || year >= nextReviewYear;
    }

    internal static bool CancelPreparing(bool preparing, bool stillValid) => preparing && !stillValid;

    internal static bool Eligible(bool alive, bool adult, bool ownCountry, bool hasClan, bool isRuler,
        bool female, bool elf, bool territorialLord, bool royalKin, bool lawfulHeir,
        int reignYears, bool ownChild, bool hasLawfulChild,
        bool protectionKnown, bool motive, bool protectedRuler) =>
        alive && adult && ownCountry && hasClan && !isRuler && (!female || elf) && !territorialLord &&
        royalKin && lawfulHeir && protectionKnown && motive && !protectedRuler &&
        (!RulerPrestigeCore.IsLongReign(reignYears) || !hasLawfulChild || ownChild);
}
