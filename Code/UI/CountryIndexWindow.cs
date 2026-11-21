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
    /// 窗壳与排版骨架在 <see cref="IndexWindowBase"/>，本窗只声明自己的数据与列。
    /// 原版 <c>list_kingdoms</c> 里的页签不删、骨架不动，只在页脚给一个入口；
    /// 本窗与页签共用 <see cref="CountryIndexData"/> 的同一份目录与文本口径，
    /// 不另建数据源、不另算一套排序。
    ///
    /// 行比页签多一列「起讫」：窄页签放不下起终年份，宽窗里补上，免得点进国史才知道。
    /// </summary>
    internal sealed class CountryIndexWindow : IndexWindowBase
    {
        /// <summary>末君一列比另两列宽出的倍数：名字比年份长。</summary>
        private const float KingShare = 1.7f;

        private static CountryIndexWindow _instance;

        // 筛选排序是会话级选择：窗口关了再开保持上次的选择（静态字段，与 UiTabs 约定一致）。
        private static CountryIndexData.CountryIndexSort _sort = CountryIndexData.CountryIndexSort.RecentEnd;
        private static CountryIndexData.CountryIndexFilter _filter = CountryIndexData.CountryIndexFilter.All;

        private readonly Button[] _sortButtons = new Button[3];
        private readonly Button[] _filterButtons = new Button[4];
        private List<CountryIndexData.Row> _rows = new List<CountryIndexData.Row>();

        protected override string Prefix { get { return "cn_country_index"; } }
        protected override string TitleKey { get { return "cn_country_index_title"; } }
        protected override string TitleFallback { get { return "往昔之国"; } }
        protected override string SubKey { get { return "cn_country_index_sub"; } }
        protected override string SubFallback { get { return "国可亡，事可考"; } }
        protected override string CountKey { get { return "cn_country_index_count"; } }
        protected override string CountFallback { get { return "{0} 个档案"; } }
        protected override string NoteKey { get { return "cn_country_index_note_sort"; } }
        protected override string NoteFallback { get { return "依所选排序排列；点击条目查看该国国史。"; } }

        protected override string FooterText
        {
            get
            {
                return L("cn_country_index_footer", "国祚带 + 表示始见以来的下限")
                    + "；" + L("cn_country_index_peak_bound", "峰值为历任快照上限，非连续观测");
            }
        }

        internal static void Open(Transform pAnchor)
        {
            if (pAnchor == null) return;
            if (_instance != null) Close();

            UiWindow window = UiWindow.OpenCardDesign(pAnchor,
                L("cn_country_index_title", "往昔之国"),
                UiWindow.ReaderWidth(pAnchor, DesignWidth), DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            CountryIndexWindow shell = window.gameObject.AddComponent<CountryIndexWindow>();
            shell.Window = window;
            _instance = shell;

            // 盾徽是原版 prefab 素材，建壳之前先缓存到本窗内容里。
            CountryIndexData.CacheBanner(window.Content);
            UiNativeReader.Apply(window);
            shell.BuildShell();
            shell.Render();
        }

        internal static void Close()
        {
            CountryIndexWindow shell = _instance;
            _instance = null;
            if (shell != null && shell.Window != null) shell.Window.Close();
        }

        // ------------------------------------------------------------ 筛选排序行

        /// <summary>
        /// 排序与亡因两行单选页签（UiTabs 样板，不进布局组，手动摆位）。
        /// 行首一格是小标签，页签从第 2 格起；切换后只重跑 Render，不重建窗壳。
        /// </summary>
        protected override void BuildTabs(RectTransform pSortRow, RectTransform pFilterRow)
        {
            TabLabel(pSortRow, L("cn_index_sort_label", "排序"));
            _sortButtons[0] = UiTabs.Add(pSortRow, "cn_sort_recent_end",
                L("cn_index_sort_recent_end", "最近灭亡"), 1,
                delegate { SwitchSort(CountryIndexData.CountryIndexSort.RecentEnd); });
            _sortButtons[1] = UiTabs.Add(pSortRow, "cn_sort_longest",
                L("cn_country_index_sort_longest", "国祚最久"), 2,
                delegate { SwitchSort(CountryIndexData.CountryIndexSort.LongestSpan); });
            _sortButtons[2] = UiTabs.Add(pSortRow, "cn_sort_peak",
                L("cn_index_sort_peak", "峰值最大"), 3,
                delegate { SwitchSort(CountryIndexData.CountryIndexSort.LargestPeak); });

            TabLabel(pFilterRow, L("cn_country_index_filter_label", "亡因"));
            _filterButtons[0] = UiTabs.Add(pFilterRow, "cn_filter_all",
                L("cn_index_filter_all", "全部"), 1,
                delegate { SwitchFilter(CountryIndexData.CountryIndexFilter.All); });
            _filterButtons[1] = UiTabs.Add(pFilterRow, "cn_filter_removed",
                L("cn_country_index_filter_removed", "国除"), 2,
                delegate { SwitchFilter(CountryIndexData.CountryIndexFilter.RemovedOnly); });
            _filterButtons[2] = UiTabs.Add(pFilterRow, "cn_filter_dynastyfall",
                L("cn_country_index_filter_dynastyfall", "改朝"), 3,
                delegate { SwitchFilter(CountryIndexData.CountryIndexFilter.DynastyFallOnly); });
            _filterButtons[3] = UiTabs.Add(pFilterRow, "cn_filter_usurped",
                L("cn_country_index_filter_usurped", "篡位"), 4,
                delegate { SwitchFilter(CountryIndexData.CountryIndexFilter.UsurpedOnly); });
        }

        private void SwitchSort(CountryIndexData.CountryIndexSort pSort)
        {
            _sort = pSort;
            SyncTabs();
            Render();
        }

        private void SwitchFilter(CountryIndexData.CountryIndexFilter pFilter)
        {
            _filter = pFilter;
            SyncTabs();
            Render();
        }

        protected override void SyncTabs()
        {
            for (int i = 0; i < _sortButtons.Length; i++)
                UiTabs.ApplyLook(_sortButtons[i], (int)_sort == i);
            for (int i = 0; i < _filterButtons.Length; i++)
                UiTabs.ApplyLook(_filterButtons[i], (int)_filter == i);
        }

        protected override int Gather()
        {
            _rows = CountryIndexData.Gather(_sort, _filter);
            return _rows.Count;
        }

        // ------------------------------------------------------------ 行

        /// <summary>列宽的唯一来源：表头与数据行都从这里取，不会各算一套。</summary>
        private struct Columns
        {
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
            float metricsRight = columns.SpanX - ColumnGap * 2f;

            float available = Mathf.Max(60f, metricsRight - NameX - ColumnGap * 2f);
            float unit = available / (2f + KingShare);
            columns.AgeX = NameX;
            columns.AgeWidth = unit;
            columns.KingX = NameX + unit + ColumnGap;
            columns.KingWidth = unit * KingShare;
            columns.EndX = columns.KingX + columns.KingWidth + ColumnGap;
            columns.EndWidth = unit;
            return columns;
        }

        protected override void AddHeader(float pWidth)
        {
            RectTransform row = NewRow(pWidth, HeaderHeight, new Color(0f, 0f, 0f, 0.42f), null);
            Columns columns = Metrics(pWidth);

            HeaderCell(row, columns.AgeX, columns.AgeWidth,
                L("cn_country_index_col_age", "国祚"), TextAnchor.MiddleLeft);
            HeaderCell(row, columns.KingX, columns.KingWidth,
                L("cn_country_index_col_king", "末君"), TextAnchor.MiddleLeft);
            HeaderCell(row, columns.EndX, columns.EndWidth,
                L("cn_country_index_col_end", "终局"), TextAnchor.MiddleLeft);
            HeaderCell(row, columns.SpanX, columns.SpanWidth,
                L("cn_country_index_col_span", "起讫"), TextAnchor.MiddleRight);

            UiKit.Hairline(row, 0f, HeaderHeight - 1f, Mathf.Max(8f, pWidth - RightPad),
                UiPalette.TableRule);
        }

        protected override void RenderRows(float pWidth)
        {
            for (int i = 0; i < _rows.Count; i++)
                AddRow(pWidth, _rows[i], i % 2 == 0);
        }

        private void AddRow(float pWidth, CountryIndexData.Row pRow, bool pEven)
        {
            PolityView polity = pRow.polity;
            if (polity == null) return;

            long id = polity.kingdomId;
            int index = polity.index;
            Color band = pEven ? UiPalette.TableRow : UiPalette.TableRowAlt;
            RectTransform row = NewRow(pWidth, RowHeight, band,
                delegate { CountryHistoryWindow.Open(id, index, Window.Content); });

            Kingdom dead = CountryIndexData.DeadKingdom(id);
            CountryIndexData.AddBanner(row, dead, PlateX,
                (RowHeight - PlateSize) * 0.5f, PlateSize);

            Columns columns = Metrics(pWidth);
            string status = CountryIndexData.Status(polity);
            // 状态在国号那一行，起讫在下一行的同一段横向区间：两行各占各的，不必互相让位。
            // 若按 SpanX 收边，竖屏下国号会被挤成「梁氏山河一统长…」，白丢两个字。
            float statusWidth = Mathf.Clamp(
                UiTextFit.Estimate(status, UiPalette.ReaderNoteSize) + 6f, 48f,
                pWidth * StatusMaxShare);
            float statusX = Mathf.Max(NameX + 40f, pWidth - RightPad - statusWidth);
            float nameWidth = Mathf.Max(40f, statusX - NameX - 8f);

            Text name = Place(row,
                UiTextFit.Fit(CountryIndexData.Name(polity), string.Empty, nameWidth,
                    UiPalette.ReaderTitleSize - 6),
                UiPalette.ReaderTitleSize - 6, TextAnchor.MiddleLeft, UiPalette.ReaderGold,
                NameX, NameY, nameWidth, NameHeight, UiFontRole.Title);
            name.name = Prefix + "_name";
            name.raycastTarget = false;

            Text statusText = Place(row,
                UiTextFit.Fit(status, string.Empty, statusWidth, UiPalette.ReaderNoteSize),
                UiPalette.ReaderNoteSize, TextAnchor.MiddleRight,
                polity.endedKnown ? UiPalette.ReaderMuted : UiPalette.ReaderGold,
                statusX, NameY, statusWidth, NameHeight);
            statusText.name = Prefix + "_status";
            statusText.raycastTarget = false;

            AddMetric(row, columns.AgeX, columns.AgeWidth,
                L("cn_country_index_col_age", "国祚"),
                CountryIndexData.Age(polity), "—");
            AddMetric(row, columns.KingX, columns.KingWidth,
                L("cn_country_index_col_king", "末君"),
                CountryIndexData.LastKing(polity), "—");
            AddMetric(row, columns.EndX, columns.EndWidth,
                L("cn_country_index_col_end", "终局"),
                CountryIndexData.EndKind(polity), "—");

            // 起讫是宽窗独有的列：窄页签放不下，点进国史才知道，这里先给个概要。
            // 竖向占满「标签 + 值」那一条带，与三列共用一个视觉基线。
            Text span = Place(row,
                UiTextFit.Fit(CountryIndexData.Span(pRow, false),
                    CountryIndexData.Span(pRow, true), columns.SpanWidth, UiPalette.ReaderNoteSize),
                UiPalette.ReaderNoteSize, TextAnchor.MiddleRight, UiPalette.ReaderMuted,
                columns.SpanX, LabelY, columns.SpanWidth, MetricBand);
            span.name = Prefix + "_span";
            span.raycastTarget = false;

            UiKit.Hairline(row, 0f, RowHeight - 1f, Mathf.Max(8f, pWidth - RightPad),
                UiPalette.RuleDim);
        }

        protected override void AddEmpty(float pWidth)
        {
            RectTransform row = NewRow(pWidth, 90f, UiPalette.RowFaint, null);
            Text title = Place(row, L("cn_country_index_empty", "尚无国家档案"),
                UiPalette.ReaderBodySize, TextAnchor.MiddleCenter, UiPalette.ReaderMuted,
                0f, 18f, pWidth, 28f, UiFontRole.Title);
            title.name = Prefix + "_empty_title";
            title.raycastTarget = false;

            Text body = Place(row,
                L("cn_country_index_empty_body", "往昔之国会在账本留下记录后列于此处。"),
                UiPalette.ReaderNoteSize, TextAnchor.UpperCenter, UiPalette.ReaderMuted,
                0f, 48f, pWidth, 28f);
            body.name = Prefix + "_empty_body";
            body.raycastTarget = false;
        }
    }
}
