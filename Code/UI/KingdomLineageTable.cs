using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui;

/// <summary>
/// 传承核查表格的共用画法：页签内嵌表与独立宽窗都走这一份行/列/配色，
/// 避免两处各写一套导致同一条记录在两扇窗里宽度或颜色不同。
/// </summary>
internal static class KingdomLineageTable
{
    internal const float RowHeight = 26f;
    internal const float HeaderHeight = 22f;
    internal const float FooterHeight = 22f;
    // 右列不再顶到裁切边：所有右对齐文本统一停在这里，给覆盖式滚动条留 10px 呼吸。
    internal const float RightTextPad = 10f;
    // 右列按内容上限收紧，把宽度让给帝系：承继最长「无共同祖先」5 字 = 40px；
    // 帝系要容下「庙号+谥号+（年号）+姓名」的完整前缀。
    // 在位列不写死：按表里最长的一条「N 年」现量（Metrics），年份涨到五位数时列自己变宽。
    internal const float RelationWidth = 42f;
    internal const float ReignPad = 4f;
    internal const float MinStyleWidth = 40f;
    // 「法统」列（宪法 10.10.1）：只设于独立宽窗，页面窄栏不设（10.10.3 把宽度让给帝系）。
    // 宽窗至少 40px，并按本表最长徽记扩宽；页签窄栏列宽为 0，法统事实改由整行悬停读出。
    internal const float WideLawWidth = 40f;
    private const float LawBadgeInset = 4f;
    private const float LawBadgeGap = 4f;
    internal const float IndexWidth = 12f;
    internal const float IconSize = 16f;
    internal const float IconSlot = 18f;
    internal const int PageFontSize = UiPalette.DetailSize;

    internal static readonly Color RowBandColor = UiPalette.TableRow;
    internal static readonly Color RowBandAltColor = UiPalette.TableRowAlt;
    internal static readonly Color HeaderBandColor = new Color(0f, 0f, 0f, 0.42f);
    internal static readonly Color HairLineColor = new Color(1f, 1f, 1f, 0.12f);

    /// <summary>一行各列的横坐标；表头与数据行必须同源，否则会出现经典错位。</summary>
    internal struct Columns
    {
        public float StyleX;
        public float StyleWidth;
        public float ReignX;
        public float ReignWidth;
        public float LawX;
        public float LawWidth;
        public float RelationX;
        public float RelationWidth;
    }

    internal static Color MarkerColor(LedgerRow pRow)
    {
        if (pRow == null) return ClanPanelUi.MutedColor;
        if (!pRow.recorded) return ClanPanelUi.MutedColor;
        if (pRow.isFirst) return ClanPanelUi.GoldColor;

        switch (pRow.degree)
        {
            case KinDegree.Direct: return ClanPanelUi.TextColor;
            case KinDegree.Sibling: return ClanPanelUi.TextColor;
            case KinDegree.Collateral: return new Color(1f, 0.62f, 0.40f, 1f);
            case KinDegree.Ancestor: return new Color(0.72f, 0.78f, 1f, 1f);
            case KinDegree.Unrelated: return ClanPanelUi.MutedColor;
            default: return ClanPanelUi.MutedColor;
        }
    }

    /// <summary>法统徽记的颜色：复辟金、篡位印色、摄政/幼主青灰，其余（补录/改朝）退回弱化色。</summary>
    internal static Color LawColor(LedgerRow pRow)
    {
        if (pRow == null) return ClanPanelUi.MutedColor;
        if (pRow.restored) return ClanPanelUi.GoldColor;
        if (AccessionKinds.IsUsurpation(pRow.accessionKind)) return UiPalette.Seal;
        if (pRow.accessionKind == AccessionKinds.Provisional
            || pRow.regentId > 0L || pRow.regentKind == RegentKinds.RecordedCounsel)
            return UiPalette.IdentityActing;
        return ClanPanelUi.MutedColor;
    }

