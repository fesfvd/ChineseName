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
    // 宗谱卡片：3.4 L+1 凸起石木卡 + 古铜金线 + 一行引子，整块可点（D153 起数据挪到卡片下统计行）。
    private const float CardHeight = 50f;
    // 卡片下按原版统计页的行式排基础统计：包进 L-1 凹槽框，一行一项，标签左、值右。
    // 明细口径只读账本谱系（始祖闭包），与世系图同源，不新增持久字段。
    private const float StatTop = 54f;
    private const float StatRowHeight = 18f;
    // 第 10 行是「家风」（F5 / T8），第 11 行是「字辈」（D209）：值放本族字辈诗，整行可点开字辈表。
    private const int StatCount = 11;
    private const int EthosStatIndex = 9;
    private const int GenerationStatIndex = 10;
    private const float StatNoteHeight = 24f;
    private const float TreeHostHeight = StatTop + (StatRowHeight * StatCount + 4f) + StatNoteHeight + 10f;

    // 列表区之外的固定高度：概况 18 + 切换行 18 + 三处 4px 间距 + 上下内边距 4
    private const float ListReserved = 30f;

    // 行高与页签尺寸统一从 UiPalette 取：谱牒类页面共用一套尺度，不在这里另立一套。
    private const float ChiefRowHeight = UiPalette.ListRowHeight;

    // 宗子行左侧图标槽：图标 14 + 间距，姓名从槽后起排。
    private const float ChiefIconSlot = 18f;
    private const float ChiefIconSize = 14f;
    private const float ChiefNameX = ChiefIconSlot;

    private const float GenColumnWidth = 56f;
    // 「与前任关系」列：关系词最长四个字（叔伯父、侄女），8pt 下 32px 就够；
    // 留到 56 是为了不跟代际列一起缩成「…」，窄窗里它固定不缩。
    private const float RelationColumnWidth = 56f;
    // 定位钮：22px 的空钮里放 24px 的画布。钮自己**不画底色**，只留图钉融进面板，
    // 所以这里没有底色常量；图钉 sprite 自带留白，多出的 1px 溢出看不见。
    private const float LocateSize = 22f;
    private const float LocateIconSize = 24f;

    private static WindowMetaTab _tab;
    private static ClanWindow _window;
    private static GameObject _content;

    private static Transform _list_column;
    private static ClanScrollList _list_scroll;
    private static Transform _tree_column;
    private static readonly Text[] _stat_values = new Text[StatCount];
    private static GameObject _ethos_stat_row;
    private static Button _list_button;
    private static Button _tree_button;
    private static Button _clan_tree_button;
    private static Button _relation_button;

    // 宗谱卡「已记录 N 人 · 传 M 世」的口径：按账本谱系算，不读 clan.units 脏缓存
    // （setClan 只置脏标记，刚建族/刚收族时名单是旧的，Q1）。构图与世系图同源，
    // 按 KinGraph.Revision 缓存，切页签不重复扫全账本。
    private static ClanLineageGraph _graph_cache;
    private static long _graph_cache_founder = -1L;
    private static int _graph_cache_revision = -1;

    // 「出过国王 / 领主」聚合缓存：键 = 始祖闭包图实例 + 始祖 id（图随 Revision 失效，
    // 实例变了必重算）。领主索引一次扫全城，比计数贵，缓存避免每次刷新重扫。
    private static ClanLineageGraph _stat_graph;
    private static long _stat_graph_founder = -1L;
    // 事实层版本：图不变时新君即位、新城主就任仍会让计数变化，靠它失效重算。
    private static int _stat_revision = -1;
    private static int _stat_kings;
    private static int _stat_lords;

    private static bool _show_tree;
    // 「姻亲」视图：与历代宗子共用同一块滚动列表，只是把行换成族际关系。
    // 谱系之外最有用的就是「这一族和谁通过婚」，原先只在往昔氏族的档案窗里能看到。
    private static bool _show_relations;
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

        WindowMetaTab existing = LineageTabKit.FindTab(scroll.tabs, TabName);
        if (existing != null)
        {
            _tab = existing;
            BindExisting(existing);
            if (_list_scroll != null) _list_scroll.SetSource(scroll.transform_viewport, ListReserved);
            return;
        }

        // 优先复用原版未启用的页签：它留在原版排好的空槽里，位置天然正确，
        // 不会追加到图标条末端、掉到窗口外（实测踩过）。没有空槽才克隆。
        WindowMetaTab template = LineageTabKit.FindTemplate(scroll.tabs, TabName);
        bool reused = false;
        WindowMetaTab tab = LineageTabKit.TryUseHiddenTab(scroll.tabs, TabName, true);

        if (tab != null)
        {
            reused = true;
        }
        else
        {
            if (template == null) return;

            if (!LineageTabKit.HasUsableRect(template.transform as RectTransform))
            {
                StartRetry(pWindow);
                return;
            }

            tab = LineageTabKit.CloneTab(template, scroll.tabs, TabName, "克隆氏族世系页签失败: ");
        }

        if (tab == null) return;

        ConfigureTab(tab, scroll.tabs);

        if (!reused) LineageTabKit.PlaceTab(tab, template, null);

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

    private static void ConfigureTab(WindowMetaTab pTab, WindowMetaTabButtonsContainer pContainer)
    {
        pTab.name = TabName;

        // 复用的原版条件页签同样带着 DragOrderElement / LocalizedText，
        // 而且从未经过 CloneTab 的清理：直接激活会在 Start 里重复挂 Canvas、
        // 并以空 key 调 getText(null)，异常穿过 MapBox.Update 把整局卡死。
        LineageTabKit.SanitizeTabObject(pTab.gameObject);
        pTab.gameObject.SetActive(true);

        if (pTab.tab_action == null) pTab.tab_action = new WindowMetaTabEvent();
        pTab.tab_action.RemoveAllListeners();
        pTab.tab_action.AddListener(delegate(WindowMetaTab current)
        {
            pContainer.showTab(current);
            Refresh();
        });

        pTab.tab_elements.Clear();
        LineageTabKit.ApplyIcon(pTab.gameObject, "ui/Icons/iconClanList");

        LineageTabKit.ConfigureTooltip(pTab, "cn_clan_history_tab_name", "cn_clan_history_tab_desc");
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

        _list_scroll = _content.GetComponentInChildren<ClanScrollList>(true);
        ApplyScrollWell(_list_scroll);
        _list_column = _list_scroll != null ? _list_scroll.content : _content.transform.Find("cn_history_list");
        _tree_column = _content.transform.Find("cn_tree_host");
        // 值文本建在行节点（cn_chronicle_stat_row_i）之下，只找直接子级会全部落空 —— 必须递归。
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
        Transform clan_tree_button = switches == null ? null : switches.Find("cn_clan_tree_button");
        Transform relation_button = switches == null ? null : switches.Find("cn_history_relation_button");
        _list_button = list_button == null ? null : list_button.GetComponent<Button>();
        _tree_button = tree_button == null ? null : tree_button.GetComponent<Button>();
        _clan_tree_button = clan_tree_button == null ? null : clan_tree_button.GetComponent<Button>();
        _relation_button = relation_button == null ? null : relation_button.GetComponent<Button>();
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

        // 四子页切换条：L-2 深凹石轨 + 选中态 L+1 凸起暖金钮；严格绝对定位，不进 HorizontalLayoutGroup（D35）。
        RectTransform switch_row = UiTabs.CreateRow(root.transform, "cn_switch_row", _panel_width);
        ApplySwitchTrack(switch_row.gameObject);

        const float trackPad = 2f;
        const float tabGap = 2f;
        float tab_width = Mathf.Floor((_panel_width - trackPad * 2f - tabGap * 3f) / 4f);
        float tab_height = Mathf.Max(18f, UiPalette.TabRowHeight - trackPad * 2f);
        // 按钮名保留旧名：BindExisting 靠它把热重载后的旧按钮接回来。
        _list_button = BuildSubTab(switch_row, "cn_history_list_button",
            UiKit.Localize("cn_clan_history_chiefs", "历代宗子"), 0, delegate { SetView(ListView); },
            trackPad, tabGap, tab_width, tab_height);
        _tree_button = BuildSubTab(switch_row, "cn_history_tree_button",
            UiKit.Localize("cn_clan_history_tree", "世系图"), 1, delegate { SetView(TreeView); },
            trackPad, tabGap, tab_width, tab_height);
        _clan_tree_button = BuildSubTab(switch_row, "cn_clan_tree_button",
            UiKit.Localize("cn_clan_tree_tab", "大宗小宗") + " ↗", 2, delegate { OpenClanTreeWindow(); },
            trackPad, tabGap, tab_width, tab_height);
        UiRowTip.Attach(_clan_tree_button.gameObject,
            UiKit.Localize("cn_clan_tree_tab", "大宗小宗"),
            UiKit.Localize("cn_clan_tree_open_hint", "打开全屏大宗小宗树，以本宗为中心上溯父宗、下展支系"));
        _relation_button = BuildSubTab(switch_row, "cn_history_relation_button",
            UiKit.Localize("cn_clan_history_relations", "姻亲"), 3, delegate { SetView(RelationView); },
            trackPad, tabGap, tab_width, tab_height);

        // 列表自己带滚动并套 L-1 内凹暗石槽：原版窗口撑不开内容区，行多了会画到窗口外面且拖不动。
        _list_scroll = ClanScrollList.Create(root.transform, pWindowViewport, _panel_width,
            ListReserved, 0f, "cn_scroll_list");
        ApplyScrollWell(_list_scroll);
        _list_column = _list_scroll.content;

        // 这一栏只留一个入口：真正的世系图是占满屏幕的独立窗口（ClanLineageWindow）。
        // 以前把画布塞进这 300px 的栏里，光工具栏就吃掉一半，图还是一条色带。
        GameObject tree_host = new GameObject("cn_tree_host", typeof(RectTransform));
        tree_host.transform.SetParent(root.transform, false);
        RectTransform tree_rect = tree_host.GetComponent<RectTransform>();
        UiKit.AnchorTopLeft(tree_rect);
        tree_rect.sizeDelta = new Vector2(_panel_width, TreeHostHeight);
        LayoutElement tree_layout = tree_host.AddComponent<LayoutElement>();
        tree_layout.preferredHeight = TreeHostHeight;
        tree_layout.minHeight = TreeHostHeight;
        _tree_column = tree_host.transform;
        _lineage_canvas = null;

        BuildChronicleCard(tree_host.transform);
        BuildChronicleStats(tree_host.transform);
        _list_scroll.gameObject.SetActive(!_show_tree);
        tree_host.SetActive(_show_tree);

        return root;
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

    /// <summary>
    /// 「宗谱」卡片：3.4 L+1 凸起乌木石牌 + 顶古铜受光棱 + 细金线 + 展卷引子。整块可点。
    /// 始祖、立族、世数、人数自 D153 起排在卡片下面的 10 项统计表里。
    /// </summary>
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
        UiKit.Hairline(card.transform, 1f, 1f, Mathf.Max(4f, _panel_width - 2f), UiPalette.BronzeHi);
        UiKit.VLine(card.transform, 0f, 1f, Mathf.Max(4f, cardHeight - 4f), UiPalette.BronzeDim);
        UiKit.VLine(card.transform, _panel_width - 1f, 1f, Mathf.Max(4f, cardHeight - 4f), UiPalette.BronzeDim);

        float inner = _panel_width - 16f;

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

    /// <summary>
    /// 卡片下的 11 项基础统计：整体入 L-1 内凹石槽，标签宋体、值楷体；第 10 项「家风」带悬停详情，
    /// 第 11 项「字辈」暖金可点开字辈表。值每次 Refresh 重算；标签只在建页时落一次。
    /// </summary>
    private static void BuildChronicleStats(Transform pParent)
    {
        float statsHeight = StatRowHeight * StatCount + 4f;
        GameObject block = new GameObject("cn_chronicle_stats", typeof(RectTransform), typeof(Image));
        block.transform.SetParent(pParent, false);
        RectTransform rect = block.transform as RectTransform;
        UiKit.TopLeft(rect, 0f, StatTop, _panel_width, statsHeight);

        Image frame = block.GetComponent<Image>();
        frame.sprite = UiChrome.RecessWell(false);
        frame.type = Image.Type.Sliced;
        frame.color = Color.white;
        frame.raycastTarget = false;

        float rowWidth = Mathf.Max(60f, _panel_width - 4f);
        float label_width = Mathf.Clamp(rowWidth * 0.42f, 52f, 86f);
        for (int i = 0; i < StatCount; i++)
        {
            bool isGeneration = i == GenerationStatIndex;
            bool isEthos = i == EthosStatIndex;
            GameObject row = new GameObject("cn_chronicle_stat_row_" + i, typeof(RectTransform), typeof(Image));
            row.transform.SetParent(block.transform, false);
            RectTransform row_rect = row.transform as RectTransform;
            UiKit.TopLeft(row_rect, 2f, 2f + i * StatRowHeight, rowWidth, StatRowHeight);

            Image background = row.GetComponent<Image>();
            background.color = i % 2 == 0 ? UiPalette.SlabRowOdd : UiPalette.SlabRowEven;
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

            if (i < StatCount - 1)
                UiKit.Hairline(block.transform, 2f, 2f + (i + 1) * StatRowHeight - 1f,
                    rowWidth, UiPalette.EdgeDark);
        }

        // 口径小注放在凹槽框下方，留足两行高度避免窄宽裁切。
        Text note = UiKit.TextAt(pParent,
            UiKit.Localize("cn_clan_stat_reign_bound",
                "图外族人不计；旧档只含存档里尚存的首领与任期"),
            UiPalette.NoteSize, TextAnchor.UpperLeft, UiPalette.SlabInkFaint,
            4f, StatTop + statsHeight + 4f, Mathf.Max(20f, _panel_width - 8f), StatNoteHeight);
        note.name = "cn_clan_stat_note";
        note.horizontalOverflow = HorizontalWrapMode.Wrap;
        note.verticalOverflow = VerticalWrapMode.Truncate;
        note.supportRichText = false;
        note.raycastTarget = false;
    }

    private static string ChronicleStatLabel(int pIndex)
    {
        switch (pIndex)
        {
            case 0: return UiKit.Localize("cn_clan_index_founder", "始祖");
            case 1: return UiKit.Localize("cn_clan_stat_founded", "立族");
            case 2: return UiKit.Localize("cn_clan_stat_generations", "传世");
            case 3: return UiKit.Localize("cn_clan_stat_total", "历史族人总计");
            case 4: return UiKit.Localize("cn_clan_stat_living", "现存族人");
            case 5: return UiKit.Localize("cn_clan_stat_kings", "历代国君");
            case 6: return UiKit.Localize("cn_clan_stat_lords", "历代太守");
            case 7: return UiKit.Localize("cn_clan_stat_duration", "存续时间");
            case 8: return UiKit.Localize("cn_clan_stat_pedigree", "门第最高");
            case EthosStatIndex: return ClanEthosUi.LabelText();
            default: return UiKit.Localize("cn_clan_stat_generation", "字辈");
        }
    }

    private const int ListView = 0;
    private const int TreeView = 1;
    private const int RelationView = 2;

    private static void SetView(int pView)
    {
        _show_tree = pView == TreeView;
        _show_relations = pView == RelationView;
        Refresh();
        // 这一栏现在同时是宗谱与统计：切到「世系图」只停在本页，不再直接弹整屏窗口。
        // 进图走宗谱卡的点击（BuildChronicleCard），把「看统计」和「开大图」分成两步。
        // 「历代宗子」同样不另开窗：宗谱卡 + 页签 + 列表就在这一栏里排（D60）。
    }

    // ------------------------------------------------------------ 数据

    public static void Refresh()
    {
        Clan clan = SelectedMetas.selected_clan;
        if (clan == null || clan.data == null) return;
        if (_content == null) return;

        // 页签的字体/配色每次刷新都对一遍：面板建得早，字体可能后到。
        ApplyTabs();
        ApplyTabFontSize(_list_button);
        ApplyTabFontSize(_tree_button);
        ApplyTabFontSize(_clan_tree_button);
        ApplyTabFontSize(_relation_button);

        if (_list_scroll != null) _list_scroll.gameObject.SetActive(!_show_tree);
        if (_tree_column != null) _tree_column.gameObject.SetActive(_show_tree);

        if (_show_tree) RenderTree(clan);
        else if (_show_relations) RenderRelations(clan);
        else RenderList(clan);

        UiKit.ApplyFont(_content.transform);
    }

    /// <summary>四块页签的选中态：L-2 凹轨 + 选中态 L+1 暖金凸起。</summary>
    private static void ApplyTabs()
    {
        ApplySubTabLook(_list_button, !_show_tree && !_show_relations);
        ApplySubTabLook(_tree_button, _show_tree);
        ApplySubTabLook(_clan_tree_button, false);
        ApplySubTabLook(_relation_button, _show_relations);
    }

    private static void RenderList(Clan pClan)
    {
        float width = ListWidth();
        ClanPanelUi.Clear(_list_column);

        ClanChiefTable.TableData table = ClanChiefTable.Build(pClan, width);
        ClanChiefTable.Writer writer = new ClanChiefTable.Writer(_list_column, width, OpenActor,
            delegate(long pId) { LocateMember(pId); });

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

    /// <summary>
    /// 「姻亲」视图：本族的族际关系（通婚、分家），与往昔氏族的档案窗读同一份账本数据
    /// （<see cref="ClanIndexData.Relations"/>）。此前这些记录只有族灭了、进「往昔氏族」才看得到，
    /// 活着的族反而查不到自己跟谁结过亲。
    /// </summary>
    private static void RenderRelations(Clan pClan)
    {
        float width = ListWidth();
        ClanPanelUi.Clear(_list_column);

        List<ClanIndexData.Relation> relations = ClanIndexData.Relations(pClan.id);
        if (relations.Count == 0)
        {
            RectTransform empty = NewRelationRow(width, 24f, UiPalette.SlabRowOdd, null).transform as RectTransform;
            Text emptyText = UiKit.TextAt(empty,
                UiKit.Localize("cn_clan_index_no_relations", "账本里没有这一族的通婚或分家记录"),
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

        if (_list_scroll != null) _list_scroll.ResetToTop();
        RectTransform list_rect = _list_column as RectTransform;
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
                : UiKit.Localize("cn_clan_history_relation_dead_tip", "该氏族已亡，仅留账本记录"));
        UiRowTip.Attach(rowObj, name, tipBody);
    }

    /// <summary>关系行的外壳：行底色 + 可选整行点击，与宗子表同一套行式（带 LayoutElement 由滚动列表排）。</summary>
    private static GameObject NewRelationRow(float pWidth, float pHeight, Color pColor, UnityAction pOnClick)
    {
        GameObject row = new GameObject("cn_relation_row", typeof(RectTransform), typeof(Image),
            typeof(LayoutElement));
        row.transform.SetParent(_list_column, false);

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

    /// <summary>本页三个切换页签统一到 8 号，和宗子行正文同档。</summary>
    private static void ApplyTabFontSize(Button pButton)
    {
        if (pButton == null) return;
        Transform label = pButton.transform.Find("cn_tab_label");
        Text text = label == null ? null : label.GetComponent<Text>();
        if (text == null) return;
        text.fontSize = UiPalette.DetailSize;
        text.resizeTextForBestFit = false;
    }

    internal static void OpenActor(long pId)
    {
        Actor actor = ClanLineageCanvas.Live(pId);
        if (actor == null) return;

        SelectedUnit.clear();
        SelectedUnit.select(actor, true);
        ScrollWindow.showWindow("unit");
    }

    // ------------------------------------------------------------ 世系图

    private static void RenderTree(Clan pClan)
    {
        if (_tree_column == null) return;

        int count;
        int deepest;
        ClanChiefTable.Summary(pClan, out count, out deepest);
        ClanRecord record = LineageLedger.FindClan(pClan.id);
        string founder = pClan.data == null ? null : pClan.data.founder_actor_name;
        if (string.IsNullOrEmpty(founder) && record != null) founder = record.founderName;
        string unrecorded = UiKit.Localize("cn_clan_index_unrecorded", "未载");

        SetStat(0, string.IsNullOrEmpty(founder) ? unrecorded : founder);
        SetStat(1, record != null && record.foundedKnown
            ? string.Format(UiKit.Localize("cn_clan_index_years", "{0} 年"), record.foundedYear)
            : unrecorded);
        SetStat(2, string.Format(UiKit.Localize("cn_clan_stat_generations_value", "传 {0} 世"),
            Mathf.Max(1, deepest)));
        SetStat(3, string.Format(UiKit.Localize("cn_clan_index_people", "{0} 人"), count));
        SetStat(4, string.Format(UiKit.Localize("cn_clan_index_people", "{0} 人"),
            ClanIndexData.LivingMembers(pClan.id)));
        // 存续时间与门第历史最高（用户 2026-11-20）：与档案窗同一份数据层（ClanIndexData），口径一致。
        SetStat(7, ClanIndexData.Duration(record));
        SetStat(8, ClanIndexData.PedigreePeakText(pClan.id));
        // 家风（F5 / T8）：仅在刷新本族世系页时单次只读查询，悬停/触控查看定风年、更易沿革与四轨现分。
        RenderEthosStat(pClan, record);
        // 字辈诗（D209）：整首十六字（前八后八）在字号 8 下放得进值列；旧档的半首由
        // GenerationName.GetPoem 读时补成整首。没有诗仍写「—」，补抽时机归起名路径。
        string poem = GenerationName.GetPoem(pClan);
        SetStat(GenerationStatIndex, poem.Length > 0 ? poem : "—");

        // 出过国王 / 领主：聚合范围 = 本族始祖闭包（与世系图同一份节点集）。
        // 国王任数与领主事实都读账本事实层（v16 / D177），不随正文与城市列表裁剪而变小；
        // 聚合缓存键并入事实层版本，图没变但有人即位时也会重算。
        ClanLineageGraph graph = ClanChiefTable.CachedClanGraph(pClan);
        if (graph == null)
        {
            SetStat(5, unrecorded);
            SetStat(6, unrecorded);
            return;
        }

        long founder_id = pClan.data.founder_actor_id;
        int revision = LineageLedger.HistoryRevision;
        if (!ReferenceEquals(_stat_graph, graph) || _stat_graph_founder != founder_id ||
            _stat_revision != revision)
        {
            _stat_graph = graph;
            _stat_graph_founder = founder_id;
            _stat_revision = revision;
            _stat_kings = 0;
            _stat_lords = 0;
            LineageIdentityIndex identities = new LineageIdentityIndex(pClan);
            foreach (long member_id in graph.nodes.Keys)
            {
                _stat_kings += LineageLedger.ReignCount(member_id);
                if (identities.HasLordship(member_id)) _stat_lords++;
            }
        }

        SetStat(5, string.Format(UiKit.Localize("cn_clan_stat_kings_value", "{0} 任"), _stat_kings));
        SetStat(6, string.Format(UiKit.Localize("cn_clan_stat_lords_value", "{0} 位"), _stat_lords));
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
        _show_tree = true;
        _show_relations = false;
        ApplyTabs();
        if (_list_scroll != null) _list_scroll.gameObject.SetActive(false);
        if (_tree_column != null) _tree_column.gameObject.SetActive(true);
        RenderTree(clan);

        // 定位不再落在窗口里那一栏，而是打开整屏世系图并把人放到中心。
        OpenTreeWindow(pActorId);
        return true;
    }


}