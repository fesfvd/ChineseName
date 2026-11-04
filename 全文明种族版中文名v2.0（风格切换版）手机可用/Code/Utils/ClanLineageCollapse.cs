using System.Collections.Generic;

namespace Chinese_Name.utils;

/// <summary>
/// 同代人数过载时的「…」折叠。
///
/// 一代人横着铺开是布局的固有代价：100 个同辈 = 100 × 82px ≈ 8200px 宽，
/// 整张图缩到 0.02 倍，谁都看不清。这里在**布局之后**按层裁剪：
/// 每层只保留离焦点最近的 pCap 个人，其余收进左侧/右侧两个「…」标记，
/// 标记上写清还藏了几个人，点一下再放一批出来。
///
/// 只做整数与坐标运算，不碰游戏类型，可直接跑推演。
/// </summary>
public sealed class ClanLineageCollapse
{
    /// <summary>标记 id 从这往下排，真实 Actor id 全是正数，不会撞。</summary>
    public const long MarkerBase = -1000000L;

    /// <summary>每层默认最多显示多少人，超过就折叠。14 个 ≈ 1150px，一屏还能读。</summary>
    public const int DefaultCap = 14;

    public readonly List<long> nodes = new List<long>();
    public readonly List<ClanLineageEdge> edges = new List<ClanLineageEdge>();
    /// <summary>标记 id → 被折叠的人数。</summary>
    public readonly Dictionary<long, int> markerCounts = new Dictionary<long, int>();
    /// <summary>标记 id → 所在层（展开时按层加额度）。</summary>
    public readonly Dictionary<long, int> markerLayers = new Dictionary<long, int>();
    /// <summary>被折叠的总人数，用于标题栏提示。</summary>
    public int hiddenCount;

    public bool IsMarker(long pId)
    {
        return pId <= MarkerBase;
    }

    public int MarkerCount(long pId)
    {
        int count;
        return markerCounts.TryGetValue(pId, out count) ? count : 0;
    }

    public int MarkerLayer(long pId)
    {
        int layer;
        return markerLayers.TryGetValue(pId, out layer) ? layer : 0;
    }

    /// <summary>
    /// 按层裁剪 pScope，返回「要画哪些人、连哪些线」。
    /// pExtra 是每层已点开的批次数：额度 = (1 + extra) × pCap。
    /// </summary>
    public static ClanLineageCollapse Apply(ClanLineageGraph pGraph, ClanLineageScope pScope,
        ClanLineageLayout pLayout, int pCap, Dictionary<int, int> pExtra)
    {
        ClanLineageCollapse result = new ClanLineageCollapse();
        if (pScope == null || pLayout == null)
        {
            if (pGraph != null) result.nodes.AddRange(pGraph.nodes.Keys);
            if (pGraph != null) result.edges.AddRange(pGraph.edges);
            return result;
        }

        if (pCap < 1) pCap = 1;

        // 层 → 该层成员（按 x 升序，保证折叠的是两端而不是随机的人）。
        Dictionary<int, List<ClanLineagePosition>> layers = new Dictionary<int, List<ClanLineagePosition>>();
        foreach (long id in pScope.nodes)
        {
            ClanLineagePosition position;
            if (!pLayout.positions.TryGetValue(id, out position)) continue;
            List<ClanLineagePosition> layer;
            if (!layers.TryGetValue(position.layer, out layer))
            {
                layer = new List<ClanLineagePosition>();
                layers.Add(position.layer, layer);
            }
            layer.Add(position);
        }

        // 旧 id → 新 id（被折叠的人映射到自己那一侧的标记）。
        Dictionary<long, long> remap = new Dictionary<long, long>();
        foreach (KeyValuePair<int, List<ClanLineagePosition>> pair in layers)
        {
            int layer = pair.Key;
            List<ClanLineagePosition> members = pair.Value;
            members.Sort(delegate(ClanLineagePosition a, ClanLineagePosition b) { return a.x.CompareTo(b.x); });

            int extra;
            int quota = pCap * (1 + (pExtra != null && pExtra.TryGetValue(layer, out extra) ? extra : 0));
            if (members.Count <= quota)
            {
                foreach (ClanLineagePosition position in members)
                {
                    result.nodes.Add(position.id);
                    remap[position.id] = position.id;
                }
                continue;
            }

            // 以焦点所在位置为中心，优先保留靠近中心的：辈分越近越该看得见。
            float centerX = members[members.Count / 2].x;
            ClanLineagePosition focusPosition;
            if (pLayout.positions.TryGetValue(pScope.focusId, out focusPosition) &&
                pLayout.positions[pScope.focusId].layer == layer) centerX = focusPosition.x;

            List<ClanLineagePosition> ordered = new List<ClanLineagePosition>(members);
            float useX = centerX;
            ordered.Sort(delegate(ClanLineagePosition a, ClanLineagePosition b)
            {
                int byDistance = Mathf_Abs(a.x - useX).CompareTo(Mathf_Abs(b.x - useX));
                return byDistance != 0 ? byDistance : a.id.CompareTo(b.id);
            });

            HashSet<long> keep = new HashSet<long>();
            for (int i = 0; i < quota && i < ordered.Count; i++) keep.Add(ordered[i].id);

            List<ClanLineagePosition> left = new List<ClanLineagePosition>();
            List<ClanLineagePosition> right = new List<ClanLineagePosition>();
            float minKept = float.MaxValue;
            float maxKept = float.MinValue;
            foreach (ClanLineagePosition position in members)
            {
                if (!keep.Contains(position.id)) continue;
                if (position.x < minKept) minKept = position.x;
                if (position.x > maxKept) maxKept = position.x;
            }
            foreach (ClanLineagePosition position in members)
            {
                if (keep.Contains(position.id)) continue;
                if (position.x < minKept) left.Add(position);
                else right.Add(position);
            }

            foreach (ClanLineagePosition position in members)
                if (keep.Contains(position.id)) { result.nodes.Add(position.id); remap[position.id] = position.id; }

            AddMarker(result, remap, layer, 0, left);
            AddMarker(result, remap, layer, 1, right);
        }

        HashSet<long> seen = new HashSet<long>();
        foreach (ClanLineageEdge edge in pScope.edges)
        {
            long parent;
            long child;
            if (!remap.TryGetValue(edge.parentId, out parent)) continue;
            if (!remap.TryGetValue(edge.childId, out child)) continue;
            if (parent == child) continue;
            // 一对 (父,子) 只画一条线：同一条边可能经多个被折叠的兄弟汇到同一个标记。
            if (!seen.Add(parent * 31L + child)) continue;
            result.edges.Add(new ClanLineageEdge { parentId = parent, childId = child, kind = edge.kind });
        }

        return result;
    }

    private static void AddMarker(ClanLineageCollapse pResult, Dictionary<long, long> pRemap,
                                  int pLayer, int pSide, List<ClanLineagePosition> pHidden)
    {
        if (pHidden.Count == 0) return;
        long id = MarkerBase - (pLayer * 2L + pSide);
        pResult.nodes.Add(id);
        pResult.markerCounts[id] = pHidden.Count;
        pResult.markerLayers[id] = pLayer;
        pResult.hiddenCount += pHidden.Count;
        foreach (ClanLineagePosition position in pHidden) pRemap[position.id] = id;
    }

    private static float Mathf_Abs(float pValue)
    {
        return pValue < 0f ? -pValue : pValue;
    }
}
