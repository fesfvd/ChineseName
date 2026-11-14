using System.Collections.Generic;

namespace Chinese_Name.utils
{
    /// <summary>
    /// 一名候选太守的全部判据。只装纯数据，由 MagistrateService 从 Actor 翻译过来，
    /// 本文件因此可以被 Tools/sim 直链，不需要游戏类型（宪法 2.7）。
    /// </summary>
    public readonly struct MagistrateCandidate
    {
        public readonly long Id;
        public readonly bool Adult;
        public readonly bool Female;
        /// <summary>是否本城居民：次序里排第一档（2.7.3）。</summary>
        public readonly bool Resident;
        public readonly bool HasClan;
        public readonly int Age;

        public MagistrateCandidate(long pId, bool pAdult, bool pFemale, bool pResident,
            bool pHasClan, int pAge)
        {
            Id = pId;
            Adult = pAdult;
            Female = pFemale;
            Resident = pResident;
            HasClan = pHasClan;
            Age = pAge;
        }
    }

    /// <summary>
    /// 太守任命的纯规则（宪法 2.7）：资格硬门 + 确定性次序。
    ///
    /// 硬门（2.7.2）：在世由调用方过滤，这里只判成年、族法性别、非国王、非现任太守。
    /// 次序（2.7.3）：本城 → 有族 → 年长 → id 小者。全序、无随机，同一个世界状态必出同一个人，
    /// 免得每 tick 换一个太守把城市忠诚抖成噪声。
    /// </summary>
    public static class MagistrateCore
    {
        /// <summary>没有合格人选时的返回值。</summary>
        public const long None = -1L;

        /// <summary>族法性别门：平权法度男女皆可，父系只许男性（2.7.2）。</summary>
        public static bool SexAllowed(bool pFemale, bool pEqualLaw)
        {
            return pEqualLaw || !pFemale;
        }

        /// <summary>在位者是否仍合资格；不合即须改任（2.7.4）。</summary>
        public static bool KeepsSeat(bool pAdult, bool pFemale, bool pEqualLaw, bool pIsKing)
        {
            return pAdult && !pIsKing && SexAllowed(pFemale, pEqualLaw);
        }

        public static bool Eligible(MagistrateCandidate pCandidate, bool pEqualLaw,
            long pKingId, long pLeaderId)
        {
            if (pCandidate.Id < 0L) return false;
            if (!pCandidate.Adult) return false;
            if (!SexAllowed(pCandidate.Female, pEqualLaw)) return false;
            if (pCandidate.Id == pKingId) return false;
            if (pCandidate.Id == pLeaderId) return false;
            return true;
        }

        /// <summary>按 2.7.3 的次序选一人；无人合格返回 None（允许空缺，2.7.5）。</summary>
        public static long Pick(IReadOnlyList<MagistrateCandidate> pCandidates, bool pEqualLaw,
            long pKingId, long pLeaderId)
        {
            if (pCandidates == null) return None;

            bool has_best = false;
            MagistrateCandidate best = default(MagistrateCandidate);
            for (int i = 0; i < pCandidates.Count; i++)
            {
                MagistrateCandidate candidate = pCandidates[i];
                if (!Eligible(candidate, pEqualLaw, pKingId, pLeaderId)) continue;
                if (!has_best || Better(candidate, best))
                {
                    best = candidate;
                    has_best = true;
                }
            }

            return has_best ? best.Id : None;
        }

        /// <summary>次序比较：本城 → 有族 → 年长 → id 升序（全序，保证确定性）。</summary>
        private static bool Better(MagistrateCandidate pLeft, MagistrateCandidate pRight)
        {
            if (pLeft.Resident != pRight.Resident) return pLeft.Resident;
            if (pLeft.HasClan != pRight.HasClan) return pLeft.HasClan;
            if (pLeft.Age != pRight.Age) return pLeft.Age > pRight.Age;
            return pLeft.Id < pRight.Id;
        }
    }
}