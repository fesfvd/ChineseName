using System;
using System.Collections.Generic;

namespace Chinese_Name.utils;

/// <summary>一条兄弟组的横线：谁家的、跨多宽、落在哪条轨道。</summary>
public sealed class ClanLineageTrack
{
    public long parentId;
    public int layer;
    public float minX;
    public float maxX;
    public float y;
    public int lane;
    public List<long> children = new List<long>();
}

/// <summary>
/// 兄弟组横线的「先量宽、后落槽」两段式计划。
///
/// 为什么分两段：轨道数只由 x 区间是否相交决定（与 y 无关），所以布局可以在定 y 之前
/// 先问出「这一层要几条轨道」，再按轨道数把代沟撑开；y 定下来之后才把轨道落到具体位置。
/// 这样「代沟够不够」这个问题在布局期就有答案，不必等画到界面上才发现线被挤成一条。
///
/// 纯逻辑：不引用游戏类型，可被 Tools/sim 直链。
/// </summary>
public sealed class ClanLineageTrackPlan
{
    /// <summary>轨道间距（与 <see cref="LaneAllocator.DefaultGap"/> 同一事实源）。</summary>
    public const float LaneGap = LaneAllocator.DefaultGap;

    /// <summary>横线离父卡下沿的余量。</summary>
    public const float TopPad = 6f;

    /// <summary>横线离子卡上沿的余量。</summary>
    public const float BottomPad = 4f;

    /// <summary>再把代沟撑高一点，避免线贴着卡片边缘。</summary>
    public const float Slack = 6f;

    public readonly List<ClanLineageTrack> tracks = new List<ClanLineageTrack>();

    /// <summary>每条边界（按父所在层索引）实际需要的轨道数。</summary>
    public int[] laneCount = new int[0];

    public int maxLanes;

    private readonly Dictionary<long, ClanLineageTrack> _index = new Dictionary<long, ClanLineageTrack>();

    /// <summary>若这一层要 N 条轨道，代沟至少要多高；N ≤ 1 时不需要额外高度。</summary>
    public static float GapFor(int pLanes)
    {
        if (pLanes <= 1) return 0f;
        return (pLanes - 1) * LaneGap + TopPad + BottomPad + Slack;
    }

    public bool TryGet(long pParentId, out ClanLineageTrack pTrack)
    {
        return _index.TryGetValue(pParentId, out pTrack);
    }

    internal void Add(ClanLineageTrack pTrack)
    {
        tracks.Add(pTrack);
        _index[pTrack.parentId] = pTrack;
    }
}

/// <summary>把「按父归组」这件事收在一处：画线与算代沟都用同一份父子判定。</summary>
public static class ClanLineageTracks
{
    /// <summary>血统线的父级优先级：父 0、母 1、其它 2。一个孩子只认一条。</summary>
    public static int ParentKindRank(LineageParentKind pKind)
    {
        return pKind == LineageParentKind.Father ? 0 : pKind == LineageParentKind.Mother ? 1 : 2;
    }

    /// <summary>每个孩子只保留一条血统边：取优先级最高（同优先级取先出现的）那个父级。</summary>
    public static Dictionary<long, long> ParentOf(IList<ClanLineageEdge> pEdges,
        IDictionary<long, ClanLineagePosition> pPositions)
    {
        Dictionary<long, long> parentOf = new Dictionary<long, long>();
        if (pEdges == null || pPositions == null) return parentOf;
        Dictionary<long, int> bestRank = new Dictionary<long, int>();
        foreach (ClanLineageEdge edge in pEdges)
        {
            if (!pPositions.ContainsKey(edge.parentId) || !pPositions.ContainsKey(edge.childId)) continue;
            int rank = ParentKindRank(edge.kind);
            int existing;
            if (!bestRank.TryGetValue(edge.childId, out existing) || rank < existing)
            {
                bestRank[edge.childId] = rank;
                parentOf[edge.childId] = edge.parentId;
            }
        }

        return parentOf;
    }

