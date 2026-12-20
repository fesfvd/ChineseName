using System;
using System.Collections.Generic;
using Chinese_Name.lineage;
using Chinese_Name.utils;
using Newtonsoft.Json;

namespace Chinese_Name.debug;

internal static class PeerageKinds29
{
    internal const string Grant = nameof(Grant), Promote = nameof(Promote), Posthumous = nameof(Posthumous),
        Restore = nameof(Restore), Inherit = nameof(Inherit), Pending = nameof(Pending), Extinct = nameof(Extinct),
        Suspended = nameof(Suspended), CrownPrince = nameof(CrownPrince), CrownRevoked = nameof(CrownRevoked),
        Perpetual = nameof(Perpetual), RevokePerpetual = nameof(RevokePerpetual), Strip = nameof(Strip);
}

internal static class PeerageSources29
{
    internal const string AutomaticRoyal = nameof(AutomaticRoyal);
}

internal sealed class PeerageRequest29
{
    public long actorId = -1, kingdomId = -1, lineId = -1, previousId = -1, reignId = -1;
    public int dynastyIndex = -1, grade;
    public string kind = string.Empty, reason = string.Empty, source = string.Empty;
    public string stem = string.Empty, stemSource = string.Empty, meritKey = string.Empty;
    internal string restorationMeritKey = string.Empty;
}

internal sealed class PeerageEvent29
{
    public long id = -1, lineId = -1, previousId = -1, actorId = -1, previousActorId = -1;
    public long kingdomId = -1, clanId = -1, founderId = -1, originKingdomId = -1, reignId = -1;
    public int dynastyIndex = -1, originDynastyIndex = -1, year = -1, grade, previousGrade;
    public string kind = string.Empty, stem = string.Empty, reason = string.Empty, source = string.Empty;
    public string meritKey = string.Empty, actorName = string.Empty, previousActorName = string.Empty, stemSource = string.Empty;
    public bool perpetual;
    public string perpetualBasis = string.Empty;
    public GenderLaw gender;
    public DescentLaw descent;
    public List<long> nobleIds = new List<long>();

    internal PeerageEvent29 Copy()
    {
        var copy = (PeerageEvent29)MemberwiseClone();
        copy.nobleIds = new List<long>(nobleIds);
        return copy;
    }
}

internal sealed class PeerageBirth29
{
    public long actorId = -1, parentEventId = -1;
    public int year = -1;
}

internal sealed class PeerageArchive29
{
    public List<PeerageEvent29> events = new List<PeerageEvent29>();
    public List<PeerageBirth29> births = new List<PeerageBirth29>();
    public List<PeerageKill29> kills = new List<PeerageKill29>();
    public List<PeerageNaturalSeat29> naturalSeats = new List<PeerageNaturalSeat29>();
}

internal static partial class LineageLedger
{
    private static readonly List<PeerageEvent29> _peerageEvents29 = new List<PeerageEvent29>();
    private static readonly List<PeerageBirth29> _peerageBirths29 = new List<PeerageBirth29>();
    private static readonly Dictionary<long, PeerageEvent29> _peerageById29 = new Dictionary<long, PeerageEvent29>();
    private static readonly Dictionary<long, List<PeerageEvent29>> _peerageByLine29 = new Dictionary<long, List<PeerageEvent29>>();
    private static readonly Dictionary<long, List<PeerageEvent29>> _peerageByActor29 = new Dictionary<long, List<PeerageEvent29>>();
    private static readonly Dictionary<long, List<PeerageEvent29>> _peerageByClan29 = new Dictionary<long, List<PeerageEvent29>>();
    private static readonly Dictionary<long, PeerageEvent29> _currentPeerage29 = new Dictionary<long, PeerageEvent29>();
    private static readonly Dictionary<long, int> _automaticPeerageGrants29 = new Dictionary<long, int>();
    private static readonly Dictionary<(long kingdomId, int dynastyIndex), int> _firstDukeYears29 =
        new Dictionary<(long, int), int>();
    private static readonly HashSet<long> _noble29 = new HashSet<long>();
    private static readonly HashSet<string> _usedPeerageMerit29 = new HashSet<string>(StringComparer.Ordinal);
    private static long _nextPeerageId29 = 1;

