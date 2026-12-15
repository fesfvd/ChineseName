using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.diagnostics;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

/// <summary>主线程按实际兵力发布全国调度，原版人物行为只读已发布的任务。</summary>
internal static partial class ArmyCampaignService
{
    private const double ReviewInterval = 3;
    private static Dictionary<Army, Order> _orders = new();
    private static MapBox _world;
    private static ArmyRouteAdapter _map;
    private static ArmyCampaignRoutes _routes;
    private static ArmyCampaignRecon _recon;
    private static Dictionary<City, decimal> _garrisons = new();
    private static HashSet<City> _reliableThreats = new();
    private static readonly List<ArmyPassTopology> Topologies = new();
    private static int _topologyRevision;
    private static long _routeBatch;
    private static readonly Dictionary<(int From, int To, Kingdom Owner), City> FrontCities = new();
    private static double _nextReview;

    internal enum Mission { Attack, Defend, Relieve, Reserve, Return }
    internal enum AttackLeg { Advance, Assemble, Rally }

    internal sealed class Order
    {
        internal readonly ArmyData ArmyData;
        internal readonly Kingdom Owner;
        internal readonly Kingdom TargetOwner;
        internal readonly City Target;
        internal readonly CityData TargetData;
        internal readonly TileZone Zone;
        internal readonly WorldTile Landing;
        internal readonly Mission Task;
        internal readonly War War;
        internal readonly WarData WarIdentity;
        internal readonly long WarId;
        internal readonly Kingdom Opponent;
        internal readonly bool Understrength;
        internal long TaskId;
        internal readonly Site Home;
        internal readonly Site Destination;
        internal Site Objective;
        internal decimal Required;
        internal decimal Mobilized;
        internal WorldTile Assembly;
        internal decimal DeparturePower;
        internal bool Waiting;
        internal ArmyCampaignRole Role;
        internal AttackLeg Leg;
        internal double RallyUntil;
        internal bool Staging => Leg != AttackLeg.Advance;
        internal bool IsCityAttack => Task == Mission.Attack && !Staging && Target != null;
        internal string Reason;
        internal double Arrival;
        internal double AssemblyTravel;
        internal double? CaptainArrived;
        internal double? FormationArrived;
        internal float Pace;
        internal Dictionary<Actor, ActorData> Participants;
        internal int Tier;
        internal int Departed;
        internal Actor Captain;

        internal Order(Army army, Kingdom owner, Site site, Mission task, War war, Kingdom opponent,
            bool understrength = false, Site home = default)
        {
            ArmyData = army.data;
            Owner = owner;
            Destination = Objective = site;
            TargetOwner = site.City?.kingdom;
            Target = site.City;
            TargetData = site.City?.data;
            Zone = site.Zone;
            Landing = site.Landing;
            Task = task;
            War = war;
            WarIdentity = war?.data;
            WarId = war?.getID() ?? -1;
            Opponent = opponent;
            Understrength = understrength;
            TaskId = site.City?.getID() ?? -1L - (site.Landing?.tile_id ?? -1);
            Home = home;
        }

        internal bool IsCurrent(Army army) => army.data == ArmyData && army.isAlive() && !army.isRekt() &&
            !army.isLocked() && ArmyAffiliationService.ReadKingdom(army) == Owner &&
            Destination.Valid(Owner) && Objective.Valid(Owner) && Landing?.zone == Zone &&
            (Task == Mission.Return ? TargetOwner == Owner : War != null && War.data == WarIdentity &&
                !War.hasEnded() && War.getID() == WarId &&
                War.isInWarWith(Owner, Opponent) && Owner.isEnemy(Opponent));
    }

    internal readonly struct Site
    {
        internal readonly City City;
        internal readonly TileZone Zone;
        internal readonly WorldTile Landing;
        internal readonly Army Ally;
        private readonly ArmyData _allyData;
        private readonly CityData _cityData;
        private readonly Kingdom _owner;
        internal Site(City city, WorldTile landing, Army ally = null)
        {
            City = city; Zone = landing?.zone; Landing = landing;
            Ally = ally; _allyData = ally?.data; _cityData = city?.data; _owner = city?.kingdom;
        }

        internal bool Valid(Kingdom owner) => Landing != null && Landing.zone == Zone &&
            (City == null || IsLiveCity(City) && City.data == _cityData && City.kingdom == _owner && Zone.city == City) &&
            (Ally == null || Ally.data == _allyData && Ally.isAlive() && !Ally.isRekt() && !Ally.isLocked() &&
                IsServing(Ally.getCaptain(), Ally, owner) && !IsPlayerDirected(Ally.getCaptain()) &&
                Ally.getCaptain().current_tile != null);
    }

    private sealed class Force
    {
        internal Army Army;
        internal Kingdom Owner;
        internal WorldTile Position;
        internal bool Available;
        internal readonly List<ArmyCampaignSoldier> Soldiers = new();
        internal readonly List<Actor> Members = new();
        internal readonly Dictionary<City, decimal> Presence = new();
        internal City Station;
        internal decimal Strength;
        internal double Speed;
        internal float Pace;
        internal int Tier;
        internal bool Recovering;
        internal bool Blocked;
    }

