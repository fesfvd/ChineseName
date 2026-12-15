using System;
using System.Collections.Generic;
using ai.behaviours;
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name.lineage;

/// <summary>以真实地块四邻构图。仅支持普通陆地，查询不改原版寻路器。</summary>
internal sealed class ArmyRouteAdapter : IArmyRouteMap, IArmyPassMap
{
    private static readonly AccessTools.FieldRef<MapBox, WorldTile[]> Tiles =
        AccessTools.FieldRefAccess<MapBox, WorldTile[]>("tiles_list");
    private readonly WorldTile[] _tiles;
    private readonly MapBox _world;
    private readonly Dictionary<int, bool> _walkable = new();
    private bool _cacheWalkability;
    internal int TopologyRevision { get; private set; }
    internal int WalkRevision { get; private set; }
    internal int TileCount => _tiles.Length;
    internal readonly HashSet<int> ChangedTiles = new();

    internal ArmyRouteAdapter(MapBox world) { _world = world; _tiles = Tiles(world); }

    internal void BeginBatch() { _walkable.Clear(); _cacheWalkability = true; }
    internal void EndBatch() => _cacheWalkability = false;

    internal void TerrainChanged(WorldTile tile, bool topology)
    {
        _walkable.Clear();
        WalkRevision++;
        if (topology) TopologyRevision++;
        ChangedTiles.Add(tile.tile_id);
        // 原版邻墙限制作用于周围地格；墙拆除也须通知曾经受阻的路线。
        foreach (WorldTile neighbour in tile.neighboursAll) ChangedTiles.Add(neighbour.tile_id);
    }

    internal WorldTile Tile(int id) => id >= 0 && id < _tiles.Length ? _tiles[id] : null;

    public (int X, int Y) Position(int id) => (_tiles[id].x, _tiles[id].y);

    public int TileAt(int x, int y) => _world.GetTile(x, y)?.tile_id ?? -1;

    public bool CanWalk(int id)
    {
        if (_cacheWalkability && _walkable.TryGetValue(id, out bool cached)) return cached;
        WorldTile tile = Tile(id);
        bool result = tile?.Type != null && tile.Type.ground && !tile.Type.block &&
            !tile.Type.ocean && !tile.Type.lava && !tile.isOnFire() && !tile.hasWallsAround();
        if (_cacheWalkability) _walkable[id] = result;
        return result;
    }

    public int Neighbour(int id, int direction)
    {
        WorldTile tile = Tile(id);
        WorldTile[] adjacent = tile?.neighbours;
        return adjacent != null && direction < adjacent.Length ? adjacent[direction].tile_id : -1;
    }

    public bool CanTraverse(int id)
    {
        WorldTile tile = Tile(id);
        return tile?.Type != null && tile.Type.ground && !tile.Type.block && !tile.Type.ocean && !tile.Type.lava;
    }

    public int PassNeighbour(int id, int direction)
    {
        // 包含全部对角边；邻墙限制可能随建筑变化，不能把临时限行当物理关口。
        WorldTile[] adjacent = Tile(id)?.neighboursAll;
        return adjacent != null && direction >= 0 && direction < adjacent.Length ? adjacent[direction].tile_id : -1;
    }

    public int Estimate(int from, int to)
    {
        WorldTile first = Tile(from);
        WorldTile second = Tile(to);
        return Math.Abs(first.x - second.x) + Math.Abs(first.y - second.y);
    }

    internal bool Supports(Actor actor) =>
        actor != null && actor.current_tile != null && !ArmyOrderAccess.IsFlying(actor) &&
        !actor.isWaterCreature() && !actor.asset.is_boat && !actor.isInsideSomething() &&
        CanWalk(actor.current_tile.tile_id);
}

