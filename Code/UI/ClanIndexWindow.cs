using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.diagnostics;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 「往昔氏族」独立宽窗（UI 3.4 口径 A：UiWindow.OpenReader + 双行检索工具带）。
    ///
    /// 由原版 <c>list_clans</c> 左侧纯启动页签直接打开，不再建窄小窗。
    /// 支持按族名、姓氏、始祖、本宗、家风与门第实时检索，可切换「含今存 / 仅存续 / 仅往昔」
    /// 及亡因筛选，每张氏族卡标出源流缘由与门第家风，并可直达氏族档案、世系图与宗谱。
    /// </summary>
    internal sealed class ClanIndexWindow : IndexWindowBase
    {
        private const float CardRowHeight = 96f;
        private const float CardLineageY = 33f;
        private const float CardLineageH = 19f;
        private const float CardLabelY = 54f;
        private const float CardValueY = 71f;
        private const float ActionSlotWidth = 158f;
        private const float ActionBreakpoint = 680f;

        private static ClanIndexWindow _instance;

        private static ClanIndexData.ClanIndexSort _sort = ClanIndexData.ClanIndexSort.Catalog;
        private static ClanIndexData.ClanIndexScope _scope = ClanIndexData.ClanIndexScope.All;
        private static ClanIndexData.ClanIndexFilter _filter = ClanIndexData.ClanIndexFilter.All;

        private UiToolbar.SegmentedGroup _sortGroup;
        private UiToolbar.SegmentedGroup _scopeGroup;
        private UiToolbar.SegmentedGroup _filterGroup;
        private InputField _searchInput;
        private UiToolbar.StoneButton _clearSearchBtn;
        private Text _countText;
        private string _query = string.Empty;
        private List<ClanIndexData.Row> _rows = new List<ClanIndexData.Row>();

        protected override string Prefix { get { return "cn_clan_index"; } }
        protected override string TitleKey { get { return "cn_clan_index_title"; } }
        protected override string TitleFallback { get { return "往昔氏族"; } }
        protected override string SubKey { get { return "cn_clan_index_sub"; } }
        protected override string SubFallback { get { return "族亡而谱存"; } }
        protected override string CountKey { get { return "cn_clan_index_count"; } }
        protected override string CountFallback { get { return "{0} 个档案"; } }
        protected override string NoteKey { get { return "cn_clan_index_note"; } }
        protected override string NoteFallback { get { return "可按族名/姓氏/始祖/家风检索；点击条目查看氏族档案。"; } }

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

            UiWindow window = UiWindow.OpenReader(pAnchor, PlaqueStyle.Index,
                L("cn_clan_index_title", "往昔氏族"),
                DesignWidth, DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            ClanIndexWindow shell = window.gameObject.AddComponent<ClanIndexWindow>();
            shell.Window = window;
            _instance = shell;

            shell.BuildShell();
            shell.Render();
        }

        internal static void Close()
        {
            ClanIndexWindow shell = _instance;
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
            const float capW = 30f;

            string[] sortLabels =
            {
                L("cn_clan_index_sort_catalog", "编目"),
                L("cn_clan_index_sort_longest", "存续最久"),
                L("cn_index_sort_peak", "峰值最大")
            };
            string[] scopeLabels =
            {
                L("cn_clan_index_scope_all", "含今存"),
                L("cn_clan_index_scope_live", "仅存续"),
                L("cn_clan_index_scope_past", "仅往昔")
            };
            string[] filterLabels =
            {
                L("cn_index_filter_all", "全部"),
                L("cn_clan_index_end_extinct", "绝嗣"),
                L("cn_clan_index_end_other", "散族"),
                L("cn_clan_index_filter_enforced_short", "被并裁")
            };

            _sortGroup = UiToolbar.CreateSegmented(pToolbar, "cn_clan_sort_seg", sortLabels,
                (int)_sort, delegate(int pIndex) { SwitchSort((ClanIndexData.ClanIndexSort)pIndex); },
                0f, 0f, segFont, segPad);
            _scopeGroup = UiToolbar.CreateSegmented(pToolbar, "cn_clan_scope_seg", scopeLabels,
                (int)_scope, delegate(int pIndex) { SwitchScope((ClanIndexData.ClanIndexScope)pIndex); },
                0f, 0f, segFont, segPad);
            _filterGroup = UiToolbar.CreateSegmented(pToolbar, "cn_clan_filter_seg", filterLabels,
                FilterToSegment(_filter), delegate(int pIndex) { SwitchFilter(SegmentToFilter(pIndex)); },
                0f, 0f, segFont, segPad);

            string sortCaption = L("cn_index_sort_label", "排序");
            string scopeCaption = L("cn_clan_index_filter_label", "范围");
            string filterCaption = L("cn_clan_index_col_end", "亡因");

            // Row 1：排序 + 范围
            float row1Y = 6f;
            float row1H = _sortGroup.height;
            float x = padX;
            ToolbarLabel(pToolbar, sortCaption, x, row1Y, capW, row1H, 12);
            x += capW + 4f;
            _sortGroup.SetPosition(x, row1Y);
            x += _sortGroup.width + 10f;

            if (x + 12f + capW + 4f + _scopeGroup.width + padX <= pWidth)
            {
                UiToolbar.Separator(pToolbar, x, row1Y + (row1H - 18f) * 0.5f, 18f);
                x += 12f;
                ToolbarLabel(pToolbar, scopeCaption, x, row1Y, capW, row1H, 12);
                x += capW + 4f;
                _scopeGroup.SetPosition(x, row1Y);
            }
            else
            {
                row1Y += row1H + rowGap;
                ToolbarLabel(pToolbar, scopeCaption, padX, row1Y, capW, _scopeGroup.height, 12);
                _scopeGroup.SetPosition(padX + capW + 4f, row1Y);
            }

            // Row 2：关键词搜索框 + 亡因筛选 + 命中计数
            float row2Y = row1Y + row1H + rowGap;
            float row2H = _filterGroup.height;
            float searchW = narrow
                ? Mathf.Max(130f, pWidth - padX * 2f - 30f)
                : Mathf.Clamp(pWidth - padX * 2f - capW - 4f - _filterGroup.width - 104f - 28f, 160f, 290f);

            BuildSearchBox(pToolbar, padX, row2Y, searchW, row2H);
            float afterSearch = padX + searchW + 4f;
            _clearSearchBtn = UiToolbar.SquareButton(pToolbar, "cn_clan_search_clear", "×",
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
            GameObject box = new GameObject("cn_clan_search_box",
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
            text.name = "cn_clan_search_text";
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.raycastTarget = false;

            Text placeholder = Place(rect, L("cn_clan_search_hint", "搜族名 / 姓氏 / 始祖 / 本宗 / 家风…"),
                12, TextAnchor.MiddleLeft, UiPalette.SlabInkFaint, 8f, textY, textW, textH);
            placeholder.name = "cn_clan_search_placeholder";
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

        private static int FilterToSegment(ClanIndexData.ClanIndexFilter pFilter)
        {
            switch (pFilter)
            {
                case ClanIndexData.ClanIndexFilter.ExtinctOnly: return 1;
                case ClanIndexData.ClanIndexFilter.DisbandedOnly: return 2;
                case ClanIndexData.ClanIndexFilter.EnforcedOnly: return 3;
                default: return 0;
            }
        }

        private static ClanIndexData.ClanIndexFilter SegmentToFilter(int pIndex)
        {
            switch (pIndex)
            {
                case 1: return ClanIndexData.ClanIndexFilter.ExtinctOnly;
                case 2: return ClanIndexData.ClanIndexFilter.DisbandedOnly;
                case 3: return ClanIndexData.ClanIndexFilter.EnforcedOnly;
                default: return ClanIndexData.ClanIndexFilter.All;
            }
        }

        private void SwitchSort(ClanIndexData.ClanIndexSort pSort)
        {
            _sort = pSort;
            Render();
        }

        private void SwitchScope(ClanIndexData.ClanIndexScope pScope)
        {
            _scope = pScope;
            if (_scope == ClanIndexData.ClanIndexScope.LiveOnly)
                _filter = ClanIndexData.ClanIndexFilter.All;
            Render();
        }

        private void SwitchFilter(ClanIndexData.ClanIndexFilter pFilter)
        {
            _filter = pFilter;
            if (_filter != ClanIndexData.ClanIndexFilter.All && _scope == ClanIndexData.ClanIndexScope.LiveOnly)
                _scope = ClanIndexData.ClanIndexScope.PastOnly;
            Render();
        }

        protected override void SyncToolbar(int pCount)
        {
            if (_sortGroup != null) _sortGroup.SetSelected((int)_sort);
            if (_scopeGroup != null) _scopeGroup.SetSelected((int)_scope);
            if (_filterGroup != null) _filterGroup.SetSelected(FilterToSegment(_filter));
            if (_countText != null) _countText.text = string.Format(L(CountKey, CountFallback), pCount);
        }

        protected override int Gather()
        {
            _rows = ClanIndexData.Gather(_sort, _scope, _filter, _query);
            return _rows.Count;
        }

        protected override void NotePerf(long pStamp)
        {
            YearlyPerfDump.NoteUiClanIndex(pStamp);
        }

        // ------------------------------------------------------------ 列宽与行

        private struct Columns
        {
            internal bool ShowActions;
            internal float FounderX;
            internal float FounderWidth;
            internal float PeakX;
            internal float PeakWidth;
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
            columns.SpanWidth = Mathf.Min(150f, Mathf.Max(92f, innerWidth * 0.22f));
            columns.SpanX = columns.ContentRight - columns.SpanWidth;

            float metricsRight = columns.SpanX - ColumnGap * 1.5f;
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
            RectTransform row = NewRow(pWidth, HeaderHeight, UiPalette.SlabDeep, null);
            Columns columns = Metrics(pWidth);

            HeaderCell(row, columns.FounderX, columns.FounderWidth,
                L("cn_clan_index_founder", "始祖"), TextAnchor.MiddleLeft);
            HeaderCell(row, columns.PeakX, columns.PeakWidth,
                L("cn_clan_index_peak", "峰值"), TextAnchor.MiddleLeft);
            HeaderCell(row, columns.EndX, columns.EndWidth,
                L("cn_clan_index_col_end", "亡因"), TextAnchor.MiddleLeft);
            HeaderCell(row, columns.SpanX, columns.SpanWidth,
                L("cn_clan_index_col_span", "起讫"), TextAnchor.MiddleRight);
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

        private void AddRow(float pWidth, ClanIndexData.Row pRow, bool pEven)
        {
            long id = pRow.id;
            Color band = pEven ? UiPalette.SlabRowOdd : UiPalette.SlabRowEven;
            RectTransform row = NewRow(pWidth, CardRowHeight, band, delegate { OpenEntry(id); });

            // 左端 3px 氏族状态色标（存续/绝嗣/散族/被并裁）
            GameObject accent = new GameObject("cn_clan_row_accent", typeof(RectTransform), typeof(Image));
            accent.transform.SetParent(row, false);
            UiKit.TopLeft(accent.transform as RectTransform, 0f, 3f, 3f, CardRowHeight - 6f);
            Image accentImg = accent.GetComponent<Image>();
            accentImg.color = AccentColor(pRow);
            accentImg.raycastTarget = false;

            AddSurnamePlate(row, pRow.surname, pRow.ended);

            Columns columns = Metrics(pWidth);
            string status = pRow.status;
            float statusWidth = Mathf.Clamp(
                UiTextFit.Estimate(status, RowStatusFont) + 8f, 44f,
                (columns.ContentRight - NameX) * StatusMaxShare);
            float statusX = Mathf.Max(NameX + 40f, columns.ContentRight - statusWidth);

            bool hasTier = pRow.pedigreeTier > PedigreeTierCore.None && !string.IsNullOrEmpty(pRow.pedigreeName);
            string tierName = hasTier ? pRow.pedigreeName : string.Empty;
            float tierBadgeW = hasTier ? Mathf.Ceil(UiTextFit.Estimate(tierName, 11)) + 16f : 0f;

            const float minNameWidth = 64f;
            const float badgeGap = 6f;
            float maxNameAndBadges = Mathf.Max(40f, statusX - NameX - 8f);
            bool showTier = hasTier && maxNameAndBadges - tierBadgeW - badgeGap >= minNameWidth;
            float usedBadgesW = showTier ? tierBadgeW + badgeGap : 0f;

            bool showEthos = false;
            string ethosLabel = string.Empty;
            float ethosBadgeW = 0f;
            if (ClanEthosUi.HasEthos(pRow.ethos))
            {
                string fullEthos = ClanEthosUi.Name(pRow.ethos);
                float fullW = Mathf.Ceil(UiTextFit.Estimate(fullEthos, 11)) + 16f;
                if (maxNameAndBadges - usedBadgesW - fullW - badgeGap >= minNameWidth)
                {
                    showEthos = true;
                    ethosLabel = fullEthos;
                    ethosBadgeW = fullW;
                }
                else
                {
                    string shortEthos = ClanEthosUi.ShortName(pRow.ethos);
                    float shortW = Mathf.Ceil(UiTextFit.Estimate(shortEthos, 11)) + 16f;
                    if (maxNameAndBadges - usedBadgesW - shortW - badgeGap >= minNameWidth)
                    {
                        showEthos = true;
                        ethosLabel = shortEthos;
                        ethosBadgeW = shortW;
                    }
                }
                if (showEthos) usedBadgesW += ethosBadgeW + badgeGap;
            }

            float nameWidth = Mathf.Max(40f, maxNameAndBadges - usedBadgesW);
            string fittedName = UiTextFit.Fit(pRow.name, string.Empty, nameWidth, RowNameFont);
            Text name = Place(row, fittedName, RowNameFont, TextAnchor.MiddleLeft,
                pRow.ended ? UiPalette.SlabInk : UiPalette.SlabGold,
                NameX, NameY, nameWidth, NameHeight, UiFontRole.Title);
            name.name = Prefix + "_name";
            name.raycastTarget = false;

            float badgeCursor = NameX + Mathf.Min(nameWidth, Mathf.Ceil(UiTextFit.Estimate(fittedName, RowNameFont))) + badgeGap;
            if (showTier && badgeCursor + tierBadgeW <= statusX - 6f)
            {
                AddTierBadge(row, tierName, pRow.pedigreeTier, badgeCursor, NameY + 3f, tierBadgeW);
                badgeCursor += tierBadgeW + badgeGap;
            }
            if (showEthos && badgeCursor + ethosBadgeW <= statusX - 6f)
            {
                AddEthosBadge(row, ethosLabel, pRow.ethos, badgeCursor, NameY + 3f, ethosBadgeW);
            }

            Text statusText = Place(row,
                UiTextFit.Fit(status, string.Empty, statusWidth, RowStatusFont),
                RowStatusFont, TextAnchor.MiddleRight,
                pRow.ended ? EndColor(pRow) : UiPalette.SlabAlive,
                statusX, NameY + 3f, statusWidth, 21f);
            statusText.name = Prefix + "_status";
            statusText.raycastTarget = false;

            // 中排：源流 / 立族缘由 / 称帝 / 著书速览
            string lineageLine = BuildLineageLine(pRow);
            if (!string.IsNullOrEmpty(lineageLine))
            {
                float linW = Mathf.Max(60f, columns.ContentRight - NameX);
                Text lin = Place(row, UiTextFit.Truncate(lineageLine, linW, 12), 12,
                    TextAnchor.MiddleLeft,
                    !string.IsNullOrEmpty(pRow.parentClanName) ? UiPalette.BronzeHi : UiPalette.SlabInkMuted,
                    NameX, CardLineageY, linW, CardLineageH);
                lin.name = Prefix + "_lineage";
                lin.raycastTarget = false;
            }

            string tipDetail = BuildRowTip(pRow);
            if (!string.IsNullOrEmpty(tipDetail))
                UiRowTip.Attach(row.gameObject, pRow.name, tipDetail);

            // 下排指标带
            string founder = string.IsNullOrEmpty(pRow.founder)
                ? L("cn_clan_index_unrecorded", "未载")
                : pRow.founder;
            AddCardMetric(row, columns.FounderX, columns.FounderWidth,
                L("cn_clan_index_founder", "始祖"), founder, "—", UiPalette.SlabInk);
            AddCardMetric(row, columns.PeakX, columns.PeakWidth,
                L("cn_clan_index_peak", "峰值"), ClanIndexData.PeakText(pRow.peakSize), "—", UiPalette.SlabInk);
            AddCardMetric(row, columns.EndX, columns.EndWidth,
                L("cn_clan_index_col_end", "亡因"),
                pRow.ended ? ClanIndexData.EndKindText(pRow.endKind)
                    : L("cn_clan_index_live", "存续"),
                "—", EndColor(pRow));

            Text span = Place(row,
                UiTextFit.Fit(pRow.span, string.Empty, columns.SpanWidth, RowSpanFont),
                RowSpanFont, TextAnchor.MiddleRight, UiPalette.SlabInkMuted,
                columns.SpanX, CardLabelY + 8f, columns.SpanWidth, CardRowHeight - CardLabelY - 12f);
            span.name = Prefix + "_span";
            span.raycastTarget = false;

            if (columns.ShowActions)
                AddRowActions(row, columns.ActionX, pRow);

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

        private static string BuildLineageLine(ClanIndexData.Row pRow)
        {
            List<string> segs = new List<string>(4);
            if (!string.IsNullOrEmpty(pRow.parentClanName))
                segs.Add(string.Format(L("cn_clan_index_branch_from", "分自 {0}"), pRow.parentClanName));
            if (!string.IsNullOrEmpty(pRow.foundingCauseText))
                segs.Add(pRow.foundingCauseText);
            if (!string.IsNullOrEmpty(pRow.firstName))
                segs.Add(string.Format(L("cn_clan_index_former_name", "原名 {0}"), pRow.firstName));
            if (pRow.imperialReigns > 0)
                segs.Add(string.Format(L("cn_clan_index_imperial_brief", "出帝 {0} 世"), pRow.imperialReigns));
            if (pRow.booksAuthored > 0)
                segs.Add(string.Format(L("cn_clan_index_books_brief", "著书 {0} 卷"), pRow.booksAuthored));
            if (segs.Count == 0 && !string.IsNullOrEmpty(pRow.surname))
                segs.Add(string.Format(L("cn_clan_index_surname_brief", "族姓「{0}」"), pRow.surname));
            return string.Join("  ·  ", segs.ToArray());
        }

        private static string BuildRowTip(ClanIndexData.Row pRow)
        {
            List<string> lines = new List<string>(5);
            string founder = string.IsNullOrEmpty(pRow.founder)
                ? L("cn_clan_index_unrecorded", "未载")
                : pRow.founder;
            lines.Add(L("cn_clan_index_founder", "始祖") + "：" + founder
                + " · " + ClanIndexData.PeakText(pRow.peakSize)
                + " · " + pRow.status);
            string lineage = BuildLineageLine(pRow);
            if (!string.IsNullOrEmpty(lineage)) lines.Add(lineage);
            if (pRow.pedigreeTier > PedigreeTierCore.None && !string.IsNullOrEmpty(pRow.pedigreeName))
            {
                string ped = pRow.pedigreeYear >= 0
                    ? string.Format(L("cn_clan_index_pedigree_value", "{0} · 第 {1} 年"), pRow.pedigreeName, pRow.pedigreeYear)
                    : pRow.pedigreeName;
                lines.Add(L("cn_clan_stat_pedigree", "门第") + "：" + ped);
            }
            if (!string.IsNullOrEmpty(pRow.ethosName))
                lines.Add(ClanEthosUi.LabelText() + "：" + pRow.ethosName);
            lines.Add(pRow.span + " · " + (pRow.ended
                ? L("cn_clan_index_row_dead_tip", "已亡氏族 · 点击查看氏族档案")
                : L("cn_clan_index_row_live_tip", "在世氏族 · 点击打开氏族面板")));
            return string.Join("\n", lines.ToArray());
        }

        private void AddRowActions(RectTransform pRow, float pStartX, ClanIndexData.Row pRowData)
        {
            const float btnW = 48f;
            const float btnH = 26f;
            const float gap = 6f;
            float y = (CardRowHeight - btnH) * 0.5f;
            long id = pRowData.id;
            bool canLineage = pRowData.hasLiveClan || pRowData.hasLineageSnapshot;

            if (pRowData.hasLiveClan)
            {
                UiToolbar.CompactButton(pRow, "cn_clan_go_archive",
                    L("cn_clan_index_btn_archive", "档案"), pStartX, y,
                    delegate { OpenArchive(id); },
                    UiToolbar.ButtonTone.Gold, btnW, btnH, 12);

                UiToolbar.StoneButton linBtn = UiToolbar.CompactButton(pRow, "cn_clan_go_lineage",
                    L("cn_clan_index_btn_lineage", "世系"), pStartX + btnW + gap, y,
                    delegate { OpenLineage(id); },
                    UiToolbar.ButtonTone.Stone, btnW, btnH, 12);
                linBtn.SetInteractable(canLineage);

                UiToolbar.CompactButton(pRow, "cn_clan_go_history",
                    L("cn_chronicle_lineage", "宗谱"), pStartX + (btnW + gap) * 2f, y,
                    delegate { OpenHistory(id); },
                    UiToolbar.ButtonTone.Stone, btnW, btnH, 12);
                return;
            }

            float twoStart = pStartX + (btnW + gap);
            UiToolbar.CompactButton(pRow, "cn_clan_go_archive",
                L("cn_clan_index_btn_archive", "档案"), twoStart, y,
                delegate { OpenArchive(id); },
                UiToolbar.ButtonTone.Gold, btnW, btnH, 12);

            UiToolbar.StoneButton snapBtn = UiToolbar.CompactButton(pRow, "cn_clan_go_lineage",
                L("cn_clan_index_btn_lineage", "世系"), twoStart + btnW + gap, y,
                delegate { OpenLineage(id); },
                UiToolbar.ButtonTone.Stone, btnW, btnH, 12);
            snapBtn.SetInteractable(canLineage);
        }

        /// <summary>
        /// 点目录条目：还在世界的氏族直接定位到原版氏族页，已亡的开氏族档案窗。
        /// </summary>
        private void OpenEntry(long pClanId)
        {
            if (Window == null || Window.Content == null) return;
            Clan target = ClanIndexData.FindLiveClan(pClanId);
            if (target != null)
            {
                Close();
                SelectedMetas.selected_clan = target;
                ScrollWindow.showWindow("clan");
                return;
            }

            OpenArchive(pClanId);
        }

        private void OpenArchive(long pClanId)
        {
            if (Window == null || Window.Content == null) return;
            if (LineageLedger.FindClan(pClanId) == null) return;
            ClanArchiveWindow.Open(pClanId, Window.Content);
            Close();
        }

        private void OpenLineage(long pClanId)
        {
            if (Window == null || Window.Content == null) return;
            Clan live = ClanIndexData.FindLiveClan(pClanId);
            if (live != null)
            {
                ClanLineageWindow.Open(live, Window.Content, ShowActor);
                return;
            }

            ClanRecord record = LineageLedger.FindClan(pClanId);
            KinGraph graph = LineageLedger.Graph;
            if (record == null || record.founderId < 0L || graph == null || !graph.TryGet(record.founderId, out _))
            {
                WorldTip.showNowTop(L("cn_chronicle_no_founder", "始祖身份缺失，无法展开宗谱"), false);
                return;
            }

            ClanLineageWindow.OpenSnapshot(graph, record.founderId, null, record.founderId, Window.Content, ShowActor);
        }

        private void OpenHistory(long pClanId)
        {
            if (Window == null || Window.Content == null) return;
            Clan live = ClanIndexData.FindLiveClan(pClanId);
            if (live == null) return;
            ClanHistoryWindow.Open(live, Window.Content);
        }

        private static void ShowActor(long pActorId)
        {
            Actor actor = ClanLineageCanvas.Live(pActorId);
            if (actor == null || actor.data == null) return;
            SelectedUnit.clear();
            SelectedUnit.select(actor, true);
            ScrollWindow.showWindow("unit");
        }

        /// <summary>L-2 深凹族姓方牌：失载退「族」，不空板。</summary>
        private static void AddSurnamePlate(RectTransform pRow, string pSurname, bool pEnded)
        {
            RectTransform box = MakeRecessBox(pRow, "cn_clan_surname_plate",
                PlateX, (CardRowHeight - PlateSize) * 0.5f, PlateSize, PlateSize, true);

            char head = string.IsNullOrEmpty(pSurname) ? '族' : pSurname[0];
            Text text = Place(box, head.ToString(), 20, TextAnchor.MiddleCenter,
                pEnded ? UiPalette.SlabInkMuted : UiPalette.SlabGold,
                0f, (PlateSize - 30f) * 0.5f, PlateSize, 30f, UiFontRole.Title);
            text.raycastTarget = false;
        }

        private static void AddTierBadge(RectTransform pRow, string pLabel, int pTier,
                                         float pX, float pY, float pWidth)
        {
            const float h = 20f;
            RectTransform box = MakeRecessBox(pRow, "cn_clan_tier_badge", pX, pY, pWidth, h, true);
            Color accent = TierAccent(pTier);

            GameObject barGo = new GameObject("cn_tier_bar", typeof(RectTransform), typeof(Image));
            barGo.transform.SetParent(box, false);
            UiKit.TopLeft(barGo.transform as RectTransform, 1f, 1f, 3f, h - 2f);
            Image barImg = barGo.GetComponent<Image>();
            barImg.color = accent;
            barImg.raycastTarget = false;

            Text label = Place(box, pLabel, 11, TextAnchor.MiddleCenter, accent,
                5f, 1f, Mathf.Max(12f, pWidth - 7f), h - 2f);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.raycastTarget = false;
        }

        private static void AddEthosBadge(RectTransform pRow, string pLabel, string pEthosId,
                                          float pX, float pY, float pWidth)
        {
            const float h = 20f;
            RectTransform box = MakeRecessBox(pRow, "cn_clan_ethos_badge", pX, pY, pWidth, h, true);
            Color accent = ClanEthosUi.Accent(pEthosId);

            GameObject barGo = new GameObject("cn_ethos_bar", typeof(RectTransform), typeof(Image));
            barGo.transform.SetParent(box, false);
            UiKit.TopLeft(barGo.transform as RectTransform, 1f, 1f, 3f, h - 2f);
            Image barImg = barGo.GetComponent<Image>();
            barImg.color = accent;
            barImg.raycastTarget = false;

            Text label = Place(box, pLabel, 11, TextAnchor.MiddleCenter, accent,
                5f, 1f, Mathf.Max(12f, pWidth - 7f), h - 2f);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.raycastTarget = false;
        }

        private static Color AccentColor(ClanIndexData.Row pRow)
        {
            if (pRow == null) return UiPalette.BronzeDim;
            if (!pRow.ended) return UiPalette.SlabAlive;
            return EndColor(pRow);
        }

        private static Color EndColor(ClanIndexData.Row pRow)
        {
            if (pRow == null || !pRow.ended) return UiPalette.SlabAlive;
            if (pRow.endKind == ClanEndKind.Enforced) return UiPalette.MartialInk;
            if (pRow.endKind == ClanEndKind.Extinct) return UiPalette.SealInk;
            return UiPalette.BronzeHi;
        }

        internal static Color TierAccent(int pTier)
        {
            switch (pTier)
            {
                case PedigreeTierCore.Imperial: return UiPalette.SlabGold;
                case PedigreeTierCore.Royal: return ClanTierColor.Royal;
                case PedigreeTierCore.Minister: return ClanTierColor.Major;
                case PedigreeTierCore.Noted: return ClanTierColor.Minor;
                default: return UiPalette.SlabInkMuted;
            }
        }

        internal static string TierLabel(int pTier)
        {
            switch (pTier)
            {
                case PedigreeTierCore.Humble: return L("clan_trait_cn_tier_humble", "微族");
                case PedigreeTierCore.Noted: return L("clan_trait_cn_tier_noted", "望族");
                case PedigreeTierCore.Minister: return L("clan_trait_cn_tier_minister", "卿族");
                case PedigreeTierCore.Royal: return L("clan_trait_cn_tier_royal", "天潢贵胄");
                case PedigreeTierCore.Imperial: return L("clan_trait_cn_tier_imperial", "帝室");
                default: return L("cn_pedigree_tier_none", "无门第");
            }
        }

        protected override void AddEmpty(float pWidth)
        {
            if (!string.IsNullOrWhiteSpace(_query))
            {
                AddEmptyNiche(pWidth,
                    L("cn_clan_search_empty", "未找到匹配的氏族"),
                    L("cn_clan_search_empty_body", "请更换关键词，或点击搜索框右侧 × 清除筛选条件。"));
                return;
            }
            bool readOnly = LineageLedger.ReadOnly;
            string title = readOnly
                ? L("cn_clan_index_readonly", "账本只读：本档的氏族档案未能载入，档案文件仍完整")
                : L("cn_clan_index_empty", "尚无氏族档案");
            string body = readOnly
                ? L("cn_clan_index_readonly_body", "为避免覆盖原有记录已切为只读，请确认模组版本后再载入。")
                : L("cn_clan_index_empty_body", "世界建族后，各氏族的始祖、峰值与终局将自动入录此处。");
            AddEmptyNiche(pWidth, title, body);
        }
    }
}
