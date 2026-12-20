using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;
using Planner = Chinese_Name.lineage.LoyalistResponsePlanner;

namespace Chinese_Name.lineage;

internal static partial class LocalMilitaryRevoltSystem
{
    private static bool Ready => LineageLedger.WorldReady && !LineageLedger.ReadOnly && World.world != null;
    private static float _nextRecovery;

    internal static void FreezeCoup(Kingdom kingdom, CoupAttempt attempt)
    {
        if (LineageLedger.FindMilitarySuccessionByCoup(attempt.attemptId) != null ||
            !LineageLedger.TryGetReigningRecord(kingdom, out ReignRecord term)) return;
        Actor newKing = World.world.units.get(attempt.instigatorId);
        Actor heir = Preview(kingdom);
        Actor claimant = attempt.killPredecessor ? heir == newKing ? null : heir : kingdom.king;
        Plot plot = World.world.plots.get(attempt.plotId);
        MilitarySuccessionCase item = Freeze(kingdom, term, newKing, claimant, plot, true, heir, true);
        item.coupId = attempt.attemptId;
        item.withinDynasty = true;
        LineageLedger.AddMilitarySuccession(item);
    }

    // Original rebellion plots reach this point only after their ordinary eligibility and progression.
    internal static void HandleLocalPlot(Actor leader, Plot plot)
    {
        if (!Ready || plot == null || plot.getAsset() != PlotsLibrary.rebellion ||
            !CanOpenLocalRebellion(leader)) return;
        Kingdom kingdom = leader.kingdom;
        City city = leader.city;
        MaintainLocalCrisis(kingdom.getID());
        foreach (MilitarySuccessionCase previous in LineageLedger.PendingMilitarySuccessions())
        {
            if (previous.plotId == plot.getID() || previous.kingdomId == kingdom.getID() &&
                previous.seedCityId == city.getID() && previous.supportedActorId == leader.getID()) return;
        }
        OpenLocalCase(leader, plot, kingdom, city);
    }

    private static bool IsLocalOfficeholder(LocalOfficeSnapshot office, Actor actor) =>
        actor != null && (office.Governor == actor || office.MilitaryOfficer == actor);

    internal static bool IsRebellionOfficeholder(Actor actor) => IsRebellionOfficeholder(actor, LocalOfficeCandidateService.Capture(actor?.city));

    private static bool IsRebellionOfficeholder(Actor actor, LocalOfficeSnapshot offices) =>
        IsLocalOfficeholder(offices, actor) && actor.city == offices.City && !actor.isKing() && !offices.IsCapital;

    internal static bool CanOpenLocalRebellion(Actor actor)
    {
        if (!Ready || actor == null) return false;
        var offices = LocalOfficeCandidateService.Capture(actor.city);
        if (!CanProposeRebellion(actor, offices)) return false;
        if (actor == offices.Governor && CanRise(actor, LocalOfficeLoyaltyService.Read(offices, false)))
            return true;
        return actor == offices.MilitaryOfficer && CanMobilizeOfficer(offices, LocalOfficeLoyaltyService.Read(offices, true));
    }

    internal static bool CanProposeRebellion(Actor actor, LocalOfficeSnapshot offices)
    {
        if (!Ready || !IsRebellionOfficeholder(actor, offices) || PlotsLibrary.rebellion?.isAllowedByWorldLaws() != true)
            return false;
        Kingdom kingdom = offices.Kingdom;
        return !CivilUprisingSystem.IsMilitarySide(kingdom) && kingdom.countCities() > 1 && kingdom.hasCapital() &&
            kingdom.getAge() > SimGlobals.m.rebellions_min_age && !actor.hasTrait("pacifist") &&
            PatriarchalSystem.CanFoundKingdom(actor);
    }

    internal static bool CanRise(Actor holder, LocalOfficeLoyaltyBreakdown? loyalty) =>
        holder != null && LocalOfficeLoyaltyCore.CanRise(loyalty, holder.hasTrait(TraitIds.COVETOUS));