    internal static PeerageEvent29 CurrentPeerage29(long actorId) =>
        _currentPeerage29.TryGetValue(actorId, out var item) ? item.Copy() : null;
    internal static bool HasCurrentPeerage29(long actorId) => _currentPeerage29.ContainsKey(actorId);
    internal static bool IsNoble29(long actorId) => _noble29.Contains(actorId);
    internal static int AutomaticPeerageGrants29(long reignId) =>
        _automaticPeerageGrants29.TryGetValue(reignId, out int count) ? count : 0;
    internal static bool IsPeerageMeritUsed29(string meritKey) =>
        !string.IsNullOrEmpty(meritKey) && _usedPeerageMerit29.Contains(meritKey);
    internal static IReadOnlyList<PeerageEvent29> Peerages29(long actorId) => PeerageSnapshot29(_peerageByActor29, actorId);
    internal static IReadOnlyList<PeerageEvent29> ClanPeerages29(long clanId) => PeerageSnapshot29(_peerageByClan29, clanId);
    internal static IReadOnlyList<PeerageEvent29> PeerageLine29(long lineId) => PeerageSnapshot29(_peerageByLine29, lineId);

    // 分宗会改变现属，始封及承袭时的族籍仍按事件原文查询。
    internal static List<PeerageEvent29> CurrentClanPeerages29(long clanId)
    {
        var titles = new List<PeerageEvent29>();
        foreach (PeerageEvent29 item in _currentPeerage29.Values)
        {
            Actor holder = World.world?.units?.get(item.actorId);
            if (!IsStatisticClanMember(holder, clanId)) continue;
            var title = item.Copy();
            title.actorName = holder.getName();
            titles.Add(title);
        }
        titles.Sort((a, b) => a.grade != b.grade ? b.grade.CompareTo(a.grade) : a.lineId.CompareTo(b.lineId));
        return titles;
    }

    internal static string PeerageGrantor29(PeerageEvent29 grant)
    {
        ReignRecord match = null;
        foreach (ReignRecord reign in ReignRecordsOf(grant.kingdomId))
        {
            if (reign == null || reign.dynastyIndex != grant.dynastyIndex) continue;
            if (grant.reignId > 0)
            {
                if (reign.reignId != grant.reignId) continue;
            }
            else
            {
                // 旧档只精确到年。交接当年两任均可能在位，保留未知。
                if (grant.year < reign.year || reign.reignEndYear >= 0 && grant.year > reign.reignEndYear) continue;
                if (match != null) return string.Empty;
            }
            match = reign;
        }
        if (match != null)
        {
            if (match.accessionKind == constants.AccessionKinds.Provisional || match.IsRebelLeader) return string.Empty;
            string title = match.Title;
            if (string.IsNullOrWhiteSpace(match.toName)) return title;
            return string.IsNullOrWhiteSpace(title) ? match.toName : match.toName + "（" + title + "）";
        }

        // 长局任期正文可被裁剪，按完整即位事实和谱中姓名还原。
        if (grant.reignId > 0 && RulerByReign.TryGetValue(grant.reignId, out long rulerId)
            && _graph.TryGet(rulerId, out var ruler)) return ruler.name;
        return string.Empty;
    }

    private static IReadOnlyList<PeerageEvent29> PeerageSnapshot29(Dictionary<long, List<PeerageEvent29>> index, long id) =>
        index.TryGetValue(id, out var items) ? items.ConvertAll(item => item.Copy()).AsReadOnly() : Array.Empty<PeerageEvent29>();

    private static PeerageEvent29 PeerageHead29(long lineId) =>
        _peerageByLine29.TryGetValue(lineId, out var events) ? events[events.Count - 1] : null;

    internal static bool HoldsPeerage29(string kind) => kind == PeerageKinds29.Grant || kind == PeerageKinds29.Promote
        || kind == PeerageKinds29.Inherit || kind == PeerageKinds29.Restore
        || kind == PeerageKinds29.Perpetual || kind == PeerageKinds29.RevokePerpetual;

    private static bool IsPeerageOrder29(string kind) => kind == PeerageKinds29.Perpetual
        || kind == PeerageKinds29.RevokePerpetual || kind == PeerageKinds29.Strip;

