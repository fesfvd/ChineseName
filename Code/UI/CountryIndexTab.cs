using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 「往昔之国」目录页。
    ///
    /// 不再另开 UiWindow 浮层：直接复用原版 <c>windows/list_kingdoms</c> 左侧页签栏里
    /// 未启用的 Dead 槽位，成为「所有国家 / 往昔之国 / 收藏 / 统计」之一。
    /// 窗口壳、标题栏、页签、返回、滚动与 Tooltip 生命周期全部交给原版 ScrollWindow。
    ///
    /// 行按原版国家列表的骨架排：左侧盾徽、国名、下排三格带底色的数值胶囊、
    /// 右端原版像素死国图标；状态只写「已亡 / 部分可考」，不写与国祚打架的年份。
    /// 盾徽只从 DeadKingdom 取**视觉**（颜色/纹章），
    /// 取不到时退回通用死国盾徽；目录事实仍只读账本，不拿 DB 当历史来源。
    ///
    /// 内容根不下到 viewport 顶端：顶部偏移由 `UiNativeListHeader.NativeTopOffset`
    /// 读原版标题栏的实际位置得出，给窗口公共插图留出原来的高度。
    ///
    /// D122 统一（形态 B，与国史/本纪同一条做法）：原版页签不删，骨架与窄页签字号
    /// 10/9/8/7 保留；文字色与徽章收到本轮 `Reader*` 暖色语义档，标题栏下补目录口径说明，
    /// 列表底补国祚下限注并在页脚给一扇独立宽窗的入口（CountryIndexWindow）。
    /// 目录数据与文本口径全部走 CountryIndexData，与宽窗共用一份。
    /// </summary>
    internal static class CountryIndexTab
    {
        private const string TabName = "cn_country_index_tab";
        private const string ContentName = "cn_country_index_content";
        private const string HeaderName = "cn_native_header";
        private const string HeaderCountName = "cn_native_header_count";

        private const float HeaderTopGap = 4f;
        private const float HeaderBottomGap = 4f;
        // 说明与页脚都不进滚动列：它们固定在标题栏下与列表底，跟着窗口走，
        // 不会因为国家多而滚走，也不占行宽。
        private const float NoteTopGap = 2f;
        private const float NoteHeight = 20f;      // 7 号字两行
        private const float NoteBottomGap = 4f;
        private const float FooterTopGap = 4f;
        private const float FooterHeight = 20f;
        private const float FooterBottomGap = 2f;
        private const float ChromePad = 4f;
        private const float WideButtonWidth = 46f;
        private const float WideButtonHeight = 18f;
        private const float RowHeight = 58f;
        private const float EmptyRowHeight = UiPalette.ListRowHeight;
        private const float BannerSize = 54f;
        private const float NameX = 62f;
        private const float NameY = 4f;
        private const float StatY = 30f;
        private const float StatHeight = 14f;
        private const float StatIconSize = 9f;
        private const float CellGap = 4f;
        private const float MetricPad = 2f;
        private const float KingCellShare = 1.7f;
        private const float RightPad = 10f;
        private const float BadgeWidth = 34f;
        private const float BadgeHeight = 40f;
        private const float BadgeGap = 5f;
        private const float BadgeIconSize = 16f;
        private const float StatusMinWidth = 40f;
        private const float StatusMaxShare = 0.34f;
        private const float NameMinWidth = 40f;

        private static WindowMetaTab _tab;
        private static WindowMetaTabButtonsContainer _container;
        private static GameObject _content;
        private static ClanScrollList _scroll;
        private static Transform _column;
        private static RectTransform _window_viewport;
        private static RectTransform _header;
        private static Text _header_count;
        private static Text _note;
        private static RectTransform _footer;
        private static Button _wide_button;
        private static float _header_height = 22f;
        private static float _content_top;
        private static bool _retrying;
        private static bool _logged_no_tab;
        private static bool _logged_no_container;

        internal static void Open()
        {
            // showWindow 在窗口过渡动画期间会直接返回；等动画结束再切，避免点了没反应。
            if (ModClass.Instance == null)
            {
                OpenNow();
                return;
            }
            ModClass.Instance.StartCoroutine(OpenWhenReady());
        }

        private static IEnumerator OpenWhenReady()
        {
            for (int i = 0; i < 30; i++)
            {
                if (!ScrollWindow.isAnimationActive()) break;
                yield return null;
            }
            OpenNow();

            // 窗口刚创建时 viewport 可能还没布版；等一帧按真实宽度再排一次列。
            yield return null;
            if (_tab != null && _container != null && _container.getActiveTab() == _tab) Refresh();
        }

        private static void OpenNow()
        {
            try
            {
                ScrollWindow.showWindow("list_kingdoms");
                ScrollWindow window = ScrollWindow.get("list_kingdoms");
                if (window == null) return;

                Ensure(window);
                if (_tab != null && _container != null)
                {
                    _container.showTab(_tab);
                    Refresh();
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CN_Lineage] 打开往昔之国失败：" + e);
            }
        }

        internal static void Ensure(ScrollWindow pWindow)
        {
            if (pWindow == null) return;

            WindowMetaTabButtonsContainer container = pWindow.tabs;
            if (container == null)
            {
                // list_kingdoms 同时有左侧 Tabs（List/Dead/Favorites/Statistics）和右侧
                // Tabs Right（Nooshpere/Kingdoms/Compare）。兜底必须选含 Dead 的那套，
                // 否则会把页签注入右侧导航，并且换页时不在同一个 _tabs 集合里。
                WindowMetaTabButtonsContainer[] containers =
                    pWindow.GetComponentsInChildren<WindowMetaTabButtonsContainer>(true);
                for (int i = 0; i < containers.Length; i++)
                {
                    if (containers[i] != null
                        && (LineageTabKit.FindTab(containers[i], "Dead") != null
                            || LineageTabKit.FindTab(containers[i], TabName) != null))
                    {
                        container = containers[i];
                        break;
                    }
                }
            }
            if (container == null)
            {
                if (!_logged_no_container)
                {
                    _logged_no_container = true;
                    Debug.LogWarning("[CN_Lineage] list_kingdoms 找不到可用的 WindowMetaTabButtonsContainer，往昔之国页签不可用");
                }
                return;
            }

            WindowMetaTab existing = LineageTabKit.FindTab(container, TabName);
            if (existing != null)
            {
                BindExisting(existing, pWindow, container);
                if (_content == null || _column == null)
                {
                    // 半成品内容不要留在 viewport 下；先清掉再重建，避免旧页在下面透出来。
                    if (_content != null)
                    {
                        UnityEngine.Object.Destroy(_content);
                        _content = null;
                        _scroll = null;
                        _column = null;
                        _header = null;
                        _header_count = null;
                        _note = null;
                        _footer = null;
                        _wide_button = null;
                    }
                    ConfigureTab(existing, pWindow, container);
                    BuildContent(pWindow);
                }
                return;
            }

            WindowMetaTab hidden = FindHiddenTab(container);
            if (hidden == null)
            {
                if (!_retrying)
                {
                    _retrying = true;
                    if (ModClass.Instance != null) ModClass.Instance.StartCoroutine(Retry(pWindow));
                }
                if (!_logged_no_tab)
                {
                    _logged_no_tab = true;
                    Debug.LogWarning("[CN_Lineage] list_kingdoms 没有可复用的未启用页签槽位，往昔之国页签暂不可用");
                }
                return;
            }

            ConfigureTab(hidden, pWindow, container);
            BuildContent(pWindow);
        }

        internal static void Refresh()
        {
            if (_column == null || _content == null) return;

            UiKit.ApplyFont(_content.transform);

            float target_width = ResolveWidth();
            if (_scroll != null) _scroll.SetWidth(target_width);
            if (_header != null)
                _header.sizeDelta = new Vector2(Mathf.Max(80f, target_width), _header_height);

            ApplyTop(target_width);

            float width = _scroll != null ? _scroll.ListWidth : Mathf.Max(200f, target_width - 8f);
            if (width < 80f) width = 200f;

            List<CountryIndexData.Row> rows = CountryIndexData.Gather();
            if (_header_count != null)
                _header_count.text = rows.Count.ToString();

            UiKit.Clear(_column);
            if (rows.Count == 0)
            {
                AddLine(width, L("cn_country_index_empty", "尚无国家档案"));
            }
            else
            {
                for (int i = 0; i < rows.Count; i++)
                    AddRow(width, rows[i], i % 2 == 0);
            }

            UiKit.ApplyFont(_column);
            RectTransform column_rect = _column as RectTransform;
            if (column_rect != null) LayoutRebuilder.ForceRebuildLayoutImmediate(column_rect);
            Canvas.ForceUpdateCanvases();
            if (_scroll != null) _scroll.ResetToTop();
        }

        // ------------------------------------------------------------ 页签注入

        /// <summary>
        /// 挑一个未启用的原版页签槽。优先 list_kingdoms 的 Dead 槽（0.51.2 未启用，
        /// 位置正好在第二个页签）；Dead 槽不满足条件时交给 LineageTabKit.TryUseHiddenTab
        /// 收最靠上的可用空槽。查找/可用性判定都复用 kit，本地不再维护第二套遍历。
        /// </summary>
        private static WindowMetaTab FindHiddenTab(WindowMetaTabButtonsContainer pContainer)
        {
            WindowMetaTab dead = LineageTabKit.FindTab(pContainer, "Dead");
            if (dead != null && !dead.gameObject.activeSelf
                && LineageTabKit.HasUsableRect(dead.transform as RectTransform))
                return dead;

            return LineageTabKit.TryUseHiddenTab(pContainer, TabName, false);
        }

        private static void ConfigureTab(WindowMetaTab pTab, ScrollWindow pWindow,
                                         WindowMetaTabButtonsContainer pContainer)
        {
            // 复用的原版条件页签带 DragOrderElement / LocalizedText，直接激活会在 Start 里
            // 重复挂 Canvas、并以空 key 调 getText(null)；先关掉拆干净再激活。
            LineageTabKit.SanitizeTabObject(pTab.gameObject);
            pTab.name = TabName;

            pTab.gameObject.SetActive(true);
            LineageTabKit.ConfigureTooltip(pTab, "cn_country_index_tab", "cn_country_index_tab_desc");
            pTab.toggleActive(true);

            if (pTab.tab_action == null) pTab.tab_action = new WindowMetaTabEvent();
            pTab.tab_action.RemoveAllListeners();
            pTab.tab_action.AddListener(delegate(WindowMetaTab current)
            {
                pContainer.showTab(current);
                Refresh();
            });

            pTab.tab_elements.Clear();
            ApplyIcon(pTab.gameObject);

            // 原版页签是图标式，Text 子物体默认关闭；这里再清一次，避免复用的
            // Dead 槽位残留「死亡」等旧标签。
            Text[] labels = pTab.gameObject.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < labels.Length; i++)
            {
                if (labels[i] == null) continue;
                labels[i].text = string.Empty;
                labels[i].gameObject.SetActive(false);
            }

            _tab = pTab;
            _container = pContainer;
            _window_viewport = pWindow.transform_viewport;
        }

        private static void BindExisting(WindowMetaTab pTab, ScrollWindow pWindow,
                                         WindowMetaTabButtonsContainer pContainer)
        {
            _tab = pTab;
            _container = pContainer;
            _window_viewport = pWindow.transform_viewport;
            _content = pTab.tab_elements != null && pTab.tab_elements.Count > 0
                ? pTab.tab_elements[0].gameObject
                : null;

            if (_content == null && _window_viewport != null)
            {
                Transform found = _window_viewport.Find(ContentName);
                if (found != null) _content = found.gameObject;
            }
            if (_content == null) return;

            _scroll = _content.GetComponentInChildren<ClanScrollList>(true);
            if (_scroll != null) _column = _scroll.content;

            Transform header = _content.transform.Find(HeaderName);
            _header = header as RectTransform;
            if (_header != null && _header.rect.height >= 14f) _header_height = _header.rect.height;
            Transform count = header == null ? null : header.Find(HeaderCountName);
            _header_count = count == null ? null : count.GetComponent<Text>();
        }

        private static IEnumerator Retry(ScrollWindow pWindow)
        {
            for (int i = 0; i < 10; i++)
            {
                yield return null;
                if (pWindow == null) break;

                try
                {
                    Ensure(pWindow);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[CN_Lineage] 往昔之国页签延迟注入失败：" + e.Message);
                }

                if (_tab != null) break;
            }

            _retrying = false;
        }

        private static void ApplyIcon(GameObject pTabObject)
        {
            Sprite sprite = SpriteTextureLoader.getSprite("ui/Icons/iconDeadKingdom");
            if (sprite == null) sprite = SpriteTextureLoader.getSprite("ui/Icons/iconKingdomList");
            if (sprite == null) return;

            Image root = pTabObject.GetComponent<Image>();
            Image[] images = pTabObject.GetComponentsInChildren<Image>(true);
            foreach (Image image in images)
            {
                if (image == null || image == root) continue;
                image.sprite = sprite;
                image.enabled = true;
                image.gameObject.SetActive(true);
                return;
            }

            GameObject icon = new GameObject("cn_tab_icon", typeof(RectTransform), typeof(Image));
            icon.transform.SetParent(pTabObject.transform, false);
            RectTransform rect = icon.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(16f, 16f);
            Image icon_image = icon.GetComponent<Image>();
            icon_image.sprite = sprite;
            icon_image.raycastTarget = false;
        }

        /// <summary>
        /// 页签容器在 OnEnable 时已经算过 _tabs_with_content；我们是之后注入的，
        /// 不刷新的话快捷键枚举会漏掉「往昔之国」，点击/显示本身不受影响。
        /// </summary>
        private static void RefillTabs()
        {
            if (_container == null) return;
            try
            {
                MethodInfo method = typeof(WindowMetaTabButtonsContainer).GetMethod(
                    "refillTabsWithContent", BindingFlags.Instance | BindingFlags.NonPublic);
                if (method != null) method.Invoke(_container, null);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CN_Lineage] 刷新往昔之国页签列表失败：" + e.Message);
            }
        }

        // ------------------------------------------------------------ 内容

        private static void BuildContent(ScrollWindow pWindow)
        {
            RectTransform viewport = pWindow.transform_viewport;
            if (viewport == null || _tab == null) return;

            CacheBannerPrefab(pWindow);

            float width = Mathf.Max(120f, viewport.rect.width);
            GameObject root = new GameObject(ContentName, typeof(RectTransform));
            root.transform.SetParent(viewport, false);

            RectTransform rect = root.transform as RectTransform;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(width, Mathf.Max(80f, viewport.rect.height));

            LayoutElement layout = root.AddComponent<LayoutElement>();
            layout.ignoreLayout = true;
            _content = root;

            _header = UiNativeListHeader.Build(root.transform, width,
                "cn_country_index_title",
                L("cn_country_index_title", "往昔之国"),
                "ui/Icons/iconKingdomList", UiPalette.DetailSize,
                out _header_count, out _header_height);
            if (_header == null) BuildFallbackHeader(root.transform, width);

            BuildChrome(root.transform, width);

            float top = ListTop();
            // 用默认右侧预留：滚动条占 6f，列表内容不再铺到窗口右缘被 mask 裁掉。
            _scroll = ClanScrollList.Create(root.transform, viewport, width, top, 0f,
                "cn_country_index_scroll");
            ApplyTop(width);

            _column = _scroll.content;
            _column.name = "cn_country_index_column";
            VerticalLayoutGroup group = _column.GetComponent<VerticalLayoutGroup>();
            if (group != null) group.childControlWidth = true;

            _tab.tab_elements.Add(root.transform);
            root.SetActive(false);
            RefillTabs();
            Debug.Log("[CN_Lineage] 往昔之国页签已注入 list_kingdoms（顶部留白 " +
                      _content_top.ToString("0") + "）");
        }

        /// <summary>
        /// 从原版 list_kingdoms 的 _list_element_prefab 里取「Kingdom Banner」子物体，
        /// 只借它的盾徽视觉；行本身仍是账本数据排出来的。
        /// 取料与页签/宽窗共用，不各自维护一份反射。
        /// </summary>
        private static void CacheBannerPrefab(ScrollWindow pWindow)
        {
            if (pWindow == null) return;
            CountryIndexData.CacheBanner(pWindow.transform);
        }

        // ------------------------------------------------------------ 说明与页脚

        /// <summary>
        /// 标题栏下的目录口径说明与列表底的国祚下限注。两块都不进滚动列：
        /// 说明随窗口固定，页脚兼作独立宽窗入口，国家再多也不会把入口滚出视野。
        /// </summary>
        private static void BuildChrome(Transform pParent, float pWidth)
        {
            float inner = Mathf.Max(20f, pWidth - ChromePad * 2f);

            _note = UiKit.TextAt(pParent, L("cn_country_index_note",
                    "依终年由近及远排列；终年未载者列后。点击条目查看该国国史。"),
                UiPalette.NoteSize, TextAnchor.UpperLeft, UiPalette.ReaderMuted,
                ChromePad, ListTop() - NoteBottomGap - NoteHeight, inner, NoteHeight);
            _note.name = "cn_country_index_note";
            _note.horizontalOverflow = HorizontalWrapMode.Wrap;
            _note.verticalOverflow = VerticalWrapMode.Truncate;
            _note.raycastTarget = false;

            GameObject bar = new GameObject("cn_country_index_footer",
                typeof(RectTransform), typeof(Image));
            bar.transform.SetParent(pParent, false);
            _footer = bar.transform as RectTransform;
            Image background = bar.GetComponent<Image>();
            background.color = UiPalette.RowAlt;
            background.raycastTarget = false;
            UiKit.Hairline(bar.transform, 0f, 0f, pWidth, UiPalette.RuleDim);

            Text caption = UiKit.TextAt(bar.transform,
                L("cn_country_index_footer", "国祚带 + 表示始见以来的下限"),
                UiPalette.NoteSize, TextAnchor.MiddleLeft, UiPalette.ReaderMuted,
                ChromePad, 0f, Mathf.Max(20f, inner - WideButtonWidth - 6f), FooterHeight);
            caption.name = "cn_country_index_footer_text";
            caption.horizontalOverflow = HorizontalWrapMode.Wrap;
            caption.verticalOverflow = VerticalWrapMode.Truncate;
            caption.raycastTarget = false;

            _wide_button = UiKit.Plate(bar.transform, "cn_country_index_wide",
                L("cn_country_index_wide", "宽窗"),
                0f, (FooterHeight - WideButtonHeight) * 0.5f, WideButtonWidth, WideButtonHeight,
                OpenWide, UiPalette.ReaderText, UiPalette.NoteSize);
            if (_wide_button != null)
            {
                // 不调 StyleButton：它会把字抬到阅读档（16），46×18 的小按钮装不下；
                // 窄页签按规范继续用 8 号字与原版窗内的漆底键。
                UiRowTip.Attach(_wide_button.gameObject, L("cn_country_index_wide", "宽窗"),
                    L("cn_country_index_wide_hint", "独立大窗 · 全目录"));
            }
        }

        /// <summary>说明与页脚跟着窗口宽度重放；两块都贴内容根右缘，不压住滚动条。</summary>
        private static void ArrangeChrome(float pWidth)
        {
            if (_content == null || _window_viewport == null) return;

            float area = Mathf.Max(80f, _window_viewport.rect.height - _content_top);
            float inner = Mathf.Max(20f, pWidth - ChromePad * 2f);

            if (_note != null)
            {
                _note.rectTransform.sizeDelta = new Vector2(inner, NoteHeight);
                UiKit.TopLeft(_note.rectTransform, ChromePad,
                    ListTop() - NoteBottomGap - NoteHeight, inner, NoteHeight);
            }

            if (_footer == null) return;
            float footer_y = Mathf.Max(ListTop(), area - FooterBottomGap - FooterHeight);
            UiKit.TopLeft(_footer, ChromePad, footer_y, inner, FooterHeight);

            if (_wide_button != null)
            {
                RectTransform button_rect = _wide_button.transform as RectTransform;
                UiKit.TopLeft(button_rect, inner - WideButtonWidth,
                    (FooterHeight - WideButtonHeight) * 0.5f, WideButtonWidth, WideButtonHeight);
            }

            Transform caption = _footer.Find("cn_country_index_footer_text");
            if (caption != null)
                UiKit.TopLeft(caption as RectTransform, ChromePad, 0f,
                    Mathf.Max(20f, inner - WideButtonWidth - 6f), FooterHeight);
        }

        /// <summary>列表顶端：标题栏 + 说明块之下。</summary>
        private static float ListTop()
        {
            return HeaderTopGap + _header_height + HeaderBottomGap + NoteTopGap + NoteHeight;
        }

        /// <summary>页脚占掉的高度：列表高度必须让开它，否则末行被压在页脚下面。</summary>
        private static float FooterBand()
        {
            return FooterTopGap + FooterHeight + FooterBottomGap;
        }

        /// <summary>
        /// 独立宽窗入口（形态 B）：页签原样留着，另开一扇同数据的大窗。
        /// 与大页入口同一层级，不抢行点击。
        /// </summary>
        private static void OpenWide()
        {
            if (_content == null) return;
            CountryIndexWindow.Open(_content.transform);
        }

        private static void BuildFallbackHeader(Transform pParent, float pWidth)
        {
            GameObject band = new GameObject(HeaderName, typeof(RectTransform), typeof(Image));
            band.transform.SetParent(pParent, false);

            RectTransform rect = band.transform as RectTransform;
            UiKit.TopLeft(rect, 0f, HeaderTopGap, pWidth, 22f);

            Image background = band.GetComponent<Image>();
            background.color = UiPalette.Lacquer;
            background.raycastTarget = false;
            UiKit.Hairline(band.transform, 0f, 21f, pWidth, UiPalette.Rule);

            UiKit.AnchoredText(band.transform, L("cn_country_index_title", "往昔之国"),
                UiPalette.DetailSize, TextAnchor.MiddleCenter, UiPalette.Gold, 0f, 0f, pWidth, 22f);
            _header_count = UiKit.AnchoredText(band.transform, string.Empty,
                UiPalette.DetailSize, TextAnchor.MiddleRight, UiPalette.Muted,
                Mathf.Max(0f, pWidth - 70f), 0f, 60f, 22f);
            _header_count.name = HeaderCountName;

            _header = rect;
            _header_height = 22f;
        }

        /// <summary>
        /// 内容根整体下移到原版标题栏的位置，给窗口公共插图留出原来的高度。
        /// 建页与每次 Refresh 都走这里，窗口尺寸变化后不会退回 viewport 顶端。
        /// 读不到原版标题栏时退 0（保持旧行为），不猜一个固定高度。
        /// </summary>
        private static void ApplyTop(float pWidth)
        {
            if (_content == null || _window_viewport == null) return;

            float native = UiNativeListHeader.NativeTopOffset(_window_viewport);
            _content_top = native >= 0f
                ? Mathf.Clamp(native - HeaderTopGap, 0f, _window_viewport.rect.height * 0.6f)
                : 0f;

            RectTransform root_rect = _content.transform as RectTransform;
            if (root_rect != null)
            {
                root_rect.anchoredPosition = new Vector2(0f, -_content_top);
                root_rect.sizeDelta = new Vector2(pWidth,
                    Mathf.Max(80f, _window_viewport.rect.height - _content_top));
            }

            float top = ListTop();
            float area = Mathf.Max(80f, _window_viewport.rect.height - _content_top);
            RectTransform scroll_host = _scroll == null ? null : _scroll.transform as RectTransform;
            if (scroll_host != null)
                UiKit.TopLeft(scroll_host, 0f, top, pWidth,
                    Mathf.Max(80f, area - top - FooterBand()));

            ArrangeChrome(pWidth);
        }

        private static float ResolveWidth()
        {
            if (_window_viewport != null && _window_viewport.rect.width >= 120f)
                return _window_viewport.rect.width;

            if (_content != null)
            {
                RectTransform rect = _content.transform as RectTransform;
                if (rect != null && rect.rect.width >= 120f) return rect.rect.width;
            }

            return 360f;
        }

        // ------------------------------------------------------------ 行

        private static void AddRow(float pWidth, CountryIndexData.Row pRow, bool pEven)
        {
            PolityView polity = pRow.polity;
            long id = polity.kingdomId;
            int index = polity.index;
            RectTransform row = NewRow(pWidth, RowHeight,
                pEven ? UiPalette.TableRow : UiPalette.TableRowAlt,
                delegate { CountryHistoryWindow.Open(id, index, _content.transform); });

            // 死国对象只查一次：盾徽视觉与国名的国家色共用。
            Kingdom dead = CountryIndexData.DeadKingdom(id);
            CountryIndexData.AddBanner(row, dead, 2f, (RowHeight - BannerSize) * 0.5f, BannerSize);

            float right_edge = pWidth - RightPad;
            float badge_x = right_edge - BadgeWidth;
            AddBadge(row, badge_x);
            float content_right = badge_x - BadgeGap;

            // 上排：国名 + 状态。两列都收在内容右缘内，状态不越过徽章卡片。
            string status = CountryIndexData.Status(polity);
            float status_max = Mathf.Max(StatusMinWidth, content_right * StatusMaxShare);
            float status_width = Mathf.Clamp(
                UiTextFit.Estimate(status, UiPalette.NoteSize) + 4f,
                StatusMinWidth, status_max);
            float status_x = Mathf.Max(NameX + NameMinWidth + 6f, content_right - status_width);
            float name_width = Mathf.Max(NameMinWidth, status_x - NameX - 6f);

            string name = CountryIndexData.Name(polity);
            Text name_text = UiKit.TextAt(row,
                UiTextFit.Fit(name, string.Empty, name_width, UiPalette.BodySize),
                UiPalette.BodySize, TextAnchor.MiddleLeft, CountryNameColor(dead),
                NameX, NameY, name_width, 18f, UiFontRole.Title);
            FitText(name_text);

            Text status_text = UiKit.TextAt(row,
                UiTextFit.Fit(status, string.Empty, status_width, UiPalette.NoteSize),
                UiPalette.NoteSize, TextAnchor.MiddleRight,
                polity.endedKnown ? UiPalette.ReaderMuted : UiPalette.ReaderGold,
                status_x, NameY, status_width, 18f);
            FitText(status_text);

            // 下排三格：国祚 / 末王 / 终局。末王是人名，按 1.7 份给宽；
            // 三格等分时 232 宽的窗口里图标会吃掉大半，人名只剩一个字（实机截图）。
            float available = Mathf.Max(0f, content_right - NameX - CellGap * 2f);
            float unit = available / (2f + KingCellShare);
            float king_width = unit * KingCellShare;
            float king_x = NameX + unit + CellGap;
            float end_x = king_x + king_width + CellGap;
            AddMetric(row, NameX, StatY, unit, "ui/Icons/iconAge", CountryIndexData.Age(polity), "—");
            AddMetric(row, king_x, StatY, king_width,
                "ui/Icons/iconKings", CountryIndexData.LastKing(polity), "—");
            AddMetric(row, end_x, StatY, unit,
                "ui/Icons/iconDeadKingdom", CountryIndexData.EndKind(polity), "—");
        }

        /// <summary>文本一律关在自身 Rect 内，不许横向溢出到邻列或窗口 mask 外。</summary>
        private static void FitText(Text pText)
        {
            if (pText == null) return;
            pText.horizontalOverflow = HorizontalWrapMode.Wrap;
            pText.verticalOverflow = VerticalWrapMode.Truncate;
            pText.raycastTarget = false;
        }

        /// <summary>
        /// 国名沿用原版国家色（对象自身 ColorAsset），死国取不到时退回 Gold。
        /// 过暗的颜色退回 Gold，保证深色行底上仍可读。
        /// </summary>
        private static Color CountryNameColor(Kingdom pDead)
        {
            if (pDead == null) return UiPalette.Gold;
            try
            {
                ColorAsset asset = pDead.getColor();
                if (asset == null) return UiPalette.Gold;
                Color color = asset.getColorMainSecond();
                return color.r + color.g + color.b < 0.9f ? UiPalette.Gold : color;
            }
            catch
            {
                return UiPalette.Gold;
            }
        }

        /// <summary>
        /// 行右端的徽章位：原版像素死国图标压在 ReaderSheet 半透明底上，左缘一根金发丝线收边。
        /// 原先用 UiChrome.Frame() 自绘九宫格——那是整屏浮层的框面语言，塞进 34×40 的小格子
        /// 只剩一圈脏边；这一轮统一回原版像素素材。实际点击仍由整行 Button 接，这里只负责看。
        /// </summary>
        private static void AddBadge(RectTransform pRow, float pX)
        {
            GameObject go = new GameObject("cn_country_badge", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pRow, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            UiKit.TopLeft(rect, pX, (RowHeight - BadgeHeight) * 0.5f, BadgeWidth, BadgeHeight);

            Image plate = go.GetComponent<Image>();
            plate.color = UiPalette.ReaderSheet;
            plate.raycastTarget = false;
            UiKit.VLine(go.transform, 0f, 0f, BadgeHeight, UiPalette.Rule);

            Sprite icon = SpriteTextureLoader.getSprite("ui/Icons/iconDeadKingdom");
            if (icon == null) return;

            float size = BadgeIconSize + 4f;
            GameObject icon_object = new GameObject("cn_country_badge_icon",
                typeof(RectTransform), typeof(Image));
            icon_object.transform.SetParent(go.transform, false);
            RectTransform icon_rect = icon_object.GetComponent<RectTransform>();
            UiKit.TopLeft(icon_rect, (BadgeWidth - size) * 0.5f,
                (BadgeHeight - size) * 0.5f, size, size);
            Image icon_image = icon_object.GetComponent<Image>();
            icon_image.sprite = icon;
            icon_image.preserveAspect = true;
            icon_image.raycastTarget = false;
        }

        private static void AddMetric(RectTransform pRow, float pX, float pY, float pWidth,
                                      string pIconPath, string pValue, string pShort)
        {
            // 原版数值关在深灰胶囊里；裸字加整行细线会变成自绘表格，不像原版卡片。
            GameObject plate = new GameObject("cn_country_stat_plate",
                typeof(RectTransform), typeof(Image));
            plate.transform.SetParent(pRow, false);
            RectTransform plate_rect = plate.GetComponent<RectTransform>();
            UiKit.TopLeft(plate_rect, pX, pY, pWidth, StatHeight + 2f);
            Image plate_image = plate.GetComponent<Image>();
            plate_image.color = UiPalette.Lacquer;
            plate_image.raycastTarget = false;
            UiKit.Hairline(plate.transform, 0f, StatHeight + 1f, pWidth, UiPalette.RuleDim);

            float inner_x = pX + MetricPad;
            Sprite icon = SpriteTextureLoader.getSprite(pIconPath);
            if (icon != null)
            {
                GameObject icon_object = new GameObject("cn_country_stat_icon",
                    typeof(RectTransform), typeof(Image));
                icon_object.transform.SetParent(pRow, false);
                RectTransform icon_rect = icon_object.GetComponent<RectTransform>();
                UiKit.TopLeft(icon_rect, inner_x, pY + 1f, StatIconSize, StatIconSize);

                Image image = icon_object.GetComponent<Image>();
                image.sprite = icon;
                image.preserveAspect = true;
                image.raycastTarget = false;
                inner_x += StatIconSize + 2f;
            }

            float text_width = Mathf.Max(8f, pX + pWidth - MetricPad - inner_x);
            string display = UiTextFit.Fit(pValue, pShort, text_width, UiPalette.DetailSize);
            Text label = UiKit.TextAt(pRow, display, UiPalette.DetailSize, TextAnchor.MiddleLeft,
                UiPalette.ReaderText, inner_x, pY, text_width, StatHeight);
            FitText(label);
        }

        private static void AddLine(float pWidth, string pText)
        {
            RectTransform row = NewRow(pWidth, EmptyRowHeight, UiPalette.Transparent, null);
            UiKit.TextAt(row, pText, UiPalette.DetailSize, TextAnchor.MiddleLeft,
                UiPalette.ReaderMuted, 6f, 0f, Mathf.Max(20f, pWidth - 8f), EmptyRowHeight);
        }

        private static RectTransform NewRow(float pWidth, float pHeight, Color pColor,
                                            UnityEngine.Events.UnityAction pOnClick)
        {
            GameObject go = new GameObject("cn_country_index_row", typeof(RectTransform),
                typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(_column, false);

            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, 0f, 0f, pWidth, pHeight);

            Image background = go.GetComponent<Image>();
            background.color = pColor;
            background.raycastTarget = pOnClick != null;

            LayoutElement layout = go.GetComponent<LayoutElement>();
            layout.preferredWidth = pWidth;
            layout.preferredHeight = pHeight;
            layout.minHeight = pHeight;

            if (pOnClick != null)
            {
                Button button = go.AddComponent<Button>();
                button.targetGraphic = background;
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(pOnClick);
                UiHover.Attach(background, pColor, UiPalette.TableHover);
            }

            return rect;
        }

        /// <summary>取词统一走 UiKit.Localize（原先是转调画布，绕了一层）。</summary>
        private static string L(string pKey, string pFallback)
        {
            return UiKit.Localize(pKey, pFallback);
        }
    }
}
