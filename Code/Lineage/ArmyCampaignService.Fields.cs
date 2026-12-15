using System;
using System.Collections.Generic;
using System.Linq;
using Chinese_Name.constants;
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name.lineage;

internal static partial class ArmyCampaignService
{
    private const int FieldRadius = 6;
    private static long _fieldVersion;
    internal static Battle[] Fields { get; private set; } = Array.Empty<Battle>();

    internal sealed class Battle
    {
        internal War War;
        internal WarData Identity;
        internal long Version;
        internal double At;
        internal BattleArmy[] Armies;
        internal WorldTile[] Contacts;
        internal WorldTile[] Tiles;
        internal WorldTile Center;
        internal bool Active => War.data == Identity && !War.hasEnded();
    }

    internal sealed class BattleArmy
    {
        internal Army Army;
        internal ArmyData Identity;
        internal Kingdom Owner;
        internal bool Attacker;
        internal Order Order;
        internal WorldTile Position;
        internal int Present;
        internal int Travelling;
        internal int Away;
        internal decimal PresentPower;
        internal double? ArrivedAt;
        internal double? ExpectedArrivalAt;
        internal string ChangeReason;
        internal bool Effective => Order != null && IsCurrent && Army.getCaptain() is Actor captain &&
            TryGet(captain, out Order current) && current == Order;
        internal bool IsCurrent => Army.data == Identity && Army.isAlive() && !Army.isRekt() &&
            ArmyAffiliationService.ReadKingdom(Army) == Owner;
    }

    internal enum BattleArrival { Arrived, Unknown, Expected, Overdue }

    internal static BattleArrival ReadBattleArrival(double? arrived, double? expected, double now) =>
        arrived.HasValue ? BattleArrival.Arrived : !expected.HasValue ? BattleArrival.Unknown :
        expected.Value <= now ? BattleArrival.Overdue : BattleArrival.Expected;

    private sealed class FieldForce
    {
        internal Force Force;
        internal Order Order;
        internal War War;
        internal int Group;
    }

    private static class FieldCombat
    {
        internal static readonly AccessTools.FieldRef<Actor, BaseSimObject> Target =
            AccessTools.FieldRefAccess<Actor, BaseSimObject>("attack_target");
        internal static readonly Func<Actor, BaseSimObject, bool> InRange =
            AccessTools.MethodDelegate<Func<Actor, BaseSimObject, bool>>(
                AccessTools.Method(typeof(Actor), "isInAttackRange", new[] { typeof(BaseSimObject) }));
    }

    private static void PublishFields(List<Force> forces, Dictionary<Army, Order> next, double now)
    {
        if (forces.Count == 0 || !LineageRules.ARMY_CAMPAIGN_ENABLED)
        {
            Fields = Array.Empty<Battle>();
            return;
        }

        var entries = new List<FieldForce>();
        var byArmy = new Dictionary<Army, FieldForce>();
        var tasks = new Dictionary<(War War, long Task, WorldTile Objective, WorldTile Rally), FieldForce>();
        foreach (Force force in forces.OrderBy(force => force.Army.getID()))
        {
            if (force.Position == null || force.Members.Count == 0) continue;
            next.TryGetValue(force.Army, out Order order);
            if (order != null && (order.Task == Mission.Return || !order.IsCurrent(force.Army) ||
                !HasCurrentRendezvous(order, next))) order = null;
            var entry = new FieldForce { Force = force, Order = order, War = order?.War, Group = entries.Count };
            entries.Add(entry);
            byArmy.Add(force.Army, entry);
            if (order == null || order.Task == Mission.Reserve) continue;
            var key = (order.War, order.TaskId, order.Objective.Landing,
                order.Leg == AttackLeg.Rally ? order.Landing : null);
            if (tasks.TryGetValue(key, out FieldForce other)) JoinFields(entries, entry, other);
            else tasks.Add(key, entry);
        }

        var contacts = new List<(FieldForce Entry, Actor First, Actor Second)>();
        foreach (FieldForce entry in entries)
        {
            foreach (Actor actor in entry.Force.Members)
            {
                if (!actor.isFighting() || FieldCombat.Target(actor)?.a is not Actor enemy || !enemy.isAlive() ||
                    enemy.isRekt() || enemy.army == null || enemy.current_tile == null ||
                    !byArmy.TryGetValue(enemy.army, out FieldForce other) ||
                    !IsServing(enemy, other.Force.Army, other.Force.Owner) ||
                    !_map.Supports(enemy) || !enemy.current_tile.isSameIsland(actor.current_tile) ||
                    !entry.Force.Owner.isEnemy(other.Force.Owner) || !FieldCombat.InRange(actor, enemy)) continue;
                War war = ContactWar(entry, other);
                if (war == null) continue;
                entry.War = other.War = war;
                JoinFields(entries, entry, other);
                contacts.Add((entry, actor, enemy));
            }
        }

        var points = contacts.ToLookup(contact => FieldRoot(entries, contact.Entry));
        var changes = new Dictionary<long, string>();
        foreach (OrderEvent change in Events) changes[change.Army] = change.Reason;
        var previous = Fields.SelectMany(battle => battle.Armies).ToDictionary(army => army.Identity);
        long version = ++_fieldVersion;
        Fields = entries.Where(entry => entry.War != null).GroupBy(entry => FieldRoot(entries, entry))
            .Where(group => points.Contains(group.Key) || group.Any(entry => entry.Order != null &&
                (entry.Order.Task != Mission.Reserve || entry.Order.Waiting)))
            .Select(group => BuildBattle(group.ToArray(), points[group.Key].SelectMany(contact =>
                new[] { contact.First, contact.Second }).ToHashSet(), changes, previous, version, now)).ToArray();
    }

