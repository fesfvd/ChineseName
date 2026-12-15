using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Chinese_Name.constants;
using Chinese_Name.utils;
using UnityEngine;

namespace Chinese_Name.lineage;

internal static partial class ArmyCampaignService
{
    private static readonly ConcurrentDictionary<Army, ArmyData> Contacts = new();
    private static readonly Dictionary<Army, (ArmyData Data, Kingdom Owner, decimal Required)> Recoveries = new();
    private static readonly ConcurrentQueue<OrderEvent> Events = new();

    private sealed class OrderEvent
    {
        public long Army;
        public int Frame;
        public double Time;
        public string Reason;
        public int? From, To;
        public string Before, After;
    }

    private static void ClearCampaignState()
    {
        Contacts.Clear();
        Recoveries.Clear();
        Events.Clear();
        Fields = Array.Empty<Battle>();
    }

    internal static bool TryPower(Actor actor, out decimal power)
    {
        if (!SoldierStrength.TryRead(actor, out power)) return false;
        power = ArmyCampaignCore.CurrentPower(power, actor.getHealth(), (int)actor.stats["health"]);
        return true;
    }

    internal static void Contact(Army army, double now)
    {
        if (!Volatile.Read(ref _orders).TryGetValue(army, out Order order) || !order.IsCurrent(army) ||
            !Contacts.TryAdd(army, army.data)) return;
        Remember(army, order, order, "contact", now);
    }

    internal static bool Hold(Actor captain) => TryGet(captain, out Order order) &&
        (order.Waiting || order.Captain != captain || IsReviewPending(captain.army) ||
         !SameLand(captain.current_tile, order.Landing) || !_map.CanWalk(order.Landing.tile_id) ||
         order.Staging && Distance(captain.current_tile, order.Landing) <= 1);

    private static bool SameLand(WorldTile from, WorldTile to) => from?.region?.island != null &&
        from.region.island == to?.region?.island;

    private static (WarData War, Kingdom Owner, Kingdom Opponent, long Task, CityData Objective) AttackKey(Order order) =>
        (order.WarIdentity, order.Owner, order.Opponent, order.TaskId, order.Objective.City?.data);

    private static bool HasCurrentRendezvous(Order order, Dictionary<Army, Order> orders)
    {
        Army ally = order.Destination.Ally;
        if (ally == null) return true;
        return order.Destination.Valid(order.Owner) && orders.TryGetValue(ally, out Order lead) &&
            ArmyCampaignCore.CanRendezvous(AttackKey(order), AttackKey(lead), lead.Role,
                lead.Task == Mission.Attack && lead.Leg == AttackLeg.Rally && lead.IsCurrent(ally) &&
                ControllableUnit.getControllableUnit()?.army != ally,
                lead.Landing == order.Landing && lead.Destination.Ally == null);
    }

    private static void RemoveOrphanedRallies(Dictionary<Army, Order> orders)
    {
        foreach (var entry in orders.ToArray())
            if (!HasCurrentRendezvous(entry.Value, orders)) orders.Remove(entry.Key);
        var supported = orders.Values.Select(order => order.Destination.Ally).ToHashSet();
        foreach (var entry in orders.ToArray())
            if (entry.Value.Leg == AttackLeg.Rally && entry.Value.Role == ArmyCampaignRole.Vanguard &&
                !supported.Contains(entry.Key)) orders.Remove(entry.Key);
    }

    internal static bool IsReviewPending(Army army) => Contacts.TryGetValue(army, out ArmyData data) && data == army.data;

    private static void ReadPace(Force force, Order prior)
    {
        force.Tier = MilitaryCommandService.GetArmySovereignTier(force.Army);
        if (prior != null && prior.Pace > 0 && prior.Captain == force.Army.getCaptain() && prior.Tier == force.Tier &&
            prior.Participants.Count == force.Members.Count && !IsReviewPending(force.Army) &&
            force.Members.All(member => prior.Participants.TryGetValue(member, out ActorData identity) && identity == member.data))
        {
            force.Pace = prior.Pace;
            force.Speed = force.Pace * .4 * SimGlobals.m.unit_speed_multiplier;
        }
        else RefreshPace(force);
    }

