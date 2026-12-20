using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.lineage;

namespace Chinese_Name.debug;

internal static partial class LineageLedger
{
    internal static ReignRecord ReadFormerReignForIdentity(long actorId)
    {
        if (!_actorReigns.TryGetValue(actorId, out var entries)) return null;
        ReignRecord latest = null;
        foreach (var entry in entries)
        {
            ReignRecord record = entry.record;
            if (record == null || record.accessionKind == AccessionKinds.Provisional) continue;
            if (latest == null || (record.year, record.reignId).CompareTo((latest.year, latest.reignId)) > 0)
                latest = record;
        }
        return latest != null && latest.reignEndYear >= 0 && latest.endKind != ReignEndKind.Death ? latest : null;
    }

    internal static IReadOnlyList<PeerageEvent29> ReadRestorablePeerages29(long kingdomId, int dynastyIndex, long actorId)
    {
        var links = RestorationHistory(kingdomId, dynastyIndex);
        if (links.Count == 0) return Array.Empty<PeerageEvent29>();
        var repository = KinIndex.For(_graph).Repository;
        var result = new List<PeerageEvent29>();
        foreach (var events in _peerageByLine29.Values)
        {
            PeerageEvent29 head = events[events.Count - 1];
            if (head.kind == PeerageKinds29.Suspended && links.Exists(link =>
                link.sourceKingdomId == head.kingdomId && link.sourceDynastyIndex == head.dynastyIndex)
                && (head.actorId == actorId || repository.IsLegalDescendant(head.founderId, actorId, head.descent)))
                result.Add(head.Copy());
        }
        result.Sort((left, right) => (right.grade, right.id).CompareTo((left.grade, left.id)));
        return result;
    }
}
