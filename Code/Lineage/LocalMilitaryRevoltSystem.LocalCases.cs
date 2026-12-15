using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;
using Planner = Chinese_Name.lineage.LoyalistResponsePlanner;

namespace Chinese_Name.lineage;

internal static partial class LocalMilitaryRevoltSystem
{
    private static void OpenLocalCase(Actor leader, Plot plot, Kingdom kingdom, City city)
    {
        LineageLedger.TryGetReigningRecord(kingdom, out ReignRecord term);
        LineageLedger.TryGetCountry(kingdom.getID(), out CountryRecord country);
        long founder = country?.Current()?.founderId ?? -1;
        int year = Date.getCurrentYear();
        var item = new MilitarySuccessionCase
        {
            plotId = plot.getID(), kingdomId = kingdom.getID(), targetReignId = term?.reignId ?? -1,
            dynastyIndex = term?.dynastyIndex ?? -1, year = year, capitalId = kingdom.capital.getID(),
            seedCityId = city.getID(), leaderId = leader.getID(), houseSurname = KinUtils.GetSurname(leader),
            courtActorId = ActorId(kingdom.king), supportedActorId = leader.getID(), courtTitle = true,
            courtPrestige = UsurpationSystem.ReadRulerPrestige(kingdom.king, term, year),
            oppositionPrestige = UsurpationSystem.ReadRulerPrestige(leader, null, year),
            oppositionTitle = leader == Preview(kingdom), planned = true,
            withinDynasty = founder >= 0 && LineageLedger.IsRestorationRoyal(founder, leader.getID())
        };
        item.plotClans = LineageLedger.CapturePlotClans(leader, plot.units);
        item.localPlotSupporterIds = new List<long>();
        foreach (Actor supporter in plot.units)
            if (supporter?.data != null && supporter.kingdom == kingdom)
                item.localPlotSupporterIds.Add(supporter.getID());
        foreach (City member in kingdom.getCities())
            if (member?.data != null && member.kingdom == kingdom) item.originalCities.Add(member.getID());
        item.originalCities.Sort();
        if (!item.withinDynasty && founder >= 0) item.newName = LineageLedger.FreezeMilitaryDynastyName(kingdom);
        LineageLedger.AddMilitarySuccession(item);
        LineageLedger.OpenLocalRevoltCase(item);
    }

    private static void MaintainLocalCrisis(long kingdomId)
    {
        Kingdom kingdom = World.world.kingdoms.get(kingdomId);
        bool gone = kingdom == null || kingdom.isRekt();
        bool relatedWar = false;
        if (!gone)
            foreach (long warId in LineageLedger.LocalRevoltWarIds(kingdomId))
                if (World.world.wars.get(warId) is War war && !war.hasEnded()) { relatedWar = true; break; }
        LineageLedger.MaintainLocalRevoltCrisis(kingdomId, Date.getCurrentYear(), relatedWar, gone);
    }

