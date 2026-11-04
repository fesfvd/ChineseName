using System.Collections.Generic;

namespace Chinese_Name.utils;

/// <summary>焦点视野：以某人为中心，最多向上 pUp 代、向下 pDown 代。
/// 画布只绘制这份诱导子图；边界节点被折叠的父/子数量另行统计，
/// 供 UI 提示"另有几位祖先/后代未显示"。不含任何游戏类型，可直接跑推演。</summary>
public sealed class ClanLineageScope
{
    public const int MaxDepth = 6;

    public long focusId = -1L;
    public int up;
    public int down;
    public readonly HashSet<long> nodes = new HashSet<long>();
    public readonly List<ClanLineageEdge> edges = new List<ClanLineageEdge>();
    /// <summary>节点 id → 未进入视野的直接父辈数量。</summary>
    public readonly Dictionary<long, int> hiddenParents = new Dictionary<long, int>();
    /// <summary>节点 id → 未进入视野的直接子辈数量。</summary>
    public readonly Dictionary<long, int> hiddenChildren = new Dictionary<long, int>();

    public static ClanLineageScope Build(ClanLineageGraph pGraph, long pFocusId, int pUp, int pDown)
    {
        ClanLineageScope result = new ClanLineageScope
        {
            focusId = pFocusId,
            up = Clamp(pUp),
            down = Clamp(pDown)
        };
        if (pGraph == null || !pGraph.nodes.ContainsKey(pFocusId)) return result;

        Dictionary<long, List<ClanLineageEdge>> parents = new Dictionary<long, List<ClanLineageEdge>>();
        Dictionary<long, List<ClanLineageEdge>> children = new Dictionary<long, List<ClanLineageEdge>>();
        foreach (ClanLineageEdge edge in pGraph.edges)
        {
            Add(children, edge.parentId, edge);
            Add(parents, edge.childId, edge);
        }

        result.nodes.Add(pFocusId);
        Walk(result, parents, pFocusId, result.up, true);
        Walk(result, children, pFocusId, result.down, false);

        foreach (ClanLineageEdge edge in pGraph.edges)
            if (result.nodes.Contains(edge.parentId) && result.nodes.Contains(edge.childId))
                result.edges.Add(edge);

        foreach (long id in result.nodes)
        {
            int hiddenParent = CountOutside(parents, id, result.nodes, true);
            int hiddenChild = CountOutside(children, id, result.nodes, false);
            if (hiddenParent > 0) result.hiddenParents[id] = hiddenParent;
            if (hiddenChild > 0) result.hiddenChildren[id] = hiddenChild;
        }

        return result;
    }

    public bool Contains(long pId)
    {
        return nodes.Contains(pId);
    }

    public int HiddenParentCount(long pId)
    {
        int count;
        return hiddenParents.TryGetValue(pId, out count) ? count : 0;
    }

    public int HiddenChildCount(long pId)
    {
        int count;
        return hiddenChildren.TryGetValue(pId, out count) ? count : 0;
    }

    public static int Clamp(int pDepth)
    {
        if (pDepth < 0) return 0;
        return pDepth > MaxDepth ? MaxDepth : pDepth;
    }

    /// <summary>按层推进，最多 pDepth 层；每层只沿一个方向（父或子）扩展。</summary>
    private static void Walk(ClanLineageScope pScope, Dictionary<long, List<ClanLineageEdge>> pLinks,
                             long pStart, int pDepth, bool pUp)
    {
        if (pDepth <= 0) return;
        List<long> frontier = new List<long> { pStart };
        for (int level = 0; level < pDepth; level++)
        {
            List<long> next = new List<long>();
            foreach (long id in frontier)
            {
                List<ClanLineageEdge> links;
                if (!pLinks.TryGetValue(id, out links)) continue;
                foreach (ClanLineageEdge edge in links)
                {
                    long other = pUp ? edge.parentId : edge.childId;
                    if (pScope.nodes.Add(other)) next.Add(other);
                }
            }

            if (next.Count == 0) break;
            frontier = next;
        }
    }

    private static int CountOutside(Dictionary<long, List<ClanLineageEdge>> pLinks, long pId,
                                    HashSet<long> pInside, bool pUp)
    {
        List<ClanLineageEdge> links;
        if (!pLinks.TryGetValue(pId, out links)) return 0;
        int count = 0;
        foreach (ClanLineageEdge edge in links)
        {
            long other = pUp ? edge.parentId : edge.childId;
            if (!pInside.Contains(other)) count++;
        }

        return count;
    }

    private static void Add(Dictionary<long, List<ClanLineageEdge>> pLinks, long pFrom, ClanLineageEdge pEdge)
    {
        List<ClanLineageEdge> list;
        if (!pLinks.TryGetValue(pFrom, out list))
        {
            list = new List<ClanLineageEdge>();
            pLinks.Add(pFrom, list);
        }

        list.Add(pEdge);
    }
}
