using System;
using System.Collections.Generic;
using System.Globalization;
using Chinese_Name.constants;
using Chinese_Name.lineage;
using Chinese_Name.utils;

namespace Chinese_Name.debug;

internal static partial class LineageLedger
{
    private enum PeerageAnnualOutcome29
    {
        Deceased, Identity, MissingEvidence, OtherCourtTitle, AlreadyGrantedThisYear,
        PromotionDisabled, RoyalTrack, GradeCap, SeatOrCourtLimit, NoNewMerit, LowScore,
        MeritAlreadyUsed, NoTitleName, GrantRejected, Granted
    }

    internal static void ObservePeerageGrants29(LingyanGalleryReport report, Kingdom kingdom, int year)
    {
        if (!LineageRules.PEERAGE_ANNUAL_ENABLED || !TryPeerageCourt29(kingdom, report.polityIndex, out bool empire)) return;
        MeritHallResult natural = EvaluateNaturalPeerageSeats29(report);
        foreach (MeritCandidate candidate in natural.ranking)
        {
            if (candidate.deceased || candidate.lingyanEligibility != LingyanEligibility.Eligible || candidate.legacySnapshot) continue;
            RecordPeerageNaturalSeat29(new PeerageNaturalSeat29 { actorId = candidate.actorId,
                kingdomId = report.kingdomId, dynastyIndex = report.polityIndex, year = year,
                rank = candidate.galleryRank, meritKey = PeerageAnnualMeritKey29(report, candidate) });
        }

        // 皇子先走王爵入口，已得王爵仍可凭新功晋亲王。
        if (empire) GrantRoyalPeerages29(report, kingdom, natural.candidates);
        ObservePeerageKillTrials29(kingdom, report.polityIndex, year);
        var personalKills = PeerageKills29(report.kingdomId, report.polityIndex);
#if !LEDGER_SIM
#if !CN_SHARE
        var review = Chinese_Name.diagnostics.RuntimeAuditBridge.ObserveEstates ? new PeerageAnnualAudit29() : null;
#endif
#endif
        foreach (MeritCandidate person in natural.candidates)
        {
            PeerageAnnualOutcome29 outcome = ReviewAnnualPeerageCandidate29(report, kingdom, year, empire, personalKills, person,
                out int previousGrade);
#if !LEDGER_SIM
#if !CN_SHARE
            review?.Add(person, previousGrade, empire, outcome);
#endif
#endif
        }
#if !LEDGER_SIM
#if !CN_SHARE
        review?.Publish(report, year, empire, natural.candidates.Count);
#endif
#endif
    }

