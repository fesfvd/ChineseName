using System;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

internal static partial class LineageLedger
{
    internal static bool ValidatePeerageDecree29(PeerageRequest29 request, out string error)
        => PreparePeerageDecree29(request, out _, out error);

    internal static bool TryGrantPeerageDecree29(PeerageRequest29 request, out string error)
        => PreparePeerageDecree29(request, out var prepared, out error) && TryApplyPeerage29(prepared, out error);

    private static bool PreparePeerageDecree29(PeerageRequest29 request, out PeerageRequest29 prepared, out string error)
    {
        prepared = null;
        error = "heavenly_pen_unavailable";
        if (!HeavenlyPenAvailable || !constants.LineageRules.PEERAGE_DECREE_ENABLED) return false;
        error = "cn_pen_peerage_invalid";
        string note = request?.reason?.Trim() ?? string.Empty;
        if (request == null || request.grade < 1 || request.grade > PeerageRules29.ImperialPrince
            || note.Length == 0 || note.Length > 120) return false;
        error = "heavenly_pen_target_changed";
        Kingdom kingdom = World.world?.kingdoms?.get(request.kingdomId);
        if (!TryPeerageCourt29(kingdom, request.dynastyIndex, out bool empire)) return false;
        if (IsPeerageOrder29(request.kind))
        {
            request.restorationMeritKey = request.kind == PeerageKinds29.Perpetual
                ? VerifiedRestorationPeerageMerit29(request.kingdomId, request.dynastyIndex, request.actorId) : string.Empty;
            if (!ValidatePeerageOrder29(request, out error)) return false;
            prepared = request;
            return true;
        }
        Actor actor = World.world?.units?.get(request.actorId);
        PeerageEvent29 prior = CurrentPeerage29(request.actorId);
        bool posthumous = request.kind == PeerageKinds29.Posthumous;
        if (posthumous)
        {
            if (actor?.isAlive() == true || prior != null) return false;
            DynastyRecord dynasty = TempleDynasty(request.kingdomId, request.dynastyIndex);
            if (dynasty.foundedYear < 0 || !_graph.TryGet(request.actorId, out var dead) || dead.alive || dead.deathYear < 0
                || dead.deathYear < dynasty.foundedYear || !TryReadDeathAffiliation(request.actorId, out var atDeath)
                || atDeath != request.kingdomId || TryGetRecordForActor(request.kingdomId, request.actorId, out _)) return false;
            if (_peerageByActor29.TryGetValue(request.actorId, out var past) && past.Exists(item => item.actorId == request.actorId
                && item.kind == PeerageKinds29.Posthumous && item.grade == request.grade && item.kingdomId == request.kingdomId
                && item.dynastyIndex == request.dynastyIndex)) return false;
        }
        else if (!EligiblePeerageActor29(actor, kingdom)) return false;
        switch (request.kind)
        {
            case PeerageKinds29.Grant:
            case PeerageKinds29.Posthumous:
                if (prior != null || request.lineId != -1 || request.previousId != -1) return false;
                break;
            case PeerageKinds29.Promote:
                if (prior == null || prior.lineId != request.lineId || prior.id != request.previousId
                    || prior.kingdomId != request.kingdomId || prior.dynastyIndex != request.dynastyIndex
                    || request.grade <= prior.grade || (request.grade <= PeerageRules29.Duke) != (prior.grade <= PeerageRules29.Duke)) return false;
                break;
            case PeerageKinds29.Restore:
                if (prior != null) return false;
                prior = PeerageHead29(request.lineId);
                if (prior == null || prior.id != request.previousId || prior.kind != PeerageKinds29.Suspended
                    || prior.grade != request.grade || !RestorationHistory(request.kingdomId, request.dynastyIndex).Exists(link =>
                        link.sourceKingdomId == prior.kingdomId && link.sourceDynastyIndex == prior.dynastyIndex)
                    || (request.actorId != prior.actorId && !lineage.KinIndex.For(_graph).Repository
                        .IsLegalDescendant(prior.founderId, request.actorId, prior.descent))) return false;
                break;
            default:
                return false;
        }
        error = "cn_pen_peerage_invalid";
        if (request.grade >= PeerageRules29.Prince)
        {
            if (!empire || posthumous || (prior == null && !IsRoyalSon29(actor, kingdom))) return false;
        }
        else if (request.grade > (empire ? PeerageRules29.Duke : PeerageRules29.Marquis)) return false;
        string baseline = string.Empty;
        if (request.grade <= PeerageRules29.Duke && request.kind != PeerageKinds29.Restore)
        {
            LingyanGalleryReport report = LingyanGalleryReport.Build(kingdom.getID(), request.dynastyIndex);
            MeritCandidate candidate = report.merits.candidates.Find(p => p.actorId == request.actorId && !p.legacySnapshot);
            var kills = PeerageKills29(request.kingdomId, request.dynastyIndex);
            var counts = PeeragePersonalKillCounts29(request.actorId, kills);
            string key = PeerageCombatKey29(request.kingdomId, request.dynastyIndex, request.actorId, candidate, kills);
            error = "cn_pen_peerage_military_required";
            if ((candidate == null || HonorRules29.CombatScore(candidate) <= 0) && counts == (0, 0)) return false;
            if (request.kind == PeerageKinds29.Promote && !HasNewPeerageCombat29(report, candidate, prior, key, kills))
                return false;
            baseline = FormattableString.Invariant($"{PeerageMeritBaseline29}{key}#{request.lineId}/{request.previousId}");
        }
        else if (!posthumous)
        {
            LingyanGalleryReport report = LingyanGalleryReport.Build(kingdom.getID(), request.dynastyIndex);
            MeritCandidate candidate = report.merits.candidates.Find(p => p.actorId == request.actorId);
            if (candidate != null)
                baseline = System.FormattableString.Invariant($"{PeerageMeritBaseline29}{PeerageAnnualMeritKey29(report, candidate)}#{request.lineId}/{request.previousId}");
        }
        prepared = NewPeerageGrant29(kingdom, request.dynastyIndex, request.actorId, request.grade, prior,
            request.kind, "DirectDecree", note, baseline, string.Empty);
        if (prepared != null && request.grade == PeerageRules29.Duke && !posthumous && request.kind != PeerageKinds29.Restore)
            prepared.restorationMeritKey = VerifiedRestorationPeerageMerit29(request.kingdomId, request.dynastyIndex, request.actorId);
        error = prepared == null ? "cn_pen_peerage_no_name" : string.Empty;
        return prepared != null;
    }

