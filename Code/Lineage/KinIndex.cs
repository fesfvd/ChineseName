using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Diagnostics;
using Chinese_Name.utils;

namespace Chinese_Name.lineage
{
    /// <summary>
    /// 一份谱系记录的可信程度。缺证据就照实标低，绝不用姓氏、氏族、同城或
    /// 全局 generation 去补血统（方案 3.1）。
    /// </summary>
    public enum EvidenceQuality
    {
        Unknown = 0,    // 无父母记录，或父/母槽指向图外的节点（谱系在这里断了）
        Estimated = 1,  // 只知父或只知母，另一槽是空的
        Confirmed = 2,  // 父、母两槽都有且图里都有节点
        Conflicted = 3  // 记录自相矛盾：父==母，或 parent1/parent2 与 father/mother 不一致
    }

    /// <summary>
    /// 谱系索引层（P1）。只依赖 KinGraph / KinNode，不引用 Actor、Kingdom、Clan、UnityEngine。
    ///
    /// 这一层把「每次证明都扫全图」换成一次性建好的邻接表：
    ///   - children_by_father / children_by_mother：合法单线的子嗣邻接，升序；
    ///   - all_children：连 parent1/parent2 在内的展示用邻接，保留旧口径；
    ///   - birth order：同父、同母各自的出生序（不知出生年的垫底，同分按 id）；
    ///   - evidence quality：每个节点的证据等级；
    ///   - parent_epoch / alive_epoch：父槽或生死变化时才 +1 的世代号，供 P4 脏标记与
    ///     增量刷新用，不必每次比较整棵树；
    ///   - 祖先闭包缓存：证明层复用的 BFS 结果，按图版本失效。
    ///
    /// 索引按 KinGraph.Revision 失效并在 GenealogyArchive / 证明层之间共享，
    /// 语义与原 GenealogyRepository.BuildUp 完全一致（同一份 BFS，同一条路径选择）。
    /// </summary>
    public sealed class KinIndex
    {
        /// <summary>出生序未知时的取值；真实序次从 1 开始。</summary>
        public const int UnknownOrder = 0;

        private const int ClosureCapacity = 64;

        private static readonly KinGraph EmptyGraph = new KinGraph();

        private static readonly ConditionalWeakTable<KinGraph, Cache> Caches =
            new ConditionalWeakTable<KinGraph, Cache>();

        private sealed class Cache
        {
            public int Revision = -1;
            public KinIndex Index;
        }

        private struct ParentSignature
        {
            public long Father;
            public long Mother;
            public long Parent1;
            public long Parent2;
        }

        private struct AliveSignature
        {
            public bool Alive;
            public int DeathYear;
        }

        public struct UpStep
        {
            public int Distance;
            public long[] Path;
        }

        /// <summary>一次向上 BFS 的结果；Complete 表示没有撞到缺失节点。</summary>
        public sealed class UpClosure
        {
            public Dictionary<long, UpStep> Steps;
            public bool Complete;
            public bool Cycle;
        }

        private readonly KinGraph _graph;
        private readonly int _revision;
        private readonly int _count;

        private readonly Dictionary<long, List<long>> _byFather = new Dictionary<long, List<long>>();
        private readonly Dictionary<long, List<long>> _byMother = new Dictionary<long, List<long>>();
        private readonly Dictionary<long, List<long>> _allChildren = new Dictionary<long, List<long>>();
        private readonly Dictionary<long, Dictionary<long, int>> _orderByFather =
            new Dictionary<long, Dictionary<long, int>>();
        private readonly Dictionary<long, Dictionary<long, int>> _orderByMother =
            new Dictionary<long, Dictionary<long, int>>();
        private readonly Dictionary<long, EvidenceQuality> _evidence =
            new Dictionary<long, EvidenceQuality>();
        private readonly Dictionary<long, int> _parentEpoch = new Dictionary<long, int>();
        private readonly Dictionary<long, int> _aliveEpoch = new Dictionary<long, int>();
        private readonly Dictionary<long, ParentSignature> _parentSignature =
            new Dictionary<long, ParentSignature>();
        private readonly Dictionary<long, AliveSignature> _aliveSignature =
            new Dictionary<long, AliveSignature>();
        private readonly Dictionary<long, IReadOnlyList<long>>[] _legalChildren =
            new Dictionary<long, IReadOnlyList<long>>[3];

