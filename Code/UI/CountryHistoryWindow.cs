using System;
using System.Collections.Generic;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 国史详情（D103/F）。
    ///
    /// 目录已并入原版 <c>windows/list_kingdoms</c> 的「往昔之国」页签（见 CountryIndexTab）；
    /// 本窗口只负责单国国史的阅读版式：卷首、国号沿革、朝代、纪年、邦国关系、国势；世系、战事、大事并入纪年。
    /// 「本纪」跳到 ChronicleWindow.OpenHistory(kingdomId)，亡国后仍可读。
    /// 只读账本，不要求 Kingdom 存活；结构事实由源头钩子写入（D103/g）。
    /// </summary>
    internal sealed class CountryHistoryWindow : MonoBehaviour
    {
        private const float DesignWidth = UiWindow.ReaderDesignWidth;
        private const float DesignHeight = UiWindow.ReaderDesignHeight;
        private const float PageInset = UiWindow.ReaderInset;
        private const float ToolHeight = UiWindow.ReaderToolHeight;
        private const float Gap = 8f;
        private readonly List<string> _sections = new List<string>();
        private readonly List<RectTransform> _sectionRows = new List<RectTransform>();
        private readonly List<Button> _sectionButtons = new List<Button>();
        /// <summary>工具栏「数据」开关：默认折叠，打开才显示所有数据行。</summary>
        private bool _showData;
        private Text _head;
        private Text _sub;

        private static CountryHistoryWindow _instance;

        private long _kingdomId = -1L;
        private int _polityIndex;
        private UiWindow _window;
        private ClanScrollList _scroll;
        private Transform _column;

        /// <summary>打开本朝国史。</summary>
        internal static void Open(long pKingdomId, Transform pAnchor)
        {
            Open(pKingdomId, 0, pAnchor);
        }

        /// <summary>打开某一朝国史（D109）：pPolityIndex 自 1 起，0/越界取本朝。</summary>
        internal static void Open(long pKingdomId, int pPolityIndex, Transform pAnchor)
        {
            if (pKingdomId < 0L || pAnchor == null) return;
            OpenInternal(pKingdomId, pPolityIndex, pAnchor);
        }

        private static void OpenInternal(long pKingdomId, int pPolityIndex, Transform pAnchor)
        {
            if (_instance != null) Close();

            UiWindow window = UiWindow.OpenCardDesign(pAnchor, L("cn_country_history_title", "国史"),
                UiWindow.ReaderWidth(pAnchor, DesignWidth), DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            CountryHistoryWindow shell = window.gameObject.AddComponent<CountryHistoryWindow>();
            shell._window = window;
            shell._kingdomId = pKingdomId;
            int polityCount = LineageLedger.PolitiesOf(pKingdomId).Count;
            shell._polityIndex = pPolityIndex <= 0 || pPolityIndex > polityCount ? polityCount : pPolityIndex;
            _instance = shell;

            UiNativeReader.Apply(window);
            shell.Build();
            shell.Render();
        }

        internal static void Close()
        {
            CountryHistoryWindow shell = _instance;
            _instance = null;
            if (shell != null && shell._window != null) shell._window.Close();
        }

        private void Build()
        {
            float width = _window.ContentWidth - PageInset * 2f;
            _head = UiKit.TextAt(_window.Content, string.Empty, UiPalette.ReaderTitleSize,
                TextAnchor.UpperLeft, UiPalette.ReaderGold, PageInset, 0f, width, 1f, UiFontRole.Title);
            _head.name = "cn_country_head";
            _sub = UiKit.TextAt(_window.Content, string.Empty, UiPalette.ReaderDetailSize,
                TextAnchor.UpperLeft, UiPalette.ReaderMuted, PageInset, 0f, width, 1f);
            _sub.name = "cn_country_sub";
            Tool("prev", "‹", delegate { ChangePolity(-1); });
            Tool("next", "›", delegate { ChangePolity(1); });
            Tool("back", L("cn_country_back", "返回目录"), OpenIndex);
            Tool("chronicle", L("cn_country_chronicle", "本纪"), OpenChronicle);
            Tool("data", L("cn_country_data_show", "数据"), ToggleData);
            Tool("export", L("cn_country_export", "导出"), Export);
            UiKit.Hairline(_window.Content, PageInset, 0f, width, UiPalette.Rule).name = "cn_country_rule";
            _scroll = ClanScrollList.Create(_window.Content, _window.Content, width, 0f, 0f,
                "cn_country_scroll", 20f);
            _column = _scroll.content;
            Image sheet = _scroll.scroll.viewport.GetComponent<Image>();
            sheet.color = UiPalette.ReaderSheet;
        }

        private Button Tool(string pName, string pLabel, UnityAction pAction)
        {
            Button button = UiKit.Plate(_window.Content, "cn_country_" + pName, pLabel,
                0f, 0f, 80f, ToolHeight, pAction, UiPalette.ReaderText, UiPalette.ReaderDetailSize);
            UiNativeReader.StyleButton(button);
            return button;
        }

        private void Render(bool pResetScroll = true)
        {
            if (_column == null || _window == null) return;
            UiKit.ApplyFont(_window.Content);
            int[] details;
            string sourceText = ChronicleExport.BuildCountryHistory(_kingdomId, false, _polityIndex, out details);
            string[] lines = sourceText.Split('\n');
            _sections.Clear();
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (ChronicleSections.IsSection(line)) _sections.Add(line);
            }
            bool hasTitle = lines.Length > 0 && lines[0].TrimEnd().EndsWith(ChronicleSections.TitleSuffix,
                StringComparison.Ordinal);
            _window.SetTitle(L("cn_country_history_title", "国史"));
            List<PolityView> polities = LineageLedger.PolitiesOf(_kingdomId);
            int index = SelectedPolity(polities.Count);
            // 空国没有政权可考：主标题留空，只显示正文里的缺档说明，避免与窗标题重复「国史」。
            _head.text = hasTitle
                ? lines[0].TrimEnd()
                : polities.Count > 0 ? PolityName(_kingdomId, _polityIndex) : string.Empty;
            _sub.text = polities.Count > 0
                ? ChronicleSections.Dynasties + "  " + index + " / " + polities.Count + "  ·  "
                    + PolityName(_kingdomId, _polityIndex)
                : string.Empty;
            SetTools(polities.Count, index);
            RebuildNavigation();
            LayoutHead();
            UiKit.Clear(_column);
            _sectionRows.Clear();
            float width = _scroll.ListWidth - 4f;
            for (int i = hasTitle ? 1 : 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd('\r');
                if (string.IsNullOrWhiteSpace(line)) continue;
                bool section = ChronicleSections.IsSection(line.Trim());
                int detail = details != null && i < details.Length ? details[i] : 0;
                // 数据行默认折叠：工具栏「数据」开关打开才画。节标题与正文始终画。
                if (detail > 0 && !section && !_showData) continue;
                AddParagraph(line, width, section, detail);
            }
            if (_sections.Count > 0)
            {
                Button top = Tool("top", ChronicleSections.Preamble + " ↑", delegate { _scroll.ResetToTop(); });
                top.transform.SetParent(_column, false);
                UiKit.TopLeft(top.transform as RectTransform, 0f, 0f, 110f, ToolHeight);
                top.gameObject.AddComponent<LayoutElement>().preferredHeight = ToolHeight;
            }
            UiKit.ApplyFont(_window.Content);
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            if (pResetScroll) _scroll.ResetToTop();
        }

        private int SelectedPolity(int pCount)
        {
            return _polityIndex <= 0 || _polityIndex > pCount ? pCount : _polityIndex;
        }

        private void ChangePolity(int pDelta)
        {
            int count = LineageLedger.PolitiesOf(_kingdomId).Count;
            int next = SelectedPolity(count) + pDelta;
            if (next < 1 || next > count) return;
            _polityIndex = next;
            Render();
        }

        private void SetTools(int pCount, int pIndex)
        {
            Button prev = Find<Button>("cn_country_prev");
            Button next = Find<Button>("cn_country_next");
            prev.gameObject.SetActive(pCount > 1);
            next.gameObject.SetActive(pCount > 1);
            prev.interactable = pIndex > 1;
            next.interactable = pIndex < pCount;
            CountryRecord country;
            bool recorded = LineageLedger.TryGetCountry(_kingdomId, out country) && country != null;
            Find<Button>("cn_country_export").interactable = recorded;
            Find<Button>("cn_country_chronicle").interactable = recorded;
        }

        private void RebuildNavigation()
        {
            foreach (Button old in _sectionButtons)
            {
                old.gameObject.SetActive(false);
                Destroy(old.gameObject);
            }
            _sectionButtons.Clear();
            for (int i = 0; i < _sections.Count; i++)
            {
                int section = i;
                Button nav = Tool("section_" + i, _sections[i], delegate { ScrollToSection(section); });
                _sectionButtons.Add(nav);
            }
        }

        private float PlaceTools(IEnumerable<Button> pButtons, float pY, float pWidth)
        {
            float x = 0f;
            foreach (Button button in pButtons)
            {
                if (!button.gameObject.activeSelf) continue;
                Text text = button.GetComponentInChildren<Text>();
                float width = Mathf.Min(pWidth, Mathf.Max(36f, Mathf.Ceil(text.preferredWidth) + 24f));
                if (x > 0f && x + width > pWidth) { x = 0f; pY += ToolHeight + Gap; }
                UiKit.TopLeft(button.transform as RectTransform, PageInset + x, pY, width, ToolHeight);
                UiKit.TopLeft(text.rectTransform, 6f, 2f, width - 12f, ToolHeight - 4f);
                x += width + Gap;
            }
            return pY + ToolHeight;
        }

        private void LayoutHead()
        {
            float width = _window.ContentWidth - PageInset * 2f;
            float y = 6f;
            if (!string.IsNullOrEmpty(_head.text)) y += PlaceParagraph(_head, PageInset, 6f, width) + Gap;
            else { UiKit.TopLeft(_head.rectTransform, PageInset, y, width, 0f); y += Gap; }
            if (!string.IsNullOrEmpty(_sub.text))
                y += PlaceParagraph(_sub, PageInset, y, width) + Gap;
            else UiKit.TopLeft(_sub.rectTransform, PageInset, y, width, 0f);
            var tools = new List<Button>();
            foreach (string name in new[] { "prev", "next", "back", "chronicle", "data", "export" })
                tools.Add(Find<Button>("cn_country_" + name));
            y = PlaceTools(tools, y, width) + Gap;
            if (_sectionButtons.Count > 0) y = PlaceTools(_sectionButtons, y, width) + Gap;
            UiKit.TopLeft(_window.Content.Find("cn_country_rule") as RectTransform,
                PageInset, y, width, UiPalette.LineHeight);
            y += Gap;
            // 只有一个 ScrollRect；章节定位、回顶与手势共用此处的实际视口。
            UiKit.TopLeft(_scroll.transform as RectTransform, PageInset, y, width,
                _window.ContentHeight - y - 12f);
            _scroll.SetSource(_window.Content, y + 12f);
        }

        /// <summary>去掉数据行前导的全角空格：缩进只给纯文本导出看，窗口按结构排版。</summary>
        private static string TrimDetailIndent(string pText)
        {
            int i = 0;
            while (i < pText.Length && pText[i] == '　') i++;
            return i == 0 ? pText : pText.Substring(i);
        }

        /// <summary>
        /// pDetail 来自导出器（0 纪事 / 2 任期数据 / 3 战事数据），不靠数空格猜内容。
        /// 任期数据是编年里的一条记事，与正文同号同色；战事数据是那条战事的注，小一号、压灰一档。
        /// </summary>
        private void AddParagraph(string pText, float pWidth, bool pSection, int pDetail)
        {
            bool data = !pSection && pDetail > 0;
            bool note = !pSection && pDetail >= 3;
            if (data) pText = TrimDetailIndent(pText);
            float inset = 18f;
            float top = pSection ? 14f : data ? 2f : 4f;
            float textWidth = pWidth - inset * 2f;
            RectTransform row = NewRow(pWidth);
            Text text = UiKit.TextAt(row, pText,
                pSection ? UiPalette.ReaderTitleSize - 4
                    : note ? UiPalette.ReaderDetailSize : UiPalette.ReaderBodySize,
                TextAnchor.UpperLeft,
                pSection ? UiPalette.ReaderGold : note ? UiPalette.ReaderMuted : UiPalette.ReaderText,
                inset, top, textWidth, 1f,
                pSection ? UiFontRole.Title : UiFontRole.Body);
            text.name = pSection ? "cn_country_section_title"
                : note ? "cn_country_note" : data ? "cn_country_data" : "cn_country_text";
            float height = PlaceParagraph(text, inset, top, textWidth);
            float rowHeight = height + (pSection ? 28f : note ? 6f : data ? 8f : 14f);
            UiKit.TopLeft(row, 0f, 0f, pWidth, rowHeight);
            LayoutElement layout = row.GetComponent<LayoutElement>();
            layout.preferredHeight = layout.minHeight = rowHeight;
            if (pSection)
            {
                UiKit.Hairline(row, inset, rowHeight - 4f, pWidth - inset * 2f, UiPalette.Rule);
                _sectionRows.Add(row);
            }
        }

        private void ToggleData()
        {
            _showData = !_showData;
            // 就地显示/隐藏数据行，保留滚动位置：玩家正盯着那一段，不能翻回卷首。
            Render(false);
        }

        private void ScrollToSection(int pIndex)
        {
            if (pIndex < 0 || pIndex >= _sectionRows.Count) return;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            _scroll.scroll.StopMovement();
            float range = _scroll.content.rect.height - _scroll.scroll.viewport.rect.height;
            float top = -_sectionRows[pIndex].anchoredPosition.y;
            _scroll.scroll.verticalNormalizedPosition = range <= 0f ? 1f : 1f - Mathf.Clamp01(top / range);
        }

        private static float PlaceParagraph(Text pText, float pX, float pY, float pWidth)
        {
            pText.lineSpacing = UiPalette.ReaderLineSpacing;
            pText.horizontalOverflow = HorizontalWrapMode.Wrap;
            pText.verticalOverflow = VerticalWrapMode.Overflow;
            UiKit.TopLeft(pText.rectTransform, pX, pY, pWidth, 1f);
            KeepReaderPunctuation(pText);
            float height = Mathf.Ceil(pText.preferredHeight) + 4f;
            UiKit.TopLeft(pText.rectTransform, pX, pY, pWidth, height);
            pText.verticalOverflow = VerticalWrapMode.Truncate;
            return height;
        }

        // 与既有本纪同一禁则策略；只增加展示换行，不改导出源文/数据。
        private static void KeepReaderPunctuation(Text pText)
        {
            const string closing = "，。；：！？、）》」』】〉〕％%）,.!?;:";
            TextGenerator generator = pText.cachedTextGeneratorForLayout;
            TextGenerationSettings settings = pText.GetGenerationSettings(pText.rectTransform.rect.size);
            settings.verticalOverflow = VerticalWrapMode.Overflow;
            string value = pText.text;
            while (true)
            {
                generator.Populate(value, settings);
                bool changed = false;
                for (int i = generator.lines.Count - 1; i > 0; i--)
                {
                    int start = generator.lines[i].startCharIdx;
                    if (start >= value.Length || closing.IndexOf(value[start]) < 0) continue;
                    int previous = start - 1;
                    while (previous >= 0 && value[previous] == '>')
                    {
                        int tag = value.LastIndexOf('<', previous);
                        if (tag < 0) break;
                        previous = tag - 1;
                    }
                    if (previous <= generator.lines[i - 1].startCharIdx || previous < 0
                        || value[previous] == '\n' || value[previous] == '\r') continue;
                    if (char.IsLowSurrogate(value[previous]) && previous > 0
                        && char.IsHighSurrogate(value[previous - 1])) previous--;
                    value = value.Insert(previous, "\n");
                    changed = true;
                }
                if (!changed) break;
            }
            pText.text = value;
        }

        private void OpenIndex()
        {
            // 先开后关：锚点取自本窗内容，销毁前锚点必须还有效；目录已是独立宽窗，不再回原版小窗。
            Transform anchor = _window != null ? _window.Content : null;
            CountryIndexWindow.Open(anchor);
            Close();
        }

        private void OpenChronicle()
        {
            if (_kingdomId < 0L || _window == null) return;
            ChronicleWindow.OpenHistory(_kingdomId, _window.Content);
        }

        private void Export()
        {
            string path;
            if (!ChronicleExport.TryWriteCountryHistory(_kingdomId, false, _polityIndex, out path))
            {
                WorldTip.showNowTop(L("cn_country_export_failed", "导出失败，详见日志"), false);
                return;
            }

            WorldTip.showNowTop(L("cn_country_export_done", "已导出：") + path, false);
            Debug.Log("[CN_Lineage] 国家史导出：" + path);
        }

        /// <summary>标题用所览政体的朝代名（刘氏汉国），无王室姓可考时退回国号；政体越界或缺失时退回国家档案名。</summary>
        private static string PolityName(long pKingdomId, int pPolityIndex)
        {
            List<PolityView> polities = LineageLedger.PolitiesOf(pKingdomId);
            if (polities.Count > 0)
            {
                int index = pPolityIndex <= 0 || pPolityIndex > polities.Count
                    ? polities.Count
                    : pPolityIndex;
                PolityView view = polities[index - 1];
                string name = string.IsNullOrEmpty(view.dynastyName) ? view.name : view.dynastyName;
                if (!string.IsNullOrEmpty(name)) return name;
            }

            CountryRecord record;
            LineageLedger.TryGetCountry(pKingdomId, out record);
            return record == null ? L("cn_country_history_title", "国史") : CountryName(record);
        }

        // ------------------------------------------------------------ 行

        private RectTransform NewRow(float pWidth)
        {
            GameObject go = new GameObject("cn_country_row", typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(_column, false);
            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, 0f, 0f, pWidth, 1f);
            LayoutElement layout = go.GetComponent<LayoutElement>();
            layout.preferredWidth = pWidth;
            return rect;
        }

        private T Find<T>(string pName) where T : Component
        {
            if (_window == null) return null;
            Transform found = _window.Content.Find(pName);
            return found == null ? null : found.GetComponent<T>();
        }

        private void Update()
        {
            if (_window == null || !LineageLedger.WorldReady) Close();
        }

        /// <summary>目录行与详情标题共用的国名：最后记录名优先，否则首见名，再退无名之国。</summary>
        internal static string CountryName(CountryRecord pRecord)
        {
            if (pRecord == null) return L("cn_country_unnamed", "无名之国");
            string name = pRecord.Name();
            return string.IsNullOrEmpty(name) ? L("cn_country_unnamed", "无名之国") : name;
        }

        private static string L(string pKey, string pFallback)
        {
            string text = LocalizedTextManager.getText(pKey);
            return string.IsNullOrEmpty(text) || text == pKey ? pFallback : text;
        }

    }
}
