using System;
using System.Collections.Generic;

namespace Chinese_Name.debug;

internal static class ArmyDepartureKind
{
    internal const string Rotation = "Rotation";
    internal const string Death = "Death";
    internal const string Disbanded = "Disbanded";
}

internal sealed class ArmyAffiliationRecord
{
    public int year = -1;
    public long cityId = -1L;
    public string cityName = string.Empty;
    public long kingdomId = -1L;
    public string kingdomName = string.Empty;
}

internal sealed class ArmyEngagementRecord
{
    public long warId;
    public long kingdomId;
    public long opponentId;
    public string opponentName;
    public int firstYear;
    public int lastYear;
    public List<ArmyNotableKill> notableKills = new List<ArmyNotableKill>();
}

internal sealed class ArmyNotableKill
{
    public long victimId = -1L;
    public int year = -1;
    public string victimName;
    public string killerName;
    public bool wasKing;
}

/// <summary>
/// 军团稳定事实，以原版 ArmyData.id 为唯一身份。兵员统计只记本模组已观察到的事件；
/// historyKnown=false 时，0 不能解释为历史上从未发生。
/// </summary>
internal sealed class ArmyRecord
{
    public long armyId = -1L;
    public string armyName = string.Empty;
    public int foundedYear = -1;
    public int firstObservedYear = -1;
    public bool historyKnown;
    public int serviceEntries;
    public int rotations;
    public int deaths;
    public int endedYear = -1;
    public string endKind = string.Empty;
    public HashSet<long> activeActorIds = new HashSet<long>();
    public List<ArmyAffiliationRecord> affiliations = new List<ArmyAffiliationRecord>();
    public List<ArmyEngagementRecord> engagements = new List<ArmyEngagementRecord>();
}

internal readonly struct ArmyIdentity
{
    internal readonly long ArmyId;
    internal readonly string ArmyName;
    internal readonly long CityId;
    internal readonly string CityName;
    internal readonly long KingdomId;
    internal readonly string KingdomName;
    internal readonly int FoundedYear;
    internal readonly int ObservedYear;
    internal readonly bool HistoryKnown;

    private ArmyIdentity(long armyId, string armyName, long cityId, string cityName,
        long kingdomId, string kingdomName, int foundedYear, int observedYear, bool historyKnown)
    {
        ArmyId = armyId;
        ArmyName = armyName ?? string.Empty;
        CityId = cityId;
        CityName = cityName ?? string.Empty;
        KingdomId = kingdomId;
        KingdomName = kingdomName ?? string.Empty;
        FoundedYear = foundedYear;
        ObservedYear = observedYear;
        HistoryKnown = historyKnown;
    }

    internal static ArmyIdentity Known(long armyId, string armyName, long cityId, string cityName,
        long kingdomId, string kingdomName, int foundedYear)
    {
        return new ArmyIdentity(armyId, armyName, cityId, cityName, kingdomId, kingdomName,
            foundedYear, foundedYear, true);
    }

    internal static ArmyIdentity Observed(long armyId, string armyName, long cityId, string cityName,
        long kingdomId, string kingdomName, int observedYear)
    {
        return new ArmyIdentity(armyId, armyName, cityId, cityName, kingdomId, kingdomName,
            -1, observedYear, false);
    }
}

internal static partial class LineageLedger
{
    private static readonly Dictionary<long, ArmyRecord> ArmyHistories = new Dictionary<long, ArmyRecord>();
    private static readonly Dictionary<(long army, long war, long kingdom, long opponent), ArmyEngagementRecord>
        ArmyEngagements = new Dictionary<(long, long, long, long), ArmyEngagementRecord>();
    private static readonly Dictionary<ArmyMemberKey, ArmyDepartureFrame> ArmyDepartures =
        new Dictionary<ArmyMemberKey, ArmyDepartureFrame>();

    internal static void ResetArmyHistory()
    {
        ArmyHistories.Clear();
        ArmyEngagements.Clear();
        ArmyDepartures.Clear();
    }