    private static PeerageAnnualOutcome29 ReviewAnnualPeerageCandidate29(LingyanGalleryReport report, Kingdom kingdom, int year,
        bool empire, IReadOnlyList<PeerageKill29> personalKills, MeritCandidate person, out int previousGrade)
    {
        previousGrade = -1;
        if (person.deceased) return PeerageAnnualOutcome29.Deceased;
        if (person.lingyanEligibility != LingyanEligibility.Eligible) return PeerageAnnualOutcome29.Identity;
        if (person.legacySnapshot) return PeerageAnnualOutcome29.MissingEvidence;
        Actor actor = World.world?.units?.get(person.actorId);
        if (!EligiblePeerageActor29(actor, kingdom)) return PeerageAnnualOutcome29.Identity;
        PeerageEvent29 prior = CurrentPeerage29(person.actorId);
        if (prior != null && (prior.kingdomId != report.kingdomId || prior.dynastyIndex != report.polityIndex))
            return PeerageAnnualOutcome29.OtherCourtTitle;
        previousGrade = prior?.grade ?? 0;
        if (prior?.year >= year) return PeerageAnnualOutcome29.AlreadyGrantedThisYear;
        if (prior != null && !LineageRules.PEERAGE_PROMOTION_ENABLED) return PeerageAnnualOutcome29.PromotionDisabled;
        bool royal = prior?.grade >= PeerageRules29.Prince;
        int military = royal ? PeerageRules29.MeritGrade(person, true) : PeerageRules29.CombatMeritGrade(person);
        int civil = royal ? PeerageRules29.MeritGrade(person, false) : 0;
        int unfilteredMerit = Math.Max(military, civil);
        if (prior?.kind == PeerageKinds29.Inherit)
        {
            if (civil > 0 && !HasNewInheritedPeerageMerit29(report, person, prior, false)) civil = 0;
            if (royal && military > 0 && !HasNewInheritedPeerageMerit29(report, person, prior, true)) military = 0;
        }
        int merit = Math.Max(military, civil);
        int rank = person.galleryRank;
        bool imperialSon = empire && IsRoyalSon29(actor, kingdom);
        if (imperialSon && prior == null)
        {
            previousGrade = -1;
            return PeerageAnnualOutcome29.RoyalTrack;
        }
        if (!royal)
        {
            var best = NaturalPeerageSeat29(report.kingdomId, report.polityIndex, person.actorId);
            if (best?.rank > 0 && (rank <= 0 || best.rank < rank)) rank = best.rank;
        }
        int grade = royal ? (empire && prior.grade == PeerageRules29.Prince && merit >= PeerageRules29.Marquis
            && rank is >= 1 and <= 6 ? PeerageRules29.ImperialPrince : 0) : PeerageRules29.EarnedGrade(merit, rank, empire);
        if (grade == PeerageRules29.Duke)
            AuditPeerageTrial29("peerage29-duke-candidate", new { person.actorId, report.kingdomId, report.polityIndex,
                civil, military, rank, age = actor.getAge(), majorActions = HonorRules29.MajorActions(person) });
        if (grade <= 0 || prior != null && grade <= prior.grade)
        {
            if (previousGrade >= (royal ? PeerageRules29.ImperialPrince : empire ? PeerageRules29.Duke : PeerageRules29.Marquis))
                return PeerageAnnualOutcome29.GradeCap;
            int target = royal ? PeerageRules29.Marquis : previousGrade + 1;
            if (merit >= target) return PeerageAnnualOutcome29.SeatOrCourtLimit;
            if (royal && prior.kind == PeerageKinds29.Inherit
                && unfilteredMerit >= target)
                return PeerageAnnualOutcome29.NoNewMerit;
            return person.militaryCoverage != MeritCoverage.Complete
                && (!royal || person.civilCoverage != MeritCoverage.Complete) ? PeerageAnnualOutcome29.MissingEvidence : PeerageAnnualOutcome29.LowScore;
        }
        string key = royal ? PeerageAnnualMeritKey29(report, person)
            : PeerageCombatKey29(report.kingdomId, report.polityIndex, person.actorId, person, personalKills);
        if (IsPeerageMeritUsed29(key)) return PeerageAnnualOutcome29.MeritAlreadyUsed;
        if (prior != null && (royal
            ? prior.kind != PeerageKinds29.Inherit && !HasNewPeerageMerit29(report, person, prior, key)
            : !HasNewPeerageCombat29(report, person, prior, key, personalKills))) return PeerageAnnualOutcome29.NoNewMerit;
        MeritWing wing = !royal || military > civil || military == civil && person.earnedTrack29 == MeritWing.WestMilitary
            ? MeritWing.WestMilitary : MeritWing.EastCivil;
        string reason = MeritReason29(report, person, wing);
        var request = NewPeerageGrant29(kingdom, report.polityIndex, person.actorId, grade, prior,
            prior == null ? PeerageKinds29.Grant : PeerageKinds29.Promote, "AnnualMerit", reason, key,
            wing == MeritWing.WestMilitary ? LatestSiege29(person)?.cityName : null);
        if (request == null) return PeerageAnnualOutcome29.NoTitleName;
        if (grade == PeerageRules29.Duke)
            request.restorationMeritKey = VerifiedRestorationPeerageMerit29(report.kingdomId, report.polityIndex, person.actorId);
        if (!TryApplyPeerage29(request, out _)) return PeerageAnnualOutcome29.GrantRejected;
        AuditPeerageTrial29("peerage29-annual-grant", new { person.actorId, report.kingdomId, year,
            grade, rank, age = actor.getAge(), previousGrade });
        return PeerageAnnualOutcome29.Granted;
    }

    internal static MeritHallResult EvaluateNaturalPeerageSeats29(LingyanGalleryReport report) =>
        report.decrees.Count == 0 ? report.merits
            : MeritHallCore.Evaluate(report.people, null, MeritMode.LingyanGallery, report.context);

