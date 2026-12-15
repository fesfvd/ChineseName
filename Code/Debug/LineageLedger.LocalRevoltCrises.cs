using System;
using System.Collections.Generic;

namespace Chinese_Name.debug;

internal enum LocalRevoltReservationResult
{
    Reserved,
    AlreadyCommitted,
    ReservationPending,
    CapacityLimit,
    LegacyHold,
    Unavailable
}

internal sealed class LocalRevoltCityReservation
{
    public long caseId, cityId;
    public long targetKingdomId = -1;
    public int year, baseCityCount;
    public bool committed;
}

internal sealed class LocalRevoltCrisisRecord
{
    public long id, kingdomId, openingReignId;
    public int startedYear, lastCaseYear;
    public int closedYear = -1, quietSinceYear = -1, baseCityCount = -1;
    public bool legacyHold;
    public List<long> caseIds = new List<long>();
    public List<long> legacyCaseIds = new List<long>();
    public List<LocalRevoltCityReservation> cities = new List<LocalRevoltCityReservation>();
}

internal static partial class LineageLedger
{
    private const int LocalRevoltQuietYears = 10;
    private static readonly List<LocalRevoltCrisisRecord> _localRevoltCrises = new List<LocalRevoltCrisisRecord>();
    private static readonly Dictionary<long, LocalRevoltCrisisRecord> _activeLocalRevoltCrises = new Dictionary<long, LocalRevoltCrisisRecord>();
    private static readonly Dictionary<long, LocalRevoltCrisisRecord> _localRevoltCrisesByCase = new Dictionary<long, LocalRevoltCrisisRecord>();
    private static readonly Dictionary<long, MilitarySuccessionCase> _localRevoltCases = new Dictionary<long, MilitarySuccessionCase>();

    internal static long[] ActiveLocalRevoltKingdoms()
    {
        var ids = new long[_activeLocalRevoltCrises.Count];
        _activeLocalRevoltCrises.Keys.CopyTo(ids, 0);
        Array.Sort(ids);
        return ids;
    }

    internal static IEnumerable<long> LocalRevoltWarIds(long kingdomId)
    {
        if (!_activeLocalRevoltCrises.TryGetValue(kingdomId, out LocalRevoltCrisisRecord crisis)) yield break;
        foreach (long caseId in crisis.caseIds)
            if (_localRevoltCases[caseId].warId >= 0) yield return _localRevoltCases[caseId].warId;
        foreach (long caseId in crisis.legacyCaseIds)
            if (_localRevoltCases[caseId].warId >= 0) yield return _localRevoltCases[caseId].warId;
    }

    internal static bool IsLocalRevoltCase(long caseId) =>
        _localRevoltCrisesByCase.TryGetValue(caseId, out LocalRevoltCrisisRecord crisis) && crisis.caseIds.Contains(caseId);

    internal static long LocalRevoltCrisisId(long caseId) =>
        _localRevoltCrisesByCase.TryGetValue(caseId, out LocalRevoltCrisisRecord crisis) ? crisis.id : -1;

    internal static void OpenLocalRevoltCase(MilitarySuccessionCase item)
    {
        if (item == null || item.id < 1 || item.coupId >= 0 || _localRevoltCrisesByCase.ContainsKey(item.id)) return;
        LocalRevoltCrisisRecord crisis = GetOrCreateLocalRevoltCrisis(item);
        RegisterLocalRevoltCase(crisis, item, false);
        crisis.lastCaseYear = Math.Max(crisis.lastCaseYear, item.year);
        crisis.quietSinceYear = -1;
        MarkMilitarySuccessionDirty();
    }

    internal static void MaintainLocalRevoltCrisis(long kingdomId, int year, bool relatedWarActive, bool kingdomGone)
    {
        if (!_activeLocalRevoltCrises.TryGetValue(kingdomId, out LocalRevoltCrisisRecord crisis)) return;
        if (kingdomGone)
        {
            CloseLocalRevoltCrisis(crisis, year);
            return;
        }
        if (relatedWarActive || crisis.cities.Exists(city => !city.committed) ||
            crisis.caseIds.Exists(IsPendingLocalRevoltCase) || crisis.legacyCaseIds.Exists(IsPendingLocalRevoltCase))
        {
            if (crisis.quietSinceYear < 0) return;
            crisis.quietSinceYear = -1;
            MarkMilitarySuccessionDirty();
            return;
        }
        if (crisis.quietSinceYear < 0)
        {
            crisis.quietSinceYear = year;
            MarkMilitarySuccessionDirty();
        }
        else if (year - crisis.quietSinceYear >= LocalRevoltQuietYears)
            CloseLocalRevoltCrisis(crisis, year);
    }

