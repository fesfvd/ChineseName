using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.debug;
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
/// 内容刻意不做自绘表格，而是逐行实例化原版 <c>ui/KeyValueFieldStats</c>——
/// 与统计页同一套 prefab、同一套奇偶底色、同一套右侧数值配色，
/// 这样看起来就是原版自带的一页，而不是外挂的一个界面。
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
    private static int _row_index;
    private static bool _retrying;

    // 展开的在位纪略按「王 + 位次」记，重画面板时不会因为重新 Build 而全折回去
    private static readonly HashSet<string> _expanded = new HashSet<string>();
    private static long _expanded_kingdom = -1L;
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

        WindowMetaTab existing = FindTab(scroll.tabs);
        if (existing != null)
        {
            _tab = existing;
            _container = scroll.tabs;
            BindExisting(existing);
            if (_scroll_list != null) _scroll_list.SetSource(scroll.transform_viewport, 0f);
            Refresh();
            return;
        }

        WindowMetaTab template = FindTemplate(scroll.tabs);
        if (template == null)
        {
            if (!_logged_no_template)
            {
                _logged_no_template = true;
                Debug.LogWarning("[CN_Lineage] 王国窗口没有可复制的页签模板");
            }
            return;
        }

        if (!HasUsableRect(template.transform as RectTransform))
        {
            StartRetry(pWindow);
            return;
        }

        bool reused = true;
        WindowMetaTab tab = TryUseHiddenTab(scroll.tabs);

        if (tab == null)
        {
            reused = false;
            tab = CloneTab(template, scroll.tabs);
        }

        if (tab == null) return;

        ConfigureTab(tab, scroll.tabs);

        if (!reused) PlaceTab(tab, template, scroll);

        Transform content_parent = ResolveContentParent(scroll, template);

        _content = BuildContent(content_parent, scroll.transform_viewport);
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

    private static WindowMetaTab FindTab(WindowMetaTabButtonsContainer pContainer)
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

    /// <summary>
    /// 原版侧栏里有未启用的条件页签，它们留下的空槽就在图标条上部。
    /// 复用最靠上的一个：位置天然正确，不会把新按钮追加到条末端、掉到窗口外。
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

            // 克隆体会继承模板的 DragOrderElement 与 LocalizedText：前者激活时重复挂 Canvas，
            // 后者 key 为空时激活即 getText(null) 抛异常、整局卡死。先关掉拆干净再激活。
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
            ModClass.LogWarning("克隆传承核查页签失败: " + exception);
            if (go != null) UnityEngine.Object.Destroy(go);
            return null;
        }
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

            // 核查页按样稿重排成整屏卷面：原版右栏 268 宽放不下两行式行 + 三列右对齐，
            // 所以选中这个页签就弹窗，栏里那份紧凑表留着当兜底。
            Kingdom kingdom = SelectedMetas.selected_kingdom;
            if (kingdom == null || KingdomLedgerWindow.IsOpen) return;
            KingdomLedgerWindow.Open(kingdom, _content != null ? _content.transform : pTab.transform);
        });

        pTab.tab_elements.Clear();
        ApplyIcon(pTab.gameObject);

        TipButton tip = pTab.GetComponent<TipButton>();
        if (tip != null)
        {
            tip.enabled = true;
            tip.textOnClick = "cn_succession_log";
            tip.textOnClickDescription = "cn_succession_log_desc";
        }
    }

    private static void ApplyIcon(GameObject pTabObject)
    {
        Sprite sprite = SpriteTextureLoader.getSprite("ui/Icons/iconKings");
        if (sprite == null) sprite = SpriteTextureLoader.getSprite("ui/Icons/iconKingdom");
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
    /// 步距不能拿模板高度猜——不同页签高度不一样，按高度加 2px 会算出一个偏大的间距，
    /// 结果就是"按钮落到窗口下沿外面、中间还空一块"。
    /// 这里改成量两个现存页签之间的真实间距，再用它推下一格。
    /// </summary>
    private static void PlaceTab(WindowMetaTab pTab, WindowMetaTab pTemplate, ScrollWindow pScroll)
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

        // 底部放不下时不要掉出窗口外：先试紧贴最后一个按钮，还不行就挪到列表最上面。
        if (pScroll != null)
        {
            RectTransform window_rect = pScroll.transform as RectTransform;
            if (window_rect != null)
            {
                Vector3 bottom_world = window_rect.TransformPoint(new Vector3(0f, window_rect.rect.yMin, 0f));
                float bottom_local = parent.InverseTransformPoint(bottom_world).y;

                float height = tab_rect.rect.height > 1f ? tab_rect.rect.height : 20f;
                if (target - height * 0.5f < bottom_local)
                {
                    float snug = lowest < float.MaxValue ? lowest - height : target;

                    if (snug - height * 0.5f >= bottom_local)
                    {
                        target = snug;
                    }
                    else
                    {
                        float highest = float.MinValue;
                        for (int i = 0; i < parent.childCount; i++)
                        {
                            RectTransform child = parent.GetChild(i) as RectTransform;
                            if (child == null || child == tab_rect || !child.gameObject.activeSelf) continue;
                            if (child.rect.height < 1f) continue;
                            if (child.anchoredPosition.y > highest) highest = child.anchoredPosition.y;
                        }

                        if (highest > float.MinValue) target = highest + step;
                    }
                }
            }
        }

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
            Debug.LogWarning("[CN_Lineage] 注册王国传承页签失败：" + e.Message);
        }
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
            if (_scroll_list != null) _column = _scroll_list.content;

            if (_column == null)
            {
                Transform column = _content.transform.Find("cn_lineage_column");
                if (column != null) _column = column;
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

    private static GameObject BuildContent(Transform pParent, RectTransform pWindowViewport)
    {
        // 拉伸铺满内容区并贴顶。前两版的教训：
        //   自算「父容器中心」→ 内容压到窗框外；
        //   照抄原版统计元素的位置 → 原版统计内容在窗口里是居中的，整页内容就从窗口中间开始，上面空一截。
        // 内容区顶就是窗口内容区的顶，直接贴上去。
        float width = 360f;
        RectTransform parent_rect = pParent as RectTransform;
        if (parent_rect != null && parent_rect.rect.width >= 120f) width = parent_rect.rect.width - 16f;
        if (width < 200f) width = 200f;

        GameObject root = new GameObject(ContentName, typeof(RectTransform));
        root.transform.SetParent(pParent, false);

        RectTransform rect = root.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(-16f, 0f);

        LayoutElement element = root.AddComponent<LayoutElement>();
        element.ignoreLayout = true;

        // 列表自带滚动。原版窗口的内容区撑不开（本页根 ignoreLayout，外层布局组看不见它），
        // 二十多任王直接画到窗口外面且手指拖不动，所以不再指望外层 ScrollRect。
        _scroll_list = ClanScrollList.Create(root.transform, pWindowViewport, width, 0f, 0f,
            "cn_lineage_scroll");

        _column = _scroll_list.content;
        _column.name = "cn_lineage_column";

        // 行宽跟列走：不控制宽度的话，行保持 prefab 自己的宽度，右列数值会顶到窗口边
        VerticalLayoutGroup group = _column.GetComponent<VerticalLayoutGroup>();
        group.childControlWidth = true;

        return root;
    }

    // 一行两段：上面是「图标 + 姓名 / 与前任关系」，下面是「第 A–B 年 · 在位 N 年」。
    // 上一版把年表拼进姓名那一行，9pt 折行后被 17px 的行高截掉，「在位 48 年」整段看不见。
    // 字号与行高按 1180×880 设计稿的读数定：姓名 11、其余 9，一行 38 高。
    // 上一版 9/8 号配 30 高，在整屏窗里偏小偏挤（用户 m08345）。
    private const float RowHeight = 38f;
    private const float HeaderHeight = 26f;
    private const float FooterHeight = 26f;
    private const float RelationWidth = 84f;
    // 世次列：一世 / 二世 … 读史先看卷次，放在行首图标之后。
    private const float GenerationWidth = 30f;
    // 年号 / 谥号两列：即位定年号、卸任定谥，二者分开成列，合起来才是「名号」。
    // 两列都只有账本里真有年号或谥号时才出现；旧档没有就整列不占位。
    private const float EraWidth = 46f;
    private const float PosthumousWidth = 46f;
    private const float IconSize = 16f;    // 行首图标
    private const float IconSlot = 22f;    // 图标槽：2px 左内边距 + 16px 图标 + 4px 间隙，无图标的行也占这一格
    // 行尾的展开箭头（▲ 收起 / ▼ 展开）。每一行都留这条窄列，关系列与名号列右缘跟着内移，
    // 这样展开与折叠的行右缘在同一条竖线上，不会一行比一行宽。
    private const float ChevronWidth = 14f;
    // 展开区的行高：四行小字（疆域两行 + 战事 + 战损）
    private const float StatsLineHeight = 18f;
    private const float StatsPadding = 6f;

    private static readonly Color RowBandColor = new Color(0f, 0f, 0f, 0.16f);
    private static readonly Color HeaderBandColor = new Color(0f, 0f, 0f, 0.42f);
    private static readonly Color FooterBandColor = new Color(0f, 0f, 0f, 0.24f);
    private static readonly Color HairLineColor = new Color(1f, 1f, 1f, 0.12f);
    // 展开区压在本行下方，用更深一档的底把它和普通行分开
    private static readonly Color StatsBandColor = new Color(0f, 0f, 0f, 0.28f);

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

        // 换王国：上一朝的展开状态没有意义，清掉免得键撞上
        long kingdom_id = kingdom.getID();
        if (kingdom_id != _expanded_kingdom)
        {
            _expanded.Clear();
            _expanded_kingdom = kingdom_id;
        }

        ClanPanelUi.Clear(_column);
        _row_index = 0;

        float width = ((_column as RectTransform) ?? _column.GetComponent<RectTransform>()).rect.width;
        if (width < 80f) width = _scroll_list != null ? _scroll_list.ListWidth : 200f;

        LedgerSummary summary;
        List<LedgerRow> rows = LineageReport.Build(kingdom, out summary);

        // 列头：左起「年号 / 谥号 / 国王 · 在位」，右端「与前任关系」。
        // 年号与谥号只在账本里真有这两样时占位；旧档只有姓名，就退回单列。
        // 底下压一根金色细线，和下面的行分开。
        AddHeader(width, summary.hasTitles, "国王 · 在位", "与前任关系");

        if (rows.Count == 0)
        {
            RectTransform empty = NewRow(width, RowHeight, RowBandColor, null);
            ClanPanelUi.AnchoredText(empty, "尚无继位记录", 11, TextAnchor.MiddleLeft,
                ClanPanelUi.MutedColor, IconSlot, 0f, width - IconSlot - 4f, 19f);
        }

        foreach (LedgerRow row in rows)
        {
            AddRow(width, row, RowIcon(row), summary.hasTitles);

            // 在位纪略：默认折叠，点行尾箭头展开
            if (row.recorded && _expanded.Contains(RowKey(row))) AddReignStats(width, row);
        }

        AddDivider(width);

        AddFooter(width, "传承概况", summary.ShortText(), ClanPanelUi.MutedColor, null);

        // 本纪：整屏卷轴。与这一页同源（LineageReport.Build），但当成史传读，不是核对表。
        AddFooter(width, "本纪", "整屏卷轴 · 逐年编年", ClanPanelUi.GoldColor, delegate
        {
            if (_content == null) return;
            ChronicleWindow.Open(SelectedMetas.selected_kingdom, _content.transform);
        });

        AddFooter(width, "导出文本", "写入存档目录", ClanPanelUi.GoldColor, delegate
        {
            string path = LineageReport.Export(SelectedMetas.selected_kingdom);
            if (string.IsNullOrEmpty(path))
            {
                WorldTip.showNowTop("导出失败，详见日志", false);
                return;
            }

            WorldTip.showNowTop("已导出：" + path, false);
            Debug.Log("[CN_Lineage] 传承核查导出：" + path);
        });

        if (pResetScroll && _scroll_list != null) _scroll_list.ResetToTop();

        RectTransform column_rect = _column as RectTransform;
        if (column_rect != null) LayoutRebuilder.ForceRebuildLayoutImmediate(column_rect);
    }

    internal static Color MarkerColor(LedgerRow pRow)
    {
        if (!pRow.recorded) return ClanPanelUi.MutedColor;
        if (pRow.isFirst) return ClanPanelUi.GoldColor;

        switch (pRow.degree)
        {
            case KinDegree.Direct: return ClanPanelUi.TextColor;
            case KinDegree.Sibling: return ClanPanelUi.TextColor;
            case KinDegree.Collateral: return new Color(1f, 0.62f, 0.40f, 1f);
            case KinDegree.Ancestor: return new Color(0.72f, 0.78f, 1f, 1f);
            case KinDegree.Unrelated: return ClanPanelUi.MutedColor;
            default: return ClanPanelUi.MutedColor;
        }
    }

    /// <summary>开国给王冠、断代/改朝给战争图标，其余行空着——但每一行都占同一格图标槽。</summary>
    internal static string RowIcon(LedgerRow pRow)
    {
        if (pRow == null || !pRow.recorded) return null;
        if (pRow.isFirst) return "ui/Icons/iconKings";
        if (pRow.IsGap) return "ui/Icons/iconWar";
        if (pRow.degree == KinDegree.Unrelated && !pRow.sameClan) return "ui/Icons/iconWar";
        return null;
    }

    /// <summary>
    /// 一行两段：「图标 + 姓名 / 与前任关系」在上，「第 A–B 年 · 在位 N 年」在下。
    ///
    /// 图标只给开国与断代/改朝，但**每一行都预留同样宽度的图标槽**（IconSlot=20px），
    /// 没有图标的行也把姓名从同一 x 起排，整列左缘因此是齐的。
    /// 年表独占第二行：拼进姓名那一行会被行高截断，「在位 48 年」正是这么丢的。
    ///
    /// 行尾留一条 ChevronWidth 宽的箭头列：有账本记录的行可以点开「在位纪略」。
    /// 整行都是按钮，不只是那 14px 的箭头——手机上没人瞄得准这么窄的靶子。
    /// </summary>
    private static void AddRow(float pWidth, LedgerRow pRow, string pIcon, bool pColumns)
    {
        bool foldable = pRow.recorded;
        bool expanded = foldable && _expanded.Contains(RowKey(pRow));

        Color band = _row_index % 2 == 0 ? RowBandColor : new Color(0f, 0f, 0f, 0f);
        _row_index++;

        RectTransform rect = NewRow(pWidth, RowHeight, band,
            foldable ? new UnityAction(delegate { Toggle(pRow); }) : null);

        string detail = pRow.ReignText;
        if (!pRow.recorded) detail += "　（补录）";

        float relation_width = Mathf.Min(RelationWidth, pWidth * 0.35f);

        // 行序：世次 → 年号 → 谥号 → 人名 → 与前任关系。各列定宽，
        // 人名从这些列之后起排；账本里没有年号谥号（旧档）时人名前只留世次列。
        float name_x = IconSlot + GenerationWidth + (pColumns ? EraWidth + PosthumousWidth : 0f);
        float name_width = Mathf.Max(40f, pWidth - relation_width - name_x - 4f - ChevronWidth);

        if (!string.IsNullOrEmpty(pIcon))
        {
            Sprite sprite = SpriteTextureLoader.getSprite(pIcon);
            if (sprite != null)
            {
                GameObject icon_object = new GameObject("cn_lineage_row_icon",
                    typeof(RectTransform), typeof(Image));
                icon_object.transform.SetParent(rect, false);
                RectTransform icon_rect = icon_object.GetComponent<RectTransform>();
                icon_rect.anchorMin = new Vector2(0f, 1f);
                icon_rect.anchorMax = new Vector2(0f, 1f);
                icon_rect.pivot = new Vector2(0f, 1f);
                icon_rect.anchoredPosition = new Vector2(2f, -2f);
                icon_rect.sizeDelta = new Vector2(IconSize, IconSize);
                Image icon = icon_object.GetComponent<Image>();
                icon.sprite = sprite;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
            }
        }

        // 世次：卷次写法（一世 / 二世），缺失写「?」，不猜。
        Text generation_text = ClanPanelUi.AnchoredText(rect,
            pRow.generationKnown ? ChronicleText.Volume(pRow.generation) : "?", 9, TextAnchor.MiddleLeft,
            ClanPanelUi.MutedColor, IconSlot, 0f, GenerationWidth - 4f, 19f);
        generation_text.horizontalOverflow = HorizontalWrapMode.Overflow;

        // 年号、谥号：各占一列，金色小字。空着一个也照画，列位不因个别行缺字而塌掉。
        Text era_text = null;
        Text posthumous_text = null;
        if (pColumns)
        {
            era_text = ClanPanelUi.AnchoredText(rect, pRow.era, 9, TextAnchor.MiddleLeft,
                ClanPanelUi.GoldColor, IconSlot + GenerationWidth, 0f, EraWidth - 4f, 19f);
            era_text.horizontalOverflow = HorizontalWrapMode.Overflow;

            posthumous_text = ClanPanelUi.AnchoredText(rect, pRow.posthumous, 9, TextAnchor.MiddleLeft,
                ClanPanelUi.GoldColor, IconSlot + GenerationWidth + EraWidth, 0f,
                PosthumousWidth - 4f, 19f);
            posthumous_text.horizontalOverflow = HorizontalWrapMode.Overflow;
        }

        Text name_text = ClanPanelUi.AnchoredText(rect, pRow.KingText, 11, TextAnchor.MiddleLeft,
            ClanPanelUi.TextColor, name_x, 1f, name_width, 19f);

        Text detail_text = ClanPanelUi.AnchoredText(rect, detail, 9, TextAnchor.MiddleLeft,
            ClanPanelUi.MutedColor, IconSlot, -19f,
            Mathf.Max(40f, pWidth - IconSlot - 4f - ChevronWidth), 16f);

        // 关系是固定词表（首任 / 长子 / 五服外族亲 / 再从表伯叔祖…），宁可轻微越界也不要折行
        Text relation_text = ClanPanelUi.AnchoredText(rect, pRow.relation, 9, TextAnchor.MiddleRight,
            MarkerColor(pRow), pWidth - ChevronWidth - relation_width - 2f, 1f, relation_width, 19f);
        relation_text.horizontalOverflow = HorizontalWrapMode.Overflow;

        if (!foldable) return;

        // 箭头只是提示；点击由整行的 Button 接住，所以所有文字都不吃 raycast
        name_text.raycastTarget = false;
        detail_text.raycastTarget = false;
        relation_text.raycastTarget = false;
        if (era_text != null) era_text.raycastTarget = false;
        if (posthumous_text != null) posthumous_text.raycastTarget = false;
        generation_text.raycastTarget = false;

        // 用 ▲/▼ 而不是 ▸/▾：后者（U+25B8/U+25BE）不在中文字体里，会渲染成豆腐块；
        // ▲/▼（U+25B2/25BC）在 GB2312 与 Liberation Sans 里都有，CJK 字体缺字时也有兜底。
        Text chevron = ClanPanelUi.AnchoredText(rect, expanded ? "▼" : "▲", 9, TextAnchor.MiddleCenter,
            expanded ? ClanPanelUi.GoldColor : ClanPanelUi.MutedColor,
            pWidth - ChevronWidth, 0f, ChevronWidth - 2f, 19f);
        chevron.raycastTarget = false;
    }

    /// <summary>
    /// 在位纪略展开区：四行小字（疆域 / 人口 / 战事 / 战损），底色比普通行深一档。
    /// 旧档只有即位快照、没有卸任快照与战事计数：这时明说「无可考」，不画一排 0 假装知道。
    /// </summary>
    private static void AddReignStats(float pWidth, LedgerRow pRow)
    {
        RectTransform rect = NewRow(pWidth, StatsLineHeight * 4f + StatsPadding, StatsBandColor, null);
        Line(rect, 0f, 0f, pWidth, new Color(1f, 1f, 1f, 0.06f));

        float x = IconSlot + 4f;
        float w = Mathf.Max(40f, pWidth - x - 6f);

        if (!pRow.hasReignStats)
        {
            AddStatLine(rect, ReignStatsText.Unknown(), x, -StatsPadding, w, ClanPanelUi.MutedColor);
            return;
        }

        AddStatLine(rect, "疆域　" + ReignStatsText.Cities(pRow.startCities, pRow.endCities),
            x, -StatsPadding, w, ClanPanelUi.TextColor);
        AddStatLine(rect, "　　　" + ReignStatsText.Population(pRow.startPopulation, pRow.endPopulation),
            x, -StatsPadding - StatsLineHeight, w, ClanPanelUi.TextColor);
        AddStatLine(rect, ReignStatsText.Wars(pRow.warsWon, pRow.warsLost, pRow.warsPeace, pRow.warsOngoing),
            x, -StatsPadding - StatsLineHeight * 2f, w, ClanPanelUi.TextColor);
        AddStatLine(rect, ReignStatsText.Losses(pRow.deadOurs, pRow.deadTheirs),
            x, -StatsPadding - StatsLineHeight * 3f, w, ClanPanelUi.MutedColor);
    }

    private static void AddStatLine(RectTransform pParent, string pText, float pX, float pY,
                                    float pWidth, Color pColor)
    {
        Text text = ClanPanelUi.AnchoredText(pParent, pText, 9, TextAnchor.MiddleLeft, pColor,
            pX, pY, pWidth, StatsLineHeight);
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.raycastTarget = false;
    }

    /// <summary>展开状态按「王 + 在位起始年 + 席位」记：一个人复辟两次时两条记录各折各的。</summary>
    private static string RowKey(LedgerRow pRow)
    {
        return pRow.toId + ":" + pRow.year + ":" + pRow.index;
    }

    private static void Toggle(LedgerRow pRow)
    {
        string key = RowKey(pRow);
        if (!_expanded.Remove(key)) _expanded.Add(key);

        Refresh(false);
    }

    /// <summary>
    /// 列头：一条深色横带压在金色细线上。
    /// 世次列常驻；pColumns = true 时再接「年号 / 谥号」两列。
    /// 各列的 x 与行内文字用同一套坐标（IconSlot、GenerationWidth、EraWidth），列头才不会错位。
    /// </summary>
    private static void AddHeader(float pWidth, bool pColumns, string pName, string pRight)
    {
        RectTransform rect = NewRow(pWidth, HeaderHeight, HeaderBandColor, null);

        float relation_width = Mathf.Min(RelationWidth, pWidth * 0.35f);
        float name_x = IconSlot + GenerationWidth + (pColumns ? EraWidth + PosthumousWidth : 0f);
        float left_width = Mathf.Max(40f, pWidth - relation_width - 10f - ChevronWidth - name_x);

        Text generation_head = ClanPanelUi.AnchoredText(rect, "世次", 9, TextAnchor.MiddleLeft,
            ClanPanelUi.MutedColor, IconSlot, -1f, GenerationWidth - 4f, 20f);
        generation_head.horizontalOverflow = HorizontalWrapMode.Overflow;

        if (pColumns)
        {
            Text era_head = ClanPanelUi.AnchoredText(rect, "年号", 9, TextAnchor.MiddleLeft,
                ClanPanelUi.MutedColor, IconSlot + GenerationWidth, -1f, EraWidth - 4f, 20f);
            era_head.horizontalOverflow = HorizontalWrapMode.Overflow;

            Text post_head = ClanPanelUi.AnchoredText(rect, "谥号", 9, TextAnchor.MiddleLeft,
                ClanPanelUi.MutedColor, IconSlot + GenerationWidth + EraWidth, -1f,
                PosthumousWidth - 4f, 20f);
            post_head.horizontalOverflow = HorizontalWrapMode.Overflow;
        }

        Text left = ClanPanelUi.AnchoredText(rect, pName, 9, TextAnchor.MiddleLeft,
            ClanPanelUi.GoldColor, name_x, -1f, left_width, 20f);
        left.horizontalOverflow = HorizontalWrapMode.Overflow;

        Text right = ClanPanelUi.AnchoredText(rect, pRight, 9, TextAnchor.MiddleRight,
            ClanPanelUi.MutedColor, pWidth - ChevronWidth - relation_width - 2f, -1f, relation_width, 20f);
        right.horizontalOverflow = HorizontalWrapMode.Overflow;

        Line(rect, 0f, HeaderHeight - 1f, pWidth, new Color(1f, 0.84f, 0.42f, 0.45f));
    }

    /// <summary>段与段之间的分隔：9px 的空白带，中间一根 1px 细线。</summary>
    private static void AddDivider(float pWidth)
    {
        RectTransform rect = NewRow(pWidth, 9f, new Color(0f, 0f, 0f, 0f), null);
        Line(rect, 4f, 4f, Mathf.Max(8f, pWidth - 8f), HairLineColor);
    }

    /// <summary>页脚行：左标签右数值；带 onClick 的那一行整行可点，并染成淡金底。</summary>
    private static void AddFooter(float pWidth, string pName, string pValue, Color pValueColor,
                                  UnityAction pOnClick)
    {
        bool clickable = pOnClick != null;
        RectTransform rect = NewRow(pWidth, FooterHeight,
            clickable ? new Color(1f, 0.8f, 0.35f, 0.10f) : FooterBandColor, pOnClick);

        float half = Mathf.Max(60f, pWidth * 0.5f);

        Text name_text = ClanPanelUi.AnchoredText(rect, pName, 9, TextAnchor.MiddleLeft,
            clickable ? ClanPanelUi.GoldColor : ClanPanelUi.MutedColor, 6f, -1f, half - 6f, 20f);
        Text value_text = ClanPanelUi.AnchoredText(rect, pValue, 9, TextAnchor.MiddleRight,
            pValueColor, half, -1f, half - 8f, 20f);

        if (!clickable) return;

        // 整行可点：文字不再单独吃点击，落到底色上才触发
        name_text.raycastTarget = false;
        value_text.raycastTarget = false;
    }

    /// <summary>行底板：底色 + LayoutElement，可选整行按钮。行宽跟列走，高度自己定。</summary>
    private static RectTransform NewRow(float pWidth, float pHeight, Color pColor, UnityAction pOnClick)
    {
        GameObject row = new GameObject("cn_lineage_row", typeof(RectTransform), typeof(Image),
            typeof(LayoutElement));
        row.transform.SetParent(_column, false);

        RectTransform rect = row.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.sizeDelta = new Vector2(pWidth, pHeight);

        Image background = row.GetComponent<Image>();
        background.color = pColor;
        background.raycastTarget = pOnClick != null;

        LayoutElement layout = row.GetComponent<LayoutElement>();
        layout.preferredWidth = pWidth;
        layout.preferredHeight = pHeight;
        layout.minHeight = pHeight;

        if (pOnClick == null) return rect;

        Button button = row.AddComponent<Button>();
        button.targetGraphic = background;
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(pOnClick);

        return rect;
    }

    /// <summary>1px 细线：Unity 的 Image 画不了边框，用一条高 1 的矩形代替。</summary>
    private static void Line(Transform pParent, float pX, float pY, float pWidth, Color pColor)
    {
        GameObject line = new GameObject("cn_lineage_line", typeof(RectTransform), typeof(Image));
        line.transform.SetParent(pParent, false);

        RectTransform rect = line.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(pX, pY);
        rect.sizeDelta = new Vector2(pWidth, 1f);

        Image image = line.GetComponent<Image>();
        image.color = pColor;
        image.raycastTarget = false;
    }
}
