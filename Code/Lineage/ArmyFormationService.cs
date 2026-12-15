using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;
using UnityEngine;

namespace Chinese_Name.lineage;

internal static class ArmyFormationService
{
    internal const string LeaderTask = "warrior_army_leader_move_to_attack_target";
    internal const string FollowTask = "warrior_army_follow_leader";
    private const float SampleInterval = .25f;
    private const float QuietAfterCombat = 1f;
    private const double ObservationSeconds = 10d;

    private sealed class Formation
    {
        internal Army Army;
        internal Actor Captain;
        internal City Target;
        internal TileZone Zone;
        internal readonly List<Actor> Members = new();
        internal readonly HashSet<Actor> MemberSet = new();
        internal WorldTile MarchEndpoint;
        internal (int X, int Y) MarchDirection;
        internal int MarchColumns;
        internal readonly List<int> MarchSlots = new();
        internal readonly Dictionary<Actor, int> March = new();
        internal readonly Dictionary<Actor, int> Stations = new();
        internal readonly Dictionary<Actor, double> RetryWalk = new();
        internal double LastContact = double.NegativeInfinity;
        internal double Started = -1;
        internal double LastSeconds;
        internal int Arrived;
        internal int LastParticipants;
        internal int? AtTenSeconds;
        internal string Result;
        internal bool PendingRegroup;
        internal bool Active => Started >= 0;
    }

    private static readonly Dictionary<Army, Formation> Formations = new();
    // ActorManager reads render positions on worker threads after the simulation update.
    private static readonly ConcurrentDictionary<Actor, float> Standing = new();
    private static readonly List<Army> Removed = new();
    private static MapBox _world;
    private static ArmyRouteAdapter _map;
    private static double _nextSample;
    private static bool _enabled;

    internal static void Enable() => _enabled = true;

    internal static void ResetWorld()
    {
        Formations.Clear();
        Standing.Clear();
        Removed.Clear();
        _world = null;
        _map = null;
        _nextSample = 0;
    }

    internal static void Update(ArmyManager manager)
    {
        if (!_enabled || World.world == null ||
            !LineageLedger.WorldReady) return;
        if (_world != World.world)
        {
            ResetWorld();
            _world = World.world;
            _map = new ArmyRouteAdapter(_world);
        }
        MilitaryAiCompat.Refresh();
        if (!LineageRules.ARMY_FORMATION_ENABLED || LineageRules.ARMY_ORDERS_ENABLED ||
            !MilitaryAiCompat.CanControlMovement(out _))
        {
            Formations.Clear();
            Standing.Clear();
            return;
        }
        double now = _world.getCurWorldTime();
        if (now < _nextSample) return;
        _nextSample = now + SampleInterval;
        foreach (Army army in manager)
        {
            Formations.TryGetValue(army, out Formation formation);
            Refresh(army, formation, now);
        }
        foreach (var entry in Formations)
            if (!entry.Key.isAlive() || entry.Key.isRekt()) Removed.Add(entry.Key);
        foreach (Army army in Removed) Remove(army, Formations[army], now);
        Removed.Clear();
    }

    private static void Refresh(Army army, Formation formation, double now)
    {
        Actor captain = army.getCaptain();
        ArmyCampaignService.Order order = null;
        bool assigned = captain != null && ArmyCampaignService.TryGet(captain, out order);
        TileZone zone = captain == null ? null : ArmyCampaignService.TargetZone(captain);
        WorldTile landing = assigned ? order.Landing : zone?.centerTile;
        City target = zone?.city;
        if (!army.isAlive() || army.isRekt() || army.isLocked() || captain?.army != army ||
            !captain.isAlive() || !_map.Supports(captain) || ArmyCampaignService.IsPlayerDirected(captain) ||
            !assigned && (target == null || !target.isAlive()) || landing == null ||
            !captain.current_tile.isSameIsland(landing) ||
            !assigned && !HasLandWar(captain.kingdom, ArmyOrderAccess.CityKingdom(target)))
        {
            if (formation != null) Remove(army, formation, now);
            return;
        }
        if (formation == null || formation.Captain != captain)
        {
            if (formation != null) Remove(army, formation, now);
            formation = new Formation { Army = army, Captain = captain, Target = target };
            if (assigned && ArmyCampaignService.IsReviewPending(army))
            {
                formation.PendingRegroup = true;
                formation.LastContact = now;
            }
            Formations.Add(army, formation);
        }
        else if (formation.Target != target || formation.Zone != zone)
        {
            // 同一都尉改领新目标时，行军队列重算，接敌记录和就地整队仍属于这支军。
            ClearMarch(formation);
            formation.Target = target;
        }
        formation.Zone = zone;
        int nearby = 0, fighting = 0;
        bool rosterChanged = formation.Members.RemoveAll(member =>
        {
            if (IsMember(formation, member)) return false;
            formation.MemberSet.Remove(member);
            return true;
        }) != 0;
        foreach (Actor member in army.units)
        {
            if (!IsMember(formation, member) || member == captain) continue;
            if (ArmyCampaignService.IsPlayerDirected(member))
            {
                Remove(army, formation, now);
                return;
            }
            if (!formation.Active && (!assigned || order.Participants.ContainsKey(member)) && formation.MemberSet.Add(member))
            {
                formation.Members.Add(member);
                rosterChanged = true;
            }
            if ((member.current_position - captain.current_position).sqrMagnitude > 144f) continue;
            nearby++;
            if (InCombat(member)) fighting++;
        }
        if (rosterChanged || captain.current_path.Count == 0 || !captain.isTask(LeaderTask))
            ClearMarch(formation);
        if (InCombat(captain) || fighting >= Math.Max(2, (nearby + 3) / 4)) Contact(formation, now);
        else AdvanceRegroup(formation, now);
    }

