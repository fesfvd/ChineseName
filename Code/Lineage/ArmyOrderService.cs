using System;
using System.Collections.Generic;
using System.Diagnostics;
using ai.behaviours;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

/// <summary>宪法 2.11.16。所有写入在单位 Post 批处理结束后的军团更新中串行执行。</summary>
internal static class ArmyOrderService
{
    internal const string TaskId = "cn_army_order_move";

    private sealed class Member
    {
        internal readonly Actor Actor;
        internal readonly ActorData Data;
        internal readonly long Id;
        internal Member(Actor actor)
        {
            Actor = actor;
            Data = ArmyOrderAccess.Data(actor);
            Id = Data.id;
        }
    }

    private sealed class Order
    {
        internal Army Army;
        internal ArmyData Data;
        internal Actor Captain;
        internal City Home;
        internal Kingdom Kingdom;
        internal City Target;
        internal TileZone Zone;
        internal War War;
        internal long Version;
        internal int Epoch;
        internal readonly List<Member> Members = new List<Member>();
        internal readonly HashSet<long> MemberIds = new HashSet<long>();
        internal ArmyRouteSearch Search;
        internal List<int> Route;
        internal HashSet<int> RouteTiles;
        internal int Segment;
        internal ArmyRouteField Rally;
        internal ArmyRouteField End;
        internal ArmyOrderPhase Phase = ArmyOrderPhase.Rally;
        internal ArmyOrderReason Reason;
        internal double LastProgress;
        internal long BestDistance = long.MaxValue;
        internal int BestRally;
        internal int BestEnd;
        internal int Unknown;
        internal int PendingMembers;
        internal int RallyCount;
        internal int EndCount;
        internal int CohesiveCount;
        internal float Spread;
        internal int BodyTile = -1;
        internal string Detail;
    }

    private sealed class Lease
    {
        internal Order Order;
        internal Member Member;
        internal int Epoch;
        internal long Version;
        internal readonly List<WorldTile> Path = new List<WorldTile>();
    }

    private static readonly Dictionary<Army, Order> Orders = new Dictionary<Army, Order>();
    private static readonly Dictionary<Actor, Lease> Leases = new Dictionary<Actor, Lease>();
    private static readonly Dictionary<Army, string> Exclusions = new Dictionary<Army, string>();
    private static readonly List<Army> Removed = new List<Army>();
    private static readonly List<Actor> Released = new List<Actor>();
    private static readonly List<int> PathBuffer = new List<int>();
    private static readonly List<Member> Located = new List<Member>();
    private static readonly List<Order> Active = new List<Order>();
    private static readonly HashSet<int> DirtyTiles = new HashSet<int>();
    private static ArmyRouteAdapter _map;
    private static MapBox _world;
    private static bool _ready;
    private static bool _issuing;
    private static int _epoch;
    private static long _version;
    private static float _elapsed;
    private static double _time;
    private static int _queries;
    private static double _queryMilliseconds;
    private static string _lastError;
    private static int _nextOrder;
    private static BehaviourTaskActor _task;

    private static ArmyOrderSettings Settings => new ArmyOrderSettings
    {
        StartRatio = (float)LineageRules.ARMY_ORDER_START_RATIO,
        StopCohesion = (float)LineageRules.ARMY_ORDER_STOP_COHESION,
        ResumeCohesion = (float)LineageRules.ARMY_ORDER_RESUME_COHESION,
        EndRatio = (float)LineageRules.ARMY_ORDER_END_RATIO,
        MaxRallySpread = (float)LineageRules.ARMY_ORDER_START_SPREAD,
        MaxMarchSpread = (float)LineageRules.ARMY_ORDER_STOP_SPREAD,
        NoProgressLimit = LineageRules.ARMY_ORDER_NO_PROGRESS
    };

