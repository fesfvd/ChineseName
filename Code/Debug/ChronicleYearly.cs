using System;
using System.Collections.Generic;
using UnityEngine;

namespace Chinese_Name.debug;

/// <summary>
/// 年度人口/饥疫观察（P2）。挂在 MapBox.updateObjectAge 每年一次的 postfix 上：
///   - 第一年只建基线，不记事件；
///   - 人口年度增减超过阈值 → people（滋息 / 流亡）；
///   - 饿死 / 病死计数年度增量超过阈值 → disaster（大饥 / 疫）。
///
/// 所有计数都是内存快照，不落盘；换世界时 ResetWorldState 清空。
/// 事件文本仍由 ChronicleEvents 在当年拼好；同期体量每年同批采集，账本只保存连年窗口。
/// </summary>
internal static class ChronicleYearly
{
    private sealed class Snapshot
    {
        public int year;
        public int population;
        public long starvation;
        public long plague;
    }

    private static readonly Dictionary<long, Snapshot> _last = new Dictionary<long, Snapshot>();

    private const int MIN_POPULATION_BASE = 1000;
    private const float POPULATION_RATE = 0.20f;
    private const int MIN_DEATHS = 50;

    internal static void ObserveYear()
    {
        if (!LineageLedger.WorldReady) return;
        if (World.world == null || World.world.kingdoms == null) return;

        int year = Date.getCurrentYear();
        int worldLand = LineageLedger.WorldLand();
        int worldPopulation = LineageLedger.WorldSapientPopulation();

        if (!LineageLedger.ReadOnly)
        {
            try { ObserveContemporaryScale(year); }
            catch (Exception e) { Debug.LogWarning("[CN_Chronicle] 年度同期体量观察失败：" + e.Message); }
        }

        foreach (Kingdom kingdom in World.world.kingdoms)
        {
            if (kingdom == null || kingdom.data == null) continue;
            if (kingdom.wild) continue;
            try { if (!kingdom.isCiv()) continue; }
            catch { continue; }

            try
            {
                Observe(kingdom, year);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CN_Chronicle] 年度人口观察失败：" + e.Message);
            }

            // 疆域峰值（v20）：每年取一次，供定谥的「功」按峰值算。
            try { LineageLedger.ObserveReignCities(kingdom, worldLand, worldPopulation); }
            catch (Exception e) { Debug.LogWarning("[CN_Chronicle] 年度疆域峰值观察失败：" + e.Message); }
        }
    }

    private static void ObserveContemporaryScale(int year)
    {
        var samples = new List<ContemporaryKingdomSample>();
        var kingdoms = new Dictionary<long, Kingdom>();
        foreach (Kingdom kingdom in World.world.kingdoms)
        {
            if (kingdom == null || kingdom.data == null || kingdom.wild || !kingdom.isAlive()
                || !kingdom.isCiv()) continue;
            int cities = kingdom.countCities();
            if (cities <= 0) continue;
            long id = kingdom.getID();
            kingdoms.Add(id, kingdom);
            int pop = SapientPopulation(kingdom, out bool popKnown);
            samples.Add(new ContemporaryKingdomSample { kingdomId = id, cities = cities, pop = pop, popKnown = popKnown });
        }

        Dictionary<long, int> landByKingdom = ReadContemporaryLand(kingdoms);
        for (int i = 0; i < samples.Count; i++)
        {
            ContemporaryKingdomSample sample = samples[i];
            sample.landKnown = landByKingdom.TryGetValue(sample.kingdomId, out sample.land) && sample.land >= 0;
            samples[i] = sample;
        }

        var measures = PosthumousModelCore.MeasureContemporaryScale(samples);
        foreach (ContemporaryKingdomSample sample in samples)
        {
            try
            {
                LineageLedger.ObserveContemporaryScale(kingdoms[sample.kingdomId], year, sample.cities,
                    measures[sample.kingdomId]);
            }
            catch (Exception e) { Debug.LogWarning("[CN_Chronicle] 在任同期体量观察失败：" + e.Message); }
        }
    }

    private static Dictionary<long, int> ReadContemporaryLand(Dictionary<long, Kingdom> kingdoms)
    {
        var lands = new Dictionary<long, int>(kingdoms.Count);
        try
        {
            List<TileZone> zones = World.world?.zone_calculator?.zones;
            if (zones == null) return lands;
            foreach (long id in kingdoms.Keys) lands.Add(id, 0);
            foreach (TileZone zone in zones)
            {
                Kingdom kingdom = zone?.city?.kingdom;
                if (kingdom?.data == null || !lands.TryGetValue(kingdom.data.id, out int land) || land < 0)
                    continue;
                int tiles = zone.tiles_with_ground;
                lands[kingdom.data.id] = tiles < 0 || land > int.MaxValue - tiles ? -1 : land + tiles;
            }
        }
        catch { lands.Clear(); }
        return lands;
    }

    private static int SapientPopulation(Kingdom kingdom, out bool known)
    {
        try
        {
            int total = 0;
            foreach (Actor actor in kingdom.getUnits())
            {
                if (actor == null || actor.data == null || !actor.isAlive()) continue;
                if (actor.asset != null && actor.asset.is_boat) continue;
                if (actor.isSapient()) total++;
            }
            known = true;
            return total;
        }
        catch
        {
            known = false;
            return 0;
        }
    }

    private static void Observe(Kingdom pKingdom, int pYear)
    {
        long id = pKingdom.getID();

        // 读数不可考时不能拿 0 兜底：0 会被当成「今年没人饿死」，把一年灾异记成无事，
        // 次年又凭空算出一笔巨量增量。三项读数都拿到才记账（口径同 LineageLedger 的 statsKnown）。
        int population = SafePopulation(pKingdom, out bool populationKnown);
        long starvation = SafeDeaths(pKingdom, AttackType.Starvation, out bool starvationKnown);
        long plague = SafeDeaths(pKingdom, AttackType.Plague, out bool plagueKnown);
        if (!populationKnown || !starvationKnown || !plagueKnown) return; // 保留上一年基线，不产生假事件

        Snapshot previous;
        if (!_last.TryGetValue(id, out previous))
        {
            _last[id] = new Snapshot
            {
                year = pYear,
                population = population,
                starvation = starvation,
                plague = plague
            };
            return;
        }

        // 同一游戏年重复触发（或读档后年份回退）只更新基线，不重复记。
        if (previous.year >= pYear)
        {
            previous.year = pYear;
            previous.population = population;
            previous.starvation = starvation;
            previous.plague = plague;
            return;
        }

        int delta = population - previous.population;

        if (previous.population >= MIN_POPULATION_BASE
            && Math.Abs(delta) >= MIN_POPULATION_BASE
            && Math.Abs(delta) >= previous.population * POPULATION_RATE)
        {
            string text = delta > 0
                ? ChronicleEvents.BoomText(delta, ChronicleEvents.Seed(pKingdom, pYear, "boom"))
                : ChronicleEvents.ExileText(-delta, ChronicleEvents.Seed(pKingdom, pYear, "exile"));
            ChronicleEvents.Register(pKingdom, pYear, ReignEvent.PEOPLE, text);
        }

        long hungry = starvation - previous.starvation;
        if (hungry >= MIN_DEATHS)
        {
            ChronicleEvents.Register(pKingdom, pYear, ReignEvent.DISASTER,
                ChronicleEvents.DisasterFamineText("开仓赈之",
                    (int)Math.Min(hungry, int.MaxValue),
                    ChronicleEvents.Seed(pKingdom, pYear, "famine")), ReignTag.Famine);
        }

        long sick = plague - previous.plague;
        if (sick >= MIN_DEATHS)
        {
            ChronicleEvents.Register(pKingdom, pYear, ReignEvent.DISASTER,
                ChronicleEvents.DisasterPlagueText((int)Math.Min(sick, int.MaxValue),
                    ChronicleEvents.Seed(pKingdom, pYear, "plague")), ReignTag.Plague);
        }

        previous.year = pYear;
        previous.population = population;
        previous.starvation = starvation;
        previous.plague = plague;
    }

    /// <summary>人口读数：读不到时 pKnown=false、返回 0；调用方必须把 0 当「不可考」，不得当事实。</summary>
    private static int SafePopulation(Kingdom pKingdom, out bool pKnown)
    {
        try { pKnown = true; return pKingdom.getPopulationPeople(); }
        catch { pKnown = false; return 0; }
    }

    /// <summary>死亡计数：读不到时 pKnown=false、返回 0；调用方必须把 0 当「不可考」，不得当事实。</summary>
    private static long SafeDeaths(Kingdom pKingdom, AttackType pType, out bool pKnown)
    {
        try { pKnown = true; return pKingdom.getDeaths(pType); }
        catch { pKnown = false; return 0L; }
    }

    /// <summary>换世界/读档时清空年度基线。</summary>
    internal static void ResetWorldState()
    {
        _last.Clear();
    }
}
