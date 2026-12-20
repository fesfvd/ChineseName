using Chinese_Name.debug;
using Chinese_Name.diagnostics;
using Chinese_Name.lineage;
using Chinese_Name.traits;
using Chinese_Name.utils;
using HarmonyLib;
using NeoModLoader.api.attributes;

namespace Chinese_Name;

/// <summary>
/// P4 低频调度：
///   MapBox.updateObjectAge 每游戏年调用一次（MapStats.updateWorldTime 里按年触发），
///   用来处理分宗脏集、每 20 年一致性维护，以及 SuccessionPending 的年度兜底重试。
///   City.setLeader / removeLeader 变化会提前解除空悬王国的年度节流。
/// </summary>
public class LineageYearlyPatch : IPatch
{
    public void Initialize()
    {
        Harmony harmony = new Harmony(nameof(LineageYearlyPatch));

        harmony.Patch(AccessTools.Method(typeof(MapBox), "updateObjectAge"),
            prefix: new HarmonyMethod(GetType(), nameof(before_update_object_age)),
            postfix: new HarmonyMethod(GetType(), nameof(after_update_object_age)));

        // 慢帧看门狗的心跳：Update 每帧都跑（暂停也跑），帧间隔过大就是主线程被同步计算占住。
        harmony.Patch(AccessTools.Method(typeof(MapBox), "Update"),
            prefix: new HarmonyMethod(GetType(), nameof(before_mapbox_update)));

        harmony.Patch(AccessTools.Method(typeof(City), nameof(City.setLeader)),
            postfix: new HarmonyMethod(GetType(), nameof(after_set_leader)));

        harmony.Patch(AccessTools.Method(typeof(City), nameof(City.removeLeader)),
            prefix: new HarmonyMethod(GetType(), nameof(before_remove_leader)));
    }

