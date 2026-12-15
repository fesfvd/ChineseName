using System.Collections.Generic;
using Chinese_Name.lineage;

namespace Chinese_Name.utils;

public enum LineageParentKind
{
    Father = 0,
    Mother = 1,
    Parent = 2
}

public struct ClanLineageEdge
{
    public long parentId;
    public long childId;
    public LineageParentKind kind;
}

/// <summary>
/// 世次查询的三态：查到 / 图内但不在法理世系（外系）/ 无谱系证据。
/// 「外系」与「没记」是两件事，显示层必须分开——旧档缺证据会补，外系不会变。
/// </summary>
public enum GenerationLookup
{
    NoEvidence = 0,
    Known = 1,
    OutsideLine = 2
}

/// <summary>创始人的完整后代闭包；保留快照，不按存活状态或当前氏族筛选。</summary>
public sealed class ClanLineageGraph
{
    public readonly Dictionary<long, KinNode> nodes = new Dictionary<long, KinNode>();
    public readonly List<ClanLineageEdge> edges = new List<ClanLineageEdge>();
    public long founderId;
    public int rejectedEdgeCount;

    public static ClanLineageGraph Build(KinGraph pGraph, long pFounderId)
    {
        return Build(pGraph, pFounderId, false, default(KinNode));
    }

    /// <summary>
    /// 始祖节点缺失时的只读叠加：用调用方给的占位节点当根，仍从账本其余节点找他的子女。
    /// 早先为此把整张 KinGraph 复制一份；大账本下打开一次世系图就要多复制几万个节点。
    /// 占位节点只进入本次构图，不写回账本。
    /// </summary>
    public static ClanLineageGraph Build(KinGraph pGraph, long pFounderId, KinNode pFounderOverride)
    {
        return Build(pGraph, pFounderId, true, pFounderOverride);
    }

    private static ClanLineageGraph Build(KinGraph pGraph, long pFounderId,
                                          bool pHasFounderOverride, KinNode pFounderOverride)
    {
        ClanLineageGraph result = new ClanLineageGraph { founderId = pFounderId };
        KinNode founder;
        if (pGraph == null || pFounderId < 0L) return result;
        if (!pGraph.TryGet(pFounderId, out founder))
        {
            if (!pHasFounderOverride) return result;
            founder = pFounderOverride;
            founder.id = pFounderId;
        }

        // 只扫一次账本建反向索引，不在每次展开子女时重扫全体人物。
        Dictionary<long, List<ClanLineageEdge>> children = new Dictionary<long, List<ClanLineageEdge>>();
        foreach (KinNode node in pGraph.All())
        {
            IndexParent(children, node.father, node.id, LineageParentKind.Father);
            if (node.mother != node.father)
                IndexParent(children, node.mother, node.id, LineageParentKind.Mother);
            if (node.parent1 != node.father && node.parent1 != node.mother)
                IndexParent(children, node.parent1, node.id, LineageParentKind.Parent);
            if (node.parent2 != node.father && node.parent2 != node.mother && node.parent2 != node.parent1)
                IndexParent(children, node.parent2, node.id, LineageParentKind.Parent);
        }

        foreach (List<ClanLineageEdge> list in children.Values)
            list.Sort((a, b) => a.childId.CompareTo(b.childId));

        // 迭代 DFS：灰色节点仍在当前路径中，只有指向灰色节点的返祖边需要丢弃。
        // 已完成节点之间的交叉边仍保留，故同一后代可以保留双方父母。
        Dictionary<long, byte> state = new Dictionary<long, byte>();
        List<TraversalFrame> stack = new List<TraversalFrame>();
        result.nodes.Add(pFounderId, founder);
        state.Add(pFounderId, 1);
        stack.Add(new TraversalFrame { id = pFounderId });
        while (stack.Count > 0)
        {
            int top = stack.Count - 1;
            TraversalFrame frame = stack[top];
            List<ClanLineageEdge> next;
            if (!children.TryGetValue(frame.id, out next) || frame.nextEdge >= next.Count)
            {
                state[frame.id] = 2;
                stack.RemoveAt(top);
                continue;
            }

            ClanLineageEdge edge = next[frame.nextEdge++];
            stack[top] = frame;
            byte childState;
            state.TryGetValue(edge.childId, out childState);
            if (childState == 1)
            {
                result.rejectedEdgeCount++;
                continue;
            }

            result.edges.Add(edge);
            if (childState == 2) continue;
            KinNode child;
            if (!pGraph.TryGet(edge.childId, out child)) continue;
            result.nodes.Add(edge.childId, child);
            state.Add(edge.childId, 1);
            stack.Add(new TraversalFrame { id = edge.childId });
        }

        return result;
    }

