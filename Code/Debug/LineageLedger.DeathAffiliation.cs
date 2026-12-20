using System.Collections.Generic;
using Newtonsoft.Json;

namespace Chinese_Name.debug;

internal sealed class DeathAffiliationRecord
{
    public long actorId = -1;
    public long? kingdomId;
    public int birthCount = -1;
}

internal static partial class LineageLedger
{
    internal const long StatelessKingdomId = -1;
    private static readonly Dictionary<long, DeathAffiliationRecord> DeathAffiliations = new Dictionary<long, DeathAffiliationRecord>();

    /// <summary>仅从仍在世人物取国属。空国属与无法核实的王国引用分开保存。</summary>
    internal static long? CaptureDeathKingdomId(Actor pActor)
    {
        if (pActor?.data == null || !pActor.isAlive()) return null;
        Kingdom kingdom = pActor.kingdom;
        if (kingdom == null) return StatelessKingdomId;
        if (kingdom.data == null || kingdom.asset == null || !kingdom.isAlive()) return null;
        if (!kingdom.isCiv()) return StatelessKingdomId;
        long id = kingdom.getID();
        return id >= 0 ? id : (long?)null;
    }

    /// <summary>调用者已确认死亡，国属实参必须来自死亡前。</summary>
    internal static void RecordDeathAffiliation(long pActorId, long? pKingdomId, int pBirthCount = -1)
    {
        if (ReadOnly || !WorldReady || !SetDeathAffiliation(pActorId, pKingdomId, pBirthCount)) return;
        _historyRevision++;
        _chroniclePending = true;
    }

    internal static bool TryReadDeathAffiliation(long pActorId, out long? pKingdomId)
    {
        bool recorded = DeathAffiliations.TryGetValue(pActorId, out var fact);
        pKingdomId = fact?.kingdomId;
        return recorded;
    }

    private static int DeathBirthCount(long actorId) =>
        DeathAffiliations.TryGetValue(actorId, out var fact) ? fact.birthCount : -1;

    private static bool SetDeathAffiliation(long pActorId, long? pKingdomId, int pBirthCount)
    {
        if (pActorId < 0 || pKingdomId < StatelessKingdomId) return false;
        if (pBirthCount < 0) pBirthCount = -1;
        if (DeathAffiliations.TryGetValue(pActorId, out var prior))
        {
            pKingdomId = prior.kingdomId ?? pKingdomId;
            if (prior.birthCount >= 0) pBirthCount = prior.birthCount;
            if (pKingdomId == prior.kingdomId && pBirthCount == prior.birthCount) return false;
        }
        DeathAffiliations[pActorId] = new DeathAffiliationRecord
        {
            actorId = pActorId, kingdomId = pKingdomId, birthCount = pBirthCount
        };
        return true;
    }

    private static void ResetDeathAffiliations() => DeathAffiliations.Clear();

    private static void LoadDeathAffiliations(List<DeathAffiliationRecord> pRows)
    {
        if (pRows == null) return;
        foreach (DeathAffiliationRecord row in pRows)
            if (row != null) SetDeathAffiliation(row.actorId, row.kingdomId, row.birthCount);
    }

    private static void WriteDeathAffiliations(JsonTextWriter pWriter)
    {
        pWriter.WritePropertyName(nameof(LedgerFileDto.deathAffiliations), false);
        pWriter.WriteStartArray();
        foreach (DeathAffiliationRecord entry in DeathAffiliations.Values)
        {
            pWriter.WriteStartObject();
            pWriter.WritePropertyName(nameof(DeathAffiliationRecord.actorId), false);
            pWriter.WriteValue(entry.actorId);
            pWriter.WritePropertyName(nameof(DeathAffiliationRecord.kingdomId), false);
            pWriter.WriteValue(entry.kingdomId);
            if (entry.birthCount >= 0)
            {
                pWriter.WritePropertyName(nameof(DeathAffiliationRecord.birthCount), false);
                pWriter.WriteValue(entry.birthCount);
            }
            pWriter.WriteEndObject();
        }
        pWriter.WriteEndArray();
    }
}
