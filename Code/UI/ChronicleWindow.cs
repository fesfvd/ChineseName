using System;
using System.Collections.Generic;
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
        // ── 设计单位（960×880 母本，见 .workbuddy/demo/index.html 的卷面尺寸）
        private const float DesignWidth = 960f;
        private const float DesignHeight = 880f;

        private const float HeadHeight = 82f;
        private const float ColumnHeaderHeight = 22f;
        private const float ToolsHeight = 20f;
        private const float SectionHeight = 22f;
        private const float VolumeHeight = 24f;
        private const float DetailLineHeight = 16f;
        private const float EventHeight = 20f;
        private const float EventYearWidth = 60f;
        private const float AnnotHeight = 16f;
        private const float Indent = 30f;
        private const float ReignWidth = 190f;
        private const float RelationWidth = 112f;
        private const float VolumeWidth = 40f;
        private const float KingX = 48f;
        private const float ColumnGap = 6f;

        /// <summary>列宽单一入口：固定表头与卷首行共用，避免两边漂移。</summary>
        private static float RelationX(float pWidth) { return pWidth - ReignWidth - RelationWidth - ColumnGap; }
        private static float KingWidth(float pWidth) { return RelationX(pWidth) - KingX - ColumnGap; }

        private static ChronicleWindow _instance;

        private Kingdom _kingdom;
        private UiWindow _window;
        private ClanScrollList _scroll;
        private Transform _column;
        private bool _expand_all;
        private bool _annotate;
        private readonly HashSet<string> _open = new HashSet<string>();

        internal static void Open(Kingdom pKingdom, Transform pAnchor)
        {
            if (pKingdom == null || pAnchor == null) return;

            if (_instance != null)
            {
                if (_instance._kingdom == pKingdom)
                {
                    _instance.gameObject.SetActive(true);
                    _instance.transform.SetAsLastSibling();
                    _instance.Render();
                    return;
                }
                Close();
            }

            // 定尺窗：设计单位 960×880，按画布等比缩放（Q6）。原先铺满画布，字被拉得极小。
            UiWindow window = UiWindow.OpenCardDesign(pAnchor, Title(pKingdom), DesignWidth, DesignHeight,
                delegate { _instance = null; });
            if (window == null) return;

            ChronicleWindow shell = window.gameObject.AddComponent<ChronicleWindow>();
            shell._window = window;
            shell._kingdom = pKingdom;
            _instance = shell;

            shell.Build();
            shell.Render();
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
            float width = _window.ContentWidth;

            Text head = UiKit.AnchoredText(_window.Content, string.Empty, UiPalette.TitleSize,
                TextAnchor.MiddleLeft, UiPalette.Gold, 2f, -6f, width - 90f, 20f);
            head.name = "cn_chronicle_head";

            Text extent = UiKit.AnchoredText(_window.Content, string.Empty, UiPalette.DetailSize,
                TextAnchor.MiddleRight, UiPalette.Muted, 0f, -6f, width, 20f);
            extent.name = "cn_chronicle_extent";

            Text stats = UiKit.AnchoredText(_window.Content, string.Empty, UiPalette.DetailSize,
                TextAnchor.MiddleLeft, UiPalette.Muted, 2f, -28f, width - 4f, DetailLineHeight);
            stats.name = "cn_chronicle_stats";

            // 工具条贴右，与统计行同一带；底线在 60，列表从 82 起。
            // 「宗谱」放在最左，和「导出本纪」之间隔开，避免两颗金色按钮并排。
            float exportWidth = 66f;
            float annotateWidth = 50f;
            float collapseWidth = 46f;
            float expandWidth = 62f;
            float lineageWidth = 46f;
            float x = width - exportWidth;
            UiKit.Plate(_window.Content, "cn_chronicle_export", L("cn_chronicle_export", "导出本纪"),
                x, 44f, exportWidth, ToolsHeight, Export, UiPalette.Gold, UiPalette.DetailSize);

            x -= annotateWidth + 4f;
            UiKit.Plate(_window.Content, "cn_chronicle_annotate", L("cn_chronicle_annotate", "标注"),
                x, 44f, annotateWidth, ToolsHeight, ToggleAnnotate, UiPalette.Text, UiPalette.DetailSize);

            x -= collapseWidth + 4f;
            UiKit.Plate(_window.Content, "cn_chronicle_collapse", L("cn_chronicle_collapse", "收起"),
                x, 44f, collapseWidth, ToolsHeight, CollapseAll, UiPalette.Text, UiPalette.DetailSize);

            x -= expandWidth + 4f;
            UiKit.Plate(_window.Content, "cn_chronicle_expand", L("cn_chronicle_expand", "展开全卷"),
                x, 44f, expandWidth, ToolsHeight, ExpandAll, UiPalette.Text, UiPalette.DetailSize);

            x -= lineageWidth + 4f;
            UiKit.Plate(_window.Content, "cn_chronicle_lineage", L("cn_chronicle_lineage", "宗谱"),
                x, 44f, lineageWidth, ToolsHeight, OpenLineageOverview, UiPalette.Gold, UiPalette.DetailSize);

            UiKit.Hairline(_window.Content, 2f, 68f, width - 4f, UiPalette.Rule);

            BuildColumnHeader(width);

            float scroll_top = HeadHeight + ColumnHeaderHeight;
            _scroll = ClanScrollList.Create(_window.Content, _window.Content, width, scroll_top, 1f,
                "cn_chronicle_scroll");
            RectTransform host = _scroll.transform as RectTransform;
            if (host != null) UiKit.TopLeft(host, 0f, scroll_top, width, _window.ContentHeight - scroll_top);

            _column = _scroll.transform.Find("cn_scroll_viewport/cn_scroll_content");
        }

        /// <summary>
        /// 固定列头：卷次 / 君主 / 先君关系 / 在位。建在 Content 上、不随卷轴滚动。
        /// 四列的 x/宽与 AddVolume 共用 RelationX / KingWidth，避免表头与数据行错位。
        /// </summary>
        private void BuildColumnHeader(float pWidth)
        {
            float width = pWidth - 6f;
            float relation_x = RelationX(width);
            float king_width = KingWidth(width);

            UiKit.AnchoredText(_window.Content, L("cn_chronicle_col_volume", "卷次"),
                UiPalette.DetailSize, TextAnchor.MiddleLeft, UiPalette.Muted,
                2f, -HeadHeight, VolumeWidth, ColumnHeaderHeight);
            UiKit.AnchoredText(_window.Content, L("cn_chronicle_col_king", "君主"),
                UiPalette.DetailSize, TextAnchor.MiddleLeft, UiPalette.Muted,
                KingX, -HeadHeight, king_width, ColumnHeaderHeight);
            UiKit.AnchoredText(_window.Content, L("cn_chronicle_col_relation", "先君关系"),
                UiPalette.DetailSize, TextAnchor.MiddleRight, UiPalette.Muted,
                relation_x, -HeadHeight, RelationWidth, ColumnHeaderHeight);
            UiKit.AnchoredText(_window.Content, L("cn_chronicle_col_reign", "在位"),
                UiPalette.DetailSize, TextAnchor.MiddleRight, UiPalette.Muted,
                width - ReignWidth - 4f, -HeadHeight, ReignWidth, ColumnHeaderHeight);

            UiKit.Hairline(_window.Content, 2f, HeadHeight + ColumnHeaderHeight - 1f, pWidth - 4f,
                UiPalette.RuleDim);
        }

        private void ExpandAll()
        {
            _expand_all = true;
            _open.Clear();
            Render();
        }

        private void CollapseAll()
        {
            _expand_all = false;
            _open.Clear();
            Render();
        }

        private void ToggleAnnotate()
        {
            _annotate = !_annotate;
            Render();
        }

        private void Export()
        {
            string path = LineageReport.Export(_kingdom);
            if (string.IsNullOrEmpty(path))
            {
                WorldTip.showNowTop(L("cn_chronicle_export_failed", "导出失败，详见日志"), false);
                return;
            }

            WorldTip.showNowTop(L("cn_chronicle_export_done", "已导出：") + path, false);
            Debug.Log("[CN_Lineage] 本纪导出：" + path);
        }

        private void Render()
        {
            if (_column == null || _window == null) return;
            if (LocalizedTextManager.current_font != null) FindFont(_window.Content);

            LedgerSummary summary;
            List<LedgerRow> rows = LineageReport.Build(_kingdom, out summary);

            Text head = _window.Content.Find("cn_chronicle_head").GetComponent<Text>();
            Text extent = _window.Content.Find("cn_chronicle_extent").GetComponent<Text>();
            Text stats = _window.Content.Find("cn_chronicle_stats").GetComponent<Text>();

            string realm = string.IsNullOrEmpty(summary.realm) ? _kingdom.name : summary.realm;
            if (head != null) head.text = realm + L("cn_chronicle_title", "本纪");
            if (extent != null)
                extent.text = string.Format(L("cn_chronicle_extent", "卷之一至卷之{0}"),
                    ChronicleText.ChapterNumber(Mathf.Max(1, rows.Count)));

            int years = 0;
            if (rows.Count > 0)
            {
                int last = rows[rows.Count - 1].reigning ? Date.getCurrentYear() : rows[rows.Count - 1].year;
                years = Mathf.Max(0, last - rows[0].year);
            }

            if (stats != null)
                stats.text = ChronicleText.Stats(realm, RoyalSurname(rows), summary.spans, rows.Count, years,
                    LastCities(rows), LastPopulation(rows));

            UiKit.Clear(_column);

            bool in_annex = false;
            int last_generation = int.MinValue;
            bool last_generation_known = false;
            for (int i = 0; i < rows.Count; i++)
            {
                LedgerRow row = rows[i];
                bool annex = ChronicleText.Annex(row.restored, row.recorded) || (row.generationKnown && row.generation <= 0);
                bool section_change = annex != in_annex || i == 0;
                if (section_change)
                {
                    in_annex = annex;
                    AddSection(_column, _window.ContentWidth - 6f, annex);
                }

                // 世次只在同世组首行出现：卷次每行递增，世次是分组标签，不是第二套卷号。
                bool generation_head = row.generationKnown && row.generation > 0
                                       && (section_change || !last_generation_known
                                           || row.generation != last_generation);

                AddVolume(_column, _window.ContentWidth - 6f, row, annex, generation_head);

                last_generation = row.generation;
                last_generation_known = row.generationKnown;
            }

            RectTransform content = _column as RectTransform;
            if (content != null) LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            if (_scroll != null) _scroll.ResetToTop();
        }

        private void AddSection(Transform pParent, float pWidth, bool pAnnex)
        {
            RectTransform row = Row(pParent, pWidth, SectionHeight, Color.clear, null);
            string text = pAnnex ? L("cn_chronicle_annex", "附卷") : L("cn_chronicle_main", "正卷");
            UiKit.AnchoredText(row, text, UiPalette.NoteSize, TextAnchor.MiddleLeft,
                pAnnex ? UiPalette.Seal : UiPalette.Muted, 2f, 0f, 60f, SectionHeight);
            UiKit.Hairline(row, 2f, SectionHeight - 1f, pWidth - 4f, UiPalette.RuleDim);
        }

        /// <summary>
        /// 一任。版面自上而下四段，谁也不压谁（Q8）：
        /// ① 卷次 + 世次标签 + 古制称谓 + 在位区间（一行一条）；
        /// ② 承继叙述：只有非常规承继才占行，常规父子/兄弟由关系列说清（D101）；
        /// ③ 编年（展开时）逐年一行；
        /// ④ 谥法注（标注开关打开时）单独一行。
        /// </summary>
        private void AddVolume(Transform pParent, float pWidth, LedgerRow pRow, bool pAnnex,
                               bool pGenerationHead)
        {
            string key = Key(pRow);
            bool open = _expand_all || (pRow.recorded && _open.Contains(key));

            string[] notes = DetailLines(pRow);
            int events = open && pRow.events != null ? pRow.events.Count : 0;
            bool has_annot = _annotate && !string.IsNullOrEmpty(pRow.posthumousReason);

            float height = VolumeHeight + notes.Length * DetailLineHeight + events * EventHeight
                           + (has_annot ? AnnotHeight : 0f);

            RectTransform row = Row(pParent, pWidth, height, UiPalette.RowFaint, pRow.recorded
                ? (UnityAction)delegate { Toggle(key); }
                : null);

            // ① 卷次 + 世次 + 称谓 + 先君关系 + 在位（Q7/Q20/D101）。
            // 卷次每行递增；世次只在同世组首行以小字出现，不再用「三世」冒充卷号。
            // 卷号固定在卷次列上格，保证每行对齐；下格只给同世组首行留世次。
            Text chapter = UiKit.AnchoredText(row, ChronicleText.Chapter(pRow.index),
                UiPalette.NoteSize, TextAnchor.MiddleLeft, UiPalette.Muted,
                2f, 0f, VolumeWidth, 12f);
            chapter.horizontalOverflow = HorizontalWrapMode.Overflow;

            if (pGenerationHead)
            {
                Text generation = UiKit.AnchoredText(row, ChronicleText.Volume(pRow.generation),
                    UiPalette.NoteSize, TextAnchor.MiddleLeft, UiPalette.Hint,
                    2f, -12f, VolumeWidth, 12f);
                generation.horizontalOverflow = HorizontalWrapMode.Overflow;
            }

            float relation_x = RelationX(pWidth);
            float king_width = KingWidth(pWidth);

            Text style = UiKit.AnchoredText(row, KingCell(pRow, king_width), UiPalette.BodySize,
                TextAnchor.MiddleLeft, UiPalette.Text, KingX, 0f, king_width, VolumeHeight);
            style.horizontalOverflow = HorizontalWrapMode.Overflow;

            // 君主格的独立命中区：单击展开/收起本卷，双击进宗谱（D101）。
            // 每卷不再摆「谱」按钮；总入口在工具条。
            Action single = pRow.recorded ? (Action)delegate { Toggle(key); } : null;
            AddKingHit(row, KingX, 0f, king_width, VolumeHeight, single,
                delegate { OpenLineageFor(pRow); });

            string relation_text = UiTextFit.Fit(pRow.RelationText, string.Empty,
                RelationWidth, UiPalette.DetailSize);
            Text relation = UiKit.AnchoredText(row, relation_text, UiPalette.DetailSize, TextAnchor.MiddleRight,
                RelationColor(pRow), relation_x, 0f, RelationWidth, VolumeHeight);
            relation.horizontalOverflow = HorizontalWrapMode.Overflow;

            // 年代是坐标，不是内容：用引子色（Hint）压一档，和正文的事迹分开。
            Text reign = UiKit.AnchoredText(row, pRow.ReignText, UiPalette.DetailSize, TextAnchor.MiddleRight,
                UiPalette.Hint, pWidth - ReignWidth - 4f, 0f, ReignWidth, VolumeHeight);
            reign.horizontalOverflow = HorizontalWrapMode.Overflow;

            float y = VolumeHeight;

            // ② 承继叙述：一行一条（旧版把整段多行文本塞进 16 高，压到编年行上）。
            for (int i = 0; i < notes.Length; i++)
            {
                UiKit.AnchoredText(row, notes[i], UiPalette.DetailSize, TextAnchor.MiddleLeft,
                    UiPalette.Muted, Indent, -y, pWidth - Indent - 8f, DetailLineHeight);
                y += DetailLineHeight;
            }

            // ③ 编年：左列年号纪年、右列记事，一条事件一行。
            for (int i = 0; i < events; i++)
            {
                ReignEvent entry = pRow.events[i];
                RectTransform line = Row(row, pWidth - Indent - 4f, EventHeight, Color.clear, null);
                UiKit.TopLeft(line, Indent, y, pWidth - Indent - 4f, EventHeight);

                // 卸任时补写的疆域总结落在下一任即位年；本纪里算作本任末年。
                int display_year = !pRow.reigning && pRow.reignUntil > pRow.year
                                   && entry.year >= pRow.reignUntil
                    ? pRow.reignUntil - 1
                    : entry.year;

                UiKit.AnchoredText(line, ChronicleText.EraYear(pRow.era, display_year, pRow.year),
                    UiPalette.NoteSize, TextAnchor.MiddleLeft, UiPalette.Hint,
                    2f, 0f, EventYearWidth, EventHeight);

                float event_width = pWidth - Indent - 74f;
                string event_text = UiTextFit.Fit(entry.text, string.Empty, event_width, UiPalette.BodySize);
                UiKit.AnchoredText(line, event_text, UiPalette.BodySize, TextAnchor.MiddleLeft,
                    UiPalette.Text, 66f, 0f, event_width, EventHeight);

                y += EventHeight;
            }

            // ④ 谥法注。
            if (has_annot)
            {
                UiKit.AnchoredText(row, ChronicleText.Posthumous(pRow.posthumousReason), UiPalette.NoteSize,
                    TextAnchor.MiddleLeft, UiPalette.Hint, Indent, -y, pWidth - Indent - 8f, AnnotHeight);
            }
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
                    pRow.accessionKind == "DynastyFounded", pRow.degree))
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
        /// 现任金、已退位正文、无谥号灰；姓名一律正文色。截断时不再拆色——
        /// 半个称谓分两种颜色反而更难读。
        /// </summary>
        private static string KingCell(LedgerRow pRow, float pWidth)
        {
            string full = pRow.Style;
            if (string.IsNullOrEmpty(full)) return string.Empty;

            string chosen = UiTextFit.Fit(full, pRow.StyleShort, pWidth, UiPalette.BodySize);
            if (string.IsNullOrEmpty(chosen)) return string.Empty;
            if (chosen.EndsWith(UiTextFit.EllipsisMark, StringComparison.Ordinal))
                return Wrap(UiPalette.Text, chosen);

            bool use_short = !string.Equals(chosen, full, StringComparison.Ordinal);
            string title = use_short ? pRow.StyleTitleShort : pRow.StyleTitle;
            if (string.IsNullOrEmpty(title)) return Wrap(UiPalette.Text, pRow.KingText);

            Color title_color = pRow.reigning ? UiPalette.Gold : TitleColor(pRow);
            return Wrap(title_color, title) + "　" + Wrap(UiPalette.Text, pRow.KingText);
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
            if (pRow.accessionKind == "DynastyFounded") return UiPalette.Gold;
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
            if (_kingdom == null || _window == null)
            {
                WorldTip.showNowTop(L("cn_chronicle_no_snapshot", "谱系档案缺失：未记录这位君主"), false);
                return;
            }

            List<LedgerRow> rows = LineageReport.Build(_kingdom, out _);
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
        /// 本纪 → 宗谱（Q44）：按这位君主的账本节点找可考始祖，用快照开世系图并定位。
        /// 不要求活 Clan：历史君主、已灭族、旧档都走得通；始祖无从确定时明确提示，不从族名猜 clanId。
        /// </summary>
        private void OpenLineageFor(LedgerRow pRow)
        {
            if (pRow == null || _window == null) return;
            if (pRow.toId <= 0L)
            {
                WorldTip.showNowTop(L("cn_chronicle_no_snapshot", "谱系档案缺失：未记录这位君主"), false);
                return;
            }

            KinGraph graph = LineageLedger.Graph;
            KinNode node;
            if (graph == null || !graph.TryGet(pRow.toId, out node))
            {
                WorldTip.showNowTop(L("cn_chronicle_no_snapshot", "谱系档案缺失：未记录这位君主"), false);
                return;
            }

            long founder = KinRelations.RootAncestor(graph, pRow.toId);
            if (founder < 0L || !graph.TryGet(founder, out _))
            {
                WorldTip.showNowTop(L("cn_chronicle_no_founder", "始祖身份缺失，无法展开宗谱"), false);
                return;
            }

            ClanLineageWindow.OpenSnapshot(graph, founder, null, pRow.toId, _window.Content, ShowActor);
            Debug.Log("[CN_Chronicle] 本纪宗谱入口：toId=" + pRow.toId + " founder=" + founder);
        }

        /// <summary>双击宗谱里的人：收起世系图，打开人物面板；死者没有活 Actor，静默不动。</summary>
        private static void ShowActor(long pId)
        {
            Actor actor = ClanLineageCanvas.Live(pId);
            if (actor == null || actor.data == null) return;

            SelectedUnit.clear();
            SelectedUnit.select(actor, true);
            ScrollWindow.showWindow("unit");
        }

        private void Toggle(string pKey)
        {
            if (_open.Contains(pKey)) _open.Remove(pKey);
            else _open.Add(pKey);
            Render();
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

        private static string L(string pKey, string pFallback)
        {
            string text = LocalizedTextManager.getText(pKey);
            return string.IsNullOrEmpty(text) || text == pKey ? pFallback : text;
        }

        private void Update()
        {
            if (_kingdom == null) Close();
            else if (SelectedMetas.selected_kingdom != _kingdom) Close();
        }

        /// <summary>字体晚到：整棵树补挂一次，否则卷面空白（D35 教训）。</summary>
        private static void FindFont(Transform pRoot)
        {
            Text[] labels = pRoot.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < labels.Length; i++)
            {
                if (labels[i].font == null) labels[i].font = LocalizedTextManager.current_font;
            }
        }
    }
}