    private static bool HasLandWar(Kingdom kingdom, Kingdom target)
    {
        if (kingdom == null || target == null || !kingdom.isEnemy(target)) return false;
        bool ordinary = false;
        foreach (War war in kingdom.getWars(false))
        {
            if (war.hasEnded() || !war.isInWarWith(kingdom, target)) continue;
            if (ImperialSystem.IsOrthodoxWar(war) || RestorationUnionSystem.HasWarPurpose(war, kingdom, target))
                return false;
            WarTypeAsset type = war.getAsset();
            ordinary |= type == WarTypeLibrary.normal || type == WarTypeLibrary.whisper_of_war;
        }
        return ordinary;
    }

    private static bool IsMember(Formation formation, Actor actor) => actor != null && actor.isAlive() &&
        actor.army == formation.Army && actor.kingdom == formation.Captain.kingdom && actor.isWarrior();

    private static bool InCombat(Actor actor) => actor.isFighting() || actor.isTask("fighting");

    internal static void CaptainContact(Actor actor)
    {
        if (actor.army != null && Formations.TryGetValue(actor.army, out Formation formation) &&
            formation.Captain == actor && InCombat(actor)) Contact(formation, _world.getCurWorldTime());
    }

    private static void Contact(Formation formation, double now)
    {
        ArmyCampaignService.Contact(formation.Army, now);
        if (formation.Active) Finish(formation, now, "contact");
        if (!formation.PendingRegroup)
        {
            ClearMarch(formation);
            Actor captain = formation.Captain;
            if (!InCombat(captain) && captain.isTask(LeaderTask) && captain.is_moving) captain.stopMovement();
        }
        formation.PendingRegroup = true;
        formation.LastContact = now;
    }

    private static void UpdateMarch(Formation formation)
    {
        Actor captain = formation.Captain;
        List<WorldTile> path = captain.current_path;
        if (!captain.isTask(LeaderTask) || InCombat(captain) || path.Count == 0)
        {
            ClearMarch(formation);
            return;
        }
        WorldTile endpoint = path[path.Count - 1];
        WorldTile approach = path.Count > 1 ? path[path.Count - 2] : captain.current_tile;
        var direction = ArmyFormationCore.MarchDirection(endpoint.x - approach.x, endpoint.y - approach.y);
        if (formation.MarchEndpoint == endpoint && formation.MarchDirection == direction) return;
        formation.MarchEndpoint = endpoint;
        formation.MarchDirection = direction;
        formation.MarchColumns = ArmyFormationCore.PlanMarch(_map, endpoint.tile_id, direction,
            formation.Members.Count, formation.MarchSlots);
        formation.March.Clear();
        for (int i = 0; i < formation.MarchSlots.Count; i++)
            formation.March[formation.Members[i]] = formation.MarchSlots[i];
    }

    private static void ClearMarch(Formation formation)
    {
        formation.MarchEndpoint = null;
        formation.MarchColumns = 0;
        formation.MarchSlots.Clear();
        formation.March.Clear();
    }

