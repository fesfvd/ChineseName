using System;
using System.Collections.Generic;
using System.Diagnostics;
using Chinese_Name.utils;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// 谱系证明层。只依赖 KinGraph / KinNode，不引用 Actor、Kingdom、Clan、UnityEngine。
    ///
    /// 约定：
    ///   1. Path 端点固定为 root → candidate。直系是从 root 一路向下到 candidate；
    ///      旁支是 root 上行到共同祖先，再下行到 candidate。
    ///   2. Path 长度必须等于 UpDepth + DownDepth + 1，且 Path[UpDepth] == CommonAncestorId。
    ///   3. 合法单线只认显式 father / mother 槽。父系只走 father，母系只走 mother，
    ///      平权才同时走两者。parent1/parent2 只是血亲展示边，绝不拿来冒充合法继承线。
    ///   4. 父/母 id >= 0 但图中没有节点、路径断裂、成环、或重复访问导致路径不连续，一律 Unknown。
    ///   5. 不设固定八代上限；用 graph.Count + 1 防环。
    ///   6. 只有两边合法祖先闭包都完整耗尽且没有共同祖先，才返回 Unrelated。
    ///      任一侧在耗尽前遇到缺失节点，返回 Unknown。
    ///   7. candidate 是 root 的祖先时返回 Collateral、DownDepth = 0；
    ///      它不是可继承的旁支，由宪法 DownDepth >= 1 自然排除。
    ///   8. LivingIntermediaryId 只作诊断：取 candidate 上行到共同祖先这一段中，
    ///      除两端外最近的存活节点；没有则 -1，不参与排序。
    ///
    /// 从 P1 起，向上 BFS、子嗣邻接与出生序都走 KinIndex（按 KinGraph.Revision 缓存）。
    /// 本类仍持有同一套判断口径，索引只是把「每次都扫全图」换成一次建表。
    /// </summary>
    public sealed class GenealogyRepository
    {
        private readonly KinGraph _graph;
        private readonly KinIndex _index;

        public GenealogyRepository(KinGraph pGraph)
            : this(pGraph, null)
        {
        }

        /// <param name="pIndex">调用方已建好的索引；与 pGraph 不匹配时忽略并重建。</param>
        public GenealogyRepository(KinGraph pGraph, KinIndex pIndex)
        {
            _graph = pGraph ?? new KinGraph();
            _index = pIndex != null && ReferenceEquals(pIndex.Graph, _graph)
                ? pIndex
                : KinIndex.For(_graph);
        }

        public KinGraph Graph { get { return _graph; } }

        public KinIndex Index { get { return _index; } }

        public GenealogyProof Prove(long pRootId, long pCandidateId, DescentLaw pDescent)
        {
            ProofTiming timing = default;
            return Prove(pRootId, pCandidateId, pDescent, ref timing);
        }

        internal struct ProofTiming
        {
            internal long IndexReady, RootReady, CandidateReady, SearchDone;
            internal int RootCount, CandidateCount;
            internal bool RootCached, CandidateCached;
        }

        internal GenealogyProof Prove(long pRootId, long pCandidateId, DescentLaw pDescent, ref ProofTiming timing)
        {
            if (_graph == null || pRootId < 0L || pCandidateId < 0L || pRootId == pCandidateId)
                return GenealogyProof.Unknown(pRootId);
            if (!_graph.Contains(pRootId) || !_graph.Contains(pCandidateId))
                return GenealogyProof.Unknown(pRootId);

            KinIndex.UpClosure root_up = _index.Upward(pRootId, pDescent, out timing.RootCached);
            if (timing.IndexReady != 0) timing.RootReady = Stopwatch.GetTimestamp();
            KinIndex.UpClosure candidate_up = _index.Upward(pCandidateId, pDescent, out timing.CandidateCached);
            if (timing.IndexReady != 0)
            {
                timing.CandidateReady = Stopwatch.GetTimestamp();
                timing.RootCount = root_up.Steps.Count;
                timing.CandidateCount = candidate_up.Steps.Count;
            }

            // 环意味着这份谱系不可信；即使找到了看似连通的路径也不能当证明。
            if (root_up.Cycle || candidate_up.Cycle) return GenealogyProof.Unknown(pRootId);

            // root 是 candidate 的祖先：直系。
            KinIndex.UpStep direct;
            if (candidate_up.Steps.TryGetValue(pRootId, out direct))
            {
                if (timing.IndexReady != 0) timing.SearchDone = Stopwatch.GetTimestamp();
                return BuildProof(pRootId, pCandidateId, pDescent, root_up, candidate_up,
                    pRootId, 0, direct.Distance);
            }

            // 找共同祖先。距离和最小者优先，同分取 id 较小者，保证确定性。
            long lca = -1L;
            int best_sum = int.MaxValue;
            var smaller = root_up.Steps;
            var larger = candidate_up.Steps;
            if (smaller.Count > larger.Count)
            {
                smaller = candidate_up.Steps;
                larger = root_up.Steps;
            }
            foreach (KeyValuePair<long, KinIndex.UpStep> pair in smaller)
            {
                if (!larger.TryGetValue(pair.Key, out KinIndex.UpStep other)) continue;

                int sum = pair.Value.Distance + other.Distance;
                if (sum < best_sum || (sum == best_sum && (lca < 0L || pair.Key < lca)))
                {
                    best_sum = sum;
                    lca = pair.Key;
                }
            }

            if (timing.IndexReady != 0) timing.SearchDone = Stopwatch.GetTimestamp();
            if (lca >= 0L)
            {
                return BuildProof(pRootId, pCandidateId, pDescent, root_up, candidate_up,
                    lca, root_up.Steps[lca].Distance, candidate_up.Steps[lca].Distance);
            }

            // 没找到共同祖先：只有两侧闭包都完整，才敢说无血缘。
            if (!root_up.Complete || !candidate_up.Complete) return GenealogyProof.Unknown(pRootId);

            // 合法单线没连上，但 parent1/parent2 或另一条父/母槽能连上：
            // 这是“已知有血亲、但不在合法继承线上”，不能谎报 Unrelated。
            if (HasBiologyOnlyBridge(root_up.Steps, candidate_up.Steps)) return GenealogyProof.Unknown(pRootId);

            return new GenealogyProof(RelationKind.Unrelated, pRootId, -1L, 0, 0, Array.Empty<long>());
        }

        public bool IsLegalDescendant(long pAncestorId, long pDescendantId, DescentLaw pDescent)
        {
            GenealogyProof proof = Prove(pAncestorId, pDescendantId, pDescent);
            return proof.Kind == RelationKind.Direct && proof.DownDepth >= 1;
        }

        public IReadOnlyList<long> LegalChildren(long pParentId, DescentLaw pDescent)
        {
            IReadOnlyList<long> children;
            return _index.TryGetChildren(pParentId, pDescent, out children)
                ? children
                : Array.Empty<long>();
        }

        public IReadOnlyList<long> LegalDescendants(long pRootId, DescentLaw pDescent, int pMaxDepth)
        {
            List<long> result = new List<long>();
            if (pRootId < 0L || _graph == null || !_graph.Contains(pRootId)) return result;

            HashSet<long> seen = new HashSet<long>();
            seen.Add(pRootId);
            Queue<KeyValuePair<long, int>> queue = new Queue<KeyValuePair<long, int>>();
            queue.Enqueue(new KeyValuePair<long, int>(pRootId, 0));

            int guard = 0;
            int limit = _graph.Count + 1;

            while (queue.Count > 0)
            {
                if (++guard > limit) break;

                KeyValuePair<long, int> current = queue.Dequeue();
                if (pMaxDepth >= 0 && current.Value >= pMaxDepth) continue;

                IReadOnlyList<long> children = LegalChildren(current.Key, pDescent);
                foreach (long child_id in children)
                {
                    if (!seen.Add(child_id)) continue;
                    result.Add(child_id);
                    queue.Enqueue(new KeyValuePair<long, int>(child_id, current.Value + 1));
                }
            }

            return result;
        }

        /// <summary>
        /// 规范证明：只信可逐步复核的路径。端点、共祖位置、每一段父子边、深度与
        /// Kind 只要有一处对不上，就降级为 Unknown，绝不把坏路径带进判断。
        /// P2 的决断层可以拿它复核从存档或计划里反序列化出来的证明。
        /// </summary>
        public GenealogyProof Normalize(GenealogyProof pProof, DescentLaw pDescent)
        {
            if (pProof.Kind != RelationKind.Direct && pProof.Kind != RelationKind.Collateral)
                return GenealogyProof.Unknown(pProof.RootId);

            long[] path = pProof.Path;
            if (path == null || path.Length < 2) return GenealogyProof.Unknown(pProof.RootId);
            if (path[0] != pProof.RootId) return GenealogyProof.Unknown(pProof.RootId);
            if (pProof.CommonAncestorId < 0L) return GenealogyProof.Unknown(pProof.RootId);

            int up = -1;
            for (int i = 0; i < path.Length; i++)
            {
                if (path[i] != pProof.CommonAncestorId) continue;
                if (up >= 0) return GenealogyProof.Unknown(pProof.RootId); // 共祖出现两次：环
                up = i;
            }

            if (up < 0) return GenealogyProof.Unknown(pProof.RootId);

            int down = path.Length - 1 - up;

            // 共祖之前（i < up）是 root 向上爬，边方向是「子=path[i]、父=path[i+1]」；
            // 共祖之后是向下走，边方向是「父=path[i]、子=path[i+1]」。
            // 候选人恰是 root 祖先时 down == 0，整条路径都是向上爬。
            for (int i = 0; i + 1 < path.Length; i++)
            {
                long child = i < up ? path[i] : path[i + 1];
                long parent = i < up ? path[i + 1] : path[i];
                if (!IsLegalParentEdge(child, parent, pDescent))
                    return GenealogyProof.Unknown(pProof.RootId);
            }

            if (up == 0 && down < 1) return GenealogyProof.Unknown(pProof.RootId); // 自己或祖先冒充直系

            RelationKind kind = up == 0 ? RelationKind.Direct : RelationKind.Collateral;
            if (pProof.Kind != kind) return GenealogyProof.Unknown(pProof.RootId);

            return new GenealogyProof(kind, pProof.RootId, pProof.CommonAncestorId, up, down,
                path, pProof.LivingIntermediaryId);
        }

        /// <summary>pChild 的父/母槽里，是否正好有 pParent。</summary>
        public bool IsLegalParentEdge(long pChildId, long pParentId, DescentLaw pDescent)
        {
            KinNode child;
            if (!_graph.TryGet(pChildId, out child)) return false;

            if (pDescent == DescentLaw.Patrilineal) return child.father == pParentId;
            if (pDescent == DescentLaw.Matrilineal) return child.mother == pParentId;
            return child.father == pParentId || child.mother == pParentId;
        }

        // ------------------------------------------------------------ 内部

        private GenealogyProof Accept(GenealogyProof pProof, long pCandidateId, DescentLaw pDescent)
        {
            GenealogyProof normalized = Normalize(pProof, pDescent);
            if (normalized.Kind == RelationKind.Unknown) return GenealogyProof.Unknown(pProof.RootId);
            if (normalized.Path[normalized.Path.Length - 1] != pCandidateId)
                return GenealogyProof.Unknown(pProof.RootId);
            return normalized;
        }

        private GenealogyProof BuildProof(long pRootId, long pCandidateId, DescentLaw pDescent,
            KinIndex.UpClosure pRootUp, KinIndex.UpClosure pCandidateUp, long pAncestorId,
            int pUpDepth, int pDownDepth)
        {
            long[] path = new long[pUpDepth + pDownDepth + 1];
            path[pUpDepth] = pAncestorId;
            for (int pos = pUpDepth; pos > 0; pos--)
                path[pos - 1] = pRootUp.Steps[path[pos]].ChildId;
            for (int pos = pUpDepth; pos < path.Length - 1; pos++)
                path[pos + 1] = pCandidateUp.Steps[path[pos]].ChildId;

            // 从 candidate 一侧往上找：离 candidate 最近的存活中间人。
            long living = -1L;
            for (int pos = path.Length - 2; pos > pUpDepth; pos--)
            {
                KinNode node;
                if (_graph.TryGet(path[pos], out node) && node.alive)
                {
                    living = path[pos];
                    break;
                }
            }

            RelationKind kind = pUpDepth == 0 ? RelationKind.Direct : RelationKind.Collateral;
            GenealogyProof proof = new GenealogyProof(kind, pRootId, pAncestorId, pUpDepth, pDownDepth, path, living);
            return Accept(proof, pCandidateId, pDescent);
        }

        private bool HasBiologyOnlyBridge(Dictionary<long, KinIndex.UpStep> pRootUp,
            Dictionary<long, KinIndex.UpStep> pCandidateUp)
        {
            foreach (long id in pRootUp.Keys)
            {
                if (HasBridgeTo(id, pCandidateUp)) return true;
            }

            foreach (long id in pCandidateUp.Keys)
            {
                if (HasBridgeTo(id, pRootUp)) return true;
            }

            return false;
        }

        private bool HasBridgeTo(long pId, Dictionary<long, KinIndex.UpStep> pOtherClosure)
        {
            KinNode node;
            if (!_graph.TryGet(pId, out node)) return false;

            if (node.father >= 0L && pOtherClosure.ContainsKey(node.father)) return true;
            if (node.mother >= 0L && pOtherClosure.ContainsKey(node.mother)) return true;
            if (node.parent1 >= 0L && pOtherClosure.ContainsKey(node.parent1)) return true;
            if (node.parent2 >= 0L && pOtherClosure.ContainsKey(node.parent2)) return true;
            return false;
        }
    }
}
