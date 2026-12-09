using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

internal static class WarLoyaltySystem
{
    private const int CombatEvidenceVersion = 1;

    internal static bool CanObserve => LineageLedger.WorldReady && !LineageLedger.ReadOnly;
    internal static Func<WarLoyaltyWar, WarLoyaltyVictory, int?> ScoreVictory { get; set; }
    internal static Func<int, int, int> VictoryDecay { get; set; }

    internal static WarLoyaltyWar BeforeWar(Kingdom attacker, Kingdom defender, WarTypeAsset type)
    {
        if (!CanObserve || type == null || type.rebellion || !IsCountry(attacker)) return null;
        var facts = new WarLoyaltyWar
        {
            combatEvidenceVersion = CombatEvidenceVersion,
            openingAttacker = attacker.getID(),
            openingDefender = IsCountry(defender) ? defender.getID() : (long?)null
        };
        (long zones, long population) = WorldTotals();
        if (type.total_war)
            foreach (Kingdom kingdom in World.world.kingdoms)
                if (IsCountry(kingdom) && kingdom != attacker)
                    facts.sides.Add(SnapshotSide(kingdom, false, true, zones, population));
        if (zones > 0 && zones <= int.MaxValue) facts.worldZones = (int)zones;
        if (population > 0 && population <= int.MaxValue) facts.worldPopulation = (int)population;
        facts.sides.Add(SnapshotSide(attacker, true, true, zones, population));
        if (!type.total_war && IsCountry(defender)) facts.sides.Add(SnapshotSide(defender, false, true, zones, population));
        return facts;
    }

    internal static void StartWar(War war, WarLoyaltyWar facts)
    {
        if (facts == null || !External(war)) return;
        facts.warId = war.data.id;
        LineageLedger.RememberWarLoyaltyFacts(facts);
        foreach (Kingdom kingdom in war.getAttackers()) Join(war, kingdom);
        foreach (Kingdom kingdom in war.getDefenders()) Join(war, kingdom);
    }

    internal static void Join(War war, Kingdom kingdom)
    {
        if (!CanObserve || !External(war) || !IsCountry(kingdom)) return;
        WarLoyaltyWar facts = LineageLedger.ReadWarLoyaltyFacts(war.data.id);
        // newWar 的主参战方稍后由 pre/post 把同一份战前快照绑到 ID。
        if (facts == null)
        {
            // 主参战方稍后统一绑定战前快照；旧档后加入则仍可采到加入时刻。
            if (war.data.main_attacker == kingdom.getID() || war.data.main_defender == kingdom.getID()) return;
            facts = EnsureFacts(war);
        }
        long id = kingdom.getID();
        WarLoyaltySide side = facts.sides.Find(item => item.kingdomId == id);
        if (side == null)
        {
            (long zones, long population) = facts.combatEvidenceVersion == CombatEvidenceVersion
                ? WorldTotals() : (0L, 0L);
            side = SnapshotSide(kingdom, IsAttacker(war, kingdom), true, zones, population);
            facts.sides.Add(side);
        }
        if (side.currentFrontYear < 0) side.currentFrontYear = Date.getCurrentYear();
        if (LineageLedger.ReadWarLoyaltyRound(id) == null)
        {
            bool complete = true;
            foreach (War current in kingdom.getWars(false))
                if (External(current) && current != war) { complete = false; break; }
            LineageLedger.RememberWarLoyaltyRound(new WarLoyaltyRound
            {
                kingdomId = id, year = side.year, initialSoldiers = UnionSoldiers(side.availableByArmy),
                complete = complete,
                peacePopulation = kingdom.getPopulationPeople(),
                peaceBasisYear = Date.getCurrentYear(),
                peaceLossOffset = 0,
                peaceObservedSegment = !complete
            });
            LineageLedger.RequestChronicleFlush();
        }
        else
        {
            EnsurePeaceObservation(kingdom);
        }
        LineageLedger.RequestChronicleFlush();
    }

    internal static void Departure(War war, Kingdom kingdom)
    {
        WarLoyaltySide side = LineageLedger.ReadWarLoyaltyFacts(war.data.id)?.sides.Find(item => item.kingdomId == kingdom.getID());
        if (side != null) side.currentFrontYear = -1;
        ObserveBoundary(kingdom);
    }

