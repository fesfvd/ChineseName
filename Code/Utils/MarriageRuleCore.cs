using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Chinese_Name.utils;

/// <summary>一次禁婚判定的结论。</summary>
public enum MarriageVerdict
{
    /// <summary>任一方不在谱系账本，或亲等不可证：按宪法 8.7.4 放行。</summary>
    Unknown = 0,

    Allowed = 1,

    /// <summary>直系，或旁系在禁婚代数以内（宪法 8.7.2）。</summary>
    Forbidden = 2
}

/// <summary>
/// 血亲禁婚判定（宪法 8.7、D150）。纯逻辑：只读 KinGraph，不引用任何游戏类型，
/// Tools/sim 直链本文件跑用例；补丁层只负责「问一次、照做」。
///
/// 判据两级（8.7.2）：
///   直系——一方是另一方的祖先，不看代数一律禁；
///   旁系——存在可证共同祖先且 max(a, b) &lt;= pMaxDistance 时禁，
///          a、b 为两人各自到共同祖先的步数（本人为 0，父/母为 1）。
///
/// 血缘只认四个父母槽（KinEdges），族姓与族籍一律不作证据（8.6.5）。
/// 祖先表按人缓存，按 KinGraph.Revision 整体失效（8.7.8）；不落盘、不新增持久键。
/// </summary>
public sealed class MarriageBanIndex
{
    /// <summary>空图替身：调色板世界尚未就绪时用它，查谁都返回 Unknown。</summary>
    private static readonly KinGraph EmptyGraph = new KinGraph();

    private static readonly ConditionalWeakTable<KinGraph, Cache> Caches =
        new ConditionalWeakTable<KinGraph, Cache>();

    private sealed class Cache
    {
        public int Revision = -1;

        /// <summary>同一份图上可能按不同阈值各建一份，键是 maxDistance。</summary>
        public readonly Dictionary<int, MarriageBanIndex> ByDistance =
            new Dictionary<int, MarriageBanIndex>();
    }

    /// <summary>某人往上 pMaxDistance 代的祖先距离表；Incomplete 表示路上撞到缺失节点或本人无父母记录。</summary>
    private struct UpMap
    {
        public Dictionary<long, int> Distances;
        public bool Incomplete;
    }

    private readonly KinGraph _graph;
    private readonly int _maxDistance;
    private readonly Dictionary<long, UpMap> _up = new Dictionary<long, UpMap>();

    // 上溯用的暂存区（P0-5）：主线程单次调用，复用三个缓冲即可，结果不变。
    private readonly HashSet<long> _seen = new HashSet<long>();
    private readonly Queue<long> _queue = new Queue<long>();
    private readonly long[] _parents = new long[KinEdges.SlotCount];
    private readonly Queue<long> _upQueue = new Queue<long>();

    // 祖先闭包（S14）：恋爱门是人口级高频路径，原来每对候选都要两次全祖先 BFS。
    // 按人缓存一次，实例随 MarriageBanIndex 一起按 KinGraph.Revision 重建，不会读到旧图。
    private readonly Dictionary<long, HashSet<long>> _ancestors = new Dictionary<long, HashSet<long>>();

    private MarriageBanIndex(KinGraph pGraph, int pMaxDistance)
    {
        _graph = pGraph;
        _maxDistance = pMaxDistance;
    }

    /// <summary>按图版本取索引；同一版本、同一阈值返回同一实例。</summary>
    public static MarriageBanIndex For(KinGraph pGraph, int pMaxDistance)
    {
        KinGraph graph = pGraph ?? EmptyGraph;
        if (pMaxDistance < 0) pMaxDistance = 0;

        Cache cache = Caches.GetValue(graph, delegate { return new Cache(); });
        int revision = graph.Revision;
        if (cache.Revision != revision)
        {
            cache.ByDistance.Clear();
            cache.Revision = revision;
        }

        MarriageBanIndex index;
        if (cache.ByDistance.TryGetValue(pMaxDistance, out index)) return index;

        index = new MarriageBanIndex(graph, pMaxDistance);
        cache.ByDistance[pMaxDistance] = index;
        return index;
    }

    public KinGraph Graph { get { return _graph; } }

    public int MaxDistance { get { return _maxDistance; } }