    /// <summary>行首图标：开国王冠 / 复辟回环 / 断代改朝与异姓夺位用战火，同族内继空着。</summary>
    internal static string RowIcon(LedgerRow pRow)
    {
        if (pRow == null || !pRow.recorded) return null;
        if (pRow.isFirst) return "ui/Icons/iconKings";
        if (pRow.restored) return "ui/Icons/iconArrowBack";
        if (pRow.IsGap) return "ui/Icons/iconWar";
        if (pRow.degree == KinDegree.Unrelated && !pRow.sameClan) return "ui/Icons/iconWar";
        return null;
    }

    /// <summary>在位列：现任写「至今」；其余只写年数，避免窄列里折行。</summary>
    private static string ReignShort(LedgerRow pRow)
    {
        if (pRow == null) return string.Empty;
        if (!pRow.recorded) return "—";
        if (pRow.reigning) return "至今";
        int years = ChronicleText.ReignYears(pRow.year, pRow.reignUntil);
        if (years <= 0) return "失载";
        return years + " 年";
    }

    /// <summary>在位列的内容宽度：按这一段里最长的一条「N 年」现量，不按窗口比例猜。</summary>
    internal static float WidestReign(List<LedgerRow> pRows, float pFontSize)
    {
        float widest = 0f;
        if (pRows == null) return widest;
        for (int i = 0; i < pRows.Count; i++)
        {
            float width = UiTextFit.Estimate(ReignShort(pRows[i]), pFontSize);
            if (width > widest) widest = width;
        }
        return widest;
    }

    /// <summary>帝系按来源分色：有谥号（成王号）金，只有年号淡金，都没有留灰。</summary>
    private static Color StyleColor(LedgerRow pRow)
    {
        if (pRow == null) return ClanPanelUi.MutedColor;
        if (!string.IsNullOrEmpty(pRow.posthumous)) return ClanPanelUi.GoldColor;
        if (!string.IsNullOrEmpty(pRow.era) || !string.IsNullOrEmpty(pRow.temple))
            return new Color(0.88f, 0.80f, 0.58f, 1f);
        return ClanPanelUi.MutedColor;
    }

    /// <summary>往一列里逐行画表的写手；列宽与条纹序号都跟着实例走。</summary>
    internal sealed class Writer
    {
        private readonly Transform _column;
        private readonly float _width;
        private readonly bool _wide;
        private readonly int _fontSize;
        private readonly float _rowHeight;
        private readonly float _headerHeight;
        private readonly float _footerHeight;
        private readonly float _iconSize;
        private readonly float _iconSlot;
        private readonly float _indexWidth;
        private readonly float _rightPad;
        private readonly float _relationWidth;
        private readonly float _lawWidth;
        private readonly int _badgeFont;
        private readonly bool _showLaw;
        private readonly float _reignNeed;
        private int _rowIndex;

        /// <summary>
        /// 页签内嵌与独立宽窗共用行画法，只有字号与行高不同：
        /// 宽窗按阅读语义放大到 ReaderDetailSize，页签仍用 8 号紧凑表。
        /// </summary>
        internal Writer(Transform pColumn, float pWidth, bool pWide = false)
            : this(pColumn, pWidth, pWide, null)
        {
        }

