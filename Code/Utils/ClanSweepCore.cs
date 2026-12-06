using System;
using Chinese_Name.lineage;

namespace Chinese_Name.utils
{
    /// <summary>入族判定结果（宪法 8.1.5 / 8.4.4）。</summary>
    public enum ClanAdmissionOutcome
    {
        /// <summary>正常入族，不触发巡检。</summary>
        Join = 0,

        /// <summary>入族，但该族已到软水位或直系例外越过硬保险丝，需要标记待分家。</summary>
        JoinAndQueue = 1,

        /// <summary>硬保险丝以上且不是直系：暂不入族，只记 origin_clan，成年后再走立族判定。</summary>
        Refuse = 2
    }

    /// <summary>建族分流结果（宪法 8.3.1 / 8.3.7）。</summary>
    public enum ClanSweepRoute
    {
        /// <summary>有本宗且未满：归宗。</summary>
        JoinOrigin = 0,

        /// <summary>本宗已满、有可用别支且未满：入别支。</summary>
        JoinBranch = 1,

        /// <summary>本宗已满、无可用别支、有立族资格：别子立小宗（tier 2）。</summary>
        FoundSubline = 2,

        /// <summary>无本宗、有立族资格且具太祖/补立资格或实际在任太守：立根族（tier 1）。</summary>
        FoundRoot = 3,

        /// <summary>不建族，保持无族（宪法 8.2.4）。</summary>
        Cancel = 4
    }

    /// <summary>
    /// 宗族巡检与入族的纯逻辑：软水位 / 硬保险丝、巡检节拍、建族分流。
    ///
    /// 只做判定，不碰 Actor / Clan / Kingdom，也不落盘。
    /// 生产代码负责把世界事实折算成参数并执行结果；Tools/sim 直接链本文件推演。
    /// 宪法条文：8.1.5（软水位与硬保险丝）、8.3.1 / 8.3.7（建族分流与单入口）、
    /// 8.4.4（出生入族与直系例外）、8.5.2（巡检节拍）。
    /// </summary>
    public static class ClanSweepCore
    {
        /// <summary>硬保险丝的相对倍数：软水位 × 3 / 2。</summary>
        public const int HARD_LIMIT_NUMERATOR = 3;

        /// <summary>硬保险丝的除数：与 <c>HARD_LIMIT_NUMERATOR</c>（3）配成 1.5 倍。</summary>
        public const int HARD_LIMIT_DENOMINATOR = 2;

        /// <summary>
        /// 硬保险丝 = 软水位 × 1.5（向下取整）。软水位 48 / 96 / 192 对应 72 / 144 / 288。
        /// 软水位非法（&lt;= 0，视为未配置上限）时返回 0，调用方不得据此拒收。
        /// </summary>
        public static int HardLimit(int pSoftLimit)
        {
            if (pSoftLimit <= 0) return 0;

            long hard = (long)pSoftLimit * HARD_LIMIT_NUMERATOR / HARD_LIMIT_DENOMINATOR;
            return hard > int.MaxValue ? int.MaxValue : (int)hard;
        }

        /// <summary>
        /// 出生/收族入族判定。
        /// 活人数低于软水位：正常入族；软水位到硬保险丝之间：入族并标脏（待分家）；
        /// 硬保险丝以上：只有直系例外可以入族，其余暂不入族。
        /// </summary>
        public static ClanAdmissionOutcome DecideAdmission(int pLivingMembers, int pSoftLimit,
            bool pProtectedLine)
        {
            if (pSoftLimit <= 0) return ClanAdmissionOutcome.Join;

            int count = pLivingMembers < 0 ? 0 : pLivingMembers;
            if (count < pSoftLimit) return ClanAdmissionOutcome.Join;

            int hard = HardLimit(pSoftLimit);
            // 软水位过小（1）时硬线可能等于软水位，退化为「越过软水位就标脏、不拒收」，
            // 不制造一条永远拒收的死线。
            if (hard <= pSoftLimit) return ClanAdmissionOutcome.JoinAndQueue;

            if (count < hard) return ClanAdmissionOutcome.JoinAndQueue;

            return pProtectedLine ? ClanAdmissionOutcome.JoinAndQueue : ClanAdmissionOutcome.Refuse;
        }

        /// <summary>
        /// 立族年龄门（宪法 8.3.3）：在位国王优先于年龄，其余人须成年。
        /// </summary>
        public static bool MeetsFoundingAge(bool pAdult, bool pIsKing)
        {
            return pAdult || pIsKing;
        }