    private static void before_update_object_age()
    {
        try { VeteranService.Annual(); }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 参战年结算异常：" + e);
        }
    }

    [Hotfixable]
    private static void after_update_object_age()
    {
        // 临时性能采样：每游戏年一行，见 Code/Diagnostics/YearlyPerfDump.cs。
        YearlyPerfDump.Begin();

        try { using (PerfProbe.Measure("Yearly.WarLoyalty")) WarLoyaltySystem.ObserveYear(); }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 外战忠诚年度观察异常：" + e);
        }

        try { using (PerfProbe.Measure("Yearly.Restoration")) RestorationSystem.Annual(); }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Restoration] 复国事实年度核对异常：" + e);
        }

        try { using (PerfProbe.Measure("Yearly.RestorationUnion")) RestorationUnionSystem.Annual(); }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Restoration] 同旗归并年度核对异常：" + e);
        }

        try { using (PerfProbe.Measure("Yearly.ArmyNames")) RealmNamer.SyncStaleArmyPrefixes(); }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 军团国名前缀年度同步异常：" + e);
        }

        try
        {
            using (YearlyPerfDump.Sub(YearlyPerfDump.StepKernel))
            using (PerfProbe.Measure("Yearly.Kernel"))
                PatriarchalSystem.OnGameYear();
        }
        catch (System.Exception e)
        {
            // 这是原版每年的对象更新入口，异常穿出去会打断整年结算。
            UnityEngine.Debug.LogWarning("[CN_Lineage] 年度谱系调度异常：" + e);
        }

        try
        {
            // 宪法 5.5.8／5.6：不依赖原版 AI 心跳，每游戏年主动巡检空悬与无地之国。
            using (YearlyPerfDump.Sub(YearlyPerfDump.StepVacancy))
            using (PerfProbe.Measure("Yearly.VacancySweep"))
                PatriarchalSystem.SweepVacancies();
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 空悬年度巡检异常：" + e);
        }

        try
        {
            if (LineageLedger.WorldReady)
            {
                using (YearlyPerfDump.Sub(YearlyPerfDump.StepObserveClans))
                using (PerfProbe.Measure("Yearly.ObserveClans"))
                    LineageLedger.ObserveClans();
#if !CN_SHARE
                RuntimeAuditBridge.ObserveEstateYear();
#endif
            }
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 氏族档案年度巡检异常：" + e);
        }

        try
        {
            using (YearlyPerfDump.Sub(YearlyPerfDump.StepCulture))
            using (PerfProbe.Measure("Yearly.Culture"))
                CultureTakeover.SweepAll();
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 文化接管年度巡检异常：" + e);
        }

        try
        {
            using (YearlyPerfDump.Sub(YearlyPerfDump.StepChiefTerms))
            using (PerfProbe.Measure("Yearly.ChiefTerms"))
                ClanChiefRecords.Annual();
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 宗子任期年度巡检异常：" + e);
        }

        (int land, int population)? imperialWorldTotals = null;
        try
        {
            // 宪法 5.8：帝制年度判定。必须排在特质对账之前——皇帝/皇后/太子身份
            // 读的就是这一步刚写下的账本事实。
            using (YearlyPerfDump.Sub(YearlyPerfDump.StepImperial))
            using (PerfProbe.Measure("Yearly.Imperial"))
            {
                imperialWorldTotals = ImperialSystem.Annual();
                OrthodoxPeace.Annual();
            }
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 帝制年度判定异常：" + e);
        }

        try
        {
            using (YearlyPerfDump.Sub(YearlyPerfDump.StepDynastyPhase))
            using (PerfProbe.Measure("Yearly.DynastyPhase"))
                DynastyPhaseSystem.Annual(imperialWorldTotals);
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 帝朝阶段年度观察异常：" + e);
        }

        try { using (PerfProbe.Measure("Yearly.CivilUprising")) CivilUprisingSystem.Annual(); }
        catch (System.Exception e) { UnityEngine.Debug.LogWarning("[CN_Lineage] 民变年度巡检异常：" + e); }

        try { using (PerfProbe.Measure("Yearly.Magistrates")) MagistrateService.ReviewAll(); }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 太守考课巡检异常：" + e);
        }

        try { using (PerfProbe.Measure("Yearly.Officers")) MilitaryOfficerService.ReviewAll(); }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 都尉考课巡检异常：" + e);
        }

        try
        {
            // 先采本年治绩再对账家风，避免用上一年的分数锁定百年家风（分则 T8）。
            if (LineageLedger.WorldReady)
                using (PerfProbe.Measure("Yearly.CityMerits")) LineageLedger.ObserveAnnualCityMerits();
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 年度城市治绩观察异常：" + e);
        }

        try
        {
            if (LineageLedger.WorldReady)
                using (PerfProbe.Measure("Yearly.Lingyan")) LineageLedger.ObserveLingyanHonors();
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 凌烟阁留史年度观察异常：" + e);
        }

        try
        {
            // 分则 T2.7：身份特质每年对账一次。事件漏了（旧档、读档、外部改人）
            // 靠这一步补齐或摘除；全量遍历活人，不依赖任何脏标记。
            using (YearlyPerfDump.Sub(YearlyPerfDump.StepTraits))
            using (PerfProbe.Measure("Yearly.Traits"))
            {
                PatriarchalSystem.SweepHeirDesignations();
                TraitLifecycle.ReconcileAll();
            }
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 特质年度对账异常：" + e);
        }

        try
        {
            using (YearlyPerfDump.Sub(YearlyPerfDump.StepObserveYear))
            using (PerfProbe.Measure("Yearly.ObserveYear"))
                ChronicleYearly.ObserveYear();
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Chronicle] 年度人口观察异常：" + e);
        }

        YearlyPerfDump.End();
    }

    [Hotfixable]
    private static void before_mapbox_update()
    {
#if !CN_SHARE
        SlowWatch.Frame();
#endif
        VeteranService.AdvanceService();
        try { ClanBranchMigration.ProcessReunion(); }
        catch (System.Exception e) { ModClass.LogWarning("[CN_Lineage] 宗子团聚异常：" + e.Message); }

#if !CN_SHARE
        // D183：编年/账本事件只标脏，整份诊断快照改在帧边界写，避免叠在分宗、即位这些时刻上。
        // 帧内无待写时只是一次布尔判断。
        try { using (PerfProbe.Measure("Frame.DiagnosticFlush")) GenealogyArchive.FlushIfPending(); }
        catch (System.Exception) { }
#endif

        using (PerfProbe.Measure("Frame.PrepareSaveBlocks")) GenealogyArchive.PrepareSaveBlocks();

        // 年度脏族巡检的帧泵：每帧至多一族（10–15 ms），把原本一次 0.4 s 的年度批摊开。
        // 队列空时只是一次计数判断；换了地图/读档中途会自行作废。
        try { using (PerfProbe.Measure("Frame.ClanSweep")) PatriarchalSystem.PumpPendingClanSweep(); }
        catch (System.Exception) { }
    }

    [Hotfixable]
    private static void after_set_leader(City __instance, Actor pActor)
    {
        try
        {
            if (__instance != null) PatriarchalSystem.MarkKingdomForRetry(__instance.kingdom);
            PatriarchalSystem.MarkKingdomForRetry(pActor);
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 城主变更重试标记异常：" + e);
        }
    }

    [Hotfixable]
    private static void before_remove_leader(City __instance)
    {
        try
        {
            if (__instance != null) PatriarchalSystem.MarkKingdomForRetry(__instance.kingdom);
        }
        catch (System.Exception e)
        {
            UnityEngine.Debug.LogWarning("[CN_Lineage] 城主移除重试标记异常：" + e);
        }
    }
}
