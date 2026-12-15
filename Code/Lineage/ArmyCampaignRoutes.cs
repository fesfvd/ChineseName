using System;
using System.Collections.Generic;
using Chinese_Name.utils;

namespace Chinese_Name.lineage;

/// <summary>主线程分帧读取陆路。未知通路等待计算；查询不触碰人物的原版路径。</summary>
internal sealed class ArmyCampaignRoutes
{
    private readonly ArmyRouteAdapter _map;
    private readonly ArmyCampaignRouteCache _cache;
    private readonly List<int> _path = new();

    internal ArmyCampaignRoutes(ArmyRouteAdapter map)
    { _map = map; _cache = new ArmyCampaignRouteCache(map, EntryCost); }

    internal void BeginBatch(double batch)
    {
        _cache.BeginBatch(_map.TopologyRevision, _map.WalkRevision, batch, _map.ChangedTiles);
        _map.ChangedTiles.Clear();
    }

    internal int Step(double now, int budget, long deadline) => _cache.Step(now, budget, deadline);

    internal bool TryPath(WorldTile from, WorldTile to, double now, out List<int> path)
    {
        path = null;
        if (from == null || to == null || !_cache.TryPath(from.tile_id, to.tile_id, now, _path)) return false;
        path = new List<int>(_path.Count + 1) { from.tile_id };
        path.AddRange(_path);
        return true;
    }

    internal bool TryTravelTime(WorldTile from, WorldTile to, double speed, double now, out double seconds)
        => Travel(from, to, speed, now, out seconds) == CampaignRoad.Open;

    internal CampaignRoad Travel(WorldTile from, WorldTile to, double speed, double now, out double seconds)
    {
        seconds = 0;
        if (from == null || to == null || speed <= 0 || double.IsNaN(speed) || double.IsInfinity(speed) ||
            from.region?.island == null || from.region.island != to.region?.island) return CampaignRoad.Blocked;
        CampaignRoad state = _cache.ReadCost(from.tile_id, to.tile_id, now, out double cost, out _);
        if (state == CampaignRoad.Open) seconds = cost / speed;
        return state;
    }

    private double EntryCost(int tileId)
    {
        WorldTile tile = _map.Tile(tileId);
        double multiplier = tile.Type.walk_multiplier > 0 ? tile.Type.walk_multiplier : 1;
        return 1 / multiplier;
    }

    internal bool TryDistance(WorldTile from, WorldTile to, double now, out int distance)
    {
        distance = 0;
        return from != null && to != null &&
            _cache.TryCost(from.tile_id, to.tile_id, now, out _, out distance);
    }
}
