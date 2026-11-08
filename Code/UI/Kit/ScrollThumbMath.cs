namespace Chinese_Name.ui.kit;

/// <summary>
/// 竖向滚动指示条的纯几何。
///
/// 这些数字以前散在 <c>ClanScrollList.SyncBar</c> 与 <c>ClanScrollThumb.OnDrag</c> 里：
/// 两处各写一遍 `view * view / total`，改一处忘一处就会出现「手柄高度和可拖范围不一致、
/// 一拖跳半屏」。抽成不引用 UnityEngine 的纯函数，既能被 Tools/sim 直接链接推演，
/// 也让「拖到顶/拖到底」这种边界有写死的断言。
///
/// 坐标口径：所有「距轨顶」的量都按轨顶为 0、向下为正；归一化位置沿用 ScrollRect 的
/// verticalNormalizedPosition——1 = 顶，0 = 底。
/// </summary>
internal static class ScrollThumbMath
{
    /// <summary>手柄最小高度：再薄就抓不住了。</summary>
    internal const float MinHandle = 12f;

    /// <summary>不到半个像素的余量不算「需要滚动」，否则列表刚好多一行也会冒出指示条。</summary>
    internal const float Slack = 0.5f;

    internal static float Clamp01(float pValue)
    {
        if (pValue < 0f) return 0f;
        if (pValue > 1f) return 1f;
        return pValue;
    }

    private static float Clamp(float pValue, float pMin, float pMax)
    {
        if (pValue < pMin) return pMin;
        if (pValue > pMax) return pMax;
        return pValue;
    }

    /// <summary>内容比视口高才需要指示条。</summary>
    internal static bool NeedsBar(float pViewHeight, float pContentHeight)
    {
        return pViewHeight > 1f && pContentHeight > pViewHeight + Slack;
    }

    /// <summary>手柄高度：视口占内容的比例，夹到最小高度；不需要滚动时返回 0。</summary>
    internal static float HandleHeight(float pViewHeight, float pContentHeight)
    {
        if (!NeedsBar(pViewHeight, pContentHeight)) return 0f;

        float handle = pViewHeight * pViewHeight / pContentHeight;
        return handle < MinHandle ? MinHandle : handle;
    }

    /// <summary>手柄中心能走的距离：轨高减手柄高。</summary>
    internal static float TrackRange(float pViewHeight, float pHandleHeight)
    {
        float range = pViewHeight - pHandleHeight;
        return range < 0f ? 0f : range;
    }

    /// <summary>手柄中心距轨顶的距离（0 = 顶）。pNormalized 1 在顶、0 在底。</summary>
    internal static float ThumbCentreFromTop(float pViewHeight, float pHandleHeight, float pNormalized)
    {
        float range = TrackRange(pViewHeight, pHandleHeight);
        return (1f - Clamp01(pNormalized)) * range + pHandleHeight * 0.5f;
    }

    /// <summary>
    /// 指针距轨顶的距离 → 归一化位置。手柄中心跟着指针，夹在手柄半高的边界内，
    /// 所以点到轨道最上/最下不会把手柄推出轨外。
    /// </summary>
    internal static float NormalizedFromPointer(float pPointerFromTop, float pViewHeight, float pHandleHeight)
    {
        // 没有手柄（内容不满一屏）时不存在可点的轨道：一律按顶端处理，不制造滚动。
        if (pHandleHeight <= 0f) return 1f;

        float range = TrackRange(pViewHeight, pHandleHeight);
        if (range <= 0f) return 1f;

        float half = pHandleHeight * 0.5f;
        float centre = Clamp(pPointerFromTop, half, pViewHeight - half);
        return Clamp01(1f - (centre - half) / range);
    }

    /// <summary>
    /// 相对拖拽：pDeltaFromTop 是指针向下移动的距离。向下拖（正数）滚动条上移，即 normalized 减小。
    /// 保留这个入口是为了不依赖指针绝对坐标的场景（触屏多指、轨道被裁一半）。
    /// </summary>
    internal static float NormalizedFromDragDelta(float pNormalized, float pDeltaFromTop,
                                                  float pViewHeight, float pHandleHeight)
    {
        float range = TrackRange(pViewHeight, pHandleHeight);
        if (range <= 0f) return Clamp01(pNormalized);
        return Clamp01(pNormalized - pDeltaFromTop / range);
    }

    /// <summary>手柄顶距轨顶的距离（画图用）。</summary>
    internal static float ThumbTopFromTop(float pViewHeight, float pHandleHeight, float pNormalized)
    {
        return ThumbCentreFromTop(pViewHeight, pHandleHeight, pNormalized) - pHandleHeight * 0.5f;
    }
}
