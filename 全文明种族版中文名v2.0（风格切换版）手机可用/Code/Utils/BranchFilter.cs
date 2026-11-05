using System.Collections.Generic;

namespace Chinese_Name.utils;

/// <summary>
/// 单支视野：只看某个人往下的一支，外加他回到始祖的那条父系路径。
/// 「家族庞大之后想单看一支根本无从寻找」——不是把别人折叠，是把他们真正移出画布。
/// 纯逻辑，不引用游戏类型，Tools/sim 直链同一份源码。
/// </summary>
public static class BranchFilter
{
    /// <summary>某人往下全部后代（含跨代、含已故），不含本人。</summary>
    public static HashSet<long> Descendants(ClanLineageGraph pGraph, long pRootId)
    {
        HashSet<long> result = new HashSet<long>();
        if (pGraph == null || !pGraph.nodes.ContainsKey(pRootId)) return result;

        Dictionary<long, List<long>> children = new Dictionary<long, List<long>>();
        foreach (ClanLineageEdge edge in pGraph.edges)
        {
            List<long> list;
            if (!children.TryGetValue(edge.parentId, out list))
            {
                list = new List<long>();
                children.Add(edge.parentId, list);
            }
            if (!list.Contains(edge.childId)) list.Add(edge.childId);
        }

        List<long> frontier = new List<long> { pRootId };
        while (frontier.Count > 0)
        {
            List<long> next = new List<long>();
            foreach (long id in frontier)
            {
                List<long> links;
                if (!children.TryGetValue(id, out links)) continue;
                foreach (long child in links)
                    if (result.Add(child)) next.Add(child);
            }
            frontier = next;
        }
        return result;
    }

    /// <summary>某人沿父系（父不明时退 parent1）回到始祖的路径，含两端。走不通时只回本人。</summary>
    public static List<long> LineToFounder(ClanLineageGraph pGraph, long pId, long pFounderId)
    {
        List<long> path = new List<long>();
        if (pGraph == null || !pGraph.nodes.ContainsKey(pId)) return path;
        path.Add(pId);
        long cursor = pId;
        for (int guard = 0; guard < 256 && cursor != pFounderId; guard++)
        {
            KinNode node;
            if (!pGraph.nodes.TryGetValue(cursor, out node)) break;
            long parent = node.father;
            if (parent < 0L) parent = node.parent1;
            if (parent < 0L || parent == cursor) break;
            path.Add(parent);
            cursor = parent;
        }
        return path;
    }

    /// <summary>一支 = 全部后代 ∪ 到始祖的父系路径。</summary>
    public static HashSet<long> Branch(ClanLineageGraph pGraph, long pRootId, long pFounderId)
    {
        HashSet<long> result = Descendants(pGraph, pRootId);
        result.Add(pRootId);
        foreach (long id in LineToFounder(pGraph, pRootId, pFounderId)) result.Add(id);
        return result;
    }

    /// <summary>把视野裁到 pKeep 之内：节点做交集，边只留两端都在集合里的。</summary>
    public static ClanLineageScope Filter(ClanLineageScope pScope, HashSet<long> pKeep)
    {
        ClanLineageScope result = new ClanLineageScope
        {
            focusId = pScope.focusId,
            up = pScope.up,
            down = pScope.down
        };
        if (pScope == null || pKeep == null) return result;
        foreach (long id in pScope.nodes)
            if (pKeep.Contains(id)) result.nodes.Add(id);
        foreach (ClanLineageEdge edge in pScope.edges)
            if (result.nodes.Contains(edge.parentId) && result.nodes.Contains(edge.childId))
                result.edges.Add(edge);
        return result;
    }
}