    /// <summary>
    /// 只依赖 x 的第一段：按父归组、按层着色，得出每层需要几条轨道。
    /// 单子父组不需要横线，直接折线连过去，不占轨道。
    /// </summary>
    public static ClanLineageTrackPlan Plan(IList<ClanLineageEdge> pEdges,
        IDictionary<long, ClanLineagePosition> pPositions)
    {
        ClanLineageTrackPlan plan = new ClanLineageTrackPlan();
        if (pEdges == null || pPositions == null || pPositions.Count == 0) return plan;

        Dictionary<long, long> parentOf = ParentOf(pEdges, pPositions);
        Dictionary<long, List<long>> groups = new Dictionary<long, List<long>>();
        foreach (KeyValuePair<long, long> pair in parentOf)
        {
            List<long> list;
            if (!groups.TryGetValue(pair.Value, out list))
            {
                list = new List<long>();
                groups.Add(pair.Value, list);
            }

            list.Add(pair.Key);
        }

        int layerCount = 0;
        foreach (ClanLineagePosition position in pPositions.Values)
            if (position.layer + 1 > layerCount) layerCount = position.layer + 1;
        plan.laneCount = new int[layerCount];

        List<ClanLineageTrack>[] rows = new List<ClanLineageTrack>[layerCount];
        for (int i = 0; i < layerCount; i++) rows[i] = new List<ClanLineageTrack>();

        List<long> parents = new List<long>(groups.Keys);
        parents.Sort(delegate (long a, long b)
        {
            ClanLineagePosition left = pPositions[a];
            ClanLineagePosition right = pPositions[b];
            int order = left.x.CompareTo(right.x);
            return order != 0 ? order : a.CompareTo(b);
        });

        foreach (long parentId in parents)
        {
            List<long> children = groups[parentId];
            if (children.Count < 2) continue;
            ClanLineagePosition parent = pPositions[parentId];
            ClanLineageTrack track = new ClanLineageTrack
            {
                parentId = parentId, layer = parent.layer,
                minX = parent.x, maxX = parent.x
            };
            foreach (long id in children)
            {
                ClanLineagePosition child = pPositions[id];
                if (child.x < track.minX) track.minX = child.x;
                if (child.x > track.maxX) track.maxX = child.x;
                track.children.Add(id);
            }

            rows[parent.layer].Add(track);
        }

        for (int layer = 0; layer < layerCount; layer++)
        {
            List<ClanLineageTrack> row = rows[layer];
            // 左缘排序先定死，结果不随字典顺序变；x 区间不重叠的组共用一条轨道。
            row.Sort(delegate (ClanLineageTrack a, ClanLineageTrack b)
            {
                int order = a.minX.CompareTo(b.minX);
                return order != 0 ? order : a.parentId.CompareTo(b.parentId);
            });

            // 「x 区间不重叠即可共用轨道」只存在于 LaneAllocator 一处：这里只负责把顺序排定。
            List<LaneSpan> spans = new List<LaneSpan>(row.Count);
            foreach (ClanLineageTrack track in row)
                spans.Add(new LaneSpan { minX = track.minX, maxX = track.maxX });
            int laneCount;
            int[] lanes = LaneAllocator.AssignLanes(spans, out laneCount);
            for (int i = 0; i < row.Count; i++) row[i].lane = lanes[i];

            plan.laneCount[layer] = laneCount;
            if (laneCount > plan.maxLanes) plan.maxLanes = laneCount;
            foreach (ClanLineageTrack track in row) plan.Add(track);
        }

        return plan;
    }

    /// <summary>y 定下来之后把轨道落到具体位置；越界时夹回「父下沿—子上沿」之间（代沟由布局保证够高）。</summary>
    public static void Assign(ClanLineageTrackPlan pPlan,
        IDictionary<long, ClanLineagePosition> pPositions, float pNodeHeight)
    {
        if (pPlan == null || pPositions == null) return;
        foreach (ClanLineageTrack track in pPlan.tracks)
        {
            ClanLineagePosition parent;
            if (!pPositions.TryGetValue(track.parentId, out parent)) continue;
            float top = parent.y + pNodeHeight * 0.5f + ClanLineageTrackPlan.TopPad;
            float bottom = float.MaxValue;
            foreach (long id in track.children)
            {
                ClanLineagePosition child;
                if (!pPositions.TryGetValue(id, out child)) continue;
                float edge = child.y - pNodeHeight * 0.5f - ClanLineageTrackPlan.BottomPad;
                if (edge < bottom) bottom = edge;
            }

            if (bottom < top) bottom = top;
            float y = top + track.lane * ClanLineageTrackPlan.LaneGap;
            track.y = y > bottom ? bottom : y;
        }
    }
}
