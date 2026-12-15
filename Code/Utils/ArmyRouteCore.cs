using System;
using System.Collections.Generic;

namespace Chinese_Name.utils;

/// <summary>独立的只读四邻陆路图，不触碰原版共享寻路参数、路径缓存或单位。</summary>
internal interface IArmyRouteMap
{
    bool CanWalk(int tile);
    int Neighbour(int tile, int direction);
    int Estimate(int from, int to);
    (int X, int Y) Position(int tile);
    int TileAt(int x, int y);
}

internal static class ArmyFormation
{
    internal static List<int> Place(IArmyRouteMap map, int centre, int facing, int soldiers)
    {
        var slots = new List<int>(soldiers);
        if (soldiers == 0) return slots;
        var origin = map.Position(centre);
        var ahead = map.Position(facing);
        double angle = Math.Atan2(ahead.Y - origin.Y, ahead.X - origin.X);
        angle = Math.Round(angle / (Math.PI / 4)) * (Math.PI / 4);
        double forwardX = Math.Cos(angle), forwardY = Math.Sin(angle);
        int squareWidth = (int)Math.Ceiling(Math.Sqrt(soldiers));
        // Four-neighbour reachability also verifies diagonal slots beside blocked corners.
        var nearby = new ArmyRouteField(map, centre, squareWidth * 3 + 2);
        var occupied = new HashSet<int>();
        for (int columns = squareWidth; columns >= 1; columns--)
        {
            slots.Clear();
            occupied.Clear();
            occupied.Add(centre);
            for (int row = 1; row <= (soldiers + columns - 1) / columns && slots.Count < soldiers; row++)
            {
                int width = Math.Min(columns, soldiers - slots.Count);
                int first = slots.Count;
                for (int column = 0; column < width; column++)
                {
                    double lateral = column - (width - 1) / 2d;
                    int x = origin.X + (int)Math.Round(-row * forwardX - lateral * forwardY,
                        MidpointRounding.AwayFromZero);
                    int y = origin.Y + (int)Math.Round(-row * forwardY + lateral * forwardX,
                        MidpointRounding.AwayFromZero);
                    int tile = map.TileAt(x, y);
                    if (!nearby.TryDistance(tile, out int distance) || distance > row * 2 + width ||
                        !occupied.Add(tile)) break;
                    slots.Add(tile);
                }
                if (slots.Count - first != width) break;
            }
            if (slots.Count == soldiers) return slots;
        }
        // At a dead end, use the available connected space behind and beside the captain.
        // An overcrowded unit holds at the assembly point until the departure signal.
        slots.Clear();
        foreach (int tile in nearby.DiscoveredTiles)
            if (tile != centre && slots.Count < soldiers) slots.Add(tile);
        for (int i = slots.Count; i < soldiers; i++) slots.Add(centre);
        return slots;
    }
}

internal enum ArmyRouteSearchState { Pending, Ready, Blocked, BudgetExceeded }

internal sealed class ArmyRouteSearch
{
    private readonly struct Entry : IComparable<Entry>
    {
        internal readonly int Tile;
        internal readonly int Cost;
        internal readonly int Score;
        internal Entry(int tile, int cost, int score) { Tile = tile; Cost = cost; Score = score; }
        public int CompareTo(Entry other)
        {
            int order = Score.CompareTo(other.Score);
            if (order == 0) order = Tile.CompareTo(other.Tile);
            return order == 0 ? Cost.CompareTo(other.Cost) : order;
        }
    }

    private readonly IArmyRouteMap _map;
    private readonly int _start;
    private readonly int _limit;
    private readonly HashSet<int> _goals = new HashSet<int>();
    private readonly SortedSet<Entry> _open = new SortedSet<Entry>();
    private readonly Dictionary<int, int> _cost = new Dictionary<int, int>();
    private readonly Dictionary<int, int> _parent = new Dictionary<int, int>();
    internal ArmyRouteSearchState State { get; private set; }
    internal List<int> Path { get; private set; }
    internal int Expanded { get; private set; }

    internal ArmyRouteSearch(IArmyRouteMap map, int start, int end, int limit)
        : this(map, start, new[] { end }, limit)
    {
    }