        private readonly Dictionary<long, UpClosure> _closures = new Dictionary<long, UpClosure>();
        // 队列项带代号：同一个键被重新查询时旧队列项会过期，淘汰时不能误删新缓存。
        private readonly Queue<KeyValuePair<long, int>> _closureOrder = new Queue<KeyValuePair<long, int>>();
        private readonly Dictionary<long, int> _closureStamp = new Dictionary<long, int>();
        private int _closureClock;

        private GenealogyRepository _repository;

        private KinIndex(KinGraph pGraph, int pRevision, KinIndex pPrevious)
        {
            _graph = pGraph;
            _revision = pRevision;
            _count = pGraph.Count;

            foreach (KinNode node in pGraph.All())
            {
                if (node.father >= 0L) AddChild(_byFather, node.father, node.id);
                if (node.mother >= 0L) AddChild(_byMother, node.mother, node.id);
                if (node.father >= 0L) AddChild(_allChildren, node.father, node.id);
                if (node.mother >= 0L) AddChild(_allChildren, node.mother, node.id);
                if (node.parent1 >= 0L) AddChild(_allChildren, node.parent1, node.id);
                if (node.parent2 >= 0L) AddChild(_allChildren, node.parent2, node.id);

                _evidence[node.id] = Classify(node);
                _parentSignature[node.id] = new ParentSignature
                {
                    Father = node.father,
                    Mother = node.mother,
                    Parent1 = node.parent1,
                    Parent2 = node.parent2
                };
                _aliveSignature[node.id] = new AliveSignature
                {
                    Alive = node.alive,
                    DeathYear = node.deathYear
                };
                _parentEpoch[node.id] = NextParentEpoch(pPrevious, node.id, _parentSignature[node.id]);
                _aliveEpoch[node.id] = NextAliveEpoch(pPrevious, node.id, _aliveSignature[node.id]);
            }

            foreach (KeyValuePair<long, List<long>> pair in _byFather) pair.Value.Sort();
            foreach (KeyValuePair<long, List<long>> pair in _byMother) pair.Value.Sort();
            foreach (KeyValuePair<long, List<long>> pair in _allChildren) pair.Value.Sort();

            Rank(_byFather, _orderByFather);
            Rank(_byMother, _orderByMother);
        }

        // ------------------------------------------------------------ 取用

        /// <summary>诊断用：自上次 TakeRebuilds() 以来的索引重建次数（按图版本失效时重建）。</summary>
        internal static int RebuildCount;

        /// <summary>诊断用：自上次 TakeRebuildMillis() 以来的重建总耗时（毫秒）。</summary>
        internal static double RebuildMs;

        internal static int TakeRebuilds()
        {
            int count = RebuildCount;
            RebuildCount = 0;
            return count;
        }

        internal static double TakeRebuildMillis()
        {
            double ms = RebuildMs;
            RebuildMs = 0.0;
            return ms;
        }

        /// <summary>按图版本取索引；同一版本返回同一实例。</summary>
        public static KinIndex For(KinGraph pGraph)
        {
            KinGraph graph = pGraph ?? EmptyGraph;
            Cache cache = Caches.GetValue(graph, delegate { return new Cache(); });

            int revision = graph.Revision;
            if (cache.Index != null && cache.Revision == revision) return cache.Index;

            RebuildCount++;
            long rebuild_stamp = Stopwatch.GetTimestamp();
            cache.Index = new KinIndex(graph, revision, cache.Index);
            RebuildMs += (Stopwatch.GetTimestamp() - rebuild_stamp) * 1000.0 / Stopwatch.Frequency;
            cache.Revision = revision;
            return cache.Index;
        }

        public KinGraph Graph { get { return _graph; } }

        public int Revision { get { return _revision; } }

        public int Count { get { return _count; } }

        /// <summary>证明层共享这一份索引，避免每次取 Repository 都重建邻接表。</summary>
        public GenealogyRepository Repository
        {
            get
            {
                if (_repository == null) _repository = new GenealogyRepository(_graph, this);
                return _repository;
            }
        }

        public EvidenceQuality EvidenceOf(long pId)
        {
            EvidenceQuality quality;
            return _evidence.TryGetValue(pId, out quality) ? quality : EvidenceQuality.Unknown;
        }

        /// <summary>父/母/parent1/parent2 任一变化才会 +1。</summary>
        public int ParentEpoch(long pId)
        {
            int epoch;
            return _parentEpoch.TryGetValue(pId, out epoch) ? epoch : 0;
        }

