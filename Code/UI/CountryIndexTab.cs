using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 「往昔之国」原版宿主内页签（口径 A：嵌入 <c>list_kingdoms</c> 原版 ScrollWindow）。
    ///
    /// 复用原版未启用的 <c>Dead</c> 页签槽位，切到本页时在原版窗内呈现 UI 3.4 净面凹凸
    /// 紧凑目录（原版死国盾徽 / 国号+末君+起讫 / 国祚 / 终局），顶部带排序循环摘要条，
    /// 底部固定「往昔之国 · 宽窗 ↗」「天下年表 ↗」两枚 3.4 凸起石钮。
    ///
    /// 数据与文本口径与 <see cref="CountryIndexWindow"/> 共用 <see cref="CountryIndexData"/>，
    /// 顶部留白通过 <see cref="UiNativeListHeader.NativeTopOffset"/> 避让原版公共插图。
    /// </summary>
    internal static class CountryIndexTab
    {
        private const string TabName = "cn_country_index_tab";
        private const string ContentName = "cn_country_index_content";
        private const string HeaderName = "cn_native_header";
        private const string HeaderCountName = "cn_native_header_count";

        private const float HeaderTopGap = 4f;
        private const float HeaderBottomGap = 4f;
        private const float ModeBarHeight = 20f;
        private const float ModeBarBottomGap = 4f;
        private const float SortChipWidth = 76f;
        private const float SortChipHeight = 16f;
        private const float FooterTopGap = 5f;
        private const float FooterHeight = 24f;
        private const float FooterBottomGap = 3f;

        private const float RowHeaderHeight = 18f;
        private const float RowHeight = 38f;
        private const float EmptyCardHeight = 48f;
        private const float BannerBoxSize = 24f;
        private const float LeftPad = 6f;
        private const float RightPad = 8f;
        private const float AgeColWidth = 38f;
        private const float EndColWidth = 36f;
        private const float ColGap = 4f;
        private const float FallbackTopRatio = 0.18f;

        private static WindowMetaTab _tab;
        private static WindowMetaTabButtonsContainer _container;
        private static ScrollWindow _window;
        private static GameObject _content;
        private static ClanScrollList _scroll;
        private static Transform _column;
        private static RectTransform _window_viewport;
        private static RectTransform _header;
        private static Text _header_count;
        private static RectTransform _mode_bar;
        private static Text _mode_summary;
        private static RectTransform _sort_chip;
        private static Text _sort_chip_text;
        private static RectTransform _footer;
        private static RectTransform _wide_btn;
        private static RectTransform _timeline_btn;

        private static float _header_height = 22f;
        private static float _content_top;
        private static CountryIndexData.CountryIndexSort _sort = CountryIndexData.CountryIndexSort.RecentEnd;
        private static bool _retrying;
        private static bool _logged_no_tab;
        private static bool _logged_no_container;

        internal static void Ensure(ScrollWindow pWindow)
        {
            if (pWindow == null) return;

            WindowMetaTabButtonsContainer container = ResolveContainer(pWindow);
            if (container == null)
            {
                if (!_logged_no_container)
                {
                    _logged_no_container = true;
                    Debug.LogWarning("[CN_Lineage] list_kingdoms 找不到可用的 WindowMetaTabButtonsContainer，往昔之国页签不可用");
                }
                return;
            }

            _window = pWindow;
            _window_viewport = pWindow.transform_viewport;

            WindowMetaTab existing = LineageTabKit.FindTab(container, TabName);
            if (existing != null)
            {
                BindExisting(existing, pWindow, container);
                if (_content == null || _column == null)
                {
                    if (_content != null)
                    {
                        UnityEngine.Object.Destroy(_content);
                        ClearRefs();
                    }
                    ConfigureTab(existing, pWindow, container);
                    BuildContent(pWindow);
                }
                else if (container.getActiveTab() == existing)
                {
                    Refresh();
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

        // ------------------------------------------------------------ 页签注入

        private static WindowMetaTabButtonsContainer ResolveContainer(ScrollWindow pWindow)
        {
            WindowMetaTabButtonsContainer container = pWindow.tabs;
            if (container != null) return container;

            // list_kingdoms 同时有左侧 Tabs 与右侧 Tabs Right；兜底必须选含 Dead 或本页签的那套。
            WindowMetaTabButtonsContainer[] containers =
                pWindow.GetComponentsInChildren<WindowMetaTabButtonsContainer>(true);
            for (int i = 0; i < containers.Length; i++)
            {
                if (containers[i] != null
                    && (LineageTabKit.FindTab(containers[i], "Dead") != null
                        || LineageTabKit.FindTab(containers[i], TabName) != null))
                {
                    return containers[i];
                }
            }
            return null;
        }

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
            LineageTabKit.ApplyIcon(pTab.gameObject,
                "ui/Icons/iconDeadKingdom", "ui/Icons/iconKingdomList");

            // 清理复用 Dead 槽可能残留的旧标签文本。
            Text[] labels = pTab.gameObject.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < labels.Length; i++)
            {
                if (labels[i] == null) continue;
                labels[i].text = string.Empty;
                labels[i].gameObject.SetActive(false);
            }

            _tab = pTab;
            _container = pContainer;
            _window = pWindow;
            _window_viewport = pWindow.transform_viewport;
        }

        private static void BindExisting(WindowMetaTab pTab, ScrollWindow pWindow,
                                         WindowMetaTabButtonsContainer pContainer)
        {
            _tab = pTab;
            _container = pContainer;
            _window = pWindow;
            _window_viewport = pWindow.transform_viewport;
            _content = pTab.tab_elements != null && pTab.tab_elements.Count > 0 && pTab.tab_elements[0] != null
                ? pTab.tab_elements[0].gameObject
                : null;

            if (_content == null && _window_viewport != null)
            {
                Transform found = _window_viewport.Find(ContentName);
                if (found != null) _content = found.gameObject;
            }
            if (_content == null) return;

            _scroll = _content.GetComponentInChildren<ClanScrollList>(true);
            if (_scroll != null)
            {
                ApplyScrollWell(_scroll);
                _column = _scroll.content;
            }

            Transform header = _content.transform.Find(HeaderName);
            _header = header as RectTransform;
            if (_header != null && _header.rect.height >= 14f) _header_height = _header.rect.height;
            Transform count = header == null ? null : header.Find(HeaderCountName);
            _header_count = count == null ? null : count.GetComponent<Text>();

            Transform modeBar = _content.transform.Find("cn_country_index_mode_bar");
            _mode_bar = modeBar as RectTransform;
            Transform modeSummary = modeBar == null ? null : modeBar.Find("cn_country_index_mode_text");
            _mode_summary = modeSummary == null ? null : modeSummary.GetComponent<Text>();
            Transform sortChip = modeBar == null ? null : modeBar.Find("cn_country_index_sort_chip");
            _sort_chip = sortChip as RectTransform;
            Transform sortText = sortChip == null ? null : sortChip.Find("cn_stone_label");
            _sort_chip_text = sortText == null ? null : sortText.GetComponent<Text>();

            Transform footer = _content.transform.Find("cn_country_index_footer");
            _footer = footer as RectTransform;
            _wide_btn = footer == null ? null : footer.Find("cn_country_index_wide") as RectTransform;
            _timeline_btn = footer == null ? null : footer.Find("cn_country_index_timeline") as RectTransform;
        }

        private static void ClearRefs()
        {
            _content = null;
            _scroll = null;
            _column = null;
            _header = null;
            _header_count = null;
            _mode_bar = null;
            _mode_summary = null;
            _sort_chip = null;
            _sort_chip_text = null;
            _footer = null;
            _wide_btn = null;
            _timeline_btn = null;
        }

        private static void RefillTabs()
        {
            if (_container == null) return;
            try
            {
                MethodInfo method = AccessTools.Method(typeof(WindowMetaTabButtonsContainer), "refillTabsWithContent");
                if (method != null) method.Invoke(_container, null);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CN_Lineage] 刷新往昔之国页签列表失败：" + e.Message);
            }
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

                if (FindInjected(pWindow) != null) break;
            }

            _retrying = false;
        }

        private static WindowMetaTab FindInjected(ScrollWindow pWindow)
        {
            if (pWindow == null) return null;
            WindowMetaTabButtonsContainer[] containers =
                pWindow.GetComponentsInChildren<WindowMetaTabButtonsContainer>(true);
            for (int i = 0; i < containers.Length; i++)
            {
                WindowMetaTab tab = containers[i] == null ? null : LineageTabKit.FindTab(containers[i], TabName);
                if (tab != null) return tab;
            }
            return null;
        }

        // ------------------------------------------------------------ 内容构建

        private static void BuildContent(ScrollWindow pWindow)
        {
            RectTransform viewport = pWindow.transform_viewport;
            if (viewport == null || _tab == null) return;

            CountryIndexData.CacheBanner(pWindow.transform);

            float width = ResolveWidth(viewport);
            GameObject root = new GameObject(ContentName, typeof(RectTransform));
            root.transform.SetParent(viewport, false);

            RectTransform rect = root.transform as RectTransform;
            UiKit.AnchorTopLeft(rect);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(width, Mathf.Max(100f, viewport.rect.height));

            LayoutElement layout = root.AddComponent<LayoutElement>();
            layout.ignoreLayout = true;
            _content = root;

            _header = UiNativeListHeader.Build(root.transform, width,
                "cn_country_index_title", L("cn_country_index_title", "往昔之国"),
                "ui/Icons/iconKingdomList", UiPalette.DetailSize,
                out _header_count, out _header_height);
            if (_header == null) BuildFallbackHeader(root.transform, width);

            BuildModeBar(root.transform, width);

            float top = ListTop();
            _scroll = ClanScrollList.Create(root.transform, viewport, width,
                top + FooterBand(), 0f, "cn_country_index_scroll");
            ApplyScrollWell(_scroll);
            _column = _scroll.content;
            _column.name = "cn_country_index_column";
            VerticalLayoutGroup group = _column.GetComponent<VerticalLayoutGroup>();
            if (group != null) group.childControlWidth = true;

            BuildFooter(root.transform, width);

            _tab.tab_elements.Add(root.transform);
            root.SetActive(false);
            ApplyLayout(width);
            RefillTabs();
            Debug.Log("[CN_Lineage] 往昔之国紧凑内页已注入 list_kingdoms（顶部留白 "
                + _content_top.ToString("0") + "）");
        }

        private static void BuildFallbackHeader(Transform pParent, float pWidth)
        {
            _header_height = 22f;
            GameObject band = new GameObject(HeaderName, typeof(RectTransform), typeof(Image));
            band.transform.SetParent(pParent, false);

            RectTransform rect = band.transform as RectTransform;
            UiKit.TopLeft(rect, 0f, HeaderTopGap, pWidth, _header_height);

            Image background = band.GetComponent<Image>();
            background.sprite = UiChrome.RecessWell(true);
            background.type = Image.Type.Sliced;
            background.color = Color.white;
            background.raycastTarget = false;
            UiKit.Hairline(band.transform, 1f, 0f, Mathf.Max(0f, pWidth - 2f), UiPalette.BronzeDim);
            UiKit.Hairline(band.transform, 1f, _header_height - 1f, Mathf.Max(0f, pWidth - 2f), UiPalette.Bronze);

            Text title = UiKit.TextAt(band.transform, L("cn_country_index_title", "往昔之国"),
                UiPalette.DetailSize, TextAnchor.MiddleCenter, UiPalette.SlabGold,
                0f, 0f, pWidth, _header_height, UiFontRole.Title);
            title.supportRichText = false;
            title.raycastTarget = false;

            _header_count = UiKit.TextAt(band.transform, string.Empty,
                UiPalette.DetailSize, TextAnchor.MiddleRight, UiPalette.SlabInkMuted,
                Mathf.Max(0f, pWidth - 68f), 0f, 60f, _header_height, UiFontRole.Body);
            _header_count.name = HeaderCountName;
            _header_count.supportRichText = false;
            _header_count.raycastTarget = false;

            _header = rect;
        }

        private static void BuildModeBar(Transform pParent, float pWidth)
        {
            GameObject bar = new GameObject("cn_country_index_mode_bar", typeof(RectTransform), typeof(Image));
            bar.transform.SetParent(pParent, false);
            _mode_bar = bar.transform as RectTransform;
            UiKit.TopLeft(_mode_bar, 0f, HeaderTopGap + _header_height + HeaderBottomGap, pWidth, ModeBarHeight);

            Image bg = bar.GetComponent<Image>();
            bg.sprite = UiChrome.RecessWell(true);
            bg.type = Image.Type.Sliced;
            bg.color = Color.white;
            bg.raycastTarget = false;

            _mode_summary = UiKit.TextAt(bar.transform, string.Empty, UiPalette.NoteSize,
                TextAnchor.MiddleLeft, UiPalette.SlabInkMuted,
                6f, (ModeBarHeight - 16f) * 0.5f, Mathf.Max(40f, pWidth - SortChipWidth - 16f), 16f);
            _mode_summary.name = "cn_country_index_mode_text";
            _mode_summary.supportRichText = false;
            _mode_summary.raycastTarget = false;

            Text chipLabel;
            _sort_chip = MakeStoneButton(bar.transform, "cn_country_index_sort_chip", SortText(_sort),
                Mathf.Max(4f, pWidth - SortChipWidth - 4f), (ModeBarHeight - SortChipHeight) * 0.5f,
                SortChipWidth, SortChipHeight, UiPalette.NoteSize, false, CycleSort, out chipLabel);
            _sort_chip_text = chipLabel;
        }

        private static void BuildFooter(Transform pParent, float pWidth)
        {
            GameObject bar = new GameObject("cn_country_index_footer", typeof(RectTransform));
            bar.transform.SetParent(pParent, false);
            _footer = bar.transform as RectTransform;
            UiKit.TopLeft(_footer, 0f, 0f, pWidth, FooterHeight);

            float btnW = Mathf.Max(56f, (pWidth - 6f) * 0.5f);
            Text unused;
            _wide_btn = MakeStoneButton(bar.transform, "cn_country_index_wide",
                L("cn_country_index_wide_btn", "往昔之国 · 宽窗") + " ↗",
                0f, 0f, btnW, FooterHeight, UiPalette.DetailSize, true, OpenWide, out unused);
            _timeline_btn = MakeStoneButton(bar.transform, "cn_country_index_timeline",
                L("cn_world_timeline_title", "天下年表") + " ↗",
                btnW + 6f, 0f, btnW, FooterHeight, UiPalette.DetailSize, false, OpenTimeline, out unused);
        }

        private static RectTransform MakeStoneButton(Transform pParent, string pName, string pText,
                                                     float pX, float pY, float pWidth, float pHeight,
                                                     int pFontSize, bool pGold, UnityAction pOnClick,
                                                     out Text pLabel)
        {
            GameObject go = new GameObject(pName, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pWidth, pHeight);

            Image face = go.GetComponent<Image>();
            face.sprite = UiChrome.RaisedPlinth();
            face.type = Image.Type.Sliced;
            face.color = pGold ? UiPalette.SlabButtonGold : UiPalette.SlabRowOdd;

            Button button = go.GetComponent<Button>();
            button.targetGraphic = face;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = UiPalette.StoneTint();
            if (pOnClick != null) button.onClick.AddListener(pOnClick);

            Image lip = UiKit.Hairline(go.transform, 1f, 1f, Mathf.Max(0f, pWidth - 2f),
                pGold ? UiPalette.BronzeHi : UiPalette.LipTop);
            lip.name = "cn_stone_lip";

            float textH = Mathf.Max(pHeight - 4f, Mathf.Ceil(pFontSize * 1.45f));
            pLabel = UiKit.TextAt(go.transform, pText, pFontSize, TextAnchor.MiddleCenter,
                pGold ? UiPalette.SlabGold : UiPalette.SlabInk,
                3f, (pHeight - textH) * 0.5f - 1f, Mathf.Max(8f, pWidth - 6f), textH, UiFontRole.Body);
            pLabel.name = "cn_stone_label";
            pLabel.supportRichText = false;
            pLabel.raycastTarget = false;
            pLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            return rect;
        }

        private static void ResizeStoneButton(RectTransform pBtn, float pX, float pY, float pWidth, float pHeight)
        {
            if (pBtn == null) return;
            UiKit.TopLeft(pBtn, pX, pY, pWidth, pHeight);
            Transform lip = pBtn.Find("cn_stone_lip");
            if (lip != null) UiKit.TopLeft(lip as RectTransform, 1f, 1f, Mathf.Max(0f, pWidth - 2f), 1f);
            Transform label = pBtn.Find("cn_stone_label");
            if (label != null)
            {
                RectTransform lr = label as RectTransform;
                float textH = lr != null && lr.sizeDelta.y > 0f ? lr.sizeDelta.y : pHeight - 4f;
                UiKit.TopLeft(lr, 3f, (pHeight - textH) * 0.5f - 1f, Mathf.Max(8f, pWidth - 6f), textH);
            }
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

        // ------------------------------------------------------------ 刷新与排版

        internal static void Refresh()
        {
            if (_column == null || _content == null) return;

            float width = ResolveWidth(_window_viewport);
            if (_scroll != null) _scroll.SetWidth(width);
            ApplyLayout(width);

            float listWidth = _scroll != null ? _scroll.ListWidth : Mathf.Max(160f, width - 8f);
            List<CountryIndexData.Row> rows = CountryIndexData.Gather(_sort, CountryIndexData.CountryIndexFilter.All);

            if (_header_count != null)
            {
                _header_count.color = UiPalette.SlabInkMuted;
                _header_count.supportRichText = false;
                _header_count.text = rows.Count.ToString();
            }
            if (_mode_summary != null)
                _mode_summary.text = string.Format(L("cn_index_tab_summary", "全部 · {0} 档案"), rows.Count);
            if (_sort_chip_text != null) _sort_chip_text.text = SortText(_sort);

            UiKit.Clear(_column);
            if (rows.Count == 0)
            {
                AddEmptyCard(listWidth);
            }
            else
            {
                AddColumnHeader(listWidth);
                for (int i = 0; i < rows.Count; i++)
                    AddRow(listWidth, rows[i], i % 2 == 0);
            }

            UiKit.ApplyFont(_content.transform);
            RectTransform columnRect = _column as RectTransform;
            if (columnRect != null) LayoutRebuilder.ForceRebuildLayoutImmediate(columnRect);
            Canvas.ForceUpdateCanvases();
            if (_scroll != null) _scroll.ResetToTop();
        }

        private static void ApplyLayout(float pWidth)
        {
            if (_content == null || _window_viewport == null) return;

            float native = UiNativeListHeader.NativeTopOffset(_window_viewport);
            float fallback = Mathf.Clamp(_window_viewport.rect.height * FallbackTopRatio, 24f, 120f);
            _content_top = native >= 0f
                ? Mathf.Clamp(native - HeaderTopGap, 0f, _window_viewport.rect.height * 0.6f)
                : fallback;

            float areaH = Mathf.Max(110f, _window_viewport.rect.height - _content_top);
            RectTransform rootRect = _content.transform as RectTransform;
            if (rootRect != null)
            {
                rootRect.anchoredPosition = new Vector2(0f, -_content_top);
                rootRect.sizeDelta = new Vector2(pWidth, areaH);
            }

            if (_header != null)
                _header.sizeDelta = new Vector2(Mathf.Max(80f, pWidth), _header_height);

            float modeY = HeaderTopGap + _header_height + HeaderBottomGap;
            if (_mode_bar != null)
            {
                UiKit.TopLeft(_mode_bar, 0f, modeY, pWidth, ModeBarHeight);
                if (_mode_summary != null)
                    UiKit.TopLeft(_mode_summary.rectTransform, 6f, (ModeBarHeight - 16f) * 0.5f,
                        Mathf.Max(40f, pWidth - SortChipWidth - 16f), 16f);
                ResizeStoneButton(_sort_chip, Mathf.Max(4f, pWidth - SortChipWidth - 4f),
                    (ModeBarHeight - SortChipHeight) * 0.5f, SortChipWidth, SortChipHeight);
            }

            float top = ListTop();
            float footerBand = FooterBand();
            float listH = Mathf.Max(60f, areaH - top - footerBand);

            if (_scroll != null)
            {
                RectTransform host = _scroll.transform as RectTransform;
                if (host != null) UiKit.TopLeft(host, 0f, top, pWidth, listH);
                _scroll.SetSource(_window_viewport, _content_top + top + footerBand);
            }

            if (_footer != null)
            {
                float footerY = top + listH + FooterTopGap;
                UiKit.TopLeft(_footer, 0f, footerY, pWidth, FooterHeight);
                float btnW = Mathf.Max(56f, (pWidth - 6f) * 0.5f);
                ResizeStoneButton(_wide_btn, 0f, 0f, btnW, FooterHeight);
                ResizeStoneButton(_timeline_btn, btnW + 6f, 0f, btnW, FooterHeight);
            }
        }

        private static float ListTop()
        {
            return HeaderTopGap + _header_height + HeaderBottomGap + ModeBarHeight + ModeBarBottomGap;
        }

        private static float FooterBand()
        {
            return FooterTopGap + FooterHeight + FooterBottomGap;
        }

        private static float ResolveWidth(RectTransform pViewport)
        {
            if (pViewport != null && pViewport.rect.width >= 120f) return pViewport.rect.width;
            if (_content != null)
            {
                RectTransform rect = _content.transform as RectTransform;
                if (rect != null && rect.rect.width >= 120f) return rect.rect.width;
            }
            return 340f;
        }

        // ------------------------------------------------------------ 紧凑表行

        private static void AddColumnHeader(float pWidth)
        {
            RectTransform row = NewRow(pWidth, RowHeaderHeight, UiPalette.SlabDeep, null);
            UiKit.Hairline(row, 0f, RowHeaderHeight - 1f, pWidth, UiPalette.BronzeDim);

            float textX = LeftPad + BannerBoxSize + 6f;
            float endX = pWidth - RightPad - EndColWidth;
            float ageX = endX - ColGap - AgeColWidth;
            float nameW = Mathf.Max(40f, ageX - ColGap - textX);

            Text hName = UiKit.TextAt(row, L("cn_country_index_col_head", "国号 / 末君"),
                UiPalette.DetailSize, TextAnchor.MiddleLeft, UiPalette.SlabGold, textX, 1f, nameW, 16f);
            hName.supportRichText = false;
            hName.raycastTarget = false;

            Text hAge = UiKit.TextAt(row, L("cn_country_index_col_age", "国祚"),
                UiPalette.DetailSize, TextAnchor.MiddleRight, UiPalette.SlabInkMuted, ageX, 1f, AgeColWidth, 16f);
            hAge.supportRichText = false;
            hAge.raycastTarget = false;

            Text hEnd = UiKit.TextAt(row, L("cn_country_index_col_end", "终局"),
                UiPalette.DetailSize, TextAnchor.MiddleRight, UiPalette.SlabInkMuted, endX, 1f, EndColWidth, 16f);
            hEnd.supportRichText = false;
            hEnd.raycastTarget = false;
        }

        private static void AddRow(float pWidth, CountryIndexData.Row pRow, bool pEven)
        {
            PolityView polity = pRow == null ? null : pRow.polity;
            if (polity == null) return;

            long id = polity.kingdomId;
            int index = polity.index;
            Color band = pEven ? UiPalette.SlabRowOdd : UiPalette.SlabRowEven;
            RectTransform row = NewRow(pWidth, RowHeight, band, delegate
            {
                Transform anchor = Anchor();
                if (anchor != null) CountryHistoryWindow.Open(id, index, anchor);
            });
            UiKit.Hairline(row, 0f, RowHeight - 1f, pWidth, UiPalette.EdgeDark);

            // L-2 深凹盾徽槽
            GameObject boxGo = new GameObject("cn_country_tab_banner_box", typeof(RectTransform), typeof(Image));
            boxGo.transform.SetParent(row, false);
            RectTransform boxRect = boxGo.transform as RectTransform;
            UiKit.TopLeft(boxRect, LeftPad, (RowHeight - BannerBoxSize) * 0.5f, BannerBoxSize, BannerBoxSize);
            Image boxImg = boxGo.GetComponent<Image>();
            boxImg.sprite = UiChrome.RecessWell(true);
            boxImg.type = Image.Type.Sliced;
            boxImg.color = Color.white;
            boxImg.raycastTarget = false;

            Kingdom dead = CountryIndexData.DeadKingdom(id);
            CountryIndexData.AddBanner(boxRect, dead, 1f, 1f, BannerBoxSize - 2f);

            float textX = LeftPad + BannerBoxSize + 6f;
            float endX = pWidth - RightPad - EndColWidth;
            float ageX = endX - ColGap - AgeColWidth;
            float nameW = Mathf.Max(40f, ageX - ColGap - textX);

            string countryName = CountryIndexData.Name(polity);
            string king = CountryIndexData.LastKing(polity);
            string shortSpan = CountryIndexData.Span(pRow, true);
            string longSpan = CountryIndexData.Span(pRow, false);
            string age = CountryIndexData.Age(polity);
            string endKind = CountryIndexData.EndKind(polity);

            Text nameText = UiKit.TextAt(row,
                UiTextFit.Fit(countryName, string.Empty, nameW, UiPalette.BodySize),
                UiPalette.BodySize, TextAnchor.MiddleLeft,
                polity.endedKnown ? UiPalette.SlabInk : UiPalette.SlabGold,
                textX, 3f, nameW, 16f, UiFontRole.Title);
            nameText.supportRichText = false;
            nameText.raycastTarget = false;

            string sub = L("cn_country_index_col_king", "末君") + "：" + king + " · " + shortSpan;
            Text subText = UiKit.TextAt(row,
                UiTextFit.Fit(sub, string.Empty, nameW, UiPalette.NoteSize),
                UiPalette.NoteSize, TextAnchor.MiddleLeft, UiPalette.SlabInkFaint,
                textX, 20f, nameW, 14f, UiFontRole.Body);
            subText.supportRichText = false;
            subText.raycastTarget = false;

            Text ageText = UiKit.TextAt(row,
                UiTextFit.Fit(age, string.Empty, AgeColWidth, UiPalette.DetailSize),
                UiPalette.DetailSize, TextAnchor.MiddleRight, UiPalette.SlabInkMuted,
                ageX, (RowHeight - 16f) * 0.5f, AgeColWidth, 16f);
            ageText.supportRichText = false;
            ageText.raycastTarget = false;

            Text endText = UiKit.TextAt(row,
                UiTextFit.Fit(endKind, string.Empty, EndColWidth, UiPalette.DetailSize),
                UiPalette.DetailSize, TextAnchor.MiddleRight, EndColor(polity),
                endX, (RowHeight - 16f) * 0.5f, EndColWidth, 16f);
            endText.supportRichText = false;
            endText.raycastTarget = false;

            string tip = CountryIndexData.Status(polity)
                + "\n" + L("cn_country_index_col_age", "国祚") + "：" + age
                + " · " + L("cn_country_index_col_end", "终局") + "：" + endKind
                + "\n" + L("cn_country_index_col_king", "末君") + "：" + king
                + "\n" + L("cn_country_index_col_span", "起讫") + "：" + longSpan
                + "\n" + L("cn_country_index_row_tip", "点击查看该国国史");
            UiRowTip.Attach(row.gameObject, countryName, tip);
        }

        private static void AddEmptyCard(float pWidth)
        {
            RectTransform card = NewRow(pWidth, EmptyCardHeight, UiPalette.SlabDeep, null);
            Image bg = card.GetComponent<Image>();
            if (bg != null)
            {
                bg.sprite = UiChrome.RecessWell(true);
                bg.type = Image.Type.Sliced;
                bg.color = Color.white;
            }

            float innerW = Mathf.Max(40f, pWidth - 16f);
            Text title = UiKit.TextAt(card, L("cn_country_index_empty", "尚无国家档案"),
                UiPalette.BodySize, TextAnchor.MiddleCenter, UiPalette.SlabInkMuted,
                8f, 6f, innerW, 16f, UiFontRole.Title);
            title.supportRichText = false;
            title.raycastTarget = false;

            Text body = UiKit.TextAt(card, L("cn_country_index_empty_body", "往昔之国会在账本留下记录后列于此处。"),
                UiPalette.NoteSize, TextAnchor.MiddleCenter, UiPalette.SlabInkFaint,
                8f, 24f, innerW, 16f, UiFontRole.Body);
            body.supportRichText = false;
            body.raycastTarget = false;
        }

        private static RectTransform NewRow(float pWidth, float pHeight, Color pColor, UnityAction pOnClick)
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
                UiHover.Attach(background, pColor, UiPalette.SlabRowHover);
            }

            return rect;
        }

        // ------------------------------------------------------------ 交互与辅助

        private static void CycleSort()
        {
            int next = ((int)_sort + 1) % 3;
            _sort = (CountryIndexData.CountryIndexSort)next;
            Refresh();
        }

        private static string SortText(CountryIndexData.CountryIndexSort pSort)
        {
            switch (pSort)
            {
                case CountryIndexData.CountryIndexSort.LongestSpan:
                    return L("cn_country_index_sort_longest", "国祚最久");
                case CountryIndexData.CountryIndexSort.LargestPeak:
                    return L("cn_index_sort_peak", "峰值最大");
                default:
                    return L("cn_index_sort_recent_end", "最近灭亡");
            }
        }

        private static Color EndColor(PolityView pPolity)
        {
            if (pPolity == null || !pPolity.endedKnown) return UiPalette.SlabInkFaint;
            if (pPolity.endKind == CountryEndKind.Removed) return UiPalette.MartialInk;
            if (pPolity.endKind == CountryEndKind.DynastyFall) return UiPalette.BronzeHi;
            if (pPolity.endKind == CountryEndKind.Usurped) return UiPalette.SealInk;
            return UiPalette.SlabInkMuted;
        }

        private static void OpenWide()
        {
            Transform anchor = Anchor();
            if (anchor != null) CountryIndexWindow.Open(anchor);
        }

        private static void OpenTimeline()
        {
            Transform anchor = Anchor();
            if (anchor != null) WorldTimelineWindow.Open(anchor);
        }

        private static Transform Anchor()
        {
            if (_window != null) return _window.transform;
            return _content == null ? null : _content.transform;
        }

        private static string L(string pKey, string pFallback)
        {
            return UiKit.Localize(pKey, pFallback);
        }
    }
}