    private static void RefreshPace(Force force)
    {
        var totals = new double[LineageRules.SOVEREIGN_MOVEMENT.Length];
        var sample = new BaseStatsContainer { id = "speed" };
        foreach (Actor member in force.Members) MilitaryCommandService.AddPeaceSpeedSamples(member, totals, sample);
        force.Pace = ArmyFormationCore.AverageSpeed(totals[force.Tier], force.Members.Count);
        force.Speed = force.Pace * .4 * SimGlobals.m.unit_speed_multiplier;
    }

    internal static bool TryMarchBudget(Actor actor, out float speed)
    {
        speed = 0;
        bool lead = actor.isTask(ArmyFormationService.LeaderTask);
        if (!lead && !actor.isTask(ArmyFormationService.FollowTask) || ArmyOrderAccess.Fighting(actor) || actor.isTask("fighting") ||
            !TryGet(actor, out Order order) || order.Waiting || IsReviewPending(actor.army) ||
            order.Captain != actor.army.getCaptain() || !order.Captain.isTask(ArmyFormationService.LeaderTask) ||
            !order.Captain.is_moving || ArmyOrderAccess.Fighting(order.Captain) || !order.Participants.TryGetValue(actor, out ActorData identity) ||
            identity != actor.data || order.Tier != MilitaryCommandService.GetArmySovereignTier(actor.army)) return false;

        // 原版已在移动速度中计入领队和跟随任务倍率。这里只替换人物及任务部分。
        float adjustment = 1f;
        if (!lead && order.Captain.tile_target is WorldTile heading)
        {
            var delta = actor.current_position - order.Captain.current_position;
            var forward = heading.posV3 - order.Captain.current_tile.posV3;
            float projection = delta.x * forward.x + delta.y * forward.y;
            if (delta.sqrMagnitude > 144f && projection < 0) adjustment = 1.3f;
            if (delta.sqrMagnitude > 144f && projection > 0) adjustment = .8f;
        }
        speed = order.Pace * adjustment;
        return speed > 0;
    }

    private static void Prepare(Force force, Dictionary<Army, Order> previous, Dictionary<Army, Order> next, double now)
    {
        Army army = force.Army;
        if (!force.Available || force.Members.Count == 0 || HasPoliticalWar(force.Owner)) return;
        if (Recoveries.TryGetValue(army, out var recovery))
        {
            if (recovery.Data != army.data || recovery.Owner != force.Owner ||
                force.Strength >= recovery.Required) Recoveries.Remove(army);
            else force.Recovering = true;
        }
        if (!previous.TryGetValue(army, out Order old) || !old.IsCurrent(army)) return;
        decimal commitment = Math.Min(old.DeparturePower, old.Required);
        if (old.Task == Mission.Attack && ArmyCampaignCore.RequiresRecovery(force.Strength, old.DeparturePower,
                commitment, IsReviewPending(army)))
        {
            Recoveries[army] = (army.data, force.Owner, commitment);
            force.Recovering = true;
            return;
        }
        if (!HasCurrentRendezvous(old, previous) || old.Leg == AttackLeg.Rally && now >= old.RallyUntil) return;
        CampaignRoad road = Road(force, old.Landing, now, out _);
        if (ArmyCampaignCore.ShouldWaitForRoute(road)) { force.Blocked = true; return; }
        if (road != CampaignRoad.Pending) return;
    }