    internal static void Bind()
    {
        if (AssetManager.tasks_actor == null) return;
        _task = AssetManager.tasks_actor.get(TaskId);
        if (_task != null) return;
        _task = new BehaviourTaskActor
        {
            id = TaskId,
            locale_key = "task_unit_move",
            cancellable_by_reproduction = false,
            cancellable_by_socialize = false
        };
        _task.addBeh(new ArmyOrderWait());
        AssetManager.tasks_actor.add(_task);
    }

    internal static void ResetWorld()
    {
        // 旧世界可以正在销毁；只作代次失效，不对旧对象补发或恢复任务。
        _epoch++;
        _ready = false;
        Orders.Clear();
        Leases.Clear();
        Exclusions.Clear();
        _world = null;
        _map = null;
        _elapsed = 0;
        _time = 0;
        _queries = 0;
        _queryMilliseconds = 0;
        _lastError = null;
        _nextOrder = 0;
        DirtyTiles.Clear();
        MilitaryAiCompat.Reset();
    }

    internal static void Ready()
    {
        _world = World.world;
        if (_world == null) return;
        _map = new ArmyRouteAdapter(_world);
        Bind();
        MilitaryAiCompat.Refresh(true);
        _ready = true;
    }

    internal static void TerrainChanged(int tile) { DirtyTiles.Add(tile); }

    internal static void Tick(float elapsed)
    {
        if (!_ready || !ReferenceEquals(_world, World.world) || _world == null ||
            !Config.game_loaded || SmoothLoader.isLoading() || ArmyOrderAccess.IsPaused(_world)) return;
        _time += elapsed;
        _elapsed += elapsed;
        if (_elapsed < LineageRules.ARMY_ORDER_TICK) return;
        _elapsed = 0;
        try
        {
            MilitaryAiCompat.Refresh();
            Exclusions.Clear();
            if (!LineageRules.ARMY_ORDERS_ENABLED || !MilitaryAiCompat.CanControlMovement(out _))
            {
                foreach (Order order in Orders.Values)
                {
                    Release(order);
                    if (order.Phase != ArmyOrderPhase.HandedOff) order.Phase = ArmyOrderPhase.Unmanaged;
                    order.Detail = "移动控制已让出";
                }
                return;
            }
            if (_task == null || _world.armies.isUnitsDirty()) return;
            int budget = LineageRules.ARMY_ORDER_SEARCH_BUDGET;
            Removed.Clear();
            Active.Clear();
            foreach (Army army in _world.armies)
            {
                if (army == null || army.data == null) continue;
                Orders.TryGetValue(army, out Order order);
                if (!TrySource(army, out City home, out City target, out TileZone zone,
                    out Actor captain, out War war, out string reason))
                {
                    Exclusions[army] = reason;
                    if (order != null)
                    {
                        Release(order);
                        if (order.Phase != ArmyOrderPhase.HandedOff) order.Phase = ArmyOrderPhase.Unmanaged;
                        order.Detail = reason;
                    }
                    continue;
                }
                Exclusions.Remove(army);
                bool sourceChanged = order == null || !ReferenceEquals(order.Data, army.data) ||
                    order.Home != home || order.Kingdom != ArmyOrderAccess.CityKingdom(home) || order.Target != target ||
                    order.Zone != zone || order.War != war;
                if (sourceChanged)
                {
                    if (order != null) Release(order);
                    order = Create(army, home, target, zone, captain, war);
                    Orders[army] = order;
                }
                else if (order.Phase != ArmyOrderPhase.HandedOff &&
                    (order.Captain != captain || order.Phase == ArmyOrderPhase.Unmanaged))
                {
                    Release(order);
                    order.Captain = captain;
                    // 更任只让实际新任都尉进入执行集合，其余新兵仍为待编。
                    if (order.MemberIds.Add(ArmyOrderAccess.Data(captain).id)) order.Members.Add(new Member(captain));
                    order.Version = ++_version;
                    StartRoute(order);
                }
                if (order.Phase == ArmyOrderPhase.HandedOff ||
                    order.Phase == ArmyOrderPhase.Cancelled) continue;
                Active.Add(order);
            }
            for (int i = 0; i < Active.Count; i++)
                Update(Active[(i + _nextOrder) % Active.Count], ref budget);
            _nextOrder = Active.Count == 0 ? 0 : (_nextOrder + 1) % Active.Count;
            foreach (var pair in Orders)
                if (pair.Key.data != pair.Value.Data || pair.Key.isRekt() || !pair.Key.isAlive())
                    Removed.Add(pair.Key);
            foreach (Army army in Removed)
            {
                Release(Orders[army]);
                Orders.Remove(army);
                Exclusions.Remove(army);
            }
            DirtyTiles.Clear();
        }
        catch (Exception error)
        {
            // 运行缺陷显式停写，保留诊断；避免逐帧重复破坏现有角色任务。
            _lastError = error.ToString();
            foreach (Order order in Orders.Values) Release(order);
            _ready = false;
            ModClass.LogWarning("[CN_ArmyOrders] 执行已停用：" + error);
        }
    }

