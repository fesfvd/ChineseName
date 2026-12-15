namespace Chinese_Name.lineage;

using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;

/// <summary>按朝次结算实际观察，忠诚读面直接取已结算状态。</summary>
internal static class DynastyPhaseSystem
{
    private static object _world;
    private static int _year = -1;

    internal static void ResetWorldState()
    {
        _world = null;
        _year = -1;
    }

    internal static int LoyaltyFor(Kingdom kingdom) =>
        TryCountry(kingdom, out CountryRecord country) ? DynastyPhaseCore.LoyaltyBonus(country.Current()?.phaseState?.phase ?? 0) : 0;

    internal static int ImperialLoyaltyFor(Kingdom kingdom) =>
        DynastyPhaseCore.ImperialBonus(TryCountry(kingdom, out CountryRecord country) &&
            country.regime == ImperialClaimCore.RegimeEmpire);

    internal static int PacificationLoyaltyFor(Kingdom kingdom) =>
        TryCountry(kingdom, out CountryRecord country)
            ? Pacification(country, Date.getCurrentYear()) : 0;

    private static int Pacification(CountryRecord country, int year) =>
        DynastyPhaseCore.PacificationBonus(country.regime == ImperialClaimCore.RegimeEmpire,
            country.Current()?.phaseState?.firstImperialClaimYear ?? -1, year);

    private static bool TryCountry(Kingdom kingdom, out CountryRecord country)
    {
        country = null;
        return LineageLedger.WorldReady && !LineageLedger.ReadOnly && kingdom?.data != null && !kingdom.isRekt() &&
            LineageLedger.TryGetCountry(kingdom.getID(), out country) && country != null && !country.HasEnded();
    }

    internal static void OnImperialClaim(Kingdom kingdom, CountryRecord country, int year)
    {
        if (!TryCountry(kingdom, out _) || country?.Current() == null || year < 0) return;
        DynastyPhaseRecord record = Initialize(country, year);
        if (record == null) return;
        if (record.firstImperialClaimYear < 0)
        {
            // This callback precedes the event write. An unbound prior reign may
            // already have claimed in this dynasty, so it cannot start a new clock.
            int prior = LineageLedger.FirstProvenImperialClaim(country.kingdomId, country.Current().index);
            int since = country.imperialSinceYear;
            int founded = country.Current().foundedYear;
            bool priorUnbound = since >= 0 && (founded < 0 || since >= founded) &&
                country.Current().foundingCause != DynastyFoundingCause.PartitionSuccession;
            if (prior >= 0 || !priorUnbound)
            {
                record.firstImperialClaimYear = prior >= 0 ? prior : year;
                DynastyPhaseState state = Read(record);
                DynastyPhaseCore.BeginImperial(state, record.firstImperialClaimYear);
                Write(record, state);
                record.initializedYear = record.firstImperialClaimYear;
                record.initializationSource = "ObservedFirstImperialClaim";
                LineageLedger.MarkDynastyPhaseDirty();
            }
        }
        RefreshRegime(record, country.regime == ImperialClaimCore.RegimeEmpire);
        RefreshLoyalty(kingdom);
    }

    internal static void RefreshAfterDynastyChange(Kingdom kingdom, int year)
    {
        if (!TryCountry(kingdom, out CountryRecord country) || country.Current() == null) return;
        Initialize(country, year);
        RefreshLoyalty(kingdom);
    }

    internal static void RefreshAfterDethrone(Kingdom kingdom)
    {
        if (TryCountry(kingdom, out CountryRecord country) && country.Current() != null)
            RefreshRegime(Initialize(country, Date.getCurrentYear()), country.regime == ImperialClaimCore.RegimeEmpire);
        RefreshLoyalty(kingdom);
    }

    private static void RefreshRegime(DynastyPhaseRecord record, bool imperial)
    {
        if (record == null) return;
        DynastyPhaseState state = Read(record);
        if (!DynastyPhaseCore.SetRegime(state, imperial)) return;
        Write(record, state);
        LineageLedger.MarkDynastyPhaseDirty();
    }

    private static void RefreshLoyalty(Kingdom kingdom)
    {
        if (kingdom?.data == null || World.world?.cities == null) return;
        foreach (City city in World.world.cities)
            if (city != null && !city.isRekt() && city.kingdom == kingdom) city.getLoyalty(true);
    }

