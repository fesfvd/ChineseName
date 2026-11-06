using System;
using System.Collections.Generic;

namespace Chinese_Name.utils;

public struct ClanLineagePosition
{
    public long id;
    public float x;
    public float y;
    public int layer;
}

/// <summary>无游戏类型依赖的分层布局；坐标为左上原点下的节点中心。</summary>
public sealed class ClanLineageLayout
{
    public readonly Dictionary<long, ClanLineagePosition> positions = new Dictionary<long, ClanLineagePosition>();
    public float width;
    public float height;

    public static ClanLineageLayout Build(ClanLineageGraph pGraph, float pNodeWidth = 64f,
                                          float pLayerGap = 86f, float pSiblingGap = 14f)
    {
        if (pGraph == null) return new ClanLineageLayout();
        return Build(pGraph.nodes.Keys, pGraph.edges, pNodeWidth, pLayerGap, pSiblingGap);
    }

    /// <summary>只对给定的节点集合与边集合布局；焦点视野抽取子图后走这一入口。</summary>
    public static ClanLineageLayout Build(ICollection<long> pNodes, IList<ClanLineageEdge> pEdges,
                                          float pNodeWidth = 64f, float pLayerGap = 86f,
                                          float pSiblingGap = 14f)
    {
        ClanLineageLayout result = new ClanLineageLayout();
        if (pNodes == null || pEdges == null || pNodes.Count == 0) return result;

        Dictionary<long, List<long>> children = new Dictionary<long, List<long>>();
        Dictionary<long, List<long>> parents = new Dictionary<long, List<long>>();
        Dictionary<long, int> remaining = new Dictionary<long, int>();
        Dictionary<long, int> depth = new Dictionary<long, int>();
        foreach (long id in pNodes)
        {
            remaining.Add(id, 0);
            depth.Add(id, 0);
        }

        foreach (ClanLineageEdge edge in pEdges)
        {
            if (!remaining.ContainsKey(edge.parentId) || !remaining.ContainsKey(edge.childId)) continue;
            AddLink(children, edge.parentId, edge.childId);
            AddLink(parents, edge.childId, edge.parentId);
            remaining[edge.childId]++;
        }

        // 最长路分层，以可靠亲子边为准，不使用存档的 generation 或人物 ID 代替深度。
        SortedSet<long> ready = new SortedSet<long>();
        foreach (KeyValuePair<long, int> pair in remaining)
            if (pair.Value == 0) ready.Add(pair.Key);

        List<List<long>> layers = new List<List<long>>();
        while (ready.Count > 0)
        {
            long id = ready.Min;
            ready.Remove(id);
            int layer = depth[id];
            while (layers.Count <= layer) layers.Add(new List<long>());
            layers[layer].Add(id);
            List<long> next;
            if (!children.TryGetValue(id, out next)) continue;
            foreach (long child in next)
            {
                depth[child] = Math.Max(depth[child], layer + 1);
                if (--remaining[child] == 0) ready.Add(child);
            }
        }

        float pitch = pNodeWidth + pSiblingGap;
        float layerStep = Math.Max(pNodeWidth, pLayerGap);
        float half = pNodeWidth * 0.5f;
        float minX = float.MaxValue;
        float maxX = float.MinValue;
        Dictionary<long, double> centers = new Dictionary<long, double>();
        for (int layer = 0; layer < layers.Count; layer++)
        {
            List<long> row = layers[layer];
            foreach (long id in row)
            {
                List<long> previous;
                double sum = 0d;
                if (parents.TryGetValue(id, out previous))
                    foreach (long parent in previous) sum += result.positions[parent].x;
                centers[id] = previous != null && previous.Count > 0 ? sum / previous.Count : half;
            }

            // 父母中心优先，同中心用 ID 破平局，消除字典/入档顺序对布局的影响。
            row.Sort((a, b) =>
            {
                int order = centers[a].CompareTo(centers[b]);
                return order != 0 ? order : a.CompareTo(b);
            });

            double previousX = double.NegativeInfinity;
            double displacement = 0d;
            foreach (long id in row)
            {
                double x = Math.Max(centers[id], previousX + pitch);
                result.positions.Add(id, new ClanLineagePosition
                {
                    id = id, x = (float)x, y = half + layer * layerStep, layer = layer
                });
                displacement += x - centers[id];
                previousX = x;
            }

            // 整层平移回父母中心附近，保持最小兄弟间距；最后统一移至左上正坐标。
            float shift = (float)(displacement / row.Count);
            foreach (long id in row)
            {
                ClanLineagePosition position = result.positions[id];
                position.x -= shift;
                result.positions[id] = position;
                minX = Math.Min(minX, position.x);
                maxX = Math.Max(maxX, position.x);
            }
        }

        foreach (List<long> row in layers)
        {
            foreach (long id in row)
            {
                ClanLineagePosition position = result.positions[id];
                position.x += half - minX;
                result.positions[id] = position;
            }
        }

        result.width = maxX - minX + pNodeWidth;
        result.height = (layers.Count - 1) * layerStep + pNodeWidth;
        return result;
    }

    private static void AddLink(Dictionary<long, List<long>> pLinks, long pFrom, long pTo)
    {
        List<long> list;
        if (!pLinks.TryGetValue(pFrom, out list))
        {
            list = new List<long>();
            pLinks.Add(pFrom, list);
        }

        list.Add(pTo);
    }
}
