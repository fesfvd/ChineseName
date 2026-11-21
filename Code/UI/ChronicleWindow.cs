using System;
using System.Collections.Generic;
using Chinese_Name.constants;
using Chinese_Name.debug;
using Chinese_Name.ui.kit;
using Chinese_Name.utils;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Chinese_Name.ui
{
    /// <summary>
    /// 本纪：卷轴，一任一卷，卷内按年编次。
    ///
    /// 与「传承核查」同源（都读 LineageReport.Build），但定位不同：那一页是核对用的简表，
    /// 这里是可以读的史传——卷首有国号、世系、总数，卷内是逐年记事，附卷收权领与无记录者。
    /// 不画朱印（用户 m06845 明确不要），卷面只靠标题、金线与留白分层。
    ///
    /// 版式按 D66/D67/D101（Q6/Q7/Q8/Q24/Q25）：定尺 960×880 设计单位、等比缩放，不再铺满画布；
    /// 一任的标题行必须是「庙号+谥号+年号+姓名」；卷次每行递增，世次只在同世组首行以小字出现；
    /// 承继叙述只在非常规承继时占一行，与编年行分道；一行只写一条，正文字号不超过原版 9 号。
    /// </summary>
    internal sealed class ChronicleWindow : MonoBehaviour
    {
        // 阅读版在高度母本中排字；缩放只由 UiWindow 根执行一次。
        private const float DesignWidth = 800f;
        private const float DesignHeight = 880f;

        private const float PageInset = 24f;
        private const float ToolsHeight = 34f;
        private const float SectionHeight = 34f;
        private const float EventYearWidth = 86f;
        private const float VolumeWidth = 64f;
        private const float ColumnGap = 12f;
        private const float ParagraphGap = 8f;
        private float ListWidth { get { return _scroll.ListWidth - 4f; } }

        private static float ReaderWidth(Transform pAnchor)
        {
            Canvas canvas = pAnchor.GetComponentInParent<Canvas>();
            RectTransform rect = canvas == null ? null : canvas.transform as RectTransform;
            if (rect == null || rect.rect.height <= 1f) return DesignWidth;
            float height = Mathf.Max(1f, rect.rect.height - 20f);
            return Mathf.Min(DesignWidth, Mathf.Max(320f,
                (rect.rect.width - 20f) / UiDesign.ScaleByHeight(height)));
        }

        private static ChronicleWindow _instance;

        private Kingdom _kingdom;
        private long _kingdomId = -1L;
        private string _titleName = string.Empty;
        private bool _history;
        private bool _ended;
        private DynastyScope _scope = DynastyScope.Current;
        private UiWindow _window;
        private ClanScrollList _scroll;
        private Transform _column;
        private bool _expand_all;
        private bool _annotate;
        private bool _showData;
        private readonly HashSet<string> _open = new HashSet<string>();

        internal static void Open(Kingdom pKingdom, Transform pAnchor)
        {
            Open(pKingdom, pAnchor, DynastyScope.Current);
        }

        internal static void Open(Kingdom pKingdom, Transform pAnchor, DynastyScope pScope)
        {
            if (pKingdom == null || pAnchor == null) return;

            if (_instance != null)
            {
                if (!_instance._history && _instance._kingdom == pKingdom)
                {
                    _instance._scope = pScope;
                    _instance.gameObject.SetActive(true);
                    _instance.transform.SetAsLastSibling();
                    _instance.Render(true);
                    return;
                }
                Close();
            }

            // 阅读窗：按画布先选逻辑版心宽度，再由根部等比缩放一次。
            UiWindow window = UiWindow.OpenCardDesign(pAnchor, Title(pKingdom), ReaderWidth(pAnchor), DesignHeight,
                delegate { _instance = null; });
            if (window == null) return;

            ChronicleWindow shell = window.gameObject.AddComponent<ChronicleWindow>();
            shell._window = window;
            shell._kingdom = pKingdom;
            shell._kingdomId = pKingdom.getID();
            shell._titleName = pKingdom.name;
            shell._history = false;
            shell._ended = false;
            shell._scope = pScope;
            _instance = shell;

            shell.Build();
            shell.Render(true);
        }

        /// <summary>亡国/旧档本纪：只认 kingdomId，不要求 Kingdom 存活或被选中（D103/E）。</summary>
        internal static void OpenHistory(long pKingdomId, Transform pAnchor)
        {
            OpenHistory(pKingdomId, pAnchor, DynastyScope.Current);
        }

        internal static void OpenHistory(long pKingdomId, Transform pAnchor, DynastyScope pScope)
        {
            if (pKingdomId < 0L || pAnchor == null) return;

            if (_instance != null)
            {
                if (_instance._history && _instance._kingdomId == pKingdomId)
                {
                    _instance._scope = pScope;
                    _instance.gameObject.SetActive(true);
                    _instance.transform.SetAsLastSibling();
                    _instance.Render(true);
                    return;
                }
                Close();
            }

            CountryRecord country;
            LineageLedger.TryGetCountry(pKingdomId, out country);
            string name = country == null ? string.Empty : country.Name();
            if (string.IsNullOrEmpty(name)) name = "第 " + pKingdomId + " 国";

            UiWindow window = UiWindow.OpenCardDesign(pAnchor, name + L("cn_chronicle_title", "本纪"),
                ReaderWidth(pAnchor), DesignHeight, delegate { _instance = null; });
            if (window == null) return;

            ChronicleWindow shell = window.gameObject.AddComponent<ChronicleWindow>();
            shell._window = window;
            shell._kingdom = null;
            shell._kingdomId = pKingdomId;
            shell._titleName = name;
            shell._history = true;
            shell._ended = country != null && country.HasEnded();
            shell._scope = pScope;
            _instance = shell;

            shell.Build();
            shell.Render(true);
        }

        internal static void Close()
        {
            ChronicleWindow shell = _instance;
            _instance = null;
            if (shell != null && shell._window != null) shell._window.Close();
        }

        private static string Title(Kingdom pKingdom)
        {
            LedgerSummary summary;
            LineageReport.Build(pKingdom, out summary);
            string realm = string.IsNullOrEmpty(summary.realm) ? pKingdom.name : summary.realm;
            return realm + L("cn_chronicle_title", "本纪");
        }

        private void Build()
        {
            float width = _window.ContentWidth - PageInset * 2f;
            Text close = _window.Frame.Find("cn_window_close").GetComponentInChildren<Text>();
            close.resizeTextForBestFit = false;
            close.fontSize = UiPalette.ReaderDetailSize;
            Text head = UiKit.TextAt(_window.Content, string.Empty, UiPalette.ReaderTitleSize,
                TextAnchor.UpperLeft, UiPalette.Gold, PageInset, 0f, width, 36f, UiFontRole.Title);
            head.name = "cn_chronicle_head";
            Text stats = UiKit.TextAt(_window.Content, string.Empty, UiPalette.ReaderDetailSize,
                TextAnchor.UpperLeft, UiPalette.Muted, PageInset, 0f, width, 28f);
            stats.name = "cn_chronicle_stats";
            Text extent = UiKit.TextAt(_window.Content, string.Empty, UiPalette.ReaderNoteSize,
                TextAnchor.UpperLeft, UiPalette.Hint, PageInset, 0f, width, 24f);
            extent.name = "cn_chronicle_extent";

            Tool("scope", ScopeLabel(), ToggleScope, UiPalette.Text);
            Tool("lineage", L("cn_chronicle_lineage", "宗谱"), OpenLineageOverview, UiPalette.Text);
            Tool("expand", L("cn_chronicle_expand", "展开全卷"), ExpandAll, UiPalette.Text);
            Tool("collapse", L("cn_chronicle_collapse", "收起"), CollapseAll, UiPalette.Text);
            Tool("data", L("cn_chronicle_data", "数据"), ToggleData, UiPalette.Text);
            Tool("annotate", L("cn_chronicle_annotate", "标注"), ToggleAnnotate, UiPalette.Text);
            Tool("export", L("cn_chronicle_export", "导出本纪"), Export, UiPalette.Gold);
            UiKit.Hairline(_window.Content, PageInset, 0f, width, UiPalette.Rule).name = "cn_chronicle_rule";

            _scroll = ClanScrollList.Create(_window.Content, _window.Content, width, 0f, 8f,
                "cn_chronicle_scroll", 20f);
            _column = _scroll.transform.Find("cn_scroll_viewport/cn_scroll_content");
        }

        private void Tool(string pName, string pLabel, UnityAction pAction, Color pColor)
        {
            Button tool = UiKit.Plate(_window.Content, "cn_chronicle_" + pName, pLabel,
                0f, 0f, 100f, ToolsHeight, pAction, pColor, UiPalette.ReaderDetailSize);
            Text label = tool.GetComponentInChildren<Text>();
            label.resizeTextForBestFit = false;
        }

        // 页首随真实统计文本测高；工具按文字宽度换行，不压缩字体。
        private void LayoutHead(Text pHead, Text pStats, Text pExtent)
        {
            float width = _window.ContentWidth - PageInset * 2f;
            float y = 6f;
            y += PlaceParagraph(pHead, PageInset, y, width) + 4f;
            y += PlaceParagraph(pStats, PageInset, y, width) + 2f;
            y += PlaceParagraph(pExtent, PageInset, y, width) + 12f;
            float x = 0f;
            string[] names = { "scope", "lineage", "expand", "collapse", "data", "annotate", "export" };
            foreach (string name in names)
            {
                RectTransform tool = _window.Content.Find("cn_chronicle_" + name) as RectTransform;
                Text label = tool.GetComponentInChildren<Text>();
                if (name == "scope") label.text = ScopeLabel();
                float size = Mathf.Min(width, Mathf.Max(72f, Mathf.Ceil(label.preferredWidth) + 28f));
                if (x > 0f && x + size > width) { x = 0f; y += ToolsHeight + 8f; }
                UiKit.TopLeft(tool, PageInset + x, y, size, ToolsHeight);
                UiKit.TopLeft(label.rectTransform, 3f, 1f, size - 6f, ToolsHeight - 2f);
                RectTransform line = tool.Find("cn_rule") as RectTransform;
                UiKit.TopLeft(line, 0f, ToolsHeight - 1f, size, UiPalette.LineHeight);
                x += size + 8f;
            }
            y += ToolsHeight + 12f;
            RectTransform rule = _window.Content.Find("cn_chronicle_rule") as RectTransform;
            UiKit.TopLeft(rule, PageInset, y, width, UiPalette.LineHeight);
            float scrollTop = y + 8f;
            // 仅更新测高后的预留区，保留同一个 ScrollRect 与当前滚动位置。
            RectTransform host = _scroll.transform as RectTransform;
            UiKit.TopLeft(host, PageInset, scrollTop, width, _window.ContentHeight - scrollTop - 12f);
            _scroll.SetSource(_window.Content, scrollTop + 12f);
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

        // 旧版 UGUI 不执行中文行首禁则；在其真实断行前把前字与闭标点一起移到下一行。
        // 只增加展示换行，账本和导出原文不变；富文本标签和 UTF-16 字符保持完整。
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

        private static float Paragraph(Transform pParent, string pName, string pText, int pSize,
            Color pColor, float pX, float pY, float pWidth)
        {
            Text text = UiKit.TextAt(pParent, pText ?? string.Empty, pSize,
                TextAnchor.UpperLeft, pColor, pX, pY, pWidth, 1f);
            text.name = pName;
            return PlaceParagraph(text, pX, pY, pWidth);
        }

        private void ExpandAll()
        {
            _expand_all = true;
            _open.Clear();
            // 全展开把所有卷的高度一起改掉，原地停住只会落到一卷中间，回顶更好找。
            Render(true);
        }

        private void CollapseAll()
        {
            _expand_all = false;
            _open.Clear();
            // 同 ExpandAll：整卷高度全变，回顶比停在半空可预期。
            Render(true);
        }

        private void ToggleAnnotate()
        {
            _annotate = !_annotate;
            // 标注只是每卷多/少几行，玩家通常正在看某一卷，不能把位置抖掉。
            Render(false);
        }

        private void ToggleData()
        {
            _showData = !_showData;
            // 数据开关只增删每卷的两行数字，与卷展开无关；玩家多半正盯着某卷，保留滚动位置。
            Render(false);
        }

        private string ScopeLabel()
        {
            // 按钮显示「当前范围」，不显示「点一下会切到哪」：KingdomLineageTab:643-647 的范围页脚
            // 也是「标签 / 当前值」的读法，两页统一；页头标题本身已写着「国史 / 本纪」，
            // 若按钮再写相反的值，同一屏会出现两套口径。
            // 旧版映射还反了：_scope 已是全史时按钮写「本朝」，玩家以为当前是本朝。
            return _scope == DynastyScope.All
                ? L("cn_chronicle_scope_all", "全史")
                : L("cn_chronicle_scope_current", "本朝");
        }

        private void ToggleScope()
        {
            _scope = _scope == DynastyScope.All ? DynastyScope.Current : DynastyScope.All;
            // 换的是整卷的数据源（本朝 ↔ 全史），行的意义全变，回顶。
            Render(true);

            Transform plate = _window.Content.Find("cn_chronicle_scope");
            if (plate == null) return;
            Text label = plate.GetComponentInChildren<Text>(true);
            if (label != null) label.text = ScopeLabel();
        }

        private void Export()
        {
            // 「导出本纪」导出的必须是本纪（ChronicleExport：卷首/庙号/编年），不是传承核查表。
            // 活国也走账本同一份本纪，与世界历史「全部导出」里的本纪同源；账本无记录才失败。
            string path;
            if (!ChronicleExport.TryWrite(_kingdomId, false, out path)) path = null;

            if (string.IsNullOrEmpty(path))
            {
                WorldTip.showNowTop(L("cn_chronicle_export_failed", "导出失败，详见日志"), false);
                return;
            }

            WorldTip.showNowTop(L("cn_chronicle_export_done", "已导出：") + path, false);
            Debug.Log("[CN_Lineage] 本纪导出：" + path);
        }

        /// <summary>
        /// 重画整卷。pResetScroll 只在结构变化时给真（换范围、换目标、窗口打开、全展开/全收起）；
        /// 展开或折叠某一卷必须保留滚动位置——旧版无条件回顶，玩家点第 20 卷一展开就跳回卷首。
        /// </summary>
        private void Render(bool pResetScroll = false)
        {
            if (_column == null || _window == null) return;
            UiKit.ApplyFont(_window.Content);

            LedgerSummary summary;
            List<LedgerRow> rows = _history
                ? LineageReport.BuildHistory(_kingdomId, out summary, _scope)
                : LineageReport.Build(_kingdom, out summary, _scope);

            Text head = _window.Content.Find("cn_chronicle_head").GetComponent<Text>();
            Text extent = _window.Content.Find("cn_chronicle_extent").GetComponent<Text>();
            Text stats = _window.Content.Find("cn_chronicle_stats").GetComponent<Text>();

            bool all = _scope == DynastyScope.All;
            string realm = string.IsNullOrEmpty(summary.realm) ? _titleName : summary.realm;
            if (head != null)
                head.text = all ? _titleName + L("cn_chronicle_history_title", "国史")
                                : realm + L("cn_chronicle_title", "本纪");
            if (extent != null)
            {
                extent.text = all
                    ? string.Format(L("cn_chronicle_extent_all", "历 {0} 朝 · 共 {1} 卷"),
                        ChronicleText.Number(summary.totalDynasties),
                        ChronicleText.Number(summary.recorded))
                    : string.Format(L("cn_chronicle_extent", "卷之一至卷之{0}"),
                        ChronicleText.ChapterNumber(Mathf.Max(1, summary.recorded)));
            }

            if (stats != null)
            {
                stats.text = all
                    ? ChronicleText.AllStats(summary.totalDynasties, summary.recorded, summary.years)
                    : ChronicleText.DynastyStats(summary.dynastyIndex, summary.totalDynasties, realm,
                        RoyalSurname(rows), summary.spans, summary.recorded, summary.dynastyYears,
                        LastCities(rows), LastPopulation(rows));
            }

            LayoutHead(head, stats, extent);
            UiKit.Clear(_column);

            if (rows.Count == 0)
            {
                RectTransform empty = Row(_column, ListWidth, SectionHeight,
                    Color.clear, null);
                UiKit.AnchoredText(empty, L("cn_chronicle_empty", "尚无本纪记录"),
                    UiPalette.ReaderDetailSize, TextAnchor.MiddleLeft, UiPalette.Muted,
                    2f, 0f, ListWidth - 4f, SectionHeight);
            }

            bool in_annex = false;
            int last_generation = int.MinValue;
            bool last_generation_known = false;
            int last_dynasty = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                LedgerRow row = rows[i];

                if (all && row.recorded && row.dynastyFirst && row.dynastyIndex != last_dynasty)
                {
                    AddDynastySection(_column, ListWidth, row);
                    last_dynasty = row.dynastyIndex;
                    in_annex = false;
                    last_generation = int.MinValue;
                    last_generation_known = false;
                }

                bool annex = ChronicleText.Annex(row.restored, row.recorded) || (row.generationKnown && row.generation <= 0);
                bool section_change = annex != in_annex || i == 0;
                if (section_change)
                {
                    in_annex = annex;
                    AddSection(_column, ListWidth, annex);
                }

                // 世次只在同世组首行出现：卷次每行递增，世次是分组标签，不是第二套卷号。
                bool generation_head = row.generationKnown && row.generation > 0
                                       && (section_change || !last_generation_known
                                           || row.generation != last_generation);

                AddVolume(_column, ListWidth, row, annex, generation_head);

                last_generation = row.generation;
                last_generation_known = row.generationKnown;
            }

            RectTransform content = _column as RectTransform;
            if (content != null) LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            if (pResetScroll && _scroll != null) _scroll.ResetToTop();
        }

        private void AddSection(Transform pParent, float pWidth, bool pAnnex)
        {
            RectTransform row = Row(pParent, pWidth, SectionHeight, Color.clear, null);
            string text = pAnnex ? L("cn_chronicle_annex", "附卷") : L("cn_chronicle_main", "正卷");
            UiKit.AnchoredText(row, text, UiPalette.ReaderNoteSize, TextAnchor.MiddleLeft,
                pAnnex ? UiPalette.Seal : UiPalette.Muted, 2f, 0f, 60f, SectionHeight);
            UiKit.Hairline(row, 2f, SectionHeight - 1f, pWidth - 4f, UiPalette.RuleDim);
        }

        /// <summary>全史视图的朝标题：本朝/前朝 + 朝代名（姓＋国号，10.8.7）+ 起年，卷次随后每朝重起。</summary>
        private void AddDynastySection(Transform pParent, float pWidth, LedgerRow pRow)
        {
            RectTransform row = Row(pParent, pWidth, SectionHeight, UiPalette.RowFaint, null);
            string state = pRow.dynastyCurrent
                ? L(_ended ? "cn_chronicle_dynasty_last" : "cn_chronicle_dynasty_current",
                    _ended ? "末朝" : "本朝")
                : L("cn_chronicle_dynasty_past", "前朝");
            string label = state + " · " + pRow.DynastyLabel;
            if (pRow.dynastyStartYear > 0) label += "（第 " + pRow.dynastyStartYear + " 年起）";

            float height = Paragraph(row, "cn_chronicle_dynasty", label, UiPalette.ReaderNoteSize,
                UiPalette.Gold, 2f, 2f, pWidth - 4f) + 4f;
            row.sizeDelta = new Vector2(pWidth, height);
            LayoutElement layout = row.GetComponent<LayoutElement>();
            layout.preferredHeight = height;
            layout.minHeight = height;
            UiKit.Hairline(row, 2f, height - 1f, pWidth - 4f, UiPalette.Rule);
        }

        /// <summary>
        /// 一任。版面自上而下四段，谁也不压谁（Q8）：
        /// ① 卷次、世次在侧栏，称谓与姓名完整换行，任期与先君关系另起一带；
        /// ② 承继叙述：只有非常规承继才占段，常规父子/兄弟由元信息说清（D101）；
        /// ③ 编年展开后按实际正文测高，窄版年号另起一行；
        /// ④ 谥法注开启后按段落完整显示。
        /// </summary>
        private void AddVolume(Transform pParent, float pWidth, LedgerRow pRow, bool pAnnex,
                               bool pGenerationHead)
        {
            string key = Key(pRow);
            bool open = _expand_all || (pRow.recorded && _open.Contains(key));
            RectTransform row = Row(pParent, pWidth, 1f, UiPalette.RowFaint, pRow.recorded
                ? (UnityAction)delegate { Toggle(key); } : null);
            row.name = "cn_chronicle_volume";
            float kingX = VolumeWidth + ColumnGap;
            float bodyWidth = pWidth - kingX - ColumnGap;
            float y = 10f;
            float chapterHeight = Paragraph(row, "cn_chronicle_chapter", ChronicleText.Chapter(pRow.volume),
                UiPalette.ReaderNoteSize, UiPalette.Muted, 8f, y, VolumeWidth - 8f);
            if (pGenerationHead)
                chapterHeight += Paragraph(row, "cn_chronicle_generation", ChronicleText.Volume(pRow.generation),
                    UiPalette.ReaderNoteSize, UiPalette.Hint, 8f, y + chapterHeight, VolumeWidth - 8f);

            float titleHeight = Paragraph(row, "cn_chronicle_king", KingCell(pRow),
                UiPalette.ReaderBodySize, UiPalette.Text, kingX, y, bodyWidth);
            Action single = pRow.recorded ? (Action)delegate { Toggle(key); } : null;
            AddKingHit(row, kingX, y, bodyWidth, titleHeight, single, delegate { OpenLineageFor(pRow); });
            y += titleHeight + 2f;

            // 任期与先君关系独立一带；窄窗完整换行，不挤掉称谓与姓名。
            string metadata = pRow.RelationText + "　·　" + pRow.ReignText;
            y += Paragraph(row, "cn_chronicle_metadata", metadata, UiPalette.ReaderDetailSize,
                RelationColor(pRow), kingX, y, bodyWidth) + ParagraphGap;
            y = Mathf.Max(y, 10f + chapterHeight);

            // 在位国力与战事：与导出同一套文案（ReignStatsText / ChronicleExport），不在这里另拼。
            // 默认折叠：只有「数据」开关打开才画；开关只管窗口，导出仍是完整数据行。
            // 补录行没有账本快照，整段不出；旧档有任无人王数据，写失载而不是空着。
            if (pRow.recorded && _showData)
            {
                string realm = ReignStatsText.ReignTerritory(pRow.hasReignStats,
                    pRow.startCities, pRow.endCities, pRow.startLand, pRow.endLand,
                    pRow.startPopulation, pRow.endPopulation, pRow.startTroops, pRow.endTroops,
                    string.IsNullOrEmpty(pRow.endCapital) ? pRow.startCapital : pRow.endCapital);
                y += Paragraph(row, "cn_chronicle_realm",
                    L("cn_chronicle_realm", "疆域") + "：" + realm,
                    UiPalette.ReaderDetailSize, UiPalette.Text, kingX, y, bodyWidth) + ParagraphGap;

                string wars = pRow.hasReignStats
                    ? ChronicleExport.WarText(pRow.warsWon, pRow.warsLost, pRow.warsPeace,
                        pRow.deadOurs, pRow.deadTheirs)
                    : ReignStatsText.MissingStats;
                y += Paragraph(row, "cn_chronicle_war",
                    L("cn_chronicle_war", "战事") + "：" + wars,
                    UiPalette.ReaderDetailSize, UiPalette.Muted, kingX, y, bodyWidth) + ParagraphGap;
            }

            foreach (string note in DetailLines(pRow))
                y += Paragraph(row, "cn_chronicle_note", note, UiPalette.ReaderDetailSize,
                    UiPalette.Muted, kingX, y, bodyWidth) + ParagraphGap;

            if (open && pRow.events != null)
            {
                // 短行下年号占整行；正文始终完整显示，不再把长事迹压成省略号。
                bool stacked = bodyWidth < 340f;
                bool eraShown = false;
                foreach (ReignEvent entry in pRow.events)
                {
                    bool annotate = !eraShown && entry.year >= pRow.year && entry.year <= pRow.reignUntil;
                    string year = ChronicleText.DatedYear(pRow.era, entry.year, pRow.year, pRow.reignUntil, annotate);
                    if (annotate) eraShown = true;
                    float yearHeight = Paragraph(row, "cn_chronicle_year", year, UiPalette.ReaderNoteSize,
                        UiPalette.Hint, kingX, y, stacked ? bodyWidth : EventYearWidth);
                    float textX = stacked ? kingX : kingX + EventYearWidth + ColumnGap;
                    if (stacked) y += yearHeight;
                    float textHeight = Paragraph(row, "cn_chronicle_event", entry.text, UiPalette.ReaderBodySize,
                        UiPalette.Text, textX, y, stacked ? bodyWidth : bodyWidth - EventYearWidth - ColumnGap);
                    y += (stacked ? textHeight : Mathf.Max(yearHeight, textHeight)) + ParagraphGap;
                }
            }
            if (_annotate && !string.IsNullOrEmpty(pRow.posthumousReason))
                y += Paragraph(row, "cn_chronicle_annotation", ChronicleText.Posthumous(pRow.posthumousReason),
                    UiPalette.ReaderNoteSize, UiPalette.Hint, kingX, y, bodyWidth) + ParagraphGap;

            float height = y + 10f;
            row.sizeDelta = new Vector2(pWidth, height);
            LayoutElement layout = row.GetComponent<LayoutElement>();
            layout.preferredHeight = height;
            layout.minHeight = height;
        }

        /// <summary>
        /// 承继叙述拆行（Q46/D101）：玩家读 narrative（自然叙述），不再直接塞共祖/代距/两条路径。
        /// 补录行没有承继来历，不占行；常规父子/兄弟承继由关系列说清，也不占行。
        /// 只有开国、复辟、改朝、旁支、长辈、入继、关系失载才展开成句。
        /// 证据原文只留在核查表与导出里。
        /// </summary>
        private static string[] DetailLines(LedgerRow pRow)
        {
            if (!pRow.recorded) return new string[0];
            if (!ChronicleText.ExceptionalSuccession(pRow.recorded, pRow.isFirst, pRow.restored,
                    pRow.accessionKind == AccessionKinds.DynastyFounded, pRow.degree))
                return new string[0];

            string text = pRow.narrative;
            if (string.IsNullOrEmpty(text)) return new string[0];

            string[] raw = text.Split('\n');
            List<string> lines = new List<string>(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                string line = raw[i].Trim();
                if (line.Length > 0) lines.Add(line);
            }

            return lines.ToArray();
        }

        /// <summary>
        /// 君主格：称谓前段（庙号 + 谥号 + 年号）与姓名分色，才谈得上「按语义着色」。
        /// 现任金、已退位正文、无谥号灰；姓名一律正文色，整段按语义分色后完整换行。
        /// </summary>
        private static string KingCell(LedgerRow pRow)
        {
            string title = pRow.StyleTitle;
            if (string.IsNullOrEmpty(title)) return Wrap(UiPalette.Text, pRow.KingText);
            Color color = pRow.reigning ? UiPalette.Gold : TitleColor(pRow);
            return Wrap(color, title) + "　" + Wrap(UiPalette.Text, pRow.KingText);
        }

        /// <summary>已退位君主：有正式谥号用正文色，什么都没有才降到灰，绝不整卷金色。</summary>
        private static Color TitleColor(LedgerRow pRow)
        {
            return string.IsNullOrEmpty(pRow.posthumous) ? UiPalette.Muted : UiPalette.Text;
        }

        /// <summary>先君关系：只有「改朝」「旁支入继」这类关键承继才用金色点出来。</summary>
        private static Color RelationColor(LedgerRow pRow)
        {
            if (!pRow.recorded || pRow.isFirst) return UiPalette.Muted;
            if (pRow.accessionKind == AccessionKinds.DynastyFounded) return UiPalette.Gold;
            if (pRow.restored) return UiPalette.Hint;
            if (pRow.degree == KinDegree.Collateral) return UiPalette.Gold;
            return UiPalette.Muted;
        }

        private static string Wrap(Color pColor, string pText)
        {
            if (string.IsNullOrEmpty(pText)) return string.Empty;
            return "<color=#" + ColorUtility.ToHtmlStringRGB(pColor) + ">" + pText + "</color>";
        }

        /// <summary>
        /// 工具条总入口：按当今/最后一任君主的账本节点打开整朝宗谱。
        /// 单任的「谱」按钮已撤，入口统一放到这里和君主格双击（D101）。
        /// </summary>
        private void OpenLineageOverview()
        {
            if (_window == null)
            {
                WorldTip.showNowTop(L("cn_chronicle_no_snapshot", "谱系档案缺失：未记录这位君主"), false);
                return;
            }

            List<LedgerRow> rows = _history
                ? LineageReport.BuildHistory(_kingdomId, out _, _scope)
                : LineageReport.Build(_kingdom, out _);
            if (rows.Count == 0)
            {
                WorldTip.showNowTop(L("cn_chronicle_no_snapshot", "谱系档案缺失：未记录这位君主"), false);
                return;
            }

            // 优先当今君主；没有王（空位/已灭）时退到最后一任有账本节点的人。
            LedgerRow target = null;
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                if (rows[i].reigning && rows[i].toId > 0L) { target = rows[i]; break; }
            }
            if (target == null)
            {
                for (int i = rows.Count - 1; i >= 0; i--)
                {
                    if (rows[i].toId > 0L) { target = rows[i]; break; }
                }
            }
            if (target == null)
            {
                WorldTip.showNowTop(L("cn_chronicle_no_snapshot", "谱系档案缺失：未记录这位君主"), false);
                return;
            }

            OpenLineageFor(target);
        }

        /// <summary>
        /// 本纪 → 宗谱（Q44）：校验与开窗统一走 <see cref="LineageEntry"/>，
        /// 免得本纪、纪略页签、纪略宽窗三处各写一套始祖口径（D167）。
        /// </summary>
        private void OpenLineageFor(LedgerRow pRow)
        {
            if (_window == null) return;
            LineageEntry.Open(pRow, _window.Content, "本纪");
        }

        private void Toggle(string pKey)
        {
            if (_open.Contains(pKey)) _open.Remove(pKey);
            else _open.Add(pKey);
            // 单卷的展开/折叠是就地变高变矮，必须保留滚动位置：
            // 旧版这里回顶，玩家在卷末点一下"展开"就被弹回卷首（2026-11-08 审查 P1）。
            Render(false);
        }

        private static string Key(LedgerRow pRow)
        {
            return pRow.toId + ":" + pRow.year + ":" + pRow.index;
        }

        /// <summary>
        /// 君主格的独立命中区：单击仍展开/收起本卷，双击进宗谱（D101）。
        /// 单击延后 0.3 秒执行，给双击留窗口；否则第一次单击就重建了整行，第二次点不到同一格。
        /// 透明底只做射线命中，悬停时由 UiHover 提亮一格，提示这里可以点。
        /// </summary>
        private static void AddKingHit(Transform pParent, float pX, float pY, float pWidth, float pHeight,
                                       Action pSingle, Action pDouble)
        {
            GameObject go = new GameObject("cn_chronicle_king_hit", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(pParent, false);

            RectTransform rect = go.transform as RectTransform;
            UiKit.TopLeft(rect, pX, pY, pWidth, pHeight);

            Image image = go.GetComponent<Image>();
            image.color = Color.clear;
            image.raycastTarget = true;

            UiHover.Attach(image, Color.clear);
            UiDoubleClick.Attach(go, pSingle, pDouble);
        }

        private static RectTransform Row(Transform pParent, float pWidth, float pHeight, Color pColor,
                                         UnityAction pOnClick)
        {
            GameObject go = new GameObject("cn_chronicle_row", typeof(RectTransform), typeof(Image),
                typeof(LayoutElement));
            go.transform.SetParent(pParent, false);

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
            }

            return rect;
        }

        private static string RoyalSurname(List<LedgerRow> pRows)
        {
            for (int i = 0; i < pRows.Count; i++)
            {
                if (!string.IsNullOrEmpty(pRows[i].clanName)) return ShortSurname(pRows[i].clanName);
            }

            return string.Empty;
        }

        private static string ShortSurname(string pClanName)
        {
            if (string.IsNullOrEmpty(pClanName)) return string.Empty;
            string[] tails = { "氏族", "家族", "氏", "家" };
            for (int i = 0; i < tails.Length; i++)
            {
                string tail = tails[i];
                if (pClanName.Length <= tail.Length) continue;
                if (!pClanName.EndsWith(tail)) continue;
                return pClanName.Substring(0, pClanName.Length - tail.Length);
            }

            return pClanName;
        }

        private static int LastCities(List<LedgerRow> pRows)
        {
            for (int i = pRows.Count - 1; i >= 0; i--)
            {
                if (pRows[i].hasReignStats)
                {
                    return pRows[i].reigning ? pRows[i].startCities : pRows[i].endCities;
                }
            }

            return -1;
        }

        private static int LastPopulation(List<LedgerRow> pRows)
        {
            for (int i = pRows.Count - 1; i >= 0; i--)
            {
                if (pRows[i].hasReignStats)
                {
                    return pRows[i].reigning ? pRows[i].startPopulation : pRows[i].endPopulation;
                }
            }

            return -1;
        }

        /// <summary>取词统一走 UiKit.Localize；旧版没挡 null key，漏 key 会抛异常崩窗口。</summary>
        private static string L(string pKey, string pFallback)
        {
            return UiKit.Localize(pKey, pFallback);
        }

        private void Update()
        {
            if (_history)
            {
                // 历史模式不依赖「当前选中」；换图期间 WorldReady 为 false，收起即可。
                if (!LineageLedger.WorldReady) Close();
                return;
            }

            if (_kingdom == null) Close();
            else if (SelectedMetas.selected_kingdom != _kingdom) Close();
        }

    }
}