/// <summary>Publicized 只用于编译，运行时通过缓存委托调用真实的 internal 方法。</summary>
internal static class ArmyOrderAccess
{
    // Keep optional diagnostic bindings out of the movement controller's initialization.
    internal static class LiveActor
    {
        private static readonly AccessTools.FieldRef<Actor, AiSystemActor> Ai =
            AccessTools.FieldRefAccess<Actor, AiSystemActor>("ai");
        private static readonly AccessTools.FieldRef<AiSystem<Actor, ActorJob, BehaviourTaskActor,
            BehaviourActionActor, BehaviourActorCondition>, BehaviourTaskActor> Task =
            AccessTools.FieldRefAccess<AiSystem<Actor, ActorJob, BehaviourTaskActor,
                BehaviourActionActor, BehaviourActorCondition>, BehaviourTaskActor>("task");
        private static readonly AccessTools.FieldRef<AiSystem<Actor, ActorJob, BehaviourTaskActor,
            BehaviourActionActor, BehaviourActorCondition>, BehaviourActionActor> Action =
            AccessTools.FieldRefAccess<AiSystem<Actor, ActorJob, BehaviourTaskActor,
                BehaviourActionActor, BehaviourActorCondition>, BehaviourActionActor>("action");
        private static readonly AccessTools.FieldRef<Actor, WorldTile> TileTarget =
            AccessTools.FieldRefAccess<Actor, WorldTile>("tile_target");
        private static readonly AccessTools.FieldRef<Actor, WorldTile> BehaviourTarget =
            AccessTools.FieldRefAccess<Actor, WorldTile>("beh_tile_target");

        internal static object ReadCaptain(Actor captain)
        {
            if (captain == null) return null;
            var state = Read(captain);
            return new
            {
                actorId = captain.getID(), tile = captain.current_tile?.tile_id,
                task = state.TaskId, action = state.ActionName, moving = captain.is_moving,
                behaviourTarget = BehaviourTarget(captain)?.tile_id, tileTarget = state.TargetTile
            };
        }

        internal static float ReadTaskSpeed(Actor actor)
        {
            AiSystemActor ai = Ai(actor);
            return ai == null ? 1f : Task(ai)?.speed_multiplier ?? 1f;
        }

        internal static (string TaskId, string ActionName, int? TargetTile) Read(Actor actor)
        {
            AiSystemActor ai = Ai(actor);
            return (ai == null ? null : Task(ai)?.id,
                ai == null ? null : Action(ai)?.GetType().Name, TileTarget(actor)?.tile_id);
        }
    }

    private static readonly AccessTools.FieldRef<Actor, ActorData> ActorData =
        AccessTools.FieldRefAccess<Actor, ActorData>("data");
    private static readonly AccessTools.FieldRef<Actor, bool> AttackTarget =
        AccessTools.FieldRefAccess<Actor, bool>("has_attack_target");
    private static readonly AccessTools.FieldRef<City, Kingdom> Kingdom =
        AccessTools.FieldRefAccess<City, Kingdom>("kingdom");
    private static readonly AccessTools.FieldRef<City, City> AttackCity =
        AccessTools.FieldRefAccess<City, City>("target_attack_city");
    private static readonly AccessTools.FieldRef<City, TileZone> AttackZone =
        AccessTools.FieldRefAccess<City, TileZone>("target_attack_zone");
    internal static ActorData Data(Actor actor) => actor == null ? null : ActorData(actor);
    internal static bool Fighting(Actor actor) => actor != null && AttackTarget(actor);
    internal static Kingdom CityKingdom(City city) => city == null ? null : Kingdom(city);
    internal static City TargetCity(City city) => city == null ? null : AttackCity(city);
    internal static TileZone TargetZone(City city) => city == null ? null : AttackZone(city);
    internal static readonly Func<Actor, bool> IsFlying =
        AccessTools.MethodDelegate<Func<Actor, bool>>(AccessTools.Method(typeof(Actor), "isFlying"));
    internal static readonly Func<MapBox, bool> IsPaused =
        AccessTools.MethodDelegate<Func<MapBox, bool>>(AccessTools.Method(typeof(MapBox), "isPaused"));
    internal static readonly Func<BaseSimObject, string, bool> HasStatus =
        AccessTools.MethodDelegate<Func<BaseSimObject, string, bool>>(
            AccessTools.Method(typeof(BaseSimObject), "hasStatus", new[] { typeof(string) }));
}