    private static bool ConstitutesDuke29(string kind, int grade) => grade == PeerageRules29.Duke
        && (kind == PeerageKinds29.Grant || kind == PeerageKinds29.Promote);

    private static bool StartsPeerage29(string kind) => kind == PeerageKinds29.Grant || kind == PeerageKinds29.Posthumous;

    private static void IndexPeerage29(Dictionary<long, List<PeerageEvent29>> index, long id, PeerageEvent29 item)
    {
        if (id < 0) return;
        if (!index.TryGetValue(id, out var list)) index[id] = list = new List<PeerageEvent29>();
        list.Add(item);
    }

    private static void AppendPeerage29(PeerageEvent29 item)
    {
        _peerageEvents29.Add(item);
        _peerageById29.Add(item.id, item);
        IndexPeerage29(_peerageByLine29, item.lineId, item);
        IndexPeerage29(_peerageByActor29, item.actorId, item);
        if (item.previousActorId != item.actorId) IndexPeerage29(_peerageByActor29, item.previousActorId, item);
        IndexPeerage29(_peerageByClan29, item.clanId, item);
        if (_currentPeerage29.TryGetValue(item.previousActorId, out var former) && former.lineId == item.lineId)
            _currentPeerage29.Remove(item.previousActorId);
        if (HoldsPeerage29(item.kind)) _currentPeerage29.Add(item.actorId, item);
        foreach (long id in item.nobleIds) _noble29.Add(id);
        if (item.kind != PeerageKinds29.Inherit && !string.IsNullOrEmpty(item.meritKey)) _usedPeerageMerit29.Add(item.meritKey);
        if (item.kind == PeerageKinds29.Grant && item.source == PeerageSources29.AutomaticRoyal)
            _automaticPeerageGrants29[item.reignId] = AutomaticPeerageGrants29(item.reignId) + 1;
        if (ConstitutesDuke29(item.kind, item.grade))
            _firstDukeYears29.TryAdd((item.kingdomId, item.dynastyIndex), item.year);
        _nextPeerageId29 = item.id + 1;
    }

    private static PeerageArchive29 CapturePeerages29() => new PeerageArchive29
    {
        events = _peerageEvents29,
        births = _peerageBirths29,
        kills = new List<PeerageKill29>(_peerageKills29.Values),
        naturalSeats = new List<PeerageNaturalSeat29>(_peerageNaturalSeats29.Values)
    };

    private static void RestorePeerages29(PeerageArchive29 archive)
    {
        _peerageEvents29.Clear();
        _peerageBirths29.Clear();
        _peerageById29.Clear();
        _peerageByActor29.Clear();
        _peerageByClan29.Clear();
        _peerageByLine29.Clear();
        _currentPeerage29.Clear();
        _automaticPeerageGrants29.Clear();
        _firstDukeYears29.Clear();
        _noble29.Clear();
        _usedPeerageMerit29.Clear();
        _peerageKills29.Clear();
        _peerageNaturalSeats29.Clear();
        _nextPeerageId29 = 1;
        if (archive == null) return;
        if (archive.events == null || archive.births == null)
            throw new JsonSerializationException("Incomplete peerage archive");
        foreach (var item in archive.events)
        {
            if (item == null || item.id != _nextPeerageId29 || item.id == long.MaxValue || item.nobleIds == null
                || !ValidPeerageTransition29(item, PeerageHead29(item.lineId)))
                throw new JsonSerializationException("Invalid peerage event chain");
            AppendPeerage29(item);
        }
        var births = new HashSet<long>();
        foreach (var birth in archive.births)
        {
            if (birth == null || birth.actorId <= 0 || !births.Add(birth.actorId)
                || !_peerageById29.TryGetValue(birth.parentEventId, out var parent) || !HoldsPeerage29(parent.kind))
                throw new JsonSerializationException("Invalid peerage birth record");
            _peerageBirths29.Add(birth);
            _noble29.Add(birth.actorId);
        }
        if (archive.kills == null || archive.naturalSeats == null)
            throw new JsonSerializationException("Incomplete peerage evidence");
        foreach (var fact in archive.kills)
        {
            if (!ValidPeerageKill29(fact) || _peerageKills29.ContainsKey(fact.victimId))
                throw new JsonSerializationException("Invalid peerage kill evidence");
            _peerageKills29.Add(fact.victimId, fact);
        }
        foreach (var fact in archive.naturalSeats)
        {
            if (!ValidPeerageNaturalSeat29(fact)) throw new JsonSerializationException("Invalid peerage seat evidence");
            _peerageNaturalSeats29.Add((fact.kingdomId, fact.dynastyIndex, fact.actorId), fact);
        }
    }

