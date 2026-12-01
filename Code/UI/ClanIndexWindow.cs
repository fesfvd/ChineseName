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
    /// 「往昔氏族」的独立宽窗（UI 3.4 口径 A：UiWindow.OpenReader + 单行凹槽工具带）。
    ///
    /// 数据只读 <see cref="ClanIndexData"/>，保持「峰值（巡检上限）」单一语义，不与始祖闭包混写；
    /// 名称旁附克制门第最高档色标（源自 <see cref="PedigreeTierCore"/> 与 <see cref="ClanTierColor"/>）。
    /// </summary>
    internal sealed class ClanIndexWindow : IndexWindowBase
    {
        private static ClanIndexWindow _instance;

        private static ClanIndexData.ClanIndexSort _sort = ClanIndexData.ClanIndexSort.Catalog;
        private static ClanIndexData.ClanIndexFilter _filter = ClanIndexData.ClanIndexFilter.All;

        private UiToolbar.SegmentedGroup _sortGroup;
        private UiToolbar.SegmentedGroup _filterGroup;
        private Text _countText;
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

            UiWindow window = UiWindow.OpenReader(pAnchor,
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

        // ------------------------------------------------------------ 单行凹槽工具带（窄屏温和折两行）

        protected override float BuildToolbar(RectTransform pToolbar, float pWidth)
        {
            bool narrow = pWidth < 740f;
            int segFont = narrow ? 12 : UiToolbar.DefaultFontSize;
            float segPad = narrow ? 10f : 16f;

            string[] sortLabels =
            {
                L("cn_clan_index_sort_catalog", "编目"),
                L("cn_clan_index_sort_longest", "存续最久"),
                L("cn_index_sort_peak", "峰值最大")
            };
            string[] filterLabels =
            {
                L("cn_index_filter_all", "全部"),
                L("cn_clan_index_filter_live", "只看存续"),
                L("cn_clan_index_filter_extinct", "只看绝嗣"),
                L("cn_clan_index_filter_disbanded", "只看散族"),
                L("cn_clan_index_filter_enforced", "只看被并裁")
            };

            _sortGroup = UiToolbar.CreateSegmented(pToolbar, "cn_clan_sort_seg", sortLabels,
                (int)_sort, delegate(int pIndex) { SwitchSort((ClanIndexData.ClanIndexSort)pIndex); },
                0f, 0f, segFont, segPad);
            _filterGroup = UiToolbar.CreateSegmented(pToolbar, "cn_clan_filter_seg", filterLabels,
                (int)_filter, delegate(int pIndex) { SwitchFilter((ClanIndexData.ClanIndexFilter)pIndex); },
                0f, 0f, segFont, segPad);

            string sortCaption = L("cn_index_sort_label", "排序");
            string filterCaption = L("cn_clan_index_filter_label", "范围");
            float capW = 30f;
            float countW = 74f;
            float singleRowNeed = 10f + capW + 4f + _sortGroup.width + 10f + 2f + 10f
                + capW + 4f + _filterGroup.width + 12f + countW + 10f;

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

                float countX = Mathf.Max(x + _filterGroup.width + 8f, pWidth - 10f - countW);
                _countText = Place(pToolbar, string.Empty, 12, TextAnchor.MiddleRight,
                    UiPalette.SlabInkMuted, countX, rowY, Mathf.Max(40f, pWidth - 10f - countX), _sortGroup.height);
                _countText.raycastTarget = false;
                return UiToolbar.BarHeight;
            }

            const float row1Y = 6f;
            float row2Y = row1Y + _sortGroup.height + 6f;
            float totalH = row2Y + _filterGroup.height + 6f;

            ToolbarLabel(pToolbar, sortCaption, 10f, row1Y, capW, _sortGroup.height, 12);
            _sortGroup.SetPosition(10f + capW + 4f, row1Y);

            float rightStart = 10f + capW + 4f + _sortGroup.width + 8f;
            float rightAvail = pWidth - 10f - rightStart;
            if (rightAvail >= 48f)
            {
                _countText = Place(pToolbar, string.Empty, 12, TextAnchor.MiddleRight,
                    UiPalette.SlabInkMuted, rightStart, row1Y, rightAvail, _sortGroup.height);
                _countText.raycastTarget = false;
            }

            ToolbarLabel(pToolbar, filterCaption, 10f, row2Y, capW, _filterGroup.height, 12);
            _filterGroup.SetPosition(10f + capW + 4f, row2Y);
            return totalH;
        }

        private void SwitchSort(ClanIndexData.ClanIndexSort pSort)
        {
            _sort = pSort;
            Render();
        }

        private void SwitchFilter(ClanIndexData.ClanIndexFilter pFilter)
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
            _rows = ClanIndexData.Gather(_sort, _filter);
            return _rows.Count;
        }

        protected override void NotePerf(long pStamp)
        {
            YearlyPerfDump.NoteUiClanIndex(pStamp);
        }

        // ------------------------------------------------------------ 列宽与行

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
            RectTransform row = NewRow(pWidth, RowHeight, band, delegate { OpenEntry(id); });

            AddSurnamePlate(row, pRow.surname, pRow.ended);

            Columns columns = Metrics(pWidth);
            string status = pRow.status;
            float statusWidth = Mathf.Clamp(
                UiTextFit.Estimate(status, RowStatusFont) + 8f, 48f,
                pWidth * StatusMaxShare);
            float statusX = Mathf.Max(NameX + 40f, pWidth - RightPad - statusWidth);

            int tier;
            int tierYear;
            bool hasTier = LineageLedger.PedigreePeak(id, out tier, out tierYear) && tier > PedigreeTierCore.None;
            string tierName = hasTier ? TierLabel(tier) : string.Empty;
            float tierBadgeW = hasTier ? Mathf.Ceil(UiTextFit.Estimate(tierName, 11)) + 16f : 0f;

            const float minNameWidth = 64f;
            const float badgeGap = 6f;
            float maxNameAndBadges = Mathf.Max(40f, statusX - NameX - 8f);
            bool showTier = hasTier && maxNameAndBadges - tierBadgeW - badgeGap >= minNameWidth;
            float usedBadgesW = showTier ? tierBadgeW + badgeGap : 0f;

            // 家风小标：O(1) 直读 Row.ethos，无家风不画空标；严守族名 >= 64f 与不压 statusText。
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
                pRow.ended ? UiPalette.SlabInkMuted : UiPalette.SlabGold,
                NameX, NameY, nameWidth, NameHeight, UiFontRole.Title);
            name.name = Prefix + "_name";
            name.raycastTarget = false;

            float badgeCursor = NameX + Mathf.Min(nameWidth, Mathf.Ceil(UiTextFit.Estimate(fittedName, RowNameFont))) + badgeGap;
            if (showTier && badgeCursor + tierBadgeW <= statusX - 6f)
            {
                AddTierBadge(row, tierName, tier, badgeCursor, NameY + 3f, tierBadgeW);
                badgeCursor += tierBadgeW + badgeGap;
            }
            if (showEthos && badgeCursor + ethosBadgeW <= statusX - 6f)
            {
                AddEthosBadge(row, ethosLabel, pRow.ethos, badgeCursor, NameY + 3f, ethosBadgeW);
            }

            Text statusText = Place(row,
                UiTextFit.Fit(status, string.Empty, statusWidth, RowStatusFont),
                RowStatusFont, TextAnchor.MiddleRight,
                pRow.ended ? UiPalette.SlabInkMuted : UiPalette.SlabAlive,
                statusX, NameY + 3f, statusWidth, 21f);
            statusText.name = Prefix + "_status";
            statusText.raycastTarget = false;

            string founder = string.IsNullOrEmpty(pRow.founder)
                ? L("cn_clan_index_unrecorded", "未载")
                : pRow.founder;
            AddMetric(row, columns.FounderX, columns.FounderWidth,
                L("cn_clan_index_founder", "始祖"), founder, "—");
            // 严守纯「峰值（巡检上限）」单一语义，不与始祖闭包人数混写
            AddMetric(row, columns.PeakX, columns.PeakWidth,
                L("cn_clan_index_peak", "峰值"), ClanIndexData.PeakText(pRow.peakSize), "—");
            AddMetric(row, columns.EndX, columns.EndWidth,
                L("cn_clan_index_col_end", "亡因"),
                pRow.ended ? ClanIndexData.EndKindText(pRow.endKind)
                    : L("cn_clan_index_live", "存续"), "—");

            Text span = Place(row,
                UiTextFit.Fit(pRow.span, string.Empty, columns.SpanWidth, RowSpanFont),
                RowSpanFont, TextAnchor.MiddleRight, UiPalette.SlabInkMuted,
                columns.SpanX, LabelY + 8f, columns.SpanWidth, MetricBand - 8f);
            span.name = Prefix + "_span";
            span.raycastTarget = false;

            UiKit.Hairline(row, 0f, RowHeight - 1f, pWidth, UiPalette.EdgeDark);
        }

        /// <summary>
        /// 点目录条目：还在世界的氏族直接定位到原版氏族页，已亡的才开档案窗。
        /// 判定与大宗小宗图钉同源——以 World.clans 里有没有活对象为准。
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
            ClanArchiveWindow.Open(pClanId, Window.Content);
            Close();
        }

        /// <summary>L-2 深凹族姓方牌：失载退「族」，不空板。</summary>
        private static void AddSurnamePlate(RectTransform pRow, string pSurname, bool pEnded)
        {
            RectTransform box = MakeRecessBox(pRow, "cn_clan_surname_plate",
                PlateX, (RowHeight - PlateSize) * 0.5f, PlateSize, PlateSize, true);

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