    private static bool Get(Actor actor, out Formation formation)
    {
        formation = null;
        return actor.army != null && _world == World.world && LineageRules.ARMY_FORMATION_ENABLED &&
            !LineageRules.ARMY_ORDERS_ENABLED &&
            MilitaryAiCompat.CanControlMovement(out _) && Formations.TryGetValue(actor.army, out formation) &&
            actor.army.getCaptain() == formation.Captain &&
            ArmyCampaignService.TargetZone(formation.Captain) == formation.Zone &&
            (ArmyCampaignService.TryGet(formation.Captain, out _) ||
                formation.Target != null && ArmyOrderAccess.CityKingdom(formation.Target) is Kingdom target && formation.Captain.kingdom != null &&
                formation.Captain.kingdom.isEnemy(target)) &&
            IsMember(formation, actor) && !ArmyCampaignService.IsPlayerDirected(actor) && !InCombat(actor);
    }

    internal static WorldTile FollowDestination(Actor actor)
    {
        if (!Get(actor, out Formation formation) || !_map.Supports(actor)) return null;
        if (formation.Active) return actor.isHungry() ? null : Station(formation, actor);
        if (formation.PendingRegroup) return null;
        UpdateMarch(formation);
        if (!formation.March.TryGetValue(actor, out int id) || !_map.CanWalk(id) ||
            !ArmyFormationCore.MarchDistanceEnough(_map, actor.current_tile.tile_id,
                formation.MarchEndpoint.tile_id, id))
            return null;
        WorldTile tile = _map.Tile(id);
        if (!actor.current_tile.isSameIsland(tile)) return null;
        return tile;
    }

    internal static bool HoldCaptain(Actor actor)
    {
        if (!Get(actor, out Formation formation) || formation.Captain != actor) return false;
        AdvanceRegroup(formation, _world.getCurWorldTime());
        return formation.Active || formation.PendingRegroup;
    }

    private static void AdvanceRegroup(Formation formation, double now)
    {
        if (!formation.Active && formation.PendingRegroup && now - formation.LastContact >= QuietAfterCombat)
            StartRegroup(formation, now);
        if (formation.Active) RefreshStations(formation, now);
    }

    internal static bool Regrouping(Army army) => Formations.TryGetValue(army, out Formation formation) &&
        (formation.PendingRegroup || formation.Active);

    internal static bool ReviewReady(Army army) => Formations.TryGetValue(army, out Formation formation) &&
        !formation.PendingRegroup && !formation.Active && formation.Result == "ready";

    private static void StartRegroup(Formation formation, double now)
    {
        formation.PendingRegroup = false;
        formation.Started = now;
        formation.AtTenSeconds = null;
        formation.Arrived = 0;
        formation.Result = "assembling";
        bool assigned = ArmyCampaignService.TryGet(formation.Captain, out _);
        formation.Members.RemoveAll(member => !CanAssemble(formation, member, assigned));
        formation.MemberSet.IntersectWith(formation.Members);
        if (formation.Members.Count == 0)
        {
            Finish(formation, now, "ready");
            return;
        }
        if (!AssignStations(formation))
        {
            Finish(formation, now, "no-reachable-formation");
            return;
        }
        foreach (Actor member in formation.Members)
        {
            // Replace an outstanding march destination once. Other tasks remain with vanilla AI.
            if (!member.isTask(FollowTask) || InCombat(member)) continue;
            member.stopMovement();
            member.clearWait();
            member.setTask(FollowTask, false, false, false);
        }
    }

    private static bool CanAssemble(Formation formation, Actor member, bool assigned) => IsMember(formation, member) &&
        _map.Supports(member) && member.current_tile.isSameIsland(formation.Captain.current_tile) &&
        member.city != null && (assigned ? ArmyCampaignService.TryGet(member, out _) : member.city.hasAttackZoneOrder());

    private static bool AssignStations(Formation formation)
    {
        int centre = Toolbox.getTileAt(formation.Captain.current_position.x, formation.Captain.current_position.y).tile_id;
        int facing = ArmyCampaignService.TryGet(formation.Captain, out var order)
            ? order.Landing.tile_id : formation.Zone.centerTile.tile_id;
        if (!_map.CanWalk(centre)) return false;
        List<int> slots = ArmyFormation.Place(_map, centre, facing, formation.Members.Count);
        if (slots.Contains(centre) || new HashSet<int>(slots).Count != formation.Members.Count) return false;
        // Keep assignments that remain valid when an obstruction removes one station.
        var available = new HashSet<int>(slots);
        foreach (Actor member in formation.Members)
        {
            if (formation.Stations.TryGetValue(member, out int previous) && available.Remove(previous)) continue;
            int best = -1;
            float bestDistance = float.PositiveInfinity;
            foreach (int slot in slots)
            {
                if (!available.Contains(slot)) continue;
                float distance = (member.current_position - (Vector2)_map.Tile(slot).posV3).sqrMagnitude;
                if (distance >= bestDistance) continue;
                best = slot;
                bestDistance = distance;
            }
            if (best < 0) return false;
            formation.Stations[member] = best;
            formation.RetryWalk.Remove(member);
            available.Remove(best);
        }
        return true;
    }