        /// <summary>
        /// 建族分流（宪法 8.3.1 顺序 + 8.3.7 单入口）。
        /// 太祖/补立资格或实际在任太守可立根族；有本宗而本宗已满的人只能立小宗。
        /// </summary>
        public static ClanSweepRoute DecideFoundingRoute(bool pHasOrigin, bool pOriginFull,
            bool pHasBranch, bool pBranchFull, bool pEligibleAsFounder, bool pIsLegitFounder,
            bool pIsCityLeader = false)
        {
            if (pHasOrigin && !pOriginFull) return ClanSweepRoute.JoinOrigin;
            if (pHasOrigin && pOriginFull && pHasBranch && !pBranchFull) return ClanSweepRoute.JoinBranch;
            if (pHasOrigin && pOriginFull && pEligibleAsFounder) return ClanSweepRoute.FoundSubline;
            if (!pHasOrigin && pEligibleAsFounder && (pIsLegitFounder || pIsCityLeader))
                return ClanSweepRoute.FoundRoot;
            return ClanSweepRoute.Cancel;
        }

        /// <summary>
        /// 王朝来源的根族资格（宪法 8.3.7）：开国之君本人或下述国王补立情形。
        /// 太守资格由建族路由独立处理，不在这里授予太祖身份。
        /// 旧档没有 <c>polity_authority</c> 键（<see cref="PolityAuthority.None"/>）或只有
        /// 半套 Dynastic（有 authority、无 founder）时，只放行现任国王补立根族；
        /// Provisional 是临时持有人，不是太祖，即使他是国王也不放行。
        ///
        /// <paramref name="pFounderCannotFound"/> 处理「太祖记录在、但他再也不可能立族」：
        /// 太祖死在立族之前（战死、被废、或立族钩子没赶上），按旧实现整国永久没有根族，
        /// 此后每一代都成无族野人（审查 S9）。此时放行现任国王补立根族，太祖身份仍归太祖，
        /// 只把「立族」这一步补做——不换太祖、不改法统。
        /// </summary>
        public static bool IsLegitFounder(PolityAuthority pAuthority, long pFounderId,
            long pActorId, bool pIsKing, bool pFounderCannotFound = false)
        {
            if (pFounderId == pActorId) return true;

            // 临时法统（Provisional）不是太祖，补立根族也不适用：没有可继承的法统，
            // 根族立谁都是伪造。先按 authority 挡掉，再看太祖是否还能立族。
            if (pAuthority == PolityAuthority.Provisional) return false;

            if (pFounderId > 0L) return pIsKing && pFounderCannotFound;

            return pIsKing && (pAuthority == PolityAuthority.Dynastic ||
                               pAuthority == PolityAuthority.None);
        }

        /// <summary>该族是否已到软水位，需要进待分家脏集。</summary>
        public static bool ShouldSweep(int pLivingMembers, int pSoftLimit)
        {
            return pSoftLimit > 0 && pLivingMembers >= pSoftLimit;
        }

        /// <summary>
        /// 年份所属的巡检周期序号（向下取整；年份为负时也按 floor 处理）。
        /// 用周期序号比较而不是累计计数：读旧档、世界年份回退都不会重复触发。
        /// </summary>
        public static int PeriodIndex(int pYear, int pIntervalYears)
        {
            if (pIntervalYears <= 0) return 0;
            if (pYear >= 0) return pYear / pIntervalYears;

            return -((-pYear + pIntervalYears - 1) / pIntervalYears);
        }

        /// <summary>本年度是否该跑一次巡检（周期序号变了才跑；&lt; 0 视为从未跑过）。</summary>
        public static bool PeriodDue(int pYear, int pIntervalYears, int pLastPeriod)
        {
            if (pIntervalYears <= 0) return true;

            return pLastPeriod < 0 || PeriodIndex(pYear, pIntervalYears) != pLastPeriod;
        }

        /// <summary>本周期该族是否还有分宗名额（每族每周期最多 MAX_BRANCH_SPLIT_PER_CHIEF 支）。</summary>
        public static bool SplitAllowedInPeriod(int pPeriod, int pLastSplitPeriod)
        {
            return pLastSplitPeriod != pPeriod;
        }

        /// <summary>是否该做全量复算（每 60 游戏年一次；&lt; 0 视为从未做过）。</summary>
        public static bool FullRecalcDue(int pYear, int pIntervalYears, int pLastRecalcYear)
        {
            if (pIntervalYears <= 0) return false;
            if (pLastRecalcYear < 0) return true;

            return pYear - pLastRecalcYear >= pIntervalYears;
        }

        /// <summary>配额取非负；配置写错（负数）时按 0 支处理，不当作无限制。</summary>
        public static int SplitQuota(int pConfigured)
        {
            return pConfigured < 0 ? 0 : pConfigured;
        }
    }
}
