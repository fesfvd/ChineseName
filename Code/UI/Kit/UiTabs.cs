using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit;

/// <summary>
/// 一行页签：一排定宽漆板，选中的那块提亮并压一道金线。
///
/// 刻意做成静态助手而不是持有状态的组件：页签按钮的引用留在各页面自己的字段里
/// （氏族页要在 BindExisting 里按名字把旧按钮找回来，热重载后仍然接得上）。
///
/// 关键教训（D35）：页签绝对不进布局组。以前页签行带了 HorizontalLayoutGroup，
/// 而布局组的 childControlWidth/Height 是关的，子物体就保留 100×100 的默认尺寸，
/// 两颗页签被撑成两块大板，字与金线全被压在板子左上角看不见。
/// </summary>
internal static class UiTabs
{
    /// <summary>
    /// 建页签行。行高固定，靠 LayoutElement 参与外层竖排；里面的页签自己绝对定位。
    /// </summary>
    internal static RectTransform CreateRow(Transform pParent, string pName, float pWidth)
    {
        GameObject row = new GameObject(pName, typeof(RectTransform));
        row.transform.SetParent(pParent, false);

        RectTransform rect = row.GetComponent<RectTransform>();
        UiKit.TopLeft(rect, 0f, 0f, pWidth, UiPalette.TabRowHeight);

        LayoutElement layout = row.AddComponent<LayoutElement>();
        layout.preferredWidth = pWidth;
        layout.preferredHeight = UiPalette.TabRowHeight;
        layout.minHeight = UiPalette.TabRowHeight;

        return rect;
    }

    /// <summary>
    /// 加一块页签。pIndex 决定横坐标，调用方不必自己算 66 + 6。
    /// 按钮名由调用方给（氏族页按名字找回旧按钮），内部子物体名固定为
    /// cn_tab_label / cn_tab_rule，外观由 <see cref="ApplyLook"/> 统一改。
    /// </summary>
    internal static Button Add(Transform pRow, string pName, string pText, int pIndex, UnityAction pAction)
    {
        return Add(pRow, pName, pText, pIndex, pAction,
            UiPalette.TabWidth, UiPalette.TabHeight, UiPalette.BodySize);
    }

    /// <summary>
    /// 放大版页签：尺寸与字号由调用方给。设置类窗口（种族命名风格）行少、字要看得清，
    /// 用 66×22、9 号字排四行等于让人凑到屏幕前看；版式件统一后只改这里的数字。
    /// </summary>
    internal static Button Add(Transform pRow, string pName, string pText, int pIndex, UnityAction pAction,
                               float pWidth, float pHeight, int pFontSize)
    {
        GameObject go = new GameObject(pName, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(pRow, false);

        Image plate = go.GetComponent<Image>();
        plate.color = UiPalette.TabIdle;

        Button button = go.GetComponent<Button>();
        button.targetGraphic = plate;
        button.transition = Selectable.Transition.ColorTint;
        button.colors = UiPalette.TabTint();
        if (pAction != null) button.onClick.AddListener(pAction);

        Place(button, pIndex, pWidth, pHeight);

        Text label = UiKit.AnchoredText(go.transform, pText, pFontSize, TextAnchor.MiddleCenter,
            UiPalette.Text, 0f, 0f, pWidth, pHeight);
        label.name = "cn_tab_label";
        label.raycastTarget = false;
        label.resizeTextForBestFit = false;
        // 页签宽度是固定的，长词宁可溢出也不能换行——换行会被行高裁成半个字。
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Truncate;

        Image rule = UiKit.Hairline(go.transform, 0f, pHeight - 1f, pWidth, UiPalette.RuleDim);
        rule.name = "cn_tab_rule";

        ApplyLook(button, false);
        return button;
    }

    /// <summary>按序号摆位：第 i 块的左缘 = i × (宽 + 间距)。</summary>
    internal static void Place(Button pButton, int pIndex)
    {
        Place(pButton, pIndex, UiPalette.TabWidth, UiPalette.TabHeight);
    }

    internal static void Place(Button pButton, int pIndex, float pWidth, float pHeight)
    {
        if (pButton == null) return;

        RectTransform rect = pButton.transform as RectTransform;
        if (rect == null) return;

        // 新建的 RectTransform 默认锚在父级中心，不压到左上就会跑到行中间去。
        UiKit.AnchorTopLeft(rect);
        rect.sizeDelta = new Vector2(pWidth, pHeight);
        rect.anchoredPosition = new Vector2(pIndex * (pWidth + UiPalette.TabGap), 0f);
    }

    /// <summary>
    /// 选中态：提亮底子、金字、金线；未选中：白 6% 底、灰字、暗线。
    /// 每次都顺手补挂字体——面板可能建得比字体早，字会一直空白。
    /// </summary>
    internal static void ApplyLook(Button pButton, bool pActive)
    {
        if (pButton == null) return;

        Image plate = pButton.targetGraphic as Image;
        if (plate != null) plate.color = pActive ? UiPalette.LacquerRaised : UiPalette.TabIdle;

        Text label = pButton.transform.Find("cn_tab_label") == null
            ? null
            : pButton.transform.Find("cn_tab_label").GetComponent<Text>();
        if (label != null)
        {
            UiFont.Bind(label, UiFontRole.Body);
            label.color = pActive ? UiPalette.Gold : UiPalette.Muted;
        }

        Transform ruleTransform = pButton.transform.Find("cn_tab_rule");
        Image rule = ruleTransform == null ? null : ruleTransform.GetComponent<Image>();
        if (rule != null) rule.color = pActive ? UiPalette.Rule : UiPalette.RuleDim;
    }
}
