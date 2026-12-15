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
    public int legacyTier = -1;
    public double serviceTime = -1;
    public double serviceSince = -1;
    [NonSerialized] internal int serviceYears = -1;

    internal double NextAnniversary => serviceSince + (serviceYears + 1) * VeteranCore.YearDuration - serviceTime;
}

internal readonly struct VeteranSaveRecord
{
    internal readonly long ActorId;
    internal readonly int FirstObservedYear;
    internal readonly int PendingYear;
    internal readonly int LastSettledYear;
    internal readonly int CompletedYears;
    internal readonly int LegacyTier;
    internal readonly double ServiceTime;
    internal readonly double ServiceSince;

    internal VeteranSaveRecord(VeteranRecord pRecord)
    {
        ActorId = pRecord.actorId;
        FirstObservedYear = pRecord.firstObservedYear;
        PendingYear = pRecord.pendingYear;
        LastSettledYear = pRecord.lastSettledYear;
        CompletedYears = pRecord.completedYears;
        LegacyTier = pRecord.legacyTier;
        ServiceTime = pRecord.serviceTime;
        ServiceSince = pRecord.serviceSince;
    }
}

internal static partial class LineageLedger
{
    private static readonly object VeteranLock = new object();
    private static readonly ConcurrentDictionary<long, VeteranRecord> Veterans =
        new ConcurrentDictionary<long, VeteranRecord>();
    private static readonly HashSet<long> PendingVeterans = new HashSet<long>();
    private static readonly SortedSet<(double due, long id)> ServiceAnniversaries = new SortedSet<(double, long)>();

    private static void ResetVeterans()
    {
        lock (VeteranLock)
        {
            Veterans.Clear();
            PendingVeterans.Clear();
            ServiceAnniversaries.Clear();
        }
    }

    private static void LoadVeterans(List<VeteranRecord> records)
    {
        if (records == null) return;
        lock (VeteranLock)
        {
            foreach (VeteranRecord record in records)
            {
                if (record == null || record.actorId < 0 || (record.firstObservedYear < 0 && record.serviceTime < 0) ||
                    !Veterans.TryAdd(record.actorId, record)) continue;
                // 只在旧档首次载入时冻结原有档位，后续交战只更新参战年。
                if (record.legacyTier < 0)
                    record.legacyTier = record.completedYears >= 10 ? 3 : record.completedYears >= 5 ? 2 : record.completedYears >= 2 ? 1 : 0;
                if (record.serviceTime >= 0)
                {
                    record.serviceYears = (int)(record.serviceTime / VeteranCore.YearDuration);
                    if (record.serviceSince >= 0) ServiceAnniversaries.Add((record.NextAnniversary, record.actorId));
                }
                if (record.firstObservedYear >= 0 && record.pendingYear >= record.firstObservedYear && record.pendingYear > record.lastSettledYear)
                    PendingVeterans.Add(record.actorId);
                else
                    record.pendingYear = -1;
            }
        }
    }

    private static VeteranSaveRecord[] CaptureVeteranSaveSnapshot()
    {
        lock (VeteranLock)
        {
            var result = new VeteranSaveRecord[Veterans.Count];
            int index = 0;
            foreach (VeteranRecord record in Veterans.Values)
                result[index++] = new VeteranSaveRecord(record);
            return result;
        }
    }

    internal static VeteranProgress ReadVeteran(long actorId)
    {
        return Veterans.TryGetValue(actorId, out VeteranRecord record)
            ? new VeteranProgress(record.firstObservedYear, Volatile.Read(ref record.completedYears),
                Volatile.Read(ref record.serviceYears), record.legacyTier)
            : VeteranProgress.Unknown;
    }

    internal static IEnumerable<long> ServingVeterans()
    {
        foreach (var entry in Veterans)
            if (entry.Value.serviceSince >= 0) yield return entry.Key;
    }

    internal static IEnumerable<long> VeteransWithBonus()
    {
        foreach (KeyValuePair<long, VeteranRecord> entry in Veterans)
            if (ReadVeteran(entry.Key).Tier > 0)
                yield return entry.Key;
    }

    internal static void SetVeteranService(long actorId, bool serving, double now)
    {
        if (actorId < 0 || now < 0 || !WorldReady || ReadOnly) return;
        lock (VeteranLock)
        {
            if (!Veterans.TryGetValue(actorId, out VeteranRecord record))
            {
                if (!serving) return;
                record = new VeteranRecord { actorId = actorId, legacyTier = 0 };
                Veterans.TryAdd(actorId, record);
            }
            if (serving == (record.serviceSince >= 0)) return;
            if (serving)
            {
                record.serviceTime = Math.Max(0, record.serviceTime);
                record.serviceSince = now;
                Volatile.Write(ref record.serviceYears, (int)(record.serviceTime / VeteranCore.YearDuration));
                ServiceAnniversaries.Add((record.NextAnniversary, actorId));
            }
            else
            {
                ServiceAnniversaries.Remove((record.NextAnniversary, actorId));
                record.serviceTime += Math.Max(0, now - record.serviceSince);
                record.serviceSince = -1;
                Volatile.Write(ref record.serviceYears, (int)(record.serviceTime / VeteranCore.YearDuration));
            }
            _chroniclePending = true;
        }
    }

    internal static void AdvanceVeteranService(double now, Action<long> promote)
    {
        if (!WorldReady || ReadOnly) return;
        lock (VeteranLock)
        {
            while (ServiceAnniversaries.Count > 0 && ServiceAnniversaries.Min.due <= now)
            {
                var next = ServiceAnniversaries.Min;
                ServiceAnniversaries.Remove(next);
                VeteranRecord record = Veterans[next.id];
                int previous = ReadVeteran(next.id).Tier;
                int years = (int)((record.serviceTime + (now - record.serviceSince)) / VeteranCore.YearDuration);
                Volatile.Write(ref record.serviceYears, Math.Max(record.serviceYears + 1, years));
                ServiceAnniversaries.Add((record.NextAnniversary, next.id));
                if (ReadVeteran(next.id).Tier > previous) promote(next.id);
            }
        }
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
                record = new VeteranRecord { actorId = actorId, firstObservedYear = year, legacyTier = 0 };
                Veterans.TryAdd(actorId, record);
            }
            if (year <= record.pendingYear || year <= record.lastSettledYear ||
                year < record.firstObservedYear) return false;
            if (record.firstObservedYear < 0) record.firstObservedYear = year;
            Volatile.Write(ref record.pendingYear, year);
            PendingVeterans.Add(actorId);
            _chroniclePending = true;
            return true;
        }
    }

    internal static void SettleVeterans(int year, Func<long, bool> isAlive)
    {
        if (year < 0 || !WorldReady || ReadOnly) return;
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
                    Volatile.Write(ref record.completedYears, record.completedYears + 1);
                }
                Volatile.Write(ref record.lastSettledYear, pendingYear);
                Volatile.Write(ref record.pendingYear, -1);
                _chroniclePending = true;
                return true;
            });
        }
    }
}
