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
    /// 索引在 GenealogyArchive / 证明层之间共享，语义与原 GenealogyRepository.BuildUp
    /// 完全一致（同一份 BFS，同一条路径选择）。
    ///
    /// 失效方式（D207）：正常路径是写时增量——构造时把自己挂成 KinGraph 的观察者，
    /// 之后每次 Set/Clear 只按 before/after 补那几条边与那几个缓存键；只有「缓存实例
    /// 与图的版本对不上」（观察者被替换、索引没挂上）才整棵重建。版本号仍是对账凭据。
    /// </summary>
    public sealed class KinIndex : IKinGraphObserver
    {
        /// <summary>出生序未知时的取值；真实序次从 1 开始。</summary>
        public const int UnknownOrder = 0;

        private const int ClosureCapacity = 64;

        private static readonly KinGraph EmptyGraph = new KinGraph();

        private static readonly ConditionalWeakTable<KinGraph, Cache> Caches =
            new ConditionalWeakTable<KinGraph, Cache>();

        private sealed class Cache
        {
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
        private int _revision;
        private int _count;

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

#if LEDGER_SIM
        /// <summary>探针构建专用：重建分段累计毫秒。[0] 建表（邻接+证据+签名+世代） [1] 三表排序 [2] 出生序。</summary>
        internal static readonly double[] PhaseMs = new double[3];
        private static long _phaseStamp;

        internal static void ResetPhases()
        {
            PhaseMs[0] = 0.0;
            PhaseMs[1] = 0.0;
            PhaseMs[2] = 0.0;
        }

        private static void PhaseMark(int pSlot)
        {
            long now = Stopwatch.GetTimestamp();
            PhaseMs[pSlot] += (now - _phaseStamp) * 1000.0 / Stopwatch.Frequency;
            _phaseStamp = now;
        }
#endif

        private KinIndex(KinGraph pGraph, int pRevision, KinIndex pPrevious)
        {
            _graph = pGraph;
            _revision = pRevision;
            _count = pGraph.Count;

#if LEDGER_SIM
            _phaseStamp = Stopwatch.GetTimestamp();
#endif
            foreach (KinNode node in pGraph.All())
            {
                Link(_byFather, node.father, node.id);
                Link(_byMother, node.mother, node.id);
                Link(_allChildren, node.father, node.id);
                Link(_allChildren, node.mother, node.id);
                Link(_allChildren, node.parent1, node.id);
                Link(_allChildren, node.parent2, node.id);

                _evidence[node.id] = Classify(node);
                _parentSignature[node.id] = SignatureOf(node);
                _aliveSignature[node.id] = AliveSignatureOf(node);
                _parentEpoch[node.id] = NextParentEpoch(pPrevious, node.id, _parentSignature[node.id]);
                _aliveEpoch[node.id] = NextAliveEpoch(pPrevious, node.id, _aliveSignature[node.id]);
            }
#if LEDGER_SIM
            PhaseMark(0);
#endif

            foreach (KeyValuePair<long, List<long>> pair in _byFather) pair.Value.Sort();
            foreach (KeyValuePair<long, List<long>> pair in _byMother) pair.Value.Sort();
            foreach (KeyValuePair<long, List<long>> pair in _allChildren) pair.Value.Sort();
#if LEDGER_SIM
            PhaseMark(1);
#endif

            // 出生序不在这里排：只有被查询的族才排序（见 OrderMapFor）。
            // 30k 节点时这一步原本占构造器 38–43%（46k 节点 43%），而生产代码并不查它。
#if LEDGER_SIM
            PhaseMark(2);
#endif

            // 挂上写时观察者：此后这张图的每次 Set/Clear 走增量，不再整棵重建。
            pGraph.AttachObserver(this);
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

        /// <summary>
        /// 取这张图的索引。同一版本返回同一实例；正常路径下实例不会换，图变时它已经
        /// 自己就地更新过了。只有版本对不上（观察者没挂上/被替换）才整棵重建。
        /// </summary>
        public static KinIndex For(KinGraph pGraph)
        {
            KinGraph graph = pGraph ?? EmptyGraph;
            Cache cache = Caches.GetValue(graph, delegate { return new Cache(); });

            KinIndex cached = cache.Index;
            if (cached != null && cached._revision == graph.Revision) return cached;

            RebuildCount++;
            long rebuild_stamp = Stopwatch.GetTimestamp();
            if (cached != null) graph.DetachObserver(cached);

            KinIndex rebuilt = new KinIndex(graph, graph.Revision, cached);
            RebuildMs += (Stopwatch.GetTimestamp() - rebuild_stamp) * 1000.0 / Stopwatch.Frequency;
            cache.Index = rebuilt;
            return rebuilt;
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

            if (pDescent == DescentLaw.Bilateral)
            {
                // 平权取较小序次：任何一条合法线认可即可靠前。
                int best = UnknownOrder;
                int candidate;
                if (TryGetOrder(_byFather, _orderByFather, pParentId, pChildId, out candidate)) best = candidate;
                if (TryGetOrder(_byMother, _orderByMother, pParentId, pChildId, out candidate) &&
                    (best == UnknownOrder || candidate < best)) best = candidate;
                pOrder = best;
                return best != UnknownOrder;
            }

            if (pDescent == DescentLaw.Matrilineal)
                return TryGetOrder(_byMother, _orderByMother, pParentId, pChildId, out pOrder);
            return TryGetOrder(_byFather, _orderByFather, pParentId, pChildId, out pOrder);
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
            if (node.father >= 0L &&
                TryGetOrder(_byFather, _orderByFather, node.father, pId, out candidate)) best = candidate;
            if (node.mother >= 0L &&
                TryGetOrder(_byMother, _orderByMother, node.mother, pId, out candidate) &&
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

        // ------------------------------------------------------------ 增量更新（写时）

        /// <summary>
        /// 图写入一个节点后的增量更新。只补这个节点牵扯到的东西：六个邻接槽、它自己与
        /// 它子女的证据、两个世代号，以及以它的父/母为键的出生序与合法子女缓存。
        /// </summary>
        public void OnNodeChanged(KinNode pBefore, KinNode pAfter, bool pIsNew)
        {
            if (pIsNew || !_evidence.ContainsKey(pAfter.id)) AddNode(pAfter);
            else UpdateNode(pBefore, pAfter);

            _revision = _graph.Revision;
        }

        /// <summary>整张图被清空：派生数据全部作废。</summary>
        public void OnCleared()
        {
            _byFather.Clear();
            _byMother.Clear();
            _allChildren.Clear();
            _orderByFather.Clear();
            _orderByMother.Clear();
            _evidence.Clear();
            _parentEpoch.Clear();
            _aliveEpoch.Clear();
            _parentSignature.Clear();
            _aliveSignature.Clear();
            for (int law = 0; law < _legalChildren.Length; law++)
            {
                if (_legalChildren[law] != null) _legalChildren[law].Clear();
            }

            DropClosures();
            _count = 0;
            _revision = _graph.Revision;
        }

        private void AddNode(KinNode pNode)
        {
            _count = _graph.Count;

            Link(_byFather, pNode.father, pNode.id);
            Link(_byMother, pNode.mother, pNode.id);
            Link(_allChildren, pNode.father, pNode.id);
            Link(_allChildren, pNode.mother, pNode.id);
            Link(_allChildren, pNode.parent1, pNode.id);
            Link(_allChildren, pNode.parent2, pNode.id);

            _parentSignature[pNode.id] = SignatureOf(pNode);
            _aliveSignature[pNode.id] = AliveSignatureOf(pNode);
            _parentEpoch[pNode.id] = 1;
            _aliveEpoch[pNode.id] = 1;

            _evidence[pNode.id] = Classify(pNode);
            // 这个节点可能是别人早就指向的「图外父/母」；它一进图，那些子女的证据就要升级。
            RefreshChildEvidence(pNode.id);

            DropClosures();
            DropParentMemo(pNode.father);
            DropParentMemo(pNode.mother);
            DropParentMemo(pNode.parent1);
            DropParentMemo(pNode.parent2);
        }

        private void UpdateNode(KinNode pBefore, KinNode pAfter)
        {
            long id = pAfter.id;
            bool father_changed = pBefore.father != pAfter.father;
            bool mother_changed = pBefore.mother != pAfter.mother;
            bool dna_changed = pBefore.parent1 != pAfter.parent1 || pBefore.parent2 != pAfter.parent2;

            if (father_changed)
            {
                Unlink(_byFather, pBefore.father, id);
                Link(_byFather, pAfter.father, id);
                DropParentMemo(pBefore.father);
                DropParentMemo(pAfter.father);
            }

            if (mother_changed)
            {
                Unlink(_byMother, pBefore.mother, id);
                Link(_byMother, pAfter.mother, id);
                DropParentMemo(pBefore.mother);
                DropParentMemo(pAfter.mother);
            }

            bool display_changed = SyncAllChildren(pBefore, pAfter);

            if (pBefore.birth != pAfter.birth)
            {
                DropOrderMemo(_orderByFather, pBefore.father);
                DropOrderMemo(_orderByFather, pAfter.father);
                DropOrderMemo(_orderByMother, pBefore.mother);
                DropOrderMemo(_orderByMother, pAfter.mother);
            }

            _evidence[id] = Classify(pAfter);

            ParentSignature parent_now = SignatureOf(pAfter);
            int parent_epoch = 1;
            _parentEpoch.TryGetValue(id, out parent_epoch);
            ParentSignature parent_before;
            if (!_parentSignature.TryGetValue(id, out parent_before) ||
                !SameSignature(parent_before, parent_now)) parent_epoch++;
            _parentEpoch[id] = parent_epoch;
            _parentSignature[id] = parent_now;

            AliveSignature alive_now = AliveSignatureOf(pAfter);
            int alive_epoch = 1;
            _aliveEpoch.TryGetValue(id, out alive_epoch);
            AliveSignature alive_before;
            if (!_aliveSignature.TryGetValue(id, out alive_before) ||
                alive_before.Alive != alive_now.Alive ||
                alive_before.DeathYear != alive_now.DeathYear) alive_epoch++;
            _aliveEpoch[id] = alive_epoch;
            _aliveSignature[id] = alive_now;

            if (display_changed || father_changed || mother_changed || dna_changed) DropClosures();
        }

        /// <summary>展示口径的父集合（四槽去重）比对后补边；返回是否有增删。</summary>
        private bool SyncAllChildren(KinNode pBefore, KinNode pAfter)
        {
            long[] before = DistinctParents(pBefore);
            long[] after = DistinctParents(pAfter);
            bool changed = false;

            for (int i = 0; i < before.Length; i++)
            {
                if (Holds(after, before[i])) continue;
                Unlink(_allChildren, before[i], pAfter.id);
                changed = true;
            }

            for (int i = 0; i < after.Length; i++)
            {
                if (Holds(before, after[i])) continue;
                Link(_allChildren, after[i], pAfter.id);
                changed = true;
            }

            return changed;
        }

        private static long[] DistinctParents(KinNode pNode)
        {
            long[] slots = { pNode.father, pNode.mother, pNode.parent1, pNode.parent2 };
            long[] kept = new long[slots.Length];
            int count = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] < 0L || Holds(kept, count, slots[i])) continue;
                kept[count++] = slots[i];
            }

            if (count == kept.Length) return kept;

            long[] trimmed = new long[count];
            Array.Copy(kept, trimmed, count);
            return trimmed;
        }

        private static bool Holds(long[] pValues, long pValue)
        {
            return Holds(pValues, pValues.Length, pValue);
        }

        private static bool Holds(long[] pValues, int pCount, long pValue)
        {
            for (int i = 0; i < pCount; i++)
            {
                if (pValues[i] == pValue) return true;
            }

            return false;
        }

        /// <summary>父指针指向图外时，重算它那些子女的证据（父入图会让 Unknown 升到 Estimated/Confirmed）。</summary>
        private void RefreshChildEvidence(long pParentId)
        {
            if (pParentId < 0L) return;

            List<long> children;
            if (!_allChildren.TryGetValue(pParentId, out children)) return;

            for (int i = 0; i < children.Count; i++)
            {
                KinNode child;
                if (!_graph.TryGet(children[i], out child)) continue;
                _evidence[child.id] = Classify(child);
            }
        }

        /// <summary>这个父的子女集合变了：合法线视图与出生序表都要重算。</summary>
        private void DropParentMemo(long pParentId)
        {
            if (pParentId < 0L) return;

            for (int law = 0; law < _legalChildren.Length; law++)
            {
                if (_legalChildren[law] != null) _legalChildren[law].Remove(pParentId);
            }

            _orderByFather.Remove(pParentId);
            _orderByMother.Remove(pParentId);
        }

        private static void DropOrderMemo(Dictionary<long, Dictionary<long, int>> pOrders, long pParentId)
        {
            if (pParentId >= 0L) pOrders.Remove(pParentId);
        }

        /// <summary>结构变了，祖先闭包全作废（只缓存 64 条，重建很便宜）。</summary>
        private void DropClosures()
        {
            _closures.Clear();
            _closureStamp.Clear();
            _closureOrder.Clear();
        }

        private static ParentSignature SignatureOf(KinNode pNode)
        {
            return new ParentSignature
            {
                Father = pNode.father,
                Mother = pNode.mother,
                Parent1 = pNode.parent1,
                Parent2 = pNode.parent2
            };
        }

        private static AliveSignature AliveSignatureOf(KinNode pNode)
        {
            return new AliveSignature
            {
                Alive = pNode.alive,
                DeathYear = pNode.deathYear
            };
        }

        private static bool SameSignature(ParentSignature pLeft, ParentSignature pRight)
        {
            return pLeft.Father == pRight.Father && pLeft.Mother == pRight.Mother &&
                   pLeft.Parent1 == pRight.Parent1 && pLeft.Parent2 == pRight.Parent2;
        }

        // ------------------------------------------------------------ 建索引

        /// <summary>挂一条边，保持升序（同年并列按 id、平权并集都靠这个次序）。重复边直接忽略。</summary>
        private static void Link(Dictionary<long, List<long>> pMap, long pParentId, long pChildId)
        {
            if (pParentId < 0L) return;

            List<long> list;
            if (!pMap.TryGetValue(pParentId, out list))
            {
                list = new List<long>();
                pMap[pParentId] = list;
            }

            int at = list.BinarySearch(pChildId);
            if (at >= 0) return;
            list.Insert(~at, pChildId);
        }

        /// <summary>摘一条边；摘空了的父键直接移除，免得留下空表影响「有没有子女」的判断。</summary>
        private static void Unlink(Dictionary<long, List<long>> pMap, long pParentId, long pChildId)
        {
            if (pParentId < 0L) return;

            List<long> list;
            if (!pMap.TryGetValue(pParentId, out list)) return;

            int at = list.BinarySearch(pChildId);
            if (at >= 0) list.RemoveAt(at);
            if (list.Count == 0) pMap.Remove(pParentId);
        }

        // ------------------------------------------------------------ 出生序（按族惰性）

        /// <summary>
        /// 某族（同一父或同一母）的出生序表，1 基；第一次被查询时才排序并记住。
        /// 邻接表本身已按 id 升序，所以同年并列的次序稳定，不必再排一次邻接表。
        /// </summary>
        private Dictionary<long, int> OrderMapFor(Dictionary<long, List<long>> pChildren,
            Dictionary<long, Dictionary<long, int>> pOrders, long pParentId)
        {
            Dictionary<long, int> orders;
            if (pOrders.TryGetValue(pParentId, out orders)) return orders;

            List<long> ids;
            if (!pChildren.TryGetValue(pParentId, out ids) || ids.Count == 0) return null;

            List<long> ordered = new List<long>(ids);
            ordered.Sort(CompareBirthOrder);

            orders = new Dictionary<long, int>(ordered.Count);
            for (int i = 0; i < ordered.Count; i++) orders[ordered[i]] = i + 1;
            pOrders[pParentId] = orders;
            return orders;
        }

        private bool TryGetOrder(Dictionary<long, List<long>> pChildren,
            Dictionary<long, Dictionary<long, int>> pOrders,
            long pParentId, long pChildId, out int pOrder)
        {
            pOrder = UnknownOrder;
            Dictionary<long, int> orders = OrderMapFor(pChildren, pOrders, pParentId);
            return orders != null && orders.TryGetValue(pChildId, out pOrder);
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
            return SameSignature(before, pNow) ? previous : previous + 1;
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