    internal static void Annual((int land, int population)? worldTotals = null)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || World.world?.kingdoms == null) return;
        if (!ReferenceEquals(_world, World.world)) ResetWorldState();
        _world = World.world;
        int year = Date.getCurrentYear();
        if (year < 0 || year <= _year) return;
        var changed = new HashSet<long>();
        Dictionary<Kingdom, (int regions, int tiles)> landByKingdom = CountLand();
        var totals = worldTotals ?? (LineageLedger.WorldLand(), LineageLedger.WorldSapientPopulation());
        bool dirty = false;
        foreach (Kingdom kingdom in World.world.kingdoms.list)
        {
            if (!TryCountry(kingdom, out CountryRecord country) || country.Current() == null) continue;
            LineageLedger.ObservePrestige(kingdom, year);
            DynastyPhaseRecord record = Initialize(country, year);
            if (record == null) continue;
            int priorPhase = record.phase;
            RefreshRegime(record, country.regime == ImperialClaimCore.RegimeEmpire);
            if (priorPhase != record.phase) changed.Add(kingdom.getID());
            int priorYear = _year >= 0 ? _year : year - 1;
            if (Pacification(country, priorYear) != Pacification(country, year))
                changed.Add(kingdom.getID());
            if (record.lastObservedYear >= year) continue;

            DynastyPhaseState state = Read(record);
            var land = landByKingdom == null ? (regions: -1, tiles: -1) : landByKingdom.GetValueOrDefault(kingdom);
            long population = -1;
            try { population = kingdom.getPopulationPeople(); }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[CN_DynastyPhase] 人口采样失载：" + e.Message); }
            if (DynastyPhaseCore.Observe(state, new DynastyPhaseObservationValue
                { year = year, land = land.regions, landTiles = land.tiles, population = population,
                    worldLand = totals.Item1, worldPopulation = totals.Item2,
                    imperial = country.regime == ImperialClaimCore.RegimeEmpire, lostMandate = country.lostMandate,
                    peaceKnown = World.world.wars != null, atWar = World.world.wars != null && kingdom.hasEnemies() }))
            {
                if (record.phase != state.phase)
                {
                    changed.Add(kingdom.getID());
                    if (record.phase != DynastyPhaseCore.Revival && DynastyPhaseCore.IsDistressed(record.phase)
                        && state.phase == DynastyPhaseCore.Revival
                        && LineageLedger.TryGetReigningRecord(kingdom, out ReignRecord reign)
                        && reign.dynastyIndex == country.Current().index && reign.reignId >= 0 && reign.year <= year
                        && reign.accessionKind != AccessionKinds.Provisional && !reign.IsRebelLeader && reign.revivalYear < 0)
                        reign.revivalYear = year;
                }
                Write(record, state);
                dirty = true;
            }
        }
        if (dirty) LineageLedger.MarkDynastyPhaseDirty();
        _year = year;
        if (changed.Count == 0 || World.world.cities == null) return;
        foreach (City city in World.world.cities)
            if (city != null && !city.isRekt() && city.kingdom?.data != null && changed.Contains(city.kingdom.getID()))
                city.getLoyalty(true);
    }

    private static Dictionary<Kingdom, (int regions, int tiles)> CountLand()
    {
        var zones = World.world.zone_calculator?.zones;
        if (zones == null) return null;

        var counts = new Dictionary<Kingdom, (int regions, int tiles)>();
        foreach (TileZone zone in zones)
        {
            Kingdom owner = zone?.city?.kingdom;
            if (owner != null && zone.tiles_with_ground > 0)
            {
                var current = counts.GetValueOrDefault(owner);
                counts[owner] = (current.regions + 1, current.tiles + zone.tiles_with_ground);
            }
        }
        return counts;
    }

    private static DynastyPhaseRecord Initialize(CountryRecord country, int year)
    {
        DynastyRecord dynasty = country.Current();
        DynastyPhaseRecord record = LineageLedger.EnsureDynastyPhase(country.kingdomId, dynasty.index);
        if (record == null || record.evidenceVersion >= DynastyPhaseCore.EvidenceVersion) return record;

        record.Migrate(dynasty, LineageLedger.FirstProvenImperialClaim(country.kingdomId, dynasty.index),
            country.regime == ImperialClaimCore.RegimeEmpire);
        if (record.initializedYear < 0)
        {
            record.initializedYear = year;
            record.initializationSource = "ObservedDynasty";
        }
        LineageLedger.MarkDynastyPhaseDirty();
        return record;
    }

    internal static DynastyPhaseState Read(DynastyPhaseRecord record)
    {
        var state = new DynastyPhaseState
        {
            phase = record.phase, pendingPhase = record.pendingPhase, confirmationYears = record.confirmationYears,
            lastObservedYear = record.lastObservedYear, stableLand = record.stableLand,
            firstImperialClaimYear = record.firstImperialClaimYear,
            stablePopulation = record.stablePopulation, troughLand = record.episodeLand,
            troughPopulation = record.episodePopulation, regime = record.regime,
            peaceObservedYear = record.peaceObservedYear, peaceYears = record.peaceYears, lastWarYear = record.lastWarYear
        };
        if (record.currentObservations != null)
            foreach (DynastyPhaseObservation p in record.currentObservations)
                if (p != null) state.observations.Add(new DynastyPhaseObservationValue
                    { year = p.year, land = p.landRegions, population = p.population, landTiles = p.land,
                        worldLand = p.worldLand, worldPopulation = p.worldPopulation,
                        imperial = p.imperial, lostMandate = p.lostMandate, peaceKnown = p.peaceKnown, atWar = p.atWar });
        return state;
    }

    private static void Write(DynastyPhaseRecord record, DynastyPhaseState state)
    {
        record.phase = state.phase;
        record.pendingPhase = state.pendingPhase;
        record.confirmationYears = state.confirmationYears;
        record.lastObservedYear = state.lastObservedYear;
        record.stableLand = state.stableLand;
        record.stablePopulation = state.stablePopulation;
        record.episodeLand = state.troughLand;
        record.episodePopulation = state.troughPopulation;
        record.firstImperialClaimYear = state.firstImperialClaimYear;
        record.regime = state.regime;
        record.peaceObservedYear = state.peaceObservedYear;
        record.peaceYears = state.peaceYears;
        record.lastWarYear = state.lastWarYear;
        List<DynastyPhaseObservation> previous = record.currentObservations;
        var observations = new List<DynastyPhaseObservation>(state.observations.Count);
        foreach (DynastyPhaseObservationValue point in state.observations)
            observations.Add(previous?.Find(sample => sample != null && sample.year == point.year) ??
                new DynastyPhaseObservation { year = point.year, landRegions = point.land, population = point.population,
                    land = point.landTiles, worldLand = point.worldLand, worldPopulation = point.worldPopulation,
                    imperial = point.imperial, lostMandate = point.lostMandate, peaceKnown = point.peaceKnown, atWar = point.atWar });
        record.currentObservations = observations;
        int first = Math.Max(0, observations.Count - LineageRules.DYNASTY_PHASE_OBSERVATIONS);
        record.observations = observations.GetRange(first, observations.Count - first);
    }
}