    private static string PeerageAnnualMeritKey29(LingyanGalleryReport report, MeritCandidate person)
    {
        // 功证以同一法统、同一人物的实际成果为准，换主轨或调席不会生成新功证。
        (long kingdom, int dynasty) = HonorOrigin29(report.kingdomId, report.polityIndex);
        return System.FormattableString.Invariant($"peerage-merit:{kingdom}/{dynasty}/{person.actorId}/{person.civilPopN:R}/{person.civilMaterialG:R}/{person.civilRegencyR:R}/{person.militarySiegeA:R}/{person.defensePoints29:R}/{person.strictKillsK}/{person.strictCaptainsJ}/{person.kingsSlain}");
    }

    private const string PeerageMeritBaseline29 = "peerage-baseline:";
    private const string InheritedMeritPrefix29 = "peerage-inherit:";
    private const string PeerageCombatPrefix29 = "peerage-combat:";

    private static (int captains, int kings) PeeragePersonalKillCounts29(long actorId, IReadOnlyList<PeerageKill29> kills)
    {
        int captains = 0, kings = 0;
        foreach (var kill in kills)
            if (kill.actorId == actorId)
            {
                if (kill.grade == PeerageRules29.Viscount) kings++;
                else captains++;
            }
        return (captains, kings);
    }

    private static string PeerageCombatKey29(long kingdomId, int dynastyIndex, long actorId,
        MeritCandidate person, IReadOnlyList<PeerageKill29> kills)
    {
        (long kingdom, int dynasty) = HonorOrigin29(kingdomId, dynastyIndex);
        var counts = PeeragePersonalKillCounts29(actorId, kills);
        return FormattableString.Invariant($"{PeerageCombatPrefix29}{kingdom}/{dynasty}/{actorId}/{person?.militarySiegeA ?? 0:R}/{person?.defensePoints29 ?? 0:R}/{person?.strictKillsK ?? 0}/{person?.strictCaptainsJ ?? 0}/{person?.kingsSlain ?? 0}/{counts.captains}/{counts.kings}");
    }

    private static bool HasNewPeerageCombat29(LingyanGalleryReport report, MeritCandidate person,
        PeerageEvent29 prior, string currentKey, IReadOnlyList<PeerageKill29> kills)
    {
        string previous = prior.meritKey.Split('#')[0];
        if (previous.StartsWith(PeerageMeritBaseline29, StringComparison.Ordinal))
            previous = previous.Substring(PeerageMeritBaseline29.Length);
        string[] current = currentKey.Split('/');
        string[] before = Array.Empty<string>();
        int offset = 0;
        if (previous.StartsWith(PeerageCombatPrefix29, StringComparison.Ordinal))
        {
            before = previous.Split('/');
            offset = 3;
        }
        else if (previous.StartsWith("peerage-merit:", StringComparison.Ordinal))
        {
            before = previous.Split('/');
            offset = 6;
        }
        else if (previous.StartsWith(InheritedMeritPrefix29, StringComparison.Ordinal))
        {
            string[] sections = previous.Split(':');
            if (sections.Length == 5) before = sections[4].Split('/');
        }

        int fields = before.Length - offset;
        if (fields is 5 or 7)
        {
            for (int i = 0; i < fields; i++)
                if (double.TryParse(before[offset + i], NumberStyles.Float, CultureInfo.InvariantCulture, out double oldValue)
                    && double.TryParse(current[3 + i], NumberStyles.Float, CultureInfo.InvariantCulture, out double newValue)
                    && newValue > oldValue + 1e-8) return true;
            if (fields == 7) return false;
        }
        foreach (var kill in kills)
            if (kill.actorId == prior.actorId && kill.year > prior.year) return true;
        return fields != 5 && person != null && HasDatedPeerageMerit29(report, person, prior.year, true);
    }

