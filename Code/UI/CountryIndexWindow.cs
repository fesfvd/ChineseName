using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.lineage;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 「历朝档案 / 往昔之国」独立宽窗（UI 3.4 口径 A：UiWindow.OpenReader + 双行检索工具带）。
    ///
    /// 由原版 <c>list_kingdoms</c> 左侧纯启动页签直接打开，不再建窄小窗。
    /// 支持按任意朝代名、国号、国名、太祖/末君或前后朝名实时检索，可切换「含今存 / 仅往昔」，
    /// 每行显式标出朝次（第 X/N 朝）与前后朝承接脉络，并可直达该朝国史、锁定该朝的本纪与太庙。
    /// </summary>
    internal sealed class CountryIndexWindow : IndexWindowBase
    {
        private const float CardRowHeight = 96f;
        private const float CardLineageY = 33f;
        private const float CardLineageH = 19f;
        private const float CardLabelY = 54f;
        private const float CardValueY = 71f;
        private const float KingShare = 1.65f;
        private const float ActionSlotWidth = 158f;
        private const float ActionBreakpoint = 680f;

        private static CountryIndexWindow _instance;

        private static CountryReadModel.CountryIndexSort _sort = CountryReadModel.CountryIndexSort.RecentEnd;
        private static CountryReadModel.CountryIndexFilter _filter = CountryReadModel.CountryIndexFilter.All;
        private static bool _includeAlive = true;

        private UiToolbar.SegmentedGroup _sortGroup;
        private UiToolbar.SegmentedGroup _scopeGroup;
        private UiToolbar.SegmentedGroup _filterGroup;
        private InputField _searchInput;
        private UiToolbar.StoneButton _clearSearchBtn;
        private Text _countText;
        private string _query = string.Empty;
        private List<CountryReadModel.Row> _rows = new List<CountryReadModel.Row>();

        protected override string Prefix { get { return "cn_country_index"; } }
        protected override string TitleKey { get { return "cn_country_index_title"; } }
        protected override string TitleFallback { get { return "往昔之国"; } }
        protected override string SubKey { get { return "cn_country_index_sub"; } }
        protected override string SubFallback { get { return "国可亡，事可考"; } }
        protected override string CountKey { get { return "cn_country_index_count"; } }
        protected override string CountFallback { get { return "{0} 个档案"; } }
        protected override string NoteKey { get { return "cn_country_index_note_sort"; } }
        protected override string NoteFallback { get { return "可按任意朝号/国名/君主检索；点击条目查看该朝国史。"; } }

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

            UiWindow window = UiWindow.OpenReader(pAnchor, PlaqueStyle.Index,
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

        // ------------------------------------------------------------ 双行凹槽检索工具带

        protected override float BuildToolbar(RectTransform pToolbar, float pWidth)
        {
            bool narrow = pWidth < 680f;
            int segFont = narrow ? 12 : UiToolbar.DefaultFontSize;
            float segPad = narrow ? 10f : 16f;
            const float padX = 10f;
            const float rowGap = 6f;

            string[] sortLabels =
            {
                L("cn_index_sort_recent_end", "最近灭亡"),
                L("cn_country_index_sort_longest", "国祚最久"),
                L("cn_index_sort_peak", "峰值最大")
            };
            string[] scopeLabels =
            {
                L("cn_country_index_scope_all", "含今存"),
                L("cn_country_index_scope_past", "仅往昔")
            };
            string[] filterLabels =
            {
                L("cn_index_filter_all", "全部"),
                L("cn_country_index_filter_removed", "国除"),
                L("cn_country_index_filter_dynastyfall", "改朝"),
                L("cn_country_index_filter_usurped", "篡位")
            };

            _sortGroup = UiToolbar.CreateSegmented(pToolbar, "cn_country_sort_seg", sortLabels,
                (int)_sort, delegate(int pIndex) { SwitchSort((CountryReadModel.CountryIndexSort)pIndex); },
                0f, 0f, segFont, segPad);
            _scopeGroup = UiToolbar.CreateSegmented(pToolbar, "cn_country_scope_seg", scopeLabels,
                _includeAlive ? 0 : 1, delegate(int pIndex) { SwitchScope(pIndex == 0); },
                0f, 0f, segFont, segPad);
            _filterGroup = UiToolbar.CreateSegmented(pToolbar, "cn_country_filter_seg", filterLabels,
                (int)_filter, delegate(int pIndex) { SwitchFilter((CountryReadModel.CountryIndexFilter)pIndex); },
                0f, 0f, segFont, segPad);

            UiToolbar.StoneButton timelineBtn = UiToolbar.CompactButton(pToolbar, "cn_country_index_timeline",
                L("cn_world_timeline_title", "天下年表"), 0f, 0f,
                delegate { WorldTimelineWindow.Open(Window.Content); },
                UiToolbar.ButtonTone.Gold, 0f, UiToolbar.ButtonHeight, narrow ? 12 : 13);

            string sortCaption = L("cn_index_sort_label", "排序");
            string scopeCaption = L("cn_country_index_scope_label", "范围");
            string filterCaption = L("cn_country_index_filter_label", "终局");
            const float capW = 30f;

            // Row 1：排序 + 范围 + 天下年表
            float row1Y = 6f;
            float row1H = _sortGroup.height;
            float x = padX;
            ToolbarLabel(pToolbar, sortCaption, x, row1Y, capW, row1H, 12);
            x += capW + 4f;
            _sortGroup.SetPosition(x, row1Y);
            x += _sortGroup.width + 10f;

            float timelineX = pWidth - padX - timelineBtn.width;
            if (x + 12f + capW + 4f + _scopeGroup.width + 8f <= timelineX)
            {
                UiToolbar.Separator(pToolbar, x, row1Y + (row1H - 18f) * 0.5f, 18f);
                x += 12f;
                ToolbarLabel(pToolbar, scopeCaption, x, row1Y, capW, row1H, 12);
                x += capW + 4f;
                _scopeGroup.SetPosition(x, row1Y);
                timelineBtn.SetPosition(timelineX, row1Y);
            }
            else
            {
                timelineBtn.SetPosition(timelineX, row1Y);
                row1Y += row1H + rowGap;
                ToolbarLabel(pToolbar, scopeCaption, padX, row1Y, capW, _scopeGroup.height, 12);
                _scopeGroup.SetPosition(padX + capW + 4f, row1Y);
            }

            // Row 2：关键词搜索框 + 终局筛选 + 命中计数
            float row2Y = row1Y + row1H + rowGap;
            float row2H = _filterGroup.height;
            float searchW = narrow
                ? Mathf.Max(130f, pWidth - padX * 2f - 30f)
                : Mathf.Clamp(pWidth - padX * 2f - capW - 4f - _filterGroup.width - 104f - 28f, 160f, 290f);

            BuildSearchBox(pToolbar, padX, row2Y, searchW, row2H);
            float afterSearch = padX + searchW + 4f;
            _clearSearchBtn = UiToolbar.SquareButton(pToolbar, "cn_country_search_clear", "×",
                afterSearch, row2Y, ClearSearch, row2H);
            _clearSearchBtn.rect.gameObject.SetActive(false);

            float filterRowY = row2Y;
            float filterStartX = afterSearch + row2H + 8f;
            if (narrow || filterStartX + capW + 4f + _filterGroup.width + 8f > pWidth - padX)
            {
                filterRowY = row2Y + row2H + rowGap;
                ToolbarLabel(pToolbar, filterCaption, padX, filterRowY, capW, row2H, 12);
                _filterGroup.SetPosition(padX + capW + 4f, filterRowY);
                float rightStart = padX + capW + 4f + _filterGroup.width + 6f;
                float rightAvail = pWidth - padX - rightStart;
                if (rightAvail >= 48f)
                {
                    _countText = Place(pToolbar, string.Empty, 12, TextAnchor.MiddleRight,
                        UiPalette.SlabInkMuted, rightStart, filterRowY, rightAvail, row2H);
                    _countText.raycastTarget = false;
                }
            }
            else
            {
                UiToolbar.Separator(pToolbar, filterStartX - 2f, filterRowY + (row2H - 18f) * 0.5f, 18f);
                filterStartX += 10f;
                ToolbarLabel(pToolbar, filterCaption, filterStartX, filterRowY, capW, row2H, 12);
                _filterGroup.SetPosition(filterStartX + capW + 4f, filterRowY);
                float countStart = filterStartX + capW + 4f + _filterGroup.width + 8f;
                float countW = Mathf.Max(48f, pWidth - padX - countStart);
                _countText = Place(pToolbar, string.Empty, 12, TextAnchor.MiddleRight,
                    UiPalette.SlabInkMuted, countStart, filterRowY, countW, row2H);
                _countText.raycastTarget = false;
            }

            return filterRowY + row2H + 7f;
        }

        private void BuildSearchBox(RectTransform pToolbar, float pX, float pY, float pWidth, float pHeight)
        {
            GameObject box = new GameObject("cn_country_search_box",
                typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(InputField));
            box.transform.SetParent(pToolbar, false);
            RectTransform rect = box.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pWidth, pHeight);

            Image bg = box.GetComponent<Image>();
            bg.sprite = UiChrome.RecessWell(true);
            bg.type = Image.Type.Sliced;
            bg.color = Color.white;

            float textH = Mathf.Max(19f, pHeight - 4f);
            float textY = (pHeight - textH) * 0.5f;
            float textW = Mathf.Max(40f, pWidth - 16f);

            Text text = Place(rect, string.Empty, 13, TextAnchor.MiddleLeft,
                UiPalette.SlabInk, 8f, textY, textW, textH);
            text.name = "cn_country_search_text";
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.raycastTarget = false;

            Text placeholder = Place(rect, L("cn_country_search_hint", "搜国号 / 朝代 / 国名 / 君主…"),
                12, TextAnchor.MiddleLeft, UiPalette.SlabInkFaint, 8f, textY, textW, textH);
            placeholder.name = "cn_country_search_placeholder";
            placeholder.raycastTarget = false;

            _searchInput = box.GetComponent<InputField>();
            _searchInput.targetGraphic = bg;
            _searchInput.textComponent = text;
            _searchInput.placeholder = placeholder;
            _searchInput.lineType = InputField.LineType.SingleLine;
            _searchInput.characterLimit = 32;
            _searchInput.caretColor = UiPalette.SlabGold;
            _searchInput.selectionColor = new Color(0.75f, 0.58f, 0.28f, 0.30f);
            _searchInput.onValueChanged.AddListener(OnSearchChanged);
        }

        private void OnSearchChanged(string pValue)
        {
            _query = pValue ?? string.Empty;
            if (_clearSearchBtn != null && _clearSearchBtn.rect != null)
                _clearSearchBtn.rect.gameObject.SetActive(!string.IsNullOrEmpty(_query));
            Render();
        }

        private void ClearSearch()
        {
            if (_searchInput != null)
                _searchInput.text = string.Empty;
            else
                OnSearchChanged(string.Empty);
        }

        private void SwitchSort(CountryReadModel.CountryIndexSort pSort)
        {
            _sort = pSort;
            Render();
        }

        private void SwitchScope(bool pIncludeAlive)
        {
            _includeAlive = pIncludeAlive;
            Render();
        }

        private void SwitchFilter(CountryReadModel.CountryIndexFilter pFilter)
        {
            _filter = pFilter;
            Render();
        }

        protected override void SyncToolbar(int pCount)
        {
            if (_sortGroup != null) _sortGroup.SetSelected((int)_sort);
            if (_scopeGroup != null) _scopeGroup.SetSelected(_includeAlive ? 0 : 1);
            if (_filterGroup != null) _filterGroup.SetSelected((int)_filter);
            if (_countText != null) _countText.text = string.Format(L(CountKey, CountFallback), pCount);
        }

        protected override int Gather()
        {
            _rows = CountryReadModel.Gather(CountryReadAdapter.Capture(), _sort, _filter, _includeAlive, _query,
                L("cn_country_unnamed", "无名之国"));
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

        private void AddRow(float pWidth, CountryReadModel.Row pRow, bool pEven)
        {
            PolityView polity = pRow.polity;
            if (polity == null) return;

            long id = polity.kingdomId;
            int index = polity.index;
            Color band = pEven ? UiPalette.SlabRowOdd : UiPalette.SlabRowEven;
            RectTransform row = NewRow(pWidth, CardRowHeight, band,
                delegate { CountryHistoryWindow.OpenPolity(id, index, Window.Content); });

            // 左端 3px 政体状态色标（今存/改朝/被篡/国除）
            GameObject accent = new GameObject("cn_country_row_accent", typeof(RectTransform), typeof(Image));
            accent.transform.SetParent(row, false);
            UiKit.TopLeft(accent.transform as RectTransform, 0f, 3f, 3f, CardRowHeight - 6f);
            Image accentImg = accent.GetComponent<Image>();
            accentImg.color = AccentColor(pRow);
            accentImg.raycastTarget = false;

            // L-2 深凹盾徽槽（存续国用活盾徽，已亡国用死国盾徽）
            RectTransform bannerBox = MakeRecessBox(row, "cn_country_banner_slot",
                PlateX, (CardRowHeight - PlateSize) * 0.5f, PlateSize, PlateSize, true);
            Kingdom visual = CountryIndexData.BannerKingdom(id);
            CountryIndexData.AddBanner(bannerBox, visual, 2f, 2f, PlateSize - 4f);

            Columns columns = Metrics(pWidth);
            string status = CountryIndexData.Status(pRow);
            if (pRow.restorationActive)
                status = L("cn_country_restoration_active", "复国期") + " · " + status;
            float statusWidth = Mathf.Clamp(
                UiTextFit.Estimate(status, RowStatusFont) + 8f, 44f,
                (columns.ContentRight - NameX) * StatusMaxShare);
            float statusX = Mathf.Max(NameX + 40f, columns.ContentRight - statusWidth);

            // 朝次徽章（仅多朝国展示，如「第 5/5 朝」）
            string orderBadge = pRow.polityCount > 1
                ? string.Format(L("cn_country_index_dynasty_badge", "第 {0}/{1} 朝"), polity.index, pRow.polityCount)
                : string.Empty;
            float badgeW = string.IsNullOrEmpty(orderBadge)
                ? 0f
                : Mathf.Ceil(UiTextFit.Estimate(orderBadge, 11)) + 12f;

            string displayName = CountryIndexData.Name(polity);
            float maxNameW = Mathf.Max(40f, statusX - NameX - 8f - (badgeW > 0f ? badgeW + 6f : 0f));
            string fittedName = UiTextFit.Fit(displayName, string.Empty, maxNameW, RowNameFont);
            float actualNameW = Mathf.Min(maxNameW, Mathf.Ceil(UiTextFit.Estimate(fittedName, RowNameFont)) + 6f);

            Text name = Place(row, fittedName, RowNameFont, TextAnchor.MiddleLeft,
                pRow.isAlivePolity ? UiPalette.SlabGold : UiPalette.SlabInk,
                NameX, NameY, actualNameW, NameHeight, UiFontRole.Title);
            name.name = Prefix + "_name";
            name.raycastTarget = false;

            if (badgeW > 0f)
            {
                float bx = NameX + actualNameW + 4f;
                if (bx + badgeW <= statusX - 4f)
                {
                    RectTransform pill = MakeRecessBox(row, "cn_country_order_pill",
                        bx, NameY + 4f, badgeW, 19f, true);
                    Text pillTxt = Place(pill, orderBadge, 11, TextAnchor.MiddleCenter,
                        pRow.isAlivePolity ? UiPalette.SlabAlive : UiPalette.BronzeHi,
                        2f, 1f, badgeW - 4f, 17f);
                    pillTxt.raycastTarget = false;
                }
            }

            Text statusText = Place(row,
                UiTextFit.Fit(status, string.Empty, statusWidth, RowStatusFont),
                RowStatusFont, TextAnchor.MiddleRight,
                pRow.isAlivePolity ? UiPalette.SlabAlive
                    : (pRow.restorationActive || !polity.endedKnown ? UiPalette.SlabGold : UiPalette.SlabInkMuted),
                statusX, NameY + 3f, statusWidth, 21f);
            statusText.name = Prefix + "_status";
            statusText.raycastTarget = false;

            // 中排：前后朝承接脉络或国号/太祖速览
            string lineageLine = BuildLineageLine(pRow);
            if (!string.IsNullOrEmpty(lineageLine))
            {
                float linW = Mathf.Max(60f, columns.ContentRight - NameX);
                Text lin = Place(row, UiTextFit.Truncate(lineageLine, linW, 12), 12,
                    TextAnchor.MiddleLeft,
                    pRow.polityCount > 1 ? UiPalette.BronzeHi : UiPalette.SlabInkMuted,
                    NameX, CardLineageY, linW, CardLineageH);
                lin.name = Prefix + "_lineage";
                lin.raycastTarget = false;
            }

            string tipDetail = BuildRowTip(pRow, polity);
            if (!string.IsNullOrEmpty(tipDetail))
                UiRowTip.Attach(row.gameObject, displayName, tipDetail);

            // 下排指标带
            string age = CountryIndexData.Age(pRow);
            AddCardMetric(row, columns.AgeX, columns.AgeWidth,
                L("cn_country_index_col_age", "国祚"), age, "—", UiPalette.SlabInk);

            string kingLabel = pRow.isAlivePolity
                ? L("cn_country_index_col_king_alive", "今君")
                : L("cn_country_index_col_king", "末君");
            string king = CountryIndexData.LastKing(polity);
            AddCardMetric(row, columns.KingX, columns.KingWidth, kingLabel, king, "—", UiPalette.SlabInk);

            string endKind = CountryIndexData.EndKind(pRow);
            AddCardMetric(row, columns.EndX, columns.EndWidth,
                L("cn_country_index_col_end", "终局"), endKind, "—", EndColor(pRow));

            bool preferShort = pWidth < 560f;
            string longSpan = CountryIndexData.Span(pRow, false);
            string shortSpan = CountryIndexData.Span(pRow, true);
            Text span = Place(row,
                UiTextFit.Fit(preferShort ? shortSpan : longSpan, shortSpan, columns.SpanWidth, RowSpanFont),
                RowSpanFont, TextAnchor.MiddleRight, UiPalette.SlabInkMuted,
                columns.SpanX, CardLabelY + 8f, columns.SpanWidth, CardRowHeight - CardLabelY - 12f);
            span.name = Prefix + "_span";
            span.raycastTarget = false;

            if (columns.ShowActions)
                AddRowActions(row, columns.ActionX, id, index);

            UiKit.Hairline(row, 0f, CardRowHeight - 1f, pWidth, UiPalette.EdgeDark);
        }

        private void AddCardMetric(RectTransform pRow, float pX, float pWidth,
                                   string pLabel, string pValue, string pFallback, Color pValueColor)
        {
            Text label = Place(pRow, pLabel, RowLabelFont, TextAnchor.MiddleLeft,
                UiPalette.SlabInkFaint, pX, CardLabelY, pWidth, 16f);
            label.raycastTarget = false;

            string text = UiTextFit.Fit(pValue, pFallback, pWidth, RowValueFont);
            Text value = Place(pRow, text, RowValueFont, TextAnchor.MiddleLeft,
                pValueColor, pX, CardValueY, pWidth, 21f);
            value.raycastTarget = false;
        }

        private static string BuildLineageLine(CountryReadModel.Row pRow)
        {
            PolityView polity = pRow.polity;
            if (polity == null) return string.Empty;

            if (pRow.polityCount > 1)
            {
                List<string> segs = new List<string>(2);
                if (!string.IsNullOrEmpty(pRow.prevDynastyName))
                    segs.Add(string.Format(L("cn_country_chain_from", "承自 {0}"), pRow.prevDynastyName));
                else
                    segs.Add(L("cn_country_chain_first", "开国首朝"));

                if (!string.IsNullOrEmpty(pRow.nextDynastyName))
                {
                    string verb = polity.endKind == CountryEndKind.Usurped
                        ? L("cn_country_chain_usurped_to", "被篡入")
                        : L("cn_country_chain_to", "改朝入");
                    segs.Add("→  " + verb + " " + pRow.nextDynastyName);
                }
                else if (pRow.isAlivePolity)
                {
                    segs.Add("·  " + L("cn_country_chain_current", "现存本朝"));
                }
                return string.Join("   ", segs.ToArray());
            }

            List<string> info = new List<string>(2);
            if (!string.IsNullOrEmpty(polity.realm))
                info.Add(string.Format(L("cn_country_realm_brief", "国号「{0}」"), polity.realm));
            if (!string.IsNullOrEmpty(polity.founderName))
                info.Add(string.Format(L("cn_country_founder_brief", "太祖 {0}"), polity.founderName));
            return string.Join("  ·  ", info.ToArray());
        }

        private static string BuildRowTip(CountryReadModel.Row pRow, PolityView pPolity)
        {
            List<string> lines = new List<string>(4);
            string chain = BuildLineageLine(pRow);
            if (!string.IsNullOrEmpty(chain)) lines.Add(chain);

            if (!string.IsNullOrEmpty(pPolity.firstName) && pPolity.firstName != pPolity.name)
                lines.Add(string.Format(L("cn_country_tip_names", "国名沿革：{0} → {1}"), pPolity.firstName, pPolity.name));
            else if (!string.IsNullOrEmpty(pPolity.name))
                lines.Add(string.Format(L("cn_country_tip_name", "国名：{0}"), pPolity.name));

            string cause = CountryIndexData.EndCauseDetail(pPolity);
            if (!string.IsNullOrEmpty(cause)) lines.Add(cause);

            if (pRow.restorationActive)
            {
                lines.Add(pRow.restorationRemainingYears > 0
                    ? string.Format(L("cn_country_restoration_tip_years", "复国宣称期内 · 尚余 {0} 年"), pRow.restorationRemainingYears)
                    : L("cn_country_restoration_tip_active", "处于复国宣称期内"));
            }
            else if (pRow.restorationBlockedBySurvivor)
            {
                lines.Add(L("cn_country_restoration_tip_survivor", "同统已有存续中的复国政权"));
            }
            return string.Join("\n", lines.ToArray());
        }

        private void AddRowActions(RectTransform pRow, float pStartX, long pKingdomId, int pPolityIndex)
        {
            const float btnW = 48f;
            const float btnH = 26f;
            const float gap = 6f;
            float y = (CardRowHeight - btnH) * 0.5f;

            UiToolbar.CompactButton(pRow, "cn_country_go_history",
                L("cn_country_history_title", "国史"), pStartX, y,
                delegate { CountryHistoryWindow.OpenPolity(pKingdomId, pPolityIndex, Window.Content); },
                UiToolbar.ButtonTone.Gold, btnW, btnH, 12);
            UiToolbar.CompactButton(pRow, "cn_country_go_chronicle",
                L("cn_chronicle_title", "本纪"), pStartX + btnW + gap, y,
                delegate { ChronicleWindow.OpenHistory(pKingdomId, Window.Content, DynastyScope.Current, pPolityIndex); },
                UiToolbar.ButtonTone.Stone, btnW, btnH, 12);
            UiToolbar.CompactButton(pRow, "cn_country_go_temple",
                L("cn_temple_title", "太庙"), pStartX + (btnW + gap) * 2f, y,
                delegate { TempleHallWindow.Open(pKingdomId, Window.Content, pPolityIndex); },
                UiToolbar.ButtonTone.Stone, btnW, btnH, 12);
        }

        private static Color AccentColor(CountryReadModel.Row pRow)
        {
            if (pRow == null) return UiPalette.BronzeDim;
            if (pRow.isAlivePolity) return UiPalette.SlabAlive;
            return EndColor(pRow);
        }

        private static Color EndColor(CountryReadModel.Row pRow)
        {
            if (pRow != null && pRow.isAlivePolity) return UiPalette.SlabAlive;
            PolityView pPolity = pRow == null ? null : pRow.polity;
            if (pPolity == null || !pPolity.endedKnown) return UiPalette.SlabInkFaint;
            if (pPolity.endKind == CountryEndKind.Removed) return UiPalette.MartialInk;
            if (pPolity.endKind == CountryEndKind.DynastyFall) return UiPalette.BronzeHi;
            if (pPolity.endKind == CountryEndKind.Usurped) return UiPalette.SealInk;
            return UiPalette.SlabInk;
        }

        protected override void AddEmpty(float pWidth)
        {
            if (!string.IsNullOrWhiteSpace(_query))
            {
                AddEmptyNiche(pWidth,
                    L("cn_country_search_empty", "未找到匹配的国家或朝代"),
                    L("cn_country_search_empty_body", "请更换关键词，或点击搜索框右侧 × 清除筛选条件。"));
                return;
            }
            AddEmptyNiche(pWidth,
                L("cn_country_index_empty", "尚无国家档案"),
                L("cn_country_index_empty_body", "往昔之国会在账本留下记录后列于此处。"));
        }
    }
}