    internal static bool CanMobilizeOfficer(LocalOfficeSnapshot offices, LocalOfficeLoyaltyBreakdown? loyalty) =>
        CanRise(offices.MilitaryOfficer, loyalty) &&
        LocalOfficeLoyaltyService.ActiveTroops(offices.Army) >= Math.Max(1, SimGlobals.m.rebellions_min_warriors);

    private static Actor Preview(Kingdom kingdom) =>
        PatriarchalSystem.TryPreviewKing(kingdom, kingdom.king, out Actor heir) ? heir : null;

    private static long ActorId(Actor actor) => actor?.data?.id ?? -1;

    private static MilitarySuccessionCase Freeze(Kingdom kingdom, ReignRecord term, Actor court,
        Actor opposition, Plot plot, bool coup, Actor heir, bool withinDynasty)
    {
        int year = Date.getCurrentYear();
        var item = new MilitarySuccessionCase
        {
            plotId = plot?.data?.id ?? -1, kingdomId = kingdom.getID(), targetReignId = term.reignId,
            dynastyIndex = term.dynastyIndex, year = year, capitalId = kingdom.capital?.data?.id ?? -1,
            courtActorId = ActorId(court), supportedActorId = ActorId(opposition),
            courtPrestige = UsurpationSystem.ReadRulerPrestige(court, coup ? null : term, year),
            oppositionPrestige = opposition == null ? null :
                UsurpationSystem.ReadRulerPrestige(opposition, coup && ActorId(opposition) == term.toId ? term : null, year),
            courtTitle = !coup || court == heir,
            oppositionTitle = opposition != null && (opposition == heir || coup && ActorId(opposition) == term.toId),
            withinDynasty = withinDynasty
        };
        bool alreadyContesting = false;
        foreach (War war in kingdom.getWars(false))
            if (war != null && !war.hasEnded() && war.getAsset() == WarTypeLibrary.rebellion)
            { alreadyContesting = true; break; }
        int nationalTroops = LocalOfficeLoyaltyService.NationalTroops(kingdom);
        foreach (City city in kingdom.getCities())
        {
            if (city?.data == null || city.kingdom != kingdom) continue;
            item.originalCities.Add(city.getID());
            LocalOfficeSnapshot offices = LocalOfficeCandidateService.Capture(city);
            if (offices.Valid)
                item.cities.Add(FreezeCity(item, offices, court, opposition, plot, coup, nationalTroops,
                    alreadyContesting ? Planner.Participation.Other : Planner.Participation.None));
        }
        return item;
    }

