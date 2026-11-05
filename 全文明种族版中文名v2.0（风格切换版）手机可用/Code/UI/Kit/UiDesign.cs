using UnityEngine;

namespace Chinese_Name.ui.kit;

/// <summary>
/// 设计基准：所有浮层内饰先按 1180×880 的「设计像素」摆好，再整体乘一个缩放系数。
///
/// 为什么要有这一层：样稿是拿 1180×880 的整幅画布画的，坐标都是那张图里的绝对数字；
/// 而游戏窗口随屏幕变（16:9 的桌面、4:3 的平板、竖屏手机都不一样）。以前每个控件都写
/// 死「几号字、几像素」，换一块屏幕就得重排一遍——真正该固定的只有比例。
///
/// 现在的规则（用户 2026-11-05 定的）：
/// 1. 1180×880 是唯一的版式母本，PC 优先，暂不为手机另做一套；
/// 2. 其它尺寸等比缩放，缩放系数取 <see cref="Scale"/>，不单独拉宽或拉高；
/// 3. 字体用游戏自带字体，不引系统字体，字号也随系数缩。
///
/// 用法：<c>float s = UiDesign.Scale(frameWidth, frameHeight);</c>，
/// 之后每个数字写 <c>UiDesign.Px(s, 128f)</c> 就是设计稿里的 128。
/// </summary>
internal static class UiDesign
{
    /// <summary>设计稿宽度（像素）。</summary>
    internal const float Width = 1180f;

    /// <summary>设计稿高度（像素）。</summary>
    internal const float Height = 880f;

    /// <summary>设计稿的宽高比，约 1.341。</summary>
    internal const float Aspect = Width / Height;

    /// <summary>
    /// 缩放系数：等比，取「最紧的那一边」，这样内容永远装得下，不会被裁掉。
    /// 允许放大到 2 倍：1080p 上整屏窗是 1421×1060，系数 1.2，内饰正好把框填满；
    /// 上限 2 只是防止超宽屏把 9 号字放大成巨字。
    /// </summary>
    internal static float Scale(float pFrameWidth, float pFrameHeight)
    {
        if (pFrameWidth <= 1f || pFrameHeight <= 1f) return 1f;
        float scale = Mathf.Min(pFrameWidth / Width, pFrameHeight / Height);
        return Mathf.Clamp(scale, 0.35f, 2f);
    }

    /// <summary>
    /// 只按高度算的等比系数：整屏窗铺满 16:9 时，横着多出来的宽度给列，字号与行高只随高度变。
    /// </summary>
    internal static float ScaleByHeight(float pFrameHeight)
    {
        if (pFrameHeight <= 1f) return 1f;
        return Mathf.Clamp(pFrameHeight / Height, 0.35f, 2f);
    }

    /// <summary>设计像素 → 当前窗口像素。</summary>
    internal static float Px(float pScale, float pDesignPixels)
    {
        return pDesignPixels * pScale;
    }

    /// <summary>设计像素 → 字号（至少 8 号，再小游戏字体就糊成一团）。</summary>
    internal static int FontSize(float pScale, float pDesignPixels)
    {
        return Mathf.Max(8, Mathf.RoundToInt(pDesignPixels * pScale));
    }

    /// <summary>
    /// 把可用区域收成设计稿的比例（居中留边）。
    /// 整屏浮层用它：宁可左右多两条黑边，也不要把 1180 宽的版式硬拉到 1920。
    /// </summary>
    internal static Vector2 Fit(float pAvailableWidth, float pAvailableHeight)
    {
        if (pAvailableWidth <= 1f || pAvailableHeight <= 1f)
            return new Vector2(Width, Height);

        float width = pAvailableWidth;
        float height = width / Aspect;
        if (height > pAvailableHeight)
        {
            height = pAvailableHeight;
            width = height * Aspect;
        }
        return new Vector2(Mathf.Round(width), Mathf.Round(height));
    }
}
