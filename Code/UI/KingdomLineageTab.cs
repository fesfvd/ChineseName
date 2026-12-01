using System;
using System.Collections;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>
/// 王国窗口左侧的「传承」页。
///
/// 注入方式与氏族世系页一致：复用原版未启用的占位页签，没有才克隆；
/// 克隆体加 ignoreLayout 自己算位置，不挤走原版按钮。
///
/// 内容自绘（<see cref="ClanPanelUi"/> 定宽标签 + 文本、奇偶底色、右对齐数值）：
/// A4 裁决后不再逐行实例化原版 <c>ui/KeyValueFieldStats</c>——那个 prefab 的右值列
/// 太窄，长姓名与年份区间会压到左列；自绘才能按列宽截断并保持行高一致。
/// </summary>
internal static class KingdomLineageTab
{
    private const string TabName = "cn_kingdom_lineage_tab";
    private const string ContentName = "cn_kingdom_lineage_content";

    private static WindowMetaTab _tab;
    private static WindowMetaTabButtonsContainer _container;
    private static GameObject _content;
    private static ClanScrollList _scroll_list;
    private static Transform _column;
    private static Transform _content_parent;
    private static RectTransform _window_viewport;
    private static bool _retrying;
    private static float _last_width = -1f;
    private static long _last_kingdom_id = -1L;
    private static DynastyScope _scope = DynastyScope.Current;
    // 列表顶部的分组标题栏（「君主纪略」+ 任数），与上面的原版窗口列表同一套读法。
    // 22 高、上下各留 4、左右各缩 4：不贴窗框、不压表头，也不再像第二条窗口标题。
    private const float SectionHeaderHeight = 22f;
    private const float SectionHeaderTopGap = 4f;
    private const float SectionHeaderBottomGap = 4f;
    // 标题栏铺满滚动列表 host 宽度；行内容自己扣 5px 给滚动指示条。

    private static float _section_header_height = SectionHeaderHeight;
    private static float SectionHeaderReserve
    {
        get { return SectionHeaderTopGap + _section_header_height + SectionHeaderBottomGap; }
    }
    // 原版 windows/list_kingdoms 的标题栏由 UiNativeListHeader 统一克隆。
    private static RectTransform _section_header;
    private static Text _section_header_count;

    // 展开的在位纪略按「王 + 位次」记，重画面板时不会因为重新 Build 而全折回去
    // 用户 2026-11-07：具体在位信息在本纪里看，这一页不再做展开，只留一行一任的核对表。
    private static bool _logged_no_scroll;
    private static bool _logged_no_template;