    private sealed class Plan
    {
        internal long Id;
        internal Site Site;
        internal Kingdom Opponent;
        internal War War;
        internal ArmyCampaignPriority Priority;
        internal decimal Strength;
        internal decimal Mobilized;
        internal decimal TotalGarrison;
        internal double LatestArrival = double.PositiveInfinity;
        internal List<ArmyCampaignRoute> Routes;
        internal bool IsPass;
        internal bool Unseen;
        internal ArmyCampaignRecon.Report[] Enemies;
    }

    private sealed class Threat
    {
        internal Kingdom Opponent;
        internal readonly Dictionary<long, decimal> Soldiers = new();
        internal decimal Strength => Soldiers.Values.Sum();
        internal double Arrival = double.PositiveInfinity;
    }

    internal static bool HasReliableThreat(City city) => Volatile.Read(ref _reliableThreats).Contains(city);
    internal static decimal RequiredGarrison(City city) =>
        Volatile.Read(ref _garrisons).TryGetValue(city, out decimal strength) ? strength : 0m;

    internal static void ResetWorld()
    {
        ClearCampaignState();
        Volatile.Write(ref _orders, new Dictionary<Army, Order>());
        _world = null;
        _map = null;
        _routes = null;
        _recon = null;
        Topologies.Clear();
        _topologyRevision = 0;
        _routeBatch = 0;
        FrontCities.Clear();
        Volatile.Write(ref _garrisons, new Dictionary<City, decimal>());
        Volatile.Write(ref _reliableThreats, new HashSet<City>());
        _nextReview = 0;
    }

    internal static bool IsPlayerDirected(Actor actor) => ControllableUnit.isControllingUnit(actor) ||
        ArmyOrderAccess.HasStatus(actor, "possessed") || ArmyOrderAccess.HasStatus(actor, "strange_urge");

    internal static bool TryGet(Actor actor, out Order order)
    {
        order = null;
        Army army = actor.army;
        var orders = Volatile.Read(ref _orders);
        if (!LineageRules.ARMY_CAMPAIGN_ENABLED || LineageRules.ARMY_ORDERS_ENABLED || army == null ||
            !MilitaryAiCompat.CanControlMovement(out _) || !orders.TryGetValue(army, out Order found) ||
            !found.IsCurrent(army) || !HasCurrentRendezvous(found, orders) ||
            !IsServing(actor, army, found.Owner) || IsPlayerDirected(actor)) return false;
        Actor captain = army.getCaptain();
        if (!IsServing(captain, army, found.Owner) || IsPlayerDirected(captain) ||
            ControllableUnit.getControllableUnit()?.army == army || captain.current_tile == null || actor.current_tile == null) return false;
        order = found;
        return true;
    }

    internal static TileZone TargetZone(Actor captain) => TryGet(captain, out Order order) ?
        order.Zone : ArmyOrderAccess.TargetZone(captain.city);

    internal static object Read(Army army)
    {
        Actor captain = army.getCaptain();
        Volatile.Read(ref _orders).TryGetValue(army, out Order published);
        bool usable = captain != null && TryGet(captain, out _);
        string cause = usable ? "Available" : captain == null ? "NoCaptain" :
            army.isLocked() ? "ArmyLocked" : IsPlayerDirected(captain) ? "PlayerDirectedCaptain" :
            published == null ? "NoPublishedOrder" : "PublishedOrderUnavailable";
        return new { task = usable ? published.Task.ToString() : null,
            kingdomId = ArmyAffiliationService.ReadKingdom(army)?.getID(),
            targetCityId = published?.Target?.getID(), targetTileId = published?.Landing?.tile_id,
            warId = published?.WarId, warType = published?.War?.getAsset()?.id,
            memberCount = army.units.Count, availableCause = cause,
            understrength = published?.Understrength,
            objective = published?.Objective.City?.getID(), meet = published?.Destination.Ally?.getID(),
            required = published?.Required, mobilized = published?.Mobilized, assemblyTileId = published?.Assembly?.tile_id,
            departed = published?.Departed, waiting = published?.Waiting,
            staging = published?.Staging, role = published?.Role.ToString(), leg = published?.Leg.ToString(),
            reason = published?.Reason, pace = published?.Pace,
            marchCount = published?.Participants?.Count, eta = usable && !published.Waiting ? published.Arrival : (double?)null,
            assemblyTravel = published?.AssemblyTravel, captainArrived = published?.CaptainArrived,
            formationArrived = published?.FormationArrived,
            review = Contacts.ContainsKey(army), events = Events.Where(e => e.Army == army.getID()).ToArray(),
            reliableThreat = published?.Target != null && HasReliableThreat(published.Target),
            requiredGarrison = published?.Target == null ? 0m : RequiredGarrison(published.Target) };
    }

