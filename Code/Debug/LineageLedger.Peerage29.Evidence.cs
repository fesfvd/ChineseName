using System;
using System.Collections.Generic;

namespace Chinese_Name.debug;

internal sealed class PeerageKill29
{
    public long actorId = -1, victimId = -1, kingdomId = -1, victimKingdomId = -1, warId = -1;
    public int dynastyIndex = -1, year = -1, grade;
    public string place = string.Empty;
    public string MeritKey => "peerage-kill:" + victimId.ToString(System.Globalization.CultureInfo.InvariantCulture);
    internal PeerageKill29 Copy() => (PeerageKill29)MemberwiseClone();
}

internal sealed class PeerageNaturalSeat29
{
    public long actorId = -1, kingdomId = -1;
    public int dynastyIndex = -1, year = -1, rank = -1;
    public string meritKey = string.Empty;
    internal PeerageNaturalSeat29 Copy() => (PeerageNaturalSeat29)MemberwiseClone();
}

internal static partial class LineageLedger
{
    private static readonly Dictionary<long, PeerageKill29> _peerageKills29 = new Dictionary<long, PeerageKill29>();
    private static readonly Dictionary<(long, int, long), PeerageNaturalSeat29> _peerageNaturalSeats29 =
        new Dictionary<(long, int, long), PeerageNaturalSeat29>();

    internal static bool RecordPeerageKill29(PeerageKill29 fact)
    {
        if (ReadOnly || !WorldReady || !ValidPeerageKill29(fact) || _peerageKills29.ContainsKey(fact.victimId)) return false;
        _peerageKills29.Add(fact.victimId, fact.Copy());
        RequestChronicleFlush();
        return true;
    }

    internal static IReadOnlyList<PeerageKill29> PeerageKills29(long kingdomId, int dynastyIndex)
    {
        var rows = new List<PeerageKill29>();
        foreach (var fact in _peerageKills29.Values)
            if (fact.kingdomId == kingdomId && fact.dynastyIndex == dynastyIndex) rows.Add(fact.Copy());
        return rows.AsReadOnly();
    }

    internal static bool RecordPeerageNaturalSeat29(PeerageNaturalSeat29 fact)
    {
        if (ReadOnly || !WorldReady || !ValidPeerageNaturalSeat29(fact)) return false;
        var key = (fact.kingdomId, fact.dynastyIndex, fact.actorId);
        if (_peerageNaturalSeats29.TryGetValue(key, out var previous) && previous.rank <= fact.rank) return false;
        _peerageNaturalSeats29[key] = fact.Copy();
        RequestChronicleFlush();
        return true;
    }

    internal static PeerageNaturalSeat29 NaturalPeerageSeat29(long kingdomId, int dynastyIndex, long actorId) =>
        _peerageNaturalSeats29.TryGetValue((kingdomId, dynastyIndex, actorId), out var fact) ? fact.Copy() : null;

    private static bool ValidPeerageKill29(PeerageKill29 fact) => fact != null && fact.actorId > 0 && fact.victimId > 0
        && fact.actorId != fact.victimId && fact.kingdomId >= 0 && fact.victimKingdomId >= 0
        && fact.kingdomId != fact.victimKingdomId && fact.warId >= 0 && fact.dynastyIndex > 0
        && fact.year >= 0 && (fact.grade == 1 || fact.grade == 2);

    private static bool ValidPeerageNaturalSeat29(PeerageNaturalSeat29 fact) => fact != null && fact.actorId > 0
        && fact.kingdomId >= 0 && fact.dynastyIndex > 0 && fact.year >= 0 && fact.rank > 0;
}