    // ------------------------------------------------------------ 世次（1 基）

    /// <summary>
    /// 自 pRootId 沿法理父母边向下的世次表：根 = 1，每下一层 +1。只认显式父/母槽：
    /// 父系只走父边、母系只走母边、双系两边都走；parent1/parent2 是血亲槽，不作法理边
    /// （与 GenealogyRepository.Prove 同口径）。根不在图内返回空表；图外与不可达节点不收录。
    ///
    /// 世次的唯一来源是谱系图证明，不读原版 Actor.generation（那是 max(父,母)+1 的生物
    /// 深度，会混进外嫁/入赘配偶的世系），也不读任何旧档缓存值。批量取值请缓存返回的字典。
    /// </summary>
    public Dictionary<long, int> BuildGenerationRanks(long pRootId, DescentLaw pDescent)
    {
        Dictionary<long, int> ranks = new Dictionary<long, int>();
        if (pRootId < 0L || !nodes.ContainsKey(pRootId)) return ranks;

        Dictionary<long, List<ClanLineageEdge>> children = LegalChildren(pDescent);
        ranks.Add(pRootId, 1);
        Queue<long> pending = new Queue<long>();
        pending.Enqueue(pRootId);
        while (pending.Count > 0)
        {
            long parent = pending.Dequeue();
            int rank = ranks[parent] + 1;
            List<ClanLineageEdge> list;
            if (!children.TryGetValue(parent, out list)) continue;

            for (int i = 0; i < list.Count; i++)
            {
                long child = list[i].childId;
                if (ranks.ContainsKey(child)) continue;
                ranks.Add(child, rank);
                pending.Enqueue(child);
            }
        }

        return ranks;
    }

    /// <summary>以始祖为根的世次表；语义同 <see cref="BuildGenerationRanks(long,DescentLaw)"/>。</summary>
    public Dictionary<long, int> BuildGenerationRanks(DescentLaw pDescent)
    {
        return BuildGenerationRanks(founderId, pDescent);
    }

    /// <summary>本宗房图以合乎法度的始祖子女开支，房内只沿法理边。</summary>
    internal ClanLineageGraph BuildFounderRoomGraph(long pRoomFounder, DescentLaw pDescent, out Dictionary<long, int> pNumbers)
    {
        var rooms = new ClanLineageGraph { founderId = pRoomFounder };
        pNumbers = new Dictionary<long, int>();
        if (!nodes.TryGetValue(pRoomFounder, out KinNode founder)) return rooms;
        rooms.nodes.Add(pRoomFounder, founder);

        Dictionary<long, List<ClanLineageEdge>> children = LegalChildren(pDescent);
        if (pDescent != DescentLaw.Bilateral && children.TryGetValue(pRoomFounder, out var roots))
            NumberFounderRooms(roots, pDescent, pNumbers);

        var pending = new Queue<long>();
        pending.Enqueue(pRoomFounder);
        while (pending.Count > 0)
        {
            long parent = pending.Dequeue();
            if (!children.TryGetValue(parent, out var links)) continue;
            foreach (ClanLineageEdge edge in links)
            {
                if (!nodes.TryGetValue(edge.childId, out KinNode child)) continue;
                if (parent == pRoomFounder && !CanOpenFounderRoom(child, pDescent)) continue;
                rooms.edges.Add(edge);
                if (rooms.nodes.TryAdd(child.id, child)) pending.Enqueue(child.id);
            }
        }
        return rooms;
    }

