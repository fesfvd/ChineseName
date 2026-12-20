using System;
using System.Collections.Generic;
using Chinese_Name.lineage;

namespace Chinese_Name.debug;

internal static class PeerageSuccession29
{
    internal static int NextGrade(int grade, bool perpetual = false) => !perpetual && grade <= 5 ? grade - 1 : grade;

    internal static KingdomCandidate Select(KingdomSuccessionRequest request, Func<long, bool> alreadyHolds)
    {
        foreach (var entry in SuccessionKernel.RankKingPool(request))
            if (!alreadyHolds(entry.Candidate.Id)) return entry.Candidate;
        return null;
    }

    internal static KingdomCandidate Candidate(long id, bool female, bool adult, GenealogyProof proof,
        GenealogyRepository repository)
    {
        var facts = GenealogyPathFacts.BuildVerified(repository, proof);
        return new KingdomCandidate
        {
            Id = id, Alive = true, Eligible = true, InKingdom = true, Female = female, Adult = adult, Proof = proof,
            BirthOrder = facts.BirthOrder, ConsortClass = facts.ConsortClass,
            PathConsort = facts.Consorts, PathBirthOrder = facts.Orders
        };
    }

    internal static KingdomCandidate PossibleChild(GenealogyProof parent, GenealogyRepository repository, GenderLaw gender)
    {
        // 用已知父房和可能的最优子序评估这处缺证能否挡住现有候选。
        var path = new long[parent.Path.Length + 1];
        parent.Path.CopyTo(path, 0);
        path[path.Length - 1] = -1;
        var proof = new GenealogyProof(parent.Kind, parent.RootId, parent.CommonAncestorId,
            parent.UpDepth, parent.DownDepth + 1, path);
        long id = parent.RootId != long.MaxValue ? long.MaxValue : long.MaxValue - 1;
        var gap = Candidate(id, gender == GenderLaw.FemaleOnly, true, proof, repository);
        gap.PathConsort[path.Length - 1] = gap.ConsortClass = 1;
        gap.PathBirthOrder[path.Length - 1] = gap.BirthOrder = 1;
        return gap;
    }

    internal static bool MayPrecede(List<KingdomCandidate> gaps, KingdomCandidate candidate, KingdomSuccessionRequest request)
    {
        if (gaps.Count == 0) return false;
        if (gaps.Contains(null)) return true;
        var pool = new List<KingdomCandidate>(request.Candidates);
        pool.AddRange(gaps);
        var uncertain = new HashSet<KingdomCandidate>(gaps);
        var comparison = new KingdomSuccessionRequest
        {
            PreviousId = request.PreviousId, Gender = request.Gender, Descent = request.Descent, Candidates = pool
        };
        foreach (var entry in SuccessionKernel.RankKingPool(comparison))
        {
            if (uncertain.Contains(entry.Candidate)) return true;
            if (entry.Candidate == candidate) return false;
        }
        return false;
    }
}
