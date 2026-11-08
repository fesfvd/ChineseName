using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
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
    private static Transform _content_parent;
    private static RectTransform _window_viewport;
    private static int _row_index;
    private static bool _retrying;
    private static float _last_width = -1f;
    private static long _last_kingdom_id = -1L;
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
    // 原版 windows/list_kingdoms 的标题栏模板：底图、左右图标、计数布局全部沿用。
    private static GameObject _native_header_prefab;
    private static bool _native_header_loaded;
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

        WindowMetaTab existing = FindTab(scroll.tabs);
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

            // 就在原版这一栏里排版（D60）：整屏卷面虽然能照抄样稿，却和游戏其它窗口两套风格。
            Refresh();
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

            Transform header = _content.transform.Find("cn_lineage_header");
            _section_header = header as RectTransform;
            _section_header_count = null;
            if (_section_header != null && _section_header.rect.height >= 14f)
                _section_header_height = _section_header.rect.height;
            if (header != null)
            {
                Transform count = header.Find("cn_lineage_header_count");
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

        Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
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
        try
        {
            // 优先从 prefab 取，避免为了一个标题栏把整个 list_kingdoms 窗口实例化出来。
            // prefab 的序列化字段若不全，再退到已实例化的原版窗口。
            if (!_native_header_loaded)
            {
                _native_header_loaded = true;
                _native_header_prefab = Resources.Load<GameObject>("windows/list_kingdoms");
            }

            ListWindow list = _native_header_prefab != null
                ? _native_header_prefab.GetComponentInChildren<ListWindow>(true)
                : null;
            if (list == null)
            {
                try
                {
                    ScrollWindow window = ScrollWindow.get("list_kingdoms");
                    if (window != null) list = window.GetComponentInChildren<ListWindow>(true);
                }
                catch
                {
                    list = null;
                }
            }
            if (list == null) return null;

            Image left = ReadPrivate<Image>(list, "_title_icon_left");
            Image right = ReadPrivate<Image>(list, "_title_icon_right");
            Text counter = ReadPrivate<Text>(list, "_title_counter");
            if (left == null || right == null || counter == null) return null;

            Transform bar = LowestCommonAncestor(left.transform, right.transform, counter.transform);
            RectTransform barRect = bar as RectTransform;
            if (barRect == null || barRect.rect.width < 200f) return null;

            // prefab 里的 title_list 高度由 LayoutElement 撑开，未布版时 rect.height 可能是 0；
            // 按原版图标 14、标题 10、上下各 6 的布局，默认高度取 22。
            float height = barRect.rect.height;
            if (height < 14f) height = SectionHeaderHeight;
            height = Mathf.Clamp(height, 20f, 30f);
            string counterPath = RelativePath(bar, counter.transform);
            string leftPath = RelativePath(bar, left.transform);
            string rightPath = RelativePath(bar, right.transform);
            if (string.IsNullOrEmpty(counterPath)) return null;

            GameObject temp = new GameObject("cn_native_header_temp", typeof(RectTransform));
            temp.SetActive(false);
            GameObject clone = UnityEngine.Object.Instantiate(bar.gameObject, temp.transform, false);
            clone.name = "cn_lineage_header";

            // 原版底图按它自己的宽高比/边框绘制时，拉到新宽度可能不跟手；
            // 强制切成 Sliced、关掉 preserveAspect，右端才会跟着 viewport 一起延伸。
            Image barImage = clone.GetComponent<Image>();
            if (barImage != null)
            {
                barImage.type = Image.Type.Sliced;
                barImage.preserveAspect = false;
                barImage.raycastTarget = false;
            }

            // 原版标题栏上的布局组件会按旧窗口宽度卡住，克隆后交给我们的锚点。
            LayoutElement layout = clone.GetComponent<LayoutElement>();
            if (layout != null) layout.enabled = false;
            ContentSizeFitter fitter = clone.GetComponent<ContentSizeFitter>();
            if (fitter != null) fitter.enabled = false;

            Text counterClone = FindText(clone.transform, counterPath, counter.name);
            if (counterClone == null)
            {
                UnityEngine.Object.Destroy(clone);
                UnityEngine.Object.Destroy(temp);
                return null;
            }
            counterClone.name = "cn_lineage_header_count";
            if (counterClone.font == null) counterClone.font = LocalizedTextManager.current_font;
            counterClone.fontSize = PageFontSize;
            counterClone.resizeTextForBestFit = false;
            RectTransform counterRect = counterClone.rectTransform;
            if (counterRect != null)
            {
                counterRect.sizeDelta = new Vector2(counterRect.sizeDelta.x, SectionHeaderHeight - 4f);
                counterRect.anchoredPosition = new Vector2(counterRect.anchoredPosition.x, -2f);
            }
            LocalizedText counterLocalized = counterClone.GetComponent<LocalizedText>();
            if (counterLocalized != null) counterLocalized.enabled = false;

            LocalizedText titleLocalized = null;
            Text titleText = null;
            float bestWidth = -1f;
            foreach (LocalizedText text in clone.GetComponentsInChildren<LocalizedText>(true))
            {
                if (text == null) continue;
                Text label = text.GetComponent<Text>();
                if (label == null || label == counterClone || label.transform.IsChildOf(counterClone.transform)) continue;
                float width = label.rectTransform != null ? label.rectTransform.rect.width : 0f;
                if (width <= bestWidth) continue;
                bestWidth = width;
                titleLocalized = text;
                titleText = label;
            }
            if (titleText == null)
            {
                bestWidth = -1f;
                foreach (Text text in clone.GetComponentsInChildren<Text>(true))
                {
                    if (text == null || text == counterClone ||
                        text.transform.IsChildOf(counterClone.transform)) continue;
                    float width = text.rectTransform != null ? text.rectTransform.rect.width : 0f;
                    if (width <= bestWidth) continue;
                    bestWidth = width;
                    titleText = text;
                }
            }

            string headerText = ClanLineageCanvas.L("cn_kingdom_chronicle_header", "君主纪略");
            if (titleText != null)
            {
                titleText.gameObject.name = "cn_lineage_header_title";
                if (titleText.font == null) titleText.font = LocalizedTextManager.current_font;
                titleText.fontSize = PageFontSize;
                titleText.resizeTextForBestFit = false;
                RectTransform titleRect = titleText.rectTransform;
                if (titleRect != null)
                {
                    titleRect.sizeDelta = new Vector2(titleRect.sizeDelta.x, SectionHeaderHeight - 4f);
                    titleRect.anchoredPosition = new Vector2(titleRect.anchoredPosition.x, -2f);
                }
                if (titleLocalized != null) titleLocalized.setKeyAndUpdate("cn_kingdom_chronicle_header");
                // setKeyAndUpdate 在语言表尚未初始化时不会落字，先直接写一遍兜底。
                titleText.text = headerText;
            }
            else
            {
                Text created = ClanPanelUi.Label(clone.transform, headerText, PageFontSize,
                    TextAnchor.MiddleCenter, UiPalette.Gold, pWidth - 120f, height);
                created.gameObject.name = "cn_lineage_header_title";
                RectTransform createdRect = created.rectTransform;
                createdRect.anchorMin = new Vector2(0f, 0f);
                createdRect.anchorMax = new Vector2(1f, 1f);
                createdRect.offsetMin = new Vector2(56f, 0f);
                createdRect.offsetMax = new Vector2(-56f, 0f);
                created.raycastTarget = false;
            }

            // 标题以外的本地化、点击与滚动脚本一律停用；它们属于原版列表窗口，不属于这一页。
            foreach (LocalizedText text in clone.GetComponentsInChildren<LocalizedText>(true))
                if (text != null && text != titleLocalized) text.enabled = false;
            foreach (Button button in clone.GetComponentsInChildren<Button>(true)) button.enabled = false;
            foreach (TipButton tip in clone.GetComponentsInChildren<TipButton>(true)) tip.enabled = false;
            foreach (ScrollRect scroll in clone.GetComponentsInChildren<ScrollRect>(true)) scroll.enabled = false;

            // prefab 的图标可能在 Awake 里才赋值；这里按原版王国列表图标再写一次。
            Sprite icon = SpriteTextureLoader.getSprite("ui/Icons/iconKingdomList");
            if (icon != null)
            {
                SetImageSprite(clone.transform, leftPath, icon);
                SetImageSprite(clone.transform, rightPath, icon);
            }

            clone.transform.SetParent(pParent, false);
            RectTransform rect = clone.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(0f, -SectionHeaderTopGap);
            rect.sizeDelta = new Vector2(Mathf.Max(80f, pWidth), height);
            clone.SetActive(true);

            _section_header_height = height;
            _section_header_count = counterClone;
            UnityEngine.Object.Destroy(temp);
            Debug.Log("[CN_Lineage] 君主纪略标题栏：克隆原版 list_kingdoms title_list，高 " + height);
            return rect;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[CN_Lineage] 克隆原版列表标题栏失败，退回自绘：" + e);
            return null;
        }
    }

    private static T ReadPrivate<T>(object pObject, string pName) where T : class
    {
        if (pObject == null) return null;
        FieldInfo field = pObject.GetType().GetField(pName,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return field == null ? null : field.GetValue(pObject) as T;
    }

    private static Transform LowestCommonAncestor(Transform pA, Transform pB, Transform pC)
    {
        HashSet<Transform> ancestors = new HashSet<Transform>();
        for (Transform t = pA; t != null; t = t.parent) ancestors.Add(t);
        Transform shared = null;
        for (Transform t = pB; t != null; t = t.parent)
        {
            if (!ancestors.Contains(t)) continue;
            shared = t;
            break;
        }
        if (shared == null) return null;
        ancestors.Clear();
        for (Transform t = shared; t != null; t = t.parent) ancestors.Add(t);
        for (Transform t = pC; t != null; t = t.parent)
            if (ancestors.Contains(t)) return t;
        return null;
    }

    private static string RelativePath(Transform pRoot, Transform pTarget)
    {
        if (pRoot == null || pTarget == null || pTarget == pRoot) return string.Empty;
        List<string> parts = new List<string>();
        for (Transform t = pTarget; t != null && t != pRoot; t = t.parent) parts.Insert(0, t.name);
        return parts.Count == 0 ? string.Empty : string.Join("/", parts.ToArray());
    }

    private static Text FindText(Transform pRoot, string pPath, string pFallbackName)
    {
        if (!string.IsNullOrEmpty(pPath))
        {
            Transform found = pRoot.Find(pPath);
            if (found != null)
            {
                Text text = found.GetComponent<Text>();
                if (text != null) return text;
            }
        }
        foreach (Text text in pRoot.GetComponentsInChildren<Text>(true))
            if (text != null && text.gameObject.name == pFallbackName) return text;
        return null;
    }

    private static void SetImageSprite(Transform pRoot, string pPath, Sprite pSprite)
    {
        if (string.IsNullOrEmpty(pPath)) return;
        Transform found = pRoot.Find(pPath);
        if (found == null) return;
        Image image = found.GetComponent<Image>();
        if (image != null) image.sprite = pSprite;
    }

    private static RectTransform BuildFallbackHeader(Transform pParent, float pWidth)
    {
        _section_header_height = SectionHeaderHeight;
        float bandWidth = Mathf.Max(80f, pWidth);
        GameObject band = new GameObject("cn_lineage_header", typeof(RectTransform), typeof(Image));
        band.transform.SetParent(pParent, false);

        RectTransform rect = band.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(0f, -SectionHeaderTopGap);
        rect.sizeDelta = new Vector2(bandWidth, SectionHeaderHeight);

        Image background = band.GetComponent<Image>();
        background.color = new Color(0.145f, 0.14f, 0.12f, 0.97f);
        background.raycastTarget = false;

        // 四边细线随宽度拉伸，不随 Refresh 重建。
        BandLine(band.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, 1f), UiPalette.Rule);
        BandLine(band.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 1f), UiPalette.RuleDim);
        BandLine(band.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
            new Vector2(1f, 0f), UiPalette.RuleDim);
        BandLine(band.transform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f),
            new Vector2(1f, 0f), UiPalette.RuleDim);

        // 左端王冠：不再垫黑方牌，直接贴在栏上，少一块厚重色块。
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
            iconRect.sizeDelta = new Vector2(16f, 16f);
            Image image = iconObject.GetComponent<Image>();
            image.sprite = icon;
            image.preserveAspect = true;
            image.raycastTarget = false;
        }

        Text title = ClanPanelUi.Label(band.transform,
            ClanLineageCanvas.L("cn_kingdom_chronicle_header", "君主纪略"),
            PageFontSize, TextAnchor.MiddleCenter, UiPalette.Gold, bandWidth - 120f,
            SectionHeaderHeight);
        title.gameObject.name = "cn_lineage_header_title";
        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0f, 0f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.offsetMin = new Vector2(32f, 0f);
        titleRect.offsetMax = new Vector2(-70f, 0f);
        title.raycastTarget = false;

        _section_header_count = ClanPanelUi.Label(band.transform, string.Empty,
            PageFontSize, TextAnchor.MiddleRight, UiPalette.Muted, 54f, SectionHeaderHeight);
        _section_header_count.gameObject.name = "cn_lineage_header_count";
        RectTransform countRect = _section_header_count.rectTransform;
        countRect.anchorMin = countRect.anchorMax = new Vector2(1f, 0.5f);
        countRect.pivot = new Vector2(1f, 0.5f);
        countRect.anchoredPosition = new Vector2(-10f, 0f);
        countRect.sizeDelta = new Vector2(54f, SectionHeaderHeight);
        _section_header_count.raycastTarget = false;

        return rect;
    }

    private static void BandLine(Transform pParent, Vector2 pAnchorMin, Vector2 pAnchorMax,
                                 Vector2 pPivot, Vector2 pSize, Color pColor)
    {
        GameObject go = new GameObject("cn_lineage_header_rule", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(pParent, false);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = pAnchorMin;
        rect.anchorMax = pAnchorMax;
        rect.pivot = pPivot;
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = pSize;
        Image image = go.GetComponent<Image>();
        image.color = pColor;
        image.raycastTarget = false;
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
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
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

    // 一行两段：上面是「图标 + 姓名 / 与前任关系」，下面是「第 A–B 年 · 在位 N 年」。
    // 上一版把年表拼进姓名那一行，9pt 折行后被 17px 的行高截掉，「在位 48 年」整段看不见。
    // 字号与行高按 1180×880 设计稿的读数定：姓名 11、其余 9，一行 38 高。
    // 上一版 9/8 号配 30 高，在整屏窗里偏小偏挤（用户 m08345）。
    // D66（Q24）：一条数据占一行。原版 KeyValueField 是一行 26 高、9 号字，
    // 我们之前 38 高、11 号字、一行塞两段，读起来比原版挤也比原版大。
    private const float RowHeight = 26f;
    private const float HeaderHeight = 24f;
    private const float FooterHeight = 26f;
    // 右列不再顶到裁切边：所有右对齐文本统一停在这里，给覆盖式滚动条留 10px 呼吸。
    private const float RightTextPad = 10f;
    // 整页唯一字号：与原来的君王姓名一致（DetailSize，8 号）。标题/列头/页脚全部降到这一档。
    private const int PageFontSize = UiPalette.DetailSize;
    private const float RelationWidth = 50f;
    // 在位列：只写年数（「48 年」）或「至今」。
    private const float ReignWidth = 36f;
    // 序号列：第几任。铺在图标右边，灰色小字。
    private const float IndexWidth = 12f;
    // 2026-11-07：取消展开箭头，行宽全部让给帝系列。
    private const float IconSize = 16f;    // 行首图标
    private const float IconSlot = 18f;    // 图标槽：2px 左内边距 + 16px 图标，无图标的行也占这一格
    // 行尾的展开箭头（▲ 收起 / ▼ 展开）。每一行都留这条窄列，关系列与名号列右缘跟着内移，
    // 这样展开与折叠的行右缘在同一条竖线上，不会一行比一行宽。
    // 展开区的行高：四行小字（疆域两行 + 战事 + 战损）

    // 斑马纹（Q27）：原版 KeyValueField 的深浅两档（#2A2C26 / #30322B）直接沿用。
    private static readonly Color RowBandColor = UiPalette.TableRow;
    private static readonly Color RowBandAltColor = UiPalette.TableRowAlt;
    private static readonly Color HeaderBandColor = new Color(0f, 0f, 0f, 0.42f);
    private static readonly Color FooterBandColor = new Color(0f, 0f, 0f, 0.24f);
    private static readonly Color HairLineColor = new Color(1f, 1f, 1f, 0.12f);

    /// <summary>
    /// 传承表列宽的唯一计算入口。表头、数据行、以后任何新列都必须走这里，
    /// 否则会出现「表头在位列和数据行不在同一条竖线上」的经典错位。
    /// </summary>
    private struct LineageColumns
    {
        public float StyleX;
        public float StyleWidth;
        public float ReignX;
        public float ReignWidth;
        public float RelationX;
        public float RelationWidth;
    }

    private static LineageColumns Columns(float pWidth)
    {
        LineageColumns columns = new LineageColumns();
        columns.RelationWidth = Mathf.Min(RelationWidth, pWidth * 0.24f);
        columns.ReignWidth = Mathf.Min(ReignWidth, pWidth * 0.16f);

        // 右对齐列全部停在 pWidth - RightTextPad，最后一个字不会压到裁切边/滚动条。
        columns.RelationX = pWidth - RightTextPad - columns.RelationWidth;
        columns.ReignX = columns.RelationX - columns.ReignWidth;
        columns.StyleX = IconSlot + IndexWidth;
        columns.StyleWidth = Mathf.Max(40f, columns.ReignX - columns.StyleX - 4f);
        return columns;
    }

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
        _last_kingdom_id = kingdom.getID();

        ClanPanelUi.Clear(_column);
        _row_index = 0;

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
        List<LedgerRow> rows = LineageReport.Build(kingdom, out summary);

        if (_section_header != null)
            _section_header.sizeDelta = new Vector2(
                Mathf.Max(80f, targetWidth), _section_header_height);
        if (_section_header_count != null)
            _section_header_count.text = string.Format(
                ClanLineageCanvas.L("cn_kingdom_chronicle_count", "{0} 任"), summary.total);

        // 列头（Q4/Q29）：帝系 → 在位 → 承继。序号的槽位留空，让表头与行文字左缘对齐。
        // 底下压一根金色细线，和下面的行分开。
        AddHeader(width,
            ClanLineageCanvas.L("cn_ledger_header_name", "帝系"),
            ClanLineageCanvas.L("cn_ledger_header_relation", "承继"));

        if (rows.Count == 0)
        {
            RectTransform empty = NewRow(width, RowHeight, RowBandColor, null);
            ClanPanelUi.AnchoredText(empty, ClanLineageCanvas.L("cn_ledger_empty", "尚无继位记录"), PageFontSize, TextAnchor.MiddleLeft,
                ClanPanelUi.MutedColor, IconSlot, 0f, width - IconSlot - 4f, RowHeight);
        }

        foreach (LedgerRow row in rows)
        {
            AddRow(width, row, RowIcon(row));
        }

        AddDivider(width);

        AddFooter(width, ClanLineageCanvas.L("cn_ledger_overview", "传承概况"), summary.ShortText(),
            ClanPanelUi.MutedColor, null);

        // 本纪：整屏卷轴。与这一页同源（LineageReport.Build），但当成史传读，不是核对表。
        AddFooter(width, "本纪", "整屏卷轴 · 逐年编年", ClanPanelUi.GoldColor, delegate
        {
            if (_content == null) return;
            ChronicleWindow.Open(SelectedMetas.selected_kingdom, _content.transform);
        });

        AddFooter(width, ClanLineageCanvas.L("cn_ledger_export", "导出文本"),
            ClanLineageCanvas.L("cn_ledger_export_hint", "写入存档目录"), ClanPanelUi.GoldColor, delegate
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
        if (column_rect != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(column_rect);
            // 行多时 ContentSizeFitter 要等布局真正刷完，ScrollRect 才知道内容有多高；
            // 不强制刷一次，末几行会永远滚不到。
            Canvas.ForceUpdateCanvases();
        }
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

    /// <summary>
    /// 行首图标：开国王冠 / 复辟回环 / 断代改朝与异姓夺位用战火，同族内继空着。
    /// 空着的行也占同一格图标槽，整列左缘才不会参差。
    /// </summary>
    internal static string RowIcon(LedgerRow pRow)
    {
        if (pRow == null || !pRow.recorded) return null;
        if (pRow.isFirst) return "ui/Icons/iconKings";
        if (pRow.restored) return "ui/Icons/iconArrowBack";
        if (pRow.IsGap) return "ui/Icons/iconWar";
        if (pRow.degree == KinDegree.Unrelated && !pRow.sameClan) return "ui/Icons/iconWar";
        return null;
    }

    /// <summary>
    /// 帝系列（Q21/Q20）：庙号 + 谥号 + 姓名，年号作括注，如「太宗昭襄王（光武） 梦寂言」。
    /// 旧档三者都没有，就只剩姓名——不硬造名号。
    /// </summary>
    private static string StyleText(LedgerRow pRow)
    {
        return pRow == null ? string.Empty : pRow.Style;
    }

    /// <summary>在位列：现任写「至今」；其余只写年数，避免窄列里折行。</summary>
    private static string ReignShort(LedgerRow pRow)
    {
        if (pRow == null) return string.Empty;
        if (!pRow.recorded) return "—";
        if (pRow.reigning) return "至今";
        int years = pRow.reignUntil - pRow.year;
        if (years <= 0) return "当年";
        return years + " 年";
    }

    /// <summary>帝系按来源分色：有谥号（成王号）金，只有年号淡金，都没有留灰。</summary>
    private static Color StyleColor(LedgerRow pRow)
    {
        if (pRow == null) return ClanPanelUi.MutedColor;
        if (!string.IsNullOrEmpty(pRow.posthumous)) return ClanPanelUi.GoldColor;
        if (!string.IsNullOrEmpty(pRow.era) || !string.IsNullOrEmpty(pRow.temple))
            return new Color(0.88f, 0.80f, 0.58f, 1f);
        return ClanPanelUi.MutedColor;
    }

    /// <summary>
    /// 一行一任：图标 │ 序号 │ 帝系（庙号+谥号+年号+姓名）│ 在位 │ 承继。
    /// 2026-11-07 用户定谳：具体的在位信息看本纪，这一页不再展开，行尾箭头与四行纪略全部删掉。
    /// 帝系列用 7 号字并吃下整条箭头列，庙号/谥号/年号才能完整显示。
    /// </summary>
    private static void AddRow(float pWidth, LedgerRow pRow, string pIcon)
    {
        Color band = _row_index % 2 == 0 ? RowBandColor : RowBandAltColor;
        _row_index++;

        RectTransform rect = NewRow(pWidth, RowHeight, band, null);
        LineageColumns columns = Columns(pWidth);

        // 自绘行也要有原版的悬停反馈（Q17）；行本身不可点，但鼠标扫过仍应提一档。
        Image row_background = rect.GetComponent<Image>();
        if (row_background != null)
        {
            row_background.raycastTarget = true;
            UiHover.Attach(row_background, band, UiPalette.TableHover);
            AttachStyleTip(row_background, pRow);
        }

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

        // 序号：第几任。补录的行没有席位号，留空。
        ClanPanelUi.AnchoredText(rect, pRow.recorded ? pRow.index.ToString() : string.Empty,
            PageFontSize, TextAnchor.MiddleCenter, ClanPanelUi.MutedColor,
            IconSlot, 0f, IndexWidth, RowHeight);

        // 帝系：庙号 + 谥号 + 年号 + 姓名。密集表格用 8 号；先保完整，仍放不下才退简写。
        string style_value = UiTextFit.Fit(StyleText(pRow), pRow.StyleShort,
            columns.StyleWidth, PageFontSize);
        Text style_text = ClanPanelUi.AnchoredText(rect, style_value, PageFontSize,
            TextAnchor.MiddleLeft,
            pRow.isFirst ? ClanPanelUi.GoldColor : StyleColor(pRow),
            columns.StyleX, 0f, columns.StyleWidth, RowHeight);
        style_text.horizontalOverflow = HorizontalWrapMode.Wrap;
        style_text.raycastTarget = false;

        // 在位：只写年数；完整区间在本纪里。
        Text reign_text = ClanPanelUi.AnchoredText(rect, ReignShort(pRow), PageFontSize,
            TextAnchor.MiddleRight, ClanPanelUi.MutedColor,
            columns.ReignX, 0f, columns.ReignWidth, RowHeight);
        reign_text.horizontalOverflow = HorizontalWrapMode.Overflow;
        reign_text.raycastTarget = false;

        // 承继：与前任的关系词。
        string relation_value = UiTextFit.Fit(pRow.relation, pRow.relation,
            columns.RelationWidth, PageFontSize);
        Text relation_text = ClanPanelUi.AnchoredText(rect, relation_value, PageFontSize,
            TextAnchor.MiddleRight, MarkerColor(pRow),
            columns.RelationX, 0f, columns.RelationWidth, RowHeight);
        relation_text.horizontalOverflow = HorizontalWrapMode.Wrap;
        relation_text.raycastTarget = false;
    }

    /// <summary>
    /// 帝系被列宽截断时的完整信息入口（原版指导 5.4/7.2B：长文本给 Tooltip，
    /// 不要靠压字号硬塞）。桌面悬停、触屏点击都能看。
    ///
    /// 这里刻意不用原版 TipButton：它会给行根挂 EventTrigger，而 EventTrigger 实现了拖动与
    /// 滚轮接口，UGUI 命中它就不再冒泡到外层 ScrollRect——列表停在任意一行上就滚不动、
    /// 从中部也拖不动（Q42）。<see cref="UiRowTip"/> 只实现指针进出/点击，滚动链保持完整。
    /// </summary>
    private static void AttachStyleTip(Graphic pTarget, LedgerRow pRow)
    {
        if (pTarget == null || pRow == null) return;

        string title = string.IsNullOrEmpty(pRow.Style) ? pRow.toName : pRow.Style;
        // 玩家看的是承继叙述（Q46）；共祖/代距/两条路径属于核查证据，只留在导出里核对。
        string description = !string.IsNullOrEmpty(pRow.narrative)
            ? pRow.narrative
            : (!string.IsNullOrEmpty(pRow.relation) ? pRow.relation + " · " + pRow.tier : pRow.brief);

        UiRowTip.Attach(pTarget.gameObject, title, description);
    }

    /// <summary>
    /// 列头：一条深色横带压在金色细线上，列序与行一致——国王·在位 / 名号 / 与前任关系。
    /// 各列的 x 与行内文字用同一套坐标（IconSlot、IndexWidth、ReignWidth、RelationWidth），列头才不会错位。
    /// </summary>
    private static void AddHeader(float pWidth, string pName, string pRight)
    {
        RectTransform rect = NewRow(pWidth, HeaderHeight, HeaderBandColor, null);
        LineageColumns columns = Columns(pWidth);

        // 表头用史书术语（Q4）：帝系（含年号/庙号/谥号与姓名）、在位（年数）、承继（与前任关系）。
        Text left = ClanPanelUi.AnchoredText(rect, pName, PageFontSize, TextAnchor.MiddleLeft,
            ClanPanelUi.GoldColor, columns.StyleX, 0f, columns.StyleWidth, HeaderHeight);
        left.horizontalOverflow = HorizontalWrapMode.Overflow;

        Text reign_head = ClanPanelUi.AnchoredText(rect,
            ClanLineageCanvas.L("cn_ledger_header_reign", "在位"), PageFontSize, TextAnchor.MiddleRight,
            ClanPanelUi.MutedColor, columns.ReignX, 0f, columns.ReignWidth, HeaderHeight);
        reign_head.horizontalOverflow = HorizontalWrapMode.Overflow;

        Text right = ClanPanelUi.AnchoredText(rect, pRight, PageFontSize, TextAnchor.MiddleRight,
            ClanPanelUi.MutedColor, columns.RelationX, 0f, columns.RelationWidth, HeaderHeight);
        right.horizontalOverflow = HorizontalWrapMode.Overflow;

        Line(rect, 0f, HeaderHeight - 1f, Mathf.Max(8f, pWidth - RightTextPad), new Color(1f, 0.84f, 0.42f, 0.45f));
    }

    /// <summary>段与段之间的分隔：9px 的空白带，中间一根 1px 细线。</summary>
    private static void AddDivider(float pWidth)
    {
        RectTransform rect = NewRow(pWidth, 9f, new Color(0f, 0f, 0f, 0f), null);
        Line(rect, RightTextPad, 4f, Mathf.Max(8f, pWidth - RightTextPad * 2f), HairLineColor);
    }

    /// <summary>页脚行：左标签右数值；带 onClick 的那一行整行可点，并染成淡金底。</summary>
    private static void AddFooter(float pWidth, string pName, string pValue, Color pValueColor,
                                  UnityAction pOnClick)
    {
        bool clickable = pOnClick != null;
        RectTransform rect = NewRow(pWidth, FooterHeight,
            clickable ? new Color(1f, 0.8f, 0.35f, 0.10f) : FooterBandColor, pOnClick);

        float usable = Mathf.Max(120f, pWidth - RightTextPad);
        float half = Mathf.Max(60f, usable * 0.5f);

        Text name_text = ClanPanelUi.AnchoredText(rect, pName, PageFontSize, TextAnchor.MiddleLeft,
            clickable ? ClanPanelUi.GoldColor : ClanPanelUi.MutedColor, 6f, -1f, half - 6f, 20f);
        // 概况那句会随任数/世数变长（8 任 · 6 世 · 旁支 1），右半边放不下就截断。
        Text value_text = ClanPanelUi.AnchoredText(rect,
            UiTextFit.Fit(pValue, pValue, usable - half - 6f, PageFontSize), PageFontSize,
            TextAnchor.MiddleRight, pValueColor, half, -1f, usable - half - 6f, 20f);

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

        // 悬停反馈（Q17）：原版的统计行鼠标一过就提亮一档。只有能点的行才给，
        // 否则一页里几十行都在闪，反而不知道哪行能点。
        if (pOnClick != null) UiHover.Attach(background, pColor);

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