    private static LoyalistCityFact FreezeCity(MilitarySuccessionCase item, LocalOfficeSnapshot offices,
        Actor courtActor, Actor oppositionActor, Plot plot, bool coup, int nationalTroops, Planner.Participation participation)
    {
        Actor governor = offices.Governor;
        Actor officer = offices.DistinctMilitaryOfficer;
        long cityId = offices.City.getID();
        int officerTroops = officer == null ? 0 : LocalOfficeLoyaltyService.ActiveTroops(offices.Army);
        int? governorTroops = offices.CityWarriors >= officerTroops ? offices.CityWarriors - officerTroops : null;
        LocalOfficeLoyaltyBreakdown? governorLoyalty = LocalOfficeLoyaltyService.Read(offices, military: false, nationalTroops);
        LocalOfficeLoyaltyBreakdown? officerLoyalty = officer == null ? null :
            LocalOfficeLoyaltyService.Read(offices, military: true, nationalTroops);
        var court = new Planner.Candidate(item.courtActorId, item.courtPrestige, item.courtTitle);
        var opposition = new Planner.Candidate(item.supportedActorId, item.oppositionPrestige, item.oppositionTitle);
        var governorCity = OfficeCity(governor, false, governorTroops, governorLoyalty);
        var officerCity = OfficeCity(officer, true, officerTroops, officerLoyalty);
        var governorResponse = Planner.PlanCity(court, opposition, governorCity);
        var officerResponse = Planner.PlanCity(court, opposition, officerCity);
        LocalOfficeStance governorStance = Stance(governorResponse.SupportedSide);
        LocalOfficeStance officerStance = Stance(officerResponse.SupportedSide);
        int? totalTroops = governorTroops + officerTroops;
        double? governorWarfare = Warfare(governor);
        double? officerWarfare = Warfare(officer);
        double? maxWarfare = Math.Max(governorWarfare ?? 0, officerWarfare ?? 0);
        var governorInput = Input(governor, governorStance, governorTroops, governorWarfare);
        var officerInput = Input(officer, officerStance, officerTroops, officerWarfare);
        LocalOfficeKind initiator = LocalOfficeKind.Unknown;
        if (!offices.IsCapital && participation == Planner.Participation.None)
        {
            if (!coup && item.supportedActorId == ActorId(governor))
                initiator = LocalOfficeKind.Governor;
            else if (!coup && item.supportedActorId == ActorId(officer))
                initiator = LocalOfficeKind.Officer;
            else if (governorResponse.Action == Planner.ResponseAction.TakeArms && governorStance == LocalOfficeStance.Opposition)
                initiator = LocalOfficeKind.Governor;
            else if (officerResponse.Action == Planner.ResponseAction.TakeArms && officerStance == LocalOfficeStance.Opposition)
                initiator = LocalOfficeKind.Officer;
        }
        DualOfficerResolution decision = DualOfficerCoupCore.Resolve(new DualOfficerCaseInput(governorInput, officerInput,
            initiator));
        long representative = decision.RepresentativeId ?? -1;
        bool officerRepresents = representative > 0 && representative == ActorId(officer);
        Planner.CityResponse response = officerRepresents ? officerResponse : governorResponse;
        Planner.City representedCity = officerRepresents ? officerCity : governorCity;
        if (decision.Disposition == DualOfficerDisposition.Joint)
        {
            // 合议后代表调动全城兵力，沿用本人择主依据和本城参战限制。
            representedCity = representedCity.WithAvailableTroops(offices.CityWarriors);
            response = Planner.PlanCity(court, opposition, representedCity);
        }
        Actor actor = officerRepresents ? officer : governor;
        return new LoyalistCityFact
        {
            cityId = cityId, leaderId = representative, governorId = ActorId(governor),
            militaryOfficerId = ActorId(offices.MilitaryOfficer), governorStance = (int)governorStance,
            officerStance = (int)officerStance, officerLoyalty = officerLoyalty?.Total,
            officeDisposition = (int)decision.Disposition, initiatorOffice = (int)initiator,
            governorStrength = decision.GovernorScore, officerStrength = decision.OfficerScore,
            clashWinnerId = decision.WinnerId ?? -1, clashLoserId = decision.LoserId ?? -1,
            troops = representative < 0 ? null : representedCity.AvailableTroops,
            alive = representative > 0, canFound = representative > 0 && !offices.IsCapital &&
                representative != item.courtActorId && PatriarchalSystem.CanFoundKingdom(actor),
            supportedActorId = representative < 0 ? -1 : response.SupportedActorId ?? -1,
            side = (int)(representative < 0 ? Planner.Side.None : response.SupportedSide),
            action = (int)(representative < 0 ? Planner.ResponseAction.Watch : response.Action),
            supportReason = representative < 0 ? decision.Disposition.ToString() : response.SupportReason.ToString(),
            actionReason = representative < 0 ? Planner.ActionReason.NoSupport.ToString() : response.ActionReason.ToString(),
            participation = (int)participation,
            courtScore = representative < 0 ? null : response.CourtScore,
            oppositionScore = representative < 0 ? null : response.OppositionScore
        };

        OfficerSideInput? Input(Actor holder, LocalOfficeStance stance, int? troops, double? warfare)
        {
            if (holder == null) return null;
            double? veterans = VeteranService.Strength(holder);
            int? personal = RulerPrestigeService.Personal(holder);
            double? prestige = personal.HasValue ? Math.Min(1d, (double)personal.Value / Planner.MaximumPersonalPrestige) : null;
            return new OfficerSideInput(ActorId(holder), stance, true, new LocalOfficeStrength(
                Ratio(troops, totalTroops), Ratio(warfare, maxWarfare), veterans, prestige));
        }

        Planner.City OfficeCity(Actor holder, bool military, int? troops, LocalOfficeLoyaltyBreakdown? loyalty)
        {
            long id = ActorId(holder);
            if (holder == null)
                return new Planner.City(cityId, id, null, leaderAlive: false);
            bool committed = id == (coup ? item.courtActorId : item.supportedActorId) ||
                plot?.units?.Contains(holder) == true;
            Planner.Side commitment = committed ? coup ? Planner.Side.Court : Planner.Side.Opposition : Planner.Side.None;
            Planner.Side preference = Planner.Side.None;
            if (!item.withinDynasty)
            {
                switch (loyalty?.Stance)
                {
                    case LocalOfficeStance.Court:
                        preference = Planner.Side.Court;
                        break;
                    case LocalOfficeStance.Opposition:
                        preference = Planner.Side.Opposition;
                        break;
                }
            }
            long? appointer = LocalOfficeLoyaltyService.ReadAppointmentRuler(offices, holder, military);
            return new Planner.City(cityId, id, troops, commitment, participation,
                LocalOfficeLoyaltyService.ReadSupportEvidence(offices, holder, courtActor, appointer, challenger: coup),
                LocalOfficeLoyaltyService.ReadSupportEvidence(offices, holder, oppositionActor, appointer, challenger: !coup),
                true, !offices.IsCapital, preference);
        }
    }