    internal static LocalRevoltCityReservation ReadLocalRevoltReservation(MilitarySuccessionCase item, long cityId)
    {
        if (!_localRevoltCrisesByCase.TryGetValue(item.id, out LocalRevoltCrisisRecord crisis)) return null;
        return crisis.cities.Find(city => city.caseId == item.id && city.cityId == cityId);
    }

    internal static LocalRevoltReservationResult TryReserveLocalRevoltCity(MilitarySuccessionCase item,
        long cityId, int year, int currentCityCount, long targetKingdomId = -1)
    {
        if (!_localRevoltCrisesByCase.TryGetValue(item.id, out LocalRevoltCrisisRecord crisis) ||
            crisis.closedYear >= 0 || cityId < 0 || year < 0 || currentCityCount < 1)
            return LocalRevoltReservationResult.Unavailable;
        if (crisis.legacyHold) return LocalRevoltReservationResult.LegacyHold;
        foreach (LocalRevoltCityReservation city in crisis.cities)
        {
            if (city.cityId == cityId && city.committed) return LocalRevoltReservationResult.AlreadyCommitted;
            if (city.cityId == cityId && city.caseId == item.id && city.targetKingdomId == targetKingdomId)
                return LocalRevoltReservationResult.Reserved;
        }
        if (crisis.cities.Exists(city => !city.committed)) return LocalRevoltReservationResult.ReservationPending;
        int baseCityCount = crisis.baseCityCount > 0 ? crisis.baseCityCount : currentCityCount;
        int capacity = Math.Max(1, (int)(baseCityCount * 3L / 10));
        int caseCount = 0;
        foreach (LocalRevoltCityReservation city in crisis.cities)
            if (city.caseId == item.id) caseCount++;
        if (caseCount >= capacity) return LocalRevoltReservationResult.CapacityLimit;

        crisis.cities.Add(new LocalRevoltCityReservation
        {
            caseId = item.id, cityId = cityId, year = year,
            baseCityCount = baseCityCount, targetKingdomId = targetKingdomId
        });
        MarkMilitarySuccessionDirty();
        return LocalRevoltReservationResult.Reserved;
    }

    internal static bool CommitLocalRevoltCity(MilitarySuccessionCase item, long cityId, long targetKingdomId)
    {
        if (!_localRevoltCrisesByCase.TryGetValue(item.id, out LocalRevoltCrisisRecord crisis) || crisis.closedYear >= 0)
            return false;
        LocalRevoltCityReservation reservation = ReadLocalRevoltReservation(item, cityId);
        if (reservation == null || targetKingdomId < 0 || targetKingdomId == crisis.kingdomId ||
            (reservation.targetKingdomId >= 0 && reservation.targetKingdomId != targetKingdomId)) return false;
        if (reservation.committed) return true;

        reservation.targetKingdomId = targetKingdomId;
        reservation.committed = true;
        if (crisis.baseCityCount < 0) crisis.baseCityCount = reservation.baseCityCount;
        MarkMilitarySuccessionDirty();
        return true;
    }

    internal static bool ReleaseLocalRevoltCity(MilitarySuccessionCase item, long cityId)
    {
        if (!_localRevoltCrisesByCase.TryGetValue(item.id, out LocalRevoltCrisisRecord crisis) || crisis.closedYear >= 0)
            return false;
        LocalRevoltCityReservation reservation = ReadLocalRevoltReservation(item, cityId);
        if (reservation == null || reservation.committed) return false;
        crisis.cities.Remove(reservation);
        MarkMilitarySuccessionDirty();
        return true;
    }

    private static bool IsPendingLocalRevoltCase(long caseId)
    {
        string result = _localRevoltCases[caseId].result;
        return string.IsNullOrEmpty(result) || result == "VictoryPendingTransfer";
    }

    private static void CloseLocalRevoltCrisis(LocalRevoltCrisisRecord crisis, int year)
    {
        crisis.closedYear = year;
        _activeLocalRevoltCrises.Remove(crisis.kingdomId);
        MarkMilitarySuccessionDirty();
    }

