using System;
using System.Collections.Generic;
using Chinese_Name.constants;

namespace Chinese_Name.lineage
{
    /// <summary>已通过在世、属国与建国资格审查的一条宗室宣称；不以族姓代替血缘。</summary>
    public sealed class RestorationCandidate
    {
        public long ActorId;
        public long SourceKingdomId;
        public int SourceDynastyIndex;
        public int EndedYear;
    }

    /// <summary>宪法9.5：给定随机输入的纯选人规则，不改变日常继承排序。</summary>
    public static class RestorationCore
    {
        public static bool IsRoyal(GenealogyRepository repository, long founderId,
            long actorId, DescentLaw descent)
        {
            if (founderId <= 0L || actorId <= 0L) return false;
            return founderId == actorId || (repository != null &&
                repository.IsLegalDescendant(founderId, actorId, descent));
        }

        public static RestorationCandidate Select(IReadOnlyList<RestorationCandidate> candidates,
            double royalRoll, double candidateRoll)
        {
            if (candidates == null || royalRoll < 0d || double.IsNaN(royalRoll) ||
                royalRoll >= LineageRules.RESTORATION_ROYAL_PERCENT / 100d ||
                candidateRoll < 0d || candidateRoll >= 1d || double.IsNaN(candidateRoll)) return null;
            var ordered = new List<RestorationCandidate>();
            foreach (RestorationCandidate candidate in candidates)
                if (candidate != null && candidate.ActorId > 0L && candidate.SourceKingdomId > 0L &&
                    candidate.SourceDynastyIndex > 0 && candidate.EndedYear >= 0)
                    ordered.Add(candidate);
            ordered.Sort(Compare);
            var unique = new List<RestorationCandidate>();
            foreach (RestorationCandidate candidate in ordered)
                if (unique.Count == 0 || unique[unique.Count - 1].ActorId != candidate.ActorId)
                    unique.Add(candidate);
            return unique.Count == 0 ? null : unique[(int)(candidateRoll * unique.Count)];
        }

        public static RestorationCandidate SelectLeader(IReadOnlyList<RestorationCandidate> candidates,
            long originalId, double royalRoll, double candidateRoll)
        {
            RestorationCandidate result = Select(candidates, royalRoll, candidateRoll);
            if (result != null || candidates == null) return result;
            var original = new List<RestorationCandidate>();
            foreach (RestorationCandidate candidate in candidates)
                if (candidate != null && candidate.ActorId == originalId) original.Add(candidate);
            return Select(original, 0d, 0d);
        }

        private static int Compare(RestorationCandidate a, RestorationCandidate b)
        {
            int result = a.ActorId.CompareTo(b.ActorId);
            if (result != 0) return result;
            result = b.EndedYear.CompareTo(a.EndedYear);
            if (result != 0) return result;
            result = b.SourceKingdomId.CompareTo(a.SourceKingdomId);
            return result != 0 ? result : b.SourceDynastyIndex.CompareTo(a.SourceDynastyIndex);
        }
    }
}
