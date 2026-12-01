namespace Chinese_Name.utils;

using System.Collections.Generic;
using Chinese_Name.constants;

/// <summary>纯值快照；账本 DTO 的转换只在阶段服务中进行。</summary>
internal sealed class DynastyPhaseObservationValue
{
    internal int year = -1;
    internal long land = -1, population = -1, worldLand = -1, worldPopulation = -1;
}

internal sealed class DynastyPhaseState
{
    internal int phase;
    internal int pendingPhase;
    internal int confirmationYears;
    internal int lastObservedYear = -1;
    internal int pacificationStartedYear = -1;
    internal readonly List<DynastyPhaseObservationValue> observations = new List<DynastyPhaseObservationValue>();
}

/// <summary>宪法 §5.11：同期份额与本国五年增长分算，每年最多确认一条阶段边。</summary>
internal static class DynastyPhaseCore
{
    internal const int Unknown = 0, Pacification = 1, Prosperity = 2, Consolidation = 3,
        Decline = 4, Revival = 5, Crisis = 6;

    internal static int LoyaltyBonus(int phase)
    {
        switch (phase)
        {
            case Pacification: return LineageRules.DYNASTY_PHASE_LOYALTY_PACIFICATION;
            case Prosperity: return LineageRules.DYNASTY_PHASE_LOYALTY_PROSPERITY;
            case Consolidation: return LineageRules.DYNASTY_PHASE_LOYALTY_CONSOLIDATION;
            case Decline: return LineageRules.DYNASTY_PHASE_LOYALTY_DECLINE;
            case Revival: return LineageRules.DYNASTY_PHASE_LOYALTY_REVIVAL;
            case Crisis: return LineageRules.DYNASTY_PHASE_LOYALTY_CRISIS;
            default: return 0;
        }
    }

    /// <summary>未知量保持 null；OR 任一已证真即可成立，不把未知转换为零。</summary>
    internal static int Candidate(int phase, decimal? share, decimal? growth, bool landNotReduced, bool populationNotReduced)
    {
        bool prosperous = share >= (decimal)LineageRules.DYNASTY_PHASE_PROSPERITY_SHARE && growth >= 0m;
        switch (phase)
        {
            case Pacification:
                if (prosperous) return Prosperity;
                if (growth <= (decimal)LineageRules.DYNASTY_PHASE_STAGNATION_GROWTH) return Consolidation;
                break;
            case Prosperity:
                if (share < (decimal)LineageRules.DYNASTY_PHASE_PROSPERITY_EXIT_SHARE
                    || growth <= (decimal)LineageRules.DYNASTY_PHASE_STAGNATION_GROWTH) return Consolidation;
                break;
            case Consolidation:
                if (growth <= (decimal)LineageRules.DYNASTY_PHASE_DECLINE_GROWTH) return Decline;
                if (prosperous) return Prosperity;
                break;
            case Decline:
                if (share < (decimal)LineageRules.DYNASTY_PHASE_CRISIS_SHARE
                    && growth <= (decimal)LineageRules.DYNASTY_PHASE_CRISIS_GROWTH) return Crisis;
                if (growth >= (decimal)LineageRules.DYNASTY_PHASE_REVIVAL_GROWTH && landNotReduced && populationNotReduced) return Revival;
                break;
            case Crisis:
                if (growth >= (decimal)LineageRules.DYNASTY_PHASE_REVIVAL_GROWTH && landNotReduced && populationNotReduced) return Revival;
                break;
            case Revival:
                if (prosperous) return Prosperity;
                if (growth >= 0m && growth < (decimal)LineageRules.DYNASTY_PHASE_REVIVAL_GROWTH
                    && share.HasValue) return Consolidation;
                if (growth <= (decimal)LineageRules.DYNASTY_PHASE_DECLINE_GROWTH) return Decline;
                break;
        }
        return phase;
    }

    /// <returns>是否消费了一个新观察年（同年或倒退不会改变状态）。</returns>
    internal static bool Observe(DynastyPhaseState state, DynastyPhaseObservationValue point)
    {
        if (state == null || point == null || point.year < 0 || point.year <= state.lastObservedYear) return false;
        bool consecutive = state.lastObservedYear >= 0 && point.year == state.lastObservedYear + 1;
        if (!consecutive) ClearPending(state);
        state.lastObservedYear = point.year;
        int baselineYear = point.year - LineageRules.DYNASTY_PHASE_HISTORY_YEARS;
        state.observations.RemoveAll(p => p == null || p.year < baselineYear || p.year >= point.year);
        DynastyPhaseObservationValue baseline = state.observations.Find(p => p.year == baselineYear);
        state.observations.Add(point);
        while (state.observations.Count > LineageRules.DYNASTY_PHASE_OBSERVATIONS) state.observations.RemoveAt(0);

        decimal? share = point.land >= 0 && point.population >= 0 && point.worldLand > 0 && point.worldPopulation > 0
            ? (decimal)LineageRules.DYNASTY_PHASE_LAND_WEIGHT * point.land / point.worldLand
                + (decimal)LineageRules.DYNASTY_PHASE_POPULATION_WEIGHT * point.population / point.worldPopulation : (decimal?)null;
        decimal? growth = baseline != null && baseline.land > 0 && baseline.population > 0 && point.land >= 0 && point.population >= 0
            ? (decimal)LineageRules.DYNASTY_PHASE_LAND_WEIGHT * ((decimal)point.land / baseline.land - 1m)
                + (decimal)LineageRules.DYNASTY_PHASE_POPULATION_WEIGHT * ((decimal)point.population / baseline.population - 1m) : (decimal?)null;
        int next = Candidate(state.phase, share, growth, baseline != null && point.land >= baseline.land,
            baseline != null && point.population >= baseline.population);
        if (next == state.phase) { ClearPending(state); return true; }
        if (state.pendingPhase != next) { state.pendingPhase = next; state.confirmationYears = 0; }
        if (state.confirmationYears < LineageRules.DYNASTY_PHASE_CONFIRMATION_YEARS) state.confirmationYears++;
        bool pacificationLocked = state.phase == Pacification && state.pacificationStartedYear >= 0
            && point.year - state.pacificationStartedYear < LineageRules.DYNASTY_PHASE_PACIFICATION_MIN_YEARS;
        if (!pacificationLocked && state.confirmationYears >= LineageRules.DYNASTY_PHASE_CONFIRMATION_YEARS)
        {
            state.phase = next;
            ClearPending(state);
        }
        return true;
    }

    private static void ClearPending(DynastyPhaseState state)
    {
        state.pendingPhase = Unknown;
        state.confirmationYears = 0;
    }
}