    private static void AdvanceLocalCase(MilitarySuccessionCase item, ref Dictionary<long, List<MilitarySuccessionCase>> batches)
    {
        Kingdom court = World.world.kingdoms.get(item.kingdomId);
        if (court == null || court.isRekt()) { Finish(item, "CourtGone"); return; }
        if (item.result == "VictoryPendingTransfer") { Transfer(item, court); return; }

        Kingdom side = item.rebelKingdomId < 0 ? FoundLocalSeed(item, court) : World.world.kingdoms.get(item.rebelKingdomId);
        if (side == null)
        {
            if (item.rebelKingdomId >= 0) Finish(item, "SideGone");
            return;
        }
        War war = item.warId >= 0 ? World.world.wars.get(item.warId) : FindOrStartWar(item, court, side);
        if (war == null)
        {
            if (item.warId >= 0) Finish(item, "WarEvidenceUnavailable");
            else if (World.world.wars.getWar(court, side, true) != null) Finish(item, "ConflictingWar");
            return;
        }
        if (war.hasEnded()) { ObserveClosure(war); return; }
        if (item.localRestoration == true && LineageLedger.TryGetCountry(side.getID(), out CountryRecord restored) &&
            restored.restoration?.warId < 0) LineageLedger.AttachRestorationWar(side.getID(), war.getID());
        if (item.localAllianceReviewed != true)
        {
            JoinLocalRevoltAlliance(item, court, side);
            item.localAllianceReviewed = true;
            LineageLedger.MarkMilitarySuccessionDirty();
        }
        if (!item.localResponseYear.HasValue)
        {
            if (World.world.units.get(item.supportedActorId)?.isAlive() != true)
            {
                item.localResponseYear = Date.getCurrentYear();
                LineageLedger.MarkMilitarySuccessionDirty();
                return;
            }
            batches ??= new Dictionary<long, List<MilitarySuccessionCase>>();
            if (!batches.TryGetValue(item.kingdomId, out var batch))
                batches.Add(item.kingdomId, batch = new List<MilitarySuccessionCase>());
            batch.Add(item);
            return;
        }
        if (item.cities.Exists(NeedsLocalTransfer)) ExecuteLocalResponses(item, court, side);
        TrySettleVictory(item, court, side, war);
    }

    private static void JoinLocalRevoltAlliance(MilitarySuccessionCase item, Kingdom court, Kingdom side)
    {
        if (side.hasAlliance()) return;
        Kingdom founder = null;
        foreach (long warId in LineageLedger.LocalRevoltWarIds(item.kingdomId))
        {
            if (warId == item.warId) continue;
            War otherWar = World.world.wars.get(warId);
            if (otherWar == null || otherWar.hasEnded() || !otherWar.isMainAttacker(court)) continue;
            MilitarySuccessionCase other = LineageLedger.FindMilitarySuccessionByWar(warId);
            if (other == null || !LineageLedger.IsLocalRevoltCase(other.id) || other.result.Length != 0) continue;
            Kingdom ally = World.world.kingdoms.get(other.rebelKingdomId);
            if (ally == null || ally == side || ally.isRekt() || !otherWar.isMainDefender(ally)) continue;
            if (ally.getAlliance() is Alliance alliance)
            {
                if (alliance.hasKingdom(court) || alliance.hasWarsWith(side)) continue;
                alliance.join(side, true, true);
                return;
            }
            founder ??= ally;
        }
        if (founder != null) World.world.alliances.newAlliance(founder, side);
    }

