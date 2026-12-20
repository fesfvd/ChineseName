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
        internal int Slot;
        internal bool JoinedMarch;
        internal ArmyRouteSearch CatchUp;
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
        internal double AssemblyStarted = -1;
        internal bool AssemblyIsRegroup;
        internal double DispersedSince = -1;
        internal bool NarrowWait;
        internal bool HasDeparted;
        internal float[] MarchSpeeds;
        internal float MarchSpeed;
        internal int MarchSovereignTier;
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
        internal int MarchingCount;
        internal float Spread;
        internal int BodyTile = -1;
        internal int CaptainLead;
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
    private static readonly List<int> PathTail = new List<int>();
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
#if !CN_SHARE
    private static int _queries;
    private static double _queryMilliseconds;
#endif
    private static string _lastError;
    private static int _nextOrder;
    private static BehaviourTaskActor _task;

    private static ArmyOrderSettings Settings => new ArmyOrderSettings
    {
        CohesionRatio = (float)LineageRules.ARMY_ORDER_COHESION_RATIO,
        EndRatio = (float)LineageRules.ARMY_ORDER_END_RATIO,
        AssemblyRatio = LineageRules.ARMY_ORDER_ASSEMBLY_RATIO,
        AssemblyLimit = LineageRules.ARMY_ORDER_ASSEMBLY_SECONDS,
        RegroupLimit = LineageRules.ARMY_ORDER_REGROUP_SECONDS,
        DispersalLimit = LineageRules.ARMY_ORDER_DISPERSAL_SECONDS,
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
#if !CN_SHARE
        _queries = 0;
        _queryMilliseconds = 0;
#endif
        _lastError = null;
        _nextOrder = 0;
        DirtyTiles.Clear();
        MilitaryAiCompat.Reset();
    }

    internal static void Ready()
    {
        _world = World.world;
        if (_world == null) return;
        if (LineageRules.ARMY_ORDERS_ENABLED)
        {
            _map = new ArmyRouteAdapter(_world);
            Bind();
        }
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
            if (!_map.CanWalk(tile.tile_id)) continue;
            goals.Add(tile.tile_id);
        }
        order.Route = null;
        order.RouteTiles = null;
        order.Rally = null;
        order.End = null;
        order.AssemblyStarted = order.DispersedSince = -1;
        order.MarchSpeeds = null;
        order.MarchSpeed = 0;
        foreach (Member member in order.Members) member.CatchUp = null;
        order.Search = goals.Count == 0 ? null : new ArmyRouteSearch(_map, start.tile_id, goals,
            LineageRules.ARMY_ORDER_SEARCH_LIMIT);
        order.Phase = order.HasDeparted ? ArmyOrderPhase.Regroup : ArmyOrderPhase.Rally;
        order.Detail = goals.Count == 0 ? "目标区域无可用陆地入口" : "陆路查询中";
        order.LastProgress = _time;
        order.BestDistance = long.MaxValue;
#if !CN_SHARE
        _queries++;
