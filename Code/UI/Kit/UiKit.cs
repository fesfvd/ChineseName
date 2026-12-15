using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit;

/// <summary>
/// 原始控件：发丝线、漆底键、文本、竖排容器。
///
/// 这一层只认坐标和长度，不认「第几列」「表头还是行」这类业务含义——那些在 UiTabs、
/// UiTable 里。所有页面都从这里取控件，页面自己不再 new Image / new Text。
///
/// 约定：默认绝对定位（anchor/pivot 都在左上），尺寸由调用方给死。不用
/// Horizontal/VerticalLayoutGroup 管尺寸——childControl 关掉时子物体会保留
/// 100×100 的默认 sizeDelta，直接把控件撑成大板（D35 的页签事故）。
/// </summary>
internal static class UiKit
{
    /// <summary>
    /// 1px 发丝线。漆底块不描整圈边，只在上下压一道线，看起来才像纸面，
    /// 而不是一个方块贴纸。pY 是线到父级顶边的距离。
    /// </summary>
    internal static Image Hairline(Transform pParent, float pX, float pY, float pWidth, Color pColor)
    {
        GameObject go = new GameObject("cn_rule", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(pParent, false);

        Image image = go.GetComponent<Image>();
        image.color = pColor;
        image.raycastTarget = false;

        RectTransform rect = go.GetComponent<RectTransform>();
        AnchorTopLeft(rect);
        rect.anchoredPosition = new Vector2(pX, -pY);
        rect.sizeDelta = new Vector2(pWidth, UiPalette.LineHeight);

        return image;
    }

    /// <summary>
    /// 漆底按钮。不用原版 SimpleButton：它的红底白字在谱牒这种页面里像一排警报灯。
    /// 悬停只提亮底子（ColorTint 是乘算，1.3 以上就是提亮），不换色相。
    /// </summary>
    internal static Button Plate(Transform pParent, string pName, string pText, float pX, float pY,
                                 float pWidth, float pHeight, UnityAction pAction, Color pTextColor,
                                 float pFontSize = UiPalette.BodySize)
    {
        GameObject go = new GameObject(pName, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(pParent, false);

        Image plate = go.GetComponent<Image>();
        plate.color = UiPalette.Lacquer;

        Button button = go.GetComponent<Button>();
        button.targetGraphic = plate;
        button.transition = Selectable.Transition.ColorTint;
        button.colors = UiPalette.PlateTint();
        if (UiMobile.Touch) go.AddComponent<UiTouchTarget>();
        if (pAction != null) button.onClick.AddListener(pAction);

        Text label = Label(go.transform, pText, (int)pFontSize, TextAnchor.MiddleCenter, pTextColor,
            pWidth - 6f, pHeight - 2f);
        label.raycastTarget = false;
        label.resizeTextForBestFit = true;
        label.resizeTextMinSize = UiPalette.NoteSize;
        label.resizeTextMaxSize = (int)pFontSize;
        RectTransform labelRect = label.rectTransform;
        AnchorTopLeft(labelRect);
        labelRect.anchoredPosition = new Vector2(3f, -1f);
        labelRect.sizeDelta = new Vector2(pWidth - 6f, pHeight - 2f);

        RectTransform rect = go.GetComponent<RectTransform>();
        AnchorTopLeft(rect);
        rect.anchoredPosition = new Vector2(pX, -pY);
        rect.sizeDelta = new Vector2(pWidth, pHeight);

        Hairline(go.transform, 0f, pHeight - 1f, pWidth, UiPalette.Rule);
        return button;
    }

    /// <summary>
    /// 文本。字体统一取游戏当前字体；建面板时它可能还是 null（原版窗口先于字体加载），
    /// 所以每次 Refresh 都要补挂一次，否则整块字一直空白（D35 教训）。
    /// </summary>
    internal static Text Label(Transform pParent, string pText, int pSize, TextAnchor pAnchor,
                               Color? pColor = null, float pWidth = 0f, float pHeight = UiPalette.DetailLine,
                               UiFontRole pRole = UiFontRole.Body)
    {
        GameObject go = new GameObject("cn_label", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(pParent, false);

        Text label = go.GetComponent<Text>();
        UiFont.Bind(label, pRole);
        label.fontSize = pSize;
        label.color = pColor ?? UiPalette.Text;
        label.alignment = pAnchor;
        label.horizontalOverflow = HorizontalWrapMode.Wrap;
        label.verticalOverflow = VerticalWrapMode.Truncate;
        label.supportRichText = true;
        label.text = pText ?? string.Empty;

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(pWidth, pHeight);

        LayoutElement layout = go.AddComponent<LayoutElement>();
        layout.preferredWidth = pWidth;
        layout.preferredHeight = pHeight;
        layout.minHeight = pHeight;

        return label;
    }

    /// <summary>
    /// 左上角定位的文本。表格类布局里位置比流式排版好控制：行内多列各给各的坐标，
    /// 不会因为某列写长了就压到旁边一列上。
    /// </summary>
    internal static Text AnchoredText(Transform pParent, string pText, int pSize, TextAnchor pAnchor,
                                      Color pColor, float pX, float pY, float pWidth, float pHeight,
                                      UiFontRole pRole = UiFontRole.Body)
    {
        Text label = Label(pParent, pText, pSize, pAnchor, pColor, pWidth, pHeight, pRole);

        RectTransform rect = label.rectTransform;
        AnchorTopLeft(rect);
        rect.anchoredPosition = new Vector2(pX, pY);

        return label;
    }

    /// <summary>
    /// 竖排容器：唯一允许用布局组的地方（内容高度要跟着行数长）。
    /// 子物体必须显式给 LayoutElement，否则布局组会把它们按 100×100 摆。
    /// </summary>
    internal static GameObject Column(Transform pParent, float pWidth, float pSpacing = 1f)
    {
        GameObject go = new GameObject("cn_column", typeof(RectTransform), typeof(VerticalLayoutGroup),
            typeof(ContentSizeFitter));

        go.transform.SetParent(pParent, false);

        RectTransform rect = go.GetComponent<RectTransform>();
        AnchorTopLeft(rect);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(pWidth, 0f);

        VerticalLayoutGroup layout = go.GetComponent<VerticalLayoutGroup>();
        layout.childAlignment = TextAnchor.UpperLeft;
        layout.spacing = pSpacing;
        layout.padding = new RectOffset(0, 0, 0, 0);
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = go.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        return go;
    }

    /// <summary>清空子物体（列表重建用）。Destroy 延迟到帧末，不影响同一帧继续建新行。</summary>
    internal static void Clear(Transform pParent)
    {
        if (pParent == null) return;

        for (int i = pParent.childCount - 1; i >= 0; i--)
        {
            GameObject child = pParent.GetChild(i).gameObject;
            child.SetActive(false);
            Object.Destroy(child);
        }
    }

    /// <summary>
    /// 刷新根下显式绑定的模组文本字体。窗口可先于字体就绪，建完行后补刷（D35）；
    /// 未绑定的原生 Text 保留原版字体。
    /// </summary>
    internal static void ApplyFont(Transform pRoot)
    {
        // 按绑定的正文/标题角色取字体（bundle → 系统宋体/楷体 → 游戏字体）。
        UiFont.Apply(pRoot);
    }

    /// <summary>锚点与 pivot 都压到左上：之后只需给 anchoredPosition 与 sizeDelta。</summary>
    internal static void AnchorTopLeft(RectTransform pRect)
    {
        pRect.anchorMin = new Vector2(0f, 1f);
        pRect.anchorMax = new Vector2(0f, 1f);
        pRect.pivot = new Vector2(0f, 1f);
    }

    /// <summary>把一块内容摆到父级左上角的 (pX, pY)，并给死尺寸。</summary>
    internal static void TopLeft(RectTransform pRect, float pX, float pY, float pWidth, float pHeight)
    {
        AnchorTopLeft(pRect);
        pRect.anchoredPosition = new Vector2(pX, -pY);
        pRect.sizeDelta = new Vector2(pWidth, pHeight);
    }

    /// <summary>
    /// 左上角定位的竖线。pY 向下（与 Hairline 同向），免得每个页面自己写负号。
    /// </summary>
    internal static Image VLine(Transform pParent, float pX, float pY, float pHeight, Color pColor)
    {
        GameObject go = new GameObject("cn_vrule", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(pParent, false);

        Image image = go.GetComponent<Image>();
        image.color = pColor;
        image.raycastTarget = false;

        RectTransform rect = go.transform as RectTransform;
        AnchorTopLeft(rect);
        rect.anchoredPosition = new Vector2(pX, -pY);
        rect.sizeDelta = new Vector2(UiPalette.LineHeight, pHeight);

        return image;
    }

    /// <summary>
    /// 向下定位的文本：pY 是「距顶边多远」，不是 Unity 的向上偏移。
    /// AnchoredText 沿用 Unity 语义（正 y 朝上），表格里传正数会把字丢到容器外面——
    /// 家谱的卡名、生卒就是这么整行飘到卡上方的。新页面一律用这一个。
    /// </summary>
    internal static Text TextAt(Transform pParent, string pText, int pSize, TextAnchor pAnchor,
                                Color pColor, float pX, float pY, float pWidth, float pHeight,
                                UiFontRole pRole = UiFontRole.Body)
    {
        return AnchoredText(pParent, pText, pSize, pAnchor, pColor, pX, -pY, pWidth, pHeight, pRole);
    }

    /// <summary>
    /// 取本地化文本，缺键时用调用方给的中文兜底。
    /// 各页面原有五份复制的 L()，其中三份没挡 null key：LocalizedTextManager.getText(null)
    /// 会拿 null 去查字典直接抛 ArgumentNullException，复制粘贴漏一个 key 就崩窗口。
    /// 这里统一挡空 key，判定与旧版一致（空串或原样返还 key 都算缺键），可见文案不变。
    /// </summary>
    internal static string Localize(string pKey, string pFallback)
    {
        if (string.IsNullOrEmpty(pKey)) return pFallback;
        string text = LocalizedTextManager.getText(pKey);
        return string.IsNullOrEmpty(text) || text == pKey ? pFallback : text;
    }

    /// <summary>
    /// UGUI 事件相机：Overlay 画布没有相机可投，其余取 worldCamera。
    /// 画布不随窗口挪动，调用方自己缓存 Canvas，不要每帧 GetComponentInParent（2026-11-21 审查 N6）。
    /// </summary>
    internal static Camera EventCamera(Canvas pCanvas)
    {
        if (pCanvas == null) return null;
        return pCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : pCanvas.worldCamera;
    }

    /// <summary>原版的年份写法：1–13 年。</summary>
    internal static string Years(int pFrom, int pTo)
    {
        return pFrom + "–" + pTo;
    }
}