    private static bool TrySource(Army army, out City home, out City target, out TileZone zone,
        out Actor captain, out War war, out string reason)
    {
        home = army.getCity();
        target = ArmyOrderAccess.TargetCity(home);
        zone = ArmyOrderAccess.TargetZone(home);
        captain = army.getCaptain();
        war = null;
        reason = "无有效普通外战陆军命令";
        if (army.isRekt() || !army.isAlive() || army.isLocked() || ArmyOrderAccess.CityKingdom(home) == null ||
            home.army != army || army.getKingdom() != ArmyOrderAccess.CityKingdom(home) || !home.isAlive() ||
            ArmyOrderAccess.CityKingdom(target) == null || !target.isAlive() || zone == null || zone.city != target ||
            !ArmyOrderAccess.CityKingdom(home).isEnemy(ArmyOrderAccess.CityKingdom(target)) || ArmyOrderAccess.Data(captain) == null || !captain.isAlive() ||
            captain.army != army || captain.kingdom != ArmyOrderAccess.CityKingdom(home) || !_map.Supports(captain)) return false;
        foreach (Actor actor in army.units)
        {
            if (actor == null || !actor.isAlive() || actor.army != army || actor.kingdom != ArmyOrderAccess.CityKingdom(home)) continue;
            if (ControllableUnit.isControllingUnit(actor) || ArmyOrderAccess.HasStatus(actor, "strange_urge"))
            {
                reason = "玩家正在控制军团成员";
                return false;
            }
            // 当前失联者留在已有命令分母。首次取得控制要求移动类型一致。
            if (!Orders.ContainsKey(army) && !_map.Supports(actor))
            {
                reason = "包含不支持的陆上移动成员";
                return false;
            }
        }
        foreach (War candidate in ArmyOrderAccess.CityKingdom(home).getWars(false))
        {
            if (candidate.hasEnded() || !candidate.isInWarWith(ArmyOrderAccess.CityKingdom(home), ArmyOrderAccess.CityKingdom(target))) continue;
            if (candidate.getAsset() != WarTypeLibrary.normal || ImperialSystem.IsOrthodoxWar(candidate) ||
                RestorationUnionSystem.HasWarPurpose(candidate, ArmyOrderAccess.CityKingdom(home), ArmyOrderAccess.CityKingdom(target)))
            {
                reason = "政治目的战争由原有控制器处理";
                return false;
            }
            if (war == null || candidate.getID() < war.getID()) war = candidate;
        }
        return war != null;
    }

    private static Order Create(Army army, City home, City target, TileZone zone, Actor captain, War war)
    {
        var order = new Order
        {
            Army = army, Data = army.data, Home = home, Kingdom = ArmyOrderAccess.CityKingdom(home),
            Target = target, Zone = zone, Captain = captain, War = war,
            Epoch = _epoch, Version = ++_version, LastProgress = _time
        };
        foreach (Actor actor in army.units)
            if (ArmyOrderAccess.Data(actor) != null && actor.isAlive() && actor.army == army &&
                actor.kingdom == ArmyOrderAccess.CityKingdom(home)) order.Members.Add(new Member(actor));
        if (!order.Members.Exists(member => member.Actor == captain)) order.Members.Add(new Member(captain));
        foreach (Member member in order.Members) order.MemberIds.Add(member.Id);
        order.Members.Sort((a, b) => a.Id.CompareTo(b.Id));
        StartRoute(order);
        return order;
    }

