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

    /// <summary>每条边界的横线计划（仅 pAdaptiveGaps 时产出）；画布按它落轨道，不自己再算一遍。</summary>
    public ClanLineageTrackPlan tracks;

    /// <summary>每层节点中心 y；层间距随该层轨道数变化，所以逐层记录。</summary>
    public float[] layerY = new float[0];

    /// <summary>每层到下一层的步长；最后一层为「本层高度」。</summary>
    public float[] layerStep = new float[0];

    public static ClanLineageLayout Build(ClanLineageGraph pGraph, float pNodeWidth = 64f,
                                          float pLayerGap = 86f, float pSiblingGap = 14f,
                                          float pNodeHeight = 0f, bool pAdaptiveGaps = false,
                                          IReadOnlyDictionary<long, int> pLayerHints = null)
    {
        if (pGraph == null) return new ClanLineageLayout();
        return Build(pGraph.nodes.Keys, pGraph.edges, pNodeWidth, pLayerGap, pSiblingGap,
                     pNodeHeight, pAdaptiveGaps, pLayerHints);
    }

    /// <summary>
    /// 只对给定的节点集合与边集合布局；焦点视野抽取子图后走这一入口。
    /// pNodeHeight 默认跟随宽度（旧口径）；pAdaptiveGaps 打开后先量每层要几条轨道，再按轨道数撑开代沟。
    /// </summary>
    public static ClanLineageLayout Build(ICollection<long> pNodes, IList<ClanLineageEdge> pEdges,
                                          float pNodeWidth = 64f, float pLayerGap = 86f,
                                          float pSiblingGap = 14f, float pNodeHeight = 0f,
                                          bool pAdaptiveGaps = false,
                                          IReadOnlyDictionary<long, int> pLayerHints = null)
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

        // 入继占位没有父母边，最长路只能把他们都丢在第 0 层；按昭穆世次抬回本世（6.6/8.5.14）。
        ApplyLayerHints(pLayerHints, layers, pEdges);

        float pitch = pNodeWidth + pSiblingGap;
        float nodeHeight = pNodeHeight > 0f ? pNodeHeight : pNodeWidth;
        // 旧口径直接用「节点宽」当层高，代沟从 max(节点高, 层距) 里扣掉节点高度。
        float gapBase = Math.Max(0f, Math.Max(nodeHeight, pLayerGap) - nodeHeight);
        float half = pNodeWidth * 0.5f;
        float halfHeight = nodeHeight * 0.5f;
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
                // y 要等轨道计划出来才知道：先只定 x 与层。
                result.positions.Add(id, new ClanLineagePosition
                {
                    id = id, x = (float)x, y = 0f, layer = layer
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
        result.layerY = new float[layers.Count];
        result.layerStep = new float[layers.Count];
        result.tracks = pAdaptiveGaps ? ClanLineageTracks.Plan(pEdges, result.positions) : null;

        // 两段式的第二段：先按每层轨道数定层高，再把 y 逐层累下去。
        float y = halfHeight;
        for (int layer = 0; layer < layers.Count; layer++)
        {
            float gap = gapBase;
            if (result.tracks != null)
            {
                int lanes = layer < result.tracks.laneCount.Length ? result.tracks.laneCount[layer] : 0;
                float needed = ClanLineageTrackPlan.GapFor(lanes);
                if (needed > gap) gap = needed;
            }

            result.layerY[layer] = y;
            result.layerStep[layer] = nodeHeight + gap;
            y += result.layerStep[layer];
        }

        for (int layer = 0; layer < layers.Count; layer++)
        {
            foreach (long id in layers[layer])
            {
                ClanLineagePosition position = result.positions[id];
                position.y = result.layerY[layer];
                result.positions[id] = position;
            }
        }

        result.height = layers.Count == 0 ? 0f : result.layerY[layers.Count - 1] + halfHeight;
        if (result.tracks != null) ClanLineageTracks.Assign(result.tracks, result.positions, nodeHeight);
        return result;
    }

    /// <summary>
    /// 按世次提示把指定的人搬回本世。只有「谱上没有父母边、却确知是第几世」的人才需要它
    /// （入继者：宪法 6.6 只改族籍，不改 father_id，所以他在谱里是个孤点）。
    /// 搬完再按边把子节点推回父节点下一层，保证父上子下不变；留下的空层就是缺的那几世。
    /// </summary>
    private static void ApplyLayerHints(IReadOnlyDictionary<long, int> pLayerHints,
                                        List<List<long>> pLayers, IList<ClanLineageEdge> pEdges)
    {
        if (pLayerHints == null || pLayerHints.Count == 0 || pLayers == null || pLayers.Count == 0) return;

        Dictionary<long, int> depth = new Dictionary<long, int>();
        for (int layer = 0; layer < pLayers.Count; layer++)
            foreach (long id in pLayers[layer]) depth[id] = layer;

        List<long> moved = new List<long>();
        foreach (KeyValuePair<long, int> pair in pLayerHints)
        {
            int from;
            if (!depth.TryGetValue(pair.Key, out from)) continue;
            int to = pair.Value < 0 ? 0 : pair.Value;
            if (from == to) continue;

            pLayers[from].Remove(pair.Key);
            while (pLayers.Count <= to) pLayers.Add(new List<long>());
            pLayers[to].Add(pair.Key);
            depth[pair.Key] = to;
            moved.Add(pair.Key);
        }
        if (moved.Count == 0) return;

        if (pEdges != null)
        {
            // 搬深了可能压到自己的后代：扫到不动为止（轮数以层数为上限，绝不死循环）。
            for (int pass = 0; pass <= pLayers.Count; pass++)
            {
                bool shifted = false;
                foreach (ClanLineageEdge edge in pEdges)
                {
                    int parentLayer;
                    int childLayer;
                    if (!depth.TryGetValue(edge.parentId, out parentLayer)) continue;
                    if (!depth.TryGetValue(edge.childId, out childLayer)) continue;
                    if (childLayer > parentLayer) continue;

                    int to = parentLayer + 1;
                    pLayers[childLayer].Remove(edge.childId);
                    while (pLayers.Count <= to) pLayers.Add(new List<long>());
                    pLayers[to].Add(edge.childId);
                    depth[edge.childId] = to;
                    shifted = true;
                }
                if (!shifted) break;
            }
        }

        // 末尾的空层会让画布多出一整排空白，去掉；中间的空层是确实缺的那几世，保留。
        while (pLayers.Count > 0 && pLayers[pLayers.Count - 1].Count == 0)
            pLayers.RemoveAt(pLayers.Count - 1);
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
