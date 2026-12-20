using System;
using Chinese_Name.lineage;

namespace Chinese_Name.debug;

internal static partial class LineageLedger
{
    internal static bool TryApplyPeerage29(PeerageRequest29 request, out string error)
    {
        error = "heavenly_pen_unavailable";
        if (ReadOnly || !WorldReady) return false;
        error = "heavenly_pen_target_changed";
        if (request == null || !TryGetCountry(request.kingdomId, out var country) || country.HasEnded()
            || country.Current()?.index != request.dynastyIndex || country.Current().endedYear >= 0) return false;

        var previous = PeerageHead29(request.lineId);
        if (FindPeerageReplay29(request) != null)
        {
            error = string.Empty;
            return true;
        }

        var actor = World.world?.units?.get(request.actorId);
        bool onRecord = _graph.Contains(request.actorId);
        if (IsPeerageOrder29(request.kind))
        {
            if (!ValidatePeerageOrder29(request, out error)) return false;
        }
        else if (request.kind == PeerageKinds29.Posthumous)
        {
            if (actor?.isAlive() == true || !onRecord) return false;
        }
        else if (request.kind == PeerageKinds29.Grant || request.kind == PeerageKinds29.Promote
            || request.kind == PeerageKinds29.Restore)
        {
            if (actor?.data == null || !actor.isAlive() || actor.isRekt()
                || actor.kingdom?.data?.id != request.kingdomId) return false;
            if (request.kind == PeerageKinds29.Restore && (previous == null
                || !RestorationHistory(request.kingdomId, request.dynastyIndex).Exists(link =>
                    link.sourceKingdomId == previous.kingdomId && link.sourceDynastyIndex == previous.dynastyIndex)
                || (request.actorId != previous.actorId && !Houses
                    .IsLegalDescendant(previous.founderId, request.actorId, previous.descent)))) return false;
        }
        else return false;

        if (!WritePeerage29(request, previous, actor, Date.getCurrentYear()))
        {
            error = "heavenly_pen_target_changed";
            return false;
        }
        error = string.Empty;
        return true;
    }

    private static PeerageEvent29 FindPeerageReplay29(PeerageRequest29 request)
    {
        if (!_peerageByActor29.TryGetValue(request.actorId, out var items)) return null;
        return items.FindLast(item => item.actorId == request.actorId && item.previousId == request.previousId
            && item.kingdomId == request.kingdomId && item.dynastyIndex == request.dynastyIndex
            && item.grade == (request.kind == PeerageKinds29.Strip ? 0 : request.grade) && item.kind == request.kind
            && (!IsPeerageOrder29(request.kind) || item.reason == request.reason && item.previousGrade == request.grade)
            && item.source == (request.source ?? string.Empty) && item.meritKey == (request.meritKey ?? string.Empty)
            && (request.lineId == item.lineId || (request.lineId == -1 && item.stem == request.stem?.Trim())));
    }

    private static bool WritePeerage29(PeerageRequest29 request, PeerageEvent29 previous, Actor actor, int year)
    {
        if (ReadOnly || !WorldReady || _nextPeerageId29 == long.MaxValue) return false;
        if (previous == null && (request.lineId != -1 || request.previousId != -1)) return false;
        string perpetualBasis = PerpetualBasisFor29(request, previous, year);
        var item = new PeerageEvent29
        {
            id = _nextPeerageId29, lineId = previous?.lineId ?? _nextPeerageId29,
            previousId = request.previousId, actorId = request.actorId,
            previousActorId = previous?.actorId ?? -1, previousActorName = previous?.actorName ?? string.Empty,
            kingdomId = request.kingdomId, dynastyIndex = request.dynastyIndex,
            originKingdomId = previous?.originKingdomId ?? request.kingdomId,
            originDynastyIndex = previous?.originDynastyIndex ?? request.dynastyIndex,
            founderId = previous?.founderId ?? request.actorId,
            clanId = actor != null ? actor.clan?.getID() ?? -1 : (previous?.actorId == request.actorId ? previous.clanId : -1),
            year = year, grade = request.kind == PeerageKinds29.Strip ? 0 : request.grade, previousGrade = previous?.grade ?? 0,
            kind = request.kind, stem = previous?.stem ?? request.stem?.Trim() ?? string.Empty,
            stemSource = previous?.stemSource ?? request.stemSource ?? string.Empty,
            reason = request.reason ?? string.Empty, source = request.source ?? string.Empty,
            meritKey = request.meritKey ?? string.Empty, reignId = request.reignId,
            perpetual = perpetualBasis.Length > 0, perpetualBasis = perpetualBasis,
            actorName = actor?.data?.name ?? (_graph.TryGet(request.actorId, out var node) ? node.name : null) ?? string.Empty
        };
        if (previous != null)
        {
            item.gender = previous.gender;
            item.descent = previous.descent;
        }
        else if (actor?.kingdom != null)
        {
            item.gender = PatriarchalSystem.ResolveKingdomGender(actor.kingdom, actor);
            item.descent = PatriarchalSystem.ResolveKingdomDescent(actor.kingdom, actor);
        }
        if (!ValidPeerageTransition29(item, previous)) return false;
        if (HoldsPeerage29(item.kind) && !IsPeerageOrder29(item.kind) && EnablePeerageNobility29)
        {
            if (actor != null) CaptureAncestry(actor);
            if (!_noble29.Contains(item.actorId)) item.nobleIds.Add(item.actorId);
            if (Houses.Index.TryGetAllChildren(item.actorId, out var children))
                foreach (long id in children)
                    if (!_noble29.Contains(id)) item.nobleIds.Add(id);
        }
        AppendPeerage29(item);
        _historyRevision++;
        RequestChronicleFlush();
#if !LEDGER_SIM && !DYNASTY_PHASE_SIM
        // 只在实际落账时刷新；读档重建爵系索引时由世界就绪统一处理。
        try
        {
            Chinese_Name.traits.TraitLifecycle.SyncCouple(actor, actor?.lover);
            foreach (long id in item.nobleIds)
                if (id != item.actorId) Chinese_Name.traits.TraitLifecycle.SyncConsort(World.world.units.get(id));
        }
        catch (Exception e) { ModClass.LogWarning("[CN_Lineage] 爵位变更待遇核对失败：" + e.Message); }
#endif
#if !CN_SHARE && !LEDGER_SIM
        if (Chinese_Name.diagnostics.RuntimeAuditBridge.ObserveEstates)
            Chinese_Name.diagnostics.RuntimeAuditBridge.QueueEstate("peerage29-event", item.Copy());
#endif
        return true;
    }

    private static bool AdvancePeerage29(PeerageEvent29 previous, string kind, int grade, int year,
        string reason, Actor actor = null)
    {
        long actorId = actor?.data?.id ?? previous.actorId;
        return WritePeerage29(new PeerageRequest29
        {
            actorId = actorId, kingdomId = previous.kingdomId,
            dynastyIndex = previous.dynastyIndex, lineId = previous.lineId, previousId = previous.id,
            grade = grade, kind = kind, reason = reason, source = "Lifecycle",
            meritKey = kind == PeerageKinds29.Inherit
                ? InheritedPeerageMeritBaseline29(previous.kingdomId, previous.dynastyIndex, actorId) : string.Empty
        }, previous, actor ?? World.world?.units?.get(actorId), year);
    }
}