#endif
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
            !order.End.TryDistance(order.Captain.current_tile.tile_id, out _) &&
            order.Phase != ArmyOrderPhase.Combat)
        {
            // 明确的队长位移证据，使旧段失效；不把场外误报成持续查询。
            Release(order);
            StartRoute(order);
        }
        if (order.Search?.State == ArmyRouteSearchState.Pending && budget > 0)
        {
#if !CN_SHARE
            long began = Stopwatch.GetTimestamp();
#endif
            int allowance = Math.Min(budget, 512);
            budget -= order.Search.Step(allowance);
#if !CN_SHARE
            _queryMilliseconds += (Stopwatch.GetTimestamp() - began) * 1000d / Stopwatch.Frequency;
#endif
        }
        if (order.Route == null && order.Search?.State == ArmyRouteSearchState.Ready)
        {
            // Search.Path 为本命令自有列表，不引用原版共享路径。
            order.Route = order.Search.Path;
            order.RouteTiles = new HashSet<int>(order.Route);
            order.Segment = 0;
            SetSegment(order);
            order.Phase = order.HasDeparted ? ArmyOrderPhase.Regroup : ArmyOrderPhase.Rally;
            BeginAssembly(order, order.Route[0]);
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
        if (order.Phase == ArmyOrderPhase.March && order.End != null && !order.End.IsComplete &&
            !order.End.TryDistance(order.Captain.current_tile.tile_id, out _)) return;
        bool bodyInCombat = Observe(order);
        order.NarrowWait = order.Phase == ArmyOrderPhase.March && ShouldWaitAtNarrowPassage(order);
        ArmyOrderPhase previous = order.Phase;
        int cohort = order.HasDeparted ? Math.Max(1, order.MarchingCount) : order.Members.Count;
        if (previous != ArmyOrderPhase.March || order.NarrowWait ||
            order.CohesiveCount >= cohort * LineageRules.ARMY_ORDER_COHESION_RATIO)
            order.DispersedSince = -1;
        else if (order.DispersedSince < 0)
            order.DispersedSince = _time;
        var input = new ArmyOrderInput
        {
            Eligible = true, HasCommand = true, HasDeparted = order.HasDeparted, Participants = order.Members.Count,
            RouteState = routeState, BodyInCombat = bodyInCombat,
            MetricsKnown = order.Rally != null && order.End != null &&
                order.End.TryDistance(order.Captain.current_tile.tile_id, out _),
            RallyCount = order.RallyCount, EndCount = order.EndCount,
            CohesiveCount = order.CohesiveCount, MarchingParticipants = cohort,
            AssemblyTime = order.AssemblyStarted < 0 ? -1 : _time - order.AssemblyStarted,
            DispersedTime = order.DispersedSince < 0 ? 0 : _time - order.DispersedSince,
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
            SetSegment(order);
            // Keep the existing paths in flight while the next distance field is building.
            return;
        }
        if (order.Phase == ArmyOrderPhase.Regroup && previous != ArmyOrderPhase.Regroup)
        {
            int centre = order.BodyTile >= 0 ? order.BodyTile : order.Captain.current_tile.tile_id;
            BeginAssembly(order, centre);
        }
        if (order.Phase == ArmyOrderPhase.HandedOff || order.Phase == ArmyOrderPhase.Cancelled)
        {
            Release(order);
            return;
        }
        if (order.Phase == ArmyOrderPhase.Blocked)
        {
            if (decision.Reason != ArmyOrderReason.MetricsUnknown || order.MarchSpeeds == null)
                Publish(order, false, ref budget);
            return;
        }
        if (order.Phase == ArmyOrderPhase.March)
        {
            if (previous != ArmyOrderPhase.March)
            {
                FreezeMarchSpeed(order);
                foreach (Member member in order.Members)
                    member.JoinedMarch = member.Actor == order.Captain || (order.HasDeparted
                        ? IsNearRegroupCentre(order, member) : IsAtSlot(member));
                order.HasDeparted = true;
            }
            order.MarchSovereignTier = MilitaryCommandService.GetArmySovereignTier(order.Army);
            order.MarchSpeed = order.MarchSpeeds[order.MarchSovereignTier];
        }
        Publish(order, true, ref budget);
        if (order.Phase != ArmyOrderPhase.March && order.AssemblyStarted < 0 &&
            order.Rally != null && (order.HasDeparted || AllSlotsKnown(order)))
            order.AssemblyStarted = _time;
    }

    private static bool AffectedByTerrain(Order order)
    {
        foreach (int tile in DirtyTiles)
            if ((order.Route == null ? order.Search?.Touches(tile) == true : order.RouteTiles.Contains(tile)) ||
                order.Rally?.Touches(tile) == true ||
                order.End?.Touches(tile) == true) return true;
        if (DirtyTiles.Count > 0)
            foreach (Member member in order.Members)
                foreach (int tile in DirtyTiles)
                    if (member.CatchUp?.Touches(tile) == true)
                    {
                        member.CatchUp = null;
                        break;
                    }
        return false;
    }

    private static void StepFields(Order order, ref int budget)
    {
        if (order.End == null) return;
        if (budget > 0 && !CoversMembers(order.End, order))
            budget -= order.End.Step(Math.Min(512, budget));
        if (budget > 0 && order.Rally != null &&
            ((!order.HasDeparted && !AllSlotsKnown(order)) || !CoversMembers(order.Rally, order)))
            budget -= order.Rally.Step(Math.Min(512, budget));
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

    private static void SetSegment(Order order)
    {
        order.End = Field(order.Route[SegmentEnd(order)]);
        order.LastProgress = _time;
        order.BestDistance = long.MaxValue;
        order.BestEnd = order.BestRally = 0;
    }

    private static void BeginAssembly(Order order, int centre)
    {
        order.Rally = Field(centre);
        order.AssemblyStarted = order.DispersedSince = -1;
        order.AssemblyIsRegroup = order.HasDeparted;
        order.NarrowWait = false;
        order.LastProgress = _time;
        order.BestRally = 0;
        order.BestDistance = long.MaxValue;
        // Use several steps of the outgoing route, so a staircase can face diagonally.
        int routeIndex = order.Segment;
        int best = int.MaxValue;
        for (int i = Math.Max(0, order.Segment - LineageRules.ARMY_ORDER_SEGMENT_LENGTH);
             i <= SegmentEnd(order); i++)
        {
            int distance = _map.Estimate(centre, order.Route[i]);
            if (distance >= best) continue;
            best = distance;
            routeIndex = i;
        }
        int facing = order.Route[Math.Min(order.Route.Count - 1, routeIndex + 6)];
        int soldiers = order.Members.Count - (order.MemberIds.Contains(ArmyOrderAccess.Data(order.Captain).id) ? 1 : 0);
        var slots = ArmyFormation.Place(_map, centre, facing, soldiers);
        int slot = 0;
        foreach (Member member in order.Members)
        {
            member.Slot = member.Actor == order.Captain ? centre : slots[slot++];
            member.CatchUp = null;
        }
    }

    private static bool AllSlotsKnown(Order order)
    {
        foreach (Member member in order.Members)
            if (!order.Rally.TryDistance(member.Slot, out _)) return false;
        return true;
    }

    private static bool IsAtSlot(Member member) => member.Actor.current_tile?.tile_id == member.Slot &&
        !member.Actor.is_moving && !member.Actor.isInsideSomething();

    private static bool IsNearRegroupCentre(Order order, Member member) =>
        member.Actor.current_tile != null && !member.Actor.isInsideSomething() &&
        order.Rally.TryDistance(member.Actor.current_tile.tile_id, out int distance) &&
        distance <= LineageRules.ARMY_ORDER_COHESION_RADIUS;

    private static bool Observe(Order order)
    {
        order.RallyCount = order.EndCount = order.CohesiveCount = order.MarchingCount = order.Unknown = 0;
        bool marching = order.Phase == ArmyOrderPhase.March;
        bool assembling = IsAssembling(order);
        long totalDistance = 0;
        Located.Clear();
        foreach (Member member in order.Members)
        {
            Actor actor = member.Actor;
            if (assembling && (!order.HasDeparted || member.JoinedMarch) && IsAtSlot(member))
                order.RallyCount++;
            if (order.HasDeparted && member.JoinedMarch) order.MarchingCount++;
            if (actor.current_tile == null || actor.isInsideSomething() || order.End == null ||
                !order.End.TryDistance(actor.current_tile.tile_id, out int end))
            {
                order.Unknown++;
                continue;
            }
            if (!marching || member.JoinedMarch) Located.Add(member);
            totalDistance += end;
            if (IsFinal(order) ? end <= LineageRules.ARMY_ORDER_RALLY_RADIUS &&
                actor.current_tile.zone?.city == order.Target : member.JoinedMarch && end <= 2)
                order.EndCount++;
        }

        order.BodyTile = -1;
        order.CaptainLead = 0;
        order.Spread = float.PositiveInfinity;
        int fighting = 0;
        if (Located.Count > 0)
        {
            ArmyRouteField field = order.End;
            Located.Sort((a, b) =>
            {
                field.TryDistance(a.Actor.current_tile.tile_id, out int left);
                field.TryDistance(b.Actor.current_tile.tile_id, out int right);
                int comparison = left.CompareTo(right);
                return comparison != 0 ? comparison : a.Id.CompareTo(b.Id);
            });
            int centre = Located[Located.Count / 2].Actor.current_tile.tile_id;
            order.BodyTile = centre;
            field.TryDistance(centre, out int bodyDistance);
            if (field.TryDistance(order.Captain.current_tile.tile_id, out int captainDistance))
                order.CaptainLead = bodyDistance - captainDistance;
            int maximum = 0;
            foreach (Member member in order.Members)
            {
                Actor actor = member.Actor;
                if (actor.current_tile == null || actor.isInsideSomething() ||
                    !field.TryTreeDistance(actor.current_tile.tile_id, centre, out int distance)) continue;
                if (distance <= LineageRules.ARMY_ORDER_COHESION_RADIUS)
                {
                    if (marching && !member.JoinedMarch &&
                        distance <= LineageRules.ARMY_ORDER_NARROW_WAIT_DISTANCE)
                    {
                        member.JoinedMarch = true;
                        order.MarchingCount++;
                    }
                    if (!marching || member.JoinedMarch) order.CohesiveCount++;
                    if (ArmyOrderAccess.Fighting(actor)) fighting++;
                }
                maximum = Math.Max(maximum, distance);
            }
            order.Spread = maximum * 2;
        }
        if (order.RallyCount > order.BestRally || order.EndCount > order.BestEnd ||
            totalDistance < order.BestDistance && (order.Unknown == 0 || marching && order.MarchingCount > 0))
        {
            order.LastProgress = _time;
            order.BestRally = Math.Max(order.BestRally, order.RallyCount);
            order.BestEnd = Math.Max(order.BestEnd, order.EndCount);
            order.BestDistance = Math.Min(order.BestDistance, totalDistance);
        }
        return fighting >= Math.Min(order.Members.Count, Math.Max(LineageRules.ARMY_ORDER_COMBAT_MIN,
            (int)Math.Ceiling(order.Members.Count * LineageRules.ARMY_ORDER_COMBAT_RATIO)));
    }

    private static bool IsFinal(Order order) =>
        order.Route != null && SegmentEnd(order) == order.Route.Count - 1;

    private static bool MustYield(Actor actor) =>
        !actor.isAlive() || ArmyOrderAccess.Fighting(actor) || actor.isHungry() || actor.isInsideSomething() ||
        actor.current_tile == null || actor.current_tile.isOnFire() || ArmyOrderAccess.HasStatus(actor, "burning") ||
        ArmyOrderAccess.HasStatus(actor, "possessed") || ArmyOrderAccess.HasStatus(actor, "strange_urge") ||
        ControllableUnit.isControllingUnit(actor);

    private static void Publish(Order order, bool enabled, ref int budget)
    {
        bool marching = order.Phase == ArmyOrderPhase.March;
        foreach (Member member in order.Members)
        {
            Actor actor = member.Actor;
            if (MustYield(actor) || !_map.Supports(actor))
            {
                ReleaseActor(actor);
                continue;
            }
            PathBuffer.Clear();
            if (enabled)
            {
                int from = actor.current_tile.tile_id;
                if (marching)
                    BuildMarchPath(order, member, from, ref budget);
                else if (!order.Rally.TryPathTo(from, member.Slot, PathBuffer, PathTail))
                    PathBuffer.Clear();
            }
            PublishPath(order, member);
        }
    }

    private static void BuildMarchPath(Order order, Member member, int from, ref int budget)
    {
        ArmyRouteField field = order.End;
        if (!field.TryDistance(from, out int distance))
        {
            if (order.Rally.TryDistance(from, out _) &&
                !field.TryDistance(order.Rally.Centre, out _))
            {
                // Behind the current segment, continue along the original route to its covered portion.
                if (order.Rally.TryPath(from, 0, PathBuffer))
                    for (int i = 1; i <= order.Segment && PathBuffer.Count < field.Radius; i++)
                    {
                        if (i == 1 && order.Rally.Centre != order.Route[0]) break;
                        PathBuffer.Add(order.Route[i]);
                        if (field.TryDistance(order.Route[i], out _)) break;
                    }
                if (PathBuffer.Count > 0) return;
            }
            if (member.CatchUp == null && budget > 0)
                member.CatchUp = new ArmyRouteSearch(_map, from, order.Route[order.Segment],
                    LineageRules.ARMY_ORDER_SEARCH_LIMIT);
            if (member.CatchUp?.State == ArmyRouteSearchState.Pending && budget > 0)
                budget -= member.CatchUp.Step(Math.Min(128, budget));
            if (member.CatchUp?.State != ArmyRouteSearchState.Ready) return;
            List<int> path = member.CatchUp.Path;
            int start = path.IndexOf(from);
            if (start < 0) { member.CatchUp = null; return; }
            for (int i = start + 1; i < path.Count; i++)
            {
                if (!_map.CanWalk(path[i])) { member.CatchUp = null; PathBuffer.Clear(); return; }
                PathBuffer.Add(path[i]);
            }
            return;
        }
        member.CatchUp = null;
        field.TryDistance(order.Captain.current_tile.tile_id, out int captainDistance);
        int stopDistance = 0;
        if (member.Actor == order.Captain)
        {
            int remainingLead = LineageRules.ARMY_ORDER_CAPTAIN_LEAD - order.CaptainLead;
            stopDistance = order.NarrowWait ? distance : Math.Max(0, distance - remainingLead);
        }
        else if (!IsFinal(order) || captainDistance > 0)
        {
            // Leave the front tile to the captain. Stagger the front rank outside the final zone.
            stopDistance = captainDistance > 0 ? captainDistance + 1 : 0;
        }
        field.TryPath(from, stopDistance, PathBuffer);
    }

    private static void PublishPath(Order order, Member member)
    {
        Actor actor = member.Actor;
        bool ours = Leases.TryGetValue(actor, out Lease lease) && Owns(actor, lease);
        if (ours && !SamePath(actor, lease))
        {
            Leases.Remove(actor);
            return;
        }
        if (ours)
        {
            // A finished formation step leaves an exhausted vanilla path. Keep the wait task.
            if (IsAssembling(order) && IsAtSlot(member))
            {
                if (actor.current_path.Count > 0) actor.stopMovement();
                lease.Path.Clear();
                return;
            }
            int next = actor.current_path.Count == 0 ? 0 : actor.current_path_index;
            int remaining = actor.current_path.Count - next;
            bool same = remaining == PathBuffer.Count;
            for (int i = 0; same && i < remaining; i++)
                same = actor.current_path[next + i].tile_id == PathBuffer[i];
            if (same) return;
            // Keep the step already in progress. The vanilla current tile is set when that step starts.
            if (remaining > 0) actor.current_path.RemoveRange(next, remaining);
            lease.Path.Clear();
            lease.Path.AddRange(actor.current_path);
        }
        else
        {
            _issuing = true;
            try { actor.setTask(TaskId, true, false, false); actor.stopMovement(); }
            finally { _issuing = false; }
            lease = new Lease { Order = order, Member = member, Epoch = _epoch, Version = order.Version };
            Leases[actor] = lease;
        }
        foreach (int tile in PathBuffer)
        {
            WorldTile step = _map.Tile(tile);
            actor.current_path.Add(step);
            lease.Path.Add(step);
        }
    }

    private static bool ShouldWaitAtNarrowPassage(Order order)
    {
        if (order.BodyTile < 0 || order.End == null || order.CaptainLead < 2) return false;
        int tile = order.Captain.current_tile.tile_id;
        int exits = 0;
        for (int direction = 0; direction < 4; direction++)
        {
            int next = _map.Neighbour(tile, direction);
            if (next >= 0 && _map.CanWalk(next)) exits++;
        }
        if (exits > 2) return false;
        foreach (Member member in order.Members)
            if (member.JoinedMarch && member.Actor.current_tile != null && !MustYield(member.Actor) &&
                order.End.TryTreeDistance(member.Actor.current_tile.tile_id, order.BodyTile, out int distance) &&
                distance > LineageRules.ARMY_ORDER_NARROW_WAIT_DISTANCE) return true;
        return false;
    }

    private static void FreezeMarchSpeed(Order order)
    {
        var totals = new double[LineageRules.SOVEREIGN_MOVEMENT.Length];
        var sample = new BaseStatsContainer { id = "speed" };
        foreach (Member member in order.Members)
            MilitaryCommandService.AddPeaceSpeedSamples(member.Actor, totals, sample);
        var averages = new float[totals.Length];
        for (int tier = 0; tier < totals.Length; tier++)
            averages[tier] = (float)(totals[tier] / order.Members.Count);
        order.MarchSpeeds = averages;
    }

    internal static bool TryGetMarchSpeed(Actor actor, out float speed)
    {
        speed = 0;
        if (!LineageRules.ARMY_ORDERS_ENABLED || !_ready || actor?.army == null ||
            !Leases.TryGetValue(actor, out Lease lease) ||
            lease.Order.Phase != ArmyOrderPhase.March || !Owns(actor, lease) || MustYield(actor)) return false;
        speed = lease.Order.MarchSpeed;
        if (actor == lease.Order.Captain) speed *= LineageRules.ARMY_ORDER_CAPTAIN_SPEED;
        return speed > 0;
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
            task == "warrior_army_captain_idle_walking_city" ||
            (IsAssembling(lease.Order) && (task == "random_move" ||
                task == "random_fun_move" || task == "wait5" || task == "warrior_train_with_dummy"));
    }

    private static bool IsAssembling(Order order) =>
        order.Phase == ArmyOrderPhase.Rally || order.Phase == ArmyOrderPhase.Regroup;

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
                assemblySeconds = order.AssemblyStarted < 0 ? (double?)null :
                    Math.Min(order.AssemblyIsRegroup
                        ? LineageRules.ARMY_ORDER_REGROUP_SECONDS : LineageRules.ARMY_ORDER_ASSEMBLY_SECONDS,
                        _time - order.AssemblyStarted),
                marchSpeed = order.Phase == ArmyOrderPhase.March ? (float?)order.MarchSpeed : null,
                captainLead = order.CaptainLead, narrowWait = order.NarrowWait, sovereignTier = order.MarchSovereignTier,
                segment = order.Segment, routeTiles = order.Route?.Count,
                routeState = order.Search?.State.ToString(), expanded = order.Search?.Expanded,
                noProgressSeconds = _time - order.LastProgress,
                members = armyId.HasValue ? ReadMembers(order.Army, order) : null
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
                    reason = excluded ?? MilitaryAiCompat.Reason,
                    campaign = ArmyCampaignService.Read(army),
                    captain = ArmyOrderAccess.LiveActor.ReadCaptain(army.getCaptain()),
                    formation = ArmyFormationService.Read(army),
                    members = armyId.HasValue ? ReadMembers(army, null) : null });
            }
        return new
        {
            enabled = LineageRules.ARMY_ORDERS_ENABLED, ready = _ready, epoch = _epoch,
            year = Date.getCurrentYear(), sampledFrame = UnityEngine.Time.frameCount,
            owner = MilitaryAiCompat.Owner, reason = MilitaryAiCompat.Reason,
#if !CN_SHARE
            queries = _queries, queryMilliseconds = _queryMilliseconds,
#endif
            lastError = _lastError,
            matches, offset, entries, hasMore = offset + entries.Count < matches
        };
    }

    private static object ReadMembers(Army army, Order order)
    {
        var entries = new List<object>();
        Actor captain = army.getCaptain();
        var assigned = new Dictionary<Actor, Member>();
        if (order != null && IsAssembling(order) && order.Rally != null)
            foreach (Member member in order.Members) assigned[member.Actor] = member;
        int count = 0;
        foreach (Actor actor in army.units)
        {
            if (actor == null || !actor.isAlive() || actor.army != army) continue;
            if (count++ >= 64) continue;
            assigned.TryGetValue(actor, out Member member);
            WorldTile slot = member == null ? null : _map.Tile(member.Slot);
            int nextPathIndex = Math.Max(0, actor.current_path_index);
            int remainingPath = Math.Max(0, actor.current_path.Count - nextPathIndex);
            (string taskId, string actionName, int? targetTile) = ArmyOrderAccess.LiveActor.Read(actor);
            entries.Add(new
            {
                actorId = ArmyOrderAccess.Data(actor)?.id,
                captain = captain == actor,
                slot = slot?.tile_id,
                slotX = slot?.x,
                slotY = slot?.y,
                atSlot = slot == null ? (bool?)null : IsAtSlot(member),
                tile = actor.current_tile?.tile_id,
                x = actor.current_position.x,
                y = actor.current_position.y,
                task = taskId,
                action = actionName,
                moving = actor.is_moving,
                hasOrderTask = Leases.TryGetValue(actor, out Lease lease) && Owns(actor, lease),
                yielding = MustYield(actor),
                tileTarget = targetTile,
                remainingPath,
                nextTile = remainingPath == 0 ? (int?)null : actor.current_path[nextPathIndex]?.tile_id,
                formation = ArmyFormationService.ReadMember(army, actor)
            });
        }
        return new { entries, count, truncated = count > 64 };
    }

    internal static List<(object Header, List<object> Armies)> ReadActiveWars()
    {
        var entries = new List<(object, List<object>)>();
        var snapshots = new Dictionary<(Army, string), object>();
        foreach (War war in World.world.wars)
        {
            if (war == null || war.data == null || war.hasEnded()) continue;
            var sides = new Dictionary<long, string>();
            foreach (Kingdom kingdom in war.getAttackers())
                if (kingdom?.data != null) sides[kingdom.data.id] = "attackers";
            foreach (Kingdom kingdom in war.getDefenders())
                if (kingdom?.data != null) sides[kingdom.data.id] = "defenders";
            var armies = new List<object>();
            int armyCount = 0;
            foreach (Army army in World.world.armies)
            {
                if (army?.data == null || army.getKingdom()?.data == null ||
                    !sides.TryGetValue(army.getKingdom().data.id, out string side)) continue;
                if (armyCount++ == 16) break;
                if (snapshots.TryGetValue((army, side), out object cached))
                {
                    armies.Add(cached);
                    continue;
                }
                City city = army.getCity();
                Orders.TryGetValue(army, out Order order);
                string unmanagedReason = null;
                Exclusions.TryGetValue(army, out unmanagedReason);
                var snapshot = new
                {
                    armyId = army.data.id,
                    side,
                    cityId = city?.data?.id,
                    targetCityId = ArmyOrderAccess.TargetCity(city)?.data?.id,
                    campaign = ArmyCampaignService.Read(army),
                    captain = ArmyOrderAccess.LiveActor.ReadCaptain(army.getCaptain()),
                    phase = order?.Phase.ToString() ?? "Unmanaged",
                    reason = order == null ? unmanagedReason : order.Detail,
                    participants = order?.Members.Count ?? army.units.Count,
                    rally = order?.RallyCount,
                    spread = order == null || float.IsInfinity(order.Spread) ? (float?)null : order.Spread,
                    assemblySeconds = order == null || order.AssemblyStarted < 0 ? (double?)null :
                        Math.Min(order.AssemblyIsRegroup
                            ? LineageRules.ARMY_ORDER_REGROUP_SECONDS : LineageRules.ARMY_ORDER_ASSEMBLY_SECONDS,
                            _time - order.AssemblyStarted),
                    formation = ArmyFormationService.Read(army),
                    members = ReadMembers(army, order)
                };
                snapshots.Add((army, side), snapshot);
                armies.Add(snapshot);
            }
            entries.Add((new
            {
                warId = war.data.id,
                warType = war.data.war_type,
                normalWar = war.getAsset() == WarTypeLibrary.normal,
                mainAttacker = war.data.main_attacker,
                mainDefender = war.data.main_defender,
                year = Date.getCurrentYear(),
                sampledFrame = UnityEngine.Time.frameCount,
                sides
            }, armies));
        }
        return entries;
    }
}
