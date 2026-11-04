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
    /// </summary>
    public sealed class GenealogyRepository
    {
        private readonly KinGraph _graph;

        private struct UpStep
        {
            public int Distance;
            public long[] Path;
        }

        public GenealogyRepository(KinGraph pGraph)
        {
            _graph = pGraph ?? new KinGraph();
        }

        public GenealogyProof Prove(long pRootId, long pCandidateId, DescentLaw pDescent)
        {
            if (_graph == null || pRootId < 0L || pCandidateId < 0L || pRootId == pCandidateId)
                return GenealogyProof.Unknown(pRootId);
            if (!_graph.Contains(pRootId) || !_graph.Contains(pCandidateId))
                return GenealogyProof.Unknown(pRootId);

            bool root_complete;
            bool root_cycle;
            Dictionary<long, UpStep> root_up = BuildUp(pRootId, pDescent, out root_complete, out root_cycle);

            bool candidate_complete;
            bool candidate_cycle;
            Dictionary<long, UpStep> candidate_up =
                BuildUp(pCandidateId, pDescent, out candidate_complete, out candidate_cycle);

            // 环意味着这份谱系不可信；即使找到了看似连通的路径也不能当证明。
            if (root_cycle || candidate_cycle) return GenealogyProof.Unknown(pRootId);

            // root 是 candidate 的祖先：直系。
            UpStep direct;
            if (candidate_up.TryGetValue(pRootId, out direct))
            {
                long[] direct_path = Reverse(direct.Path);
                GenealogyProof proof = new GenealogyProof(
                    RelationKind.Direct, pRootId, pRootId, 0, direct.Distance,
                    direct_path, LivingIntermediary(direct.Path));
                return IsValid(proof, pRootId, pCandidateId) ? proof : GenealogyProof.Unknown(pRootId);
            }

            // 找共同祖先。距离和最小者优先，同分取 id 较小者，保证确定性。
            long lca = -1L;
            int best_sum = int.MaxValue;
            int root_distance = 0;
            int candidate_distance = 0;

            foreach (KeyValuePair<long, UpStep> pair in root_up)
            {
                UpStep candidate_step;
                if (!candidate_up.TryGetValue(pair.Key, out candidate_step)) continue;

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
                long[] root_path = root_up[lca].Path;          // root → lca
                long[] candidate_path = candidate_up[lca].Path; // candidate → lca
                long[] down_path = Reverse(candidate_path);     // lca → candidate

                long[] path = new long[root_path.Length + down_path.Length - 1];
                Array.Copy(root_path, 0, path, 0, root_path.Length);
                if (down_path.Length > 1)
                    Array.Copy(down_path, 1, path, root_path.Length, down_path.Length - 1);

                GenealogyProof proof = new GenealogyProof(
                    RelationKind.Collateral, pRootId, lca, root_distance, candidate_distance,
                    path, LivingIntermediary(candidate_path));
                return IsValid(proof, pRootId, pCandidateId) ? proof : GenealogyProof.Unknown(pRootId);
            }

            // 没找到共同祖先：只有两侧闭包都完整，才敢说无血缘。
            if (!root_complete || !candidate_complete) return GenealogyProof.Unknown(pRootId);

            // 合法单线没连上，但 parent1/parent2 或另一条父/母槽能连上：
            // 这是“已知有血亲、但不在合法继承线上”，不能谎报 Unrelated。
            if (HasBiologyOnlyBridge(root_up, candidate_up)) return GenealogyProof.Unknown(pRootId);

            return new GenealogyProof(RelationKind.Unrelated, pRootId, -1L, 0, 0, Array.Empty<long>());
        }

        public bool IsLegalDescendant(long pAncestorId, long pDescendantId, DescentLaw pDescent)
        {
            GenealogyProof proof = Prove(pAncestorId, pDescendantId, pDescent);
            return proof.Kind == RelationKind.Direct && proof.DownDepth >= 1;
        }

        public IReadOnlyList<long> LegalChildren(long pParentId, DescentLaw pDescent)
        {
            List<long> result = new List<long>();
            if (pParentId < 0L || _graph == null) return result;

            List<long> raw;
            if (!_graph.TryGetChildIds(pParentId, out raw)) return result;
            raw.Sort();

            foreach (long child_id in raw)
            {
                GenealogyProof proof = Prove(pParentId, child_id, pDescent);
                if (proof.Kind == RelationKind.Direct && proof.DownDepth == 1) result.Add(child_id);
            }

            return result;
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

        // ------------------------------------------------------------ 图遍历

        private Dictionary<long, UpStep> BuildUp(long pStartId, DescentLaw pDescent,
            out bool pComplete, out bool pCycle)
        {
            pComplete = true;
            pCycle = false;
            Dictionary<long, UpStep> result = new Dictionary<long, UpStep>();

            KinNode start;
            if (!_graph.TryGet(pStartId, out start))
            {
                pComplete = false;
                return result;
            }

            result[pStartId] = new UpStep { Distance = 0, Path = new long[] { pStartId } };
            Queue<long> queue = new Queue<long>();
            queue.Enqueue(pStartId);

            int guard = 0;
            int limit = _graph.Count + 1;

            while (queue.Count > 0)
            {
                if (++guard > limit)
                {
                    pComplete = false;
                    break;
                }

                long current_id = queue.Dequeue();
                UpStep step = result[current_id];

                KinNode node;
                if (!_graph.TryGet(current_id, out node))
                {
                    pComplete = false;
                    continue;
                }

                foreach (long parent_id in LegalParents(node, pDescent))
                {
                    if (parent_id < 0L) continue;

                    if (!_graph.Contains(parent_id))
                    {
                        // 槽位写了一个 id，却没有对应节点：这份谱系在这里断了。
                        pComplete = false;
                        continue;
                    }

                    if (Contains(step.Path, parent_id))
                    {
                        pCycle = true;
                        pComplete = false;
                        continue;
                    }

                    if (result.ContainsKey(parent_id)) continue;

                    long[] path = new long[step.Path.Length + 1];
                    Array.Copy(step.Path, 0, path, 0, step.Path.Length);
                    path[path.Length - 1] = parent_id;
                    result[parent_id] = new UpStep { Distance = step.Distance + 1, Path = path };
                    queue.Enqueue(parent_id);
                }
            }

            return result;
        }

        private static IEnumerable<long> LegalParents(KinNode pNode, DescentLaw pDescent)
        {
            if (pDescent == DescentLaw.Patrilineal)
            {
                yield return pNode.father;
                yield break;
            }

            if (pDescent == DescentLaw.Matrilineal)
            {
                yield return pNode.mother;
                yield break;
            }

            yield return pNode.father;
            if (pNode.mother != pNode.father) yield return pNode.mother;
        }

        private static bool Contains(long[] pPath, long pId)
        {
            if (pPath == null) return false;
            for (int i = 0; i < pPath.Length; i++)
            {
                if (pPath[i] == pId) return true;
            }

            return false;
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

        private bool HasBiologyOnlyBridge(Dictionary<long, UpStep> pRootUp,
            Dictionary<long, UpStep> pCandidateUp)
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

        private bool HasBridgeTo(long pId, Dictionary<long, UpStep> pOtherClosure)
        {
            KinNode node;
            if (!_graph.TryGet(pId, out node)) return false;

            if (node.father >= 0L && pOtherClosure.ContainsKey(node.father)) return true;
            if (node.mother >= 0L && pOtherClosure.ContainsKey(node.mother)) return true;
            if (node.parent1 >= 0L && pOtherClosure.ContainsKey(node.parent1)) return true;
            if (node.parent2 >= 0L && pOtherClosure.ContainsKey(node.parent2)) return true;
            return false;
        }

        // ------------------------------------------------------------ 证明校验

        private static bool IsValid(GenealogyProof pProof, long pRootId, long pCandidateId)
        {
            if (pProof.Kind != RelationKind.Direct && pProof.Kind != RelationKind.Collateral) return false;
            if (pProof.UpDepth < 0 || pProof.DownDepth < 0) return false;
            if (pProof.Path == null || pProof.Path.Length != pProof.UpDepth + pProof.DownDepth + 1) return false;
            if (pProof.Path.Length == 0) return false;
            if (pProof.Path[0] != pRootId) return false;
            if (pProof.Path[pProof.Path.Length - 1] != pCandidateId) return false;
            if (pProof.UpDepth >= pProof.Path.Length) return false;
            if (pProof.Path[pProof.UpDepth] != pProof.CommonAncestorId) return false;
            if (pProof.Kind == RelationKind.Direct)
            {
                if (pProof.UpDepth != 0) return false;
                if (pProof.CommonAncestorId != pRootId) return false;
                if (pProof.DownDepth < 1) return false;
            }
            else
            {
                if (pProof.UpDepth < 1 && pProof.DownDepth < 1) return false;
            }

            return true;
        }
    }
}
