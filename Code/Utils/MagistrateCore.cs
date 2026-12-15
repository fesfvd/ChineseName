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
        public readonly bool Resident;
        public readonly bool RoyalClan;
        public readonly bool RoyalInLaw;
        public readonly bool FormerGovernor;
        public readonly int Stewardship;
        public readonly int Age;
        internal int AppointmentBonus => RoyalClan ? 2 : RoyalInLaw ? 1 : 0;
        internal long AppointmentScore => (long)Stewardship + AppointmentBonus;

        public MagistrateCandidate(long pId, bool pAdult, bool pFemale, bool pResident,
            bool pRoyalClan, bool pRoyalInLaw, int pStewardship, int pAge, bool formerGovernor = false)
        {
            Id = pId;
            Adult = pAdult;
            Female = pFemale;
            Resident = pResident;
            RoyalClan = pRoyalClan;
            RoyalInLaw = pRoyalInLaw;
            FormerGovernor = formerGovernor;
            Stewardship = pStewardship;
            Age = pAge;
        }
    }

    /// <summary>
    /// 太守任命的纯规则（宪法 2.7）：资格硬门 + 确定性次序。
    ///
    /// 硬门（2.7.2）：在世由调用方过滤，这里只判成年、族法性别、非国王、非现任太守。
    /// 普通外城居民不入候选，无族本城居民仍可凭才任职。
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
            if (!pCandidate.RoyalClan && !pCandidate.RoyalInLaw && !pCandidate.Resident && !pCandidate.FormerGovernor) return false;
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

        internal static HashSet<long> RoyalInLawClans(long royalClan, long spouseClan,
            bool matrilineal, KinNode ruler, KinNode? declaredHeir, System.Func<long, long> clanOf)
        {
            var clans = new HashSet<long>();
            if (royalClan <= 0 || ruler.id <= 0) return clans;
            void Include(long clanId)
            {
                if (clanId > 0 && clanId != royalClan) clans.Add(clanId);
            }
            long Parent(KinNode person) => matrilineal ? person.father : person.mother;
            Include(spouseClan);
            long parentId = Parent(ruler);
            if (parentId > 0) Include(clanOf(parentId));
            if (declaredHeir.HasValue)
            {
                long heirParent = Parent(declaredHeir.Value);
                if (heirParent > 0 && heirParent != parentId) Include(clanOf(heirParent));
            }
            return clans;
        }

        internal static long Review(IReadOnlyList<MagistrateCandidate> candidates, bool equalLaw,
            long kingId, MagistrateCandidate incumbent, bool mustLeave)
        {
            long winner = Pick(candidates, equalLaw, kingId, incumbent.Id);
            if (mustLeave || winner == None) return winner;
            foreach (MagistrateCandidate candidate in candidates)
                if (candidate.Id == winner && candidate.AppointmentScore > incumbent.AppointmentScore) return winner;
            return None;
        }

        internal static bool Better(MagistrateCandidate pLeft, MagistrateCandidate pRight)
        {
            int scoreOrder = pLeft.AppointmentScore.CompareTo(pRight.AppointmentScore);
            if (scoreOrder != 0) return scoreOrder > 0;
            if (pLeft.AppointmentBonus != pRight.AppointmentBonus) return pLeft.AppointmentBonus > pRight.AppointmentBonus;
            if (pLeft.Age != pRight.Age) return pLeft.Age > pRight.Age;
            return pLeft.Id < pRight.Id;
        }
    }
}