    private static void StartRoute(Order order)
    {
        var goals = new List<int>();
        WorldTile start = order.Captain.current_tile;
        foreach (WorldTile tile in order.Zone.tiles)
        {
            if (!_map.CanWalk(tile.tile_id) || !start.isSameIsland(tile)) continue;
            goals.Add(tile.tile_id);
        }
        order.Route = null;
        order.RouteTiles = null;
        order.Rally = null;
        order.End = null;
        order.Search = goals.Count == 0 ? null : new ArmyRouteSearch(_map, start.tile_id, goals,
            LineageRules.ARMY_ORDER_SEARCH_LIMIT);
        order.Phase = ArmyOrderPhase.Rally;
        order.Detail = goals.Count == 0 ? "目标区域无可用陆地入口" : "陆路查询中";
        order.LastProgress = _time;
        order.BestDistance = long.MaxValue;
        _queries++;
    }

    private static void Update(Order order, ref int budget)
    {
        for (int i = order.Members.Count - 1; i >= 0; i--)
        {
            Member member = order.Members[i];
            if (ArmyOrderAccess.Data(member.Actor) == member.Data && member.Actor.isAlive() &&
                member.Actor.army == order.Army && member.Actor.kingdom == order.Kingdom) continue;
            ReleaseActor(member.Actor);
            order.MemberIds.Remove(member.Id);
            order.Members.RemoveAt(i);
            order.LastProgress = _time;
            order.BestRally = order.BestEnd = 0;
            order.BestDistance = long.MaxValue;
        }
        if (order.Members.Count == 0)
        {
            order.Phase = ArmyOrderPhase.Cancelled;
            order.Detail = "本次出征成员已全部退出";
            Release(order);
            return;
        }
        order.PendingMembers = 0;
        foreach (Actor actor in order.Army.units)
            if (ArmyOrderAccess.Data(actor) != null && actor.army == order.Army && actor.isAlive() &&
                !order.MemberIds.Contains(ArmyOrderAccess.Data(actor).id))
                order.PendingMembers++;

        if (AffectedByTerrain(order))
        {
            Release(order);
            StartRoute(order);
        }
        if (order.End?.IsComplete == true &&
            !order.End.TryDistance(order.Captain.current_tile.tile_id, out _))
        {
            // 明确的队长位移证据，使旧段失效；不把场外误报成持续查询。
            Release(order);
            StartRoute(order);
        }
        if (order.Search?.State == ArmyRouteSearchState.Pending && budget > 0)
        {
            long began = Stopwatch.GetTimestamp();
            int allowance = Math.Min(budget, 512);
            budget -= order.Search.Step(allowance);
            _queryMilliseconds += (Stopwatch.GetTimestamp() - began) * 1000d / Stopwatch.Frequency;
        }
        if (order.Route == null && order.Search?.State == ArmyRouteSearchState.Ready)
        {
            // Search.Path 为本命令自有列表，不引用原版共享路径。
            order.Route = order.Search.Path;
            order.RouteTiles = new HashSet<int>(order.Route);
            order.Segment = 0;
            SetSegment(order, order.Captain.current_tile.tile_id);
            order.Detail = "共同陆路已建立";
        }
        else if (order.Route == null && order.Search != null &&
            order.Search.State != ArmyRouteSearchState.Pending)
            order.Detail = order.Search.State == ArmyRouteSearchState.BudgetExceeded
                ? "路线查询达到节点上限，可达性未定"
                : "当前陆路不通";
        StepFields(order, ref budget);
        ArmyOrderRouteState routeState = order.Route != null ? ArmyOrderRouteState.Ready :
            order.Search?.State == ArmyRouteSearchState.Pending ? ArmyOrderRouteState.Pending :
            ArmyOrderRouteState.Blocked;
        bool bodyInCombat = Observe(order);
        ArmyOrderPhase previous = order.Phase;
        var input = new ArmyOrderInput
        {
            Eligible = true, HasCommand = true, Participants = order.Members.Count,
            RouteState = routeState, BodyInCombat = bodyInCombat,
            MetricsKnown = order.Rally != null && order.End != null &&
                order.End.TryDistance(order.Captain.current_tile.tile_id, out _),
            RallyCount = order.RallyCount, EndCount = order.EndCount,
            CohesiveCount = order.CohesiveCount, Spread = order.Spread,
            IsFinalSegment = order.Route != null && SegmentEnd(order) == order.Route.Count - 1,
            NoProgressTime = _time - order.LastProgress
        };
        if (routeState == ArmyOrderRouteState.Pending ||
            !input.MetricsKnown && (order.End != null && !order.End.IsComplete))
            order.LastProgress = _time;
        ArmyOrderDecision decision = ArmyOrderCore.Evaluate(previous, input, Settings);
        order.Phase = decision.Phase;
        order.Reason = decision.Reason;
        if (order.Phase == ArmyOrderPhase.Combat)
        {
            Release(order);
            order.LastProgress = _time;
            return;
        }
        if (previous == ArmyOrderPhase.Combat && order.Route != null)
        {
            Release(order);
            StartRoute(order);
            return;
        }
        if (decision.AdvanceSegment)
        {
            order.Segment = SegmentEnd(order);
            SetSegment(order, order.Route[order.Segment]);
        }
        if (order.Phase == ArmyOrderPhase.Regroup && previous == ArmyOrderPhase.March)
        {
            int centre = BodyCentre(order);
            order.Rally = Field(centre);
            order.LastProgress = _time;
            order.BestRally = 0;
        }
        if (order.Phase == ArmyOrderPhase.HandedOff || order.Phase == ArmyOrderPhase.Cancelled)
        {
            Release(order);
            return;
        }
        if (order.Phase == ArmyOrderPhase.Blocked)
        {
            // 已查实的集合树可以逐步收拢，未知成员保留分母；
            // 路线尚未可用或长期无进展时只保持本方等待任务。
            Publish(order, decision.Reason == ArmyOrderReason.MetricsUnknown ? order.Rally : null);
            return;
        }
        Publish(order, order.Phase == ArmyOrderPhase.March ? order.End : order.Rally);
    }