    internal static void EnsurePeaceObservation(Kingdom kingdom)
    {
        if (!CanObserve || !IsCountry(kingdom)) return;
        int population = kingdom.getPopulationPeople();
        if (population <= 0) return;
        WarLoyaltyRound existing = LineageLedger.ReadWarLoyaltyRound(kingdom.getID());
        if (existing != null)
        {
            if (existing.peacePopulation.HasValue && existing.peacePopulation.Value > 0) return;
            existing.peacePopulation = population;
            existing.peaceBasisYear = Date.getCurrentYear();
            existing.peaceLossOffset = existing.losses?.Count ?? 0;
            existing.peaceObservedSegment = true;
            LineageLedger.RequestChronicleFlush();
            return;
        }
        LineageLedger.RememberWarLoyaltyRound(new WarLoyaltyRound
        {
            kingdomId = kingdom.getID(),
            year = Date.getCurrentYear(),
            complete = false,
            peacePopulation = population,
            peaceBasisYear = Date.getCurrentYear(),
            peaceLossOffset = 0,
            peaceObservedSegment = true,
            losses = new HashSet<long>()
        });
        LineageLedger.RequestChronicleFlush();
    }

    internal static void RecordVictory(Kingdom kingdom, War war)
    {
        if (!CanObserve || kingdom == null || !External(war) || HasVictory(war, kingdom)) return;
        WarLoyaltyWar facts = EnsureFacts(war);
        long id = kingdom.getID();
        WarLoyaltySide side = facts.sides.Find(item => item.kingdomId == id);
        var victory = new WarLoyaltyVictory
        {
            kingdomId = id,
            dynasty = LineageLedger.WarLoyaltyDynasty(id),
            year = Date.getCurrentYear(),
            netCities = side != null && side.year >= 0 && !side.cityAttributionUnknown
                ? SumCities(side.cities) : (int?)null,
            combatants = side != null && side.year >= 0 && !side.casualtyAttributionUnknown ? side.combatants.Count : (int?)null,
            losses = side != null && side.year >= 0 && !side.casualtyAttributionUnknown ? side.losses.Count : (int?)null
        };
        int? points = null;
        try { points = (ScoreVictory ?? ScoreFromEvidence)(facts, victory); }
        catch (Exception e) { ModClass.LogWarning("[CN_Lineage] 战果评分失败：" + e.Message); }
        if (points >= WarLoyaltyCore.MinimumVictory && points <= WarLoyaltyCore.MaximumVictory) victory.points = points;
        if (!LineageLedger.RecordWarLoyaltyVictory(facts, victory)) return;
        LineageLedger.RequestChronicleFlush();
        Refresh(kingdom);
    }

    private static int? ScoreFromEvidence(WarLoyaltyWar facts, WarLoyaltyVictory victory)
    {
        if (facts.combatEvidenceVersion != CombatEvidenceVersion || !victory.netCities.HasValue) return null;
        WarLoyaltySide winner = facts.sides.Find(side => side.kingdomId == victory.kingdomId);
        if (winner == null) return null;

        var friendly = new HashSet<long>();
        var enemy = new HashSet<long>();
        double ownShare = 0d, opposingShare = 0d, openingEnemyShare = 0d;
        long enemyCities = 0L;
        foreach (WarLoyaltySide side in facts.sides)
        {
            if (side.combatAttributionUnknown) return null;
            bool sameSide = side.attacker == winner.attacker;
            bool principal = side.kingdomId == facts.openingAttacker || side.kingdomId == facts.openingDefender;
            bool fought = side.observedCombatants?.Count > 0;
            if (!principal && side != winner && !fought) continue;
            if (!side.zones.HasValue || !side.population.HasValue ||
                !(side.observedWorldZones > 0) || !(side.observedWorldPopulation > 0) ||
                (principal && !side.openingCities.HasValue)) return null;
            double share = .5d * (side.zones.Value / (double)side.observedWorldZones.Value +
                side.population.Value / (double)side.observedWorldPopulation.Value);
            if (sameSide)
            {
                ownShare += share;
                if (fought) friendly.UnionWith(side.observedCombatants);
            }
            else
            {
                opposingShare += share;
                if (principal || !facts.openingDefender.HasValue)
                {
                    if (!side.openingCities.HasValue) return null;
                    enemyCities += side.openingCities.Value;
                    openingEnemyShare += share;
                }
                if (fought) enemy.UnionWith(side.observedCombatants);
            }
        }
        if (ownShare <= 0d || opposingShare <= 0d || enemyCities <= 0 ||
            friendly.Count == 0 || enemy.Count == 0 || friendly.Overlaps(enemy)) return null;

        var score = WarLoyaltyCore.ScoreVictory(victory.netCities.Value, enemyCities, !winner.attacker,
            openingEnemyShare, opposingShare, ownShare, enemy.Count, friendly.Count);
        victory.scoreVersion = CombatEvidenceVersion;
        victory.enemyOpeningCities = enemyCities;
        victory.friendlyWorldShare = ownShare;
        victory.enemyWorldShare = openingEnemyShare;
        victory.enemyDeployedWorldShare = opposingShare;
        victory.friendlyDeployed = friendly.Count;
        victory.enemyDeployed = enemy.Count;
        victory.cityPoints = score.Cities;
        victory.enemyWeightPoints = score.EnemyWeight;
        victory.difficultyPoints = score.Difficulty;
        return score.Points;
    }

