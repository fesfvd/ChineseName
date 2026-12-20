using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.utils;

namespace Chinese_Name.utils;

/// <summary>
/// 国号生成的唯一入口。原版在 newCivKingdom 时起一次国号（KingdomNamePatch 接管）；
/// 领主篡立与非宗室主动夺位复用 GenerateName，按各自即位事务提交新名（10.8.8）。
/// 模板与参数取值与建国完全同源。
/// </summary>
internal static class RealmNamer
{
    /// <summary>
    /// 按王国原始种族的有效方案重新生成国号；资源缺失时保持原名。
    /// 建国时原版已先给过一个随机名，那次覆盖不是历史改名，只记首次观测。
    /// </summary>
    public static void RenameKingdom(Kingdom pKingdom, bool pFounding = false, Actor pFounder = null)
    {
        if (pKingdom == null || pKingdom.data == null) return;

        string restoredName;
        if (pFounding && RestorationSystem.TryFoundingName(pKingdom, pFounder, out restoredName))
        {
            pKingdom.data.name = restoredName;
            LineageLedger.ObserveCountry(pKingdom.getID(), restoredName);
            return;
        }

        string name = GenerateName(pKingdom);
        if (string.IsNullOrWhiteSpace(name)) return;

        string old_name = pKingdom.data.name ?? string.Empty;
        pKingdom.data.name = name;

        if (pFounding)
        {
            LineageLedger.ObserveCountry(pKingdom.getID(), name);
            return;
        }

        LineageLedger.RecordCountryRenamed(pKingdom.getID(), old_name, name,
            Date.getCurrentYear(), "改朝换号");
        SyncKingdomArmies(pKingdom);
    }

    /// <summary>
    /// 改国号开新朝时软重置原版王国历史口径（方案 B）：保留原 Kingdom 实体与外交/战争状态，
    /// 将建国时间、曾用名、历代君主与国王总数从新朝起算，并同步刷新本国在役军团名称。
    /// </summary>
    internal static void ResetVanillaHistoryForNewDynasty(Kingdom pKingdom)
    {
        if (pKingdom == null || pKingdom.data == null || pKingdom.isRekt()) return;

        if (World.world != null)
            pKingdom.data.created_time = World.world.getCurWorldTime();

        pKingdom.data.past_names?.Clear();

        if (pKingdom.hasKing() && pKingdom.king != null && pKingdom.king.data != null)
        {
            long kingId = pKingdom.king.data.id;
            LeaderEntry currentEntry = null;
            List<LeaderEntry> past = pKingdom.data.past_rulers;
            if (past != null)
            {
                for (int i = past.Count - 1; i >= 0; i--)
                {
                    if (past[i] != null && past[i].id == kingId)
                    {
                        currentEntry = past[i];
                        break;
                    }
                }
                past.Clear();
                if (currentEntry != null) past.Add(currentEntry);
            }
            if (currentEntry == null) pKingdom.addRuler(pKingdom.king);
            pKingdom.data.total_kings = 1;
        }
        else
        {
            pKingdom.data.past_rulers?.Clear();
            pKingdom.data.total_kings = 0;
        }

        SyncKingdomArmies(pKingdom);
    }

    /// <summary>王国改名后同步刷新本国在役非自定义军团的国名前缀（保留原番号）。</summary>
    internal static void SyncKingdomArmies(Kingdom pKingdom)
    {
        if (pKingdom == null || pKingdom.data == null || pKingdom.isRekt()) return;
        if (World.world?.armies == null) return;

        foreach (Army army in World.world.armies)
        {
            if (army == null || army.data == null || army.isRekt() || !army.isAlive()) continue;
            Kingdom owner = army.getCity()?.kingdom ?? army.getKingdom();
            if (owner != pKingdom || army.data.custom_name) continue;
            army.onKingdomNameChange();
        }
    }

    /// <summary>
    /// 年度巡检与读档同步军团番号：番号来源与首都身份不符的按身份换号；
    /// 旧档遗留的过时军团国名前缀仅针对已保存三段番号（army_designation）且非玩家
    /// 手改名的在役军团补齐为当前所属国名，不改动冻结史名。
    /// </summary>
    internal static void SyncStaleArmyPrefixes()
    {
        if (World.world?.armies == null) return;

        foreach (Army army in World.world.armies)
        {
            if (army == null || army.data == null || army.isRekt() || !army.isAlive()) continue;
            if (army.data.custom_name) continue;
            army.data.get(DataS.army_designation, out string designation);
            if (ArmyDesignationService.IsIdentityMismatch(army, designation))
            {
                ArmyDesignationService.Refresh(army);
                continue;
            }
            if (string.IsNullOrWhiteSpace(designation)) continue;

            Kingdom owner = army.getCity()?.kingdom ?? army.getKingdom();
            string country = owner?.data?.name;
            if (string.IsNullOrWhiteSpace(country)) continue;

            string current = army.name ?? string.Empty;
            if (!current.StartsWith(country + "-", StringComparison.Ordinal))
                army.onKingdomNameChange();
        }
    }

    internal static string GenerateName(Kingdom kingdom, Predicate<string> accept = null)
    {
        string race = kingdom.data.original_actor_asset;
        var generator = NameStyleRuntime.GetGenerator(race, "kingdom", ResolveTemplateId(kingdom), out var context);
        if (generator == null && context == null) generator = CN_NameGeneratorLibrary.Instance.get("human_kingdom");
        if (generator == null) return null;

        var parameters = new Dictionary<string, string>();
        ParameterGetters.GetKingdomParameterGetter(generator.parameter_getter)(kingdom, parameters);
        int attempts = accept == null ? 1 : 12;
        for (int i = 0; i < attempts; i++)
        {
            string name = NameStyleRuntime.Generate(generator, parameters, context);
            if (!string.IsNullOrWhiteSpace(name) && (accept == null || accept(name))) return name;
        }
        return null;
    }

    private static string ResolveTemplateId(Kingdom pKingdom)
    {
        string race = pKingdom.data.original_actor_asset;
        return string.IsNullOrEmpty(race) ? "human_kingdom" : race + "_kingdom";
    }
}
