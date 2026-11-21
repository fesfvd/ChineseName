using System;
using System.Collections;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.lineage;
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
    // 宗谱卡片：标题 + 金线 + 一行引子，整块可点（D153 起两行数据挪到卡片下的统计行）。
    private const float CardHeight = 48f;
    // 卡片下按原版统计页的行式排基础统计：一行一项，标签左、值右，楷体值 + 宋体标签。
    // 明细口径只读账本谱系（始祖闭包），与世系图同源，不新增持久字段。
    private const float StatTop = 52f;
    private const float StatRowHeight = 17f;
    private const int StatCount = 9;
    private const float StatNoteHeight = 16f;
    private const float TreeHostHeight = StatTop + StatRowHeight * StatCount + StatNoteHeight + 8f;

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
        Transform switches = _content.transform.Find("cn_switch_row");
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

        // 概况行原先单独占一行（「已记录 8 人 · 点击按钮打开整屏世系图」），
        // 只在世系图页才有意义，现在并进下面的宗谱卡片，列表页多出 18px 给宗子行。
        // 页签行走 UiTabs：它自己绝对定位，绝不进布局组——布局组 childControl 关掉时
        // 子物体会保留 100×100 的默认尺寸，两颗页签会被撑成两块大板，字与金线全看不见（D35）。
        RectTransform switch_row = UiTabs.CreateRow(root.transform, "cn_switch_row", _panel_width);

        // 四块等宽：66×4 + 6×3 = 282 会顶出 268 的栏宽，按栏宽均分，窄窗也不会把第四块挤到框外。
        float tab_width = Mathf.Floor((_panel_width - UiPalette.TabGap * 3f) / 4f);
        // 按钮名保留旧名：BindExisting 靠它把热重载后的旧按钮接回来。
        _list_button = UiTabs.Add(switch_row, "cn_history_list_button",
            ClanLineageCanvas.L("cn_clan_history_chiefs", "历代宗子"), 0, delegate { SetView(ListView); },
            tab_width, UiPalette.TabHeight, UiPalette.BodySize);
        _tree_button = UiTabs.Add(switch_row, "cn_history_tree_button",
            ClanLineageCanvas.L("cn_clan_history_tree", "世系图"), 1, delegate { SetView(TreeView); },
            tab_width, UiPalette.TabHeight, UiPalette.BodySize);
        _clan_tree_button = UiTabs.Add(switch_row, "cn_clan_tree_button",
            ClanLineageCanvas.L("cn_clan_tree_tab", "大宗小宗"), 2, delegate { OpenClanTreeWindow(); },
            tab_width, UiPalette.TabHeight, UiPalette.BodySize);
        _relation_button = UiTabs.Add(switch_row, "cn_history_relation_button",
            ClanLineageCanvas.L("cn_clan_history_relations", "姻亲"), 3, delegate { SetView(RelationView); },
            tab_width, UiPalette.TabHeight, UiPalette.BodySize);

        // 列表自己带滚动：原版窗口撑不开内容区，行多了会画到窗口外面且拖不动。
        _list_scroll = ClanScrollList.Create(root.transform, pWindowViewport, _panel_width,
            ListReserved, 1f, "cn_scroll_list");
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

    private static float ResolvePanelWidth(Transform pParent)
    {
        RectTransform rect = pParent as RectTransform;
        if (rect == null) return PanelWidth;

        float width = rect.rect.width;
        if (width < 120f) width = PanelWidth;

        return Mathf.Clamp(width - 4f, 180f, 320f);
    }

    /// <summary>
    /// 「宗谱」卡片：一块漆底、一道金线、一行引子。整块都能点，点开就是占满屏幕的谱系图。
    /// 始祖、立族、世数、人数自 D153 起排在卡片下面的统计行里，不再挤在卡内。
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
        rect.offsetMin = new Vector2(0f, -(CardHeight - 2f));
        rect.offsetMax = new Vector2(0f, -2f);

        float inner = _panel_width - 16f;

        Text title = ClanPanelUi.Label(card.transform,
            ClanLineageCanvas.L("cn_lineage_chronicle", "宗谱"), 8, TextAnchor.MiddleCenter,
            ClanPanelUi.GoldColor, inner, 18f);
        title.raycastTarget = false;
        RectTransform titleRect = title.rectTransform;
        UiKit.AnchorTopLeft(titleRect);
        titleRect.anchoredPosition = new Vector2(8f, -4f);
        titleRect.sizeDelta = new Vector2(inner, 18f);

        ClanPanelUi.Hairline(card.transform, 8f, 23f, inner, ClanPanelUi.RuleColor);

        Text hint = ClanPanelUi.Label(card.transform,
            ClanLineageCanvas.L("cn_lineage_chronicle_hint", "点此展卷 · 整屏宗谱"), 8,
            TextAnchor.MiddleRight, UiPalette.Hint, inner, 12f);
        hint.raycastTarget = false;
        UiKit.TopLeft(hint.rectTransform, 8f, 25f, inner, 12f);
    }

    /// <summary>
    /// 卡片下的基础统计：标签宋体、值楷体，一行一项，行式同原版统计页（标签左、值右）。
    /// 值每次 Refresh 重算；标签只在建页时落一次。
    /// </summary>
    private static void BuildChronicleStats(Transform pParent)
    {
        GameObject block = new GameObject("cn_chronicle_stats", typeof(RectTransform));
        block.transform.SetParent(pParent, false);
        RectTransform rect = block.transform as RectTransform;
        UiKit.AnchorTopLeft(rect);
        rect.anchoredPosition = new Vector2(0f, -StatTop);
        rect.sizeDelta = new Vector2(_panel_width, StatRowHeight * StatCount + 1f);

        float label_width = Mathf.Clamp(_panel_width * 0.42f, 52f, 84f);
        for (int i = 0; i < StatCount; i++)
        {
            GameObject row = new GameObject("cn_chronicle_stat_row_" + i, typeof(RectTransform), typeof(Image));
            row.transform.SetParent(block.transform, false);
            RectTransform row_rect = row.transform as RectTransform;
            UiKit.TopLeft(row_rect, 0f, i * StatRowHeight, _panel_width, StatRowHeight);

            Image background = row.GetComponent<Image>();
            background.color = i % 2 == 0 ? UiPalette.TableRow : UiPalette.TableRowAlt;
            background.raycastTarget = false;

            UiKit.TextAt(row.transform, ChronicleStatLabel(i), UiPalette.DetailSize, TextAnchor.MiddleLeft,
                ClanPanelUi.MutedColor, 6f, 0f, label_width, StatRowHeight, UiFontRole.Body);

            float value_x = 6f + label_width;
            Text value = UiKit.TextAt(row.transform, string.Empty, UiPalette.DetailSize,
                TextAnchor.MiddleRight, ClanPanelUi.TextColor, value_x, 0f,
                Mathf.Max(30f, _panel_width - value_x - 6f), StatRowHeight, UiFontRole.Title);
            value.name = "cn_chronicle_stat_" + i;
            value.horizontalOverflow = HorizontalWrapMode.Wrap;
            value.verticalOverflow = VerticalWrapMode.Truncate;
            value.raycastTarget = false;
            _stat_values[i] = value;

            if (i < StatCount - 1)
                UiKit.Hairline(block.transform, 6f, (i + 1) * StatRowHeight - 1f,
                    Mathf.Max(20f, _panel_width - 12f), ClanPanelUi.RuleColor);
        }

        // 口径小注：范围只到本族始祖闭包；旧档的首领与任期只补到存档里尚存的部分。
        Text note = UiKit.TextAt(block.transform,
            ClanLineageCanvas.L("cn_clan_stat_reign_bound",
                "图外族人不计；旧档只含存档里尚存的首领与任期"),
            UiPalette.NoteSize, TextAnchor.UpperLeft, ClanPanelUi.MutedColor,
            6f, StatRowHeight * StatCount + 2f, Mathf.Max(20f, _panel_width - 12f), StatNoteHeight);
        note.name = "cn_clan_stat_note";
        note.horizontalOverflow = HorizontalWrapMode.Wrap;
        note.verticalOverflow = VerticalWrapMode.Truncate;
        note.raycastTarget = false;
        UiKit.TopLeft(note.rectTransform, 6f, StatRowHeight * StatCount + 2f,
            Mathf.Max(20f, _panel_width - 12f), StatNoteHeight);
    }

    private static string ChronicleStatLabel(int pIndex)
    {
        switch (pIndex)
        {
            case 0: return ClanLineageCanvas.L("cn_clan_index_founder", "始祖");
            case 1: return ClanLineageCanvas.L("cn_clan_stat_founded", "立族");
            case 2: return ClanLineageCanvas.L("cn_clan_stat_generations", "传世");
            case 3: return ClanLineageCanvas.L("cn_clan_stat_total", "历史族人总计");
            case 4: return ClanLineageCanvas.L("cn_clan_stat_living", "现存族人");
            case 5: return ClanLineageCanvas.L("cn_clan_stat_kings", "历代国君");
            case 6: return ClanLineageCanvas.L("cn_clan_stat_lords", "历代太守");
            case 7: return ClanLineageCanvas.L("cn_clan_stat_duration", "存续时间");
            default: return ClanLineageCanvas.L("cn_clan_stat_pedigree", "门第最高");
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
    }

    /// <summary>四块页签的选中态：任一张开，另两张都归位。</summary>
    private static void ApplyTabs()
    {
        UiTabs.ApplyLook(_list_button, !_show_tree && !_show_relations);
        UiTabs.ApplyLook(_tree_button, _show_tree);
        UiTabs.ApplyLook(_clan_tree_button, false);
        UiTabs.ApplyLook(_relation_button, _show_relations);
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

        writer.Footer(ClanLineageCanvas.L("cn_clan_history_wide", "宽窗"),
            ClanLineageCanvas.L("cn_clan_history_wide_hint", "独立大窗"),
            ClanPanelUi.TextColor, delegate { OpenWideWindow(); });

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

    private const float RelationRowHeight = 18f;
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
            ClanPanelUi.Label(_list_column,
                ClanLineageCanvas.L("cn_clan_index_no_relations", "账本里没有这一族的通婚或分家记录"),
                UiPalette.DetailSize, TextAnchor.MiddleLeft, ClanPanelUi.MutedColor, width, 18f);
        }
        else
        {
            RelationHeader(width);
            for (int i = 0; i < relations.Count; i++) RelationRow(width, i, relations[i]);
            ClanPanelUi.Label(_list_column,
                ClanLineageCanvas.L("cn_clan_history_relations_hint", "† 已亡的对族只留记录 · 点族名切到该族"),
                UiPalette.NoteSize, TextAnchor.MiddleLeft, ClanPanelUi.MutedColor, width, 16f);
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
        RectTransform rect = NewRelationRow(pWidth, 14f, UiPalette.Transparent, null).transform as RectTransform;
        ClanPanelUi.AnchoredText(rect, ClanLineageCanvas.L("cn_clan_history_relation_kind", "关系"), 8,
            TextAnchor.MiddleLeft, ClanPanelUi.MutedColor, 6f, -1f, RelationKindWidth, 12f);
        ClanPanelUi.AnchoredText(rect, ClanLineageCanvas.L("cn_clan_history_relation_peer", "氏族"), 8,
            TextAnchor.MiddleLeft, ClanPanelUi.MutedColor, RelationKindWidth + 4f, -1f,
            Mathf.Max(30f, pWidth - RelationKindWidth - RelationYearWidth - 12f), 12f);
        ClanPanelUi.AnchoredText(rect, ClanLineageCanvas.L("cn_clan_history_relation_year", "年份"), 8,
            TextAnchor.MiddleRight, ClanPanelUi.MutedColor,
            pWidth - RelationYearWidth - 6f, -1f, RelationYearWidth, 12f);
    }

    private static void RelationRow(float pWidth, int pIndex, ClanIndexData.Relation pRelation)
    {
        Clan peer = LiveClan(pRelation.peerId);
        bool openable = !pRelation.peerEnded && peer != null;
        Color band = pIndex % 2 == 0 ? UiPalette.Row : UiPalette.RowAlt;
        long peer_id = pRelation.peerId;
        UnityAction click = openable ? new UnityAction(delegate { OpenPeerClan(peer_id); }) : null;
        RectTransform rect = NewRelationRow(pWidth, RelationRowHeight, band, click).transform as RectTransform;

        float text_height = RelationRowHeight - 2f;
        ClanPanelUi.AnchoredText(rect,
            pRelation.marriage
                ? ClanLineageCanvas.L("cn_clan_index_peer_marriage", "通婚")
                : ClanLineageCanvas.L("cn_clan_index_peer_branch", "分家"),
            8, TextAnchor.MiddleLeft,
            pRelation.marriage ? UiPalette.Gold : ClanPanelUi.MutedColor,
            6f, -1f, RelationKindWidth, text_height);

        float name_width = Mathf.Max(30f, pWidth - RelationKindWidth - RelationYearWidth - 12f);
        string name = (pRelation.peerEnded ? "† " : string.Empty) + pRelation.peerName;
        ClanPanelUi.AnchoredText(rect, UiTextFit.Fit(name, name, name_width, 8), 8,
            TextAnchor.MiddleLeft, pRelation.peerEnded ? ClanPanelUi.MutedColor : ClanPanelUi.TextColor,
            RelationKindWidth + 4f, -1f, name_width, text_height);

        if (pRelation.year > 0)
        {
            ClanPanelUi.AnchoredText(rect,
                string.Format(ClanLineageCanvas.L("cn_clan_index_years", "{0} 年"), pRelation.year), 8,
                TextAnchor.MiddleRight, ClanPanelUi.MutedColor,
                pWidth - RelationYearWidth - 6f, -1f, RelationYearWidth, text_height);
        }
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
            UiHover.Attach(background, pColor);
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
        string unrecorded = ClanLineageCanvas.L("cn_clan_index_unrecorded", "未载");

        SetStat(0, string.IsNullOrEmpty(founder) ? unrecorded : founder);
        SetStat(1, record != null && record.foundedKnown
            ? string.Format(ClanLineageCanvas.L("cn_clan_index_years", "{0} 年"), record.foundedYear)
            : unrecorded);
        SetStat(2, string.Format(ClanLineageCanvas.L("cn_clan_stat_generations_value", "传 {0} 世"),
            Mathf.Max(1, deepest)));
        SetStat(3, string.Format(ClanLineageCanvas.L("cn_clan_index_people", "{0} 人"), count));
        SetStat(4, string.Format(ClanLineageCanvas.L("cn_clan_index_people", "{0} 人"),
            ClanIndexData.LivingMembers(pClan.id)));
        // 存续时间与门第历史最高（用户 2026-11-20）：与档案窗同一份数据层（ClanIndexData），口径一致。
        SetStat(7, ClanIndexData.Duration(record));
        SetStat(8, ClanIndexData.PedigreePeakText(pClan.id));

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

        SetStat(5, string.Format(ClanLineageCanvas.L("cn_clan_stat_kings_value", "{0} 任"), _stat_kings));
        SetStat(6, string.Format(ClanLineageCanvas.L("cn_clan_stat_lords_value", "{0} 位"), _stat_lords));
    }

    /// <summary>统计值统一走截断：窄栏里长族名只截不合，行高固定。</summary>
    private static void SetStat(int pIndex, string pText)
    {
        if (_stat_values == null || pIndex < 0 || pIndex >= _stat_values.Length) return;
        Text text = _stat_values[pIndex];
        if (text == null) return;
        text.text = UiTextFit.Fit(pText, string.Empty, text.rectTransform.rect.width, UiPalette.DetailSize);
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.raycastTarget = false;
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