        /// <summary>
        /// pRows 用来现量在位列；不传也安全，只是列宽只按表头「在位」量。
        /// </summary>
        internal Writer(Transform pColumn, float pWidth, bool pWide, List<LedgerRow> pRows)
        {
            _column = pColumn;
            _width = pWidth;
            _wide = pWide;
            _fontSize = pWide ? UiPalette.ReaderDetailSize : PageFontSize;
            _rowHeight = pWide ? 40f : RowHeight;
            _headerHeight = pWide ? 34f : HeaderHeight;
            _footerHeight = pWide ? 40f : FooterHeight;
            _iconSize = pWide ? 24f : IconSize;
            _iconSlot = pWide ? 30f : IconSlot;
            _indexWidth = pWide ? 20f : IndexWidth;
            _rightPad = pWide ? 14f : RightTextPad;
            _relationWidth = pWide ? 110f : RelationWidth;
            // 法统列只属于宽窗：页签窄栏把这一列整列让给帝系（宪法 10.10.1／10.10.3）。
            _showLaw = pWide;
            _badgeFont = Mathf.Max(12, _fontSize - 3);
            _lawWidth = Mathf.Max(WideLawWidth,
                UiTextFit.Estimate(UiKit.Localize("cn_ledger_header_law", "法统"), _fontSize) + LawBadgeGap);
            if (_showLaw && pRows != null)
            {
                foreach (LedgerRow row in pRows)
                {
                    if (row == null) continue;
                    _lawWidth = Mathf.Max(_lawWidth,
                        UiTextFit.Estimate(row.LawBadge, _badgeFont) + LawBadgeInset * 2f + LawBadgeGap);
                }
            }
            _reignNeed = Mathf.Max(
                UiTextFit.Estimate(UiKit.Localize("cn_ledger_header_reign", "在位"), _fontSize),
                WidestReign(pRows, _fontSize));
        }

        /// <summary>列宽的唯一计算入口；宽窗同步放大序号/图标/右列，避免文字挤在旧槽位。</summary>
        private Columns Metrics()
        {
            Columns columns = new Columns();
            columns.RelationWidth = Mathf.Min(_relationWidth, _width * 0.24f);
            columns.StyleX = _iconSlot + _indexWidth;

            // 在位列按内容给：四位数年份写成「9999 年」约 30px，五位数就要 34px 以上，
            // 按窗口比例给死宽会在长局里把「10000 年」顶进承继列。两道闸防它反噬帝系：
            // 不超过窗口 28%，且给帝系留足 MinStyleWidth。
            columns.LawWidth = _showLaw
                ? Mathf.Clamp(_lawWidth, 0f, Mathf.Max(0f, _width * 0.14f))
                : 0f;
            float ceiling = Mathf.Min(_width * 0.28f,
                _width - _rightPad - columns.RelationWidth
                - columns.StyleX - columns.LawWidth - MinStyleWidth - 4f);
            columns.ReignWidth = Mathf.Clamp(_reignNeed + ReignPad, 0f, Mathf.Max(0f, ceiling));
            columns.RelationX = _width - _rightPad - columns.RelationWidth;
            columns.ReignX = columns.RelationX - columns.ReignWidth;
            columns.LawX = columns.ReignX - columns.LawWidth;
            columns.StyleWidth = Mathf.Max(MinStyleWidth, columns.LawX - columns.StyleX - 4f);
            return columns;
        }

        internal float Width { get { return _width; } }

        internal void Header(string pName, string pRight)
        {
            RectTransform rect = NewRow(_headerHeight, _wide ? UiPalette.SlabBase : UiPalette.SlabRecess, null);
            Columns columns = Metrics();
            Color goldColor = UiPalette.SlabGold;
            Color mutedColor = UiPalette.SlabInkMuted;

            if (_wide) Line(rect, 0f, 0f, _width, UiPalette.LipTop);

            Text left = ClanPanelUi.AnchoredText(rect, pName, _fontSize, TextAnchor.MiddleLeft,
                goldColor, columns.StyleX, 0f, columns.StyleWidth, _headerHeight);
            left.horizontalOverflow = HorizontalWrapMode.Overflow;
            left.supportRichText = false;

            Text reign_head = ClanPanelUi.AnchoredText(rect,
                UiKit.Localize("cn_ledger_header_reign", "在位"), _fontSize, TextAnchor.MiddleRight,
                mutedColor, columns.ReignX, 0f, columns.ReignWidth, _headerHeight);
            reign_head.horizontalOverflow = HorizontalWrapMode.Overflow;
            reign_head.supportRichText = false;

            if (_showLaw)
            {
                Text law_head = ClanPanelUi.AnchoredText(rect,
                    UiKit.Localize("cn_ledger_header_law", "法统"), _fontSize, TextAnchor.MiddleCenter,
                    mutedColor, columns.LawX, 0f, columns.LawWidth, _headerHeight);
                law_head.horizontalOverflow = HorizontalWrapMode.Overflow;
                law_head.supportRichText = false;
            }

            Text right = ClanPanelUi.AnchoredText(rect, pRight, _fontSize, TextAnchor.MiddleRight,
                mutedColor, columns.RelationX, 0f, columns.RelationWidth, _headerHeight);
            right.horizontalOverflow = HorizontalWrapMode.Overflow;
            right.supportRichText = false;

            Line(rect, 0f, _headerHeight - 1f, _wide ? _width : Mathf.Max(8f, _width - _rightPad),
                _wide ? UiPalette.Bronze : UiPalette.Alpha(UiPalette.Bronze, 0.72f));
        }

