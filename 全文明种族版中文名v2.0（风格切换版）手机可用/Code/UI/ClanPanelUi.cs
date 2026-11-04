using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>
/// 氏族面板的基础控件。全部按原版窗口的字体与配色来，不自创风格。
/// 表格行直接实例化原版 <c>ui/KeyValueFieldStats</c>，连奇偶行底色都与统计页一致。
/// </summary>
internal static class ClanPanelUi
{
    public static readonly Color TextColor = new Color(0.96f, 0.93f, 0.84f, 1f);
    public static readonly Color MutedColor = new Color(0.78f, 0.74f, 0.63f, 1f);
    public static readonly Color GoldColor = new Color(1f, 0.79f, 0.36f, 1f);
    public static readonly Color LineColor = new Color(1f, 1f, 1f, 0.20f);
    public static readonly Color RowColor = new Color(0f, 0f, 0f, 0.16f);


    // 漆底与金线：窗口里那些「朱砂红底白字」的原版按钮太跳，
    // 谱牒这类该沉下去的层次改用深漆底 + 一条金发丝线收边，字用米色。
    public static readonly Color LacquerColor = new Color(0.13f, 0.115f, 0.09f, 0.92f);
    public static readonly Color LacquerRaisedColor = new Color(0.22f, 0.19f, 0.14f, 0.96f);
    public static readonly Color RuleColor = new Color(0.86f, 0.70f, 0.42f, 0.45f);
    public static readonly Color RuleDimColor = new Color(1f, 1f, 1f, 0.10f);

    /// <summary>
    /// 1px 的发丝线。漆底块不描整圈边，只在上下压一道线，看起来才像纸面/绢面，
    /// 而不是一个方块贴纸。pY 是线到父级顶边的距离。
    /// </summary>
    public static Image Hairline(Transform pParent, float pX, float pY, float pWidth, Color pColor)
    {
        GameObject go = new GameObject("cn_rule", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(pParent, false);

        Image image = go.GetComponent<Image>();
        image.color = pColor;
        image.raycastTarget = false;

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(pX, -pY);
        rect.sizeDelta = new Vector2(pWidth, 1f);

        return image;
    }

    /// <summary>
    /// 漆底按钮。不用原版 SimpleButton：它的红底白字在谱牒这种页面里像十个并列的警报灯。
    /// 悬停只提亮底子（ColorTint 是乘算，1.3 以上就是提亮），不换色相。
    /// </summary>
    public static Button Plate(Transform pParent, string pName, string pText, float pX, float pY,
                               float pWidth, float pHeight, UnityAction pAction, Color pTextColor,
                               float pFontSize = 9)
    {
        GameObject go = new GameObject(pName, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(pParent, false);

        Image plate = go.GetComponent<Image>();
        plate.color = LacquerColor;

        Button button = go.GetComponent<Button>();
        button.targetGraphic = plate;
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.30f, 1.26f, 1.16f, 1f);
        colors.pressedColor = new Color(0.80f, 0.78f, 0.72f, 1f);
        colors.selectedColor = Color.white;
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        if (pAction != null) button.onClick.AddListener(pAction);

        Text label = Label(go.transform, pText, (int)pFontSize, TextAnchor.MiddleCenter, pTextColor,
            pWidth - 6f, pHeight - 2f);
        label.raycastTarget = false;
        label.resizeTextForBestFit = true;
        label.resizeTextMinSize = 7;
        label.resizeTextMaxSize = (int)pFontSize;
        RectTransform labelRect = label.rectTransform;
        labelRect.anchorMin = new Vector2(0f, 1f);
        labelRect.anchorMax = new Vector2(0f, 1f);
        labelRect.pivot = new Vector2(0f, 1f);
        labelRect.anchoredPosition = new Vector2(3f, -1f);
        labelRect.sizeDelta = new Vector2(pWidth - 6f, pHeight - 2f);

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(pX, -pY);
        rect.sizeDelta = new Vector2(pWidth, pHeight);

        Hairline(go.transform, 0f, pHeight - 1f, pWidth, RuleColor);
        return button;
    }

    private static KeyValueField _row_prefab;
    private static bool _row_prefab_loaded;

    public static Text Label(Transform pParent, string pText, int pSize, TextAnchor pAnchor,
                             Color? pColor = null, float pWidth = 0f, float pHeight = 14f)
    {
        GameObject go = new GameObject("cn_label", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(pParent, false);

        Text label = go.GetComponent<Text>();
        label.font = LocalizedTextManager.current_font;
        label.fontSize = pSize;
        label.color = pColor ?? TextColor;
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
    /// 不会因为你写长了就压到旁边一列上。
    /// </summary>
    public static Text AnchoredText(Transform pParent, string pText, int pSize, TextAnchor pAnchor,
                                    Color pColor, float pX, float pY, float pWidth, float pHeight)
    {
        Text label = Label(pParent, pText, pSize, pAnchor, pColor, pWidth, pHeight);

        RectTransform rect = label.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(pX, pY);

        return label;
    }

    /// <summary>
    /// 原版统计行。加载失败时返回 null，调用方退回到自绘两列。
    /// </summary>
    public static KeyValueField Row(Transform pParent)
    {
        if (!_row_prefab_loaded)
        {
            _row_prefab_loaded = true;
            _row_prefab = Resources.Load<KeyValueField>("ui/KeyValueFieldStats");
        }

        if (_row_prefab == null) return null;

        KeyValueField row = Object.Instantiate(_row_prefab, pParent);
        row.gameObject.SetActive(true);
        row.name_text.text = string.Empty;
        row.value.text = string.Empty;
        if (row.icon != null) row.icon.gameObject.SetActive(false);

        LayoutElement layout = row.GetComponent<LayoutElement>();
        if (layout == null) layout = row.gameObject.AddComponent<LayoutElement>();
        layout.preferredHeight = 16f;
        layout.minHeight = 16f;

        return row;
    }

    public static GameObject Column(Transform pParent, float pWidth, float pSpacing = 1f)
    {
        GameObject go = new GameObject("cn_column", typeof(RectTransform), typeof(VerticalLayoutGroup),
            typeof(ContentSizeFitter));

        go.transform.SetParent(pParent, false);

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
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

    public static void Clear(Transform pParent)
    {
        if (pParent == null) return;

        for (int i = pParent.childCount - 1; i >= 0; i--)
        {
            Object.Destroy(pParent.GetChild(i).gameObject);
        }
    }

    /// <summary>原版的年份写法：1–13 年。</summary>
    public static string Years(int pFrom, int pTo)
    {
        return pFrom + "–" + pTo;
    }
}