    internal static void Update(ArmyManager manager)
    {
        if (World.world == null || !LineageLedger.WorldReady) return;
        if (_world != World.world)
        {
            ResetWorld();
            _world = World.world;
            _map = new ArmyRouteAdapter(_world);
            _routes = new ArmyCampaignRoutes(_map);
            _recon = new ArmyCampaignRecon();
        }
        MilitaryAiCompat.Refresh();
        Dictionary<Army, Order> previous = Volatile.Read(ref _orders);
        if (!MilitaryAiCompat.CanControlMovement(out _) || LineageRules.ARMY_ORDERS_ENABLED)
        {
            if (previous.Count != 0) ResetWorld();
            return;
        }
        if (!LineageRules.ARMY_CAMPAIGN_ENABLED)
        {
            if (previous.Count != 0) Publish(previous, new Dictionary<Army, Order>());
            ResetWorld();
            return;
        }
        if (ArmyOrderAccess.IsPaused(_world)) return;
        _map.BeginBatch();
        try { UpdateCurrent(manager, previous); }
        finally { _map.EndBatch(); }
    }

    internal static bool TracksTerrain => _map != null && _world == World.world;

    internal static void TerrainChanged(WorldTile tile, bool topology)
    {
        if (!TracksTerrain || _map.Tile(tile.tile_id) != tile) return;
        _map.TerrainChanged(tile, topology);
        if (topology) _nextReview = 0;
    }

    private static void UpdateCurrent(ArmyManager manager, Dictionary<Army, Order> previous)
    {
        double now = _world.getCurWorldTime();
        _routes.BeginBatch(++_routeBatch);
        if (_topologyRevision != _map.TopologyRevision)
        {
            Topologies.Clear();
            _topologyRevision = _map.TopologyRevision;
        }
        // 全世界共用耗时上限；完成且没有新请求的地图计算不再占用帧预算。
        long deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 500;
        using (PerfProbe.Measure("ArmyCampaign.Routes")) _routes.Step(now, 8192, deadline);
        using (PerfProbe.Measure("ArmyCampaign.Passes"))
        {
            int budget = 2048;
            foreach (ArmyPassTopology topology in Topologies)
                while (!topology.IsComplete && budget > 0 && Stopwatch.GetTimestamp() < deadline)
                    budget -= topology.Step(Math.Min(128, budget));
        }
        if (now < _nextReview) return;
        _nextReview = now + ReviewInterval;
        FrontCities.Clear();
        using var review = PerfProbe.Measure("ArmyCampaign.Review");

        var forces = new List<Force>();
        var presence = new Dictionary<City, Dictionary<Kingdom, decimal>>();
        var soldiers = new List<Actor>();
        var listed = new HashSet<long>();
        foreach (Army army in manager)
        {
            Kingdom owner = ArmyAffiliationService.ReadKingdom(army);
            if (owner == null || !army.isAlive()) continue;
            Actor captain = army.getCaptain();
            var force = new Force
            {
                Army = army, Owner = owner, Position = captain?.current_tile,
                Available = !army.isLocked() && IsServing(captain, army, owner) && captain.hasCity() &&
                    _map.Supports(captain) && !IsPlayerDirected(captain) &&
                    (!HasOverseasOrder(captain) || previous.TryGetValue(army, out Order existing) && existing.IsCurrent(army))
            };
            foreach (Actor actor in ArmyHistoryService.ActiveMembers(army))
            {
                if (!IsServing(actor, army, owner) || !listed.Add(actor.getID())) continue;
                soldiers.Add(actor);
                if (!TryPower(actor, out decimal power)) continue;
                City city = actor.current_tile?.zone?.city;
                if (city != null) CountPresence(presence, city, owner, power);
                if (IsPlayerDirected(actor)) force.Available = false;
                if (force.Position == null || !_map.Supports(actor) || !actor.current_tile.isSameIsland(force.Position)) continue;
                force.Soldiers.Add(new ArmyCampaignSoldier(actor.getID(), power));
                force.Strength += power;
                force.Members.Add(actor);
                if (city != null)
                {
                    force.Presence.TryGetValue(city, out decimal local);
                    force.Presence[city] = local + power;
                }
            }
            if (force.Members.Count > 0)
            {
                previous.TryGetValue(army, out Order prior);
                ReadPace(force, prior);
                City local = force.Position?.zone?.city;
                if (local?.kingdom == owner && force.Members.All(actor => actor.current_tile.zone.city == local))
                    force.Station = local;
            }
            forces.Add(force);
        }

        _recon.Sample(soldiers, now);
        var next = new Dictionary<Army, Order>();
        foreach (Force force in forces) Prepare(force, previous, next, now);
        var garrisons = new Dictionary<City, decimal>();
        var reliable = new HashSet<City>();
        foreach (var group in forces.GroupBy(force => force.Owner))
            Assign(group.Key, group.Where(force => force.Available && force.Soldiers.Count > 0).ToList(),
                soldiers, presence, previous, next, garrisons, reliable, now);
        RemoveOrphanedRallies(next);
        ReturnToStations(forces, previous, next, now);
        FinishOrders(forces, previous, next, now);
        Volatile.Write(ref _garrisons, garrisons);
        Volatile.Write(ref _reliableThreats, reliable);
        Publish(previous, next);
        PublishFields(forces, next, now);
    }

