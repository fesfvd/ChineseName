using System.Collections.Generic;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// 分宗迁移计划（纯逻辑）：给定「按距别子由近到远排好的合法后代 id」，按新族人数上限
    /// 切出能迁走的那一段。
    ///
    /// 规则：
    ///   - 不设「向下四代」硬截断：第五代、第六代的合法后代照样迁；
    ///   - 迁到上限就停，剩下的人留在原族，由调用方记录数量；
    ///   - pMaxMembers &lt;= 0 表示不限（原版 getMaxMembers 返回 0 就是「不限」）。
    /// </summary>
    public static class ClanBranchPlanner
    {
        public struct Plan
        {
            public List<long> Move;
            public int LeftBehind;
        }

        public static Plan Build(IReadOnlyList<long> pOrderedDescendants, int pCurrentMembers,
            int pMaxMembers, System.Func<long, bool> pEligible = null)
        {
            var plan = new Plan();
            plan.Move = new List<long>();
            plan.LeftBehind = 0;

            if (pOrderedDescendants == null) return plan;

            int total = pCurrentMembers > 0 ? pCurrentMembers : 0;

            for (int i = 0; i < pOrderedDescendants.Count; i++)
            {
                long id = pOrderedDescendants[i];
                if (id <= 0L || (pEligible != null && !pEligible(id))) continue;

                if (pMaxMembers > 0 && total >= pMaxMembers)
                {
                    plan.LeftBehind++;
                    continue;
                }

                plan.Move.Add(id);
                total++;
            }

            return plan;
        }
    }
}