    private static LocalOfficeStance Stance(Planner.Side side) => side switch
    {
        Planner.Side.Court => LocalOfficeStance.Court,
        Planner.Side.Opposition => LocalOfficeStance.Opposition,
        _ => LocalOfficeStance.Unknown
    };

    private static double? Warfare(Actor actor)
    {
        if (actor?.stats == null || float.IsNaN(actor.warfare) || float.IsInfinity(actor.warfare)) return null;
        return Math.Max(0, actor.warfare);
    }

    private static double? Ratio(double? amount, double? maximum) =>
        !amount.HasValue || !maximum.HasValue ? null : maximum == 0 ? 0 : amount / maximum;

    internal static void Pump()
    {
        if (!Ready) return;
        float now = UnityEngine.Time.realtimeSinceStartup;
        if (now < _nextRecovery) return;
        _nextRecovery = now + 1f;
        foreach (long kingdomId in LineageLedger.ActiveLocalRevoltKingdoms())
            MaintainLocalCrisis(kingdomId);
        var pending = LineageLedger.PendingMilitarySuccessions();
        Dictionary<long, List<MilitarySuccessionCase>> batches = null;
        foreach (MilitarySuccessionCase item in pending)
        {
            try
            {
                if (item.result.Length != 0 && item.result != "VictoryPendingTransfer") continue;
                if (LineageLedger.IsLocalRevoltCase(item.id)) AdvanceLocalCase(item, ref batches);
                else Advance(item);
            }
            catch (Exception error) { UnityEngine.Debug.LogWarning("[CN_Lineage] 地方争位恢复：" + error.Message); }
        }
        if (batches == null) return;
        foreach (var batch in batches)
        {
            try { RespondToLocalCases(batch.Value, World.world.kingdoms.get(batch.Key), pending); }
            catch (Exception error) { UnityEngine.Debug.LogWarning("[CN_Lineage] 地方响应恢复：" + error.Message); }
        }
    }