    private static bool AffectedByTerrain(Order order)
    {
        foreach (int tile in DirtyTiles)
            if ((order.Route == null ? order.Search?.Touches(tile) == true : order.RouteTiles.Contains(tile)) ||
                order.Rally?.Touches(tile) == true ||
                order.End?.Touches(tile) == true) return true;
        return false;
    }

    private static void StepFields(Order order, ref int budget)
    {
        if (order.End == null) return;
        if (budget > 0 && !CoversMembers(order.Rally, order))
            budget -= order.Rally.Step(Math.Min(512, budget));
        if (budget > 0 && !CoversMembers(order.End, order))
            budget -= order.End.Step(Math.Min(512, budget));
    }

    private static bool CoversMembers(ArmyRouteField field, Order order)
    {
        if (field.IsComplete) return true;
        foreach (Member member in order.Members)
            if (member.Actor.current_tile != null &&
                !field.TryDistance(member.Actor.current_tile.tile_id, out _)) return false;
        return true;
    }

    private static int SegmentEnd(Order order) =>
        Math.Min(order.Route.Count - 1, order.Segment + LineageRules.ARMY_ORDER_SEGMENT_LENGTH);

    private static ArmyRouteField Field(int centre) =>
        new ArmyRouteField(_map, centre, LineageRules.ARMY_ORDER_FIELD_RADIUS, incremental: true);

    private static void SetSegment(Order order, int rally)
    {
        order.Rally = Field(rally);
        order.End = Field(order.Route[SegmentEnd(order)]);
        order.LastProgress = _time;
        order.BestDistance = long.MaxValue;
        order.BestEnd = order.BestRally = 0;
    }