    private static Kingdom FoundLocalSeed(MilitarySuccessionCase item, Kingdom court)
    {
        int year = Date.getCurrentYear();
        City city = World.world.cities.get(item.seedCityId);
        Actor leader = World.world.units.get(item.leaderId);
        long cityId = item.seedCityId;
        long foundingCase = -1;
        if (city?.data != null) city.data.get(DataS.military_revolt_case, out foundingCase, -1L);
        LocalRevoltCityReservation reservation = LineageLedger.ReadLocalRevoltReservation(item, cityId);
        if (reservation != null && city?.kingdom != null && city.kingdom != court &&
            (reservation.targetKingdomId == city.kingdom.getID() || foundingCase == item.id && city.kingdom.king == leader))
            return ConfirmLocalSeed(item, city, leader);

        if (city?.kingdom != court || leader?.city != city || !CanOpenLocalRebellion(leader))
        {
            LineageLedger.ReleaseLocalRevoltCity(item, cityId);
            Finish(item, "NoMobilization");
            return null;
        }

        LoyalistCityFact seed = item.cities.Find(fact => fact.cityId == cityId);
        if (seed == null || seed.evaluatedYear < year && seed.officeDisposition == (int)DualOfficerDisposition.Pending)
        {
            var evaluated = ReadLocalResponse(item, court, city, year, new[] { item }, seed);
            if (seed == null) item.cities.Add(evaluated);
            else item.cities[item.cities.IndexOf(seed)] = evaluated;
            seed = evaluated;
            LineageLedger.MarkMilitarySuccessionDirty();
        }
        LocalOfficeSnapshot offices = LocalOfficeCandidateService.Capture(city);
        if (seed.governorId != ActorId(offices.Governor) || seed.militaryOfficerId != ActorId(offices.MilitaryOfficer))
        {
            LineageLedger.ReleaseLocalRevoltCity(item, cityId);
            Finish(item, "OfficeChanged");
            return null;
        }
        if (seed.side != (int)Planner.Side.Opposition || seed.supportedActorId != item.supportedActorId)
        {
            LineageLedger.ReleaseLocalRevoltCity(item, cityId);
            if (seed.officeDisposition != (int)DualOfficerDisposition.Pending)
                Finish(item, seed.suppressedRevolt ? "SuppressedLocally" : "OtherLocalFaction");
            return null;
        }

        if (reservation != null && reservation.year != year) LineageLedger.ReleaseLocalRevoltCity(item, cityId);
        LocalRevoltReservationResult admission = LineageLedger.TryReserveLocalRevoltCity(item, cityId, year, court.countCities());
        if (admission != LocalRevoltReservationResult.Reserved)
        {
            if (admission != LocalRevoltReservationResult.ReservationPending)
                Finish(item, admission.ToString());
            return null;
        }

        RestorationSystem.Attempt restoration = null;
        try
        {
            var otherLeaders = new HashSet<long>();
            foreach (var other in LineageLedger.PendingMilitarySuccessions())
                if (other.kingdomId == item.kingdomId && other.id != item.id && other.result.Length == 0 &&
                    LineageLedger.IsLocalRevoltCase(other.id)) otherLeaders.Add(other.leaderId);
            restoration = RestorationSystem.Begin(leader, otherLeaders);
            city.data.set(DataS.military_revolt_case, item.id);
            SuccessionEffects.FoundMilitarySide(city, leader, item.kingdomId);
            if (city.kingdom != null && city.kingdom != court)
            {
                Actor ruler = city.kingdom.king;
                item.localRestoration = restoration?.prepared == true && restoration.createdId == city.kingdom.getID() &&
                    ActorId(ruler) == restoration.candidate.ActorId;
                if (item.localRestoration == true)
                {
                    item.supportedActorId = ruler.getID();
                    item.oppositionPrestige = UsurpationSystem.ReadRulerPrestige(ruler, null, year);
                    item.oppositionTitle = false;
                    seed.supportedActorId = item.supportedActorId;
                    if (seed.governorTargetId == item.leaderId) seed.governorTargetId = item.supportedActorId;
                    if (seed.officerTargetId == item.leaderId) seed.officerTargetId = item.supportedActorId;
                }
                if (ruler == leader || item.localRestoration == true)
                {
                    Kingdom founded = ConfirmLocalSeed(item, city, ruler);
                    if (founded != null && item.localRestoration == true) FindOrStartWar(item, court, founded);
                    return founded;
                }
            }
        }
        finally
        {
            if (city.kingdom == court)
            {
                city.data.set(DataS.military_revolt_case, -1L);
                LineageLedger.ReleaseLocalRevoltCity(item, cityId);
            }
            RestorationSystem.Complete(restoration);
        }
        LineageLedger.ReleaseLocalRevoltCity(item, cityId);
        Finish(item, "NoMobilization");
        return null;
    }

    private static Kingdom ConfirmLocalSeed(MilitarySuccessionCase item, City city, Actor leader)
    {
        Kingdom side = city.kingdom;
        LocalRevoltCityReservation reservation = LineageLedger.ReadLocalRevoltReservation(item, city.getID());
        if (reservation == null || !LineageLedger.CommitLocalRevoltCity(item, city.getID(), side.getID())) return null;
        item.rebelKingdomId = side.getID();
        item.localSeedYear = reservation.year;
        LoyalistCityFact seed = item.cities.Find(fact => fact.cityId == city.getID());
        if (seed != null) RecordLocalTransfer(seed, "DirectDefection", true);
        if (leader?.isAlive() == true && leader.city != city && side.king == leader) leader.joinCity(city);
        LineageLedger.MarkMilitarySuccessionDirty();
        return side;
    }

