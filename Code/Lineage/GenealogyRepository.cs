using System;
using System.Collections.Generic;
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
            if (_graph == null || pRootId < 0L || pCandidateId < 0L || pRootId == pCandidateId)
                return GenealogyProof.Unknown(pRootId);
            if (!_graph.Contains(pRootId) || !_graph.Contains(pCandidateId))
                return GenealogyProof.Unknown(pRootId);

            KinIndex.UpClosure root_up = _index.Upward(pRootId, pDescent);
            KinIndex.UpClosure candidate_up = _index.Upward(pCandidateId, pDescent);

            // 环意味着这份谱系不可信；即使找到了看似连通的路径也不能当证明。
            if (root_up.Cycle || candidate_up.Cycle) return GenealogyProof.Unknown(pRootId);

            // root 是 candidate 的祖先：直系。
            KinIndex.UpStep direct;
            if (candidate_up.Steps.TryGetValue(pRootId, out direct))
            {
                long[] direct_path = Reverse(direct.Path);
                GenealogyProof direct_proof = new GenealogyProof(
                    RelationKind.Direct, pRootId, pRootId, 0, direct.Distance,
                    direct_path, LivingIntermediary(direct.Path));
                return Accept(direct_proof, pCandidateId, pDescent);
            }

            // 找共同祖先。距离和最小者优先，同分取 id 较小者，保证确定性。
            long lca = -1L;
            int best_sum = int.MaxValue;
            int root_distance = 0;
            int candidate_distance = 0;

            foreach (KeyValuePair<long, KinIndex.UpStep> pair in root_up.Steps)
            {
                KinIndex.UpStep candidate_step;
                if (!candidate_up.Steps.TryGetValue(pair.Key, out candidate_step)) continue;

                int sum = pair.Value.Distance + candidate_step.Distance;
                if (sum < best_sum || (sum == best_sum && (lca < 0L || pair.Key < lca)))
                {
                    best_sum = sum;
                    lca = pair.Key;
                    root_distance = pair.Value.Distance;
                    candidate_distance = candidate_step.Distance;
                }
            }

            if (lca >= 0L)
            {
                long[] root_path = root_up.Steps[lca].Path;             // root → lca
                long[] candidate_path = candidate_up.Steps[lca].Path;   // candidate → lca
                long[] down_path = Reverse(candidate_path);             // lca → candidate

                long[] path = new long[root_path.Length + down_path.Length - 1];
                Array.Copy(root_path, 0, path, 0, root_path.Length);
                if (down_path.Length > 1)
                    Array.Copy(down_path, 1, path, root_path.Length, down_path.Length - 1);

                GenealogyProof collateral = new GenealogyProof(
                    RelationKind.Collateral, pRootId, lca, root_distance, candidate_distance,
                    path, LivingIntermediary(candidate_path));
                return Accept(collateral, pCandidateId, pDescent);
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

        private static long[] Reverse(long[] pPath)
        {
            if (pPath == null || pPath.Length == 0) return Array.Empty<long>();
            long[] result = new long[pPath.Length];
            for (int i = 0; i < pPath.Length; i++) result[i] = pPath[pPath.Length - 1 - i];
            return result;
        }

        private long LivingIntermediary(long[] pCandidateToCommonAncestor)
        {
            if (pCandidateToCommonAncestor == null || pCandidateToCommonAncestor.Length < 3) return -1L;

            // 从 candidate 一侧往上找：离 candidate 最近的存活中间人。
            for (int i = 1; i < pCandidateToCommonAncestor.Length - 1; i++)
            {
                KinNode node;
                if (_graph.TryGet(pCandidateToCommonAncestor[i], out node) && node.alive)
                    return pCandidateToCommonAncestor[i];
            }

            return -1L;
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