    private static void Advance(MilitarySuccessionCase item)
    {
        Kingdom court = World.world.kingdoms.get(item.kingdomId);
        if (court == null || court.isRekt()) { Finish(item, "CourtGone"); return; }
        bool coup = item.coupId >= 0;
        if (coup && !item.planned)
        {
            if (!LineageLedger.TryGetCoupAttempt(item.coupId, out CoupAttempt attempt) ||
                attempt.state == CoupStates.Cancelled) { Finish(item, "Cancelled"); return; }
            if (attempt.state != CoupStates.Recorded) return;
            if (!attempt.won) { Finish(item, "CoupFailed"); return; }
            item.targetReignId = attempt.resultingReignId;
            Actor claimant = World.world.units.get(item.supportedActorId);
            if (claimant?.isAlive() != true || claimant.kingdom != court) item.supportedActorId = -1;
        }
        if (item.result == "VictoryPendingTransfer")
        {
            Transfer(item, court);
            return;
        }
        if (!item.planned) Plan(item, coup);
        if (!LineageLedger.TryGetReigningRecord(court, out ReignRecord reigning) ||
            reigning.reignId != item.targetReignId)
        {
            if (item.warId < 0) Finish(item, "CourtChanged");
            // An active war may still end, but it cannot displace a different reign.
            return;
        }
        if (!coup && item.rebelKingdomId < 0 && World.world.cities.get(item.seedCityId)?.kingdom == court)
        {
            Finish(item, "LegacyHold");
            return;
        }
        SettleClashes(item, court);
        if (item.seedCityId < 0) { Finish(item, "NoArmedResponse"); return; }
        LoyalistCityFact seed = item.cities.Find(fact => fact.cityId == item.seedCityId);
        if (item.rebelKingdomId < 0 && seed?.officeDisposition != null &&
            (seed.side != (int)Planner.Side.Opposition || seed.action != (int)Planner.ResponseAction.TakeArms))
        {
            Finish(item, seed.suppressedRevolt ? "SuppressedLocally" :
                seed.officeDisposition == (int)DualOfficerDisposition.Pending ? "LocalAlignmentPending" : "NoMobilization");
            return;
        }
        Kingdom side = GetOrFoundSide(item, court);
        if (side == null)
        {
            if (item.rebelKingdomId < 0) Finish(item, "NoMobilization");
            else if (item.warId < 0) Finish(item, "SideGone");
            return;
        }
        War war = item.warId >= 0 ? World.world.wars.get(item.warId) : FindOrStartWar(item, court, side);
        if (war == null)
        {
            if (item.warId >= 0) Finish(item, "WarEvidenceUnavailable");
            return;
        }
        if (war.hasEnded()) { ObserveClosure(war); return; }
        if (coup) Mobilize(item, court, side, true);
        TrySettleVictory(item, court, side, war);
    }

    private static void Plan(MilitarySuccessionCase item, bool coup)
    {
        var cities = new List<Planner.City>(item.cities.Count);
        var court = new Planner.Candidate(item.courtActorId, item.courtPrestige, item.courtTitle);
        var opposition = new Planner.Candidate(item.supportedActorId, item.oppositionPrestige, item.oppositionTitle);
        foreach (LoyalistCityFact city in item.cities)
            if (city.officeDisposition == null)
                cities.Add(new Planner.City(city.cityId, city.leaderId, city.troops, (Planner.Side)city.commitment,
                (Planner.Participation)city.participation,
                Planner.SupportEvidence.Legacy(item.courtPrestige, city.courtKin, city.courtAppointment),
                Planner.SupportEvidence.Legacy(item.oppositionPrestige, city.oppositionKin, city.oppositionAppointment),
                city.alive, city.cityId != item.capitalId));
        var byCity = new Dictionary<long, LoyalistCityFact>();
        foreach (LoyalistCityFact city in item.cities) byCity[city.cityId] = city;
        foreach (Planner.CityResponse answer in Planner.Plan(court, opposition, cities))
        {
            LoyalistCityFact city = byCity[answer.CityId];
            city.supportedActorId = answer.SupportedActorId ?? -1;
            city.side = (int)answer.SupportedSide;
            city.action = (int)answer.Action;
            city.supportReason = answer.SupportReason.ToString();
            city.actionReason = answer.ActionReason.ToString();
            city.courtScore = answer.CourtScore;
            city.oppositionScore = answer.OppositionScore;
        }
        foreach (LoyalistCityFact city in item.cities)
            if (city.officeDisposition.HasValue && city.side == (int)Planner.Side.Opposition &&
                city.supportedActorId != item.supportedActorId)
            {
                city.action = (int)Planner.ResponseAction.Watch;
                city.side = (int)Planner.Side.None;
            }
        if (!coup)
        {
            LoyalistCityFact seed = item.cities.Find(city => city.cityId == item.seedCityId);
            if (seed?.officeDisposition != null && seed.leaderId > 0) item.leaderId = seed.leaderId;
        }
        item.planned = true;
        LineageLedger.MarkMilitarySuccessionDirty();
    }

