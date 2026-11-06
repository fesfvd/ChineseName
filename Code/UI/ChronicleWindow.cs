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
    /// 版式按 D66/D67（Q6/Q7/Q8/Q24/Q25）：定尺 960×880 设计单位、等比缩放，不再铺满画布；
    /// 一任的标题行必须是「庙号+谥号+年号+姓名」；共祖/谱系注文各占一行，与编年行分道；
    /// 一行只写一条，正文字号不超过原版 9 号。
    /// </summary>
    internal sealed class ChronicleWindow : MonoBehaviour
    {
        // ── 设计单位（960×880 母本，见 docs/demo 的卷面尺寸）
        private const float DesignWidth = 960f;
        private const float DesignHeight = 880f;

        private const float HeadHeight = 82f;
        private const float ToolsHeight = 20f;
        private const float SectionHeight = 22f;
        private const float VolumeHeight = 24f;
        private const float DetailLineHeight = 16f;
        private const float EventHeight = 20f;
        private const float AnnotHeight = 16f;
        private const float Indent = 30f;
        private const float ReignWidth = 190f;

        private static readonly Color BandColor = new Color(0f, 0f, 0f, 0.14f);
        private static readonly Color EventColor = new Color(0.90f, 0.87f, 0.78f, 1f);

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

            // 四个开关贴右，与统计行同一带；底线在 60，列表从 82 起。
            float exportWidth = 66f;
            float annotateWidth = 50f;
            float collapseWidth = 46f;
            float expandWidth = 62f;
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

            UiKit.Hairline(_window.Content, 2f, 68f, width - 4f, UiPalette.Rule);

            _scroll = ClanScrollList.Create(_window.Content, _window.Content, width, HeadHeight, 1f,
                "cn_chronicle_scroll");
            RectTransform host = _scroll.transform as RectTransform;
            if (host != null) UiKit.TopLeft(host, 0f, HeadHeight, width, _window.ContentHeight - HeadHeight);

            _column = _scroll.transform.Find("cn_scroll_viewport/cn_scroll_content");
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
            if (LocalizedTextManager.current_font != null) FindFont(_column);

            LedgerSummary summary;
            List<LedgerRow> rows = LineageReport.Build(_kingdom, out summary);

            Text head = _window.Content.Find("cn_chronicle_head").GetComponent<Text>();
            Text extent = _window.Content.Find("cn_chronicle_extent").GetComponent<Text>();
            Text stats = _window.Content.Find("cn_chronicle_stats").GetComponent<Text>();

            string realm = string.IsNullOrEmpty(summary.realm) ? _kingdom.name : summary.realm;
            if (head != null) head.text = realm + L("cn_chronicle_title", "本纪");
            if (extent != null)
                extent.text = string.Format(L("cn_chronicle_extent", "卷之一至卷之{0}"),
                    ChronicleText.Number(Mathf.Max(1, rows.Count)));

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
            for (int i = 0; i < rows.Count; i++)
            {
                LedgerRow row = rows[i];
                bool annex = ChronicleText.Annex(row.restored, row.recorded) || (row.generationKnown && row.generation <= 0);
                if (annex != in_annex || i == 0)
                {
                    in_annex = annex;
                    AddSection(_column, _window.ContentWidth - 6f, annex);
                }

                AddVolume(_column, _window.ContentWidth - 6f, row, annex);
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
        /// ① 卷次 + 古制称谓 + 在位区间（一行一条）；
        /// ② 谱系注文（共祖、前任一线、继任一线）各占一行；
        /// ③ 编年（展开时）逐年一行；
        /// ④ 谥法注（标注开关打开时）单独一行。
        /// </summary>
        private void AddVolume(Transform pParent, float pWidth, LedgerRow pRow, bool pAnnex)
        {
            string key = Key(pRow);
            bool open = _expand_all || (pRow.recorded && _open.Contains(key));

            string[] notes = DetailLines(pRow);
            int events = open && pRow.events != null ? pRow.events.Count : 0;
            bool has_annot = _annotate && !string.IsNullOrEmpty(pRow.posthumousReason);

            float height = VolumeHeight + notes.Length * DetailLineHeight + events * EventHeight
                           + (has_annot ? AnnotHeight : 0f);

            RectTransform row = Row(pParent, pWidth, height, BandColor, pRow.recorded
                ? (UnityAction)delegate { Toggle(key); }
                : null);

            // ① 卷次 + 称谓 + 在位：称谓必带姓名（Q7），年号、庙号、谥号同时可见（Q20）。
            UiKit.AnchoredText(row, ChronicleText.Volume(pRow.generationKnown ? pRow.generation : 0),
                UiPalette.NoteSize, TextAnchor.MiddleLeft, UiPalette.Muted, 2f, 0f, 24f, VolumeHeight);

            Text style = UiKit.AnchoredText(row, pRow.Style, UiPalette.BodySize, TextAnchor.MiddleLeft,
                pRow.reigning ? UiPalette.Gold : UiPalette.Text, 28f, 0f, pWidth - ReignWidth - 34f, VolumeHeight);
            style.horizontalOverflow = HorizontalWrapMode.Overflow;

            Text reign = UiKit.AnchoredText(row, pRow.ReignText, UiPalette.DetailSize, TextAnchor.MiddleRight,
                UiPalette.Muted, pWidth - ReignWidth - 4f, 0f, ReignWidth, VolumeHeight);
            reign.horizontalOverflow = HorizontalWrapMode.Overflow;

            float y = VolumeHeight;

            // ② 谱系注文：一行一条（旧版把整段多行文本塞进 16 高，压到编年行上）。
            for (int i = 0; i < notes.Length; i++)
            {
                UiKit.AnchoredText(row, notes[i], UiPalette.DetailSize, TextAnchor.MiddleLeft,
                    UiPalette.Muted, Indent, -y, pWidth - Indent - 8f, DetailLineHeight);
                y += DetailLineHeight;
            }

            // ③ 编年：左列纪年、右列记事，一年一行。
            for (int i = 0; i < events; i++)
            {
                ReignEvent entry = pRow.events[i];
                RectTransform line = Row(row, pWidth - Indent - 4f, EventHeight, Color.clear, null);
                UiKit.TopLeft(line, Indent, y, pWidth - Indent - 4f, EventHeight);

                UiKit.AnchoredText(line, ChronicleText.YearLabel(entry.year, pRow.year), UiPalette.NoteSize,
                    TextAnchor.MiddleLeft, UiPalette.Hint, 2f, 0f, 44f, EventHeight);
                UiKit.AnchoredText(line, entry.text, UiPalette.BodySize, TextAnchor.MiddleLeft,
                    EventColor, 50f, 0f, pWidth - Indent - 58f, EventHeight);

                y += EventHeight;
            }

            // ④ 谥法注。
            if (has_annot)
            {
                UiKit.AnchoredText(row, ChronicleText.Posthumous(pRow.posthumousReason), UiPalette.NoteSize,
                    TextAnchor.MiddleLeft, UiPalette.Hint, Indent, -y, pWidth - Indent - 8f, AnnotHeight);
            }
        }

        /// <summary>谱系注文拆行：detail 里用「\n」分了共祖、前任一线、继任一线三段。</summary>
        private static string[] DetailLines(LedgerRow pRow)
        {
            string text = string.IsNullOrEmpty(pRow.detail) ? pRow.brief : pRow.detail;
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
