using System;
using Chinese_Name.lineage;
using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>
        /// 宗族巡检与入族的纯逻辑推演（宪法 8.1.5 / 8.3.1 / 8.3.7 / 8.4.4 / 8.5.2）。
        /// 直接链接 Code/Utils/ClanSweepCore.cs 本体，只验判定，不验游戏里的触发时机：
        /// 软水位 / 硬保险丝、出生入族的直系例外、巡检节拍、建族分流、分宗配额。
        /// </summary>
        private static void RunClanSweep()
        {
            HardLimitScalesWithSoftLimit();
            AdmissionFollowsSoftAndHardLimits();
            ShouldSweepStartsAtSoftLimit();
            PeriodIndexFloorsNegativeYears();
            PeriodDueOnlyWhenPeriodChanges();
            SplitAllowedOnlyOncePerPeriod();
            FullRecalcFollowsInterval();
            FoundingRoutePrefersOriginThenBranch();
            LegitFounderFollowsDynastyRecord();
            SplitQuotaIsNeverNegative();
        }

        /// <summary>
        /// 合法太祖（宪法 8.3.7）：本人即太祖；旧档没有 authority 键（None）或只有半套
        /// Dynastic 时只放行现任国王；临时法统（Provisional）不是太祖，国王也不放行。
        /// </summary>
        private static void LegitFounderFollowsDynastyRecord()
        {
            ExpectFlag("太祖·本人即太祖",
                ClanSweepCore.IsLegitFounder(PolityAuthority.Dynastic, 7L, 7L, false), true);
            ExpectFlag("太祖·有太祖记录但不是本人",
                ClanSweepCore.IsLegitFounder(PolityAuthority.Dynastic, 7L, 8L, true), false);
            ExpectFlag("太祖·旧档无 authority，现任国王",
                ClanSweepCore.IsLegitFounder(PolityAuthority.None, -1L, 9L, true), true);
            ExpectFlag("太祖·旧档无 authority，非国王",
                ClanSweepCore.IsLegitFounder(PolityAuthority.None, -1L, 9L, false), false);
            ExpectFlag("太祖·半套 Dynastic（无 founder），现任国王",
                ClanSweepCore.IsLegitFounder(PolityAuthority.Dynastic, -1L, 9L, true), true);
            ExpectFlag("太祖·临时法统即使国王也不放行",
                ClanSweepCore.IsLegitFounder(PolityAuthority.Provisional, -1L, 9L, true), false);
            // 太祖记录在、但太祖已亡/离国：现任国王补立根族，否则整国永久无根（审查 S9）。
            ExpectFlag("太祖·太祖已亡，现任国王补立",
                ClanSweepCore.IsLegitFounder(PolityAuthority.Dynastic, 7L, 8L, true, true), true);
            ExpectFlag("太祖·太祖已亡，非国王仍不放行",
                ClanSweepCore.IsLegitFounder(PolityAuthority.Dynastic, 7L, 8L, false, true), false);
            ExpectFlag("太祖·太祖仍可立族时国王不补立",
                ClanSweepCore.IsLegitFounder(PolityAuthority.Dynastic, 7L, 8L, true, false), false);
            ExpectFlag("太祖·临时法统下即使太祖已亡也不补立",
                ClanSweepCore.IsLegitFounder(PolityAuthority.Provisional, 7L, 8L, true, true), false);
        }

        /// <summary>硬保险丝 = 软水位 × 3 / 2，整数向下取整；软水位非法时返回 0。</summary>
        private static void HardLimitScalesWithSoftLimit()
        {
            Expect("硬保险丝·软水位 48 → 72", ClanSweepCore.HardLimit(48), 72);
            Expect("硬保险丝·软水位 96 → 144", ClanSweepCore.HardLimit(96), 144);
            Expect("硬保险丝·软水位 192 → 288", ClanSweepCore.HardLimit(192), 288);
            Expect("硬保险丝·软水位 0 视为未配置上限", ClanSweepCore.HardLimit(0), 0);
            Expect("硬保险丝·软水位 1 → 1（3/2 向下取整）", ClanSweepCore.HardLimit(1), 1);
            Expect("硬保险丝·软水位 47 → 70（70.5 向下取整）", ClanSweepCore.HardLimit(47), 70);
        }

        /// <summary>软水位以下正常入族；软水位到硬保险丝之间入族并标脏；硬线以上只有直系例外能进。</summary>
        private static void AdmissionFollowsSoftAndHardLimits()
        {
            const int soft = 48;

            ExpectAdmission("入族·soft=48 活人 47 未到软水位，正常入族", 47, soft, false,
                ClanAdmissionOutcome.Join);
            ExpectAdmission("入族·soft=48 活人 48 到软水位即入族标脏", 48, soft, false,
                ClanAdmissionOutcome.JoinAndQueue);
            ExpectAdmission("入族·soft=48 活人 71 仍在硬保险丝以下，入族标脏", 71, soft, false,
                ClanAdmissionOutcome.JoinAndQueue);
            ExpectAdmission("入族·soft=48 活人 72 到硬保险丝，非直系暂不入族", 72, soft, false,
                ClanAdmissionOutcome.Refuse);
            ExpectAdmission("入族·soft=48 活人 72 直系例外仍入族标脏", 72, soft, true,
                ClanAdmissionOutcome.JoinAndQueue);
            ExpectAdmission("入族·soft=48 活人 200 远超硬保险丝，非直系暂不入族", 200, soft, false,
                ClanAdmissionOutcome.Refuse);
            ExpectAdmission("入族·soft=48 活人 200 直系例外不被硬保险丝挡住", 200, soft, true,
                ClanAdmissionOutcome.JoinAndQueue);

            ExpectAdmission("入族·soft=0 视为未配置上限，一律入族", 200, 0, false,
                ClanAdmissionOutcome.Join);
            ExpectAdmission("入族·活人 -5 按 0 计，视为未到软水位", -5, soft, false,
                ClanAdmissionOutcome.Join);

            ExpectAdmission("入族·soft=96 活人 95 未到软水位", 95, 96, false,
                ClanAdmissionOutcome.Join);
            ExpectAdmission("入族·soft=96 活人 96 到软水位", 96, 96, false,
                ClanAdmissionOutcome.JoinAndQueue);
            ExpectAdmission("入族·soft=96 活人 143 仍在硬线（144）以下", 143, 96, false,
                ClanAdmissionOutcome.JoinAndQueue);
            ExpectAdmission("入族·soft=96 活人 144 到硬保险丝，非直系拒收", 144, 96, false,
                ClanAdmissionOutcome.Refuse);

            ExpectAdmission("入族·soft=192 活人 192 到软水位", 192, 192, false,
                ClanAdmissionOutcome.JoinAndQueue);
            ExpectAdmission("入族·soft=192 活人 287 仍在硬线（288）以下", 287, 192, false,
                ClanAdmissionOutcome.JoinAndQueue);
            ExpectAdmission("入族·soft=192 活人 288 到硬保险丝，非直系拒收", 288, 192, false,
                ClanAdmissionOutcome.Refuse);
        }

        /// <summary>巡检只看软水位；未配置上限（soft &lt;= 0）时永不进脏集。</summary>
        private static void ShouldSweepStartsAtSoftLimit()
        {
            ExpectFlag("巡检水位·活人 47 未到 soft=48", ClanSweepCore.ShouldSweep(47, 48), false);
            ExpectFlag("巡检水位·活人 48 正好到 soft=48", ClanSweepCore.ShouldSweep(48, 48), true);
            ExpectFlag("巡检水位·活人 191 已越过 soft=48", ClanSweepCore.ShouldSweep(191, 48), true);
            ExpectFlag("巡检水位·soft=0 未配置上限，不进脏集", ClanSweepCore.ShouldSweep(500, 0), false);
        }

        /// <summary>周期序号用 floor，负数年份不能靠整数除法向 0 截断。</summary>
        private static void PeriodIndexFloorsNegativeYears()
        {
            const int interval = 10;

            Expect("周期序号·year=0 interval=10 落在第 0 期", ClanSweepCore.PeriodIndex(0, interval), 0);
            Expect("周期序号·year=9 仍在第 0 期", ClanSweepCore.PeriodIndex(9, interval), 0);
            Expect("周期序号·year=10 进入第 1 期", ClanSweepCore.PeriodIndex(10, interval), 1);
            Expect("周期序号·year=19 仍在第 1 期", ClanSweepCore.PeriodIndex(19, interval), 1);
            Expect("周期序号·year=20 进入第 2 期", ClanSweepCore.PeriodIndex(20, interval), 2);
            Expect("周期序号·year=-1 按 floor 落在第 -1 期", ClanSweepCore.PeriodIndex(-1, interval), -1);
            Expect("周期序号·year=-10 按 floor 落在第 -1 期", ClanSweepCore.PeriodIndex(-10, interval), -1);
            Expect("周期序号·year=-11 按 floor 落在第 -2 期", ClanSweepCore.PeriodIndex(-11, interval), -2);
        }

        /// <summary>周期序号变了才巡检；last &lt; 0 视为从未跑过；间隔非法时一律巡检。</summary>
        private static void PeriodDueOnlyWhenPeriodChanges()
        {
            const int interval = 10;

            ExpectFlag("巡检节拍·last=-1 视为从未跑过（year=0）",
                ClanSweepCore.PeriodDue(0, interval, -1), true);
            ExpectFlag("巡检节拍·last=-1 视为从未跑过（year=19）",
                ClanSweepCore.PeriodDue(19, interval, -1), true);
            ExpectFlag("巡检节拍·同一周期内不重复跑（year=19 last=1）",
                ClanSweepCore.PeriodDue(19, interval, 1), false);
            ExpectFlag("巡检节拍·进入下一周期才跑（year=20 last=1）",
                ClanSweepCore.PeriodDue(20, interval, 1), true);
            ExpectFlag("巡检节拍·interval=0 视为未配置，一律跑",
                ClanSweepCore.PeriodDue(20, 0, 2), true);
            ExpectFlag("巡检节拍·interval=-5 视为未配置，一律跑",
                ClanSweepCore.PeriodDue(20, -5, 2), true);
        }

        /// <summary>每族每周期只允许分宗一次：比的是周期序号，不是累计次数。</summary>
        private static void SplitAllowedOnlyOncePerPeriod()
        {
            ExpectFlag("分宗名额·本周期已分过（period=2 last=2）",
                ClanSweepCore.SplitAllowedInPeriod(2, 2), false);
            ExpectFlag("分宗名额·上周期分的不挡本周期（period=2 last=1）",
                ClanSweepCore.SplitAllowedInPeriod(2, 1), true);
        }

        /// <summary>全量复算按「距上次满 60 年」判断；last &lt; 0 视为从未做过，间隔非法时关闭。</summary>
        private static void FullRecalcFollowsInterval()
        {
            ExpectFlag("全量复算·last=-1 视为从未做过，立刻复算",
                ClanSweepCore.FullRecalcDue(100, 60, -1), true);
            ExpectFlag("全量复算·year=100 last=50 interval=60 未满，不复算",
                ClanSweepCore.FullRecalcDue(100, 60, 50), false);
            ExpectFlag("全量复算·year=110 last=50 interval=60 已满，复算",
                ClanSweepCore.FullRecalcDue(110, 60, 50), true);
            ExpectFlag("全量复算·interval=0 关闭复算",
                ClanSweepCore.FullRecalcDue(200, 0, -1), false);
        }

        /// <summary>
        /// 建族分流（宪法 8.3.1 顺序 + 8.3.7 单入口）：
        /// 归宗 → 入别支 → 别子立小宗 → 立根族 → 不建族；没有本宗也不会有「本宗满」。
        /// </summary>
        private static void FoundingRoutePrefersOriginThenBranch()
        {
            ExpectRoute("建族·有本宗且未满，归宗", true, false, false, false, true, true,
                ClanSweepRoute.JoinOrigin);
            ExpectRoute("建族·本宗已满、有可用别支且未满，入别支", true, true, true, false, true, true,
                ClanSweepRoute.JoinBranch);
            ExpectRoute("建族·本宗已满、无别支、有资格，别子立小宗", true, true, false, false, true, true,
                ClanSweepRoute.FoundSubline);
            ExpectRoute("建族·本宗与别支皆满、有资格，仍立小宗", true, true, true, true, true, true,
                ClanSweepRoute.FoundSubline);
            ExpectRoute("建族·无本宗、有资格且是合法太祖，立根族", false, false, false, false, true, true,
                ClanSweepRoute.FoundRoot);
            ExpectRoute("建族·无本宗、有资格但不是合法太祖，不建族", false, false, false, false, true, false,
                ClanSweepRoute.Cancel);
            ExpectRoute("建族·本宗已满且无立族资格，不建族", true, true, false, false, false, false,
                ClanSweepRoute.Cancel);
            ExpectRoute("建族·无本宗且无立族资格，不建族", false, false, false, false, false, false,
                ClanSweepRoute.Cancel);
        }

        /// <summary>配额的配置值写错（负数）时按 0 支处理，不当作无限制。</summary>
        private static void SplitQuotaIsNeverNegative()
        {
            Expect("分宗配额·配置 1 支", ClanSweepCore.SplitQuota(1), 1);
            Expect("分宗配额·配置 0 支", ClanSweepCore.SplitQuota(0), 0);
            Expect("分宗配额·配置 -1 按 0 支处理", ClanSweepCore.SplitQuota(-1), 0);
        }

        // ── 断言辅助（失败时带上入参与实际值） ──────────────────────

        private static void ExpectAdmission(string pName, int pLivingMembers, int pSoftLimit,
            bool pProtectedLine, ClanAdmissionOutcome pExpected)
        {
            ClanAdmissionOutcome actual = ClanSweepCore.DecideAdmission(pLivingMembers, pSoftLimit, pProtectedLine);
            if (actual == pExpected)
            {
                _passed++;
                if (_verbose) Console.WriteLine($"  ok   {pName} → {actual}");
                return;
            }

            Fail($"{pName}：活人 {pLivingMembers} / 软水位 {pSoftLimit} / 直系 {pProtectedLine}，" +
                 $"期望 {pExpected}({(int)pExpected})，实际 {actual}({(int)actual})");
        }

        private static void ExpectRoute(string pName, bool pHasOrigin, bool pOriginFull, bool pHasBranch,
            bool pBranchFull, bool pEligibleAsFounder, bool pIsLegitFounder, ClanSweepRoute pExpected)
        {
            ClanSweepRoute actual = ClanSweepCore.DecideFoundingRoute(pHasOrigin, pOriginFull, pHasBranch,
                pBranchFull, pEligibleAsFounder, pIsLegitFounder);
            if (actual == pExpected)
            {
                _passed++;
                if (_verbose) Console.WriteLine($"  ok   {pName} → {actual}");
                return;
            }

            Fail($"{pName}：本宗 {pHasOrigin}/{pOriginFull} / 别支 {pHasBranch}/{pBranchFull} / " +
                 $"资格 {pEligibleAsFounder} / 太祖 {pIsLegitFounder}，" +
                 $"期望 {pExpected}({(int)pExpected})，实际 {actual}({(int)actual})");
        }

        private static void ExpectFlag(string pName, bool pActual, bool pExpected)
        {
            if (pActual == pExpected)
            {
                _passed++;
                if (_verbose) Console.WriteLine($"  ok   {pName} → {pActual}");
                return;
            }

            Fail($"{pName}：期望 {pExpected}，实际 {pActual}");
        }
    }
}