        internal void Empty(string pText)
        {
            if (_wide)
            {
                UiCompactRow.EmptyRow(_column, _width, pText, 0f, 0f, 64f);
                return;
            }
            RectTransform empty = NewRow(_rowHeight, UiPalette.SlabRowOdd, null);
            Text label = ClanPanelUi.AnchoredText(empty, pText, _fontSize, TextAnchor.MiddleLeft,
                UiPalette.SlabInkMuted, _iconSlot, 0f, _width - _iconSlot - 4f, _rowHeight);
            label.supportRichText = false;
            label.raycastTarget = false;
        }

        /// <summary>全史视图的朝标题行：本朝/前朝 + 朝代名（姓＋国号，10.8.7）+ 起年。</summary>
        internal void DynastyRow(LedgerRow pRow)
        {
            RectTransform rect = NewRow(_rowHeight, UiPalette.SlabDeep, null);
            string label = (pRow.dynastyCurrent
                ? UiKit.Localize("cn_chronicle_dynasty_current", "本朝")
                : UiKit.Localize("cn_chronicle_dynasty_past", "前朝"))
                + " · " + pRow.DynastyLabel;
            if (pRow.dynastyStartYear > 0) label += "（第 " + pRow.dynastyStartYear + " 年起）";

            if (_wide)
            {
                Image bg = rect.GetComponent<Image>();
                if (bg != null)
                {
                    bg.sprite = UiChrome.RecessWell(true);
                    bg.type = Image.Type.Sliced;
                    bg.color = Color.white;
                }
            }
            else
            {
                Line(rect, 0f, _rowHeight - 1f, _width, UiPalette.BronzeDim);
            }

            GameObject stripe = new GameObject("cn_lineage_dynasty_stripe", typeof(RectTransform), typeof(Image));
            stripe.transform.SetParent(rect, false);
            UiKit.TopLeft(stripe.transform as RectTransform, 1f, 1f, _wide ? 3f : 2f, Mathf.Max(4f, _rowHeight - 2f));
            Image stripeImg = stripe.GetComponent<Image>();
            stripeImg.color = UiPalette.Bronze;
            stripeImg.raycastTarget = false;

            Text text = UiKit.AnchoredText(rect, label, _fontSize, TextAnchor.MiddleLeft,
                UiPalette.SlabGold,
                _wide ? 12f : _iconSlot, 0f, _width - (_wide ? 12f : _iconSlot) - _rightPad, _rowHeight,
                _wide ? UiFontRole.Title : UiFontRole.Body);
            text.supportRichText = false;
            text.raycastTarget = false;
        }

