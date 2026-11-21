using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 「往昔之国」的独立宽窗（形态 B，与国史、本纪同一条做法）。
    ///
    /// 原版 <c>list_kingdoms</c> 里的页签不删、骨架不动，只在页脚给一个入口；
    /// 本窗与页签共用 <see cref="CountryIndexData"/> 的同一份目录与文本口径，
    /// 不另建数据源、不另算一套排序。
    ///
    /// 排版走阅读档：windowBig 原版窗框 + Reader* 暖色令牌 + 显式 Title/Body 字体角色。
    /// 行比页签多一列「起讫」：窄页签放不下起终年份，宽窗里补上，免得点进国史才知道。
    ///
    /// 定位一律走 <see cref="Place"/>（左上角、y 向下为正）。不要直接调 UiKit.TextAt：
    /// 它的 pY 是「向上为正」，与 TopLeft 相反，混用会把整行文本推到上一行去。
    /// </summary>
    internal sealed class CountryIndexWindow : MonoBehaviour
    {
        private const float DesignWidth = UiWindow.ReaderDesignWidth;
        private const float DesignHeight = UiWindow.ReaderDesignHeight;
        private const float PageInset = UiWindow.ReaderInset;
        private const float Gap = 8f;
        private const float HeadHeight = 40f;
        private const float SubHeight = 22f;
        private const float NoteHeight = 22f;
        private const float FooterHeight = 32f;
        private const float HeaderHeight = 32f;

        // 行：盾徽 44 居中，上排国号 + 状态，下排三列（标签 + 值），右端起讫。
        //
        // 高度不是审美参数，是硬约束：UiKit.Label 用 verticalOverflow=Truncate，
        // UGUI 的 TextGenerator 在 Truncate 下「连一行都放不下」时直接吐 0 行——
        // 文本框在、bounds 在、alpha=1，却一个顶点都不生成，看上去就是整列空白。
        // 所以每一格的矩形高都按 LineHeight(字号) 取，谁也别手写一个比行高更小的数。
        private const float RowHeight = 80f;
        private const float BannerSize = 44f;
        private const float BannerX = 0f;
        private const float NameX = 60f;
        private const float NameY = 3f;
        private const float NameHeight = 29f;
        private const float LabelY = NameY + NameHeight - 1f;
        private const float LabelHeight = 21f;
        private const float ValueY = LabelY + LabelHeight - 1f;
        private const float ValueHeight = 24f;
        /// <summary>「标签 + 值」两条行合起来的那条带，右端起讫与它同高。</summary>
        private const float MetricBand = RowHeight - LabelY - 4f;
        private const float ColumnGap = 8f;
        private const float KingShare = 1.7f;
        private const float RightPad = 14f;
        private const float StatusMaxShare = 0.32f;

        private static CountryIndexWindow _instance;

        // 筛选排序是会话级选择：窗口关了再开保持上次的选择（静态字段，与 UiTabs 约定一致）。
        private static CountryIndexData.CountryIndexSort _sort = CountryIndexData.CountryIndexSort.RecentEnd;
        private static CountryIndexData.CountryIndexFilter _filter = CountryIndexData.CountryIndexFilter.All;

        private UiWindow _window;
        private ClanScrollList _scroll;
        private Transform _column;
        private Text _head;
        private Text _sub;
        private Text _note;
        private RectTransform _sort_row;
        private RectTransform _filter_row;
        private readonly Button[] _sort_buttons = new Button[3];
        private readonly Button[] _filter_buttons = new Button[4];

        internal static void Open(Transform pAnchor)
        {
            if (pAnchor == null) return;
            if (_instance != null) Close();

            UiWindow window = UiWindow.OpenCardDesign(pAnchor,
                L("cn_country_index_title", "往昔之国"),
                UiWindow.ReaderWidth(pAnchor, DesignWidth), DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            CountryIndexWindow shell = window.gameObject.AddComponent<CountryIndexWindow>();
            shell._window = window;
            _instance = shell;

            CountryIndexData.CacheBanner(window.Content);
            UiNativeReader.Apply(window);
            shell.Build();
            shell.Render();
        }

        internal static void Close()
        {
            CountryIndexWindow shell = _instance;
            _instance = null;
            if (shell != null && shell._window != null) shell._window.Close();
        }

        private void Build()
        {
            float width = _window.ContentWidth - PageInset * 2f;

            _head = Place(_window.Content, string.Empty, UiPalette.ReaderTitleSize,
                TextAnchor.UpperLeft, UiPalette.ReaderGold, PageInset, 0f, width, HeadHeight,
                UiFontRole.Title);
            _head.name = "cn_country_index_head";

            _sub = Place(_window.Content, string.Empty, UiPalette.ReaderDetailSize,
                TextAnchor.UpperLeft, UiPalette.ReaderMuted, PageInset, 0f, width, SubHeight);
            _sub.name = "cn_country_index_sub";

            _note = Place(_window.Content,
                L("cn_country_index_note_sort",
                    "依所选排序排列；点击条目查看该国国史。"),
                UiPalette.ReaderNoteSize, TextAnchor.UpperLeft, UiPalette.ReaderMuted,
                PageInset, 0f, width, NoteHeight);
            _note.name = "cn_country_index_note";

            BuildSortRows(_window.Content, width);

            UiKit.Hairline(_window.Content, PageInset, 0f, width, UiPalette.Rule)
                .name = "cn_country_index_rule";

            _scroll = ClanScrollList.Create(_window.Content, _window.Content, width, 0f, 0f,
                "cn_country_index_window_scroll", 20f);
            _column = _scroll.content;
            _column.name = "cn_country_index_column";
            Image sheet = _scroll.scroll.viewport.GetComponent<Image>();
            sheet.color = UiPalette.ReaderSheet;
        }

        private void Render()
        {
            if (_window == null || _column == null) return;

            List<CountryIndexData.Row> rows = CountryIndexData.Gather(_sort, _filter);
            SyncTabLooks();

            _window.SetTitle(L("cn_country_index_title", "往昔之国"));
            _head.text = L("cn_country_index_title", "往昔之国");
            _sub.text = L("cn_country_index_sub", "国可亡，事可考") + "  ·  "
                + string.Format(L("cn_country_index_count", "{0} 个档案"), rows.Count);

            Layout();

            UiKit.Clear(_column);
            float width = _scroll.ListWidth;
            if (rows.Count == 0)
            {
                AddEmpty(width);
            }
            else
            {
                // 表头与数据行同宽同列，列标签必须落在自己那一列上，不能进竖排布局组。
                AddHeader(width);
                for (int i = 0; i < rows.Count; i++)
                    AddRow(width, rows[i], i % 2 == 0);
            }

            AddFooter(width);

            UiKit.ApplyFont(_window.Content);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            _scroll.ResetToTop();
        }

        private void Layout()
        {
            float width = _window.ContentWidth - PageInset * 2f;
            float y = 6f;

            UiKit.TopLeft(_head.rectTransform, PageInset, y, width, HeadHeight);
            y += HeadHeight;

            UiKit.TopLeft(_sub.rectTransform, PageInset, y, width, SubHeight);
            y += SubHeight;

            UiKit.TopLeft(_note.rectTransform, PageInset, y, width, NoteHeight);
            y += NoteHeight;

            UiKit.TopLeft(_sort_row, PageInset, y, width, UiPalette.TabRowHeight);
            y += UiPalette.TabRowHeight;

            UiKit.TopLeft(_filter_row, PageInset, y, width, UiPalette.TabRowHeight);
            y += UiPalette.TabRowHeight + Gap;

            UiKit.TopLeft(_window.Content.Find("cn_country_index_rule") as RectTransform,
                PageInset, y, width, UiPalette.LineHeight);
            y += Gap;

            UiKit.TopLeft(_scroll.transform as RectTransform, PageInset, y, width,
                _window.ContentHeight - y - 12f);
            _scroll.SetSource(_window.Content, y + 12f);
        }

        // ------------------------------------------------------------ 筛选排序行

        /// <summary>
        /// 排序与亡因两行单选页签（UiTabs 样板，不进布局组，手动摆位）。
        /// 行首一格是小标签，页签从第 2 格起；切换后只重跑 Render，不重建窗壳。
        /// </summary>
        private void BuildSortRows(Transform pParent, float pWidth)
        {
            _sort_row = UiTabs.CreateRow(pParent, "cn_country_index_sort_row", pWidth);
            RowLabel(_sort_row, L("cn_index_sort_label", "排序"));
            _sort_buttons[0] = UiTabs.Add(_sort_row, "cn_sort_recent_end",
                L("cn_index_sort_recent_end", "最近灭亡"), 1,
                delegate { SwitchSort(CountryIndexData.CountryIndexSort.RecentEnd); });
            _sort_buttons[1] = UiTabs.Add(_sort_row, "cn_sort_longest",
                L("cn_country_index_sort_longest", "国祚最久"), 2,
                delegate { SwitchSort(CountryIndexData.CountryIndexSort.LongestSpan); });
            _sort_buttons[2] = UiTabs.Add(_sort_row, "cn_sort_peak",
                L("cn_index_sort_peak", "峰值最大"), 3,
                delegate { SwitchSort(CountryIndexData.CountryIndexSort.LargestPeak); });

            _filter_row = UiTabs.CreateRow(pParent, "cn_country_index_filter_row", pWidth);
            RowLabel(_filter_row, L("cn_country_index_filter_label", "亡因"));
            _filter_buttons[0] = UiTabs.Add(_filter_row, "cn_filter_all",
                L("cn_index_filter_all", "全部"), 1,
                delegate { SwitchFilter(CountryIndexData.CountryIndexFilter.All); });
            _filter_buttons[1] = UiTabs.Add(_filter_row, "cn_filter_removed",
                L("cn_country_index_filter_removed", "国除"), 2,
                delegate { SwitchFilter(CountryIndexData.CountryIndexFilter.RemovedOnly); });
            _filter_buttons[2] = UiTabs.Add(_filter_row, "cn_filter_dynastyfall",
                L("cn_country_index_filter_dynastyfall", "改朝"), 3,
                delegate { SwitchFilter(CountryIndexData.CountryIndexFilter.DynastyFallOnly); });
            _filter_buttons[3] = UiTabs.Add(_filter_row, "cn_filter_usurped",
                L("cn_country_index_filter_usurped", "篡位"), 4,
                delegate { SwitchFilter(CountryIndexData.CountryIndexFilter.UsurpedOnly); });
        }

        /// <summary>行首小标签：与页签同基线，灰字，不吃点击。</summary>
        private static void RowLabel(RectTransform pRow, string pText)
        {
            GameObject go = new GameObject("cn_index_row_label", typeof(RectTransform));
            go.transform.SetParent(pRow, false);

            RectTransform rect = go.GetComponent<RectTransform>();
            UiKit.AnchorTopLeft(rect);
            rect.sizeDelta = new Vector2(48f, UiPalette.TabHeight);
            rect.anchoredPosition = new Vector2(0f, (UiPalette.TabRowHeight - UiPalette.TabHeight) * 0.5f);

            Text label = UiKit.AnchoredText(go.transform, pText, UiPalette.NoteSize,
                TextAnchor.MiddleLeft, UiPalette.ReaderMuted, 0f, 0f, 48f, UiPalette.TabHeight);
            label.raycastTarget = false;
        }

        private void SwitchSort(CountryIndexData.CountryIndexSort pSort)
        {
            _sort = pSort;
            SyncTabLooks();
            Render();
        }

        private void SwitchFilter(CountryIndexData.CountryIndexFilter pFilter)
        {
            _filter = pFilter;
            SyncTabLooks();
            Render();
        }

        private void SyncTabLooks()
        {
            for (int i = 0; i < _sort_buttons.Length; i++)
                UiTabs.ApplyLook(_sort_buttons[i], (int)_sort == i);
            for (int i = 0; i < _filter_buttons.Length; i++)
                UiTabs.ApplyLook(_filter_buttons[i], (int)_filter == i);
        }

        // ------------------------------------------------------------ 行

        /// <summary>列宽的唯一来源：表头、数据行、页脚都从这里取，不会各算一套。</summary>
        private struct Columns
        {
            internal float MetricsRight;
            internal float AgeX;
            internal float AgeWidth;
            internal float KingX;
            internal float KingWidth;
            internal float EndX;
            internal float EndWidth;
            internal float SpanX;
            internal float SpanWidth;
        }

        private static Columns Metrics(float pWidth)
        {
            Columns columns = new Columns();
            // 起讫按比例分，但留一个下限：竖屏（逻辑宽 400 上下）按 19% 只够 77 像素，
            // 连「1220—1280」都放不下，降级成「1220—1…」等于没写。宁可让末君让位。
            columns.SpanWidth = Mathf.Min(170f, Mathf.Max(96f, pWidth * 0.19f));
            columns.SpanX = pWidth - RightPad - columns.SpanWidth;
            columns.MetricsRight = columns.SpanX - ColumnGap * 2f;

            float available = Mathf.Max(60f, columns.MetricsRight - NameX - ColumnGap * 2f);
            float unit = available / (2f + KingShare);
            columns.AgeX = NameX;
            columns.AgeWidth = unit;
            columns.KingX = NameX + unit + ColumnGap;
            columns.KingWidth = unit * KingShare;
            columns.EndX = columns.KingX + columns.KingWidth + ColumnGap;
            columns.EndWidth = unit;
            return columns;
        }

        private void AddHeader(float pWidth)
        {
            RectTransform row = NewRow(pWidth, HeaderHeight, new Color(0f, 0f, 0f, 0.42f), null);
            Columns columns = Metrics(pWidth);

            Header(row, columns.AgeX, columns.AgeWidth, L("cn_country_index_col_age", "国祚"),
                TextAnchor.MiddleLeft);
            Header(row, columns.KingX, columns.KingWidth, L("cn_country_index_col_king", "末君"),
                TextAnchor.MiddleLeft);
            Header(row, columns.EndX, columns.EndWidth, L("cn_country_index_col_end", "终局"),
                TextAnchor.MiddleLeft);
            Header(row, columns.SpanX, columns.SpanWidth, L("cn_country_index_col_span", "起讫"),
                TextAnchor.MiddleRight);

            UiKit.Hairline(row, 0f, HeaderHeight - 1f, Mathf.Max(8f, pWidth - RightPad),
                new Color(1f, 0.84f, 0.42f, 0.45f));
        }

        private static void Header(RectTransform pRow, float pX, float pWidth, string pLabel,
                                   TextAnchor pAnchor)
        {
            Text text = Place(pRow, pLabel, UiPalette.ReaderNoteSize, pAnchor,
                UiPalette.ReaderMuted, pX, 0f, pWidth, HeaderHeight);
            text.name = "cn_country_index_col";
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.raycastTarget = false;
        }

        private void AddRow(float pWidth, CountryIndexData.Row pRow, bool pEven)
        {
            PolityView polity = pRow.polity;
            if (polity == null) return;

            long id = polity.kingdomId;
            int index = polity.index;
            Color band = pEven ? UiPalette.TableRow : UiPalette.TableRowAlt;
            RectTransform row = NewRow(pWidth, RowHeight, band,
                delegate { CountryHistoryWindow.Open(id, index, _window.Content); });

            Kingdom dead = CountryIndexData.DeadKingdom(id);
            CountryIndexData.AddBanner(row, dead, BannerX,
                (RowHeight - BannerSize) * 0.5f, BannerSize);

            Columns columns = Metrics(pWidth);
            string status = CountryIndexData.Status(polity);
            // 状态在国号那一行，起讫在下一行的同一段横向区间：两行各占各的，不必互相让位。
            // 若按 SpanX 收边，竖屏下国号会被挤成「梁氏山河一统长…」，白丢两个字。
            float status_width = Mathf.Clamp(
                UiTextFit.Estimate(status, UiPalette.ReaderNoteSize) + 6f, 48f,
                pWidth * StatusMaxShare);
            float status_x = Mathf.Max(NameX + 40f, pWidth - RightPad - status_width);
            float name_width = Mathf.Max(40f, status_x - NameX - 8f);

            Text name = Place(row,
                UiTextFit.Fit(CountryIndexData.Name(polity), string.Empty, name_width,
                    UiPalette.ReaderTitleSize - 6),
                UiPalette.ReaderTitleSize - 6, TextAnchor.MiddleLeft, UiPalette.ReaderGold,
                NameX, NameY, name_width, NameHeight, UiFontRole.Title);
            name.name = "cn_country_index_name";
            name.raycastTarget = false;

            Text status_text = Place(row,
                UiTextFit.Fit(status, string.Empty, status_width, UiPalette.ReaderNoteSize),
                UiPalette.ReaderNoteSize, TextAnchor.MiddleRight,
                polity.endedKnown ? UiPalette.ReaderMuted : UiPalette.ReaderGold,
                status_x, NameY, status_width, NameHeight);
            status_text.name = "cn_country_index_status";
            status_text.raycastTarget = false;

            Metric(row, columns.AgeX, columns.AgeWidth,
                L("cn_country_index_col_age", "国祚"),
                CountryIndexData.Age(polity), "—");
            Metric(row, columns.KingX, columns.KingWidth,
                L("cn_country_index_col_king", "末君"),
                CountryIndexData.LastKing(polity), "—");
            Metric(row, columns.EndX, columns.EndWidth,
                L("cn_country_index_col_end", "终局"),
                CountryIndexData.EndKind(polity), "—");

            // 起讫是宽窗独有的列：窄页签放不下，点进国史才知道，这里先给个概要。
            // 竖向占满「标签 + 值」那一条带，与三列共用一个视觉基线。
            Text span = Place(row,
                UiTextFit.Fit(CountryIndexData.Span(pRow, false),
                    CountryIndexData.Span(pRow, true), columns.SpanWidth, UiPalette.ReaderNoteSize),
                UiPalette.ReaderNoteSize, TextAnchor.MiddleRight, UiPalette.ReaderMuted,
                columns.SpanX, LabelY, columns.SpanWidth, MetricBand);
            span.name = "cn_country_index_span";
            span.raycastTarget = false;

            UiKit.Hairline(row, 0f, RowHeight - 1f, Mathf.Max(8f, pWidth - RightPad),
                UiPalette.RuleDim);
        }

        /// <summary>一列两行：小标签在上、值在下，与样稿的 metrics 同构。</summary>
        private static void Metric(RectTransform pRow, float pX, float pWidth,
                                   string pLabel, string pValue, string pShort)
        {
            Text label = Place(pRow, pLabel, UiPalette.ReaderNoteSize,
                TextAnchor.MiddleLeft, UiPalette.ReaderMuted, pX, LabelY, pWidth, LabelHeight);
            label.name = "cn_country_index_label";
            label.raycastTarget = false;

            Text value = Place(pRow,
                UiTextFit.Fit(pValue, pShort, pWidth, UiPalette.ReaderDetailSize),
                UiPalette.ReaderDetailSize, TextAnchor.MiddleLeft, UiPalette.ReaderText,
                pX, ValueY, pWidth, ValueHeight);
            value.name = "cn_country_index_value";
            value.raycastTarget = false;
        }

        private void AddEmpty(float pWidth)
        {
            RectTransform row = NewRow(pWidth, 90f, UiPalette.RowFaint, null);
            Text title = Place(row, L("cn_country_index_empty", "尚无国家档案"),
                UiPalette.ReaderBodySize, TextAnchor.MiddleCenter, UiPalette.ReaderMuted,
                0f, 18f, pWidth, 28f, UiFontRole.Title);
            title.name = "cn_country_index_empty_title";
            title.raycastTarget = false;

            Text body = Place(row,
                L("cn_country_index_empty_body", "往昔之国会在账本留下记录后列于此处。"),
                UiPalette.ReaderNoteSize, TextAnchor.UpperCenter, UiPalette.ReaderMuted,
                0f, 48f, pWidth, 28f);
            body.name = "cn_country_index_empty_body";
            body.raycastTarget = false;
        }

        /// <summary>列表尾：只给国祚下限口径。计数已在副题里，不重复第二处。</summary>
        private void AddFooter(float pWidth)
        {
            RectTransform row = NewRow(pWidth, FooterHeight, UiPalette.Row, null);
            UiKit.Hairline(row, 0f, 0f, Mathf.Max(8f, pWidth - RightPad), UiPalette.Rule);

            Text caption = Place(row,
                L("cn_country_index_footer", "国祚带 + 表示始见以来的下限")
                + "；" + L("cn_country_index_peak_bound", "峰值为历任快照上限，非连续观测"),
                UiPalette.ReaderNoteSize, TextAnchor.MiddleLeft, UiPalette.ReaderMuted,
                8f, 0f, Mathf.Max(80f, pWidth - RightPad - 8f), FooterHeight);
            caption.name = "cn_country_index_footer_text";
            caption.raycastTarget = false;
        }

        private RectTransform NewRow(float pWidth, float pHeight, Color pColor,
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

        /// <summary>
        /// 左上角定位的文本，y 向下为正。
        /// 先按 0 建，再用 TopLeft 落位：UiKit.TextAt 的 pY 是「向上为正」，
        /// 直接传目标 y 会让整行文字跑到上一行去。
        /// </summary>
        private static Text Place(Transform pParent, string pText, int pSize, TextAnchor pAnchor,
                                  Color pColor, float pX, float pY, float pWidth, float pHeight,
                                  UiFontRole pRole = UiFontRole.Body)
        {
            Text text = UiKit.TextAt(pParent, pText, pSize, pAnchor, pColor, 0f, 0f, pWidth, pHeight,
                pRole);
            UiKit.TopLeft(text.rectTransform, pX, pY, pWidth, pHeight);
            return text;
        }

        private void Update()
        {
            if (_window == null || !LineageLedger.WorldReady) Close();
        }

        private static string L(string pKey, string pFallback)
        {
            return UiKit.Localize(pKey, pFallback);
        }
    }
}
