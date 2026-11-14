using System;
using System.Collections.Generic;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// 宗祧空位兜底（宪法 6.4.6）与锚点回填（6.4.7）的纯逻辑。
    ///
    /// 只做排序与选取：不读 Actor/Clan/World/DataS，不取时间，不掷骰。
    /// 生产入口是 PatriarchalSystem.EvaluateClanChief；调用方负责把族人与
    /// past_chiefs 整理成这里要的形状，并决定「可考」怎么判。
    /// </summary>
    public static class ChiefVacancyCore
    {
        /// <summary>可摄理的本族成员快照；调用方只放活人。</summary>
        public struct Member
        {
            public long Id;
            public bool Adult;
            public int Age;
            public bool Female;
        }

        /// <summary>
        /// 尊长摄理（6.4.6）：成人 → 族法性别 → 年长 → id 小的顺序择一。
        /// 三道门是有先后的：成年人优先，其次才看性别；同性别里再比年齿。
        /// 所以父系族里一位成年女性尊长会先于未成年的男童摄理（回传 pRelaxed），
        /// 而不是让一个孩子压过全族的长辈。
        /// 返回 0 表示族中无人可摄理。
        /// </summary>
        public static long PickSenior(IReadOnlyList<Member> pMembers, long pExcludeId,
            GenderLaw pGender, out bool pRelaxed)
        {
            pRelaxed = false;
            if (pMembers == null || pMembers.Count == 0) return 0L;

            long bestId = 0L;
            bool bestAdult = false;
            bool bestSexFit = false;
            int bestAge = int.MinValue;

            for (int i = 0; i < pMembers.Count; i++)
            {
                Member member = pMembers[i];
                if (member.Id <= 0L || member.Id == pExcludeId) continue;

                bool sexFit = SuccessionKernel.SexAllowed(member.Female, pGender);
                bool better;
                if (bestId == 0L) better = true;
                else if (member.Adult != bestAdult) better = member.Adult;
                else if (sexFit != bestSexFit) better = sexFit;
                else if (member.Age != bestAge) better = member.Age > bestAge;
                else better = member.Id < bestId;
                if (!better) continue;

                bestId = member.Id;
                bestAdult = member.Adult;
                bestSexFit = sexFit;
                bestAge = member.Age;
            }

            pRelaxed = bestId > 0L && !bestSexFit;
            return bestId;
        }

        /// <summary>
        /// 锚点回填（6.4.7）：自末向前取第一位可考 id；pChronological 是任期先后
        /// （原版 past_chiefs 的顺序），跳过非正 id 与 pKnown 判否者。返回 0 表示无锚点。
        /// </summary>
        public static long PickLastKnown(IReadOnlyList<long> pChronological, Func<long, bool> pKnown)
        {
            if (pChronological == null || pKnown == null) return 0L;

            for (int i = pChronological.Count - 1; i >= 0; i--)
            {
                long id = pChronological[i];
                if (id <= 0L) continue;
                if (pKnown(id)) return id;
            }

            return 0L;
        }
    }
}
