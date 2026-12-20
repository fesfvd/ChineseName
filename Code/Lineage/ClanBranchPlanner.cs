using System.Collections.Generic;

namespace Chinese_Name.lineage
{
    /// <summary>按谱系顺序选取全部合格的原族后代。</summary>
    public static class ClanBranchPlanner
    {
        public static bool Ready(int generation, int threshold, int members, int minMembers,
            int families, int minFamilies, bool hasNextGeneration)
        {
            return generation >= threshold && members >= minMembers && families >= minFamilies && hasNextGeneration;
        }

        public static List<long> Build(IReadOnlyList<long> pOrderedDescendants,
            System.Func<long, bool> pEligible = null)
        {
            var plan = new List<long>();
            if (pOrderedDescendants == null) return plan;

            for (int i = 0; i < pOrderedDescendants.Count; i++)
            {
                long id = pOrderedDescendants[i];
                if (id <= 0L || (pEligible != null && !pEligible(id))) continue;

                plan.Add(id);
            }

            return plan;
        }
    }
}