        /// <summary>
        /// 一行一任：图标 │ 序号 │ 帝系（庙号+谥号+年号+姓名）│ 法统（仅宽窗）│ 在位 │ 承继。
        /// 帝系恒为一行（宪法 10.10.3）；pOpenLineage 非空时该行可双击进宗谱
        /// （本纪、纪略页签与宽窗共用同一入口，D167）。
        /// </summary>
        internal void Row(LedgerRow pRow, Action<LedgerRow> pOpenLineage = null)
        {
            Color odd = UiPalette.SlabRowOdd;
            Color even = UiPalette.SlabRowEven;
            Color hover = UiPalette.SlabRowHover;
            Color band = _rowIndex % 2 == 0 ? odd : even;
            _rowIndex++;

            Columns columns = Metrics();
            // 帝系恒为一行（宪法 10.10.3）：前缀是「庙号／国号 + 谥 + （年号）」，宽度不够只截姓名并加省略号，
            // 不折行、不丢前缀。旧写法在未折行分支直接写姓名，庙号与年号就是这样凭空消失的。
            string style_value = UiTextFit.FitPrefix(pRow.StyleTitle, "　", pRow.KingText,
                columns.StyleWidth, _fontSize);
            RectTransform rect = NewRow(_rowHeight, band, null);

            Image row_background = rect.GetComponent<Image>();
            if (row_background != null)
            {
                row_background.raycastTarget = true;
                UiHover.Attach(row_background, band, hover);
                AttachStyleTip(row_background, pRow, pOpenLineage != null);
                if (pOpenLineage != null)
                {
                    Action<LedgerRow> open = pOpenLineage;
                    LedgerRow row_ref = pRow;
                    UiDoubleClick.Attach(row_background.gameObject, null, delegate { open(row_ref); });
                }
            }

            Line(rect, 0f, _rowHeight - 1f, _width, UiPalette.EdgeDark);

            string icon = RowIcon(pRow);
            if (!string.IsNullOrEmpty(icon))
            {
                Sprite sprite = SpriteTextureLoader.getSprite(icon);
                if (sprite != null)
                {
                    GameObject icon_object = new GameObject("cn_lineage_row_icon",
                        typeof(RectTransform), typeof(Image));
                    icon_object.transform.SetParent(rect, false);
                    RectTransform icon_rect = icon_object.GetComponent<RectTransform>();
                    UiKit.AnchorTopLeft(icon_rect);
                    icon_rect.anchoredPosition = new Vector2(4f, -(_rowHeight - _iconSize) * 0.5f);
                    icon_rect.sizeDelta = new Vector2(_iconSize, _iconSize);
                    Image icon_image = icon_object.GetComponent<Image>();
                    icon_image.sprite = sprite;
                    icon_image.preserveAspect = true;
                    icon_image.raycastTarget = false;
                }
            }

            Text index_text = ClanPanelUi.AnchoredText(rect, pRow.recorded && pRow.volume > 0 ? pRow.volume.ToString() : string.Empty,
                _fontSize, TextAnchor.MiddleCenter, UiPalette.SlabInkFaint,
                _iconSlot, 0f, _indexWidth, _rowHeight);
            index_text.supportRichText = false;
            index_text.raycastTarget = false;

            Text style_text = ClanPanelUi.AnchoredText(rect, style_value, _fontSize,
                TextAnchor.MiddleLeft,
                pRow.isFirst ? UiPalette.SlabGold : StyleColor(pRow),
                columns.StyleX, 0f, columns.StyleWidth, _rowHeight);
            style_text.horizontalOverflow = HorizontalWrapMode.Wrap;
            // 行高固定为一格：估算偏窄真的换了行时，第二行被裁掉，绝不压到下一任头上。
            style_text.verticalOverflow = VerticalWrapMode.Truncate;
            style_text.supportRichText = false;
            style_text.raycastTarget = false;

            // 法统徽记只写非常之君；文字不接射线，悬停落在行背景上，整行提示已含法统事实。
            if (_showLaw && !string.IsNullOrEmpty(pRow.LawBadge))
            {
                Color lawColor = LawColor(pRow);
                float badgeW = Mathf.Max(28f, columns.LawWidth - LawBadgeGap);
                float badgeH = Mathf.Max(22f, Mathf.Ceil((_fontSize - 2) * 1.45f));
                GameObject badgeGo = new GameObject("cn_lineage_law_badge", typeof(RectTransform), typeof(Image));
                badgeGo.transform.SetParent(rect, false);
                UiKit.TopLeft(badgeGo.transform as RectTransform, columns.LawX + (columns.LawWidth - badgeW) * 0.5f,
                    (_rowHeight - badgeH) * 0.5f, badgeW, badgeH);
                Image badgeBg = badgeGo.GetComponent<Image>();
                badgeBg.sprite = UiChrome.RecessWell(true);
                badgeBg.type = Image.Type.Sliced;
                badgeBg.color = Color.white;
                badgeBg.raycastTarget = false;

                GameObject frameGo = new GameObject("cn_lineage_law_frame", typeof(RectTransform), typeof(Image));
                frameGo.transform.SetParent(badgeGo.transform, false);
                UiKit.TopLeft(frameGo.transform as RectTransform, 0f, 0f, badgeW, badgeH);
                Image frameImg = frameGo.GetComponent<Image>();
                frameImg.sprite = UiChrome.HollowSealFrame();
                frameImg.type = Image.Type.Sliced;
                frameImg.color = UiPalette.Alpha(lawColor, 0.75f);
                frameImg.raycastTarget = false;

                float textH = Mathf.Max(badgeH - 2f, Mathf.Ceil(_badgeFont * 1.42f));
                Text law_text = UiKit.TextAt(badgeGo.transform, pRow.LawBadge, _badgeFont,
                    TextAnchor.MiddleCenter, lawColor, LawBadgeInset, (badgeH - textH) * 0.5f,
                    badgeW - LawBadgeInset * 2f, textH);
                law_text.horizontalOverflow = HorizontalWrapMode.Wrap;
                law_text.supportRichText = false;
                law_text.raycastTarget = false;
            }

            Text reign_text = ClanPanelUi.AnchoredText(rect, ReignShort(pRow), _fontSize,
                TextAnchor.MiddleRight, UiPalette.SlabInkMuted,
                columns.ReignX, 0f, columns.ReignWidth, _rowHeight);
            reign_text.horizontalOverflow = HorizontalWrapMode.Overflow;
            reign_text.supportRichText = false;
            reign_text.raycastTarget = false;

            string relation_value = UiTextFit.Fit(pRow.relation, pRow.relation,
                columns.RelationWidth, _fontSize);
            Text relation_text = ClanPanelUi.AnchoredText(rect, relation_value, _fontSize,
                TextAnchor.MiddleRight, MarkerColor(pRow),
                columns.RelationX, 0f, columns.RelationWidth, _rowHeight);
            relation_text.horizontalOverflow = HorizontalWrapMode.Wrap;
            relation_text.supportRichText = false;
            relation_text.raycastTarget = false;
        }