    private static void SettleClashes(MilitarySuccessionCase item, Kingdom court)
    {
        LoyalistCityFact seed = null;
        foreach (LoyalistCityFact fact in item.cities)
        {
            if (fact.officeDisposition == (int)DualOfficerDisposition.Clash && !fact.clashSettled &&
                (item.coupId >= 0 || item.seedCityId == fact.cityId || item.warId >= 0))
            {
                fact.clashSettled = true;
                LineageLedger.MarkMilitarySuccessionDirty();
                City city = World.world.cities.get(fact.cityId);
                LocalOfficeSnapshot offices = LocalOfficeCandidateService.Capture(city);
                Actor winner = World.world.units.get(fact.clashWinnerId);
                Actor loser = World.world.units.get(fact.clashLoserId);
                if (item.supportedActorId >= 0 && offices.Kingdom == court && !offices.IsCapital &&
                    fact.governorId == ActorId(offices.Governor) &&
                    fact.militaryOfficerId == ActorId(offices.MilitaryOfficer) &&
                    winner != loser && IsLocalOfficeholder(offices, winner) && IsLocalOfficeholder(offices, loser))
                {
                    fact.clashExecuted = SuccessionEffects.ExecuteLocalClashLoser(loser);
                    fact.suppressedRevolt = fact.clashExecuted && fact.side == (int)Planner.Side.Court;
                }
                if (!fact.clashExecuted)
                    fact.action = (int)Planner.ResponseAction.Watch;
                LineageLedger.MarkMilitarySuccessionDirty();
            }
            if (item.coupId >= 0 && item.seedCityId < 0 &&
                fact.side == (int)Planner.Side.Opposition && fact.action == (int)Planner.ResponseAction.TakeArms &&
                fact.canFound && (seed == null || fact.troops > seed.troops ||
                    fact.troops == seed.troops && fact.cityId < seed.cityId))
                seed = fact;
        }
        if (seed == null) return;
        item.seedCityId = seed.cityId;
        item.leaderId = seed.leaderId;
        LineageLedger.MarkMilitarySuccessionDirty();
    }

    private static Kingdom GetOrFoundSide(MilitarySuccessionCase item, Kingdom court)
    {
        if (item.rebelKingdomId >= 0) return World.world.kingdoms.get(item.rebelKingdomId);
        City city = World.world.cities.get(item.seedCityId);
        Actor leader = World.world.units.get(item.leaderId);
        if (city?.data == null || city.isRekt() || leader == null) return null;
        Kingdom current = city.kingdom;
        city.data.get(DataS.military_revolt_case, out long foundingCase, -1L);
        if (current != court)
        {
            if (foundingCase != item.id || current?.king != leader) return null;
        }
        else
        {
            if (!IsLocalOfficeholder(LocalOfficeCandidateService.Capture(city), leader) ||
                !PatriarchalSystem.CanFoundKingdom(leader) ||
                city.countWarriors() <= 0 || (foundingCase >= 0 && foundingCase != item.id)) return null;
            city.data.set(DataS.military_revolt_case, item.id);
            current = SuccessionEffects.FoundMilitarySide(city, leader, item.kingdomId);
            if (current == null || city.kingdom != current) return null;
            leader.joinCity(city);
        }
        item.rebelKingdomId = current.getID();
        LineageLedger.MarkMilitarySuccessionDirty();
        return current;
    }

