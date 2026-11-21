using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit;

/// <summary>
/// 阅读宽窗（氏族宗谱 / 国史详情 / 国史本纪）共用的工具条与查找件。
/// 三扇窗原来各抄一份 Tool / PlaceTools / Find / L：改工具条排布要改三处、漏两处，
/// 其中两处 L 还没挡空 key（LocalizedTextManager.getText(null) 会直接抛异常）。
/// 文案一律走 <see cref="UiKit.Localize"/>，这里只留排布与取件。
/// </summary>
internal static class ReaderChrome
{
    /// <summary>按钮间距；三扇窗原来各自写的 8f 常量。</summary>
    internal const float ToolGap = 8f;

    /// <summary>工具条按钮：盘子底 + 原版按钮皮肤。宽度先给 80，<see cref="PlaceTools"/> 摆放时按文字实测重算。</summary>
    internal static Button Tool(Transform pContent, string pObjectName, string pLabel, UnityAction pAction)
    {
        Button button = UiKit.Plate(pContent, pObjectName, pLabel, 0f, 0f, 80f,
            UiWindow.ReaderToolHeight, pAction, UiPalette.ReaderText, UiPalette.ReaderDetailSize);
        UiNativeReader.StyleButton(button);
        return button;
    }

    /// <summary>按内容宽折行摆放一排工具按钮；返回这一排的底边，调用方接着往下排。</summary>
    internal static float PlaceTools(IEnumerable<Button> pButtons, float pY, float pWidth)
    {
        float height = UiWindow.ReaderToolHeight;
        float x = 0f;
        foreach (Button button in pButtons)
        {
            // 隐藏按钮不占位（国史的章节条按内容增减）。
            if (button == null || !button.gameObject.activeSelf) continue;
            Text text = button.GetComponentInChildren<Text>();
            float width = Mathf.Min(pWidth, Mathf.Max(36f, Mathf.Ceil(text.preferredWidth) + 24f));
            if (x > 0f && x + width > pWidth) { x = 0f; pY += height + ToolGap; }
            UiKit.TopLeft(button.transform as RectTransform, UiWindow.ReaderInset + x, pY, width, height);
            UiKit.TopLeft(text.rectTransform, 6f, 2f, width - 12f, height - 4f);
            x += width + ToolGap;
        }
        return pY + height;
    }

    /// <summary>按名在给定内容原点下取组件；缺件返回 null，不抛。</summary>
    internal static T Find<T>(Transform pContent, string pName) where T : Component
    {
        if (pContent == null) return null;
        Transform found = pContent.Find(pName);
        return found == null ? null : found.GetComponent<T>();
    }
}