    private static void Assign(Kingdom owner, List<Force> forces,
        List<Actor> soldiers,
        Dictionary<City, Dictionary<Kingdom, decimal>> presence, Dictionary<Army, Order> previous, Dictionary<Army, Order> next,
        Dictionary<City, decimal> garrisons, HashSet<City> reliable, double now)
    {
        var opponents = new Dictionary<Kingdom, War>();
        foreach (War war in owner.getWars(false))
        {
            if (war.hasEnded()) continue;
            // 原版一个军团没有分战事的控制入口，政治战争优先沿用自己的任务来源。
            if (!IsOrdinaryForeignWar(war) || ImperialSystem.IsOrthodoxWar(war)) continue;
            var enemies = war.getOppositeSideKingdom(owner);
            if (enemies == null) continue;
            foreach (Kingdom opponent in enemies)
            {
                if (RestorationUnionSystem.HasWarPurpose(war, owner, opponent)) continue;
                if (!owner.isEnemy(opponent)) continue;
                if (!opponents.TryGetValue(opponent, out War old) || war.getID() < old.getID()) opponents[opponent] = war;
            }
        }
        if (opponents.Count == 0) return;

        var friendly = owner.getCities().Where(IsLiveCity).ToArray();
        var threats = ReadThreats(owner, friendly, opponents, soldiers, now);
        var plans = new List<Plan>();
        foreach (City city in friendly)
        {
            decimal present = ReadPresence(presence, city, owner);
            decimal outside = Math.Max(0, present - forces.Sum(force => force.Presence.TryGetValue(city, out decimal local) ? local : 0));
            Threat threat = threats.TryGetValue(city, out Threat danger) ? danger : null;
            if (threat != null)
            {
                reliable.Add(city);
                decimal needed = Math.Max(0, threat.Strength - outside);
                garrisons[city] = threat.Strength;
                if (needed <= 0 || forces.Count == 0) continue;
                bool critical = friendly.Length == 1 || city == owner.capital;
                Plan defense = MakePlan(GetSite(city), threat.Opponent, opponents[threat.Opponent], needed,
                    critical ? ArmyCampaignPriority.CriticalThreat : ArmyCampaignPriority.ReliefOrDefense,
                    forces, now, threat.Arrival);
                defense.TotalGarrison = threat.Strength;
                plans.Add(defense);
            }
            else
            {
                if (forces.Count == 0) continue;
                // 通路本身只能证明防御方向，不提供假想敌军的兵力或到达时刻。
                var front = opponents.OrderBy(entry => entry.Key.getID()).FirstOrDefault(entry =>
                    entry.Key.getCities().Any(enemy => IsLiveCity(enemy) && IsFront(city, enemy, owner, now)));
                if (front.Key == null || friendly.Length == 1 && forces.Count == 1 && !_recon.Read(owner, now).Any()) continue;
                decimal watch = forces.Where(force => force.Station == city).Select(force => force.Strength)
                    .DefaultIfEmpty(forces.Min(force => force.Strength)).Min();
                decimal needed = Math.Max(0, watch - outside);
                garrisons[city] = watch;
                if (needed <= 0) continue;
                Plan defense = MakePlan(GetSite(city), front.Key, front.Value, needed,
                    ArmyCampaignPriority.PreventiveDefense, forces, now);
                defense.TotalGarrison = watch;
                plans.Add(defense);
            }
        }

        if (forces.Count == 0) return;

        MergeSharedPasses(owner, friendly, opponents.Keys, plans, forces, now);
        var defenses = plans.Select(CampaignTask).ToArray();
        var roster = forces.Select(force => new ArmyCampaignArmy(force.Army.getID(),
            previous.TryGetValue(force.Army, out Order old) && old.Task != Mission.Reserve && old.Task != Mission.Return && old.IsCurrent(force.Army)
                ? old.TaskId : (long?)null, force.Soldiers, !force.Recovering && !force.Blocked, ActualStation(force, plans),
            next.TryGetValue(force.Army, out Order pending) ? pending.TaskId : (long?)null)).ToArray();
        var attacks = new List<(Plan Plan, double Arrival, int ArmyCount)>();
        var waitingAttacks = next.Values.Where(order => order.Owner == owner && order.Task == Mission.Attack && order.Waiting)
            .Select(order => (order.War, order.Objective.City)).ToHashSet();
        var reports = _recon.Read(owner, now).ToLookup(report => report.Owner);
        foreach (var opponent in opponents)
        foreach (City city in opponent.Key.getCities())
        {
            if (!IsLiveCity(city) || waitingAttacks.Count != 0 && !waitingAttacks.Contains((opponent.Value, city))) continue;
            // 敌城守军只读有效目击，禁止用全图军团快照读失联敌军。
            Site objective = GetSite(city);
            if (objective.Landing == null) continue;
            var approaching = forces.Where(force => previous.TryGetValue(force.Army, out Order order) &&
                order.Task == Mission.Attack && order.Objective.City == city && order.War == opponent.Value &&
                order.IsCurrent(force.Army)).ToArray();
            bool visible = _recon.Sees(owner, objective.Landing);
            if (!ArmyCampaignCore.CanStartAttack(opponent.Value.isAttacker(owner), approaching.Length > 0,
                    threats.Count > 0, visible)) continue;
            var enemies = reports[opponent.Key].Where(report => report.Tile.zone.city == city ||
                approaching.Any(force => NearAssembly(report.Tile, force.Position))).ToArray();
            decimal defenders = enemies.Sum(report => report.Strength);
            decimal departure = approaching.Select(force => previous[force.Army].Required).DefaultIfEmpty().Max();
            decimal minimum = ArmyCampaignCore.AttackRequirement(defenders, departure);
            Plan plan = MakePlan(objective, opponent.Key, opponent.Value, minimum,
                ArmyCampaignPriority.MainAttack, forces, now, previous: previous);
            plan.Enemies = enemies;
            plan.Unseen = !visible;
            if (ArmyCampaignCore.TryAttackArrival(roster, defenses, CampaignTask(plan), out double arrival, out int armyCount))
                attacks.Add((plan, arrival, armyCount));
        }
        HashSet<City> continuing = forces.Select(force => previous.TryGetValue(force.Army, out Order order) &&
            order.Task == Mission.Attack && order.IsCurrent(force.Army) ? order.Objective.City : null).ToHashSet();
        Plan attack = attacks.OrderByDescending(entry => continuing.Contains(entry.Plan.Site.City))
            .ThenByDescending(entry => ThreatensImportantCity(entry.Plan.Site.City, owner, now))
            .ThenByDescending(entry => entry.ArmyCount > 1)
            .ThenBy(entry => entry.Arrival).ThenBy(entry => entry.Plan.Site.City.getID())
            .Select(entry => entry.Plan).FirstOrDefault();
        if (attack != null) plans.Add(attack);

        var sites = plans.ToDictionary(plan => plan.Id);
        var byId = forces.ToDictionary(force => force.Army.getID());
        var tasks = plans.Select(CampaignTask).ToArray();
        var assignments = ArmyCampaignCore.Assign(roster, tasks);
        var attackers = new List<Force>();
        foreach (ArmyCampaignAssignment assignment in assignments)
        {
            Force force = byId[assignment.ArmyId];
            if (assignment.KeepsPendingOrder) continue;
            next.Remove(force.Army);
            if (assignment.TaskId is long taskId)
            {
                Plan plan = sites[taskId];
                if (plan == attack)
                {
                    attackers.Add(force);
                    continue;
                }
                Mission mission = force.Station == plan.Site.City ? Mission.Defend : Mission.Relieve;
                previous.TryGetValue(force.Army, out Order prior);
                next[force.Army] = new Order(force.Army, owner, plan.Site, mission, plan.War, plan.Opponent,
                    assignment.IsLocalDefense, HomeOf(force, prior))
                    { TaskId = plan.Id, Objective = plan.Site, Required = plan.Strength };
            }
            else if (assignment.IsMobileReserve)
            {
                previous.TryGetValue(force.Army, out Order oldReserve);
                Site reserve = ReserveSite(force, friendly, oldReserve, now);
                if (reserve.City == null) continue;
                var backing = opponents.OrderBy(entry => entry.Value.getID()).ThenBy(entry => entry.Key.getID()).First();
                Site home = oldReserve?.Home.City?.kingdom == owner ? oldReserve.Home :
                    GetSite(force.Station ?? ArmyAffiliationService.ReadRegistryCity(force.Army));
                next.Add(force.Army, new Order(force.Army, owner, reserve, Mission.Reserve, backing.Value, backing.Key,
                    home: home));
            }
        }
        if (attackers.Count > 0) AssignAdvance(attack, attackers, previous, next, now);
    }