    internal static void RecordCombatDamage(Actor attacker, Actor victim)
    {
        if (!CanObserve || attacker?.data == null || victim?.data == null ||
            !attacker.isAlive() || !victim.isAlive() || attacker.isRekt() || victim.isRekt()) return;
        Kingdom attackKingdom = attacker.kingdom, defendKingdom = victim.kingdom;
        if (attackKingdom == defendKingdom || !IsCountry(attackKingdom) || !IsCountry(defendKingdom)) return;
        bool attackRegular = IsRegularCombatant(attacker);
        bool defendRegular = IsRegularCombatant(victim);
        if (!attackRegular && !defendRegular) return;
        List<War> candidates = SharedFronts(attackKingdom, defendKingdom, out bool internalWar, out War uniqueWar);
        if (uniqueWar != null)
        {
            if (attackRegular) ArmyHistoryService.ObserveEngagement(attacker.army, uniqueWar, defendKingdom);
            if (defendRegular) ArmyHistoryService.ObserveEngagement(victim.army, uniqueWar, attackKingdom);
        }
        if (candidates.Count == 0) return;
        bool ambiguous = internalWar || candidates.Count != 1;
        foreach (War war in candidates)
        {
            WarLoyaltyWar facts = LineageLedger.ReadWarLoyaltyFacts(war.data.id);
            if (facts?.combatEvidenceVersion != CombatEvidenceVersion) continue;
            bool changed = false;
            if (attackRegular) changed |= NoteCombat(war, attackKingdom, attacker.getID(), ambiguous);
            if (defendRegular) changed |= NoteCombat(war, defendKingdom, victim.getID(), ambiguous);
            if (changed) LineageLedger.RequestChronicleFlush();
        }
    }

    private static bool IsRegularCombatant(Actor actor)
    {
        Army army = actor.army;
        City city = army?.getCity();
        return actor.isWarrior() && city != null && IsRegularArmy(army, city, actor.kingdom);
    }

    private static bool NoteCombat(War war, Kingdom kingdom, long actorId, bool ambiguous)
    {
        WarLoyaltySide side = EnsureSide(war, kingdom);
        if (ambiguous || actorId < 0)
        {
            if (side.combatAttributionUnknown) return false;
            side.combatAttributionUnknown = true;
            return true;
        }
        if (side.observedCombatants == null) side.observedCombatants = new HashSet<long>();
        return side.observedCombatants.Add(actorId);
    }

    internal static void ObserveBoundary(Kingdom kingdom)
    {
        if (!CanObserve || !IsCountry(kingdom)) return;
        foreach (War war in kingdom.getWars(false))
            if (External(war) && !HasVictory(war, kingdom)) { Refresh(kingdom); return; }
        LineageLedger.EndWarLoyaltyRound(kingdom.getID());
        Refresh(kingdom);
    }

    internal static void ObserveYear()
    {
        if (!CanObserve || World.world?.kingdoms == null) return;
        foreach (WarLoyaltyRound round in LineageLedger.SnapshotWarLoyaltyRounds())
            if (!IsCountry(World.world.kingdoms.get(round.kingdomId))) LineageLedger.EndWarLoyaltyRound(round.kingdomId);
        foreach (Kingdom kingdom in World.world.kingdoms)
            if (IsCountry(kingdom)) ObserveBoundary(kingdom);
    }