        /// <summary>段与段之间的分隔：9px 的空白带，中间一根 1px 细线。</summary>
        internal void Divider()
        {
            RectTransform rect = NewRow(9f, new Color(0f, 0f, 0f, 0f), null);
            Line(rect, _rightPad, 4f, Mathf.Max(8f, _width - _rightPad * 2f),
                UiPalette.Alpha(UiPalette.Bronze, 0.40f));
        }

        /// <summary>页脚行：左标签右数值，可点行靠整行 hover 与左侧细古铜标区分于静态概况行。</summary>
        internal void Footer(string pName, string pValue, Color pValueColor, UnityAction pOnClick)
        {
            bool clickable = pOnClick != null;
            Color baseColor = clickable ? UiPalette.SlabRowOdd : UiPalette.SlabRecess;
            RectTransform rect = NewRow(_footerHeight, baseColor, pOnClick);

            Line(rect, 0f, _footerHeight - 1f, _width, UiPalette.EdgeDark);
            if (clickable)
            {
                Image bg = rect.GetComponent<Image>();
                if (bg != null) UiHover.Attach(bg, baseColor, UiPalette.SlabRowHover);

                if (!_wide)
                {
                    bool accentGold = pValueColor == UiPalette.SlabGold || pValueColor == UiPalette.Gold;
                    UiKit.VLine(rect, 1f, 2f, Mathf.Max(4f, _footerHeight - 5f),
                        accentGold ? UiPalette.BronzeHi : UiPalette.Bronze);
                    UiKit.VLine(rect, 2f, 2f, Mathf.Max(4f, _footerHeight - 5f),
                        accentGold ? UiPalette.Bronze : UiPalette.BronzeDim);
                }
            }

            float usable = Mathf.Max(120f, _width - _rightPad);
            float half = Mathf.Max(60f, usable * 0.5f);
            float text_height = Mathf.Max(_footerHeight - 8f, Mathf.Ceil(_fontSize * 1.42f));
            float textY = -(_footerHeight - text_height) * 0.5f;

            Text name_text = ClanPanelUi.AnchoredText(rect, pName, _fontSize, TextAnchor.MiddleLeft,
                clickable ? UiPalette.SlabInkMuted : UiPalette.SlabInkFaint, 10f, textY, half - 10f, text_height);
            name_text.supportRichText = false;
            Text value_text = ClanPanelUi.AnchoredText(rect,
                UiTextFit.Fit(pValue, pValue, usable - half - 6f, _fontSize), _fontSize,
                TextAnchor.MiddleRight, pValueColor, half, textY, usable - half - 6f, text_height);
            value_text.supportRichText = false;

            if (!clickable) return;
            name_text.raycastTarget = false;
            value_text.raycastTarget = false;
        }