    internal ArmyRouteSearch(IArmyRouteMap map, int start, IReadOnlyList<int> goals, int limit)
    {
        _map = map;
        _start = start;
        _limit = limit;
        foreach (int goal in goals)
            if (map.CanWalk(goal)) _goals.Add(goal);
        if (!map.CanWalk(start) || _goals.Count == 0)
        {
            State = ArmyRouteSearchState.Blocked;
            return;
        }
        _cost[start] = 0;
        _open.Add(new Entry(start, 0, Estimate(start)));
    }

    internal int Step(int budget)
    {
        int used = 0;
        while (State == ArmyRouteSearchState.Pending && _open.Count > 0 && used < budget)
        {
            Entry entry = _open.Min;
            _open.Remove(entry);
            used++;
            if (_cost[entry.Tile] != entry.Cost) continue;
            if (!_map.CanWalk(entry.Tile))
            {
                State = ArmyRouteSearchState.Blocked;
                break;
            }
            if (_goals.Contains(entry.Tile))
            {
                Path = new List<int> { entry.Tile };
                while (Path[Path.Count - 1] != _start)
                    Path.Add(_parent[Path[Path.Count - 1]]);
                Path.Reverse();
                State = ArmyRouteSearchState.Ready;
                break;
            }
            if (++Expanded > _limit)
            {
                State = ArmyRouteSearchState.BudgetExceeded;
                break;
            }
            for (int direction = 0; direction < 4; direction++)
            {
                int next = _map.Neighbour(entry.Tile, direction);
                if (next < 0 || !_map.CanWalk(next)) continue;
                int cost = entry.Cost + 1;
                if (_cost.TryGetValue(next, out int old) && old <= cost) continue;
                _cost[next] = cost;
                _parent[next] = entry.Tile;
                _open.Add(new Entry(next, cost, cost + Estimate(next)));
            }
        }
        if (State == ArmyRouteSearchState.Pending && _open.Count == 0)
            State = ArmyRouteSearchState.Blocked;
        return used;
    }

    private int Estimate(int tile)
    {
        int distance = int.MaxValue;
        foreach (int goal in _goals)
            distance = Math.Min(distance, _map.Estimate(tile, goal));
        return distance;
    }

    internal bool Touches(int tile)
    {
        if (tile < 0) return false;
        if (_cost.ContainsKey(tile)) return true;
        for (int direction = 0; direction < 4; direction++)
            if (_cost.ContainsKey(_map.Neighbour(tile, direction))) return true;
        return false;
    }
}

/// <summary>有界真实步行距离与朝集合点的树路径。未覆盖的格子保持未知。</summary>
internal sealed class ArmyRouteField
{
    private readonly IArmyRouteMap _map;
    private readonly Dictionary<int, int> _distance = new Dictionary<int, int>();
    private readonly Dictionary<int, int> _next = new Dictionary<int, int>();
    private readonly Queue<int> _queue = new Queue<int>();
    private readonly HashSet<int> _blocked = new HashSet<int>();
    private readonly Dictionary<int, double> _travelCost = new Dictionary<int, double>();
    private readonly List<int> _travelChain = new List<int>();
    private double _travelRevision = double.NaN;
    private Func<int, double> _entryCost;
    internal readonly int Centre;
    internal readonly int Radius;
    internal bool IsComplete => _queue.Count == 0;
    internal IEnumerable<int> DiscoveredTiles => _distance.Keys;
    internal bool WasBlocked(int tile) => _blocked.Contains(tile);

    internal ArmyRouteField(IArmyRouteMap map, int centre, int radius, bool incremental = false)
    {
        _map = map;
        Centre = centre;
        Radius = radius;
        if (!map.CanWalk(centre)) { _blocked.Add(centre); return; }
        _distance[centre] = 0;
        _queue.Enqueue(centre);
        if (!incremental) Step(int.MaxValue);
    }

    internal int Step(int budget)
    {
        int used = 0;
        while (_queue.Count > 0 && used < budget)
        {
            int tile = _queue.Dequeue();
            used++;
            int distance = _distance[tile];
            if (distance >= Radius) continue;
            if (!_map.CanWalk(tile)) { _blocked.Add(tile); continue; }
            for (int direction = 0; direction < 4; direction++)
            {
                int next = _map.Neighbour(tile, direction);
                if (next < 0 || _distance.ContainsKey(next)) continue;
                if (!_map.CanWalk(next)) { _blocked.Add(next); continue; }
                _distance[next] = distance + 1;
                _next[next] = tile;
                _queue.Enqueue(next);
            }
        }
        return used;
    }