    private static bool ValidPeerageTransition29(PeerageEvent29 item, PeerageEvent29 previous)
    {
        if (item.actorId <= 0 || item.kingdomId < 0 || item.dynastyIndex <= 0 || item.grade < 0 || item.grade > 7
            || string.IsNullOrWhiteSpace(item.stem)
            || (item.kind != PeerageKinds29.Inherit && IsPeerageMeritUsed29(item.meritKey))
            || ((!HoldsPeerage29(item.kind) || IsPeerageOrder29(item.kind)) && item.nobleIds.Count != 0)
            || item.nobleIds.Exists(id => id <= 0) || !ValidPerpetualTransition29(item, previous)
            || (item.kind == PeerageKinds29.Grant && item.source == PeerageSources29.AutomaticRoyal && item.reignId <= 0)) return false;
        if (HoldsPeerage29(item.kind) && _currentPeerage29.TryGetValue(item.actorId, out var current)
            && current != previous) return false;
        if (previous == null)
            return StartsPeerage29(item.kind) && item.lineId == item.id && item.previousId == -1 && item.grade > 0
                && item.previousActorId == -1 && item.previousGrade == 0 && item.founderId == item.actorId
                && item.originKingdomId == item.kingdomId && item.originDynastyIndex == item.dynastyIndex;
        if (item.previousId != previous.id || item.previousActorId != previous.actorId || item.previousGrade != previous.grade
            || item.founderId != previous.founderId || item.originKingdomId != previous.originKingdomId
            || item.originDynastyIndex != previous.originDynastyIndex || item.stem != previous.stem
            || item.stemSource != previous.stemSource || item.gender != previous.gender || item.descent != previous.descent) return false;
        bool sameDynasty = item.kingdomId == previous.kingdomId && item.dynastyIndex == previous.dynastyIndex;
        bool sameActor = item.actorId == previous.actorId;
        bool held = HoldsPeerage29(previous.kind);
        bool unsettled = held || previous.kind == PeerageKinds29.Pending;
        switch (item.kind)
        {
            case PeerageKinds29.Promote:
                return held && sameDynasty && sameActor && item.grade > previous.grade && (item.grade <= 5) == (previous.grade <= 5);
            case PeerageKinds29.Inherit:
                return unsettled && sameDynasty && !sameActor && item.grade > 0
                    && item.grade == PeerageSuccession29.NextGrade(previous.grade, previous.perpetual);
            case PeerageKinds29.Pending:
                return held && sameDynasty && sameActor && item.grade == previous.grade;
            case PeerageKinds29.Extinct:
                return unsettled && sameDynasty && sameActor && item.grade == 0;
            case PeerageKinds29.Suspended:
                return unsettled && sameDynasty && sameActor && item.grade == previous.grade;
            case PeerageKinds29.Restore:
                return previous.kind == PeerageKinds29.Suspended && !sameDynasty && item.grade == previous.grade;
            case PeerageKinds29.CrownPrince:
                return held && sameDynasty && sameActor && previous.grade >= 6 && item.grade == previous.grade;
            case PeerageKinds29.CrownRevoked:
                return previous.kind == PeerageKinds29.CrownPrince && sameDynasty && sameActor && item.grade == previous.grade;
            case PeerageKinds29.Perpetual:
            case PeerageKinds29.RevokePerpetual:
                return held && sameDynasty && sameActor && previous.grade == PeerageRules29.Duke && item.grade == previous.grade;
            case PeerageKinds29.Strip:
                return held && sameDynasty && sameActor && item.grade == 0;
            default:
                return false;
        }
    }
}
