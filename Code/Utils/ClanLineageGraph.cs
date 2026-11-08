using System.Collections.Generic;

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
