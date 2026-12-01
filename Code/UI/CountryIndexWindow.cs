using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 「往昔之国」的独立宽窗（UI 3.4 口径 A：UiWindow.OpenReader + 单行凹槽工具带）。
    ///
    /// 数据与文本口径与原版 <c>list_kingdoms</c> 页签共享 <see cref="CountryIndexData"/>，
    /// 不另建数据源、不另算一套排序。宽窗补全「起讫」列，并在宽幅下于行尾提供
    /// 「国史 / 本纪 / 太庙」紧凑直达钮；窄屏下自动收起行尾捷径，保证年代不被截断。
    /// </summary>
    internal sealed class CountryIndexWindow : IndexWindowBase
    {
        private const float KingShare = 1.65f;
        private const float ActionSlotWidth = 158f;
        private const float ActionBreakpoint = 680f;

        private static CountryIndexWindow _instance;

        private static CountryIndexData.CountryIndexSort _sort = CountryIndexData.CountryIndexSort.RecentEnd;
        private static CountryIndexData.CountryIndexFilter _filter = CountryIndexData.CountryIndexFilter.All;

        private UiToolbar.SegmentedGroup _sortGroup;
        private UiToolbar.SegmentedGroup _filterGroup;
        private Text _countText;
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

            UiWindow window = UiWindow.OpenReader(pAnchor,
                L("cn_country_index_title", "往昔之国"),
                DesignWidth, DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            CountryIndexWindow shell = window.gameObject.AddComponent<CountryIndexWindow>();
            shell.Window = window;
            _instance = shell;

            CountryIndexData.CacheBanner(window.Content);
            shell.BuildShell();
            shell.Render();
        }

        internal static void Close()
        {
            CountryIndexWindow shell = _instance;
            _instance = null;
            if (shell != null && shell.Window != null) shell.Window.Close();
        }

        // ------------------------------------------------------------ 单行凹槽工具带（窄屏温和折两行）

        protected override float BuildToolbar(RectTransform pToolbar, float pWidth)
        {
            bool narrow = pWidth < 680f;
            int segFont = narrow ? 12 : UiToolbar.DefaultFontSize;
            float segPad = narrow ? 12f : 18f;

            string[] sortLabels =
            {
                L("cn_index_sort_recent_end", "最近灭亡"),
                L("cn_country_index_sort_longest", "国祚最久"),
                L("cn_index_sort_peak", "峰值最大")
            };
            string[] filterLabels =
            {
                L("cn_index_filter_all", "全部"),
                L("cn_country_index_filter_removed", "国除"),
                L("cn_country_index_filter_dynastyfall", "改朝"),
                L("cn_country_index_filter_usurped", "篡位")
            };

            _sortGroup = UiToolbar.CreateSegmented(pToolbar, "cn_country_sort_seg", sortLabels,
                (int)_sort, delegate(int pIndex) { SwitchSort((CountryIndexData.CountryIndexSort)pIndex); },
                0f, 0f, segFont, segPad);
            _filterGroup = UiToolbar.CreateSegmented(pToolbar, "cn_country_filter_seg", filterLabels,
                (int)_filter, delegate(int pIndex) { SwitchFilter((CountryIndexData.CountryIndexFilter)pIndex); },
                0f, 0f, segFont, segPad);

            UiToolbar.StoneButton timelineBtn = UiToolbar.CompactButton(pToolbar, "cn_country_index_timeline",
                L("cn_world_timeline_title", "天下年表"), 0f, 0f,
                delegate { WorldTimelineWindow.Open(Window.Content); },
                UiToolbar.ButtonTone.Gold, 0f, UiToolbar.ButtonHeight, narrow ? 12 : 13);

            string sortCaption = L("cn_index_sort_label", "排序");
            string filterCaption = L("cn_country_index_filter_label", "亡因");
            float capW = 30f;
            float countW = 72f;
            float singleRowNeed = 10f + capW + 4f + _sortGroup.width + 10f + 2f + 10f
                + capW + 4f + _filterGroup.width + 12f + countW + 8f + timelineBtn.width + 10f;

            if (singleRowNeed <= pWidth)
            {
                float rowY = (UiToolbar.BarHeight - _sortGroup.height) * 0.5f;
                float x = 10f;
                ToolbarLabel(pToolbar, sortCaption, x, rowY, capW, _sortGroup.height, 12);
                x += capW + 4f;
                _sortGroup.SetPosition(x, rowY);
                x += _sortGroup.width + 10f;

                UiToolbar.Separator(pToolbar, x, (UiToolbar.BarHeight - 18f) * 0.5f, 18f);
                x += 12f;

                ToolbarLabel(pToolbar, filterCaption, x, rowY, capW, _filterGroup.height, 12);
                x += capW + 4f;
                _filterGroup.SetPosition(x, rowY);

                float btnX = pWidth - 10f - timelineBtn.width;
                timelineBtn.SetPosition(btnX, (UiToolbar.BarHeight - timelineBtn.height) * 0.5f);

                float countX = Mathf.Max(x + _filterGroup.width + 8f, btnX - 8f - countW);
                _countText = Place(pToolbar, string.Empty, 12, TextAnchor.MiddleRight,
                    UiPalette.SlabInkMuted, countX, rowY, Mathf.Max(40f, btnX - 8f - countX), _sortGroup.height);
                _countText.raycastTarget = false;
                return UiToolbar.BarHeight;
            }

            // 窄屏（含 720×1280 竖屏）：温和折成 2 行，不裁切不重叠
            const float row1Y = 6f;
            float row2Y = row1Y + _sortGroup.height + 6f;
            float totalH = row2Y + _filterGroup.height + 6f;

            ToolbarLabel(pToolbar, sortCaption, 10f, row1Y, capW, _sortGroup.height, 12);
            _sortGroup.SetPosition(10f + capW + 4f, row1Y);
            timelineBtn.SetPosition(pWidth - 10f - timelineBtn.width, row1Y);

            ToolbarLabel(pToolbar, filterCaption, 10f, row2Y, capW, _filterGroup.height, 12);
            _filterGroup.SetPosition(10f + capW + 4f, row2Y);

            float rightStart = 10f + capW + 4f + _filterGroup.width + 6f;
            float rightAvail = pWidth - 10f - rightStart;
            if (rightAvail >= 48f)
            {
                _countText = Place(pToolbar, string.Empty, 12, TextAnchor.MiddleRight,
                    UiPalette.SlabInkMuted, rightStart, row2Y, rightAvail, _filterGroup.height);
                _countText.raycastTarget = false;
            }
            return totalH;
        }

        private void SwitchSort(CountryIndexData.CountryIndexSort pSort)
        {
            _sort = pSort;
            Render();
        }

        private void SwitchFilter(CountryIndexData.CountryIndexFilter pFilter)
        {
            _filter = pFilter;
            Render();
        }

        protected override void SyncToolbar(int pCount)
        {
            if (_sortGroup != null) _sortGroup.SetSelected((int)_sort);
            if (_filterGroup != null) _filterGroup.SetSelected((int)_filter);
            if (_countText != null) _countText.text = string.Format(L(CountKey, CountFallback), pCount);
        }

        protected override int Gather()
        {
            _rows = CountryIndexData.Gather(_sort, _filter);
            return _rows.Count;
        }

        // ------------------------------------------------------------ 列宽与行

        private struct Columns
        {
            internal bool ShowActions;
            internal float AgeX;
            internal float AgeWidth;
            internal float KingX;
            internal float KingWidth;
            internal float EndX;
            internal float EndWidth;
            internal float SpanX;
            internal float SpanWidth;
            internal float ActionX;
            internal float ContentRight;
        }

        private static Columns Metrics(float pWidth)
        {
            Columns columns = new Columns();
            columns.ShowActions = pWidth >= ActionBreakpoint;
            columns.ActionX = pWidth - RightPad - ActionSlotWidth;
            columns.ContentRight = columns.ShowActions
                ? columns.ActionX - ColumnGap * 1.5f
                : pWidth - RightPad;

            float innerWidth = Mathf.Max(140f, columns.ContentRight - NameX);
            // 起讫设最小可读宽度 96px，防止竖屏被截成「1220—1…」
            columns.SpanWidth = Mathf.Min(150f, Mathf.Max(96f, innerWidth * 0.22f));
            columns.SpanX = columns.ContentRight - columns.SpanWidth;

            float metricsRight = columns.SpanX - ColumnGap * 1.5f;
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
            RectTransform row = NewRow(pWidth, HeaderHeight, UiPalette.SlabDeep, null);
            Columns columns = Metrics(pWidth);

            HeaderCell(row, columns.AgeX, columns.AgeWidth,
                L("cn_country_index_col_age", "国祚"), TextAnchor.MiddleLeft);
            HeaderCell(row, columns.KingX, columns.KingWidth,
                L("cn_country_index_col_king", "末君"), TextAnchor.MiddleLeft);
            HeaderCell(row, columns.EndX, columns.EndWidth,
                L("cn_country_index_col_end", "终局"), TextAnchor.MiddleLeft);
            HeaderCell(row, columns.SpanX, columns.SpanWidth,
                L("cn_country_index_col_span", "起讫"), TextAnchor.MiddleRight);
            if (columns.ShowActions)
            {
                HeaderCell(row, columns.ActionX, ActionSlotWidth,
                    L("cn_country_index_col_actions", "直达"), TextAnchor.MiddleRight);
            }

            UiKit.Hairline(row, 0f, HeaderHeight - 1f, pWidth, UiPalette.BronzeDim);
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
            Color band = pEven ? UiPalette.SlabRowOdd : UiPalette.SlabRowEven;
            RectTransform row = NewRow(pWidth, RowHeight, band,
                delegate { CountryHistoryWindow.Open(id, index, Window.Content); });

            // L-2 深凹盾徽槽
            RectTransform bannerBox = MakeRecessBox(row, "cn_country_banner_slot",
                PlateX, (RowHeight - PlateSize) * 0.5f, PlateSize, PlateSize, true);
            Kingdom dead = CountryIndexData.DeadKingdom(id);
            CountryIndexData.AddBanner(bannerBox, dead, 2f, 2f, PlateSize - 4f);

            Columns columns = Metrics(pWidth);
            string status = CountryIndexData.Status(polity);
            float statusWidth = Mathf.Clamp(
                UiTextFit.Estimate(status, RowStatusFont) + 8f, 48f,
                (columns.ContentRight - NameX) * StatusMaxShare);
            float statusX = Mathf.Max(NameX + 40f, columns.ContentRight - statusWidth);
            float nameWidth = Mathf.Max(40f, statusX - NameX - 8f);

            Text name = Place(row,
                UiTextFit.Fit(CountryIndexData.Name(polity), string.Empty, nameWidth, RowNameFont),
                RowNameFont, TextAnchor.MiddleLeft, UiPalette.SlabGold,
                NameX, NameY, nameWidth, NameHeight, UiFontRole.Title);
            name.name = Prefix + "_name";
            name.raycastTarget = false;

            Text statusText = Place(row,
                UiTextFit.Fit(status, string.Empty, statusWidth, RowStatusFont),
                RowStatusFont, TextAnchor.MiddleRight,
                polity.endedKnown ? UiPalette.SlabInkMuted : UiPalette.SlabGold,
                statusX, NameY + 3f, statusWidth, 21f);
            statusText.name = Prefix + "_status";
            statusText.raycastTarget = false;

            string age = CountryIndexData.Age(polity);
            AddMetric(row, columns.AgeX, columns.AgeWidth,
                L("cn_country_index_col_age", "国祚"), age, "—");

            string king = CountryIndexData.LastKing(polity);
            AddMetric(row, columns.KingX, columns.KingWidth,
                L("cn_country_index_col_king", "末君"), king, "—");

            string endKind = CountryIndexData.EndKind(polity);
            AddMetric(row, columns.EndX, columns.EndWidth,
                L("cn_country_index_col_end", "终局"), endKind, "—", EndColor(polity));

            bool preferShort = pWidth < 560f;
            string longSpan = CountryIndexData.Span(pRow, false);
            string shortSpan = CountryIndexData.Span(pRow, true);
            Text span = Place(row,
                UiTextFit.Fit(preferShort ? shortSpan : longSpan, shortSpan, columns.SpanWidth, RowSpanFont),
                RowSpanFont, TextAnchor.MiddleRight, UiPalette.SlabInkMuted,
                columns.SpanX, LabelY + 8f, columns.SpanWidth, MetricBand - 8f);
            span.name = Prefix + "_span";
            span.raycastTarget = false;

            if (columns.ShowActions)
                AddRowActions(row, columns.ActionX, id, index);

            UiKit.Hairline(row, 0f, RowHeight - 1f, pWidth, UiPalette.EdgeDark);
        }

        private void AddRowActions(RectTransform pRow, float pStartX, long pKingdomId, int pPolityIndex)
        {
            const float btnW = 48f;
            const float btnH = 26f;
            const float gap = 6f;
            float y = (RowHeight - btnH) * 0.5f;

            UiToolbar.CompactButton(pRow, "cn_country_go_history",
                L("cn_country_history_title", "国史"), pStartX, y,
                delegate { CountryHistoryWindow.Open(pKingdomId, pPolityIndex, Window.Content); },
                UiToolbar.ButtonTone.Gold, btnW, btnH, 12);
            UiToolbar.CompactButton(pRow, "cn_country_go_chronicle",
                L("cn_chronicle_title", "本纪"), pStartX + btnW + gap, y,
                delegate { ChronicleWindow.OpenHistory(pKingdomId, Window.Content); },
                UiToolbar.ButtonTone.Stone, btnW, btnH, 12);
            UiToolbar.CompactButton(pRow, "cn_country_go_temple",
                L("cn_temple_title", "太庙"), pStartX + (btnW + gap) * 2f, y,
                delegate { TempleHallWindow.Open(pKingdomId, Window.Content, pPolityIndex); },
                UiToolbar.ButtonTone.Stone, btnW, btnH, 12);
        }

        private static Color EndColor(PolityView pPolity)
        {
            if (pPolity == null || !pPolity.endedKnown) return UiPalette.SlabInkFaint;
            if (pPolity.endKind == CountryEndKind.Removed) return UiPalette.MartialInk;
            if (pPolity.endKind == CountryEndKind.DynastyFall) return UiPalette.BronzeHi;
            if (pPolity.endKind == CountryEndKind.Usurped) return UiPalette.SealInk;
            return UiPalette.SlabInk;
        }

        protected override void AddEmpty(float pWidth)
        {
            AddEmptyNiche(pWidth,
                L("cn_country_index_empty", "尚无国家档案"),
                L("cn_country_index_empty_body", "往昔之国会在账本留下记录后列于此处。"));
        }
    }
}
