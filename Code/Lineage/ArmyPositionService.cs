using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Chinese_Name.lineage;

/// <summary>军旗和军志共用的当前位置，缺任时保持一个主力代表。</summary>
internal static class ArmyPositionService
{
    private const int CellSize = 8;
    private const float RefreshInterval = .5f;
    private static readonly ConditionalWeakTable<Army, Placement> Placements = new();
    private static readonly Func<Actor, bool> IsInMagnet =
        AccessTools.MethodDelegate<Func<Actor, bool>>(AccessTools.Method(typeof(Actor), "isInMagnet"));
    private static readonly AccessTools.FieldRef<MapBox, MapStats> MapStatistics =
        AccessTools.FieldRefAccess<MapBox, MapStats>(AccessTools.Field(typeof(MapBox), "map_stats"));

    private sealed class Placement
    {
        internal MapBox World;
        internal MapStats Map;
        internal ArmyData Data;
        internal Actor Representative;
        internal ActorData RepresentativeData;
        internal float NextRefresh;
        internal int Frame = -1;
        internal readonly Dictionary<Vector2Int, int> CellCounts = new();
        internal readonly List<Actor> Candidates = new();
    }

    internal static Actor Resolve(Army army)
    {
        MapBox world = World.world;
        if (world == null || army?.data == null || !army.isAlive()) return null;
        Actor captain = army.getCaptain();
        Kingdom kingdom = ArmyAffiliationService.ReadKingdom(army);
        if (kingdom == null) return null;
        // 保留原版拖动都尉时隐藏军旗的行为，军志同时暂停定位。
        if (CanLocate(captain, army, kingdom)) return IsInMagnet(captain) ? null : captain;

        MapStats map = MapStatistics(world);
        Placement placement = Placements.GetValue(army, _ => new Placement());
        if (placement.World != world || placement.Map != map || placement.Data != army.data)
        {
            placement.World = world;
            placement.Map = map;
            placement.Data = army.data;
            placement.Representative = null;
            placement.RepresentativeData = null;
            placement.NextRefresh = 0f;
            placement.Frame = -1;
        }

        Actor previous = placement.Representative;
        bool valid = previous != null && previous.data == placement.RepresentativeData &&
            CanLocate(previous, army, kingdom) && !IsInMagnet(previous);
        float now = Time.unscaledTime;
        if (placement.Frame == Time.frameCount ||
            now < placement.NextRefresh && (valid || previous == null)) return valid ? previous : null;

        placement.Frame = Time.frameCount;
        placement.NextRefresh = now + RefreshInterval;
        Actor chosen = ChooseRepresentative(army, kingdom, valid ? previous : null, placement);
        placement.Representative = chosen;
        placement.RepresentativeData = chosen?.data;
        return chosen;
    }

    private static bool CanLocate(Actor actor, Army army, Kingdom kingdom) =>
        actor?.data != null && actor.isAlive() && actor.army == army &&
        actor.kingdom == kingdom && actor.current_tile?.zone != null;

    private static Actor ChooseRepresentative(Army army, Kingdom kingdom, Actor previous, Placement placement)
    {
        var counts = placement.CellCounts;
        var candidates = placement.Candidates;
        try
        {
            foreach (Actor actor in ArmyHistoryService.ActiveMembers(army))
            {
                if (actor.kingdom != kingdom || actor.current_tile?.zone == null || IsInMagnet(actor)) continue;
                Vector2Int cell = Cell(actor);
                counts.TryGetValue(cell, out int count);
                counts[cell] = count + 1;
                candidates.Add(actor);
            }
            if (candidates.Count == 0) return null;

            // 比较相邻格的总兵力，避免部队恰好跨过格边界时被切成两群。
            Vector2Int previousCell = previous == null ? default : Cell(previous);
            Vector2Int mainCell = default;
            int mainCount = 0;
            foreach (Vector2Int cell in counts.Keys)
            {
                int count = 0;
                for (int y = -1; y <= 1; y++)
                    for (int x = -1; x <= 1; x++)
                        if (counts.TryGetValue(cell + new Vector2Int(x, y), out int nearby)) count += nearby;
                if (count < mainCount || count == mainCount &&
                    !PreferCell(cell, mainCell, previous, previousCell)) continue;
                mainCell = cell;
                mainCount = count;
            }

            if (previous != null && IsNear(previousCell, mainCell)) return previous;
            Vector2 centre = Vector2.zero;
            foreach (Actor actor in candidates)
                if (IsNear(Cell(actor), mainCell)) centre += actor.current_position;
            centre /= mainCount;

            Actor best = null;
            float bestDistance = float.PositiveInfinity;
            foreach (Actor actor in candidates)
            {
                if (!IsNear(Cell(actor), mainCell)) continue;
                float distance = (actor.current_position - centre).sqrMagnitude;
                if (best != null && (distance > bestDistance ||
                    distance == bestDistance && actor.getID() >= best.getID())) continue;
                best = actor;
                bestDistance = distance;
            }
            return best;
        }
        finally
        {
            counts.Clear();
            candidates.Clear();
        }
    }

    private static bool PreferCell(Vector2Int cell, Vector2Int best, Actor previous, Vector2Int previousCell)
    {
        if (previous != null && IsNear(cell, previousCell) != IsNear(best, previousCell))
            return IsNear(cell, previousCell);
        return cell.y < best.y || cell.y == best.y && cell.x < best.x;
    }

    private static bool IsNear(Vector2Int a, Vector2Int b) =>
        Math.Abs(a.x - b.x) <= 1 && Math.Abs(a.y - b.y) <= 1;

    private static Vector2Int Cell(Actor actor) =>
        new(actor.current_tile.x / CellSize, actor.current_tile.y / CellSize);
}
