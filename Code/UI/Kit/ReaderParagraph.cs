using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit;

/// <summary>
/// 阅读窗的段落排布与中文行首禁则：本纪窗、国史窗共用这一份。
///
/// 旧版 UGUI 不执行中文行首禁则，闭标点会单独落到行首；这里在它真实断行前把前一个字
/// 连同闭标点一起移到下一行。只增加展示换行，账本与导出原文不动；
/// 富文本标签与 UTF-16 代理对（生僻字、emoji）在插入时保持完整。
/// </summary>
internal static class ReaderParagraph
{
    // 行首禁则集合：闭标点、句读与全角/半角同类。
    private const string Closing = "，。；：！？、）》」』】〉〕％%）,.!?;:";

    // 排过的一段：同一段文字（同字号、同宽度、同字体）再排一次结果不变，
    // 直接取上次的禁则结果与实测高度，省掉反复 TextGenerator.Populate（审查 S17）。
    private const int CacheLimit = 6000;
    private static readonly Dictionary<string, Fitted> Cache = new Dictionary<string, Fitted>();

    private sealed class Fitted
    {
        internal string text;
        internal float height;
    }

    /// <summary>按实测高度摆放一段文字（先量一行高、禁则、再按结果定高），返回该段占高。</summary>
    internal static float Place(Text pText, float pX, float pY, float pWidth)
    {
        pText.lineSpacing = UiPalette.ReaderLineSpacing;
        pText.horizontalOverflow = HorizontalWrapMode.Wrap;
        pText.verticalOverflow = VerticalWrapMode.Overflow;
        UiKit.TopLeft(pText.rectTransform, pX, pY, pWidth, 1f);

        string key = Key(pText, pWidth);
        Fitted fitted;
        if (key != null && Cache.TryGetValue(key, out fitted))
        {
            pText.text = fitted.text;
            UiKit.TopLeft(pText.rectTransform, pX, pY, pWidth, fitted.height);
            pText.verticalOverflow = VerticalWrapMode.Truncate;
            return fitted.height;
        }

        KeepClosing(pText);
        float height = Mathf.Ceil(pText.preferredHeight) + 4f;
        UiKit.TopLeft(pText.rectTransform, pX, pY, pWidth, height);
        // 定高后截断：高度按内容算过，正常文本不会被截；超长段落由容器滚动承载。
        pText.verticalOverflow = VerticalWrapMode.Truncate;

        if (key != null)
        {
            if (Cache.Count >= CacheLimit) Cache.Clear();
            Cache[key] = new Fitted { text = pText.text, height = height };
        }
        return height;
    }

    /// <summary>缓存键：换字号、换宽度、换字体断行就变，必须各算一次；空文字不入缓存。</summary>
    private static string Key(Text pText, float pWidth)
    {
        string value = pText.text;
        if (string.IsNullOrEmpty(value)) return null;
        string font = pText.font == null ? string.Empty : pText.font.name;
        return pText.fontSize + "|" + Mathf.RoundToInt(pWidth * 4f) + "|" + font + "|" + value;
    }

    /// <summary>把每个行首闭标点连同前一字降到下一行，直到没有新增换行为止。</summary>
    private static void KeepClosing(Text pText)
    {
        TextGenerator generator = pText.cachedTextGeneratorForLayout;
        TextGenerationSettings settings = pText.GetGenerationSettings(pText.rectTransform.rect.size);
        settings.verticalOverflow = VerticalWrapMode.Overflow;
        string value = pText.text;
        while (true)
        {
            generator.Populate(value, settings);
            bool changed = false;
            for (int i = generator.lines.Count - 1; i > 0; i--)
            {
                int start = generator.lines[i].startCharIdx;
                if (start >= value.Length || Closing.IndexOf(value[start]) < 0) continue;

                int previous = start - 1;
                // 跳过行首标点前面的富文本闭标签：换行必须插在整段标签之前，不能插进标签里。
                while (previous >= 0 && value[previous] == '>')
                {
                    int tag = value.LastIndexOf('<', previous);
                    if (tag < 0) break;
                    previous = tag - 1;
                }

                if (previous <= generator.lines[i - 1].startCharIdx || previous < 0
                    || value[previous] == '\n' || value[previous] == '\r') continue;

                if (char.IsLowSurrogate(value[previous]) && previous > 0
                    && char.IsHighSurrogate(value[previous - 1])) previous--;
                value = value.Insert(previous, "\n");
                changed = true;
            }
            if (!changed) break;
        }
        pText.text = value;
    }
}
