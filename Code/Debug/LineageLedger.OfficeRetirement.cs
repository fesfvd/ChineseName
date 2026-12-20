using System;
using System.Collections.Generic;

namespace Chinese_Name.debug;

/// <summary>官员主动致仕事实。按人物与职位类型留一条，不把死亡或被免职误记为致仕。</summary>
internal sealed class OfficeRetirementRecord
{
    public long actorId = -1L;
    public bool military;
    public long kingdomId = -1L;
    public int dynastyIndex = -1;
    public long officeId = -1L;
    public long successorId = -1L;
    public int year = -1;
}

internal static partial class LineageLedger
{
    private static readonly List<OfficeRetirementRecord> _officeRetirements =
        new List<OfficeRetirementRecord>();
    private static readonly Dictionary<OfficeRetirementKey, OfficeRetirementRecord> _officeRetirementsByKey =
        new Dictionary<OfficeRetirementKey, OfficeRetirementRecord>();

    private struct OfficeRetirementKey : IEquatable<OfficeRetirementKey>
    {
        private readonly long _actorId;
        private readonly bool _military;

        internal OfficeRetirementKey(long actorId, bool military)
        {
            _actorId = actorId;
            _military = military;
        }

        public bool Equals(OfficeRetirementKey other)
        {
            return _actorId == other._actorId && _military == other._military;
        }

        public override bool Equals(object obj)
        {
            return obj is OfficeRetirementKey && Equals((OfficeRetirementKey)obj);
        }

        public override int GetHashCode()
        {
            unchecked { return (_actorId.GetHashCode() * 397) ^ (_military ? 1 : 0); }
        }
    }

    private static void ResetOfficeRetirements()
    {
        _officeRetirements.Clear();
        _officeRetirementsByKey.Clear();
    }

    private static void LoadOfficeRetirements(List<OfficeRetirementRecord> records)
    {
        if (records == null) return;
        for (int i = 0; i < records.Count; i++)
        {
            OfficeRetirementRecord record = records[i];
            if (record == null || record.actorId < 0L) continue;
            OfficeRetirementKey key = BuildOfficeRetirementKey(record.actorId, record.military);
            if (_officeRetirementsByKey.ContainsKey(key)) continue;
            _officeRetirements.Add(record);
            _officeRetirementsByKey.Add(key, record);
        }
    }

    private static OfficeRetirementKey BuildOfficeRetirementKey(long actorId, bool military)
    {
        return new OfficeRetirementKey(actorId, military);
    }

    /// <summary>同类职位是否已有主动致仕事实；死亡、战死和被免职不自动满足此项。</summary>
    internal static bool HasOfficeRetirement(long actorId, bool military)
    {
        return actorId >= 0L && _officeRetirementsByKey.ContainsKey(BuildOfficeRetirementKey(actorId, military));
    }

    /// <summary>读取致仕履历副本，避免调用方修改账本内部事实。</summary>
    internal static bool TryGetOfficeRetirement(long actorId, bool military,
        out OfficeRetirementRecord result)
    {
        OfficeRetirementRecord record;
        if (_officeRetirementsByKey.TryGetValue(BuildOfficeRetirementKey(actorId, military), out record))
        {
            result = CopyOfficeRetirement(record);
            return true;
        }
        result = null;
        return false;
    }

    private static OfficeRetirementRecord CopyOfficeRetirement(OfficeRetirementRecord record)
    {
        return new OfficeRetirementRecord {
            actorId = record.actorId,
            military = record.military,
            kingdomId = record.kingdomId,
            dynastyIndex = record.dynastyIndex,
            officeId = record.officeId,
            successorId = record.successorId,
            year = record.year
        };
    }

    /// <summary>记录一次主动致仕；人物与职位类型幂等，首次记录保留任职上下文。</summary>
    internal static bool RecordOfficeRetirement(long actorId, bool military, long kingdomId,
        long officeId, long successorId, int year)
    {
        if (ReadOnly || !WorldReady || actorId < 0L) return false;
        OfficeRetirementKey key = BuildOfficeRetirementKey(actorId, military);
        if (_officeRetirementsByKey.ContainsKey(key)) return false;

        OfficeRetirementRecord record = new OfficeRetirementRecord {
            actorId = actorId,
            military = military,
            kingdomId = kingdomId,
            dynastyIndex = CurrentDynastyIndex(kingdomId),
            officeId = officeId,
            successorId = successorId,
            year = year
        };
        _officeRetirements.Add(record);
        _officeRetirementsByKey.Add(key, record);
        if (year == Date.getCurrentYear())
            RecordBiographyTraitBoundary(World.world?.units?.get(actorId), year, "Departure",
                military ? "MilitaryOffice" : "Lordship", officeId, kingdomId);
        _historyRevision++;
        RequestChronicleFlush();
        return true;
    }

    private static int CurrentDynastyIndex(long kingdomId)
    {
        CountryRecord country;
        if (kingdomId < 0L || !TryGetCountry(kingdomId, out country) || country == null) return -1;
        DynastyRecord dynasty = country.Current();
        return dynasty == null ? -1 : dynasty.index;
    }
}
