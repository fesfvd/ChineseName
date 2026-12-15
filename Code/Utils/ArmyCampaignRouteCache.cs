using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Chinese_Name.utils;

internal enum CampaignRoad { Pending, Open, Blocked }

/// <summary>按实际起点推进反向路线树。地形版本使缓存失效，时钟只用于回收闲置目标。</summary>
internal sealed class ArmyCampaignRouteCache
{
    private sealed class Field
    {
        internal ArmyRouteField Tree;
        internal ArmyRouteField Previous;
        internal readonly HashSet<int> Requested = new();
        internal int WalkRevision;
        internal double Used;
    }

    private readonly IArmyRouteMap _map;
    private readonly Func<int, double> _entryCost;
    private readonly Dictionary<int, Field> _fields = new();
    private readonly List<int> _expired = new();
    private readonly List<Field> _work = new();
    private int _topologyRevision;
    private int _walkRevision;
    private int _cursor;
    private double _batch;

    internal ArmyCampaignRouteCache(IArmyRouteMap map, Func<int, double> entryCost)
    { _map = map; _entryCost = entryCost; }

    internal void BeginBatch(int topologyRevision, int walkRevision, double batch,
        IEnumerable<int> changedTiles = null)
    {
        if (_topologyRevision != topologyRevision)
        {
            // 有逐格变更事实时，旧路线仍逐段核验；远处改图不丢弃全部已知路线。
            // 只有缺少变更清单的调用方才按整版失效。
            if (changedTiles == null) _fields.Clear();
            _topologyRevision = topologyRevision;
        }
        _walkRevision = walkRevision;
        _batch = batch;
        if (changedTiles == null) return;
        foreach (int tile in changedTiles)
        {
            if (!_map.CanWalk(tile)) continue;
            foreach (Field field in _fields.Values)
                if (field.Tree.WasBlocked(tile)) Restart(field);
        }
    }

    internal int Step(double now, int budget, long deadline = long.MaxValue)
    {
        _expired.Clear();
        _work.Clear();
        foreach (var entry in _fields)
        {
            Field field = entry.Value;
            if (now - field.Used > 30) _expired.Add(entry.Key);
            else if (!field.Tree.IsComplete && field.Requested.Count > 0) _work.Add(field);
        }
        foreach (int key in _expired) _fields.Remove(key);
        int used = 0;
        int count = _work.Count;
        for (int i = 0; i < count && used < budget && Stopwatch.GetTimestamp() < deadline; i++)
        {
            Field field = _work[(_cursor + i) % count];
            used += field.Tree.Step(Math.Min(128, budget - used));
            field.Requested.RemoveWhere(tile => field.Tree.TryDistance(tile, out _));
            if (field.Tree.IsComplete || field.Requested.Count == 0) field.Previous = null;
        }
        if (count > 0) _cursor = (_cursor + 1) % count;
        return used;
    }

    private Field Read(int from, int target, double now)
    {
        if (!_fields.TryGetValue(target, out Field field))
        {
            field = new Field { Tree = new ArmyRouteField(_map, target, int.MaxValue, true),
                WalkRevision = _walkRevision };
            _fields.Add(target, field);
        }
        field.Used = now;
        if (!field.Tree.IsComplete && !field.Tree.TryDistance(from, out _)) field.Requested.Add(from);
        return field;
    }

    private void RetryChangedRoute(Field field, int from)
    {
        // 火情变化只重查受阻的父路；新开物理通路由拓扑版本统一失效。
        if (field.WalkRevision == _walkRevision ||
            !field.Tree.IsComplete && !field.Tree.TryDistance(from, out _)) return;
        Restart(field);
        field.Requested.Add(from);
    }

    private void Restart(Field field)
    {
        field.Previous = field.Tree;
        field.Tree = new ArmyRouteField(_map, field.Tree.Centre, int.MaxValue, true);
        field.WalkRevision = _walkRevision;
    }

    internal bool TryCost(int from, int target, double now, out double cost, out int distance)
        => ReadCost(from, target, now, out cost, out distance) == CampaignRoad.Open;

    internal CampaignRoad ReadCost(int from, int target, double now, out double cost, out int distance)
    {
        cost = 0; distance = 0;
        if (!_map.CanWalk(from) || !_map.CanWalk(target)) return CampaignRoad.Blocked;
        Field field = Read(from, target, now);
        if (field.Tree.TryTravelCost(from, _batch, _entryCost, out cost) &&
            field.Tree.TryDistance(from, out distance)) return CampaignRoad.Open;
        RetryChangedRoute(field, from);
        if (field.Previous != null && field.Previous.TryTravelCost(from, _batch, _entryCost, out cost) &&
            field.Previous.TryDistance(from, out distance)) return CampaignRoad.Open;
        return field.Tree.IsComplete || field.Tree.TryDistance(from, out _) ? CampaignRoad.Blocked : CampaignRoad.Pending;
    }

    internal bool TryPath(int from, int target, double now, List<int> path)
    {
        path.Clear();
        if (!_map.CanWalk(from) || !_map.CanWalk(target)) return false;
        Field field = Read(from, target, now);
        if (field.Tree.TryPath(from, 0, path)) return true;
        RetryChangedRoute(field, from);
        return field.Previous != null && field.Previous.TryPath(from, 0, path);
    }
}
