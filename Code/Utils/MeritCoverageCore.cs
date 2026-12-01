using System;
using System.Collections.Generic;

namespace Chinese_Name.utils;

[Flags]
internal enum MeritCoverageIssue
{
    None = 0,
    LegacyUnknown = 1,
    SamplingGap = 2,
    CollectionFailure = 4,
    ObservationUnknown = 8,
    BeforeTracking = 16,
    StatisticsUnknown = 32
}

internal enum MeritCollectionPhase
{
    WarBoundary = -3, DynastyBoundary = -2,
    AnnualCity = -1,
    LeaderBefore, LeaderAfter, RemovalBefore, RemovalAfter, TransferBefore, TransferAfter,
    CityRemoval, PresenceReset, SiegePresence, SiegeProgress, SiegeCommit, SiegeSettlement,
    SiegeAbort, SiegeIdentity,
    GeneralshipStart = 14, GeneralshipEnd, GeneralshipDisband, GeneralshipKill, GeneralshipAllegiance
}

/// <summary>已观察年份的闭区间；缺省年份未知，不能用作完整采集证明。</summary>
internal sealed class MeritObservationSpan
{
    public int firstYear = -1;
    public int lastYear = -1;
}

internal static class MeritCoverageCore
{
    internal const int CollectionVersion = 1;

    /// <summary>合并实际观察到的年份；离任期间没有观察，不把首末年份之间自动补齐。</summary>
    internal static void MergeObservation(List<MeritObservationSpan> spans, int firstYear, int lastYear)
    {
        if (spans == null || firstYear <= 0 || lastYear < firstYear) return;
        for (int i = spans.Count - 1; i >= 0; i--)
            if (!ValidObservation(spans[i])) spans.RemoveAt(i);
        spans.Add(new MeritObservationSpan { firstYear = firstYear, lastYear = lastYear });
        spans.Sort(CompareObservations);
        int count = 0;
        for (int i = 0; i < spans.Count; i++)
        {
            MeritObservationSpan next = spans[i];
            if (count > 0 && next.firstYear <= (long)spans[count - 1].lastYear + 1L)
                spans[count - 1].lastYear = Math.Max(spans[count - 1].lastYear, next.lastYear);
            else spans[count++] = next;
        }
        if (count < spans.Count) spans.RemoveRange(count, spans.Count - count);
    }

    /// <summary>只读核验整个闭区间；未知、空证据或任何未观察年份都不能证明完整。</summary>
    internal static bool CoversObservation(IList<MeritObservationSpan> spans, int firstYear, int lastYear)
    {
        if (spans == null || spans.Count == 0 || firstYear <= 0 || lastYear < firstYear) return false;
        var ordered = new List<MeritObservationSpan>(spans.Count);
        for (int i = 0; i < spans.Count; i++)
            if (ValidObservation(spans[i])) ordered.Add(spans[i]);
        ordered.Sort(CompareObservations);
        long nextYear = firstYear;
        foreach (MeritObservationSpan span in ordered)
        {
            if (span.lastYear < nextYear) continue;
            if (span.firstYear > nextYear) return false;
            nextYear = (long)span.lastYear + 1L;
            if (nextYear > lastYear) return true;
        }
        return false;
    }

    private static bool ValidObservation(MeritObservationSpan span)
    {
        return span != null && span.firstYear > 0 && span.lastYear >= span.firstYear;
    }

    private static int CompareObservations(MeritObservationSpan left, MeritObservationSpan right)
    {
        int first = left.firstYear.CompareTo(right.firstYear);
        return first != 0 ? first : left.lastYear.CompareTo(right.lastYear);
    }
}