    /// <summary>判这一对能否结为伴侣。调用方只在原版门已放行之后问它。</summary>
    public MarriageVerdict Decide(long pLeftId, long pRightId)
    {
        if (pLeftId < 0L || pRightId < 0L) return Unknown();
        if (pLeftId == pRightId) return MarriageVerdict.Forbidden;
        if (!_graph.Contains(pLeftId) || !_graph.Contains(pRightId)) return Unknown();

        // 直系不看代数：曾祖孙（3/0）也必须禁，不能交给 max(a, b) 判。
        if (IsAncestor(pLeftId, pRightId) || IsAncestor(pRightId, pLeftId))
        {
            return MarriageVerdict.Forbidden;
        }

        UpMap left = UpOf(pLeftId);
        UpMap right = UpOf(pRightId);

        int best = int.MaxValue;
        foreach (KeyValuePair<long, int> pair in left.Distances)
        {
            int other;
            if (!right.Distances.TryGetValue(pair.Key, out other)) continue;

            int worst = pair.Value > other ? pair.Value : other;
            if (worst < best) best = worst;
        }

        if (best != int.MaxValue) return best <= _maxDistance ? MarriageVerdict.Forbidden : MarriageVerdict.Allowed;

        // 没找到共同祖先：谱系本身残缺时只能说「不可证」，不能说「无血缘」。
        if (left.Incomplete || right.Incomplete) return Unknown();
        return MarriageVerdict.Allowed;
    }

    /// <summary>pAncestorId 是否是 pDescendantId 的祖先（父、母、parent1、parent2 四槽，任意代数）。</summary>
    private bool IsAncestor(long pAncestorId, long pDescendantId)
    {
        return AncestorsOf(pDescendantId).Contains(pAncestorId);
    }

    /// <summary>
    /// 某人的全部祖先闭包（不含本人）。同一图版本内每人只算一次：
    /// 原作每问一对就做两次全祖先 BFS，而 <see cref="Decide"/> 在人口级路径上被反复调用。
    /// 缓存与 <see cref="MarriageBanIndex"/> 同寿命——实例按 KinGraph.Revision 重建（见 <see cref="For"/>）。
    /// </summary>
    private HashSet<long> AncestorsOf(long pId)
    {
        HashSet<long> cached;
        if (_ancestors.TryGetValue(pId, out cached)) return cached;

        HashSet<long> closure = new HashSet<long>();
        HashSet<long> seen = _seen;
        Queue<long> queue = _queue;
        long[] parents = _parents;

        seen.Clear();
        queue.Clear();
        seen.Add(pId);
        queue.Enqueue(pId);

        while (queue.Count > 0)
        {
            long current = queue.Dequeue();
            KinNode node;
            if (!_graph.TryGet(current, out node)) continue;

            int count = KinEdges.ParentsOf(node, parents);
            for (int i = 0; i < count; i++)
            {
                long parent = parents[i];
                closure.Add(parent);
                if (seen.Add(parent)) queue.Enqueue(parent);
            }
        }

        _ancestors[pId] = closure;
        return closure;
    }

    /// <summary>收集两代以内祖先与「谱系是否撞墙」。结果按人缓存，同一图版本内只算一次。</summary>
    private UpMap UpOf(long pId)
    {
        UpMap cached;
        if (_up.TryGetValue(pId, out cached)) return cached;

        Dictionary<long, int> distances = new Dictionary<long, int>();
        Queue<long> queue = _upQueue;
        long[] parents = _parents;
        bool incomplete = false;

        queue.Clear();
        distances[pId] = 0;
        queue.Enqueue(pId);

        bool root = true;
        while (queue.Count > 0)
        {
            long current = queue.Dequeue();
            int distance = distances[current];

            KinNode node;
            if (!_graph.TryGet(current, out node)) continue;

            int count = KinEdges.ParentsOf(node, parents);
            if (count == 0)
            {
                // 本人无父母记录 = 血缘无从证明；更高层祖先没有父母记录只是族谱的自然顶端，
                // 不能据此把整对判成 Unknown（否则任何两支都被判不可证）。
                if (root) incomplete = true;
                root = false;
                continue;
            }

            root = false;

            if (distance >= _maxDistance) continue;

            for (int i = 0; i < count; i++)
            {
                long parent = parents[i];
                if (!_graph.Contains(parent))
                {
                    // 父/母本身没有谱系节点（旧档里更早的死者、别世界的人）：上溯到此为止，
                    // 但这个 id 本身仍是血缘证据——两个孩子记同一个父 id 就是同胞。
                    // 不记进来会让「同胞」掉进「不明」而被 8.7.4 放行。
                    incomplete = true;
                    if (!distances.ContainsKey(parent)) distances[parent] = distance + 1;
                    continue;
                }

                if (distances.ContainsKey(parent)) continue;
                distances[parent] = distance + 1;
                queue.Enqueue(parent);
            }
        }

        UpMap map;
        map.Distances = distances;
        map.Incomplete = incomplete;
        _up[pId] = map;
        return map;
    }

    private static MarriageVerdict Unknown()
    {
        // 宪法 8.7.4：不明放行，不写日志、不计数——补丁层不该为一条诊断路径维护全局状态。
        return MarriageVerdict.Unknown;
    }
}