    private static Site HomeOf(Force force, Order prior) => prior?.Home.City?.kingdom == force.Owner ? prior.Home :
        GetSite(force.Station ?? ArmyAffiliationService.ReadRegistryCity(force.Army));

    private static ArmyCampaignTask CampaignTask(Plan plan) => new ArmyCampaignTask(plan.Id, plan.Priority,
        plan.Strength, plan.Routes, plan.LatestArrival,
        plan.Priority <= ArmyCampaignPriority.PreventiveDefense ? plan.Id : (long?)null, plan.Strength);

    private static Plan MakePlan(Site site, Kingdom opponent, War war, decimal strength,
        ArmyCampaignPriority priority, List<Force> forces, double now, double latestArrival = double.PositiveInfinity,
        Dictionary<Army, Order> previous = null)
    {
        var routes = new List<ArmyCampaignRoute>();
        foreach (Force force in forces)
        {
            if (site.Landing == null || priority == ArmyCampaignPriority.MainAttack && force.Recovering) continue;
            bool local = force.Station != null && force.Station == site.City && site.Landing == GetSite(site.City).Landing;
            double travel = 0;
            if (!local && !TryTravel(force, site.Landing, now, out travel))
            {
                bool continuing = previous != null && previous.TryGetValue(force.Army, out Order prior) &&
                    prior.Task == Mission.Attack && prior.War == war && prior.Objective.City == site.City &&
                    prior.IsCurrent(force.Army);
                CampaignRoad route = Road(force, site.Landing, now, out _);
                if (!ArmyCampaignCore.KeepAttackWhileRoutePending(continuing, route) &&
                    !ArmyCampaignCore.PlanAttackWhileRoutePending(priority, route)) continue;
                travel = (double)Distance(force.Position, site.Landing) / Math.Max(.01, force.Speed);
            }
            routes.Add(new ArmyCampaignRoute(force.Army.getID(), travel,
                priority <= ArmyCampaignPriority.ReliefOrDefense));
        }
        return new Plan
        {
            Id = site.City.getID(), Site = site, Opponent = opponent, War = war, Strength = strength, Priority = priority,
            LatestArrival = latestArrival, Routes = routes
        };
    }