    private static War FindOrStartWar(MilitarySuccessionCase item, Kingdom court, Kingdom side)
    {
        War war = World.world.wars.getWar(court, side, true);
        if (war == null)
        {
            war = SuccessionEffects.StartMilitaryWar(court, side);
            if (war != null && LineageLedger.IsLocalRevoltCase(item.id) && court.getAlliance() is Alliance alliance)
                foreach (Kingdom ally in alliance.kingdoms_hashset)
                    if (ally != court && ally != side && ally.isOpinionTowardsKingdomGood(court))
                        war.joinAttackers(ally);
        }
        if (war == null || war.getAsset() != WarTypeLibrary.rebellion ||
            !war.isMainAttacker(court) || !war.isMainDefender(side)) return null;
        item.warId = war.getID();
        LineageLedger.MarkMilitarySuccessionDirty();
        return war;
    }

    private static void Mobilize(MilitarySuccessionCase item, Kingdom court, Kingdom side, bool coup)
    {
        foreach (LoyalistCityFact fact in item.cities)
        {
            if (fact.mobilized || fact.action != (int)Planner.ResponseAction.TakeArms) continue;
            City city = World.world.cities.get(fact.cityId);
            if (city == null || city.isRekt()) continue;
            Planner.Side alignment = (Planner.Side)fact.side;
            if ((coup || fact.officeDisposition != null) && alignment == Planner.Side.Opposition &&
                city.kingdom == court && IsLocalOfficeholder(LocalOfficeCandidateService.Capture(city),
                    World.world.units.get(fact.leaderId)) && city != court.capital && city.countWarriors() > 0)
                city.joinAnotherKingdom(side, false, true);
            // Court cities are already real participants through the original kingdom.
            bool mobilized = alignment == Planner.Side.Opposition ? city.kingdom == side : city.kingdom == court;
            if (!mobilized) continue;
            fact.mobilized = true;
            LineageLedger.MarkMilitarySuccessionDirty();
        }
    }

    internal static void ObserveCapture(City city, Kingdom prior, Kingdom winner)
    {
        if (!Ready || city?.data == null || prior?.data == null || winner?.data == null || city.kingdom != winner) return;
        foreach (War war in winner.getWars(false))
        {
            MilitarySuccessionCase item = LineageLedger.FindMilitarySuccessionByWar(war.getID());
            if (item == null || war.hasEnded() || item.rebelKingdomId != winner.getID() ||
                item.kingdomId != prior.getID() || !item.originalCities.Contains(city.getID())) continue;
            if (!item.capturedCities.Contains(city.getID())) item.capturedCities.Add(city.getID());
            LineageLedger.MarkMilitarySuccessionDirty();
            // 此时归属已经变更，但原版尚未清除可能失去最后一城的旧国。
            if (TrySettleVictory(item, prior, winner, war)) break;
        }
    }

    private static bool TrySettleVictory(MilitarySuccessionCase item, Kingdom court, Kingdom side, War war)
    {
        if (!CanTransfer(item, side) || !war.isMainAttacker(court) || !war.isMainDefender(side) ||
            (war.data.list_attackers.Count != 1 && !LineageLedger.IsLocalRevoltCase(item.id)) ||
            !LineageLedger.TryGetReigningRecord(court, out ReignRecord term) || term.reignId != item.targetReignId)
            return false;
        World.world.wars.endWar(war, WarWinner.Defenders);
        if (item.result == "VictoryPendingTransfer") Transfer(item, court);
        return war.hasEnded();
    }

    // Opposing troops must actually occupy the original court and a majority of its pre-event territory.
    private static bool CanTransfer(MilitarySuccessionCase item, Kingdom side)
    {
        if (LineageLedger.IsLocalRevoltCase(item.id))
            return LineageLedger.ControlsLocalMajority(item, cityId => World.world.cities.get(cityId)?.kingdom == side);
        if (!item.capturedCities.Contains(item.capitalId) ||
            World.world.cities.get(item.capitalId)?.kingdom != side) return false;
        int controlled = 0;
        foreach (long id in item.capturedCities)
            if (World.world.cities.get(id)?.kingdom == side) controlled++;
        return controlled >= 2 && controlled > item.originalCities.Count / 2;
    }

