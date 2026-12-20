using System;
using System.Collections;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.naming;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using NeoModLoader.General.UI.Prefabs;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>氏族原窗共用一个侧签，就近切换宗支关系与概况详情。</summary>
internal static partial class ClanHistoryTab
{
    private const string TabName = "cn_clan_history_tab";
    private const string ContentName = "cn_clan_history_content";

    private const float PanelWidth = 268f;
    // 顶部宗谱入口展开整屏世系图。
    private const float CardHeight = 50f;
    // 沿用原双列统计，背景由原窗承托。
    // 人口与官职只读实际族籍事实，不把始祖血缘闭包当本族人数。
    private const float StatTop = 54f;
    private const float StatRowHeight = 18f;
    private const int StatCount = 15;
    private const int FoundingStatIndex = 2;
    private const int EthosStatIndex = 12;
    private const int GenerationStatIndex = 13;
    private const int CityStatIndex = 14;
    private const float TreeHostHeight = StatTop + StatRowHeight * StatCount + 8f;

    // 横签、下方间距和根布局上下内边距。
    private const float ListReserved = UiPalette.TabRowHeight + 8f;

    private static WindowMetaTab _tab;
    private static GameObject _branchPage;
    private static Button _branchButton;
    private static readonly Text[] _stat_values = new Text[StatCount];
    private static GameObject _ethos_stat_row;
    private static ClanWindow _window;
    private static GameObject _content;

    private static Transform _list_column;
    private static ClanScrollList _list_scroll;
    private static ClanScrollList _tree_scroll;
    private static Transform _tree_column;
    private static float _tree_width = PanelWidth;
    private static Button _list_button;
    private static Button _tree_button;
    private static ClanScrollList _relations;
    private static Button _splitsButton, _marriagesButton;
    private static Transform _mainTabs, _detailTabs;
    private static Button _officersButton, _peeragesButton;
    private enum Page { Chiefs, Lineage, Branch, Marriages, Officers, Peerages }
    private static Page _page;
    private static Clan _shownClan;
    private static bool _retrying;
    private static float _panel_width = PanelWidth;

    // ------------------------------------------------------------ 注入

    public static void Ensure(ClanWindow pWindow)
    {
        if (pWindow == null) return;

        ScrollWindow scroll = pWindow.GetComponentInParent<ScrollWindow>();
        if (scroll == null || scroll.tabs == null) return;

        _window = pWindow;

        WindowMetaTab existing = LineageTabKit.FindTab(scroll.tabs, TabName);
        if (existing != null)
        {
            if (_tab != existing || _content == null) BindExisting(existing);
            LineageTabKit.RevealTab(existing);
            if (_list_scroll != null) _list_scroll.SetSource(scroll.transform_viewport, ListReserved);
            if (_tree_scroll != null) _tree_scroll.SetSource(scroll.transform_viewport, ListReserved);
            if (_relations != null) _relations.SetSource(scroll.transform_viewport, ListReserved + 26f);
            if (_content != null && _content.activeInHierarchy && _shownClan != SelectedMetas.selected_clan)
                SetView(Page.Lineage);
            return;
        }
        WindowMetaTab template = LineageTabKit.FindTemplate(scroll.tabs, TabName);
        if (template == null || !LineageTabKit.HasUsableRect(template.transform as RectTransform))
        {
            StartRetry(pWindow);
            return;
        }
        _tab = LineageTabKit.CreateContentTab(scroll, TabName, "ui/Icons/iconBooks");
        if (_tab == null) return;
        Transform parent = template.tab_elements?.Count > 0 && template.tab_elements[0] != null
            ? template.tab_elements[0].parent : scroll.transform_content;
        _content = BuildContent(parent, scroll.transform_viewport);
        _content.SetActive(false);
        _tab.tab_elements.Add(_content.transform);
        _tab.tab_action.AddListener(current =>
        {
            scroll.tabs.showTab(current);
            SetView(Page.Lineage);
        });
        LineageTabKit.RefillTabs(scroll.tabs);
    }

    private static void OpenPage(ClanWindow window, Page page)
    {
        if (window == null) return;
        Ensure(window);
        var scroll = window.GetComponentInParent<ScrollWindow>();
        if (_tab == null || scroll?.tabs == null || _tab.transform.parent != scroll.tabs.transform) return;
        scroll.tabs.showTab(_tab);
        SetView(page);
    }

