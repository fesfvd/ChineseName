using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Chinese_Name.constants;
using Chinese_Name.debug;

namespace Chinese_Name.lineage;

/// <summary>军团国属、行政军籍及失城时的真实户籍迁移。</summary>
internal static class ArmyAffiliationService
{
    private static readonly ConditionalWeakTable<CityData, ThreatObservation> Threats = new();

    private sealed class ThreatObservation
    {
        internal Kingdom Owner;
        internal bool UnderAttack;
        internal readonly HashSet<ArmyData> ArrivalsDuringAttack = new();
    }

    internal static Kingdom ReadKingdom(Army army)
    {
        if (army?.data == null || army.isRekt()) return null;
        City direct = army.getCity();
        if (direct?.data != null && !direct.isRekt() && ValidKingdom(direct.kingdom))
            return direct.kingdom;
        if (TryReadDetachedKingdom(army, out Kingdom registered)) return registered;
        Kingdom native = army.getKingdom();
        return ValidKingdom(native) ? native : null;
    }

    internal static bool TryReadDetachedKingdom(Army army, out Kingdom kingdom)
    {
        kingdom = null;
        if (army?.data == null || army.getCity() != null) return false;
        army.data.get(DataS.army_affiliation_kingdom, out long id, -1L);
        if (id < 0) return false;
        kingdom = World.world?.kingdoms?.get(id);
        return ValidKingdom(kingdom);
    }

    internal static City ReadRegistryCity(Army army)
    {
        if (army?.data == null || army.isRekt()) return null;
        Kingdom kingdom = ReadKingdom(army);
        long id = StoredRegistryId(army);
        City direct = army.getCity();
        if (id < 0) return CanReceive(direct, kingdom) && direct.getArmy() == army ? direct : null;
        City registered = World.world?.cities?.get(id);
        if (CanReceive(registered, kingdom)) return registered;
        return CanReceive(direct, kingdom) && direct.getArmy() == army ? direct : null;
    }

    internal static bool IsHostedWarrior(Actor actor)
    {
        Army army = actor?.army;
        return army?.data != null && !army.isRekt() && actor.city != null &&
            army.getCity() != actor.city && actor.isWarrior() &&
            ReadKingdom(army) == actor.city.kingdom && actor.kingdom == actor.city.kingdom &&
            ReadRegistryCity(army) != null;
    }

    internal static bool IsLocalRosterOverLimit(City city, List<Actor> warriors, int current, int slots)
    {
        foreach (Actor warrior in warriors)
            if (warrior?.city == city && warrior.isAlive() && IsHostedWarrior(warrior) && --current <= slots)
                return false;
        return current > slots;
    }

    /// <summary>同国有效接收城内登记现役军人的户籍。调用者可先完成入伍，再使用此入口。</summary>
    internal static bool TryMoveServingMember(Actor actor, Army army, City receiver)
    {
        Kingdom kingdom = ReadKingdom(army);
        if (!Serving(actor, army, kingdom) || !CanReceive(receiver, kingdom)) return false;
        if (actor.city != receiver) actor.joinCity(receiver);
        return actor.city == receiver && actor.army == army;
    }

    internal static void PreserveForCityLoss(City lost)
    {
        Kingdom kingdom = lost?.kingdom;
        if (lost?.data == null || !ValidKingdom(kingdom) || World.world?.armies == null ||
            World.world.units == null) return;
        City receiver = FindReceiver(lost, kingdom);
        var national = new HashSet<Army>();
        foreach (Army army in World.world.armies)
            if (army?.data != null && army.isAlive() && ReadKingdom(army) == kingdom) national.Add(army);

        // 城与军团的名单均会延后重建。只使用人物当前户籍和实际编制。
        if (national.Count == 0) return;
        if (receiver == null)
            foreach (Army army in national)
            {
                ArmyHistoryService.ObserveAffiliation(army);
                ArmyHistoryService.ObserveEnded(army.getID(), Date.getCurrentYear(), ArmyDepartureKind.Disbanded);
            }
        foreach (Actor actor in World.world.units)
        {
            Army army = actor?.army;
            if (army == null || !national.Contains(army) || !Serving(actor, army, kingdom)) continue;
            if (receiver == null)
            {
                actor.stopBeingWarrior();
                continue;
            }
            if (actor.city != lost) continue;
            City registry = ReadRegistryCity(army);
            City destination = registry != null && registry != lost ? registry : receiver;
            if (!TryMoveServingMember(actor, army, destination))
                throw new InvalidOperationException("军人户籍迁移失败，人物 " + actor.getID());
        }

        foreach (Army army in national)
        {
            City direct = army.getCity();
            if (receiver == null)
            {
                if (direct == lost) Detach(lost, army);
                if (army.getCaptain() != null) army.setCaptain(null, false);
                continue;
            }

            City registry = ReadRegistryCity(army);
            bool changeRegistry = registry == lost || registry == null &&
                (direct == lost || StoredRegistryId(army) == lost.getID());
            if (changeRegistry)
            {
                Register(army, receiver, kingdom);
                KeepArrivalAtBesiegedCity(army, receiver);
            }
            if (direct == lost) Detach(lost, army);
            if (changeRegistry)
                ArmyHistoryService.ObserveAffiliation(army);
        }
    }

