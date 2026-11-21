using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.diagnostics;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 「往昔氏族」的独立宽窗（与往昔之国、国史同一条做法）。
    ///
    /// 窗壳与排版骨架在 <see cref="IndexWindowBase"/>，本窗只声明自己的数据与列：
    /// 数据只读 <see cref="ClanIndexData"/>，不另建数据源、不另算一套排序。
    ///
    /// 行：族姓方牌 + 上排族名与状态，下排三列（始祖 / 峰值 / 亡因），右端起讫。
    /// 排序与范围两行单选页签在表头上方，切换只重跑 Render，不重建窗壳。
    /// </summary>
    internal sealed class ClanIndexWindow : IndexWindowBase
    {
        private static ClanIndexWindow _instance;

        // 筛选排序是会话级选择：窗口关了再开保持上次的选择（静态字段，与 UiTabs 约定一致）。
        private static ClanIndexData.ClanIndexSort _sort = ClanIndexData.ClanIndexSort.Catalog;
        private static ClanIndexData.ClanIndexFilter _filter = ClanIndexData.ClanIndexFilter.All;

        private readonly Button[] _sortButtons = new Button[3];
        private readonly Button[] _filterButtons = new Button[5];
        private List<ClanIndexData.Row> _rows = new List<ClanIndexData.Row>();

        protected override string Prefix { get { return "cn_clan_index"; } }
        protected override string TitleKey { get { return "cn_clan_index_title"; } }
        protected override string TitleFallback { get { return "往昔氏族"; } }
        protected override string SubKey { get { return "cn_clan_index_sub"; } }
        protected override string SubFallback { get { return "族亡而谱存"; } }
        protected override string CountKey { get { return "cn_clan_index_count"; } }
        protected override string CountFallback { get { return "{0} 个档案"; } }
        protected override string NoteKey { get { return "cn_clan_index_note"; } }
        protected override string NoteFallback { get { return "依所选排序排列；点击条目查看氏族档案。"; } }

        protected override string FooterText
        {
            get
            {
                return L("cn_clan_index_footer",
                    "峰值是年度巡检的观测上限；起年带「始见」表示立族年未载");
            }
        }

        internal static void Open(Transform pAnchor)
        {
            if (pAnchor == null) return;
            if (_instance != null) Close();

            UiWindow window = UiWindow.OpenCardDesign(pAnchor,
                L("cn_clan_index_title", "往昔氏族"),
                UiWindow.ReaderWidth(pAnchor, DesignWidth), DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            ClanIndexWindow shell = window.gameObject.AddComponent<ClanIndexWindow>();
            shell.Window = window;
            _instance = shell;

            UiNativeReader.Apply(window);
            shell.BuildShell();
            shell.Render();
        }

        internal static void Close()
        {
            ClanIndexWindow shell = _instance;
            _instance = null;
            if (shell != null && shell.Window != null) shell.Window.Close();
        }

        // ------------------------------------------------------------ 筛选排序行

        /// <summary>
        /// 排序与范围两行单选页签（UiTabs 样板，不进布局组，手动摆位）。
        /// 行首一格是小标签，页签从第 2 格起；切换后只重跑 Render，不重建窗壳。
        /// </summary>
        protected override void BuildTabs(RectTransform pSortRow, RectTransform pFilterRow)
        {
            TabLabel(pSortRow, L("cn_index_sort_label", "排序"));
            _sortButtons[0] = UiTabs.Add(pSortRow, "cn_sort_catalog",
                L("cn_clan_index_sort_catalog", "编目"), 1,
                delegate { SwitchSort(ClanIndexData.ClanIndexSort.Catalog); });
            _sortButtons[1] = UiTabs.Add(pSortRow, "cn_sort_longest",
                L("cn_clan_index_sort_longest", "存续最久"), 2,
                delegate { SwitchSort(ClanIndexData.ClanIndexSort.LongestSpan); });
            _sortButtons[2] = UiTabs.Add(pSortRow, "cn_sort_peak",
                L("cn_index_sort_peak", "峰值最大"), 3,
                delegate { SwitchSort(ClanIndexData.ClanIndexSort.LargestPeak); });

            TabLabel(pFilterRow, L("cn_clan_index_filter_label", "范围"));
            _filterButtons[0] = UiTabs.Add(pFilterRow, "cn_filter_all",
                L("cn_index_filter_all", "全部"), 1,
                delegate { SwitchFilter(ClanIndexData.ClanIndexFilter.All); });
            _filterButtons[1] = UiTabs.Add(pFilterRow, "cn_filter_live",
                L("cn_clan_index_filter_live", "只看存续"), 2,
                delegate { SwitchFilter(ClanIndexData.ClanIndexFilter.LiveOnly); });
            _filterButtons[2] = UiTabs.Add(pFilterRow, "cn_filter_extinct",
                L("cn_clan_index_filter_extinct", "只看绝嗣"), 3,
                delegate { SwitchFilter(ClanIndexData.ClanIndexFilter.ExtinctOnly); });
            _filterButtons[3] = UiTabs.Add(pFilterRow, "cn_filter_disbanded",
                L("cn_clan_index_filter_disbanded", "只看散族"), 4,
                delegate { SwitchFilter(ClanIndexData.ClanIndexFilter.DisbandedOnly); });
            _filterButtons[4] = UiTabs.Add(pFilterRow, "cn_filter_enforced",
                L("cn_clan_index_filter_enforced", "只看被并裁"), 5,
                delegate { SwitchFilter(ClanIndexData.ClanIndexFilter.EnforcedOnly); });
        }

        private void SwitchSort(ClanIndexData.ClanIndexSort pSort)
        {
            _sort = pSort;
            SyncTabs();
            Render();
        }

        private void SwitchFilter(ClanIndexData.ClanIndexFilter pFilter)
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
            _rows = ClanIndexData.Gather(_sort, _filter);
            return _rows.Count;
        }

        protected override void NotePerf(long pStamp)
        {
            YearlyPerfDump.NoteUiClanIndex(pStamp);
        }

        // ------------------------------------------------------------ 行

        /// <summary>列宽的唯一来源：表头与数据行都从这里取，不会各算一套。</summary>
        private struct Columns
        {
            internal float FounderX;
            internal float FounderWidth;
            internal float PeakX;
            internal float PeakWidth;
            internal float EndX;
            internal float EndWidth;
            internal float SpanX;
            internal float SpanWidth;
        }

        private static Columns Metrics(float pWidth)
        {
            Columns columns = new Columns();
            columns.SpanWidth = Mathf.Min(170f, Mathf.Max(96f, pWidth * 0.19f));
            columns.SpanX = pWidth - RightPad - columns.SpanWidth;
            float metricsRight = columns.SpanX - ColumnGap * 2f;

            float available = Mathf.Max(60f, metricsRight - NameX - ColumnGap * 2f);
            float unit = available / 3f;
            columns.FounderX = NameX;
            columns.FounderWidth = unit;
            columns.PeakX = NameX + unit + ColumnGap;
            columns.PeakWidth = unit;
            columns.EndX = columns.PeakX + unit + ColumnGap;
            columns.EndWidth = unit;
            return columns;
        }

        protected override void AddHeader(float pWidth)
        {
            RectTransform row = NewRow(pWidth, HeaderHeight, new Color(0f, 0f, 0f, 0.42f), null);
            Columns columns = Metrics(pWidth);

            HeaderCell(row, columns.FounderX, columns.FounderWidth,
                L("cn_clan_index_founder", "始祖"), TextAnchor.MiddleLeft);
            HeaderCell(row, columns.PeakX, columns.PeakWidth,
                L("cn_clan_index_peak", "峰值"), TextAnchor.MiddleLeft);
            HeaderCell(row, columns.EndX, columns.EndWidth,
                L("cn_clan_index_col_end", "亡因"), TextAnchor.MiddleLeft);
            HeaderCell(row, columns.SpanX, columns.SpanWidth,
                L("cn_clan_index_col_span", "起讫"), TextAnchor.MiddleRight);

            UiKit.Hairline(row, 0f, HeaderHeight - 1f, Mathf.Max(8f, pWidth - RightPad),
                UiPalette.TableRule);
        }

        protected override void RenderRows(float pWidth)
        {
            for (int i = 0; i < _rows.Count; i++)
                AddRow(pWidth, _rows[i], i % 2 == 0);
        }

        private void AddRow(float pWidth, ClanIndexData.Row pRow, bool pEven)
        {
            long id = pRow.id;
            Color band = pEven ? UiPalette.TableRow : UiPalette.TableRowAlt;
            RectTransform row = NewRow(pWidth, RowHeight, band,
                delegate { OpenEntry(id); });

            AddSurnamePlate(row, pRow.surname);

            Columns columns = Metrics(pWidth);
            string status = pRow.status;
            float statusWidth = Mathf.Clamp(
                UiTextFit.Estimate(status, UiPalette.ReaderNoteSize) + 6f, 48f,
                pWidth * StatusMaxShare);
            float statusX = Mathf.Max(NameX + 40f, pWidth - RightPad - statusWidth);
            float nameWidth = Mathf.Max(40f, statusX - NameX - 8f);

            Text name = Place(row,
                UiTextFit.Fit(pRow.name, string.Empty, nameWidth, UiPalette.ReaderTitleSize - 6),
                UiPalette.ReaderTitleSize - 6, TextAnchor.MiddleLeft,
                pRow.ended ? UiPalette.ReaderMuted : UiPalette.ReaderGold,
                NameX, NameY, nameWidth, NameHeight, UiFontRole.Title);
            name.name = Prefix + "_name";
            name.raycastTarget = false;

            Text statusText = Place(row,
                UiTextFit.Fit(status, string.Empty, statusWidth, UiPalette.ReaderNoteSize),
                UiPalette.ReaderNoteSize, TextAnchor.MiddleRight,
                pRow.ended ? UiPalette.ReaderMuted : UiPalette.ReaderGold,
                statusX, NameY, statusWidth, NameHeight);
            statusText.name = Prefix + "_status";
            statusText.raycastTarget = false;

            string founder = string.IsNullOrEmpty(pRow.founder)
                ? L("cn_clan_index_unrecorded", "未载")
                : pRow.founder;
            AddMetric(row, columns.FounderX, columns.FounderWidth,
                L("cn_clan_index_founder", "始祖"), founder, "—");
            AddMetric(row, columns.PeakX, columns.PeakWidth,
                L("cn_clan_index_peak", "峰值"),
                ClanIndexData.PeakText(pRow.peakSize), "—");
            AddMetric(row, columns.EndX, columns.EndWidth,
                L("cn_clan_index_col_end", "亡因"),
                pRow.ended ? ClanIndexData.EndKindText(pRow.endKind)
                    : L("cn_clan_index_live", "存续"), "—");

            Text span = Place(row,
                UiTextFit.Fit(pRow.span, string.Empty, columns.SpanWidth, UiPalette.ReaderNoteSize),
                UiPalette.ReaderNoteSize, TextAnchor.MiddleRight, UiPalette.ReaderMuted,
                columns.SpanX, LabelY, columns.SpanWidth, MetricBand);
            span.name = Prefix + "_span";
            span.raycastTarget = false;

            UiKit.Hairline(row, 0f, RowHeight - 1f, Mathf.Max(8f, pWidth - RightPad),
                UiPalette.RuleDim);
        }

        /// <summary>
        /// 点目录条目：还在世界的氏族直接定位到原版氏族页，已亡的才开档案窗。
        /// 判定与大宗小宗图钉（ClanTreeWindow.OpenClanPage）同源——以 World.clans 里有没有活对象为准，
        /// 不拿账本的 ended 标记猜，避免刚灭/刚重建时两处结论打架。
        /// </summary>
        private void OpenEntry(long pClanId)
        {
            if (Window == null || Window.Content == null) return;
            Clan target = null;
            if (World.world != null && World.world.clans != null)
            {
                target = World.world.clans.get(pClanId);
                if (target != null && target.data == null) target = null;
            }
            if (target != null)
            {
                Close();
                SelectedMetas.selected_clan = target;
                ScrollWindow.showWindow("clan");
                return;
            }

            if (LineageLedger.FindClan(pClanId) == null) return;
            // 先开后关：档案窗拿本窗内容当锚点定尺寸，销毁前必须先把它建出来。
            ClanArchiveWindow.Open(pClanId, Window.Content);
            Close();
        }

        /// <summary>
        /// 行首族姓方牌：漆底金字，替代国目录的盾徽位（氏族没有原版 banner 可借）。
        /// 族姓失载时退「族」字，不空板。
        /// </summary>
        private static void AddSurnamePlate(RectTransform pRow, string pSurname)
        {
            GameObject go = new GameObject("cn_clan_surname_plate", typeof(RectTransform),
                typeof(Image));
            go.transform.SetParent(pRow, false);

            RectTransform rect = go.GetComponent<RectTransform>();
            UiKit.TopLeft(rect, PlateX, (RowHeight - PlateSize) * 0.5f, PlateSize, PlateSize);

            Image background = go.GetComponent<Image>();
            background.color = UiPalette.Lacquer;
            background.raycastTarget = false;
            UiKit.Hairline(go.transform, 0f, PlateSize - 1f, PlateSize, UiPalette.RuleDim);

            char head = string.IsNullOrEmpty(pSurname) ? '族' : pSurname[0];
            Text text = Place(go.transform, head.ToString(), UiPalette.ReaderTitleSize - 8,
                TextAnchor.MiddleCenter, UiPalette.Gold, 0f, 0f, PlateSize, PlateSize,
                UiFontRole.Title);
            text.raycastTarget = false;
        }

        protected override void AddEmpty(float pWidth)
        {
            // 只读账本不是「没有档案」：文件还在，只是这一版模组读不了（版本更高或装载失败）。
            // 两者用不同文案，免得玩家以为存档里的族史被清空了。
            string message = LineageLedger.ReadOnly
                ? L("cn_clan_index_readonly", "账本只读：本档的氏族档案未能载入，档案文件仍完整")
                : L("cn_clan_index_empty", "尚无氏族档案");

            RectTransform row = NewRow(pWidth, 90f, UiPalette.RowFaint, null);
            Text title = Place(row, message,
                UiPalette.ReaderBodySize, TextAnchor.MiddleCenter, UiPalette.ReaderMuted,
                0f, 18f, pWidth, 28f, UiFontRole.Title);
            title.name = Prefix + "_empty_title";
            title.raycastTarget = false;
        }
    }
}