    private static LocalRevoltCrisisRecord GetOrCreateLocalRevoltCrisis(MilitarySuccessionCase item)
    {
        if (_activeLocalRevoltCrises.TryGetValue(item.kingdomId, out LocalRevoltCrisisRecord crisis)) return crisis;
        // 始案 ID 已全局持久化，作为轮次 ID 可沿用同一条编号序列。
        crisis = new LocalRevoltCrisisRecord
        {
            id = item.id, kingdomId = item.kingdomId, openingReignId = item.targetReignId,
            startedYear = item.year, lastCaseYear = item.year
        };
        _activeLocalRevoltCrises.Add(crisis.kingdomId, crisis);
        _localRevoltCrises.Add(crisis);
        return crisis;
    }

    private static void RegisterLocalRevoltCase(LocalRevoltCrisisRecord crisis, MilitarySuccessionCase item, bool legacy)
    {
        (legacy ? crisis.legacyCaseIds : crisis.caseIds).Add(item.id);
        _localRevoltCrisesByCase.Add(item.id, crisis);
        _localRevoltCases.Add(item.id, item);
    }

    private static void ResetLocalRevoltCrises()
    {
        _activeLocalRevoltCrises.Clear();
        _localRevoltCrisesByCase.Clear();
        _localRevoltCases.Clear();
        _localRevoltCrises.Clear();
    }

    private static void LoadLocalRevoltCrises(LedgerFileDto dto)
    {
        if (dto.localRevoltCrises == null)
        {
            MigrateLegacyLocalRevoltCrises();
            return;
        }

        var cases = new Dictionary<long, MilitarySuccessionCase>(_militarySuccessions.Count);
        foreach (MilitarySuccessionCase item in _militarySuccessions) cases.Add(item.id, item);
        var crisisIds = new HashSet<long>();
        foreach (LocalRevoltCrisisRecord crisis in dto.localRevoltCrises)
        {
            if (crisis == null || crisis.id < 1 || crisis.kingdomId < 0 || !crisisIds.Add(crisis.id) ||
                crisis.caseIds == null || crisis.legacyCaseIds == null || crisis.cities == null)
                throw new InvalidOperationException("地方危机轮身份失配");
            foreach (long caseId in crisis.caseIds) RestoreLocalRevoltCase(crisis, caseId, cases);
            foreach (long caseId in crisis.legacyCaseIds) RestoreLocalRevoltCase(crisis, caseId, cases);
            var cityIds = new HashSet<long>();
            int pending = 0;
            foreach (LocalRevoltCityReservation city in crisis.cities)
            {
                if (city == null || city.cityId < 0 || !cityIds.Add(city.cityId) ||
                    !crisis.caseIds.Contains(city.caseId) || city.year < 0 || city.baseCityCount < 1 ||
                    city.targetKingdomId == crisis.kingdomId || (city.committed && city.targetKingdomId < 0))
                    throw new InvalidOperationException("地方倒戈事务身份失配");
                if (!city.committed) pending++;
            }
            if (pending > 1) throw new InvalidOperationException("同一地方危机轮存在多个未确认转属");
            if (crisis.closedYear < 0) _activeLocalRevoltCrises.Add(crisis.kingdomId, crisis);
            _localRevoltCrises.Add(crisis);
        }
    }

    private static void RestoreLocalRevoltCase(LocalRevoltCrisisRecord crisis, long caseId,
        Dictionary<long, MilitarySuccessionCase> cases)
    {
        if (!cases.TryGetValue(caseId, out MilitarySuccessionCase item) ||
            item.kingdomId != crisis.kingdomId || item.coupId >= 0)
            throw new InvalidOperationException("地方案件与危机轮归属失配");
        _localRevoltCrisesByCase.Add(caseId, crisis);
        _localRevoltCases.Add(caseId, item);
    }

    private static void MigrateLegacyLocalRevoltCrises()
    {
        foreach (MilitarySuccessionCase item in _militarySuccessions)
        {
            if (item.coupId >= 0 || (!string.IsNullOrEmpty(item.result) && item.result != "VictoryPendingTransfer")) continue;
            LocalRevoltCrisisRecord crisis = GetOrCreateLocalRevoltCrisis(item);
            RegisterLocalRevoltCase(crisis, item, true);
            crisis.lastCaseYear = Math.Max(crisis.lastCaseYear, item.year);
            if (item.originalCities.Count > 0 && (crisis.baseCityCount < 0 || item.year < crisis.startedYear))
                crisis.baseCityCount = item.originalCities.Count;
            if (item.year < crisis.startedYear)
            {
                crisis.startedYear = item.year;
                crisis.openingReignId = item.targetReignId;
            }
            // 旧 mobilized 缺实际转属因果，无法复原总额，封至该轮静默结束。
            crisis.legacyHold = true;
        }
    }
}
