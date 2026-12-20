namespace Chinese_Name.utils;

using System;
using System.Collections.Generic;
using Chinese_Name.constants;

internal sealed class DynastyPhaseObservationValue
{
    internal int year = -1;
    internal long land = -1, population = -1;
    internal long landTiles = -1, worldLand = -1, worldPopulation = -1;
    internal bool imperial, lostMandate, peaceKnown, atWar;
    internal bool? overCapacity, widespreadUnrest;
}

internal sealed class DynastyPhaseState
{
    internal int phase = DynastyPhaseCore.Inherited, pendingPhase, confirmationYears;
    internal int lastObservedYear = -1;
    internal int firstImperialClaimYear = -1;
    internal int regime = -1, peaceObservedYear = -1, peaceYears, lastWarYear = -1;
    internal long stableLand = -1, stablePopulation = -1, troughLand = -1, troughPopulation = -1;
    internal readonly List<DynastyPhaseObservationValue> observations = new();
}

internal static class DynastyPhaseCore
{
    internal const int EvidenceVersion = 6;
    internal const int Unknown = 0, Pacification = 1, Prosperity = 2, Consolidation = 3,
        Decline = 4, Revival = 5, Crisis = 6, Inherited = 7,
        Flourishing = 8, Peace = 9, Reduced = 10;

    internal static int LoyaltyBonus(int phase) => phase switch
    {
        Prosperity or Flourishing => LineageRules.DYNASTY_PHASE_LOYALTY_PROSPERITY,
        Consolidation or Peace => LineageRules.DYNASTY_PHASE_LOYALTY_CONSOLIDATION,
        Reduced => LineageRules.DYNASTY_PHASE_LOYALTY_REDUCED,
        Decline => LineageRules.DYNASTY_PHASE_LOYALTY_DECLINE,
        Revival => LineageRules.DYNASTY_PHASE_LOYALTY_REVIVAL,
        Crisis => LineageRules.DYNASTY_PHASE_LOYALTY_CRISIS,
        _ => LineageRules.DYNASTY_PHASE_LOYALTY_INHERITED
    };

    internal static int InheritPhase(int phase) => IsDistressed(phase) ? phase : Inherited;

    internal static int ImperialBonus(bool imperial) => imperial ? LineageRules.DYNASTY_PHASE_LOYALTY_IMPERIAL : 0;

    internal static int PacificationBonus(bool imperial, int firstClaimYear, int year) =>
        imperial && InPacification(firstClaimYear, year)
            ? LineageRules.DYNASTY_PHASE_LOYALTY_PACIFICATION : 0;

    internal static bool IsDistressed(int phase) => phase == Decline || phase == Crisis;

    internal static bool? WidespreadUnrest(int cities, int disloyal, int unknown)
    {
        int threshold = Math.Max(2, (cities + 2) / 3);
        if (disloyal >= threshold) return true;
        return disloyal + unknown < threshold ? false : null;
    }

    internal static bool InPacification(int firstClaimYear, int year) =>
        firstClaimYear >= 0 && year >= firstClaimYear &&
        (long)year - firstClaimYear < LineageRules.DYNASTY_PHASE_PACIFICATION_MIN_YEARS;

    internal static void BeginImperial(DynastyPhaseState state, int year)
    {
        state.phase = Pacification;
        state.firstImperialClaimYear = year;
        state.lastObservedYear = -1;
        state.troughLand = state.troughPopulation = -1;
        state.regime = 1;
        state.peaceYears = 0;
        state.peaceObservedYear = -1;
        state.observations.Clear();
        ClearPending(state);
    }

    internal static bool SetRegime(DynastyPhaseState state, bool imperial)
    {
        int regime = imperial ? 1 : 0;
        if (state.regime == regime) return false;
        state.regime = regime;
        if (!IsDistressed(state.pendingPhase)) ClearPending(state);
        bool incompatible = imperial ? state.phase == Flourishing :
            state.phase == Pacification || state.phase == Prosperity || state.phase == Peace || state.phase == Reduced;
        if (incompatible) state.phase = Inherited;
        return true;
    }

