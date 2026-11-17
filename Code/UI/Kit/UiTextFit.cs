using System;
using System.Collections.Generic;
using System.Text;

namespace Chinese_Name.ui.kit
{
    /// <summary>
    /// 单行文本的宽度估算与降级。
    ///
    /// 为什么要自己量：UGUI 的 <c>Text.preferredWidth</c> 依赖 font 已经赋值，而面板刚建好时
    /// font 常是 null，量出来是 0，于是「宽了就截断」永远不触发。这里按「CJK 一字宽、
    /// ASCII 0.55 字宽」估算，与游戏字号同单位（像素），不依赖任何字体对象。
    ///
    /// <see cref="Fit"/> 的降级顺序：原文 → 调用方给的备选 → 截断加省略号。
    /// 备选必须由调用方自证「信息可丢」：帝系这类有契约信息的列不得传去掉年号的短串，
    /// 应改用 <see cref="FitPrefix"/> 保住前缀、只截姓名。
    /// 两条路径都绝不允许横向 Overflow 溢出，实机曾出现帝系的名字压到「在位」列上、
    /// 拼成「8伊」这种两列叠字。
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

        /// <summary>
        /// 保前缀的单行拟合：前缀（庙号 + 谥号 + 年号括注）是契约信息，必须原样可见；
        /// 一行放不下时只截姓名部分，绝不退回「去掉年号」的短串。
        /// 前缀自己都超宽时按单行截断兜底（留头加省略号），不横向溢出；完整信息仍在 tooltip。
        /// 前缀为空时等价于 <see cref="Fit"/>，姓名会正常截断。
        /// </summary>
        internal static string FitPrefix(string pPrefix, string pSeparator, string pTail,
            float pWidth, float pFontSize)
        {
            string prefix = pPrefix ?? string.Empty;
            string tail = pTail ?? string.Empty;
            string separator = pSeparator ?? string.Empty;

            if (prefix.Length == 0) return Fit(tail, tail, pWidth, pFontSize);
            if (tail.Length == 0) return Fit(prefix, prefix, pWidth, pFontSize);
            if (pWidth <= 0f || pFontSize <= 0f) return prefix + separator + tail;

            string full = prefix + separator + tail;
            if (Estimate(full, pFontSize) <= pWidth) return full;

            float prefix_width = Estimate(prefix, pFontSize);
            if (prefix_width > pWidth) return Truncate(prefix, pWidth, pFontSize);

            float body_width = prefix_width;
            if (separator.Length > 0)
            {
                float separator_width = Estimate(separator, pFontSize);
                if (body_width + separator_width > pWidth) return prefix;
                body_width += separator_width;
            }

            string body = prefix + separator;
            string cut = Truncate(tail, pWidth - body_width, pFontSize);
            // 截断保留的最小字数可能仍超出剩余宽度：宁可不显示姓名，也不越过列宽。
            if (Estimate(cut, pFontSize) > pWidth - body_width) return prefix;
            return body + cut;
        }

        /// <summary>
        /// 多行折行：按估算宽度贪心断行，最多 pMaxLines 行；剩下的字把最后一行改成「留头 + 省略号」。
        /// 两行都保证 ≤ pWidth，所以既不会横向溢出，也不会出现「第三行被 UGUI 竖排截断吃掉却不给省略号」。
        /// 返回带 '\n' 的文本；整个放得下时原样返回（不带换行）。
        /// </summary>
        internal static string Wrap(string pText, float pWidth, float pFontSize, int pMaxLines)
        {
            if (string.IsNullOrEmpty(pText)) return string.Empty;
            if (pWidth <= 0f || pFontSize <= 0f || pMaxLines <= 1)
                return Truncate(pText, pWidth, pFontSize);
            if (Estimate(pText, pFontSize) <= pWidth) return pText;

            List<int> starts = new List<int>();
            starts.Add(0);
            float lineWidth = 0f;
            for (int i = 0; i < pText.Length; i++)
            {
                int length = char.IsSurrogatePair(pText, i) ? 2 : 1;
                float width = Estimate(pText.Substring(i, length), pFontSize);
                if (lineWidth + width > pWidth && i > starts[starts.Count - 1])
                {
                    starts.Add(i);
                    lineWidth = 0f;
                    if (starts.Count > pMaxLines)
                    {
                        // 第 pMaxLines 行已经装不下后面：保住前面几行，最后一行按剩余整串截断。
                        StringBuilder over = new StringBuilder(pText.Length + starts.Count);
                        for (int k = 0; k < pMaxLines - 1; k++)
                        {
                            over.Append(pText, starts[k], starts[k + 1] - starts[k]);
                            over.Append('\n');
                        }

                        over.Append(Truncate(pText.Substring(starts[pMaxLines - 1]), pWidth, pFontSize));
                        return over.ToString();
                    }
                }

                lineWidth += width;
                i += length - 1;
            }

            // 末行只剩一个字时（「…莉亚」被拆成「…莉」+「亚」），从上一行借一个字过去，别让孤字成行。
            if (starts.Count >= 2)
            {
                int last = starts.Count - 1;
                int tailLength = pText.Length - starts[last];
                int headLength = starts[last] - starts[last - 1];
                if (tailLength == 1 && headLength >= 3)
                {
                    int move = char.IsLowSurrogate(pText[starts[last] - 1]) ? 2 : 1;
                    if (headLength - move >= 2) starts[last] -= move;
                }
            }

            StringBuilder builder = new StringBuilder(pText.Length + starts.Count);
            for (int k = 0; k < starts.Count; k++)
            {
                if (k > 0) builder.Append('\n');
                int from = starts[k];
                int to = k + 1 < starts.Count ? starts[k + 1] : pText.Length;
                builder.Append(pText, from, to - from);
            }

            return builder.ToString();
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