    private static GameObject BuildBranchPage(Transform parent, RectTransform viewport, ClanWindow window)
    {
        float width = _panel_width;
        float height = Mathf.Max(150f, viewport.rect.height - ListReserved);
        GameObject page = new GameObject("cn_clan_branch_content", typeof(RectTransform));
        page.transform.SetParent(parent, false);
        UiKit.TopLeft((RectTransform)page.transform, 0f, 0f, width, height);
        float step = (width - 6f) / 3f;
        _splitsButton = BuildSubTab(page.transform, "cn_branch_splits", UiKit.Localize("cn_clan_index_peer_branch", "分家"),
            0, () => SetView(Page.Branch), 1f, 2f, step, UiPalette.TabHeight);
        _marriagesButton = BuildSubTab(page.transform, "cn_branch_marriages", UiKit.Localize("cn_clan_history_relations", "姻亲"),
            1, () => SetView(Page.Marriages), 1f, 2f, step, UiPalette.TabHeight);
        BuildSubTab(page.transform, "cn_clan_branch_open_tree", UiKit.Localize("cn_clan_tree_tab", "大宗小宗") + " ↗",
            2, () => OpenClanTreeWindow(window), 1f, 2f, step, UiPalette.TabHeight);
        _relations = ClanScrollList.Create(page.transform, viewport, width, ListReserved + 26f, 2f, "cn_branch_relations");
        ((RectTransform)_relations.transform).anchoredPosition = new Vector2(0f, -26f);
        return page;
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

    private static void BindExisting(WindowMetaTab pTab)
    {
        _tab = pTab;
        _content = pTab.tab_elements != null && pTab.tab_elements.Count > 0
            ? pTab.tab_elements[0].gameObject
            : null;
        if (_content == null) return;

        Transform list_host = _content.transform.Find("cn_scroll_list");
        _list_scroll = list_host == null ? null : list_host.GetComponent<ClanScrollList>();
        ApplyScrollWell(_list_scroll);
        _list_column = _list_scroll != null ? _list_scroll.content : _content.transform.Find("cn_history_list");
        Transform tree_host = _content.transform.Find("cn_tree_scroll");
        _tree_scroll = tree_host == null ? null : tree_host.GetComponent<ClanScrollList>();
        _tree_column = _tree_scroll == null ? _content.transform.Find("cn_tree_host")
            : _tree_scroll.content.Find("cn_tree_host");
        _tree_width = _tree_scroll == null ? _panel_width : Mathf.Max(60f, _tree_scroll.ListWidth - 4f);
        Transform stats = _tree_column == null ? null : _tree_column.Find("cn_chronicle_stats");
        Text[] stat_texts = stats == null ? null : stats.GetComponentsInChildren<Text>(true);
        for (int i = 0; i < StatCount; i++)
        {
            _stat_values[i] = null;
            if (stat_texts == null) continue;
            string stat_name = "cn_chronicle_stat_" + i;
            for (int t = 0; t < stat_texts.Length; t++)
            {
                if (stat_texts[t] != null && stat_texts[t].name == stat_name)
                {
                    _stat_values[i] = stat_texts[t];
                    break;
                }
            }
        }
        Transform ethos_row = stats == null ? null : stats.Find("cn_chronicle_stat_row_" + EthosStatIndex);
        _ethos_stat_row = ethos_row == null ? null : ethos_row.gameObject;
        Transform switches = _content.transform.Find("cn_switch_row");
        if (switches != null) ApplySwitchTrack(switches.gameObject);
        Transform list_button = switches == null ? null : switches.Find("cn_history_list_button");
        Transform tree_button = switches == null ? null : switches.Find("cn_history_tree_button");
        _list_button = list_button == null ? null : list_button.GetComponent<Button>();
        _tree_button = tree_button == null ? null : tree_button.GetComponent<Button>();
        _branchPage = _content.transform.Find("cn_clan_branch_content").gameObject;
        _relations = _branchPage.transform.Find("cn_branch_relations").GetComponent<ClanScrollList>();
        _branchButton = switches.Find("cn_branch_button").GetComponent<Button>();
        _splitsButton = _branchPage.transform.Find("cn_branch_splits").GetComponent<Button>();
        _marriagesButton = _branchPage.transform.Find("cn_branch_marriages").GetComponent<Button>();
        _mainTabs = switches;
        _detailTabs = _content.transform.Find("cn_clan_details_switch");
        _officersButton = _detailTabs.Find("cn_clan_officers").GetComponent<Button>();
        _peeragesButton = _detailTabs.Find("cn_clan_peerages").GetComponent<Button>();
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
        UiKit.AnchorTopLeft(rect);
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

        // 世系切换条：L-2 深凹石轨 + 选中态 L+1 凸起暖金钮；严格绝对定位，不进 HorizontalLayoutGroup（D35）。
        RectTransform switch_row = UiTabs.CreateRow(root.transform, "cn_switch_row", _panel_width);
        ApplySwitchTrack(switch_row.gameObject);

        const float trackPad = 2f;
        const float tabGap = 2f;
        float tab_width = Mathf.Floor((_panel_width - trackPad * 2f - tabGap * 3f) / 4f);
        float tab_height = Mathf.Max(18f, UiPalette.TabRowHeight - trackPad * 2f);
        Button Tab(string name, string key, string label, Page page) => BuildSubTab(switch_row, name,
            UiKit.Localize(key, label), (int)page, () => SetView(page), trackPad, tabGap, tab_width, tab_height);
        BuildSubTab(switch_row, "cn_chronicle_button", UiKit.Localize("cn_clan_chronicle_tab_name", "族史") + " ↗",
            3, () => ClanChronicleTab.Open(_window), trackPad, tabGap, tab_width, tab_height);
        _list_button = Tab("cn_history_list_button", "cn_clan_history_chiefs", "历代宗子", Page.Chiefs);
        _tree_button = Tab("cn_history_tree_button", "cn_clan_history_tree", "世系图", Page.Lineage);
        _branchButton = Tab("cn_branch_button", "cn_clan_branch_tab_name", "宗支", Page.Branch);
        _mainTabs = switch_row;
        BuildDetailTabs(root.transform);
        _branchPage = BuildBranchPage(root.transform, pWindowViewport, _window);
        _branchPage.SetActive(false);
        // 列表自己带滚动并套 L-1 内凹暗石槽：原版窗口撑不开内容区，行多了会画到窗口外面且拖不动。
        _list_scroll = ClanScrollList.Create(root.transform, pWindowViewport, _panel_width,
            ListReserved, 0f, "cn_scroll_list");
        ApplyScrollWell(_list_scroll);
        _list_column = _list_scroll.content;

        // 这一栏只留一个入口：真正的世系图是占满屏幕的独立窗口（ClanLineageWindow）。
        // 以前把画布塞进这 300px 的栏里，光工具栏就吃掉一半，图还是一条色带。
        _tree_scroll = ClanScrollList.Create(root.transform, pWindowViewport, _panel_width,
            ListReserved, 0f, "cn_tree_scroll");
        _tree_width = Mathf.Max(60f, _tree_scroll.ListWidth - 4f);
        GameObject tree_host = new GameObject("cn_tree_host", typeof(RectTransform));
        tree_host.transform.SetParent(_tree_scroll.content, false);
        RectTransform tree_rect = tree_host.GetComponent<RectTransform>();
        UiKit.AnchorTopLeft(tree_rect);
        tree_rect.sizeDelta = new Vector2(_tree_width, TreeHostHeight);
        LayoutElement tree_layout = tree_host.AddComponent<LayoutElement>();
        tree_layout.preferredHeight = TreeHostHeight;
        tree_layout.minHeight = TreeHostHeight;
        _tree_column = tree_host.transform;
        BuildChronicleCard(tree_host.transform);
        BuildChronicleStats(tree_host.transform);
        _list_scroll.gameObject.SetActive(false);
        _tree_scroll.gameObject.SetActive(false);

        return root;
    }

    private static void BuildChronicleCard(Transform pParent)
    {
        GameObject card = new GameObject("cn_chronicle_card", typeof(RectTransform), typeof(Image), typeof(Button));
        card.transform.SetParent(pParent, false);

        Image plate = card.GetComponent<Image>();
        plate.sprite = UiChrome.RaisedPlinth();
        plate.type = Image.Type.Sliced;
        plate.color = UiPalette.TabletFounder;

        Button button = card.GetComponent<Button>();
        button.targetGraphic = plate;
        button.transition = Selectable.Transition.ColorTint;
        button.colors = UiPalette.StoneTint();
        button.onClick.AddListener(delegate { OpenTreeWindow(-1L); });

        RectTransform rect = card.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.offsetMin = new Vector2(0f, -CardHeight);
        rect.offsetMax = new Vector2(0f, -2f);

        float cardHeight = CardHeight - 2f;
        UiKit.Hairline(card.transform, 1f, 1f, Mathf.Max(4f, _tree_width - 2f), UiPalette.BronzeHi);
        UiKit.VLine(card.transform, 0f, 1f, Mathf.Max(4f, cardHeight - 4f), UiPalette.BronzeDim);
        UiKit.VLine(card.transform, _tree_width - 1f, 1f, Mathf.Max(4f, cardHeight - 4f), UiPalette.BronzeDim);

        float inner = _tree_width - 16f;

        Text title = UiKit.TextAt(card.transform,
            UiKit.Localize("cn_lineage_chronicle", "宗谱"), UiPalette.BodySize, TextAnchor.MiddleCenter,
            UiPalette.SlabGold, 8f, 4f, inner, 18f, UiFontRole.Title);
        title.supportRichText = false;
        title.raycastTarget = false;

        UiKit.Hairline(card.transform, 10f, 24f, Mathf.Max(8f, inner - 4f), UiPalette.Bronze);

        Text hint = UiKit.TextAt(card.transform,
            UiKit.Localize("cn_lineage_chronicle_hint", "点此展卷 · 整屏宗谱") + " ↗", UiPalette.DetailSize,
            TextAnchor.MiddleRight, UiPalette.Hint, 8f, 28f, inner, 14f, UiFontRole.Body);
        hint.supportRichText = false;
        hint.raycastTarget = false;
    }

    private static void BuildChronicleStats(Transform pParent)
    {
        float statsHeight = StatRowHeight * StatCount + 4f;
        GameObject block = new GameObject("cn_chronicle_stats", typeof(RectTransform), typeof(Image));
        block.transform.SetParent(pParent, false);
        RectTransform rect = block.transform as RectTransform;
        UiKit.TopLeft(rect, 0f, StatTop, _tree_width, statsHeight);

        Image frame = block.GetComponent<Image>();
        frame.sprite = UiChrome.RecessWell(false);
        frame.type = Image.Type.Sliced;
        frame.color = Color.white;
        frame.raycastTarget = false;

        float rowWidth = Mathf.Max(60f, _tree_width - 4f);
        float label_width = Mathf.Clamp(rowWidth * 0.42f, 52f, 86f);
        for (int i = 0; i < StatCount; i++)
        {
            int position = i == CityStatIndex ? 3 : i >= 3 ? i + 1 : i;
            bool isGeneration = i == GenerationStatIndex;
            bool isEthos = i == EthosStatIndex;
            GameObject row = new GameObject("cn_chronicle_stat_row_" + i, typeof(RectTransform), typeof(Image));
            row.transform.SetParent(block.transform, false);
            RectTransform row_rect = row.transform as RectTransform;
            UiKit.TopLeft(row_rect, 2f, 2f + position * StatRowHeight, rowWidth, StatRowHeight);

            Image background = row.GetComponent<Image>();
            background.color = position % 2 == 0 ? UiPalette.SlabRowOdd : UiPalette.SlabRowEven;
            background.raycastTarget = isGeneration || isEthos;

            Text keyText = UiKit.TextAt(row.transform, ChronicleStatLabel(i), UiPalette.DetailSize,
                TextAnchor.MiddleLeft, UiPalette.SlabInkMuted, 6f, 0f, label_width, StatRowHeight, UiFontRole.Body);
            keyText.supportRichText = false;
            keyText.raycastTarget = false;

            float value_x = 6f + label_width;
            Text value = UiKit.TextAt(row.transform, string.Empty, UiPalette.DetailSize,
                TextAnchor.MiddleRight, isGeneration ? UiPalette.SlabGold : UiPalette.SlabInk, value_x, 0f,
                Mathf.Max(30f, rowWidth - value_x - 6f), StatRowHeight, UiFontRole.Title);
            value.name = "cn_chronicle_stat_" + i;
            value.horizontalOverflow = HorizontalWrapMode.Wrap;
            value.verticalOverflow = VerticalWrapMode.Truncate;
            value.supportRichText = false;
            value.raycastTarget = false;
            _stat_values[i] = value;

            if (isEthos)
            {
                _ethos_stat_row = row;
                UiHover.Attach(background, background.color, UiPalette.SlabRowHover);
                UiRowTip.Attach(row, ClanEthosUi.LabelText(), ClanEthosUi.UnformedHintText());
            }

            // 「字辈」整行可点：暖金值 + 左侧古铜标 + 悬停说明，直达 GenerationTableWindow。
            if (isGeneration)
            {
                UiKit.VLine(row.transform, 0f, 1f, StatRowHeight - 2f, UiPalette.Bronze);
                UiKit.VLine(row.transform, 1f, 1f, StatRowHeight - 2f, UiPalette.BronzeDim);
                UiHover.Attach(background, background.color, UiPalette.SlabRowHover);
                UiRowTip.Attach(row, UiKit.Localize("cn_clan_stat_generation", "字辈"),
                    UiKit.Localize("cn_clan_stat_generation_tip", "点击打开字辈表 · 查看或自定义本族字辈诗"));
                Button button = row.AddComponent<Button>();
                button.targetGraphic = background;
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(OpenGenerationTable);
            }

            if (position < StatCount - 1)
                UiKit.Hairline(block.transform, 2f, 2f + (position + 1) * StatRowHeight - 1f,
                    rowWidth, UiPalette.EdgeDark);
        }
    }

    private static string ChronicleStatLabel(int pIndex)
    {
        switch (pIndex)
        {
            case 0: return UiKit.Localize("cn_clan_index_founder", "始祖");
            case 1: return UiKit.Localize("cn_clan_stat_founded", "立族");
            case FoundingStatIndex: return UiKit.Localize("cn_clan_stat_founding_cause", "立族缘由");
            case CityStatIndex: return UiKit.Localize("cn_clan_stat_founding_city", "立族地");
            case 3: return UiKit.Localize("cn_clan_stat_generations", "传世");
            case 4: return UiKit.Localize("cn_clan_stat_total", "历史族人总计");
            case 5: return UiKit.Localize("cn_clan_stat_living", "现存族人");
            case 6: return UiKit.Localize("cn_clan_stat_kings", "历任国君");
            case 7: return UiKit.Localize("cn_clan_stat_emperors", "历任皇帝");
            case 8: return UiKit.Localize("cn_clan_stat_lords", "历任太守");
            case 9: return UiKit.Localize("cn_clan_stat_generals", "历任都尉");
            case 10: return UiKit.Localize("cn_clan_stat_duration", "存续时间");
            case 11: return UiKit.Localize("cn_clan_stat_pedigree", "门第最高");
            case EthosStatIndex: return ClanEthosUi.LabelText();
            default: return UiKit.Localize("cn_clan_stat_generation", "字辈");
        }
    }

    private static void ApplySwitchTrack(GameObject pSwitchRow)
    {
        if (pSwitchRow == null) return;
        Image track = pSwitchRow.GetComponent<Image>();
        if (track == null) track = pSwitchRow.AddComponent<Image>();
        track.sprite = UiChrome.RecessWell(true);
        track.type = Image.Type.Sliced;
        track.color = Color.white;
        track.raycastTarget = false;
    }

    private static void ApplyScrollWell(ClanScrollList pList)
    {
        if (pList == null) return;
        Image well = pList.GetComponent<Image>();
        if (well == null) well = pList.gameObject.AddComponent<Image>();
        well.sprite = UiChrome.RecessWell(false);
        well.type = Image.Type.Sliced;
        well.color = Color.white;
        well.raycastTarget = false;
    }

    private static Button BuildSubTab(Transform pRow, string pName, string pText, int pIndex, UnityAction pAction,
                                      float pPad, float pGap, float pWidth, float pHeight)
    {
        GameObject go = new GameObject(pName, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(pRow, false);

        RectTransform rect = go.transform as RectTransform;
        UiKit.TopLeft(rect, pPad + pIndex * (pWidth + pGap), pPad, pWidth, pHeight);

        Image plate = go.GetComponent<Image>();
        plate.color = UiPalette.Transparent;

        Button button = go.GetComponent<Button>();
        button.targetGraphic = plate;
        button.transition = Selectable.Transition.ColorTint;
        button.colors = UiPalette.StoneTint();
        if (pAction != null) button.onClick.AddListener(pAction);

        Image topLip = UiKit.Hairline(go.transform, 1f, 1f, Mathf.Max(0f, pWidth - 2f), UiPalette.BronzeHi);
        topLip.name = "cn_tab_top_lip";
        topLip.enabled = false;

        Image rule = UiKit.Hairline(go.transform, 1f, pHeight - 2f, Mathf.Max(0f, pWidth - 2f), UiPalette.Transparent);
        rule.name = "cn_tab_rule";
        rule.rectTransform.sizeDelta = new Vector2(Mathf.Max(0f, pWidth - 2f), 2f);

        float textH = Mathf.Max(pHeight - 2f, Mathf.Ceil(UiPalette.DetailSize * 1.5f));
        Text label = UiKit.TextAt(go.transform, pText, UiPalette.DetailSize, TextAnchor.MiddleCenter,
            UiPalette.SlabInkMuted, 0f, (pHeight - textH) * 0.5f, pWidth, textH, UiFontRole.Body);
        label.name = "cn_tab_label";
        label.raycastTarget = false;
        label.resizeTextForBestFit = false;
        label.supportRichText = false;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Truncate;

        ApplySubTabLook(button, false);
        return button;
    }

    private static void ApplySubTabLook(Button pButton, bool pActive)
    {
        if (pButton == null) return;

        Image plate = pButton.targetGraphic as Image;
        if (plate != null)
        {
            plate.sprite = pActive ? UiChrome.RaisedPlinth() : null;
            plate.type = pActive ? Image.Type.Sliced : Image.Type.Simple;
            plate.color = pActive ? UiPalette.SlabButtonGold : UiPalette.Transparent;
        }

        Transform topLip = pButton.transform.Find("cn_tab_top_lip");
        if (topLip != null)
        {
            Image lipImg = topLip.GetComponent<Image>();
            if (lipImg != null) lipImg.enabled = pActive;
        }

        Transform ruleTransform = pButton.transform.Find("cn_tab_rule");
        Image rule = ruleTransform == null ? null : ruleTransform.GetComponent<Image>();
        if (rule != null) rule.color = pActive ? UiPalette.SlabGold : UiPalette.Transparent;

        Transform labelTransform = pButton.transform.Find("cn_tab_label");
        Text label = labelTransform == null ? null : labelTransform.GetComponent<Text>();
        if (label != null)
        {
            UiFont.Bind(label, UiFontRole.Body);
            label.fontSize = UiPalette.DetailSize;
            label.resizeTextForBestFit = false;
            label.supportRichText = false;
            label.color = pActive ? UiPalette.SlabGold : UiPalette.SlabInkMuted;
        }
    }

    private static float ResolvePanelWidth(Transform pParent)
    {
        RectTransform rect = pParent as RectTransform;
        if (rect == null) return PanelWidth;

        float width = rect.rect.width;
        if (width < 120f) width = PanelWidth;

        return Mathf.Clamp(width - 4f, 180f, 320f);
    }

    private static void SetView(Page page)
    {
        _page = page;
        Clan clan = SelectedMetas.selected_clan;
        if (clan?.data == null || _content == null) return;
        _shownClan = clan;
        bool detail = page == Page.Officers || page == Page.Peerages;
        bool relations = page == Page.Branch || page == Page.Marriages;
        _mainTabs.gameObject.SetActive(!detail);
        _detailTabs.gameObject.SetActive(detail);
        _list_scroll.gameObject.SetActive(page == Page.Chiefs || detail);
        _tree_scroll.gameObject.SetActive(page == Page.Lineage);
        _branchPage.SetActive(relations);
        ApplySubTabLook(_list_button, page == Page.Chiefs);
        ApplySubTabLook(_tree_button, page == Page.Lineage);
        ApplySubTabLook(_branchButton, relations);
        ApplySubTabLook(_splitsButton, page == Page.Branch);
        ApplySubTabLook(_marriagesButton, page == Page.Marriages);
        ApplySubTabLook(_officersButton, page == Page.Officers);
        ApplySubTabLook(_peeragesButton, page == Page.Peerages);
        switch (page)
        {
            case Page.Chiefs: RenderList(clan); break;
            case Page.Lineage: RenderTree(clan); break;
            case Page.Branch:
            case Page.Marriages: RenderRelations(clan, page == Page.Marriages); break;
            case Page.Officers:
            case Page.Peerages: RenderDetails(clan, page); break;
        }
        UiKit.ApplyFont(_content.transform);
    }

    public static void Refresh() => SetView(_page);

    private static void RenderList(Clan pClan)
    {
        float width = ListWidth();
        ClanPanelUi.Clear(_list_column);

        ClanChiefTable.TableData table = ClanChiefTable.Build(pClan, width);
        ClanChiefTable.Writer writer = new ClanChiefTable.Writer(_list_column, width, OpenTreeWindow);

        if (table.has_chiefs)
        {
            writer.Header();
            for (int i = 0; i < table.rows.Count; i++) writer.Row(table.rows[i]);
            if (!table.HasAny) writer.Empty();
        }
        else
        {
            writer.Empty();
        }

        writer.Divider();
        writer.Footer(UiKit.Localize("cn_clan_history_wide", "宽窗"),
            UiKit.Localize("cn_clan_history_wide_hint", "独立大窗"),
            UiPalette.SlabInk, delegate { OpenWideWindow(); });

        if (_list_scroll != null) _list_scroll.ResetToTop();
        RectTransform list_rect = _list_column as RectTransform;
        if (list_rect != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(list_rect);
            // 与传承核查同因：布局没刷完时 ScrollRect 会拿旧高度，长列表末几行滚不到。
            Canvas.ForceUpdateCanvases();
        }
    }

    /// <summary>列表可用宽度。行宽跟着滚动内容走，右缘才不会被遮罩切掉。</summary>
    private static float ListWidth()
    {
        float width = _list_scroll != null ? _list_scroll.ListWidth : _panel_width;
        return Mathf.Max(80f, width);
    }

    // ------------------------------------------------------------ 姻亲

    private const float RelationHeaderHeight = 18f;
    private const float RelationRowHeight = 20f;
    private const float RelationKindWidth = 30f;
    private const float RelationYearWidth = 48f;

    private static void RenderRelations(Clan pClan, bool marriages)
    {
        float width = _relations.ListWidth - 4f;
        ClanPanelUi.Clear(_relations.content);

        List<ClanIndexData.Relation> relations = ClanIndexData.Relations(pClan.id);
        relations.RemoveAll(relation => relation.marriage != marriages);
        if (relations.Count == 0)
        {
            RectTransform empty = NewRelationRow(width, 24f, UiPalette.SlabRowOdd, null).transform as RectTransform;
            Text emptyText = UiKit.TextAt(empty,
                marriages ? UiKit.Localize("cn_clan_no_marriages", "尚无通婚记载")
                    : UiKit.Localize("cn_clan_no_splits", "尚无分家记载"),
                UiPalette.DetailSize, TextAnchor.MiddleLeft, UiPalette.SlabInkMuted,
                6f, 0f, Mathf.Max(20f, width - 12f), 24f);
            emptyText.supportRichText = false;
            emptyText.raycastTarget = false;
        }
        else
        {
            RelationHeader(width);
            for (int i = 0; i < relations.Count; i++) RelationRow(width, i, relations[i]);
            RectTransform noteRow = NewRelationRow(width, 20f, UiPalette.SlabRecess, null).transform as RectTransform;
            Text hint = UiKit.TextAt(noteRow,
                UiKit.Localize("cn_clan_history_relations_hint", "† 已亡的对族只留记录 · 点族名切到该族"),
                UiPalette.NoteSize, TextAnchor.MiddleLeft, UiPalette.SlabInkFaint,
                6f, 0f, Mathf.Max(20f, width - 12f), 20f);
            hint.supportRichText = false;
            hint.raycastTarget = false;
        }

        if (_relations != null) _relations.ResetToTop();
        RectTransform list_rect = _relations.content as RectTransform;
        if (list_rect != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(list_rect);
            Canvas.ForceUpdateCanvases();
        }
    }

    private static void RelationHeader(float pWidth)
    {
        RectTransform rect = NewRelationRow(pWidth, RelationHeaderHeight, UiPalette.SlabDeep, null).transform as RectTransform;
        UiKit.Hairline(rect, 0f, RelationHeaderHeight - 1f, pWidth, UiPalette.BronzeDim);

        float textH = RelationHeaderHeight - 2f;
        Text kindHead = UiKit.TextAt(rect, UiKit.Localize("cn_clan_history_relation_kind", "关系"),
            UiPalette.DetailSize, TextAnchor.MiddleLeft, UiPalette.SlabGold, 6f, 1f, RelationKindWidth, textH);
        kindHead.supportRichText = false;
        kindHead.raycastTarget = false;

        Text peerHead = UiKit.TextAt(rect, UiKit.Localize("cn_clan_history_relation_peer", "氏族"),
            UiPalette.DetailSize, TextAnchor.MiddleLeft, UiPalette.SlabInkMuted, RelationKindWidth + 4f, 1f,
            Mathf.Max(30f, pWidth - RelationKindWidth - RelationYearWidth - 12f), textH);
        peerHead.supportRichText = false;
        peerHead.raycastTarget = false;

        Text yearHead = UiKit.TextAt(rect, UiKit.Localize("cn_clan_history_relation_year", "年份"),
            UiPalette.DetailSize, TextAnchor.MiddleRight, UiPalette.SlabInkMuted,
            pWidth - RelationYearWidth - 6f, 1f, RelationYearWidth, textH);
        yearHead.supportRichText = false;
        yearHead.raycastTarget = false;
    }

    private static void RelationRow(float pWidth, int pIndex, ClanIndexData.Relation pRelation)
    {
        Clan peer = LiveClan(pRelation.peerId);
        bool openable = !pRelation.peerEnded && peer != null;
        Color band = pIndex % 2 == 0 ? UiPalette.SlabRowOdd : UiPalette.SlabRowEven;
        long peer_id = pRelation.peerId;
        UnityAction click = openable ? new UnityAction(delegate { OpenPeerClan(peer_id); }) : null;
        GameObject rowObj = NewRelationRow(pWidth, RelationRowHeight, band, click);
        RectTransform rect = rowObj.transform as RectTransform;
        UiKit.Hairline(rect, 0f, RelationRowHeight - 1f, pWidth, UiPalette.EdgeDark);

        Image bg = rowObj.GetComponent<Image>();
        if (bg != null) bg.raycastTarget = true;

        float text_height = RelationRowHeight - 2f;
        string kindText = pRelation.marriage
            ? UiKit.Localize("cn_clan_index_peer_marriage", "通婚")
            : UiKit.Localize("cn_clan_index_peer_branch", "分家");
        Text kindLabel = UiKit.TextAt(rect, kindText, UiPalette.DetailSize, TextAnchor.MiddleLeft,
            pRelation.marriage ? UiPalette.SlabGold : UiPalette.SlabInkMuted,
            6f, 1f, RelationKindWidth, text_height);
        kindLabel.supportRichText = false;
        kindLabel.raycastTarget = false;

        float name_width = Mathf.Max(30f, pWidth - RelationKindWidth - RelationYearWidth - 12f);
        string name = (pRelation.peerEnded ? "† " : string.Empty) + pRelation.peerName;
        Text nameLabel = UiKit.TextAt(rect, UiTextFit.Fit(name, name, name_width, UiPalette.DetailSize),
            UiPalette.DetailSize, TextAnchor.MiddleLeft,
            pRelation.peerEnded ? UiPalette.SlabInkFaint : UiPalette.SlabInk,
            RelationKindWidth + 4f, 1f, name_width, text_height);
        nameLabel.supportRichText = false;
        nameLabel.raycastTarget = false;

        string yearText = pRelation.year > 0
            ? string.Format(UiKit.Localize("cn_clan_index_years", "{0} 年"), pRelation.year)
            : string.Empty;
        if (yearText.Length > 0)
        {
            Text yearLabel = UiKit.TextAt(rect, yearText, UiPalette.DetailSize,
                TextAnchor.MiddleRight, UiPalette.SlabInkMuted,
                pWidth - RelationYearWidth - 6f, 1f, RelationYearWidth, text_height);
            yearLabel.supportRichText = false;
            yearLabel.raycastTarget = false;
        }

        string tipBody = kindText
            + (yearText.Length > 0 ? " · " + yearText : string.Empty)
            + "\n" + (openable
                ? UiKit.Localize("cn_clan_history_relation_open_tip", "点击切换至该氏族面板")
                : UiKit.Localize("cn_clan_history_relation_dead_tip", "该氏族已灭"));
        UiRowTip.Attach(rowObj, name, tipBody);
    }

    /// <summary>关系行的外壳：行底色 + 可选整行点击，与宗子表同一套行式（带 LayoutElement 由滚动列表排）。</summary>
    private static GameObject NewRelationRow(float pWidth, float pHeight, Color pColor, UnityAction pOnClick)
    {
        return NewListRow(_relations.content, pWidth, pHeight, pColor, pOnClick);
    }

    private static GameObject NewListRow(Transform parent, float pWidth, float pHeight, Color pColor, UnityAction pOnClick)
    {
        GameObject row = new GameObject("cn_relation_row", typeof(RectTransform), typeof(Image),
            typeof(LayoutElement));
        row.transform.SetParent(parent, false);

        RectTransform rect = row.transform as RectTransform;
        UiKit.AnchorTopLeft(rect);
        rect.sizeDelta = new Vector2(pWidth, pHeight);

        Image background = row.GetComponent<Image>();
        background.color = pColor;
        background.raycastTarget = pOnClick != null;
        if (pOnClick != null)
        {
            UiHover.Attach(background, pColor, UiPalette.SlabRowHover);
            Button button = row.AddComponent<Button>();
            button.targetGraphic = background;
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(pOnClick);
        }

        LayoutElement layout = row.GetComponent<LayoutElement>();
        layout.preferredWidth = pWidth;
        layout.preferredHeight = pHeight;
        layout.minHeight = pHeight;
        return row;
    }

    private static Clan LiveClan(long pClanId)
    {
        if (World.world == null || World.world.clans == null) return null;
        Clan clan = World.world.clans.get(pClanId);
        return clan == null || clan.data == null ? null : clan;
    }

    /// <summary>点对族的名字切过去：与大宗小宗图的图钉同一路径（设选中 → 重开氏族页）。</summary>
    private static void OpenPeerClan(long pClanId)
    {
        Clan target = LiveClan(pClanId);
        if (target == null) return;
        SelectedMetas.selected_clan = target;
        ScrollWindow.showWindow("clan");
        Refresh();
    }

    internal static void OpenActor(long pId)
    {
        Actor actor = ClanLineageCanvas.Live(pId);
        if (actor == null) return;

        SelectedUnit.clear();
        SelectedUnit.select(actor, true);
        ScrollWindow.showWindow("unit");
    }

    internal static void OpenBranchTab(ClanWindow window)
    {
        OpenPage(window, Page.Branch);
    }

    // ------------------------------------------------------------ 世系图

    private static void RenderTree(Clan pClan)
    {
        if (_tree_column == null) return;

        int count;
        int deepest;
        ClanStatistics stats = LineageLedger.ReadClanStatistics(pClan.id);
        ClanChiefTable.Summary(pClan, out count, out deepest, stats);
        ClanRecord record = LineageLedger.FindClan(pClan.id);
        string founder = pClan.data == null ? null : pClan.data.founder_actor_name;
        if (string.IsNullOrEmpty(founder) && record != null) founder = record.founderName;
        string unrecorded = UiKit.Localize("cn_clan_index_unrecorded", "未载");

        SetStat(0, string.IsNullOrEmpty(founder) ? unrecorded : founder);
        SetStat(1, record != null && record.foundedKnown
            ? string.Format(UiKit.Localize("cn_clan_index_years", "{0} 年"), record.foundedYear)
            : unrecorded);
        SetStat(FoundingStatIndex, ClanFoundingUi.Text(record));
        SetStat(CityStatIndex, record == null ? unrecorded : ClanFoundingUi.CityText(record));
        SetStat(3, string.Format(UiKit.Localize("cn_clan_stat_generations_value", "传 {0} 世"),
            Mathf.Max(1, deepest)));
        SetStat(4, ClanIndexData.TotalMembersText(stats));
        SetStat(5, string.Format(UiKit.Localize("cn_clan_index_people", "{0} 人"),
            stats.living));
        SetStat(6, ClanIndexData.OfficePeopleText(stats.historicalKings, stats.currentKings));
        SetStat(7, ClanIndexData.OfficePeopleText(stats.historicalEmperors, stats.currentEmperors));
        SetStat(8, ClanIndexData.OfficePeopleText(stats.historicalLords, stats.currentLords));
        SetStat(9, ClanIndexData.OfficePeopleText(stats.historicalGenerals, stats.currentGenerals));
        SetStat(10, ClanIndexData.Duration(record));
        SetStat(11, ClanIndexData.PedigreePeakText(pClan.id));
        // 家风（F5 / T8）：仅在刷新本族世系页时单次只读查询，悬停/触控查看定风年、更易沿革与四轨现分。
        RenderEthosStat(pClan, record);
        // 字辈诗（D209）：整首十六字（前八后八）在字号 8 下放得进值列；旧档的半首由
        // GenerationName.GetPoem 读时补成整首。没有诗仍写「—」，补抽时机归起名路径。
        string poem = GenerationName.GetPoem(pClan);
        SetStat(GenerationStatIndex, poem.Length > 0 ? poem : "—");
        if (_tree_scroll != null)
        {
            _tree_scroll.scroll.StopMovement();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_tree_scroll.content);
            Canvas.ForceUpdateCanvases();
            _tree_scroll.ResetToTop();
        }
    }

    private static void RenderEthosStat(Clan pClan, ClanRecord pRecord)
    {
        ClanEthosSummary summary;
        bool hasSummary = LineageLedger.TryGetClanEthosSummary(pClan.id, out summary);
        string ethos = hasSummary ? summary.ethos : (pRecord == null ? string.Empty : pRecord.ethos);
        int ethosYear = hasSummary ? summary.ethosYear : (pRecord == null ? -1 : pRecord.ethosYear);
        string prevEthos = hasSummary ? summary.prevEthos : (pRecord == null ? string.Empty : pRecord.prevEthos);
        bool formed = ClanEthosUi.HasEthos(ethos);

        SetStat(EthosStatIndex, ClanEthosUi.CompactStatValue(ethos, ethosYear, prevEthos));
        Text value = _stat_values[EthosStatIndex];
        if (value != null) value.color = formed ? ClanEthosUi.Accent(ethos) : UiPalette.SlabInkFaint;

        if (_ethos_stat_row != null)
        {
            string tipTitle;
            string tipBody;
            ClanEthosUi.BuildTooltip(hasSummary, summary, out tipTitle, out tipBody);
            UiRowTip.Attach(_ethos_stat_row, tipTitle, tipBody);
        }
    }

    /// <summary>统计值统一走截断：窄栏里长族名只截不合，行高固定；「字辈」附暖金可点提示符 ›。</summary>
    private static void SetStat(int pIndex, string pText)
    {
        if (_stat_values == null || pIndex < 0 || pIndex >= _stat_values.Length) return;
        Text text = _stat_values[pIndex];
        if (text == null) return;
        if (pIndex == GenerationStatIndex)
        {
            float avail = Mathf.Max(16f, text.rectTransform.rect.width - 12f);
            text.text = UiTextFit.Fit(pText, string.Empty, avail, UiPalette.DetailSize) + " ›";
        }
        else
        {
            text.text = UiTextFit.Fit(pText, string.Empty, text.rectTransform.rect.width, UiPalette.DetailSize);
        }
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.supportRichText = false;
        text.raycastTarget = false;
    }

    /// <summary>打开字辈表（D209）：统计行「字辈」的整行点击入口。</summary>
    public static void OpenGenerationTable()
    {
        Clan clan = SelectedMetas.selected_clan;
        if (clan == null || clan.data == null || _window == null) return;
        GenerationTableWindow.Open(clan, _window.transform);
    }

    /// <summary>打开整屏大宗小宗页；pWindow 用于统计行入口，未传则用当前世系页窗口。</summary>
    public static void OpenClanTreeWindow(ClanWindow pWindow = null)
    {
        if (pWindow != null) _window = pWindow;
        Clan clan = SelectedMetas.selected_clan;
        if (clan == null || clan.data == null || _window == null) return;
        ClanTreeWindow.Open(clan, _window.transform);
    }

    /// <summary>打开氏族宗谱宽窗（形态 B）：页签原样保留，宽窗读同一份宗子表。</summary>
    private static void OpenWideWindow()
    {
        Clan clan = SelectedMetas.selected_clan;
        if (clan == null || clan.data == null || _window == null) return;
        ClanHistoryWindow.Open(clan, _window.transform);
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
        SetView(Page.Lineage);

        // 定位不再落在窗口里那一栏，而是打开整屏世系图并把人放到中心。
        OpenTreeWindow(pActorId);
        return true;
    }


}