    private static void AssignAdvance(Plan plan, List<Force> attackers, Dictionary<Army, Order> previous,
        Dictionary<Army, Order> next, double now)
    {
        var priorAttacks = new Dictionary<Force, Order>();
        foreach (Force force in attackers)
        {
            if (previous.TryGetValue(force.Army, out Order prior) && prior.Task == Mission.Attack &&
                prior.War == plan.War && prior.Opponent == plan.Opponent && prior.TaskId == plan.Id &&
                prior.Objective.City == plan.Site.City && prior.IsCurrent(force.Army) && !force.Blocked)
                priorAttacks.Add(force, prior);
        }
        Force continuing = attackers.FirstOrDefault(force => priorAttacks.TryGetValue(force, out Order prior) &&
            prior.Role == ArmyCampaignRole.Vanguard);
        var travel = plan.Routes.ToDictionary(route => route.ArmyId, route => route.TravelTime);
        long? leadId = ArmyCampaignCore.SelectVanguard(attackers.Select(force =>
            (force.Army.getID(), force.Strength, travel[force.Army.getID()])).ToArray(), continuing?.Army.getID());
        Force lead = attackers.FirstOrDefault(force => force.Army.getID() == leadId);
        plan.Mobilized = attackers.Sum(force => force.Strength);
        if (plan.Strength == 0) plan.Strength = (lead ?? attackers[0]).Strength;
        Order priorLead = null;
        if (lead != null)
        {
            priorAttacks.TryGetValue(lead, out priorLead);
            if (HandleRally(plan, attackers, lead, priorLead, previous, next, now)) return;
        }

        WorldTile assembly = priorLead?.Assembly;
        if (lead != null && (assembly == null || Road(lead, assembly, now, out _) == CampaignRoad.Blocked))
            assembly = priorLead?.Leg == AttackLeg.Advance ? lead.Position : AssemblyPoint(lead, plan, now);
        bool leadAdvanced = lead == null || priorLead?.Leg == AttackLeg.Advance &&
            ArmyCampaignCore.VanguardAdvanced(Distance(lead.Position, assembly),
                Distance(lead.Position, plan.Site.Landing), lead.Position.zone?.city == plan.Site.City);
        foreach (Force force in attackers)
        {
            priorAttacks.TryGetValue(force, out Order prior);
            var role = force == lead ? ArmyCampaignRole.Vanguard : ArmyCampaignRole.Main;
            bool needsAssembly = prior == null && plan.Unseen;
            bool assemble = ArmyCampaignCore.ShouldAssembleAttack(lead != null,
                prior?.Leg == AttackLeg.Assemble, needsAssembly);
            Site site = plan.Site;
            if (assemble && !ArmyCampaignCore.LeaveAssembly(role, AtAssembly(force, assembly), leadAdvanced) &&
                Road(force, assembly, now, out _) != CampaignRoad.Blocked)
                site = new Site(null, assembly);
            previous.TryGetValue(force.Army, out Order old);
            Order order = AttackOrder(force, plan, site, HomeOf(force, old), role,
                site.City == null ? AttackLeg.Assemble : AttackLeg.Advance);
            order.Assembly = assembly;
            next[force.Army] = order;
        }
    }

    private static decimal LocalEnemyPower(Force force, Plan plan) => plan.Enemies
        .Where(report => NearAssembly(report.Tile, force.Position)).Sum(report => report.Strength);

    private static bool HandleRally(Plan plan, List<Force> attackers, Force lead, Order prior,
        Dictionary<Army, Order> previous, Dictionary<Army, Order> next, double now)
    {
        decimal danger = LocalEnemyPower(lead, plan);
        bool continuing = prior?.Leg == AttackLeg.Rally && prior.Role == ArmyCampaignRole.Vanguard;
        if (!continuing)
        {
            if (danger <= 0) return false;
            decimal formedPower = PowerNear(lead, lead.Position);
            foreach (Force force in attackers)
                if (force != lead && AtAssembly(force, lead.Position)) formedPower += PowerNear(force, lead.Position);
            if (danger < formedPower) return false;
        }

        WorldTile point = continuing ? prior.Landing : FindRally(lead, plan, previous, now);
        if (point == null || !SafeRally(lead, plan, point)) return true;
        bool leadReady = AtAssembly(lead, point);
        if (continuing && leadReady)
        {
            var formed = attackers.Where(force => previous.TryGetValue(force.Army, out Order order) &&
                order.Leg == AttackLeg.Rally && order.FormationArrived.HasValue &&
                (force == lead || order.Destination.Ally == lead.Army && HasCurrentRendezvous(order, previous)) &&
                ArmyCampaignCore.ArrivedAtRally(order.Landing.tile_id, point.tile_id, AtAssembly(force, point), leadReady))
                .ToHashSet();
            if (formed.Contains(lead) && formed.Count > 1 && formed.Sum(force => PowerNear(force, point)) >= plan.Strength)
            {
                foreach (Force force in attackers)
                {
                    previous.TryGetValue(force.Army, out Order old);
                    bool advance = formed.Contains(force);
                    Order order = AttackOrder(force, plan, advance ? plan.Site : new Site(null, point), HomeOf(force, old),
                        force == lead ? ArmyCampaignRole.Vanguard : ArmyCampaignRole.Main,
                        advance ? AttackLeg.Advance : AttackLeg.Assemble);
                    order.Assembly = point;
                    next[force.Army] = order;
                }
                return true;
            }
        }
        if (continuing && now >= prior.RallyUntil) return true;

        double latest = 0;
        foreach (Force force in attackers)
        {
            CampaignRoad road = Road(force, point, now, out double travel);
            if (ArmyCampaignCore.ShouldWaitForRoute(road)) return true;
            latest = Math.Max(latest, travel);
        }

        double until = continuing ? prior.RallyUntil : now + latest + ArmyCampaignRecon.MemorySeconds;
        foreach (Force force in attackers)
        {
            previous.TryGetValue(force.Army, out Order old);
            bool leads = force == lead;
            var order = AttackOrder(force, plan, new Site(null, point, leads ? null : lead.Army), HomeOf(force, old),
                leads ? ArmyCampaignRole.Vanguard : ArmyCampaignRole.Main, AttackLeg.Rally);
            order.RallyUntil = until;
            next[force.Army] = order;
        }
        return true;
    }

