using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.utils;
using NeoModLoader.General.UI.Prefabs;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>
/// 氏族面板的「世系」页。
///
/// 默认显示历代表：历任宗子、代际、在位年份，一行一人，行样式直接复用原版
/// <c>ui/KeyValueFieldStats</c>，与统计页完全一致。
///
/// 第二个视图由 ClanLineageCanvas 显示始祖的完整后代图，拥有独立平移、缩放与定位。
/// 历任宗子表只记录任职历史，不参与血缘构图。
/// </summary>
internal static class ClanHistoryTab
{
    private const string TabName = "cn_clan_history_tab";
    private const string ContentName = "cn_clan_history_content";

    private const float PanelWidth = 268f;
    // 世系图不再画在窗口里：这一栏只放一个入口按钮。整屏画布在 ClanLineageWindow 里。
    // 宗谱卡片：标题 + 金线 + 两行数据 + 一行引子，整块可点。原先只有一颗 26 高的红按钮。
    private const float TreeHostHeight = 74f;

    // 列表区之外的固定高度：概况 18 + 切换行 18 + 三处 4px 间距 + 上下内边距 4
    private const float ListReserved = 30f;

    private const float ChiefRowHeight = 28f;

    // 页签：两块定宽定高的漆板，自己带字与金线。不用 LayoutGroup 排——
    // 放进去的子物体会按各自的 sizeDelta 占位，页签会被拉成两块大板、字也不知道跑到哪儿去。
    private const float SwitchWidth = 66f;
    private const float SwitchHeight = 22f;
    private const float SwitchGap = 6f;

    private const float TabRowHeight = 26f;
    private const float GenColumnWidth = 56f;
    // 「与前任关系」列：关系词最长四个字（叔伯父、侄女），8pt 下 32px 就够；
    // 留到 56 是为了不跟代际列一起缩成「…」，窄窗里它固定不缩。
    private const float RelationColumnWidth = 56f;
    // 定位钮：22px 的空钮里放 24px 的画布。钮自己**不画底色**，只留图钉融进面板，
    // 所以这里没有底色常量；图钉 sprite 自带留白，多出的 1px 溢出看不见。
    private const float LocateSize = 22f;
    private const float LocateIconSize = 24f;

    private static readonly Color RowBandColor = new Color(0f, 0f, 0f, 0.16f);

    private static WindowMetaTab _tab;
    private static ClanWindow _window;
    private static GameObject _content;

    private static Transform _list_column;
    private static ClanScrollList _list_scroll;
    private static Transform _tree_column;
    private static Text _card_founder;
    private static Text _card_span;
    private static Button _list_button;
    private static Button _tree_button;
    private static Button _clan_tree_button;

    private static bool _show_tree;
    private static bool _retrying;
    private static float _panel_width = PanelWidth;
    private static ClanLineageCanvas _lineage_canvas;

    // ------------------------------------------------------------ 注入

    public static void Ensure(ClanWindow pWindow)
    {
        if (pWindow == null) return;

        ScrollWindow scroll = pWindow.GetComponentInParent<ScrollWindow>();
        if (scroll == null || scroll.tabs == null) return;

        _window = pWindow;

        WindowMetaTab existing = FindOurTab(scroll.tabs);
        if (existing != null)
        {
            _tab = existing;
            BindExisting(existing);
            if (_list_scroll != null) _list_scroll.SetSource(scroll.transform_viewport, ListReserved);
            return;
        }

        // 优先复用原版未启用的页签：它留在原版排好的空槽里，位置天然正确，
        // 不会追加到图标条末端、掉到窗口外（实测踩过）。没有空槽才克隆。
        WindowMetaTab template = FindTemplate(scroll.tabs);
        bool reused = false;
        WindowMetaTab tab = TryUseHiddenTab(scroll.tabs);

        if (tab != null)
        {
            reused = true;
        }
        else
        {
            if (template == null) return;

            if (!HasUsableRect(template.transform as RectTransform))
            {
                StartRetry(pWindow);
                return;
            }

            tab = CloneTab(template, scroll.tabs);
        }

        if (tab == null) return;

        ConfigureTab(tab, scroll.tabs);

        if (!reused) PlaceTab(tab, template);

        Transform content_parent = template != null && template.tab_elements != null
                                   && template.tab_elements.Count > 0
                                   && template.tab_elements[0] != null
            ? template.tab_elements[0].parent
            : scroll.transform_content;

        if (tab.tab_elements.Count == 0)
        {
            _content = BuildContent(content_parent, scroll.transform_viewport);
            tab.tab_elements.Add(_content.transform);
            _content.SetActive(false);
        }
        else
        {
            _content = tab.tab_elements[0].gameObject;
        }

        _tab = tab;
    }

    /// <summary>
    /// 原版侧栏里有未启用的条件页签，它们留下的空槽就在图标条上部。
    /// 复用最靠上的一个：位置天然正确，不会把新按钮追加到条末端掉出窗口。
    /// 条件页签可能自带内容元素，ConfigureTab 会清掉，只挂我们自己的。
    /// </summary>
    private static WindowMetaTab TryUseHiddenTab(WindowMetaTabButtonsContainer pContainer)
    {
        WindowMetaTab[] tabs = pContainer.GetComponentsInChildren<WindowMetaTab>(true);
        WindowMetaTab best = null;
        float best_y = float.MinValue;

        foreach (WindowMetaTab tab in tabs)
        {
            if (tab == null || tab.name == TabName) continue;
            if (tab.gameObject.activeSelf) continue;
            if (tab.tab_elements != null && tab.tab_elements.Count > 0) continue;

            RectTransform rect = tab.transform as RectTransform;
            if (!HasUsableRect(rect)) continue;

            if (best == null || rect.anchoredPosition.y > best_y)
            {
                best = tab;
                best_y = rect.anchoredPosition.y;
            }
        }

        return best;
    }