    private static void RespondToLocalCases(List<MilitarySuccessionCase> contenders, Kingdom court,
        MilitarySuccessionCase[] pending)
    {
        if (court == null || court.isRekt()) return;
        contenders.RemoveAll(item => item.result.Length != 0 || item.localResponseYear.HasValue);
        if (contenders.Count == 0) return;
        int year = Date.getCurrentYear();
        var protectedCities = new HashSet<long>();
        foreach (MilitarySuccessionCase other in pending)
        {
            if (other.kingdomId != court.getID() || other.result.Length != 0 || !LineageLedger.IsLocalRevoltCase(other.id)) continue;
            if (other.rebelKingdomId < 0) protectedCities.Add(other.seedCityId);
            foreach (var prior in other.cities)
                if (NeedsLocalTransfer(prior)) protectedCities.Add(prior.cityId);
        }
        var decisions = new Dictionary<long, List<LoyalistCityFact>>();
        foreach (var contender in contenders)
        {
            decisions.Add(contender.supportedActorId, new List<LoyalistCityFact>());
            foreach (var fact in contender.cities) protectedCities.Add(fact.cityId);
        }
        int nationalTroops = LocalOfficeLoyaltyService.NationalTroops(court);
        int maxOfficeTroops = LocalRevoltAuthorityService.MaxOfficeTroops(court);
        foreach (City city in court.getCities())
        {
            if (city?.data == null || city == court.capital || city.kingdom != court || protectedCities.Contains(city.getID())) continue;
            LoyalistCityFact fact = ReadLocalResponse(contenders[0], court, city, year, contenders, null,
                nationalTroops, maxOfficeTroops);
            if (!decisions.TryGetValue(fact.supportedActorId, out var selected))
                selected = decisions[contenders[0].supportedActorId];
            selected.Add(fact);
        }
        foreach (var item in contenders)
        {
            var facts = decisions[item.supportedActorId];
            var seed = World.world.cities.get(item.seedCityId);
            var neighbours = new HashSet<long>();
            if (seed != null)
                foreach (City neighbour in seed.neighbours_cities)
                    if (neighbour != null) neighbours.Add(neighbour.getID());
            facts.Sort((left, right) =>
            {
                int order = Committed(right).CompareTo(Committed(left));
                if (order == 0) order = Joint(right).CompareTo(Joint(left));
                if (order == 0) order = Nullable.Compare(right.localSupportStrength, left.localSupportStrength);
                if (order == 0) order = neighbours.Contains(right.cityId).CompareTo(neighbours.Contains(left.cityId));
                return order == 0 ? left.cityId.CompareTo(right.cityId) : order;
            });
            foreach (var fact in facts)
                if (fact.supportedActorId == item.supportedActorId && fact.action == (int)Planner.ResponseAction.TakeArms)
                    fact.localTransferResult = "AwaitingTransfer";
            item.cities.AddRange(facts);
            item.localResponseYear = year;

            bool Committed(LoyalistCityFact fact) => item.localPlotSupporterIds?.Contains(fact.leaderId) == true ||
                Joint(fact) && (item.localPlotSupporterIds?.Contains(fact.governorId) == true ||
                    item.localPlotSupporterIds?.Contains(fact.militaryOfficerId) == true);
            bool Joint(LoyalistCityFact fact) => fact.officeDisposition == (int)DualOfficerDisposition.Joint;
        }
        LineageLedger.MarkMilitarySuccessionDirty();
        foreach (var item in contenders)
        {
            Kingdom side = World.world.kingdoms.get(item.rebelKingdomId);
            if (side != null && item.result.Length == 0) ExecuteLocalResponses(item, court, side);
        }
    }