    /// <summary>切到本页。统计行入口被点时调用。</summary>
    public static void Activate()
    {
        if (_tab == null || _container == null) return;

        try
        {
            _container.showTab(_tab);
            Refresh();
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Lineage] 切换到传承页失败：" + e);
        }
    }

    public static void Ensure(KingdomWindow pWindow)
    {
        if (pWindow == null) return;

        ScrollWindow scroll = pWindow.GetComponentInParent<ScrollWindow>();
        if (scroll == null || scroll.tabs == null)
        {
            if (!_logged_no_scroll)
            {
                _logged_no_scroll = true;
                Debug.LogWarning("[CN_Lineage] 王国窗口找不到 ScrollWindow/tabs，页签无处可插");
            }
            return;
        }

        WindowMetaTab existing = LineageTabKit.FindTab(scroll.tabs, TabName);
        if (existing != null)
        {
            _tab = existing;
            _container = scroll.tabs;
            BindExisting(existing);
            _window_viewport = scroll.transform_viewport;
            _content_parent = _content != null ? _content.transform.parent : null;
            if (_scroll_list != null) _scroll_list.SetSource(scroll.transform_viewport, SectionHeaderReserve);
            // showStatsRows 会在窗口刷新时反复触发；同一个王国、内容还在时不要再重画，
            // 否则每次重画都会把滚动位置弹回顶部，长列表永远滑不到底。
            Kingdom selected = SelectedMetas.selected_kingdom;
            long current_id = selected != null && selected.data != null ? selected.getID() : -1L;
            if (_content == null || _column == null || current_id != _last_kingdom_id) Refresh();
            return;
        }

        WindowMetaTab template = LineageTabKit.FindTemplate(scroll.tabs, TabName);
        if (template == null)
        {
            if (!_logged_no_template)
            {
                _logged_no_template = true;
                Debug.LogWarning("[CN_Lineage] 王国窗口没有可复制的页签模板");
            }
            return;
        }

        if (!LineageTabKit.HasUsableRect(template.transform as RectTransform))
        {
            StartRetry(pWindow);
            return;
        }

        bool reused = true;
        WindowMetaTab tab = LineageTabKit.TryUseHiddenTab(scroll.tabs, TabName, false);

        if (tab == null)
        {
            reused = false;
            tab = LineageTabKit.CloneTab(template, scroll.tabs, TabName, "克隆传承核查页签失败: ");
        }

        if (tab == null) return;

        ConfigureTab(tab, scroll.tabs);

        if (!reused) LineageTabKit.PlaceTab(tab, template, scroll);

        Transform content_parent = ResolveContentParent(scroll, template);
        _content_parent = content_parent;
        _window_viewport = scroll.transform_viewport;

        _content = BuildContent(content_parent, scroll.transform_viewport);
        _content_parent = _content != null ? _content.transform.parent : content_parent;
        tab.tab_elements.Add(_content.transform);
        _content.SetActive(false);

        _tab = tab;
        _container = scroll.tabs;

        Debug.Log("[CN_Lineage] 王国传承页签已注入");
    }

    private static Transform ResolveContentParent(ScrollWindow pScroll, WindowMetaTab pTemplate)
    {
        if (pTemplate.tab_elements != null
            && pTemplate.tab_elements.Count > 0
            && pTemplate.tab_elements[0] != null)
        {
            return pTemplate.tab_elements[0].parent;
        }

        return pScroll.transform_content;
    }

    // ------------------------------------------------------------ 注入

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

            // 就在原版这一栏里排版（D60）：整屏卷面虽然能照抄样稿，却和游戏其它窗口两套风格。
            Refresh();
        });

        pTab.tab_elements.Clear();
        LineageTabKit.ApplyIcon(pTab.gameObject, "ui/Icons/iconKings", "ui/Icons/iconKingdom");

        LineageTabKit.ConfigureTooltip(pTab, "cn_succession_log", "cn_succession_log_desc");
    }

    private static void BindExisting(WindowMetaTab pTab)
    {
        _tab = pTab;
        _content = pTab.tab_elements != null && pTab.tab_elements.Count > 0
            ? pTab.tab_elements[0].gameObject
            : null;

        if (_content != null)
        {
            _scroll_list = _content.GetComponentInChildren<ClanScrollList>(true);
            if (_scroll_list != null)
            {
                ApplyScrollWell(_scroll_list);
                _column = _scroll_list.content;
            }

            if (_column == null)
            {
                Transform column = _content.transform.Find("cn_lineage_column");
                if (column != null) _column = column;
            }

            // 原生标题栏由 UiNativeListHeader 统一命名为 cn_native_header；
            // 自绘兜底仍叫 cn_lineage_header。窗口重开时两种都要能接回来。
            Transform header = _content.transform.Find("cn_lineage_header");
            if (header == null) header = _content.transform.Find("cn_native_header");
            _section_header = header as RectTransform;
            _section_header_count = null;
            if (_section_header != null && _section_header.rect.height >= 14f)
                _section_header_height = _section_header.rect.height;
            if (header != null)
            {
                Transform count = header.Find("cn_lineage_header_count");
                if (count == null) count = header.Find("cn_native_header_count");
                if (count != null) _section_header_count = count.GetComponent<Text>();
            }
        }
    }

    private static void StartRetry(KingdomWindow pWindow)
    {
        if (_retrying) return;
        if (ModClass.Instance == null) return;

        _retrying = true;
        ModClass.Instance.StartCoroutine(Retry(pWindow));
    }

    private static IEnumerator Retry(KingdomWindow pWindow)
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
                Debug.LogWarning("[CN_Lineage] 王国传承页签延迟注入失败：" + e.Message);
            }

            if (_tab != null)
            {
                _retrying = false;
                yield break;
            }
        }

        _retrying = false;
    }

    // ------------------------------------------------------------ 内容

    /// <summary>
    /// 表格宽度就是可见视口宽度，不再从祖先链层层扣边距。
    /// 真正的根因：之前把窗框、父级、视口、祖先的余量叠加扣了四五次，
    /// 结果内容比原版 viewport 窄了约 20 设计单位，右侧自然空一块。
    /// 内容根已经直接挂在 viewport 下，viewport 本身就是裁切区；只需要在窗口被拖出屏幕时
    /// 用 VisibleRightWidth 压一下右缘，正常窗口里应铺满。
    /// </summary>
    private static float ResolveWidth(Transform pParent, RectTransform pViewport)
    {
        RectTransform viewport = pViewport != null ? pViewport : _window_viewport;
        float width = 0f;
        if (viewport != null && viewport.rect.width >= 120f) width = viewport.rect.width;
        else
        {
            RectTransform parent = pParent as RectTransform;
            if (parent != null && parent.rect.width >= 120f) width = parent.rect.width;
        }
        if (width < 120f) width = 360f;

        float available = VisibleRightWidth(viewport);
        if (available >= 120f && available < width) width = available;
        if (width < 200f) width = 200f;
        return width;
    }

    /// <summary>
    /// 从视口左缘到「屏幕右缘与窗框右缘的更近者」还剩多少宽度（Canvas 本地单位）。
    /// 只算矩形宽度不够：窗口本身可能被拖到屏幕右侧，宽度合法但右半边在屏幕外。
    /// </summary>
    private static float VisibleRightWidth(RectTransform pViewport)
    {
        if (pViewport == null) return float.MaxValue;
        Canvas canvas = pViewport.GetComponentInParent<Canvas>();
        if (canvas == null) return float.MaxValue;

        Camera camera = UiKit.EventCamera(canvas);
        Vector3[] corners = new Vector3[4];
        pViewport.GetWorldCorners(corners);
        Vector2 left = RectTransformUtility.WorldToScreenPoint(camera, corners[0]);
        Vector2 right = RectTransformUtility.WorldToScreenPoint(camera, corners[2]);
        float limit = Mathf.Min(Screen.width, right.x);

        float scale = canvas.scaleFactor > 0.01f ? canvas.scaleFactor : 1f;
        return (limit - left.x - 2f) / scale;
    }

    /// <summary>
    /// 列表分组标题栏：一条薄栏，左王冠、中标题、右任数。
    /// 22 高、上下各留 4、左右各缩 4；只留左端一个图标，右端只放计数，
    /// 避免和窗口标题「梁王朝」抢层级，也避免两端各一枚王冠显得像奖杯框。
    /// </summary>
    private static RectTransform BuildSectionHeader(Transform pParent, float pWidth)
    {
        RectTransform native = TryBuildNativeHeader(pParent, pWidth);
        if (native != null) return native;
        return BuildFallbackHeader(pParent, pWidth);
    }

    /// <summary>
    /// 直接克隆原版 windows/list_kingdoms 的标题栏：底图、左右图标、计数槽位、标题字体全部沿用，
    /// 只把标题换成「君主纪略」、计数换成「N 任」。原版 prefab 缺少或字段取不到时退回自绘。
    /// </summary>
    private static RectTransform TryBuildNativeHeader(Transform pParent, float pWidth)
    {
        Text counter;
        float height;
        RectTransform rect = UiNativeListHeader.Build(pParent, pWidth,
            "cn_kingdom_chronicle_header",
            UiKit.Localize("cn_kingdom_chronicle_header", "君主纪略"),
            "ui/Icons/iconKingdomList", UiPalette.DetailSize,
            out counter, out height);
        if (rect == null) return null;

        _section_header_height = height;
        _section_header_count = counter;
        if (_section_header_count != null)
        {
            _section_header_count.color = UiPalette.SlabInkMuted;
            _section_header_count.supportRichText = false;
        }
        Debug.Log("[CN_Lineage] 君主纪略标题栏：克隆原版 list_kingdoms title_list，高 " + height);
        return rect;
    }

    private static RectTransform BuildFallbackHeader(Transform pParent, float pWidth)
    {
        _section_header_height = SectionHeaderHeight;
        float bandWidth = Mathf.Max(80f, pWidth);
        GameObject band = new GameObject("cn_lineage_header", typeof(RectTransform), typeof(Image));
        band.transform.SetParent(pParent, false);

        RectTransform rect = band.GetComponent<RectTransform>();
        UiKit.AnchorTopLeft(rect);
        rect.anchoredPosition = new Vector2(0f, -SectionHeaderTopGap);
        rect.sizeDelta = new Vector2(bandWidth, SectionHeaderHeight);

        Image background = band.GetComponent<Image>();
        background.sprite = UiChrome.RecessWell(true);
        background.type = Image.Type.Sliced;
        background.color = Color.white;
        background.raycastTarget = false;

        UiKit.Hairline(band.transform, 1f, 0f, Mathf.Max(0f, bandWidth - 2f), UiPalette.BronzeDim);
        UiKit.Hairline(band.transform, 1f, SectionHeaderHeight - 1f, Mathf.Max(0f, bandWidth - 2f), UiPalette.Bronze);

        // 左端王冠：直接贴在暗石凹条上，克制不抢层级。
        Sprite icon = SpriteTextureLoader.getSprite("ui/Icons/iconKings");
        if (icon == null) icon = SpriteTextureLoader.getSprite("ui/Icons/iconKingdom");
        if (icon != null)
        {
            GameObject iconObject = new GameObject("cn_lineage_header_icon",
                typeof(RectTransform), typeof(Image));
            iconObject.transform.SetParent(band.transform, false);
            RectTransform iconRect = iconObject.GetComponent<RectTransform>();
            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0f, 0.5f);
            iconRect.pivot = new Vector2(0f, 0.5f);
            iconRect.anchoredPosition = new Vector2(7f, 0f);
            iconRect.sizeDelta = new Vector2(14f, 14f);
            Image image = iconObject.GetComponent<Image>();
            image.sprite = icon;
            image.preserveAspect = true;
            image.raycastTarget = false;
        }

        Text title = UiKit.Label(band.transform,
            UiKit.Localize("cn_kingdom_chronicle_header", "君主纪略"),
            KingdomLineageTable.PageFontSize, TextAnchor.MiddleCenter, UiPalette.SlabGold, bandWidth - 120f,
            SectionHeaderHeight, UiFontRole.Title);
        title.gameObject.name = "cn_lineage_header_title";
        title.supportRichText = false;
        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0f, 0f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.offsetMin = new Vector2(32f, 0f);
        titleRect.offsetMax = new Vector2(-70f, 0f);
        title.raycastTarget = false;

        _section_header_count = UiKit.Label(band.transform, string.Empty,
            KingdomLineageTable.PageFontSize, TextAnchor.MiddleRight, UiPalette.SlabInkMuted, 54f,
            SectionHeaderHeight, UiFontRole.Body);
        _section_header_count.gameObject.name = "cn_lineage_header_count";
        _section_header_count.supportRichText = false;
        RectTransform countRect = _section_header_count.rectTransform;
        countRect.anchorMin = countRect.anchorMax = new Vector2(1f, 0.5f);
        countRect.pivot = new Vector2(1f, 0.5f);
        countRect.anchoredPosition = new Vector2(-10f, 0f);
        countRect.sizeDelta = new Vector2(54f, SectionHeaderHeight);
        _section_header_count.raycastTarget = false;

        return rect;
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

    private static GameObject BuildContent(Transform pParent, RectTransform pWindowViewport)
    {
        // 拉伸铺满内容区并贴顶。前两版的教训：
        //   自算「父容器中心」→ 内容压到窗框外；
        //   照抄原版统计元素的位置 → 原版统计内容在窗口里是居中的，整页内容就从窗口中间开始，上面空一截。
        // 内容区顶就是窗口内容区的顶，直接贴上去。
        float width = ResolveWidth(pParent, pWindowViewport);

        // 直接挂到可见视口，而不是原版页内容的父级：页容器可能比视口宽/向右偏移，
        // 只改宽度不改坐标，表格仍会整块从右边顶出去。
        Transform hostParent = pWindowViewport != null ? (Transform)pWindowViewport : pParent;
        GameObject root = new GameObject(ContentName, typeof(RectTransform));
        root.transform.SetParent(hostParent, false);

        RectTransform rect = root.GetComponent<RectTransform>();
        UiKit.AnchorTopLeft(rect);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(width, 0f);

        LayoutElement element = root.AddComponent<LayoutElement>();
        element.ignoreLayout = true;

        // 顶部固定分组标题栏（仿原版「所有王国」条）：标题居中，左端王冠图标，右端任数。
        // 它在滚动区之外，列表再长也不会把标题滚走。
        _section_header = BuildSectionHeader(root.transform, width);

        // 列表自带滚动。原版窗口的内容区撑不开（本页根 ignoreLayout，外层布局组看不见它），
        // 二十多任王直接画到窗口外面且手指拖不动，所以不再指望外层 ScrollRect。
        // 预留「上留白 + 标题栏 + 下留白」，列表从它下面开始。
        // 0 = 右侧指示条改为覆盖在列表上，不再吃掉 5px 行宽；行内自己留 RightTextPad。
        _scroll_list = ClanScrollList.Create(root.transform, pWindowViewport, width,
            SectionHeaderReserve, 0f, "cn_lineage_scroll", 0f);
        ApplyScrollWell(_scroll_list);
        RectTransform list_host = _scroll_list.transform as RectTransform;
        if (list_host != null)
            UiKit.TopLeft(list_host, 0f, SectionHeaderReserve, width, list_host.sizeDelta.y);

        _column = _scroll_list.content;
        _column.name = "cn_lineage_column";

        // 行宽跟列走：不控制宽度的话，行保持 prefab 自己的宽度，右列数值会顶到窗口边
        VerticalLayoutGroup group = _column.GetComponent<VerticalLayoutGroup>();
        group.childControlWidth = true;

        return root;
    }

    // 行高、列宽、条纹与配色从 2026-11-09 起只有一份：Code/UI/KingdomLineageTable.cs。
    // 内嵌页签与独立宽窗共用它，两边不再各留一套常量。

    public static void Refresh()
    {
        Refresh(true);
    }

    /// <summary>
    /// 重画整页。pResetScroll = false 用于「展开/折叠某一任」：
    /// 这种操作只是往列表里插几行，滚回顶部会把玩家刚点的那一行弹出视野。
    /// </summary>
    public static void Refresh(bool pResetScroll)
    {
        if (_column == null) return;

        Kingdom kingdom = SelectedMetas.selected_kingdom;
        if (kingdom == null || kingdom.data == null) return;
        if (_last_kingdom_id != kingdom.getID()) _scope = DynastyScope.Current;
        _last_kingdom_id = kingdom.getID();

        ClanPanelUi.Clear(_column);

        // 每次重画都按实时窗口重算宽度：页签内容可能是在窗口还没布好时建的，
        // 初值一旦偏大，之后不重算就会永久溢出（用户 2026-11-07 复现）。
        float targetWidth = ResolveWidth(_content_parent, _window_viewport);
        float width;
        if (_scroll_list != null)
        {
            _scroll_list.SetWidth(targetWidth);
            width = _scroll_list.ListWidth;
        }
        else
        {
            RectTransform list_rect = (_column as RectTransform) ?? _column.GetComponent<RectTransform>();
            width = list_rect != null ? list_rect.rect.width : Mathf.Max(200f, targetWidth - 5f);
        }
        if (width < 80f) width = 200f;
        if (Mathf.Abs(width - _last_width) > 0.5f)
        {
            _last_width = width;
            RectTransform vp = _window_viewport;
            RectTransform parent = _content_parent as RectTransform;
            Debug.Log("[CN_Lineage] 传承表宽度 viewport=" +
                (vp != null ? vp.rect.width.ToString("0.0") : "无") + " parent=" +
                (parent != null ? parent.rect.width.ToString("0.0") : "无") +
                " chosen=" + width.ToString("0.0") + " screen=" + Screen.width +
                " rightAvail=" + VisibleRightWidth(vp).ToString("0.0") +
                " target=" + targetWidth.ToString("0.0") +
                " header=" + (_section_header != null ? _section_header.rect.width.ToString("0.0") : "无"));
        }

        LedgerSummary summary;
        List<LedgerRow> rows = LineageReport.Build(kingdom, out summary, _scope);

        if (_section_header != null)
            _section_header.sizeDelta = new Vector2(
                Mathf.Max(80f, targetWidth), _section_header_height);
        if (_section_header_count != null)
        {
            _section_header_count.color = UiPalette.SlabInkMuted;
            _section_header_count.text = string.Format(
                _scope == DynastyScope.All
                    ? UiKit.Localize("cn_kingdom_chronicle_count_all", "历代 {0} 任")
                    : UiKit.Localize("cn_kingdom_chronicle_count_current", "本朝 {0} 任"),
                summary.total);
        }

        // 表头 → 数据行 → 页脚全部走共享画法（KingdomLineageTable）：
        // 页签与独立宽窗同源，列宽、条纹、行图标、右列配色才不会两边各画一套。
        KingdomLineageTable.Writer writer = new KingdomLineageTable.Writer(_column, width, false, rows);
        writer.Header(UiKit.Localize("cn_ledger_header_name", "帝系"),
            UiKit.Localize("cn_ledger_header_relation", "承继"));

        if (rows.Count == 0)
            writer.Empty(UiKit.Localize("cn_ledger_empty", "尚无继位记录"));

        LedgerRow previous = null;
        foreach (LedgerRow row in rows)
        {
            if (row.StartsSection(_scope, previous))
            {
                writer.DynastyRow(row);
            }
            previous = row;

            writer.Row(row, OpenLineage);
        }

        writer.Divider();

        writer.Footer(UiKit.Localize("cn_ledger_overview", "传承概况"), summary.ShortText(),
            UiPalette.SlabInkMuted, null);

        // 双击进宗谱必须有可见提示：只挂 tooltip 的话，不悬停就发现不了（D167）。
        writer.Footer(UiKit.Localize("cn_ledger_entry", "宗谱"),
            UiKit.Localize("cn_ledger_entry_hint", "双击任一行 · 展开世系"),
            UiPalette.SlabInkMuted, null);

        writer.Footer(UiKit.Localize("cn_ledger_scope", "范围"),
            _scope == DynastyScope.All
                ? UiKit.Localize("cn_ledger_scope_all", "历代全史")
                : UiKit.Localize("cn_ledger_scope_current", "本朝"),
            UiPalette.SlabGold, ToggleScope);

        // 本纪：整屏卷轴。与这一页同源（LineageReport.Build），但当成史传读，不是核对表。
        writer.Footer(UiKit.Localize("cn_kingdom_lineage_chronicle", "本纪"),
            UiKit.Localize("cn_kingdom_lineage_chronicle_hint", "整屏卷轴 · 逐年编年"),
            UiPalette.SlabInk, delegate
        {
            if (_content == null) return;
            ChronicleWindow.Open(SelectedMetas.selected_kingdom, _content.transform, _scope);
        });

        // 国史：国号沿革、朝代、邦国关系、终局；亡国后仍可查（D103/F）。
        writer.Footer(UiKit.Localize("cn_kingdom_lineage_country", "国史"),
            UiKit.Localize("cn_kingdom_lineage_country_hint", "沿革 · 国号 · 亡国"),
            UiPalette.SlabInk, delegate
        {
            Kingdom selected = SelectedMetas.selected_kingdom;
            if (selected == null || _content == null) return;
            CountryHistoryWindow.Open(selected.getID(), _content.transform);
        });

        writer.Footer(UiKit.Localize("cn_temple_title", "太庙"),
            UiKit.Localize("cn_temple_entry_hint", "正殿 · 昭穆 · 两庑配享"), UiPalette.SlabInk, delegate
        {
            Kingdom selected = SelectedMetas.selected_kingdom;
            if (selected == null || _content == null) return;
            TempleHallWindow.Open(selected.getID(), _content.transform);
        });

        writer.Footer(UiKit.Localize("cn_lingyan_title", "凌烟阁"),
            UiKit.Localize("cn_lingyan_entry_hint", "功臣绘像 · 生前可瞻"), UiPalette.SlabInk, delegate
        {
            Kingdom selected = SelectedMetas.selected_kingdom;
            if (selected == null || _content == null) return;
            LingyanGalleryWindow.Open(selected.getID(), _content.transform);
        });

        writer.Footer(UiKit.Localize("cn_ledger_export", "导出文本"),
            UiKit.Localize("cn_ledger_export_hint", "写入存档目录"), UiPalette.SlabInk, delegate
        {
            string path = LineageReport.Export(SelectedMetas.selected_kingdom, _scope);
            if (string.IsNullOrEmpty(path))
            {
                WorldTip.showNowTop(UiKit.Localize("cn_chronicle_export_failed", "导出失败，详见日志"), false);
                return;
            }

            WorldTip.showNowTop(UiKit.Localize("cn_chronicle_export_done", "已导出：") + path, false);
            Debug.Log("[CN_Lineage] 传承核查导出：" + path);
        });

        // 宽窗（形态 B）：原页签一字不动，另开一扇同数据的大窗；关窗回到这里。
        writer.Footer(UiKit.Localize("cn_ledger_wide", "宽窗"),
            UiKit.Localize("cn_ledger_wide_hint", "独立大窗 · 全表 · 法统"), UiPalette.SlabInk, delegate
        {
            Kingdom selected = SelectedMetas.selected_kingdom;
            if (selected == null || _content == null) return;
            KingdomLineageWindow.Open(selected.getID(), _content.transform);
        });

        if (_content != null) UiKit.ApplyFont(_content.transform);
        if (pResetScroll && _scroll_list != null) _scroll_list.ResetToTop();

        RectTransform column_rect = _column as RectTransform;
        if (column_rect != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(column_rect);
            // 行多时 ContentSizeFitter 要等布局真正刷完，ScrollRect 才知道内容有多高；
            // 不强制刷一次，末几行会永远滚不到。
            Canvas.ForceUpdateCanvases();
        }
    }

    private static void ToggleScope()
    {
        _scope = _scope == DynastyScope.All ? DynastyScope.Current : DynastyScope.All;
        Refresh();
    }

    /// <summary>双击一任进宗谱：与宽窗、本纪共用 <see cref="LineageEntry"/>，只换挂靠的父节点。</summary>
    private static void OpenLineage(LedgerRow pRow)
    {
        Transform parent = _window_viewport != null ? (Transform)_window_viewport : _content_parent;
        LineageEntry.Open(pRow, parent, "纪略");
    }
}