        /// <summary>存活状态或卒年变化才会 +1。</summary>
        public int AliveEpoch(long pId)
        {
            int epoch;
            return _aliveEpoch.TryGetValue(pId, out epoch) ? epoch : 0;
        }

        /// <summary>合法单线下的子嗣，升序、只读。父系只认 father，母系只认 mother，平权两者并集。</summary>
        public bool TryGetChildren(long pParentId, DescentLaw pDescent, out IReadOnlyList<long> pChildren)
        {
            pChildren = EmptyChildren;
            if (pParentId < 0L) return false;

            int law = LawIndex(pDescent);
            Dictionary<long, IReadOnlyList<long>> bucket = _legalChildren[law];
            if (bucket == null)
            {
                bucket = new Dictionary<long, IReadOnlyList<long>>();
                _legalChildren[law] = bucket;
            }

            IReadOnlyList<long> cached;
            if (bucket.TryGetValue(pParentId, out cached))
            {
                pChildren = cached;
                return cached.Count > 0;
            }

            List<long> result = new List<long>();
            if (pDescent == DescentLaw.Patrilineal)
            {
                List<long> only;
                if (_byFather.TryGetValue(pParentId, out only)) result.AddRange(only);
            }
            else if (pDescent == DescentLaw.Matrilineal)
            {
                List<long> only;
                if (_byMother.TryGetValue(pParentId, out only)) result.AddRange(only);
            }
            else
            {
                List<long> fathers;
                List<long> mothers;
                _byFather.TryGetValue(pParentId, out fathers);
                _byMother.TryGetValue(pParentId, out mothers);
                Merge(fathers, mothers, result);
            }

            IReadOnlyList<long> view = result.Count == 0 ? EmptyChildren : result.AsReadOnly();
            bucket[pParentId] = view;
            pChildren = view;
            return view.Count > 0;
        }

        private static readonly IReadOnlyList<long> EmptyChildren = new List<long>().AsReadOnly();

        /// <summary>展示口径的子嗣：含 parent1/parent2 的生物学边，保留旧 TryGetChildIds 语义。</summary>
        public bool TryGetAllChildren(long pParentId, out List<long> pChildren)
        {
            pChildren = null;
            if (pParentId < 0L) return false;
            List<long> found;
            if (!_allChildren.TryGetValue(pParentId, out found)) return false;
            pChildren = found;
            return found.Count > 0;
        }

        /// <summary>同一父（或母）下的出生序，1 基；不知出生年的排在已知之后。</summary>
        public bool TryGetBirthOrder(long pParentId, DescentLaw pDescent, long pChildId, out int pOrder)
        {
            pOrder = UnknownOrder;
            if (pParentId < 0L || pChildId < 0L) return false;

            Dictionary<long, Dictionary<long, int>> orders =
                pDescent == DescentLaw.Matrilineal ? _orderByMother : _orderByFather;
            if (pDescent == DescentLaw.Bilateral)
            {
                // 平权取较小序次：任何一条合法线认可即可靠前。
                int best = UnknownOrder;
                int candidate;
                if (TryLookup(_orderByFather, pParentId, pChildId, out candidate)) best = candidate;
                if (TryLookup(_orderByMother, pParentId, pChildId, out candidate) &&
                    (best == UnknownOrder || candidate < best)) best = candidate;
                pOrder = best;
                return best != UnknownOrder;
            }

            return TryLookup(orders, pParentId, pChildId, out pOrder);
        }

        /// <summary>仅供继承事实使用；展示用估算序不能冒充出生事件证据。</summary>
        public bool TryGetReliableBirthOrder(long pParentId, long pChildId, out int pOrder)
        {
            pOrder = 0;
            KinNode child;
            if (!_graph.TryGet(pChildId, out child) || child.birthEvidenceVersion <= 0) return false;
            if (child.father == pParentId) pOrder = child.fatherBirthOrder;
            else if (child.mother == pParentId) pOrder = child.motherBirthOrder;
            return pOrder > 0;
        }