    private static decimal PowerNear(Force force, WorldTile point)
    {
        decimal power = 0;
        for (int member = 0; member < force.Members.Count; member++)
            if (NearAssembly(force.Members[member].current_tile, point)) power += force.Soldiers[member].Strength;
        return power;
    }

    private static WorldTile FindRally(Force lead, Plan plan, Dictionary<Army, Order> previous, double now)
    {
        previous.TryGetValue(lead.Army, out Order prior);
        Site home = HomeOf(lead, prior);
        if (_routes.TryPath(lead.Position, home.Landing, now, out var path))
            return path.Select(_map.Tile).FirstOrDefault(tile => SafeRally(lead, plan, tile));
        return home.Landing != null && SafeRally(lead, plan, home.Landing) ? home.Landing : null;
    }

    private static bool SafeRally(Force lead, Plan plan, WorldTile point) => SameLand(lead.Position, point) &&
        _map.CanWalk(point.tile_id) && (point.zone?.city == null || point.zone.city.kingdom == lead.Owner) &&
        !plan.Enemies.Any(report => NearAssembly(report.Tile, point));

    private static Order AttackOrder(Force force, Plan plan, Site destination, Site home, ArmyCampaignRole role,
        AttackLeg leg) => new Order(force.Army, force.Owner, destination, Mission.Attack, plan.War, plan.Opponent, home: home)
        { TaskId = plan.Id, Objective = plan.Site, Required = plan.Strength, Mobilized = plan.Mobilized, Role = role, Leg = leg };

    private static WorldTile AssemblyPoint(Force force, Plan plan, double now)
    {
        WorldTile point = force.Position;
        if (point.zone?.city?.kingdom == force.Owner && _routes.TryPath(point, plan.Site.Landing, now, out var path))
            foreach (int id in path)
            {
                WorldTile tile = _map.Tile(id);
                if (tile.zone?.city?.kingdom != force.Owner) break;
                point = tile;
            }
        return point;
    }

    private static bool NearAssembly(WorldTile tile, WorldTile point) => SameLand(tile, point) && Distance(tile, point) <= 12;

    private static bool AtAssembly(Force force, WorldTile point) => SameLand(force.Position, point) &&
        Distance(force.Position, point) <= 2 && force.Members.Count > 0 &&
        !ArmyFormationService.Regrouping(force.Army) && ArmyFormationCore.Ready(
            force.Members.Count(member => NearAssembly(member.current_tile, point)), force.Members.Count);