    internal static void RecordCityTransfer(City city, Kingdom oldKingdom, Kingdom newKingdom, bool captured, bool rebellion)
    {
        if (!CanObserve || !captured || rebellion || city == null || !IsCountry(newKingdom) || oldKingdom == null) return;
        List<War> matches = SharedFronts(oldKingdom, newKingdom, out bool internalWar);
        if (matches.Count == 0) return;
        long cityId = city.getID();
        NoteRoundCity(oldKingdom, cityId, false, internalWar);
        NoteRoundCity(newKingdom, cityId, true, internalWar);
        foreach (War war in matches)
        {
            NoteWarCity(war, oldKingdom, cityId, false, internalWar || matches.Count > 1);
            NoteWarCity(war, newKingdom, cityId, true, internalWar || matches.Count > 1);
        }
        LineageLedger.RequestChronicleFlush();
        Refresh(oldKingdom);
        Refresh(newKingdom);
    }

    internal static void RecordKill(Actor killer, Actor victim, Kingdom loser)
    {
        if (!CanObserve || killer == null || victim == null || !IsCountry(killer.kingdom) || !IsCountry(loser)
            || killer.kingdom == loser || (!killer.hasArmy() && !victim.hasArmy() && !victim.isWarrior())) return;
        List<War> matches = SharedFronts(loser, killer.kingdom, out bool internalWar, out War uniqueWar);
        if (uniqueWar != null && victim.data != null && killer.army?.data != null &&
            killer.army.isAlive() && killer.army.getKingdom() == killer.kingdom &&
            (victim.isKing() || victim.is_army_captain))
            ArmyHistoryService.ObserveNotableKill(killer, victim, uniqueWar, loser);
        if (matches.Count == 0) return;
        bool soldier = victim.hasArmy() || victim.isWarrior();
        if (soldier)
        {
            EnsurePeaceObservation(loser);
            WarLoyaltyRound round = LineageLedger.ReadWarLoyaltyRound(loser.getID());
            if (round != null)
            {
                if (internalWar || victim.getID() < 0) round.lossesUnknown = true;
                else round.losses.Add(victim.getID());
                LineageLedger.RequestChronicleFlush();
            }
        }
        // 并发同敌时只认稳定人物的整轮损失，单战归因无法证明。
        if (!internalWar && matches.Count == 1 && World.world.wars.getWar(killer.kingdom, loser, false) == matches[0])
        {
            War war = matches[0];
            WarLoyaltySide killerSide = EnsureSide(war, killer.kingdom);
            if (killer.hasArmy() || killer.isWarrior()) killerSide.combatants.Add(killer.getID());
            if (soldier)
            {
                WarLoyaltySide victimSide = EnsureSide(war, loser);
                victimSide.combatants.Add(victim.getID());
                victimSide.losses.Add(victim.getID());
            }
        }
        else
            foreach (War war in matches)
            {
                EnsureSide(war, killer.kingdom).casualtyAttributionUnknown = true;
                EnsureSide(war, loser).casualtyAttributionUnknown = true;
            }
        // 不在每次战斗事件后强制逐城重算；城市忠诚的正常刷新会读到最新值。
    }

    internal static WarLoyaltyCore.Loyalty Read(Kingdom kingdom)
    {
        var victory = ReadVictory(kingdom);
        return new WarLoyaltyCore.Loyalty(victory.Points, victory.Known, ReadPressure(kingdom));
    }

    internal static (int Points, bool Known) ReadVictory(Kingdom kingdom)
    {
        if (!CanObserve || !IsCountry(kingdom)) return (0, false);
        long id = kingdom.getID();
        return LineageLedger.ReadWarLoyaltyVictory(id, LineageLedger.WarLoyaltyDynasty(id),
            Date.getCurrentYear(), VictoryDecay);
    }