    private static void RefreshStations(Formation formation, double now)
    {
        bool obstructed = false;
        int arrived = 0;
        foreach (Actor member in formation.Members)
        {
            if (member.current_tile != null && !member.isInsideSomething() &&
                !member.current_tile.isSameIsland(formation.Captain.current_tile))
            {
                Finish(formation, now, "land-connection-lost");
                return;
            }
            WorldTile slot = Station(formation, member);
            if (slot == null) { obstructed = true; continue; }
            if (AtStation(member, slot))
            {
                arrived++;
                Standing.TryAdd(member, (member.getID() % 97) / 97f);
            }
            else Standing.TryRemove(member, out _);
        }
        if (obstructed)
        {
            if (!AssignStations(formation)) Finish(formation, now, "stations-obstructed");
            return;
        }
        formation.Arrived = arrived;
        if (now - formation.Started >= ObservationSeconds && !formation.AtTenSeconds.HasValue)
            formation.AtTenSeconds = arrived;
        if (ArmyFormationCore.Ready(arrived, formation.Members.Count)) Finish(formation, now, "ready");
    }

    private static WorldTile Station(Formation formation, Actor actor) =>
        formation.Stations.TryGetValue(actor, out int id) && _map.CanWalk(id) ? _map.Tile(id) : null;

    private static bool AtStation(Actor actor, WorldTile slot) => !InCombat(actor) && !actor.isInsideSomething() &&
        ArmyFormationCore.AtSlot(actor.current_position.x, actor.current_position.y, slot.posV3.x, slot.posV3.y, actor.is_moving);

    internal static bool TryStation(Actor actor, out WorldTile slot, out bool atStation)
    {
        slot = null;
        atStation = false;
        if (!Get(actor, out Formation formation) || !formation.Active || actor.isHungry() ||
            (slot = Station(formation, actor)) == null) return false;
        atStation = AtStation(actor, slot);
        return true;
    }

    internal static bool CanRetryWalk(Actor actor)
    {
        Formation formation = Formations[actor.army];
        double now = _world.getCurWorldTime();
        if (formation.RetryWalk.TryGetValue(actor, out double next) && now < next) return false;
        formation.RetryWalk[actor] = now + 1d;
        return true;
    }

    internal static float IdleOffset(Actor actor)
    {
        if (Standing.IsEmpty || actor.is_moving || InCombat(actor) || !Standing.TryGetValue(actor, out float phase))
            return 0f;
        float turn = Mathf.Repeat(AnimationHelper.getTime() * .65f + phase, 1f);
        return turn < .22f ? Mathf.Sin(turn / .22f * Mathf.PI) * .12f : 0f;
    }

    private static void Finish(Formation formation, double now, string reason)
    {
        if (formation.Active)
        {
            formation.LastSeconds = now - formation.Started;
            formation.LastParticipants = formation.Members.Count;
        }
        formation.Started = -1d;
        formation.Result = reason;
        foreach (Actor member in formation.Stations.Keys) Standing.TryRemove(member, out _);
        formation.Stations.Clear();
        formation.RetryWalk.Clear();
    }

    private static void Remove(Army army, Formation formation, double now)
    {
        Finish(formation, now, "command-ended");
        Formations.Remove(army);
    }

    internal static object Read(Army army)
    {
        if (!Formations.TryGetValue(army, out Formation formation)) return null;
        return new
        {
            captainId = formation.Captain.getID(), targetCityId = formation.Target?.getID(),
            stage = formation.Active ? "regroup" : formation.PendingRegroup ? "contact" : "march",
            marchEndpointTile = formation.MarchEndpoint?.tile_id, marchColumns = formation.MarchColumns,
            assignedMarchSlots = formation.March.Count,
            participants = formation.Members.Count, arrived = formation.Arrived, atTenSeconds = formation.AtTenSeconds,
            lastParticipants = formation.LastParticipants,
            elapsed = formation.Active ? _world.getCurWorldTime() - formation.Started : formation.LastSeconds,
            outcome = formation.Result
        };
    }

    internal static object ReadMember(Army army, Actor actor)
    {
        if (!Formations.TryGetValue(army, out Formation formation)) return null;
        WorldTile slot = formation.Active ? Station(formation, actor) :
            formation.March.TryGetValue(actor, out int id) ? _map.Tile(id) : null;
        return slot == null ? null : new { slot = slot.tile_id, slotX = slot.x, slotY = slot.y,
            atSlot = formation.Active && AtStation(actor, slot) };
    }
}