    private static bool Observe(Order order)
    {
        order.RallyCount = order.EndCount = order.CohesiveCount = order.Unknown = 0;
        int fighting = 0;
        long totalDistance = 0;
        Located.Clear();
        foreach (Member member in order.Members)
        {
            Actor actor = member.Actor;
            if (actor.current_tile == null || actor.isInsideSomething())
            {
                order.Unknown++;
                continue;
            }
            Located.Add(member);
            int tile = actor.current_tile.tile_id;
            if (order.Rally != null && order.Rally.TryDistance(tile, out int rally) &&
                rally <= LineageRules.ARMY_ORDER_RALLY_RADIUS && !actor.isInsideSomething())
                order.RallyCount++;
            if (order.End != null && order.End.TryDistance(tile, out int end))
            {
                totalDistance += end;
                if (end <= LineageRules.ARMY_ORDER_RALLY_RADIUS &&
                    (!IsFinal(order) || actor.current_tile.zone?.city == order.Target))
                    order.EndCount++;
            }
            else order.Unknown++;
        }
        if (order.End != null && Located.Count > 0)
        {
            int centre = BodyCentre(order);
            order.BodyTile = centre;
            int maximum = 0;
            foreach (Member member in Located)
            {
                int tile = member.Actor.current_tile.tile_id;
                if (order.End.TryTreeDistance(tile, centre, out int distance))
                {
                    if (distance <= LineageRules.ARMY_ORDER_COHESION_RADIUS) order.CohesiveCount++;
                    if (distance <= LineageRules.ARMY_ORDER_COHESION_RADIUS && ArmyOrderAccess.Fighting(member.Actor))
                        fighting++;
                    maximum = Math.Max(maximum, distance);
                }
            }
            order.Spread = maximum * 2;
        }
        else order.Spread = float.PositiveInfinity;
        if (order.RallyCount > order.BestRally || order.EndCount > order.BestEnd ||
            order.Unknown == 0 && totalDistance < order.BestDistance)
        {
            order.LastProgress = _time;
            order.BestRally = Math.Max(order.BestRally, order.RallyCount);
            order.BestEnd = Math.Max(order.BestEnd, order.EndCount);
            if (order.Unknown == 0) order.BestDistance = Math.Min(order.BestDistance, totalDistance);
        }
        // 主体内达到接战人数门槛才挂起全军，单人军团按一人计算。
        return fighting >= Math.Min(order.Members.Count, Math.Max(LineageRules.ARMY_ORDER_COMBAT_MIN,
            (int)Math.Ceiling(order.Members.Count * LineageRules.ARMY_ORDER_COMBAT_RATIO)));
    }

    private static bool IsFinal(Order order) =>
        order.Route != null && SegmentEnd(order) == order.Route.Count - 1;

    private static int BodyCentre(Order order)
    {
        Located.Clear();
        foreach (Member member in order.Members)
            if (member.Actor.current_tile != null && !member.Actor.isInsideSomething() &&
                order.End != null && order.End.TryDistance(member.Actor.current_tile.tile_id, out _))
                Located.Add(member);
        if (Located.Count == 0) return order.Captain.current_tile.tile_id;
        Located.Sort((a, b) =>
        {
            order.End.TryDistance(a.Actor.current_tile.tile_id, out int first);
            order.End.TryDistance(b.Actor.current_tile.tile_id, out int second);
            int result = first.CompareTo(second);
            return result == 0 ? a.Id.CompareTo(b.Id) : result;
        });
        return Located[Located.Count / 2].Actor.current_tile.tile_id;
    }

    private static bool MustYield(Actor actor) =>
        !actor.isAlive() || ArmyOrderAccess.Fighting(actor) || actor.isHungry() || actor.isInsideSomething() ||
        actor.current_tile == null || actor.current_tile.isOnFire() || ArmyOrderAccess.HasStatus(actor, "burning") ||
        ArmyOrderAccess.HasStatus(actor, "possessed") || ArmyOrderAccess.HasStatus(actor, "strange_urge") ||
        ControllableUnit.isControllingUnit(actor);

