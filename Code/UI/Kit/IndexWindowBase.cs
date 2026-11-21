using Chinese_Name.debug;
using Chinese_Name.diagnostics;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui.kit
{
    /// <summary>
    /// 「往昔某类」目录窗的共用骨架：阅读档宽窗（windowBig + Reader* 令牌 + 显式字体角色）
    /// 加「标题 / 副题 / 口径注 / 两行单选页签 / 细线 / 自绘列表」这套固定排版的唯一实现。
    ///
    /// 子类只声明自己的数据与列：<see cref="Gather"/> 取行、<see cref="RenderRows"/> 画行、
    /// <see cref="BuildTabs"/> 摆页签、<see cref="AddHeader"/> 定列标签；
    /// 窗壳、布局、空态、页脚与隔行底色都留在这里。两扇目录窗原先各抄一份，
    /// 靠文件头重复的注释维持同步（2026-11-21 审查 S7）。
    ///
    /// 定位一律走 <see cref="Place"/>（左上角、y 向下为正）。不要直接调 UiKit.TextAt：
    /// 它的 pY 是「向上为正」，与 TopLeft 相反，混用会把整行文本推到上一行去。
    /// </summary>
    internal abstract class IndexWindowBase : MonoBehaviour
    {
        protected const float DesignWidth = UiWindow.ReaderDesignWidth;
        protected const float DesignHeight = UiWindow.ReaderDesignHeight;
        protected const float PageInset = UiWindow.ReaderInset;
        protected const float Gap = 8f;
        protected const float HeadHeight = 40f;
        protected const float SubHeight = 22f;
        protected const float NoteHeight = 22f;
        protected const float FooterHeight = 32f;
        protected const float HeaderHeight = 32f;

        // 行：方牌 / 盾徽 44 居中，上排名称 + 状态，下排三列（标签 + 值），右端起讫。
        //
        // 高度是硬约束，不是审美参数：UiKit.Label 用 verticalOverflow=Truncate，
        // UGUI 的 TextGenerator 在 Truncate 下「连一行都放不下」时直接吐 0 行——
        // 文本框在、bounds 在、alpha=1，却一个顶点都不生成，看上去就是整列空白。
        // 每一格的矩形高都按行高取，谁也别手写一个比它更小的数。
        protected const float RowHeight = 80f;
        protected const float PlateSize = 44f;
        protected const float PlateX = 0f;
        protected const float NameX = 60f;
        protected const float NameY = 3f;
        protected const float NameHeight = 29f;
        protected const float LabelY = NameY + NameHeight - 1f;
        protected const float LabelHeight = 21f;
        protected const float ValueY = LabelY + LabelHeight - 1f;
        protected const float ValueHeight = 24f;

        /// <summary>「标签 + 值」两条行合起来的那条带，右端起讫与它同高。</summary>
        protected const float MetricBand = RowHeight - LabelY - 4f;
        protected const float ColumnGap = 8f;
        protected const float RightPad = 14f;
        protected const float StatusMaxShare = 0.32f;

        protected UiWindow Window;

        private ClanScrollList _scroll;
        private Transform _column;
        private Text _head;
        private Text _sub;
        private Text _note;
        private RectTransform _sortRow;
        private RectTransform _filterRow;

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

        /// <summary>列表尾的口径注（整句已组好；页脚只有这一行）。</summary>
        protected abstract string FooterText { get; }

        /// <summary>取本期要显示的条目并收进子类字段，返回条数。</summary>
        protected abstract int Gather();

        protected abstract void BuildTabs(RectTransform pSortRow, RectTransform pFilterRow);
        protected abstract void SyncTabs();
        protected abstract void AddHeader(float pWidth);
        protected abstract void RenderRows(float pWidth);
        protected abstract void AddEmpty(float pWidth);

        /// <summary>性能采样收尾：只有采集了数据的窗需要覆写。</summary>
        protected virtual void NotePerf(long pStamp) { }

        protected static string L(string pKey, string pFallback)
        {
            return UiKit.Localize(pKey, pFallback);
        }

        /// <summary>打开窗壳并画第一帧。子类在 <c>Open</c> 里建窗前调用。</summary>
        protected void BuildShell()
        {
            float width = Window.ContentWidth - PageInset * 2f;

            _head = Place(Window.Content, string.Empty, UiPalette.ReaderTitleSize,
                TextAnchor.UpperLeft, UiPalette.ReaderGold, PageInset, 0f, width, HeadHeight,
                UiFontRole.Title);
            _head.name = Prefix + "_head";

            _sub = Place(Window.Content, string.Empty, UiPalette.ReaderDetailSize,
                TextAnchor.UpperLeft, UiPalette.ReaderMuted, PageInset, 0f, width, SubHeight);
            _sub.name = Prefix + "_sub";

            _note = Place(Window.Content, L(NoteKey, NoteFallback),
                UiPalette.ReaderNoteSize, TextAnchor.UpperLeft, UiPalette.ReaderMuted,
                PageInset, 0f, width, NoteHeight);
            _note.name = Prefix + "_note";

            // 两行页签不进布局组，由 Layout 手动摆位；切换后只重跑 Render，不重建窗壳。
            _sortRow = UiTabs.CreateRow(Window.Content, Prefix + "_sort_row", width);
            _filterRow = UiTabs.CreateRow(Window.Content, Prefix + "_filter_row", width);
            BuildTabs(_sortRow, _filterRow);

            UiKit.Hairline(Window.Content, PageInset, 0f, width, UiPalette.Rule)
                .name = Prefix + "_rule";

            _scroll = ClanScrollList.Create(Window.Content, Window.Content, width, 0f, 0f,
                Prefix + "_window_scroll", 20f);
            _column = _scroll.content;
            _column.name = Prefix + "_column";
            Image sheet = _scroll.scroll.viewport.GetComponent<Image>();
            sheet.color = UiPalette.ReaderSheet;
        }

        /// <summary>行首小标签：与页签同基线，灰字，不吃点击。</summary>
        protected static void TabLabel(RectTransform pRow, string pText)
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
            SyncTabs();

            string title = L(TitleKey, TitleFallback);
            Window.SetTitle(title);
            _head.text = title;
            _sub.text = L(SubKey, SubFallback) + "  ·  "
                + string.Format(L(CountKey, CountFallback), count);

            Layout();

            UiKit.Clear(_column);
            float width = _scroll.ListWidth;
            if (count == 0)
            {
                AddEmpty(width);
            }
            else
            {
                // 表头与数据行同宽同列，列标签必须落在自己那一列上，不能进竖排布局组。
                AddHeader(width);
                RenderRows(width);
            }

            AddFooter(width);

            UiKit.ApplyFont(Window.Content);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            _scroll.ResetToTop();
        }

        private void Layout()
        {
            float width = Window.ContentWidth - PageInset * 2f;
            float y = 6f;

            UiKit.TopLeft(_head.rectTransform, PageInset, y, width, HeadHeight);
            y += HeadHeight;

            UiKit.TopLeft(_sub.rectTransform, PageInset, y, width, SubHeight);
            y += SubHeight;

            UiKit.TopLeft(_note.rectTransform, PageInset, y, width, NoteHeight);
            y += NoteHeight;

            UiKit.TopLeft(_sortRow, PageInset, y, width, UiPalette.TabRowHeight);
            y += UiPalette.TabRowHeight;

            UiKit.TopLeft(_filterRow, PageInset, y, width, UiPalette.TabRowHeight);
            y += UiPalette.TabRowHeight + Gap;

            UiKit.TopLeft(Window.Content.Find(Prefix + "_rule") as RectTransform,
                PageInset, y, width, UiPalette.LineHeight);
            y += Gap;

            UiKit.TopLeft(_scroll.transform as RectTransform, PageInset, y, width,
                Window.ContentHeight - y - 12f);
            _scroll.SetSource(Window.Content, y + 12f);
        }

        /// <summary>列表里的一行（可点）：表头、数据行、空态、页脚都从这一处建。</summary>
        protected RectTransform NewRow(float pWidth, float pHeight, Color pColor,
                                       UnityEngine.Events.UnityAction pOnClick)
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
                UiHover.Attach(background, pColor, UiPalette.TableHover);
            }

            return rect;
        }

        /// <summary>
        /// 左上角定位的文本，y 向下为正。
        /// 先按 0 建，再用 TopLeft 落位：UiKit.TextAt 的 pY 是「向上为正」，
        /// 直接传目标 y 会让整行文字跑到上一行去。
        /// </summary>
        protected static Text Place(Transform pParent, string pText, int pSize, TextAnchor pAnchor,
                                     Color pColor, float pX, float pY, float pWidth, float pHeight,
                                     UiFontRole pRole = UiFontRole.Body)
        {
            Text text = UiKit.TextAt(pParent, pText, pSize, pAnchor, pColor, 0f, 0f, pWidth, pHeight,
                pRole);
            UiKit.TopLeft(text.rectTransform, pX, pY, pWidth, pHeight);
            return text;
        }

        /// <summary>表头单元格：字号比正文小一号，长列名许溢出，不吃点击。</summary>
        protected void HeaderCell(RectTransform pRow, float pX, float pWidth, string pLabel,
                                  TextAnchor pAnchor)
        {
            Text text = Place(pRow, pLabel, UiPalette.ReaderNoteSize, pAnchor,
                UiPalette.ReaderMuted, pX, 0f, pWidth, HeaderHeight);
            text.name = Prefix + "_col";
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.raycastTarget = false;
        }

        /// <summary>一列两行：小标签在上、值在下。</summary>
        protected void AddMetric(RectTransform pRow, float pX, float pWidth,
                                 string pLabel, string pValue, string pShort)
        {
            Text label = Place(pRow, pLabel, UiPalette.ReaderNoteSize,
                TextAnchor.MiddleLeft, UiPalette.ReaderMuted, pX, LabelY, pWidth, LabelHeight);
            label.name = Prefix + "_label";
            label.raycastTarget = false;

            Text value = Place(pRow,
                UiTextFit.Fit(pValue, pShort, pWidth, UiPalette.ReaderDetailSize),
                UiPalette.ReaderDetailSize, TextAnchor.MiddleLeft, UiPalette.ReaderText,
                pX, ValueY, pWidth, ValueHeight);
            value.name = Prefix + "_value";
            value.raycastTarget = false;
        }

        /// <summary>列表尾：口径注一行（计数已在副题里，不重复第二处）。</summary>
        protected void AddFooter(float pWidth)
        {
            RectTransform row = NewRow(pWidth, FooterHeight, UiPalette.Row, null);
            UiKit.Hairline(row, 0f, 0f, Mathf.Max(8f, pWidth - RightPad), UiPalette.Rule);

            Text caption = Place(row, FooterText,
                UiPalette.ReaderNoteSize, TextAnchor.MiddleLeft, UiPalette.ReaderMuted,
                8f, 0f, Mathf.Max(80f, pWidth - RightPad - 8f), FooterHeight);
            caption.name = Prefix + "_footer_text";
            caption.raycastTarget = false;
        }

        private void Update()
        {
            if (Window == null) return;
            if (!LineageLedger.WorldReady) Window.Close();
        }
    }
}
