using System.Collections.Generic;
using System.Linq;
using Chinese_Name.constants;
using Chinese_Name.utils;
using HarmonyLib;

namespace Chinese_Name.lineage;

internal static class AllianceReviewService
{
    private static readonly AccessTools.FieldRef<City, List<TileZone>> CityZones =
        AccessTools.FieldRefAccess<City, List<TileZone>>(AccessTools.Field(typeof(City), nameof(City.zones)));
    private static readonly AccessTools.FieldRef<City, Kingdom> CityKingdom =
        AccessTools.FieldRefAccess<City, Kingdom>(AccessTools.Field(typeof(City), nameof(City.kingdom)));

    internal static bool Review(int year, bool pendingOnly)
    {
        var manager = World.world.alliances;
        bool anyPending = false;
        var troopCounts = new Dictionary<Kingdom, int>();
        foreach (Alliance alliance in manager.ToArray())
        {
            if (!alliance.isAlive() || !alliance.isNormalType()) continue;
            alliance.data.get(DataS.alliance_review_pending, out bool pending, false);
            if (pendingOnly && !pending) continue;
            alliance.data.get(DataS.alliance_last_renewal_year, out int renewed, -1);
            int founded = alliance.data.created_time >= 0 ? Date.getYear(alliance.data.created_time) : -1;
            if (AllianceReviewCore.IsDue(true, founded, renewed, pending, year))
                anyPending |= ReviewDueAlliance(manager, alliance, year, pending, troopCounts);
        }
        return anyPending;
    }

    private static bool ReviewDueAlliance(AllianceManager manager, Alliance alliance, int year, bool pending,
        Dictionary<Kingdom, int> troopCounts)
    {
        var members = alliance.kingdoms_hashset.ToArray();
        // The original manager removes dead members and handles a naturally invalid alliance.
        if (members.Length < 2) return false;
        if (members.Any(member => !member.isAlive()))
        {
            if (!pending) alliance.data.set(DataS.alliance_review_pending, true);
            return true;
        }

        var threats = new Dictionary<Kingdom, HashSet<Kingdom>>();
        foreach (Kingdom member in members)
        {
            int ownWarriors = Warriors(member, troopCounts);
            var strong = new HashSet<Kingdom>();
            foreach (Kingdom neighbour in LandNeighbours(member))
            {
                if (!alliance.hasKingdom(neighbour) && neighbour.isAlive() && neighbour.isCiv() &&
                    AllianceReviewCore.IsStrongNeighbour(Warriors(neighbour, troopCounts), ownWarriors))
                    strong.Add(neighbour);
            }
            threats.Add(member, strong);
        }

        var renewing = AllianceReviewCore.SelectRenewals(threats, MutuallyWilling);
        bool dissolve = renewing.Count < 2;
        var departing = new HashSet<Kingdom>(members);
        if (!dissolve) departing.ExceptWith(renewing);

        if (departing.Count > 0)
        {
            var wars = alliance.getWars(false).ToArray();
            if (wars.Any(war => AllianceReviewCore.WouldChangeFront(departing, dissolve,
                war.getAttackers(), war.getDefenders())))
            {
                if (!pending) alliance.data.set(DataS.alliance_review_pending, true);
                return true;
            }
            if (dissolve)
            {
                manager.dissolveAlliance(alliance);
                return false;
            }
            foreach (Kingdom member in departing)
            {
                if (wars.Length == 0)
                {
                    alliance.leave(member, false);
                    continue;
                }
                // Alliance.leave calls War.leaveWar even for nonparticipants. Keep this safe exit to alliance state.
                alliance.kingdoms_hashset.Remove(member);
                member.allianceLeave(alliance);
            }
            if (wars.Length == 0)
                alliance.recalculate();
            else
                alliance.kingdoms_list.RemoveAll(departing.Contains);
        }

        if (pending) alliance.data.removeBool(DataS.alliance_review_pending);
        alliance.data.set(DataS.alliance_last_renewal_year, year);
        return false;
    }

    private static bool MutuallyWilling(Kingdom first, Kingdom second)
    {
        var allianceOpinion = AssetManager.opinion_library.get("opinion_in_alliance");
        var left = World.world.diplomacy.getOpinion(first, second);
        left.results.TryGetValue(allianceOpinion, out int leftBonus);
        if (left.total < leftBonus) return false;
        var right = World.world.diplomacy.getOpinion(second, first);
        right.results.TryGetValue(allianceOpinion, out int rightBonus);
        return right.total >= rightBonus;
    }

    private static int Warriors(Kingdom kingdom, Dictionary<Kingdom, int> troopCounts)
    {
        if (!troopCounts.TryGetValue(kingdom, out int count))
            troopCounts.Add(kingdom, count = kingdom.countTotalWarriors());
        return count;
    }

    private static HashSet<Kingdom> LandNeighbours(Kingdom kingdom)
    {
        var neighbours = new HashSet<Kingdom>();
        foreach (City city in kingdom.getCities())
        foreach (TileZone zone in CityZones(city))
        {
            if (zone.city != city || zone.tiles_with_ground == 0) continue;
            foreach (TileZone next in zone.neighbours)
            {
                if (next.city == null) continue;
                Kingdom neighbour = CityKingdom(next.city);
                if (neighbour == null || neighbour == kingdom || next.tiles_with_ground == 0 ||
                    neighbours.Contains(neighbour)) continue;
                foreach (WorldTile tile in zone.tiles)
                {
                    if (tile?.main_type?.ground != true) continue;
                    foreach (WorldTile adjacent in tile.neighbours)
                        if (adjacent.zone == next && adjacent.main_type.ground)
                        {
                            neighbours.Add(neighbour);
                            break;
                        }
                    if (neighbours.Contains(neighbour)) break;
                }
            }
        }
        return neighbours;
    }
}