    private static void Publish(Order order, ArmyRouteField field)
    {
        foreach (Member member in order.Members)
        {
            Actor actor = member.Actor;
            if (MustYield(actor) || !_map.Supports(actor))
            {
                ReleaseActor(actor);
                continue;
            }
            int scatter = actor == order.Captain ||
                IsFinal(order) && actor.current_tile.zone?.city != order.Target ? 0 : 2 + (int)(member.Id % 4);
            PathBuffer.Clear();
            if (field != null && !field.TryPath(actor.current_tile.tile_id, scatter, PathBuffer))
            {
                // 未探索到的成员只等待，不靠原版随机跟随绕过本轮收队。
                PathBuffer.Clear();
            }
            bool ours = Leases.TryGetValue(actor, out Lease lease) && Owns(actor, lease);
            bool matching = ours && SamePath(actor, lease);
            WorldTile destination = PathBuffer.Count == 0 ? actor.current_tile :
                _map.Tile(PathBuffer[PathBuffer.Count - 1]);
            if (matching && lease.Path.Count > 0 &&
                lease.Path[lease.Path.Count - 1] == destination &&
                (actor.is_moving || actor.current_path_index < actor.current_path.Count)) continue;
            if (matching && PathBuffer.Count == 0 && !actor.is_moving) continue;
            if (ours && !matching)
            {
                // 仍挂本方任务但路径已由其他写者改动，不清外来路径。
                Leases.Remove(actor);
                continue;
            }
            _issuing = true;
            try
            {
                actor.setTask(TaskId, true, false, false);
                actor.stopMovement();
                lease = new Lease { Order = order, Member = member, Epoch = _epoch, Version = order.Version };
                foreach (int tile in PathBuffer)
                {
                    WorldTile step = _map.Tile(tile);
                    actor.current_path.Add(step);
                    lease.Path.Add(step);
                }
                actor.current_path_index = 0;
                Leases[actor] = lease;
            }
            finally { _issuing = false; }
        }
    }

    private static bool Owns(Actor actor, Lease lease) =>
        lease.Epoch == _epoch && lease.Order.Epoch == _epoch &&
        lease.Version == lease.Order.Version && ArmyOrderAccess.Data(actor) == lease.Member.Data &&
        actor.army == lease.Order.Army && actor.kingdom == lease.Order.Kingdom && actor.isTask(TaskId);

    private static bool SamePath(Actor actor, Lease lease)
    {
        // 原版到达落点会自然清空路径；空闲的本方任务仍可正常释放。
        if (actor.current_path.Count == 0 && !actor.is_moving) return true;
        if (actor.current_path.Count != lease.Path.Count) return false;
        for (int i = 0; i < lease.Path.Count; i++)
            if (actor.current_path[i] != lease.Path[i]) return false;
        return true;
    }

    private static void ReleaseActor(Actor actor)
    {
        if (!Leases.TryGetValue(actor, out Lease lease)) return;
        if (HoldsLease(actor, lease) && SamePath(actor, lease) && !ArmyOrderAccess.Fighting(actor) &&
            !ControllableUnit.isControllingUnit(actor))
        {
            _issuing = true;
            try { actor.cancelAllBeh(); }
            finally { _issuing = false; }
        }
        Leases.Remove(actor);
    }

    private static void Release(Order order)
    {
        Released.Clear();
        foreach (var pair in Leases)
            if (pair.Value.Order == order) Released.Add(pair.Key);
        foreach (Actor actor in Released) ReleaseActor(actor);
    }

    internal static bool SuppressMovementTask(Actor actor, string task)
    {
        if (_issuing || !_ready || !LineageRules.ARMY_ORDERS_ENABLED ||
            !Leases.TryGetValue(actor, out Lease lease) || !Owns(actor, lease) || MustYield(actor) ||
            !MilitaryAiCompat.CanControlMovement(out _)) return false;
        return task == "warrior_army_leader_move_to_attack_target" ||
            task == "warrior_army_follow_leader" || task == "warrior_army_leader_move_random" ||
            task == "warrior_random_move" || task == "warrior_army_captain_waiting" ||
            task == "warrior_army_captain_idle_walking_city";
    }