        private static void AttachStyleTip(Graphic pTarget, LedgerRow pRow, bool pLineageHint)
        {
            if (pTarget == null || pRow == null) return;

            string title = string.IsNullOrEmpty(pRow.Style) ? pRow.toName : pRow.Style;
            // 悬停先给法统事实（宪法 10.10.1），再给玩家叙述/关系；与「法统」列同一份来源。
            string description = pRow.LawFacts;
            if (!string.IsNullOrEmpty(pRow.narrative)) description += "\n" + pRow.narrative;
            else if (!string.IsNullOrEmpty(pRow.relation)) description += "\n" + pRow.relation + " · " + pRow.tier;
            else if (!string.IsNullOrEmpty(pRow.brief)) description += "\n" + pRow.brief;

            if (pLineageHint)
                description += "\n" + UiKit.Localize("cn_lineage_double_click", "双击展开宗谱");

            UiRowTip.Attach(pTarget.gameObject, title, description);
        }

        private RectTransform NewRow(float pHeight, Color pColor, UnityAction pOnClick)
        {
            GameObject row = new GameObject("cn_lineage_row", typeof(RectTransform), typeof(Image),
                typeof(LayoutElement));
            row.transform.SetParent(_column, false);

            RectTransform rect = row.GetComponent<RectTransform>();
            UiKit.AnchorTopLeft(rect);
            rect.sizeDelta = new Vector2(_width, pHeight);

            Image background = row.GetComponent<Image>();
            background.color = pColor;
            background.raycastTarget = pOnClick != null;

            if (pOnClick != null) UiHover.Attach(background, pColor);

            LayoutElement layout = row.GetComponent<LayoutElement>();
            layout.preferredWidth = _width;
            layout.preferredHeight = pHeight;
            layout.minHeight = pHeight;

            if (pOnClick == null) return rect;

            Button button = row.AddComponent<Button>();
            button.targetGraphic = background;
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(pOnClick);

            return rect;
        }

        private static void Line(Transform pParent, float pX, float pY, float pWidth, Color pColor)
        {
            GameObject line = new GameObject("cn_lineage_line", typeof(RectTransform), typeof(Image));
            line.transform.SetParent(pParent, false);

            RectTransform rect = line.GetComponent<RectTransform>();
            UiKit.AnchorTopLeft(rect);
            rect.anchoredPosition = new Vector2(pX, -pY);
            rect.sizeDelta = new Vector2(pWidth, 1f);

            Image image = line.GetComponent<Image>();
            image.color = pColor;
            image.raycastTarget = false;
        }
    }
}
