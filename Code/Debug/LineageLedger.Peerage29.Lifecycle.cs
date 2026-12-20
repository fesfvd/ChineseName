using System;
using System.Collections.Generic;
using Chinese_Name.lineage;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

internal static partial class LineageLedger
{
    internal static bool EnablePeerageSuccession29 { get; set; } = true;
    internal static bool EnablePeerageNobility29 { get; set; } = true;

#if !CN_SHARE && !LEDGER_SIM
    internal static object SamplePeeragePopulation29()
    {
        int livingNobles = 0, population = 0, firstInheritances = 0, unsettledLines = 0;
        foreach (var actor in World.world.units.units_only_alive)
        {
            if (actor?.data == null || !actor.isSapient() || !actor.isAlive()) continue;
            population++;
            if (IsNoble29(actor.data.id)) livingNobles++;
        }
        foreach (var events in _peerageByLine29.Values)
        {
            if (events[events.Count - 1].kind == PeerageKinds29.Pending) unsettledLines++;
            var first = events.Find(item => item.kind == PeerageKinds29.Inherit);
            if (first != null && first.year == Date.getCurrentYear()) firstInheritances++;
        }
        return new { population, livingNobles, firstInheritances, unsettledLines, activeLines = _currentPeerage29.Count };
    }
#endif

    internal static void ObservePeerageBirth29(long childId, long firstParentId, long secondParentId, int year)
    {
        if (!WorldReady || ReadOnly || !EnablePeerageNobility29 || childId <= 0 || _noble29.Contains(childId)) return;
        if (_byAdoptee.TryGetValue(childId, out var adoption))
        {
            firstParentId = adoption.fatherId;
            secondParentId = adoption.motherId;
        }
        if (!_currentPeerage29.TryGetValue(firstParentId, out var parent)
            && !_currentPeerage29.TryGetValue(secondParentId, out parent)) return;
        _peerageBirths29.Add(new PeerageBirth29 { actorId = childId, parentEventId = parent.id, year = year });
        _noble29.Add(childId);
        _historyRevision++;
        RequestChronicleFlush();
#if !LEDGER_SIM && !DYNASTY_PHASE_SIM
        try { Chinese_Name.traits.TraitLifecycle.SyncConsort(World.world.units.get(childId)); }
        catch (Exception e) { ModClass.LogWarning("[CN_Lineage] 新生贵族待遇核对失败：" + e.Message); }
#endif
    }

    internal static void ObservePeerageCrown29(long kingdomId, long actorId, bool designated)
    {
        if (ReadOnly || !WorldReady || !EnablePeerageSuccession29 || actorId <= 0) return;
        PeerageEvent29 item;
        if (designated)
        {
            if (!_currentPeerage29.TryGetValue(actorId, out item) || item.grade < 6) return;
        }
        else
        {
            if (!_peerageByActor29.TryGetValue(actorId, out var events)) return;
            item = events.FindLast(evt => evt.actorId == actorId && evt.kind == PeerageKinds29.CrownPrince
                && PeerageHead29(evt.lineId) == evt && evt.kingdomId == kingdomId);
            if (item == null) return;
        }
        if (item.kingdomId != kingdomId || !TryGetCountry(kingdomId, out var country)
            || country.Current()?.index != item.dynastyIndex || country.HasEnded()) return;
        AdvancePeerage29(item, designated ? PeerageKinds29.CrownPrince : PeerageKinds29.CrownRevoked,
            item.grade, Date.getCurrentYear(), designated ? "HeirDesignated" : "HeirRevoked");
    }

    private static void SuspendDynastyPeerages29(long kingdomId, int dynastyIndex, int year, string reason)
    {
        if (ReadOnly || !WorldReady) return;
        var heads = new List<PeerageEvent29>();
        foreach (var events in _peerageByLine29.Values)
        {
            var item = events[events.Count - 1];
            if (item.kingdomId == kingdomId && item.dynastyIndex == dynastyIndex
                && (HoldsPeerage29(item.kind) || item.kind == PeerageKinds29.Pending)) heads.Add(item);
        }
        foreach (var item in heads) AdvancePeerage29(item, PeerageKinds29.Suspended, item.grade, year, reason);
    }