    private static War ContactWar(FieldForce first, FieldForce second)
    {
        Kingdom one = first.Force.Owner, two = second.Force.Owner;
        War war = first.War ?? second.War;
        if (first.War != null && second.War != null && first.War != second.War) return null;
        if (war != null) return war.isInWarWith(one, two) ? war : null;
        return one.getWars(false).Where(w => !w.hasEnded() && IsOrdinaryForeignWar(w) &&
            !ImperialSystem.IsOrthodoxWar(w) && w.isInWarWith(one, two) &&
            !RestorationUnionSystem.HasWarPurpose(w, one, two) && !RestorationUnionSystem.HasWarPurpose(w, two, one))
            .OrderBy(w => w.getID()).FirstOrDefault();
    }

    private static int FieldRoot(List<FieldForce> entries, FieldForce entry)
    {
        while (entry.Group != entries[entry.Group].Group)
        {
            entry.Group = entries[entry.Group].Group;
            entry = entries[entry.Group];
        }
        return entry.Group;
    }

    private static void JoinFields(List<FieldForce> entries, FieldForce a, FieldForce b)
    {
        int first = FieldRoot(entries, a), second = FieldRoot(entries, b);
        entries[Math.Max(first, second)].Group = Math.Min(first, second);
    }

    private static Battle BuildBattle(FieldForce[] group, HashSet<Actor> engaged, Dictionary<long, string> changes,
        Dictionary<ArmyData, BattleArmy> previous, long version, double now)
    {
        WorldTile[] contacts = engaged.Select(actor => actor.current_tile).Distinct().OrderBy(tile => tile.tile_id).ToArray();
        var mapSeeds = new HashSet<WorldTile>(contacts);
        var areas = new HashSet<WorldTile>();
        foreach (FieldForce entry in group)
        {
            Order order = entry.Order;
            mapSeeds.Add(entry.Force.Position);
            if (order == null) continue;
            mapSeeds.Add(order.Objective.Landing);
            mapSeeds.Add(order.Landing);
            if (!order.Waiting && _routes.TryPath(entry.Force.Position, order.Landing, now, out List<int> path))
                foreach (int id in path)
                    if (_map.CanWalk(id)) areas.Add(_map.Tile(id));
        }

        areas.UnionWith(FieldArea(mapSeeds));
        HashSet<WorldTile> combatArea = FieldArea(contacts);
        var rallies = group.Where(entry => entry.Order?.Leg == AttackLeg.Rally && entry.Order.Role == ArmyCampaignRole.Vanguard)
            .ToDictionary(entry => entry.Force.Army, entry => (Point: entry.Order.Landing,
                Ready: AtAssembly(entry.Force, entry.Order.Landing)));
        War war = group[0].War;
        var armies = new BattleArmy[group.Length];
        for (int i = 0; i < group.Length; i++)
        {
            FieldForce entry = group[i];
            Force force = entry.Force;
            Order order = entry.Order;
            WorldTile front = order?.Objective.Landing;
            bool reachedOrder = order != null && AtAssembly(force, order.Landing);
            bool arrived = reachedOrder && order.Leg == AttackLeg.Advance && order.Landing == front;
            if (order?.Leg == AttackLeg.Rally)
            {
                if (rallies.TryGetValue(order.Destination.Ally ?? force.Army, out var rally))
                {
                    front = rally.Point;
                    arrived = ArmyCampaignCore.ArrivedAtRally(order.Landing.tile_id, front.tile_id, reachedOrder, rally.Ready);
                }
                else arrived = false;
            }
            if (contacts.Length != 0 && (order?.Leg != AttackLeg.Rally || order.Destination.Ally != null))
                arrived &= combatArea.Contains(front);
            var report = new BattleArmy { Army = force.Army, Identity = force.Army.data, Owner = force.Owner,
                Attacker = war.isAttacker(force.Owner), Order = order, Position = force.Position,
                ChangeReason = changes.TryGetValue(force.Army.getID(), out string reason) ? reason : order?.Reason };
            for (int member = 0; member < force.Members.Count; member++)
            {
                Actor actor = force.Members[member];
                bool marching = order != null && order.Participants.TryGetValue(actor, out ActorData data) && data == actor.data;
                bool atFront = marching && NearAssembly(actor.current_tile, front) &&
                    (contacts.Length == 0 || order.Leg == AttackLeg.Rally && order.Destination.Ally == null ||
                     combatArea.Contains(actor.current_tile));
                bool travelling = marching && (!reachedOrder || !NearAssembly(actor.current_tile, order.Landing));
                bool awaitingRendezvous = marching && order.Destination.Ally != null && !arrived;
                ArmyCampaignPresence presence = ArmyCampaignCore.ReadPresence(engaged.Contains(actor), arrived, atFront,
                    travelling, awaitingRendezvous);
                switch (presence)
                {
                    case ArmyCampaignPresence.Present:
                        report.Present++;
                        report.PresentPower += force.Soldiers[member].Strength;
                        break;
                    case ArmyCampaignPresence.Travelling: report.Travelling++; break;
                    default: report.Away++; break;
                }
            }
            if (arrived) report.ArrivedAt = order.FormationArrived ?? now;
            if (!arrived && report.Travelling > 0 && order.Arrival > 0 && !double.IsInfinity(order.Arrival))
            {
                // A new route sample must not keep postponing the announced deadline of this order.
                double? expected = previous.TryGetValue(report.Identity, out BattleArmy old) && SameOrder(old.Order, order)
                    ? old.ExpectedArrivalAt : null;
                report.ExpectedArrivalAt = expected ?? now + order.Arrival;
            }
            armies[i] = report;
        }
        WorldTile center = contacts.FirstOrDefault() ?? rallies.Values.FirstOrDefault().Point ??
            group[0].Order?.Objective.Landing ?? group[0].Force.Position;
        return new Battle { War = war, Identity = war.data, Version = version, At = now, Armies = armies, Contacts = contacts,
            Tiles = areas.OrderBy(tile => tile.y).ThenBy(tile => tile.x).ToArray(), Center = center };
    }

    private static HashSet<WorldTile> FieldArea(IEnumerable<WorldTile> seeds)
    {
        var area = new HashSet<WorldTile>();
        var frontier = new Queue<(WorldTile Tile, int Distance)>();
        foreach (WorldTile point in seeds)
            if (point != null && area.Add(point)) frontier.Enqueue((point, 0));
        while (frontier.Count != 0)
        {
            var (tile, distance) = frontier.Dequeue();
            if (distance >= FieldRadius) continue;
            foreach (WorldTile next in tile.neighbours)
                if (_map.CanWalk(next.tile_id) && area.Add(next)) frontier.Enqueue((next, distance + 1));
        }
        return area;
    }
}
