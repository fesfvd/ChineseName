using Chinese_Name.debug;
using Chinese_Name.diagnostics;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit
{
    /// <summary>
    /// 「往昔某类」目录宽窗的共用骨架（UI 3.4 净面石雕口径 A）：
    /// UiWindow.OpenReader（SlabWindowFrame + L-2 居中嵌匾）+ L-1 单行凹槽工具带
    /// + L-1 内凹列表井（固定表头、隔行净面石条、L-2 空态暗龛）+ 底部固定口径注条。
    ///
    /// 子类只声明自己的数据、工具带分段组与列宽：<see cref="Gather"/>、<see cref="BuildToolbar"/>、
    /// <see cref="SyncToolbar"/>、<see cref="AddHeader"/>、<see cref="RenderRows"/>、<see cref="AddEmpty"/>。
    /// 定位一律走 <see cref="Place"/>（左上角、y 向下为正），且强制高度 >= 字号 * 1.42 防 Truncate 零顶点。
    /// </summary>
    internal abstract class IndexWindowBase : MonoBehaviour
    {
        protected const float DesignWidth = UiWindow.ReaderDesignWidth;
        protected const float DesignHeight = UiWindow.ReaderDesignHeight;
        protected const float PageInset = 10f;
        protected const float SectionGap = 8f;
        protected const float WellPad = 4f;
        protected const float FooterHeight = 30f;
        protected const float HeaderHeight = 32f;

        // 行几何（硬约束：每格高度均 >= 字号 * 1.42，避免 UGUI Truncate 吐 0 顶点）：
        // 44×44 L-2 盾徽/族姓方牌居中，上排名称 + 徽标/状态，下排三列（标签 + 值），右端起讫。
        protected const float RowHeight = 82f;
        protected const float PlateSize = 44f;
        protected const float PlateX = 12f;
        protected const float NameX = 68f;
        protected const float NameY = 6f;
        protected const float NameHeight = 27f;
        protected const float LabelY = 35f;
        protected const float LabelHeight = 18f;
        protected const float ValueY = 53f;
        protected const float ValueHeight = 23f;

        /// <summary>「标签 + 值」两条行合起来的竖向带，右端起讫与它共用视觉基线。</summary>
        protected const float MetricBand = RowHeight - LabelY - 6f;
        protected const float ColumnGap = 8f;
        protected const float RightPad = 14f;
        protected const float StatusMaxShare = 0.34f;

        protected const int RowNameFont = 18;
        protected const int RowStatusFont = 13;
        protected const int RowLabelFont = 12;
        protected const int RowValueFont = 15;
        protected const int RowSpanFont = 13;
        protected const int HeaderFont = 12;

        protected UiWindow Window;

        private RectTransform _toolbar;
        private RectTransform _listWell;
        private ClanScrollList _scroll;
        private Transform _column;
        private RectTransform _footer;
        private Text _footerText;
        private float _toolbarHeight = UiToolbar.BarHeight;
        protected void SetToolbarHeight(float height) => _toolbarHeight = Mathf.Max(UiToolbar.BarHeight, height);
        private bool _hasRendered;

        /// <summary>对象名前缀，如 <c>cn_clan_index</c>：节点名与行对象名都从这里派生。</summary>
        protected abstract string Prefix { get; }

        protected abstract string TitleKey { get; }
        protected abstract string TitleFallback { get; }
        protected abstract string SubKey { get; }
        protected abstract string SubFallback { get; }
        protected abstract string CountKey { get; }
        protected abstract string CountFallback { get; }
        protected abstract string NoteKey { get; }
        protected abstract string NoteFallback { get; }

        /// <summary>列表底部的口径注（整句已组好）。</summary>
        protected abstract string FooterText { get; }

        /// <summary>取本期要显示的条目并收进子类字段，返回条数。</summary>
        protected abstract int Gather();

        /// <summary>在 L-1 凹槽工具带内排布排序/筛选分段组与紧凑操作钮，返回实际工具带高度。</summary>
        protected abstract float BuildToolbar(RectTransform pToolbar, float pWidth);

        /// <summary>同步工具带分段选中态与档案计数。</summary>
        protected abstract void SyncToolbar(int pCount);

        protected abstract void AddHeader(float pWidth);
        protected abstract void RenderRows(float pWidth);
        protected abstract void AddEmpty(float pWidth);

        /// <summary>性能采样收尾：只有采集了数据的窗需要覆写。</summary>
        protected virtual void NotePerf(long pStamp) { }

        /// <summary>首次呈现时可恢复列表位置；默认仍从列表顶部开始。</summary>
        protected virtual float InitialScrollPosition => 1f;

        /// <summary>供需要跨档案往返的目录保存当前列表位置。</summary>
        protected float ListScrollPosition => _scroll?.scroll == null ? 1f : _scroll.scroll.verticalNormalizedPosition;

        protected static string L(string pKey, string pFallback)
        {
            return UiKit.Localize(pKey, pFallback);
        }

        /// <summary>打开窗壳并构建骨架。子类在 <c>Open</c> 里建窗后调用。</summary>
        protected void BuildShell()
        {
            float width = Mathf.Max(200f, Window.ContentWidth - PageInset * 2f);

            _toolbar = UiToolbar.CreateBar(Window.Content, PageInset, 4f, width,
                UiToolbar.BarHeight, Prefix + "_toolbar");
            _toolbarHeight = Mathf.Max(UiToolbar.BarHeight, BuildToolbar(_toolbar, width));
            UiKit.TopLeft(_toolbar, PageInset, 4f, width, _toolbarHeight);

            _listWell = MakeRecessBox(Window.Content, Prefix + "_well",
                PageInset, 4f + _toolbarHeight + SectionGap, width, 160f, false);

            float scrollW = Mathf.Max(120f, width - WellPad * 2f);
            _scroll = ClanScrollList.Create(_listWell, _listWell, scrollW, WellPad * 2f, 0f,
                Prefix + "_window_scroll", 14f);
            _column = _scroll.content;
            _column.name = Prefix + "_column";
            Image sheet = _scroll.scroll.viewport.GetComponent<Image>();
            sheet.color = UiPalette.Transparent;

            BuildFooter(width);
        }

        private void BuildFooter(float pWidth)
        {
            GameObject go = new GameObject(Prefix + "_footer", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(Window.Content, false);
            _footer = go.transform as RectTransform;
            UiKit.TopLeft(_footer, PageInset, 0f, pWidth, FooterHeight);

            Image bg = go.GetComponent<Image>();
            bg.color = UiPalette.SlabBase;
            bg.raycastTarget = false;

            UiKit.Hairline(_footer, 0f, 0f, pWidth, UiPalette.EdgeDark);
            UiKit.Hairline(_footer, 0f, 1f, pWidth, UiPalette.LipRecessBottom);

            _footerText = Place(_footer, string.Empty, 12, TextAnchor.MiddleLeft,
                UiPalette.SlabInkFaint, 8f, 4f, Mathf.Max(60f, pWidth - 16f), 22f);
            _footerText.name = Prefix + "_footer_text";
            _footerText.raycastTarget = false;
        }

        protected void Render()
        {
            long stamp = YearlyPerfDump.Stamp();
            try
            {
                RenderCore();
            }
            finally
            {
                NotePerf(stamp);
            }
        }

        private void RenderCore()
        {
            if (Window == null || _column == null) return;

            int count = Gather();
            SyncToolbar(count);

            string title = L(TitleKey, TitleFallback);
            Window.SetTitle(title);
            Window.SetSubtitle(L(SubKey, SubFallback) + "  ·  "
                + string.Format(L(CountKey, CountFallback), count));

            Layout();

            if (_footerText != null)
            {
                float footerW = Mathf.Max(60f, _footer.sizeDelta.x - 16f);
                string footer = FooterText;
                if (footerW >= 540f)
                {
                    string note = L(NoteKey, NoteFallback);
                    if (!string.IsNullOrEmpty(note)) footer += "  ·  " + note;
                }
                _footerText.text = UiTextFit.Fit(footer, FooterText, footerW, 12);
            }

            UiKit.Clear(_column);
            float width = _scroll.ListWidth - 2f;
            if (count == 0)
            {
                AddEmpty(width);
            }
            else
            {
                AddHeader(width);
                RenderRows(width);
            }

            UiKit.ApplyFont(Window.Frame);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            if (!_hasRendered)
            {
                _scroll.scroll.verticalNormalizedPosition = Mathf.Clamp01(InitialScrollPosition);
                _hasRendered = true;
            }
            else
            {
                _scroll.ResetToTop();
            }
        }

        private void Layout()
        {
            float width = Mathf.Max(200f, Window.ContentWidth - PageInset * 2f);
            float y = 4f;

            UiKit.TopLeft(_toolbar, PageInset, y, width, _toolbarHeight);
            y += _toolbarHeight + SectionGap;

            float footerY = Mathf.Max(y + 100f, Window.ContentHeight - FooterHeight - 2f);
            float wellH = Mathf.Max(100f, footerY - y - 6f);

            UiKit.TopLeft(_listWell, PageInset, y, width, wellH);

            float scrollW = Mathf.Max(120f, width - WellPad * 2f);
            float scrollH = Mathf.Max(80f, wellH - WellPad * 2f);
            UiKit.TopLeft(_scroll.transform as RectTransform, WellPad, WellPad, scrollW, scrollH);
            _scroll.SetWidth(scrollW);
            _scroll.SetSource(_listWell, WellPad * 2f);

            UiKit.TopLeft(_footer, PageInset, footerY, width, FooterHeight);
            if (_footerText != null)
                UiKit.TopLeft(_footerText.rectTransform, 8f, 4f, Mathf.Max(60f, width - 16f), 22f);
        }

        /// <summary>工具带左侧极简标签（灰字、不吃点击）。</summary>
        protected static Text ToolbarLabel(Transform pParent, string pText, float pX, float pY, float pWidth,
                                           float pHeight = UiToolbar.SegmentTrackHeight, int pFontSize = 12)
        {
            Text label = Place(pParent, pText, pFontSize, TextAnchor.MiddleLeft,
                UiPalette.SlabInkFaint, pX, pY, pWidth, pHeight);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.raycastTarget = false;
            return label;
        }

        /// <summary>L-1 或 L-2 净面内凹石槽容器。</summary>
        protected static RectTransform MakeRecessBox(Transform pParent, string pName, float pX, float pY,
                                                     float pWidth, float pHeight, bool pDeep)
        {
            GameObject go = new GameObject(pName, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pParent, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pWidth, pHeight);

            Image img = go.GetComponent<Image>();
            img.sprite = UiChrome.RecessWell(pDeep);
            img.type = Image.Type.Sliced;
            img.color = Color.white;
            img.raycastTarget = false;
            return rect;
        }

        /// <summary>列表里的一行（可点）：表头、数据行、空态都从这一处建。</summary>
        protected RectTransform NewRow(float pWidth, float pHeight, Color pColor, UnityAction pOnClick)
        {
            GameObject go = new GameObject(Prefix + "_row", typeof(RectTransform),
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
                UiHover.Attach(background, pColor, UiPalette.SlabRowHover);
            }

            return rect;
        }

        /// <summary>
        /// 左上角定位的纯文本（y 向下为正），强制禁用富文本并兜底高度 >= 字号 * 1.42。
        /// </summary>
        protected static Text Place(Transform pParent, string pText, int pSize, TextAnchor pAnchor,
                                    Color pColor, float pX, float pY, float pWidth, float pHeight,
                                    UiFontRole pRole = UiFontRole.Body)
        {
            float safeH = Mathf.Max(pHeight, Mathf.Ceil(pSize * 1.42f));
            Text text = UiKit.TextAt(pParent, pText, pSize, pAnchor, pColor, 0f, 0f, pWidth, safeH, pRole);
            text.supportRichText = false;
            UiKit.TopLeft(text.rectTransform, pX, pY, pWidth, safeH);
            return text;
        }

        /// <summary>表头单元格：小号灰字，长列名允许溢出，不吃点击。</summary>
        protected void HeaderCell(RectTransform pRow, float pX, float pWidth, string pLabel, TextAnchor pAnchor)
        {
            Text text = Place(pRow, pLabel, HeaderFont, pAnchor,
                UiPalette.SlabInkFaint, pX, 0f, pWidth, HeaderHeight);
            text.name = Prefix + "_col";
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.raycastTarget = false;
        }

        /// <summary>一列两行：小标签在上、值在下（均为安全行高，绝不触发 Truncate 零顶点）。</summary>
        protected void AddMetric(RectTransform pRow, float pX, float pWidth,
                                 string pLabel, string pValue, string pShort, Color? pValueColor = null)
        {
            Text label = Place(pRow, pLabel, RowLabelFont,
                TextAnchor.MiddleLeft, UiPalette.SlabInkFaint, pX, LabelY, pWidth, LabelHeight);
            label.name = Prefix + "_label";
            label.raycastTarget = false;

            Text value = Place(pRow,
                UiTextFit.Fit(pValue, pShort, pWidth, RowValueFont),
                RowValueFont, TextAnchor.MiddleLeft, pValueColor ?? UiPalette.SlabInk,
                pX, ValueY, pWidth, ValueHeight);
            value.name = Prefix + "_value";
            value.raycastTarget = false;
        }

        /// <summary>L-2 深凹空态暗龛。</summary>
        protected void AddEmptyNiche(float pWidth, string pTitle, string pBody)
        {
            bool hasBody = !string.IsNullOrEmpty(pBody);
            float nicheH = hasBody ? 104f : 76f;
            RectTransform row = NewRow(pWidth, nicheH + 24f, UiPalette.Transparent, null);
            float pad = Mathf.Min(20f, Mathf.Max(8f, pWidth * 0.04f));
            float boxW = Mathf.Max(120f, pWidth - pad * 2f);
            RectTransform box = MakeRecessBox(row, Prefix + "_empty_niche", pad, 12f, boxW, nicheH, true);

            Text title = Place(box, pTitle, 17, TextAnchor.MiddleCenter, UiPalette.SlabInkMuted,
                12f, hasBody ? 18f : 24f, boxW - 24f, 26f, UiFontRole.Title);
            title.name = Prefix + "_empty_title";
            title.raycastTarget = false;

            if (hasBody)
            {
                Text body = Place(box, pBody, 13, TextAnchor.UpperCenter, UiPalette.SlabInkFaint,
                    16f, 52f, boxW - 32f, 38f);
                body.name = Prefix + "_empty_body";
                body.raycastTarget = false;
            }
        }

        private void Update()
        {
            if (Window == null) return;
            if (!LineageLedger.WorldReady) Window.Close();
        }
    }
}