    private static bool TryPeerageCourt29(Kingdom kingdom, int dynasty, out bool empire)
    {
        empire = false;
        if (kingdom?.data == null || kingdom.isRekt() || !kingdom.isAlive() || kingdom.king?.isAlive() != true
            || !TryGetCountry(kingdom.getID(), out var country) || country.HasEnded()
            || country.Current()?.index != dynasty || country.Current().endedYear >= 0) return false;
        empire = country.regime == ImperialClaimCore.RegimeEmpire;
        return true;
    }

    private static bool EligiblePeerageActor29(Actor actor, Kingdom kingdom)
    {
        if (actor?.data == null || !actor.isAlive() || actor.isRekt() || actor.kingdom != kingdom || actor == kingdom.king)
            return false;
        kingdom.data.get(constants.DataS.designated_heir_id, out long heir, -1L);
        kingdom.data.get(constants.DataS.designated_heir_king_id, out long ruler, -1L);
        return actor.getID() != heir || kingdom.king.getID() != ruler;
    }

    private static bool IsRoyalSon29(Actor actor, Kingdom kingdom)
        => actor?.data != null && actor.data.sex == ActorSex.Male && actor.isAdult() && KinUtils.GetFatherId(actor) == kingdom.king.getID();

    private static PeerageRequest29 NewPeerageGrant29(Kingdom kingdom, int dynasty, long actorId, int grade,
        PeerageEvent29 prior, string kind, string source, string reason, string meritKey, string battlePlace, long reignId = -1)
    {
        string stem = prior?.stem ?? string.Empty;
        string stemSource = prior?.stemSource ?? string.Empty;
        if (reignId < 0 && TryGetReigningRecord(kingdom, out var reign) && reign.dynastyIndex == dynasty
            && reign.accessionKind != constants.AccessionKinds.Provisional && !reign.IsRebelLeader)
            reignId = reign.reignId;
        if (prior == null)
        {
            long clanId = World.world?.units?.get(actorId)?.clan?.getID() ?? -1;
            string origin = _clans.TryGetValue(clanId, out var clan) ? clan.locality?.standingCityName : null;
            (stem, stemSource) = PeerageNameCore.Choose(actorId, grade, battlePlace, origin, IsPeeragePlace29,
                PeerageWords29(PeerageNameCore.BeautyLibrary), PeerageWords29(PeerageNameCore.StateLibrary),
                name => PeerageStemInUseForGrant29(kingdom.getID(), name));
            if (stem.Length == 0) return null;
        }
        return new PeerageRequest29 { actorId = actorId, kingdomId = kingdom.getID(), dynastyIndex = dynasty,
            lineId = prior?.lineId ?? -1, previousId = prior?.id ?? -1, grade = grade, kind = kind, source = source,
            reason = reason, stem = stem, stemSource = stemSource, meritKey = meritKey, reignId = reignId };
    }

    private static bool PeerageStemInUseForGrant29(long kingdomId, string stem)
    {
        foreach (var events in _peerageByLine29.Values)
        {
            PeerageEvent29 head = events[events.Count - 1];
            if (head.kingdomId == kingdomId && head.stem == stem
                && (HoldsPeerage29(head.kind) || head.kind == PeerageKinds29.Pending)) return true;
        }
        return false;
    }

    private static bool IsPeeragePlace29(string place) => WordLibraryManager.HasWord(PeerageNameCore.CityLibrary, place)
        || WordLibraryManager.HasWord("夏人城名2@写实", place);

    private static System.Collections.Generic.IReadOnlyList<string> PeerageWords29(string id)
        => WordLibraryManager.Instance.dict.TryGetValue(id, out var asset) ? asset.words : Array.Empty<string>();
}
