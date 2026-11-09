using System;

namespace Chinese_Name.ui.kit
{
    /// <summary>
    /// 单行文本的宽度估算与降级。
    ///
    /// 为什么要自己量：UGUI 的 <c>Text.preferredWidth</c> 依赖 font 已经赋值，而面板刚建好时
    /// font 常是 null，量出来是 0，于是「宽了就截断」永远不触发。这里按「CJK 一字宽、
    /// ASCII 0.55 字宽」估算，与游戏字号同单位（像素），不依赖任何字体对象。
    ///
    /// 降级顺序：原文 → 备选（去掉年号括注）→ 截断加省略号。绝不允许横向 Overflow 溢出，
    /// 实机曾出现帝系的名字压到「在位」列上、拼成「8伊」这种两列叠字。
    /// </summary>
    internal static class UiTextFit
    {
        /// <summary>半角字符按字号的多少倍计入宽度。</summary>
        internal const float AsciiWidth = 0.55f;

        internal const string EllipsisMark = "…";

        internal static float Estimate(string pText, float pFontSize)
        {
            if (string.IsNullOrEmpty(pText) || pFontSize <= 0f) return 0f;

            float units = 0f;
            for (int i = 0; i < pText.Length; i++)
            {
                units += pText[i] < 0x80 ? AsciiWidth : 1f;
                if (char.IsSurrogatePair(pText, i)) i++;
            }

            return units * pFontSize;
        }

        /// <summary>能放下就原样返回；放不下先退回简写，再放不下才截断。</summary>
        internal static string Fit(string pFull, string pShort, float pWidth, float pFontSize)
        {
            if (string.IsNullOrEmpty(pFull)) return string.Empty;
            if (pWidth <= 0f || pFontSize <= 0f) return pFull;
            if (Estimate(pFull, pFontSize) <= pWidth) return pFull;

            string shorter = string.IsNullOrEmpty(pShort) ? pFull : pShort;
            if (Estimate(shorter, pFontSize) <= pWidth) return shorter;

            return Truncate(shorter, pWidth, pFontSize);
        }

        /// <summary>按估算宽度留头截断，末尾补省略号；至少保留一个字。</summary>
        internal static string Truncate(string pText, float pWidth, float pFontSize)
        {
            if (string.IsNullOrEmpty(pText)) return string.Empty;
            if (pWidth <= 0f || pFontSize <= 0f) return pText;

            int minimumKeep = char.IsSurrogatePair(pText, 0) ? 2 : 1;
            int keep = pText.Length;
            while (keep > minimumKeep && Estimate(pText.Substring(0, keep) + EllipsisMark, pFontSize) > pWidth)
            {
                keep--;
                if (keep > 0 && char.IsSurrogatePair(pText, keep - 1)) keep--;
            }

            if (keep >= pText.Length && Estimate(pText, pFontSize) <= pWidth) return pText;
            return pText.Substring(0, keep) + EllipsisMark;
        }
    }
}
