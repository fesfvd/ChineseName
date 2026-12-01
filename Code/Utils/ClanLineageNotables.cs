using System.Collections.Generic;

namespace Chinese_Name.utils;

/// <summary>当前候选视野内的身份命中者、其真实祖先连接及焦点。只处理 ID 与原边，不猜亲缘。</summary>
public sealed class ClanLineageNotables
{
    public readonly ClanLineageScope scope = new ClanLineageScope();
    public int hitCount;
    public int connectorCount;

    /// <summary>沿候选原边逆向迭代闭包；不越视野、不限人数代数，不改输入集合。</summary>
    public static ClanLineageNotables Apply(ClanLineageScope pSource, HashSet<long> pHits)
    {
        ClanLineageNotables result = new ClanLineageNotables();
        if (pSource == null) return result;
        ClanLineageScope scope = result.scope;
        scope.focusId = pSource.focusId;
        scope.up = pSource.up;
        scope.down = pSource.down;
        Dictionary<long, List<long>> parents = new Dictionary<long, List<long>>();
        foreach (ClanLineageEdge edge in pSource.edges)
        {
            if (!pSource.nodes.Contains(edge.parentId) || !pSource.nodes.Contains(edge.childId)) continue;
            List<long> list;
            if (!parents.TryGetValue(edge.childId, out list))
            {
                list = new List<long>();
                parents.Add(edge.childId, list);
            }
            list.Add(edge.parentId);
        }

        Queue<long> pending = new Queue<long>();
        foreach (long id in pSource.nodes)
        {
            if (pHits == null || !pHits.Contains(id)) continue;
            result.hitCount++;
            scope.nodes.Add(id);
            pending.Enqueue(id);
        }
        while (pending.Count > 0)
        {
            List<long> list;
            if (!parents.TryGetValue(pending.Dequeue(), out list)) continue;
            foreach (long id in list)
                if (scope.nodes.Add(id)) pending.Enqueue(id);
        }
        // 焦点仅作定位锚点；零命中时不能因为保焦点又把其整条祖先链收回来。
        if (pSource.nodes.Contains(pSource.focusId)) scope.nodes.Add(pSource.focusId);
        result.connectorCount = scope.nodes.Count - result.hitCount;
        foreach (long id in scope.nodes)
        {
            int count = pSource.HiddenParentCount(id);
            if (count > 0) scope.hiddenParents[id] = count;
            count = pSource.HiddenChildCount(id);
            if (count > 0) scope.hiddenChildren[id] = count;
        }
        foreach (ClanLineageEdge edge in pSource.edges)
        {
            if (!pSource.nodes.Contains(edge.parentId) || !pSource.nodes.Contains(edge.childId)) continue;
            bool parent = scope.nodes.Contains(edge.parentId);
            bool child = scope.nodes.Contains(edge.childId);
            if (parent && child) scope.edges.Add(edge);
            else if (parent) Increment(scope.hiddenChildren, edge.parentId);
            else if (child) Increment(scope.hiddenParents, edge.childId);
        }
        return result;
    }

    private static void Increment(Dictionary<long, int> pCounts, long pId)
    {
        int count;
        pCounts.TryGetValue(pId, out count);
        pCounts[pId] = count + 1;
    }
}