    private static Site ReserveSite(Force force, IEnumerable<City> friendly, Order previous, double now)
    {
        if (previous?.Task == Mission.Reserve && previous.Target != null && previous.IsCurrent(force.Army) &&
            Road(force, previous.Landing, now, out _) != CampaignRoad.Blocked)
            return new Site(previous.Target, previous.Landing);
        City local = force.Position.zone.city;
        if (local?.kingdom == force.Owner && Reachable(force.Position, force.Position.zone))
            return new Site(local, force.Position);
        return friendly.Select(GetSite).Select(site => (Site: site,
                Time: TryTravel(force, site.Landing, now, out double time) ? time : double.PositiveInfinity))
            .Where(entry => !double.IsInfinity(entry.Time)).OrderBy(entry => entry.Time)
            .ThenBy(entry => entry.Site.City.getID()).Select(entry => entry.Site).FirstOrDefault();
    }

    private static Site GetSite(City city)
    {
        if (city == null) return default;
        WorldTile tile = city.getTile();
        if (tile?.zone?.city == city && _map.CanWalk(tile.tile_id)) return new Site(city, tile);
        foreach (TileZone zone in city.zones)
            if (zone.city == city)
                foreach (WorldTile candidate in zone.tiles)
                    if (_map.CanWalk(candidate.tile_id)) return new Site(city, candidate);
        return new Site(city, null);
    }

    private static bool IsLiveCity(City city) => city?.data != null && city.isAlive() && !city.isRekt();

    private static decimal ReadPresence(Dictionary<City, Dictionary<Kingdom, decimal>> presence, City city, Kingdom owner) =>
        presence.TryGetValue(city, out var counts) && counts.TryGetValue(owner, out decimal power) ? power : 0;

    private static Dictionary<City, Threat> ReadThreats(Kingdom owner, City[] friendly,
        Dictionary<Kingdom, War> opponents, List<Actor> soldiers, double now)
    {
        var threats = new Dictionary<City, Threat>();
        foreach (var report in _recon.Read(owner, now))
        {
            if (!opponents.ContainsKey(report.Owner)) continue;
            City contact = report.Tile.zone.city;
            City target = contact?.kingdom == owner ? contact : null;
            double arrival = 0;
            if (target == null && report.HasDirection)
            {
                double earliest = double.PositiveInfinity;
                foreach (City city in friendly)
                {
                    WorldTile landing = GetSite(city).Landing;
                    if (!_routes.TryDistance(report.Tile, landing, now, out int distance) ||
                        !_routes.TryDistance(report.PreviousTile, landing, now, out int previousDistance) ||
                        previousDistance <= distance ||
                        !_routes.TryTravelTime(report.Tile, landing, report.Speed, now, out double travel)) continue;
                    double eta = travel - (now - report.Seen);
                    if (eta < earliest || eta == earliest && city.getID() < target?.getID())
                    { target = city; earliest = eta; }
                }
                arrival = earliest;
            }
            if (target == null) continue;
            if (!threats.TryGetValue(target, out Threat threat))
                threats[target] = threat = new Threat { Opponent = report.Owner };
            threat.Soldiers[report.Soldier] = report.Strength;
            // 进入城域后仍有占领过程。此处取原版每0.1秒推进一次到100的最短剩余窗口，
            // 守军能坚持多久不凭空延长；后续按同图实机校准误差。
            double captureWindow = Math.Max(0, 100 - target.getCaptureTicks()) * .1;
            threat.Arrival = Math.Min(threat.Arrival, Math.Max(0, arrival) + captureWindow);
        }
        // 已经在己方城域的真实敌军同时构成可靠入境证据，未经过巡逻视野也由本城接敌登记。
        foreach (Actor actor in soldiers)
        {
            City city = actor.current_tile?.zone?.city;
            if (city?.kingdom != owner || !opponents.ContainsKey(actor.kingdom) ||
                !TryPower(actor, out decimal strength)) continue;
            if (!threats.TryGetValue(city, out Threat threat))
                threats[city] = threat = new Threat { Opponent = actor.kingdom };
            threat.Soldiers[actor.getID()] = strength;
            threat.Arrival = Math.Min(threat.Arrival, Math.Max(0, 100 - city.getCaptureTicks()) * .1);
        }
        return threats;
    }