    private static bool NeedsLocalTransfer(LoyalistCityFact fact) => !fact.mobilized &&
        fact.localTransferResult is "AwaitingTransfer" or "ReservationPending" or "TransferFailed";

    private static void ExecuteLocalResponses(MilitarySuccessionCase item, Kingdom court, Kingdom side)
    {
        foreach (var fact in item.cities)
        {
            if (fact.cityId == item.seedCityId || fact.mobilized) continue;
            var reservation = LineageLedger.ReadLocalRevoltReservation(item, fact.cityId);
            if (reservation == null && !NeedsLocalTransfer(fact)) continue;
            City city = World.world.cities.get(fact.cityId);
            if (city?.kingdom == side && !item.capturedCities.Contains(fact.cityId) &&
                LineageLedger.CommitLocalRevoltCity(item, fact.cityId, side.getID()))
                RecordLocalTransfer(fact, "DirectDefection", true);
            else if (city?.kingdom != court || city == court.capital || fact.supportedActorId != item.supportedActorId)
            {
                LineageLedger.ReleaseLocalRevoltCity(item, fact.cityId);
                RecordLocalTransfer(fact, "OwnershipChanged", false);
            }
            else
            {
                TransferLocalResponse(item, court, side, city, fact, Date.getCurrentYear());
                if (NeedsLocalTransfer(fact)) return;
            }
        }
    }

    private static void TransferLocalResponse(MilitarySuccessionCase item, Kingdom court, Kingdom side,
        City city, LoyalistCityFact fact, int year)
    {
        long cityId = city.getID();
        LocalRevoltReservationResult admission = LineageLedger.TryReserveLocalRevoltCity(item, cityId, year,
            court.countCities(), side.getID());
        if (admission != LocalRevoltReservationResult.Reserved)
        {
            RecordLocalTransfer(fact, admission.ToString(), false);
            return;
        }

        try { city.joinAnotherKingdom(side, false, true); }
        finally
        {
            if (city.kingdom == side && LineageLedger.CommitLocalRevoltCity(item, cityId, side.getID()))
                RecordLocalTransfer(fact, "DirectDefection", true);
            else if (city.kingdom != side)
            {
                LineageLedger.ReleaseLocalRevoltCity(item, cityId);
                RecordLocalTransfer(fact, "TransferFailed", false);
            }
        }
    }

    private static void RecordLocalTransfer(LoyalistCityFact fact, string result, bool mobilized)
    {
        fact.localTransferResult = result;
        fact.mobilized = mobilized;
        LineageLedger.MarkMilitarySuccessionDirty();
    }