    private void NumberFounderRooms(List<ClanLineageEdge> pRoots, DescentLaw pDescent,
                                    Dictionary<long, int> pNumbers)
    {
        var births = new Dictionary<int, KinNode?>();
        foreach (ClanLineageEdge edge in pRoots)
        {
            if (!nodes.TryGetValue(edge.childId, out KinNode child) || child.birthEvidenceVersion <= 0) continue;
            int order = pDescent == DescentLaw.Patrilineal ? child.fatherBirthOrder : child.motherBirthOrder;
            if (order > 0 && !births.TryAdd(order, child)) births[order] = null;
        }

        // 原始序次包含两性；缺掉一胎就无法确认后面有几房。
        int room = 0;
        for (int order = 1; births.TryGetValue(order, out KinNode? child) && child.HasValue; order++)
            if (CanOpenFounderRoom(child.Value, pDescent))
                pNumbers.Add(child.Value.id, ++room);
    }

    private static bool CanOpenFounderRoom(KinNode pChild, DescentLaw pDescent)
        => pDescent == DescentLaw.Bilateral || pChild.female == (pDescent == DescentLaw.Matrilineal);

    /// <summary>
    /// 单人世次查询（1 基）。不在图内、不是根的后代、或只经非法理槽相连时返回 false 并写 0。
    /// 每次调用会构建整张表；同一张图批量取值请用 BuildGenerationRanks 缓存字典。
    /// </summary>
    public bool TryGetGenerationRank(long pRootId, long pId, DescentLaw pDescent, out int pRank)
    {
        Dictionary<long, int> ranks = BuildGenerationRanks(pRootId, pDescent);
        return ranks.TryGetValue(pId, out pRank);
    }

    /// <summary>
    /// 三态判定的唯一实现：有世次 / 图内但不在法理世系（外系）/ 无谱系证据。
    /// 「图里没有这个人」也算无证据——宗子表里的旧档宗子可能根本没有账本节点，
    /// 那是没记下来，不是外系；只有确实进了图、却沿法理边走不到的人才是外系。
    /// </summary>
    public static GenerationLookup Classify(ClanLineageGraph pGraph, Dictionary<long, int> pRanks,
                                            long pId, out int pRank)
    {
        pRank = 0;
        if (pGraph == null || pRanks == null) return GenerationLookup.NoEvidence;
        if (pRanks.TryGetValue(pId, out pRank)) return GenerationLookup.Known;

        pRank = 0;
        return pGraph.nodes.ContainsKey(pId) ? GenerationLookup.OutsideLine : GenerationLookup.NoEvidence;
    }

    private Dictionary<long, List<ClanLineageEdge>> LegalChildren(DescentLaw pDescent)
    {
        Dictionary<long, List<ClanLineageEdge>> children = new Dictionary<long, List<ClanLineageEdge>>();
        for (int i = 0; i < edges.Count; i++)
        {
            ClanLineageEdge edge = edges[i];
            if (!IsLegalEdge(edge.kind, pDescent)) continue;

            List<ClanLineageEdge> list;
            if (!children.TryGetValue(edge.parentId, out list))
            {
                list = new List<ClanLineageEdge>();
                children.Add(edge.parentId, list);
            }

            list.Add(edge);
        }

        return children;
    }

    /// <summary>法理边：父系仅父边、母系仅母边、双系取父或母。</summary>
    private static bool IsLegalEdge(LineageParentKind pKind, DescentLaw pDescent)
    {
        if (pDescent == DescentLaw.Patrilineal) return pKind == LineageParentKind.Father;
        if (pDescent == DescentLaw.Matrilineal) return pKind == LineageParentKind.Mother;
        return pKind == LineageParentKind.Father || pKind == LineageParentKind.Mother;
    }

    private static void IndexParent(Dictionary<long, List<ClanLineageEdge>> pChildren,
                                    long pParentId, long pChildId, LineageParentKind pKind)
    {
        if (pParentId < 0L) return;
        List<ClanLineageEdge> list;
        if (!pChildren.TryGetValue(pParentId, out list))
        {
            list = new List<ClanLineageEdge>();
            pChildren.Add(pParentId, list);
        }

        list.Add(new ClanLineageEdge { parentId = pParentId, childId = pChildId, kind = pKind });
    }

    private struct TraversalFrame
    {
        public long id;
        public int nextEdge;
    }
}
