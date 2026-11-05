using System;
using System.Collections.Generic;
using Chinese_Name.utils;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// 绝嗣搜索的结果。血亲列表按「距故王代数 → 出生序 → 成人 → id」排好；
    /// 只有血亲为空时才给城主列表，血亲永远排在城主前面。
    /// </summary>
    public sealed class ExtinctionPlan
    {
        public IReadOnlyList<long> BloodCandidates = Array.Empty<long>();
        public IReadOnlyList<long> CityCandidates = Array.Empty<long>();
        public bool Truncated;
    }

    /// <summary>
    /// 绝嗣遍历。只依赖 KinGraph / GenealogyRepository，不引用 Actor、Kingdom、Clan。
    ///
    /// 与旧 ExtinctionFinder 的区别：
    ///   1. 种子是故王的全部合法子女，不是「全族任意女性」，也不再只从女儿起算；
    ///   2. 中间人不合格、已死、已婚外地、已是别国国王，都继续展开其子女，
    ///      不会因为中间人不能继位就把更下一代的合格孙辈藏掉；
    ///   3. 只沿合法单线（父系只走父、母系只走母、平权双线）下探；
    ///   4. 血亲为空才给城主，绝不把无血缘城主插到血亲前面。
    /// </summary>
    public sealed class LineageExtinctionSearch
    {
        private struct Hit
        {
            public long Id;
            public int Depth;
        }

        private readonly KinGraph _graph;
        private readonly GenealogyRepository _repository;

        public LineageExtinctionSearch(KinGraph pGraph)
        {
            _graph = pGraph ?? new KinGraph();
            _repository = new GenealogyRepository(_graph);
        }

        public ExtinctionPlan Build(long pDeadKingId, GenderLaw pGender, DescentLaw pDescent,
            Func<long, bool> pIsEligible, Func<long, bool> pIsSpouse,
            IReadOnlyList<long> pCityCandidates, Func<long, bool> pIsAdult = null)
        {
            ExtinctionPlan plan = new ExtinctionPlan();
            if (pDeadKingId <= 0L) return plan;

            List<long> seeds = new List<long>(_repository.LegalChildren(pDeadKingId, pDescent));
            SortByBirth(seeds);

            HashSet<long> visited = new HashSet<long>();
            visited.Add(pDeadKingId);

            Queue<Hit> queue = new Queue<Hit>();
            for (int i = 0; i < seeds.Count; i++)
            {
                long seed = seeds[i];
                if (seed <= 0L || !visited.Add(seed)) continue;
                queue.Enqueue(new Hit { Id = seed, Depth = 1 });
            }

            List<Hit> blood = new List<Hit>();
            int guard = 0;
            int limit = _graph.Count + 1;

            while (queue.Count > 0)
            {
                if (++guard > limit)
                {
                    // 谱系损坏（成环或数据异常）。停止遍历并显式记录，不静默接受半截结果。
                    plan.Truncated = true;
                    break;
                }

                Hit hit = queue.Dequeue();
                if (hit.Id <= 0L || hit.Id == pDeadKingId) continue;

                // 配偶不是宗亲，不能继位；但配偶的子女仍可能承故王血统，所以只跳过本人，继续下探。
                bool spouse = pIsSpouse != null && pIsSpouse(hit.Id);
                if (!spouse && (pIsEligible == null || pIsEligible(hit.Id))) blood.Add(hit);

                IReadOnlyList<long> children = _repository.LegalChildren(hit.Id, pDescent);
                for (int i = 0; i < children.Count; i++)
                {
                    long child = children[i];
                    if (child <= 0L || !visited.Add(child)) continue;
                    queue.Enqueue(new Hit { Id = child, Depth = hit.Depth + 1 });
                }
            }

            blood.Sort(delegate(Hit pA, Hit pB)
            {
                int compare = pA.Depth.CompareTo(pB.Depth);
                if (compare != 0) return compare;

                compare = BirthOf(pA.Id).CompareTo(BirthOf(pB.Id));
                if (compare != 0) return compare;

                bool adult_a = pIsAdult != null && pIsAdult(pA.Id);
                bool adult_b = pIsAdult != null && pIsAdult(pB.Id);
                compare = adult_b.CompareTo(adult_a);
                if (compare != 0) return compare;

                return pA.Id.CompareTo(pB.Id);
            });

            if (blood.Count > 0)
            {
                long[] ids = new long[blood.Count];
                for (int i = 0; i < blood.Count; i++) ids[i] = blood[i].Id;
                plan.BloodCandidates = ids;
                return plan;
            }

            plan.CityCandidates = FilterCity(pDeadKingId, pIsSpouse, pCityCandidates);
            return plan;
        }

        private IReadOnlyList<long> FilterCity(long pDeadKingId, Func<long, bool> pIsSpouse,
            IReadOnlyList<long> pCityCandidates)
        {
            if (pCityCandidates == null || pCityCandidates.Count == 0) return Array.Empty<long>();

            List<long> result = new List<long>();
            HashSet<long> seen = new HashSet<long>();

            for (int i = 0; i < pCityCandidates.Count; i++)
            {
                long id = pCityCandidates[i];
                if (id <= 0L || id == pDeadKingId) continue;
                if (pIsSpouse != null && pIsSpouse(id)) continue;
                if (!seen.Add(id)) continue;
                result.Add(id);
            }

            return result;
        }

        private void SortByBirth(List<long> pIds)
        {
            pIds.Sort(delegate(long pA, long pB)
            {
                int compare = BirthOf(pA).CompareTo(BirthOf(pB));
                if (compare != 0) return compare;
                return pA.CompareTo(pB);
            });
        }

        private int BirthOf(long pId)
        {
            KinNode node;
            if (!_graph.TryGet(pId, out node)) return int.MaxValue;
            return node.birth == KinNode.UNKNOWN_BIRTH ? int.MaxValue : node.birth;
        }
    }
}
