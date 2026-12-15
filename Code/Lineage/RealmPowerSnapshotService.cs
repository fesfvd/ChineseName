namespace Chinese_Name.lineage;

using System;
using System.Collections.Generic;

internal sealed class RealmPowerCollection
{
    internal sealed class Totals
    {
        internal long Land, Population;
        internal decimal Military;
        internal bool HasSoldiers;
    }

    internal readonly Dictionary<long, Totals> Nations = new();
    internal int WorldLand, WorldPopulation;
    internal decimal WorldMilitary;
    internal bool Known, RankingComplete = true;

    internal Totals For(Kingdom kingdom) => kingdom?.data != null &&
        Nations.TryGetValue(kingdom.getID(), out Totals facts) ? facts : null;
}

internal static class RealmPowerSnapshotService
{
    internal static RealmPowerCollection Collect(bool ranking = false)
    {
        var facts = new RealmPowerCollection();
        var world = World.world;
        if (world?.zone_calculator?.zones == null || world.units?.units_only_alive == null ||
            world.kingdoms?.list == null || world.cities == null) return facts;
        try
        {
            foreach (Kingdom kingdom in world.kingdoms.list)
            {
                if (kingdom?.data == null || kingdom.asset == null)
                { facts.RankingComplete = false; continue; }
                if (kingdom.isAlive() && !kingdom.isRekt() && kingdom.isCiv())
                    facts.Nations.Add(kingdom.getID(), new RealmPowerCollection.Totals());
            }
            foreach (TileZone zone in world.zone_calculator.zones)
            {
                if (zone == null) { facts.RankingComplete = false; continue; }
                facts.WorldLand += zone.tiles_with_ground;
                var country = facts.For(zone.city?.kingdom);
                if (country != null) country.Land += zone.tiles_with_ground;
            }
            foreach (Actor actor in world.units.units_only_alive)
            {
                if (actor?.data == null || actor.asset == null) facts.RankingComplete = false;
                if (actor?.data == null || !actor.isAlive() || actor.isRekt() ||
                    actor.asset?.is_boat == true || !actor.isSapient()) continue;
                facts.WorldPopulation++;
                var country = facts.For(actor.kingdom);
                if (country != null) country.Population++;
            }
            var armies = new HashSet<long>();
            var soldiers = new HashSet<long>();
            foreach (City city in world.cities)
            {
                if (city?.data == null) { facts.RankingComplete = false; continue; }
                if (city.isRekt()) continue;
                var country = facts.For(city.kingdom);
                if (country == null || (ranking && !city.kingdom.hasCities())) continue;
                Army army = city.getArmy();
                if (army != null && army.data == null) facts.RankingComplete = false;
                if (army?.data == null || !army.isAlive() || army.isRekt() || army.getCity() != city ||
                    army.getKingdom() != city.kingdom || !armies.Add(army.getID())) continue;
                if (army.units == null) return facts;
                foreach (Actor actor in army.units)
                {
                    if (actor?.data == null) { facts.RankingComplete = false; continue; }
                    if (!actor.isAlive() || !actor.hasHealth() || actor.isRekt() || !actor.isWarrior() ||
                        actor.army != army || actor.kingdom != city.kingdom || !soldiers.Add(actor.getID())) continue;
                    if (actor.isStatsDirty()) MilitaryOfficerService.RefreshStats(actor);
                    if (!SoldierStrength.TryRead(actor, out decimal strength)) return facts;
                    country.HasSoldiers = true;
                    country.Military += strength;
                    facts.WorldMilitary += strength;
                }
            }
            facts.Known = true;
        }
        catch (Exception ex)
        {
            ModClass.LogWarning("[CN_Lineage] 国力采集失载：" + ex.Message);
        }
        return facts;
    }
}
