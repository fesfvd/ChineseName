namespace Chinese_Name.lineage;

using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.utils;

/// <summary>阶段采样与账本适配。城市回调只读年度缓存，不采样、不写账本。</summary>
internal static class DynastyPhaseSystem
{
    private static object _world;
    private static int _year = -1;
    private static readonly Dictionary<long, int> _loyalty = new Dictionary<long, int>();

    internal static void ResetWorldState()
    {
        _world = null;
        _year = -1;
        _loyalty.Clear();
    }

    internal static int LoyaltyFor(Kingdom kingdom)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || kingdom?.data == null
            || !ReferenceEquals(_world, World.world) || kingdom.isRekt()) return 0;
        CountryRecord country;
        int bonus;
        return LineageLedger.TryGetCountry(kingdom.getID(), out country) && country != null && !country.HasEnded()
            && country.regime == ImperialClaimCore.RegimeEmpire && _loyalty.TryGetValue(kingdom.getID(), out bonus) ? bonus : 0;
    }

    // 原版称帝事务的确切入口，区分“现场初次称帝”和旧档始见；不靠同年时间戳猜测。
    internal static void OnImperialClaim(Kingdom kingdom, CountryRecord country, int year)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || kingdom?.data == null || country?.Current() == null) return;
        bool priorClaim = country.imperialLostYear >= 0;
        IReadOnlyList<CountryEvent> events = LineageLedger.CountryEvents(kingdom.getID());
        for (int i = 0; !priorClaim && i < events.Count; i++)
            priorClaim = events[i] != null && events[i].dynastyIndex == country.Current().index
                && events[i].kind == CountryEventKind.ImperialClaimed;
        DynastyPhaseRecord record = Initialize(country, year, !priorClaim);
        if (record == null) return;
        if (!ReferenceEquals(_world, World.world)) ResetWorldState();
        _world = World.world;
        _loyalty[kingdom.getID()] = DynastyPhaseCore.LoyaltyBonus(record.phase);
        // 正统之战可以在年度扫描之后交付帝号；初始化提交后即时刷新，不等待下一年。
        foreach (City city in World.world.cities)
            if (city != null && !city.isRekt() && city.kingdom == kingdom) city.getLoyalty(true);
    }

    internal static void Annual((int land, int population)? worldTotals = null)
    {
        if (!LineageLedger.WorldReady || LineageLedger.ReadOnly || World.world?.kingdoms == null) return;
        if (!ReferenceEquals(_world, World.world)) ResetWorldState();
        _world = World.world;
        int year = Date.getCurrentYear();
        if (year < 0 || year == _year) return;
        // 完整处理后再记年度。中途异常重入时，已落账朝次的 lastObservedYear 防止重复确认。
        var next = new Dictionary<long, int>();
        bool dirty = false;
        List<Kingdom> kingdoms = World.world.kingdoms.list;
        for (int i = 0; i < kingdoms.Count; i++)
        {
            Kingdom kingdom = kingdoms[i];
            CountryRecord country;
            if (kingdom?.data == null || kingdom.isRekt()
                || !LineageLedger.TryGetCountry(kingdom.getID(), out country) || country == null || country.HasEnded()
                || country.regime != ImperialClaimCore.RegimeEmpire || country.Current() == null) continue;
            DynastyPhaseRecord record = Initialize(country, year, false);
            if (record == null) continue;
            next[kingdom.getID()] = DynastyPhaseCore.LoyaltyBonus(record.phase);
            if (record.lastObservedYear >= year) continue;
            if (!worldTotals.HasValue)
                worldTotals = (LineageLedger.WorldLand(), LineageLedger.WorldSapientPopulation());
            var (worldLand, worldPopulation) = worldTotals.Value;
            DynastyPhaseState state = Read(record);
            bool landKnown;
            int land = LineageLedger.SafeLand(kingdom, out landKnown);
            // Population 的原版读数可能抛错；缺证只写哨兵，不能制造本国归零。
            long population = -1;
            try { population = kingdom.getPopulationPeople(); }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[CN_DynastyPhase] 人口采样失载：" + e.Message); }
            if (DynastyPhaseCore.Observe(state, new DynastyPhaseObservationValue
            {
                year = year, land = landKnown ? land : -1, population = population,
                worldLand = worldLand > 0 ? worldLand : -1, worldPopulation = worldPopulation > 0 ? worldPopulation : -1
            }))
            {
                Write(record, state);
                dirty = true;
            }
            next[kingdom.getID()] = DynastyPhaseCore.LoyaltyBonus(record.phase);
        }
        if (dirty) LineageLedger.MarkDynastyPhaseDirty();
        var changed = new HashSet<long>();
        foreach (var pair in _loyalty) if (!next.ContainsKey(pair.Key)) changed.Add(pair.Key);
        foreach (var pair in next)
        {
            int prior;
            if (!_loyalty.TryGetValue(pair.Key, out prior) || prior != pair.Value) changed.Add(pair.Key);
        }
        _loyalty.Clear();
        foreach (var pair in next) _loyalty.Add(pair.Key, pair.Value);
        _year = year;
        // 沿原版强制重算路径刷新已有三秒缓存；城市回调本身始终 O(1)。
        if (changed.Count == 0) return;
        foreach (City city in World.world.cities)
            if (city != null && !city.isRekt() && city.kingdom?.data != null && changed.Contains(city.kingdom.getID()))
                city.getLoyalty(true);
    }

    private static DynastyPhaseRecord Initialize(CountryRecord country, int year, bool firstClaim)
    {
        DynastyRecord dynasty = country.Current();
        DynastyPhaseRecord record = LineageLedger.EnsureDynastyPhase(country.kingdomId, dynasty.index);
        if (record == null || record.phase != DynastyPhaseCore.Unknown) return record;
        DynastyPhaseRecord prior = null;
        for (int i = country.dynasties.Count - 2; i >= 0; i--)
        {
            DynastyPhaseRecord candidate;
            if (LineageLedger.TryGetDynastyPhase(country.kingdomId, country.dynasties[i].index, out candidate)
                && candidate.phase != DynastyPhaseCore.Unknown) { prior = candidate; break; }
        }
        if (prior != null)
        {
            dynasty.phaseState = record = prior.Inherit(year);
        }
        else
        {
            record.phase = firstClaim ? DynastyPhaseCore.Pacification : DynastyPhaseCore.Consolidation;
            record.initializationSource = firstClaim ? "ObservedFirstImperialClaim" : "LegacyEmpireWithoutPhase";
            if (firstClaim) record.pacificationStartedYear = year;
        }
        record.initializedYear = year;
        record.evidenceVersion = 1;
        LineageLedger.MarkDynastyPhaseDirty();
        return record;
    }

    private static DynastyPhaseState Read(DynastyPhaseRecord record)
    {
        var state = new DynastyPhaseState { phase = record.phase, pendingPhase = record.pendingPhase,
            confirmationYears = record.confirmationYears, lastObservedYear = record.lastObservedYear,
            pacificationStartedYear = record.pacificationStartedYear };
        if (record.observations != null)
            foreach (DynastyPhaseObservation p in record.observations)
                if (p != null) state.observations.Add(new DynastyPhaseObservationValue
                { year = p.year, land = p.land, population = p.population, worldLand = p.worldLand, worldPopulation = p.worldPopulation });
        return state;
    }

    private static void Write(DynastyPhaseRecord record, DynastyPhaseState state)
    {
        record.phase = state.phase;
        record.pendingPhase = state.pendingPhase;
        record.confirmationYears = state.confirmationYears;
        record.lastObservedYear = state.lastObservedYear;
        record.observations = new List<DynastyPhaseObservation>();
        foreach (DynastyPhaseObservationValue p in state.observations)
            record.observations.Add(new DynastyPhaseObservation
            { year = p.year, land = p.land, population = p.population, worldLand = p.worldLand, worldPopulation = p.worldPopulation });
    }
}
