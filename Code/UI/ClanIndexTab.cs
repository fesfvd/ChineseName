using System;
using System.Collections;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 「往昔氏族」目录页（D151 期一）。
    ///
    /// 挂在原版氏族列表窗（<c>list_clans</c>）左侧未启用的槽位上，与「往昔之国」同一套做法：
    /// 窗口壳、页签、滚动与 tooltip 生命周期仍归原版，目录事实只读账本。
    /// 一列到底：已亡在前（终年由近及远），存续按峰值人数排；点条目打开独立阅读窗
    /// （ClanArchiveWindow，D153），窗里才排族史与关系边（通婚 / 分家），不做网络图。
    /// </summary>
    internal static class ClanIndexTab
    {
        private const string TabName = "cn_clan_index_tab";
        private const string ContentName = "cn_clan_index_content";
        private const string HeaderCountName = "cn_native_header_count";

        private const float HeaderTopGap = 4f;
        private const float HeaderBottomGap = 4f;
        private const float RowHeight = 44f;
        private const float LineHeight = 18f;
        private const float LeftPad = 6f;
        private const float RightPad = 8f;
        // 读不到原版标题栏时让出的插图带比例（视口高的 18%，夹在 24–120 px）。
        private const float FallbackTopRatio = 0.18f;

        private static WindowMetaTab _tab;
        private static WindowMetaTabButtonsContainer _container;
        private static ScrollWindow _window;
        private static GameObject _content;
        private static ClanScrollList _scroll;
        private static Transform _column;
        private static RectTransform _header;
        private static Text _header_count;
        private static float _header_height = 22f;

        // 原版窗口在页签内容上方还有公共插图与分类图标栏（窗口壳）。内容根必须整体下移这么多，
        // 否则自绘页会直接盖住插图，看上去整页「高了一截」（与「往昔之国」同一取舍）。
        private static float _content_top;

        private static bool _logged_no_tab;

        /// <summary>从别处回到目录：开原版氏族窗并切到本页签（窗口过渡动画期间 showWindow 会被拒）。</summary>
        internal static void Open()
        {
            if (ModClass.Instance == null)
            {
                OpenNow();
                return;
            }
            ModClass.Instance.StartCoroutine(OpenWhenReady());
        }

        private static IEnumerator OpenWhenReady()
        {
            for (int i = 0; i < 30 && ScrollWindow.isAnimationActive(); i++) yield return null;
            OpenNow();
            yield return null;
            if (_tab != null && _container != null && _container.getActiveTab() == _tab) Refresh();
        }

        private static void OpenNow()
        {
            try
            {
                ScrollWindow.showWindow("list_clans");
                ScrollWindow window = ScrollWindow.get("list_clans");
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
                Debug.LogWarning("[CN_Lineage] 打开往昔氏族失败：" + e);
            }
        }

        internal static void Ensure(ScrollWindow pWindow)
        {
            if (pWindow == null) return;

            WindowMetaTabButtonsContainer container = pWindow.tabs;
            if (container == null) return;

            _window = pWindow;

            WindowMetaTab existing = LineageTabKit.FindTab(container, TabName);
            if (existing != null)
            {
                Bind(existing, pWindow, container);
                if (_content == null)
                {
                    Configure(existing, container);
                    Build(pWindow);
                }
                return;
            }

            WindowMetaTab tab = LineageTabKit.TryUseHiddenTab(container, TabName, false);
            if (tab == null)
            {
                if (!_logged_no_tab)
                {
                    _logged_no_tab = true;
                    Debug.LogWarning("[CN_Lineage] list_clans 没有可复用的未启用页签槽位，往昔氏族页签暂不可用");
                }
                return;
            }

            Configure(tab, container);
            Build(pWindow);
        }

        private static void Configure(WindowMetaTab pTab, WindowMetaTabButtonsContainer pContainer)
        {
            // 复用的原版页签带 DragOrderElement / LocalizedText，直接激活会以空 key 取文本。
            LineageTabKit.SanitizeTabObject(pTab.gameObject);
            pTab.name = TabName;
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
            LineageTabKit.ConfigureTooltip(pTab, "cn_clan_index_tab", "cn_clan_index_tab_desc");

            _tab = pTab;
            _container = pContainer;
        }

        private static void Bind(WindowMetaTab pTab, ScrollWindow pWindow,
                                 WindowMetaTabButtonsContainer pContainer)
        {
            _tab = pTab;
            _container = pContainer;
            _window = pWindow;
            _content = pTab.tab_elements != null && pTab.tab_elements.Count > 0
                ? pTab.tab_elements[0].gameObject
                : null;
            if (_content == null) return;

            _scroll = _content.GetComponentInChildren<ClanScrollList>(true);
            if (_scroll != null) _column = _scroll.content;

            Transform header = _content.transform.Find("cn_native_header");
            _header = header as RectTransform;
            if (_header != null && _header.rect.height >= 14f) _header_height = _header.rect.height;
            Transform count = header == null ? null : header.Find(HeaderCountName);
            _header_count = count == null ? null : count.GetComponent<Text>();
        }

        private static void Build(ScrollWindow pWindow)
        {
            RectTransform viewport = pWindow.transform_viewport;
            if (viewport == null || _tab == null) return;

            float width = ResolveWidth(viewport);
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
                "cn_clan_index_title", L("cn_clan_index_title", "往昔氏族"),
                "ui/Icons/iconClanList", UiPalette.DetailSize,
                out _header_count, out _header_height);
            if (_header == null) BuildFallbackHeader(root.transform, width);

            float top = HeaderTopGap + _header_height + HeaderBottomGap;
            _scroll = ClanScrollList.Create(root.transform, viewport, width, top, 0f,
                "cn_clan_index_scroll");
            _column = _scroll.content;
            _column.name = "cn_clan_index_column";

            _tab.tab_elements.Add(root.transform);
            root.SetActive(false);
            ApplyTop(width);
            Debug.Log("[CN_Lineage] 往昔氏族页签已注入 list_clans（顶部留白 " +
                      _content_top.ToString("0") + "，标题栏高 " + _header_height.ToString("0") + "）");
        }

        private static void BuildFallbackHeader(Transform pParent, float pWidth)
        {
            GameObject band = new GameObject("cn_native_header", typeof(RectTransform), typeof(Image));
            band.transform.SetParent(pParent, false);

            RectTransform rect = band.transform as RectTransform;
            UiKit.TopLeft(rect, 0f, HeaderTopGap, pWidth, 22f);

            Image background = band.GetComponent<Image>();
            background.color = UiPalette.Lacquer;
            background.raycastTarget = false;
            UiKit.Hairline(band.transform, 0f, 21f, pWidth, UiPalette.Rule);

            UiKit.AnchoredText(band.transform, L("cn_clan_index_title", "往昔氏族"),
                UiPalette.DetailSize, TextAnchor.MiddleCenter, UiPalette.Gold, 0f, 0f, pWidth, 22f);
            _header_count = UiKit.AnchoredText(band.transform, string.Empty,
                UiPalette.DetailSize, TextAnchor.MiddleRight, UiPalette.Muted,
                Mathf.Max(0f, pWidth - 70f), 0f, 60f, 22f);
            _header_count.name = HeaderCountName;

            _header = rect;
            _header_height = 22f;
        }

        internal static void Refresh()
        {
            if (_column == null || _content == null) return;

            UiKit.ApplyFont(_content.transform);

            float width = ResolveWidth(_window == null ? null : _window.transform_viewport);
            if (_scroll != null) _scroll.SetWidth(width);
            ApplyTop(width);

            float list_width = _scroll != null ? _scroll.ListWidth : Mathf.Max(120f, width - 8f);

            List<ClanIndexData.Row> rows = ClanIndexData.Gather();
            if (_header_count != null) _header_count.text = rows.Count.ToString();

            UiKit.Clear(_column);
            if (rows.Count == 0)
            {
                // 只读账本不是「没有档案」：文件还在，只是这一版模组读不了（版本更高或装载失败）。
                // 两者用不同文案，免得玩家以为存档里的族史被清空了。
                AddLine(list_width, LineageLedger.ReadOnly
                    ? L("cn_clan_index_readonly", "账本只读：本档的氏族档案未能载入，档案文件仍完整")
                    : L("cn_clan_index_empty", "尚无氏族档案"));
            }
            else
            {
                for (int i = 0; i < rows.Count; i++)
                    AddRow(list_width, rows[i], i % 2 == 0);
            }

            UiKit.ApplyFont(_column);
            RectTransform column_rect = _column as RectTransform;
            if (column_rect != null) LayoutRebuilder.ForceRebuildLayoutImmediate(column_rect);
            Canvas.ForceUpdateCanvases();
            if (_scroll != null) _scroll.ResetToTop();
        }

        /// <summary>
        /// 把页签内容整体下移到原版标题栏的位置（窗口公共插图 + 分类图标栏之下）。
        /// 每次 Refresh 都重算：换窗口尺寸、换分辨率后不会退回 viewport 顶端。
        /// 读不到原版标题栏时按视口比例让出插图带：退 0 会让内容重新盖住公共插图
        /// （T-013 的修正就白做了），插图带只与窗口宽高成比例，比例兜底比硬编码高度稳。
        /// </summary>
        private static void ApplyTop(float pWidth)
        {
            if (_content == null || _window == null) return;
            RectTransform viewport = _window.transform_viewport;
            if (viewport == null) return;

            float native = UiNativeListHeader.NativeTopOffset(viewport);
            float fallback = Mathf.Clamp(viewport.rect.height * FallbackTopRatio, 24f, 120f);
            _content_top = native >= 0f
                ? Mathf.Clamp(native - HeaderTopGap, 0f, viewport.rect.height * 0.6f)
                : fallback;

            RectTransform root_rect = _content.transform as RectTransform;
            if (root_rect != null)
            {
                root_rect.anchoredPosition = new Vector2(0f, -_content_top);
                root_rect.sizeDelta = new Vector2(pWidth,
                    Mathf.Max(80f, viewport.rect.height - _content_top));
            }

            if (_header != null)
                _header.sizeDelta = new Vector2(Mathf.Max(80f, pWidth), _header_height);

            if (_scroll == null) return;
            float top = HeaderTopGap + _header_height + HeaderBottomGap;
            RectTransform host = _scroll.transform as RectTransform;
            if (host != null)
                UiKit.TopLeft(host, 0f, top, pWidth,
                    Mathf.Max(80f, viewport.rect.height - _content_top - top));

            // 滚动列表自身按「来源高度 - 预留」算高；把下移量也算进预留，
            // 否则 LateUpdate 会把它重新拉回整窗高、末行沉到窗口外。
            _scroll.SetSource(viewport, top + _content_top);
        }

        private static float ResolveWidth(RectTransform pViewport)
        {
            if (pViewport != null && pViewport.rect.width >= 120f) return pViewport.rect.width;
            if (_content != null)
            {
                RectTransform rect = _content.transform as RectTransform;
                if (rect != null && rect.rect.width >= 120f) return rect.rect.width;
            }
            return 360f;
        }

        // ------------------------------------------------------------ 目录行

        private static void AddRow(float pWidth, ClanIndexData.Row pRow, bool pEven)
        {
            long id = pRow.id;
            // 行点击打开独立阅读窗：本页只留目录，族史与关系在宽窗里排（D153）。
            RectTransform row = NewRow(pWidth, RowHeight,
                pEven ? UiPalette.TableRow : UiPalette.TableRowAlt,
                delegate { ClanArchiveWindow.Open(id, _content.transform); });

            float right = pWidth - RightPad;
            string status = pRow.status;
            float status_width = Mathf.Clamp(UiTextFit.Estimate(status, UiPalette.NoteSize) + 4f,
                40f, Mathf.Max(40f, pWidth * 0.34f));
            float status_x = Mathf.Max(LeftPad + 40f, right - status_width);
            float name_width = Mathf.Max(40f, status_x - LeftPad - 6f);

            Text name = UiKit.TextAt(row,
                UiTextFit.Fit(pRow.name, string.Empty, name_width, UiPalette.BodySize),
                UiPalette.BodySize, TextAnchor.MiddleLeft,
                pRow.ended ? UiPalette.ReaderMuted : UiPalette.Gold,
                LeftPad, 2f, name_width, 18f, UiFontRole.Title);
            FitText(name);

            Text tag = UiKit.TextAt(row,
                UiTextFit.Fit(status, string.Empty, status_width, UiPalette.NoteSize),
                UiPalette.NoteSize, TextAnchor.MiddleRight,
                pRow.ended ? UiPalette.ReaderMuted : UiPalette.ReaderGold,
                status_x, 2f, status_width, 18f);
            FitText(tag);

            string detail = pRow.span
                            + (string.IsNullOrEmpty(pRow.founder)
                                ? string.Empty
                                : " · " + string.Format(L("cn_clan_index_row_founder", "始祖 {0}"), pRow.founder))
                            + " · " + ClanIndexData.PeakText(pRow.peakSize);
            Text line = UiKit.TextAt(row,
                UiTextFit.Fit(detail, string.Empty, pWidth - LeftPad - RightPad, UiPalette.NoteSize),
                UiPalette.NoteSize, TextAnchor.MiddleLeft, UiPalette.ReaderMuted,
                LeftPad, 22f, Mathf.Max(40f, pWidth - LeftPad - RightPad), 16f);
            FitText(line);
        }

        private static void AddLine(float pWidth, string pText)
        {
            RectTransform row = NewRow(pWidth, LineHeight, UiPalette.Transparent, null);
            Text line = UiKit.TextAt(row, pText, UiPalette.NoteSize, TextAnchor.MiddleLeft,
                UiPalette.ReaderMuted, LeftPad, 0f, Mathf.Max(40f, pWidth - LeftPad - RightPad), LineHeight);
            FitText(line);
        }

        private static RectTransform NewRow(float pWidth, float pHeight, Color pColor,
                                            UnityAction pOnClick)
        {
            GameObject go = new GameObject("cn_clan_index_row", typeof(RectTransform),
                typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(_column, false);

            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, 0f, 0f, pWidth, pHeight);

            Image background = go.GetComponent<Image>();
            background.color = pColor;
            background.raycastTarget = pOnClick != null;

            LayoutElement layout = go.GetComponent<LayoutElement>();
            layout.preferredHeight = pHeight;
            layout.minHeight = pHeight;
            layout.preferredWidth = pWidth;

            if (pOnClick != null)
            {
                Button button = go.AddComponent<Button>();
                button.targetGraphic = background;
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(pOnClick);
            }

            return rect;
        }

        private static void FitText(Text pText)
        {
            if (pText == null) return;
            pText.horizontalOverflow = HorizontalWrapMode.Wrap;
            pText.verticalOverflow = VerticalWrapMode.Truncate;
            pText.raycastTarget = false;
        }

        private static string L(string pKey, string pFallback)
        {
            return ClanLineageCanvas.L(pKey, pFallback);
        }
    }
}