    private static void ConfigureTab(WindowMetaTab pTab, WindowMetaTabButtonsContainer pContainer)
    {
        pTab.name = TabName;

        // 复用的原版条件页签同样带着 DragOrderElement / LocalizedText，
        // 而且从未经过 CloneTab 的清理：直接激活会在 Start 里重复挂 Canvas、
        // 并以空 key 调 getText(null)，异常穿过 MapBox.Update 把整局卡死。
        ClanLineageCanvas.SanitizeTabObject(pTab.gameObject);
        pTab.gameObject.SetActive(true);

        if (pTab.tab_action == null) pTab.tab_action = new WindowMetaTabEvent();
        pTab.tab_action.RemoveAllListeners();
        pTab.tab_action.AddListener(delegate(WindowMetaTab current)
        {
            pContainer.showTab(current);
            Refresh();
        });

        pTab.tab_elements.Clear();
        ApplyIcon(pTab.gameObject);

        TipButton tip = pTab.GetComponent<TipButton>();
        if (tip != null)
        {
            tip.enabled = true;
            tip.textOnClick = "cn_clan_history_tab_name";
            tip.textOnClickDescription = "cn_clan_history_tab_desc";
        }
    }

    private static void StartRetry(ClanWindow pWindow)
    {
        if (_retrying) return;
        if (ModClass.Instance == null) return;

        _retrying = true;
        ModClass.Instance.StartCoroutine(Retry(pWindow));
    }

    private static IEnumerator Retry(ClanWindow pWindow)
    {
        for (int i = 0; i < 10; i++)
        {
            yield return null;

            if (pWindow == null)
            {
                _retrying = false;
                yield break;
            }

            try
            {
                Ensure(pWindow);
            }
            catch (Exception e)
            {
                ModClass.LogWarning("氏族世系页签延迟注入失败: " + e.Message);
            }

            if (_tab != null)
            {
                _retrying = false;
                yield break;
            }
        }

        _retrying = false;
    }

    private static WindowMetaTab FindOurTab(WindowMetaTabButtonsContainer pContainer)
    {
        WindowMetaTab[] tabs = pContainer.GetComponentsInChildren<WindowMetaTab>(true);
        foreach (WindowMetaTab tab in tabs)
        {
            if (tab != null && tab.name == TabName) return tab;
        }

        return null;
    }

    private static WindowMetaTab FindTemplate(WindowMetaTabButtonsContainer pContainer)
    {
        WindowMetaTab[] tabs = pContainer.GetComponentsInChildren<WindowMetaTab>(true);
        WindowMetaTab fallback = null;

        foreach (WindowMetaTab tab in tabs)
        {
            if (tab == null || tab.name == TabName) continue;
            if (fallback == null) fallback = tab;
            if (tab.gameObject.activeSelf && HasUsableRect(tab.transform as RectTransform)) return tab;
        }

        return fallback;
    }

    private static bool HasUsableRect(RectTransform pRect)
    {
        return pRect != null && pRect.rect.width >= 1f && pRect.rect.height >= 1f;
    }

    private static WindowMetaTab CloneTab(WindowMetaTab pTemplate, WindowMetaTabButtonsContainer pContainer)
    {
        GameObject go = null;
        try
        {
            go = UnityEngine.Object.Instantiate(pTemplate.gameObject, pTemplate.transform.parent);
            go.name = TabName;

            // 克隆体会原样继承模板里的 DragOrderElement 与 LocalizedText：
            // 前者激活时给自己再加一个 Canvas（警告 + 打乱排序），后者 key 为空时
            // 激活即 getText(null) 抛异常、整局卡死在 MapBox.Update。
            // 所以先关掉、拆干净，再重新激活交给 ConfigureTab。
            ClanLineageCanvas.SanitizeTabObject(go);
            go.SetActive(true);

            WindowMetaTab tab = go.GetComponent<WindowMetaTab>();
            if (tab == null)
            {
                UnityEngine.Object.Destroy(go);
                return null;
            }

            RegisterTab(pContainer, tab);
            return tab;
        }
        catch (Exception exception)
        {
            // 克隆中途出错就把半成品清掉，别让它留在页签栏里当僵尸
            ModClass.LogWarning("克隆氏族世系页签失败: " + exception);
            if (go != null) UnityEngine.Object.Destroy(go);
            return null;
        }
    }

    private static void ApplyIcon(GameObject pTabObject)
    {
        Sprite sprite = SpriteTextureLoader.getSprite("ui/Icons/iconClanList");
        if (sprite == null) return;

        Image root = pTabObject.GetComponent<Image>();
        Image[] images = pTabObject.GetComponentsInChildren<Image>(true);

        foreach (Image image in images)
        {
            if (image == null || image == root) continue;
            image.sprite = sprite;
            image.enabled = true;
            return;
        }

        GameObject icon = new GameObject("cn_tab_icon", typeof(RectTransform), typeof(Image));
        icon.transform.SetParent(pTabObject.transform, false);

        RectTransform rect = icon.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(16f, 16f);

        Image icon_image = icon.GetComponent<Image>();
        icon_image.sprite = sprite;
        icon_image.raycastTarget = false;
    }

    /// <summary>
    /// 竖排按钮容器没有 LayoutGroup，克隆体默认与模板重叠，必须自己往下挪一格。
    ///
    /// 步距不能拿模板高度猜——不同页签高度不一样，按高度加 2px 会算出偏大的间距，
    /// 按钮会落到窗口下沿外面（王国页签实测踩过同一个坑）。
    /// 这里量两个现存页签之间的真实间距，再用它推下一格。
    /// </summary>
    private static void PlaceTab(WindowMetaTab pTab, WindowMetaTab pTemplate)
    {
        Transform parent = pTab.transform.parent;
        if (parent == null) return;

        pTab.transform.SetSiblingIndex(Mathf.Max(0, parent.childCount - 1));

        LayoutElement layout = pTab.GetComponent<LayoutElement>();
        if (layout == null) layout = pTab.gameObject.AddComponent<LayoutElement>();
        layout.ignoreLayout = true;

        RectTransform tab_rect = pTab.transform as RectTransform;
        RectTransform template_rect = pTemplate.transform as RectTransform;
        if (tab_rect == null || template_rect == null) return;

        float lowest = float.MaxValue;
        float second = float.MaxValue;

        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child == pTab.transform || !child.gameObject.activeSelf) continue;