    internal static void LoadArmyHistories(List<ArmyRecord> records)
    {
        ArmyHistories.Clear();
        ArmyEngagements.Clear();
        ArmyDepartures.Clear();
        if (records == null) return;
        foreach (ArmyRecord raw in records)
        {
            if (raw == null || raw.armyId < 0 || ArmyHistories.ContainsKey(raw.armyId)) continue;
            raw.armyName = raw.armyName ?? string.Empty;
            raw.endKind = raw.endKind ?? string.Empty;
            raw.activeActorIds = raw.activeActorIds ?? new HashSet<long>();
            raw.affiliations = raw.affiliations ?? new List<ArmyAffiliationRecord>();
            raw.affiliations.RemoveAll(x => x == null);
            raw.engagements ??= new List<ArmyEngagementRecord>();
            raw.engagements.RemoveAll(e => e == null || e.warId < 0 || e.kingdomId < 0 || e.opponentId < 0 ||
                e.firstYear < 0 || e.lastYear < e.firstYear ||
                !ArmyEngagements.TryAdd((raw.armyId, e.warId, e.kingdomId, e.opponentId), e));
            foreach (ArmyEngagementRecord engagement in raw.engagements)
            {
                engagement.notableKills ??= new List<ArmyNotableKill>();
                var victims = new HashSet<long>();
                engagement.notableKills.RemoveAll(kill => kill == null || kill.victimId < 0 ||
                    kill.year < engagement.firstYear || kill.year > engagement.lastYear || !victims.Add(kill.victimId));
            }
            ArmyHistories.Add(raw.armyId, raw);
        }
    }

    internal static List<ArmyRecord> CopyArmyHistories()
    {
        var result = new List<ArmyRecord>(ArmyHistories.Count);
        foreach (ArmyRecord record in ArmyHistories.Values) result.Add(CopyArmyRecord(record));
        result.Sort((a, b) => a.armyId.CompareTo(b.armyId));
        return result;
    }

    internal static ArmyRecord ReadArmyHistory(long armyId)
    {
        return ArmyHistories.TryGetValue(armyId, out ArmyRecord record) ? CopyArmyRecord(record) : null;
    }

    internal static int RegistrySince(long armyId, long cityId, int year)
    {
        if (!ArmyHistories.TryGetValue(armyId, out ArmyRecord record)) return year;
        int start = year;
        for (int index = record.affiliations.Count - 1; index >= 0; index--)
        {
            ArmyAffiliationRecord entry = record.affiliations[index];
            if (entry.cityId != cityId || entry.year < 0 || entry.year > start) break;
            start = entry.year;
        }
        return start;
    }

    internal static long ReadArmyFounderKingdomId(long armyId, int foundedYear)
    {
        if (foundedYear < 0 || !ArmyHistories.TryGetValue(armyId, out ArmyRecord record) ||
            !record.historyKnown || record.foundedYear != foundedYear)
            return -1L;

        long founderId = -1L;
        foreach (ArmyAffiliationRecord affiliation in record.affiliations)
        {
            if (affiliation.year != foundedYear || affiliation.kingdomId < 0) continue;
            if (founderId >= 0 && founderId != affiliation.kingdomId) return -1L;
            founderId = affiliation.kingdomId;
        }
        return founderId;
    }

    internal static void ObserveArmyEngagement(ArmyIdentity army, long warId, long opponentId, string opponent, int year)
    {
        if (army.ArmyId < 0 || army.KingdomId < 0 || warId < 0 || opponentId < 0 || year < 0) return;
        var key = (army.ArmyId, warId, army.KingdomId, opponentId);
        if (ArmyEngagements.TryGetValue(key, out ArmyEngagementRecord record))
        {
            if (year <= record.lastYear) return;
            record.lastYear = year;
        }
        else
        {
            ObserveArmy(army);
            ArmyRecord history = ArmyHistories[army.ArmyId];
            if (history.endedYear >= 0) return;
            record = new ArmyEngagementRecord
            {
                warId = warId, kingdomId = army.KingdomId, opponentId = opponentId,
                opponentName = opponent, firstYear = year, lastYear = year
            };
            ArmyEngagements.Add(key, record);
            history.engagements.Add(record);
        }
        TouchArmyHistory();
    }

    internal static bool TryReadArmyCoverage(long armyId, out int firstObservedYear, out bool complete)
    {
        bool found = ArmyHistories.TryGetValue(armyId, out ArmyRecord record);
        firstObservedYear = found ? record.firstObservedYear : -1;
        complete = found && record.historyKnown;
        return found;
    }