        /// <summary>某节点在其父、母两边的序次里较早的那个，用于「家中排行」。</summary>
        public int BirthOrder(long pId)
        {
            KinNode node;
            if (!_graph.TryGet(pId, out node)) return UnknownOrder;

            int best = UnknownOrder;
            int candidate;
            if (node.father >= 0L && TryLookup(_orderByFather, node.father, pId, out candidate)) best = candidate;
            if (node.mother >= 0L && TryLookup(_orderByMother, node.mother, pId, out candidate) &&
                (best == UnknownOrder || candidate < best)) best = candidate;
            return best;
        }

        /// <summary>祖先闭包（带缓存）。证明层不再各自跑 BFS。</summary>
        public UpClosure Upward(long pStartId, DescentLaw pDescent)
        {
            long key = Key(pStartId, pDescent);
            UpClosure closure;
            if (_closures.TryGetValue(key, out closure)) return closure;

            closure = BuildUp(pStartId, pDescent);
            _closures[key] = closure;
            int stamp = ++_closureClock;
            _closureStamp[key] = stamp;
            _closureOrder.Enqueue(new KeyValuePair<long, int>(key, stamp));

            // 按实存条目数淘汰；队列里的旧代号直接跳过，避免 Contains 线性扫描。
            while (_closures.Count > ClosureCapacity && _closureOrder.Count > 0)
            {
                KeyValuePair<long, int> oldest = _closureOrder.Dequeue();
                int current;
                if (!_closureStamp.TryGetValue(oldest.Key, out current) || current != oldest.Value) continue;
                _closures.Remove(oldest.Key);
                _closureStamp.Remove(oldest.Key);
            }

            return closure;
        }

        // ------------------------------------------------------------ 建索引

        private static void AddChild(Dictionary<long, List<long>> pMap, long pParentId, long pChildId)
        {
            List<long> list;
            if (!pMap.TryGetValue(pParentId, out list))
            {
                list = new List<long>();
                pMap[pParentId] = list;
            }

            list.Add(pChildId);
        }

        private void Rank(Dictionary<long, List<long>> pChildren,
            Dictionary<long, Dictionary<long, int>> pOrders)
        {
            foreach (KeyValuePair<long, List<long>> pair in pChildren)
            {
                List<long> ids = pair.Value;
                List<long> ordered = new List<long>(ids);
                ordered.Sort(CompareBirthOrder);

                Dictionary<long, int> orders = new Dictionary<long, int>(ordered.Count);
                for (int i = 0; i < ordered.Count; i++) orders[ordered[i]] = i + 1;
                pOrders[pair.Key] = orders;
                ids.Sort();
            }
        }

        /// <summary>出生年已知的在前；同一年按 id；不知出生年的垫底。</summary>
        private int CompareBirthOrder(long pLeft, long pRight)
        {
            if (pLeft == pRight) return 0;

            int left_birth = BirthOf(pLeft);
            int right_birth = BirthOf(pRight);
            bool left_known = left_birth != KinNode.UNKNOWN_BIRTH;
            bool right_known = right_birth != KinNode.UNKNOWN_BIRTH;

            if (left_known != right_known) return left_known ? -1 : 1;
            if (left_known && left_birth != right_birth) return left_birth < right_birth ? -1 : 1;
            return pLeft < pRight ? -1 : 1;
        }

        private int BirthOf(long pId)
        {
            KinNode node;
            return _graph.TryGet(pId, out node) ? node.birth : KinNode.UNKNOWN_BIRTH;
        }

        private static void Merge(List<long> pLeft, List<long> pRight, List<long> pResult)
        {
            int i = 0;
            int j = 0;
            while (i < (pLeft == null ? 0 : pLeft.Count) || j < (pRight == null ? 0 : pRight.Count))
            {
                if (i >= (pLeft == null ? 0 : pLeft.Count))
                {
                    pResult.Add(pRight[j++]);
                    continue;
                }

                if (j >= (pRight == null ? 0 : pRight.Count))
                {
                    pResult.Add(pLeft[i++]);
                    continue;
                }

                if (pLeft[i] < pRight[j]) pResult.Add(pLeft[i++]);
                else if (pRight[j] < pLeft[i]) pResult.Add(pRight[j++]);
                else
                {
                    pResult.Add(pLeft[i]);
                    i++;
                    j++;
                }
            }
        }

        private int NextParentEpoch(KinIndex pPrevious, long pId, ParentSignature pNow)
        {
            if (pPrevious == null) return 1;

            ParentSignature before;
            if (!pPrevious._parentSignature.TryGetValue(pId, out before)) return 1;

            int previous;
            if (!pPrevious._parentEpoch.TryGetValue(pId, out previous)) previous = 0;
            bool same = before.Father == pNow.Father && before.Mother == pNow.Mother &&
                        before.Parent1 == pNow.Parent1 && before.Parent2 == pNow.Parent2;
            return same ? previous : previous + 1;
        }