    internal bool TryDistance(int tile, out int distance) => _distance.TryGetValue(tile, out distance);

    /// <summary>
    /// 本轮沿父树核对实际通行并累积地格成本，共用尾路只检查一次。revision 必须在地形可能
    /// 变化的下一轮查询时更新；同一批查询须使用同一个 entryCost 委托。
    /// </summary>
    internal bool TryTravelCost(int from, double revision, Func<int, double> entryCost, out double cost)
    {
        cost = 0;
        if (_travelRevision != revision || _entryCost != entryCost)
        {
            _travelRevision = revision;
            _entryCost = entryCost;
            _travelCost.Clear();
            if (_distance.ContainsKey(Centre))
                _travelCost[Centre] = _map.CanWalk(Centre) ? 0 : double.PositiveInfinity;
        }
        if (!_distance.ContainsKey(from)) return false;
        _travelChain.Clear();
        int tile = from;
        while (!_travelCost.TryGetValue(tile, out cost))
        {
            _travelChain.Add(tile);
            if (!TryStepTowardCentre(tile, out int parent))
            { cost = double.PositiveInfinity; break; }
            tile = parent;
        }
        for (int index = _travelChain.Count - 1; index >= 0; index--)
        {
            int child = _travelChain[index];
            if (!double.IsInfinity(cost))
            {
                double step = entryCost(_next[child]);
                cost = step > 0 && !double.IsNaN(step) ? cost + step : double.PositiveInfinity;
            }
            _travelCost[child] = cost;
        }
        return !double.IsInfinity(cost) && !double.IsNaN(cost);
    }

    internal bool Touches(int tile)
    {
        if (tile < 0) return false;
        if (_distance.ContainsKey(tile)) return true;
        for (int direction = 0; direction < 4; direction++)
            if (_distance.ContainsKey(_map.Neighbour(tile, direction))) return true;
        return false;
    }

    /// <summary>沿已查实的父树计算可步行长度，是两点最短距离的保守上界。</summary>
    internal bool TryTreeDistance(int from, int to, out int distance)
    {
        distance = 0;
        if (!_distance.TryGetValue(from, out int fromDepth) ||
            !_distance.TryGetValue(to, out int toDepth) ||
            !_map.CanWalk(from) || !_map.CanWalk(to)) return false;
        int left = from;
        int right = to;
        while (left != right)
        {
            if (fromDepth > toDepth)
            {
                if (!TryStepTowardCentre(left, out left)) { distance = 0; return false; }
                fromDepth--;
            }
            else
            {
                if (!TryStepTowardCentre(right, out right)) { distance = 0; return false; }
                toDepth--;
            }
            distance++;
        }
        return true;
    }

    internal bool TryPath(int from, int stopDistance, List<int> result)
    {
        result.Clear();
        if (!_distance.TryGetValue(from, out int distance)) return false;
        int tile = from;
        if (!_map.CanWalk(tile)) return false;
        while (distance > stopDistance)
        {
            if (!TryStepTowardCentre(tile, out tile))
            {
                result.Clear();
                return false;
            }
            result.Add(tile);
            distance--;
        }
        return true;
    }

    internal bool TryPathTo(int from, int to, List<int> result, List<int> tail)
    {
        result.Clear();
        tail.Clear();
        if (!_distance.TryGetValue(from, out int leftDepth) || !_distance.TryGetValue(to, out int rightDepth))
            return false;
        while (from != to)
        {
            if (leftDepth > rightDepth)
            {
                if (!TryStepTowardCentre(from, out from)) return false;
                result.Add(from);
                leftDepth--;
            }
            else
            {
                tail.Add(to);
                if (!TryStepTowardCentre(to, out to)) return false;
                rightDepth--;
            }
        }
        for (int i = tail.Count - 1; i >= 0; i--) result.Add(tail[i]);
        return true;
    }

    private bool TryStepTowardCentre(int tile, out int next)
    {
        if (!_next.TryGetValue(tile, out next) || !_map.CanWalk(tile) || !_map.CanWalk(next))
            return false;
        for (int direction = 0; direction < 4; direction++)
            if (_map.Neighbour(tile, direction) == next) return true;
        return false;
    }
}
