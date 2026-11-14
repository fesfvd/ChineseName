using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 「世界全史」的独立宽窗（D142）。
    ///
    /// 入口在原版 <c>world_history</c> 历史窗的页脚（见 <see cref="WorldChronicleEntryPatch"/>）；
    /// 本窗只做阅读版式，数据与成文句子全部来自 <see cref="WorldChronicle"/>——
    /// 不在 UI 层筛事件、不另算排序、不另造文案。
    ///
    /// 版式与往昔之国、国史同一条做法：windowBig 原版框 + Reader* 暖色令牌；
    /// 头部给出年份范围、条数与收录口径，正文按年分节，条目可能较长，
    /// 所以全部行建完后按 <see cref="Text.preferredHeight"/> 回填实际行高，
    /// 不允许截断隐藏内容（截断等于把史书读成摘要）。
    /// </summary>
    internal sealed class WorldChronicleWindow : MonoBehaviour
    {
        private const float DesignWidth = UiWindow.ReaderDesignWidth;
        private const float DesignHeight = UiWindow.ReaderDesignHeight;
        private const float PageInset = UiWindow.ReaderInset;
        private const float ToolHeight = UiWindow.ReaderToolHeight;
        private const float Gap = 8f;
        private const float HeadHeight = 40f;
        private const float SubHeight = 22f;
        private const float NoteHeight = 22f;
        private const float SectionHeight = 34f;
        private const float EntryInset = 24f;
        private const float EntryPad = 8f;
        private const float EntryMinHeight = 30f;
        private const float EntryTextY = 4f;
        private const float ExportWidth = 80f;

        private static WorldChronicleWindow _instance;

        private readonly List<Text> _entryTexts = new List<Text>();
        private readonly List<RectTransform> _entryRows = new List<RectTransform>();

        private UiWindow _window;
        private ClanScrollList _scroll;
        private Transform _column;
        private Text _head;
        private Text _sub;
        private Text _note;
        private Button _export;
        private Text _exportLabel;

        internal static void Open(Transform pAnchor)
        {
            if (pAnchor == null) return;
            if (_instance != null) Close();

            UiWindow window = UiWindow.OpenCardDesign(pAnchor,
                L("cn_world_chronicle_title", "世界全史"),
                UiWindow.ReaderWidth(pAnchor, DesignWidth), DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            WorldChronicleWindow shell = window.gameObject.AddComponent<WorldChronicleWindow>();
            shell._window = window;
            _instance = shell;

            UiNativeReader.Apply(window);
            shell.Build();
            shell.Render();
        }

        internal static void Close()
        {
            WorldChronicleWindow shell = _instance;
            _instance = null;
            if (shell != null && shell._window != null) shell._window.Close();
        }

        private void Build()
        {
            float width = _window.ContentWidth - PageInset * 2f;

            _head = Place(_window.Content, string.Empty, UiPalette.ReaderTitleSize,
                TextAnchor.UpperLeft, UiPalette.ReaderGold, PageInset, 0f, width, HeadHeight,
                UiFontRole.Title);
            _head.name = "cn_world_chronicle_head";

            _sub = Place(_window.Content, string.Empty, UiPalette.ReaderDetailSize,
                TextAnchor.UpperLeft, UiPalette.ReaderMuted, PageInset, 0f, width, SubHeight);
            _sub.name = "cn_world_chronicle_sub";

            _note = Place(_window.Content,
                L("cn_world_chronicle_note", "只录立国、亡国、改朝、分裂与大战五事。"),
                UiPalette.ReaderNoteSize, TextAnchor.UpperLeft, UiPalette.ReaderMuted,
                PageInset, 0f, width, NoteHeight);
            _note.name = "cn_world_chronicle_note";

            _export = UiKit.Plate(_window.Content, "cn_world_chronicle_export_all",
                L("cn_country_export_all", "全部导出"), 0f, 0f, ExportWidth, ToolHeight,
                ExportAll, UiPalette.ReaderText, UiPalette.ReaderDetailSize);
            UiNativeReader.StyleButton(_export);
            _exportLabel = _export.GetComponentInChildren<Text>();

            UiKit.Hairline(_window.Content, PageInset, 0f, width, UiPalette.Rule)
                .name = "cn_world_chronicle_rule";

            _scroll = ClanScrollList.Create(_window.Content, _window.Content, width, 0f, 0f,
                "cn_world_chronicle_scroll", 20f);
            _column = _scroll.content;
            _column.name = "cn_world_chronicle_column";
            Image sheet = _scroll.scroll.viewport.GetComponent<Image>();
            sheet.color = UiPalette.ReaderSheet;
        }

        private void Render()
        {
            if (_window == null || _column == null) return;

            WorldChronicleBook book = WorldChronicle.Build();

            _window.SetTitle(L("cn_world_chronicle_title", "世界全史"));
            _head.text = RangeText(book);
            _sub.text = CountText(book);

            // 先补挂字体再排版：导出按钮的宽度按 preferredWidth 算，字体未挂时量出来是 0。
            UiKit.ApplyFont(_window.Content);
            Layout();

            UiKit.Clear(_column);
            _entryTexts.Clear();
            _entryRows.Clear();

            float width = _scroll.ListWidth;
            List<WorldChronicleSection> sections = book == null ? null : book.sections;
            bool empty = sections == null || sections.Count == 0 || book.IsEmpty;

            if (empty)
            {
                AddEmpty(width);
            }
            else
            {
                for (int i = 0; i < sections.Count; i++)
                {
                    WorldChronicleSection section = sections[i];
                    if (section == null) continue;
                    AddSection(width, section);
                    if (section.entries == null) continue;
                    for (int j = 0; j < section.entries.Count; j++)
                    {
                        WorldChronicleEntry entry = section.entries[j];
                        if (entry == null) continue;
                        AddEntry(width, entry);
                    }
                }
            }

            UiKit.ApplyFont(_window.Content);
            Canvas.ForceUpdateCanvases();
            MeasureEntries(width);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            _scroll.ResetToTop();
        }

        private void Layout()
        {
            float width = _window.ContentWidth - PageInset * 2f;
            float y = 6f;

            // 导出按钮靠右，占的是头部那一行，不压正文；宽度按文字算，长本地化也不会被切。
            float buttonWidth = _exportLabel == null
                ? ExportWidth
                : Mathf.Max(ExportWidth, Mathf.Ceil(_exportLabel.preferredWidth) + 24f);
            buttonWidth = Mathf.Min(buttonWidth, width * 0.4f);
            float headWidth = Mathf.Max(80f, width - buttonWidth - Gap * 2f);
            float buttonY = y + Mathf.Max(0f, (HeadHeight - ToolHeight) * 0.5f);

            UiKit.TopLeft(_export.transform as RectTransform,
                PageInset + width - buttonWidth, buttonY, buttonWidth, ToolHeight);
            if (_exportLabel != null)
                UiKit.TopLeft(_exportLabel.rectTransform, 6f, 2f, buttonWidth - 12f, ToolHeight - 4f);

            UiKit.TopLeft(_head.rectTransform, PageInset, y, headWidth, HeadHeight);
            y += HeadHeight;

            UiKit.TopLeft(_sub.rectTransform, PageInset, y, width, SubHeight);
            y += SubHeight;

            UiKit.TopLeft(_note.rectTransform, PageInset, y, width, NoteHeight);
            y += NoteHeight + Gap;

            UiKit.TopLeft(_window.Content.Find("cn_world_chronicle_rule") as RectTransform,
                PageInset, y, width, UiPalette.LineHeight);
            y += Gap;

            UiKit.TopLeft(_scroll.transform as RectTransform, PageInset, y, width,
                _window.ContentHeight - y - 12f);
            _scroll.SetSource(_window.Content, y + 12f);
        }

        // ------------------------------------------------------------ 行

        /// <summary>按年分节的节标题：只写汉字纪年，条目的先后由数据层定好。</summary>
        private void AddSection(float pWidth, WorldChronicleSection pSection)
        {
            RectTransform row = NewRow(pWidth, SectionHeight, new Color(0f, 0f, 0f, 0f));

            Text title = Place(row, pSection.title, UiPalette.ReaderBodySize,
                TextAnchor.MiddleLeft, UiPalette.ReaderGold, 0f, 0f, pWidth, SectionHeight,
                UiFontRole.Title);
            title.name = "cn_world_chronicle_section";
            title.raycastTarget = false;

            UiKit.Hairline(row, 0f, SectionHeight - UiPalette.LineHeight,
                Mathf.Max(8f, pWidth), UiPalette.RuleDim);
        }

        /// <summary>
        /// 一条史事：先按最小高度建，行高在 <see cref="MeasureEntries"/> 里用
        /// <see cref="Text.preferredHeight"/> 回填——条目长短差很大，估一个固定值必然截断。
        /// </summary>
        private void AddEntry(float pWidth, WorldChronicleEntry pEntry)
        {
            RectTransform row = NewRow(pWidth, EntryMinHeight, new Color(0f, 0f, 0f, 0f));

            Text text = Place(row, pEntry.text, UiPalette.ReaderBodySize,
                TextAnchor.UpperLeft, UiPalette.ReaderText, EntryInset, EntryTextY,
                Mathf.Max(40f, pWidth - EntryInset - 4f), EntryMinHeight - EntryPad);
            text.name = "cn_world_chronicle_entry_text";
            text.raycastTarget = false;

            _entryRows.Add(row);
            _entryTexts.Add(text);
        }

        private void AddEmpty(float pWidth)
        {
            RectTransform row = NewRow(pWidth, 90f, UiPalette.RowFaint);

            Text notice = Place(row,
                L("cn_world_chronicle_empty", WorldChronicle.EmptyNotice),
                UiPalette.ReaderBodySize, TextAnchor.MiddleCenter, UiPalette.ReaderMuted,
                0f, 0f, pWidth, 90f);
            notice.name = "cn_world_chronicle_empty";
            notice.raycastTarget = false;
        }

        /// <summary>
        /// 回填条目行高。UGUI 在 <c>Truncate</c> 下量不出被切掉的部分，
        /// 所以测量期间临时切到 <c>Overflow</c>，量完再切回，避免长条目被截。
        /// </summary>
        private void MeasureEntries(float pWidth)
        {
            float textWidth = Mathf.Max(40f, pWidth - EntryInset - 4f);
            float minTextHeight = UiPalette.ReaderBodySize * 1.4f;

            for (int i = 0; i < _entryTexts.Count; i++)
            {
                Text text = _entryTexts[i];
                RectTransform row = _entryRows[i];
                if (text == null || row == null) continue;

                text.verticalOverflow = VerticalWrapMode.Overflow;
                float height = Mathf.Ceil(text.preferredHeight);
                text.verticalOverflow = VerticalWrapMode.Truncate;
                if (height < minTextHeight) height = minTextHeight;

                float rowHeight = Mathf.Max(EntryMinHeight, height + EntryPad);
                UiKit.TopLeft(text.rectTransform, EntryInset, EntryTextY, textWidth, height);
                UiKit.TopLeft(row, 0f, 0f, pWidth, rowHeight);

                LayoutElement layout = row.GetComponent<LayoutElement>();
                if (layout != null) layout.preferredHeight = layout.minHeight = rowHeight;
            }
        }

        private RectTransform NewRow(float pWidth, float pHeight, Color pColor)
        {
            GameObject go = new GameObject("cn_world_chronicle_row", typeof(RectTransform),
                typeof(Image), typeof(LayoutElement));
            go.transform.SetParent(_column, false);

            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, 0f, 0f, pWidth, pHeight);

            Image background = go.GetComponent<Image>();
            background.color = pColor;
            background.raycastTarget = false;

            LayoutElement layout = go.GetComponent<LayoutElement>();
            layout.preferredWidth = pWidth;
            layout.preferredHeight = pHeight;
            layout.minHeight = pHeight;

            return rect;
        }

        private void ExportAll()
        {
            string root;
            int files;
            if (!ExportRun.ExportAll(out root, out files))
            {
                WorldTip.showNowTop(L("cn_country_export_failed", "导出失败，详见日志"), false);
                return;
            }

            WorldTip.showNowTop(L("cn_country_export_all_done", "已导出 ")
                + files + L("cn_country_export_files", " 个文件至 ") + root, false);
            Debug.Log("[CN_Lineage] 世界全史导出：" + files + " 个文件 → " + root);
        }

        /// <summary>头部范围：空书不写，只有一年时不写成「自X年至X年」。</summary>
        private static string RangeText(WorldChronicleBook pBook)
        {
            List<WorldChronicleSection> sections = pBook == null ? null : pBook.sections;
            if (sections == null || sections.Count == 0) return string.Empty;

            int first = sections[0].year;
            int last = sections[sections.Count - 1].year;
            if (first == last) return ChronicleText.YearLabel(first, 1);

            return string.Format(L("cn_world_chronicle_range", "自{0}至{1}"),
                ChronicleText.YearLabel(first, 1), ChronicleText.YearLabel(last, 1));
        }

        private static string CountText(WorldChronicleBook pBook)
        {
            int years = pBook == null || pBook.sections == null ? 0 : pBook.sections.Count;
            int items = pBook == null ? 0 : pBook.itemCount;
            return string.Format(L("cn_world_chronicle_sub", "共 {0} 年，{1} 条"), years, items);
        }

        /// <summary>
        /// 左上角定位的文本，y 向下为正。
        /// 先按 0 建，再用 TopLeft 落位：<see cref="UiKit.TextAt"/> 的 pY 是「向上为正」，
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
            // 世界切换期间账本会清空；窗口留在屏幕上只会显示上一个世界的史事。
            if (_window == null || !LineageLedger.WorldReady) Close();
        }

        private static string L(string pKey, string pFallback)
        {
            return UiKit.Localize(pKey, pFallback);
        }
    }
}
