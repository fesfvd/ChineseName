using System.Collections.Generic;
using Chinese_Name.debug;

namespace Chinese_Name.lineage
{
    /// <summary>只取年度同期陆地和非船智慧活人口；每年各扫世界一次，分母共用。</summary>
    internal static class RestorationMandateSystem
    {
        internal static void Annual()
        {
            if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || World.world == null ||
                World.world.zone_calculator?.zones == null || World.world.units?.units_only_alive == null) return;
            int year = Date.getCurrentYear();
            if (!LineageLedger.BeginRestorationObservation(year)) return;
            long worldLand = 0, worldPopulation = 0;
            var land = new Dictionary<long, long>();
            var population = new Dictionary<long, long>();
            foreach (TileZone zone in World.world.zone_calculator.zones)
            {
                if (zone == null) continue;
                worldLand += zone.tiles_with_ground;
                Kingdom kingdom = zone.city?.kingdom;
                if (kingdom == null) continue;
                land.TryGetValue(kingdom.getID(), out long value);
                land[kingdom.getID()] = value + zone.tiles_with_ground;
            }
            foreach (Actor actor in World.world.units.units_only_alive)
            {
                if (actor?.data == null || actor.asset?.is_boat == true || !actor.isSapient()) continue;
                worldPopulation++;
                if (actor.kingdom == null) continue;
                population.TryGetValue(actor.kingdom.getID(), out long value);
                population[actor.kingdom.getID()] = value + 1;
            }
            foreach (CountryRecord country in LineageLedger.Countries())
            {
                DynastyRecord dynasty = country?.Current();
                if (dynasty == null || country.HasEnded()) continue;
                land.TryGetValue(country.kingdomId, out long nationalLand);
                population.TryGetValue(country.kingdomId, out long nationalPopulation);
                LineageLedger.RecordRestorationScale(country.kingdomId, dynasty.index,
                    new RestorationScaleSample { year = year, land = nationalLand, worldLand = worldLand,
                        population = nationalPopulation, worldPopulation = worldPopulation });
            }
        }
    }
}
