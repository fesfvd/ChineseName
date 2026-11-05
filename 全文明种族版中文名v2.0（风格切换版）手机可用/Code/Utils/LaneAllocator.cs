using System;
using System.Collections.Generic;

namespace Chinese_Name.utils;

/// <summary>一条横线想占的位置：跨多宽、偏好哪条 y。</summary>
public struct LaneSpan
{
    public float minX;
    public float maxX;
    public float preferredY;
}

/// <summary>
/// 兄弟组横线的轨道分配。同一层的每一组横线各占一条轨道，间距恒 6；
/// 两条横线的 x 区间不重叠时可以共用一条轨道——否则 20 个父组就要 20 条轨道。
/// 纯逻辑，不引用游戏类型。
/// </summary>
public static class LaneAllocator
{
    public const float DefaultGap = 6f;

    /// <summary>
    /// pTop / pBottom 是允许的 y 范围（画布坐标 y 向下，pTop 更靠近父母、pBottom 更靠近孩子）。
    /// 返回值与 pSpans 一一对应。
    /// </summary>
    public static float[] Allocate(List<LaneSpan> pSpans, float pTop, float pBottom, float pGap)
    {
        if (pSpans == null || pSpans.Count == 0) return new float[0];
        if (pGap <= 0f) pGap = DefaultGap;
        if (pBottom < pTop) { float swap = pTop; pTop = pBottom; pBottom = swap; }

        float[] output = new float[pSpans.Count];
        // 先按偏好 y 排，其次按左缘，最后按原序号——三条都定死，输入顺序变了结果也不变。
        List<int> order = new List<int>();
        for (int i = 0; i < pSpans.Count; i++) order.Add(i);
        order.Sort(delegate (int a, int b)
        {
            int cmp = pSpans[a].preferredY.CompareTo(pSpans[b].preferredY);
            if (cmp != 0) return cmp;
            cmp = pSpans[a].minX.CompareTo(pSpans[b].minX);
            return cmp != 0 ? cmp : a.CompareTo(b);
        });

        List<List<LaneSpan>> lanes = new List<List<LaneSpan>>();
        foreach (int index in order)
        {
            LaneSpan span = pSpans[index];
            float low = Math.Min(span.minX, span.maxX);
            float high = Math.Max(span.minX, span.maxX);
            int lane = -1;
            for (int i = 0; i < lanes.Count; i++)
            {
                bool free = true;
                foreach (LaneSpan taken in lanes[i])
                    if (low < Math.Max(taken.minX, taken.maxX) && high > Math.Min(taken.minX, taken.maxX))
                    {
                        free = false;
                        break;
                    }
                if (free) { lane = i; break; }
            }
            if (lane < 0)
            {
                lanes.Add(new List<LaneSpan>());
                lane = lanes.Count - 1;
            }
            lanes[lane].Add(span);
            float y = pTop + lane * pGap;
            output[index] = y > pBottom ? pBottom : y;
        }
        return output;
    }
}
