using System.Collections.Generic;

namespace Chinese_Name.debug;

/// <summary>实际发生的新授与成书。旧任补录和续段只保留原履历，不生成本表。</summary>
internal sealed class ClanCareerFact
{
    public string kind = string.Empty;
    public long sourceId = -1;
    public int occurrence = -1;
    public long actorId = -1;
    public long clanId = -1;
    public int year = -1;
}

internal static partial class LineageLedger
{
    private static readonly Dictionary<(string, long, int), ClanCareerFact> _clanCareerFacts =
        new Dictionary<(string, long, int), ClanCareerFact>();

    private static void LoadClanCareerFacts(List<ClanCareerFact> facts)
    {
        if (facts == null) return;
        foreach (ClanCareerFact fact in facts)
            if (fact != null && fact.sourceId >= 0 && fact.year >= 0 &&
                (fact.kind == "Lordship" || fact.kind == "Generalship" || fact.kind == "Book"))
            {
                var key = (fact.kind, fact.sourceId, fact.occurrence);
                if (!_clanCareerFacts.ContainsKey(key)) _clanCareerFacts.Add(key, fact);
            }
    }

    private static bool RecordClanCareerFact(string kind, long sourceId, int occurrence, long actorId, long clanId)
    {
        if (ReadOnly || !WorldReady || sourceId < 0) return false;
        var key = (kind, sourceId, occurrence);
        if (_clanCareerFacts.ContainsKey(key)) return false;
        _clanCareerFacts.Add(key, new ClanCareerFact { kind = kind, sourceId = sourceId,
            occurrence = occurrence, actorId = actorId, clanId = clanId, year = Date.getCurrentYear() });
        _historyRevision++;
#if !LEDGER_SIM
#if !CN_SHARE
        if (Chinese_Name.diagnostics.RuntimeAuditBridge.ObserveEstates)
            Chinese_Name.diagnostics.RuntimeAuditBridge.QueueEstate(kind, new { sourceId, occurrence, actorId, clanId });
#endif
#endif
        return true;
    }

    internal static List<ClanCareerFact> CopyClanCareerFacts()
    {
        var facts = new List<ClanCareerFact>(_clanCareerFacts.Count);
        foreach (ClanCareerFact fact in _clanCareerFacts.Values)
            facts.Add(new ClanCareerFact { kind = fact.kind, sourceId = fact.sourceId,
                occurrence = fact.occurrence, actorId = fact.actorId, clanId = fact.clanId, year = fact.year });
        return facts;
    }
}
