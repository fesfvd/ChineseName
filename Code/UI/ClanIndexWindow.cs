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
    /// 与 <see cref="CountryIndexWindow"/> 共用同一套 UiWindow.Reader* 基准与排版骨架：
    /// windowBig 原版窗框 + Reader* 暖色令牌 + 显式字体角色；数据只读
    /// <see cref="ClanIndexData"/>，不另建数据源、不另算一套排序。
    ///
    /// 行：族姓方牌 + 上排族名与状态，下排三列（始祖 / 峰值 / 亡因），右端起讫。
    /// 排序与范围两行单选页签在表头上方，切换只重跑 Render，不重建窗壳。
    ///
    /// 定位一律走 <see cref="Place"/>（左上角、y 向下为正）。不要直接调 UiKit.TextAt：
    /// 它的 pY 是「向上为正」，与 TopLeft 相反，混用会把整行文本推到上一行去。
    /// </summary>
    internal sealed class ClanIndexWindow : MonoBehaviour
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

        // 行：方牌 44 居中，上排族名 + 状态，下排三列（标签 + 值），右端起讫。
        //
        // 高度硬约束与往昔之国同一处：UiKit.Label 用 verticalOverflow=Truncate，
        // UGUI 的 TextGenerator 在 Truncate 下「连一行都放不下」时直接吐 0 行——
        // 文本框在、bounds 在、alpha=1，却一个顶点都不生成，看上去就是整列空白。
        // 每一格的矩形高都按字号行高取，谁也别手写一个比行高更小的数。
        private const float RowHeight = 80f;
        private const float PlateSize = 44f;
        private const float PlateX = 0f;
        private const float NameX = 60f;
        private const float NameY = 3f;
        private const float NameHeight = 29f;
        private const float LabelY = NameY + NameHeight - 1f;
        private const float LabelHeight = 21f;
        private const float ValueY = LabelY + LabelHeight - 1f;
        private const float ValueHeight = 24f;
        private const float MetricBand = RowHeight - LabelY - 4f;
        private const float ColumnGap = 8f;
        private const float RightPad = 14f;
        private const float StatusMaxShare = 0.32f;

        private static ClanIndexWindow _instance;

        // 筛选排序是会话级选择：窗口关了再开保持上次的选择（静态字段，与 UiTabs 约定一致）。
        private static ClanIndexData.ClanIndexSort _sort = ClanIndexData.ClanIndexSort.Catalog;
        private static ClanIndexData.ClanIndexFilter _filter = ClanIndexData.ClanIndexFilter.All;

        private UiWindow _window;
        private ClanScrollList _scroll;
        private Transform _column;
        private Text _head;
        private Text _sub;
        private Text _note;
        private RectTransform _sort_row;
        private RectTransform _filter_row;
        private readonly Button[] _sort_buttons = new Button[3];
        private readonly Button[] _filter_buttons = new Button[5];

        internal static void Open(Transform pAnchor)
        {
            if (pAnchor == null) return;
            if (_instance != null) Close();

            UiWindow window = UiWindow.OpenCardDesign(pAnchor,
                L("cn_clan_index_title", "往昔氏族"),
                UiWindow.ReaderWidth(pAnchor, DesignWidth), DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            ClanIndexWindow shell = window.gameObject.AddComponent<ClanIndexWindow>();
            shell._window = window;
            _instance = shell;

            UiNativeReader.Apply(window);
            shell.Build();
            shell.Render();
        }

        internal static void Close()
        {
            ClanIndexWindow shell = _instance;
            _instance = null;
            if (shell != null && shell._window != null) shell._window.Close();
        }

        private void Build()
        {
            float width = _window.ContentWidth - PageInset * 2f;

            _head = Place(_window.Content, string.Empty, UiPalette.ReaderTitleSize,
                TextAnchor.UpperLeft, UiPalette.ReaderGold, PageInset, 0f, width, HeadHeight,
                UiFontRole.Title);
            _head.name = "cn_clan_index_head";

            _sub = Place(_window.Content, string.Empty, UiPalette.ReaderDetailSize,
                TextAnchor.UpperLeft, UiPalette.ReaderMuted, PageInset, 0f, width, SubHeight);
            _sub.name = "cn_clan_index_sub";

            _note = Place(_window.Content,
                L("cn_clan_index_note",
                    "依所选排序排列；点击条目查看氏族档案。"),
                UiPalette.ReaderNoteSize, TextAnchor.UpperLeft, UiPalette.ReaderMuted,
                PageInset, 0f, width, NoteHeight);
            _note.name = "cn_clan_index_note";

            BuildSortRows(_window.Content, width);

            UiKit.Hairline(_window.Content, PageInset, 0f, width, UiPalette.Rule)
                .name = "cn_clan_index_rule";

            _scroll = ClanScrollList.Create(_window.Content, _window.Content, width, 0f, 0f,
                "cn_clan_index_window_scroll", 20f);
            _column = _scroll.content;
            _column.name = "cn_clan_index_column";
            Image sheet = _scroll.scroll.viewport.GetComponent<Image>();
            sheet.color = UiPalette.ReaderSheet;
        }

        private void Render()
        {
            long render_stamp = YearlyPerfDump.Stamp();
            try
            {
                RenderCore();
            }
            finally
            {
                YearlyPerfDump.NoteUiClanIndex(render_stamp);
            }
        }

        private void RenderCore()
        {
            if (_window == null || _column == null) return;

            List<ClanIndexData.Row> rows = ClanIndexData.Gather(_sort, _filter);
            SyncTabLooks();

            _window.SetTitle(L("cn_clan_index_title", "往昔氏族"));
            _head.text = L("cn_clan_index_title", "往昔氏族");
            _sub.text = L("cn_clan_index_sub", "族亡而谱存") + "  ·  "
                + string.Format(L("cn_clan_index_count", "{0} 个档案"), rows.Count);

            Layout();

            UiKit.Clear(_column);
            float width = _scroll.ListWidth;
            if (rows.Count == 0)
            {
                // 只读账本不是「没有档案」：文件还在，只是这一版模组读不了（版本更高或装载失败）。
                // 两者用不同文案，免得玩家以为存档里的族史被清空了。
                AddEmpty(width, LineageLedger.ReadOnly
                    ? L("cn_clan_index_readonly", "账本只读：本档的氏族档案未能载入，档案文件仍完整")
                    : L("cn_clan_index_empty", "尚无氏族档案"));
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

            UiKit.TopLeft(_window.Content.Find("cn_clan_index_rule") as RectTransform,
                PageInset, y, width, UiPalette.LineHeight);
            y += Gap;

            UiKit.TopLeft(_scroll.transform as RectTransform, PageInset, y, width,
                _window.ContentHeight - y - 12f);
            _scroll.SetSource(_window.Content, y + 12f);
        }

        // ------------------------------------------------------------ 筛选排序行

        /// <summary>
        /// 排序与范围两行单选页签（UiTabs 样板，不进布局组，手动摆位）。
        /// 行首一格是小标签，页签从第 2 格起；切换后只重跑 Render，不重建窗壳。
        /// </summary>
        private void BuildSortRows(Transform pParent, float pWidth)
        {
            _sort_row = UiTabs.CreateRow(pParent, "cn_clan_index_sort_row", pWidth);
            RowLabel(_sort_row, L("cn_index_sort_label", "排序"));
            _sort_buttons[0] = UiTabs.Add(_sort_row, "cn_sort_catalog",
                L("cn_clan_index_sort_catalog", "编目"), 1,
                delegate { SwitchSort(ClanIndexData.ClanIndexSort.Catalog); });
            _sort_buttons[1] = UiTabs.Add(_sort_row, "cn_sort_longest",
                L("cn_clan_index_sort_longest", "存续最久"), 2,
                delegate { SwitchSort(ClanIndexData.ClanIndexSort.LongestSpan); });
            _sort_buttons[2] = UiTabs.Add(_sort_row, "cn_sort_peak",
                L("cn_index_sort_peak", "峰值最大"), 3,
                delegate { SwitchSort(ClanIndexData.ClanIndexSort.LargestPeak); });

            _filter_row = UiTabs.CreateRow(pParent, "cn_clan_index_filter_row", pWidth);
            RowLabel(_filter_row, L("cn_clan_index_filter_label", "范围"));
            _filter_buttons[0] = UiTabs.Add(_filter_row, "cn_filter_all",
                L("cn_index_filter_all", "全部"), 1,
                delegate { SwitchFilter(ClanIndexData.ClanIndexFilter.All); });
            _filter_buttons[1] = UiTabs.Add(_filter_row, "cn_filter_live",
                L("cn_clan_index_filter_live", "只看存续"), 2,
                delegate { SwitchFilter(ClanIndexData.ClanIndexFilter.LiveOnly); });
            _filter_buttons[2] = UiTabs.Add(_filter_row, "cn_filter_extinct",
                L("cn_clan_index_filter_extinct", "只看绝嗣"), 3,
                delegate { SwitchFilter(ClanIndexData.ClanIndexFilter.ExtinctOnly); });
            _filter_buttons[3] = UiTabs.Add(_filter_row, "cn_filter_disbanded",
                L("cn_clan_index_filter_disbanded", "只看散族"), 4,
                delegate { SwitchFilter(ClanIndexData.ClanIndexFilter.DisbandedOnly); });
            _filter_buttons[4] = UiTabs.Add(_filter_row, "cn_filter_enforced",
                L("cn_clan_index_filter_enforced", "只看被并裁"), 5,
                delegate { SwitchFilter(ClanIndexData.ClanIndexFilter.EnforcedOnly); });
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

        private void SwitchSort(ClanIndexData.ClanIndexSort pSort)
        {
            _sort = pSort;
            SyncTabLooks();
            Render();
        }

        private void SwitchFilter(ClanIndexData.ClanIndexFilter pFilter)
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
            columns.MetricsRight = columns.SpanX - ColumnGap * 2f;

            float available = Mathf.Max(60f, columns.MetricsRight - NameX - ColumnGap * 2f);
            float unit = available / 3f;
            columns.FounderX = NameX;
            columns.FounderWidth = unit;
            columns.PeakX = NameX + unit + ColumnGap;
            columns.PeakWidth = unit;
            columns.EndX = columns.PeakX + unit + ColumnGap;
            columns.EndWidth = unit;
            return columns;
        }

        private void AddHeader(float pWidth)
        {
            RectTransform row = NewRow(pWidth, HeaderHeight, new Color(0f, 0f, 0f, 0.42f), null);
            Columns columns = Metrics(pWidth);

            Header(row, columns.FounderX, columns.FounderWidth,
                L("cn_clan_index_founder", "始祖"), TextAnchor.MiddleLeft);
            Header(row, columns.PeakX, columns.PeakWidth,
                L("cn_clan_index_peak", "峰值"), TextAnchor.MiddleLeft);
            Header(row, columns.EndX, columns.EndWidth,
                L("cn_clan_index_col_end", "亡因"), TextAnchor.MiddleLeft);
            Header(row, columns.SpanX, columns.SpanWidth,
                L("cn_clan_index_col_span", "起讫"), TextAnchor.MiddleRight);

            UiKit.Hairline(row, 0f, HeaderHeight - 1f, Mathf.Max(8f, pWidth - RightPad),
                new Color(1f, 0.84f, 0.42f, 0.45f));
        }

        private static void Header(RectTransform pRow, float pX, float pWidth, string pLabel,
                                   TextAnchor pAnchor)
        {
            Text text = Place(pRow, pLabel, UiPalette.ReaderNoteSize, pAnchor,
                UiPalette.ReaderMuted, pX, 0f, pWidth, HeaderHeight);
            text.name = "cn_clan_index_col";
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.raycastTarget = false;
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
            float status_width = Mathf.Clamp(
                UiTextFit.Estimate(status, UiPalette.ReaderNoteSize) + 6f, 48f,
                pWidth * StatusMaxShare);
            float status_x = Mathf.Max(NameX + 40f, pWidth - RightPad - status_width);
            float name_width = Mathf.Max(40f, status_x - NameX - 8f);

            Text name = Place(row,
                UiTextFit.Fit(pRow.name, string.Empty, name_width, UiPalette.ReaderTitleSize - 6),
                UiPalette.ReaderTitleSize - 6, TextAnchor.MiddleLeft,
                pRow.ended ? UiPalette.ReaderMuted : UiPalette.ReaderGold,
                NameX, NameY, name_width, NameHeight, UiFontRole.Title);
            name.name = "cn_clan_index_name";
            name.raycastTarget = false;

            Text status_text = Place(row,
                UiTextFit.Fit(status, string.Empty, status_width, UiPalette.ReaderNoteSize),
                UiPalette.ReaderNoteSize, TextAnchor.MiddleRight,
                pRow.ended ? UiPalette.ReaderMuted : UiPalette.ReaderGold,
                status_x, NameY, status_width, NameHeight);
            status_text.name = "cn_clan_index_status";
            status_text.raycastTarget = false;

            string founder = string.IsNullOrEmpty(pRow.founder)
                ? L("cn_clan_index_unrecorded", "未载")
                : pRow.founder;
            Metric(row, columns.FounderX, columns.FounderWidth,
                L("cn_clan_index_founder", "始祖"), founder, "—");
            Metric(row, columns.PeakX, columns.PeakWidth,
                L("cn_clan_index_peak", "峰值"),
                ClanIndexData.PeakText(pRow.peakSize), "—");
            Metric(row, columns.EndX, columns.EndWidth,
                L("cn_clan_index_col_end", "亡因"),
                pRow.ended ? ClanIndexData.EndKindText(pRow.endKind)
                    : L("cn_clan_index_live", "存续"), "—");

            Text span = Place(row,
                UiTextFit.Fit(pRow.span, string.Empty, columns.SpanWidth, UiPalette.ReaderNoteSize),
                UiPalette.ReaderNoteSize, TextAnchor.MiddleRight, UiPalette.ReaderMuted,
                columns.SpanX, LabelY, columns.SpanWidth, MetricBand);
            span.name = "cn_clan_index_span";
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
            if (_window == null || _window.Content == null) return;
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
            ClanArchiveWindow.Open(pClanId, _window.Content);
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

        /// <summary>一列两行：小标签在上、值在下，与往昔之国的 metrics 同构。</summary>
        private static void Metric(RectTransform pRow, float pX, float pWidth,
                                   string pLabel, string pValue, string pShort)
        {
            Text label = Place(pRow, pLabel, UiPalette.ReaderNoteSize,
                TextAnchor.MiddleLeft, UiPalette.ReaderMuted, pX, LabelY, pWidth, LabelHeight);
            label.name = "cn_clan_index_label";
            label.raycastTarget = false;

            Text value = Place(pRow,
                UiTextFit.Fit(pValue, pShort, pWidth, UiPalette.ReaderDetailSize),
                UiPalette.ReaderDetailSize, TextAnchor.MiddleLeft, UiPalette.ReaderText,
                pX, ValueY, pWidth, ValueHeight);
            value.name = "cn_clan_index_value";
            value.raycastTarget = false;
        }

        private void AddEmpty(float pWidth, string pMessage)
        {
            RectTransform row = NewRow(pWidth, 90f, UiPalette.RowFaint, null);
            Text title = Place(row, pMessage,
                UiPalette.ReaderBodySize, TextAnchor.MiddleCenter, UiPalette.ReaderMuted,
                0f, 18f, pWidth, 28f, UiFontRole.Title);
            title.name = "cn_clan_index_empty_title";
            title.raycastTarget = false;
        }

        /// <summary>列表尾：口径注一行。峰值是年度巡检观测上限，起讫详见行内。</summary>
        private void AddFooter(float pWidth)
        {
            RectTransform row = NewRow(pWidth, FooterHeight, UiPalette.Row, null);
            UiKit.Hairline(row, 0f, 0f, Mathf.Max(8f, pWidth - RightPad), UiPalette.Rule);

            Text caption = Place(row,
                L("cn_clan_index_footer", "峰值是年度巡检的观测上限；起年带「始见」表示立族年未载"),
                UiPalette.ReaderNoteSize, TextAnchor.MiddleLeft, UiPalette.ReaderMuted,
                8f, 0f, Mathf.Max(80f, pWidth - RightPad - 8f), FooterHeight);
            caption.name = "cn_clan_index_footer_text";
            caption.raycastTarget = false;
        }

        private RectTransform NewRow(float pWidth, float pHeight, Color pColor,
                                     UnityEngine.Events.UnityAction pOnClick)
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