    private static void ReturnToStations(List<Force> forces, Dictionary<Army, Order> previous,
        Dictionary<Army, Order> next, double now)
    {
        foreach (Force force in forces)
        {
            if (!force.Available || HasPoliticalWar(force.Owner) || !previous.TryGetValue(force.Army, out Order old) ||
                old.ArmyData != force.Army.data || old.Owner != force.Owner) continue;
            if (next.ContainsKey(force.Army)) continue;
            Site home = old.Home.City != null && old.Home.City.kingdom == force.Owner && old.Home.Valid(force.Owner) ? old.Home :
                GetSite(ArmyAffiliationService.ReadRegistryCity(force.Army));
            if (home.City?.kingdom == force.Owner && home.Valid(force.Owner) &&
                force.Members.All(actor => actor.current_tile.zone?.city == home.City)) continue;
            CampaignRoad road = Road(force, home.Landing, now, out _);
            if (home.City?.kingdom != force.Owner || !home.Valid(force.Owner) || road == CampaignRoad.Blocked)
            {
                Site fallback = ReserveSite(force, force.Owner.getCities().Where(IsLiveCity), null, now);
                if (fallback.City != null) { home = fallback; road = CampaignRoad.Open; }
            }
            if (home.City?.kingdom != force.Owner || !home.Valid(force.Owner) || road == CampaignRoad.Blocked) continue;
            next[force.Army] = new Order(force.Army, force.Owner, home, Mission.Return, null, null, home: home)
                { Reason = road == CampaignRoad.Pending ? "route_checking" :
                    force.Recovering ? "losses" : force.Blocked ? "blocked" : "Return" };
        }
    }

    private static bool IsFront(City friendly, City enemy, Kingdom owner, double now)
    {
        WorldTile from = enemy.getTile(), to = GetSite(friendly).Landing;
        if (from == null || to == null) return false;
        var key = (from.tile_id, to.tile_id, owner);
        if (FrontCities.TryGetValue(key, out City first)) return first == friendly;
        if (!_routes.TryPath(from, to, now, out var path)) return false;
        foreach (int tile in path)
        {
            City city = _map.Tile(tile).zone.city;
            if (city?.kingdom == owner)
            { FrontCities[key] = city; return city == friendly; }
        }
        FrontCities[key] = null;
        return false;
    }

    private static bool ThreatensImportantCity(City enemy, Kingdom owner, double now) =>
        owner.capital != null && IsFront(owner.capital, enemy, owner, now);

    private static bool IsOrdinaryForeignWar(War war) => war != null &&
        (war.getAsset() == WarTypeLibrary.normal || war.getAsset() == WarTypeLibrary.whisper_of_war);

    private static bool HasPoliticalWar(Kingdom owner)
    {
        foreach (War war in owner.getWars(false))
        {
            if (war.hasEnded()) continue;
            if (!IsOrdinaryForeignWar(war) || ImperialSystem.IsOrthodoxWar(war)) return true;
            var enemies = war.getOppositeSideKingdom(owner);
            if (enemies != null && enemies.Any(enemy => RestorationUnionSystem.HasWarPurpose(war, owner, enemy))) return true;
        }
        return false;
    }

    private static void MergeSharedPasses(Kingdom owner, City[] friendly, IEnumerable<Kingdom> opponents,
        List<Plan> plans, List<Force> forces, double now)
    {
        if (friendly.Length < 2) return;
        int[] sources = opponents.SelectMany(enemy => enemy.getCities()).Where(IsLiveCity)
            .Select(city => city.getTile()?.tile_id ?? -1).Where(id => id >= 0).OrderBy(id => id).ToArray();
        int[] cities = friendly.Select(city => GetSite(city).Landing?.tile_id ?? -1).Where(id => id >= 0).OrderBy(id => id).ToArray();
        var passes = new List<ArmyCampaignPass>();
        foreach (ArmyPassTopology topology in Topologies)
        {
            if (topology.IsComplete && topology.IsValid)
                passes.AddRange(topology.Classify(sources, cities, tile => _map.Tile(tile).zone.city?.kingdom == owner));
        }
        // 未完成分量先完成，随后才调查尚未覆盖的城址，避免同一陆地被多国重复铺图。
        if (!Topologies.Any(topology => !topology.IsComplete))
            foreach (int city in cities)
                if (_map.CanTraverse(city) && !Topologies.Any(topology => topology.Contains(city)))
                { Topologies.Add(new ArmyPassTopology(_map, city)); break; }
        // 只有全路覆盖、且至少两城仍处于预防守备阶段，才合并为一个实际关口任务。
        var candidates = passes.Select(candidate => (Pass: candidate,
                Plans: plans.Where(plan => plan.Priority == ArmyCampaignPriority.PreventiveDefense &&
                    candidate.ProtectedCityTiles.Contains(GetSite(plan.Site.City).Landing?.tile_id ?? -1)).ToArray()))
            .Where(candidate => candidate.Plans.Length >= 2 && _map.CanWalk(candidate.Pass.Tile))
            .OrderByDescending(candidate => candidate.Plans.Length).ThenBy(candidate => candidate.Pass.Tile).ToArray();
        if (candidates.Length == 0) return;
        foreach (var candidate in candidates)
        {
            Plan[] protectedPlans = candidate.Plans.Where(plans.Contains).ToArray();
            if (protectedPlans.Length < 2) continue;
            WorldTile landing = _map.Tile(candidate.Pass.Tile);
            City city = landing.zone.city;
            if (city?.kingdom != owner) continue;
            Plan first = protectedPlans.OrderBy(plan => plan.Id).First();
            Plan common = MakePlan(new Site(city, landing), first.Opponent, first.War,
                protectedPlans.Max(plan => plan.Strength), ArmyCampaignPriority.PreventiveDefense, forces, now);
            if (FullArrival(common, forces) == double.PositiveInfinity) continue;
            common.Id = -(long)candidate.Pass.Tile - 1;
            common.IsPass = true;
            foreach (Plan plan in protectedPlans) plans.Remove(plan);
            plans.Add(common);
        }
    }