    internal static void ObserveClosure(War war)
    {
        if (!Ready || war?.data == null || !war.hasEnded()) return;
        MilitarySuccessionCase item = LineageLedger.FindMilitarySuccessionByWar(war.getID());
        if (item == null || item.closureObserved) return;
        item.closureObserved = true;
        item.settledYear = Date.getCurrentYear();
        Kingdom side = World.world.kingdoms.get(item.rebelKingdomId);
        item.courtOccupied = side != null && CanTransfer(item, side);
        WarWinner winner = war.data.winner;
        bool realVictory = winner == WarWinner.Defenders && war.data.main_defender == item.rebelKingdomId;
        Finish(item, winner == WarWinner.Peace || winner == WarWinner.Merged ? "Peace"
            : realVictory && item.localRestoration == true ? "RestorationWarWon"
            : realVictory ? item.courtOccupied ? "VictoryPendingTransfer" : "VictoryWithoutControl"
            : winner == WarWinner.Attackers ? "Defeat" : "NoTransfer");
    }

    private static void Transfer(MilitarySuccessionCase item, Kingdom court)
    {
        Actor claimant = World.world.units.get(item.supportedActorId);
        Kingdom side = World.world.kingdoms.get(item.rebelKingdomId);
        if (!LineageLedger.TryGetLastRecord(court, out ReignRecord latest) ||
            (latest.reignId != item.targetReignId && latest.militarySuccessionId != item.id) ||
            claimant?.data == null || !claimant.isAlive() || (claimant.kingdom != court && claimant.kingdom != side) ||
            (court.king != null && court.king != claimant && ActorId(court.king) != item.courtActorId))
        {
            Finish(item, "VictoryWithoutAccession");
            return;
        }
        City capital = World.world.cities.get(item.capitalId);
        if (capital == null || capital.isRekt() || (capital.kingdom != court && capital.kingdom != side))
        {
            Finish(item, "VictoryWithoutAccession");
            return;
        }
        if (latest.reignId == item.targetReignId && latest.reignEndYear >= 0 &&
            latest.endSource != LineageLedger.MilitaryEndSource(item))
        {
            Finish(item, "VictoryWithoutAccession");
            return;
        }
        if (!item.transferStarted)
        {
            if (!PoliticalEligibility.CanHoldOffice(claimant) || side == null || !CanTransfer(item, side) || latest.reignEndYear >= 0 ||
                (!item.withinDynasty && (!LineageLedger.TryGetCountry(item.kingdomId, out CountryRecord country) ||
                !LineageLedger.IsCoupRealmNameAvailable(country, court.name, item.newName))))
            {
                Finish(item, "VictoryWithoutAccession");
                return;
            }
            item.transferStarted = true;
            LineageLedger.MarkMilitarySuccessionDirty();
        }
        if (!SuccessionEffects.ReleaseMilitarySideRuler(side, claimant)) return;
        if (capital.kingdom == side) capital.joinAnotherKingdom(court, false, false);
        if (capital.kingdom != court) return;
        court.setCapital(capital);
        // 接统发生于原国家；已占的原有城池随胜方移交，留在第三方手中的城不动。
        foreach (long cityId in item.originalCities)
        {
            City city = World.world.cities.get(cityId);
            if (side != null && city != null && city.kingdom == side)
                city.joinAnotherKingdom(court, false, false);
        }
        if (claimant.city != capital) claimant.joinCity(capital);
        else if (claimant.kingdom != court) claimant.joinKingdom(court);
        SuccessionEffects.TransferMilitaryThrone(court, claimant, item);
    }

    private static void Finish(MilitarySuccessionCase item, string result)
    {
        item.result = result;
        LineageLedger.MarkMilitarySuccessionDirty();
    }
}