            RectTransform rect = child as RectTransform;
            if (rect == null || rect.rect.height < 1f) continue;

            float y = rect.anchoredPosition.y;
            if (y < lowest)
            {
                second = lowest;
                lowest = y;
            }
            else if (y < second)
            {
                second = y;
            }
        }

        float step = template_rect.rect.height + 2f;
        if (lowest < float.MaxValue && second < float.MaxValue && Mathf.Abs(lowest - second) > 1f)
        {
            step = Mathf.Abs(lowest - second);
        }

        float target = lowest < float.MaxValue ? lowest - step : template_rect.anchoredPosition.y - step;
        tab_rect.anchoredPosition = new Vector2(template_rect.anchoredPosition.x, target);
    }

    private static void RegisterTab(WindowMetaTabButtonsContainer pContainer, WindowMetaTab pTab)
    {
        try
        {
            FieldInfo tabs_field = typeof(WindowMetaTabButtonsContainer).GetField("_tabs",
                BindingFlags.Instance | BindingFlags.NonPublic);
            List<WindowMetaTab> tabs = tabs_field == null ? null : tabs_field.GetValue(pContainer) as List<WindowMetaTab>;
            if (tabs != null && !tabs.Contains(pTab)) tabs.Add(pTab);

            FieldInfo owner = typeof(WindowMetaTab).GetField("container",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (owner != null) owner.SetValue(pTab, pContainer);
        }
        catch (Exception e)
        {
            ModClass.LogWarning("注册氏族世系页签失败: " + e.Message);
        }
    }

    private static void BindExisting(WindowMetaTab pTab)
    {
        _tab = pTab;
        _content = pTab.tab_elements != null && pTab.tab_elements.Count > 0
            ? pTab.tab_elements[0].gameObject
            : null;
        if (_content == null) return;

        _list_scroll = _content.GetComponentInChildren<ClanScrollList>(true);
        _list_column = _list_scroll != null ? _list_scroll.content : _content.transform.Find("cn_history_list");
        _tree_column = _content.transform.Find("cn_tree_host");
        Transform founder = _content.transform.Find("cn_chronicle_founder");
        _card_founder = founder == null ? null : founder.GetComponent<Text>();
        Transform span = _content.transform.Find("cn_chronicle_span");
        _card_span = span == null ? null : span.GetComponent<Text>();
        Transform switches = _content.transform.Find("cn_switch_row");
        Transform list_button = switches == null ? null : switches.Find("cn_history_list_button");
        Transform tree_button = switches == null ? null : switches.Find("cn_history_tree_button");
        Transform clan_tree_button = switches == null ? null : switches.Find("cn_clan_tree_button");
        _list_button = list_button == null ? null : list_button.GetComponent<Button>();
        _tree_button = tree_button == null ? null : tree_button.GetComponent<Button>();
        _clan_tree_button = clan_tree_button == null ? null : clan_tree_button.GetComponent<Button>();
        _lineage_canvas = _tree_column == null ? null
            : _tree_column.GetComponentInChildren<ClanLineageCanvas>(true);
        RectTransform rect = _content.transform as RectTransform;
        if (rect != null && rect.rect.width > 1f) _panel_width = rect.rect.width;
    }

    // ------------------------------------------------------------ 内容

    private static GameObject BuildContent(Transform pParent, RectTransform pWindowViewport)
    {
        _panel_width = ResolvePanelWidth(pParent);

        GameObject root = new GameObject(ContentName, typeof(RectTransform), typeof(VerticalLayoutGroup),
            typeof(ContentSizeFitter));
        root.transform.SetParent(pParent, false);

        RectTransform rect = root.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(_panel_width, 0f);

        VerticalLayoutGroup layout = root.GetComponent<VerticalLayoutGroup>();
        layout.childAlignment = TextAnchor.UpperLeft;
        layout.spacing = 4f;
        layout.padding = new RectOffset(2, 2, 2, 2);
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = root.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // 概况行原先单独占一行（「已记录 8 人 · 点击按钮打开整屏世系图」），
        // 只在世系图页才有意义，现在并进下面的宗谱卡片，列表页多出 18px 给宗子行。
        // 两个 LayoutGroup 不能挂在同一个物体上，切换行单独建，不与竖排容器共用
        GameObject switch_row = new GameObject("cn_switch_row", typeof(RectTransform));
        switch_row.transform.SetParent(root.transform, false);

        RectTransform switch_rect = switch_row.GetComponent<RectTransform>();
        switch_rect.anchorMin = new Vector2(0f, 1f);
        switch_rect.anchorMax = new Vector2(0f, 1f);
        switch_rect.pivot = new Vector2(0f, 1f);
        switch_rect.sizeDelta = new Vector2(_panel_width, TabRowHeight);

        LayoutElement switch_element = switch_row.AddComponent<LayoutElement>();
        switch_element.preferredWidth = _panel_width;
        switch_element.preferredHeight = TabRowHeight;
        switch_element.minHeight = TabRowHeight;

        _list_button = MakeSwitchButton(switch_row.transform,
            ClanLineageCanvas.L("cn_clan_history_chiefs", "历代宗子"), true, delegate { SetView(false); });
        _list_button.name = "cn_history_list_button";
        PlaceSwitch(_list_button, 0f);
        _tree_button = MakeSwitchButton(switch_row.transform,
            ClanLineageCanvas.L("cn_clan_history_tree", "世系图"), false, delegate { SetView(true); });
        _tree_button.name = "cn_history_tree_button";
        PlaceSwitch(_tree_button, SwitchWidth + SwitchGap);
        _clan_tree_button = MakeSwitchButton(switch_row.transform,
            ClanLineageCanvas.L("cn_clan_tree_tab", "大宗小宗"), false, delegate { OpenClanTreeWindow(); });
        _clan_tree_button.name = "cn_clan_tree_button";
        PlaceSwitch(_clan_tree_button, (SwitchWidth + SwitchGap) * 2f);

        // 列表自己带滚动：原版窗口撑不开内容区，行多了会画到窗口外面且拖不动。
        _list_scroll = ClanScrollList.Create(root.transform, pWindowViewport, _panel_width,
            ListReserved, 1f, "cn_scroll_list");
        _list_column = _list_scroll.content;

        // 这一栏只留一个入口：真正的世系图是占满屏幕的独立窗口（ClanLineageWindow）。
        // 以前把画布塞进这 300px 的栏里，光工具栏就吃掉一半，图还是一条色带。
        GameObject tree_host = new GameObject("cn_tree_host", typeof(RectTransform));
        tree_host.transform.SetParent(root.transform, false);
        RectTransform tree_rect = tree_host.GetComponent<RectTransform>();
        tree_rect.anchorMin = new Vector2(0f, 1f);
        tree_rect.anchorMax = new Vector2(0f, 1f);
        tree_rect.pivot = new Vector2(0f, 1f);
        tree_rect.sizeDelta = new Vector2(_panel_width, TreeHostHeight);
        LayoutElement tree_layout = tree_host.AddComponent<LayoutElement>();
        tree_layout.preferredHeight = TreeHostHeight;
        tree_layout.minHeight = TreeHostHeight;
        _tree_column = tree_host.transform;
        _lineage_canvas = null;

        BuildChronicleCard(tree_host.transform);
        _list_scroll.gameObject.SetActive(!_show_tree);
        tree_host.SetActive(_show_tree);

        return root;
    }

    private static float ResolvePanelWidth(Transform pParent)
    {
        RectTransform rect = pParent as RectTransform;
        if (rect == null) return PanelWidth;

        float width = rect.rect.width;
        if (width < 120f) width = PanelWidth;

        return Mathf.Clamp(width - 4f, 180f, 320f);
    }

    /// <summary>
    /// 页签：竹简样式的漆底，选中才提亮并压一道金线。不再用原版那颗朱砂红底白字——
    /// 两个红块并排挂在一个谱牒页上，像两颗按钮贴纸，也压不住下面的正文。
    /// </summary>
    private static Button MakeSwitchButton(Transform pParent, string pText, bool pActive,
                                           UnityEngine.Events.UnityAction pAction)
    {
        GameObject go = new GameObject("cn_history_switch", typeof(RectTransform), typeof(Image),
            typeof(Button));
        go.transform.SetParent(pParent, false);

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.sizeDelta = new Vector2(SwitchWidth, SwitchHeight);

        Image plate = go.GetComponent<Image>();
        Button button = go.GetComponent<Button>();
        button.targetGraphic = plate;
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.24f, 1.20f, 1.12f, 1f);
        colors.pressedColor = new Color(0.82f, 0.80f, 0.74f, 1f);
        colors.selectedColor = Color.white;
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        button.onClick.AddListener(pAction);

        // 字铺满整块板再居中，不靠「左上角 + 偏移」摆位置：板子万一被改尺寸，字也不会跑到板外。
        Text label = ClanPanelUi.AnchoredText(go.transform, pText, 9, TextAnchor.MiddleCenter,
            ClanPanelUi.TextColor, 0f, 0f, SwitchWidth, SwitchHeight);
        label.name = "cn_switch_label";
        label.raycastTarget = false;
        label.resizeTextForBestFit = false;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Truncate;

        Image rule = ClanPanelUi.Hairline(go.transform, 0f, SwitchHeight - 1f, SwitchWidth,
            ClanPanelUi.RuleDimColor);
        rule.name = "cn_switch_rule";

        ApplySwitchLook(button, pActive);
        return button;
    }

    /// <summary>页签是绝对定位的两块板，不进布局组。</summary>
    private static void PlaceSwitch(Button pButton, float pX)
    {
        if (pButton == null) return;

        RectTransform rect = pButton.transform as RectTransform;
        if (rect == null) return;

        rect.anchoredPosition = new Vector2(pX, 0f);
        rect.sizeDelta = new Vector2(SwitchWidth, SwitchHeight);
    }

    /// <summary>页签的选中态：底子提亮、字转金、底下那道线从暗线变金线。</summary>
    private static void ApplySwitchLook(Button pButton, bool pActive)
    {
        if (pButton == null) return;

        Image plate = pButton.targetGraphic as Image;
        if (plate != null)
            plate.color = pActive ? ClanPanelUi.LacquerRaisedColor : new Color(1f, 1f, 1f, 0.06f);

        Text label = pButton.GetComponentInChildren<Text>(true);
        if (label != null)
        {
            // 面板是在窗口预制的早期建起来的，那时字体可能还没挂上；每次刷新补挂一次，
            // 否则字会一直空白（页签只剩两块板子）。
            if (label.font == null) label.font = LocalizedTextManager.current_font;
            label.color = pActive ? ClanPanelUi.GoldColor : ClanPanelUi.MutedColor;
        }

        Transform rule = pButton.transform.Find("cn_switch_rule");
        Image ruleImage = rule == null ? null : rule.GetComponent<Image>();
        if (ruleImage != null) ruleImage.color = pActive ? ClanPanelUi.RuleColor : ClanPanelUi.RuleDimColor;
    }

    /// <summary>
    /// 「宗谱」卡片：一块漆底、一道金线、两行数据（始祖 / 已记录人数与传承世数）、
    /// 一行引子。整块都能点，点开就是占满屏幕的谱系图——入口本来就在旁边的页签上，
    /// 这里不再放第二颗按钮。
    /// </summary>
    private static void BuildChronicleCard(Transform pParent)
    {
        GameObject card = new GameObject("cn_chronicle_card", typeof(RectTransform), typeof(Image), typeof(Button));
        card.transform.SetParent(pParent, false);

        Image plate = card.GetComponent<Image>();
        plate.color = ClanPanelUi.LacquerColor;

        Button button = card.GetComponent<Button>();
        button.targetGraphic = plate;
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.22f, 1.18f, 1.10f, 1f);
        colors.pressedColor = new Color(0.82f, 0.80f, 0.74f, 1f);
        colors.selectedColor = Color.white;
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        button.onClick.AddListener(delegate { OpenTreeWindow(-1L); });

        RectTransform rect = card.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.offsetMin = new Vector2(0f, -(TreeHostHeight - 2f));
        rect.offsetMax = new Vector2(0f, -2f);

        float inner = _panel_width - 16f;

        Text title = ClanPanelUi.Label(card.transform,
            ClanLineageCanvas.L("cn_lineage_chronicle", "宗谱"), 11, TextAnchor.MiddleCenter,
            ClanPanelUi.GoldColor, inner, 18f);
        title.raycastTarget = false;
        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(0f, 1f);
        titleRect.pivot = new Vector2(0f, 1f);
        titleRect.anchoredPosition = new Vector2(8f, -4f);
        titleRect.sizeDelta = new Vector2(inner, 18f);

        ClanPanelUi.Hairline(card.transform, 8f, 25f, inner, ClanPanelUi.RuleColor);

        _card_founder = ClanPanelUi.Label(card.transform, string.Empty, 8, TextAnchor.MiddleLeft,
            ClanPanelUi.MutedColor, inner, 13f);
        _card_founder.name = "cn_chronicle_founder";
        _card_founder.raycastTarget = false;
        PlaceTopLeft(_card_founder.rectTransform, 8f, 28f, inner, 13f);

        _card_span = ClanPanelUi.Label(card.transform, string.Empty, 8, TextAnchor.MiddleLeft,
            ClanPanelUi.MutedColor, inner, 13f);
        _card_span.name = "cn_chronicle_span";
        _card_span.raycastTarget = false;
        PlaceTopLeft(_card_span.rectTransform, 8f, 42f, inner, 13f);

        Text hint = ClanPanelUi.Label(card.transform,
            ClanLineageCanvas.L("cn_lineage_chronicle_hint", "点此展卷 · 整屏宗谱"), 8,
            TextAnchor.MiddleRight, new Color(0.88f, 0.74f, 0.48f, 0.88f), inner, 12f);
        hint.raycastTarget = false;
        PlaceTopLeft(hint.rectTransform, 8f, 57f, inner, 12f);
    }

    private static void PlaceTopLeft(RectTransform pRect, float pX, float pY, float pWidth, float pHeight)
    {
        pRect.anchorMin = new Vector2(0f, 1f);
        pRect.anchorMax = new Vector2(0f, 1f);
        pRect.pivot = new Vector2(0f, 1f);
        pRect.anchoredPosition = new Vector2(pX, -pY);
        pRect.sizeDelta = new Vector2(pWidth, pHeight);
    }

    private static void SetView(bool pTree)
    {
        _show_tree = pTree;

        ApplySwitchLook(_list_button, !pTree);
        ApplySwitchLook(_tree_button, pTree);
        ApplySwitchLook(_clan_tree_button, false);

        if (_list_scroll != null) _list_scroll.gameObject.SetActive(!pTree);
        if (_tree_column != null) _tree_column.gameObject.SetActive(pTree);
        Refresh();
        // 点「世系图」就是要看那张图：直接弹整屏窗口，而不是让人先看见一栏缩略。
        if (pTree && !ClanLineageWindow.IsOpen) OpenTreeWindow(-1L);
    }

    // ------------------------------------------------------------ 数据

    public static void Refresh()
    {
        Clan clan = SelectedMetas.selected_clan;
        if (clan == null || clan.data == null) return;
        if (_content == null) return;

        // 页签的字体/配色每次刷新都对一遍：面板建得早，字体可能后到。
        ApplySwitchLook(_list_button, !_show_tree);
        ApplySwitchLook(_tree_button, _show_tree);
        ApplySwitchLook(_clan_tree_button, false);

        if (_list_scroll != null) _list_scroll.gameObject.SetActive(!_show_tree);
        if (_tree_column != null) _tree_column.gameObject.SetActive(_show_tree);

        if (_show_tree) RenderTree(clan);
        else RenderList(clan);
    }

    private static void RenderList(Clan pClan)
    {
        float width = ListWidth();
        ClanPanelUi.Clear(_list_column);

        List<LeaderEntry> chiefs = pClan.data.past_chiefs;
        if (chiefs == null || chiefs.Count == 0)
        {
            ClanPanelUi.Label(_list_column, ClanLineageCanvas.L("cn_clan_history_empty", "尚无宗子记录"), 9, TextAnchor.MiddleLeft, ClanPanelUi.MutedColor, width, 18f);
            if (_list_scroll != null) _list_scroll.ResetToTop();
            return;
        }

        AddTableHeader(width);

        int current_year = Date.getCurrentYear();
        int founder_generation = GetFounderGeneration(pClan);
        int previous_rank = -1;

        for (int i = 0; i < chiefs.Count; i++)
        {
            LeaderEntry entry = chiefs[i];
            if (entry == null) continue;

            string name = entry.name;
            Actor actor = ClanLineageCanvas.Live(entry.id);
            if (actor != null) name = actor.getName();
            if (string.IsNullOrEmpty(name)) name = "?";

            bool dead = actor == null;
            int start_year = Date.getYear(entry.timestamp_ago);
            int end_year = entry.timestamp_end > entry.timestamp_ago ? Date.getYear(entry.timestamp_end) : current_year;

            int generation = LookupGeneration(pClan, entry.id, actor);
            int generation_rank = generation > 0 && founder_generation > 0
                ? generation - founder_generation + 1
                : 0;

            // 世代称谓自带世数（鼻祖、二世祖…），不再另写「3世」重复一遍。
            // 它单独占第一行右侧一列，与姓名各就各位，长名字不会压到它身上。
            string generation_text = generation_rank > 0 ? GenerationTitle(generation_rank)
                : ClanLineageCanvas.L("cn_clan_history_generation_unknown", "世代未记录");

            // 同代连续继位（兄终弟及）称号会重复，标在第二行，避免看起来像「两个三世祖」的错
            bool same_generation = generation_rank > 0 && generation_rank == previous_rank;
            previous_rank = generation_rank;

            // 在位区间之外直接给年数，不必让人自己减
            int reign_years = end_year - start_year;
            string period = string.Format(ClanLineageCanvas.L("cn_clan_history_years", "{0} 年"),
                ClanPanelUi.Years(start_year, end_year));
            period += " · " + (reign_years > 0
                ? string.Format(ClanLineageCanvas.L("cn_clan_history_reign", "在位 {0} 年"), reign_years)
                : ClanLineageCanvas.L("cn_clan_history_same_year", "当年更替"));
            // 窄窗里第二行本就放不下更多字，同代标记只在宽度够时追加；代际列重复本身就是提示。
            if (same_generation && width >= 220f)
            {
                period += " · " + ClanLineageCanvas.L("cn_clan_history_same_generation", "同代继任");
            }

            string left = (i + 1) + ". " + (dead ? "† " : string.Empty) + name;

            // 关系词在交接那一刻存进 DataS；旧档没有这条流水，第一行的语义仍然是「首任」。
            // 但 past_chiefs 满 30 条会丢掉最早一条，那时第一行已不是首任，不能硬标。
            string relation_text = LookupRelation(pClan, entry.id);
            if (string.IsNullOrEmpty(relation_text))
            {
                relation_text = i == 0 && chiefs.Count < 30
                    ? ClanLineageCanvas.L("cn_clan_history_relation_first", "首任")
                    : UnknownRelation();
            }

            AddChiefRow(width, i, entry.id, left, relation_text, generation_text, period);
        }

        if (_list_scroll != null) _list_scroll.ResetToTop();
        RectTransform list_rect = _list_column as RectTransform;
        if (list_rect != null) LayoutRebuilder.ForceRebuildLayoutImmediate(list_rect);
    }

    /// <summary>
    /// 表头。原版统计页没有表头，这里用更小的字号与暗淡色，避免喧宾夺主。
    /// </summary>
    private static void AddTableHeader(float pWidth)
    {
        GameObject row = new GameObject("cn_list_header", typeof(RectTransform), typeof(LayoutElement));
        row.transform.SetParent(_list_column, false);

        RectTransform rect = row.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.sizeDelta = new Vector2(pWidth, 14f);

        LayoutElement row_layout = row.GetComponent<LayoutElement>();
        row_layout.preferredWidth = pWidth;
        row_layout.preferredHeight = 14f;
        row_layout.minHeight = 14f;

        // 三列的边界跟着行一起算，表头与行永远对齐：右缘停在定位键左边，
        // 「代际」贴右、「与前任关系」居中，剩下全部给姓名。
        float text_right, name_width, relation_x, relation_width, generation_x, generation_width;
        ColumnLayout(pWidth, out text_right, out name_width, out relation_x, out relation_width,
            out generation_x, out generation_width);

        ClanPanelUi.AnchoredText(row.transform, ClanLineageCanvas.L("cn_clan_history_chief_header", "宗子"), 8,
            TextAnchor.MiddleLeft, ClanPanelUi.MutedColor, 2f, -1f, name_width, 12f);
        ClanPanelUi.AnchoredText(row.transform, ClanLineageCanvas.L("cn_clan_history_relation_header", "与前任关系"), 8,
            TextAnchor.MiddleCenter, ClanPanelUi.MutedColor, relation_x, -1f, relation_width, 12f);
        ClanPanelUi.AnchoredText(row.transform, ClanLineageCanvas.L("cn_clan_history_generation_header", "代际"), 8,
            TextAnchor.MiddleRight, ClanPanelUi.MutedColor, generation_x, -1f, generation_width, 12f);
    }

    /// <summary>
    /// 历代表的列边界。表头与每一行共用这一套算法，右缘才永远停在定位键左边。
    /// 先给「代际」「与前任关系」定宽，剩下的才是姓名列：姓名可以截断，
    /// 关系词与世数不能，所以窄窗里优先保这两列，别把姓名挤没。
    /// </summary>
    private static void ColumnLayout(float pWidth, out float pTextRight, out float pNameWidth,
                                     out float pRelationX, out float pRelationWidth,
                                     out float pGenerationX, out float pGenerationWidth)
    {
        pTextRight = Mathf.Max(40f, pWidth - LocateSize - 4f);
        pGenerationWidth = Mathf.Min(GenColumnWidth, pTextRight * 0.34f);
        pRelationWidth = Mathf.Min(RelationColumnWidth, pTextRight * 0.30f);
        pGenerationX = pTextRight - pGenerationWidth;
        pRelationX = pGenerationX - pRelationWidth - 2f;
        pNameWidth = Mathf.Max(30f, pRelationX - 4f);
    }

    /// <summary>列表可用宽度。行宽跟着滚动内容走，右缘才不会被遮罩切掉。</summary>
    private static float ListWidth()
    {
        float width = _list_scroll != null ? _list_scroll.ListWidth : _panel_width;
        return Mathf.Max(80f, width);
    }

    /// <summary>
    /// 一行宗子：第一行三列「序号 + 姓名 / 与前任关系 / 代际」，第二行年份与在位。
    ///
    /// 上一版用原版 KeyValueField，右值列窄而文本长，会横向溢出压到姓名上
    /// （「房第8世」那种糊在一起就是这么来的）。现在三列各自定宽、表头与行共用
    /// 同一套 ColumnLayout，姓名列可截断，关系词与世数不缩，互不可能重叠。
    /// </summary>
    private static void AddChiefRow(float pWidth, int pIndex, long pActorId, string pLeft,
                                    string pRelation, string pGeneration, string pPeriod)
    {
        GameObject row = new GameObject("cn_chief_row", typeof(RectTransform), typeof(Image),
            typeof(LayoutElement));
        row.transform.SetParent(_list_column, false);

        RectTransform rect = row.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.sizeDelta = new Vector2(pWidth, ChiefRowHeight);

        Image background = row.GetComponent<Image>();
        background.color = pIndex % 2 == 0 ? RowBandColor : new Color(0f, 0f, 0f, 0f);
        background.raycastTarget = false;

        LayoutElement layout = row.GetComponent<LayoutElement>();
        layout.preferredWidth = pWidth;
        layout.preferredHeight = ChiefRowHeight;
        layout.minHeight = ChiefRowHeight;

        float text_right, name_width, relation_x, relation_width, generation_x, generation_width;
        ColumnLayout(pWidth, out text_right, out name_width, out relation_x, out relation_width,
            out generation_x, out generation_width);

        Text name_text = ClanPanelUi.AnchoredText(row.transform, pLeft, 9, TextAnchor.MiddleLeft,
            ClanPanelUi.TextColor, 2f, -1f, name_width, 14f);
        // 关系词居中对齐：两三个字的词靠左会显得跟姓名黏在一起
        ClanPanelUi.AnchoredText(row.transform, pRelation, 8, TextAnchor.MiddleCenter, ClanPanelUi.MutedColor,
            relation_x, -1f, relation_width, 14f);
        ClanPanelUi.AnchoredText(row.transform, pGeneration, 8, TextAnchor.MiddleRight, ClanPanelUi.MutedColor,
            generation_x, -1f, generation_width, 14f);
        ClanPanelUi.AnchoredText(row.transform, pPeriod, 8, TextAnchor.MiddleLeft, ClanPanelUi.MutedColor,
            2f, -15f, Mathf.Max(40f, text_right - 2f), 12f);

        Button button = name_text.gameObject.AddComponent<Button>();
        button.targetGraphic = name_text;
        button.transition = Selectable.Transition.None;
        name_text.raycastTarget = true;
        button.onClick.AddListener(new UnityAction(delegate { OpenActor(pActorId); }));

        MakeLocateButton(row.transform, pActorId);
    }

    /// <summary>
    /// 定位键：原版城市窗口左下角那枚「红色图钉」，就是 ui/Icons/iconGPS。
    /// 0.51.2 解包核对过：iconCity 是白底人物半身像、iconCitySelect 是棕屋顶小镇，
    /// 只有 iconGPS 是红圆头 + 白底座的图钉。
    ///
    /// 钮底**全透明**：用户只要那枚图钉，不要红色按钮底，也不要深色小方块——方块会把
    /// 那一格从面板上抠出来。这里只留一个透明的 Image 用来接点击（Image 的命中判定按矩形，
    /// 不看 alpha），反馈改由 ColorTint 染在图钉自己身上（targetGraphic = 图钉）。
    /// </summary>
    private static void MakeLocateButton(Transform pParent, long pActorId)
    {
        GameObject button_object = new GameObject("cn_chief_locate",
            typeof(RectTransform), typeof(Image), typeof(Button));
        button_object.transform.SetParent(pParent, false);

        RectTransform rect = button_object.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(1f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(1f, 1f);
        rect.anchoredPosition = new Vector2(-1f, -(ChiefRowHeight - LocateSize) * 0.5f);
        rect.sizeDelta = new Vector2(LocateSize, LocateSize);

        Image background = button_object.GetComponent<Image>();
        background.color = new Color(1f, 1f, 1f, 0f);   // 全透明：只留图钉，底色与面板同色
        background.raycastTarget = true;

        Button button = button_object.GetComponent<Button>();
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.18f, 1.18f, 1.18f, 1f);
        colors.pressedColor = new Color(0.76f, 0.76f, 0.76f, 1f);
        colors.selectedColor = Color.white;
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        button.onClick.AddListener(new UnityAction(delegate { LocateMember(pActorId); }));

        GameObject icon_object = new GameObject("cn_locate_icon", typeof(RectTransform), typeof(Image));
        icon_object.transform.SetParent(button_object.transform, false);

        RectTransform icon_rect = icon_object.GetComponent<RectTransform>();
        icon_rect.anchorMin = Vector2.zero;
        icon_rect.anchorMax = Vector2.one;
        float bleed = (LocateIconSize - LocateSize) * 0.5f;   // 22px 钮画 24px 图：留给图钉自带的边距
        icon_rect.offsetMin = new Vector2(-bleed, -bleed);
        icon_rect.offsetMax = new Vector2(bleed, bleed);

        Image icon = icon_object.GetComponent<Image>();
        icon.sprite = SpriteTextureLoader.getSprite("ui/Icons/iconGPS");
        if (icon.sprite == null) icon.sprite = SpriteTextureLoader.getSprite("ui/Icons/iconCitySelect");
        if (icon.sprite == null) icon.sprite = SpriteTextureLoader.getSprite("ui/Icons/iconArrowDestination");
        icon.raycastTarget = false;
        icon.preserveAspect = true;

        // 悬停高亮只染图钉（底色是透明的，染它等于什么都没染）
        button.targetGraphic = icon;
    }

    private static void OpenActor(long pId)
    {
        Actor actor = ClanLineageCanvas.Live(pId);
        if (actor == null) return;

        SelectedUnit.clear();
        SelectedUnit.select(actor, true);
        ScrollWindow.showWindow("unit");
    }

    private static int GetFounderGeneration(Clan pClan)
    {
        pClan.data.get(DataS.founder_generation, out int generation, 0);
        if (generation > 0) return generation;

        KinNode founder;
        return LineageLedger.Graph.TryGet(pClan.data.founder_actor_id, out founder)
            ? founder.generation : 0;
    }

    private static int LookupGeneration(Clan pClan, long pId, Actor pActor)
    {
        pClan.data.get(DataS.chief_generations, out string raw, string.Empty);
        if (!string.IsNullOrEmpty(raw))
        {
            string prefix = pId + ":";
            string[] parts = raw.Split(';');
            foreach (string part in parts)
            {
                if (!part.StartsWith(prefix, StringComparison.Ordinal)) continue;

                int value;
                if (int.TryParse(part.Substring(prefix.Length), out value)) return value;
            }
        }

        if (pActor != null && !pActor.isRekt() && pActor.data != null) return pActor.data.generation;
        KinNode node;
        return LineageLedger.Graph.TryGet(pId, out node) ? node.generation : 0;
    }

    /// <summary>
    /// 从宗子关系流水里取「这位宗子与前一位的关系」。查不到就返回空串，由调用方
    /// 换成破折号——不猜、也不拿现任的关系去顶替：人一旦销毁，关系就补算不出来了。
    /// </summary>
    private static string LookupRelation(Clan pClan, long pId)
    {
        if (pClan == null || pClan.data == null) return string.Empty;

        pClan.data.get(DataS.chief_relations, out string raw, string.Empty);
        if (string.IsNullOrEmpty(raw)) return string.Empty;

        string prefix = pId + ":";
        string[] parts = raw.Split(';');
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            if (string.IsNullOrEmpty(part)) continue;
            if (!part.StartsWith(prefix, StringComparison.Ordinal)) continue;

            string term = part.Substring(prefix.Length);
            if (!string.IsNullOrEmpty(term)) return term;
        }

        return string.Empty;
    }

    /// <summary>关系未记录时的占位：破折号，比「未知」更像「这里本该有字」。</summary>
    private static string UnknownRelation()
    {
        return ClanLineageCanvas.L("cn_clan_history_relation_unknown", "—");
    }

    // ------------------------------------------------------------ 世系图

    private static void RenderTree(Clan pClan)
    {
        if (_tree_column == null) return;

        if (_card_founder != null)
        {
            string founder = pClan.data == null ? null : pClan.data.founder_actor_name;
            _card_founder.text = ClanLineageCanvas.L("cn_clan_history_founder", "始祖") + " · " +
                (string.IsNullOrEmpty(founder) ? "—" : founder);
        }

        if (_card_span != null)
        {
            int count = pClan.units == null ? 0 : pClan.units.Count;
            int founderGeneration = GetFounderGeneration(pClan);
            int deepest = 0;
            if (pClan.units != null)
            {
                foreach (Actor unit in pClan.units)
                {
                    if (unit == null || unit.data == null) continue;
                    int generation = unit.data.generation - founderGeneration + 1;
                    if (generation > deepest) deepest = generation;
                }
            }
            _card_span.text = string.Format(
                ClanLineageCanvas.L("cn_lineage_card_summary", "已记录 {0} 人 · 传 {1} 世"),
                count, Mathf.Max(1, deepest));
        }
    }

    /// <summary>打开整屏大宗小宗页；pWindow 用于统计行入口，未传则用当前世系页窗口。</summary>
    public static void OpenClanTreeWindow(ClanWindow pWindow = null)
    {
        if (pWindow != null) _window = pWindow;
        Clan clan = SelectedMetas.selected_clan;
        if (clan == null || clan.data == null || _window == null) return;
        ClanTreeWindow.Open(clan, _window.transform);
    }

    /// <summary>打开整屏世系图。pFocusId &gt;= 0 时直接定位到该人物。</summary>
    private static void OpenTreeWindow(long pFocusId)
    {
        Clan clan = SelectedMetas.selected_clan;
        if (clan == null || clan.data == null || _window == null) return;
        ClanLineageWindow.Open(clan, _window.transform, OpenActor, pFocusId);
    }

    /// <summary>
    /// 当前氏族窗口的成员入口可调用此方法；先打开氏族窗口并设置 selected_clan。
    /// 切至世系图并定位；关系未记录时由画布保留人物信息并解释原因。
    /// 返回 false 表示窗口未就绪或人物不在始祖后代图中。
    /// </summary>
    public static bool LocateMember(long pActorId)
    {
        Clan clan = SelectedMetas.selected_clan;
        if (pActorId < 0L || clan == null || clan.data == null || _window == null) return false;
        if (_content == null || _tab == null) Ensure(_window);
        if (_content == null || _tab == null || _tree_column == null) return false;

        ScrollWindow scroll = _window.GetComponentInParent<ScrollWindow>();
        if (scroll == null || scroll.tabs == null) return false;
        scroll.tabs.showTab(_tab);
        _show_tree = true;
        ApplySwitchLook(_list_button, false);
        ApplySwitchLook(_tree_button, true);
        if (_list_scroll != null) _list_scroll.gameObject.SetActive(false);
        if (_tree_column != null) _tree_column.gameObject.SetActive(true);
        RenderTree(clan);

        // 定位不再落在窗口里那一栏，而是打开整屏世系图并把人放到中心。
        OpenTreeWindow(pActorId);
        return true;
    }

    /// <summary>相对本族始祖的世数，只描述代际，不把历任宗子一律称作祖先。</summary>
    private static string GenerationTitle(int pGeneration)
    {
        if (pGeneration <= 0) return string.Empty;
        if (pGeneration == 1) return ClanLineageCanvas.L("cn_clan_history_founder", "始祖");
        return string.Format(ClanLineageCanvas.L("cn_clan_history_generation", "第 {0} 世"), pGeneration);
    }

}