    internal static void ObserveArmyNotableKill(ArmyIdentity army, long warId, long opponentId, string opponent,
        ArmyNotableKill kill)
    {
        if (kill == null || kill.victimId < 0) return;
        ObserveArmyEngagement(army, warId, opponentId, opponent, kill.year);
        if (!ArmyEngagements.TryGetValue((army.ArmyId, warId, army.KingdomId, opponentId), out var engagement) ||
            kill.year < engagement.firstYear || engagement.notableKills.Exists(entry => entry.victimId == kill.victimId))
            return;
        engagement.notableKills.Add(CopyArmyNotableKill(kill));
        TouchArmyHistory();
    }

    internal static bool ObserveArmy(ArmyIdentity identity)
    {
        if (identity.ArmyId < 0 || identity.ObservedYear < 0) return false;
        bool changed = false;
        if (!ArmyHistories.TryGetValue(identity.ArmyId, out ArmyRecord record))
        {
            record = new ArmyRecord
            {
                armyId = identity.ArmyId,
                armyName = identity.ArmyName,
                foundedYear = identity.FoundedYear,
                firstObservedYear = identity.ObservedYear,
                historyKnown = identity.HistoryKnown
            };
            ArmyHistories.Add(identity.ArmyId, record);
            changed = true;
        }
        else
        {
            if (string.IsNullOrEmpty(record.armyName) && !string.IsNullOrEmpty(identity.ArmyName))
            { record.armyName = identity.ArmyName; changed = true; }
            if (record.firstObservedYear < 0 || identity.ObservedYear < record.firstObservedYear)
            { record.firstObservedYear = identity.ObservedYear; changed = true; }
            if (record.foundedYear < 0 && identity.HistoryKnown && identity.FoundedYear >= 0)
            { record.foundedYear = identity.FoundedYear; record.historyKnown = true; changed = true; }
        }
        changed |= ObserveAffiliation(record, identity);
        if (changed) TouchArmyHistory();
        return changed;
    }

    /// <summary>读档时对齐现役名册，不把既有军籍或离线差异伪造成兵员事件。</summary>
    internal static bool ObserveArmyBaseline(ArmyIdentity identity, HashSet<long> currentActorIds)
    {
        if (identity.ArmyId < 0 || identity.ObservedYear < 0 || currentActorIds == null) return false;
        bool changed = ObserveArmy(identity);
        ArmyRecord record = ArmyHistories[identity.ArmyId];
        if (record.endedYear >= 0 || record.activeActorIds.SetEquals(currentActorIds)) return changed;
        record.activeActorIds = new HashSet<long>(currentActorIds);
        TouchArmyHistory();
        return true;
    }

    internal static bool ObserveArmyJoin(ArmyIdentity identity, long actorId, int year)
    {
        if (actorId < 0 || year < 0 || identity.ArmyId < 0 || identity.ObservedYear < 0) return false;
        ObserveArmy(identity);
        ArmyRecord record = ArmyHistories[identity.ArmyId];
        if (record.endedYear >= 0 || !record.activeActorIds.Add(actorId)) return false;
        record.serviceEntries = SaturatingIncrement(record.serviceEntries);
        TouchArmyHistory();
        return true;
    }

    internal static bool ObserveArmyDeparture(long armyId, long actorId, int year, string kind)
    {
        if (armyId < 0 || actorId < 0 || year < 0 || !ArmyHistories.TryGetValue(armyId, out ArmyRecord record))
            return false;
        var key = new ArmyMemberKey(armyId, actorId);
        if (!record.activeActorIds.Remove(actorId))
        {
            if (kind != ArmyDepartureKind.Death || !ArmyDepartures.TryGetValue(key, out ArmyDepartureFrame prior)
                || prior.Year != year || prior.Kind != ArmyDepartureKind.Rotation) return false;
            if (record.rotations > 0) record.rotations--;
            record.deaths = SaturatingIncrement(record.deaths);
            ArmyDepartures[key] = new ArmyDepartureFrame(year, ArmyDepartureKind.Death);
            TouchArmyHistory();
            return true;
        }
        if (kind == ArmyDepartureKind.Death) record.deaths = SaturatingIncrement(record.deaths);
        else if (kind == ArmyDepartureKind.Rotation) record.rotations = SaturatingIncrement(record.rotations);
        ArmyDepartures[key] = new ArmyDepartureFrame(year, kind);
        TouchArmyHistory();
        return true;
    }