    internal static void ObservePeerageDeath29(long actorId, int birthCount, int year)
    {
        if (ReadOnly || !WorldReady || !EnablePeerageSuccession29
            || !_currentPeerage29.TryGetValue(actorId, out var item)) return;
        if (!TryGetCountry(item.kingdomId, out var country) || country.HasEnded()
            || country.Current()?.index != item.dynastyIndex || country.Current().endedYear >= 0)
        {
            AdvancePeerage29(item, PeerageKinds29.Suspended, item.grade, year, "DynastyEnded");
            return;
        }
        int grade = PeerageSuccession29.NextGrade(item.grade, item.perpetual);
        if (grade == 0)
        {
            AdvancePeerage29(item, PeerageKinds29.Extinct, 0, year, "LowestGrade");
            return;
        }
        var request = CollectPeerageCandidates29(item, birthCount, out var gaps);
        var candidate = PeerageSuccession29.Select(request, _currentPeerage29.ContainsKey);
        Actor successor = candidate != null ? World.world?.units?.get(candidate.Id) : null;
        if (successor?.data != null && !PeerageSuccession29.MayPrecede(gaps, candidate, request))
            AdvancePeerage29(item, PeerageKinds29.Inherit, grade, year, item.grade == grade ? "SameGrade" : "GradeReduced", successor);
        else if (gaps.Count == 0)
            AdvancePeerage29(item, PeerageKinds29.Extinct, 0, year, "NoEligibleHeir");
        else
            AdvancePeerage29(item, PeerageKinds29.Pending, item.grade, year, "GenealogyUncertain");
    }

    private static KingdomSuccessionRequest CollectPeerageCandidates29(PeerageEvent29 item, int birthCount,
        out List<KingdomCandidate> gaps)
    {
        var index = KinIndex.For(_graph);
        var repository = Houses;
        var candidates = new List<KingdomCandidate>();
        gaps = new List<KingdomCandidate>();
        if (!_graph.Contains(item.actorId)) gaps.Add(null);
        var branch = new List<long> { item.founderId };
        branch.AddRange(repository.LegalDescendants(item.founderId, item.descent, _graph.Count));
        foreach (long id in branch)
        {
            if (!_graph.TryGet(id, out var node)) { gaps.Add(null); continue; }
            var proof = id == item.actorId
                ? new GenealogyProof(RelationKind.Direct, id, id, 0, 0, new[] { id })
                : repository.Prove(item.actorId, id, item.descent);
            if (proof.Kind == RelationKind.Unknown) { gaps.Add(null); continue; }
            index.TryGetAllChildren(id, out var children);
            int knownChildren = children?.Count ?? 0;
            var actor = World.world?.units?.get(id);
            int observedBirths = id == item.actorId && birthCount >= 0 ? birthCount : DeathBirthCount(id);
            if (observedBirths < 0 && actor?.isAlive() == true) observedBirths = actor.data.births;
            bool legalParent = item.descent == DescentLaw.Bilateral || (item.descent == DescentLaw.Matrilineal) == node.female;
            if (legalParent && (observedBirths != knownChildren || children != null && children.Exists(childId =>
                !_graph.TryGet(childId, out var child) || child.father != id && child.mother != id)))
                gaps.Add(PeerageSuccession29.PossibleChild(proof, repository, item.gender));
            if (id == item.actorId || !SuccessionKernel.SexAllowed(node.female, item.gender)) continue;
            if (actor?.data == null)
            {
                if (node.alive && DeathBirthCount(id) < 0)
                    gaps.Add(PeerageSuccession29.Candidate(id, node.female, true, proof, repository));
                continue;
            }
            if (!actor.isAlive() || actor.isRekt() || actor.kingdom?.data?.id != item.kingdomId
                || actor.isKing()) continue;
            actor.kingdom.data.get(Chinese_Name.constants.DataS.designated_heir_id, out long heirId, -1L);
            actor.kingdom.data.get(Chinese_Name.constants.DataS.designated_heir_king_id, out long rulerId, -1L);
            if (id == heirId && (actor.kingdom.king?.data?.id ?? -1L) == rulerId && rulerId > 0) continue;
            if (proof.Kind != RelationKind.Direct && proof.Kind != RelationKind.Collateral) continue;
            candidates.Add(PeerageSuccession29.Candidate(id, node.female, actor.isAdult(), proof, repository));
        }
        return new KingdomSuccessionRequest { PreviousId = item.actorId, Descent = item.descent, Gender = item.gender, Candidates = candidates };
    }
}
