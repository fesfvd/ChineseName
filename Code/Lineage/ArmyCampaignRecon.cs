using System;
using System.Collections.Generic;
using System.Linq;

namespace Chinese_Name.lineage;

/// <summary>仅冻结驻军、巡行将士及完工哨塔视野内的外军。失联后不跟读其位置和属性。</summary>
internal sealed class ArmyCampaignRecon
{
    internal const double MemorySeconds = 15;
    internal sealed class Report
    {
        internal long Soldier;
        internal Kingdom Owner;
        internal ActorData Identity;
        internal WorldTile Tile;
        internal WorldTile PreviousTile;
        internal double Seen;
        internal double PreviousSeen;
        internal decimal Strength;
        internal double Speed;
        internal bool HasDirection => PreviousTile != null && Seen > PreviousSeen && Seen - PreviousSeen <= MemorySeconds;
    }

    private readonly Dictionary<Kingdom, Dictionary<long, Report>> _reports = new();
    private Dictionary<Kingdom, HashSet<(int X, int Y)>> _visible = new();

    internal bool Sees(Kingdom observer, WorldTile tile) => tile?.chunk is MapChunk chunk &&
        _visible.TryGetValue(observer, out var visible) && visible.Contains((chunk.x, chunk.y));

    internal IEnumerable<Report> Read(Kingdom observer, double now) =>
        _reports.TryGetValue(observer, out var reports)
            ? reports.Values.Where(report => now - report.Seen <= MemorySeconds)
            : Enumerable.Empty<Report>();

    internal void Sample(IReadOnlyList<Actor> soldiers, double now)
    {
        var chunks = new Dictionary<(int X, int Y), List<Actor>>();
        var observers = new Dictionary<Kingdom, HashSet<(int X, int Y)>>();
        foreach (Actor actor in soldiers)
        {
            MapChunk chunk = actor.current_tile?.chunk;
            if (chunk == null) continue;
            var key = (chunk.x, chunk.y);
            if (!chunks.TryGetValue(key, out var members)) chunks[key] = members = new List<Actor>();
            members.Add(actor);
            if (!observers.TryGetValue(actor.kingdom, out var visible))
                observers[actor.kingdom] = visible = new HashSet<(int, int)>();
            AddSight(visible, key);
        }
        // 哨塔和人物使用原版同一地图块索敌范围，和平时也可观测外军，外交仍由原入口决定。
        foreach (Kingdom owner in World.world.kingdoms)
        {
            foreach (City city in owner.getCities())
            foreach (Building building in city.buildings)
            {
                if (!building.isAlive() || building.isUnderConstruction() || !building.asset.tower) continue;
                MapChunk chunk = building.current_tile?.chunk;
                if (chunk == null) continue;
                if (!observers.TryGetValue(owner, out var visible))
                    observers[owner] = visible = new HashSet<(int, int)>();
                AddSight(visible, (chunk.x, chunk.y));
            }
        }
        foreach (var observer in observers)
        {
            if (!_reports.TryGetValue(observer.Key, out var reports))
                _reports[observer.Key] = reports = new Dictionary<long, Report>();
            foreach (long id in reports.Where(entry => now - entry.Value.Seen > MemorySeconds)
                         .Select(entry => entry.Key).ToArray()) reports.Remove(id);
            foreach (var chunk in observer.Value)
            {
                if (!chunks.TryGetValue(chunk, out var foreign)) continue;
                foreach (Actor actor in foreign)
                {
                    if (actor.kingdom == observer.Key || !ArmyCampaignService.TryPower(actor, out decimal strength)) continue;
                    reports.TryGetValue(actor.getID(), out Report old);
                    bool continuous = old?.Identity == actor.data && now > old.Seen && now - old.Seen <= 6;
                    // 原地停留不构成转向；在同一份记忆窗口内保留最后一次有据位移。
                    bool stationary = continuous && old.Tile == actor.current_tile;
                    reports[actor.getID()] = new Report
                    {
                        Soldier = actor.getID(), Identity = actor.data, Owner = actor.kingdom,
                        Tile = actor.current_tile, Seen = now,
                        PreviousTile = stationary ? old.PreviousTile : continuous ? old.Tile : null,
                        PreviousSeen = stationary ? old.PreviousSeen : continuous ? old.Seen : now,
                        Strength = strength, Speed = MovementSpeed(actor)
                    };
                }
            }
        }
        foreach (Kingdom owner in _reports.Keys.Where(owner => !observers.ContainsKey(owner)).ToArray())
            if (_reports[owner].Values.All(report => now - report.Seen > MemorySeconds)) _reports.Remove(owner);
        _visible = observers;
    }

    internal static double MovementSpeed(Actor actor) => Math.Max(1, actor.stats["speed"]) * .4 * SimGlobals.m.unit_speed_multiplier;

    private static void AddSight(HashSet<(int X, int Y)> visible, (int X, int Y) centre)
    {
        int range = SimGlobals.m.unit_chunk_sight_range;
        for (int x = -range; x <= range; x++)
        for (int y = -range; y <= range; y++) visible.Add((centre.X + x, centre.Y + y));
    }
}