    private static void FinishOrders(List<Force> forces, Dictionary<Army, Order> previous,
        Dictionary<Army, Order> next, double now)
    {
        foreach (Force force in forces)
        {
            Army army = force.Army;
            previous.TryGetValue(army, out Order old);
            if (old == null || old.ArmyData != army.data || old.Owner != force.Owner) old = null;
            if (!next.TryGetValue(army, out Order order))
            {
                if (old == null || old.Leg == AttackLeg.Rally || !force.Available || force.Members.Count == 0 || HasPoliticalWar(force.Owner) ||
                    !old.IsCurrent(army) || old.Task != Mission.Attack && !force.Recovering) continue;
                Site hold = new Site(null, force.Position);
                order = new Order(army, force.Owner, hold, Mission.Reserve, old.War, old.Opponent, home: old.Home)
                    { Waiting = true, Reason = force.Recovering ? "losses" : force.Blocked ? "blocked" : "regroup" };
                next.Add(army, order);
            }
            bool sameTask = old != null && old.TaskId == order.TaskId && old.Task == order.Task && old.War == order.War;
            order.Departed = sameTask ? old.Departed : force.Members.Count;
            order.DeparturePower = sameTask ? old.DeparturePower : force.Strength;
            order.Captain = army.getCaptain();
            order.Pace = force.Pace;
            order.Tier = force.Tier;
            order.Participants = force.Members.ToDictionary(actor => actor, actor => actor.data);
            if (old != null && (old.Waiting && !order.Waiting || old.Staging && !order.Staging || !sameTask))
            {
                RefreshPace(force);
                order.Pace = force.Pace;
            }
            CampaignRoad road = order.Waiting ? CampaignRoad.Pending :
                Road(force, order.Landing, now, out order.Arrival, out order.AssemblyTravel);
            if (!order.Waiting && ArmyCampaignCore.ShouldWaitForRoute(road))
            {
                order.Waiting = true;
                order.Reason = "blocked";
            }
            bool reviewed = IsReviewPending(army) && (order.Task != Mission.Attack ? !ArmyFormationService.Regrouping(army) :
                ArmyFormationService.ReviewReady(army)) &&
                !force.Members.Any(member => ArmyOrderAccess.Fighting(member) || member.isTask("fighting")) && !order.Waiting;
            if (reviewed) Contacts.TryRemove(army, out _);
            if (old != null && old.Landing == order.Landing && old.Leg == order.Leg &&
                old.Destination.Ally == order.Destination.Ally && sameTask)
            {
                order.CaptainArrived = old.CaptainArrived;
                order.FormationArrived = old.FormationArrived;
            }
            if (Distance(force.Position, order.Landing) <= 2)
            {
                order.CaptainArrived ??= now;
                if (AtAssembly(force, order.Landing)) order.FormationArrived ??= now;
            }
            order.Reason ??= force.Recovering ? "losses" : force.Blocked ? "blocked" : reviewed ? "reviewed" :
                IsReviewPending(army) ? "regroup" :
                order.Destination.Ally != null ? "rendezvous" : order.Staging ? "assemble" : old?.Waiting == true ? "route_ready" :
                SameOrder(old, order) ? old.Reason : order.Task.ToString();
        }
        foreach (var contact in Contacts)
            if (!next.ContainsKey(contact.Key) || contact.Value != contact.Key.data) Contacts.TryRemove(contact.Key, out _);
        foreach (Army army in Recoveries.Keys.Where(a => !a.isAlive() || a.isRekt() ||
                     a.data != Recoveries[a].Data || ArmyAffiliationService.ReadKingdom(a) != Recoveries[a].Owner).ToArray())
            Recoveries.Remove(army);
    }

    private static bool SameMovement(Order old, Order order) => old != null && order != null &&
        old.ArmyData == order.ArmyData && old.Task == order.Task && old.TaskId == order.TaskId &&
        old.Captain == order.Captain && old.War == order.War && old.Waiting == order.Waiting &&
        old.Target == order.Target && old.Landing == order.Landing && old.Leg == order.Leg &&
        old.Destination.Ally == order.Destination.Ally;

    private static bool SameOrder(Order old, Order order) => SameMovement(old, order) &&
        old.Required == order.Required && old.Role == order.Role;

    private static void RecordChange(Army army, Order old, Order order)
    {
        if (SameOrder(old, order) && old.Reason == order.Reason) return;
        Remember(army, old, order, order?.Reason ?? (old.IsCurrent(army) ? "released" : "invalid"), _world.getCurWorldTime());
    }

    private static void Remember(Army army, Order old, Order order, string reason, double now)
    {
        Events.Enqueue(new OrderEvent { Army = (order ?? old).ArmyData.id, Frame = Time.frameCount, Time = now,
            Reason = reason, From = old?.Landing?.tile_id, To = order?.Landing?.tile_id,
            Before = old?.Task.ToString(), After = order?.Task.ToString() });
        while (Events.Count > 256) Events.TryDequeue(out _);
    }
}