    internal static bool ObserveArmyEnd(long armyId, int year, string kind)
    {
        if (armyId < 0 || year < 0 || !ArmyHistories.TryGetValue(armyId, out ArmyRecord record)) return false;
        if (record.endedYear >= 0) return false;
        record.endedYear = year;
        record.endKind = kind ?? ArmyDepartureKind.Disbanded;
        record.activeActorIds.Clear();
        TouchArmyHistory();
        return true;
    }

    private static bool ObserveAffiliation(ArmyRecord record, ArmyIdentity identity)
    {
        ArmyAffiliationRecord last = record.affiliations.Count == 0 ? null : record.affiliations[record.affiliations.Count - 1];
        if (last != null && last.cityId == identity.CityId && last.kingdomId == identity.KingdomId) return false;
        record.affiliations.Add(new ArmyAffiliationRecord
        {
            year = identity.ObservedYear,
            cityId = identity.CityId,
            cityName = identity.CityName,
            kingdomId = identity.KingdomId,
            kingdomName = identity.KingdomName
        });
        return true;
    }

    private static ArmyRecord CopyArmyRecord(ArmyRecord source)
    {
        if (source == null) return null;
        var copy = new ArmyRecord
        {
            armyId = source.armyId,
            armyName = source.armyName ?? string.Empty,
            foundedYear = source.foundedYear,
            firstObservedYear = source.firstObservedYear,
            historyKnown = source.historyKnown,
            serviceEntries = source.serviceEntries,
            rotations = source.rotations,
            deaths = source.deaths,
            endedYear = source.endedYear,
            endKind = source.endKind ?? string.Empty,
            activeActorIds = source.activeActorIds == null
                ? new HashSet<long>() : new HashSet<long>(source.activeActorIds)
        };
        if (source.affiliations != null) foreach (ArmyAffiliationRecord item in source.affiliations)
            if (item != null) copy.affiliations.Add(new ArmyAffiliationRecord
            {
                year = item.year, cityId = item.cityId, cityName = item.cityName ?? string.Empty,
                kingdomId = item.kingdomId, kingdomName = item.kingdomName ?? string.Empty
            });
        foreach (ArmyEngagementRecord item in source.engagements)
            copy.engagements.Add(new ArmyEngagementRecord
            {
                warId = item.warId, kingdomId = item.kingdomId, opponentId = item.opponentId,
                opponentName = item.opponentName, firstYear = item.firstYear, lastYear = item.lastYear,
                notableKills = item.notableKills.ConvertAll(CopyArmyNotableKill)
            });
        return copy;
    }

    private static ArmyNotableKill CopyArmyNotableKill(ArmyNotableKill kill) => new ArmyNotableKill
    {
        victimId = kill.victimId, year = kill.year, victimName = kill.victimName,
        killerName = kill.killerName, wasKing = kill.wasKing
    };

    private static int SaturatingIncrement(int value) => value == int.MaxValue ? value : value + 1;

    private static void TouchArmyHistory()
    {
        _historyRevision++;
        _chroniclePending = true;
    }

    private readonly struct ArmyMemberKey : IEquatable<ArmyMemberKey>
    {
        private readonly long _armyId;
        private readonly long _actorId;
        internal ArmyMemberKey(long armyId, long actorId) { _armyId = armyId; _actorId = actorId; }
        public bool Equals(ArmyMemberKey other) => _armyId == other._armyId && _actorId == other._actorId;
        public override bool Equals(object obj) => obj is ArmyMemberKey other && Equals(other);
        public override int GetHashCode() { unchecked { return (_armyId.GetHashCode() * 397) ^ _actorId.GetHashCode(); } }
    }

    private readonly struct ArmyDepartureFrame
    {
        internal readonly int Year;
        internal readonly string Kind;
        internal ArmyDepartureFrame(int year, string kind) { Year = year; Kind = kind ?? string.Empty; }
    }
}