    internal static int? ReadPressure(Kingdom kingdom)
    {
        if (!CanObserve || !IsCountry(kingdom)) return null;
        int year = Date.getCurrentYear();
        List<War> fronts = null;
        bool active = false, longFront = false, ageUnknown = false;
        foreach (War war in kingdom.getWars(false))
        {
            if (!External(war) || HasVictory(war, kingdom)) continue;
            active = true;
            WarLoyaltySide side = LineageLedger.ReadWarLoyaltyFacts(war.data.id)?.sides.Find(item => item.kingdomId == kingdom.getID());
            if (side == null || side.currentFrontYear < 0) ageUnknown = true;
            else if ((long)year - side.currentFrontYear >= 8) longFront = true;
            if (fronts == null) fronts = new List<War>();
            fronts.Add(war);
        }
        if (!active || (!longFront && !ageUnknown)) return 0;
        WarLoyaltyRound round = LineageLedger.ReadWarLoyaltyRound(kingdom.getID());
        if (round == null || !round.complete) return null;
        int? netCities = round.citiesUnknown ? (int?)null : SumCities(round.cities);
        int? initial = round.initialSoldiers?.Count;
        int? losses = round.lossesUnknown && initial > (long)round.losses.Count * 4L ? (int?)null : round.losses.Count;
        int? basic = WarLoyaltyCore.Pressure(longFront ? true : (bool?)null, initial, losses, netCities, null, null);
        if (basic.HasValue) return basic;
        var friendly = new HashSet<Kingdom> { kingdom };
        var enemies = new HashSet<Kingdom>();
        foreach (War war in fronts)
        {
            bool attacks = IsAttacker(war, kingdom);
            friendly.UnionWith(attacks ? war.getAttackers() : war.getDefenders());
            enemies.UnionWith(attacks ? war.getDefenders() : war.getAttackers());
        }
        if (enemies.Count == 0 || friendly.Overlaps(enemies)) return null;
        return WarLoyaltyCore.Pressure(longFront ? true : (bool?)null, initial, losses, netCities,
            CountAvailable(friendly), CountAvailable(enemies));
    }

    private static int? CountAvailable(HashSet<Kingdom> countries)
    {
        var soldiers = new HashSet<long>();
        var armies = new HashSet<long>();
        foreach (Kingdom kingdom in countries)
        {
            if (!IsCountry(kingdom)) return null;
            foreach (City city in kingdom.getCities())
            {
                if (city.hasAttackZoneOrder() || city.isInDanger()) continue;
                Army army = city.getArmy();
                if (!IsRegularArmy(army, city, kingdom)) continue;
                if (army.getID() < 0) return null;
                if (!armies.Add(army.getID())) continue;
                var members = new HashSet<long>();
                if (!AddSoldiers(members, army, kingdom, out bool fighting)) return null;
                if (!fighting) soldiers.UnionWith(members);
            }
        }
        return soldiers.Count;
    }

    private static (long Zones, long Population) WorldTotals()
    {
        long zones = 0, population = 0;
        foreach (Kingdom country in World.world.kingdoms)
        {
            if (!IsCountry(country)) continue;
            zones += country.countZones();
            population += country.getPopulationPeople();
        }
        return (zones, population);
    }

    private static WarLoyaltySide SnapshotSide(Kingdom kingdom, bool attacker, bool known,
        long worldZones = 0, long worldPopulation = 0)
    {
        var side = new WarLoyaltySide { kingdomId = kingdom.getID(), attacker = attacker };
        if (!known) return side;
        side.year = Date.getCurrentYear();
        side.currentFrontYear = side.year;
        side.zones = kingdom.countZones();
        side.population = kingdom.getPopulationPeople();
        side.openingCities = kingdom.countCities();
        if (worldZones > 0) side.observedWorldZones = worldZones;
        if (worldPopulation > 0) side.observedWorldPopulation = worldPopulation;
        side.soldiersByArmy = new Dictionary<long, List<long>>();
        side.availableByArmy = new Dictionary<long, List<long>>();
        foreach (City city in kingdom.getCities())
        {
            Army army = city.getArmy();
            if (!IsRegularArmy(army, city, kingdom)) continue;
            var members = new HashSet<long>();
            if (army.getID() < 0 || !AddSoldiers(members, army, kingdom, out bool fighting))
            {
                side.soldiersByArmy = null;
                side.availableByArmy = null;
                break;
            }
            var snapshot = new List<long>(members);
            side.soldiersByArmy[army.getID()] = snapshot;
            if (!fighting && !city.hasAttackZoneOrder() && !city.isInDanger())
                side.availableByArmy[army.getID()] = snapshot;
        }
        return side;
    }

    private static bool IsRegularArmy(Army army, City city, Kingdom kingdom) =>
        army != null && army.isAlive() && army.getCity() == city && city.getArmy() == army &&
        city.kingdom == kingdom && army.getKingdom() == kingdom;