    /// <summary>仅限制主动选取远离主体的目标；原版 getHit 直接设反击目标的入口保持可用。</summary>
    internal static bool AllowProactiveTarget(Actor actor, BaseSimObject target)
    {
        if (!_ready || !LineageRules.ARMY_ORDERS_ENABLED || actor?.army == null ||
            target?.current_tile == null || actor.current_tile == null ||
            !Orders.TryGetValue(actor.army, out Order order) || order.Epoch != _epoch ||
            !order.MemberIds.Contains(ArmyOrderAccess.Data(actor).id) || order.Phase == ArmyOrderPhase.HandedOff ||
            order.Phase == ArmyOrderPhase.Unmanaged || order.Phase == ArmyOrderPhase.Cancelled ||
            order.Phase == ArmyOrderPhase.Combat || !MilitaryAiCompat.CanControlMovement(out _)) return true;
        if (_map.Estimate(actor.current_tile.tile_id, target.current_tile.tile_id) <=
            LineageRules.ARMY_ORDER_CONTACT_RADIUS) return true;
        return order.End == null || order.BodyTile < 0 ||
            order.End.TryTreeDistance(target.current_tile.tile_id, order.BodyTile, out int distance) &&
            distance <= LineageRules.ARMY_ORDER_COHESION_RADIUS;
    }

    private static bool HoldsLease(Actor actor, Lease lease) =>
        lease.Epoch == _epoch && lease.Order.Epoch == _epoch &&
        lease.Version == lease.Order.Version && ArmyOrderAccess.Data(actor) == lease.Member.Data && actor.isTask(TaskId);

    internal static object Read(long? armyId, int offset, int limit)
    {
        var entries = new List<object>();
        int matches = 0;
        foreach (Order order in Orders.Values)
        {
            if (armyId.HasValue && order.Data.id != armyId.Value) continue;
            if (matches++ < offset || entries.Count >= limit) continue;
            entries.Add(new
            {
                armyId = order.Data.id, version = order.Version, epoch = order.Epoch,
                captainId = ArmyOrderAccess.Data(order.Captain)?.id, cityId = order.Home?.data?.id,
                kingdomId = order.Kingdom?.data?.id, targetCityId = order.Target?.data?.id,
                warId = order.War?.data?.id, phase = order.Phase.ToString(), reason = order.Reason.ToString(),
                detail = order.Detail, participants = order.Members.Count, pending = order.PendingMembers,
                unknown = order.Unknown, rally = order.RallyCount, cohesive = order.CohesiveCount,
                end = order.EndCount, spread = float.IsInfinity(order.Spread) ? (float?)null : order.Spread,
                segment = order.Segment, routeTiles = order.Route?.Count,
                routeState = order.Search?.State.ToString(), expanded = order.Search?.Expanded,
                noProgressSeconds = _time - order.LastProgress
            });
        }
        if (_world?.armies != null)
            foreach (Army army in _world.armies)
            {
                if (army?.data == null || Orders.ContainsKey(army) ||
                    armyId.HasValue && army.data.id != armyId.Value) continue;
                if (matches++ < offset || entries.Count >= limit) continue;
                Exclusions.TryGetValue(army, out string excluded);
                entries.Add(new { armyId = army.data.id, phase = "Unmanaged",
                    reason = excluded ?? MilitaryAiCompat.Reason });
            }
        return new
        {
            enabled = LineageRules.ARMY_ORDERS_ENABLED, ready = _ready, epoch = _epoch,
            owner = MilitaryAiCompat.Owner, reason = MilitaryAiCompat.Reason,
            queries = _queries, queryMilliseconds = _queryMilliseconds, lastError = _lastError,
            matches, offset, entries, hasMore = offset + entries.Count < matches
        };
    }
}
