using System;

namespace Chinese_Name.utils
{
    /// <summary>
    /// 零 Unity / 游戏类型依赖的 RGB 值结构，供纯逻辑颜色数学与 Tools/sim 推演直链。
    /// 通道统一使用 [0, 1] 浮点范围。
    /// </summary>
    internal readonly struct RgbColor
    {
        internal readonly float r;
        internal readonly float g;
        internal readonly float b;
        internal readonly float a;

        internal RgbColor(float pR, float pG, float pB, float pA = 1f)
        {
            r = Clamp01(pR);
            g = Clamp01(pG);
            b = Clamp01(pB);
            a = Clamp01(pA);
        }

        internal static RgbColor FromBytes(byte pR, byte pG, byte pB, byte pA = 255)
        {
            return new RgbColor(pR / 255f, pG / 255f, pB / 255f, pA / 255f);
        }

        private static float Clamp01(float pValue)
        {
            if (float.IsNaN(pValue) || float.IsInfinity(pValue) || pValue <= 0f) return 0f;
            return pValue >= 1f ? 1f : pValue;
        }
    }

    /// <summary>
    /// UI 3.4 净面石雕颜色数学（与 docs/design/ui-v3-mockup.html 同源）。
    ///
    /// 职责：
    /// 1. MuteForSurface：将原版高饱和/极亮/极暗国色压入低饱和暗漆体系，保持色相可辨而不刺眼；
    /// 2. AccentStripe：为条带左端 4px 竖色标保留辨识度同时去除荧光眩光，纯黑白灰不强塞假色相；
    /// 3. ReadableTextOn：按 WCAG 相对亮度与对比度为任意底面兜底高对比文字色。
    /// </summary>
    internal static class UiColorMath
    {
        /// <summary>净面石漆混合底色（对应 ui-v3-mockup.html 的 rgb(34, 36, 30)）。</summary>
        private const float StoneBaseR = 34f / 255f;
        private const float StoneBaseG = 36f / 255f;
        private const float StoneBaseB = 30f / 255f;

        /// <summary>浅色文字（米白 #EFE7D3）。</summary>
        internal static readonly RgbColor LightInk = RgbColor.FromBytes(239, 231, 211);

        /// <summary>深色文字（刻缝深墨 #151712）。</summary>
        internal static readonly RgbColor DarkInk = RgbColor.FromBytes(21, 23, 18);

        internal static void RgbToHsv(RgbColor pColor, out float pH, out float pS, out float pV)
        {
            float r = pColor.r;
            float g = pColor.g;
            float b = pColor.b;
            float max = Math.Max(r, Math.Max(g, b));
            float min = Math.Min(r, Math.Min(g, b));
            float delta = max - min;

            float h = 0f;
            if (delta > 1e-6f)
            {
                if (max == r) h = (g - b) / delta % 6f;
                else if (max == g) h = (b - r) / delta + 2f;
                else h = (r - g) / delta + 4f;
                h *= 60f;
                if (h < 0f) h += 360f;
            }

            pH = h;
            pS = max <= 1e-6f ? 0f : delta / max;
            pV = max;
        }

        internal static RgbColor HsvToRgb(float pH, float pS, float pV, float pA = 1f)
        {
            float h = float.IsNaN(pH) || float.IsInfinity(pH) ? 0f : pH % 360f;
            if (h < 0f) h += 360f;
            float s = Clamp(pS, 0f, 1f);
            float v = Clamp(pV, 0f, 1f);

            float c = v * s;
            float x = c * (1f - Math.Abs(h / 60f % 2f - 1f));
            float m = v - c;

            float r, g, b;
            if (h < 60f) { r = c; g = x; b = 0f; }
            else if (h < 120f) { r = x; g = c; b = 0f; }
            else if (h < 180f) { r = 0f; g = c; b = x; }
            else if (h < 240f) { r = 0f; g = x; b = c; }
            else if (h < 300f) { r = x; g = 0f; b = c; }
            else { r = c; g = 0f; b = x; }

            return new RgbColor(r + m, g + m, b + m, pA);
        }

        /// <summary>
        /// 条带主底色降饱和压暗：饱和度上限 0.30，明度落入 [0.18, 0.29]，
        /// 再按 56% 原色相 + 44% 净面暗石混合。
        /// </summary>
        internal static RgbColor MuteForSurface(RgbColor pRaw)
        {
            float h, s, v;
            RgbToHsv(pRaw, out h, out s, out v);

            float ms = Math.Min(s, 0.30f);
            float mv = Math.Max(0.18f, Math.Min(v * 0.42f, 0.29f));
            RgbColor muted = HsvToRgb(h, ms, mv, 1f);

            return new RgbColor(
                muted.r * 0.56f + StoneBaseR * 0.44f,
                muted.g * 0.56f + StoneBaseG * 0.44f,
                muted.b * 0.56f + StoneBaseB * 0.44f,
                1f);
        }

        /// <summary>
        /// 条带左端 4px 竖色标：保国色辨识、抑荧光刺眼（S∈[0.24, 0.65], V∈[0.40, 0.70]）。
        /// 极低饱和度的纯白/纯灰/纯黑（S &lt; 0.02）保持无彩色，不硬造红偏。
        /// </summary>
        internal static RgbColor AccentStripe(RgbColor pRaw)
        {
            float h, s, v;
            RgbToHsv(pRaw, out h, out s, out v);

            float accentS = s < 0.02f ? s : Clamp(s, 0.24f, 0.65f);
            float accentV = Clamp(v, 0.40f, 0.70f);
            return HsvToRgb(h, accentS, accentV, 1f);
        }

        /// <summary>WCAG 2.1 sRGB 相对亮度。</summary>
        internal static float RelativeLuminance(RgbColor pColor)
        {
            return 0.2126f * Linearize(pColor.r)
                 + 0.7152f * Linearize(pColor.g)
                 + 0.0722f * Linearize(pColor.b);
        }

        /// <summary>WCAG 2.1 对比度（1.0 至 21.0）。</summary>
        internal static float ContrastRatio(RgbColor pFirst, RgbColor pSecond)
        {
            float l1 = RelativeLuminance(pFirst);
            float l2 = RelativeLuminance(pSecond);
            float lighter = Math.Max(l1, l2);
            float darker = Math.Min(l1, l2);
            return (lighter + 0.05f) / (darker + 0.05f);
        }

        /// <summary>按相对亮度对比度为任意底面择优返回米白或深墨文字色。</summary>
        internal static RgbColor ReadableTextOn(RgbColor pSurface)
        {
            float lightRatio = ContrastRatio(pSurface, LightInk);
            float darkRatio = ContrastRatio(pSurface, DarkInk);
            return lightRatio >= darkRatio ? LightInk : DarkInk;
        }

        private static float Linearize(float pChannel)
        {
            float c = Clamp(pChannel, 0f, 1f);
            if (c <= 0.03928f) return c / 12.92f;
            return (float)Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        private static float Clamp(float pValue, float pMin, float pMax)
        {
            if (float.IsNaN(pValue) || float.IsInfinity(pValue)) return pMin;
            if (pValue < pMin) return pMin;
            return pValue > pMax ? pMax : pValue;
        }
    }
}