    private static int Candidate(DynastyPhaseState state, DynastyPhaseObservationValue point, DynastyPhaseObservationValue fiveYearsAgo)
    {
        CurrentBaseline(state, out long currentLand, out long currentPopulation);
        decimal? land = Ratio(point.land, currentLand);
        decimal? pop = Ratio(point.population, currentPopulation);
        decimal? lastLand = Change(point.land, fiveYearsAgo?.land ?? -1);
        decimal? lastPop = Change(point.population, fiveYearsAgo?.population ?? -1);
        if (land < LineageRules.DYNASTY_PHASE_CRISIS_LAND || pop < LineageRules.DYNASTY_PHASE_CRISIS_POPULATION)
            return Crisis;
        if (land < LineageRules.DYNASTY_PHASE_DECLINE_LAND || pop < LineageRules.DYNASTY_PHASE_DECLINE_POPULATION ||
            lastLand <= LineageRules.DYNASTY_PHASE_DECLINE_LAND_CHANGE || lastPop <= LineageRules.DYNASTY_PHASE_DECLINE_POPULATION_CHANGE ||
            point.imperial && point.overCapacity == true && point.widespreadUnrest == true)
            return Decline;

        bool pacification = point.imperial && InPacification(state.firstImperialClaimYear, point.year);
        if (!lastLand.HasValue || !lastPop.HasValue)
            return pacification ? Pacification : Unknown;

        if ((lastLand >= LineageRules.DYNASTY_PHASE_REVIVAL_CHANGE &&
                lastPop >= -LineageRules.DYNASTY_PHASE_STABLE_CHANGE &&
                Change(point.land, state.troughLand) >= LineageRules.DYNASTY_PHASE_REVIVAL_CHANGE &&
                AtLeastTrough(point.population, state.troughPopulation)) ||
            (lastPop >= LineageRules.DYNASTY_PHASE_REVIVAL_CHANGE &&
                lastLand >= -LineageRules.DYNASTY_PHASE_STABLE_CHANGE &&
                Change(point.population, state.troughPopulation) >= LineageRules.DYNASTY_PHASE_REVIVAL_CHANGE &&
                AtLeastTrough(point.land, state.troughLand)))
            return Revival;
        if (pacification) return Pacification;
        bool growth = (lastLand >= LineageRules.DYNASTY_PHASE_PROSPERITY_CHANGE &&
                       lastPop >= -LineageRules.DYNASTY_PHASE_STABLE_CHANGE) ||
                      (lastPop >= LineageRules.DYNASTY_PHASE_PROSPERITY_CHANGE &&
                       lastLand >= -LineageRules.DYNASTY_PHASE_STABLE_CHANGE);
        if (point.imperial)
        {
            if (point.lostMandate) return Reduced;
            if (point.worldLand > 0 && point.landTiles >= 0 && point.worldPopulation > 0 &&
                point.landTiles >= point.worldLand * LineageRules.DYNASTY_PHASE_EMPIRE_LAND &&
                (decimal)point.population * LineageRules.DYNASTY_PHASE_EMPIRE_POP_DENOMINATOR >=
                    (decimal)point.worldPopulation * LineageRules.DYNASTY_PHASE_EMPIRE_POP_NUMERATOR &&
                growth)
                return Prosperity;
            if (state.peaceYears >= LineageRules.DYNASTY_PHASE_PEACE_YEARS &&
                lastLand >= -LineageRules.DYNASTY_PHASE_STABLE_CHANGE &&
                lastPop >= -LineageRules.DYNASTY_PHASE_STABLE_CHANGE && HasBreakInRegionalUnrest(state))
                return Peace;
        }
        else if (growth)
            return Flourishing;
        return Consolidation;
    }

    private static bool HasBreakInRegionalUnrest(DynastyPhaseState state)
    {
        int first = Math.Max(0, state.observations.Count - LineageRules.DYNASTY_PHASE_CONFIRMATION_YEARS);
        for (int i = state.observations.Count - 1; i >= first; i--)
        {
            if (state.observations[i].widespreadUnrest == false) return true;
        }
        return false;
    }

