namespace Chinese_Name.ui.kit;

/// <summary>
/// 可缩放谱面的纯几何：缩放倍率、滚轮倍率、指针锚定、平移夹取。
///
/// 这些算式原先只有 <c>KinPanInput</c> 一份，既没有断言也没有第二个调用者，于是
/// 「内容不满一屏就锁死 offset」把家谱锁成了完全拖不动的一块死图（Q54）。抽成不引用
/// UnityEngine 的纯函数后，Tools/sim 能直接跑边界，改公式时至少知道破了什么。
///
/// 坐标口径与 UGUI 的左上锚定一致：offset 即 anchoredPosition，内容点 p 画在
/// <c>offset + p * zoom</c>；每个轴先给视口区间的两端（x 为 0..W，y 为 -H..0），
/// 再给内容包围盒的两端（内容空间、未缩放）。
/// </summary>
internal static class PanZoomMath
{
    /// <summary>缩放下限：谱面最多 6 张卡宽、5 排高，缩到 0.6 仍看得见全貌。</summary>
    internal const float MinZoom = 0.6f;

    /// <summary>缩放上限：放到 2.2 倍够看清生卒与身份两行小字。</summary>
    internal const float MaxZoom = 2.2f;

    /// <summary>每格滚轮的倍率（1.15² ≈ 1.32，三格翻倍）。与宗谱、宗族树一致。</summary>
    internal const float ScrollStep = 1.15f;

    /// <summary>不到半个像素的差别不算换挡，避免同一位置反复夹取抖动。</summary>
    internal const float ZoomSlack = 0.0001f;

    internal static float ClampZoom(float pZoom)
    {
        if (pZoom < MinZoom) return MinZoom;
        if (pZoom > MaxZoom) return MaxZoom;
        return pZoom;
    }

    /// <summary>滚一格（pDelta 是 UGUI 的 scrollDelta.y，通常 ±1）之后的目标倍率。</summary>
    internal static float ZoomByWheel(float pZoom, float pDelta)
    {
        return ClampZoom(pZoom * (float)System.Math.Pow(ScrollStep, pDelta));
    }

    /// <summary>
    /// 缩放前后让 pPoint（视口坐标）压着的那一点谱面不动：
    /// 反解出该点在内容空间的坐标，再用新倍率重新摆回去。
    /// </summary>
    internal static float OffsetForPoint(float pPoint, float pOffset, float pOldZoom, float pNewZoom)
    {
        if (pOldZoom <= 0f) return pOffset;
        float anchor = (pPoint - pOffset) / pOldZoom;
        return pPoint - anchor * pNewZoom;
    }

    /// <summary>
    /// 拖动时至少留在视口里的内容宽度（设计像素）。家谱谱面窄，若要求「必须有内容撑满一屏」
    /// 才允许平移，一个 434 宽的谱在 1000 宽的视口里永远动不了——上一版就是这么把中键拖死
    /// 的。现在反过来：任何方向都能拖，只保证这一条边不会被拖出视口外。
    /// </summary>
    internal const float KeepVisible = 56f;

    /// <summary>
    /// 单轴夹取：允许自由平移，但两端各留 <see cref="KeepVisible"/> 的内容在视口里，
    /// 拖到底也还能看见谱面、（按复位视角）找回来。
    /// </summary>
    internal static float ClampAxis(float pPosition, float pViewMin, float pViewMax,
                                    float pContentMin, float pContentMax, float pZoom)
    {
        float viewLength = pViewMax - pViewMin;

        // 视口尺寸还没算出来（首帧、被隐藏）时不要动，免得把谱面推到奇怪的偏移。
        if (viewLength <= 0f) return pPosition;

        float keep = viewLength * 0.5f < KeepVisible ? viewLength * 0.5f : KeepVisible;
        float low = pViewMin + keep - pContentMax * pZoom;
        float high = pViewMax - keep - pContentMin * pZoom;
        if (low > high) return (low + high) * 0.5f;
        if (pPosition < low) return low;
        if (pPosition > high) return high;
        return pPosition;
    }

    /// <summary>
    /// 单轴居中：内容摆到视口正中。开窗与「复位视角」用它，
    /// 不与夹取混在一起——夹取只管别拖丢，居中只管初始位置好看。
    /// </summary>
    internal static float CenterAxis(float pViewMin, float pViewMax,
                                     float pContentMin, float pContentMax, float pZoom)
    {
        return (pViewMin + pViewMax) * 0.5f - (pContentMin + pContentMax) * 0.5f * pZoom;
    }
}
