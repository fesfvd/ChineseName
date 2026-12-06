using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;
using Planner = Chinese_Name.lineage.LoyalistResponsePlanner;

namespace Chinese_Name.lineage;

internal static class LocalMilitaryRevoltSystem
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
        MilitarySuccessionCase item = Freeze(kingdom, term, newKing, claimant, plot, true, heir);
        item.coupId = attempt.attemptId;
        item.withinDynasty = true;
        LineageLedger.AddMilitarySuccession(item);
    }

    // Original rebellion plots reach this point only after their ordinary eligibility and progression.
    internal static bool HandleLocalPlot(Actor leader, Plot plot)
    {
        if (!Ready || plot == null || plot.getAsset() != PlotsLibrary.rebellion ||
            leader?.city?.data == null || leader.kingdom == null) return false;
        Kingdom kingdom = leader.kingdom;
        City city = leader.city;
        if (!UsurpationSystem.IsLord(leader, kingdom) || city == kingdom.capital ||
            !PatriarchalSystem.CanFoundKingdom(leader)) return false;
        if (kingdom.king?.isAlive() != true ||
            !UsurpationCore.HasMotive(UsurpationSystem.Total(kingdom.king), UsurpationSystem.Total(leader),
                kingdom.king.warfare, leader.warfare)) return false;
        if (city.countWarriors() <= 0) return true;
        if (!LineageLedger.TryGetReigningRecord(kingdom, out ReignRecord term) ||
            !LineageLedger.TryGetCountry(kingdom.getID(), out CountryRecord country) ||
            country.Current() == null || country.Current().inferred || country.Current().founderId < 0)
            return false;
        foreach (MilitarySuccessionCase previous in LineageLedger.MilitarySuccessions(kingdom.getID()))
        {
            if (previous.plotId == plot.getID() || (previous.targetReignId == term.reignId &&
                previous.leaderId == leader.getID())) return true;
            if (previous.result.Length == 0 && previous.targetReignId == term.reignId) return false;
        }
        MilitarySuccessionCase item = Freeze(kingdom, term, kingdom.king, leader, plot, false, Preview(kingdom));
        item.seedCityId = city.getID();
        item.leaderId = leader.getID();
        item.withinDynasty = LineageLedger.IsRestorationRoyal(country.Current().founderId, leader.getID());
        item.houseSurname = KinUtils.GetSurname(leader);
        if (!item.withinDynasty)
            item.newName = LineageLedger.FreezeMilitaryDynastyName(kingdom);
        LineageLedger.AddMilitarySuccession(item);
        return true;
    }

    private static Actor Preview(Kingdom kingdom) =>
        PatriarchalSystem.TryPreviewKing(kingdom, kingdom.king, out Actor heir) ? heir : null;

    private static long ActorId(Actor actor) => actor?.data?.id ?? -1;

    private static MilitarySuccessionCase Freeze(Kingdom kingdom, ReignRecord term, Actor court,
        Actor opposition, Plot plot, bool coup, Actor heir)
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
            oppositionTitle = opposition != null && (opposition == heir || coup && ActorId(opposition) == term.toId)
        };
        bool alreadyContesting = false;
        foreach (War war in kingdom.getWars(false))
            if (war != null && !war.hasEnded() && war.getAsset() == WarTypeLibrary.rebellion)
            { alreadyContesting = true; break; }
        foreach (City city in kingdom.getCities())
        {
            if (city?.data == null || city.kingdom != kingdom) continue;
            long cityId = city.getID();
            item.originalCities.Add(cityId);
            Actor leader = city.leader;
            long leaderId = ActorId(leader);
            bool committed = leader != null && (leader == (coup ? court : opposition) ||
                plot?.units?.Contains(leader) == true);
            item.cities.Add(new LoyalistCityFact
            {
                cityId = cityId, leaderId = leaderId,
                alive = leader?.isAlive() == true && leader.kingdom == kingdom && PoliticalEligibility.CanHoldOffice(leader),
                troops = city.countWarriors(),
                canFound = city != kingdom.capital && leader != court &&
                    PatriarchalSystem.CanFoundKingdom(leader),
                commitment = (int)(!committed ? Planner.Side.None : coup ? Planner.Side.Court : Planner.Side.Opposition),
                participation = (int)(alreadyContesting ? Planner.Participation.Other : Planner.Participation.None),
                courtKin = CloseKin(item.courtActorId, leaderId),
                oppositionKin = CloseKin(item.supportedActorId, leaderId),
                courtAppointment = !coup && LineageLedger.FirstAppointmentUnder(item.kingdomId, cityId, leaderId, term, year),
                oppositionAppointment = coup && item.supportedActorId == term.toId &&
                    LineageLedger.FirstAppointmentUnder(item.kingdomId, cityId, leaderId, term, year)
            });
        }
        return item;
    }

    private static bool CloseKin(long ruler, long leader)
    {
        if (ruler < 0 || leader < 0 || ruler == leader) return false;
        KinshipResult relation = KinshipRules.Describe(LineageLedger.Graph, ruler, leader);
        return relation.known && relation.related && relation.fromDistance + relation.toDistance <= 3;
    }

    internal static void Pump()
    {
        if (!Ready) return;
        float now = UnityEngine.Time.realtimeSinceStartup;
        if (now < _nextRecovery) return;
        _nextRecovery = now + 1f;
        foreach (MilitarySuccessionCase item in LineageLedger.PendingMilitarySuccessions())
        {
            try { Advance(item); }
            catch (Exception error) { UnityEngine.Debug.LogWarning("[CN_Lineage] 地方争位恢复：" + error.Message); }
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
            if (attempt.state != CoupStates.Recorded || !attempt.won) return;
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
        if (item.seedCityId < 0) { Finish(item, "NoArmedResponse"); return; }
        if (!LineageLedger.TryGetReigningRecord(court, out ReignRecord reigning) ||
            reigning.reignId != item.targetReignId)
        {
            if (item.warId < 0) Finish(item, "CourtChanged");
            // An active war may still end, but it cannot displace a different reign.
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
        Mobilize(item, court, side, coup);
        TrySettleVictory(item, court, side, war);
    }

    private static void Plan(MilitarySuccessionCase item, bool coup)
    {
        var cities = new List<Planner.City>(item.cities.Count);
        var court = new Planner.Candidate(item.courtActorId, item.courtPrestige, item.courtTitle);
        var opposition = new Planner.Candidate(item.supportedActorId, item.oppositionPrestige, item.oppositionTitle);
        foreach (LoyalistCityFact city in item.cities)
            cities.Add(new Planner.City(city.cityId, city.leaderId, city.troops, (Planner.Side)city.commitment,
                (Planner.Participation)city.participation,
                new Planner.SupportEvidence(city.courtKin, city.courtAppointment),
                new Planner.SupportEvidence(city.oppositionKin, city.oppositionAppointment),
                city.alive, city.cityId != item.capitalId));
        var byCity = new Dictionary<long, LoyalistCityFact>();
        foreach (LoyalistCityFact city in item.cities) byCity[city.cityId] = city;
        LoyalistCityFact seed = null;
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
            if (coup && answer.SupportedSide == Planner.Side.Opposition && answer.Action == Planner.ResponseAction.TakeArms &&
                city.canFound && (seed == null || city.troops > seed.troops ||
                city.troops == seed.troops && city.cityId < seed.cityId)) seed = city;
        }
        if (seed != null) { item.seedCityId = seed.cityId; item.leaderId = seed.leaderId; }
        item.planned = true;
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
            if (city.leader != leader || !leader.isAlive() || !PatriarchalSystem.CanFoundKingdom(leader) ||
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
        if (war == null) war = SuccessionEffects.StartMilitaryWar(court, side);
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
            if (coup && alignment == Planner.Side.Opposition &&
                city.kingdom == court && city.leader?.data?.id == fact.leaderId &&
                city.leader.isAlive() && city != court.capital && city.countWarriors() > 0)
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
            war.data.list_attackers.Count != 1 ||
            !LineageLedger.TryGetReigningRecord(court, out ReignRecord term) || term.reignId != item.targetReignId)
            return false;
        World.world.wars.endWar(war, WarWinner.Defenders);
        if (item.result == "VictoryPendingTransfer") Transfer(item, court);
        return war.hasEnded();
    }

    // Opposing troops must actually occupy the original court and a majority of its pre-event territory.
    private static bool CanTransfer(MilitarySuccessionCase item, Kingdom side)
    {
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