    internal static string VerifiedRestorationPeerageMerit29(long kingdomId, int dynastyIndex, long actorId)
    {
        if (!TryGetCountry(kingdomId, out var country)) return string.Empty;
        RestorationClaim claim = country.restoration;
        if (claim == null || claim.status != RestorationStatus.Confirmed || claim.claimedDynastyIndex != dynastyIndex
            || claim.warId < 0 || claim.year < 0 || claim.confirmedYear < claim.year
            || RestorationHistory(kingdomId, dynastyIndex).Count == 0) return string.Empty;
        WarParticipantRecord result = FindWar(claim.warId)?.ParticipantOf(kingdomId);
        if (result == null || !result.settled || result.outcome != WAR_WON || result.endYear != claim.confirmedYear)
            return string.Empty;

        string prefix = FormattableString.Invariant($"{kingdomId}/{dynastyIndex}/{claim.warId}/{actorId}/");
        bool DuringCampaign(int year) => year >= claim.year && year <= claim.confirmedYear;
        if (_defenses29ByDynasty.TryGetValue((kingdomId, dynastyIndex), out var defenses))
            foreach (var action in defenses)
                if (action.actorId == actorId && action.warId == claim.warId && action.points > 0 && DuringCampaign(action.year))
                    return prefix + "defense/" + action.battleKey;
        foreach (var siege in _siegeCredits)
            if (siege.winnerKingdomId == kingdomId && DuringCampaign(siege.year) && siege.warIds.Contains(claim.warId)
                && siege.contributions.Exists(share => share.actorId == actorId && share.kingdomId == kingdomId
                    && share.dynastyIndex == dynastyIndex && share.share > 0))
                return FormattableString.Invariant($"{prefix}siege/{siege.id}");
        foreach (var kill in _peerageKills29.Values)
            if (kill.actorId == actorId && kill.kingdomId == kingdomId && kill.dynastyIndex == dynastyIndex
                && kill.warId == claim.warId && DuringCampaign(kill.year)) return prefix + kill.MeritKey;
        return string.Empty;
    }

    internal static string InheritedPeerageMeritBaseline29(long kingdomId, int dynastyIndex, long actorId)
    {
        // 只在确认承袭、即将写入事件时读取；年度巡检继续复用所有国朝共享的功绩索引。
        var facts = TempleHallReport.CaptureAnnualLingyanFacts();
        var source = TempleHallReport.ReadAnnualLingyanSource(kingdomId, dynastyIndex, facts);
        var report = new TempleHallReport { currentYear = Date.getCurrentYear() };
        if (!TempleHallReport.AssembleShared(source, dynastyIndex, report.currentYear, report, out _, false)) return string.Empty;
        MeritPersonFact heirFacts = report.people.Find(person => person.actorId == actorId);
        if (heirFacts?.legacySnapshot == true) return string.Empty;
        MeritCandidate person = heirFacts == null ? null : MeritHallCore.Evaluate(new[] { heirFacts }, null,
            MeritMode.LingyanGallery, LingyanContext.Current).candidates.Find(candidate => candidate.actorId == actorId);
        // 无任何履历时以零起步。已有缺证履历的那一轨须另有可定年的新功。
        string civil = person?.civilCoverage == MeritCoverage.Partial ? "?" : FormattableString.Invariant(
            $"{person?.civilPopN ?? 0:R}/{person?.civilMaterialG ?? 0:R}/{person?.civilRegencyR ?? 0:R}");
        string military = person?.militaryCoverage == MeritCoverage.Partial ? "?" : FormattableString.Invariant(
            $"{person?.militarySiegeA ?? 0:R}/{person?.defensePoints29 ?? 0:R}/{person?.strictKillsK ?? 0}/{person?.strictCaptainsJ ?? 0}/{person?.kingsSlain ?? 0}");
        if (military != "?")
        {
            var counts = PeeragePersonalKillCounts29(actorId, PeerageKills29(kingdomId, dynastyIndex));
            military += FormattableString.Invariant($"/{counts.captains}/{counts.kings}");
        }
        return FormattableString.Invariant($"{InheritedMeritPrefix29}{_nextPeerageId29}:{actorId}:{civil}:{military}");
    }

    private static bool HasNewInheritedPeerageMerit29(LingyanGalleryReport report, MeritCandidate person,
        PeerageEvent29 prior, bool military)
    {
        if (prior.meritKey.StartsWith(InheritedMeritPrefix29, StringComparison.Ordinal))
        {
            string[] parts = prior.meritKey.Split(':');
            if (parts.Length == 5)
            {
                string[] fields = parts[military ? 4 : 3].Split('/');
                if (military ? fields.Length is 5 or 7 : fields.Length == 3)
                {
                    var before = new double[fields.Length];
                    for (int i = 0; i < fields.Length; i++)
                        if (!double.TryParse(fields[i], NumberStyles.Float, CultureInfo.InvariantCulture, out before[i])) return false;
                    if (military)
                        return person.militarySiegeA > before[0] + 1e-8 || person.defensePoints29 > before[1] + 1e-8
                            || person.strictKillsK > before[2] || person.strictCaptainsJ > before[3] || person.kingsSlain > before[4];
                    return person.civilPopN > before[0] + 1e-8 || person.civilMaterialG > before[1] + 1e-8
                        || person.civilRegencyR > before[2] + 1e-8;
                }
            }
        }
        return HasDatedPeerageMerit29(report, person, prior.year, military);
    }