        private int NextAliveEpoch(KinIndex pPrevious, long pId, AliveSignature pNow)
        {
            if (pPrevious == null) return 1;

            AliveSignature before;
            if (!pPrevious._aliveSignature.TryGetValue(pId, out before)) return 1;

            int previous;
            if (!pPrevious._aliveEpoch.TryGetValue(pId, out previous)) previous = 0;
            bool same = before.Alive == pNow.Alive && before.DeathYear == pNow.DeathYear;
            return same ? previous : previous + 1;
        }

        private EvidenceQuality Classify(KinNode pNode)
        {
            bool has_father = pNode.father >= 0L;
            bool has_mother = pNode.mother >= 0L;

            bool dna_only = (pNode.parent1 >= 0L && pNode.parent1 != pNode.father &&
                             pNode.parent1 != pNode.mother) ||
                            (pNode.parent2 >= 0L && pNode.parent2 != pNode.father &&
                             pNode.parent2 != pNode.mother);
            if (dna_only) return EvidenceQuality.Conflicted;
            if (has_father && has_mother && pNode.father == pNode.mother) return EvidenceQuality.Conflicted;

            if (has_father && !_graph.Contains(pNode.father)) return EvidenceQuality.Unknown;
            if (has_mother && !_graph.Contains(pNode.mother)) return EvidenceQuality.Unknown;

            if (has_father && has_mother) return EvidenceQuality.Confirmed;
            if (has_father || has_mother) return EvidenceQuality.Estimated;
            return EvidenceQuality.Unknown;
        }

        // ------------------------------------------------------------ 向上 BFS

        private UpClosure BuildUp(long pStartId, DescentLaw pDescent)
        {
            UpClosure closure = new UpClosure
            {
                Steps = new Dictionary<long, UpStep>(),
                Complete = true,
                Cycle = false
            };

            KinNode start;
            if (!_graph.TryGet(pStartId, out start))
            {
                closure.Complete = false;
                return closure;
            }

            closure.Steps[pStartId] = new UpStep { Distance = 0, Path = new long[] { pStartId } };
            Queue<long> queue = new Queue<long>();
            queue.Enqueue(pStartId);

            int guard = 0;
            int limit = _graph.Count + 1;

            while (queue.Count > 0)
            {
                if (++guard > limit)
                {
                    closure.Complete = false;
                    break;
                }

                long current_id = queue.Dequeue();
                UpStep step = closure.Steps[current_id];

                KinNode node;
                if (!_graph.TryGet(current_id, out node))
                {
                    closure.Complete = false;
                    continue;
                }

                foreach (long parent_id in LegalParents(node, pDescent))
                {
                    if (parent_id < 0L) continue;

                    if (!_graph.Contains(parent_id))
                    {
                        closure.Complete = false;
                        continue;
                    }

                    if (Contains(step.Path, parent_id))
                    {
                        closure.Cycle = true;
                        closure.Complete = false;
                        continue;
                    }

                    if (closure.Steps.ContainsKey(parent_id)) continue;

                    long[] path = new long[step.Path.Length + 1];
                    Array.Copy(step.Path, 0, path, 0, step.Path.Length);
                    path[path.Length - 1] = parent_id;
                    closure.Steps[parent_id] = new UpStep
                    {
                        Distance = step.Distance + 1,
                        Path = path
                    };
                    queue.Enqueue(parent_id);
                }
            }

            return closure;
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

        private static bool TryLookup(Dictionary<long, Dictionary<long, int>> pOrders,
            long pParentId, long pChildId, out int pOrder)
        {
            pOrder = UnknownOrder;
            Dictionary<long, int> orders;
            if (!pOrders.TryGetValue(pParentId, out orders)) return false;
            return orders.TryGetValue(pChildId, out pOrder);
        }

        private static int LawIndex(DescentLaw pDescent)
        {
            int law = (int)pDescent;
            return law < 0 || law > 2 ? 2 : law;
        }

        private static long Key(long pId, DescentLaw pDescent)
        {
            return (pId << 2) | (long)LawIndex(pDescent);
        }
    }
}
