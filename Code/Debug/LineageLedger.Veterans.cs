using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

internal sealed class VeteranRecord
{
    public long actorId = -1L;
    public int firstObservedYear = -1;
    public int pendingYear = -1;
    public int lastSettledYear = -1;
    public int completedYears;
}

internal static partial class LineageLedger
{
    private static readonly object VeteranLock = new object();
    private static readonly ConcurrentDictionary<long, VeteranRecord> Veterans =
        new ConcurrentDictionary<long, VeteranRecord>();
    private static readonly HashSet<long> PendingVeterans = new HashSet<long>();

    private static void ResetVeterans()
    {
        lock (VeteranLock)
        {
            Veterans.Clear();
            PendingVeterans.Clear();
        }
    }

    private static void LoadVeterans(List<VeteranRecord> records)
    {
        if (records == null) return;
        lock (VeteranLock)
        {
            foreach (VeteranRecord record in records)
            {
                if (record == null || record.actorId < 0 || record.firstObservedYear < 0 ||
                    !Veterans.TryAdd(record.actorId, record)) continue;
                if (record.pendingYear >= record.firstObservedYear && record.pendingYear > record.lastSettledYear)
                    PendingVeterans.Add(record.actorId);
                else
                    record.pendingYear = -1;
            }
        }
    }

    private static List<VeteranRecord> CopyVeterans()
    {
        lock (VeteranLock)
        {
            var result = new List<VeteranRecord>(Veterans.Count);
            foreach (VeteranRecord record in Veterans.Values)
            {
                result.Add(new VeteranRecord {
                    actorId = record.actorId, firstObservedYear = record.firstObservedYear,
                    pendingYear = record.pendingYear, lastSettledYear = record.lastSettledYear,
                    completedYears = record.completedYears
                });
            }
            return result;
        }
    }

    internal static VeteranProgress ReadVeteran(long actorId)
    {
        return Veterans.TryGetValue(actorId, out VeteranRecord record)
            ? new VeteranProgress(record.firstObservedYear, Volatile.Read(ref record.completedYears))
            : VeteranProgress.Unknown;
    }

    internal static IEnumerable<long> VeteransWithBonus()
    {
        foreach (KeyValuePair<long, VeteranRecord> entry in Veterans)
            if (VeteranCore.GetTier(Volatile.Read(ref entry.Value.completedYears)) != 0)
                yield return entry.Key;
    }

    internal static bool NeedsVeteranCombat(long actorId, int year)
    {
        if (actorId < 0 || year < 0) return false;
        return !Veterans.TryGetValue(actorId, out VeteranRecord record) ||
            (year >= record.firstObservedYear && year > Volatile.Read(ref record.pendingYear) &&
             year > Volatile.Read(ref record.lastSettledYear));
    }

    internal static bool RecordVeteranCombat(long actorId, int year)
    {
        if (actorId < 0 || year < 0 || !WorldReady || ReadOnly) return false;
        lock (VeteranLock)
        {
            if (!Veterans.TryGetValue(actorId, out VeteranRecord record))
            {
                record = new VeteranRecord { actorId = actorId, firstObservedYear = year };
                Veterans.TryAdd(actorId, record);
            }
            if (year <= record.pendingYear || year <= record.lastSettledYear ||
                year < record.firstObservedYear) return false;
            Volatile.Write(ref record.pendingYear, year);
            PendingVeterans.Add(actorId);
            _chroniclePending = true;
            return true;
        }
    }

    internal static List<long> SettleVeterans(int year, Func<long, bool> isAlive)
    {
        var promoted = new List<long>();
        if (year < 0 || !WorldReady || ReadOnly) return promoted;
        lock (VeteranLock)
        {
            // 有效年度入口只读待结算人物。跨年后发现更早的残留资格时缺当年存活证据。
            PendingVeterans.RemoveWhere(actorId =>
            {
                VeteranRecord record = Veterans[actorId];
                int pendingYear = record.pendingYear;
                if (pendingYear > year) return false;
                if (pendingYear == year && isAlive(actorId))
                {
                    int previousTier = VeteranCore.GetTier(record.completedYears);
                    Volatile.Write(ref record.completedYears, record.completedYears + 1);
                    if (VeteranCore.GetTier(record.completedYears) != previousTier) promoted.Add(actorId);
                }
                Volatile.Write(ref record.lastSettledYear, pendingYear);
                Volatile.Write(ref record.pendingYear, -1);
                _chroniclePending = true;
                return true;
            });
        }
        return promoted;
    }
}
