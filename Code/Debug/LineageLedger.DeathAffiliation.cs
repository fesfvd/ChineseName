using System.Collections.Generic;
using Newtonsoft.Json;

namespace Chinese_Name.debug;

internal sealed class DeathAffiliationRecord
{
    public long actorId = -1;
    public long? kingdomId;
}

internal static partial class LineageLedger
{
    internal const long StatelessKingdomId = -1;
    private static readonly Dictionary<long, long?> DeathAffiliations = new Dictionary<long, long?>();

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
    internal static void RecordDeathAffiliation(long pActorId, long? pKingdomId)
    {
        if (ReadOnly || !WorldReady || !SetDeathAffiliation(pActorId, pKingdomId)) return;
        _historyRevision++;
        _chroniclePending = true;
    }

    internal static bool TryReadDeathAffiliation(long pActorId, out long? pKingdomId) =>
        DeathAffiliations.TryGetValue(pActorId, out pKingdomId);

    private static bool SetDeathAffiliation(long pActorId, long? pKingdomId)
    {
        if (pActorId < 0 || pKingdomId < StatelessKingdomId) return false;
        if (DeathAffiliations.TryGetValue(pActorId, out long? prior) && (prior.HasValue || !pKingdomId.HasValue))
            return false;
        DeathAffiliations[pActorId] = pKingdomId;
        return true;
    }

    private static void ResetDeathAffiliations() => DeathAffiliations.Clear();

    private static void LoadDeathAffiliations(List<DeathAffiliationRecord> pRows)
    {
        if (pRows == null) return;
        foreach (DeathAffiliationRecord row in pRows)
            if (row != null) SetDeathAffiliation(row.actorId, row.kingdomId);
    }

    private static void WriteDeathAffiliations(JsonTextWriter pWriter)
    {
        pWriter.WritePropertyName(nameof(LedgerFileDto.deathAffiliations), false);
        pWriter.WriteStartArray();
        foreach (KeyValuePair<long, long?> entry in DeathAffiliations)
        {
            pWriter.WriteStartObject();
            pWriter.WritePropertyName(nameof(DeathAffiliationRecord.actorId), false);
            pWriter.WriteValue(entry.Key);
            pWriter.WritePropertyName(nameof(DeathAffiliationRecord.kingdomId), false);
            pWriter.WriteValue(entry.Value);
            pWriter.WriteEndObject();
        }
        pWriter.WriteEndArray();
    }
}