    private static LoyalistCityFact ReadLocalResponse(MilitarySuccessionCase item, Kingdom court, City city,
        int year, IReadOnlyList<MilitarySuccessionCase> contenders, LoyalistCityFact prior = null,
        int? nationalTroops = null, int? maxOfficeTroops = null)
    {
        LocalOfficeSnapshot offices = LocalOfficeCandidateService.Capture(city);
        Actor governor = offices.Governor;
        Actor officer = offices.DistinctMilitaryOfficer;
        bool sameHolder = governor != null && governor == offices.MilitaryOfficer;
        var governorLoyalty = LocalOfficeLoyaltyService.Read(offices, military: false, nationalTroops);
        var officerLoyalty = officer == null && !sameHolder ? null :
            LocalOfficeLoyaltyService.Read(offices, military: true, nationalTroops);
        long cityId = city.getID();
        int cityLoyalty = city.getLoyalty();
        Actor ruler = court.king;
        long courtId = ActorId(ruler);
        LineageLedger.TryGetReigningRecord(court, out ReignRecord term);
        bool sameTerm = item.courtActorId == courtId && item.targetReignId > 0 && term?.reignId == item.targetReignId;
        var incumbent = new Planner.Candidate(courtId, sameTerm ? item.courtPrestige :
            RulerPrestigeService.Details(court)?.Score, true);
        LineageLedger.TryGetCountry(court.getID(), out CountryRecord country);
        long founder = country?.Current()?.founderId ?? -1;
        long governorId = ActorId(governor);
        long officerId = ActorId(offices.MilitaryOfficer);
        long? governorSupport = null, officerSupport = null;
        long governorTarget = ReadOfficeTarget(governor, false, governorLoyalty?.Stance);
        if (sameHolder && governorTarget < 0 && officerLoyalty?.Stance == LocalOfficeStance.Opposition)
            governorTarget = ReadOfficeTarget(governor, true, officerLoyalty?.Stance);
        long officerTarget = ReadOfficeTarget(officer, true, officerLoyalty?.Stance);
        var fact = new LoyalistCityFact
        {
            cityId = cityId, governorId = governorId, militaryOfficerId = officerId,
            localCityLoyalty = cityLoyalty, evaluatedYear = year,
            governorLoyalty = governorLoyalty?.Total, officerLoyalty = officerLoyalty?.Total,
            governorStance = (int)(governorLoyalty?.Stance ?? LocalOfficeStance.Unknown),
            officerStance = (int)(officerLoyalty?.Stance ?? LocalOfficeStance.Unknown),
            governorTargetId = governorTarget < 0 ? null : governorTarget,
            officerTargetId = officerTarget < 0 ? null : officerTarget,
            troops = offices.Army == null ? null : LocalOfficeLoyaltyService.ActiveTroops(offices.Army),
            initiatorOffice = item.seedCityId != cityId ? (int)LocalOfficeKind.Unknown : item.leaderId == governorId
                ? (int)LocalOfficeKind.Governor : (int)LocalOfficeKind.Officer
        };

        if (governorTarget < 0 && officerTarget < 0)
        {
            fact.officeDisposition = (int)DualOfficerDisposition.Pending;
            fact.supportReason = "NoKnownSupport";
            return fact;
        }

        long winner = governorTarget >= 0 ? governorId : officerId;
        long target = governorTarget >= 0 ? governorTarget : officerTarget;
        DualOfficerDisposition disposition = DualOfficerDisposition.SingleOfficer;
        if (governorTarget >= 0 && officerTarget >= 0)
        {
            if (governorTarget == officerTarget)
            {
                disposition = DualOfficerDisposition.Joint;
                if (item.seedCityId == cityId) winner = item.leaderId;
            }
            else
            {
                disposition = DualOfficerDisposition.Clash;
                var input = LocalRevoltAuthorityService.Read(offices, World.world.units.get(governorTarget),
                    governorTarget == courtId || contenders.Count > 0 && HasLocalTitle(contenders, governorTarget), maxOfficeTroops);
                bool sameConflict = prior?.governorId == governorId && prior.militaryOfficerId == officerId &&
                    prior.governorTargetId == governorTarget && prior.officerTargetId == officerTarget &&
                    prior.localAuthorityDecision?.WinnerOffice != LocalOfficeKind.Unknown;
                var decision = sameConflict && prior.localAuthorityDecision.HasValue ? prior.localAuthorityDecision.Value :
                    LocalRevoltAuthorityCore.Decide(input, LocalRevoltAuthorityService.DrawKey(
                        LineageLedger.LocalRevoltCrisisId(item.id), cityId, governorId, officerId, governorTarget, officerTarget));
                fact.localAuthorityInput = sameConflict ? prior.localAuthorityInput : input;
                fact.localAuthorityDecision = decision;
                fact.governorStrength = (decimal?)decision.GovernorScore;
                fact.officerStrength = (decimal?)decision.OfficerScore;
                if (decision.WinnerOffice == LocalOfficeKind.Unknown)
                {
                    fact.officeDisposition = (int)DualOfficerDisposition.Pending;
                    fact.supportReason = "AuthorityUnknown";
                    return fact;
                }
                bool governorWins = decision.WinnerOffice == LocalOfficeKind.Governor;
                winner = governorWins ? governorId : officerId;
                target = governorWins ? governorTarget : officerTarget;
                fact.clashWinnerId = winner;
                fact.clashLoserId = governorWins ? officerId : governorId;
                fact.clashSettled = true;
            }
        }
        bool supportsCourt = courtId >= 0 && target == courtId;
        fact.officeDisposition = (int)disposition;
        fact.leaderId = winner;
        fact.localSupportStrength = winner == governorId ? governorSupport : officerSupport;
        fact.alive = true;
        fact.supportedActorId = target;
        fact.side = (int)(supportsCourt ? Planner.Side.Court : Planner.Side.Opposition);
        fact.supportReason = disposition.ToString();
        fact.suppressedRevolt = supportsCourt && item.seedCityId == cityId;
        bool mobilizes = !supportsCourt && (winner == governorId || fact.troops >= Math.Max(1, SimGlobals.m.rebellions_min_warriors));
        fact.action = (int)(mobilizes ? Planner.ResponseAction.TakeArms : Planner.ResponseAction.VoiceSupport);
        return fact;

        long ReadOfficeTarget(Actor holder, bool military, LocalOfficeStance? stance)
        {
            if (holder == null) return -1;
            long id = ActorId(holder);
            foreach (MilitarySuccessionCase contender in contenders)
                if (contender.seedCityId == cityId && id == contender.supportedActorId) return id;
            long declaredTarget = -1;
            foreach (MilitarySuccessionCase contender in contenders)
            {
                if (contender.localPlotSupporterIds?.Contains(id) != true) continue;
                if (declaredTarget >= 0 && declaredTarget != contender.supportedActorId) return -1;
                declaredTarget = contender.supportedActorId;
            }
            if (declaredTarget >= 0) return declaredTarget;
            if (stance is null or LocalOfficeStance.Unknown) return -1;
            if (stance == LocalOfficeStance.Court) return courtId;

            long? appointer = LocalOfficeLoyaltyService.ReadAppointmentRuler(offices, holder, military);
            var courtEvidence = LocalOfficeLoyaltyService.ReadSupportEvidence(offices, holder, ruler, appointer);
            bool royal = founder > 0 && LineageLedger.IsRestorationRoyal(founder, id);
            long? bestMargin = null;
            long targetId = -1;
            bool tied = false;
            foreach (MilitarySuccessionCase contender in contenders)
            {
                Actor claimant = World.world.units.get(contender.supportedActorId);
                if (claimant?.isAlive() != true) continue;
                var opposition = new Planner.Candidate(contender.supportedActorId, contender.oppositionPrestige,
                    contender.oppositionTitle);
                bool protectsDynasty = royal && (contender.localRestoration == true || !contender.withinDynasty);
                var support = LocalOfficeLoyaltyService.ReadSupportEvidence(offices, holder, claimant, appointer,
                    challenger: true, protectsDynasty: protectsDynasty);
                long? margin = Planner.LocalSupportMargin(incumbent, courtEvidence, opposition, support, cityLoyalty,
                    stance == LocalOfficeStance.Opposition);
                if (!margin.HasValue) continue;
                if (bestMargin.HasValue && margin.Value <= bestMargin.Value)
                {
                    if (margin == bestMargin && targetId != claimant.getID()) tied = true;
                    continue;
                }
                bestMargin = margin;
                targetId = claimant.getID();
                tied = false;
            }
            if (bestMargin.HasValue && !tied)
            {
                if (id == governorId) governorSupport = bestMargin;
                else officerSupport = bestMargin;
                return targetId;
            }
            return stance == LocalOfficeStance.Compare && Planner.HasKnownSupport(incumbent, courtEvidence) ? courtId : -1;
        }
    }

    private static bool HasLocalTitle(IReadOnlyList<MilitarySuccessionCase> contenders, long target)
    {
        foreach (MilitarySuccessionCase contender in contenders)
            if (contender.supportedActorId == target && contender.oppositionTitle) return true;
        return false;
    }
}
