using System;
using System.Collections.Generic;
using Chinese_Name.lineage;

namespace Chinese_Name.utils
{
    /// <summary>按入队顺序推进，宗祧空缺另行提早安排。每帧取一族，跨年先续上批。</summary>
    internal sealed class ClanSweepQueue
    {
        private readonly HashSet<long> scheduled = new HashSet<long>();
        private readonly Queue<long> waiting = new Queue<long>();
        private readonly Queue<long> pending = new Queue<long>();

        public void Enqueue(long id)
        {
            if (scheduled.Add(id)) waiting.Enqueue(id);
        }

        public void Clear()
        {
            scheduled.Clear();
            waiting.Clear();
            pending.Clear();
        }

        public void BeginYear(int clanCount, int interval, Func<long, bool> vacant)
        {
            if (waiting.Count == 0) return;
            // 按全世界规模定额，避免队列变短时每年仅消化剩余的十分之一。
            // 最老的一批保留名额，空位从队尾另提一批，避免反复空悬挤掉普通族。
            int count = Math.Max(clanCount, scheduled.Count);
            int budget = 1 + (count - 1) / Math.Max(1, interval);
            if (pending.Count >= budget) return;
            int oldest = Math.Min(waiting.Count, budget - pending.Count);
            int priority = budget;
            var regular = new List<long>(oldest);
            int queued = waiting.Count;
            for (int i = 0; i < queued; i++)
            {
                long id = waiting.Dequeue();
                if (priority > 0 && vacant(id))
                {
                    pending.Enqueue(id);
                    priority--;
                }
                else if (i < oldest) regular.Add(id);
                else waiting.Enqueue(id);
            }
            foreach (long id in regular) pending.Enqueue(id);
        }

        public bool TryTake(out long id)
        {
            id = -1;
            if (pending.Count == 0) return false;
            id = pending.Dequeue();
            scheduled.Remove(id);
            return true;
        }
    }

    /// <summary>建族分流结果（宪法 8.3.1 / 8.3.7）。</summary>
    public enum ClanSweepRoute
    {
        /// <summary>有本宗即归宗。</summary>
        JoinOrigin = 0,

        /// <summary>无本宗、有立族资格且具太祖/补立资格或实际在任太守：立根族（tier 1）。</summary>
        FoundRoot = 3,

        /// <summary>不建族，保持无族（宪法 8.2.4）。</summary>
        Cancel = 4
    }

    /// <summary>宗族巡检与建族分流。人数影响巡检和分宗，族属依谱系确定。</summary>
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
        /// 立族年龄门（宪法 8.3.3）：在位国王优先于年龄，其余人须成年。
        /// </summary>
        public static bool MeetsFoundingAge(bool pAdult, bool pIsKing)
        {
            return pAdult || pIsKing;
        }

        /// <summary>本宗优先，根族另核资格。保留旧调用方传入的容量参数。</summary>
        public static ClanSweepRoute DecideFoundingRoute(bool pHasOrigin, bool pOriginFull,
            bool pHasBranch, bool pBranchFull, bool pEligibleAsFounder, bool pIsLegitFounder,
            bool pIsCityLeader = false)
        {
            if (pHasOrigin) return ClanSweepRoute.JoinOrigin;
            if (pEligibleAsFounder && (pIsLegitFounder || pIsCityLeader)) return ClanSweepRoute.FoundRoot;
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

        /// <summary>是否该做全量复算（每 60 游戏年一次；&lt; 0 视为从未做过）。</summary>
        public static bool FullRecalcDue(int pYear, int pIntervalYears, int pLastRecalcYear)
        {
            if (pIntervalYears <= 0) return false;
            if (pLastRecalcYear < 0) return true;

            return pYear - pLastRecalcYear >= pIntervalYears;
        }

    }
}