    private static bool AddSoldiers(HashSet<long> soldiers, Army army, Kingdom kingdom, out bool fighting)
    {
        fighting = false;
        foreach (Actor actor in army.units)
        {
            if (actor == null || actor.data == null || !actor.isAlive() || actor.isRekt() ||
                !actor.isWarrior() || actor.army != army || actor.kingdom != kingdom) continue;
            fighting |= actor.isFighting();
            long id = actor.getID();
            if (id < 0) return false;
            soldiers.Add(id);
        }
        return true;
    }

    private static HashSet<long> UnionSoldiers(Dictionary<long, List<long>> armies)
    {
        if (armies == null) return null;
        var soldiers = new HashSet<long>();
        foreach (List<long> members in armies.Values) soldiers.UnionWith(members);
        return soldiers;
    }

    private static List<War> SharedFronts(Kingdom one, Kingdom other, out bool internalWar)
        => SharedFronts(one, other, out internalWar, out _);

    private static List<War> SharedFronts(Kingdom one, Kingdom other, out bool internalWar, out War uniqueWar)
    {
        internalWar = false;
        uniqueWar = null;
        int activeOppositions = 0;
        var matches = new List<War>();
        foreach (War war in one.getWars(false))
        {
            if (war.hasEnded() || !HasMember(war, one) || !HasMember(war, other) ||
                IsAttacker(war, one) == IsAttacker(war, other))
                continue;
            if (HasVictory(war, one) || HasVictory(war, other)) continue;
            uniqueWar = ++activeOppositions == 1 ? war : null;
            if (!External(war)) internalWar = true;
            else matches.Add(war);
        }
        return matches;
    }

    private static bool HasMember(War war, Kingdom kingdom)
    {
        long id = kingdom.getID();
        return war.isTotalWar() || IsAttacker(war, kingdom) || war.data?.list_defenders?.Contains(id) == true;
    }

    private static bool IsAttacker(War war, Kingdom kingdom) =>
        war.data?.list_attackers?.Contains(kingdom.getID()) == true;

    private static bool HasVictory(War war, Kingdom kingdom) =>
        LineageLedger.ReadWarLoyaltyFacts(war.data.id)?.victories.Exists(v => v.kingdomId == kingdom.getID()) == true;

    private static WarLoyaltyWar EnsureFacts(War war) =>
        LineageLedger.ReadWarLoyaltyFacts(war.data.id) ??
        LineageLedger.RememberWarLoyaltyFacts(new WarLoyaltyWar { warId = war.data.id });

    private static WarLoyaltySide EnsureSide(War war, Kingdom kingdom)
    {
        WarLoyaltyWar facts = EnsureFacts(war);
        WarLoyaltySide side = facts.sides.Find(item => item.kingdomId == kingdom.getID());
        if (side != null) return side;
        side = SnapshotSide(kingdom, IsAttacker(war, kingdom), false);
        facts.sides.Add(side);
        return side;
    }

    private static void NoteWarCity(War war, Kingdom kingdom, long id, bool gained, bool ambiguous)
    {
        WarLoyaltySide side = EnsureSide(war, kingdom);
        if (ambiguous || id < 0) side.cityAttributionUnknown = true;
        else WarLoyaltyCore.NoteCity(side.cities, id, gained);
    }

    private static void NoteRoundCity(Kingdom kingdom, long city, bool gained, bool ambiguous)
    {
        WarLoyaltyRound round = LineageLedger.ReadWarLoyaltyRound(kingdom.getID());
        if (round == null) return;
        if (ambiguous || city < 0) round.citiesUnknown = true;
        else WarLoyaltyCore.NoteCity(round.cities, city, gained);
    }

    private static int SumCities(Dictionary<long, int> changes)
    {
        int sum = 0;
        foreach (int sign in changes.Values) sum += sign;
        return sum;
    }

    private static bool External(War war) => war?.data != null && war.data.id >= 0 && war.getAsset()?.rebellion == false;
    private static bool IsCountry(Kingdom kingdom) => kingdom?.data != null && kingdom.isAlive() && kingdom.asset != null && kingdom.isCiv();

    private static void Refresh(Kingdom kingdom)
    {
        if (!IsCountry(kingdom)) return;
        foreach (City city in kingdom.getCities())
            if (city.kingdom == kingdom) city.getLoyalty(true);
    }
}