    internal static bool Observe(DynastyPhaseState state, DynastyPhaseObservationValue point)
    {
        if (point.year < 0 || point.year <= state.lastObservedYear) return false;
        SetRegime(state, point.imperial);
        if (state.phase == Pacification && !InPacification(state.firstImperialClaimYear, point.year))
            state.phase = Inherited;
        if (point.year != state.lastObservedYear + 1)
        {
            ClearPending(state);
            state.observations.Clear();
        }
        state.lastObservedYear = point.year;
        int baselineYear = point.year - LineageRules.DYNASTY_PHASE_CURRENT_YEARS + 1;
        state.observations.RemoveAll(p => p.year < baselineYear);
        state.observations.Add(point);
        UpdateStableScale(state);
        if (point.atWar) state.lastWarYear = Math.Max(state.lastWarYear, point.year);
        state.peaceYears = point.peaceKnown && !point.atWar && state.peaceObservedYear == point.year - 1 &&
            state.lastWarYear < point.year - 1 ? state.peaceYears + 1 : 0;
        state.peaceObservedYear = point.peaceKnown ? point.year : -1;
        if (IsDistressed(state.phase) || state.phase == Revival) UpdateTrough(state, point);

        DynastyPhaseObservationValue baseline = FiveYearsAgo(state);
        int next = Candidate(state, point, baseline);
        if (next == Unknown) { ClearPending(state); return true; }
        if (next == state.phase) { ClearPending(state); return true; }
        if (next != state.pendingPhase)
        {
            state.pendingPhase = next;
            state.confirmationYears = 0;
        }
        if (++state.confirmationYears >= LineageRules.DYNASTY_PHASE_CONFIRMATION_YEARS)
        {
            if (IsDistressed(next) && !IsDistressed(state.phase)) UpdateTrough(state, point);
            if (!IsDistressed(next) && next != Revival) state.troughLand = state.troughPopulation = -1;
            state.phase = next;
            ClearPending(state);
        }
        return true;
    }

    internal static void CurrentBaseline(DynastyPhaseState state, out long land, out long population)
    {
        land = population = -1;
        int window = LineageRules.DYNASTY_PHASE_HISTORY_YEARS;
        for (int end = window - 1; end < state.observations.Count; end++)
        {
            long minimumLand = long.MaxValue, minimumPopulation = long.MaxValue;
            int start = end - window + 1;
            bool continuous = true;
            for (int i = start; i <= end; i++)
            {
                DynastyPhaseObservationValue p = state.observations[i];
                if (p.year != state.observations[start].year + i - start) { continuous = false; break; }
                minimumLand = Math.Min(minimumLand, p.land);
                minimumPopulation = Math.Min(minimumPopulation, p.population);
            }
            if (!continuous) continue;
            land = Math.Max(land, minimumLand);
            population = Math.Max(population, minimumPopulation);
        }
    }

    internal static DynastyPhaseObservationValue FiveYearsAgo(DynastyPhaseState state)
    {
        int first = state.observations.Count - LineageRules.DYNASTY_PHASE_OBSERVATIONS;
        if (first < 0) return null;
        bool landKnown = true, populationKnown = true;
        for (int i = first; i < state.observations.Count; i++)
        {
            DynastyPhaseObservationValue point = state.observations[i];
            if (point.year != state.lastObservedYear - (state.observations.Count - 1 - i))
                return null;
            landKnown &= point.land >= 0;
            populationKnown &= point.population >= 0;
        }
        DynastyPhaseObservationValue start = state.observations[first];
        return new DynastyPhaseObservationValue { year = start.year,
            land = landKnown ? start.land : -1, population = populationKnown ? start.population : -1 };
    }

    internal static void UpdateStableScale(DynastyPhaseState state)
    {
        int count = state.observations.Count;
        int window = LineageRules.DYNASTY_PHASE_HISTORY_YEARS;
        if (count < window) return;
        long land = long.MaxValue, population = long.MaxValue;
        int firstYear = state.observations[count - window].year;
        for (int i = 0; i < window; i++)
        {
            DynastyPhaseObservationValue sample = state.observations[count - window + i];
            if (sample.year != firstYear + i) return;
            land = Math.Min(land, sample.land);
            population = Math.Min(population, sample.population);
        }
        state.stableLand = Math.Max(state.stableLand, land);
        state.stablePopulation = Math.Max(state.stablePopulation, population);
    }

    private static void UpdateTrough(DynastyPhaseState state, DynastyPhaseObservationValue point)
    {
        if (point.land >= 0 && (state.troughLand < 0 || point.land < state.troughLand)) state.troughLand = point.land;
        if (point.population >= 0 && (state.troughPopulation < 0 || point.population < state.troughPopulation))
            state.troughPopulation = point.population;
    }

    private static decimal? Ratio(long current, long baseline) => current >= 0 && baseline > 0 ? (decimal)current / baseline : null;
    private static decimal? Change(long current, long baseline) => Ratio(current, baseline) - 1m;
    private static bool AtLeastTrough(long current, long trough) =>
        current >= 0 && trough >= 0 && current >= trough * (1m - LineageRules.DYNASTY_PHASE_STABLE_CHANGE);

    private static void ClearPending(DynastyPhaseState state)
    {
        state.pendingPhase = Unknown;
        state.confirmationYears = 0;
    }
}