    private static long? ActualStation(Force force, List<Plan> plans)
    {
        foreach (Plan pass in plans.Where(plan => plan.IsPass))
            if (force.Members.Count > 0 && force.Members.All(actor =>
                    Distance(actor.current_tile, pass.Site.Landing) <= 2 &&
                    actor.current_tile.region?.island == pass.Site.Landing.region?.island)) return pass.Id;
        return force.Station?.getID();
    }

    private static bool TryTravel(Force force, WorldTile destination, double now, out double seconds)
        => Road(force, destination, now, out seconds) == CampaignRoad.Open;

    private static CampaignRoad Road(Force force, WorldTile destination, double now, out double seconds)
        => Road(force, destination, now, out seconds, out _);

    private static CampaignRoad Road(Force force, WorldTile destination, double now, out double seconds, out double assemblyTravel)
    {
        assemblyTravel = 0;
        CampaignRoad result = _routes.Travel(force.Position, destination, force.Speed, now, out seconds);
        if (result == CampaignRoad.Blocked) return result;
        double captainTravel = seconds;
        foreach (Actor actor in force.Members)
        {
            CampaignRoad state = _routes.Travel(actor.current_tile, destination, force.Speed, now, out double memberTime);
            if (state == CampaignRoad.Blocked) return state;
            if (state == CampaignRoad.Pending) result = state;
            seconds = Math.Max(seconds, memberTime);
        }
        assemblyTravel = Math.Max(0, seconds - captainTravel);
        return result;
    }

    private static double FullArrival(Plan plan, List<Force> forces)
    {
        decimal arrived = 0;
        var strength = forces.ToDictionary(force => force.Army.getID(), force => force.Strength);
        foreach (var route in plan.Routes.OrderBy(route => route.TravelTime))
        {
            arrived += strength[route.ArmyId];
            if (arrived >= plan.Strength) return route.TravelTime;
        }
        return double.PositiveInfinity;
    }

    private static bool IsServing(Actor actor, Army army, Kingdom owner) => actor?.data != null && actor.isAlive() &&
        !actor.isRekt() && actor.army == army && actor.kingdom == owner && actor.isWarrior();

    private static bool HasOverseasOrder(Actor captain)
    {
        TileZone target = ArmyOrderAccess.TargetZone(captain.city);
        return target?.centerTile != null && !Reachable(captain.current_tile, target);
    }

    private static bool Reachable(WorldTile tile, TileZone zone) =>
        tile?.region?.island != null && zone?.centerTile?.region?.island == tile.region.island;

    private static int Distance(WorldTile from, WorldTile to) => from == null || to == null ? int.MaxValue :
        Math.Abs(from.x - to.x) + Math.Abs(from.y - to.y);

    private static void CountPresence(Dictionary<City, Dictionary<Kingdom, decimal>> presence, City city, Kingdom owner, decimal power)
    {
        if (!presence.TryGetValue(city, out var counts)) presence[city] = counts = new Dictionary<Kingdom, decimal>();
        counts.TryGetValue(owner, out decimal count);
        counts[owner] = count + power;
    }

    private static void Publish(Dictionary<Army, Order> previous, Dictionary<Army, Order> next)
    {
        Volatile.Write(ref _orders, next);
        foreach (Army army in previous.Keys.Concat(next.Keys).Distinct())
        {
            previous.TryGetValue(army, out Order old);
            next.TryGetValue(army, out Order order);
            RecordChange(army, old, order);
            if (army.data != (order ?? old).ArmyData || army.isRekt() || army.isLocked()) continue;
            if (SameMovement(old, order)) continue;
            foreach (Actor actor in ArmyHistoryService.ActiveMembers(army))
                if (!IsPlayerDirected(actor) && !ArmyOrderAccess.Fighting(actor) && !actor.isTask("fighting") &&
                    (actor.isTask(ArmyFormationService.LeaderTask) || actor.isTask(ArmyFormationService.FollowTask)))
                {
                    actor.stopMovement();
                    actor.cancelAllBeh();
                }
        }
    }
}