    internal static void ObserveThreat(City city, bool underAttack,
        Dictionary<Kingdom, int> attackers, Func<Kingdom, Dictionary<Kingdom, int>, bool> ordinaryAttack)
    {
        if (city?.data == null || !ValidKingdom(city.kingdom)) return;
        Kingdom kingdom = city.kingdom;
        ThreatObservation previous = Threats.GetValue(city.data, _ => new ThreatObservation());
        if (previous.Owner != kingdom)
        {
            // 首次观测或城市换国时只建立基线，读档不会把已经开始的围城再结算一次。
            previous.Owner = kingdom;
            previous.UnderAttack = underAttack;
            previous.ArrivalsDuringAttack.Clear();
            return;
        }
        if (previous.UnderAttack == underAttack) return;
        previous.UnderAttack = underAttack;
        if (!underAttack)
        {
            previous.ArrivalsDuringAttack.Clear();
            return;
        }
        if (World.world?.armies == null || !ordinaryAttack(kingdom, attackers)) return;

        City receiver = FindReceiver(city, kingdom);
        if (receiver == null) return;
        foreach (Army army in World.world.armies)
            if (army?.data != null && army.isAlive() && !previous.ArrivalsDuringAttack.Contains(army.data) &&
                ReadKingdom(army) == kingdom && ReadRegistryCity(army) == city)
            {
                Register(army, receiver, kingdom);
                KeepArrivalAtBesiegedCity(army, receiver);
                ArmyHistoryService.ObserveAffiliation(army);
            }
        previous.ArrivalsDuringAttack.Clear();
    }

    private static void KeepArrivalAtBesiegedCity(Army army, City receiver)
    {
        // 接收城仍可处理本地军团的首次换挂，刚迁入的军团留在该城。
        if (receiver.isGettingCaptured() && Threats.TryGetValue(receiver.data, out ThreatObservation state) &&
            state.Owner == receiver.kingdom && !state.UnderAttack)
            state.ArrivalsDuringAttack.Add(army.data);
    }

    internal static void FilterFormerResidents(City city, List<Actor> residents)
    {
        if (city?.data == null || residents == null) return;
        residents.RemoveAll(actor => actor == null || actor.city != city);
    }

    internal static void ReconcileAfterLoad(Army army, City provenResidence)
    {
        if (!TryReadDetachedKingdom(army, out Kingdom kingdom) ||
            ReadRegistryCity(army) != null || !CanReceive(provenResidence, kingdom)) return;
        Register(army, provenResidence, kingdom);
    }

    private static City FindReceiver(City source, Kingdom kingdom)
    {
        if (World.world?.cities == null) return null;
        City best = null;
        bool bestThreatened = false;
        foreach (City city in World.world.cities)
        {
            if (city == source || !CanReceive(city, kingdom)) continue;
            bool threatened = city.isGettingCaptured();
            if (best == null || bestThreatened && !threatened ||
                threatened == bestThreatened && city.getID() < best.getID())
            {
                best = city;
                bestThreatened = threatened;
            }
        }
        return best;
    }

    private static void Detach(City city, Army army)
    {
        if (city.getArmy() == army) city.setArmy(null);
        else army.clearCity();
    }

    private static void Register(Army army, City city, Kingdom kingdom)
    {
        army.data.set(DataS.army_affiliation_city, city.getID());
        army.data.set(DataS.army_affiliation_kingdom, kingdom.getID());
    }

    private static long StoredRegistryId(Army army)
    {
        army.data.get(DataS.army_affiliation_city, out long id, -1L);
        return id;
    }

    private static bool Serving(Actor actor, Army army, Kingdom kingdom) =>
        actor?.data != null && army?.data != null && kingdom != null && actor.army == army &&
        actor.kingdom == kingdom && actor.isAlive() && !actor.isRekt() && actor.isWarrior();

    private static bool ValidKingdom(Kingdom kingdom) =>
        kingdom?.data != null && !kingdom.isRekt() && kingdom.isCiv();

    private static bool CanReceive(City city, Kingdom kingdom) =>
        kingdom != null && city?.data != null && !city.isRekt() && city.kingdom == kingdom;
}