    private static bool HasNewPeerageMerit29(LingyanGalleryReport report, MeritCandidate person, PeerageEvent29 prior, string key)
    {
        if (prior.meritKey.StartsWith(PeerageMeritBaseline29, System.StringComparison.Ordinal))
        {
            string baseline = PeerageMeritBaseline29 + key;
            return prior.meritKey != baseline && !prior.meritKey.StartsWith(baseline + "#", System.StringComparison.Ordinal);
        }
        if (prior.source == "AnnualMerit") return true; // Exact previously used fingerprint was checked before this call.
        return HasDatedPeerageMerit29(report, person, prior.year, true)
            || HasDatedPeerageMerit29(report, person, prior.year, false);
    }

    private static bool HasDatedPeerageMerit29(LingyanGalleryReport report, MeritCandidate person, int year, bool military)
    {
        if (!military) return person.regencies.Exists(regency => regency.startYear > year);
        if (person.siegeDetails.Exists(siege => siege.year > year && siege.share > 0)) return true;
        if (LatestDefense29(report.kingdomId, report.polityIndex, person.actorId)?.year > year) return true;
        return person.generalships.Exists(term => term.startYear > year && term.statsKnown
            && (term.kingsSlain > 0 || term.strictCaptainsSlain > 0 || term.strictWarriorKills > 0));
    }

    private static void GrantRoyalPeerages29(LingyanGalleryReport report, Kingdom kingdom, List<MeritCandidate> candidates)
    {
        if (!TryGetReigningRecord(kingdom, out ReignRecord reign) || reign.reignId <= 0 || reign.dynastyIndex != report.polityIndex) return;
        int used = AutomaticPeerageGrants29(reign.reignId);
        int balance = PeerageRules29.RoyalSlots(kingdom.cities.Count, used);
        if (balance == 0)
        {
            AuditPeerageTrial29("peerage29-royal-quota", new { report.kingdomId, reign.reignId, cities = kingdom.cities.Count, used, remaining = 0 });
            return;
        }
        IReadOnlyList<long> sons = KinIndex.For(_graph).Repository.LegalChildren(kingdom.king.getID(), DescentLaw.Patrilineal);
        foreach (long id in sons)
        {
            Actor son = World.world?.units?.get(id);
            if (!EligiblePeerageActor29(son, kingdom) || !IsRoyalSon29(son, kingdom) || CurrentPeerage29(id) != null) continue;
            // 立储停传或同一人曾在该朝取得王爵时，年度入口不再重复新封。
            bool alreadyGranted = false;
            foreach (PeerageEvent29 item in Peerages29(id))
                if (item.actorId == id && item.kingdomId == report.kingdomId && item.dynastyIndex == report.polityIndex
                    && item.grade >= PeerageRules29.Prince) { alreadyGranted = true; break; }
            if (alreadyGranted) continue;
            MeritCandidate person = candidates.Find(candidate => candidate.actorId == id);
            string baseline = person == null ? string.Empty : PeerageMeritBaseline29 + PeerageAnnualMeritKey29(report, person);
            var request = NewPeerageGrant29(kingdom, report.polityIndex, id, PeerageRules29.Prince, null,
                PeerageKinds29.Grant, PeerageSources29.AutomaticRoyal, "成年皇子始封", baseline, null, reign.reignId);
            if (request == null || !TryApplyPeerage29(request, out _)) continue;
            AuditPeerageTrial29("peerage29-royal-grant", new { actorId = id, report.kingdomId, reign.reignId, age = son.getAge() });
            if (--balance == 0) break;
        }
        AuditPeerageTrial29("peerage29-royal-quota", new { report.kingdomId, reign.reignId, cities = kingdom.cities.Count,
            used = AutomaticPeerageGrants29(reign.reignId), remaining = balance });
    }

    private static void AuditPeerageTrial29(string kind, object sample)
    {
#if !LEDGER_SIM
#if !CN_SHARE
        if (Chinese_Name.diagnostics.RuntimeAuditBridge.ObserveEstates)
            Chinese_Name.diagnostics.RuntimeAuditBridge.QueueEstate(kind, sample);
#endif
#endif
    }
}
