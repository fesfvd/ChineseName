using System;
using System.Collections.Generic;
using Chinese_Name.utils;
using EpPathFinding.cs;
using HarmonyLib;

namespace Chinese_Name.lineage;

/// <summary>原版接纳、房屋和真实完整路线的适配；事前整户检查，异常整户归还。</summary>
internal static class ClanMigrationHousing
{
    private sealed class Place
    {
        internal Actor Actor;
        internal Building Home;
        internal Building PriorHome;
        internal WorldTile Destination;
        internal List<WorldTile> Path;
    }

    private static List<Place> Plan(List<Actor> family, City source, City target)
    {
        if (family == null || family.Count == 0 || source?.data == null || target?.data == null || source == target ||
            source.kingdom == null || source.kingdom != target.kingdom || target.isRekt() || target.isGettingCaptured()) return null;
        var homes = new List<Building>();
        int capacity = 0, population = 0;
        foreach (Actor actor in target.units) if (actor?.data != null && actor.isAlive() && actor.city == target) population++;
        foreach (Building building in target.buildings)
        {
            if (building == null || !building.isUsable() || building.isUnderConstruction() || !building.asset.hasHousingSlots()) continue;
            capacity += building.asset.housing_slots;
            for (int slot = building.countResidents(); slot < building.asset.housing_slots && homes.Count < family.Count; slot++) homes.Add(building);
        }
        if (capacity - population < family.Count || homes.Count < family.Count) return null;
        var plan = new List<Place>();
        foreach (Actor actor in family)
        {
            if (actor?.data == null || actor.city != source || actor.kingdom != source.kingdom ||
                ClanBranchMigration.Protected(actor) || !target.isPossibleToJoin(actor)) return null;
            Building home = homes[plan.Count];
            List<WorldTile> path = Route(actor, home.current_tile);
            if (path == null) return null;
            plan.Add(new Place { Actor = actor, Home = home, PriorHome = actor.getHomeBuilding(),
                Destination = home.current_tile, Path = path });
        }
        return plan;
    }

    internal static bool Move(List<Actor> family, City source, City target) => Move(family, source, target, out _);

    internal static bool Move(List<Actor> family, City source, City target, out bool planned)
    {
        List<Place> plan = Plan(family, source, target);
        planned = plan != null;
        return planned && Commit(plan, source, target);
    }

    internal static bool JoinFamily(Actor chief, Actor relative)
    {
        City target = relative.city;
        if (chief.kingdom == null || chief.kingdom != target.kingdom || target.isGettingCaptured() ||
            !target.isWelcomedToJoin(chief)) return false;
        Building home = relative.getHomeBuilding();
        if (home == null || !home.isUsable() || home.isUnderConstruction() || !home.asset.hasHousingSlots() ||
            home.countResidents() >= home.asset.housing_slots) home = null;
        WorldTile destination = home?.current_tile ?? target.getTile();
        List<WorldTile> path = Route(chief, destination);
        if (path == null) return false;
        return Commit(new List<Place> { new Place { Actor = chief, Home = home, PriorHome = chief.getHomeBuilding(),
            Destination = destination, Path = path } }, chief.city, target);
    }

    private static bool Commit(List<Place> plan, City source, City target)
    {
        bool success = false;
        ClanBranchMigration.ApplyHousehold(() =>
        {
            try
            {
                foreach (Place place in plan) place.Actor.joinCity(target);
                foreach (Place place in plan)
                    if (place.Actor.city != target || place.Actor.kingdom != target.kingdom)
                        throw new InvalidOperationException("迁户未被原版接纳");
                foreach (Place place in plan)
                {
                    Building old = place.PriorHome;
                    if (old != null) old.residents.Remove(place.Actor.getID());
                    if (place.Home == null) place.Actor.clearHomeBuilding();
                    else place.Actor.setHomeBuilding(place.Home);
                    // 设置已经核实的路线也属于整户事务。
                    AccessTools.Method(typeof(Actor), "clearOldPath").Invoke(place.Actor, null);
                    ((List<WorldTile>)AccessTools.Field(typeof(Actor), "current_path").GetValue(place.Actor)).AddRange(place.Path);
                    AccessTools.Method(typeof(Actor), "setTileTarget").Invoke(place.Actor, new object[] { place.Destination });
                }
                success = true;
            }
            catch (Exception e)
            {
                for (int i = plan.Count - 1; i >= 0; i--)
                {
                    Place place = plan[i];
                    if (place.Actor.city != source) place.Actor.joinCity(source);
                    place.Home?.residents.Remove(place.Actor.getID());
                    place.Actor.clearHomeBuilding();
                    if (place.PriorHome != null)
                    {
                        place.PriorHome.residents.Remove(place.Actor.getID());
                        place.Actor.setHomeBuilding(place.PriorHome);
                    }
                    AccessTools.Method(typeof(Actor), "clearOldPath").Invoke(place.Actor, null);
                }
                ModClass.LogWarning("[CN_Lineage] 迁户整户退回：" + e.Message);
            }
        });
        if (!success) return false;
        using var observation = ClanResidenceService.Batch();
        foreach (Place place in plan)
        {
            ClanResidenceService.Changed(place.Actor.clan, source);
            ClanResidenceService.Changed(place.Actor.clan, target);
        }
        return true;
    }

    private static List<WorldTile> Route(Actor actor, WorldTile target)
    {
        WorldTile from = actor.current_tile;
        if (from == null || target == null) return null;
        if (actor.isFlying()) return new List<WorldTile> { target };
        var grid = (BaseGrid)AccessTools.Field(typeof(MapBox), "_search_grid_ground").GetValue(World.world);
        if (grid == null) return null;
        var parameter = new AStarParam();
        bool water = actor.isWaterCreature();
        Set(parameter, "ground", !water || actor.asset.force_land_creature || !actor.isInWater());
        Set(parameter, "ocean", water || actor.isInLiquid());
        Set(parameter, "lava", actor.isImmuneToFire());
        Set(parameter, "fire", actor.isImmuneToFire());
        Set(parameter, "weight", 1f);
        parameter.DiagonalMovement = DiagonalMovement.Always;
        parameter.SetHeuristic(HeuristicMode.MANHATTAN);
        parameter.Reset(new GridPos(from.pos.x, from.pos.y), new GridPos(target.pos.x, target.pos.y), grid);
        var path = new List<WorldTile>();
        AStarFinder.FindPath(parameter, path);
        if (path.Count == 0 || path[path.Count - 1] != target || path[0] != from) return null;
        for (int i = 1; i < path.Count; i++)
            if (Math.Abs(path[i].pos.x - path[i - 1].pos.x) > 1 || Math.Abs(path[i].pos.y - path[i - 1].pos.y) > 1) return null;
        return path;
    }

    private static void Set(AStarParam parameter, string name, object value) => AccessTools.Field(typeof(AStarParam), name).SetValue(parameter, value);
}
